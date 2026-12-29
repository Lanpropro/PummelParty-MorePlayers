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

        // Both the camera and the UI use a single centred, evenly spaced row.
        internal static Vector3[] Row(Vector3[] original, int count)
        {
            var result = new Vector3[count];
            float step = original[1].x - original[0].x;
            for (int i = 0; i < count; i++)
                result[i] = new Vector3((i - (count - 1) * .5f) * step, original[0].y, original[0].z);
            return result;
        }

        // Keep native tie handling. Places below eighth also receive zero keys.
        [HarmonyPrefix, HarmonyPatch(typeof(MinigameResults), "SetGoldPerPlacement")]
        internal static void ExpandGold(ref byte[] ___m_solosGoldPerPlacement)
        {
            if (Plugin.BoardTest && ___m_solosGoldPerPlacement.Length < Plugin.MatchSize)
                Array.Resize(ref ___m_solosGoldPerPlacement, Plugin.MatchSize);
        }

        private static void Expand<T>(ref T[] cards, int count) where T : Component
        {
            int first = cards.Length;
            if (first >= count) return;
            var template = cards[first - 1];
            Array.Resize(ref cards, count);
            for (int i = first; i < count; i++)
                cards[i] = Object.Instantiate(template, template.transform.parent, false);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ResultSceenScene), "SetResults_Player")]
        private static void Stage(ref ScoreScreenPlayer[] ___m_resultPlayerObjects, ref float[] ___m_cameraZoom,
            ref float[] ___m_cameraYPosition, ref PlayerResultPositions[] ___m_resultPositions)
        {
            if (!Plugin.BoardTest) return;
            int n = Plugin.MatchSize;
            Expand(ref ___m_resultPlayerObjects, n);
            Array.Resize(ref ___m_cameraZoom, n);
            Array.Resize(ref ___m_cameraYPosition, n);
            Array.Resize(ref ___m_resultPositions, n);
            ___m_cameraZoom[n - 1] = ___m_cameraZoom[7] * n / 8f;
            ___m_cameraYPosition[n - 1] = ___m_cameraYPosition[7];
            ___m_resultPositions[n - 1] = new PlayerResultPositions { positions = Row(___m_resultPositions[7].positions, n) };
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
        private static void Cards(UIMinigameResultScreen __instance, ref UIMinigameResultsPlayerResult[] ___m_playerResultsUI)
        {
            if (!Plugin.BoardTest) return;
            int n = Plugin.MatchSize;
            int columns = n;
            if (GameManager.PlayingTeamMode)
            {
                columns = 0;
                foreach (var team in GameManager.GetActiveTeams())
                    columns += TeamColumns(team.GetTeamMemberCount());
            }
            float ratio = 8f / columns;
            Array.Resize(ref __instance.offsetScale, n);
            var native = __instance.offsetScale[7];
            __instance.offsetScale[n - 1] = new ResultUIOffsetScale { offset = native.offset * ratio, scale = native.scale * ratio };
            if (GameManager.PlayingTeamMode) return;
            Expand(ref ___m_playerResultsUI, n);
            Array.Resize(ref __instance.placement_positions, n);
            __instance.placement_positions[n - 1] = new PlacementPos { pos = Row(__instance.placement_positions[7].pos, n) };
            __instance.placement_delay *= ratio;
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

        // Leave space for the name in the centre and both native rewards on the right.
        internal static int TeamColumns(int members) => Math.Max(3, members);

        [HarmonyPrefix, HarmonyPatch(typeof(UIMinigameResultsTeamResult), "SetSize")]
        internal static void TeamWidth(ref int players)
        {
            if (Plugin.BoardTest) players = TeamColumns(players);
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
