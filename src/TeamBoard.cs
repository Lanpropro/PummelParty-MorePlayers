using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class TeamBoard
    {
        // Native rows report 75 units per header and 34 per member, plus 10 between teams.
        // Leave the same space for board controls as the eight solo score rows.
        internal static float ScoreScale(int playerCount, int teamCount) =>
            System.Math.Min(1f, (680f - 10f * teamCount) / (75f * teamCount + 34f * playerCount));

        [HarmonyPostfix, HarmonyPatch(typeof(UITeamScore), "GetUIHeight")]
        private static void TeamHeight(ref float __result)
        {
            if (Plugin.BoardTest) __result *= ScoreScale(Plugin.MatchSize, GameManager.GetActiveGameTeamCount());
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UITeamScore), "Setup")]
        private static void TeamRow(UITeamScore __instance, GameTeam team, List<Image> ___m_playerIconImages)
        {
            if (!Plugin.BoardTest) return;
            float scale = ScoreScale(Plugin.MatchSize, GameManager.GetActiveGameTeamCount());
            __instance.transform.localScale *= scale;

            // The member list grows automatically, but the header has only four silhouettes.
            int count = team.GetTeamMemberCount();
            var icons = ___m_playerIconImages;
            if (count <= icons.Count) return;
            var parent = (RectTransform)icons[0].transform.parent;
            parent.GetComponent<LayoutGroup>().enabled = false;
            int rows = count > 8 ? 2 : 1;
            int columns = (count + rows - 1) / rows;
            var iconSize = icons[0].rectTransform.rect;
            float fit = Mathf.Min(parent.rect.width / (columns * iconSize.width),
                parent.rect.height / (rows * iconSize.height));
            for (int i = 0; i < count; ++i)
            {
                if (i >= icons.Count) icons.Add(Object.Instantiate(icons[0], parent, false));
                var rect = icons[i].rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2((i % columns + 0.5f) / columns,
                    1f - (i / columns + 0.5f) / rows);
                rect.anchoredPosition = Vector2.zero;
                rect.localScale = Vector3.one * fit;
            }
        }

        // Vanilla clamps every member after the fourth to the same color.
        [HarmonyPostfix, HarmonyPatch(typeof(GameTeam), "GetPlayerColor")]
        private static void MemberColor(GamePlayer player, List<GamePlayer> ___m_teamMembers,
            List<PlayerColor> ___m_teamMemberColors, ref PlayerColor __result)
        {
            int palette = ___m_teamMemberColors.Count;
            if (!Plugin.Active || ___m_teamMembers.Count <= palette) return;
            int index = ___m_teamMembers.IndexOf(player);
            if (index < palette) return;
            __result = ___m_teamMemberColors[index % palette];
            float tint = 0.13f * (index / palette);
            __result.uiColor = Color.Lerp(__result.uiColor, Color.white, tint);
            __result.skinColor1 = Color.Lerp(__result.skinColor1, Color.white, tint);
            __result.skinColor2 = Color.Lerp(__result.skinColor2, Color.white, tint);
        }
    }
}
