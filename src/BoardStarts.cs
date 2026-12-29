using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class BoardStarts
    {
        // Finder reserves IDs 200 and up for real players. The native byte
        // count can already have wrapped by the time SpawnFakes receives it.
        [HarmonyPrefix, HarmonyPatch(typeof(FinderController), "SpawnFakes")]
        private static void Fakes(ref byte fakesToSpawn, byte finderID)
        {
            if (MinigameEntry.Playing && GameManager.PlayingTeamMode &&
                GameManager.GetTeamWithID(finderID).GetTeamMemberCount() > 7) fakesToSpawn = 200;
        }

        // Only the water shader's effect slot is reused, never a player ID.
        [HarmonyPrefix, HarmonyPatch(typeof(SharkBloodSplatterHandler), "ActivateBlood")]
        private static void Splatter(ref int playerID)
        {
            if (playerID >= 8 && MinigameEntry.Playing) playerID %= 8;
        }

        // Keep eight barrels per volley, alternating targeted and random as in
        // the original. Rotate the four targeted throws across all players.
        [HarmonyPrefix, HarmonyPatch(typeof(VoxelTowerController), "CreateBomb", new[] { typeof(short) })]
        private static void Target(ref short player_slot, short ___bomb_id)
        {
            if (player_slot >= 0 && MinigameEntry.Playing)
                player_slot = (short)((___bomb_id / 2) % GameManager.PlayerCount);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(VoxelTowerPlayer), "UpdateTargets")]
        private static void ExtraTargets(VoxelTowerPlayer __instance, VoxelTowerController ___minigameController,
            List<int> ___targetSlots)
        {
            if (!MinigameEntry.Playing) return;
            for (int i = 8; i < GameManager.PlayerCount; i++)
                if (i != __instance.OwnerSlot && GameManager.IsPlayerInSlot(i) && !___minigameController.GetPlayer(i).IsDead)
                    ___targetSlots.Add(i);
        }

        // Both Lightning rows sit on a floor spanning x = -13 to +13. At
        // most count - 1 players share a row. Leave the holder selection and
        // both native centering calculations alone.
        internal static float LightningStep(int count) => Math.Min(2f, 20f / (count - 2));
        private static float Spacing() => MinigameEntry.Playing ? LightningStep(GameManager.PlayerCount) : 2f;

        [HarmonyTranspiler, HarmonyPatch(typeof(LightningController), "InitializeMinigame")]
        private static IEnumerable<CodeInstruction> Lightning(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            int index = code.FindIndex(i => i.opcode == OpCodes.Ldc_R4 && (float)i.operand == 2f);
            if (index < 0 || index + 1 >= code.Count || code[index + 1].opcode != OpCodes.Stloc_2)
                throw new InvalidOperationException("Unexpected Lightning starting positions");
            code[index].opcode = OpCodes.Call;
            code[index].operand = AccessTools.Method(typeof(BoardStarts), nameof(Spacing));
            return code;
        }

        // Native eight-player starts come in four pairs, one per side. Keep both
        // the side order and the authored height and facing of every pair.
        internal static Vector3 Side(Vector3 first, Vector3 second, int i, int count)
        {
            int members = (count + 3 - i % 4) / 4;
            var across = second - first;
            float step = Mathf.Max(1f, across.magnitude / (members - 1));
            return (first + second) * .5f + across.normalized * ((i / 4 - .5f * (members - 1)) * step);
        }

        // Stay inside the authored rectangle, whether on the ground or in the air.
        internal static Vector3 Grid(Vector3 origin, Vector3 right, Vector3 bottom, int i, int count)
        {
            int rows = (count + 3) / 4;
            int row = i % rows;
            int columns = (count + rows - 1 - row) / rows;
            return origin + (right - origin) * ((float)(i / rows) / (columns - 1))
                + (bottom - origin) * ((float)row / (rows - 1));
        }

        internal static bool Expand(MinigameController controller, int count)
        {
            bool race = controller is PlanesRaceController;
            bool grid = race || controller is WinterMazeController;
            bool planes = controller is PlanesController;
            if (!grid && !planes && !(controller is TreasureHuntController) && !(controller is BarnBrawlController))
                return false;
            if (controller.SpawnPoints.Length >= count) return true;
            var source = controller.Root.transform.Find(planes || race ? "SpawnPoints" : "SpawnPoints8");
            if (source == null || source.childCount != 8) return false;
            var points = new Transform[count];
            for (int i = 0; i < count; ++i)
            {
                var first = source.GetChild(grid ? 0 : i % 4);
                var rotation = first.rotation;
                Vector3 position;
                if (planes)
                {
                    // PlaneBase.GetRespawnTransform uses this circle, looking in.
                    rotation = Quaternion.AngleAxis(360f * i / count, Vector3.up);
                    position = new Vector3(0f, 100f, 172f) + rotation * Vector3.back * 500f;
                }
                else if (race)
                    position = Grid(source.GetChild(4).position, source.GetChild(6).position, source.GetChild(7).position, i, count);
                else if (grid)
                    position = Grid(first.position, source.GetChild(1).position, source.GetChild(2).position, i, count);
                else
                    position = Side(first.position, source.GetChild(i % 4 + 4).position, i, count);
                var point = new GameObject("MorePlayersSpawn" + i).transform;
                point.SetParent(source, false);
                point.SetPositionAndRotation(position, rotation);
                points[i] = point;
            }
            controller.SpawnPoints = points;
            return true;
        }
    }
}
