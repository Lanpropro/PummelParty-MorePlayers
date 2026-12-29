using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using HarmonyLib;
using ZP.Net;
using Lobby = MultiplayerLobbyController;

namespace GameJam.MorePlayers
{
    internal static class Check
    {
        static int Main(string[] paths)
        {
            Assembly game = null;
            AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
            {
                var name = new AssemblyName(args.Name).Name + ".dll";
                var cached = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.FullName == args.Name);
                if (cached != null) return cached;
                foreach (var dir in paths)
                {
                    var file = Path.Combine(dir, name);
                    if (!File.Exists(file)) continue;
                    if (name == "Assembly-CSharp.dll") return game ?? (game = Fixture(file));
                    if (name.StartsWith("UnityEngine.", StringComparison.Ordinal) && name.EndsWith("Module.dll", StringComparison.Ordinal))
                        return EngineFixture(file);
                    if (name.StartsWith("Unity", StringComparison.Ordinal)) return Assembly.Load(File.ReadAllBytes(file));
                    return Assembly.LoadFrom(file);
                }
                return null;
            };
            try { Run(); return 0; }
            catch (Exception ex) { System.Console.Error.WriteLine(ex); return 1; }
        }

        // Desktop CLR refuses to compile methods referencing Unity internal calls. Give
        // them throwing bodies in the test process, except for the log sink.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static Assembly EngineFixture(string path)
        {
            using (var engine = Mono.Cecil.AssemblyDefinition.ReadAssembly(path))
            using (var memory = new MemoryStream())
            {
                var error = engine.MainModule.ImportReference(typeof(NotSupportedException).GetConstructor(Type.EmptyTypes));
                foreach (var method in engine.MainModule.GetTypes().SelectMany(t => t.Methods).Where(m => m.IsInternalCall))
                {
                    method.ImplAttributes = Mono.Cecil.MethodImplAttributes.IL;
                    method.Body = new Mono.Cecil.Cil.MethodBody(method);
                    var il = method.Body.GetILProcessor();
                    if (method.DeclaringType.FullName == "UnityEngine.DebugLogHandler" && method.Name == "Internal_Log")
                    {
                        il.Emit(Mono.Cecil.Cil.OpCodes.Ret);
                        continue;
                    }
                    il.Emit(Mono.Cecil.Cil.OpCodes.Newobj, error);
                    il.Emit(Mono.Cecil.Cil.OpCodes.Throw);
                }
                engine.Write(memory);
                return Assembly.Load(memory.ToArray());
            }
        }

        // A desktop process lacks Unity's internal calls. Isolate engine startup and
        // the vanilla renderer in memory, retaining the native seat and ready methods.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static Assembly Fixture(string path)
        {
            var resolver = new Mono.Cecil.DefaultAssemblyResolver();
            resolver.AddSearchDirectory(Path.GetDirectoryName(path));
            using (var input = Mono.Cecil.AssemblyDefinition.ReadAssembly(path,
                new Mono.Cecil.ReaderParameters { AssemblyResolver = resolver }))
            using (var memory = new MemoryStream())
            {
                foreach (string name in new[] { "GameManager", "ZP.Net.NetSystem" })
                {
                    var init = input.MainModule.GetType(name).Methods.Single(m => m.IsConstructor && m.IsStatic);
                    init.Body = new Mono.Cecil.Cil.MethodBody(init);
                    init.Body.GetILProcessor().Emit(Mono.Cecil.Cil.OpCodes.Ret);
                }
                var lobby = input.MainModule.GetType("MultiplayerLobbyController");
                // No unlock database is available in the console runner.
                var cosmetic = lobby.Methods.Single(m => m.Name == "GetFreeCosmeticOfType");
                cosmetic.Body = new Mono.Cecil.Cil.MethodBody(cosmetic);
                cosmetic.Body.GetILProcessor().Emit(Mono.Cecil.Cil.OpCodes.Ldc_I4_0);
                cosmetic.Body.GetILProcessor().Emit(Mono.Cecil.Cil.OpCodes.Ret);
                foreach (var method in lobby.Methods.Where(m => m.Name == "UpdateLobbyUI" || m.Name == "UpdatePlayerData"))
                {
                    method.Body = new Mono.Cecil.Cil.MethodBody(method);
                    method.Body.GetILProcessor().Emit(Mono.Cecil.Cil.OpCodes.Ret);
                }
                // Keep "Empty" and "Bot" keys instead of invoking Unity's translation service.
                foreach (var method in lobby.Methods.Where(m => m.Name == "ClearSlot" || m.Name == "CreatePlayer"))
                {
                    var code = method.Body.Instructions;
                    foreach (var call in code.Where(i => (i.Operand as Mono.Cecil.MethodReference)?.Name == "GetTranslation").ToArray())
                    {
                        int tr = code.IndexOf(call);
                        while (code[tr].OpCode != Mono.Cecil.Cil.OpCodes.Ldstr) code.RemoveAt(tr--);
                    }
                }
                input.Write(memory);
                return Assembly.Load(memory.ToArray());
            }
        }

