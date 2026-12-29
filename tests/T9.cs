using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace RIR_PluginManager.Tests
{
    static class T9
    {
        const string Quiet = "public static class P { public static void Touch() { } }";
        const string Thrower = "public static class P { public static void Boom() { throw new System.InvalidOperationException(\"boom\"); } }";

        static string SuspectsPath => Path.Combine(PluginStore.DataDir, "crash-suspects.txt");

        static CrashMarker.Suspect Suspect(string name, string assembly = null) => new CrashMarker.Suspect
        {
            Key = "Libraries|" + name, Name = name, File = Sandbox.Lib(name, name + ".gha"), Assembly = assembly ?? name, Rhino = 8, WhenUtc = DateTime.UtcNow.AddDays(-1)
        };

        /// Запись сессии: 9.15, 9.16, 9.24.
        public static void Record()
        {
            Fixtures.Assembly(Sandbox.Lib("Clean", "Clean.gha"), "Clean", Quiet, grasshopper: false);
            Fixtures.Assembly(Sandbox.Lib("Thrower", "Thrower.gha"), "Thrower", Thrower, grasshopper: false);
            Fixtures.Assembly(Sandbox.Lib("Memory", "Memory.gha"), "MemoryAssembly", Quiet, grasshopper: false);
            Fixtures.Assembly(Sandbox.Lib("Absent", "Absent.gha"), "Absent", Quiet, grasshopper: false);
            File.WriteAllLines(SuspectsPath, new[] { Suspect("Clean"), Suspect("Thrower"), Suspect("Memory", "MemoryAssembly"), Suspect("Absent") }.Select(s => s.Format()));
            Check.Equal(4, CrashMarker.SuspectsForCurrentRhino().Count, "suspects read");

            CrashMarker.Arm();
            AppDomain.CurrentDomain.FirstChanceException += (s, e) => CrashMarker.NoteException(e.Exception);    // как App.OnFirstChance
            Check.True(!CrashMarker.NeedsLoadedMark, "no recording before Grasshopper");

            var gh = Assembly.LoadFrom(Fixtures.GrasshopperDll());
            Check.True(CrashMarker.NeedsLoadedMark, "recording started with Grasshopper");
            gh.GetType("Grasshopper.Instances").GetProperty("DocumentEditor").SetValue(null, new object());   // окно открыто
            Assembly.LoadFrom(Sandbox.Lib("Clean", "Clean.gha"));
            var thrower = Assembly.LoadFrom(Sandbox.Lib("Thrower", "Thrower.gha"));
            Assembly.Load(File.ReadAllBytes(Sandbox.Lib("Memory", "Memory.gha")));                         // пути к файлу нет
            var boom = (Action)Delegate.CreateDelegate(typeof(Action), thrower.GetType("P").GetMethod("Boom"));

            Thread.Sleep(3000);
            try { boom(); } catch (InvalidOperationException) { }
            var thrown = DateTime.UtcNow;
            Thread.Sleep(3500);                                  // 6,5 с после загрузки, но 3,5 с после исключения
            CrashMarker.MarkLoaded();                            // так же вызывает Idling
            Check.True(CrashMarker.NeedsLoadedMark, "9.15: not marked as loaded within 5 s after an exception");
            while (CrashMarker.NeedsLoadedMark && DateTime.UtcNow - thrown < TimeSpan.FromSeconds(15)) Thread.Sleep(100);
            var waited = (DateTime.UtcNow - thrown).TotalSeconds;
            Check.True(!CrashMarker.NeedsLoadedMark && waited >= 4.9 && waited < 10, $"9.15: marked after 5 quiet seconds (waited {waited:0.0} s)");

            var session = Directory.GetFiles(PluginStore.DataDir, "gh-session-*.txt").Single();
            var kinds = File.ReadAllLines(session).Select(l => l.Split('\t')).ToList();
            Check.True(kinds.Any(p => p[0] == "gha" && p[2] == "" && p[3] == "MemoryAssembly"), "9.24: in-memory assembly recorded by name");
            Check.True(kinds.Any(p => p[0] == "exc" && p[2] == Sandbox.Lib("Thrower", "Thrower.gha") && p[4].Contains("boom")), "exception recorded with the plugin file");
            Check.True(kinds.FindIndex(p => p[0] == "loaded") > kinds.FindIndex(p => p[0] == "exc"), "loaded comes after the exception");

            CrashMarker.EndSession();
            Check.True(!File.Exists(session), "session file removed at normal exit");
            // Clean и Memory загрузились без ошибок — сняты; Thrower бросал исключение, Absent не загружался — остаются
            Check.Set(new[] { "Libraries|Thrower", "Libraries|Absent" }, CrashMarker.ReadSuspects().Select(s => s.Key), "9.16, 9.24: suspects left");
        }

        /// Разбор файла упавшей сессии.
        public static void Analyze()
        {
            Fixtures.Assembly(Sandbox.Lib("First", "First.gha"), "First", Quiet, grasshopper: false);
            Fixtures.Assembly(Sandbox.Lib("Memory", "Memory.gha"), "MemoryAssembly", Quiet, grasshopper: false);
            var first = Sandbox.Lib("First", "First.gha");

            var r = Crash("gha\t@\t" + first + "\tFirst", "gha\t@\t\tMemoryAssembly");
            Check.True(r != null && r.Kind == CrashMarker.CrashKind.LastLoaded && r.Key == "Libraries|Memory", "9.24: in-memory assembly matched to its plugin by name");
            Check.Set(new[] { "Libraries|Memory" }, CrashMarker.ReadSuspects().Select(s => s.Key), "suspect saved");

            r = Crash("gha\t@\t" + first + "\tFirst", "exc\t@\t" + first + "\tFirst\tException: boom", "gha\t@\t\tMemoryAssembly");
            Check.Equal("Libraries|Memory", r?.Key, "plugin loaded after the error is the suspect");

            r = Crash("gha\t@\t" + first + "\tFirst", "gha\t@\t\tMemoryAssembly", "exc\t@\t" + first + "\tFirst\tException: boom", "loaded\t@");
            Check.True(r != null && r.Kind == CrashMarker.CrashKind.PluginError && r.Key == "Libraries|First" && r.AfterLoad, "last error wins even after the loaded mark");

            Check.True(Crash("gha\t@\t" + first + "\tFirst", "loaded\t@") == null, "crash after loading without errors: no suspect");
            Check.True(Crash() == null, "crash before plugins: no suspect");
            Check.True(File.Exists(Path.Combine(PluginStore.DataDir, "last-crash.txt")), "last session kept as last-crash.txt");
        }

        static CrashMarker.CrashReport Crash(params string[] records)
        {
            var now = DateTime.UtcNow.AddHours(-1).ToString("o", CultureInfo.InvariantCulture);
            // Номера процессов Windows кратны 4: процесса с таким номером нет
            const int DeadPid = 999999;
            var lines = new List<string> { "pid\t" + DeadPid, "start\t" + now, "rhino\t8", "profile\t", "started\t" + now };
            lines.AddRange(records.Select(x => x.Replace("@", now)));
            var file = Path.Combine(PluginStore.DataDir, $"gh-session-{DeadPid}.txt");
            File.WriteAllLines(file, lines);
            CrashMarker.ClearPending();
            typeof(CrashMarker).GetMethod("CheckPrevious", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Check.True(!File.Exists(file), "session file processed");
            return CrashMarker.Pending;
        }
    }
}
