using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ZP.Net;

namespace GameJam.MorePlayers
{
    [HarmonyPatch]
    internal static class DuoDamage
    {
        private sealed class Round
        {
            internal int Number;
            internal readonly Dictionary<(GameTeam, short), int> Hits = new Dictionary<(GameTeam, short), int>();
        }

        private static readonly ConditionalWeakTable<GameBoardController, Round> Boards =
            new ConditionalWeakTable<GameBoardController, Round>();

        internal static bool Allow(GameBoardController board, int turn, GamePlayer attacker, GamePlayer target, int damage)
        {
            if (damage <= 0 || attacker == null || target == null || attacker.GlobalID == target.GlobalID ||
                attacker.GameTeam?.GetTeamMemberCount() != 2) return true;

            // A revived player keeps their slot. Only a new board or round resets protection.
            var round = Boards.GetOrCreateValue(board);
            if (round.Number != turn)
            {
                round.Number = turn;
                round.Hits.Clear();
            }
            var key = (attacker.GameTeam, target.GlobalID);
            round.Hits.TryGetValue(key, out int hits);
            if (hits >= 2) return false;
            round.Hits[key] = hits + 1;
            return true;
        }

        private static bool Check(BoardPlayer target, DamageInstance hit)
        {
            if (!(Plugin.BoardTest && NetSystem.IsServer && NetSystem.PlayerCount == 1 && DuoTurns.Enabled) ||
                !GameManager.PlayingTeamMode || hit.killer == null || target.LocalHealth <= 0) return true;
            var board = GameManager.Board;
            return board == null || Allow(board, board.CurTurnNum, hit.killer.GamePlayer, target.GamePlayer, hit.damage);
        }

        // ApplyDamage has already applied board modifiers and branched away for
        // death, cactus, gift and map immunity. Block before blood, stats, HP or keys.
        [HarmonyTranspiler, HarmonyPatch(typeof(BoardPlayer), "ApplyDamage")]
        internal static IEnumerable<CodeInstruction> Filter(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = new List<CodeInstruction>(instructions);
            var blood = AccessTools.Method(typeof(BoardActor), "SpawnBlood");
            int index = code.FindIndex(i => i.Calls(blood));
            if (index < 2 || code[index - 2].opcode != OpCodes.Ldarg_0 || code[index - 1].opcode != OpCodes.Ldarg_1 ||
                code.FindLastIndex(i => i.Calls(blood)) != index)
                throw new InvalidOperationException("Unexpected board damage sequence");

            var resume = generator.DefineLabel();
            code[index - 2].labels.Add(resume);
            code.InsertRange(index - 2, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(DuoDamage), nameof(Check))),
                new CodeInstruction(OpCodes.Brtrue, resume),
                new CodeInstruction(OpCodes.Ret)
            });
            return code;
        }
    }
}
