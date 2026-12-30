using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameJam.MorePlayers
{
    [HarmonyPatch(typeof(OptionsWindow), "ShowOptionsPane")]
    internal static class SpeedMenu
    {
        private const string RowName = "MorePlayersBoardSpeed";
        private const string Label = "棋盘自动动作倍速";

        private static TMP_Dropdown dropdown;

        internal static void Refresh()
        {
            if (dropdown != null && dropdown.value != HostSpeed.Index)
                dropdown.SetValueWithoutNotify(HostSpeed.Index);
        }

        private static void Postfix(OptionsWindow __instance, OptionsPane pane)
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
            Refresh();
        }

        private static void Describe(SettingField source)
        {
            var title = (TMP_Text)AccessTools.Field(typeof(SettingField), "m_descriptionTitleText").GetValue(source);
            var body = (TMP_Text)AccessTools.Field(typeof(SettingField), "m_descriptionBodyText").GetValue(source);
            title.text = Label;
            body.text = "房主选择后本局生效。加速自动走格、部分道具动画和电脑行动。\n\n真人选择、瞄准和小游戏保持原速。\n\nF5 恢复原速，F6 减速，F7 加速。";
        }
    }
}
