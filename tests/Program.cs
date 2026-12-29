using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace RIR_PluginManager.Tests
{
    /// Каждый набор — отдельный процесс в своей временной папке: у логики надстройки статическое состояние
    /// («один раз за сеанс Revit»), а папка данных — та, где лежит сборка.
    static class Program
    {
        static readonly (string name, string title, Action run)[] Suites =
        {
            ("t7", "Packages, active version, manifests, binding, disabling", T7.Run),
            ("t8", "grasshopper_kernel.xml, Settings, folders.txt", T8.Run),
            ("t9", "Crash marker: session recording", T9.Record),
            ("t9b", "Crash marker: analysis of a crashed session", T9.Analyze),
            ("t10", "IconFix resource classes, group A versus B and C", T10.Run),
            ("t11", "Names, manual binding, profile once per session", T11.Run),
            ("t13", "File names restored without Idling and at closing", T13.Run),
#if NETFRAMEWORK
            ("t12", "IronPython for Rhino 7", T12.Run),
#endif
        };

        static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            return args.Length == 3 && args[0] == "--run" ? RunSuite(args[1], args[2]) : RunAll(args);
        }

        static int RunSuite(string name, string appData)
        {
            try
            {
                Sandbox.Enter(appData);
                Suites.Single(s => s.name == name).run();
            }
            catch (Exception ex)
            {
                Check.True(false, "exception: " + ex);
            }
            Console.WriteLine($"    checks passed: {Check.Passed}, failed: {Check.Failed}");
            return Check.Failed == 0 && Check.Passed > 0 ? 0 : 1;
        }

        static int RunAll(string[] only)
        {
            Console.WriteLine("=== " + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);
            var chosen = Suites.Where(s => only.Length == 0 || only.Contains(s.name)).ToList();
            if (chosen.Count == 0) { Console.WriteLine("No such test set"); return 1; }

            var root = Path.Combine(Path.GetTempPath(), "RIR_PluginManager.Tests", Guid.NewGuid().ToString("N"));
            int failed = 0;
            foreach (var suite in chosen)
            {
                Console.WriteLine($"  {suite.name}: {suite.title}");
                var appData = Path.Combine(root, suite.name);
                var dataDir = Sandbox.DataDirIn(appData);
                CopyDir(AppDomain.CurrentDomain.BaseDirectory, dataDir);

                var exe = Path.Combine(dataDir, "RIR_PluginManager.Tests.exe");
                var psi = new ProcessStartInfo(exe, $"--run {suite.name} \"{appData}\"") { UseShellExecute = false, WorkingDirectory = appData };
                // Rhino 8 — без обращения к реестру; %APPDATA% — на случай раскрытия переменных в путях
                psi.EnvironmentVariables["RhinoInside_CurrentKey"] = @"HKEY_LOCAL_MACHINE\SOFTWARE\McNeel\Rhinoceros\8.0";
                psi.EnvironmentVariables["APPDATA"] = appData;
                using (var p = Process.Start(psi))
                {
                    if (!p.WaitForExit(120000)) { p.Kill(); Console.WriteLine("    FAIL: timeout"); failed++; continue; }
                    if (p.ExitCode != 0) { Console.WriteLine("    FAILED, files kept: " + appData); failed++; }
                }
            }
            if (failed == 0) try { Directory.Delete(root, true); } catch { }
            Console.WriteLine(failed == 0 ? $"  OK: {chosen.Count} sets" : $"  FAILED: {failed} of {chosen.Count} sets");
            return failed == 0 ? 0 : 1;
        }

        static void CopyDir(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
            foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
        }
    }
}
