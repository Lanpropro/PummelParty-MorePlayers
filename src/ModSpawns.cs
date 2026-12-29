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

        // Only reviewed external revisions enter the pool. Keep mixed
        // and shared starts out. The three fixed layouts never respawn during a round.
        internal static bool ExtraPoints(MinigameDefinition def, List<ModPlayerSpawn> spawns)
        {
            if (ReferenceEquals(def, null) || !def.IsWorkshopNotInternal ||
                MinigameEntry.WorkshopVersion(def.MinigameID) == 0 || spawns.Count < 8) return false;
            bool fixedSeats = TwoRows(def.MinigameID);
            int seats = 0;
            foreach (var point in spawns)
            {
                if (point.SharedSpawn || point.SpawnShape != ModPlayerSpawnShape.Point ||
                    !point.HasSpawnUsage(ModSpawnUsageType.InitialSpawn) ||
                    (point.PlayerCountMask & ModPlayerCountMask.Eight) == 0) return false;
                if (fixedSeats ? !point.AllowsSingularPlayer() : !CanUse(point)) return false;
                seats |= (int)point.AllowedPlayers;
            }
            return seats == 255 && (!fixedSeats || spawns.Count == 8);
        }

        private static bool TwoRows(ulong id) => id == 2900244750UL || id == 2907386216UL || id == 2900060318UL;

        // All three maps use IDs 0-3 and 4-7 on two six-unit starting lines.
        // Stay between their endpoints, including when the whole floor moves.
        internal static void SpreadRows(Vector3[] positions, Quaternion[] rotations)
        {
            for (int row = 0; row < 2; row++)
            {
                int first = row * 4;
                int count = (positions.Length + 1 - row) / 2;
                var left = positions[first];
                var right = positions[first + 3];
                for (int j = 0; j < count; ++j)
                {
                    int slot = j < 4 ? first + j : 8 + 2 * (j - 4) + row;
                    positions[slot] = Vector3.Lerp(left, right, (float)j / (count - 1));
                    if (slot >= 8) rotations[slot] = rotations[first];
                }
            }
        }

        // Plinko's eight original points are shuffled along one narrow ledge.
        // Re-space the assigned positions without giving any seat a fixed side.
        internal static void Ledge(Vector3[] positions, Quaternion[] rotations)
        {
            var left = positions[0];
            var right = left;
            for (int i = 1; i < 8; ++i)
            {
                if (positions[i].x < left.x) left = positions[i];
                if (positions[i].x > right.x) right = positions[i];
            }
            for (int i = 0; i < positions.Length; ++i)
            {
                int j = 2 * (i - 8) + 1;
                if (i < 8)
                {
                    int rank = Mathf.RoundToInt((positions[i].x - left.x) * 7f / (right.x - left.x));
                    j = rank + Math.Min(rank, positions.Length - 8);
                }
                positions[i] = Vector3.Lerp(left, right, (float)j / (positions.Length - 1));
                if (i >= 8) rotations[i] = rotations[i - 8];
            }
        }

        // Keep the entire circle within Cube Rodeo's 5 x 5 starting trigger.
        internal static void WidenCircle(Vector3[] positions, Func<Vector3, bool> hasRoom)
        {
            var center = Vector3.zero;
            foreach (var p in positions) center += p;
            center /= positions.Length;
            float radius = .405f / Mathf.Sin(Mathf.PI / positions.Length);
            var targets = new Vector3[positions.Length];
            for (int i = 0; i < positions.Length; ++i)
            {
                var radial = positions[i] - center;
                radial.y = 0;
                var target = center + radial.normalized * radius;
                target.y = positions[i].y;
                if (!hasRoom(target)) return;
                targets[i] = target;
            }
            targets.CopyTo(positions, 0);
        }

        // Keep the original starts. For each unplaced player try an adjacent
        // position on the same floor, with room relative to all previous seats.
        internal static void Nearby(int assigned, Vector3[] positions, Quaternion[] rotations, Func<Vector3, Vector3, bool> canLand)
        {
            var directions = new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
            for (int i = assigned; i < positions.Length; ++i)
            {
                int anchor = i - assigned;
                positions[i] = positions[anchor];
                rotations[i] = rotations[anchor];
                bool placed = false;
                for (int k = 0; k < assigned && !placed; ++k)
                {
                    int j = (anchor + k) % assigned;
                    foreach (var direction in directions)
                    {
                        var candidate = positions[j] + rotations[j] * direction;
                        bool open = true;
                        for (int p = 0; p < i; ++p)
                            if ((positions[p] - candidate).sqrMagnitude < .81f) { open = false; break; }
                        if (!open || !canLand(positions[j], candidate)) continue;
                        positions[i] = candidate;
                        rotations[i] = rotations[j];
                        placed = true;
                        break;
                    }
                }
                if (!placed) Debug.LogWarning("[MorePlayers] Blocked extra start, using native point for seat " + (i + 1));
            }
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
                (CanStart(spawns, totalPlayers) || KnownPoints(GameManager.CurrentMinigameDef, spawns) ||
                 ExtraPoints(GameManager.CurrentMinigameDef, spawns)))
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
            if (spawns.Count == 1 && GameManager.CurrentMinigameDef.MinigameID == 2900987834UL &&
                spawns[0].SpawnShape == ModPlayerSpawnShape.Circle && spawns[0].SpawnDistribution == ModSpawnDistribution.Step)
                WidenCircle(positions, ClearBody);
            else if (spawns.Count == 1)
                Stagger(spawns[0], positions, rotations[0] * Vector3.forward, HasRoom);
            else if (totalPlayers > spawns.Count && ExtraPoints(GameManager.CurrentMinigameDef, spawns))
            {
                if (TwoRows(GameManager.CurrentMinigameDef.MinigameID)) SpreadRows(positions, rotations);
                else if (GameManager.CurrentMinigameDef.MinigameID == 2903345451UL) Ledge(positions, rotations);
                else Nearby(spawns.Count, positions, rotations, SameFloor);
            }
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

        // Some Workshop starts are suspended above the field. Match the drop
        // at the original point and check the whole path down to the landing.
        private static bool SameFloor(Vector3 origin, Vector3 target)
        {
            if (HasRoom(target)) return true;
            var offset = Vector3.up * (.25f - GameManager.PlayerHeight * .5f);
            int mask = EditorSystem.spawnRaycastLayers;
            if (!Physics.Raycast(origin + offset, Vector3.down, out var floor, 4f, mask, QueryTriggerInteraction.Ignore) ||
                !Physics.Raycast(target + offset, Vector3.down, out var hit, 4f, mask, QueryTriggerInteraction.Ignore) ||
                hit.normal.y < .95f || Mathf.Abs(hit.point.y - floor.point.y) > .1f) return false;
            var top = target + Vector3.up * (GameManager.PlayerHeight * .5f - .4f);
            return !Physics.CheckCapsule(hit.point + Vector3.up * .45f, top, .4f, mask, QueryTriggerInteraction.Ignore);
        }

        private static bool HasRoom(Vector3 center)
        {
            float half = GameManager.PlayerHeight * .5f;
            int mask = EditorSystem.spawnRaycastLayers;
            var feet = center - Vector3.up * half;
            if (!Physics.Raycast(feet + Vector3.up * .25f, Vector3.down, out var hit, .5f, mask, QueryTriggerInteraction.Ignore) ||
                hit.normal.y < .95f || Mathf.Abs(hit.point.y + .05f - feet.y) > .04f) return false;
            return ClearBody(center);
        }

        // Cube Rodeo drops its contestants from above the moving platform.
        // Its authored starting box, not the ground at this frame, sets the radius.
        private static bool ClearBody(Vector3 center)
        {
            const float radius = .4f;
            float half = GameManager.PlayerHeight * .5f;
            int mask = EditorSystem.spawnRaycastLayers;
            var extent = Vector3.up * (half - radius);
            return !Physics.CheckCapsule(center - extent, center + extent, radius, mask, QueryTriggerInteraction.Ignore);
        }
    }
}
