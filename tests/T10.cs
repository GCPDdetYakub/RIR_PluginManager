using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Resources;

namespace RIR_PluginManager.Tests
{
    static class T10
    {
        public static void Run()
        {
            Resources();
            Versions();
            Net7();
            Preload();
        }

        /// 9.19
        static void Resources()
        {
#if NETFRAMEWORK
            Check.True(!IconFix.Active && !IconFix.IsSupportedType("System.Drawing.Bitmap"), "IconFix is not needed on .NET Framework");
#else
            const string marker = "RIR_TEST_CCTOR";
            // Как сгенерированные классы: VB (My.Resources, имя не совпадает с BaseName) и C# из другого пространства имён
            string Class(string ns, string name, string baseName) => $@"
namespace {ns} {{
  internal class {name} {{
    static {name}() {{ System.Environment.SetEnvironmentVariable(""{marker}"", ""run""); }}
    private static System.Resources.ResourceManager resourceMan;
    internal static System.Resources.ResourceManager ResourceManager {{ get {{
      if (object.ReferenceEquals(resourceMan, null)) resourceMan = new System.Resources.ResourceManager(""{baseName}"", typeof({name}).Assembly);
      return resourceMan; }} }}
  }}
}}";
            var path = Path.Combine(Sandbox.Host, "Res.dll");
            Fixtures.Assembly(path, "Res", Class("GroupDisplay.My.Resources", "Resources", "GroupDisplay.Resources") +
                Class("Other.Space", "Res2", "Anemone.Resources") +
                "namespace Fake { class NoField { static System.Resources.ResourceManager ResourceManager { get { return new System.Resources.ResourceManager(\"Fake.Resources\", typeof(NoField).Assembly); } } } }",
                grasshopper: false);
            var asm = Assembly.LoadFrom(path);
            Check.Set(new[] { "GroupDisplay.Resources", "Anemone.Resources" }, IconFix.StandardBaseNames(asm), "9.19: resource classes found by structure");

            var classify = typeof(IconFix).GetMethod("Classify", BindingFlags.Static | BindingFlags.NonPublic);
            string Kind(ResourceManager rm, string baseName) => classify.Invoke(null, new object[] { rm, asm, baseName }).ToString();
            Check.Equal("Standard", Kind(new ResourceManager("GroupDisplay.Resources", asm), "GroupDisplay.Resources"), "VB class");
            Check.Equal("Standard", Kind(new ResourceManager("Anemone.Resources", asm), "Anemone.Resources"), "C# class");
            Check.Equal("Other", Kind(new ResourceManager("Fake.Resources", asm), "Fake.Resources"), "class without the static field");
            Check.Equal("Form", Kind(new System.ComponentModel.ComponentResourceManager(asm.GetType("Other.Space.Res2")), "Other.Space.Res2"), "form");
            Check.True(System.Environment.GetEnvironmentVariable(marker) == null, "9.19: static constructor of the plugin did not run");
            // Метка действительно срабатывает, иначе предыдущая проверка ничего не значит
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(asm.GetType("Other.Space.Res2").TypeHandle);
            Check.Equal("run", System.Environment.GetEnvironmentVariable(marker), "marker of the static constructor works");
#endif
        }

        /// 9.14
        static void Versions()
        {
            Fixtures.Plugin(Sandbox.Lib("Signed", "Signed.gha"), "Signed", "S");
            Fixtures.Assembly(Sandbox.Lib("Signed", "DepSigned.dll"), "DepSigned", "public class D { }", "5.0.0.0", signed: true, grasshopper: false);
            Fixtures.Plugin(Sandbox.Lib("Unsigned", "Unsigned.gha"), "Unsigned", "U");
            Fixtures.Assembly(Sandbox.Lib("Unsigned", "DepUnsigned.dll"), "DepUnsigned", "public class D { }", "5.0.0.0", grasshopper: false);
            var groups = PluginStore.Scan();
            var loaded = new Dictionary<string, Version> { ["DepSigned"] = new Version(1, 2, 3, 0), ["DepUnsigned"] = new Version(1, 2, 3, 0) };

            bool Warned(bool netFramework, int runtime, string key) =>
                PluginChecker.Check(groups, loaded, new CheckContext { NetFramework = netFramework, RuntimeMajor = runtime, RhinoMajor = 8 })["Libraries|" + key]
                    .Any(i => i.Level == IssueLevel.Warning && i.Text.Contains("is already loaded"));
            Check.True(!Warned(true, 4, "Signed"), "9.14: group A, strong name: no warning");
            Check.True(Warned(true, 4, "Unsigned"), "9.14: group A, no strong name: warning");
            Check.True(Warned(false, 8, "Signed") && Warned(false, 8, "Unsigned"), "9.14: group B: warning");
            Check.True(Warned(false, 10, "Signed") && Warned(false, 10, "Unsigned"), "9.14: group C: warning");
        }

        /// Плагин, собранный только под .NET 7 (Rhino 8.0–8.19).
        static void Net7()
        {
            var path = Sandbox.Lib("Net7", "Net7.gha");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Fixtures.Compile("Net7", Fixtures.Component("N"), tfm: ".NETCoreApp,Version=v7.0"));
            var groups = PluginStore.Scan();
            List<Issue> Issues(bool netFramework, int runtime) =>
                PluginChecker.Check(groups, new Dictionary<string, Version>(), new CheckContext { NetFramework = netFramework, RuntimeMajor = runtime, RhinoMajor = 8 })["Libraries|Net7"];
            bool About(Issue i) => i.Text.Contains("built for .NET 7");
            Check.True(Issues(true, 4).Any(i => i.Level == IssueLevel.Error && About(i)), ".NET 7 plugin: error in group A");
            Check.True(!Issues(false, 8).Any(About), ".NET 7 plugin: no such note in group B");
            Check.True(!Issues(false, 10).Any(About), ".NET 7 plugin: no such note in group C");
        }

        static void Preload()
        {
            foreach (var (name, version) in new[] { ("Old", "1.0.0.0"), ("New", "2.0.0.0") })
            {
                Fixtures.Plugin(Sandbox.Lib(name, name + ".gha"), name, name);
                Fixtures.Assembly(Sandbox.Lib(name, "SharedDep.dll"), "SharedDep", "public class D { }", version, grasshopper: false);
            }
            var groups = PluginStore.Scan();
            var none = new HashSet<string>();
            var plan = SharedLibPreloader.Plan(groups, none, none, new Dictionary<string, Version>());
            Check.True(plan.Count == 1 && plan[0].Path == Sandbox.Lib("New", "SharedDep.dll") && plan[0].MajorDiffers, "newest shared library is chosen");
            Check.Equal(0, SharedLibPreloader.Plan(groups, new HashSet<string> { "Libraries|New" }, none, new Dictionary<string, Version>()).Count, "disabled plugin is ignored");
            Check.Equal(0, SharedLibPreloader.Plan(groups, none, new HashSet<string> { "SharedDep" }, new Dictionary<string, Version>()).Count, "preload_exclude");
        }
    }
}
