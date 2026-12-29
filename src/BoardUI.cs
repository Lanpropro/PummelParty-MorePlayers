using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class BoardUI
    {
        private static readonly Dictionary<UIPlayerName, Material> ExtraMasks = new Dictionary<UIPlayerName, Material>();

        // The board can reach a fork before Rewired sees any device input. Both calls
        // test for a joystick; use the game's mouse path until a device is active.
        internal static ControllerType InputType(Controller controller) =>
            Plugin.BoardTest && controller == null ? ControllerType.Mouse : controller.type;

        [HarmonyTranspiler, HarmonyPatch(typeof(GameBoardController), "Update")]
        private static IEnumerable<CodeInstruction> TurnInput(IEnumerable<CodeInstruction> instructions)
            => GuardInput(instructions);

        [HarmonyTranspiler, HarmonyPatch(typeof(GameBoardController), "CreateDirectionChoices")]
        private static IEnumerable<CodeInstruction> GuardInput(IEnumerable<CodeInstruction> instructions)
        {
            var getter = AccessTools.PropertyGetter(typeof(Controller), "type");
            int replaced = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(getter))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(BoardUI), nameof(InputType));
                    ++replaced;
                }
                yield return instruction;
            }
            if (replaced != 1) throw new InvalidOperationException("Unexpected board controller input layout");
        }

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
        private static void PrepareRow(ref GameObject[] ___m_placements)
        {
            int count = Plugin.MatchSize;
            if (!Plugin.BoardTest || ___m_placements.Length >= count) return;

            int first = ___m_placements.Length;
            var template = ___m_placements[first - 1];
            Array.Resize(ref ___m_placements, count);
            for (int i = first; i < count; i++)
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
        }

        // Keep the native sorting and movement, wrapping only the target positions.
        [HarmonyPostfix, HarmonyPatch(typeof(ScoreBoardUI), "CalculateTargetPositions")]
        private static void PageScores(ScoreBoardUI __instance, List<IScoreUI> ___m_scoreUIs,
            List<float> ___m_lastYValues, List<float> ___m_targetYValues, float ___m_verticalSpacing,
            float ___m_startingYPosition)
        {
            if (!Plugin.BoardTest || ___m_scoreUIs.Count <= BoardPages.Rows ||
                ___m_scoreUIs.Count != Plugin.MatchSize || !(___m_scoreUIs[0] is UIPlayerScore)) return;
            float pitch = ___m_verticalSpacing + ___m_scoreUIs[0].GetUIHeight();
            var pages = __instance.GetComponent<BoardPages>();
            if (pages == null)
            {
                pages = __instance.gameObject.AddComponent<BoardPages>();
                pages.Initialize(___m_scoreUIs, ___m_startingYPosition, pitch);
            }
            for (int i = 0; i < ___m_scoreUIs.Count; ++i)
            {
                int rank = ___m_scoreUIs[i].GetPlacement();
                float target = ___m_startingYPosition - (rank % BoardPages.Rows) * pitch;
                ___m_targetYValues[i] = target;
                if (pages.ChangedPage(i, rank)) ___m_lastYValues[i] = target;
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UITurnOrder), "UpdateOrder")]
        private static void ExtraTurnMarkers(UITurnOrder __instance, List<BoardPlayer> players)
        {
            if (!Plugin.BoardTest || players.Count <= 8) return;
            if (__instance.images.Length == 8)
            {
                int count = Plugin.MatchSize;
                var template = __instance.images[7];
                var parent = template.transform.parent;
                Array.Resize(ref __instance.images, count);
                for (int i = 8; i < count; ++i)
                    __instance.images[i] = UnityEngine.Object.Instantiate(template, parent, false);

                // A layout group positions clones automatically. Keep the same span for fixed anchors.
                if (parent.GetComponent<LayoutGroup>() == null)
                {
                    Vector3 first = __instance.images[0].transform.localPosition;
                    Vector3 step = (template.transform.localPosition - first) / (count - 1);
                    for (int i = 0; i < count; ++i)
                    {
                        var marker = __instance.images[i].transform;
                        marker.localPosition = first + step * i;
                        marker.localScale *= 8f / count;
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
