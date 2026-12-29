using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class ElementSupport
    {
        // The eight rune platforms are 2.85 units wide. Split each occupied
        // pair across its platform, at equal distance from the arena.
        internal static Vector3 Offset(Vector3 center) =>
            (Mathf.Abs(center.x) > Mathf.Abs(center.z) ? Vector3.forward : Vector3.right) * .6f;

        internal static bool Expand(MinigameController controller, int count)
        {
            if (!(controller is ElementalMagesController) || !GameManager.PlayingTeamMode) return false;
            var points = controller.SpawnPoints;
            if (points.Length >= count) return true;
            Array.Resize(ref points, count);
            for (int i = 8; i < count; i++)
            {
                var first = points[i - 8];
                var second = points[i] = Object.Instantiate(first, first.parent, false);
                var offset = Offset(first.position);
                first.position -= offset;
                second.position += offset;
            }
            controller.SpawnPoints = points;
            // Achievement flags are indexed by player even in team games.
            AccessTools.Field(typeof(ElementalMagesController), "m_playerGotAchievement")
                .SetValue(controller, new bool[count]);
            return true;
        }

        private static int Channels()
        {
            int n = GameManager.PlayerCount;
            return Plugin.BoardTest && Plugin.SupportsSize(n) && GameManager.PlayingTeamMode
                ? GameManager.GetActiveGameTeamCount() : n;
        }

        // Footprints and crystals already paint by active team index. Only
        // the final eight-channel readback incorrectly loops over every player.
        [HarmonyTranspiler, HarmonyPatch(typeof(TerritorySystem), "LateUpdate")]
        private static IEnumerable<CodeInstruction> Readback(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var count = AccessTools.PropertyGetter(typeof(GameManager), "PlayerCount");
            int index = code.FindLastIndex(i => i.Calls(count));
            if (index < 0 || index + 1 >= code.Count ||
                (code[index + 1].opcode != OpCodes.Blt_S && code[index + 1].opcode != OpCodes.Blt))
                throw new InvalidOperationException("Unexpected territory score loop");
            code[index].operand = AccessTools.Method(typeof(ElementSupport), nameof(Channels));
            return code;
        }
    }
}
