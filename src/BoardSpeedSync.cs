using System.Collections.Generic;
using HarmonyLib;
using Lidgren.Network;
using UnityEngine;
using ZP.Net;

namespace GameJam.MorePlayers
{
    // The game leaves the Steam lobby at board load. Keep the game's approved
    // connections for both direct and relayed play, on a separate ordered channel.
    [HarmonyPatch]
    internal static class BoardSpeedSync
    {
        internal const int Channel = 31;
        // Even, unused leading byte: a late packet outside the match must never
        // enter the game's snapshot decoder, which uses the low bit as a flag.
        internal const uint Tag = 0x315350F0;
        internal enum Kind : byte { Offer, Ack, Commit }
        private const float Timeout = 6f;
        private const float Refresh = 1f;
        private static readonly List<NetConnection> peers = new List<NetConnection>();
        private static readonly HashSet<NetConnection> waiting = new HashSet<NetConnection>();
        private static int requested, committed;
        private static uint ticket;
        private static float expiry, refreshAt, offerDeadline, retryAt;
        private static string lastIssue;
        internal static bool Pending => Plugin.FriendsMatch && NetSystem.IsServer && HostSpeed.Index > 0 &&
            committed != HostSpeed.Index;
        internal static int Confirmed => peers.Count - waiting.Count;

        internal static bool IsOurs(NetIncomingMessage message) =>
            message.DeliveryMethod == NetDeliveryMethod.ReliableOrdered && message.SequenceChannel == Channel &&
            message.Position == 0 && message.LengthBits == 80 && message.PeekUInt32() == Tag;

        private static bool Send(NetConnection peer, Kind kind, int rate)
        {
            if (peer.Status != NetConnectionStatus.Connected) return false;
            var message = peer.Peer.CreateMessage(10);
            message.Write(Tag);
            message.Write(ticket);
            message.Write((byte)kind);
            message.Write((byte)rate);
            var result = peer.SendMessage(message, NetDeliveryMethod.ReliableOrdered, Channel);
            if (result != NetSendResult.Sent && result != NetSendResult.Queued) return false;
            // Both game peers have AutoFlushSendQueue disabled. This also runs after the native send tick.
            peer.Peer.FlushSendQueue();
            return true;
        }

        private static bool Broadcast(Kind kind, int rate)
        {
            bool sent = true;
            foreach (var peer in peers) sent &= Send(peer, kind, rate);
            return sent;
        }

        private static bool Read(NetIncomingMessage message, out uint id, out Kind kind, out int rate)
        {
            message.ReadUInt32();
            id = message.ReadUInt32();
            kind = (Kind)message.ReadByte();
            rate = message.ReadByte();
            return rate < HostSpeed.Count;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(NetGameClient), "ReadMessage")]
        private static bool FromHost(NetIncomingMessage inc, NetClient ___net_client)
        {
            if (!Plugin.BoardTest || !Plugin.FriendsMatch || !IsOurs(inc)) return true;
            var peer = inc.SenderConnection;
            if (!NetSystem.IsConnected || NetSystem.IsServer || peer == null ||
                peer != ___net_client?.ServerConnection || peer.Status != NetConnectionStatus.Connected ||
                !Read(inc, out uint id, out Kind kind, out int rate)) return false;
            float now = Time.unscaledTime;
            if (kind == Kind.Offer)
            {
                ticket = id;
                requested = rate;
                offerDeadline = now + Timeout;
                if (rate != committed) committed = 0;
                if (rate > 0 && !Send(peer, Kind.Ack, rate)) Reset();
            }
            else if (kind == Kind.Commit && id == ticket && rate == requested && now < offerDeadline)
            {
                committed = rate;
                expiry = now + Timeout;
                offerDeadline = 0;
            }
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(NetGameServer), "ReadMessage")]
        private static bool FromGuest(NetIncomingMessage inc)
        {
            if (!Plugin.BoardTest || !Plugin.FriendsMatch || !IsOurs(inc)) return true;
            // Only an invited connection can acknowledge, and only once per offer.
            if (NetSystem.IsServer && Read(inc, out uint id, out Kind kind, out int rate) &&
                kind == Kind.Ack && id == ticket && rate == requested)
                waiting.Remove(inc.SenderConnection);
            return false;
        }

        private static bool Roster()
        {
            int count = NetSystem.PlayerCount - 1;
            // Count game participants, not pending or stale transport connections.
            if (count < 1 || count >= Plugin.Seats || NetGameServer.NetServer == null ||
                NetSystem.UserCount != NetSystem.PlayerCount ||
                (peers.Count != 0 && peers.Count != count)) return false;
            bool capture = peers.Count == 0;
            for (int i = 0; i < count; ++i)
            {
                var player = NetSystem.GetPlayerAtIndex(i + 1);
                var peer = player?.Connection;
                if (peer == null || peer.Peer != NetGameServer.NetServer ||
                    peer.Status != NetConnectionStatus.Connected || player.Observer ||
                    (capture ? peers.Contains(peer) : peers[i] != peer)) return false;
                if (capture) peers.Add(peer);
            }
            return true;
        }

        // Publish settings only. Each machine checks the actual input/animation
        // phase locally, even if its board is a few frames behind the host.
        internal static bool Tick(ref int index)
        {
            float now = Time.unscaledTime;
            if (!NetSystem.IsServer)
            {
                index = NetSystem.IsConnected && now < expiry ? committed : 0;
                return index > 0;
            }
            if (index == 0)
            {
                if (requested != 0 || retryAt != 0) Reset();
                return false;
            }
            if (now < retryAt) return false;
            if (!NetSystem.IsConnected || !Roster())
                return Retry(now, $"roster, players={NetSystem.PlayerCount}, connections={NetGameServer.NetServer?.ConnectionsCount}");
            if (requested == index && now >= expiry)
                return Retry(now, $"timeout, confirmed={Confirmed}/{peers.Count}");

            if (index != requested || now >= refreshAt)
            {
                if (index != requested)
                {
                    committed = 0;
                    expiry = now + Timeout;
                }
                requested = index;
                ticket++;
                waiting.Clear();
                waiting.UnionWith(peers);
                refreshAt = float.PositiveInfinity;
                if (!Broadcast(Kind.Offer, requested)) return Retry(now, "offer send");
            }
            if (waiting.Count == 0 && float.IsPositiveInfinity(refreshAt))
            {
                if (!Broadcast(Kind.Commit, index)) return Retry(now, "commit send");
                if (committed != index)
                    Debug.Log($"[MorePlayers] Board speed confirmed: level={index}, guests={peers.Count}");
                retryAt = 0;
                lastIssue = null;
                committed = index;
                expiry = now + Timeout;
                refreshAt = now + Refresh;
            }
            return committed == index;
        }

        // Keep the host's choice. Until a fresh ticket is acknowledged by everyone, run at 1x.
        private static bool Retry(float now, string reason)
        {
            if (lastIssue != reason) Debug.LogWarning("[MorePlayers] Board speed pending: " + reason);
            Reset();
            lastIssue = reason;
            retryAt = now + 2f;
            return false;
        }

        internal static void Reset()
        {
            if (peers.Count > 0 && NetSystem.IsServer) Broadcast(Kind.Offer, 0);
            peers.Clear();
            waiting.Clear();
            requested = committed = 0;
            expiry = refreshAt = offerDeadline = retryAt = 0;
            lastIssue = null;
        }
    }
}
