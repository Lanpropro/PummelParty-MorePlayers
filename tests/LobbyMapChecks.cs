using System;
using System.Runtime.Serialization;
using HarmonyLib;
using Steamworks;
using ZP.Net;
using Lobby = MultiplayerLobbyController;

namespace GameJam.MorePlayers
{
    internal static class LobbyMapChecks
    {
        private static void Check(bool result, string name)
        {
            if (!result) throw new Exception(name);
        }

        private static MapDetails Map(ulong id = 0)
        {
            var map = (MapDetails)FormatterServices.GetUninitializedObject(typeof(MapDetails));
            GC.SuppressFinalize(map);
            map.isWorkshop = id != 0;
            map.publishedFileId = id;
            return map;
        }

        internal static void Run()
        {
            var previous = GameManager.GetMaps();
            var selected = GameManager.CurMap;
            const ulong id = 5350012345UL;
            var workshop = Map(id);
            var lobby = (Lobby)FormatterServices.GetUninitializedObject(typeof(Lobby));
            GC.SuppressFinalize(lobby);
            var options = new NetArray<ulong>(8);
            AccessTools.Field(typeof(Lobby), "lobby_options").SetValue(lobby, options);
            var values = options.GetData();
            try
            {
                GameManager.SetMapData(new[] { Map(), Map(), workshop, Map(256), Map(id + 1) });
                Check(LobbyMaps.Initial(1) == 1 && LobbyMaps.Initial(id) == 0 && LobbyMaps.Initial(2) == 0,
                    "Saved workshop board or local workshop index was silently selected");
                Check(LobbyMaps.Next(1, true) == id && LobbyMaps.Next(id, false) == 1 &&
                    LobbyMaps.Next(id, true) == id + 1 && LobbyMaps.Next(id + 1, true) == 0 &&
                    LobbyMaps.Next(0, false) == id + 1, "Map arrows or invalid ID handling");
                values[(int)LobbyOption.Map] = id;
                GameManager.CurMap = GameManager.GetMapAtIndex(0);
                Check(!LobbyRules.GuestReady(lobby), "Wrong local board accepted");
                GameManager.SetMapData(new[] { Map(), Map(), Map(id + 1) });
                Check(ReferenceEquals(LobbyMaps.Resolve(id), null) && !LobbyRules.GuestReady(lobby),
                    "Missing board fell back to another map");
                var reordered = new MapDetails[259];
                for (int i = 0; i < reordered.Length; ++i) reordered[i] = Map(id + 1);
                reordered[0] = Map();
                reordered[258] = workshop;
                GameManager.SetMapData(reordered);
                Check(ReferenceEquals(LobbyMaps.Resolve(id), workshop) && LobbyMaps.Next(id, true) == 0 &&
                    LobbyMaps.Next(0, false) == id, "Local workshop ordering leaked into network option");
                const EItemState installed = EItemState.k_EItemStateInstalled | EItemState.k_EItemStateSubscribed;
                Check(LobbyMaps.Installed(installed) && !LobbyMaps.Installed(EItemState.k_EItemStateInstalled) &&
                    !LobbyMaps.Installed(installed | EItemState.k_EItemStateNeedsUpdate) &&
                    !LobbyMaps.Installed(installed | EItemState.k_EItemStateDownloading) &&
                    !LobbyMaps.Installed(installed | EItemState.k_EItemStateDownloadPending), "Workshop readiness");
                string expected = LobbyMaps.Settings(lobby, 25);
                Check(LobbyMaps.Difference(id, 25, expected, expected) == null &&
                    LobbyMaps.Difference(id, 25, expected, "") != null &&
                    LobbyMaps.Difference(id, 25, expected, LobbyMaps.Settings(lobby, 0)).Contains(id.ToString()) &&
                    LobbyMaps.Difference(id, 25, expected, LobbyMaps.Settings(lobby, 24)).Contains(id.ToString()),
                    "Missing, stale or incompatible board acknowledgement");
                CheckOption(lobby, values, LobbyOption.TurnCount, "PossibleTurnCounts", new int[6]);
                CheckOption(lobby, values, LobbyOption.WinningRelics, "PossibleWinningRelics", new int[9]);
                CheckOption(lobby, values, LobbyOption.MaxTurnLength, "PossibleTurnLengthsSeconds", new float[8]);
                Check(!LobbyRules.IsTurnOption(LobbyOption.MaxPlayers), "Unrelated lobby controls");
                CheckModes(lobby, values);
            }
            finally
            {
                GameManager.SetMapData(previous);
                GameManager.CurMap = selected;
            }
            System.Console.WriteLine("PASS board IDs, reordered or missing workshop maps, exact member acknowledgements and 23 rule choices");
        }

