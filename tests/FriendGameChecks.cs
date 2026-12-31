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
            const ulong novel = 9900123456UL;
            var local = new Dictionary<ulong, uint> { [novel] = 1800900100, [2900244750] = 1800900200, [12345] = 0 };
            var known = new HashSet<ulong>(local.Keys);
            string match = $"{novel}/{local[novel]}";
            string report = match + ",2900244750/1800900200,12345/0";
            FriendGames.Intersect(known, local, report);
            if (known.Count != 2 || !known.Contains(novel)) throw new Exception("New games and revisions");
            for (int i = 0; i < 13; i++) FriendGames.Intersect(known, local, report);
            FriendGames.Intersect(known, local, match + ",2900244750/1");
            if (!known.SetEquals(new[] { novel })) throw new Exception("All peers need the same revision");
            foreach (var wrong in new[] { null, "", "-", "1" + match, match + "0" })
            {
                var copy = new HashSet<ulong>(known);
                FriendGames.Intersect(copy, local, wrong);
                if (copy.Any()) throw new Exception("Missing or mismatched workshop report");
            }
            var data = new Dictionary<string, string>();
            string Read() => FriendGames.Read(key => data.TryGetValue(key, out string value) ? value : null);
            string many = string.Join(",", Enumerable.Range(0, 500).Select(i => $"{novel + (ulong)i}/1800900100"));
            FriendGames.Publish(many, (key, value) => data[key] = value);
            if (Read() != many || data.Values.Any(v => v.Length > 950)) throw new Exception("Large workshop library");
            string old = data["GJMinigames1"];
            FriendGames.Publish(many + ",12345/11", (key, value) => data[key] = value);
            data["GJMinigames1"] = old;
            if (Read() != null) throw new Exception("Mixed report accepted");
            data.Remove("GJMinigames1");
            if (Read() != null) throw new Exception("Incomplete report accepted");
            FriendGames.Publish("", (key, value) => data[key] = value);
            if (Read() != null) throw new Exception("Empty report accepted");
            var game = (MinigameDefinition)FormatterServices.GetUninitializedObject(typeof(MinigameDefinition));
            GC.SuppressFinalize(game);
            HarmonyLib.AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(game, new IntPtr(1));
            game.minigameID = 29;
            game.sceneName = "MortarMayhem_Scene";
            if (!MinigameEntry.SupportedFor(game, true)) throw new Exception("Expanded original pool");
            game.sceneName = "wrong";
            if (MinigameEntry.SupportedFor(game, true)) throw new Exception("Original scene mismatch");
            game.isWorkshop = true;
            game.publishedFileId = novel;
            FriendGames.Reset();
            if (MinigameEntry.SupportedFor(game, true) || !MinigameEntry.SupportedFor(game, false))
                throw new Exception("No carryover from a previous room");
            System.Console.WriteLine("PASS new revisions, 15 peer intersection, 500 workshop games, partial report rejection and reset");
        }
    }
}
