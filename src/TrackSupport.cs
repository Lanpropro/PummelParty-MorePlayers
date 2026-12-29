using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using LlockhamIndustries.Decals;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class TrackSupport
    {
        private static bool Playing(ushort id) =>
            MinigameEntry.Playing && GameManager.CurrentMinigameDef.MinigameID == id;

        // Sidestep Slope owns eight projected distance markers in the scene.
        // Its original loops continue to manage the first eight.
        [HarmonyPostfix, HarmonyPatch(typeof(SidestepSlopeController), "InitializeMinigame")]
        private static void Lines(ref Transform[] ___scoreLines)
        {
            if (!Playing(20)) return;
            Array.Resize(ref ___scoreLines, Plugin.MatchSize);
            var template = ___scoreLines[7];
            for (int i = 8; i < ___scoreLines.Length; i++)
            {
                var line = ___scoreLines[i] = Object.Instantiate(template, template.parent, false);
                line.name = "Line" + i;
                var projection = line.GetComponent<ProjectionRenderer>();
                projection.SetColor(1, GameManager.GetPlayerAt(i).Color.skinColor1);
                projection.UpdateProperties();
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(SidestepSlopeController), "Update")]
        private static void Distances(SidestepSlopeController __instance, Transform[] ___scoreLines)
        {
            if (___scoreLines.Length <= 8 || __instance.State != MinigameControllerState.Playing || !Playing(20)) return;
            for (int i = 8; i < ___scoreLines.Length; i++)
            {
                var player = (SidestepSlopePlayer)__instance.GetPlayer(i);
                ___scoreLines[i].localPosition = new Vector3(player.furthest.Value, .09f, 0);
            }
        }

        internal static int FinishSlots() => Playing(48) ? Plugin.MatchSize : 8;

        // Keep the distance score and the game's order of finish. A fixed base of
        // eight would subtract points from players finishing after ninth.
        [HarmonyTranspiler, HarmonyPatch(typeof(RollyRagdollsPlayer), "Update")]
        private static IEnumerable<CodeInstruction> FinishBonus(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            int index = code.FindIndex(i => i.opcode == OpCodes.Ldc_I4_8);
            if (index < 0 || index + 2 >= code.Count || code[index + 2].opcode != OpCodes.Sub ||
                code.FindLastIndex(i => i.opcode == OpCodes.Ldc_I4_8) != index)
                throw new InvalidOperationException("Unexpected Rolly Ragdolls finish bonus");
            code[index].opcode = OpCodes.Call;
            code[index].operand = AccessTools.Method(typeof(TrackSupport), nameof(FinishSlots));
            return code;
        }

        // Both tracks fit six cars across. Keep short rows centered.
        internal static Vector3[] Grid(int count, Vector3 step, Func<int, int, Vector3> rowCenter)
        {
            var points = new Vector3[count];
            int rows = (count + 5) / 6;
            int slot = 0;
            for (int row = 0; row < rows; row++)
            {
                int width = count / rows + (row < count % rows ? 1 : 0);
                var center = rowCenter(row, rows);
                for (int col = 0; col < width; col++)
                    points[slot++] = center + step * (col - (width - 1) * .5f);
            }
            return points;
        }

        // Miniature Motors has a wall just behind the grid. Straddle the start line
        // instead of putting the third row against that wall.
        internal static bool Cars(MinigameController controller, int count)
        {
            if (!(controller is CarsController) || !Playing(21)) return false;
            if (controller.spawnPositionType != MinigameSpawnPositionType.Spread) return true;
            var points = controller.SpawnPoints;
            var first = points[0];
            var across = points[points.Length - 1].position - first.position;
            var center = first.position + across * .5f;
            var grid = Grid(count, across / 5f,
                (row, rows) => center + first.forward * (((rows - 1) * .5f - row) * 4.6f));
            var slots = new Transform[count];
            for (int i = 0; i < count; i++)
            {
                var slot = slots[i] = new GameObject("MorePlayersCar" + i).transform;
                slot.SetParent(first.parent, false);
                slot.SetPositionAndRotation(grid[i], first.rotation);
            }
            controller.SpawnPoints = slots;
            controller.spawnPositionType = MinigameSpawnPositionType.Default;
            return true;
        }

        // Rusty Racers supplies its own spawn positions, bypassing FindSpawnPoints.
        // The native track curves and rises behind its 4.2-unit start line.
        internal static Vector3[] RaceGrid(RacerRespawnPointGenerator track, int count)
        {
            var original = track.spawn_points;
            var step = (original[original.Length - 1] - original[0]) / 5f;
            return Grid(count, step, (row, rows) => track.respawn_points[track.spawn_index + row].spawn_point);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(RacerController), "InitializeMinigame")]
        private static void RaceStart(RacerController __instance, ref int[] ___highestIndex,
            ref int[] ___lastLap, ref int[] ___positions)
        {
            if (!Playing(10)) return;
            int n = Plugin.MatchSize;
            Array.Resize(ref ___highestIndex, n);
            Array.Resize(ref ___lastLap, n);
            Array.Resize(ref ___positions, n);
            var track = __instance.Root.GetComponentInChildren<RacerRespawnPointGenerator>();
            track.spawn_points = RaceGrid(track, n);
            __instance.spawnPositionType = MinigameSpawnPositionType.Default;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(RacerController), "StartMinigame")]
        private static void RaceBar(RacerController __instance, GameObject[] ___individualUIElements)
        {
            if (!Playing(10)) return;
            var portraits = __instance.GetComponent<ExtraPortraits>();
            portraits.Capture(0);
            for (int i = 0; i < ___individualUIElements.Length; i++)
            {
                var icon = ___individualUIElements[i].GetComponent<RawImage>();
                icon.texture = portraits.Atlas(i);
                if (PlayerCue.IsHumanHere(GameManager.GetPlayerAt(i))) PlayerCue.Portrait(icon.rectTransform);
            }
        }
    }
}