        private static void CheckModes(Lobby lobby, ulong[] values)
        {
            var mode = GameManager.partyGameMode;
            int count = GameManager.MinigameModeCount;
            var field = AccessTools.Field(typeof(GameManager), "PossibleMinigameCounts");
            var original = field.GetValue(null);
            try
            {
                var choices = new[] { 10, 15, 20, 25, 30 };
                var option = LobbyOption.MinigameCount;
                field.SetValue(null, choices);
                GameManager.partyGameMode = PartyGameMode.BoardGame;
                Check(LobbyRules.NextMode(true, true) == 1 && LobbyRules.NextMode(true, false) == 1 &&
                    LobbyRules.NextMode(false, true) == 1, "Host cannot select minigames only");
                string board = LobbyMaps.Settings(lobby, 25);
                values[(int)LobbyOption.GameMode] = (ulong)PartyGameMode.MinigamesOnly;
                Check(!LobbyRules.ModeReady(lobby), "Stale board mode accepted");
                GameManager.partyGameMode = PartyGameMode.MinigamesOnly;
                GameManager.CurMap = null;
                Check(LobbyRules.NextMode(true, true) == 0 && LobbyRules.NextMode(true, false) == 0 &&
                    LobbyRules.NextMode(false, true) == 2, "Mode arrows");
                CheckOption(lobby, values, option, "PossibleMinigameCounts", choices);
                for (int i = 0; i < choices.Length; i++)
                {
                    values[(int)option] = (ulong)i;
                    GameManager.MinigameModeCount = choices[i];
                    string games = LobbyMaps.Settings(lobby, 0);
                    Check(games != board && games == LobbyMaps.Settings(lobby, 25) &&
                        LobbyMaps.Acknowledge(0, 1, games, board) == "pending" &&
                        LobbyRules.GuestReady(lobby), "Pure mode should ignore missing board and board revision");
                    GameManager.MinigameModeCount++;
                    Check(!LobbyRules.GuestReady(lobby), "Stale minigame count accepted");
                }
                values[(int)option] = 5;
                Check(!LobbyRules.GuestReady(lobby), "Invalid minigame count accepted");
                System.Console.WriteLine("PASS minigames only, host arrows, all 5 counts, stale setting rejection and no map requirement");
            }
            finally
            {
                GameManager.partyGameMode = mode;
                GameManager.MinigameModeCount = count;
                field.SetValue(null, original);
            }
        }

        private static void CheckOption(Lobby lobby, ulong[] values, LobbyOption option, string name, Array choices)
        {
            // The console fixture omits GameManager's Unity-dependent static constructor.
            var field = AccessTools.Field(typeof(GameManager), name);
            var original = field.GetValue(null);
            try
            {
                field.SetValue(null, choices);
                string before = LobbyMaps.Settings(lobby, 25);
                Check(LobbyRules.IsTurnOption(option), "Missing turn control " + option);
                for (ulong i = 0; i < (ulong)choices.Length; i++)
                {
                    ulong next = LobbyRules.NextChoice(option, i, true);
                    Check(next == (i + 1) % (ulong)choices.Length &&
                        LobbyRules.NextChoice(option, next, false) == i, "Turn option wrap " + option);
                }
                values[(int)option] = 1;
                Check(LobbyMaps.Settings(lobby, 25) != before, "Old acknowledgement accepted for " + option);
                values[(int)option] = 0;
            }
            finally { field.SetValue(null, original); }
        }
    }
}
