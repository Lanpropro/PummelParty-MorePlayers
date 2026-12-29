using System;
using UnityEngine;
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

        // At most four teams. Try every partition keeping the first team on top.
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
            float width = 0, x = 0;
            int prior = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                if (((mask & (1 << i)) != 0) != upper) continue;
                int columns = mask == 0 ? (counts[i] + 1) / 2 : counts[i];
                if (i == index) x = width + columns * Card * .5f;
                if (i < index) prior += counts[i];
                width += columns * Card + 24;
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
                    panel.sizeDelta = wrapper.sizeDelta = new Vector2(((count + 1) / 2) * Card, 264);
                    var group = players[0].transform.parent.parent.GetComponent<LayoutGroup>();
                    if (group != null) group.enabled = false;
                    for (int i = 0; i < count; i++)
                    {
                        var member = (RectTransform)players[i].transform.parent;
                        member.anchorMin = member.anchorMax = new Vector2(.5f, .5f);
                        int column = i < top ? i : i - top;
                        int members = i < top ? top : count - top;
                        member.anchoredPosition = new Vector2((column - (members - 1) * .5f) * Card, i < top ? 82 : -82);
                    }
                }
            }
            Place(wrapper, x - width * .5f, y, scale);
        }
    }
}
