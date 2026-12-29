using System;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using Steamworks;
using UnityEngine;
using ZP.Net;

[assembly: AssemblyVersion("0.1.0.0")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MorePlayers.Tests")]

namespace GameJam.MorePlayers
{
    [BepInPlugin(Id, "MorePlayers Lobby Test", Version)]
    [BepInProcess("PummelParty.exe")]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal const string Id = "gamejam.pummelparty.moreplayers";
        internal const string Version = "0.1.0";
        internal const int Seats = 16;
        internal const string ModuleId = "65bdd8de-5f7d-4c84-bd9b-6046ac3587e2";
        internal const string Tag = "-GJLobby-";
        internal static bool Active { get; private set; }
        internal static bool Armed;
        internal static Font UiFont { get; private set; }
        internal static bool HostPending;
        internal static bool AwaitingLateResult;
        internal static bool Closing;
        private static readonly FieldInfo ReadyField = AccessTools.Field(typeof(MultiplayerLobbyController), "slot_ready");
        private static readonly FieldInfo CreateWindow = AccessTools.Field(typeof(UIController), "create_game_window");
        private LobbyPanel panel;
        private static Plugin instance;
        private static string note;
        private static float until;
        internal static float SteamDeadline;
        private static int oldLobby, oldSeats, oldPossible, oldServer, oldLimit;
        private static readonly FieldInfo Limit = AccessTools.Field(typeof(NetSystem), "max_connections");
        private Harmony harmony;

        private void Awake()
        {
            instance = this;
            if (typeof(GameManager).Module.ModuleVersionId.ToString() != ModuleId)
            {
                Logger.LogError("Unsupported Assembly-CSharp. Test mode disabled.");
                enabled = false;
            }
        }

        private void Update()
        {
            if (Closing)
            {
                if (GameManager.LobbyController == null) End();
                return;
            }
            var ui = GameManager.MainMenuUIController;
            if (ui == null) return;
            if (harmony == null)
            {
                harmony = new Harmony(Id);
                try
                {
                    if (ReadyField == null || CreateWindow == null || Limit == null)
                        throw new MissingFieldException("Missing lobby fields");
                    harmony.PatchAll(typeof(Plugin).Assembly);
                    UiFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "Arial" }, 20);
                    Logger.LogInfo("MorePlayers " + Version + " loaded. F8 in Create Game arms a private lobby test.");
                }
                catch (Exception error)
                {
                    harmony.UnpatchSelf();
                    Logger.LogError(error);
                    enabled = false;
                    return;
                }
            }

            if (!Active)
            {
                if (!Creating(ui)) Armed = false;
                else if (Input.GetKeyDown(KeyCode.F8)) Armed = !Armed;
                return;
            }
            if (HostPending && Time.realtimeSinceStartup > SteamDeadline)
            {
                HostPending = false;
                AwaitingLateResult = true;
                Leave();
                Notify("Steam 建房超时，已退出。若继续建房，请先重启游戏");
            }
        }

        private static bool Creating(UIController ui)
        {
            var window = (MainMenuWindow)CreateWindow.GetValue(ui);
            return window != null && window.Visible;
        }

        internal static void Begin(bool hosting)
        {
            Armed = false;
            oldLobby = GameManager.LobbyMaxPlayers;
            oldSeats = NetSystem.MaxPlayers;
            oldPossible = NetSystem.MaxPossibleConnections;
            oldServer = NetGameServer.MaxConnections;
            oldLimit = (int)Limit.GetValue(null);
            HostPending = hosting;
            SteamDeadline = float.PositiveInfinity;
            Active = true;
            GameManager.LobbyMaxPlayers = Seats;
            NetSystem.MaxPlayers = Seats;
            NetSystem.MaxPossibleConnections = Seats;
            NetSystem.SetMaxConnections(Seats);
            if (hosting) NetGameServer.MaxConnections = Seats;
            instance.Logger.LogInfo(hosting ? "Private lobby test: hosting" : "Private lobby test: joining");
        }

        internal static void End()
        {
            if (!Active) return;
            GameManager.LobbyMaxPlayers = oldLobby;
            NetSystem.MaxPlayers = oldSeats;
            NetSystem.MaxPossibleConnections = oldPossible;
            NetSystem.SetMaxConnections(oldLimit);
            NetGameServer.MaxConnections = oldServer;
            HostPending = Closing = Active = false;
            instance.Logger.LogInfo("Private lobby test ended");
        }

        internal static void Notify(string message)
        {
            note = message;
            until = Time.realtimeSinceStartup + 6f;
            instance.Logger.LogWarning(message);
        }

        internal static bool Ready(MultiplayerLobbyController lobby, int index)
        {
            return ((NetArray<bool>)ReadyField.GetValue(lobby))[index];
        }

        internal static bool HasTestSlots(MultiplayerLobbyController lobby) =>
            ((NetArray<bool>)ReadyField.GetValue(lobby)).Length == Seats;

        private static int MySeat(MultiplayerLobbyController lobby)
        {
            for (int i = 0; i < Seats; i++)
                if (lobby.SlotStatus(i) && lobby.SlotOwner(i) == NetSystem.MyPlayer.UserID) return i;
            return -1;
        }

        internal static void ToggleReady()
        {
            var lobby = GameManager.LobbyController;
            int index = MySeat(lobby);
            if (index >= 0) lobby.SetSlotReadyState((short)index, !Ready(lobby, index));
        }

        internal static void ToggleSeat()
        {
            var lobby = GameManager.LobbyController;
            int index = MySeat(lobby);
            if (index < 0) lobby.RequestSlot(0);
            else lobby.LeaveSlot((short)index);
        }

        internal static void Invite()
        {
            if (NetSystem.IsServer && SteamManager.Initialized && GameManager.CurrentLobby != 0)
                SteamFriends.ActivateGameOverlayInviteDialog((CSteamID)GameManager.CurrentLobby);
        }

        internal static void Leave()
        {
            GameManager.MainMenuUIController.LeaveMultiplayerLobbyUI();
        }

        private void OnGUI()
        {
            if (harmony == null || Closing) return;
            var ui = GameManager.MainMenuUIController;
            if (ui == null) return;
            var lobby = GameManager.LobbyController;
            if (Active && lobby != null && NetSystem.MyPlayer != null && HasTestSlots(lobby))
            {
                if (panel == null) panel = new LobbyPanel();
                panel.Draw(lobby, NetSystem.IsServer && GameManager.CurrentLobby != 0, !HostPending);
            }

            bool warning = Time.realtimeSinceStartup < until;
            if (!warning && (Active || !Creating(ui))) return;
            var style = new GUIStyle(GUI.skin.box) { font = UiFont, fontSize = Mathf.Clamp(Screen.height / 50, 14, 24),
                alignment = TextAnchor.MiddleCenter };
            style.normal.textColor = warning ? new Color(1f, .75f, .45f) : Color.white;
            GUI.Box(new Rect(0, 0, Screen.width, style.fontSize * 2.2f), warning ? note :
                (Armed ? "F8   16 人大厅测试已开启   ·   仅好友或邀请   ·   禁止开局" : "F8   开启 16 人大厅测试   ·   当前为普通房"), style);
        }
    }
}
