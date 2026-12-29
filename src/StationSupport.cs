using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class StationSupport
    {
        private const float BankOffset = 128f;

        // Each lane runs the same native sequence independently. Keep the local
        // human on the original stage, including when their ID is in the second bank.
        internal static int PlayerAtLane(int lane, int local)
        {
            if (lane == local) return local % 8;
            return lane == local % 8 ? local : lane;
        }

        // Gift expiry uses absolute world Z. Move only in X, beyond the 100-unit
        // shooting ray, and keep every duplicate under the original scene root.
        private static Transform Duplicate(Transform source) =>
            Object.Instantiate(source, source.position + Vector3.right * BankOffset, source.rotation, source.parent);

        internal static bool Expand(MinigameController controller, int count)
        {
            bool gifts = controller is PresentsController;
            if (!gifts && !(controller is SwiftShootersController)) return false;
            var original = controller.SpawnPoints;
            if (original.Length >= count) return true;

            int local = GameManager.GetLocalNonAIPlayers()[0].GlobalID;
            var root = controller.Root.transform;
            var points = new Transform[count];
            for (int lane = 0; lane < count; lane++)
                points[PlayerAtLane(lane, local)] = lane < 8 ? original[lane] : Duplicate(original[lane - 8]);
            controller.SpawnPoints = points;

            // Don't let the off-screen lanes pull the native camera to the right.
            root.Find(gifts ? "CameraParent8Player" : "CameraParent").GetComponent<CameraFollow>().enabled = false;
            if (gifts) Conveyors(root.Find("8PlayerMap"), count, local);
            else Targets((SwiftShootersController)controller, count, local);
            return true;
        }

        private static void Conveyors(Transform map, int count, int local)
        {
            var belts = map.Find("ConveyorBelts");
            var index = AccessTools.Field(typeof(ObjectSpawnPoint), "m_spawnIndex");
            for (int lane = 0; lane < 8; lane++)
            {
                var path = map.Find("PlayerPath" + (lane + 1));
                var belt = belts.Find("Conveyor" + (lane + 1));
                if (lane + 8 < count)
                {
                    int extra = PlayerAtLane(lane + 8, local);
                    index.SetValue(Duplicate(path).GetComponentInChildren<ObjectSpawnPoint>(true), extra);
                    Duplicate(belt).name = "Conveyor" + (extra + 1);
                }
                int id = PlayerAtLane(lane, local);
                index.SetValue(path.GetComponentInChildren<ObjectSpawnPoint>(true), id);
                belt.name = "Conveyor" + (id + 1);
            }
        }

        // LateUpdate adds aim and recoil to the animated bone pose. Without a
        // fresh pose off camera those offsets accumulate, invalidating Fire's ray.
        [HarmonyPostfix, HarmonyPatch(typeof(SwiftShootersPlayer), "Start")]
        private static void KeepAim(object ___m_anim, SwiftShooterTargetSpawner ___m_spawner)
        {
            if (!MinigameEntry.Playing || ___m_spawner == null ||
                ___m_spawner.transform.position.x < BankOffset * .5f) return;
            var mode = AccessTools.Property(___m_anim.GetType(), "cullingMode");
            mode.SetValue(___m_anim, System.Enum.Parse(mode.PropertyType, "AlwaysAnimate"), null);
        }

        private static void Targets(SwiftShootersController controller, int count, int local)
        {
            var root = controller.Root.transform.Find("TargetSpawners/Root");
            Duplicate(root.Find("MissCollision"));
            var index = AccessTools.Field(typeof(SwiftShooterTargetSpawner), "m_spawnerIndex");
            foreach (var target in root.GetComponentsInChildren<SwiftShooterTargetSpawner>())
            {
                int lane = target.PlayerIndex;
                if (lane + 8 < count)
                {
                    var extra = Duplicate(target.transform).GetComponent<SwiftShooterTargetSpawner>();
                    index.SetValue(extra, PlayerAtLane(lane + 8, local));
                }
                index.SetValue(target, PlayerAtLane(lane, local));
            }
            // Awake can cache the original eight before FindSpawnPoints runs.
            AccessTools.Field(typeof(SwiftShootersController), "m_spawners").SetValue(controller, null);
        }
    }
}
