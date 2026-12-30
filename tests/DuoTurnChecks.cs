using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using HarmonyLib;

namespace GameJam.MorePlayers
{
    internal static class DuoTurnChecks
    {
        private static void Team(params BoardPlayer[] members)
        {
            var team = (GameTeam)FormatterServices.GetUninitializedObject(typeof(GameTeam));
            AccessTools.Field(typeof(GameTeam), "m_teamMembers").SetValue(team, new List<GamePlayer>());
            foreach (var player in members) team.AddTeamMember(player.GamePlayer);
        }

        internal static void Run()
        {
            var sort = AccessTools.Method(typeof(GameBoardController), "SortTurnOrderList");
            var native = PatchProcessor.GetOriginalInstructions(sort);
            int markers = native.FindIndex(i => i.Calls(AccessTools.Method(typeof(UITurnOrder), "UpdateOrder")));
            if (markers < 1 || native[markers - 1].opcode != OpCodes.Ldfld ||
                !Equals(native[markers - 1].operand, AccessTools.Field(typeof(GameBoardController), "turnOrderList")))
                throw new Exception("Turn markers no longer receive the board turn list");

            for (int n = 9; n <= 16; n++)
            {
                var p = Enumerable.Range(0, n).Select(i =>
                {
                    var actor = (BoardPlayer)FormatterServices.GetUninitializedObject(typeof(BoardPlayer));
                    actor.GamePlayer = new GamePlayer { GlobalID = (short)i };
                    actor.TurnOrderRoll = 8 - i / 2;
                    return actor;
                }).ToArray();
                Team(p[n - 1], p[0]);
                Team(p[1], p[n - 2]);
                Team(p[2]);
                Team(p.Skip(3).Take(n - 5).ToArray());

                foreach (bool reverse in new[] { false, true })
                {
                    var order = reverse ? p.Reverse().ToList() : p.ToList();
                    var first = reverse ? new[] { n - 1, 0, n - 2, 1 } : new[] { 0, n - 1, 1, n - 2 };
                    var rest = Enumerable.Range(2, n - 4);
                    var expected = first.Concat(reverse ? rest.Reverse() : rest).ToArray();
                    for (int pass = 0; pass < 2; pass++)
                    {
                        DuoTurns.Group(order);
                        if (!order.Select(a => (int)a.GamePlayer.GlobalID).SequenceEqual(expected) ||
                            p.Where((a, i) => a.TurnOrderRoll != 8 - i / 2).Any())
                            throw new Exception("Unexpected duo order or modified roll at size " + n);
                    }
                }
            }
            System.Console.WriteLine("PASS 9-16 duo order, mixed team sizes, ties, stable results and unchanged rolls");
        }
    }
}
