using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using ZP.Net;
using Object = UnityEngine.Object;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class MinigameEntry
    {
        private static bool IsTest
        {
            get
            {
                if (!Plugin.BoardTest || !NetSystem.IsServer || NetSystem.PlayerCount != 1 ||
                    GameManager.partyGameMode != PartyGameMode.BoardGame || !GameManager.PlayingSoloMode ||
                    GameManager.PlayerCount != Plugin.Seats) return false;
                int humans = 0;
                for (int i = 0; i < Plugin.Seats; i++)
                {
                    var player = GameManager.GetPlayerAt(i);
                    if (!player.IsLocalPlayer) return false;
                    if (!player.IsAI) ++humans;
                }
                return humans == 1;
            }
        }

        private static bool IsExchange(MinigameDefinition def)
        {
            return def != null && !def.isWorkshop &&
                ((def.minigameControllerPfbPath ?? "").IndexOf("PassTheBomb", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 (def.sceneName ?? "").IndexOf("PassTheBomb", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 (def.sceneName ?? "").IndexOf("ExplosiveExchange", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 def.minigameName == "Explosive Exchange");
        }

        // Keep the original board action, load screen and handshake. Do not modify the ruleset
        // or raise maxPlayers on unrelated definitions, including Workshop content.
        [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "GetRandomMinigame")]
        private static bool Select(ref MinigameDefinition __result)
        {
            if (!IsTest) return true;
            __result = GameManager.GetMinigameList().Find(IsExchange);
            if (__result == null) Debug.LogError("[MorePlayers] Explosive Exchange unavailable; no fallback selected.");
            else Debug.Log("[MorePlayers] Selected " + __result.minigameName + " for the 16-seat test.");
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(MinigameDefinition), "GetRandomAlternateIndex")]
        private static bool OriginalScene(MinigameDefinition __instance, ref int __result)
        {
            if (!IsTest || !IsExchange(__instance)) return true;
            __result = 0;
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(MinigameLoadingScreen), "SetupPlayerStatus")]
        private static void StatusRows(List<UIMinigamePlayerStatus> ___m_playerUIList)
        {
            if (!IsTest || !IsExchange(GameManager.CurrentMinigameDef)) return;
            var panel = (RectTransform)___m_playerUIList[0].transform.parent;
            var layout = panel.GetComponent<LayoutGroup>();
            if (layout != null) layout.enabled = false;
            float column = panel.rect.width * .5f;
            for (int i = 0; i < ___m_playerUIList.Count; i++)
            {
                var rect = (RectTransform)___m_playerUIList[i].transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
                rect.sizeDelta = new Vector2((column - 6f) / .65f, 40f);
                rect.localScale = new Vector3(.65f, .65f, 1f);
                rect.anchoredPosition = new Vector2(column * (i / 8), -9f - 45f * (i % 8));
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(MinigameController), "FindSpawnPoints")]
        private static void Spawns(MinigameController __instance)
        {
            if (!(__instance is PassTheBombController) || !IsTest) return;
            var points = __instance.SpawnPoints;
            if (__instance.spawnPositionType != MinigameSpawnPositionType.Spread || points.Length < 2) return;
            var start = points[0];
            var end = points[points.Length - 1];
            var side = Vector3.Cross(Vector3.up, (end.position - start.position).normalized);
            var spread = new Transform[Plugin.Seats];
            for (int i = 0; i < spread.Length; i++)
            {
                // Alternate sides of the original nine-metre line without extending past its ends.
                var center = Vector3.Lerp(start.position, end.position, (float)i / (Plugin.Seats - 1));
                // Keep the original spawn height above the pavement, not the ground mesh height.
                var target = center + side * (i % 2 == 0 ? .8f : -.8f);
                var extra = new GameObject("MorePlayersSpawn" + i).transform;
                extra.SetParent(start.parent, false);
                extra.SetPositionAndRotation(target, start.rotation);
                spread[i] = extra;
            }
            __instance.SpawnPoints = spread;
            __instance.spawnPositionType = MinigameSpawnPositionType.Default;
            Debug.Log("[MorePlayers] Explosive Exchange: staggered 16 native spawn positions.");
        }

        [HarmonyPrefix, HarmonyPatch(typeof(PassTheBombController), "SetBombTimers")]
        private static void Timers(ref float[] times)
        {
            if (!IsTest || times.Length == 0 || times.Length >= Plugin.Seats) return;
            int original = times.Length;
            Array.Resize(ref times, Plugin.Seats);
            for (int i = original; i < times.Length; i++) times[i] = times[i % original];
        }

        [HarmonyPrefix, HarmonyPatch(typeof(MinigameController), "InitializeMinigame")]
        private static void Scores(MinigameController __instance, ref UIMinigameScore[] ___uiScore)
        {
            if (!(__instance is PassTheBombController) || !IsTest) return;
            Array.Resize(ref ___uiScore, Plugin.Seats);
            __instance.gameObject.AddComponent<ExtraPortraits>().Prepare();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(MinigameController), "OnPlayersReady")]
        private static void CaptureExtraPlayers(MinigameController __instance)
        {
            if (!(__instance is PassTheBombController) || !IsTest) return;
            __instance.GetComponent<ExtraPortraits>().Capture();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIMinigameScore), "Initialize")]
        private static void PortraitUVs(UIMinigameScore __instance, GamePlayer player, ref Rect[] ___m_portraitUVs)
        {
            if (!IsTest || !(GameManager.Minigame is PassTheBombController) || player.GlobalID < 8) return;
            if (___m_portraitUVs.Length == 8)
            {
                Array.Resize(ref ___m_portraitUVs, Plugin.Seats);
                Array.Copy(___m_portraitUVs, 0, ___m_portraitUVs, 8, 8);
            }
            __instance.portraitAtlas2 = GameManager.Minigame.GetComponent<ExtraPortraits>().Atlas(player.GlobalID);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UIMinigameScore), "Start")]
        private static void ScoreLayout(UIMinigameScore __instance)
        {
            if (!IsTest || !(GameManager.Minigame is PassTheBombController)) return;
            var group = __instance.GetComponentInParent<HorizontalLayoutGroup>();
            if (group == null) return;
            group.spacing = 5;
            group.childScaleWidth = true;
            __instance.transform.parent.localScale = new Vector3(.4f, .4f, 1);
        }
    }

    // While the loading screen is visible the game's portrait camera is idle.
    // Render the second group first, then give the eight native models back to the game.
    internal sealed class ExtraPortraits : MonoBehaviour
    {
        private RenderTexture first, second;
        private ScoreUIScene scene;

        internal void Prepare()
        {
            scene = GameManager.scoreUIScene;
            for (int i = 0; i < 8; i++) scene.playerAnimations[i].SetPlayer(i + 8);
        }

        internal void Capture()
        {
            if (first != null) return;
            var previous1 = scene.rt1;
            var previous2 = scene.rt2;
            var target = scene.cam.targetTexture;
            var flags = scene.cam.clearFlags;
            var color = scene.cam.backgroundColor;
            first = new RenderTexture(previous1.width, previous1.height, 24, RenderTextureFormat.ARGB32);
            second = new RenderTexture(previous2.width, previous2.height, 24, RenderTextureFormat.ARGB32);
            try
            {
                scene.cam.clearFlags = CameraClearFlags.SolidColor;
                scene.cam.backgroundColor = Color.clear;
                // Render directly to keep transparent pixels outside the character silhouettes.
                for (int group = 0; group < 2; group++)
                {
                    for (int i = 0; i < 8; i++) scene.playerObjects[i].SetActive(i / 4 == group);
                    scene.cam.targetTexture = group == 0 ? first : second;
                    scene.cam.Render();
                }
            }
            finally
            {
                scene.cam.clearFlags = flags;
                scene.cam.backgroundColor = color;
                scene.cam.targetTexture = target;
                scene.Setup();
            }
        }

        internal RenderTexture Atlas(int id) => id < 12 ? first : second;

        private void OnDestroy()
        {
            if (first != null) Object.Destroy(first);
            if (second != null) Object.Destroy(second);
        }
    }
}
