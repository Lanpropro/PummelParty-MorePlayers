using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ZP.Net;
using Object = UnityEngine.Object;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class MoreTeams
    {
        private const int Native = 4;
        internal const int Limit = 8;
        private static readonly List<GameTeamData> added = new List<GameTeamData>();

        // TeamID is the cosmetic's ID on the wire. All clients use the same four
        // base colors (orange, violet, pink and cyan), independent of unlocks.
        internal static bool Ensure()
        {
            if (!Plugin.Active) return false;
            int count = GameManager.GetGameTeamCount();
            if (count == Limit) return true;
            var database = CosmeticsDatabase.Instance;
            if (count != Native || database == null) return false;
            var colors = new CharacterColorCosmetic[Native];
            for (byte id = Native; id < Limit; ++id)
            {
                var color = database.GetCosmeticWithId(CosmeticType.Color, id) as CharacterColorCosmetic;
                if (color == null || GameManager.GetTeamWithID(id) != null) return false;
                colors[id - Native] = color;
            }
            for (int i = 0; i < Native; ++i)
            {
                var data = ScriptableObject.CreateInstance<GameTeamData>();
                data.TeamColor = colors[i];
                data.TeamName = colors[i].NameLocalizationTerm;
                data.TeamSprite = GameManager.GetGameTeamAtIndex(i).TeamEmblem;
                added.Add(data);
            }
            GameManager.SetupTeams(added);
            return true;
        }

        internal static void Restore()
        {
            if (added.Count == 0) return;
            var byId = (Dictionary<byte, GameTeam>)AccessTools.Field(typeof(GameManager), "m_gameTeams").GetValue(null);
            var ordered = (List<GameTeam>)AccessTools.Field(typeof(GameManager), "m_gameTeamsList").GetValue(null);
            foreach (var data in added)
            {
                var team = byId[data.TeamID];
                team.ClearPlayers();
                ordered.Remove(team);
                byId.Remove(data.TeamID);
                Object.Destroy(data);
            }
            added.Clear();
        }

        // A single member is legal. Keep the native warning for uneven teams and
        // show a missing-team hint if someone moved the last player out of a team.
        [HarmonyPrefix, HarmonyPatch(typeof(TeamsStartGameWarningUI), "Update")]
        private static bool TeamWarning(GameObject ___m_contentUI, I2.Loc.Localize ___m_localizedText)
        {
            if (!Plugin.Active || LobbyRules.TeamCount < 2) return true;
            int min = int.MaxValue, max = 0;
            for (int i = 0; i < LobbyRules.TeamCount; i++)
            {
                int n = GameManager.GetGameTeamAtIndex(i).GetTeamMemberCount();
                min = Math.Min(min, n);
                max = Math.Max(max, n);
            }
            ___m_contentUI.SetActive(min == 0 || min != max);
            if (min == 0)
                ___m_localizedText.GetComponent<TMPro.TMP_Text>().text = "每队至少需要 1 名玩家";
            else if (min != max)
            {
                ___m_localizedText.SetTerm("TeamsUnbalancedWarning");
                ___m_localizedText.OnLocalize(true);
            }
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(MinigameController), "OnNetInitialize")]
        internal static void ScoreSlots(ref UIMinigameScoreTeam[] ___uiScoreTeam)
        {
            if (!Plugin.BoardTest || !GameManager.PlayingTeamMode) return;
            int count = GameManager.GetActiveGameTeamCount();
            if (count > ___uiScoreTeam.Length) Array.Resize(ref ___uiScoreTeam, count);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(MinigameResults), "SetTeamGoldPerPlacement")]
        private static void TeamKeys(MinigameResults __instance, ref byte[] ___m_teamGoldPerPlacement)
        {
            int count = __instance.teamPlacements.Length;
            if (!Plugin.BoardTest || count <= ___m_teamGoldPerPlacement.Length) return;
            Array.Resize(ref ___m_teamGoldPerPlacement, count);
            ___m_teamGoldPerPlacement[4] = 4; // Continue 20, 16, 12, 8 down to zero.
        }

        // Native item tables already stop at fourth, but ties compare a team
        // rank to the previous *individual* rank. Scope the fix to new formats.
        [HarmonyPrefix, HarmonyPatch(typeof(MinigameResults), "CalculateItemsForTeams")]
        private static void ItemRanks(MinigameResults __instance, out byte[] __state)
        {
            __state = null;
            if (!Plugin.BoardTest || __instance.teamPlacements.Length <= Native) return;
            __state = __instance.placements;
            __instance.placements = __instance.teamPlacements;
        }

        [HarmonyFinalizer, HarmonyPatch(typeof(MinigameResults), "CalculateItemsForTeams")]
        private static void RestoreRanks(MinigameResults __instance, byte[] __state)
        {
            if (__state != null) __instance.placements = __state;
        }

        // The game stores pocketed balls at child index 2 * team index.
        [HarmonyPostfix, HarmonyPatch(typeof(BilliardBattleController), "InitializeMinigame")]
        private static void TeamPockets(Transform ___pocketPositionsRoot)
        {
            if (!Plugin.BoardTest) return;
            int end = GameManager.PlayingTeamMode ? 2 * GameManager.GetActiveGameTeamCount() : Plugin.MatchSize;
            for (int i = ___pocketPositionsRoot.childCount; i < end; ++i)
            {
                var source = ___pocketPositionsRoot.GetChild(i - 8);
                var extra = new GameObject("TeamPocket" + i).transform;
                extra.SetParent(___pocketPositionsRoot, false);
                extra.SetPositionAndRotation(source.position + Vector3.up * 1.2f, source.rotation);
            }
        }

        // The team podium has only 4 x 4 positions. The same scene already
        // contains seven ranked solo podiums and a separate last-place area.
        [HarmonyPrefix, HarmonyPatch(typeof(EndScreenManager), "SpawnTeamPlayers")]
        private static bool Podiums(EndScreenPlacementController placementController)
        {
            if (!Plugin.BoardTest || !GameManager.PlayingTeamMode) return true;
            var teams = GameManager.GetActiveTeams();
            if (teams.Count <= Native && teams.TrueForAll(t => t.GetTeamMemberCount() <= Native)) return true;
            var scene = placementController;
            foreach (var name in new[] { "m_teamModeParents", "m_soloModeParents" })
                foreach (var parent in (Transform[])AccessTools.Field(scene.GetType(), name).GetValue(scene))
                    parent.gameObject.SetActive(name == "m_soloModeParents");
            var points = scene.SpawnPoints;
            for (int i = 0; i < points.Length - 1; ++i) scene.SetPlacementActive(i, i < teams.Count - 1);
            if (!NetSystem.IsServer) return false;
            foreach (var team in teams)
            {
                var players = team.GetTeamMembers();
                int rank = players[0].Placement;
                var point = points[rank == teams.Count - 1 ? points.Length - 1 : rank];
                for (int i = 0; i < players.Count; ++i)
                {
                    var p = players[i];
                    var position = point.position + point.rotation * PodiumOffset(players.Count, i);
                    NetSystem.Spawn("EndScreenPlayer", position, point.rotation, (ushort)p.GlobalID, p.NetOwner);
                }
            }
            return false;
        }

        internal static Vector3 PodiumOffset(int size, int index)
        {
            int columns = (int)Math.Ceiling(Math.Sqrt(size));
            int rows = (size + columns - 1) / columns;
            int row = index / columns;
            int width = Math.Min(columns, size - row * columns);
            return new Vector3(index % columns - (width - 1) * .5f, 0, row - (rows - 1) * .5f) * .55f;
        }

        // A tie in a board award can send every team member on stage together.
        // totalPlayers is the zero-based group index, not the number of winners.
        [HarmonyPrefix, HarmonyPatch(typeof(GobletChallengeAwards), "GetSpawnPoint")]
        private static void AwardPositions(int totalPlayers, ref SpawnGroups[] ___m_spawnGroups)
        {
            if (!Plugin.BoardTest || !GameManager.PlayingTeamMode || totalPlayers < 8) return;
            if (totalPlayers >= ___m_spawnGroups.Length) Array.Resize(ref ___m_spawnGroups, totalPlayers + 1);
            if (___m_spawnGroups[totalPlayers] != null) return;
            var source = ___m_spawnGroups[7].m_spawns;
            var group = new SpawnGroups { m_spawns = new Transform[totalPlayers + 1] };
            for (int i = 0; i < group.m_spawns.Length; ++i)
            {
                var point = source[i % 8];
                var copy = Object.Instantiate(point, point.parent, false);
                if (i >= 8 || i + 8 <= totalPlayers)
                    copy.position += Vector3.right * (i < 8 ? -.24f : .24f);
                group.m_spawns[i] = copy;
            }
            ___m_spawnGroups[totalPlayers] = group;
        }
    }
}
