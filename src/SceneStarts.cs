using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class SceneStarts
    {
        // Fill only the gaps between the original eight. Preserve the original
        // platforms and their destruction sequence.
        internal static float GapAngle(int i) => 22.5f + (i - 8) * 90f + (i >= 12 ? 45f : 0f);

        private static Transform RotateCopy(Transform original, Quaternion turn, string name)
        {
            var copy = Object.Instantiate(original, original.parent, false);
            copy.name = name;
            copy.SetPositionAndRotation(turn * original.position, turn * original.rotation);
            return copy;
        }

        // Each gate has its own four-unit opening between two fences. Split
        // that lane, including the goal collider and both rows of gift slots.
        private static void SplitGate(Transform root, int lane)
        {
            var entrance = root.Find("ChristmasPresentTheftGoals/PlayerIndex" + lane);
            var center = entrance.position;
            var tree = root.Find("8PlayerMap/Trees/GriftingGiftsTree" + (lane + 1));
            var lights = root.Find("Effects/PlayerAreaParticle" + lane);
            var second = Object.Instantiate(entrance, entrance.parent, false);
            second.name = "PlayerIndex" + (lane + 8);
            AccessTools.Field(typeof(ChristmasTheftPresentGoal), "m_playerIndex")
                .SetValue(second.GetComponent<ChristmasTheftPresentGoal>(), lane + 8);
            var otherTree = Object.Instantiate(tree, tree.parent, false);
            var otherLights = Object.Instantiate(lights, lights.parent, false);
            otherLights.name = "PlayerAreaParticle" + (lane + 8);
            for (int k = 0; k < 2; k++)
            {
                var goal = k == 0 ? entrance : second;
                var decoration = k == 0 ? tree : otherTree;
                var particle = k == 0 ? lights : otherLights;
                goal.position = center + entrance.right * (k == 0 ? -1.25f : 1.25f);
                var box = goal.GetComponent<BoxCollider>();
                box.size = new Vector3(.8f, box.size.y, box.size.z);
                var slots = (Vector2[])AccessTools.Field(typeof(ChristmasTheftPresentGoal), "m_slotOffsets")
                    .GetValue(goal.GetComponent<ChristmasTheftPresentGoal>());
                for (int j = 0; j < slots.Length; ++j) slots[j].x *= .4f;
                var back = goal.position - goal.forward * 3f;
                decoration.position = new Vector3(back.x, tree.position.y, back.z);
                decoration.localScale *= .65f;
                particle.position = new Vector3(back.x, lights.position.y, back.z);
            }
        }

        internal static bool Expand(MinigameController game, int count)
        {
            var original = game.SpawnPoints;
            if (original.Length >= count) return true;
            bool snow = game is IcebergController;
            bool maze = game is MysteryMazeController;
            bool tanks = game is TanksController;
            bool forks = game is ForkliftFlingController;
            bool gifts = game is ChristmasTheftController && GameManager.PlayingSoloMode;
            bool warlock = game is WarlockController;
            bool helis = game is AltitudeAttackController;
            bool stack = game is PackAndPileController;
            if (!snow && !maze && !tanks && !forks && !gifts && !warlock && !helis && !stack) return false;
            var root = game.Root.transform;
            var first = original[0];
            var result = new Transform[count];
            if (forks && GameManager.PlayingSoloMode)
            {
                var bins = root.Find("World/Bins");
                while (bins.childCount < count) Object.Instantiate(bins.GetChild(0), bins, false);
                foreach (Transform bin in bins)
                    bin.localScale = Vector3.Scale(bin.localScale, new Vector3(7f / (count - 1), 1f, 1f));
            }
            if (gifts)
                for (int i = 0; i < count - 8; i++) SplitGate(root, i);
            for (int i = 0; i < count; ++i)
            {
                var source = original[i % original.Length];
                Vector3 position = source.position;
                Quaternion rotation = source.rotation;
                if (snow || maze)
                {
                    var start = first.position;
                    if (snow) start.x = -1.6f;
                    position = BoardStarts.Grid(start, start + Vector3.right * 3.2f, start - Vector3.forward * 2.7f, i, count);
                    rotation = first.rotation;
                }
                else if (tanks)
                {
                    // Tanks fall onto destructible terrain when play begins.
                    float x = Mathf.Lerp(-17f, 16.56f, (float)i / (count - 1));
                    position = new Vector3(x, 5.5f, 0);
                    rotation = original[x < 0 ? 0 : 1].rotation;
                }
                else if (forks && (i < count - 8 || i >= 8))
                    position += source.right * (i < 8 ? -1.15f : 1.15f);
                else if (helis && (i < count - 8 || i >= 8))
                {
                    position.x += i < 8 ? -.32f : .32f;
                    if (i >= 8)
                    {
                        var icon = root.Find("GameScene/UI/ScoreText" + (i - 8));
                        var copy = Object.Instantiate(icon, icon.parent, false);
                        copy.name = "ScoreText" + i;
                        copy.position += Vector3.right * (i < 12 ? 1.4f : -1.4f);
                    }
                }
                else if (stack && i >= 8)
                {
                    position.x += 96f;
                    var world = root.Find("World");
                    foreach (string name in new[] { "Base", "PackAndPilePaint" })
                    {
                        var floor = world.Find(i == 8 ? name : name + " (" + (i - 8) + ")");
                        Object.Instantiate(floor, world, false).position += Vector3.right * 96f;
                    }
                }
                else if (gifts && (i < count - 8 || i >= 8))
                    position += source.right * (i < 8 ? -1.25f : 1.25f);
                else if (i >= 8 && warlock)
                {
                    var turn = Quaternion.AngleAxis(GapAngle(i), Vector3.up);
                    position = turn * first.position;
                    rotation = turn * first.rotation;
                    RotateCopy(root.Find("PlatformLayer_04/PlayerSpawnPlatform_00"), turn, "PlayerSpawnPlatform_0" + i);
                }
                var point = new GameObject("MorePlayersSpawn" + i).transform;
                point.SetParent(first.parent, false);
                point.SetPositionAndRotation(position, rotation);
                result[i] = point;
            }
            game.SpawnPoints = result;
            game.spawnPositionType = MinigameSpawnPositionType.Default;
            return true;
        }

        // Bouncing Balls has one goal per team. Native spacing adds an
        // extra unit per paddle, clamping the outer defenders onto each other.
        internal static float PaddleCenter(int index, int members) =>
            (index + .5f) * (18f / members) - 9f;

        [HarmonyPostfix, HarmonyPatch(typeof(PongPlayer), "Start")]
        private static void Defenders(PongPlayer __instance, Vector3 ___m_startPos, ref float ___m_pos,
            ref float ___m_aiGuardOrigin, ref float ___m_aiGuardDistance)
        {
            if (!MinigameEntry.Playing || !GameManager.PlayingTeamMode) return;
            var player = __instance.GamePlayer;
            var members = player.GameTeam.GetTeamMembers();
            if (members.Count <= 4) return;
            int side = GameManager.GetActiveTeams().IndexOf(player.GameTeam);
            ___m_pos = PaddleCenter(members.IndexOf(player), members.Count);
            ___m_aiGuardDistance = 9f / members.Count;
            ___m_aiGuardOrigin = side == 1 || side == 2 ? -___m_pos : ___m_pos;
            __instance.transform.position = ___m_startPos + __instance.transform.right * ___m_pos;
            __instance.n_position.Value = ___m_pos;
        }

        // Pallets start at ID 16. The original dispatch treats IDs 8–15 as pallets.
        [HarmonyPrefix, HarmonyPatch(typeof(ForkliftFlingController), "FlingObject")]
        private static bool Fling(ForkliftFlingController __instance, byte targetObjectId)
        {
            if (targetObjectId < 8 || targetObjectId >= Plugin.MatchSize || !MinigameEntry.Playing) return true;
            var player = (ForkliftFlingPlayer)__instance.players[targetObjectId];
            if (!player.IsBeingFlung) player.StartBeingFlung();
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PackAndPilePlayer), "OnNetInitialize")]
        private static void Floors(PackAndPilePlayer __instance, ref Vector3 ___startPosTop)
        {
            if (!MinigameEntry.Playing || __instance.OwnerSlot < 8) return;
            // Keep the native camera inside its warehouse. The second eight
            // boards run behind it, with identical floor and drop heights.
            ___startPosTop = new Vector3(96f, __instance.OwnerSlot < 12 ? 0f : 11f, -15f);
        }
    }
}
