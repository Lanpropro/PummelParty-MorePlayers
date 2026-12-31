using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class MortarSupport
    {
        internal static int Stride() =>
            MinigameEntry.Playing && GameManager.CurrentMinigameDef.MinigameID == 29 ? Plugin.MatchSize : 8;

        // PatternCycle indexes both the arrows and the lethal cells by slot.
        // Remote actors can finish registering in a different order.
        [HarmonyPrefix, HarmonyPatch(typeof(MinigameController), "OnPlayersReady")]
        private static void OrderPlayers(MinigameController __instance)
        {
            if (!Plugin.FriendsMatch || !(__instance is MortarMayhemController)) return;
            var players = __instance.players;
            if (players.Count > 8 && players.Count == Stride() &&
                players.TrueForAll(p => p.GamePlayer.GlobalID == p.OwnerSlot))
                players.Sort((a, b) => a.OwnerSlot.CompareTo(b.OwnerSlot));
        }

        // Colliders includes the floor, all partitions and the native NavMeshSurface.
        // Its OnEnable registers the baked surface at the duplicate's position.
        internal static bool Expand(MinigameController controller, int count)
        {
            if (!(controller is MortarMayhemController) || !Plugin.SupportsSize(count) || count != Stride()) return false;
            var original = controller.SpawnPoints;
            if (original.Length >= count) return true;
            var root = controller.Root.transform;
            var area = root.Find("Colliders");
            var offset = Vector3.right * 128f;
            Object.Instantiate(area, area.position + offset, area.rotation, root);
            int local = StationSupport.Focus(root, "CameraParent8Player", offset, "8PlayerMap");
            var points = new Transform[count];
            for (int lane = 0; lane < count; ++lane)
            {
                var source = original[lane % 8];
                points[StationSupport.PlayerAtLane(lane, local)] = lane < 8 ? source :
                    Object.Instantiate(source, source.position + offset, source.rotation, source.parent);
            }
            controller.SpawnPoints = points;
            return true;
        }

        // InitializeMinigame resets basePositions after FindSpawnPoints. Install the
        // final grid just before the original 5 x 5 explosion loop reads it.
        [HarmonyPrefix, HarmonyPatch(typeof(MortarMayhemController), "CreateExplosionObjects")]
        private static void Grids(MortarMayhemController __instance, ref Vector3[] ___basePositions,
            ref byte[] ___m_tempCurX, ref byte[] ___m_tempCurY)
        {
            int count = Stride();
            if (count == 8) return;
            Array.Resize(ref __instance.curX, count);
            Array.Resize(ref __instance.curY, count);
            Array.Resize(ref ___m_tempCurX, count);
            Array.Resize(ref ___m_tempCurY, count);
            for (int i = 8; i < count; ++i) __instance.curX[i] = __instance.curY[i] = 2;
            float height = ___basePositions[0].y;
            ___basePositions = Array.ConvertAll(__instance.SpawnPoints, point =>
                new Vector3(point.position.x, height, point.position.z));
        }

        // The server allocates and fills a step-major array. Both arrow display
        // and movement must read that exact stride, even after a player dies.
        [HarmonyTranspiler, HarmonyPatch(typeof(MortarMayhemController), "Update")]
        private static IEnumerable<CodeInstruction> Generate(IEnumerable<CodeInstruction> instructions) =>
            ReplaceStride(instructions, 1, 2);

        [HarmonyTranspiler, HarmonyPatch(typeof(MortarMayhemController), "PatternCycle", MethodType.Enumerator)]
        private static IEnumerable<CodeInstruction> Play(IEnumerable<CodeInstruction> instructions) =>
            ReplaceStride(instructions, 2, 0);

        private static IEnumerable<CodeInstruction> ReplaceStride(IEnumerable<CodeInstruction> instructions, int products, int bounds)
        {
            var code = new List<CodeInstruction>(instructions);
            for (int i = 0; i + 1 < code.Count; ++i)
            {
                if (code[i].opcode != OpCodes.Ldc_I4_8) continue;
                var next = code[i + 1].opcode;
                if (next == OpCodes.Mul) --products;
                else if (next == OpCodes.Blt || next == OpCodes.Blt_S) --bounds;
                else continue;
                code[i].opcode = OpCodes.Call;
                code[i].operand = AccessTools.Method(typeof(MortarSupport), nameof(Stride));
            }
            if (products != 0 || bounds != 0) throw new InvalidOperationException("Unexpected Mortar Mayhem pattern layout");
            return code;
        }
    }
}
