using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace GameJam.MorePlayers
{
    internal sealed class BoardPages : MonoBehaviour
    {
        internal const int Rows = 8;
        private UIPlayerScore[] rows;
        private readonly int[] pages = new int[Plugin.Seats];
        private TMP_Text caption;
        private float top, pitch;
        private BoardPlayer previous;
        private bool manual;
        internal int Page { get; private set; }

        internal static int VisibleCount(int total, int page) => System.Math.Min(Rows, total - page * Rows);

        internal void Initialize(List<IScoreUI> scores, float startingY, float rowPitch)
        {
            top = startingY;
            pitch = rowPitch;
            rows = new UIPlayerScore[scores.Count];
            for (int i = 0; i < rows.Length; ++i)
            {
                rows[i] = (UIPlayerScore)scores[i];
                pages[i] = -1;
            }

            var name = (TMP_Text)AccessTools.Field(typeof(UIPlayerScore), "m_nameText").GetValue(rows[0]);
            caption = Instantiate(name, transform, false);
            caption.raycastTarget = false;
            caption.alignment = TextAlignmentOptions.Center;
            caption.enableAutoSizing = false;
            caption.fontSize = 24;
            caption.color = Color.white;
            caption.margin = Vector4.zero;
            caption.overflowMode = TextOverflowModes.Overflow;
            var rect = caption.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            // The row's root is only an anchor. Its native score artwork spans 280 units.
            rect.sizeDelta = new Vector2(280f, 38f);
            rect.localScale = Vector3.one;
        }

        internal bool ChangedPage(int row, int rank)
        {
            int next = rank / Rows;
            if (pages[row] == next) return false;
            pages[row] = next;
            return true;
        }

        internal void Flip()
        {
            Page = 1 - Page;
            manual = true;
        }

        private void LateUpdate()
        {
            // The original Hide/Show pair deactivates/reactivates all rows for map and minigame views.
            bool visible = false;
            foreach (var row in rows)
                if (row.gameObject.activeSelf) { visible = true; break; }
            caption.gameObject.SetActive(visible);
            if (!visible) return;

            var board = GameManager.Board;
            var actor = board != null && board.BoardState == GameBoardState.PlayTurns ? board.CurPlayer : null;
            if (actor != previous)
            {
                previous = actor;
                manual = false;
            }
            if (!manual && actor != null) Page = actor.CurScorePosition / Rows;
            if (!GameManager.IsGamePaused && (Input.GetKeyDown(KeyCode.PageUp) || Input.GetKeyDown(KeyCode.PageDown)))
                Flip();

            for (int i = 0; i < rows.Length; ++i)
                if (rows[i].gameObject.activeSelf != (pages[i] == Page))
                    rows[i].gameObject.SetActive(pages[i] == Page);
            caption.rectTransform.anchoredPosition = new Vector2(0, top - pitch * VisibleCount(rows.Length, Page));
            caption.text = Page == 0 ? "PgUp     1 / 2     PgDn" : "PgUp     2 / 2     PgDn";
        }
    }
}
