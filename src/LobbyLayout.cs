using UnityEngine;
using UnityEngine.UI;
using Slot = UIMultiplayerLobbySlot;

namespace GameJam.MorePlayers
{
    internal static class LobbyLayout
    {
        private static Slot[] originals;
        private static RectTransform group;
        private static RectTransform[] rows;
        private static Vector2 groupSize;
        private static Vector3 groupScale;
        private static int focused = -1;

        internal static void Create(UIController ui)
        {
            originals = ui.lobby_slots;
            rows = new[] { (RectTransform)originals[0].transform.parent, (RectTransform)originals[4].transform.parent };
            group = (RectTransform)rows[0].parent;
            groupSize = group.sizeDelta;
            groupScale = group.localScale;
            group.sizeDelta = new Vector2(1730, groupSize.y);
            group.localScale = Vector3.one * Mathf.Min(1f, (((RectTransform)group.parent).rect.width - 20) / 1730f);
            LobbyPortraits.Create(GameManager.MultiplayerLobbyScene);

            var slots = new Slot[Plugin.Seats];
            var staging = new GameObject("MorePlayers Staging", typeof(RectTransform));
            staging.SetActive(false);
            for (int i = 0; i < originals.Length; ++i)
            {
                slots[i] = originals[i];
                slots[i].slotRectTransform.SetParent(group, false);
                // Awake creates its own keyboard. Discard the inherited keys before activating.
                var copy = Object.Instantiate(originals[i], staging.transform, false);
                foreach (var key in copy.keyboardParent.GetComponentsInChildren<KeyboardButton>(true))
                    key.transform.SetParent(staging.transform, false);
                copy.slotRectTransform.SetParent(group, false);
                int index = i + originals.Length;
                copy.slot_index = index;
                LobbyPortraits.Bind(copy, index);
                copy.Reset();
                slots[index] = copy;
            }
            Object.Destroy(staging);
            ui.lobby_slots = slots;
        }

        // Only move the cards. Their indices and native button targets stay in network order.
        internal static int GridIndex(int seat, int local) => seat == local ? -1 : seat < local ? seat : seat - 1;

        internal static void Focus(UIController ui, int local)
        {
            if (local < 0) local = Mathf.Max(focused, 0);
            if (local == focused) return;
            focused = local;
            for (int i = 0; i < ui.lobby_slots.Length; ++i)
            {
                int cell = GridIndex(i, local);
                var rect = ui.lobby_slots[i].slotRectTransform;
                rect.anchorMin = rect.anchorMax = Vector2.up;
                float scale = cell < 0 ? 1.95f : .64f;
                float x = cell < 0 ? 0 : 510 + (cell % 5) * 170;
                float y = cell < 0 ? 16 : 9 + (cell / 5) * 295;
                rect.localScale = Vector3.one * scale;
                rect.anchoredPosition = new Vector2(x + rect.pivot.x * rect.rect.width * scale,
                    -y - (1 - rect.pivot.y) * rect.rect.height * scale);
            }
        }

        internal static void Restore(UIController ui)
        {
            if (ui != null && originals != null)
            {
                for (int i = originals.Length; i < ui.lobby_slots.Length; ++i)
                {
                    ui.lobby_slots[i].gameObject.SetActive(false);
                    Object.Destroy(ui.lobby_slots[i].gameObject);
                }
                ui.lobby_slots = originals;
                group.sizeDelta = groupSize;
                group.localScale = groupScale;
                for (int i = 0; i < originals.Length; ++i)
                {
                    var rect = originals[i].slotRectTransform;
                    rect.SetParent(rows[i / 4], false);
                    rect.localScale = Vector3.one;
                }
                foreach (var row in rows) LayoutRebuilder.ForceRebuildLayoutImmediate(row);
            }
            LobbyPortraits.Restore();
            originals = null;
            rows = null;
            group = null;
            focused = -1;
        }
    }
}
