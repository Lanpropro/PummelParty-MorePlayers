using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using ZP.Net;
using Lobby = MultiplayerLobbyController;
using ButtonState = BasicButtonBase.BasicButtonState;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class NativeLobby
    {
        private const int NativeBotNames = 8;
        private static readonly FieldInfo RoomType = AccessTools.Field(typeof(UIController), "m_lobbyTypeDropdown");
        private static readonly FieldInfo Tabs = AccessTools.Field(typeof(UIController), "lobbyOptionTabs");
        private static readonly FieldInfo OptionText = AccessTools.Field(typeof(LobbyOptionTab), "m_text");
        private static readonly TMP_Dropdown.OptionData Friends = new TMP_Dropdown.OptionData("仅限好友 · 9–16人");
        private static readonly TMP_Dropdown.OptionData Invite = new TMP_Dropdown.OptionData("仅限邀请 · 9–16人");
        private static UIController ui;
        private static BasicButtonBase loadSave;
        private static bool? friends;

        internal static void ConfigureRoomTypes(UIController controller)
        {
            var list = (TMP_Dropdown)RoomType.GetValue(controller);
            if (list == null || list.options.Count < 3) return;
            if (!list.options.Contains(Friends)) list.options.Add(Friends);
            if (!list.options.Contains(Invite)) list.options.Add(Invite);
            if (Input.GetKeyDown(KeyCode.F8) && !SelectRoomType(list) && SessionHooks.IsPrivate(list.value))
                list.value = list.options.IndexOf(list.value == 0 ? Invite : Friends);
        }

        // Never store a custom dropdown index as a Steam visibility setting.
        [HarmonyPrefix, HarmonyPatch(typeof(UIController), "SetLobbyType")]
        private static bool SaveVisibility(TMP_Dropdown ___m_lobbyTypeDropdown)
        {
            var list = ___m_lobbyTypeDropdown;
            if (list.value < 0 || list.value >= list.options.Count) return true;
            var choice = list.options[list.value];
            return choice != Friends && choice != Invite;
        }

        internal static bool SelectRoomType(TMP_Dropdown list)
        {
            var choice = list.options[list.value];
            if (choice != Friends && choice != Invite) return false;
            list.SetValueWithoutNotify(choice == Friends ? 1 : 0);
            return true;
        }

        internal static void Tick(Lobby lobby)
        {
            var controller = lobby.UIController;
            if (controller == null || !controller.MultiplayerLobbyWindow.Visible) return;
            if (ui == null)
            {
                ui = controller;
                foreach (var slot in ui.lobby_slots)
                {
                    slot.gameObject.SetActive(true);
                    slot.Set8PlayerSlots(true);
                }
                LobbyLayout.Create(ui);
                ui.DisableMainMenuUI();
                loadSave = (BasicButtonBase)AccessTools.Field(typeof(UIController), "lobbyLoadSaveBtn").GetValue(ui);
                var tabs = (LobbyOptionTab[])Tabs.GetValue(ui);
                foreach (var tab in tabs)
                {
                    if (tab.lobbyOption == LobbyOption.Map || tab.lobbyOption == LobbyOption.TeamMode)
                    {
                        tab.SetInteractable(NetSystem.IsServer);
                        continue;
                    }
                    tab.SetOption(lobby.GetLobbyOption(tab.lobbyOption));
                    if (tab.lobbyOption == LobbyOption.MaxPlayers) ((TMP_Text)OptionText.GetValue(tab)).text = "16";
                }
                LobbyRules.Initialize(lobby, (TMP_Text)OptionText.GetValue(tabs[(int)LobbyOption.TeamMode]));
                foreach (var option in new[] { LobbyOption.TurnCount, LobbyOption.WinningRelics, LobbyOption.MaxTurnLength })
                    ui.SetLobbyOption(option, lobby.GetLobbyOption(option));
            }
            bool multiplayer = !NetSystem.IsServer || NetSystem.PlayerCount > 1;
            if (friends != multiplayer)
            {
                friends = multiplayer;
                if (multiplayer) LobbyRules.ResetMode();
                var mode = ((LobbyOptionTab[])Tabs.GetValue(ui))[(int)LobbyOption.GameMode];
                mode.SetInteractable(!multiplayer);
                ShowMode(mode);
                lobby.UpdateAddAIButton();
            }
            if (!NetSystem.IsServer) LobbyRules.SyncGuest(lobby);
            // The game's delayed opening animation enables Load again after setup.
            if (loadSave != null && loadSave.CurState == ButtonState.Enabled) loadSave.SetState(ButtonState.Disabled);
            LobbyLayout.Focus(ui, Plugin.MySeat(lobby));
        }

        // Reuse the locked board-mode arrows for a session-local source choice.
        // Do not change the active ruleset or network game mode.
        internal static void ShowMode(LobbyOptionTab tab)
        {
            var label = (TMP_Text)OptionText.GetValue(tab);
            label.text = friends == true ? "好友 · 原版" : LobbyRules.DuoMode ? "双人连动" :
                LobbyRules.IncludeWorkshop ? "棋盘 + 工坊" : "棋盘 · 原版";
        }

        [HarmonyPrefix, HarmonyPatch(typeof(LobbyOptionTab), "IncrementOption")]
        private static bool SettingsLocked(LobbyOptionTab __instance, bool right)
        {
            if (!Plugin.Active) return true;
            if (ui != null && !Plugin.HostPending && !Plugin.Closing && !Plugin.BoardTest && NetSystem.IsServer)
                LobbyRules.Change(GameManager.LobbyController, __instance, right);
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Lobby), "UpdateLobbyUI")]
        private static bool Refresh(Lobby __instance, IPlatformUser[] ___slot_user,
            NetArray<byte> ___slot_hat, NetArray<byte> ___slot_team)
        {
            if (!Plugin.Active) return true;
            if (ui == null || Plugin.Closing || NetSystem.MyPlayer == null) return false;
            var lobby = __instance;
            for (int s = 0; s < Plugin.Seats; s++)
            {
                var slot = ui.lobby_slots[s];
                slot.SetSlotStatus(lobby.SlotStatus(s), lobby.GetSlotName(s), ___slot_user[s], lobby.SlotOwner(s),
                    (byte)lobby.SlotColorId(s), (byte)lobby.SlotSkinId(s), ___slot_hat[s], lobby.SlotCapeId(s),
                    ___slot_team[s], lobby.SlotLocalID(s), lobby.SlotIsAI(s), Plugin.Ready(lobby, s), lobby.BotDifficulty(s));
                slot.UpdateNameButtonStatus();
            }
            for (int i = 0; i < ui.connection_slots.Length; i++)
            {
                bool present = i < NetSystem.PlayerCount;
                ui.connection_slots[i].SetStatus(present, present ? NetSystem.GetPlayerAtIndex(i).Name : "");
            }
            ui.SetStartGameButtonState(Plugin.CanHostMatch(lobby) && LobbyRules.CanStart(lobby)
                ? ButtonState.Enabled : ButtonState.Disabled);
            ui.SetMinigameSettingsButtonState(ButtonState.Disabled);
            ui.SetInviteButtonState(Plugin.HostPending ? ButtonState.Disabled : ButtonState.Enabled);
            ui.SetAddAIButtonState(NetSystem.IsServer && !lobby.SlotsFull() ? ButtonState.Enabled : ButtonState.Disabled);
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Lobby), "AddAI")]
        private static bool AllowBot(Lobby __instance, out int __state)
        {
            __state = -1;
            if (!Plugin.Active) return true;
            if (!NetSystem.IsServer || Plugin.HostPending || Plugin.Closing || Plugin.MySeat(__instance) < 0) return false;
            for (int i = 0; i < Plugin.Seats; ++i)
            {
                if (__instance.SlotStatus(i)) continue;
                __state = i;
                return true;
            }
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Lobby), "AddAI")]
        private static void BotAdded(Lobby __instance, int __state)
        {
            if (!Plugin.Active || __state < 0 || !__instance.SlotIsAI(__state)) return;
            if (__state >= NativeBotNames)
            {
                // The game has only eight bot names. Reuse native localized names with a seat suffix.
                int other = __state - NativeBotNames;
                string name = __instance.GetSlotName(__instance.SlotIsAI(other) ? other : __state);
                __instance.SetSlotName((short)__state, name + $" {__state + 1:00}");
            }
        }

        internal static void Restore()
        {
            if (!Plugin.BoardTest) LobbyRules.Restore();
            LobbyLayout.Restore(ui);
            if (ui != null)
            {
                foreach (var tab in (LobbyOptionTab[])Tabs.GetValue(ui)) tab.SetInteractable(true);
            }
            ui = null;
            loadSave = null;
            friends = null;
        }
    }
}
