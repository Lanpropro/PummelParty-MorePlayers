using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using HarmonyLib;

namespace GameJam.MorePlayers
{
    internal static class MinigameOnlyScoreChecks
    {
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        internal static void Run()
        {
            var board = AccessTools.Property(typeof(Plugin), "BoardTest");
            var size = AccessTools.Property(typeof(Plugin), "MatchSize");
            var gameTeams = AccessTools.Field(typeof(GameManager), "m_gameTeamsList");
            var oldTeams = gameTeams.GetValue(null);
            int oldTeamMode = GameManager.TeamMode, oldSize = Plugin.MatchSize;
            bool oldBoard = Plugin.BoardTest;
            var oldMode = GameManager.partyGameMode;
            try
            {
                var scene = (MinigameOnlySceneController)FormatterServices.GetUninitializedObject(typeof(MinigameOnlySceneController));
                var scores = AccessTools.Field(typeof(MinigameOnlySceneController), "m_playerScores");
                var teamScores = AccessTools.Field(typeof(MinigameOnlySceneController), "m_teamScores");
                var original = new[] { 20, 16, 13, 10, 7, 5, 3, 1 };
                for (int n = 8; n <= 16; ++n)
                {
                    size.SetValue(null, n);
                    GameManager.TeamMode = 0;
                    var awards = (int[])original.Clone();
                    board.SetValue(null, true);
                    GameManager.partyGameMode = PartyGameMode.BoardGame;
                    MinigameOnlyScores.ExpandPoints(ref awards);
                    Require(awards.Length == 8 && MinigameOnlyScores.Slots() == 8, "Board mode unchanged");
                    board.SetValue(null, false);
                    GameManager.partyGameMode = PartyGameMode.MinigamesOnly;
                    MinigameOnlyScores.ExpandPoints(ref awards);
                    Require(awards.Length == 8 && MinigameOnlyScores.Slots() == 8, "Inactive match unchanged");
                    board.SetValue(null, true);
                    MinigameOnlyScores.ExpandPoints(ref awards);
                    Require(awards.Length == n && awards.Take(8).SequenceEqual(original) &&
                        awards.Skip(8).All(v => v == 0) && MinigameOnlyScores.Slots() == n, "Native placement points");
                    if (n == 8) continue;

                    var totals = new int[8];
                    MinigameOnlyScores.ExpandPoints(ref totals);
                    scores.SetValue(scene, totals);
                    for (int i = 0; i < n; ++i)
                    {
                        scene.SetPlayerScore(i, 2);
                        scene.AddScore(i, awards[n - i - 1]);
                        scene.AddScore(i, awards[i]);
                        Require(scene.GetPlayerScore(i) == 2 + awards[i] + awards[n - i - 1], "Cumulative solo points");
                    }
                    var platforms = Enumerable.Range(0, n).Select(i => MinigameOnlyScores.Platform(n, i)).ToList();
                    Require(platforms.Take(3).SequenceEqual(new[] { 0, 1, 2 }) && platforms.Last() == 7 &&
                        platforms.Skip(3).Take(n - 4).All(i => i >= 3 && i <= 6) &&
                        platforms.GroupBy(i => i).Max(group => group.Count()) <= 3, "Finale platform bounds");
                    float pitch = MinigameOnlyScores.SoloPitch(n);
                    Require(pitch >= 172 && pitch * ((n + 1) / 2) <= 1376.01f, "Solo preview spacing");

                    GameManager.TeamMode = 1;
                    var teams = new List<GameTeam>();
                    gameTeams.SetValue(null, teams);
                    for (byte t = 0; t < 8; ++t)
                    {
                        var team = (GameTeam)FormatterServices.GetUninitializedObject(typeof(GameTeam));
                        AccessTools.Field(typeof(GameTeam), "m_teamMembers").SetValue(team, new List<GamePlayer>());
                        teams.Add(team);
                    }
                    for (int count = 2; count <= 8; ++count)
                    {
                        teamScores.SetValue(scene, new Dictionary<byte, int>());
                        foreach (var t in teams) t.ClearPlayers();
                        for (int i = 0; i < n; ++i) teams[i < count ? i : 0].AddTeamMember(new GamePlayer());
                        Require(MinigameOnlyScores.Slots() == Math.Max(8, count * 2), "Native team slot stride");
                        float width = 0;
                        for (byte t = 0; t < count; ++t)
                        {
                            scene.SetTeamScore(t, 0);
                            scene.AddTeamScore(t, awards[t]);
                            scene.AddTeamScore(t, awards[t]);
                            Require(scene.GetTeamScore(t) == 2 * awards[t], "Cumulative team points");
                            float w = MinigameOnlyScores.TeamWidth(count, teams[t].GetTeamMemberCount(), n);
                            Require(w >= 144, "Team label width");
                            width += w;
                        }
                        Require(Math.Abs(width - 1376f) < .01f, "Uneven teams fill the preview");
                    }
                }
            }
            finally
            {
                gameTeams.SetValue(null, oldTeams);
                GameManager.TeamMode = oldTeamMode;
                GameManager.partyGameMode = oldMode;
                board.SetValue(null, oldBoard);
                size.SetValue(null, oldSize);
            }
            System.Console.WriteLine("PASS minigames-only preview, native 9-16 totals, 2-8 teams and finale platforms");
        }
    }
}
