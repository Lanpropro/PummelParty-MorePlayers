using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class ModSpawns
    {
        // The editor serializes all eight native seats as 0xff. AllowsAllPlayers()
        // in this build compares against 0x100, so check the actual mask instead.
        internal static bool CanUse(ModPlayerSpawn spawn) =>
            (int)spawn.AllowedPlayers == 0xff && (spawn.PlayerCountMask & ModPlayerCountMask.Eight) != 0;

        internal static bool CanStart(List<ModPlayerSpawn> spawns, int count)
        {
            if (!Plugin.SupportsSize(count)) return false;
            int individual = 0;
            bool shared = false;
            foreach (var spawn in spawns)
            {
                if (!spawn.HasSpawnUsage(ModSpawnUsageType.InitialSpawn) ||
                    (spawn.PlayerCountMask & ModPlayerCountMask.Eight) == 0) continue;
                if (!CanUse(spawn)) return false;
                if (!spawn.SharedSpawn) ++individual;
                else if (spawn.SpawnShape == ModPlayerSpawnShape.Line || spawn.SpawnShape == ModPlayerSpawnShape.Circle)
                    shared = true;
                else return false;
            }
            return shared || individual >= count;
        }

        // Only the mask lookup uses the eight-player layout. DetermineInitialSpawnPoints
        // still spaces the real number of players and consumes each individual point once.
        [HarmonyPrefix, HarmonyPatch(typeof(ModPlayerSpawn), "FilterSpawnsForPlayerCount")]
        private static void Initial(ref int totalPlayers, List<ModPlayerSpawn> spawns)
        {
            if (totalPlayers == Plugin.MatchSize && MinigameEntry.IsEditorTest && CanStart(spawns, totalPlayers))
                totalPlayers = 8;
        }

        // The native caller already separates initial and respawn lists. Keep its
        // seeded respawn choice, ordering, terrain snapping and original transforms.
        [HarmonyPrefix, HarmonyPatch(typeof(ModPlayerSpawn), "FilterSpawnPointsPlayerIndex")]
        private static bool ExtraSeats(int index, List<ModPlayerSpawn> spawns, ref List<ModPlayerSpawn> __result)
        {
            if (index < 8 || index >= Plugin.MatchSize || !MinigameEntry.IsEditorTest) return true;
            __result = spawns.FindAll(CanUse);
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ModPlayerSpawn), "DetermineInitialSpawnPoints")]
        private static void SpreadLine(int totalPlayers, Vector3[] positions, Quaternion[] rotations, List<ModPlayerSpawn> spawns)
        {
            if (totalPlayers != Plugin.MatchSize || !MinigameEntry.IsEditorTest || spawns.Count != 1) return;
            Stagger(spawns[0], positions, rotations[0] * Vector3.forward, HasRoom);
        }

        // Keep the authored endpoints and rotations. A blocked landing cancels
        // the whole offset, so nobody gets pushed into the previous row.
        internal static void Stagger(ModPlayerSpawn spawn, Vector3[] positions, Vector3 forward, Func<Vector3, bool> hasRoom)
        {
            if (!CanUse(spawn) || !spawn.SharedSpawn || spawn.SpawnShape != ModPlayerSpawnShape.Line ||
                spawn.SpawnDistribution != ModSpawnDistribution.Step || !Plugin.SupportsSize(positions.Length)) return;
            const float diameter = .8f;
            float spacing = spawn.LineLength / (positions.Length - 1);
            if (spacing >= diameter || spacing < diameter * .5f || Mathf.Abs(forward.y) > .01f) return;
            var offset = forward * diameter;
            for (int i = 1; i < positions.Length; i += 2)
                if (!hasRoom(positions[i] + offset)) return;
            for (int i = 1; i < positions.Length; i += 2)
                positions[i] += offset;
        }

        private static bool HasRoom(Vector3 center)
        {
            const float radius = .4f;
            float half = GameManager.PlayerHeight * .5f;
            int mask = EditorSystem.spawnRaycastLayers;
            var feet = center - Vector3.up * half;
            if (!Physics.Raycast(feet + Vector3.up * .25f, Vector3.down, out var hit, .5f, mask, QueryTriggerInteraction.Ignore) ||
                hit.normal.y < .95f || Mathf.Abs(hit.point.y + .05f - feet.y) > .04f) return false;
            var extent = Vector3.up * (half - radius);
            return !Physics.CheckCapsule(center - extent, center + extent, radius, mask, QueryTriggerInteraction.Ignore);
        }
    }
}
