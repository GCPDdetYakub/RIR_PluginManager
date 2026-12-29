#if NETFRAMEWORK
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

namespace RIR_PluginManager.Tests
{
    /// IronPython для Rhino 7 (только .NET Framework).
    static class T12
    {
        const string PythonSource = "public static class Engine { public static string Where() { return typeof(Engine).Assembly.Location; } }";
        const string UserSource = "public static class User { public static string Where() { return Engine.Where(); } }";

        static string Rhino => Path.Combine(Sandbox.AppData, "Rhino 7");
        static string Folder => Path.Combine(Rhino, "Plug-ins", "IronPython");
        static string Good(string name = "IronPython") => Path.Combine(Folder, name + ".dll");

        public static void Run()
        {
            Rules();
            Process();
        }

        static void Rules()
        {
            bool Answer(bool known, string path, bool loading) => IronPythonResolver.ShouldAnswer(known, path, Folder, loading);
            foreach (var loading in new[] { true, false })
            {
                Check.True(Answer(true, @"C:\Any\Bison.GHPY", loading), ".ghpy: yes");
                Check.True(Answer(true, Good("Microsoft.Scripting").ToUpperInvariant(), loading), "library from the Rhino 7 folder: yes");
                Check.True(!Answer(true, @"C:\Dynamo\IronPython.dll", loading), "same library from another folder: no");
                Check.True(!Answer(true, Path.Combine(Folder, "Other.dll"), loading), "other file from the Rhino 7 folder: no");
                Check.True(!Answer(true, @"C:\Dynamo\DynamoCore.dll", loading) && !Answer(true, "", loading), "other known requester: no");
            }
            Check.True(Answer(false, "", true) && !Answer(false, "", false), "unknown requester: only while Grasshopper is loading");

            Version V(string v) => new Version(v);
            Check.True(IronPythonResolver.VersionFits(V("2.7.12.0"), V("2.7.12.0")) && IronPythonResolver.VersionFits(V("2.7.9.0"), V("2.7.12.0")) &&
                       IronPythonResolver.VersionFits(null, V("2.7.12.0")), "same, newer or any version fits");
            Check.True(!IronPythonResolver.VersionFits(V("3.4.0.0"), V("2.7.12.0")), "older than requested does not fit");
            var loaded = new List<(string, Version)> { (@"C:\Dynamo\IronPython.dll", V("2.7.12.0")), (Good(), V("2.7.12.0")) };
            Check.Equal(1, IronPythonResolver.FindLoaded(loaded, Folder, "IronPython", V("2.7.9.0")), "loaded copy is taken from the Rhino 7 folder only");
            Check.Equal(-1, IronPythonResolver.FindLoaded(loaded, Folder, "IronPython", V("3.4.0.0")), "loaded copy older than requested is not taken");
            Check.Equal(Folder, IronPythonResolver.FolderFor(Path.Combine(Rhino, "System", "RhinoCommon.dll")), "folder is found from RhinoCommon.dll");
        }

        /// Всё вместе в настоящей очереди AssemblyResolve: рядом «Dynamo» со своей старой копией.
        static void Process()
        {
            var key = Path.Combine(Sandbox.Host, "test.snk");
            Directory.CreateDirectory(Sandbox.Host);
            using (var rsa = new RSACryptoServiceProvider(2048)) File.WriteAllBytes(key, rsa.ExportCspBlob(true));
            byte[] Python(string version, string name = "IronPython") => Fixtures.Compile(name, PythonSource, version, grasshopper: false, keyFile: key);
            void Write(string path, byte[] data) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, data); }

            byte[] good = Python("2.7.12.0"), old = Python("2.7.9.0");
            var foreign = Path.Combine(Sandbox.AppData, "Dynamo", "IronPython.dll");
            Write(Good(), good);
            Write(Good("Microsoft.Scripting"), Python("1.3.1.0", "Microsoft.Scripting"));
            Write(foreign, old);
            var ghpy = Sandbox.Lib("Py", "Py.ghpy");
            var memory = Sandbox.Lib("PyMemory", "PyMemory.ghpy");
            var dynamo = Path.Combine(Sandbox.Host, "DynamoUser.dll");
            Write(ghpy, Fixtures.Compile("Py", UserSource, grasshopper: false, references: new[] { good }));
            Write(memory, Fixtures.Compile("PyMemory", UserSource, grasshopper: false, references: new[] { good }));
            Write(dynamo, Fixtures.Compile("DynamoUser", UserSource, grasshopper: false, references: new[] { old }));
            var dynamoLate = Path.Combine(Sandbox.Host, "DynamoLate.dll");
            Write(dynamoLate, Fixtures.Compile("DynamoLate", UserSource, grasshopper: false, references: new[] { old }));

