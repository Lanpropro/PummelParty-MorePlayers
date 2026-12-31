using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using HarmonyLib;
using Lidgren.Network;
using ZP.Net;
using Kind = GameJam.MorePlayers.BoardSpeedSync.Kind;

namespace GameJam.MorePlayers
{
    internal static class BoardSpeedChecks
    {
        private static float now;
        private static Kind sent;
        private static bool canSend;
        private static T Empty<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

        private static void Require(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        // Only replace the Unity clock and outbound I/O in the desktop fixture.
        private static bool Clock(ref float __result) { __result = now; return false; }
        private static bool Send(Kind kind, ref bool __result) { sent = kind; __result = canSend; return false; }

        private static NetIncomingMessage Packet(NetConnection peer, uint id, Kind kind, byte rate,
            string channel = "UserReliableOrdered32", uint tag = BoardSpeedSync.Tag)
        {
            var packet = Empty<NetIncomingMessage>();
            var type = AccessTools.Field(typeof(NetIncomingMessage), "m_receivedMessageType");
            type.SetValue(packet, Enum.Parse(type.FieldType, channel));
            AccessTools.Field(typeof(NetIncomingMessage), "m_senderConnection").SetValue(packet, peer);
            packet.Write(tag);
            packet.Write(id);
            packet.Write((byte)kind);
            packet.Write(rate);
            return packet;
        }

        internal static void Run()
        {
            Require(HostSpeed.Automatic(Empty<RocketSkewerItem>()) && HostSpeed.Automatic(Empty<SwapItem>()) &&
                !HostSpeed.Automatic(Empty<ChallengeItem>()) && !HostSpeed.Automatic(Empty<PresentItem>()) &&
                !HostSpeed.Automatic(Empty<MOD_Item>()) && !HostSpeed.Automatic(null), "Item input safeguards");
            Require(HostSpeed.SafeAction(BoardActionType.Wait, SimpleBoardAction.Other) &&
                !HostSpeed.SafeAction(BoardActionType.ShellGame, SimpleBoardAction.Other) &&
                !HostSpeed.SafeAction(BoardActionType.Simple, SimpleBoardAction.RollDiceTurnOrder) &&
                !HostSpeed.SafeAction(BoardActionType.Simple, SimpleBoardAction.ChooseMinigame) &&
                !HostSpeed.SafeAction(BoardActionType.LoadMinigame, SimpleBoardAction.Other), "Reaction and load safeguards");

            var harmony = new Harmony("gamejam.moreplayers.offline.speed");
            var restore = new Stack<Action>();
            void Set(Type type, string name, object value)
            {
                var field = AccessTools.Field(type, name);
                var old = field.GetValue(null);
                restore.Push(() => field.SetValue(null, old));
                field.SetValue(null, value);
            }
            try
            {
                harmony.Patch(AccessTools.PropertyGetter(typeof(UnityEngine.Time), "unscaledTime"),
                    prefix: new HarmonyMethod(typeof(BoardSpeedChecks), nameof(Clock)));
                harmony.Patch(AccessTools.Method(typeof(BoardSpeedSync), "Send"),
                    prefix: new HarmonyMethod(typeof(BoardSpeedChecks), nameof(Send)));
                var server = Empty<NetServer>();
                var client = Empty<NetClient>();
                var peers = new List<NetConnection>();
                var players = new List<NetPlayer> { Empty<NetPlayer>() };
                for (int i = 1; i <= 15; i++)
                {
                    var peer = Empty<NetConnection>();
                    AccessTools.Field(typeof(NetConnection), "m_peer").SetValue(peer, server);
                    AccessTools.Field(typeof(NetConnection), "m_visibleStatus").SetValue(peer, NetConnectionStatus.Connected);
                    peers.Add(peer);
                    var player = Empty<NetPlayer>();
                    AccessTools.Field(typeof(NetPlayer), "net_connection").SetValue(player, peer);
                    players.Add(player);
                }
                // An extra transport connection which has never joined the game cannot confirm a speed.
                var transport = new List<NetConnection>(peers) { Empty<NetConnection>() };
                AccessTools.Field(typeof(NetPeer), "m_connections").SetValue(server, transport);
                AccessTools.Field(typeof(NetPeer), "m_connections").SetValue(client, new List<NetConnection> { peers[0] });
                Set(typeof(NetGameServer), "net_server", server);
                Set(typeof(NetSystem), "player_list", players);
                Set(typeof(NetSystem), "player_count", players.Count);
                Set(typeof(NetSystem), "status", NetSystemStatus.Hosting);
                var guest = AccessTools.Method(typeof(BoardSpeedSync), "FromGuest");
                var host = AccessTools.Method(typeof(BoardSpeedSync), "FromHost");
                bool Pass(NetIncomingMessage message) => (bool)guest.Invoke(null, new object[] { message });
                bool Receive(NetIncomingMessage message) => (bool)host.Invoke(null, new object[] { message, client });
                var sample = Packet(peers[0], 1, Kind.Commit, 3);
                Require(Pass(sample) && Receive(sample) && sample.Position == 0, "Ordinary rooms untouched");
                Set(typeof(Plugin), "<BoardTest>k__BackingField", true);
                Set(typeof(Plugin), "<FriendsMatch>k__BackingField", true);
                var vanilla = Packet(peers[0], 1, Kind.Ack, 3, "UserReliableOrdered1");
                Require(Pass(vanilla) && Receive(vanilla) && vanilla.Position == 0 &&
                    Pass(Packet(peers[0], 1, Kind.Ack, 3, tag: 0)), "Preserve other channel and tag");
                sample.LengthBits--;
                Require(Pass(sample) && sample.Position == 0, "Preserve unmatched packet length");
                now = 10;
                canSend = true;
                var board = Empty<GameBoardController>();
                var menu = Empty<OptionsWindow>();
                GC.SuppressFinalize(board);
                GC.SuppressFinalize(menu);
                AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(board, new IntPtr(1));
                Set(typeof(GameManager), "game_board", board);
                Set(typeof(GameManager), "is_game_paused", true);
                Set(typeof(Plugin), "<MatchSize>k__BackingField", 16);
                Set(typeof(HostSpeed), "index", 0);
                HostSpeed.SetIndex(3);
                int index = HostSpeed.Index;
                Require(!BoardSpeedSync.Tick(ref index) && index == 3 && sent == Kind.Offer, "Await all 15 guests");
                // Exercise the plugin menu callbacks without invoking native graphics or preferences.
                var applied = AccessTools.Method(typeof(SpeedMenu), "Applied");
                applied.Invoke(null, new object[] { menu, MainMenuButtonEventType.ApplyOptions });
                applied.Invoke(null, new object[] { menu, MainMenuButtonEventType.OptionsWindowBack });
                Require(HostSpeed.Selected == 3f && BoardSpeedSync.Pending, "Apply and Back preserve pending choice");
                uint id = (uint)AccessTools.Field(typeof(BoardSpeedSync), "ticket").GetValue(null);
                for (int i = 0; i < 14; i++) Require(!Pass(Packet(peers[i], id, Kind.Ack, 3)), "Accept guest ACK");
                Pass(Packet(peers[0], id, Kind.Ack, 3));
                Pass(Packet(Empty<NetConnection>(), id, Kind.Ack, 3));
                Pass(Packet(peers[14], id - 1, Kind.Ack, 3));
                Pass(Packet(peers[14], id, Kind.Ack, 2));
                Pass(Packet(peers[14], id, Kind.Commit, 3));
                Require(!BoardSpeedSync.Tick(ref index), "Ignore duplicate, outsider, stale or forged confirmations");
                Pass(Packet(peers[14], id, Kind.Ack, 3));
                Require(BoardSpeedSync.Tick(ref index) && sent == Kind.Commit, "Commit after last ACK");
                applied.Invoke(null, new object[] { menu, MainMenuButtonEventType.OptionsWindowBack });
                Require(HostSpeed.Selected == 3f && !BoardSpeedSync.Pending, "Back preserves confirmed choice");
                // Simulate a whole sequence of turns across two minigames without selecting speed again.
                var phase = AccessTools.Field(typeof(GameBoardController), "curBoardState");
                var actor = AccessTools.Field(typeof(GameBoardController), "curPlayer");
                var state = AccessTools.Field(typeof(BoardPlayer), "curState");
                var pointer = AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr");
                var mini = Empty<MortarMayhemController>();
                GC.SuppressFinalize(mini);
                pointer.SetValue(mini, new IntPtr(2));
                UnityEngine.Time.timeScale = 1f;
                void Frame(GameBoardState stage, float speed)
                {
                    phase.SetValue(board, stage);
                    HostSpeed.Tick();
                    Require(HostSpeed.Selected == 3f && UnityEngine.Time.timeScale == speed, "Keep speed in " + stage);
                }
                for (int round = 0; round < 3; round++)
                {
                    for (int seat = 0; seat < 16; ++seat)
                    {
                        var current = Empty<BoardPlayer>();
                        GC.SuppressFinalize(current);
                        current.GamePlayer = new GamePlayer { GlobalID = (short)seat };
                        pointer.SetValue(current, new IntPtr(3 + seat));
                        actor.SetValue(board, current);
                        state.SetValue(current, BoardPlayerState.GetTurnInput);
                        Frame(GameBoardState.PlayTurns, 1f);
                        state.SetValue(current, BoardPlayerState.Moving);
                        Frame(GameBoardState.PlayTurns, 3f);
                    }
                    if (round == 2) break;
                    Frame(GameBoardState.SelectingMinigame, 1f);
                    GameManager.Minigame = mini;
                    Frame(GameBoardState.Minigame, 1f);
                    GameManager.Minigame = null;
                    Frame(GameBoardState.ShowMinigameResults, 1f);
                }
                now++;
                Require(BoardSpeedSync.Tick(ref index) && sent == Kind.Offer, "Refresh confirmed speed");
                now += 6;
                Frame(GameBoardState.PlayTurns, 1f);
                Require(BoardSpeedSync.Pending, "Missing renewal pauses speed, keeps selection");
                now += 2;
                Require(!BoardSpeedSync.Tick(ref index) && index == 3 && sent == Kind.Offer, "Automatic retry");
                uint retry = (uint)AccessTools.Field(typeof(BoardSpeedSync), "ticket").GetValue(null);
                Require(retry != id, "Fresh retry ticket");
                foreach (var peer in peers) Pass(Packet(peer, id, Kind.Ack, 3));
                Require(!BoardSpeedSync.Tick(ref index), "Expired ticket must not commit");
                foreach (var peer in peers) Pass(Packet(peer, retry, Kind.Ack, 3));
                Frame(GameBoardState.PlayTurns, 3f);
                Require(!BoardSpeedSync.Pending && sent == Kind.Commit, "Automatic recovery");
                Frame(GameBoardState.Minigame, 1f);
                System.Console.WriteLine("PASS one 3x choice through 48 turns, 2 minigames, results, expired ACK and automatic 3x recovery");
                players.RemoveAt(15);
                Set(typeof(NetSystem), "player_count", players.Count);
                Require(!BoardSpeedSync.Tick(ref index) && index == 3, "Roster change pauses acceleration");
                now += 2;
                Require(!BoardSpeedSync.Tick(ref index) && sent == Kind.Offer, "Offer to remaining guests");
                uint next = (uint)AccessTools.Field(typeof(BoardSpeedSync), "ticket").GetValue(null);
                for (int i = 0; i < 14; i++) Pass(Packet(peers[i], next, Kind.Ack, 3));
                Require(BoardSpeedSync.Tick(ref index) && sent == Kind.Commit, "All remaining guests confirmed");
                canSend = false;
                index = 2;
                Require(!BoardSpeedSync.Tick(ref index) && index == 2, "Failed send keeps selection");
                index = 0;
                Require(!BoardSpeedSync.Tick(ref index) && index == 0, "Manual normal speed cancels retries");
                now += 3;
                Require(!BoardSpeedSync.Tick(ref index) && index == 0, "No surprise restart");

                Set(typeof(NetSystem), "status", NetSystemStatus.Connected);
                canSend = true;
                Receive(Packet(peers[1], 7, Kind.Offer, 3));
                Receive(Packet(peers[0], 7, Kind.Commit, 3));
                Require(!BoardSpeedSync.Tick(ref index), "Reject offer from other connection");
                Receive(Packet(peers[0], 8, Kind.Offer, 3));
                Receive(Packet(peers[1], 8, Kind.Commit, 3));
                Require(sent == Kind.Ack && !BoardSpeedSync.Tick(ref index), "Guest waits for server commit");
                Receive(Packet(peers[0], 8, Kind.Commit, 3));
                Require(BoardSpeedSync.Tick(ref index) && index == 3, "Apply host rate");
                Receive(Packet(peers[0], 9, Kind.Offer, 2));
                Require(!BoardSpeedSync.Tick(ref index), "Return to 1x during rate change");
                now += 7;
                Receive(Packet(peers[0], 9, Kind.Commit, 2));
                Require(!BoardSpeedSync.Tick(ref index), "Ignore delayed commit");
                Receive(Packet(peers[0], 10, Kind.Offer, 1));
                Receive(Packet(peers[0], 10, Kind.Commit, 1));
                Require(BoardSpeedSync.Tick(ref index) && index == 1, "Guest recovery");
                now += 6;
                Require(!BoardSpeedSync.Tick(ref index) && index == 0, "Missing renewal resets guest");
            }
            finally
            {
                BoardSpeedSync.Reset();
                while (restore.Count != 0) restore.Pop()();
                harmony.UnpatchSelf();
            }
            System.Console.WriteLine("PASS speed Apply/Back callbacks, 15 ACKs, extra connection, roster change, automatic retry and sender checks");
        }
    }
}
