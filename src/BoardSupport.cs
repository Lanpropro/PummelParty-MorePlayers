using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class BoardSupport
    {
        private const int NativeSlots = 8;

        [HarmonyPrefix, HarmonyPatch(typeof(GameBoardController), "OnNetInitialize")]
        internal static void ExpandLoadResults(ref ModLoadResult[] ___minigameLoadFailedResults)
        {
            if (!Plugin.BoardTest || ___minigameLoadFailedResults.Length >= Plugin.Seats) return;
            int first = ___minigameLoadFailedResults.Length;
            Array.Resize(ref ___minigameLoadFailedResults, Plugin.Seats);
            for (int i = first; i < Plugin.Seats; i++) ___minigameLoadFailedResults[i] = ModLoadResult.Success;
        }

        // Keep the native inner ring. Stagger the additional players around it.
        internal static Vector3 OuterOffset(int index)
        {
            float angle = (index - NativeSlots + 0.5f) * (2f * Mathf.PI / NativeSlots);
            return new Vector3((float)Math.Cos(angle) * 2.8f, 0f, (float)Math.Sin(angle) * 2.8f);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(BoardNode), "Awake")]
        private static void ExpandNode(BoardNode __instance, ref BoardPlayer[] ___nodeSlots)
        {
            if (!Plugin.BoardTest) return;
            if (___nodeSlots.Length < Plugin.Seats) Array.Resize(ref ___nodeSlots, Plugin.Seats);
            if (__instance.nodeOffsetType != NodeOffsetType.Custom) return;
            int existing = __instance.customNodeOffsets.Length;
            if (existing >= Plugin.Seats) return;
            Array.Resize(ref __instance.customNodeOffsets, Plugin.Seats);
            for (int i = existing; i < Plugin.Seats; i++)
                __instance.customNodeOffsets[i] = i < NativeSlots ? BoardNode.GetSharedNodeOffset(i) : OuterOffset(i);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(BoardNode), "GetSharedNodeOffset")]
        private static bool SharedOffset(int index, ref Vector3 __result)
        {
            if (!Plugin.BoardTest || index < NativeSlots || index >= Plugin.Seats) return true;
            __result = OuterOffset(index);
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Item), "OnNetInitialize")]
        private static void ExpandItem(ref Item.ItemState[] ___networkStates)
        {
            if (Plugin.BoardTest && ___networkStates.Length < Plugin.Seats)
                Array.Resize(ref ___networkStates, Plugin.Seats);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(StatTracker), "ResetStats")]
        private static void AddStats(List<PlayerStats> ___m_trackedPlayers)
        {
            if (!Plugin.BoardTest) return;
            while (___m_trackedPlayers.Count < Plugin.Seats)
                ___m_trackedPlayers.Add(new PlayerStats((short)___m_trackedPlayers.Count));
        }

        internal static void RestoreStats()
        {
            if (!Plugin.BoardTest) return;
            var stats = (List<PlayerStats>)AccessTools.Field(typeof(StatTracker), "m_trackedPlayers").GetValue(null);
            if (stats.Count == Plugin.Seats) stats.RemoveRange(NativeSlots, Plugin.Seats - NativeSlots);
        }

        // Keep experimental turns out of the native save list as well as the file.
        [HarmonyPrefix, HarmonyPatch(typeof(GameBoardController), "Save")]
        private static void IsolateSave(ref bool writeToDisk, out List<GameSave> __state)
        {
            __state = null;
            if (!Plugin.BoardTest) return;
            writeToDisk = false;
            __state = GameManager.Saves;
            GameManager.Saves = new List<GameSave>();
        }

        [HarmonyFinalizer, HarmonyPatch(typeof(GameBoardController), "Save")]
        private static void RestoreSaveList(List<GameSave> __state)
        {
            if (__state != null) GameManager.Saves = __state;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ReconnectManager), "SaveLastConnectionData")]
        private static bool SaveReconnect() => !Plugin.BoardTest;

        [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "SetMinigameWon")]
        private static bool RecordWin() => !Plugin.BoardTest;

        [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "SetMinigameLost")]
        private static bool RecordLoss() => !Plugin.BoardTest;
    }
}
