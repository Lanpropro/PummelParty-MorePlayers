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

        // Match the installed build by ID and scene, never by a translated or user-supplied title.
        internal static bool Supported(MinigameDefinition def)
        {
            if (def == null) return false;
            if (def.isWorkshop)
                return def.isInternalMod &&
                    ((def.MinigameID == 515 && def.minigameNameToken == "PummelPunchMinigameName") ||
                     (def.MinigameID == 512 && def.minigameNameToken == "FoggyFallMinigameName"));
            switch (def.minigameID)
            {
                case 1: return def.sceneName == "CannonCircle_Scene";
                case 7: return def.sceneName == "BulletDodge_Scene";
                case 9: return def.sceneName == "BombKing_Scene";
                case 16: return def.sceneName == "PassTheBomb_Scene";
                case 18: return def.sceneName == "LaserLeap_Scene";
                case 23: return def.sceneName == "BoxDrop_Scene";
                case 26: return def.sceneName == "SpeedDemon_Scene";
                case 39: return def.sceneName == "SpeedySpotlights_Scene";
                default: return false;
            }
        }

        private static bool Playing => IsTest && Supported(GameManager.CurrentMinigameDef);
        internal static bool IsEditorTest => Playing && GameManager.CurrentMinigameDef.isWorkshop;

        // The editor only prepares controllers whose IDs are in the native shortlist
        // at board load. Use that same shortlist for the draw, including on refresh.
        [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "SelectPossibleMinigamesThisGame")]
        private static void Prepare(List<MinigameDefinition> ___m_possibleMinigamesThisGameMasterList)
        {
            if (!IsTest) return;
            var pool = ___m_possibleMinigamesThisGameMasterList;
            pool.Clear();
            GameManager.PossibleMinigameIDs.Clear();
            foreach (var game in GameManager.GetMinigameList())
            {
                if (!Supported(game) || !game.enabled || !game.GetIsActive()) continue;
                pool.Add(game);
                GameManager.PossibleMinigameIDs.Add(game.MinigameID);
            }
            GameManager.RefreshPossibleMinigamesList();
            Debug.Log("[MorePlayers] Prepared " + pool.Count + " minigames for rotation.");
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "GetRandomMinigame")]
        private static bool Select(ref MinigameDefinition __result, List<MinigameDefinition> ___m_possibleMinigamesThisGame)
        {
            if (!IsTest) return true;
            var remaining = ___m_possibleMinigamesThisGame;
            if (remaining.Count == 0) GameManager.RefreshPossibleMinigamesList();
            remaining.RemoveAll(game => !Supported(game) ||
                (game.isWorkshop && game.minigameControllerPfbPath != "SimpleModController"));
            if (remaining.Count == 0)
            {
                Debug.LogWarning("[MorePlayers] No enabled compatible minigames. Continuing board.");
                __result = null;
                return false;
            }
            var played = GameManager.LocalPlayedMinigameList;
            int index = GameManager.rand.Next(remaining.Count);
            if (remaining.Count > 1 && played.Count > 0 && remaining[index] == played[played.Count - 1])
                index = (index + 1) % remaining.Count;
            __result = remaining[index];
            remaining.RemoveAt(index);
            Debug.Log("[MorePlayers] Selected " + __result.minigameName + ", remaining=" + remaining.Count);
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(MinigameDefinition), "GetRandomAlternateIndex")]
        private static bool OriginalScene(MinigameDefinition __instance, ref int __result)
        {
            if (!IsTest || !Supported(__instance)) return true;
            __result = 0;
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(MinigameLoadingScreen), "SetupPlayerStatus")]
        private static void StatusRows(List<UIMinigamePlayerStatus> ___m_playerUIList)
        {
            if (!Playing) return;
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
            if (!Playing || GameManager.CurrentMinigameDef.isWorkshop) return;
            var points = __instance.SpawnPoints;
            bool circle = __instance is CannonCircleController;
            if (points.Length < 2 || points.Length >= Plugin.MatchSize ||
                (!circle && __instance.spawnPositionType != MinigameSpawnPositionType.Spread)) return;
            var start = points[0];
            var end = points[points.Length - 1];
            var side = Vector3.Cross(Vector3.up, (end.position - start.position).normalized);
            if (!circle && !NeedsOffset(Vector3.Distance(start.position, end.position), Plugin.MatchSize)) return;
            var center = Vector3.zero;
            if (circle)
            {
                foreach (var point in points) center += point.position;
                center /= points.Length;
            }
            var spread = new Transform[Plugin.MatchSize];
            for (int i = 0; i < spread.Length; i++)
            {
                var turn = circle ? Quaternion.AngleAxis(360f * i / spread.Length, Vector3.up) : Quaternion.identity;
                var target = circle ? center + turn * (start.position - center) :
                    Vector3.Lerp(start.position, end.position, (float)i / (spread.Length - 1)) +
                        (i % 2 == 0 ? side * .8f : Vector3.zero);
                var extra = new GameObject("MorePlayersSpawn" + i).transform;
                extra.SetParent(start.parent, false);
                extra.SetPositionAndRotation(target, turn * start.rotation);
                spread[i] = extra;
            }
            __instance.SpawnPoints = spread;
            __instance.spawnPositionType = MinigameSpawnPositionType.Default;
            Debug.Log("[MorePlayers] Expanded " + spread.Length + (circle ? " circular" : " staggered") + " spawn positions.");
        }

        internal static bool NeedsOffset(float length, int count) => length < .8f * (count - 1);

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

        // SimpleModController bypasses base.InitializeMinigame, but registers here
        // before it allocates health bars or spawns any editor players.
        [HarmonyPostfix, HarmonyPatch(typeof(MinigameController), "OnNetInitialize")]
        private static void Scores(MinigameController __instance, ref UIMinigameScore[] ___uiScore)
        {
            if (!Playing) return;
            Array.Resize(ref ___uiScore, Plugin.MatchSize);
            __instance.gameObject.AddComponent<ScoreZoom>();
            __instance.gameObject.AddComponent<ExtraPortraits>().Prepare();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(MinigameController), "OnPlayersReady")]
        private static void CaptureExtraPlayers(MinigameController __instance)
        {
            if (!Playing) return;
            __instance.GetComponent<ExtraPortraits>().Capture(8);
            var local = __instance.players.Find(p => PlayerCue.IsHumanHere(p.GamePlayer));
            if (local != null) PlayerCue.Follow(local);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIMinigameScore), "Initialize")]
        private static void PortraitUVs(GamePlayer player, ref Rect[] ___m_portraitUVs)
        {
            if (!Playing || player.GlobalID < 8) return;
            if (___m_portraitUVs.Length == 8)
            {
                Array.Resize(ref ___m_portraitUVs, Plugin.Seats);
                Array.Copy(___m_portraitUVs, 0, ___m_portraitUVs, 8, 8);
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UIMinigameScore), "Start")]
        private static void ScoreLayout(UIMinigameScore __instance, GamePlayer ___m_player, TMPro.TextMeshProUGUI ___m_playerNameText)
        {
            if (!Playing) return;
            var portraits = GameManager.Minigame.GetComponent<ExtraPortraits>();
            portraits.Capture(0);
            __instance.portrait.texture = portraits.Atlas(___m_player.GlobalID);
            ___m_playerNameText.color = ScoreRows.LabelColor(___m_playerNameText.color);
            if (GameManager.PlayingSoloMode)
                ScoreRows.Solo((RectTransform)__instance.transform.parent, ___m_player.GlobalID);
            if (PlayerCue.IsHumanHere(___m_player)) PlayerCue.Portrait(__instance.portrait.rectTransform);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIMinigameScoreTeam), "SetTeam")]
        private static void TeamRows(GameTeam team, ref int[] ___m_playerScoreValues,
            ref UIMinigameScore[] ___m_minigamePlayerScores)
        {
            if (!Playing) return;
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
        private static void TeamLayout(UIMinigameScoreTeam __instance, GameTeam ___m_team,
            UIMinigameScore[] ___m_minigamePlayerScores)
        {
            if (!Playing) return;
            ScoreRows.Team((RectTransform)__instance.transform, ___m_team, ___m_minigamePlayerScores);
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
