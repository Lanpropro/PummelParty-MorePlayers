using System.Linq;
using System.Collections.Generic;
using Steamworks;
using UnityEngine;
using ZP.Net;

namespace GameJam.MorePlayers
{
    // Exchange only installed, loaded workshop minigames with members of this room.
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

        // Split large libraries. Each fragment carries the same snapshot tag so a partial
        // Steam update cannot accidentally confirm an item from a previous report.
        private const int PageSize = 900;
        internal static void Publish(string report, System.Action<string, string> write)
        {
            string tag = System.Guid.NewGuid().ToString("N");
            int count = (report.Length + PageSize - 1) / PageSize;
            for (int i = 0; i < count; ++i)
            {
                int start = i * PageSize;
                write(Key + i, tag + report.Substring(start, System.Math.Min(PageSize, report.Length - start)));
            }
            write(Key, tag + "/" + report.Length);
        }

        internal static string Read(System.Func<string, string> read)
        {
            string header = read(Key);
            if (string.IsNullOrEmpty(header) || header.Length < 34 || header[32] != '/' ||
                !int.TryParse(header.Substring(33), out int length) || length < 1 || length > 512 * PageSize) return null;
            int count = (length + PageSize - 1) / PageSize;
            string tag = header.Substring(0, 32);
            var report = new System.Text.StringBuilder();
            for (int i = 0; i < count; ++i)
            {
                string part = read(Key + i);
                if (string.IsNullOrEmpty(part) || !part.StartsWith(tag, System.StringComparison.Ordinal) ||
                    part.Length != 32 + System.Math.Min(PageSize, length - i * PageSize)) return null;
                report.Append(part.Substring(32));
            }
            return report.ToString();
        }

        internal static void Intersect(HashSet<ulong> games, Dictionary<ulong, uint> local, string report)
        {
            if (string.IsNullOrEmpty(report)) games.Clear();
            else
            {
                var verified = new HashSet<string>(report.Split(new[] { ',' }));
                games.RemoveWhere(id => !local.TryGetValue(id, out uint stamp) || stamp == 0 ||
                    !verified.Contains($"{id}/{stamp}"));
            }
        }

        internal static uint Revision(ulong id)
        {
            var file = new PublishedFileId_t(id);
            if (!LobbyMaps.Installed((EItemState)SteamUGC.GetItemState(file)) ||
                !SteamUGC.GetItemInstallInfo(file, out _, out _, 512u, out uint stamp) || stamp == 0) return 0;
            var item = WorkshopModInstaller.Instance.GetItemById(id);
            return item != null && item.installed &&
                (item.details.m_rtimeUpdated == 0 || item.details.m_rtimeUpdated == stamp) ? stamp : 0;
        }

        // Freeze the verified set at countdown. Steam leaves the lobby during board load.
        internal static void Refresh(bool force = false)
        {
            if (Plugin.BoardTest || Plugin.HostPending || GameManager.CurrentLobby == 0 ||
                (!force && Time.realtimeSinceStartup < nextScan)) return;
            nextScan = Time.realtimeSinceStartup + 1f;
            var room = (CSteamID)GameManager.CurrentLobby;
            available.Clear();
            var local = new Dictionary<ulong, uint>();
            foreach (var game in GameManager.GetMinigameList())
            {
                if (game == null || !game.enabled || !game.IsWorkshopNotInternal) continue;
                uint stamp = Revision(game.MinigameID);
                if (stamp == 0) continue;
                local[game.MinigameID] = stamp;
                available.Add(game.MinigameID);
            }

            if (!NetSystem.IsServer)
            {
                string report = string.Join(",", available.OrderBy(id => id).Select(id => $"{id}/{local[id]}"));
                if (published != report)
                {
                    Publish(report, (key, value) => SteamMatchmaking.SetLobbyMemberData(room, key, value));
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
                if (member != self) Intersect(available, local, Read(key => SteamMatchmaking.GetLobbyMemberData(room, member, key)));
            }
        }
    }
}