            var calls = new List<string>();
            ResolveEventHandler first = (s, e) =>
            {
                if (!e.Name.StartsWith("IronPython,")) return null;
                calls.Add("first");
                return null;
            };
            ResolveEventHandler second = (s, e) =>
            {
                if (!e.Name.StartsWith("IronPython,")) return null;
                calls.Add("second");
                return Assembly.LoadFrom(foreign);
            };
            AppDomain.CurrentDomain.AssemblyResolve += first;
            AppDomain.CurrentDomain.AssemblyResolve += second;
            Delegate[] Queue() => ((Delegate)typeof(AppDomain).GetField("_AssemblyResolve", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(AppDomain.CurrentDomain)).GetInvocationList();
            var before = Queue();

            CrashMarker.Arm();
            RhinoStartup.Arm();
            var rhinoCommon = Path.Combine(Rhino, "System", "RhinoCommon.dll");
            Write(rhinoCommon, Fixtures.Compile("RhinoCommon", "public class R { }", "7.36.0.0", grasshopper: false));
            Assembly.LoadFrom(rhinoCommon);
            Check.Equal(7, Session.RhinoMajor, "Rhino 7 detected");
            var after = Queue();
            Check.True(after.Length == before.Length + 1 && after[0].Method.DeclaringType == typeof(IronPythonResolver) && after.Skip(1).SequenceEqual(before),
                       "handler is first, the order of the others is kept");
            Check.True(Sandbox.LogText().Contains("handler enabled"), "enabling is logged");
            Check.True(!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "IronPython"), "no library is loaded on enabling");

            // Неизвестный запрос: до загрузки Grasshopper — без ответа, во время неё — с ответом
            Assembly Unknown(string name) => IronPythonResolver.Resolve(null, new ResolveEventArgs(name, null));
            const string scripting = "Microsoft.Scripting, Version=1.2.0.0";
            Check.True(Unknown(scripting) == null && Unknown(scripting) == null, "unknown requester before Grasshopper: no answer");
            Check.Equal(1, Sandbox.Count(Sandbox.LogText(), "requester unknown, left unanswered"), "unanswered request is logged once");

            // .NET Framework не называет запросившего, если он загружен через LoadFrom; для LoadFile и загрузки из памяти называет
            string Where(Assembly a) => (string)a.GetType("User").GetMethod("Where").Invoke(null, null);
            Check.Equal(foreign, Where(Assembly.LoadFrom(dynamo)), "Dynamo before Grasshopper keeps its own copy");
            Check.Equal("first,second", string.Join(",", calls), "its request goes down the queue in the same order");

            Assembly.LoadFrom(Fixtures.GrasshopperDll());
            Check.True(CrashMarker.NeedsLoadedMark, "Grasshopper is loading");
            Check.Equal(Good("Microsoft.Scripting"), Unknown(scripting)?.Location, "unknown requester while Grasshopper is loading: answered");
            Check.True(Unknown("Microsoft.Scripting, Version=9.0.0.0") == null, "version newer than the Rhino copy: no answer");
            Check.True(Unknown("Newtonsoft.Json, Version=1.0.0.0") == null, "other library names are ignored");
            Check.True(Unknown("IronPython.Wpf, Version=2.7.0.0") == null, "missing file: no answer");

            // Старая копия «Dynamo» уже в процессе, когда загружаются .ghpy
            calls.Clear();
            Check.Equal(foreign, Where(Assembly.LoadFile(dynamoLate)), "known other requester while Grasshopper is loading keeps its own copy");
            Check.Equal("first,second", string.Join(",", calls), "its request also goes down the queue");
            calls.Clear();
            Check.Equal(Good(), Where(Assembly.Load(File.ReadAllBytes(memory))), ".ghpy loaded from memory gets the Rhino 7 copy");
            Check.Equal(Good(), Where(Assembly.LoadFrom(ghpy)), ".ghpy loaded from file gets the Rhino 7 copy");
            Check.Equal(0, calls.Count, "other handlers are not asked for .ghpy");
            Check.True(Sandbox.LogText().Contains("by: " + memory + ", returned 2.7.12.0 from " + Good()), "answer is logged");
            Check.Equal(2, Sandbox.Count(Sandbox.LogText(), ", returned "), "first answer per library is logged once");
            CrashMarker.EndSession();
        }
    }
}
#endif
