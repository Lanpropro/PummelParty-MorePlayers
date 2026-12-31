using System;
using System.Runtime.Serialization;
using HarmonyLib;
using System.Collections.Generic;
using ZP.Net;

namespace GameJam.MorePlayers
{
    internal static class FriendRulesChecks
    {
        private static void Check(bool result, string message)
        {
            if (!result) throw new Exception(message);
        }

        // Exercise the real game's draw and the exact ID list sent to clients, with an empty saved preset.
        private static void CheckDraw(MinigameDefinition game, MinigameDefinition mod)
        {
            var available = (HashSet<ulong>)AccessTools.Field(typeof(FriendGames), "available").GetValue(null);
            var queued = new List<MinigameDefinition>();
            var restore = new Stack<Action>();
            void Set(Type type, string name, object value)
            {
                var field = AccessTools.Field(type, name);
                var previous = field.GetValue(null);
                restore.Push(() => field.SetValue(null, previous));
                field.SetValue(null, value);
            }
            try
            {
                game.sceneName = "CannonCircle_Scene";
                game.enabled = mod.enabled = true;
                var pointer = AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr");
                pointer.SetValue(game, new IntPtr(1));
                pointer.SetValue(mod, new IntPtr(2));
                Set(typeof(NetSystem), "status", NetSystemStatus.Hosting);
                Set(typeof(Plugin), "<BoardTest>k__BackingField", true);
                Set(typeof(Plugin), "<FriendsMatch>k__BackingField", true);
                Set(typeof(Plugin), "<MatchSize>k__BackingField", 11);
                Set(typeof(GameManager), "partyGameMode", PartyGameMode.BoardGame);
                Set(typeof(GameManager), "m_players", new List<GamePlayer>(new GamePlayer[11]));
                Set(typeof(GameManager), "minigame_list", new List<MinigameDefinition> { game, mod });
                Set(typeof(GameManager), "m_possibleMinigamesThisGameMasterList", new List<MinigameDefinition>());
                Set(typeof(GameManager), "m_possibleMinigamesThisGame", queued);
                Set(typeof(GameManager), "m_possibleMinigameIDs", new List<ulong>());
                Set(typeof(GameManager), "HasPossibleMinigamesChanged", false);
                GameManager.SelectPossibleMinigamesThisGame();
                Check(queued.Count == 0 && GameManager.PossibleMinigameIDs.Count == 0, "Missing guest content excluded");
                available.Add(mod.MinigameID);
                GameManager.SelectPossibleMinigamesThisGame();
                Check(queued.Count == 1 && ReferenceEquals(queued[0], mod) &&
                    GameManager.PossibleMinigameIDs.Count == 1 && GameManager.PossibleMinigameIDs[0] == mod.MinigameID,
                    "Room selection must drive both draw and preload");
                NativeLobby.SetFriendGame(0, game.MinigameID);
                GameManager.SelectPossibleMinigamesThisGame();
                Check(queued.Count == 2 && GameManager.PossibleMinigameIDs.Count == 2, "Both sources enabled");
                FriendGames.Reset();
                GameManager.SelectPossibleMinigamesThisGame();
                Check(queued.Count == 1 && ReferenceEquals(queued[0], game) &&
                    GameManager.PossibleMinigameIDs[0] == game.MinigameID, "Late change removes missing workshop game");
                Set(typeof(GameManager), "minigame_map", new Dictionary<ulong, MinigameDefinition>());
                Set(typeof(GameManager), "forcedNextMinigame", null);
                Set(typeof(GameManager), "rand", new Random(42));
                Set(typeof(GameManager), "LocalPlayedMinigameList", new List<MinigameDefinition>());
                CheckRotation(game, mod);
                GameManager.partyGameMode = PartyGameMode.MinigamesOnly;
                GameManager.SelectPossibleMinigamesThisGame();
                Check(ReferenceEquals(GameManager.GetRandomMinigame(), game), "Pure minigame draw");
                Check(!HostSpeed.CanChange, "No board speed in pure minigame mode");
                HostSpeed.Tick();
                CheckRounds(game);
                NativeLobby.SetFriendGame(1, game.MinigameID);
            }
            finally
            {
                MinigameEntry.ResetRotation();
                FriendGames.Reset();
                while (restore.Count != 0) restore.Pop()();
            }
        }

        private static ActionSetupMinigameOnlyLobby preview;

        private static bool CapturePreview(BoardAction newAction)
        {
            preview = (ActionSetupMinigameOnlyLobby)newAction;
            return false;
        }

