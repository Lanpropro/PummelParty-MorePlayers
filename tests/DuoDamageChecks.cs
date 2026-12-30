using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using HarmonyLib;

namespace GameJam.MorePlayers
{
    internal static class DuoDamageChecks
    {
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static GameTeam Team(params GamePlayer[] members)
        {
            var team = (GameTeam)FormatterServices.GetUninitializedObject(typeof(GameTeam));
            AccessTools.Field(typeof(GameTeam), "m_teamMembers").SetValue(team, new List<GamePlayer>());
            foreach (var player in members) team.AddTeamMember(player);
            return team;
        }

        internal static void Run()
        {
            var p = Enumerable.Range(0, 16).Select(i => new GamePlayer { GlobalID = (short)i }).ToArray();
            Team(p[0], p[8]);
            Team(p[1], p[9]);
            Team(p[2], p[3], p[4]);
            Team(p[5]);
            var board = (GameBoardController)FormatterServices.GetUninitializedObject(typeof(GameBoardController));
            bool Hit(GamePlayer source, int target, int damage = 3) =>
                DuoDamage.Allow(board, 1, source, p[target], damage);

            for (int i = 0; i < 4; i++)
            {
                Require(Hit(null, 15) && Hit(p[8], 8), "Environment and self damage");
                Require(Hit(p[2], 15) && Hit(p[5], 15) && Hit(p[6], 15), "Only two-member teams");
                Require(Hit(p[8], 15, 0), "Zero damage must not count");
            }
            Require(Hit(p[0], 15) && Hit(p[8], 15, 99), "Two hits, including a lethal second hit");
            p[15] = new GamePlayer { GlobalID = 15 };
            Require(!Hit(p[8], 15) && !Hit(p[0], 15), "Respawn preserves shared cap");
            Require(Hit(null, 15) && Hit(p[0], 14) && Hit(p[1], 15), "Separate sources and targets");
            Require(Hit(p[0], 8) && Hit(p[0], 8) && !Hit(p[0], 8), "Friendly damage counts");
            Require(DuoDamage.Allow(board, 2, p[0], p[15], 4) && DuoDamage.Allow(board, 2, p[8], p[15], 4) &&
                !DuoDamage.Allow(board, 2, p[8], p[15], 4), "Round reset");
            var next = (GameBoardController)FormatterServices.GetUninitializedObject(typeof(GameBoardController));
            Require(DuoDamage.Allow(next, 2, p[0], p[15], 4), "No counter leaks to another board");

            // Validate the actual game branches without invoking Unity's VFX, HUD or network.
            var original = AccessTools.Method(typeof(BoardPlayer), "ApplyDamage");
            var native = PatchProcessor.GetOriginalInstructions(original, out var generator);
            var code = DuoDamage.Filter(native, generator).ToList();
            int Call(Type type, string method)
            {
                var target = AccessTools.Method(type, method);
                return code.FindIndex(i => i.Calls(target));
            }
            int guard = Call(typeof(DuoDamage), "Check");
            int blood = Call(typeof(BoardActor), "SpawnBlood");
            int dead = code.FindIndex(i => i.opcode == OpCodes.Ret);
            Require(dead > Call(typeof(BoardModifier), "ModifyAppliedDamage") && dead < guard &&
                code.Take(dead).Any(i => i.LoadsConstant((int)BoardPlayerState.Dying)) &&
                code.Take(dead).Any(i => i.LoadsConstant((int)BoardPlayerState.Dead)), "Dead targets bypass limit");
            Require(guard > 0 && code[guard + 2].opcode == OpCodes.Ret && blood > guard + 2 &&
                blood < Call(typeof(BoardPlayer), "KillPlayer") && blood < Call(typeof(BoardPlayer), "RemoveGold"),
                "Blocked hits return before damage effects");
            foreach (string name in new[] { "CactusScript", "PresentScript", "TwitchMapEvent" })
            {
                var getter = AccessTools.PropertyGetter(typeof(BoardPlayer), name);
                int read = code.FindIndex(i => i.Calls(getter));
                var branch = code.Skip(read + 1).First(i => i.opcode.FlowControl == FlowControl.Cond_Branch);
                Require(read >= 0 && read < guard && code.Skip(blood).Any(i => i.labels.Contains((Label)branch.operand)),
                    "Immune branch must bypass limit: " + name);
            }
            System.Console.WriteLine("PASS duo hit limit, immunity branches, death, friendly fire and round reset");
        }
    }
}
