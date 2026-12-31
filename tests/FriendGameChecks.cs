using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace GameJam.MorePlayers
{
    internal static class FriendGameChecks
    {
        internal static void Run()
        {
            const ulong mineRunner = 2901260873UL, castleRun = 2900244750UL;
            var known = new HashSet<ulong> { mineRunner, castleRun, 9999999999UL };
            string match = FriendGames.Token(mineRunner);
            FriendGames.Intersect(known, match + "," + FriendGames.Token(castleRun) + ",9999999999/0");
            if (known.Count != 2) throw new Exception("Only reviewed revisions allowed");
            for (int i = 0; i < 14; i++) FriendGames.Intersect(known, match + "," + FriendGames.Token(castleRun));
            FriendGames.Intersect(known, match + ",2900244750/1");
            if (!known.SetEquals(new[] { mineRunner })) throw new Exception("All peers need the same revision");
            foreach (var wrong in new[] { null, "", "-", "1" + match, match + "0" })
            {
                var copy = new HashSet<ulong>(known);
                FriendGames.Intersect(copy, wrong);
                if (copy.Any()) throw new Exception("Missing or mismatched workshop report");
            }
            var game = (MinigameDefinition)FormatterServices.GetUninitializedObject(typeof(MinigameDefinition));
            GC.SuppressFinalize(game);
            HarmonyLib.AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(game, new IntPtr(1));
            game.minigameID = 29;
            game.sceneName = "MortarMayhem_Scene";
            if (!MinigameEntry.SupportedFor(game, true)) throw new Exception("Expanded original pool");
            game.sceneName = "wrong";
            if (MinigameEntry.SupportedFor(game, true)) throw new Exception("Original scene mismatch");
            game.isWorkshop = true;
            game.publishedFileId = mineRunner;
            FriendGames.Reset();
            if (MinigameEntry.SupportedFor(game, true) || !MinigameEntry.SupportedFor(game, false))
                throw new Exception("No carryover from a previous room");
            System.Console.WriteLine("PASS 15 peer workshop intersection, revision mismatch, original scenes and reset");
        }
    }
}
