using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using ZP.Net;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class MinigameOnlyScores
    {
        private static bool Enabled => Plugin.BoardTest && GameManager.partyGameMode == PartyGameMode.MinigamesOnly &&
            Plugin.SupportsSize(Plugin.MatchSize);

        // One table maps placements to points. Another tracks cumulative scores by GlobalID.
        // Array.Resize preserves the original awards (including ties) and adds zeroes.
        internal static void ExpandPoints(ref int[] points)
        {
            if (Enabled && points.Length < Plugin.MatchSize) Array.Resize(ref points, Plugin.MatchSize);
        }

        // Native team cards use every other slot, both on creation and during score updates.
        internal static int Slots() => !Enabled ? 8 : GameManager.PlayingSoloMode ? Plugin.MatchSize :
            Math.Max(8, 2 * GameManager.GetActiveGameTeamCount());

        [HarmonyTranspiler, HarmonyPatch(typeof(MinigameOnlySceneController), "Start")]
        private static IEnumerable<CodeInstruction> StartLoops(IEnumerable<CodeInstruction> instructions) =>
            ResizeLoops(instructions, 2);

        [HarmonyTranspiler, HarmonyPatch(typeof(MinigameOnlySceneController), "UpdateScores", MethodType.Enumerator)]
        private static IEnumerable<CodeInstruction> ScoreLoop(IEnumerable<CodeInstruction> instructions) =>
            ResizeLoops(instructions, 1);

        private static IEnumerable<CodeInstruction> ResizeLoops(IEnumerable<CodeInstruction> instructions, int expected)
        {
            var code = new List<CodeInstruction>(instructions);
            for (int i = 0; i + 1 < code.Count; i++)
            {
                var branch = code[i + 1].opcode;
                if (code[i].opcode != OpCodes.Ldc_I4_8 || (branch != OpCodes.Blt && branch != OpCodes.Blt_S)) continue;
                code[i].opcode = OpCodes.Call;
                code[i].operand = AccessTools.Method(typeof(MinigameOnlyScores), nameof(Slots));
                expected--;
            }
            if (expected != 0) throw new InvalidOperationException("Unexpected minigames-only podium loops");
            return code;
        }

        private static bool WideTeams() => GameManager.GetActiveGameTeamCount() > 4 ||
            GameManager.GetActiveTeams().Exists(t => t.GetTeamMemberCount() > 4);

        [HarmonyPrefix, HarmonyPatch(typeof(MinigameOnlySceneController), "Start")]
        private static void Prepare(ref int[] ___m_playerScores, ref MinigameOnlyPlayerScoreUI[] ___m_playerScoreUIs,
            ref MinigamesOnlyPlayersUISettings[] ___uiSettings, ref MinigamesOnlyPlayersUISettings[] ___teamUISettings)
        {
            if (!Enabled) return;
            ExpandPoints(ref ___m_playerScores);
            if (!GameManager.PlayingSoloMode && !WideTeams()) return;
            var refs = GameManager.BoardRoot.GetComponent<MinigameOnlyReferences>();
            Results.Expand(ref refs.Podiums, Slots());
            Results.Expand(ref ___m_playerScoreUIs, Slots());
            if (GameManager.PlayingSoloMode)
            {
                Array.Resize(ref ___uiSettings, Plugin.MatchSize);
                ___uiSettings[Plugin.MatchSize - 1] = ___uiSettings[7];
            }
            else
            {
                int count = GameManager.GetActiveGameTeamCount();
                if (count > 4) Array.Resize(ref ___teamUISettings, count);
                ___teamUISettings[count - 1] = ___teamUISettings[3];
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(MinigamesOnlyPodium), "SetTeam")]
        private static bool ExtraMembers(MinigamesOnlyPodium __instance, GameTeam team,
            ref ScoreScreenPlayer[] ___m_podiumPlayers)
        {
            if (!Enabled || team.GetTeamMemberCount() <= 4) return true;
            var members = team.GetTeamMembers();
            Results.Expand(ref ___m_podiumPlayers, members.Count);
            for (int i = 0; i < members.Count; ++i)
            {
                ___m_podiumPlayers[i].gameObject.SetActive(true);
                ___m_podiumPlayers[i].SetPlayerSlot(members[i].GlobalID);
            }
            __instance.SetPodiumMaterialColor(team.TeamColor.uiColor);
            return false;
        }

        // The native score grid sits 399 units below the centre of a 1400-square render image.
        private const float Width = 1376f;
        internal static float SoloPitch(int n) => Math.Min(220f, Width / ((n + 1) / 2));
        internal static float TeamWidth(int teams, int members, int n) => 144f + (Width - 144f * teams) * members / n;

        private static void Place(MinigameOnlySceneController screen, MinigamesOnlyPodium podium,
            MinigameOnlyPlayerScoreUI card, float x, float width, bool upper)
        {
            var rect = (RectTransform)card.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(width - 8f, GameManager.PlayingSoloMode ? 50f : 80f);
            rect.anchoredPosition = new Vector2(x, upper ? 344f : 0f);
            float y = upper ? 25f : GameManager.PlayingSoloMode ? -290f : -303f;
            podium.transform.position = screen.playerCam.ViewportToWorldPoint(
                new Vector3(.5f + x / 1400f, .5f + y / 1400f, 1.25f));
        }

        [HarmonyPostfix, HarmonyPatch(typeof(MinigameOnlySceneController), "Start")]
        private static void Layout(MinigameOnlySceneController __instance, MinigameOnlyReferences ___m_minigameOnlySceneReferences,
            MinigameOnlyPlayerScoreUI[] ___m_playerScoreUIs)
        {
            if (!Enabled || (!GameManager.PlayingSoloMode && !WideTeams())) return;
            var podiums = ___m_minigameOnlySceneReferences.Podiums;
            var cards = ___m_playerScoreUIs;
            __instance.scoreGroup.enabled = false;
            int n = Plugin.MatchSize;
            if (GameManager.PlayingSoloMode)
            {
                var heights = AccessTools.Field(typeof(MinigamesOnlyPodium), "m_maxPodiumHeightScales");
                float pitch = SoloPitch(n);
                for (int i = 0; i < n; ++i)
                {
                    var podium = podiums[i];
                    Place(__instance, podium, cards[i], Results.Feet(n, i, false, pitch).x, pitch, i < (n + 1) / 2);
                    var score = (RectTransform)cards[i].transform.Find("ScoreArea");
                    score.anchoredPosition = Vector2.up * 50f;
                    score.localScale = Vector3.one * .74f;
                    podium.transform.localScale = Vector3.one * .52f;
                    podium.SetWidthScale(1.65f);
                    var scales = (float[])heights.GetValue(podium);
                    Array.Resize(ref scales, n);
                    scales[n - 1] = .52f;
                    heights.SetValue(podium, scales);
                }
                return;
            }

            var players = AccessTools.Field(typeof(MinigamesOnlyPodium), "m_podiumPlayers");
            var teams = GameManager.GetActiveTeams();
            float left = -.5f * Width;
            float units = 2f * __instance.playerCam.orthographicSize / 1400f;
            for (int t = 0; t < teams.Count; ++t)
            {
                int size = teams[t].GetTeamMemberCount();
                float width = TeamWidth(teams.Count, size, n);
                var podium = podiums[2 * t];
                Place(__instance, podium, cards[2 * t], left + width * .5f, width, false);
                left += width;
                podium.SetWidthScale((width - 31f) * units / .427f);
                var models = (ScoreScreenPlayer[])players.GetValue(podium);
                float step = Math.Min(.265f, (width - 36f) * units / size);
                for (int i = 0; i < size; ++i)
                {
                    var model = models[i].transform;
                    model.localPosition = new Vector3((i - .5f * (size - 1)) * step, .2f, size < 3 ? 0 : i % 2 == 0 ? -.1f : .1f);
                    model.localScale *= Math.Min(1f, step / .2f);
                }
            }
        }

        // The finale has three medal positions, four side platforms and a separate last place.
        internal static int Platform(int n, int rank) => rank == n - 1 ? 7 : rank < 3 ? rank : 3 + (rank - 3) % 4;

        [HarmonyPrefix, HarmonyPatch(typeof(EndScreenManager), "SpawnSoloPlayers")]
        private static bool Finale(EndScreenPlacementController placementController)
        {
            if (!Enabled) return true;
            int n = GameManager.PlayerCount;
            var points = placementController.SpawnPoints;
            var sizes = new int[points.Length];
            var used = new int[points.Length];
            for (int i = 0; i < n; ++i) sizes[Platform(n, GameManager.GetPlayerAt(i).Placement)]++;
            var labels = (GameObject[])AccessTools.Field(typeof(EndScreenPlacementController), "m_placementUIs")
                .GetValue(placementController);
            for (int i = 0; i < labels.Length; ++i)
            {
                placementController.SetPlacementActive(i, sizes[i] > 0);
                if (i >= 3 && sizes[i] > 1) labels[i].SetActive(false);
            }
            if (!NetSystem.IsServer) return false;
            for (int i = 0; i < n; ++i)
            {
                var p = GameManager.GetPlayerAt(i);
                int slot = Platform(n, p.Placement);
                var point = points[slot];
                var position = point.position + point.rotation * MoreTeams.PodiumOffset(sizes[slot], used[slot]++);
                NetSystem.Spawn("EndScreenPlayer", position, point.rotation, (ushort)i, p.NetOwner);
            }
            return false;
        }
    }
}
