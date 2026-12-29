using UnityEngine;
using ZP.Net;

namespace GameJam.MorePlayers
{
    internal sealed class LobbyPanel
    {
        private static readonly Color Ink = new Color32(239, 245, 255, 255);
        private static readonly Color Muted = new Color32(157, 176, 201, 255);
        private static readonly Color Mint = new Color32(96, 237, 195, 255);
        private static readonly Color Amber = new Color32(255, 198, 115, 255);
        private static readonly Color Navy = new Color32(15, 24, 41, 255);
        private static readonly Color Row = new Color32(29, 42, 64, 255);
        private static readonly Color MyRow = new Color32(22, 69, 74, 255);
        private static readonly Color ButtonColor = new Color32(46, 64, 90, 255);
        private readonly GUIStyle text = new GUIStyle { clipping = TextClipping.Clip, richText = false, wordWrap = false };

        internal void Draw(MultiplayerLobbyController lobby, bool canInvite, bool canLeave)
        {
            Matrix4x4 matrix = GUI.matrix;
            Color color = GUI.color, content = GUI.contentColor;
            bool enabled = GUI.enabled;
            try
            {
                GUI.matrix = Matrix4x4.identity;
                GUI.color = GUI.contentColor = Color.white;
                GUI.enabled = true;
                text.font = Plugin.UiFont;
                Box(new Rect(0, 0, Screen.width, Screen.height), new Color32(6, 12, 24, 240), 0);
                float scale = Mathf.Min(Screen.width / 1184f, Screen.height / 728f);
                var offset = new Vector3((Screen.width - scale * 1184) / 2, (Screen.height - scale * 728) / 2, 0);
                GUI.matrix = Matrix4x4.TRS(offset, Quaternion.identity, new Vector3(scale, scale, 1));
                Box(new Rect(16, 16, 1152, 696), Navy, 20);
                Label(new Rect(48, 34, 620, 42), "Steam 好友房   /   16 人大厅测试", 28, Ink);
                Label(new Rect(48, 77, 645, 28), "仅测试入座、准备和退出。本版本无法开局。", 18, Muted);

                int occupied = 0, ready = 0, mine = -1;
                bool myReady = false;
                var local = NetSystem.MyPlayer;
                for (int column = 0; column < 2; column++)
                {
                    int x = 48 + column * 556;
                    Label(new Rect(x + 15, 119, 60, 30), "座位", 16, Muted);
                    Label(new Rect(x + 78, 119, 240, 30), "玩家", 16, Muted);
                    Label(new Rect(x + 435, 119, 90, 30), "状态", 16, Muted);
                    for (int row = 0; row < 8; row++)
                    {
                        int i = 8 * column + row;
                        int y = 159 + row * 53;
                        bool taken = lobby.SlotStatus(i);
                        bool isMine = taken && local != null && lobby.SlotOwner(i) == local.UserID;
                        bool isReady = taken && Plugin.Ready(lobby, i);
                        if (taken) occupied++;
                        if (isReady) ready++;
                        if (isMine) { mine = i; myReady = isReady; }
                        Box(new Rect(x, y, 532, 46), isMine ? MyRow : Row, 8);
                        Label(new Rect(x + 19, y, 48, 46), (i + 1).ToString("00"), 19, isMine ? Mint : Muted);
                        string name = taken ? (lobby.GetSlotName(i) ?? "").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ') : "空位";
                        Label(new Rect(x + 78, y, 285, 46), name, 19, taken ? Ink : Muted);
                        if (isMine) Label(new Rect(x + 367, y, 43, 46), "我", 17, Mint);
                        if (!taken) continue;
                        Color status = isReady ? Mint : Amber;
                        Box(new Rect(x + 416, y + 19, 8, 8), status, 4);
                        Label(new Rect(x + 435, y, 95, 46), isReady ? "已准备" : "未准备", 18, status);
                    }
                }

                Label(new Rect(728, 43, 190, 52), $"已入座   {occupied} / 16", 22, Ink);
                Label(new Rect(946, 43, 190, 52), $"已准备   {ready} / {occupied}", 22, Mint);
                Box(new Rect(48, 602, 1088, 1), ButtonColor, 0);
                string seat = mine < 0 ? "尚未入座" : $"{mine + 1:00} 号    /    {(myReady ? "已准备" : "未准备")}";
                Label(new Rect(48, 619, 345, 27), "我的座位", 16, Muted);
                Label(new Rect(48, 647, 345, 37), canLeave ? seat : "正在连接 Steam 好友房…", 21, Ink);
                if (Button(438, 144, "离开房间", canLeave)) Plugin.Leave();
                if (canInvite && Button(594, 192, "邀请 Steam 好友", canLeave)) Plugin.Invite();
                if (Button(798, 156, mine >= 0 ? "离开座位" : "重新入座", canLeave && (mine >= 0 || occupied < 16))) Plugin.ToggleSeat();
                if (Button(966, 170, myReady ? "取消准备" : "准备", canLeave && mine >= 0, true)) Plugin.ToggleReady();
            }
            finally
            {
                GUI.matrix = matrix;
                GUI.color = color;
                GUI.contentColor = content;
                GUI.enabled = enabled;
            }
        }

        private static void Box(Rect rect, Color color, float radius)
        {
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0f, radius);
        }

        private void Label(Rect rect, string value, int size, Color color, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            text.alignment = alignment;
            text.fontSize = size;
            text.normal.textColor = color;
            GUI.Label(rect, value, text);
        }

        private bool Button(int x, int width, string caption, bool active, bool primary = false)
        {
            var rect = new Rect(x, 625, width, 54);
            Color fill = active ? (primary ? Mint : ButtonColor) : Row;
            if (active && rect.Contains(Event.current.mousePosition)) fill = Color.Lerp(fill, Color.white, 0.17f);
            Box(rect, fill, 9);
            Label(rect, caption, 19, active ? (primary ? Navy : Ink) : Muted, TextAnchor.MiddleCenter);
            GUI.enabled = active;
            bool clicked = GUI.Button(rect, GUIContent.none, GUIStyle.none);
            GUI.enabled = true;
            return active && clicked;
        }
    }
}
