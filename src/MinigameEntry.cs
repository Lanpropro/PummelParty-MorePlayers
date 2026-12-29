using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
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
                    GameManager.partyGameMode != PartyGameMode.BoardGame ||
                    GameManager.PlayerCount != Plugin.MatchSize || !Plugin.SupportsSize(Plugin.MatchSize)) return false;
                int humans = 0;
                for (int i = 0; i < Plugin.MatchSize; i++)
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
            else Debug.Log("[MorePlayers] Selected " + __result.minigameName + " for the board test.");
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
            var spread = new Transform[Plugin.MatchSize];
            for (int i = 0; i < spread.Length; i++)
            {
                // Keep the rear row on the original line, clear of both stairwell railings.
                var center = Vector3.Lerp(start.position, end.position, (float)i / (spread.Length - 1));
                var target = i % 2 == 0 ? center + side * .8f : center;
                var extra = new GameObject("MorePlayersSpawn" + i).transform;
                extra.SetParent(start.parent, false);
                extra.SetPositionAndRotation(target, start.rotation);
                spread[i] = extra;
            }
            __instance.SpawnPoints = spread;
            __instance.spawnPositionType = MinigameSpawnPositionType.Default;
            Debug.Log("[MorePlayers] Explosive Exchange: staggered " + spread.Length + " native spawn positions.");
        }

        // Portal landings re-enable navigation. An agent can end up in the lower stairwell
        // before play starts, even when its assigned spawn is on the original line.
        [HarmonyPrefix, HarmonyPatch(typeof(PassTheBombController), "StartMinigame")]
        private static void CheckLandings(PassTheBombController __instance)
        {
            if (!IsTest || __instance.SpawnPoints.Length != Plugin.MatchSize) return;
            foreach (var actor in __instance.players)
            {
                if (!actor.GamePlayer.IsAI) continue;
                var expected = __instance.SpawnPoints[actor.GamePlayer.GlobalID].position;
                if ((actor.transform.position - expected).sqrMagnitude < 1f) continue;
                var agent = actor.GetComponent<NavMeshAgent>();
                if (agent != null && agent.isActiveAndEnabled && agent.Warp(expected))
                    Debug.Log("[MorePlayers] Restored bot landing " + actor.GamePlayer.GlobalID);
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(PassTheBombController), "SetBombTimers")]
        private static void Timers(ref float[] times)
        {
            if (!IsTest || times.Length == 0 || times.Length >= Plugin.MatchSize) return;
            int original = times.Length;
            Array.Resize(ref times, Plugin.MatchSize);
            for (int i = original; i < times.Length; i++) times[i] = times[i % original];
        }

        [HarmonyPrefix, HarmonyPatch(typeof(MinigameController), "InitializeMinigame")]
        private static void Scores(MinigameController __instance, ref UIMinigameScore[] ___uiScore)
        {
            if (!(__instance is PassTheBombController) || !IsTest) return;
            Array.Resize(ref ___uiScore, Plugin.MatchSize);
            __instance.gameObject.AddComponent<ExtraPortraits>().Prepare();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(MinigameController), "OnPlayersReady")]
        private static void CaptureExtraPlayers(MinigameController __instance)
        {
            if (!(__instance is PassTheBombController) || !IsTest) return;
            __instance.GetComponent<ExtraPortraits>().Capture(8);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIMinigameScore), "Initialize")]
        private static void PortraitUVs(GamePlayer player, ref Rect[] ___m_portraitUVs)
        {
            if (!IsTest || !(GameManager.Minigame is PassTheBombController) || player.GlobalID < 8) return;
            if (___m_portraitUVs.Length == 8)
            {
                Array.Resize(ref ___m_portraitUVs, Plugin.Seats);
                Array.Copy(___m_portraitUVs, 0, ___m_portraitUVs, 8, 8);
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UIMinigameScore), "Start")]
        private static void ScoreLayout(UIMinigameScore __instance, GamePlayer ___m_player)
        {
            if (!IsTest || !(GameManager.Minigame is PassTheBombController)) return;
            var portraits = GameManager.Minigame.GetComponent<ExtraPortraits>();
            portraits.Capture(0);
            __instance.portrait.texture = portraits.Atlas(___m_player.GlobalID);
            if (GameManager.PlayingTeamMode) return;
            var group = __instance.GetComponentInParent<HorizontalLayoutGroup>();
            if (group == null) return;
            group.spacing = 5;
            group.childScaleWidth = true;
            ScaleScores(group, 6.4f);
        }

        private static void ScaleScores(HorizontalLayoutGroup group, float budget)
        {
            float scale = Mathf.Min(.7f, budget / Plugin.MatchSize);
            var root = (RectTransform)group.transform;
            // Scale around the lower part of the canvas to keep portraits below the play area.
            root.pivot = new Vector2(.5f, .18f);
            root.localScale = new Vector3(scale, scale, 1);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIMinigameScoreTeam), "SetTeam")]
        private static void TeamRows(GameTeam team, ref int[] ___m_playerScoreValues,
            ref UIMinigameScore[] ___m_minigamePlayerScores)
        {
            if (!IsTest || !(GameManager.Minigame is PassTheBombController)) return;
            Array.Resize(ref ___m_playerScoreValues, Plugin.MatchSize);
            int count = team.GetTeamMemberCount();
            int native = ___m_minigamePlayerScores.Length;
            if (count <= native) return;
            var template = ___m_minigamePlayerScores[native - 1].transform.parent;
            Array.Resize(ref ___m_minigamePlayerScores, count);
            for (int i = native; i < count; i++)
            {
                var copy = Object.Instantiate(template, template.parent, false);
                ___m_minigamePlayerScores[i] = copy.GetComponentInChildren<UIMinigameScore>(true);
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UIMinigameScoreTeam), "Start")]
        private static void TeamLayout(UIMinigameScoreTeam __instance)
        {
            if (!IsTest || !(GameManager.Minigame is PassTheBombController)) return;
            var group = __instance.GetComponentInParent<HorizontalLayoutGroup>();
            if (group != null) ScaleScores(group, 9.4f);
        }
    }

    // The native scene has two banks of four actors. Capture 9–16 while loading, then
    // return the actors to 1–8 before the game's own score screen initializes.
    internal sealed class ExtraPortraits : MonoBehaviour
    {
        private readonly RenderTexture[] atlases = new RenderTexture[4];
        private ScoreUIScene scene;

        internal void Prepare()
        {
            scene = GameManager.scoreUIScene;
            for (int i = 0; i < Plugin.MatchSize - 8; i++) scene.playerAnimations[i].SetPlayer(i + 8);
        }

        internal void Capture(int first)
        {
            if (atlases[first / 4] != null) return;
            // Copy camera settings only. The original camera's post-processing can force alpha to one.
            var camera = new GameObject("MorePlayers Score Camera").AddComponent<Camera>();
            camera.CopyFrom(scene.cam);
            camera.enabled = false;
            camera.transform.SetPositionAndRotation(scene.cam.transform.position, scene.cam.transform.rotation);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            var active = new bool[8];
            for (int i = 0; i < 8; i++) active[i] = scene.playerObjects[i].activeSelf;
            try
            {
                for (int group = 0; group < 2 && first + group * 4 < Plugin.MatchSize; group++)
                {
                    var source = group == 0 ? scene.rt1 : scene.rt2;
                    var atlas = new RenderTexture(source.width, source.height, 24, RenderTextureFormat.ARGB32);
                    atlases[first / 4 + group] = atlas;
                    for (int i = 0; i < 8; i++) scene.playerObjects[i].SetActive(i / 4 == group && first + i < Plugin.MatchSize);
                    camera.targetTexture = atlas;
                    camera.Render();
                }
            }
            finally
            {
                camera.targetTexture = null;
                Object.Destroy(camera.gameObject);
                if (first == 8) scene.Setup();
                for (int i = 0; i < 8; i++) scene.playerObjects[i].SetActive(active[i]);
            }
        }

        internal RenderTexture Atlas(int id) => atlases[id / 4];

        private void OnDestroy()
        {
            foreach (var atlas in atlases)
                if (atlas != null) Object.Destroy(atlas);
        }
    }
}
