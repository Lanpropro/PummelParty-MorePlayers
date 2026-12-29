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
        private static TMP_Text pauseTitle;
        private static TMP_Text speedHint;
        private static float hideHintAt;
        internal static float Selected => Rates[index];

        internal static bool CanAccelerate(GameBoardState board, bool bot, BoardPlayerState state)
        {
            if (board == GameBoardState.SpawnGoal || board == GameBoardState.PrePlayTurns) return true;
            if (board != GameBoardState.PlayTurns) return false;
            return bot || state == BoardPlayerState.Idle || state == BoardPlayerState.Moving ||
                state == BoardPlayerState.MoveArc || state == BoardPlayerState.MoveOffset ||
                state == BoardPlayerState.MoveJump || state == BoardPlayerState.MoveTeleport;
        }

        private static string Label => "棋盘倍速 " + Selected.ToString("0.#") + "×   F6 -   F7 +   F5 重置";

        // SetState can expose input to other scripts before this frame's LateUpdate.
        [HarmonyPrefix, HarmonyPatch(typeof(BoardPlayer), "SetState")]
        private static void RestoreBeforeInput(BoardPlayer __instance, BoardPlayerState newState)
        {
            if (applied > 1f && Plugin.BoardTest && !CanAccelerate(GameBoardState.PlayTurns, false, newState)
                && __instance.GamePlayer != null && !__instance.GamePlayer.IsAI)
                Apply(1f);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UIPauseScreen), "ShowScreen")]
        private static void SpeedHint(TextMeshProUGUI ___m_titleText)
        {
            if (!Plugin.BoardTest || !NetSystem.IsServer || GameManager.Minigame != null) return;
            pauseTitle = ___m_titleText;
            pauseTitle.text = Label;
        }

        internal static void Change(int direction)
        {
            if (!Plugin.BoardTest || !NetSystem.IsServer || GameManager.Board == null || GameManager.Minigame != null) return;
            index = direction == 0 ? 0 : Mathf.Clamp(index + direction, 0, Rates.Length - 1);
            if (GameManager.IsGamePaused)
            {
                if (pauseTitle != null) pauseTitle.text = Label;
            }
            else ShowHint();
        }

        // The native large-message area is often busy showing turn order or dice prompts.
        private static void ShowHint()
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
            speedHint.text = "棋盘 " + Selected.ToString("0.#") + "×";
            speedHint.gameObject.SetActive(true);
            hideHintAt = Time.unscaledTime + 1.8f;
        }

        internal static void Tick()
        {
            if (speedHint != null && speedHint.gameObject.activeSelf && Time.unscaledTime >= hideHintAt)
                speedHint.gameObject.SetActive(false);
            var board = GameManager.Board;
            if (board != null && GameManager.Minigame == null && NetSystem.IsServer)
            {
                if (Input.GetKeyDown(KeyCode.F5)) Change(0);
                if (Input.GetKeyDown(KeyCode.F6)) Change(-1);
                if (Input.GetKeyDown(KeyCode.F7)) Change(1);
            }
            bool fast = false;
            if (board != null && GameManager.Minigame == null && NetSystem.IsServer &&
                NetSystem.PlayerCount == 1 && !GameManager.IsGamePaused && index > 0)
            {
                var current = board.CurPlayer;
                fast = CanAccelerate(board.BoardState, current != null && current.GamePlayer.IsAI,
                    current != null ? current.PlayerState : BoardPlayerState.Idle);
            }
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
            pauseTitle = null;
            if (speedHint != null) Object.Destroy(speedHint.gameObject);
            speedHint = null;
        }
    }
}
