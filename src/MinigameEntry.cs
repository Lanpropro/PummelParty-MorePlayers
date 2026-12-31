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
        // Published file IDs survive edits. Retest newer Steam revisions before drawing them.
        internal static uint WorkshopVersion(ulong id)
        {
            switch (id)
            {
                case 2935876160UL: return 1781352141; // Do Not Stop!
                case 2930378310UL: return 1707414140; // Jump! Jump! Jump!
                case 2899060772UL: return 1682326257; // Key Fields
                case 2919645427UL: return 1707310569; // Laser Arena
                case 2905298708UL: return 1672413610; // Rising Lava - Factory
                case 3220815318UL: return 1712988101; // Foggy Fall HARD Mode
                case 2901260873UL: return 1671366868; // Mine Runner
                case 2899218509UL: return 1670532144; // Spooky Standoff
                case 2899186846UL: return 1671030332; // Pummel Punch but better
                case 2899049938UL: return 1672963372; // Pummel Punch IN SPACE
                case 3119454304UL: return 1703188705; // House hunting
                case 2904196647UL: return 1671685440; // Ice Age Show Down
                case 2904627164UL: return 1674166347; // Forge King
                case 2900922608UL: return 1670879973; // Platform parkour
                case 2899263118UL: return 1670541200; // Graffiti Leapers
                case 2903345451UL: return 1671896099; // Plinko Party
                case 2900987834UL: return 1671411841; // Cube Rodeo
                case 2900244750UL: return 1670772033; // Castle Run
                case 2907386216UL: return 1682121035; // Stairway to hell
                case 2900060318UL: return 1679938336; // Booksquish
                default: return 0;
            }
        }

        internal static bool InstalledRevision(ulong id)
        {
            var file = new Steamworks.PublishedFileId_t(id);
            var state = (Steamworks.EItemState)Steamworks.SteamUGC.GetItemState(file);
            const Steamworks.EItemState busy = Steamworks.EItemState.k_EItemStateNeedsUpdate |
                Steamworks.EItemState.k_EItemStateDownloadPending | Steamworks.EItemState.k_EItemStateDownloading;
            if ((state & busy) != 0 || (state & Steamworks.EItemState.k_EItemStateInstalled) == 0) return false;
            return Steamworks.SteamUGC.GetItemInstallInfo(file, out _, out _, 512u, out uint updated) &&
                updated != 0 && updated == WorkshopVersion(id);
        }

        private static bool IsTest
        {
            get
            {
                if (!Plugin.BoardTest ||
                    GameManager.partyGameMode != PartyGameMode.BoardGame ||
                    GameManager.PlayerCount != Plugin.MatchSize || !Plugin.SupportsSize(Plugin.MatchSize)) return false;
                if (Plugin.FriendsMatch) return true;
                if (!NetSystem.IsServer || NetSystem.PlayerCount != 1) return false;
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

        internal static bool Supported(MinigameDefinition def) => SupportedFor(def, Plugin.FriendsMatch);

        // Match the installed build by ID and scene, never by a translated or user-supplied title.
        internal static bool SupportedFor(MinigameDefinition def, bool friends)
        {
            if (def == null || (friends && !FriendGames.Allowed(def))) return false;
            // Two team arenas only provide four goals.
            if ((def.MinigameID == 8 || def.MinigameID == 13) && GameManager.PlayingTeamMode &&
                GameManager.GetActiveGameTeamCount() > 4) return false;
            if (def.IsWorkshopNotInternal) return WorkshopVersion(def.MinigameID) != 0;
            if (def.isWorkshop)
                return def.isInternalMod &&
                    ((def.MinigameID == 515 && def.minigameNameToken == "PummelPunchMinigameName") ||
                     (def.MinigameID == 514 && def.minigameNameToken == "AftershockArenaMinigameName") ||
                     (def.MinigameID == 516 && def.minigameNameToken == "HouseHuntingMinigameName") ||
                     (def.MinigameID == 512 && def.minigameNameToken == "FoggyFallMinigameName"));
            switch (def.minigameID)
            {
                case 1: return def.sceneName == "CannonCircle_Scene";
                case 2: return def.sceneName == "Iceberg_Scene";
                case 3: return def.sceneName == "MysteryMaze_Scene";
                case 4: return def.sceneName == "SnowySpin_Scene";
                case 5: return def.sceneName == "Presents_Scene";
                case 6: return def.sceneName == "Snake_Scene";
                case 7: return def.sceneName == "BulletDodge_Scene";
                case 8: return GameManager.PlayingTeamMode && def.sceneName == "Pong_Scene";
                case 9: return def.sceneName == "BombKing_Scene";
                case 10: return def.sceneName == "Racer_Scene";
                case 11: return def.sceneName == "TreasureHunt_Scene";
                case 12: return GameManager.PlayingTeamMode && def.sceneName == "ElementalMages_Scene";
                case 13: return def.sceneName == "ChristmasTheft_Scene";
                case 14: return def.sceneName == "Burglar_Scene";
                case 15: return def.sceneName == "Warlocks_Scene";
                case 16: return def.sceneName == "PassTheBomb_Scene";
                case 17: return def.sceneName == "PlanesRace_Scene";
                case 18: return def.sceneName == "LaserLeap_Scene";
                case 19: return def.sceneName == "SwiftShooters_Scene";
                case 20: return def.sceneName == "SidestepSlope_Scene";
                case 21: return def.sceneName == "Cars_Scene";
                case 22: return def.sceneName == "Finder_Scene";
                case 23: return def.sceneName == "BoxDrop_Scene";
                case 24: return def.sceneName == "Tanks_Scene";
                case 25: return def.sceneName == "Bomber_Scene";
                case 26: return def.sceneName == "SpeedDemon_Scene";
                case 27: return def.sceneName == "Spelling_Scene";
                case 28: return def.sceneName == "SpookySpikes_Scene";
                case 29: return def.sceneName == "MortarMayhem_Scene";
                case 30: return def.sceneName == "Counting_Scene";
                case 31: return def.sceneName == "WinterMaze_Scene";
                case 32: return def.sceneName == "Rhythm_Scene";
                case 33: return def.sceneName == "VoxelTower_Scene";
                case 34: return def.sceneName == "AltitudeAttack_Scene";
                case 35: return def.sceneName == "LightningMinigame_Scene";
                case 36: return def.sceneName == "Runner_Scene";
                case 37: return def.sceneName == "MotorMurder_Scene";
                case 38: return def.sceneName == "BarnBrawl_Scene";
                case 39: return def.sceneName == "SpeedySpotlights_Scene";
                case 40: return def.sceneName == "Planes_Scene";
                case 45: return def.sceneName == "PackAndPile_Scene";
                case 46: return def.sceneName == "BattyBatter_Scene";
                case 47: return def.sceneName == "BilliardBattle_Scene";
                case 48: return def.sceneName == "RollyRagdolls_Scene";
                case 49: return def.sceneName == "BoundingBlocks_Scene";
                case 50: return def.sceneName == "SelfishStride_Scene";
                case 51: return def.sceneName == "FracturedFaces_Scene";
                case 52: return def.sceneName == "MemoryMenu_Scene";
                case 53: return def.sceneName == "ForkliftFling_Scene";
                case 54: return def.sceneName == "RiskyRubberbands_Scene";
                default: return false;
            }
        }

        internal static bool Playing => IsTest && Supported(GameManager.CurrentMinigameDef);
        internal static bool IsEditorTest => Playing && GameManager.CurrentMinigameDef.isWorkshop;

        // The editor only prepares controllers whose IDs are in the native shortlist
        // at board load. Use that same shortlist for the draw, including on refresh.
        [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "SelectPossibleMinigamesThisGame")]
        private static void Prepare(List<MinigameDefinition> ___m_possibleMinigamesThisGameMasterList)
        {
            if (!IsTest || !NetSystem.IsServer) return;
            var pool = ___m_possibleMinigamesThisGameMasterList;
            pool.Clear();
            GameManager.PossibleMinigameIDs.Clear();
            foreach (var game in GameManager.GetMinigameList())
            {
                if (!Supported(game) || !game.enabled) continue;
                if (Plugin.FriendsMatch)
                {
                    if (!NativeLobby.FriendEnabled(game)) continue;
                }
                else if (game.IsWorkshopNotInternal ? !LobbyRules.IncludeWorkshop || !InstalledRevision(game.MinigameID)
                                                   : !game.GetIsActive()) continue;
                pool.Add(game);
                GameManager.PossibleMinigameIDs.Add(game.MinigameID);
            }
            GameManager.RefreshPossibleMinigamesList();
            Debug.Log("[MorePlayers] Prepared " + pool.Count + " minigames for rotation.");
        }

        // Workshop refreshes rebuild both native lists. Keep this match's history by stable ID.
        private static readonly HashSet<ulong> drawn = new HashSet<ulong>();
        private static readonly List<ulong> recent = new List<ulong>();

        internal static void ResetRotation()
        {
            drawn.Clear();
            recent.Clear();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "GetRandomMinigame")]
        private static bool Select(ref MinigameDefinition __result, List<MinigameDefinition> ___m_possibleMinigamesThisGame)
        {
            if (!IsTest || !NetSystem.IsServer) return true;
            var remaining = ___m_possibleMinigamesThisGame;
            GameManager.RefreshPossibleMinigamesList();
            var ids = new HashSet<ulong>();
            remaining.RemoveAll(game => !Supported(game) || !game.enabled ||
                (game.isWorkshop && game.minigameControllerPfbPath != "SimpleModController") ||
                !ids.Add(game.MinigameID));
            if (remaining.Count == 0)
            {
                Debug.LogWarning("[MorePlayers] No enabled compatible minigames. Continuing board.");
                __result = null;
                return false;
            }
            int total = remaining.Count;
            if (drawn.IsSupersetOf(ids)) drawn.Clear();
            remaining.RemoveAll(game => drawn.Contains(game.MinigameID));
            // Avoid the last half of the pool across cycles. Relax oldest first if the pool shrank.
            while (recent.Count > total / 2) recent.RemoveAt(0);
            var choices = remaining.FindAll(game => !recent.Contains(game.MinigameID));
            while (choices.Count == 0)
            {
                recent.RemoveAt(0);
                choices = remaining.FindAll(game => !recent.Contains(game.MinigameID));
            }
            var selected = choices[GameManager.rand.Next(choices.Count)];
            drawn.Add(selected.MinigameID);
            recent.Add(selected.MinigameID);
            remaining.RemoveAll(game => game.MinigameID == selected.MinigameID);
            __result = selected;
            Debug.Log($"[MorePlayers] Selected {selected.minigameName} id={selected.MinigameID}, remaining={remaining.Count}/{total}");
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
            int count = Plugin.MatchSize;
            if (TrackSupport.Cars(__instance, count) || StationSupport.Expand(__instance, count) ||
                ArenaSupport.Expand(__instance, count) || BoardStarts.Expand(__instance, count) ||
                FaceSupport.Expand(__instance, count) || ElementSupport.Expand(__instance, count) || MortarSupport.Expand(__instance, count) ||
                SceneStarts.Expand(__instance, count)) return;
            var points = __instance.SpawnPoints;
            if (__instance is SpookySpikesController || __instance is RunnerController) return;
            bool circle = __instance is CannonCircleController || __instance is SnowySpinController || __instance is SnakeController ||
                __instance is VoxelTowerController || __instance is BoundingBlocksController;
            if (circle)
            {
                var eight = __instance.Root.transform.Find("SpawnPoints8");
                if (eight != null && eight.childCount == 8)
                {
                    points = new Transform[8];
                    for (int i = 0; i < points.Length; ++i) points[i] = eight.GetChild(i);
                }
            }
            if (points.Length < 2 || points.Length >= Plugin.MatchSize ||
                (!circle && __instance.spawnPositionType != MinigameSpawnPositionType.Spread)) return;
            var start = points[0];
            var end = points[points.Length - 1];
            var side = Vector3.Cross(Vector3.up, (end.position - start.position).normalized);
            float spacing = __instance is BilliardBattleController ? 1.2f : .8f;
            if (!circle && !NeedsOffset(Vector3.Distance(start.position, end.position), Plugin.MatchSize, spacing)) return;
            var center = Vector3.zero;
            if (circle)
            {
                foreach (var point in points) center += point.position;
                center /= points.Length;
            }
            var radius = start.position - center;
            if (__instance is BoundingBlocksController) radius = radius.normalized * 19f;
            var spread = new Transform[Plugin.MatchSize];
            for (int i = 0; i < spread.Length; i++)
            {
                var turn = circle ? Quaternion.AngleAxis(360f * i / spread.Length, Vector3.up) : Quaternion.identity;
                var target = circle ? center + turn * radius :
                    Vector3.Lerp(start.position, end.position, (float)i / (spread.Length - 1)) +
                        (i % 2 == 0 ? side * spacing : Vector3.zero);
                var extra = new GameObject("MorePlayersSpawn" + i).transform;
                extra.SetParent(start.parent, false);
                extra.SetPositionAndRotation(target, turn * start.rotation);
                spread[i] = extra;
            }
            __instance.SpawnPoints = spread;
            __instance.spawnPositionType = MinigameSpawnPositionType.Default;
            Debug.Log("[MorePlayers] Expanded " + spread.Length + (circle ? " circular" : " staggered") + " spawn positions.");
        }

        internal static bool NeedsOffset(float length, int count, float spacing = .8f) => length < spacing * (count - 1);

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
