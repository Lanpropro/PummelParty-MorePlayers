using System;
using System.Reflection;
using HarmonyLib;
using Steamworks;
using TMPro;
using UnityEngine;
using ZP.Net;
using Lobby = MultiplayerLobbyController;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class LobbyMaps
    {
        private const string Key = "GJBoard";
        private static readonly FieldInfo Description = AccessTools.Field(typeof(UIController), "m_mapDescriptionTxt");
        private static readonly FieldInfo Tabs = AccessTools.Field(typeof(UIController), "lobbyOptionTabs");
        private static string published, message;
        private static float nextCheck;

        internal static void Reset()
        {
            published = message = null;
            nextCheck = 0;
        }

        // The original remote ruleset requests every missing enabled workshop minigame
        // while joining. Only already-installed matching workshop games may be drawn.
        [HarmonyPrefix, HarmonyPatch(typeof(WorkshopModInstaller), "AddTempActiveItem")]
        internal static bool PermitTemporaryDownload(bool priority) =>
            !Plugin.Active || NetSystem.IsServer || !priority;

        // GameManager.GetMapWithID uses indices through 256, then Steam published IDs.
        // The native tab converts a workshop ID back into a local index before rendering it.
        [HarmonyPrefix, HarmonyPatch(typeof(LobbyOptionTab), "SetMap")]
        private static bool KeepMapId(LobbyOptionTab __instance, ulong id)
        {
            if (!Plugin.Active) return true;
            __instance.curIndex = id;
            return false;
        }

        internal static MapDetails Resolve(ulong id)
        {
            var map = GameManager.GetMapWithID(id);
            if (ReferenceEquals(map, null) || map.isWorkshop != (id > 256)) return null;
            return map;
        }

        internal static ulong Initial(ulong id) => id <= 256 && !ReferenceEquals(Resolve(id), null) ? id : 0;

        internal static ulong Next(ulong id, bool right)
        {
            var maps = GameManager.GetMaps();
            int index = (int)GameManager.GetMapIndex(id);
            for (int i = 0; i < maps.Length; i++)
            {
                index = (index + (right ? 1 : maps.Length - 1)) % maps.Length;
                var map = maps[index];
                if (ReferenceEquals(map, null)) continue;
                if (!map.isWorkshop && index <= 256) return (ulong)index;
                if (map.isWorkshop && map.publishedFileId > 256) return map.publishedFileId;
            }
            return id;
        }

        internal static void Apply(Lobby lobby, ulong id)
        {
            GameManager.lobbyOptions[(int)LobbyOption.Map] = id;
            var ui = lobby.UIController;
            if (!ReferenceEquals(Resolve(id), null)) ui.SetLobbyOption(LobbyOption.Map, id);
            else
            {
                // SetLobbyOption(Map) would request a temporary download or substitute map 0.
                GameManager.CurMap = null;
                ui.SetLobbyOption(LobbyOption.GameMode, (ulong)GameManager.partyGameMode);
                NativeLobby.RefreshMode();
                ((LobbyOptionTab[])Tabs.GetValue(ui))[(int)LobbyOption.Map].SetOption(id);
                ui.mapLoadingSpinner.SetActive(false);
            }
            nextCheck = 0;
            message = null;
        }

        internal static bool Installed(EItemState state)
        {
            const EItemState required = EItemState.k_EItemStateSubscribed | EItemState.k_EItemStateInstalled;
            const EItemState busy = EItemState.k_EItemStateNeedsUpdate |
                EItemState.k_EItemStateDownloadPending | EItemState.k_EItemStateDownloading;
            return (state & required) == required && (state & busy) == 0;
        }

        private static uint Revision(MapDetails map)
        {
            if (ReferenceEquals(map, null)) return 0;
            if (!map.IsWorkshopNotInternal) return 1;
            var file = new PublishedFileId_t(map.publishedFileId);
            if (!Installed((EItemState)SteamUGC.GetItemState(file)) ||
                !SteamUGC.GetItemInstallInfo(file, out _, out _, 512u, out uint stamp)) return 0;
            var item = WorkshopModInstaller.Instance.GetItemById(map.publishedFileId);
            // The native installer does not clear "installing" after setting "installed".
            if (item == null || !item.installed ||
                (item.details.m_rtimeUpdated != 0 && item.details.m_rtimeUpdated != stamp)) return 0;
            return stamp;
        }

        // SetLobbyMemberData is per Steam account. Acknowledgements must match the current
        // map revision AND settings, so a previous ready flag cannot approve a different map.
        internal static string Settings(Lobby lobby, uint revision) =>
            lobby.GetLobbyOption(LobbyOption.GameMode) == (ulong)PartyGameMode.MinigamesOnly
            ? $"mini/{LobbyRules.TeamCount}/{lobby.GetLobbyOption(LobbyOption.MinigameCount)}" :
            $"{lobby.GetLobbyOption(LobbyOption.Map)}/{revision}/{LobbyRules.TeamCount}/" +
            $"{lobby.GetLobbyOption(LobbyOption.TurnCount)}/{lobby.GetLobbyOption(LobbyOption.WinningRelics)}/" +
            $"{lobby.GetLobbyOption(LobbyOption.MaxTurnLength)}";

        internal static string Difference(ulong id, uint revision, string expected, string actual)
        {
            if (actual == expected) return null;
            if (expected.StartsWith("mini/", StringComparison.Ordinal)) return "正在等待玩家确认纯小游戏模式和局数…";
            if (id > 256 && !string.IsNullOrEmpty(actual) && actual.StartsWith(id + "/", StringComparison.Ordinal))
            {
                if (actual.StartsWith(id + "/0/", StringComparison.Ordinal))
                    return $"有玩家缺少工坊棋盘 #{id} 或尚未更新，请安装同版后重新进房。";
                if (!actual.StartsWith(id + "/" + revision + "/", StringComparison.Ordinal))
                    return $"工坊棋盘 #{id} 版本不一致，请全员更新后重新进房。";
            }
            return "正在等待玩家确认棋盘和回合设置…";
        }

        internal static string Acknowledge(ulong id, uint revision, string expected, string owner)
        {
            if (expected == owner || revision == 0) return expected;
            // Publish mismatched revisions to explain why the selected map is blocked.
            return id > 256 && !string.IsNullOrEmpty(owner) && owner.StartsWith(id + "/", StringComparison.Ordinal) &&
                !owner.StartsWith(id + "/" + revision + "/", StringComparison.Ordinal) ? expected : "pending";
        }

        private static string Check(Lobby lobby, bool publish)
        {
            if (!LobbyRules.ModeReady(lobby)) return "正在同步游戏模式和局数…";
            ulong id = LobbyRules.MinigamesOnly ? 0 : lobby.GetLobbyOption(LobbyOption.Map);
            uint revision = 1;
            if (!LobbyRules.MinigamesOnly)
            {
                var map = Resolve(id);
                revision = ReferenceEquals(GameManager.CurMap, map) ? Revision(map) : 0;
            }
            var room = (CSteamID)GameManager.CurrentLobby;
            string expected = Settings(lobby, revision);
            // A guest can receive lobby options before the owner's Steam metadata.
            // Only acknowledge a playable map after the owner has confirmed these settings.
            string owner = NetSystem.IsServer ? expected :
                SteamMatchmaking.GetLobbyMemberData(room, SteamMatchmaking.GetLobbyOwner(room), Key);
            string acknowledgement = Acknowledge(id, revision, expected, owner);
            if (publish && published != acknowledgement)
            {
                SteamMatchmaking.SetLobbyMemberData(room, Key, acknowledgement);
                published = acknowledgement;
            }
            if (revision == 0) return $"本机未加载棋盘 #{id}，请确认已订阅、安装并更新，重新进房或选择其他棋盘。";
            if (!NetSystem.IsServer)
                return Difference(id, revision, expected, owner);

            int count = SteamMatchmaking.GetNumLobbyMembers(room);
            if (count != NetSystem.PlayerCount) return "正在等待好友完成连接…";
            var self = SteamUser.GetSteamID();
            for (int i = 0; i < count; i++)
            {
                var peer = SteamMatchmaking.GetLobbyMemberByIndex(room, i);
                if (peer == self) continue;
                string issue = Difference(id, revision, expected, SteamMatchmaking.GetLobbyMemberData(room, peer, Key));
                if (issue != null) return issue;
            }
            return null;
        }

        internal static bool Ready(Lobby lobby) => GameManager.CurrentLobby != 0 && Check(lobby, false) == null;

        internal static void Tick(Lobby lobby, bool force = false)
        {
            if (Plugin.HostPending || GameManager.CurrentLobby == 0) return;
            float now = Time.realtimeSinceStartup;
            if (!force && now < nextCheck) return;
            string issue = Check(lobby, true);
            nextCheck = now + .4f;
            if (!force && issue == message) return;
            if (issue != null) ((TMP_Text)Description.GetValue(lobby.UIController)).text = issue;
            else if (message != null)
            {
                if (LobbyRules.MinigamesOnly)
                {
                    lobby.UIController.SetLobbyOption(LobbyOption.GameMode, (ulong)PartyGameMode.MinigamesOnly);
                    NativeLobby.RefreshMode();
                }
                else lobby.UIController.SetLobbyOption(LobbyOption.Map, lobby.GetLobbyOption(LobbyOption.Map));
            }
            message = issue;
            lobby.UpdateAddAIButton();
        }
    }
}
