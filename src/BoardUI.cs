using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class BoardUI
    {
        private static readonly Dictionary<UIPlayerName, Material> ExtraMasks = new Dictionary<UIPlayerName, Material>();

        // Each world-space name needs the same mask ID as its text shader (GlobalID + 1).
        [HarmonyPrefix, HarmonyPatch(typeof(UIPlayerName), "UpdateWorldSpaceMaterial")]
        private static void PrepareNameMask(UIPlayerName __instance, GamePlayer ___m_player, Image ___m_background,
            Material[] ___m_worldSpaceMaskMaterials, ref Material ___m_backgroundMaterial)
        {
            if (!Plugin.BoardTest || ___m_backgroundMaterial != null ||
                ___m_player.GlobalID < ___m_worldSpaceMaskMaterials.Length) return;

            var mask = new Material(___m_worldSpaceMaskMaterials[0]);
            mask.SetFloat("_PlayerNameTagMask", ___m_player.GlobalID + 1);
            ExtraMasks[__instance] = mask;
            ___m_backgroundMaterial = mask;
            ___m_background.material = mask;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIPlayerName), "OnDestroy")]
        private static void ReleaseNameMask(UIPlayerName __instance)
        {
            if (!ExtraMasks.TryGetValue(__instance, out var mask)) return;
            ExtraMasks.Remove(__instance);
            UnityEngine.Object.Destroy(mask);
        }

        // Setup calls UpdateStats immediately, so all rows need every possible rank before setup.
        [HarmonyPrefix, HarmonyPatch(typeof(UIPlayerScore), "Setup")]
        private static void PrepareRow(UIPlayerScore __instance, ref GameObject[] ___m_placements)
        {
            if (!Plugin.BoardTest || GameManager.PlayerCount <= 8 || ___m_placements.Length >= Plugin.Seats) return;

            int first = ___m_placements.Length;
            var template = ___m_placements[first - 1];
            Array.Resize(ref ___m_placements, Plugin.Seats);
            for (int i = first; i < Plugin.Seats; i++)
            {
                var rank = UnityEngine.Object.Instantiate(template, template.transform.parent, false);
                rank.SetActive(false);
                // The original 8th-place artwork and ordinal suffix also apply to places 9–16.
                var number = rank.transform.Find("TextNumber").GetComponent<TMP_Text>();
                number.text = (i + 1).ToString();
                if (i >= 9)
                {
                    // The suffix is a separate fixed-position label, not part of the number.
                    number.fontSize *= 0.8f;
                    var suffix = (RectTransform)rank.transform.Find("TextSuffix");
                    suffix.anchoredPosition += Vector2.right * 7f;
                }
                ___m_placements[i] = rank;
            }

            // ScoreBoardUI reserves a 10-unit gap between its 75-unit rows.
            var canvas = __instance.GetComponentInParent<Canvas>();
            float height = canvas == null ? 1080f : ((RectTransform)canvas.rootCanvas.transform).rect.height;
            float scale = Mathf.Clamp((height * 0.83f / GameManager.PlayerCount - 10f) / 75f, 0.45f, 1f);
            __instance.transform.localScale = new Vector3(scale, scale, 1f);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UIPlayerScore), "GetUIHeight")]
        private static void RowHeight(UIPlayerScore __instance, ref float __result)
        {
            if (Plugin.BoardTest) __result *= __instance.transform.localScale.y;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UITurnOrder), "UpdateOrder")]
        private static void ExtraTurnMarkers(UITurnOrder __instance, List<BoardPlayer> players)
        {
            if (!Plugin.BoardTest || players.Count <= 8) return;
            if (__instance.images.Length == 8)
            {
                var template = __instance.images[7];
                var parent = template.transform.parent;
                Array.Resize(ref __instance.images, Plugin.Seats);
                for (int i = 8; i < Plugin.Seats; ++i)
                    __instance.images[i] = UnityEngine.Object.Instantiate(template, parent, false);

                // A layout group positions clones automatically. Keep the same span for fixed anchors.
                if (parent.GetComponent<LayoutGroup>() == null)
                {
                    Vector3 first = __instance.images[0].transform.localPosition;
                    Vector3 step = (template.transform.localPosition - first) / (Plugin.Seats - 1);
                    for (int i = 0; i < Plugin.Seats; ++i)
                    {
                        var marker = __instance.images[i].transform;
                        marker.localPosition = first + step * i;
                        marker.localScale *= 0.5f;
                    }
                }
            }
            for (int i = 8; i < __instance.images.Length; ++i)
            {
                var marker = __instance.images[i];
                marker.gameObject.SetActive(i < players.Count);
                if (i < players.Count) marker.color = players[i].GamePlayer.Color.skinColor1;
            }
        }
    }
}
