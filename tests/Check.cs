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
        // them throwing bodies in the test process, except for logging and a local clock.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static Assembly EngineFixture(string path)
        {
            using (var engine = Mono.Cecil.AssemblyDefinition.ReadAssembly(path))
            using (var memory = new MemoryStream())
            {
                var error = engine.MainModule.ImportReference(typeof(NotSupportedException).GetConstructor(Type.EmptyTypes));
                var clock = engine.MainModule.GetType("UnityEngine.Time");
                var scale = new Mono.Cecil.FieldDefinition("testTimeScale", Mono.Cecil.FieldAttributes.Static,
                    engine.MainModule.TypeSystem.Single);
                if (clock != null) clock.Fields.Add(scale);
                foreach (var method in engine.MainModule.GetTypes().SelectMany(t => t.Methods).Where(m => m.IsInternalCall))
                {
                    method.ImplAttributes = Mono.Cecil.MethodImplAttributes.IL;
                    method.Body = new Mono.Cecil.Cil.MethodBody(method);
                    var il = method.Body.GetILProcessor();
                    if (method.DeclaringType == clock && (method.Name == "get_timeScale" || method.Name == "set_timeScale"))
                    {
                        bool write = method.Name == "set_timeScale";
                        if (write) il.Emit(Mono.Cecil.Cil.OpCodes.Ldarg_0);
                        il.Emit(write ? Mono.Cecil.Cil.OpCodes.Stsfld : Mono.Cecil.Cil.OpCodes.Ldsfld, scale);
                        il.Emit(Mono.Cecil.Cil.OpCodes.Ret);
                        continue;
                    }
                    if (method.DeclaringType.FullName == "UnityEngine.Input" && method.Name.StartsWith("GetKeyDown"))
                    {
                        il.Emit(Mono.Cecil.Cil.OpCodes.Ldc_I4_0);
                        il.Emit(Mono.Cecil.Cil.OpCodes.Ret);
                        continue;
                    }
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
                foreach (string name in new[] { "GameManager", "ZP.Net.NetSystem", "ZP.Net.NetGameServer", "ZP.Net.NetGameClient" })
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
            foreach (var name in new[] { "BeginCountdown", "LoadLevel", "LoadSave", "RPCRequestAISlot" })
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
                Assert(version == (test ? "1.14.1k-GJLobby-0.10.0" : "1.14.1k"), "0.10.0 wire compatibility");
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
                Assert(patches.Length == 152 && SlotCapacity.Targets().Concat(LobbyOnly.Targets()).All(patches.Contains),
                    "Unexpected Harmony bindings: " + patches.Length);
                System.Console.WriteLine("PASS Harmony applied to " + patches.Length + " methods in test process");
                Assert(patches.Contains(AccessTools.Method(typeof(ScoreBoardUI), "CalculateTargetPositions")), "Board paging hook");
                Assert(patches.Contains(AccessTools.Method(typeof(BoardPlayer), "SetState")), "Restore before human input");
                Assert(patches.Contains(AccessTools.Method(typeof(ResultSceenScene), "SetResults_Player")) &&
                    patches.Contains(AccessTools.Method(typeof(UnlocksManager), "AddMinigameWin")), "Result hooks");
                Assert(patches.Contains(AccessTools.Method(typeof(Lobby), "RPCStartCountdown")) &&
                    RosterLock.Targets().Count() == 10 && RosterLock.Targets().All(patches.Contains), "Guest countdown and roster");
                Assert(patches.Contains(AccessTools.Method(typeof(GameBoardController), "Update")) &&
                    patches.Contains(AccessTools.Method(typeof(GameBoardController), "SetMinigameOnlyNextMinigame")) &&
                    patches.Contains(AccessTools.Method(typeof(MinigameOnlySceneController), "Start")) &&
                    patches.Contains(AccessTools.Method(typeof(MinigameOnlySceneController), "SetNextMinigame")) &&
                    patches.Contains(AccessTools.Method(typeof(MinigameOnlySceneController), "SetTime")) &&
                    patches.Contains(AccessTools.Method(typeof(MinigamesOnlyPodium), "SetTeam")) &&
                    patches.Contains(AccessTools.Method(typeof(EndScreenManager), "SpawnSoloPlayers")) &&
                    patches.Any(m => m.Name == "MoveNext" && m.DeclaringType.Name.Contains("<UpdateScores>")),
                    "Missing minigames-only hooks");
                GuestJoinChecks.Run();
                LobbyNameChecks.Run();
                FriendRulesChecks.Run();
                FriendGameChecks.Run();
                MinigameOnlyScoreChecks.Run();
                DuoDamageChecks.Run();
                DuoTurnChecks.Run();
            MoreTeamsChecks.Run();
            LobbyMapChecks.Run();
            Assert(LobbyMaps.Acknowledge(300, 4, "300/4/6", "") == "pending" &&
                LobbyMaps.Acknowledge(300, 4, "300/4/6", "300/4/2") == "pending" &&
                LobbyMaps.Acknowledge(300, 4, "300/4/6", "300/4/6") == "300/4/6" &&
                LobbyMaps.Acknowledge(300, 4, "300/4/6", "300/5/6") == "300/4/6",
                "Wait for owner metadata or report incompatible map");
            BoardSpeedChecks.Run();
            Assert(NativeLobby.NextLimit(16, 1, true) == 9 && NativeLobby.NextLimit(9, 1, false) == 16 &&
                NativeLobby.NextLimit(12, 12, false) == 16 && NativeLobby.NextLimit(16, 12, true) == 12 &&
                NativeLobby.NextLimit(12, 9, false) == 11, "Lobby limits preserve occupied seats");
                TestBoardPages();
                TestScoreRows();
                TestMinigameHud();
                TestModSpawns();
                TestMinigameStarts();
                TestRules();
                TestSpeedTransition();
                TestResults();
                TestCapacity(active);
                TestSlots(active);
            }
            finally { harmony.UnpatchSelf(); }
        }
        static void TestMinigameStarts()
        {
            var right = UnityEngine.Vector3.right;
            var forward = UnityEngine.Vector3.forward;
            var origin = UnityEngine.Vector3.zero;
            for (int n = 9; n <= 16; ++n)
            {
                var slots = Enumerable.Range(0, n);
                foreach (int local in slots)
                {
                    var players = slots.Select(i => StationSupport.PlayerAtLane(i, local)).ToArray();
                    Assert(players.Take(8).Contains(local) && players.OrderBy(i => i).SequenceEqual(slots),
                        "All stations assigned once and local player in frame");
                    Assert(slots.All(i => StationSupport.PlayerAtLane(i, local, true) == i) &&
                        StationSupport.SecondBank(local, true) == (local >= 8) &&
                        !StationSupport.SecondBank(local, false), "Consistent network lanes and local camera bank");
                }
                var grid = slots.Select(i => BoardStarts.Grid(origin, 3.2f * right, 2.7f * forward, i, n)).ToArray();
                var cars = TrackSupport.Grid(n, 2.4f * right, (row, rows) => row * 4.6f * forward);
                var edges = slots.Select(i => BoardStarts.Side(origin, right, i, n)).ToArray();
                foreach (int i in slots)
                {
                    Assert(grid[i].x >= 0 && grid[i].x <= 3.201f && grid[i].z >= 0 && grid[i].z <= 2.701f, "Stay on platform");
                    for (int j = 0; j < i; ++j)
                    {
                        Assert((grid[i] - grid[j]).magnitude >= .89f && (cars[i] - cars[j]).magnitude >= 2.39f,
                            "No overlapping players or cars");
                        if (i % 4 == j % 4) Assert((edges[i] - edges[j]).magnitude >= .99f, "Separation per side");
                    }
                }
                var angles = slots.Skip(8).Select(i => SceneStarts.GapAngle(i) % 360f).ToArray();
                Assert(angles.Distinct().Count() == n - 8 && angles.All(a => a % 45f == 22.5f),
                    "Interleave additional goals and platforms");
                Assert((n - 2) * BoardStarts.LightningStep(n) <= 20.01f, "Lightning stays on the floor");
                Assert(MinigameEntry.NeedsOffset(10f, n, 1.2f) == (n >= 10), "Billiard diameter");
            }
            for (int members = 5; members <= 15; ++members)
            {
                var centers = Enumerable.Range(0, members).Select(i => SceneStarts.PaddleCenter(i, members)).ToArray();
                Assert(centers.Distinct().Count() == members && centers.All(x => Math.Abs(x) < 9f) &&
                    Math.Abs(centers.Sum()) < .001f, "Shared goal defenders");
            }
            System.Console.WriteLine("PASS 9-16 player lanes, platforms, grids and team defenders");
        }

        static void TestModSpawns()
        {
            for (int n = 9; n <= 16; ++n)
            {
                float exact = .8f * (n - 1);
                Assert(!MinigameEntry.NeedsOffset(exact, n) && MinigameEntry.NeedsOffset(exact - .01f, n),
                    "Stagger only crowded native lines");
                Assert(!MinigameEntry.NeedsOffset(24f, n) && !MinigameEntry.NeedsOffset(13f, n),
                    "Keep native spacing in Bullet Barrage and Speedy Sabers");
            }
            ModPlayerSpawn Point(bool isShared)
            {
                var p = (ModPlayerSpawn)FormatterServices.GetUninitializedObject(typeof(ModPlayerSpawn));
                p.SpawnUsageType = ModSpawnUsageType.InitialSpawn | ModSpawnUsageType.Respawn;
                p.PlayerCountMask = ModPlayerCountMask.Eight;
                p.AllowedPlayers = (ModAllowPlayerMask)255;
                p.SharedSpawn = isShared;
                p.LineLength = 6f;
                return p;
            }

            for (int n = 9; n <= 16; ++n)
            {
                foreach (var assigned in new[] { 8, 11 })
                {
                    if (n <= assigned) continue;
                    var def = (MinigameDefinition)FormatterServices.GetUninitializedObject(typeof(MinigameDefinition));
                    def.isInternalMod = def.isWorkshop = true;
                    def.publishedFileId = assigned == 8 ? 514UL : 516UL;
                    var initial = Enumerable.Range(0, assigned).Select(i =>
                    {
                        var point = Point(false);
                        point.PlayerCountMask = (ModPlayerCountMask)255;
                        point.SpawnShape = ModPlayerSpawnShape.Point;
                        if (assigned == 8)
                        {
                            point.SpawnUsageType = ModSpawnUsageType.InitialSpawn;
                            point.AllowedPlayers = (ModAllowPlayerMask)(1 << i);
                        }
                        return point;
                    }).ToList();
                    Assert(ModSpawns.KnownPoints(def, initial), "Built-in point signature");
                    def.isInternalMod = false;
                    Assert(!ModSpawns.KnownPoints(def, initial), "Do not modify lookalike maps");
                    def.isInternalMod = true;
                    initial[0].PlayerCountMask = ModPlayerCountMask.Eight;
                    Assert(!ModSpawns.KnownPoints(def, initial), "Reject changed seat masks");
                    var positions = new UnityEngine.Vector3[n];
                    var rotations = new UnityEngine.Quaternion[n];
                    for (int i = 0; i < assigned; ++i)
                        positions[i] = new UnityEngine.Vector3(3f * i, 1, i * i);
                    var nodes = Enumerable.Range(1, 6).Select(i => new UnityEngine.Vector3(-4f * i, 1, 0)).ToList();
                    var saved = positions.Take(assigned).ToArray();
                    ModSpawns.FillStarts(assigned, positions, rotations, nodes, p => true);
                    Assert(positions.Take(assigned).SequenceEqual(saved) && positions.Distinct().Count() == n,
                        "Fill only missing positions on the authored layout");
                }
            }

            var pool = Enumerable.Range(0, 8).Select(_ => Point(false)).ToList();
            Assert(ModSpawns.SpecialPoints(2903345451UL, 1671896099, pool) &&
                !ModSpawns.SpecialPoints(2903345451UL, 1671896100, pool), "Reviewed ledge revision only");
            pool[0].AllowedPlayers = (ModAllowPlayerMask)1;
            Assert(!ModSpawns.SpecialPoints(2903345451UL, 1671896099, pool), "Mixed points use generic placement");
            pool = Enumerable.Range(0, 8).Select(i =>
            {
                var p = Point(false);
                p.AllowedPlayers = (ModAllowPlayerMask)(1 << i);
                return p;
            }).ToList();
            Assert(ModSpawns.SpecialPoints(2900244750UL, 1670772033, pool) &&
                !ModSpawns.SpecialPoints(2900244750UL, 1670772034, pool) &&
                !ModSpawns.SpecialPoints(9000000000UL, 1670772033, pool), "Reviewed fixed slots");
            pool[0].AllowedPlayers = pool[1].AllowedPlayers;
            Assert(!ModSpawns.SpecialPoints(2900244750UL, 1670772033, pool), "Reject repeated slot");
            pool[0].AllowedPlayers = ModAllowPlayerMask.PlayerOne;
            for (int n = 9; n <= 16; ++n)
            {
                for (int count = 8; count < n; count++)
                {
                    var pos = new UnityEngine.Vector3[n];
                    var rot = new UnityEngine.Quaternion[n];
                    for (int j = 0; j < count; j++)
                    {
                        pos[j] = new UnityEngine.Vector3(j * 3, 1, 3);
                        rot[j] = UnityEngine.Quaternion.identity;
                    }
                    var original = pos.Take(count).ToArray();
                    ModSpawns.Nearby(pos, rot, false, (from, p) => p.z > 3);
                    Assert(pos.Take(count).SequenceEqual(original) && pos.Distinct().Count() == n &&
                        pos.Skip(count).All(p => p.z > 3), "Only safe adjacent points");
                    Array.Clear(rot, count, n - count);
                    ModSpawns.Nearby(pos, rot, true, (from, p) => from.x != 0);
                    for (int j = count; j < n; ++j)
                        Assert(pos[j] == original[j % 8] + (j == 8 ? UnityEngine.Vector3.zero : UnityEngine.Vector3.right),
                            "Stay near the paired start, even when only its landing is blocked");
                }
                var stacked = new UnityEngine.Vector3[n];
                var facing = Enumerable.Repeat(UnityEngine.Quaternion.identity, n).ToArray();
                ModSpawns.Nearby(stacked, facing, false, (from, p) => true);
                Assert(stacked.Take(8).All(p => p == UnityEngine.Vector3.zero) && stacked.Distinct().Count() == n - 7,
                    "Extra seats spread around a shared point at the origin");
                stacked[0] = new UnityEngine.Vector3(100, 1, 2);
                facing[8] = default;
                if (n > 9) stacked[9] = stacked[0] + UnityEngine.Vector3.right;
                ModSpawns.Nearby(stacked, facing, true, (from, p) => true);
                Assert(stacked[8] == stacked[0] + (n > 9 ? UnityEngine.Vector3.left : UnityEngine.Vector3.right),
                    "Fill an unassigned hole without colliding with a later assigned position");
                for (int shuffle = 0; shuffle < 8; shuffle++)
                {
                    var ledge = new UnityEngine.Vector3[n];
                    for (int i = 0; i < 8; ++i)
                        ledge[i] = new UnityEngine.Vector3(-7 + (i * 3 + shuffle) % 8 * 2, 23, -.75f);
                    ModSpawns.Ledge(ledge, Enumerable.Repeat(UnityEngine.Quaternion.identity, n).ToArray());
                    var sorted = ledge.Select(p => p.x).OrderBy(x => x).ToArray();
                    Assert(sorted.First() == -7 && sorted.Last() == 7 && ledge.All(p => p.y == 23) &&
                        sorted.Zip(sorted.Skip(1), (a,b) => b - a).Min() >= .93f, "Shuffled ledge");
                }
                var rows = new UnityEngine.Vector3[n];
                for (int i = 0; i < 8; ++i)
                    rows[i] = new UnityEngine.Vector3((i % 4) * 2f, 1, (i / 4) * 1.5f);
                ModSpawns.SpreadRows(rows, Enumerable.Repeat(UnityEngine.Quaternion.identity, n).ToArray());
                Assert(rows.Count(p => p.z == 0) == (n + 1) / 2 &&
                    rows.All(p => p.y == 1 && p.x >= 0 && p.x <= 6), "Preserve the two starting lines");
                for (int i = 0; i < n; ++i)
                    for (int j = 0; j < i; ++j)
                        Assert((rows[i] - rows[j]).magnitude >= .85f, "Row clearance");
                var circle = Enumerable.Range(0, n).Select(i => new UnityEngine.Vector3(
                    3f + (float)Math.Cos(2 * Math.PI * i / n), 1, (float)Math.Sin(2 * Math.PI * i / n))).ToArray();
                var saved = circle.ToArray();
                ModSpawns.WidenCircle(circle, p => p.z >= 0);
                Assert(saved.SequenceEqual(circle), "Blocked circle unchanged");
                ModSpawns.WidenCircle(circle, p => true);
                for (int i = 0; i < n; ++i)
                    Assert((circle[i] - circle[(i + 1) % n]).magnitude >= .8f &&
                        (circle[i] - new UnityEngine.Vector3(3,1,0)).magnitude <= 2.1f, "Safe circle spacing");
            }

            // Enable only the editor-mode gate in this process. The actual game filters
            // and the plugin's Harmony patches run against the same unmodified points.
            bool Enable(bool original) => true;
            var gate = AccessTools.PropertyGetter(typeof(MinigameEntry), "IsEditorTest");
            var size = AccessTools.PropertySetter(typeof(Plugin), "MatchSize");
            var patch = new Harmony("gamejam.moreplayers.offline.spawns");
            var line = Point(true);
            var shared = new[] { line }.ToList();
            var individual = Enumerable.Range(0, 11).Select(i => Point(false)).ToList();
            patch.Patch(gate, postfix: new HarmonyMethod(new Func<bool, bool>(Enable).Method));
            try
            {
                for (int n = 9; n <= 16; ++n)
                {
                    size.Invoke(null, new object[] { n });
                    foreach (var shape in new[] { ModPlayerSpawnShape.Circle, ModPlayerSpawnShape.Line })
                    {
                        line.SpawnShape = shape;
                        var points = ModPlayerSpawn.FilterSpawnsForPlayerCount(n, shared);
                        Assert(points.Count == 1, "Shared editor start");
                        for (int i = 0; i < n; i++)
                            Assert(ModPlayerSpawn.FilterSpawnPointsPlayerIndex(i, points).Count == 1, "Seat " + i);
                    }
                    Assert(ModPlayerSpawn.FilterSpawnsForPlayerCount(n, individual).Count == 11 &&
                        ModPlayerSpawn.FilterSpawnsForPlayerCount(n, pool).Count == 8,
                        "Retain authored independent and reserved starts before filling gaps");
                    var respawn = Point(false);
                    respawn.SpawnUsageType = ModSpawnUsageType.Respawn;
                    var reserved = Point(false);
                    reserved.AllowedPlayers = ModAllowPlayerMask.PlayerOne;
                    Assert(ReferenceEquals(ModPlayerSpawn.FilterSpawnPointsPlayerIndex(n - 1, pool).Single(), pool[n - 9]),
                        "Pair a restricted respawn with its original seat");
                    reserved.SpawnUsageType = ModSpawnUsageType.Respawn;
                    var mixed = new[] { respawn, reserved }.ToList();
                    Assert(ReferenceEquals(ModPlayerSpawn.FilterSpawnPointsPlayerIndex(n - 1, mixed).Single(), respawn),
                        "Prefer unrestricted respawns over reserved points");
                    var start = Enumerable.Range(0, n).Select(i => UnityEngine.Vector3.right * (6f * i / (n - 1))).ToArray();
                    ModSpawns.Stagger(line, start, UnityEngine.Vector3.forward, p => p.x < 5f);
                    Assert(start.All(p => p.z == 0), "One blocked landing cancels the entire second row");
                    ModSpawns.Stagger(line, start, UnityEngine.Vector3.forward, p => true);
                    for (int i = 0; i < n; i++)
                        Assert(start[i].z == (i % 2) * .8f && start[i].x == 6f * i / (n - 1), "Keep line coordinates");
                }
                line.LineLength = 5f;
                var narrow = Enumerable.Range(0, 16).Select(i => UnityEngine.Vector3.right * (i / 3f)).ToArray();
                ModSpawns.Stagger(line, narrow, UnityEngine.Vector3.forward, p => p.z >= 0);
                Assert(narrow.All(p => p.z == 0), "Keep all original points if the back row is blocked");
                ModSpawns.Stagger(line, narrow, UnityEngine.Vector3.forward, p => true);
                Assert(narrow.Select(p => p.z).Distinct().Count() == 3, "Third row for short shared starts");
                line.LineLength = 12f;
                var wide = new UnityEngine.Vector3[16];
                ModSpawns.Stagger(line, wide, UnityEngine.Vector3.forward, p => true);
                Assert(wide.All(p => p.z == 0), "Leave the original line at exactly one player diameter");
                Assert(line.PlayerCountMask == ModPlayerCountMask.Eight && (int)line.AllowedPlayers == 255, "No mask changes");
            }
            finally
            {
                patch.UnpatchSelf();
                size.Invoke(null, new object[] { 0 });
            }
            Assert(ModPlayerSpawn.FilterSpawnsForPlayerCount(16, shared).Count == 0, "Native filter outside editor match");
            System.Console.WriteLine("PASS 9-16 editor masks, paired respawns, missing starts, revision guards and staggered lines");
        }

        static void TestSpeedTransition()
        {
            var board = AccessTools.PropertySetter(typeof(Plugin), "BoardTest");
            var apply = AccessTools.Method(typeof(HostSpeed), "Apply");
            var beforeInput = AccessTools.Method(typeof(HostSpeed), "RestoreBeforeInput");
            var player = (BoardPlayer)FormatterServices.GetUninitializedObject(typeof(BoardPlayer));
            player.GamePlayer = new GamePlayer();
            board.Invoke(null, new object[] { true });
            UnityEngine.Time.timeScale = 1f;
            foreach (var next in new[] { BoardPlayerState.GetTurnInput, BoardPlayerState.WaitingIntersection,
                BoardPlayerState.InventoryOpen, BoardPlayerState.ItemEquipped, BoardPlayerState.ViewingMap, BoardPlayerState.MakingInteractionChoice })
            {
                apply.Invoke(null, new object[] { 3f });
                beforeInput.Invoke(null, new object[] { player, BoardPlayerState.Moving });
                Assert(UnityEngine.Time.timeScale == 3f, "Movement must retain speed");
                beforeInput.Invoke(null, new object[] { player, next });
                Assert(UnityEngine.Time.timeScale == 1f, "Must restore before first input frame: " + next);
            }
            var beforePhase = AccessTools.Method(typeof(HostSpeed), "RestoreBeforePhase");
            foreach (GameBoardState phase in Enum.GetValues(typeof(GameBoardState)))
            {
                apply.Invoke(null, new object[] { 3f });
                beforePhase.Invoke(null, new object[] { phase });
                bool movement = phase == GameBoardState.PlayTurns || phase == GameBoardState.SpawnGoal ||
                    phase == GameBoardState.PrePlayTurns;
                Assert(UnityEngine.Time.timeScale == (movement ? 3f : 1f), "Phase boundary " + phase);
            }
            UnityEngine.Time.timeScale = 0f;
            apply.Invoke(null, new object[] { 3f });
            Assert(UnityEngine.Time.timeScale == 0f, "Native pause must not be overridden");
            UnityEngine.Time.timeScale = 1f;
            board.Invoke(null, new object[] { false });
            System.Console.WriteLine("PASS restore speed on the first human input frame and preserve native pause");
        }

        static void TestBoardPages()
        {
            for (int n = 9; n <= 16; n++)
            {
                Assert(BoardPages.VisibleCount(n, 0) == 8 && BoardPages.VisibleCount(n, 1) == n - 8,
                    "Page sizes for " + n);
                for (int teams = 2; teams <= 4; teams++)
                {
                    float scale = TeamBoard.ScoreScale(n, teams);
                    int height = teams * 75 + n * 34;
                    Assert(scale > 0 && scale <= 1 && height * scale + teams * 10 <= 680.001f,
                        "Team board overflow");
                    if (height + teams * 10 <= 680) Assert(scale == 1f, "Unnecessary team shrink");
                }
            }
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
            System.Console.WriteLine("PASS 9-16 player pages, rank swap, manual return and 2-4 team score layout");
        }

        static void TestScoreRows()
        {
            Assert(ScoreRows.LabelColor(UnityEngine.Color.black).grayscale > .59f, "Dark labels remain legible");
            Assert(ScoreRows.LabelColor(UnityEngine.Color.yellow) == UnityEngine.Color.yellow, "Bright labels unchanged");
            int cases = 0;
            for (int n = 9; n <= 16; ++n)
            for (int a = 1; a < n; ++a)
            for (int b = 1; b <= n - a; ++b)
            for (int c = Math.Min(1, n - a - b); c <= n - a - b; ++c)
            {
                var sizes = new[] { a, b, c, n - a - b - c }.Where(k => k > 0).ToArray();
                int mask = ScoreRows.TopMask(sizes);
                int top = 0, total = 0;
                for (int i = 0; i < sizes.Length; ++i)
                {
                    if (mask == 0) top += ScoreRows.UpperMembers(sizes[i], total);
                    else if ((mask & (1 << i)) != 0) top += sizes[i];
                    total += sizes[i];
                }
                Assert(top <= 8 && top >= n - 8, "Team row overflow");
                cases++;
            }
            Assert(ScoreRows.TopMask(new[] { 4, 3, 5, 4 }) == 9, "Keep teams together when possible");
            Assert(ScoreRows.TopMask(new[] { 15, 1 }) == 0, "Split an oversized team");
            System.Console.WriteLine("PASS two portrait rows for " + cases + " team distributions");
        }

        static void TestMinigameHud()
        {
            var size = new ScoreSize();
            Assert(size.Advance(2.75f, false) == 1f && size.Advance(.25f, false) == .6f, "Auto compact at 3 seconds");
            Assert(size.Advance(.1f, true) == 1f && size.Advance(15f, false) == 1f &&
                size.Advance(.1f, true) == .6f, "Tab toggles the compact view");
            size = new ScoreSize();
            Assert(size.Advance(.5f, true) == .6f && size.Advance(.5f, true) == 1f &&
                size.Advance(3f, false) == 1f, "Early manual choice overrides auto compact");

            for (int n = 9; n <= 16; ++n)
            {
                var order = Enumerable.Range(0, n).Select(i => new GamePlayer {
                    GlobalID = (short)(n - 1 - i), IsLocalPlayer = true, IsAI = true
                }).ToList();
                var teams = order.Skip(1).Concat(order.Take(1)).ToList();
                Assert(Results.LocalColumn(order, null, false) == -1, "Never mark a local bot");
                foreach (var player in order)
                {
                    player.IsAI = false;
                    player.IsLocalPlayer = false;
                    Assert(Results.LocalColumn(order, teams, true) == -1, "Never mark a remote player");
                    player.IsLocalPlayer = true;
                    Assert(Results.LocalColumn(order, null, false) == order.IndexOf(player) &&
                        Results.LocalColumn(order, teams, true) == teams.IndexOf(player), "Follow the displayed character");
                    player.IsAI = true;
                }
            }
            System.Console.WriteLine("PASS timed compact view, early/manual toggle and solo/team local cues at every 9-16 slot");
        }

        static void TestRules()
        {
            for (int max = 2; max <= 4; max++)
            {
                int current = 0;
                for (int i = 2; i <= max + 1; i++)
                {
                    int next = LobbyRules.NextTeamCount(current, true, max);
                    Assert(next == (i > max ? 0 : i) && LobbyRules.NextTeamCount(next, false, max) == current,
                        "Team selector for " + max);
                    current = next;
                }
            }
            Assert(!HostSpeed.CanAccelerate(GameBoardState.PlayTurns, true, BoardPlayerState.ItemUsing, true),
                "An AI challenge has human participants");
            Assert(HostSpeed.DecisionDelta(.06f, .02f) == .02f && HostSpeed.DecisionDelta(0f, .02f) == 0f &&
                HostSpeed.DecisionDelta(.01f, .02f) == .01f, "Decision time excludes acceleration, keeps pause and slow motion");
            Assert(HostSpeed.Selected == 1f, "Default speed");
            foreach (var phase in new[] { GameBoardState.SpawnGoal, GameBoardState.PrePlayTurns })
                Assert(HostSpeed.CanAccelerate(phase, false, BoardPlayerState.Idle), "Board transition " + phase);
            foreach (var state in new[] { BoardPlayerState.Moving, BoardPlayerState.MoveArc, BoardPlayerState.MoveJump,
                BoardPlayerState.MoveOffset, BoardPlayerState.MoveTeleport })
                Assert(HostSpeed.CanAccelerate(GameBoardState.PlayTurns, false, state), "Travel " + state);
            foreach (var state in new[] { BoardPlayerState.GetTurnInput, BoardPlayerState.WaitingIntersection,
                BoardPlayerState.InventoryOpen, BoardPlayerState.ItemEquipped, BoardPlayerState.ViewingMap, BoardPlayerState.MakingInteractionChoice })
            {
                Assert(!HostSpeed.CanAccelerate(GameBoardState.PlayTurns, false, state), "Human decision " + state);
                Assert(HostSpeed.CanAccelerate(GameBoardState.PlayTurns, true, state), "Bot turn " + state);
            }
            foreach (var phase in new[] { GameBoardState.Minigame, GameBoardState.SelectingMinigame,
                GameBoardState.ShowMinigameResults, GameBoardState.PummelAwards })
                Assert(!HostSpeed.CanAccelerate(phase, true, BoardPlayerState.Moving), "Speed leaked into " + phase);
            System.Console.WriteLine("PASS solo/team selector both directions, bot travel, human input and minigame speed guards");
        }

        static void TestResults()
        {
            var board = AccessTools.PropertySetter(typeof(Plugin), "BoardTest");
            var size = AccessTools.PropertySetter(typeof(Plugin), "MatchSize");
            foreach (int n in Enumerable.Range(8, 9).Concat(new[] { 8 }))
            {
                size.Invoke(null, new object[] { n > 8 ? n : 0 });
                board.Invoke(null, new object[] { n > 8 });
                Assert(Results.Slots() == n, "Turn order capacity");
                if (n > 8)
                {
                    foreach (bool teams in new[] { false, true })
                    {
                        var rows = Enumerable.Range(0, n).Select(i => Results.Feet(n, i, teams, 210)).GroupBy(v => v.y).ToArray();
                        Assert(rows.Length == 2 && rows[0].Count() == (n + 1) / 2 && rows[1].Count() == n / 2,
                            "Two balanced rows for " + n);
                        Assert(rows[0].Key - rows[1].Key >= 300, "Vertical room for results");
                        foreach (var row in rows)
                        {
                            Assert(row.Count() <= 8 && row.First().x == -row.Last().x, "Centered row");
                            var entries = row.ToArray();
                            for (int i = 1; i < entries.Length; ++i)
                                Assert(entries[i].x - entries[i - 1].x == 210, "Rank order and spacing");
                        }
                    }
                }
                var players = Enumerable.Range(0, n).Select(i => new GamePlayer {
                    GlobalID = (short)(i == n - 1 ? 15 : i), MinigameScore = i
                }).ToList();
                AccessTools.Field(typeof(GameManager), "m_players").SetValue(null, players);
                GameManager.FixGlobalIDs();
                var results = new MinigameResults(n);
                results.SetPlayers(players);
                results.SetGoldPerPlacement();
                for (int i = 0; i < n; ++i)
                    Assert(results.players[i].GlobalID == n - 1 - i && results.gold[i] == Math.Max(0, 6 - i),
                        "Player and keys at rank " + (i + 1));
                foreach (var player in players) player.MinigameScore = 0;
                results.SetPlayers(players);
                results.SetGoldPerPlacement();
                Assert(results.gold.All(k => k == 6), "Tie for first");
            }
            GameManager.TeamMode = 1;
            size.Invoke(null, new object[] { 16 });
            board.Invoke(null, new object[] { true });
            for (int teams = 2; teams <= 4; teams++)
            {
                // No cosmetic database in the fixture. Use native membership and scoring with one large team.
                var groups = Enumerable.Range(0, teams).Select(_ =>
                    (GameTeam)FormatterServices.GetUninitializedObject(typeof(GameTeam))).ToList();
                foreach (var group in groups)
                    AccessTools.Field(typeof(GameTeam), "m_teamMembers").SetValue(group, new System.Collections.Generic.List<GamePlayer>());
                AccessTools.Field(typeof(GameManager), "m_gameTeamsList").SetValue(null, groups);
                var players = Enumerable.Range(0, 16).Select(i => new GamePlayer { MinigameScore = i + 1 }).ToList();
                for (int i = 0; i < players.Count; ++i) groups[i < teams ? i : 0].AddTeamMember(players[i]);
                var results = new MinigameResults(16);
                results.SetPlayers(players);
                results.SetTeamGoldPerPlacement();
                Assert(results.teams.Count == teams && results.teams[0].GetTeamMemberCount() == 17 - teams,
                    "Uneven team ranking");
                for (int i = 0; i < teams; ++i) Assert(results.teamGold[i] == 20 - 4 * i, "Team keys");
            }
            AccessTools.Field(typeof(GameManager), "m_gameTeamsList").SetValue(null, null);
            AccessTools.Field(typeof(GameManager), "m_players").SetValue(null, null);
            GameManager.TeamMode = 0;
            board.Invoke(null, new object[] { false });
            size.Invoke(null, new object[] { 0 });
            System.Console.WriteLine("PASS two result rows, turn order capacity, 8-16 player rewards, ties and 2-4 team rewards");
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
                GameManager.LobbyMaxPlayers = 12;
                count.SetValue(null, 12);
                Assert(NetSystem.IsServerFull(), "Room must respect a lower host limit");
                GameManager.LobbyMaxPlayers = 16;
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
            var bots = new NetArray<bool>(16);
            Assign("slot_is_ai", bots);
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
            Assert(!Plugin.SupportsSize(8) && !Plugin.SupportsSize(17), "Board size outside 9-16");
            for (short i = 2; i <= 14; i += 2)
            {
                lobby.LeaveSlot(i);
                int n = 16 - i / 2;
                Assert(lobby.GetActiveCount() == n && lobby.SlotStatus(15) && Plugin.SoloHostWithBots(lobby),
                    "AI room with empty slots at " + n);
                bots.GetData()[15] = false;
                Assert(!Plugin.SoloHostWithBots(lobby), "Human in last seat after empty slots");
                bots.GetData()[15] = true;
            }
            lobby.LeaveSlot(15);
            Assert(lobby.GetActiveCount() == 8 && !Plugin.SoloHostWithBots(lobby), "Eight-player board test");
            for (int n = 9; n <= 16; ++n)
            {
                lobby.AddAI();
                Assert(lobby.GetActiveCount() == n && Plugin.SoloHostWithBots(lobby), "Refill to " + n);
            }
            System.Console.WriteLine("PASS host with 8-15 bots, non-contiguous seats, human and size guards");
            AccessTools.Field(typeof(NetSystem), "player_count").SetValue(null, 2);
            Assert(!Plugin.SoloHostWithBots(lobby), "Guest connection must block local mode");
            var connectionCount = AccessTools.Field(typeof(NetSystem), "player_count");
            var localIDs = ((NetArray<short>)AccessTools.Field(typeof(Lobby), "slot_local_id").GetValue(lobby)).GetData();
            var ownerCache = owners.GetData().ToArray();
            var localCache = localIDs.ToArray();
            player.UserID = 0;
            for (int total = 9; total <= 16; total++)
            {
                for (int peers = 2; peers <= total; peers++)
                {
                    connectionCount.SetValue(null, peers);
                    for (int i = 0; i < 16; i++)
                    {
                        status.GetData()[i] = i < total;
                        owners.GetData()[i] = (ushort)(i < peers ? i : 0);
                        localIDs[i] = (short)(i < peers ? 0 : -1);
                        bots.GetData()[i] = i >= peers;
                        ready.GetData()[i] = i > 0 && i < peers;
                    }
                    Assert(Plugin.CanHostMatch(lobby), $"Ready {peers} peers out of {total}");
                    ready.GetData()[peers - 1] = false;
                    Assert(!Plugin.CanHostMatch(lobby), "Guest unready");
                    ready.GetData()[peers - 1] = true;
                    owners.GetData()[peers - 1] = 0;
                    Assert(!Plugin.CanHostMatch(lobby), "Duplicate host or unseated guest");
                    owners.GetData()[peers - 1] = (ushort)(peers - 1);
                    localIDs[peers - 1] = 1;
                    Assert(!Plugin.CanHostMatch(lobby), "Second local input");
                }
            }
            // Exercise the real client prefix with the 16th local user. Keep the native
            // coroutine and Steam overlay out of this desktop test process.
            var host = NetSystem.ServerPlayer;
            var guest = NetSystem.GetPlayerAtIndex(15);
            var statusField = AccessTools.Field(typeof(NetSystem), "status");
            var myPlayer = AccessTools.Field(typeof(NetSystem), "my_player");
            var pluginField = AccessTools.Field(typeof(Plugin), "instance");
            var plugin = (Plugin)FormatterServices.GetUninitializedObject(typeof(Plugin));
            GC.SuppressFinalize(plugin);
            var logger = BepInEx.Logging.Logger.CreateLogSource("Offline Guest");
            AccessTools.Field(typeof(BepInEx.BaseUnityPlugin), "<Logger>k__BackingField").SetValue(plugin, logger);
            pluginField.SetValue(null, plugin);
            var map = (MapDetails)FormatterServices.GetUninitializedObject(typeof(MapDetails));
            GameManager.CurMap = map;
            GameManager.lobbyOptions = new ulong[8];
            AccessTools.Field(typeof(GameManager), "maps").SetValue(null, new[] { map });
            Assign("lobby_options", new NetArray<ulong>(8));
            statusField.SetValue(null, NetSystemStatus.Connected);
            myPlayer.SetValue(null, guest);
            localIDs[15] = 0;
            Assert(Plugin.MySeat(lobby) == 15 && !Plugin.CanHostMatch(lobby), "Guest ownership");
            Assert(!LobbyMaps.PermitTemporaryDownload(true) && LobbyMaps.PermitTemporaryDownload(false) &&
                !SessionHooks.AllowButton(MainMenuButtonEventType.OpenGameRulesets), "Guest rule restrictions");
            Assert(!SessionHooks.GuestStart(lobby, guest), "Non-host triggered countdown");
            Assert(SessionHooks.GuestStart(lobby, host) && Plugin.FriendsMatch && Plugin.MatchSize == 16 &&
                Plugin.BoardTest && !DuoTurns.Enabled && !RosterLock.Editable(), "Guest countdown");
            Assert(!SessionHooks.GuestStart(lobby, host), "Duplicate countdown");
            Assert(LobbyOnly.Allow(AccessTools.Method(typeof(Lobby), "BeginCountdown")) &&
                !LobbyOnly.Allow(AccessTools.Method(typeof(Lobby), "LoadLevel")), "Guest loading authority");
            Plugin.CancelBoard();
            Assert(!Plugin.FriendsMatch && !Plugin.BoardTest && Plugin.MatchSize == 0 && RosterLock.Editable(), "Guest cancel");
            var miniOptions = new NetArray<ulong>(8);
            miniOptions.GetData()[(int)LobbyOption.GameMode] = (ulong)PartyGameMode.MinigamesOnly;
            Assign("lobby_options", miniOptions);
            var countField = AccessTools.Field(typeof(GameManager), "PossibleMinigameCounts");
            var oldCounts = countField.GetValue(null);
            int oldCount = GameManager.MinigameModeCount;
            GameManager.CurMap = null;
            GameManager.partyGameMode = PartyGameMode.MinigamesOnly;
            countField.SetValue(null, new[] { 10, 15, 20, 25, 30 });
            GameManager.MinigameModeCount = 20;
            Assert(!SessionHooks.GuestStart(lobby, host), "Stale pure lobby count accepted");
            GameManager.MinigameModeCount = 10;
            Assert(SessionHooks.GuestStart(lobby, host) && Plugin.FriendsMatch && Plugin.MatchSize == 16 &&
                Plugin.BoardTest && !HostSpeed.CanChange, "Pure countdown with 16th guest and no board");
            Plugin.CancelBoard();
            GameManager.partyGameMode = PartyGameMode.BoardGame;
            GameManager.CurMap = map;
            GameManager.MinigameModeCount = oldCount;
            countField.SetValue(null, oldCounts);
            Assign("lobby_options", new NetArray<ulong>(8));
            System.Console.WriteLine("PASS pure minigame countdown on client seat 16, no map, stale count, cancellation");
            statusField.SetValue(null, NetSystemStatus.Hosting);
            myPlayer.SetValue(null, player);
            pluginField.SetValue(null, null);
            BepInEx.Logging.Logger.Sources.Remove(logger);
            System.Console.WriteLine("PASS guest seat 16 accepts only host countdown, no local level load, cancel releases seats");
            ownerCache.CopyTo(owners.GetData(), 0);
            localCache.CopyTo(localIDs, 0);
            player.UserID = owners[0];
            for (int i = 1; i < 16; i++) { bots.GetData()[i] = true; ready.GetData()[i] = false; }
            Assert(!Plugin.CanHostMatch(lobby), "Lobby member without seat");
            Assert(SessionHooks.AllowButton(MainMenuButtonEventType.InviteFriends), "Invite disabled");
            System.Console.WriteLine("PASS 92 friend rosters, 2-16 peers, 9-16 seats, unready, duplicates, split inputs and spectators");
            AccessTools.Field(typeof(NetSystem), "player_count").SetValue(null, 1);
            var board = AccessTools.PropertySetter(typeof(Plugin), "BoardTest");
            board.Invoke(null, new object[] { true });
            Assert(!RosterLock.Editable(), "Seats frozen during countdown");
            var results = Enumerable.Repeat(ModLoadResult.Success, 8).ToArray();
            results[1] = ModLoadResult.Failed;
            BoardSupport.ExpandLoadResults(ref results);
            Assert(results.Length == 16 && results[1] == ModLoadResult.Failed &&
                results.Skip(8).All(r => r == ModLoadResult.Success), "Load results for peers 9-16");
            var inputType = AccessTools.Method(typeof(BoardUI), nameof(BoardUI.InputType));
            Assert(inputType.Invoke(null, new object[] { null }).ToString() == "Mouse", "Direction choice before device input");
            foreach (var method in LobbyOnly.Targets())
                Assert(LobbyOnly.Allow(method) == (method.Name == "BeginCountdown" || method.Name == "LoadLevel"), method.Name);
            var positions = Enumerable.Range(0, 16).Select(BoardNode.GetSharedNodeOffset).ToArray();
            for (int i = 0; i < 16; i++)
                for (int j = 0; j < i; j++)
                    Assert((positions[i] - positions[j]).sqrMagnitude > 1f, "Overlapping board positions");
            board.Invoke(null, new object[] { false });
            System.Console.WriteLine("PASS local start gate, board guards, 16 distinct node positions");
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
