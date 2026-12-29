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

        // These two built-in layouts can exhaust their independent starts. Never
        // infer an equivalent layout from the point count of a Workshop map.
        internal static bool KnownPoints(MinigameDefinition def, List<ModPlayerSpawn> spawns)
        {
            if (ReferenceEquals(def, null) || !def.isWorkshop || !def.isInternalMod) return false;
            bool arena = def.MinigameID == 514 && spawns.Count == 8;
            bool house = def.MinigameID == 516 && spawns.Count == 11;
            if (!arena && !house) return false;
            var usage = arena ? ModSpawnUsageType.InitialSpawn : ModSpawnUsageType.InitialSpawn | ModSpawnUsageType.Respawn;
            int seats = 0;
            foreach (var spawn in spawns)
            {
                if (spawn.SharedSpawn || spawn.SpawnShape != ModPlayerSpawnShape.Point ||
                    spawn.SpawnUsageType != usage || (int)spawn.PlayerCountMask != 0xff ||
                    !(arena ? spawn.AllowsSingularPlayer() : CanUse(spawn))) return false;
                seats |= (int)spawn.AllowedPlayers;
            }
            return seats == 0xff;
        }

        // Only the mask lookup uses the eight-player layout. DetermineInitialSpawnPoints
        // still spaces the real number of players and consumes each individual point once.
        [HarmonyPrefix, HarmonyPatch(typeof(ModPlayerSpawn), "FilterSpawnsForPlayerCount")]
        private static void Initial(ref int totalPlayers, List<ModPlayerSpawn> spawns)
        {
            if (totalPlayers == Plugin.MatchSize && MinigameEntry.IsEditorTest &&
                (CanStart(spawns, totalPlayers) || KnownPoints(GameManager.CurrentMinigameDef, spawns)))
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
        private static void SpreadStarts(int totalPlayers, Vector3[] positions, Quaternion[] rotations, List<ModPlayerSpawn> spawns)
        {
            if (totalPlayers != Plugin.MatchSize || !MinigameEntry.IsEditorTest) return;
            if (spawns.Count == 1)
                Stagger(spawns[0], positions, rotations[0] * Vector3.forward, HasRoom);
            else if (totalPlayers > spawns.Count && KnownPoints(GameManager.CurrentMinigameDef, spawns))
                FillStarts(spawns.Count, positions, rotations,
                    spawns.Count == 11 ? ModAINavigation.Nodes.ConvertAll(node => node.transform.position) : null, HasRoom);
        }

        // Preserve the game's first 8 fixed or 11 randomly assigned starts on
        // every round. Only fill the entries the native loop left unassigned.
        private static readonly int[] ArenaNeighbors = { 4, 5, 6, 7, 2, 3, 0, 1 };

        internal static void FillStarts(int assigned, Vector3[] positions, Quaternion[] rotations,
            List<Vector3> nodes, Func<Vector3, bool> hasRoom)
        {
            for (int i = assigned; i < positions.Length; ++i)
            {
                int anchor = i - assigned;
                var landing = positions[anchor];
                rotations[i] = rotations[anchor];
                if (assigned == 8)
                {
                    // Aftershock Arena alternates the two platforms. Pair each
                    // cardinal point with the next on that same platform.
                    var midpoint = (positions[anchor] + positions[ArenaNeighbors[anchor]]) * .5f;
                    if (hasRoom(midpoint)) landing = midpoint;
                }
                else
                {
                    // House Hunting is single-level. Prefer open navigation
                    // nodes far from everyone already placed, including extras.
                    float best = 4f;
                    foreach (var node in nodes)
                    {
                        var candidate = new Vector3(node.x, landing.y, node.z);
                        float nearest = float.MaxValue;
                        for (int j = 0; j < i; ++j)
                            nearest = Mathf.Min(nearest, (candidate - positions[j]).sqrMagnitude);
                        if (nearest <= best || !hasRoom(candidate)) continue;
                        best = nearest;
                        landing = candidate;
                    }
                }
                if (landing == positions[anchor])
                {
                    // A blocked candidate must never leave a player at world zero.
                    foreach (var direction in new[] { Vector3.forward, Vector3.right, Vector3.left, Vector3.back })
                    {
                        var nearby = landing + rotations[anchor] * direction;
                        if (!hasRoom(nearby)) continue;
                        landing = nearby;
                        break;
                    }
                    if (landing == positions[anchor])
                        Debug.LogWarning("[MorePlayers] Blocked extra start, using native point for seat " + (i + 1));
                }
                positions[i] = landing;
            }
        }

        // Keep the authored endpoints and rotations. A blocked landing cancels
        // the whole offset, so nobody gets pushed into the previous row.
        internal static void Stagger(ModPlayerSpawn spawn, Vector3[] positions, Vector3 forward, Func<Vector3, bool> hasRoom)
        {
            if (!CanUse(spawn) || !spawn.SharedSpawn || spawn.SpawnShape != ModPlayerSpawnShape.Line ||
                spawn.SpawnDistribution != ModSpawnDistribution.Step || !Plugin.SupportsSize(positions.Length)) return;
            const float diameter = .8f;
            float spacing = spawn.LineLength / (positions.Length - 1);
            if (spacing >= diameter || spacing < diameter / 3f || Mathf.Abs(forward.y) > .01f) return;
            // On narrow lines a two-row stagger still overlaps every other player.
            // Test the complete formation before moving any authored start.
            int rows = spacing < diameter * .5f ? 3 : 2;
            Vector3 Target(int i) => positions[i] + forward * (i % rows == 1 ? diameter : -diameter);
            for (int i = 1; i < positions.Length; ++i)
                if (i % rows != 0 && !hasRoom(Target(i))) return;
            for (int i = 1; i < positions.Length; ++i)
                if (i % rows != 0) positions[i] = Target(i);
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
