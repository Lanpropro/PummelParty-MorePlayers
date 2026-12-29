using System;
using System.Reflection;
using HarmonyLib;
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
        private static int MaxTeams => Math.Min(4, GameManager.GetGameTeamCount());
        private static TMP_Text teamText;
        private static bool initialized, changing;
        private static MapDetails oldMap;
        private static PartyGameMode oldMode;
        private static int oldTeamMode;
        private static ulong oldMapOption, oldTeamOption;

        internal static void Initialize(Lobby lobby, TMP_Text label)
        {
            oldMap = GameManager.CurMap;
            oldMode = GameManager.partyGameMode;
            oldTeamMode = GameManager.TeamMode;
            oldMapOption = GameManager.lobbyOptions[(int)LobbyOption.Map];
            oldTeamOption = GameManager.lobbyOptions[(int)LobbyOption.TeamMode];
            initialized = true;
            teamText = label;
            ulong map = NativeMap(lobby.GetLobbyOption(LobbyOption.Map));
            lobby.UIController.SetLobbyOption(LobbyOption.GameMode, (ulong)PartyGameMode.BoardGame);
            lobby.UIController.SetLobbyOption(LobbyOption.Map, map);
            lobby.UIController.SetLobbyOption(LobbyOption.TeamMode, 0);
            if (!NetSystem.IsServer) return;
            if (map != lobby.GetLobbyOption(LobbyOption.Map)) SetOption(lobby, LobbyOption.Map, map);
            if (lobby.GetLobbyOption(LobbyOption.TeamMode) != 0) SetOption(lobby, LobbyOption.TeamMode, 0);
        }

        internal static void Restore()
        {
            if (!initialized) return;
            GameManager.CurMap = oldMap;
            GameManager.partyGameMode = oldMode;
            GameManager.TeamMode = oldTeamMode;
            GameManager.lobbyOptions[(int)LobbyOption.Map] = oldMapOption;
            GameManager.lobbyOptions[(int)LobbyOption.TeamMode] = oldTeamOption;
            initialized = false;
            IncludeWorkshop = false;
            TeamCount = 0;
            teamText = null;
            oldMap = null;
        }

        private static ulong NativeMap(ulong id)
        {
            var maps = GameManager.GetMaps();
            return id < (ulong)maps.Length && !maps[id].isWorkshop ? id : 0;
        }

        // Keep the game's option values and Steam metadata canonical. Only the host chooses a team count.
        internal static void SyncGuest(Lobby lobby)
        {
            ulong map = NativeMap(lobby.GetLobbyOption(LobbyOption.Map));
            if (GameManager.CurMap != GameManager.GetMapAtIndex(map))
                lobby.UIController.SetLobbyOption(LobbyOption.Map, map);
            int count = 0;
            if (lobby.GetLobbyOption(LobbyOption.TeamMode) == 1)
            {
                count = 2;
                for (int i = 2; i < MaxTeams; i++)
                    if (GameManager.GetGameTeamAtIndex(i).GetTeamMemberCount() > 0) count = i + 1;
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
            // Original two arrows now cycle solo, 2, 3, 4, solo.
            int index = count == 0 ? 0 : count - 1;
            int next = (index + (right ? 1 : max - 1)) % max;
            return next == 0 ? 0 : next + 1;
        }

        internal static void Change(Lobby lobby, LobbyOptionTab tab, bool right)
        {
            if (tab.lobbyOption == LobbyOption.GameMode)
            {
                IncludeWorkshop = !IncludeWorkshop;
                NativeLobby.ShowMode(tab);
                return;
            }
            if (tab.lobbyOption == LobbyOption.Map)
            {
                var maps = GameManager.GetMaps();
                int index = (int)tab.curIndex;
                for (int i = 0; i < maps.Length; i++)
                {
                    index = (index + (right ? 1 : maps.Length - 1)) % maps.Length;
                    if (maps[index].isWorkshop) continue;
                    SetOption(lobby, LobbyOption.Map, (ulong)index);
                    return;
                }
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
            if (TeamCount > 0) teamText.text = TeamCount + " 队";
        }

        internal static bool CanStart(Lobby lobby)
        {
            if (GameManager.partyGameMode != PartyGameMode.BoardGame ||
                GameManager.CurMap == null || GameManager.CurMap.isWorkshop) return false;
            if (TeamCount == 0) return GameManager.PlayingSoloMode;
            if (!GameManager.PlayingTeamMode || TeamCount < 2 || TeamCount > MaxTeams ||
                GameManager.GetActiveGameTeamCount() != TeamCount) return false;
            int members = 0;
            for (int i = 0; i < TeamCount; ++i)
            {
                int count = GameManager.GetGameTeamAtIndex(i).GetTeamMemberCount();
                if (count == 0) return false;
                members += count;
            }
            return members == lobby.GetActiveCount();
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
