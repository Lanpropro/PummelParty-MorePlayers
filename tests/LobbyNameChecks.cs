using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using HarmonyLib;
using ZP.Net;
using Lobby = MultiplayerLobbyController;
using Slot = UIMultiplayerLobbySlot;

namespace GameJam.MorePlayers
{
    internal static class LobbyNameChecks
    {
        internal static void Run()
        {
            var lobby = (Lobby)FormatterServices.GetUninitializedObject(typeof(Lobby));
            var slot = (Slot)FormatterServices.GetUninitializedObject(typeof(Slot));
            GC.SuppressFinalize(lobby);
            GC.SuppressFinalize(slot);
            var status = new NetArray<bool>(Plugin.Seats);
            var names = new NetArray<string>(Plugin.Seats);
            var old = new PlayerName("Old", NameStatus.BeingEdited, true);
            var saved = new PlayerName("Alex", NameStatus.Free, true);
            var history = new List<PlayerName> { old, saved };
            void Set(string field, object value) => AccessTools.Field(typeof(Lobby), field).SetValue(lobby, value);
            Set("slot_status", status);
            Set("slot_ready", new NetArray<bool>(Plugin.Seats));
            Set("slot_names", names);
            Set("m_names", history);
            slot.slot_index = 9;
            slot.PlayerName = slot.VisiblePlayerName = old;
            slot.PlayerNameBeingEdited = new PlayerName("Alex", NameStatus.BeingEdited, true);
            status.GetData()[9] = true;
            names.GetData()[9] = "Old";
            names.GetData()[15] = "Alex";
            status.GetData()[15] = true;
            if (LobbyNames.SelectSaved(lobby, slot, "Alex") || LobbyNames.Available(lobby, 9, " ") ||
                LobbyNames.Available(lobby, -1, "Alex") || LobbyNames.Available(lobby, 16, "Alex") ||
                LobbyNames.Available(lobby, 8, "New") || !LobbyNames.Available(lobby, 9, "Old"))
                throw new Exception("Name validation must check occupied remote slots and exclude self");
            status.GetData()[15] = false;
            if (!LobbyNames.SelectSaved(lobby, slot, "Alex") || slot.VisiblePlayerName != saved ||
                slot.PlayerNameBeingEdited != null || old.usageStatus != NameStatus.InUse ||
                old.nameText != "Old" || history.Count != 2)
                throw new Exception("Reuse a free saved name without changing history or applying early");
            slot.VisiblePlayerName = old;
            saved.usageStatus = NameStatus.BeingEdited;
            if (LobbyNames.SelectSaved(lobby, slot, "Alex") || LobbyNames.SelectSaved(lobby, slot, "New"))
                throw new Exception("Keep reserved names and native new-name handling");
            System.Console.WriteLine("PASS reuse saved lobby names across rooms and reject live name conflicts");
        }
    }
}