        private static void CheckRounds(MinigameDefinition game)
        {
            int saved = GameManager.MinigameModeCount;
            var board = (GameBoardController)FormatterServices.GetUninitializedObject(typeof(GameBoardController));
            GC.SuppressFinalize(board);
            var turn = AccessTools.Field(typeof(GameBoardController), "curTurnNum");
            var next = AccessTools.Method(typeof(GameBoardController), "SetMinigameOnlyNextMinigame");
            var harness = new Harmony("gamejam.moreplayers.offline.preview");
            harness.Patch(AccessTools.Method(typeof(GameBoardController), "QueueAction"),
                prefix: new HarmonyMethod(typeof(FriendRulesChecks), nameof(CapturePreview)));
            ulong Next(int completed)
            {
                preview = null;
                turn.SetValue(board, completed);
                next.Invoke(board, null);
                return preview.MinigameID;
            }
            try
            {
                foreach (int count in new[] { 10, 15, 20, 25, 30 })
                {
                    GameManager.MinigameModeCount = count;
                    for (int played = 0; played < count; ++played)
                    {
                        Check(played + 1 < MinigameOnlyRounds.FinalPreview() &&
                            Next(played) == game.MinigameID, "Missing playable round");
                    }
                    Check(count + 1 == MinigameOnlyRounds.FinalPreview(), "Final preview off by one");
                    game.enabled = false;
                    Check(Next(count) == game.MinigameID &&
                        GameManager.MinigameModeCount == count, "Final scoreboard consumed a draw");
                    Check(Next(1) == 0 && GameManager.MinigameModeCount == 1,
                        "Disabled fallback outside selected games");
                    game.enabled = true;
                }
                System.Console.WriteLine("PASS 100 minigames-only selections, finish preview and failed preload without random fallback");
            }
            finally
            {
                harness.UnpatchSelf();
                GameManager.MinigameModeCount = saved;
                preview = null;
            }
        }

        private static void CheckRotation(MinigameDefinition first, MinigameDefinition mod)
        {
            var pool = (List<MinigameDefinition>)AccessTools.Field(typeof(GameManager),
                "m_possibleMinigamesThisGameMasterList").GetValue(null);
            var games = new List<MinigameDefinition> { first };
            foreach (var entry in new[] { (7, "BulletDodge"), (9, "BombKing"), (18, "LaserLeap"),
                (38, "BarnBrawl"), (39, "SpeedySpotlights") })
            {
                var game = (MinigameDefinition)FormatterServices.GetUninitializedObject(typeof(MinigameDefinition));
                GC.SuppressFinalize(game);
                AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(game, new IntPtr(entry.Item1));
                game.minigameID = (ushort)entry.Item1;
                game.sceneName = entry.Item2 + "_Scene";
                game.enabled = true;
                games.Add(game);
            }
            var sample = new List<ulong>();
            foreach (int count in new[] { 6, 3, 2, 1 })
            {
                MinigameEntry.ResetRotation();
                pool.Clear();
                pool.AddRange(games.GetRange(0, count));
                pool.Add(first);
                pool.Add(mod);
                var recent = new Queue<ulong>();
                for (int round = 0; round < 10; ++round)
                {
                    var seen = new HashSet<ulong>();
                    for (int i = 0; i < count; ++i)
                    {
                        GameManager.RefreshPossibleMinigamesList();
                        GameManager.LocalPlayedMinigameList.Clear();
                        var next = GameManager.GetRandomMinigame();
                        Check(next != null && next != mod && seen.Add(next.MinigameID), "Repeat before pool exhausted");
                        Check(!recent.Contains(next.MinigameID), "Too soon after cycle boundary");
                        if (count == 6 && sample.Count < 10) sample.Add(next.MinigameID);
                        recent.Enqueue(next.MinigameID);
                        if (recent.Count > count / 2) recent.Dequeue();
                    }
                }
            }
            pool.Clear();
            GameManager.RefreshPossibleMinigamesList();
            Check(GameManager.GetRandomMinigame() == null, "Empty draw");
            System.Console.WriteLine("PASS 120 draws with refresh, duplicate IDs, empty and small pools, cycle boundaries");
            System.Console.WriteLine("First ten draws, six games: " + string.Join(",", sample));
            CheckPresent(games, pool, mod);
        }

