using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class SpeedMenu
    {
        private const string RowName = "MorePlayersBoardSpeed";
        private const string Label = "棋盘自动动作倍速";

        private static TMP_Dropdown dropdown;
        private static TMP_Text rowTitle;
        private static int shown = -1, shownTotal;

        internal static void Refresh()
        {
            if (dropdown != null && dropdown.value != HostSpeed.Index)
                dropdown.SetValueWithoutNotify(HostSpeed.Index);
            int confirmed = BoardSpeedSync.Pending ? BoardSpeedSync.Confirmed : -1;
            int total = ZP.Net.NetSystem.PlayerCount - 1;
            if (rowTitle == null || (confirmed == shown && total == shownTotal)) return;
            shown = confirmed;
            shownTotal = total;
            rowTitle.text = confirmed < 0 ? Label :
                $"同步 {confirmed}/{total} · 暂用 1×";
        }

        // Native Apply and Back update vanilla fields. Keep the live selection authoritative.
        [HarmonyPostfix, HarmonyPatch(typeof(OptionsWindow), "DoButtonEvent")]
        private static void Applied(OptionsWindow __instance, MainMenuButtonEventType btn_event)
        {
            if (__instance.MainMenu || !HostSpeed.CanChange ||
                (btn_event != MainMenuButtonEventType.ApplyOptions && btn_event != MainMenuButtonEventType.OptionsWindowBack)) return;
            Refresh();
            Debug.Log($"[MorePlayers] Board speed {btn_event}: level={HostSpeed.Index}, pending={BoardSpeedSync.Pending}");
        }

        [HarmonyPostfix, HarmonyPatch(typeof(OptionsWindow), "ShowOptionsPane")]
        private static void Show(OptionsWindow __instance, OptionsPane pane)
        {
            if (__instance.MainMenu || pane != OptionsPane.General) return;
            var source = __instance.optionsGeneralPane.GetComponentInChildren<SettingsDropdown>(true);
            if (source == null) return;
            var parent = source.transform.parent;
            var row = parent.Find(RowName);
            if (row != null) row.gameObject.SetActive(HostSpeed.CanChange);
            if (!HostSpeed.CanChange) return;
            if (row == null)
            {
                // Clone only the native visual control. Never register it as a language setting.
                var container = new GameObject(RowName, typeof(RectTransform), typeof(LayoutElement));
                row = container.transform;
                row.SetParent(parent, false);
                container.GetComponent<LayoutElement>().preferredHeight = ((RectTransform)source.transform).rect.height;
                var content = Object.Instantiate(source.controlObject, row, false);
                content.SetActive(true);
                var title = content.transform.Find("RowBackground/RowText");
                title.GetComponent<I2.Loc.Localize>().enabled = false;
                title.GetComponent<TMP_Text>().text = Label;
                foreach (var trigger in content.GetComponentsInChildren<EventTrigger>(true))
                {
                    trigger.triggers.Clear();
                    var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                    enter.callback.AddListener(_ => Describe(source));
                    trigger.triggers.Add(enter);
                }
                var menu = content.GetComponentInChildren<TMP_Dropdown>(true);
                menu.onValueChanged = new TMP_Dropdown.DropdownEvent();
                menu.ClearOptions();
                menu.AddOptions(new List<string> { "1×（原速）", "1.5×", "2×", "3×" });
                menu.onValueChanged.AddListener(HostSpeed.SetIndex);
            }
            dropdown = row.GetComponentInChildren<TMP_Dropdown>(true);
            rowTitle = row.GetChild(0).Find("RowBackground/RowText").GetComponent<TMP_Text>();
            shown = -2;
            Refresh();
        }

        private static void Describe(SettingField source)
        {
            var title = (TMP_Text)AccessTools.Field(typeof(SettingField), "m_descriptionTitleText").GetValue(source);
            var body = (TMP_Text)AccessTools.Field(typeof(SettingField), "m_descriptionBodyText").GetValue(source);
            title.text = Label;
            body.text = "选好即同步，无需点应用。全员确认后生效，等待时按原速运行并自动重试。加速自动走格、部分道具动画和电脑行动。\n\n真人选择、瞄准和小游戏保持原速。\n\nF5 恢复原速，F6 减速，F7 加速。";
        }
    }
}
