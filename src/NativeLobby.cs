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
        private const int PageSize = 8;
        private static readonly FieldInfo RoomType = AccessTools.Field(typeof(UIController), "m_lobbyTypeDropdown");
        private static readonly FieldInfo Tabs = AccessTools.Field(typeof(UIController), "lobbyOptionTabs");
        private static readonly FieldInfo OptionText = AccessTools.Field(typeof(LobbyOptionTab), "m_text");
        private static readonly TMP_Dropdown.OptionData Friends = new TMP_Dropdown.OptionData("仅限好友 · 16人");
        private static readonly TMP_Dropdown.OptionData Invite = new TMP_Dropdown.OptionData("仅限邀请 · 16人");
        private static UIController ui;
        private static LobbyOptionTab pager;
        private static BasicButtonBase loadSave;
        private static int offset;
        private static int previousSeat = -1;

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
                ui.DisableMainMenuUI();
                loadSave = (BasicButtonBase)AccessTools.Field(typeof(UIController), "lobbyLoadSaveBtn").GetValue(ui);
                foreach (var tab in (LobbyOptionTab[])Tabs.GetValue(ui))
                {
                    tab.SetOption(lobby.GetLobbyOption(tab.lobbyOption));
                    if (tab.lobbyOption == LobbyOption.MaxPlayers) pager = tab;
                }
                ulong map = lobby.GetLobbyOption(LobbyOption.Map);
                ui.SetLobbyOption(LobbyOption.Map, map < 1024 ? map : 0);
                ui.SetLobbyOption(LobbyOption.GameMode, 0);
                ShowPage(lobby, 0);
            }
            // The game's delayed opening animation enables Load again after setup.
            if (loadSave != null && loadSave.CurState == ButtonState.Enabled) loadSave.SetState(ButtonState.Disabled);
            int seat = Plugin.MySeat(lobby);
            if (seat >= 0 && previousSeat != seat && seat / PageSize != offset / PageSize)
                ShowPage(lobby, seat / PageSize * PageSize);
            previousSeat = seat;
            if (Input.GetKeyDown(KeyCode.PageUp) || Input.GetKeyDown(KeyCode.PageDown))
                ShowPage(lobby, PageSize - offset);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(LobbyOptionTab), "IncrementOption")]
        private static bool ChangePage(LobbyOptionTab __instance)
        {
            if (!Plugin.Active) return true;
            if (ui != null && __instance == pager) ShowPage(GameManager.LobbyController, PageSize - offset);
            return false;
        }

        // The native menu locks all lobby options for guests after its opening animation.
        [HarmonyPostfix, HarmonyPatch(typeof(UIController), "DisableMainMenuUI")]
        private static void KeepGuestPager()
        {
            if (Plugin.Active && pager != null) pager.SetInteractable(true);
        }

        private static void ShowPage(Lobby lobby, int first)
        {
            offset = first;
            for (int i = 0; i < PageSize; i++)
            {
                var slot = ui.lobby_slots[i];
                slot.Reset();
                slot.slot_index = i + offset;
            }
            pager.SetInteractable(true);
            ((TMP_Text)OptionText.GetValue(pager)).text = offset == 0 ? "16 (1/2)" : "16 (2/2)";
            lobby.UpdateAddAIButton();
        }

        // Only the view is paged. Native lobby buttons use the actual seat ID.
        [HarmonyPrefix, HarmonyPatch(typeof(MultiplayerLobbyScene), "SetSlotBackgroundColor")]
        private static void Background(ref int slotIndex)
        {
            if (Plugin.Active && slotIndex >= PageSize) slotIndex -= PageSize;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Lobby), "UpdateLobbyUI")]
        private static bool Refresh(Lobby __instance, IPlatformUser[] ___slot_user,
            NetArray<byte> ___slot_hat, NetArray<byte> ___slot_team)
        {
            if (!Plugin.Active) return true;
            if (ui == null || Plugin.Closing || NetSystem.MyPlayer == null) return false;
            var lobby = __instance;
            for (int i = 0; i < PageSize; i++)
            {
                int s = offset + i;
                var slot = ui.lobby_slots[i];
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
            ui.SetStartGameButtonState(ButtonState.Disabled);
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
            if (__state >= PageSize)
            {
                // The game has only eight bot names. Reuse native localized names with a seat suffix.
                int other = __state - PageSize;
                string name = __instance.GetSlotName(__instance.SlotIsAI(other) ? other : __state);
                __instance.SetSlotName((short)__state, name + $" {__state + 1:00}");
            }
            int first = __state / PageSize * PageSize;
            if (ui != null && first != offset) ShowPage(__instance, first);
        }

        internal static void Restore()
        {
            if (ui != null)
            {
                for (int i = 0; i < ui.lobby_slots.Length; i++) ui.lobby_slots[i].slot_index = i;
                foreach (var tab in (LobbyOptionTab[])Tabs.GetValue(ui)) tab.SetInteractable(true);
            }
            ui = null;
            pager = null;
            loadSave = null;
            offset = 0;
            previousSeat = -1;
        }
    }
}
