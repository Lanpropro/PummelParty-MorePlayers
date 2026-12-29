using System;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class ArenaSupport
    {
        // Keep the original station width, viewing angle and center of the shot.
        private static void Widen(Transform camera, Vector3 forward, Vector3 center, float factor)
        {
            camera.position -= forward * (Vector3.Dot(center - camera.position, forward) * (factor - 1f));
        }

        internal static bool Expand(MinigameController controller, int count)
        {
            if (controller is BomberController)
            {
                if (controller.SpawnPoints.Length >= count) return true;
                var eight = controller.Root.transform.Find("SpawnPoints8");
                var starts = new Transform[count];
                var nodes = GameObject.Find("Nodes").GetComponent<NodeCreator>().nodes;
                for (int i = 0; i < 8; i++) starts[i] = eight.GetChild(i);
                for (int i = 8; i < count; i++)
                {
                    var start = starts[i - 8];
                    var pair = Fork(nodes, start.position, count);
                    starts[i] = new GameObject("MorePlayersSpawn" + i).transform;
                    starts[i].SetParent(eight, false);
                    start.position = pair[0];
                    starts[i].SetPositionAndRotation(pair[1], start.rotation);
                }
                controller.SpawnPoints = starts;
                return true;
            }
            bool batter = controller is BattyBatterController;
            bool bands = controller is RiskyRubberbandsController;
            bool bridge = controller is SelfishStrideController;
            bool counting = controller is CountingController;
            if (!batter && !bands && !bridge && !counting && !(controller is RhythmController)) return false;
            var slots = controller.SpawnPoints;
            if (slots.Length >= count) return true;
            var root = controller.Root.transform;
            var parent = slots[0].parent;
            var origin = slots[0].position;
            var back = slots[7].position;
            var firstRow = (count + 1) / 2;
            var podiums = counting ? root.Find("World/Podiums").GetComponent<CountingPodium>() : null;
            if (batter)
            {
                // Each actor already brings a walkway and the game itself
                // positions every named Spawn, ball and hit marker.
                var camera = root.Find("8PlayerCamTransform");
                Widen(camera, camera.forward, (origin + back) * .5f, count / 8f);
            }
            if (bands)
            {
                float factor = firstRow / 4f;
                var stage = root.Find("EightPlayerStage");
                var scale = stage.localScale;
                scale.x *= factor;
                stage.localScale = scale;
                Widen(root.Find("EightPlayerCameraPosition"), root.Find("CameraParent").forward,
                    (origin + back) * .5f, factor);
            }
            Array.Resize(ref slots, count);
            for (int i = 0; i < count; i++)
            {
                if (i >= 8)
                {
                    slots[i] = new GameObject("Spawn" + (i + 1)).transform;
                    slots[i].SetParent(parent, false);
                    slots[i].rotation = slots[0].rotation;
                }
                if (batter) continue;
                if (counting)
                {
                    // Preserve each native podium's tier. The extra stations
                    // alternate tiers, inside the same footprint as before.
                    bool top = i < 8 ? i < 4 : i % 2 == 0;
                    int size = top ? firstRow : count - firstRow;
                    int index = i < 8 ? i % 4 : i / 2;
                    float step = Math.Min(2.4f, 9.6f / (size - 1));
                    var seat = top ? origin : back;
                    seat.z = (index - .5f * (size - 1)) * step;
                    slots[i].position = seat;
                    if (i >= 8)
                    {
                        var copy = Object.Instantiate(podiums.podiums[top ? 0 : 4], podiums.transform, false);
                        copy.name = "Podium" + (i + 1);
                        podiums.podiums.Add(copy);
                    }
                    var podium = podiums.podiums[i].transform;
                    var local = podium.localPosition;
                    local.z = seat.z;
                    podium.localPosition = local;
                    podium.localScale = new Vector3(step / 2.4f, 1f, 1f);
                    continue;
                }
                if (bridge)
                {
                    var turn = Quaternion.AngleAxis(360f * i / count, Vector3.up);
                    slots[i].SetPositionAndRotation(turn * origin, turn * slots[0].rotation);
                    continue;
                }
                bool second = i >= firstRow;
                int width = second ? count - firstRow : firstRow;
                float column = i - (second ? firstRow : 0) - (width - 1) * .5f;
                var position = second ? back : origin;
                position.x = bands ? column : parent.position.x + column * 1.1f;
                slots[i].position = position;
            }
            controller.SpawnPoints = slots;
            return true;
        }

        // Split a shared start onto the two most distant open neighbors.
        // The original tile remains a free exit for both players.
        internal static Vector3[] Fork(Node[] nodes, Vector3 start, int count)
        {
            var center = nodes[0];
            foreach (var node in nodes)
                if ((node.position - start).sqrMagnitude < (center.position - start).sqrMagnitude) center = node;
            var neighbors = Array.FindAll(nodes, node => Array.IndexOf(center.connections, node.id) >= 0 &&
                (!node.blocker || (node.unblockedPlayerCount > 0 && node.unblockedPlayerCount <= count)));
            var pair = new[] { start, start };
            float best = 0f;
            foreach (var a in neighbors)
                foreach (var b in neighbors)
                {
                    float distance = (a.position - b.position).sqrMagnitude;
                    if (distance <= best) continue;
                    best = distance;
                    pair[0] = a.position;
                    pair[1] = b.position;
                }
            pair[0].y = pair[1].y = start.y;
            return pair;
        }

        // Use two existing colliding layers. A per-collider exception replaces
        // the original eight-layer ownership scheme without changing physics settings.
        [HarmonyPostfix, HarmonyPatch(typeof(BomberPlayer), "Start")]
        private static void Runner(BomberPlayer __instance)
        {
            if (MinigameEntry.Playing) __instance.gameObject.layer = BomberController.PLAYER_LAYERS[0];
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Bomb), "Start")]
        private static void Owner(Bomb __instance, int ___player_slot, BomberController ___minigame_controller)
        {
            if (!MinigameEntry.Playing) return;
            __instance.gameObject.layer = BomberController.PLAYER_LAYERS[1];
            var owner = ___minigame_controller.GetPlayerInSlot((short)___player_slot).GetComponent<CharacterController>();
            foreach (var collider in __instance.GetComponents<Collider>()) Physics.IgnoreCollision(owner, collider);
        }

        // StartMinigame initializes exactly eight screens. Reuse each cloned
        // renderer's own material, extending the last-place score of zero.
        [HarmonyPrefix, HarmonyPatch(typeof(CountingController), "StartMinigame")]
        private static void Screens(CountingController __instance, ref Material[] ___mats, ref int[] ___placementScores)
        {
            if (!MinigameEntry.Playing) return;
            int count = GameManager.PlayerCount;
            Array.Resize(ref ___mats, count);
            Array.Resize(ref ___placementScores, count);
            var podiums = __instance.Root.transform.Find("World/Podiums");
            for (int i = 8; i < count; i++)
                ___mats[i] = podiums.Find("Podium" + (i + 1) + "/ScoreScreen").GetComponent<MeshRenderer>().material;
        }

        // Stick to eight playable directions, including keyboard diagonals.
        [HarmonyPrefix, HarmonyPatch(typeof(SelfishStrideController), "InitializeMinigame")]
        private static void Bridges(ref float[][] ___bridgeRotations)
        {
            if (!MinigameEntry.Playing) return;
            int count = GameManager.PlayerCount;
            Array.Resize(ref ___bridgeRotations, count + 1);
            ___bridgeRotations[count] = ___bridgeRotations[8];
        }

        // Every contestant can pick the same bridge. Overflow waits just
        // behind the original queue until the game's own collapse animation.
        [HarmonyPostfix, HarmonyPatch(typeof(SelfishStrideController), "InitializeMinigame")]
        private static void Queues(SelfishStrideController __instance)
        {
            if (!MinigameEntry.Playing) return;
            foreach (var bridge in __instance.bridges)
            {
                int original = bridge.multiPlayerStandPositions.Length;
                if (original >= GameManager.PlayerCount) continue;
                Array.Resize(ref bridge.multiPlayerStandPositions, GameManager.PlayerCount);
                for (int i = original; i < GameManager.PlayerCount; i++)
                {
                    var next = new GameObject("MorePlayersQueue" + i).transform;
                    next.SetParent(bridge.transform, false);
                    int index = i - original;
                    // The vanilla pair columns are at x = +/-0.75, z = 5 to 2.
                    next.localPosition = index < 4 ? new Vector3(0f, 1.5f, 5f - index)
                        : index < 7 ? new Vector3((index - 5) * .75f, 1.5f, 1.1f) : new Vector3(0f, 1.5f, .2f);
                    bridge.multiPlayerStandPositions[i] = next;
                }
            }
        }

        // The game distributes horizontal tracks between the first and last
        // panel. Keep their full travel distance and note timing.
        [HarmonyPrefix, HarmonyPatch(typeof(RhythmUIPanel), "Init")]
        private static void Tracks(ref Transform[] ___m_trackPanels)
        {
            if (!MinigameEntry.Playing) return;
            var panels = ___m_trackPanels;
            int count = GameManager.PlayerCount;
            if (panels.Length >= count) return;
            var last = panels[panels.Length - 1];
            Array.Resize(ref panels, count);
            for (int i = ___m_trackPanels.Length; i < count; i++)
                panels[i] = Object.Instantiate(last, last.parent, false);
            foreach (var panel in panels)
            {
                var scale = panel.localScale;
                scale.y *= 7f / (count - 1);
                panel.localScale = scale;
            }
            ___m_trackPanels = panels;
        }
    }
}
