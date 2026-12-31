using System;
using System.Collections.Generic;
using System.Net;
using System.Runtime.Serialization;
using HarmonyLib;
using Lidgren.Network;
using Steamworks;

namespace GameJam.MorePlayers
{
    internal static class GuestJoinChecks
    {
        private static readonly List<EP2PSend> sent = new List<EP2PSend>();

        // Intercept the last managed call before Steam. No client, server, socket or account is used.
        private static bool Capture(CSteamID target, byte[] data, uint length, EP2PSend type, int channel)
        {
            sent.Add(type);
            return true;
        }

        private static IEnumerable<CodeInstruction> StubSteam(IEnumerable<CodeInstruction> code)
        {
            var api = AccessTools.Method(typeof(SteamNetworking), "SendP2PPacket");
            foreach (var instruction in code)
            {
                if (instruction.Calls(api)) instruction.operand = AccessTools.Method(typeof(GuestJoinChecks), nameof(Capture));
                yield return instruction;
            }
        }

        internal static void Run()
        {
            var stub = new Harmony("gamejam.offline.guest");
            stub.Patch(AccessTools.Method(typeof(NetSteamRelay), "SendData"),
                transpiler: new HarmonyMethod(typeof(GuestJoinChecks), nameof(StubSteam)));
            try
            {
                var relay = (NetSteamRelay)FormatterServices.GetUninitializedObject(typeof(NetSteamRelay));
                GC.SuppressFinalize(relay);
                var end = new IPEndPoint(IPAddress.Loopback, 12345);
                AccessTools.Field(typeof(NetSteamRelay), "m_endPointSteamMapping").SetValue(relay,
                    new Dictionary<IPEndPoint, CSteamID> { { end, default(CSteamID) } });
                var peer = new NetPeer(new NetPeerConfiguration("fixture"));
                AccessTools.Method(typeof(NetPeer), "InitializePools").Invoke(peer, null);
                AccessTools.Field(typeof(NetPeer), "m_sendBuffer").SetValue(peer, new byte[1500]);
                peer.SetRelayProvider(relay);
                var conn = AccessTools.Constructor(typeof(NetConnection), new[] { typeof(NetPeer), typeof(IPEndPoint) })
                    .Invoke(new object[] { peer, end });
                var confirm = AccessTools.Method(typeof(NetConnection), "SendConnectionEstablished");
                foreach (bool guest in new[] { false, true, true, false })
                {
                    if (guest) GuestJoin.Start(); else GuestJoin.Reset();
                    sent.Clear();
                    confirm.Invoke(conn, null);
                    // The real library sends a standalone confirmation followed by an unrelated ping.
                    if (sent.Count != 2 || sent[0] != (guest ? EP2PSend.k_EP2PSendReliable : EP2PSend.k_EP2PSendUnreliable)
                        || sent[1] != EP2PSend.k_EP2PSendUnreliable)
                        throw new Exception("Unexpected Steam delivery: " + string.Join(",", sent));
                }

                GuestJoin.Start();
                byte[] frame = { 133, 0, 0, 32, 0, 0, 0, 0, 0, 0 };
                for (int i = 0; i < 5; i++)
                {
                    frame[i]++;
                    var type = NetRelaySendType.Unreliable;
                    GuestJoin.ReliableConfirmation(frame, 9, ref type);
                    if (type != NetRelaySendType.Unreliable) throw new Exception("Unrelated frame changed");
                    frame[i]--;
                }
                var grouped = NetRelaySendType.Unreliable;
                GuestJoin.ReliableConfirmation(frame, 10, ref grouped);
                if (grouped != NetRelaySendType.Unreliable || GuestJoin.CanShow(false, false) ||
                    GuestJoin.CanShow(true, false) || GuestJoin.CanShow(false, true) || !GuestJoin.CanShow(true, true))
                    throw new Exception("Unexpected guest lobby transition");
                System.Console.WriteLine("PASS native Lidgren confirmation and ping through Steam relay stub, join-only delivery, lobby display gate");
            }
            finally
            {
                GuestJoin.Reset();
                stub.UnpatchSelf();
            }
        }
    }
}
