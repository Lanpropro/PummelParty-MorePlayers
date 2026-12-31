using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Steamworks;
using TMPro;
using ZP.Net;
using Lobby = MultiplayerLobbyController;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class SessionHooks
    {
        internal static bool IsPrivate(int value)
        {
            return value == (int)ELobbyType.k_ELobbyTypePrivate || value == (int)ELobbyType.k_ELobbyTypeFriendsOnly;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIController), "HostGame")]
        private static bool Host(bool local, bool net_test, TMP_Dropdown ___m_lobbyTypeDropdown)
        {
            if (Plugin.Active) return false;
            if (Plugin.AwaitingLateResult && !local)
            {
                Plugin.Notify("仍在等待上次建房结果，请重启游戏后再建房");
                return false;
            }
            if (local || net_test || !NativeLobby.SelectRoomType(___m_lobbyTypeDropdown)) return true;
            if (!SteamManager.Initialized || !IsPrivate(___m_lobbyTypeDropdown.value))
            {
                Plugin.Notify("9–16 人测试仅支持 Steam 好友或仅邀请房间");
                return false;
            }
            Plugin.Begin(true);
            return true;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIController), "CreateServerCallback")]
        private static void ServerCreated(ref string outcome, TMP_Dropdown ___m_lobbyTypeDropdown)
        {
            if (!Plugin.Active) return;
            if (outcome == "" && (!SteamManager.Initialized || !IsPrivate(___m_lobbyTypeDropdown.value)))
            {
                NetSystem.Destroy();
                outcome = "A private Steam lobby is required.";
            }
            if (outcome != "")
            {
                Plugin.End();
                Plugin.Notify("服务器创建失败，已恢复普通模式");
            }
            else Plugin.SteamDeadline = UnityEngine.Time.realtimeSinceStartup + 30f;
        }

        // Use the game's existing version equality check on both peers. Keep ordinary sessions unchanged.
        [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "VERSION", MethodType.Getter)]
        internal static void MarkVersion(ref string __result)
        {
            if (Plugin.Active) __result += Plugin.Tag + Plugin.ProtocolVersion;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIController), "OnLobbyCreated")]
        private static bool ValidHost(LobbyCreated_t result)
        {
            if (!Plugin.AwaitingLateResult) return true;
            Plugin.AwaitingLateResult = false;
            if (SteamManager.Initialized && result.m_eResult == EResult.k_EResultOK)
                SteamMatchmaking.LeaveLobby((CSteamID)result.m_ulSteamIDLobby);
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UIController), "OnLobbyCreated")]
        private static void Created(LobbyCreated_t result, TMP_Dropdown ___m_lobbyTypeDropdown)
        {
            if (!Plugin.Active || !Plugin.HostPending || !NetSystem.IsServer) return;
            Plugin.HostPending = false;
            var id = (CSteamID)result.m_ulSteamIDLobby;
            if (result.m_eResult != EResult.k_EResultOK || !SteamManager.Initialized ||
                !SteamMatchmaking.SetLobbyMemberLimit(id, Plugin.Seats) ||
                !IsPrivate(___m_lobbyTypeDropdown.value) ||
                !SteamMatchmaking.SetLobbyData(id, "version", GameManager.VERSION) ||
                !SteamMatchmaking.SetLobbyData(id, "Visibility", ___m_lobbyTypeDropdown.value.ToString()))
            {
                Plugin.Leave();
                Plugin.Notify("Steam 好友房创建或设置容量失败，已退出");
            }
            else if (GameManager.LobbyController != null && Plugin.HasTestSlots(GameManager.LobbyController))
            {
                Plugin.LogLobby(GameManager.LobbyController);
                GameManager.LobbyController.UpdateAddAIButton();
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIController), "OnLobbyJoinRequested")]
        private static bool CanAcceptInvite()
        {
            if (!Plugin.Active) return true;
            Plugin.Notify("请先退出测试房，再接受新的邀请");
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIController), "OnLobbyEntered")]
        private static bool Enter(LobbyEnter_t result)
        {
            if (NetSystem.IsServer || !SteamManager.Initialized ||
                result.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess) return true;
            var id = (CSteamID)result.m_ulSteamIDLobby;
            string version = SteamMatchmaking.GetLobbyData(id, "version");
            if (!Plugin.Active && !version.Contains(Plugin.Tag)) return true;
            if (Plugin.Active || NetSystem.IsConnected || NetSystem.IsConnecting || GameManager.LobbyController != null
                || !int.TryParse(SteamMatchmaking.GetLobbyData(id, "Visibility"), out int visibility)
                || !IsPrivate(visibility) || version != GameManager.VERSION + Plugin.Tag + Plugin.ProtocolVersion)
            {
                if (result.m_ulSteamIDLobby != GameManager.CurrentLobby) SteamMatchmaking.LeaveLobby(id);
                Plugin.Notify("请先退出当前房间，并核对好友房类型和插件版本");
                return false;
            }
            Plugin.Begin(false);
            return true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UIController), "ConnectFailed")]
        private static void Failed(string msg)
        {
            // NAT failure starts the game's normal Steam relay retry.
            if (msg != "Nat Intro Failed" || !SteamManager.Initialized) Plugin.End();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UIController), "Disconnected")]
        private static void Disconnected(UIController __instance, NetworkDisconnectReason reason)
        {
            GuestJoin.Disconnected(__instance, reason);
            Left();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UIController), "LeaveMultiplayerLobby")]
        private static void Left()
        {
            if (!Plugin.Active) return;
            if (GameManager.LobbyController == null) Plugin.End();
            else Plugin.Closing = true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Lobby), "OnDestroy")]
        private static void Destroyed()
        {
            if (!Plugin.BoardTest) Plugin.End();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIController), "Start")]
        private static void ReturnToMenu()
        {
            if (Plugin.BoardTest) Plugin.End();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(PlatformAchievementManager), "TriggerAchievement")]
        private static bool Achievement() => !Plugin.BoardTest;

        [HarmonyPostfix, HarmonyPatch(typeof(NetSystem), "IsServerFull")]
        private static void Full(ref bool __result)
        {
            if (Plugin.BoardTest || NativeLobby.EditingRules ||
                (Plugin.Active && NetSystem.PlayerCount >= GameManager.LobbyMaxPlayers)) __result = true;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIController), "DoButtonEvent")]
        internal static bool AllowButton(MainMenuButtonEventType buttonEvent)
        {
            if (!Plugin.Active) return true;
            if (Plugin.HostPending || Plugin.Closing) return false;
            if (Plugin.BoardTest)
            {
                if (buttonEvent != MainMenuButtonEventType.CancelStartGameCountdown) return false;
                return NetSystem.IsServer;
            }
            if (NativeLobby.EditingRules) return buttonEvent == MainMenuButtonEventType.ExitGameRulesets ||
                buttonEvent == MainMenuButtonEventType.ModalAccept || buttonEvent == MainMenuButtonEventType.ModalCancel ||
                buttonEvent == MainMenuButtonEventType.ErrorOK;
            switch (buttonEvent)
            {
                case MainMenuButtonEventType.OpenGameRulesets:
                    return NativeLobby.OpenRules();
                case MainMenuButtonEventType.StartGame:
                    return Plugin.StartBoard();
                case MainMenuButtonEventType.LeaveMultiplayerLobby:
                case MainMenuButtonEventType.InviteFriends:
                case MainMenuButtonEventType.OpenFriendListDialog:
                case MainMenuButtonEventType.ExitFriendsListDialog:
                case MainMenuButtonEventType.ModalAccept:
                case MainMenuButtonEventType.ModalCancel:
                case MainMenuButtonEventType.ErrorOK:
                    return true;
                case MainMenuButtonEventType.AddAI:
                    return NetSystem.IsServer;
                default:
                    return false;
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Lobby), "RPCStartCountdown")]
        internal static bool GuestStart(Lobby __instance, NetPlayer sender)
        {
            if (!Plugin.Active) return true;
            if (NetSystem.IsServer || Plugin.Closing || Plugin.BoardTest || sender != NetSystem.ServerPlayer ||
                NetSystem.MyPlayer == null || !Plugin.HasTestSlots(__instance) || Plugin.MySeat(__instance) < 0 ||
                !LobbyRules.GuestReady(__instance))
                return false;
            Plugin.BeginGuestCountdown(__instance);
            return true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Lobby), "CancelCountdown")]
        private static void CountdownCancelled() => Plugin.CancelBoard();

        [HarmonyPrefix, HarmonyPatch(typeof(Lobby), "PlayerDisconnected")]
        private static void CancelOnLeave(Lobby __instance, bool ___level_load_waiting)
        {
            if (Plugin.FriendsMatch && NetSystem.IsServer && !___level_load_waiting)
                __instance.CancelCountdown();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Lobby), "RPCShowLoadScreen")]
        private static void Loading()
        {
            if (Plugin.FriendsMatch && !NetSystem.IsServer) NativeLobby.Restore();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Lobby), "Update")]
        private static bool Tick(Lobby __instance, bool ___dirty, bool[] ___localPlayerInSlot,
            ref bool ___level_load_waiting, float ___level_load_time, string ___level_to_load)
        {
            if (!Plugin.Active) return true;
            if (Plugin.Closing || NetSystem.MyPlayer == null) return false;
            if (Plugin.BoardTest)
            {
                if (!NetSystem.IsServer)
                {
                    if (___dirty) __instance.UpdatePlayers();
                    Plugin.RefreshGuest(__instance);
                }
                else if (___level_load_waiting && UnityEngine.Time.time > ___level_load_time)
                {
                    ___level_load_waiting = false;
                    NativeLobby.Restore();
                    NetGameServer.LoadLevel(___level_to_load);
                }
                return false;
            }
            if (!Plugin.HasTestSlots(__instance) || ___localPlayerInSlot.Length != Plugin.Seats)
            {
                if (!Plugin.HostPending)
                {
                    Plugin.Leave();
                    Plugin.Notify("原生座位未扩至 16 个，已退出测试房");
                }
                return false;
            }
            if (___dirty) __instance.UpdatePlayers();
            NativeLobby.Tick(__instance);
            ___localPlayerInSlot[0] = false;
            for (int i = 0; i < Plugin.Seats; ++i)
                if (__instance.SlotStatus(i) && !__instance.SlotIsAI(i) && __instance.SlotOwner(i) == NetSystem.MyPlayer.UserID)
                    ___localPlayerInSlot[0] = true;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class LobbyOnly
    {
        // Guest bot requests and save transfers stay disabled during the board test.
        [HarmonyTargetMethods]
        internal static IEnumerable<MethodBase> Targets()
        {
            yield return AccessTools.DeclaredMethod(typeof(UIController), "SetMaxPlayerCount");
            foreach (string name in new[] { "SetLobbyOption", "SaveLobbySettings",
                "ReadRulesetData", "WriteRulesetData", "RPCRequestAISlot",
                "BeginCountdown", "LoadLevel", "LoadSave" })
                yield return AccessTools.DeclaredMethod(typeof(Lobby), name);
        }

        [HarmonyPrefix]
        internal static bool Allow(MethodBase __originalMethod = null)
        {
            if (!Plugin.Active) return true;
            if (__originalMethod == null) return false;
            if (!Plugin.BoardTest) return LobbyRules.AllowOption(__originalMethod);
            return __originalMethod.Name == "BeginCountdown" || (NetSystem.IsServer && __originalMethod.Name == "LoadLevel");
        }
    }

    [HarmonyPatch]
    internal static class RosterLock
    {
        [HarmonyTargetMethods]
        internal static IEnumerable<MethodBase> Targets()
        {
            foreach (var method in typeof(Lobby).GetMethods(BindingFlags.Public | BindingFlags.Instance))
                if (method.Name.StartsWith("RPCRequestSlot", StringComparison.Ordinal) || method.Name == "RPCLeaveSlot")
                    yield return method;
        }

        [HarmonyPrefix]
        internal static bool Editable() => !Plugin.BoardTest;
    }

    [HarmonyPatch]
    internal static class SlotCapacity
    {
        [HarmonyTargetMethods]
        internal static IEnumerable<MethodBase> Targets()
        {
            yield return AccessTools.DeclaredConstructor(typeof(Lobby));
            yield return AccessTools.DeclaredMethod(typeof(NetSystem), "SetGameMode");
            foreach (string name in new[] { "GetLocalPlayerSlot", "RemovePlayer", "ForceRemovePlayer",
                "PlayerDisconnected", "GetActiveCount", "SlotsFull" })
                yield return AccessTools.DeclaredMethod(typeof(Lobby), name);
        }

        internal static int Capacity() => Plugin.Active ? Plugin.Seats : 8;

        // Each non-constructor target has exactly one eight in this build. The constructor also
        // allocates eight lobby settings, which are unrelated to player slots and must stay eight.
        [HarmonyTranspiler]
        internal static IEnumerable<CodeInstruction> Expand(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = new List<CodeInstruction>(instructions);
            int count = 0;
            for (int i = 0; i < code.Count; ++i)
            {
                if (code[i].opcode != OpCodes.Ldc_I4_8) continue;
                if (original.IsConstructor)
                {
                    if (i + 2 >= code.Count || code[i + 2].opcode != OpCodes.Stfld ||
                        !(code[i + 2].operand is FieldInfo field) ||
                        !(field.Name.StartsWith("slot_", StringComparison.Ordinal) || field.Name == "localPlayerInSlot"))
                        continue;
                }
                code[i].opcode = OpCodes.Call;
                code[i].operand = AccessTools.DeclaredMethod(typeof(SlotCapacity), nameof(Capacity));
                ++count;
            }
            if (count != (original.IsConstructor ? 14 : 1))
                throw new InvalidOperationException("Unexpected slot layout in " + original.Name);
            return code;
        }
    }
}
