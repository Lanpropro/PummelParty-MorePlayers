using System.Collections.Generic;
using HarmonyLib;
using ZP.Net;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class DuoTurns
    {
        internal static bool Enabled => Plugin.BoardTest && !Plugin.FriendsMatch &&
            LobbyRules.DuoMode && GameManager.PlayingTeamMode;

        // SortTurnOrderList passes its newly sorted list directly to the markers.
        // Group before the native UI reads it, without touching rolls or results.
        [HarmonyPrefix, HarmonyPatch(typeof(UITurnOrder), "UpdateOrder")]
        private static void BeforeMarkers(List<BoardPlayer> players)
        {
            if (!Enabled || !NetSystem.IsServer || NetSystem.PlayerCount != 1) return;
            var board = GameManager.Board;
            if (board == null || board.CurPlayer != null || board.BoardState == GameBoardState.PlayTurns) return;
            Group(players);
        }

        internal static void Group(List<BoardPlayer> players)
        {
            for (int i = 0; i + 1 < players.Count; i++)
            {
                var team = players[i].GamePlayer.GameTeam;
                if (team?.GetTeamMemberCount() != 2) continue;
                int partner = players.FindIndex(i + 1, p => p.GamePlayer.GameTeam == team);
                if (partner < 0) continue;
                if (partner != i + 1)
                {
                    var second = players[partner];
                    players.RemoveAt(partner);
                    players.Insert(i + 1, second);
                }
                i++;
            }
        }
    }
}