        static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Run()
        {
            Assert(typeof(Lobby).Module.ModuleVersionId.ToString() == Plugin.ModuleId, "Assembly identity");
            foreach (var method in SlotCapacity.Targets())
            {
                Assert(method != null, "Missing slot method");
                var code = PatchProcessor.GetOriginalInstructions(method);
                var patched = SlotCapacity.Expand(code, method).ToList();
                Assert(patched.Count(i => i.opcode == OpCodes.Call && i.operand as MethodInfo ==
                    AccessTools.Method(typeof(SlotCapacity), "Capacity")) == (method.IsConstructor ? 14 : 1),
                    method.Name);
                if (method.IsConstructor)
                    Assert(patched.Count(i => i.opcode == OpCodes.Ldc_I4_8) == 1, "Lobby options must stay at eight");
            }
            var guards = LobbyOnly.Targets().Select(m => m.Name).ToArray();
            foreach (var name in new[] { "BeginCountdown", "RPCStartCountdown", "LoadLevel", "LoadSave", "RPCRequestAISlot" })
                Assert(guards.Contains(name), name);
            Assert(SessionHooks.IsPrivate(0) && SessionHooks.IsPrivate(1) &&
                !SessionHooks.IsPrivate(2) && !SessionHooks.IsPrivate(3) && !SessionHooks.IsPrivate(-1), "Visibility");
            System.Console.WriteLine("PASS build identity, IL transformations, visibility and guard targets");

            var active = AccessTools.PropertySetter(typeof(Plugin), "Active");
            foreach (bool test in new[] { false, true, false })
            {
                active.Invoke(null, new object[] { test });
                string version = "1.14.1k";
                SessionHooks.MarkVersion(ref version);
                Assert(version == (test ? "1.14.1k-GJLobby-" + Plugin.Version : "1.14.1k"), "Version separation");
                Assert(SlotCapacity.Capacity() == (test ? 16 : 8), "Capacity");
                Assert(LobbyOnly.Allow() != test, "Launch guard");
                foreach (var action in new[] { MainMenuButtonEventType.StartGame, MainMenuButtonEventType.LoadSave,
                    MainMenuButtonEventType.OpenLoadSave, MainMenuButtonEventType.AddAI })
                    Assert(SessionHooks.AllowButton(action) != test, "Unexpected button state: " + action);
                Assert(SessionHooks.AllowButton(MainMenuButtonEventType.LeaveMultiplayerLobby), "Leave blocked");
            }
            System.Console.WriteLine("PASS ordinary/test/ordinary policy and version isolation");
            var harmony = new Harmony("gamejam.moreplayers.offline");
            harmony.PatchAll(typeof(Plugin).Assembly);
            try
            {
                var patches = harmony.GetPatchedMethods().ToArray();
                Assert(patches.Length == 62 && SlotCapacity.Targets().Concat(LobbyOnly.Targets()).All(patches.Contains),
                    "Missing lobby patches");
                System.Console.WriteLine("PASS Harmony applied to " + patches.Length + " methods in test process");
                Assert(patches.Contains(AccessTools.Method(typeof(ScoreBoardUI), "CalculateTargetPositions")), "Board paging hook");
                TestBoardPages();
                TestCapacity(active);
                TestSlots(active);
            }
            finally { harmony.UnpatchSelf(); }
        }

