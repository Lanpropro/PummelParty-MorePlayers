using System;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using Steamworks;
using Rewired;
using UnityEngine;
using ZP.Net;

[assembly: AssemblyVersion("0.4.0.0")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MorePlayers.Tests")]

namespace GameJam.MorePlayers
{
    [BepInPlugin(Id, "MorePlayers Lobby Test", Version)]
    [BepInProcess("PummelParty.exe")]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal const string Id = "gamejam.pummelparty.moreplayers";
        internal const string Version = "0.4.0";
        internal const int Seats = 16;
        internal static int MatchSize { get; private set; }
        internal static bool SupportsSize(int count) => count >= 9 && count <= Seats;
        internal const string ModuleId = "65bdd8de-5f7d-4c84-bd9b-6046ac3587e2";
        internal const string Tag = "-GJLobby-";
        internal static bool Active { get; private set; }
        internal static bool BoardTest { get; private set; }
        internal static bool HostPending;
        internal static bool AwaitingLateResult;
        internal static bool Closing;
        private static readonly FieldInfo ReadyField = AccessTools.Field(typeof(MultiplayerLobbyController), "slot_ready");
        private static readonly FieldInfo CreateWindow = AccessTools.Field(typeof(UIController), "create_game_window");
        private static Plugin instance;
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

        private void LateUpdate()
        {
            if (BoardTest) HostSpeed.Tick();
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
                    Logger.LogInfo("MorePlayers " + Version + " loaded. Select a 9-16 player private room in Create Game.");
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
                if (Creating(ui)) NativeLobby.ConfigureRoomTypes(ui);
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
            BoardSupport.RestoreStats();
            HostSpeed.Reset();
            MatchSize = 0;
            BoardTest = false;
            NativeLobby.Restore();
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
            var ui = GameManager.MainMenuUIController;
            if (ui != null) ui.ModalDialog.Show("MorePlayers", message, ReInput.players.GetPlayer(0),
                ModalDialogType.Error, ModalDialogInputType.Continue);
            instance.Logger.LogWarning(message);
        }

        internal static bool Ready(MultiplayerLobbyController lobby, int index)
        {
            return ((NetArray<bool>)ReadyField.GetValue(lobby))[index];
        }

        internal static bool HasTestSlots(MultiplayerLobbyController lobby) =>
            ((NetArray<bool>)ReadyField.GetValue(lobby)).Length == Seats;

        internal static int MySeat(MultiplayerLobbyController lobby)
        {
            for (int i = 0; i < Seats; i++)
                if (lobby.SlotStatus(i) && !lobby.SlotIsAI(i) && lobby.SlotOwner(i) == NetSystem.MyPlayer.UserID) return i;
            return -1;
        }

        internal static bool SoloHostWithBots(MultiplayerLobbyController lobby)
        {
            if (!Active || BoardTest || HostPending || Closing || !NetSystem.IsServer ||
                NetSystem.PlayerCount != 1 || NetSystem.MyPlayer == null || ReferenceEquals(lobby, null) ||
                !HasTestSlots(lobby) || MySeat(lobby) != 0 || !SupportsSize(lobby.GetActiveCount())) return false;
            for (int i = 1; i < Seats; ++i)
                if (lobby.SlotStatus(i) && !lobby.SlotIsAI(i)) return false;
            return true;
        }

        internal static bool StartBoard()
        {
            var lobby = GameManager.LobbyController;
            if (!SoloHostWithBots(lobby) || !lobby.UIController.MultiplayerLobbyWindow.Visible ||
                GameManager.PlayerCount != lobby.GetActiveCount() || GameManager.TurnSaveToLoad != null ||
                GameManager.partyGameMode != PartyGameMode.BoardGame ||
                !LobbyRules.CanStart(lobby) ||
                !SteamManager.Initialized || GameManager.CurrentLobby == 0) return false;
            var id = (CSteamID)GameManager.CurrentLobby;
            if (SteamMatchmaking.GetNumLobbyMembers(id) != 1 || SteamMatchmaking.GetLobbyOwner(id) != SteamUser.GetSteamID() ||
                !SteamMatchmaking.SetLobbyJoinable(id, false))
                return false;
            MatchSize = GameManager.PlayerCount;
            BoardTest = true;
            GameManager.SelectPossibleMinigamesThisGame();
            instance.Logger.LogInfo($"Board test: host + {MatchSize - 1} bots on {GameManager.CurMap.sceneName}, team mode={GameManager.TeamMode}");
            return true;
        }

        internal static void CancelBoard()
        {
            if (!BoardTest) return;
            HostSpeed.Reset();
            MatchSize = 0;
            BoardTest = false;
            if (SteamManager.Initialized && GameManager.CurrentLobby != 0)
                SteamMatchmaking.SetLobbyJoinable((CSteamID)GameManager.CurrentLobby, true);
        }

        internal static void LogLobby(MultiplayerLobbyController lobby)
        {
            if (!NetSystem.IsServer || !SteamManager.Initialized || GameManager.CurrentLobby == 0) return;
            var id = (CSteamID)GameManager.CurrentLobby;
            int bots = 0;
            for (int i = 0; i < Seats; ++i)
                if (lobby.SlotStatus(i) && lobby.SlotIsAI(i)) ++bots;
            instance.Logger.LogInfo($"Lobby: visibility={SteamMatchmaking.GetLobbyData(id, "Visibility")}, " +
                $"Steam members={SteamMatchmaking.GetNumLobbyMembers(id)}/{SteamMatchmaking.GetLobbyMemberLimit(id)}, " +
                $"occupied={lobby.GetActiveCount()}, AI={bots}, players={GameManager.PlayerCount}, seat16={lobby.SlotStatus(15)}");
        }

        internal static void Leave()
        {
            GameManager.MainMenuUIController.LeaveMultiplayerLobbyUI();
        }
    }
}
