using System;
using System.Reflection;
using HarmonyLib;
using Steamworks;
using TMPro;
using ZP.Net;
using Lobby = MultiplayerLobbyController;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class LobbyRules
    {
        internal static int TeamCount { get; private set; }
        internal static bool IncludeWorkshop { get; private set; }
        internal static bool DuoMode { get; private set; }

        internal static void ResetMode()
        {
            IncludeWorkshop = DuoMode = false;
        }

        private static int MaxTeams => Math.Min(8, GameManager.GetGameTeamCount());
        private static readonly LobbyOption[] TurnOptions =
            { LobbyOption.TurnCount, LobbyOption.WinningRelics, LobbyOption.MaxTurnLength };
        private static TMP_Text teamText;
        private static bool initialized, changing;
        private static MapDetails oldMap;
        private static PartyGameMode oldMode;
        private static int oldTeamMode;
        private static ulong[] oldOptions;
        private static int oldTurns, oldRelics;
        private static float oldLength;

        internal static void Initialize(Lobby lobby, TMP_Text label)
        {
            oldMap = GameManager.CurMap;
            oldMode = GameManager.partyGameMode;
            oldTeamMode = GameManager.TeamMode;
            oldOptions = (ulong[])GameManager.lobbyOptions.Clone();
            oldTurns = GameManager.TurnCount;
            oldRelics = GameManager.WinningRelics;
            oldLength = GameManager.TurnLength;
            initialized = true;
            teamText = label;
            LobbyMaps.Reset();
            lobby.UIController.SetLobbyOption(LobbyOption.GameMode, (ulong)PartyGameMode.BoardGame);
            SyncTurns(lobby, true);
            ulong requested = lobby.GetLobbyOption(LobbyOption.Map);
            ulong map = NetSystem.IsServer ? LobbyMaps.Initial(requested) : requested;
            if (map != requested) SetOption(lobby, LobbyOption.Map, map);
            else LobbyMaps.Apply(lobby, map);
            lobby.UIController.SetLobbyOption(LobbyOption.TeamMode, 0);
            if (!NetSystem.IsServer) return;
            if (lobby.GetLobbyOption(LobbyOption.TeamMode) != 0) SetOption(lobby, LobbyOption.TeamMode, 0);
        }

        internal static void Restore()
        {
            if (!initialized) return;
            GameManager.CurMap = oldMap;
            GameManager.partyGameMode = oldMode;
            GameManager.TeamMode = oldTeamMode;
            GameManager.TurnCount = oldTurns;
            GameManager.WinningRelics = oldRelics;
            GameManager.TurnLength = oldLength;
            GameManager.lobbyOptions[(int)LobbyOption.Map] = oldOptions[(int)LobbyOption.Map];
            GameManager.lobbyOptions[(int)LobbyOption.TeamMode] = oldOptions[(int)LobbyOption.TeamMode];
            foreach (var option in TurnOptions) GameManager.lobbyOptions[(int)option] = oldOptions[(int)option];
            oldOptions = null;
            LobbyMaps.Reset();
            FriendGames.Reset();
            initialized = false;
            ResetMode();
            TeamCount = 0;
            teamText = null;
            oldMap = null;
        }

        internal static bool IsTurnOption(LobbyOption option) => Array.IndexOf(TurnOptions, option) >= 0;

        internal static int ChoiceCount(LobbyOption option)
        {
            switch (option)
            {
                case LobbyOption.TurnCount: return GameManager.PossibleTurnCounts.Length;
                case LobbyOption.WinningRelics: return GameManager.PossibleWinningRelics.Length;
                case LobbyOption.MaxTurnLength: return GameManager.PossibleTurnLengthsSeconds.Length;
                default: return 0;
            }
        }

        internal static ulong NextChoice(LobbyOption option, ulong index, bool right)
        {
            ulong count = (ulong)ChoiceCount(option);
            return (index + (right ? 1 : count - 1)) % count;
        }

        private static void SyncTurns(Lobby lobby, bool force)
        {
            foreach (var option in TurnOptions)
            {
                int index = (int)option;
                ulong value = lobby.GetLobbyOption(option);
                if (value >= (ulong)ChoiceCount(option))
                {
                    if (NetSystem.IsServer) SetOption(lobby, option, GameManager.LobbyOptionsDefaults[index]);
                    continue;
                }
                if (!force && GameManager.lobbyOptions[index] == value) continue;
                lobby.UIController.SetLobbyOption(option, value);
                GameManager.lobbyOptions[index] = value;
            }
        }

        internal static void Tick(Lobby lobby)
        {
            if (!NetSystem.IsServer) SyncGuest(lobby);
            LobbyMaps.Tick(lobby);
            if (!NetSystem.IsServer) FriendGames.Refresh();
        }

        internal static bool GuestReady(Lobby lobby)
        {
            var map = LobbyMaps.Resolve(lobby.GetLobbyOption(LobbyOption.Map));
            return !ReferenceEquals(map, null) && ReferenceEquals(map, GameManager.CurMap) &&
                (!map.IsWorkshopNotInternal || LobbyMaps.Ready(lobby));
        }

        // Keep the game's option values and Steam metadata canonical. Only the host chooses a team count.
        internal static void SyncGuest(Lobby lobby)
        {
            if (!initialized) return;
            SyncTurns(lobby, false);
            ulong map = lobby.GetLobbyOption(LobbyOption.Map);
            if (GameManager.lobbyOptions[(int)LobbyOption.Map] != map ||
                !ReferenceEquals(GameManager.CurMap, LobbyMaps.Resolve(map)))
                LobbyMaps.Apply(lobby, map);
            GameManager.lobbyOptions[(int)LobbyOption.TeamMode] = lobby.GetLobbyOption(LobbyOption.TeamMode);
            int count = 0;
            if (lobby.GetLobbyOption(LobbyOption.TeamMode) == 1)
            {
                // Team mode is a bool on the wire. Empty teams still need to remain selectable.
                string teams = SteamMatchmaking.GetLobbyData((CSteamID)GameManager.CurrentLobby, "GJTeams");
                if (!int.TryParse(teams, out count) || count < 2 || count > MaxTeams)
                {
                    count = 2;
                    for (int i = 2; i < MaxTeams; i++)
                        if (GameManager.GetGameTeamAtIndex(i).GetTeamMemberCount() > 0) count = i + 1;
                }
            }
            if (TeamCount == count) return;
            TeamCount = count;
            lobby.UIController.SetLobbyOption(LobbyOption.TeamMode, count == 0 ? 0UL : 1UL);
            if (count > 0) teamText.text = count + " 队";
        }

        internal static bool AllowOption(MethodBase method) =>
            changing && method.DeclaringType == typeof(Lobby) && method.Name == nameof(Lobby.SetLobbyOption);

        private static void SetOption(Lobby lobby, LobbyOption option, ulong value)
        {
            changing = true;
            try { lobby.SetLobbyOption(option, value); }
            finally { changing = false; }
        }

        internal static int NextTeamCount(int count, bool right, int max)
        {
            // The original two arrows cycle solo, 2 .. max, solo.
            int index = count == 0 ? 0 : count - 1;
            int next = (index + (right ? 1 : max - 1)) % max;
            return next == 0 ? 0 : next + 1;
        }

        internal static void Change(Lobby lobby, LobbyOptionTab tab, bool right)
        {
            if (tab.lobbyOption == LobbyOption.GameMode)
            {
                if (NetSystem.PlayerCount != 1) return;
                int mode = IncludeWorkshop ? 1 : DuoMode ? 2 : 0;
                mode = (mode + (right ? 1 : 2)) % 3;
                IncludeWorkshop = mode == 1;
                DuoMode = mode == 2;
                NativeLobby.ShowMode(tab);
                lobby.UpdateAddAIButton();
                return;
            }
            if (IsTurnOption(tab.lobbyOption))
            {
                SetOption(lobby, tab.lobbyOption, NextChoice(tab.lobbyOption, tab.curIndex, right));
                LobbyMaps.Tick(lobby, true);
                return;
            }
            if (tab.lobbyOption == LobbyOption.Map)
            {
                SetOption(lobby, LobbyOption.Map, LobbyMaps.Next(lobby.GetLobbyOption(LobbyOption.Map), right));
                LobbyMaps.Tick(lobby, true);
                return;
            }
            if (tab.lobbyOption != LobbyOption.TeamMode || MaxTeams < 2) return;
            TeamCount = NextTeamCount(TeamCount, right, MaxTeams);
            if (TeamCount > 0)
            {
                int order = 0;
                for (short s = 0; s < Plugin.Seats; s++)
                    if (lobby.SlotStatus(s)) lobby.SetSlotTeam(s, GameManager.GetGameTeamAtIndex(order++ % TeamCount).TeamID);
            }
            SetOption(lobby, LobbyOption.TeamMode, TeamCount == 0 ? 0UL : 1UL);
            SteamMatchmaking.SetLobbyData((CSteamID)GameManager.CurrentLobby, "GJTeams", TeamCount.ToString());
            if (TeamCount > 0) teamText.text = TeamCount + " 队";
            LobbyMaps.Tick(lobby, true);
        }

        internal static bool CanStart(Lobby lobby)
        {
            if (GameManager.partyGameMode != PartyGameMode.BoardGame ||
                !LobbyMaps.Ready(lobby)) return false;
            if (TeamCount == 0) return !DuoMode && GameManager.PlayingSoloMode;
            if (!GameManager.PlayingTeamMode || TeamCount < 2 || TeamCount > MaxTeams ||
                GameManager.GetActiveGameTeamCount() != TeamCount) return false;
            int members = 0;
            bool hasPair = false;
            for (int i = 0; i < TeamCount; ++i)
            {
                int count = GameManager.GetGameTeamAtIndex(i).GetTeamMemberCount();
                if (count == 0) return false;
                hasPair |= count == 2;
                members += count;
            }
            return members == lobby.GetActiveCount() && (!DuoMode || hasPair);
        }

        internal static void RefreshTeam(UIMultiplayerLobbySlot slot, Lobby lobby, int index)
        {
            if (!lobby.SlotStatus(index)) return;
            bool canChange = TeamCount >= 2 && !Plugin.BoardTest && !Plugin.Closing && !Plugin.HostPending &&
                lobby.SlotOwner(index) == NetSystem.MyPlayer.UserID && !Plugin.Ready(lobby, index);
            var bar = slot.teamSelectTabBar;
            if (canChange && bar.playerID != 0)
            {
                bar.playerID = 0;
                bar.OnXInputChanged();
            }
            if (bar.interactable != canChange) bar.SetInteractable(canChange);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIMultiplayerLobbySlot), "GetNextTeam")]
        private static bool ChangeTeam(UIMultiplayerLobbySlot __instance, bool right, ref int ___m_currentUITeamIndex)
        {
            if (!Plugin.Active) return true;
            if (TeamCount >= 2 && !Plugin.BoardTest && !Plugin.Closing && !Plugin.HostPending)
            {
                ___m_currentUITeamIndex = (___m_currentUITeamIndex + (right ? 1 : TeamCount - 1)) % TeamCount;
                __instance.UpdateTeam();
            }
            return false;
        }

        // Only assign the newly occupied slot. Never rebalance players the host already moved.
        [HarmonyPrefix, HarmonyPatch(typeof(Lobby), "CreatePlayer")]
        private static void FindSeat(Lobby __instance, short slot_index, out short __state)
        {
            __state = -1;
            if (!Plugin.Active || TeamCount < 2 || !NetSystem.IsServer || Plugin.BoardTest || Plugin.Closing) return;
            for (short i = 0; i < Plugin.Seats; i++)
                if ((slot_index == -1 || slot_index == i) && !__instance.SlotStatus(i))
                {
                    __state = i;
                    break;
                }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Lobby), "CreatePlayer")]
        private static void AssignTeam(Lobby __instance, short __state)
        {
            if (__state < 0 || !__instance.SlotStatus(__state)) return;
            var player = GameManager.GetPlayerWithID(__state);
            int least = int.MaxValue;
            GameTeam target = null;
            for (int i = 0; i < TeamCount; i++)
            {
                var team = GameManager.GetGameTeamAtIndex(i);
                int size = team.GetTeamMemberCount() - (team.IsInTeam(player) ? 1 : 0);
                if (size >= least) continue;
                least = size;
                target = team;
            }
            if (target == null || target.IsInTeam(player)) return;
            __instance.SetSlotTeam(__state, target.TeamID);
            __instance.UpdatePlayers();
        }
    }
}
