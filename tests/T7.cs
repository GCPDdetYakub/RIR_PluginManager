using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RIR_PluginManager.Tests
{
    static class T7
    {
        static PluginGroup Group(string key) => PluginStore.Scan().FirstOrDefault(g => g.Key == key);
        static ObjectSet SetOf(string pluginKey, string setKey) => Group(pluginKey)?.ObjectSets.FirstOrDefault(s => s.Key == setKey);

        public static void Run()
        {
            Create();
            var manifests = Directory.GetFiles(Sandbox.Packages, "manifest.*", SearchOption.AllDirectories);
            Check.Equal(4, manifests.Length, "manifests created");
            var before = manifests.ToDictionary(m => m, m => Sandbox.Md5(m) + File.GetLastWriteTimeUtc(m).Ticks);

            Packages();
            Objects();
            Duplicates();
            Disabling();

            foreach (var m in manifests)
                Check.True(File.Exists(m) && Sandbox.Md5(m) + File.GetLastWriteTimeUtc(m).Ticks == before[m], "manifest unchanged: " + m);
        }

        static void Create()
        {
            // Пакеты
            Fixtures.Plugin(Sandbox.Pkg("flex", "40.2.6", "net48", "Flex.gha"), "Flex", "FlexTab");
            Fixtures.Plugin(Sandbox.Pkg("flex", "40.2.6", "net7.0", "Flex.gha"), "Flex", "FlexTab");
            Fixtures.GhUser(Sandbox.Pkg("flex", "40.2.6", "own.ghuser"), "FlexTab");
            Fixtures.Plugin(Sandbox.Pkg("flex", "40.10.1", "Flex.gha"), "Flex", "FlexTab");
            Sandbox.Text(Sandbox.Pkg("flex", "manifest.txt"), "\r\n  40.2.6 \r\n");
            Sandbox.Text(Sandbox.Pkg("flex", "40.2.6", "manifest.yml"), "name: flex");
            Fixtures.Plugin(Sandbox.Pkg("nomanifest", "1.9.0", "N.gha"), "NoManifest", "NTab");
            Fixtures.Plugin(Sandbox.Pkg("nomanifest", "1.10.0", "N.gha"), "NoManifest", "NTab");
            Fixtures.Plugin(Sandbox.Pkg("wrong", "2.0", "W.gha"), "Wrong", "WTab");
            Sandbox.Text(Sandbox.Pkg("wrong", "manifest.txt"), "3.0");

            // Вкладка: литерал, константа, поле, свойство, промежуточный базовый класс, GH_Param
            Fixtures.Plugin(Sandbox.Lib("PLit", "PLit.gha"), "PLit", "TabLit");
            Fixtures.Assembly(Sandbox.Lib("PConst", "PConst.gha"), "PConst",
                "public static class K { public const string Tab = \"TabConst\"; }" + Fixtures.Component("X").Replace("\"X\"", "K.Tab"));
            Fixtures.Assembly(Sandbox.Lib("PField", "PField.gha"), "PField",
                "public static class K { public static readonly string Tab = \"TabField\"; }" + Fixtures.Component("X").Replace("\"X\"", "K.Tab"));
            Fixtures.Assembly(Sandbox.Lib("PProp", "PProp.gha"), "PProp",
                "public static class K { public static string Tab => \"TabProp\"; }" + Fixtures.Component("X").Replace("\"X\"", "K.Tab"));
            Fixtures.Assembly(Sandbox.Lib("PMid", "PMid.gha"), "PMid",
                @"public abstract class Mid : Grasshopper.Kernel.GH_Component { protected Mid(string a, string b, string c, string d, string e) : base(a, b, c, d, e) { } }
                  public class C : Mid { public C() : base(""N"", ""n"", ""d"", ""TabMid"", ""s"") { } }");
            Fixtures.Assembly(Sandbox.Lib("PParam", "PParam.gha"), "PParam",
                @"public class P : Grasshopper.Kernel.GH_Param<int> { public P() : base(""N"", ""n"", ""d"", ""TabParam"", ""s"", Grasshopper.Kernel.GH_ParamAccess.item) { } }");
            foreach (var t in Tabs)
            {
                Fixtures.GhUser(Sandbox.Obj("Objects" + t, "a.ghuser"), "Tab" + t);
                Fixtures.GhUser(Sandbox.Obj("Objects" + t, "sub", "b.ghuser"), "Tab" + t);
            }

            // Одна вкладка у двух плагинов — объекты остаются отдельным пунктом
            Fixtures.Plugin(Sandbox.Lib("Twin1", "Twin1.gha"), "Twin1", "TwinTab");
            Fixtures.Plugin(Sandbox.Lib("Twin2", "Twin2.gha"), "Twin2", "TwinTab");
            Fixtures.GhUser(Sandbox.Obj("TwinObjects", "a.ghuser"), "TwinTab");

            // По имени папки (вкладка другая); .ghuser в Libraries — не объекты
            Fixtures.Plugin(Sandbox.Lib("SameFolder", "SameFolder.gha"), "SameFolder", "SomeTab");
            Fixtures.GhUser(Sandbox.Lib("SameFolder", "ignored.ghuser"), "SomeTab");
            Fixtures.GhUser(Sandbox.Lib("OnlyObjects", "ignored.ghuser"), "SomeTab");
            Fixtures.GhUser(Sandbox.Obj("SameFolder", "a.ghuser"), "OtherTab");

            // Корень UserObjects: по вкладке
            Fixtures.GhUser(Sandbox.Obj("root1.ghuser"), "TabLit");
            Fixtures.GhUser(Sandbox.Obj("root2.ghuser"), "Вкладка");

            // Один плагин в двух местах: файл .gha тот же, имена сборок разные
            Fixtures.Plugin(Sandbox.Lib("Elk", "Elk2.gha"), "Elk", "ElkTab1");
            Fixtures.Plugin(Sandbox.Pkg("elk", "2.0", "Elk2.gha"), "Elk.GHComponents", "ElkTab2");
            Sandbox.Text(Sandbox.Pkg("elk", "manifest.txt"), "2.0");
        }

        static readonly string[] Tabs = { "Lit", "Const", "Field", "Prop", "Mid", "Param" };

        static void Packages()
        {
            var flex = Group("Packages|flex");
            Check.Set(new[] { Sandbox.Pkg("flex", "40.2.6", "net48", "Flex.gha"), Sandbox.Pkg("flex", "40.2.6", "net7.0", "Flex.gha") },
                      flex.Files, "only the active version, all runtime folders");
            Check.Equal("40.2.6", Path.GetFileName(flex.VersionFolder), "active version folder");
            Check.Equal(1, flex.ObjectFiles.Count, "package user objects");
            Check.Equal("1.10.0", Path.GetFileName(Group("Packages|nomanifest").VersionFolder), "no manifest: newest version by number");
            Check.Equal("2.0", Path.GetFileName(Group("Packages|wrong").VersionFolder), "manifest names a missing folder: the only folder is used");
            Check.True(Sandbox.LogText().Contains("Package nomanifest: no manifest.txt"), "no manifest: warning in the log");
            Check.True(PluginStore.IsProtectedFile(Sandbox.Pkg("flex", "manifest.txt")) && PluginStore.IsProtectedFile("manifest.yml") &&
                       !PluginStore.IsProtectedFile("Flex.gha"), "manifests are protected files");
        }

        static void Objects()
        {
            foreach (var t in Tabs)
            {
                var set = SetOf("Libraries|P" + t, "UserObjects|Objects" + t);
                Check.True(set != null && set.Binding == ObjectBinding.Tab && set.Files.Count == 2, "bound by tab: " + t);
            }
            Check.Equal(ObjectBinding.Tab, SetOf("Libraries|PLit", "UserObjects|:TabLit")?.Binding ?? ObjectBinding.Own, "root .ghuser bound by tab");
            Check.True(Group("UserObjects|:Вкладка") != null, "root .ghuser with an unknown tab stays separate");
            Check.True(Group("UserObjects|TwinObjects") != null, "tab of two plugins: objects stay separate");
            Check.Equal(ObjectBinding.FolderName, SetOf("Libraries|SameFolder", "UserObjects|SameFolder")?.Binding ?? ObjectBinding.Own, "bound by folder name");
            Check.Equal(1, Group("Libraries|SameFolder").ObjectFiles.Count, ".ghuser next to the .gha in Libraries is not counted");
            Check.True(Group("Libraries|OnlyObjects") == null, "folder in Libraries with .ghuser only is not a plugin");
        }

        static void Duplicates()
        {
            var groups = PluginStore.Scan();
            var issues = PluginChecker.Check(groups, new Dictionary<string, Version>(), new CheckContext());
            bool Dup(string key) => issues[key].Any(i => i.Level == IssueLevel.Warning && i.Text.Contains("installed once more"));
            Check.True(Dup("Libraries|Elk") && Dup("Packages|elk"), "same .gha file name, different assembly names: duplicate");
            Check.True(!Dup("Packages|flex") && !Dup("Packages|nomanifest"), "inactive versions and runtime folders are not duplicates");
        }

        static void Disabling()
        {
            var all = Directory.GetFiles(Sandbox.AppData, "*.gh*", SearchOption.AllDirectories);
            string Rel(string p) => p.Substring(Sandbox.AppData.Length + 1) + ".off";

            var profile = new Profile { Name = "Test" };
            profile.Disabled.Add("Libraries|PLit");               // сборки без объектов
            profile.ObjectsOff.Add("UserObjects|ObjectsConst");   // объекты без сборок
            profile.Disabled.Add("Packages|flex");
            var errors = PluginStore.Apply(profile, out int moved);
            Check.Equal(0, errors.Count, "no errors");
            Check.Equal(5, moved, "files disabled");
            Check.Set(new[]
            {
                Rel(Sandbox.Lib("PLit", "PLit.gha")),
                Rel(Sandbox.Obj("ObjectsConst", "a.ghuser")), Rel(Sandbox.Obj("ObjectsConst", "sub", "b.ghuser")),
                Rel(Sandbox.Pkg("flex", "40.2.6", "net48", "Flex.gha")), Rel(Sandbox.Pkg("flex", "40.2.6", "net7.0", "Flex.gha"))
            }, Sandbox.OffFiles(), "exactly the files of the chosen keys");
            Check.True(File.Exists(DisabledJournal.FilePath), "journal written");
            Check.Equal(1, Group("Libraries|PLit").DisabledFiles, "disabled plugin is still in the list");
            Check.Equal(2, SetOf("Libraries|PConst", "UserObjects|ObjectsConst")?.Disabled ?? -1, "disabled objects keep their binding");

            Check.Equal(0, PluginStore.RestoreOwn().Count, "restore without errors");
            Check.Equal(0, Sandbox.OffFiles().Count, "no .off files left");
            Check.True(all.All(File.Exists), "all plugin files are back");
            Check.True(!File.Exists(DisabledJournal.FilePath), "journal removed");
        }
    }
}
