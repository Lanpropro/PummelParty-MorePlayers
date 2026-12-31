using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using TMPro;
using UnityEngine;
using ZP.Net;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class HostSpeed
    {
        private static readonly float[] Rates = { 1f, 1.5f, 2f, 3f };
        private static int index;
        private static float applied = 1f;
        private static TMP_Text speedHint;
        private static float hideHintAt;
        private static bool pending;
        internal static float Selected => Rates[index];
        internal static int Index => index;
        internal static int Count => Rates.Length;
        internal static bool CanChange => Plugin.BoardTest && GameManager.partyGameMode == PartyGameMode.BoardGame &&
            Plugin.SupportsSize(Plugin.MatchSize) && NetSystem.IsServer &&
            GameManager.Board != null && GameManager.Minigame == null;

        internal static bool CanAccelerate(GameBoardState board, bool bot, BoardPlayerState state, bool challenge = false)
        {
            if (challenge) return false;
            if (board != GameBoardState.PlayTurns && board != GameBoardState.SpawnGoal &&
                board != GameBoardState.PrePlayTurns) return false;
            return bot || state == BoardPlayerState.Idle || state == BoardPlayerState.Moving ||
                state == BoardPlayerState.MoveArc || state == BoardPlayerState.MoveOffset ||
                state == BoardPlayerState.MoveJump || state == BoardPlayerState.MoveTeleport;
        }

        // These native items have finished collecting input once Use has run.
        // A present can still open a selection screen, and an arcade challenge
        // involves another player even when initiated by a bot.
        internal static bool Automatic(Item item) =>
            item is RocketSkewerItem || item is BoxingGloveItem || item is BeeHiveItem ||
            item is ShotgunItem || item is GigaLaserItem || item is EnlargeRayItem ||
            item is LightSwordsItem || item is WreckingBallItem || item is NukeBarrelItem ||
            item is SwapItem || item is MagnetItem || item is TopHatItem;

        internal static bool SafeAction(BoardActionType action, SimpleBoardAction simple) =>
            action != BoardActionType.ShellGame && action != BoardActionType.LoadMinigame &&
            action != BoardActionType.ShowMinigameResults && action != BoardActionType.ShowWinner &&
            simple != SimpleBoardAction.ChooseMinigame && simple != SimpleBoardAction.StartMinigame &&
            simple != SimpleBoardAction.RollDiceTurnOrder;

        private static bool SafePhase(GameBoardController board)
        {
            if (!CanAccelerate(board.BoardState, false, BoardPlayerState.Idle) ||
                !SafeAction(board.CurActionType, board.CurSimpleActionType)) return false;
            var current = board.CurPlayer;
            if (current == null) return true;
            if (current.GamePlayer == null) return false;
            var item = current.EquippedItem;
            if (item is ChallengeItem || item is PresentItem || item is MOD_Item) return false;
            if (board.BoardState == GameBoardState.PlayTurns)
            {
                if (current.PlayerState == BoardPlayerState.ItemUsing)
                    return Automatic(item) && (item.CurState == Item.ItemState.Using ||
                        (item.CurState == Item.ItemState.Finished && board.CurSimpleActionType == SimpleBoardAction.FinishUsingItem));
                if (board.CurActionType == BoardActionType.Wait &&
                    ((current.PlayerState == BoardPlayerState.GetTurnInput && !current.IsRollingDice) ||
                     (current.PlayerState == BoardPlayerState.CompletedInteraction && !current.IsInInteractionSession)))
                    return true;
            }
            return CanAccelerate(board.BoardState, current.GamePlayer.IsAI, current.PlayerState);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GameBoardController), "SetState")]
        private static void RestoreBeforePhase(GameBoardState new_state)
        {
            if (applied > 1f && Plugin.BoardTest && !CanAccelerate(new_state, true, BoardPlayerState.Idle))
                Apply(1f);
        }

        // A movement-to-input transition can still have the previous frame's scaled delta.
        // Clamp only the turn countdown. Leave native pause, slow motion and movement intact.
        internal static float DecisionDelta(float scaled, float real) => Mathf.Min(scaled, real);

        private static float TurnDelta()
        {
            float dt = Time.deltaTime;
            return Plugin.BoardTest && index > 0 ? DecisionDelta(dt, Time.unscaledDeltaTime) : dt;
        }

        [HarmonyTranspiler, HarmonyPatch(typeof(BoardPlayer), "Update")]
        private static IEnumerable<CodeInstruction> TurnClock(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var timer = AccessTools.Field(typeof(BoardPlayer), "m_turnTimeTaken");
            int store = code.FindIndex(i => i.StoresField(timer));
            if (store < 3 || !code[store - 3].LoadsField(timer) ||
                !code[store - 2].Calls(AccessTools.PropertyGetter(typeof(Time), "deltaTime")) ||
                code[store - 1].opcode != OpCodes.Add)
                throw new System.InvalidOperationException("Unexpected board countdown");
            code[store - 2].operand = AccessTools.Method(typeof(HostSpeed), nameof(TurnDelta));
            return code;
        }

        // SetState can expose input to other scripts before this frame's LateUpdate.
        [HarmonyPrefix, HarmonyPatch(typeof(BoardPlayer), "SetState")]
        private static void RestoreBeforeInput(BoardPlayer __instance, BoardPlayerState newState)
        {
            if (applied <= 1f || !Plugin.BoardTest || __instance.GamePlayer == null) return;
            if (!CanAccelerate(GameBoardState.PlayTurns, __instance.GamePlayer.IsAI, newState) ||
                ((newState == BoardPlayerState.ItemEquipped || newState == BoardPlayerState.ItemUsing) &&
                 !Automatic(__instance.EquippedItem)))
                Apply(1f);
        }

        internal static void Change(int direction) =>
            SetIndex(direction == 0 ? 0 : Mathf.Clamp(index + direction, 0, Count - 1));

        internal static void SetIndex(int value)
        {
            if (!CanChange || value < 0 || value >= Count) return;
            index = value;
            Debug.Log($"[MorePlayers] Board speed selected: level={index}");
            if (index == 0 || Plugin.FriendsMatch) Apply(1f);
            if (!GameManager.IsGamePaused) ShowHint(BoardSpeedSync.Pending);
        }

        // The native large-message area is often busy showing turn order or dice prompts.
        private static void ShowHint(bool waiting)
        {
            if (speedHint == null)
            {
                var counter = GameManager.UIController?.GetComponentInChildren<UITurnCounter>(true);
                if (counter == null) return;
                var number = (TMP_Text)AccessTools.Field(typeof(UITurnCounter), "m_turnCountText").GetValue(counter);
                var label = (TMP_Text)AccessTools.Field(typeof(UITurnCounter), "m_labelText").GetValue(counter);
                speedHint = Object.Instantiate(number, label.transform, false);
                speedHint.raycastTarget = false;
                speedHint.alignment = TextAlignmentOptions.Right;
                var rect = speedHint.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
                rect.pivot = new Vector2(1, .5f);
                rect.sizeDelta = new Vector2(210, 48);
                rect.anchoredPosition = new Vector2(-15, 0);
            }
            speedHint.text = waiting ? "同步中 1×" : "棋盘 " + Selected.ToString("0.#") + "×";
            speedHint.gameObject.SetActive(true);
            hideHintAt = Time.unscaledTime + 1.8f;
        }

        internal static void Tick()
        {
            if (GameManager.partyGameMode != PartyGameMode.BoardGame) return;
            if (speedHint != null && speedHint.gameObject.activeSelf && Time.unscaledTime >= hideHintAt)
                speedHint.gameObject.SetActive(false);
            var board = GameManager.Board;
            if (CanChange)
            {
                if (Input.GetKeyDown(KeyCode.F5)) Change(0);
                if (Input.GetKeyDown(KeyCode.F6)) Change(-1);
                if (Input.GetKeyDown(KeyCode.F7)) Change(1);
            }
            bool wasPending = pending;
            bool synced = Plugin.FriendsMatch ? BoardSpeedSync.Tick(ref index) :
                NetSystem.IsServer && NetSystem.PlayerCount == 1;
            pending = BoardSpeedSync.Pending;
            if (wasPending != pending && CanChange && !GameManager.IsGamePaused) ShowHint(pending);
            // In a friends match Esc opens only the local menu. The board keeps
            // running on every machine. Apply still preserves a real pause.
            bool fast = synced && index > 0 && Plugin.SupportsSize(Plugin.MatchSize) &&
                board != null && GameManager.Minigame == null &&
                (Plugin.FriendsMatch || !GameManager.IsGamePaused) && SafePhase(board);
            Apply(fast ? Selected : 1f);
        }

        private static void Apply(float rate)
        {
            // Never overwrite a pause, slow-motion effect, or another component's time scale.
            if (Time.timeScale != applied)
            {
                if (Time.timeScale != 1f) return;
                applied = 1f;
            }
            if (rate != applied) Time.timeScale = applied = rate;
        }

        internal static void Reset()
        {
            Apply(1f);
            applied = 1f;
            index = 0;
            pending = false;
            BoardSpeedSync.Reset();
            if (speedHint != null) Object.Destroy(speedHint.gameObject);
            speedHint = null;
        }
    }
}
