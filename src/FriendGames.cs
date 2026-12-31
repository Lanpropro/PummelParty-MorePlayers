using System.Linq;
using System.Collections.Generic;
using Steamworks;
using UnityEngine;
using ZP.Net;

namespace GameJam.MorePlayers
{
    // Only advertise reviewed games loaded by this build, never the full subscription list.
    internal static class FriendGames
    {
        private const string Key = "GJMinigames";
        private static readonly HashSet<ulong> available = new HashSet<ulong>();
        private static string published;
        private static float nextScan;

        internal static void Reset()
        {
            published = null;
            nextScan = 0f;
            available.Clear();
        }

        internal static bool Allowed(MinigameDefinition game) =>
            !game.IsWorkshopNotInternal || available.Contains(game.MinigameID);

        internal static string Token(ulong id) => $"{id}/{MinigameEntry.WorkshopVersion(id)}";

        internal static void Intersect(HashSet<ulong> games, string report)
        {
            if (string.IsNullOrEmpty(report)) games.Clear();
            else
            {
                var verified = new HashSet<string>(report.Split(new[] { ',' }));
                games.RemoveWhere(id => MinigameEntry.WorkshopVersion(id) == 0 || !verified.Contains(Token(id)));
            }
        }

        private static bool Installed(ulong id)
        {
            uint expected = MinigameEntry.WorkshopVersion(id);
            if (expected == 0 || !LobbyMaps.Installed((EItemState)SteamUGC.GetItemState(new PublishedFileId_t(id))) ||
                !MinigameEntry.InstalledRevision(id)) return false;
            var item = WorkshopModInstaller.Instance.GetItemById(id);
            return item != null && item.installed && item.details.m_rtimeUpdated == expected;
        }

        // Freeze the verified set at countdown. Steam leaves the lobby during board load.
        internal static void Refresh(bool force = false)
        {
            if (Plugin.BoardTest || Plugin.HostPending || GameManager.CurrentLobby == 0 ||
                (!force && Time.realtimeSinceStartup < nextScan)) return;
            nextScan = Time.realtimeSinceStartup + 1f;
            var room = (CSteamID)GameManager.CurrentLobby;
            available.Clear();
            foreach (var game in GameManager.GetMinigameList())
                if (game != null && game.enabled && game.IsWorkshopNotInternal && Installed(game.MinigameID))
                    available.Add(game.MinigameID);

            if (!NetSystem.IsServer)
            {
                string report = string.Join(",", available.Select(Token));
                if (published != report)
                {
                    SteamMatchmaking.SetLobbyMemberData(room, Key, report.Length == 0 ? "-" : report);
                    published = report;
                }
                return;
            }

            int count = SteamMatchmaking.GetNumLobbyMembers(room);
            if (count != NetSystem.PlayerCount) available.Clear();
            var self = SteamUser.GetSteamID();
            for (int i = 0; i < count && available.Count > 0; ++i)
            {
                var member = SteamMatchmaking.GetLobbyMemberByIndex(room, i);
                if (member != self) Intersect(available, SteamMatchmaking.GetLobbyMemberData(room, member, Key));
            }
        }
    }
}
