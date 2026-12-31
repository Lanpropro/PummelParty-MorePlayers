using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class Results
    {
        internal static int Slots() => Plugin.BoardTest ? Plugin.MatchSize : 8;

        // Coordinates are in the 1080-unit canvas used by the native result camera.
        // Use display order, not placement: ties must still have separate columns.
        internal static Vector2 Feet(int count, int index, bool teams, float pitch)
        {
            int first = (count + 1) / 2;
            bool upper = index < first;
            int length = upper ? first : count - first;
            int column = upper ? index : index - first;
            return new Vector2((column - .5f * (length - 1)) * pitch,
                teams ? (upper ? 120f : -200f) : (upper ? 138f : -242f));
        }

        private static float Pitch => Mathf.Min(210f, 1010f * Screen.width / Screen.height / ((Plugin.MatchSize + 1) / 2));

        private static void Place(RectTransform rect, Vector2 center, float scale)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.anchoredPosition = center;
            rect.localScale = new Vector3(scale, scale, 1f);
        }

        // Keep native tie handling. Places below eighth also receive zero keys.
        [HarmonyPrefix, HarmonyPatch(typeof(MinigameResults), "SetGoldPerPlacement")]
        internal static void ExpandGold(ref byte[] ___m_solosGoldPerPlacement)
        {
            if (Plugin.BoardTest && ___m_solosGoldPerPlacement.Length < Plugin.MatchSize)
                Array.Resize(ref ___m_solosGoldPerPlacement, Plugin.MatchSize);
        }

        internal static void Expand<T>(ref T[] cards, int count) where T : Component
        {
            int first = cards.Length;
            if (first >= count) return;
            var template = cards[first - 1];
            Array.Resize(ref cards, count);
            for (int i = first; i < count; i++)
                cards[i] = Object.Instantiate(template, template.transform.parent, false);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ResultSceenScene), "SetResults_Player")]
        private static void Stage(Camera ___m_camera, ref ScoreScreenPlayer[] ___m_resultPlayerObjects, ref float[] ___m_cameraZoom,
            ref float[] ___m_cameraYPosition, ref PlayerResultPositions[] ___m_resultPositions)
        {
            if (!Plugin.BoardTest) return;
            int n = Plugin.MatchSize;
            Expand(ref ___m_resultPlayerObjects, n);
            Array.Resize(ref ___m_cameraZoom, n);
            Array.Resize(ref ___m_cameraYPosition, n);
            Array.Resize(ref ___m_resultPositions, n);
            float zoom = ___m_cameraZoom[7] * (GameManager.PlayingTeamMode ? 2.12f : 2.08f);
            ___m_cameraZoom[n - 1] = zoom;
            ___m_cameraYPosition[n - 1] = ___m_cameraYPosition[7];
            ___m_camera.orthographicSize = zoom;
            ___m_camera.transform.localPosition = Vector3.up * ___m_cameraYPosition[n - 1];
            var parent = ___m_resultPlayerObjects[0].transform.parent;
            var template = ___m_resultPositions[7].positions[0];
            float depth = ___m_camera.WorldToViewportPoint(parent.TransformPoint(template)).z;
            var positions = new Vector3[n];
            for (int i = 0; i < n; ++i)
            {
                var feet = Feet(n, i, GameManager.PlayingTeamMode, Pitch);
                var viewport = new Vector3(.5f + feet.x / (1080f * ___m_camera.aspect), .5f + feet.y / 1080f, depth);
                positions[i] = parent.InverseTransformPoint(___m_camera.ViewportToWorldPoint(viewport));
            }
            ___m_resultPositions[n - 1] = new PlayerResultPositions { positions = positions };
        }

        // The reset loop and both solo/team turn rolls use 8. Keep rolls positive
        // so the board never receives -1 (its "has not rolled" sentinel).
        [HarmonyTranspiler, HarmonyPatch(typeof(ResultSceenScene), "SetResults_Player")]
        private static IEnumerable<CodeInstruction> TurnOrder(IEnumerable<CodeInstruction> instructions)
        {
            int replaced = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Ldc_I4_8)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(Results), nameof(Slots));
                    ++replaced;
                }
                yield return instruction;
            }
            if (replaced != 3) throw new InvalidOperationException("Unexpected result turn order layout");
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIMinigameResultScreen), "Awake")]
        private static void Cards(UIMinigameResultScreen __instance, ref UIMinigameResultsPlayerResult[] ___m_playerResultsUI,
            ref UIMinigameResultsTeamResult[] ___m_teamResultsUI, ref int[] ___m_minigameOnlyModeScores)
        {
            if (!Plugin.BoardTest) return;
            MinigameOnlyScores.ExpandPoints(ref ___m_minigameOnlyModeScores);
            int n = Plugin.MatchSize;
            Array.Resize(ref __instance.offsetScale, n);
            __instance.offsetScale[n - 1] = new ResultUIOffsetScale { offset = Vector2.zero, scale = Vector3.one };
            if (GameManager.PlayingTeamMode)
            {
                int teams = GameManager.GetActiveGameTeamCount();
                Expand(ref ___m_teamResultsUI, teams);
                if (teams > 4) __instance.placement_delay *= 4f / teams;
                return;
            }
            Expand(ref ___m_playerResultsUI, n);
            Array.Resize(ref __instance.placement_positions, n);
            var cards = new Vector3[n];
            float pitch = Pitch;
            for (int i = 0; i < n; i++) cards[i] = Feet(n, i, false, pitch) + Vector2.down * 100f;
            __instance.placement_positions[n - 1] = new PlacementPos { pos = cards };
            __instance.placement_delay *= 8f / n;
        }

        internal static int LocalColumn(List<GamePlayer> solo, List<GamePlayer> teams, bool teamMode) =>
            (teamMode ? teams : solo).FindIndex(PlayerCue.IsHumanHere);

        // Only rearrange the visuals. SetupUI assigns items, keys and placements once.
        [HarmonyPostfix, HarmonyPatch(typeof(UIMinigameResultScreen), "SetupUI")]
        private static void Arrange(TextMeshProUGUI ___m_winnerText, RectTransform ___m_placementContainer,
            RectTransform ___m_teamPlacementContainer, UnityEngine.UI.HorizontalLayoutGroup ___m_teamPlacementContainerLayoutGroup,
            UIMinigameResultsPlayerResult[] ___m_playerResultsUI, UIMinigameResultsTeamResult[] ___m_teamResultsUI,
            List<GamePlayer> ___m_orderedPlayers, UnityEngine.UI.RawImage ___m_playerRenderTexImage)
        {
            if (!Plugin.BoardTest) return;
            int n = Plugin.MatchSize;
            float pitch = Pitch;
            float scale = pitch / 270f;
            int local = LocalColumn(GameManager.GetMinigameResults().players, ___m_orderedPlayers, GameManager.PlayingTeamMode);
            if (local >= 0)
                PlayerCue.Result(___m_playerRenderTexImage.rectTransform, Feet(n, local, GameManager.PlayingTeamMode, pitch), pitch);
            // The title's entrance animation owns its local scale.
            Place(___m_winnerText.rectTransform, new Vector2(0, 402), 1f);
            ___m_winnerText.fontSize *= .82f;
            if (GameManager.PlayingSoloMode)
            {
                Place(___m_placementContainer, Vector2.zero, 1);
                for (int i = 0; i < n; ++i)
                {
                    var card = (RectTransform)___m_playerResultsUI[i].transform;
                    Place(card, card.anchoredPosition, scale * .82f);
                    BrightenName(___m_playerResultsUI[i]);
                }
                return;
            }

            // Keep a single native reward strip per team, even when its players span rows.
            var root = ___m_teamPlacementContainer;
            ___m_teamPlacementContainerLayoutGroup.enabled = false;
            Place(root, Vector2.zero, 1);
            var teams = GameManager.GetMinigameResults().teams;
            int slot = 0;
            int columns = teams.Count > 4 ? (teams.Count + 1) / 2 : teams.Count;
            float groupPitch = Mathf.Min(teams.Count > 4 ? 320f : 500f, 1010f * Screen.width / Screen.height / columns);
            for (int t = 0; t < teams.Count; ++t)
            {
                var team = ___m_teamResultsUI[t];
                var members = (UIMinigameResultsTeamPlayerResult[])AccessTools.Field(
                    typeof(UIMinigameResultsTeamResult), "m_playerUIs").GetValue(team);
                for (int i = 0; i < teams[t].GetTeamMemberCount(); ++i)
                {
                    var member = (RectTransform)members[i].transform;
                    BrightenName(members[i]);
                    member.SetParent(root, false);
                    Place(member, Feet(n, slot++, true, pitch) + Vector2.down * 66f, scale);
                }
                var strip = (RectTransform)team.transform;
                BrightenName(team);
                strip.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 790f);
                if (teams.Count > 4)
                {
                    // Reclaim the native 120-unit member area now that members
                    // are under their characters. Fit two 200-unit reward rows.
                    strip.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 200f);
                    var details = (RectTransform)strip.Find("TeamScoreArea/TeamStuff");
                    details.offsetMin = details.offsetMax = Vector2.zero;
                    ((RectTransform)strip.Find("TeamScoreArea/Separator")).anchoredPosition = Vector2.down * 4f;
                }
                Place(strip, RewardPosition(teams.Count, t, groupPitch), groupPitch / 825f);
            }
        }

        internal static Vector2 RewardPosition(int count, int index, float pitch)
        {
            int first = count > 4 ? (count + 1) / 2 : count;
            bool upper = index < first;
            int width = upper ? first : count - first;
            return new Vector2((index % first - (width - 1) * .5f) * pitch, count <= 4 ? -346f : upper ? -354f : -442f);
        }

        private static void BrightenName(Component card)
        {
            var name = (TMP_Text)AccessTools.Field(card.GetType(), "m_nameText").GetValue(card);
            name.color = ScoreRows.LabelColor(name.color);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIMinigameResultScreen), "SetWinnerText")]
        private static void WinnerColor(ref Color winnerNameColor)
        {
            if (Plugin.BoardTest) winnerNameColor = ScoreRows.LabelColor(winnerNameColor);
        }

        // Awake collects all animators, so insert additional members before that.
        // SetPlayers activates exactly the number of members in each ranked team.
        [HarmonyPrefix, HarmonyPatch(typeof(UIMinigameResultsTeamResult), "Awake")]
        private static void TeamMembers(ref UIMinigameResultsTeamPlayerResult[] ___m_playerUIs)
        {
            if (!Plugin.BoardTest || !GameManager.PlayingTeamMode) return;
            int max = 0;
            foreach (var team in GameManager.GetActiveTeams())
                max = Math.Max(max, team.GetTeamMemberCount());
            Expand(ref ___m_playerUIs, max);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIMinigameResultsPlayerResult), "SetPlacement")]
        private static void SoloRank(UIMinigameResultsPlayerResult __instance, ref int placementIndex)
        {
            if (Plugin.BoardTest) SetRank(__instance.GetPlacementContainerTransform(), ref placementIndex);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIMinigameResultsTeamPlayerResult), "SetPlacement")]
        private static void TeamRank(Transform ___m_placementsParent, ref int placementIndex)
        {
            if (Plugin.BoardTest) SetRank(___m_placementsParent, ref placementIndex);
        }

        // Cards are instantiated afresh on each result screen. Reuse the eighth
        // artwork and its "th" suffix without changing the actual result.
        private static void SetRank(Transform parent, ref int index)
        {
            if (index < 8) return;
            var rank = parent.GetChild(7);
            var number = rank.Find("TextNumber").GetComponent<TMP_Text>();
            number.text = (index + 1).ToString();
            if (index >= 9)
            {
                number.fontSize *= .8f;
                ((RectTransform)rank.Find("TextSuffix")).anchoredPosition += Vector2.right * 7f;
            }
            index = 7;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIMinigameResultScreen), "CreateCrown")]
        private static bool ShowCurrency() => !Plugin.BoardTest;

        [HarmonyPrefix, HarmonyPatch(typeof(UnlocksManager), "AddMinigameWin")]
        private static bool RecordVictory() => !Plugin.BoardTest;
    }
}
