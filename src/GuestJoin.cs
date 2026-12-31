using System.Threading;
using HarmonyLib;
using Lidgren.Network;
using UnityEngine;
using ZP.Net;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class GuestJoin
    {
        // SendData can run on Lidgren's worker. Leave Unity and logging on the main thread.
        private static volatile bool joining;
        private static int confirmations;
        private static bool approved, initialized;
        private static float deadline;

        internal static void Start()
        {
            Reset();
            joining = true;
        }

        internal static void Reset()
        {
            joining = false;
            Interlocked.Exchange(ref confirmations, 0);
            approved = initialized = false;
            deadline = 0;
        }

        // Only the final standalone Lidgren handshake on the guest's Steam transport.
        // NetMessageType.ConnectionEstablished (133), no fragmentation, sequence 0, one float.
        [HarmonyPrefix, HarmonyPatch(typeof(NetSteamRelay), "SendData")]
        internal static void ReliableConfirmation(byte[] data, int dataLen, ref NetRelaySendType type)
        {
            if (!joining || type != NetRelaySendType.Unreliable || dataLen != 9 ||
                data[0] != 133 || data[1] != 0 || data[2] != 0 || data[3] != 32 || data[4] != 0) return;
            type = NetRelaySendType.Reliable;
            Interlocked.Increment(ref confirmations);
        }

        // The game calls Connected twice, first on transport connect, then on game approval.
        // Neither call guarantees the lobby snapshot exists. Keep the native connecting window.
        [HarmonyPrefix, HarmonyPatch(typeof(UIController), "Connected")]
        private static bool Connected(UIController __instance, ref bool ___m_relayConnectAttemptComplete)
        {
            if (!joining) return true;
            ___m_relayConnectAttemptComplete = true;
            if (deadline == 0)
            {
                deadline = Time.realtimeSinceStartup + 25f;
                __instance.SetConnectingWindowText("正在等待房主确认连接…");
                Plugin.LogJoin("transport connected, Steam confirmations=" + Volatile.Read(ref confirmations));
            }
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(NetSystem), "OnConnectionApproved")]
        private static void Approved()
        {
            if (!joining) return;
            approved = true;
            GameManager.MainMenuUIController.SetConnectingWindowText("房主已确认，正在同步大厅…");
            Plugin.LogJoin("approved, Steam confirmations=" + Volatile.Read(ref confirmations));
        }

        [HarmonyPostfix, HarmonyPatch(typeof(MultiplayerLobbyController), "OnNetInitialize")]
        private static void Initialized()
        {
            if (joining) initialized = true;
        }

        internal static bool CanShow(bool hasApproval, bool hasSnapshot) => hasApproval && hasSnapshot;

        internal static void Tick(UIController ui)
        {
            if (!joining || deadline == 0 || !NetSystem.IsConnected) return;
            if (CanShow(approved, initialized) && GameManager.LobbyController != null &&
                GameManager.LobbyController.UIController == ui)
            {
                Reset();
                ui.HideConnectingWindow();
                ui.SetLobbyTypeText();
                ui.SetLobbyState(MainMenuWindowState.Visible);
                Plugin.LogJoin("lobby initialized");
            }
            else if (Time.realtimeSinceStartup >= deadline)
            {
                // Use the normal disconnect path so Steam, the transport and the UI agree.
                NetSystem.OnDisconnect((NetworkDisconnectReason)17);
            }
        }

        internal static void Disconnected(UIController ui, NetworkDisconnectReason reason)
        {
            if (!joining || deadline == 0) return;
            Plugin.LogJoin($"disconnected ({reason}), approved={approved}, snapshot={initialized}, Steam confirmations={Volatile.Read(ref confirmations)}");
            if (reason != NetworkDisconnectReason.Error && (int)reason != 17) return;
            ui.ModalDialog.SetDescription(approved
                ? "已收到房主确认，但大厅同步中断。请回主菜单重新加入。"
                : "连接中断，未收到房主确认。请等房主名单刷新后重新加入。");
        }
    }
}