        private static void CheckPresent(List<MinigameDefinition> games, List<MinigameDefinition> pool, MinigameDefinition mod)
        {
            MinigameEntry.ResetRotation();
            var present = (PresentItem)FormatterServices.GetUninitializedObject(typeof(PresentItem));
            GC.SuppressFinalize(present);
            var map = (Dictionary<ulong, MinigameDefinition>)AccessTools.Field(typeof(GameManager), "minigame_map").GetValue(null);
            var offer = AccessTools.Method(typeof(PresentItem), "GetThreeMinigameChoices");
            GameManager.PossibleMinigameIDs.Clear();
            pool.Add(mod);
            Check(GameManager.PossibleMinigamesThisGame == 0, "Empty gift blocked");
            foreach (var game in games)
            {
                pool.Add(game);
                GameManager.PossibleMinigameIDs.Add(game.MinigameID);
                map.Add(game.MinigameID, game);
            }
            var played = new HashSet<ulong>();
            for (int i = 0; i < games.Count; ++i)
            {
                var ids = (ulong[])offer.Invoke(present, null);
                Check(ids.Length == 3 && new HashSet<ulong>(ids).Count == Math.Min(3, games.Count - i) &&
                    !played.Overlaps(ids), "Gift choices must follow rotation");
                GameManager.ForceMinigame(map[ids[1]]);
                Check(GameManager.GetRandomMinigame().MinigameID == ids[1], "Gift choice ignored");
                played.Add(ids[1]);
            }
            GameManager.ForceMinigame(mod);
            Check(played.Contains(GameManager.GetRandomMinigame().MinigameID), "Gift outside enabled pool");
            System.Console.WriteLine("PASS native gift choices, last two and last one, no repeat, respect selection");
        }

        internal static void Run()
        {
            var manager = (GameRulesetManager)FormatterServices.GetUninitializedObject(typeof(GameRulesetManager));
            var rules = (GameRuleset)FormatterServices.GetUninitializedObject(typeof(GameRuleset));
            var group = new RulesetGroupMinigames(true);
            AccessTools.Field(typeof(GameRuleset), "m_minigames").SetValue(rules, group);
            AccessTools.Field(typeof(GameRulesetManager), "m_activeRuleset").SetValue(manager, rules);
            var managerField = AccessTools.Field(typeof(GameManager), "m_rulesetManager");
            var previous = managerField.GetValue(null);
            var editing = AccessTools.Field(typeof(NativeLobby), "editingFriendGames");
            var save = AccessTools.Method(typeof(NativeLobby), "SaveRules");
            var game = (MinigameDefinition)FormatterServices.GetUninitializedObject(typeof(MinigameDefinition));
            GC.SuppressFinalize(game);
            game.minigameID = 1;
            var mod = (MinigameDefinition)FormatterServices.GetUninitializedObject(typeof(MinigameDefinition));
            GC.SuppressFinalize(mod);
            mod.isWorkshop = true;
            mod.publishedFileId = 2935876160UL;
            var enabled = group.GetEnabledMinigames();
            enabled[game.MinigameID] = enabled[mod.MinigameID] = false;
            try
            {
                managerField.SetValue(null, manager);
                Check(!NativeLobby.FriendEnabled(game) && !NativeLobby.FriendEnabled(mod), "Respect empty preset");
                editing.SetValue(null, true);
                Check(!(bool)save.Invoke(null, null), "No disk save in friend editor");
                NativeLobby.SetFriendGame(0, game.MinigameID);
                NativeLobby.SetFriendGame(0, mod.MinigameID);
                Check(NativeLobby.FriendEnabled(game) && NativeLobby.FriendEnabled(mod), "Enable both sources");
                NativeLobby.SetFriendGame(1, game.MinigameID);
                CheckDraw(game, mod);
                editing.SetValue(null, false);
                NativeLobby.SetFriendGame(0, game.MinigameID);
                Check(!NativeLobby.FriendEnabled(game) && NativeLobby.FriendEnabled(mod), "Keep only chosen game");
                Check(!game.GetIsActive() && !mod.GetIsActive() && !manager.RulesetDataChanged, "Preset unchanged");
                NativeLobby.Restore();
                Check((bool)save.Invoke(null, null) && !NativeLobby.FriendEnabled(mod), "No overrides across rooms");
            }
            finally
            {
                editing.SetValue(null, false);
                managerField.SetValue(null, previous);
            }
            System.Console.WriteLine("PASS 11-seat friend selection, empty preset, native draw, preload IDs, changed availability and reset");
        }
    }
}
