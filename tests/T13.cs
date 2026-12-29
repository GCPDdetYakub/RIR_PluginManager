using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace RIR_PluginManager.Tests
{
    /// Имена файлов возвращаются без Idling (здесь его нет вообще) и при закрытии Revit.
    static class T13
    {
        const string Quiet = "public static class P { public static void Touch() { } }";
        const string Restored = "File names restored: ";

        static int Logged(string text) => Sandbox.Count(Sandbox.LogText(), text);

        static void Disable()
        {
            var profile = new Profile { Name = "Test" };
            profile.Disabled.Add("Libraries|Off");
            PluginStore.Apply(profile, out int moved);
            Check.True(moved == 2 && Sandbox.OffFiles().Count == 2 && PluginStore.HasDisabledFiles, "files disabled");
        }

        static void AllBack(string what) =>
            Check.True(Sandbox.OffFiles().Count == 0 && !PluginStore.HasDisabledFiles && !File.Exists(DisabledJournal.FilePath), what);

        public static void Run()
        {
            foreach (var f in new[] { "Off.gha", "Off2.gha" }) Fixtures.Assembly(Sandbox.Lib("Off", f), Path.GetFileNameWithoutExtension(f), Quiet, grasshopper: false);
            foreach (var n in new[] { "On", "Late" }) Fixtures.Assembly(Sandbox.Lib(n, n + ".gha"), n, Quiet, grasshopper: false);
            Check.True(!PluginStore.RestoreNames("nothing") && Logged("nothing") == 0, "nothing to restore: no action, no log line");

            CrashMarker.Arm();
            Disable();
            var gh = Assembly.LoadFrom(Fixtures.GrasshopperDll());
            Assembly.LoadFrom(Sandbox.Lib("On", "On.gha"));
            Thread.Sleep(7000);
            Check.True(Sandbox.OffFiles().Count == 2 && CrashMarker.NeedsLoadedMark, "Grasshopper window is not open yet: names are not restored");

            gh.GetType("Grasshopper.Instances").GetProperty("DocumentEditor").SetValue(null, new object());
            var until = DateTime.UtcNow.AddSeconds(10);
            while (Logged(Restored) == 0 && DateTime.UtcNow < until) Thread.Sleep(100);
            AllBack("names restored by the load timer, without Idling");
            Check.Equal(1, Logged(Restored + "Grasshopper loaded, Grasshopper window open (errors: 0)"), "the way is logged");
            Check.True(!CrashMarker.NeedsLoadedMark, "same moment as the loaded mark");
            Check.True(!PluginStore.RestoreNames("again") && Logged("again") == 0, "repeated restore does nothing");

            // Одновременно из многих потоков
            for (int round = 0; round < 5; round++)
            {
                Disable();
                int before = Logged(Restored), done = 0;
                using (var start = new Barrier(8))
                    Task.WaitAll(Enumerable.Range(0, 8).Select(i => Task.Factory.StartNew(() =>
                    {
                        start.SignalAndWait();
                        if (PluginStore.RestoreNames("parallel")) Interlocked.Increment(ref done);
                    }, TaskCreationOptions.LongRunning)).ToArray());
                AllBack("parallel restore: all names are back");
                Check.True(done == 1 && Logged(Restored) == before + 1, "parallel restore: done exactly once");
            }
            Check.Equal(0, Logged("Restore: ") + Logged("Restore error"), "no errors");

            // Закрытие Revit: ApplicationClosing, затем запасной OnShutdown
            Disable();
            string[] Sessions() => Directory.GetFiles(PluginStore.DataDir, "gh-session-*.txt");
            Check.Equal(1, Sessions().Length, "session file exists before closing");
            PluginStore.CloseSession("closing");
            AllBack("closing: names restored");
            Check.Equal(0, Sessions().Length, "closing: crash marker session ended");
            PluginStore.CloseSession("shutdown");
            Check.True(Logged(Restored + "closing") == 1 && Logged("shutdown") == 0, "second closing call does nothing");

            // Процесс ещё жив (завис при закрытии): плагин загружается после конца сеанса
            Assembly.LoadFrom(Sandbox.Lib("Late", "Late.gha"));
            Check.Equal(0, Sessions().Length, "session file does not come back");
            typeof(CrashMarker).GetMethod("CheckPrevious", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Check.True(CrashMarker.Pending == null && Logged("previous Revit session crashed") == 0, "next start: no crash report");
        }
    }
}
