using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class StationSupport
    {
        private const float BankOffset = 128f;

        // Only a single-machine game can swap lanes for the local human.
        internal static int PlayerAtLane(int lane, int local) => PlayerAtLane(lane, local, Plugin.FriendsMatch);

        internal static int PlayerAtLane(int lane, int local, bool friends)
        {
            if (friends) return lane;
            if (lane == local) return local % 8;
            return lane == local % 8 ? local : lane;
        }

        internal static bool SecondBank(int local, bool friends) => friends && local >= 8;

        // CameraShake animates the child camera in local space. Offset its parent
        // once at expansion, together with scenery that has no gameplay objects.
        internal static int Focus(Transform root, string camera, Vector3 offset, params string[] scenery)
        {
            var humans = GameManager.GetLocalNonAIPlayers();
            int local = humans.Count == 0 ? 0 : humans[0].GlobalID;
            var rig = root.Find(camera);
            rig.GetComponent<CameraFollow>().enabled = false;
            if (SecondBank(local, Plugin.FriendsMatch))
            {
                rig.position += offset;
                foreach (var path in scenery)
                {
                    var item = root.Find(path);
                    if (item != null) item.position += offset;
                }
            }
            return local;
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

            var root = controller.Root.transform;
            int local = Focus(root, gifts ? "CameraParent8Player" : "CameraParent", Vector3.right * BankOffset,
                gifts ? "8PlayerMap/Floor" : "8PlayerMap/Lighting");
            var points = new Transform[count];
            for (int lane = 0; lane < count; lane++)
                points[PlayerAtLane(lane, local)] = lane < 8 ? original[lane] : Duplicate(original[lane - 8]);
            controller.SpawnPoints = points;

            if (gifts) Conveyors(root.Find("8PlayerMap"), count, local);
            else Targets((SwiftShootersController)controller, count, local);
            return true;
        }

        private static void Conveyors(Transform map, int count, int local)
        {
            var decor = map.Find("Decor");
            if (Plugin.FriendsMatch && decor != null) Duplicate(decor);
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
                (!Plugin.FriendsMatch && ___m_spawner.transform.position.x < BankOffset * .5f)) return;
            var mode = AccessTools.Property(___m_anim.GetType(), "cullingMode");
            mode.SetValue(___m_anim, System.Enum.Parse(mode.PropertyType, "AlwaysAnimate"), null);
        }

        private static void Targets(SwiftShootersController controller, int count, int local)
        {
            // The shooting gallery includes colliders. Keep both banks identical
            // across peers without duplicating its global light and cloud scripts.
            var map = controller.Root.transform.Find("8PlayerMap");
            if (Plugin.FriendsMatch && map != null)
            {
                for (int i = map.childCount - 1; i >= 0; --i)
                {
                    var child = map.GetChild(i);
                    if (child.name != "Lighting") Duplicate(child);
                }
            }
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
