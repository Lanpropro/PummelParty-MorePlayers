using UnityEngine;
using Object = UnityEngine.Object;

namespace GameJam.MorePlayers
{
    internal static class FaceSupport
    {
        internal static bool Expand(MinigameController controller, int count)
        {
            if (!(controller is FracturedFacesController)) return false;
            var root = controller.Root.transform;
            var areas = root.Find("PlayAreas");
            if (areas.childCount >= count) return true;

            // Each puzzle has its own floor, but all eight share the outer
            // walls and dividers. Move both parts together off camera.
            var offset = Vector3.right * 48f;
            var walls = root.Find("Colliders");
            Object.Instantiate(walls, walls.position + offset, walls.rotation, root);
            root.Find("CameraParent").GetComponent<CameraFollow>().enabled = false;

            // The native controller and player both look up PlayArea{slot + 1}
            // for the spawn, nine movable pieces, and finished image.
            int local = GameManager.GetLocalNonAIPlayers()[0].GlobalID;
            for (int lane = 0; lane + 8 < count; lane++)
            {
                var first = areas.Find("PlayArea" + (lane + 1));
                var second = Object.Instantiate(first, first.position + offset, first.rotation, areas);
                first.name = "PlayArea" + (StationSupport.PlayerAtLane(lane, local) + 1);
                second.name = "PlayArea" + (StationSupport.PlayerAtLane(lane + 8, local) + 1);
            }
            return true;
        }
    }
}
