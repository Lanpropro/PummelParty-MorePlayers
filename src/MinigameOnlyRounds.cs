using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class MinigameOnlyRounds
    {
        // The game increments the counter on entering each preview, including the final scoreboard.
        // For N playable rounds the finish screen must be preview N+1. Keep the displayed total N.
        internal static int FinalPreview() => GameManager.MinigameModeCount +
            (Plugin.BoardTest && LobbyRules.MinigamesOnly ? 1 : 0);

        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> Targets()
        {
            yield return AccessTools.Method(typeof(GameBoardController), "Update");
            yield return AccessTools.Method(typeof(MinigameOnlySceneController), "SetNextMinigame");
            yield return AccessTools.Method(typeof(MinigameOnlySceneController), "SetTime");
        }

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> PreviewLimit(IEnumerable<CodeInstruction> instructions)
        {
            var getter = AccessTools.PropertyGetter(typeof(GameManager), "MinigameModeCount");
            var code = new List<CodeInstruction>(instructions);
            // The second call in SetTime supplies the denominator of the localized round label.
            int i = code.FindIndex(c => c.Calls(getter));
            if (i < 0) throw new System.InvalidOperationException("Missing native minigame preview limit");
            code[i].operand = AccessTools.Method(typeof(MinigameOnlyRounds), nameof(FinalPreview));
            return code;
        }
    }

    [HarmonyPatch(typeof(GameBoardController), "SetMinigameOnlyNextMinigame")]
    internal static class MinigameOnlyDraw
    {
        // The native fallback draws a disabled game when the last selected mod fails to load.
        // Keep the native preview action, which ignores the ID on the final scoreboard.
        [HarmonyPrefix]
        private static bool Prefix(GameBoardController __instance)
        {
            if (!Plugin.BoardTest || !LobbyRules.MinigamesOnly) return true;
            __instance.QueueAction(new ActionSetupMinigameOnlyLobby(Next(__instance.CurTurnNum)));
            return false;
        }

        private static ulong Next(int completed)
        {
            if (completed < GameManager.MinigameModeCount)
            {
                var game = GameManager.GetRandomMinigame();
                if (game != null) return game.MinigameID;
                Debug.LogWarning("[MorePlayers] All selected games failed to load. Ending minigames only.");
                GameManager.MinigameModeCount = completed;
                return 0;
            }
            var ids = GameManager.PossibleMinigameIDs;
            return ids.Count == 0 ? 0 : ids[0];
        }
    }
}
