using HarmonyLib;
using Lobby = MultiplayerLobbyController;
using Slot = UIMultiplayerLobbySlot;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class LobbyNames
    {
        // Names is the local saved list. Remote players are only visible in the live slots.
        internal static bool Available(Lobby lobby, int seat, string text)
        {
            if (string.IsNullOrWhiteSpace(text) || seat < 0 || seat >= Plugin.Seats ||
                ReferenceEquals(lobby, null) || !Plugin.HasTestSlots(lobby) || !lobby.SlotStatus(seat)) return false;
            for (int i = 0; i < Plugin.Seats; i++)
                if (i != seat && lobby.SlotStatus(i) && lobby.GetSlotName(i) == text) return false;
            return true;
        }

        private static PlayerName Saved(Lobby lobby, Slot slot, string text)
        {
            foreach (var name in lobby.Names)
            {
                if (name.nameText != text) continue;
                if (name.shouldBeSavedToDisk && (name.usageStatus == NameStatus.Free ||
                    (name.usageStatus == NameStatus.InUse && name == slot.PlayerName) ||
                    (name.usageStatus == NameStatus.BeingEdited && name == slot.VisiblePlayerName))) return name;
                return null;
            }
            return null;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Slot), "IsAValidName")]
        private static void Validate(Slot __instance, string text, ref bool __result)
        {
            if (!Plugin.Active) return;
            var lobby = GameManager.LobbyController;
            __result = Available(lobby, __instance.slot_index, text) &&
                (__result || Saved(lobby, __instance, text) != null);
        }

        // Selecting an existing entry must neither add a duplicate nor rename the old entry.
        internal static bool SelectSaved(Lobby lobby, Slot slot, string text)
        {
            if (!Available(lobby, slot.slot_index, text)) return false;
            var saved = Saved(lobby, slot, text);
            if (saved == null) return false;
            var previous = slot.VisiblePlayerName;
            if (previous != null && previous.usageStatus == NameStatus.BeingEdited)
                previous.usageStatus = previous == slot.PlayerName ? NameStatus.InUse : NameStatus.Free;
            slot.VisiblePlayerName = saved;
            slot.PlayerNameBeingEdited = null;
            return true;
        }

        private static bool Finish(Slot slot, string text)
        {
            if (!Plugin.Active || !SelectSaved(GameManager.LobbyController, slot, text)) return true;
            slot.PlayerObject.gameObject.SetActive(true);
            slot.SetCurrentWindow(slot.name_wnd);
            GameManager.LobbyController.UpdateSlotNameButtons();
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(LobbySlotButton), "FinishAddingNewName")]
        private static bool Add(Slot ___slot) => Finish(___slot, ___slot.PlayerNameBeingEdited?.nameText);

        [HarmonyPrefix, HarmonyPatch(typeof(LobbySlotButton), "FinishEditingName")]
        private static bool Edit(Slot ___slot, string updatedName) => Finish(___slot, updatedName);

        [HarmonyPrefix, HarmonyPatch(typeof(LobbySlotButton), "OnSubmit")]
        private static bool Apply(LobbySlotButton __instance, Slot ___slot)
        {
            if (!Plugin.Active || __instance.action != LobbySlotAction.LeaveNameWindow ||
                Available(GameManager.LobbyController, ___slot.slot_index, ___slot.VisiblePlayerName?.nameText)) return true;
            Plugin.Notify("该名称已被房间内其他玩家使用，请选择其他名称。");
            return false;
        }
    }
}
