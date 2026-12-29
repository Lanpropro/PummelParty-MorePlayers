using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GameJam.MorePlayers
{
    internal static class LobbyPortraits
    {
        private static readonly FieldInfo Backgrounds = AccessTools.Field(typeof(MultiplayerLobbyScene), "m_playerSlotBackgrounds");
        private static readonly FieldInfo Materials = AccessTools.Field(typeof(MultiplayerLobbyScene), "m_slotMaterials");
        private static readonly FieldInfo Player = AccessTools.Field(typeof(UIMultiplayerLobbySlot), "player");
        private static MultiplayerLobbyScene scene;
        private static ScoreScreenPlayer[] players;
        private static Renderer[] backgrounds;
        private static Material[] materials;
        private static Material[] expanded;
        private static GameObject stage;
        private static RenderTexture texture;
        private static Camera camera;

        // Copy only the portrait geometry, never the scene manager or its directional light.
        // Keep the native world transforms relative to the translated camera.
        private static T Copy<T>(T source) where T : Component
        {
            var copy = Object.Instantiate(source, stage.transform, false);
            copy.transform.localPosition = source.transform.position;
            copy.transform.localRotation = source.transform.rotation;
            copy.transform.localScale = source.transform.lossyScale;
            return copy;
        }

        internal static void Create(MultiplayerLobbyScene source)
        {
            Restore();
            scene = source;
            players = scene.result_player_objs;
            backgrounds = (Renderer[])Backgrounds.GetValue(scene);
            materials = (Material[])Materials.GetValue(scene);
            stage = new GameObject("MorePlayers Lobby Portraits");
            stage.SetActive(false);
            stage.transform.position = scene.cam.transform.right * 512f;

            camera = new GameObject("Portrait Camera").AddComponent<Camera>();
            camera.transform.SetParent(stage.transform, false);
            camera.CopyFrom(scene.cam);
            camera.transform.localPosition = scene.cam.transform.position;
            camera.transform.localRotation = scene.cam.transform.rotation;
            // The second camera has no post-processing pass to supply a depth buffer for capes.
            var descriptor = scene.cam.targetTexture.descriptor;
            descriptor.depthBufferBits = 24;
            texture = new RenderTexture(descriptor) { filterMode = scene.cam.targetTexture.filterMode };
            camera.targetTexture = texture;
            camera.enabled = true;

            var actors = new ScoreScreenPlayer[Plugin.Seats];
            var panels = new Renderer[Plugin.Seats];
            expanded = new Material[Plugin.Seats];
            Array.Copy(players, actors, 8);
            Array.Copy(backgrounds, panels, 8);
            Array.Copy(materials, expanded, 8);
            for (int i = 0; i < 8; ++i)
            {
                actors[i + 8] = Copy(players[i]);
                // Awake must cache PlayerAnimation before a slot can call Reset on an empty seat.
                actors[i + 8].gameObject.SetActive(true);
                // Re-entering the lobby can leave instantiated cosmetics on a hidden preview.
                // Let the new slot's own PlayerAnimation create them from its actual equipment.
                var actor = players[i].GetComponentInChildren<PlayerAnimation>(true);
                if (actor != null)
                {
                    var hat = actor.HatObject;
                    foreach (var child in actors[i + 8].GetComponentsInChildren<Transform>(true))
                    {
                        if ((hat != null && child.name == hat.name) || child.GetComponent<CapeController>() != null)
                        {
                            child.gameObject.SetActive(false);
                            Object.Destroy(child.gameObject);
                        }
                    }
                }
                panels[i + 8] = Copy(backgrounds[i]);
                expanded[i + 8] = new Material(materials[i]);
                panels[i + 8].sharedMaterial = expanded[i + 8];
            }

            // The game can now use the actual 0–15 slot ID in both native background methods.
            scene.result_player_objs = actors;
            Backgrounds.SetValue(scene, panels);
            Materials.SetValue(scene, expanded);
            stage.SetActive(true);
        }

        internal static void Bind(UIMultiplayerLobbySlot slot, int index)
        {
            Player.SetValue(slot, scene.GetPlayer(index));
            scene.SetSlotHeight(index, true);
            slot.playerRawImg.texture = texture;
            slot.playerRawImg.color = Color.white;
            slot.playerRawImg.enabled = true;
        }

        internal static void Restore()
        {
            if (scene != null)
            {
                scene.result_player_objs = players;
                Backgrounds.SetValue(scene, backgrounds);
                Materials.SetValue(scene, materials);
            }
            if (stage != null)
            {
                stage.SetActive(false);
                Object.Destroy(stage);
            }
            if (camera != null) camera.targetTexture = null;
            if (texture != null)
            {
                texture.Release();
                Object.Destroy(texture);
            }
            if (expanded != null)
                for (int i = 8; i < expanded.Length; ++i)
                    if (expanded[i] != null) Object.Destroy(expanded[i]);
            scene = null;
            players = null;
            materials = expanded = null;
            backgrounds = null;
            camera = null;
            texture = null;
            stage = null;
        }
    }
}