        static void TestBoardPages()
        {
            var pages = (BoardPages)FormatterServices.GetUninitializedObject(typeof(BoardPages));
            var indices = new int[Plugin.Seats];
            AccessTools.Field(typeof(BoardPages), "pages").SetValue(pages, indices);
            for (int i = 0; i < Plugin.Seats; i++)
            {
                Assert(pages.ChangedPage(i, i) == (i >= 8), "Rank on wrong page");
                Assert(!pages.ChangedPage(i, i), "Stationary row moved");
            }
            Assert(pages.ChangedPage(7, 8) && pages.ChangedPage(8, 7), "Rank 8/9 swap");
            Assert(indices[7] == 1 && indices[8] == 0 && indices.Count(n => n == 0) == 8, "Page membership");
            pages.Flip();
            Assert(pages.Page == 1, "Page two");
            pages.Flip();
            Assert(pages.Page == 0, "Page one");
            System.Console.WriteLine("PASS two eight-player pages, rank swap and manual return");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void TestCapacity(MethodInfo active)
        {
            var count = AccessTools.Field(typeof(NetSystem), "player_count");
            foreach (bool test in new[] { false, true, false })
            {
                active.Invoke(null, new object[] { test });
                NetSystem.SetGameMode(0);
                var slots = (Array)AccessTools.Field(typeof(NetSystem), "player_slots").GetValue(null);
                Assert(slots.Length == (test ? 16 : 8), "Client slot capacity");
                if (!test) continue;
                count.SetValue(null, 15);
                Assert(!NetSystem.IsServerFull(), "Slot 16 should be available");
                count.SetValue(null, 16);
                Assert(NetSystem.IsServerFull(), "Room must reject slot 17");
            }
            System.Console.WriteLine("PASS client capacity 8/16/8 and full-room boundary");
            active.Invoke(null, new object[] { true });
            NetSystem.SetGameMode(0);
            NetSystem.MaxPossibleConnections = 16;
            NetSystem.SetMaxConnections(16);
            AccessTools.Field(typeof(NetSystem), "my_player").SetValue(null, FormatterServices.GetUninitializedObject(typeof(NetPlayer)));
            NetSystem.Create(true);
            for (int i = 1; i <= 15; i++)
            {
                var player = NetSystem.CreatePlayer("P" + i, null, new IPEndPoint(IPAddress.Loopback, 10000 + i));
                Assert(player != null && player.UserID == i && player.Slot == i && !player.Observer, "Player ID " + i);
            }
            Assert(NetSystem.PlayerCount == 16 && NetSystem.IsServerFull(), "Native server count");
            Assert(NetSystem.CreatePlayer("overflow", null, new IPEndPoint(IPAddress.Loopback, 10016)) == null, "17th player");
            active.Invoke(null, new object[] { false });
            System.Console.WriteLine("PASS native server allocation for host and 15 simulated peers, 17th rejected");
        }

        // Exercise the real lobby fields in an isolated process, without Unity, Steam or a game session.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void TestSlots(MethodInfo active)
        {
            var lobby = (Lobby)FormatterServices.GetUninitializedObject(typeof(Lobby));
            GC.SuppressFinalize(lobby);
            var status = new NetArray<bool>(16);
            var ready = new NetArray<bool>(16);
            var owners = new NetArray<ushort>(16);
            var names = new NetArray<string>(16);
            void Assign(string field, object value) => AccessTools.Field(typeof(Lobby), field).SetValue(lobby, value);
            Assign("slot_status", status);
            Assign("slot_ready", ready);
            Assign("slot_owner", owners);
            Assign("slot_names", names);
            Assert(Plugin.HasTestSlots(lobby), "Missing test slots");
            var local = new bool[16];
            local[0] = true;
            Assign("localPlayerInSlot", local);
            Assign("slot_local_id", new NetArray<short>(16));
            var player = (NetPlayer)FormatterServices.GetUninitializedObject(typeof(NetPlayer));
            AccessTools.Field(typeof(NetSystem), "my_player").SetValue(null, player);
            AccessTools.Field(typeof(NetSystem), "status").SetValue(null, NetSystemStatus.Hosting);
            GameManager.LobbyMaxPlayers = 16;
            Assign("slot_user", new IPlatformUser[16]);
            Assign("slot_is_ai", new NetArray<bool>(16));
            foreach (var name in new[] { "color", "hat", "skin", "cape", "team", "bot_difficulty" })
                Assign("slot_" + name, new NetArray<byte>(16));
            foreach (var name in new[] { "color", "skin", "hat", "cape" })
                Assign("m_" + name + "InUse", new bool[64]);
            for (int i = 0; i < 8; i++)
            {
                status.GetData()[i] = true;
                ready.GetData()[i] = i % 2 == 0;
                owners.GetData()[i] = (ushort)(100 + i);
                names.GetData()[i] = "P" + i;
                Assert(lobby.SlotStatus(i) && lobby.SlotOwner(i) == 100 + i && lobby.GetSlotName(i) == "P" + i &&
                       Plugin.Ready(lobby, i) == (i % 2 == 0), "Seat " + i);
            }
            Assert(lobby.GetActiveCount() == 8, "Vanilla count");
            active.Invoke(null, new object[] { true });
            lobby.BeginCountdown();
            lobby.RPCStartCountdown(player);
            lobby.LoadSave();
            lobby.AddAI();
            AccessTools.Method(typeof(Lobby), "LoadLevel").Invoke(lobby, new object[] { "blocked" });
            Assert(!(bool)AccessTools.Field(typeof(Lobby), "level_load_waiting").GetValue(lobby) &&
                AccessTools.Field(typeof(Lobby), "m_gameStartCountdown").GetValue(lobby) == null &&
                lobby.GetActiveCount() == 8, "Lobby-only mode");
            System.Console.WriteLine("PASS countdown, load, AI without host seat and level transition blocked");
            var remote = (NetPlayer)FormatterServices.GetUninitializedObject(typeof(NetPlayer));
            for (short i = 8; i < 16; ++i)
            {
                remote.UserID = (ushort)(100 + i);
                lobby.RPCRequestSlot(remote, 0, "P" + i, -1);
                lobby.RPCRequestSlot(remote, 0, "duplicate", -1);
                Assert(lobby.GetActiveCount() == i + 1 && lobby.SlotOwner(i) == remote.UserID &&
                       lobby.GetSlotName(i) == "P" + i, "Native seat assignment " + i);
            }
            Assert(lobby.GetActiveCount() == 16 && lobby.SlotsFull(), "Expanded count");
            remote.UserID = 116;
            lobby.RPCRequestSlot(remote, 0, "overflow", -1);
            Assert(lobby.GetActiveCount() == 16 && lobby.SlotOwner(15) == 115, "Unexpected 17th seat");
            System.Console.WriteLine("PASS native seat requests 9-16, duplicate and overflow");
            for (short i = 8; i < 16; ++i)
            {
                player.UserID = owners[i];
                Assert(lobby.GetLocalPlayerSlot(0) == i, "Seat lookup " + i);
                lobby.RPCRequestSlotReadyChange(player, i, true);
                Assert(Plugin.Ready(lobby, i), "Ready " + i);
                player.UserID = owners[0];
                lobby.RPCRequestSlotReadyChange(player, i, false);
                Assert(Plugin.Ready(lobby, i), "Other player changed readiness");
                player.UserID = owners[i];
                lobby.RPCRequestSlotReadyChange(player, i, false);
                Assert(!Plugin.Ready(lobby, i), "Cancel ready " + i);
            }
            System.Console.WriteLine("PASS native ownership lookup and ready/cancel on seats 9-16");
            for (short i = 8; i < 16; ++i)
            {
                remote.UserID = (ushort)(100 + i);
                lobby.RPCRequestSlotReadyChange(remote, i, true);
                lobby.RPCLeaveSlot(remote, i);
                Assert(!lobby.SlotStatus(i) && !Plugin.Ready(lobby, i), "Leave slot " + i);
                lobby.RPCRequestSlot(remote, 0, "P" + i, -1);
                Assert(lobby.SlotStatus(i) && !Plugin.Ready(lobby, i) && lobby.SlotOwner(i) == remote.UserID, "Rejoin " + i);
            }
            System.Console.WriteLine("PASS native leave and reseat on seats 9-16");
            var disconnect = AccessTools.Method(typeof(Lobby), "PlayerDisconnected");
            foreach (int index in new[] { 8, 15 })
            {
                player.UserID = owners[index];
                ready.GetData()[index] = true;
                disconnect.Invoke(lobby, new object[] { player });
                Assert(!lobby.SlotStatus(index) && !Plugin.Ready(lobby, index) && lobby.SlotOwner(index) == 0,
                    "Disconnect did not clear seat " + index);
            }
            Assert(lobby.GetActiveCount() == 14 && !lobby.SlotsFull(), "Vacated seats");
            GameManager.AINames = new[] { "Bot Test" };
            for (short i = 1; i < 16; i++)
                if (lobby.SlotStatus(i)) lobby.ForceRemovePlayer(i);
            player.UserID = owners[0];
            for (int i = 0; i < 16; ++i) lobby.AddAI();
            Assert(lobby.GetActiveCount() == 16 && Plugin.MySeat(lobby) == 0, "Fill with bots");
            for (int self = 0; self < 16; ++self)
            {
                var cells = Enumerable.Range(0, 16).Select(i => LobbyLayout.GridIndex(i, self)).ToArray();
                Assert(cells[self] == -1 && cells.OrderBy(n => n).SequenceEqual(Enumerable.Range(-1, 16)),
                    "Missing or duplicate card for local seat " + self);
            }
            System.Console.WriteLine("PASS local focus and 5x3 lobby grid for each of 16 seats");
            AccessTools.Field(typeof(NetSystem), "player_count").SetValue(null, 1);
            Assert(Plugin.SoloHostWithBots(lobby), "Full AI room should allow board test");
            AccessTools.Field(typeof(NetSystem), "player_count").SetValue(null, 2);
            Assert(!Plugin.SoloHostWithBots(lobby), "Guest connection must block board test");
            AccessTools.Field(typeof(NetSystem), "player_count").SetValue(null, 1);
            var board = AccessTools.PropertySetter(typeof(Plugin), "BoardTest");
            board.Invoke(null, new object[] { true });
            var inputType = AccessTools.Method(typeof(BoardUI), nameof(BoardUI.InputType));
            Assert(inputType.Invoke(null, new object[] { null }).ToString() == "Mouse", "Direction choice before device input");
            foreach (var method in LobbyOnly.Targets())
                Assert(LobbyOnly.Allow(method) == (method.Name == "BeginCountdown" || method.Name == "LoadLevel"), method.Name);
            var positions = Enumerable.Range(0, 16).Select(BoardNode.GetSharedNodeOffset).ToArray();
            for (int i = 0; i < 16; i++)
                for (int j = 0; j < i; j++)
                    Assert((positions[i] - positions[j]).sqrMagnitude > 1f, "Overlapping board positions");
            board.Invoke(null, new object[] { false });
            System.Console.WriteLine("PASS AI-only start gate, board guards, 16 distinct node positions");
            for (int i = 1; i < 16; ++i)
                Assert(lobby.SlotIsAI(i) && !string.IsNullOrEmpty(lobby.GetSlotName(i)), "Bot " + i);
            lobby.LeaveSlot(0);
            Assert(!Plugin.SoloHostWithBots(lobby), "Vacant host seat must block board test");
            Assert(Plugin.MySeat(lobby) == -1 && lobby.GetActiveCount() == 15, "Wrong bot ownership");
            lobby.RPCRequestSlot(player, 0, "Host", -1);
            for (short i = 1; i < 16; ++i) lobby.LeaveSlot(i);
            Assert(Plugin.MySeat(lobby) == 0 && lobby.GetActiveCount() == 1, "Clear only bots");
            System.Console.WriteLine("PASS 1 host plus 15 named AI, host reseat and bot removal");
            active.Invoke(null, new object[] { false });
            Assert(lobby.GetActiveCount() == 1, "Retain host");
            System.Console.WriteLine("PASS native count 8 -> 16 -> 14 -> 1 -> 16 -> 1");
        }
    }
}
