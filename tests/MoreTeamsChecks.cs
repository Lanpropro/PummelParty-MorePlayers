using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using HarmonyLib;
using ZP.Utility;

namespace GameJam.MorePlayers
{
    internal static class MoreTeamsChecks
    {
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        // Stand in only for Unity's serialized assets. Use the game's real
        // team registry, membership, scoring, placements and bit stream.
        private static GameTeamData Data(int id)
        {
            var data = (GameTeamData)FormatterServices.GetUninitializedObject(typeof(GameTeamData));
            var color = (CharacterColorCosmetic)FormatterServices.GetUninitializedObject(typeof(CharacterColorCosmetic));
            color.CosmeticUniqueIdentifier = new CosmeticIdentifier(CosmeticType.Color, (byte)id);
            data.TeamColor = color;
            return data;
        }

        internal static void Run()
        {
            var ordered = AccessTools.Field(typeof(GameManager), "m_gameTeamsList");
            var byId = AccessTools.Field(typeof(GameManager), "m_gameTeams");
            var roster = AccessTools.Field(typeof(GameManager), "m_players");
            var oldTeams = ordered.GetValue(null);
            var oldIds = byId.GetValue(null);
            var oldPlayers = roster.GetValue(null);
            int oldMode = GameManager.TeamMode;
            var board = AccessTools.Property(typeof(Plugin), "BoardTest");
            var size = AccessTools.Property(typeof(Plugin), "MatchSize");
            bool oldBoard = Plugin.BoardTest;
            int oldSize = Plugin.MatchSize;
            try
            {
                var teams = new List<GameTeam>();
                ordered.SetValue(null, teams);
                byId.SetValue(null, new Dictionary<byte, GameTeam>());
                GameManager.SetupTeams(Enumerable.Range(0, 4).Select(Data).ToList());
                GameManager.SetupTeams(Enumerable.Range(4, 4).Select(Data).ToList());
                for (byte i = 0; i < 8; ++i)
                    Require(GameManager.GetGameTeam(i) == teams[i] && GameManager.GetGameTeamAtIndex(i).TeamID == i,
                        "Team ID round trip");
                GameManager.TeamMode = 1;
                board.SetValue(null, true);
                for (int n = 9; n <= 16; ++n)
                for (int count = 2; count <= 8; ++count)
                {
                    size.SetValue(null, n);
                    foreach (var t in teams) t.ClearPlayers();
                    var players = Enumerable.Range(0, n).Select(i => new GamePlayer {
                        GlobalID = (short)i, MinigameScore = i < count ? i + 1 : 0
                    }).ToList();
                    roster.SetValue(null, players);
                    for (int i = 0; i < n; ++i) teams[i % count].AddTeamMember(players[i]);
                    var slots = new UIMinigameScoreTeam[4];
                    MoreTeams.ScoreSlots(ref slots);
                    Require(slots.Length == Math.Max(4, count), "Active team score slots");
                    Require(TeamBoard.ScoreScale(n, count) * (75 * count + 34 * n) + count * 10 <= 680.001f,
                        "Team scoreboard height");
                    var results = new MinigameResults(n);
                    results.SetPlayers(players);
                    results.SetTeamGoldPerPlacement();
                    var stream = new ZPBitStream();
                    results.WriteResultsToStream(stream);
                    var read = new MinigameResults(n);
                    read.ReadResultsFromStream(stream);
                    Require(read.teams.Count == count && read.teamItemIDs.Length == count * 2, "Active teams only");
                    for (int i = 0; i < count; ++i)
                        Require(read.teams[i] == teams[count - i - 1] && read.teamPlacements[i] == i &&
                            read.teamGold[i] == Math.Max(0, 20 - 4 * i), "Ranked team and key award");
                    var rows = Enumerable.Range(0, count).Select(i => Results.RewardPosition(count, i, 320)).GroupBy(v => v.y);
                    Require(rows.Count() == (count > 4 ? 2 : 1) && rows.All(row => row.Count() <= 4 &&
                        row.First().x == -row.Last().x), "Centered reward rows");
                    if (count < 5) continue;
                    // No item database is needed below fourth. Make the previous
                    // personal and team placements disagree to isolate ties.
                    var personal = results.placements;
                    for (int i = 0; i < count; ++i) results.teamPlacements[i] = 4;
                    results.teamItemIDs[0] = 3;
                    results.teamItemIDs[count] = 5;
                    results.SetTeamGoldPerPlacement();
                    results.CalculateItemsForTeams();
                    Require(results.placements == personal && results.teamGold.All(k => k == 4) &&
                        results.teamItemIDs.Take(count).All(k => k == 3) && results.teamItemIDs.Skip(count).All(k => k == 5),
                        "Tied team rewards and independent player placements");
                }
                for (int n = 1; n < 16; ++n)
                    Require(Enumerable.Range(0, n).Select(i => MoreTeams.PodiumOffset(n, i)).Distinct().Count() == n,
                        "Unique positions within team");
            }
            finally
            {
                ordered.SetValue(null, oldTeams);
                byId.SetValue(null, oldIds);
                roster.SetValue(null, oldPlayers);
                GameManager.TeamMode = oldMode;
                board.SetValue(null, oldBoard);
                size.SetValue(null, oldSize);
            }
            System.Console.WriteLine("PASS 9-16 players, 2-8 active teams, rankings, ties and result stream");
        }
    }
}
