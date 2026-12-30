using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameJam.MorePlayers
{
    internal static class ScoreRows
    {
        private const float Card = 200f;

        // Keep the original hue and border. Only lift text that disappears on a dark scene.
        internal static Color LabelColor(Color color)
        {
            float light = color.grayscale;
            return light < .60f ? Color.Lerp(color, Color.white, (.60f - light) / (1f - light)) : color;
        }

        // ScoreParent survives the minigame. Only opt the temporary native cards out
        // of its horizontal layout, leaving the animation and live score bindings intact.
        private static void Place(RectTransform wrapper, float x, float y, float scale)
        {
            var element = wrapper.GetComponent<LayoutElement>() ?? wrapper.gameObject.AddComponent<LayoutElement>();
            element.ignoreLayout = true;
            wrapper.anchorMin = wrapper.anchorMax = new Vector2(.5f, 0);
            wrapper.localScale = new Vector3(scale, scale, 1f);
            wrapper.anchoredPosition = new Vector2(x * scale, y);
            GameManager.Minigame.GetComponent<ScoreZoom>().Register(wrapper);
        }

        internal static void Solo(RectTransform wrapper, int id)
        {
            int top = (Plugin.MatchSize + 1) / 2;
            int index = id < top ? id : id - top;
            int count = id < top ? top : Plugin.MatchSize - top;
            float scale = Mathf.Min(.80f, (((RectTransform)wrapper.parent).rect.width - 48) / (top * (Card + 10)));
            // The native solo wrapper has zero height. The portrait extends upward.
            Place(wrapper, (index - (count - 1) * .5f) * (Card + 10), id < top ? 166 : 24, scale);
        }

        // At most eight teams. Try every partition keeping the first team on top.
        // A zero mask means there is no way to fit two rows of eight intact.
        internal static int TopMask(int[] counts)
        {
            int total = 0, best = 0, difference = int.MaxValue;
            foreach (int size in counts) total += size;
            for (int mask = 1; mask < (1 << counts.Length) - 1; mask += 2)
            {
                int top = 0;
                for (int i = 0; i < counts.Length; i++)
                    if ((mask & (1 << i)) != 0) top += counts[i];
                int delta = Math.Abs(total - 2 * top);
                if (top > 8 || total - top > 8 || delta >= difference) continue;
                best = mask;
                difference = delta;
            }
            return best;
        }

        internal static int UpperMembers(int count, int prior) => (count + 1 - prior % 2) / 2;

        internal static void Team(RectTransform panel, GameTeam team, UIMinigameScore[] players)
        {
            var teams = GameManager.GetActiveTeams();
            int index = teams.IndexOf(team);
            int[] counts = teams.ConvertAll(t => t.GetTeamMemberCount()).ToArray();
            int mask = TopMask(counts);
            var wrapper = (RectTransform)panel.parent;
            bool upper = (mask & (1 << index)) != 0;
            float score = GameManager.CurrentMinigameDef.pointsVisibleInUI ? 100f : 0f;
            float width = 0, x = 0;
            int prior = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                if (((mask & (1 << i)) != 0) != upper) continue;
                int columns = mask == 0 ? (counts[i] + 1) / 2 : counts[i];
                float teamWidth = columns * Card + score;
                if (i == index) x = width + teamWidth * .5f;
                if (i < index) prior += counts[i];
                width += teamWidth + 24;
            }
            width -= 24;
            float scale = Mathf.Min(.68f, (((RectTransform)wrapper.parent).rect.width - 48) / width);
            float y = upper ? 232 : 65;
            if (mask == 0)
            {
                // Split inside the original team frame. Alternate the extra member
                // of each odd team between rows, so even 15+1 fits as 8 and 8.
                int count = counts[index];
                int top = UpperMembers(count, prior);
                if (count == 1) y = top == 1 ? 183 : 71;
                else
                {
                    y = 127;
                    panel.sizeDelta = wrapper.sizeDelta = new Vector2(((count + 1) / 2) * Card + score, 264);
                    var group = players[0].transform.parent.parent.GetComponent<LayoutGroup>();
                    if (group != null) group.enabled = false;
                    if (score > 0)
                    {
                        var label = (RectTransform)players[0].transform.parent.parent.Find("TeamScoreArea");
                        label.anchorMin = label.anchorMax = label.pivot = new Vector2(0, .5f);
                        label.sizeDelta = new Vector2(score, 100f);
                        label.anchoredPosition = Vector2.zero;
                    }
                    for (int i = 0; i < count; i++)
                    {
                        var member = (RectTransform)players[i].transform.parent;
                        member.anchorMin = member.anchorMax = new Vector2(.5f, .5f);
                        int column = i < top ? i : i - top;
                        int members = i < top ? top : count - top;
                        member.anchoredPosition = new Vector2((column - (members - 1) * .5f) * Card + score * .5f, i < top ? 82 : -82);
                    }
                }
            }
            Place(wrapper, x - width * .5f, y, scale);
        }
    }

    internal struct ScoreSize
    {
        private float elapsed;
        private bool manual, compact;

        internal float Advance(float delta, bool toggle)
        {
            if (toggle)
            {
                manual = true;
                compact = !compact;
            }
            if (!manual)
            {
                elapsed += delta;
                compact = elapsed >= 3f;
            }
            return compact ? .60f : 1f;
        }
    }

    // Scale the transient solo / whole-team wrappers around the bottom center.
    // Leave the persistent ScoreParent and all of the game's live bindings untouched.
    internal sealed class ScoreZoom : MonoBehaviour
    {
        private readonly List<(RectTransform rect, Vector2 position, Vector3 scale)> cards =
            new List<(RectTransform, Vector2, Vector3)>();
        private ScoreSize size;
        private float factor = 1f;

        internal void Register(RectTransform rect)
        {
            cards.Add((rect, rect.anchoredPosition, rect.localScale));
        }

        private static bool TogglePressed()
        {
            if (!GameManager.PollInput || !GameManager.HasFocus || !Input.GetKeyDown(KeyCode.Tab)) return false;
            var system = EventSystem.GetSystem(0);
            var selected = system == null ? null : system.currentSelectedGameObject;
            return selected == null || (!system.IsUsingAnInputField() &&
                !(selected.TryGetComponent<TMPro.TMP_InputField>(out var field) && field.isFocused));
        }

        private void LateUpdate()
        {
            if (cards.Count == 0 || !Plugin.BoardTest || GameManager.IsGamePaused ||
                GameManager.Minigame == null || GameManager.Minigame.State != MinigameControllerState.Playing) return;
            float target = size.Advance(Time.deltaTime, TogglePressed());
            if (target == factor) return;
            factor = Mathf.MoveTowards(factor, target, 2f * Time.deltaTime);
            foreach (var card in cards)
            {
                if (card.rect == null) continue;
                card.rect.anchoredPosition = card.position * factor;
                card.rect.localScale = new Vector3(card.scale.x * factor, card.scale.y * factor, 1f);
            }
        }
    }
}
