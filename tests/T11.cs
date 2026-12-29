using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace RIR_PluginManager.Tests
{
    static class T11
    {
        public static void Run()
        {
            ServiceWords();
            FolderName();
            Binding();
            OncePerSession();
        }

        /// 9.25
        static void ServiceWords()
        {
            foreach (var (name, expected) in new[]
            {
                ("MeshEdit-Components", "MeshEdit"), ("LadybugGrasshopper", "Ladybug"), ("Owl.GH", "Owl"), ("Tool_component", "Tool"),
                ("Tool grasshopper", "Tool"), ("X-GH-Components", "X"), ("ToolGH", "Tool"), ("Components", "Components"),
                ("Grasshopper", "Grasshopper"), ("GH", "GH"), ("Subcomponents", "Subcomponents"), ("K2Engineering", "K2Engineering")
            })
                Check.Equal(expected, PluginNames.StripServiceWords(name), "9.25: " + name);
            foreach (var (name, expected) in new[]
            {
                ("Bison_v0.90x", "Bison"), ("Mosquito-2.0_-Jan-2026", "Mosquito"), ("DecodingSpaces 2021.10.11", "DecodingSpaces"), ("K2Engineering", "K2Engineering")
            })
                Check.Equal(expected, PluginNames.StripVersion(name), "version tail: " + name);

            Fixtures.Plugin(Sandbox.Pkg("MeshEdit-Components", "2.0", "MeshEdit.gha"), "MeshEdit", "Mesh");
            var info = PluginNames.Read(PluginStore.Scan().Single(g => g.Key == "Packages|MeshEdit-Components"));
            Check.True(info.Name == "MeshEdit" && info.FullName == "MeshEdit-Components" && info.Version == "2.0", "9.25: short name, full name, package version");

            Fixtures.Plugin(Sandbox.Pkg("WiresRenderer 1.4.5", "1.4.5", "WiresRenderer.gha"), "WiresRenderer", "Wires");
            info = PluginNames.Read(PluginStore.Scan().Single(g => g.Key == "Packages|WiresRenderer 1.4.5"));
            Check.True(info.Name == "WiresRenderer" && info.FullName == null && info.Version == "1.4.5", $"package name without the version (got {info.Name} / {info.Version})");
            foreach (var (name, expected) in new[]
            {
                ("WiresRenderer 1.4.5", "WiresRenderer"), ("Bisonv090x", "Bison"), ("telepathy-2", "telepathy-2"), ("moonlight1-0", "moonlight1-0")
            })
            {
                Fixtures.Plugin(Sandbox.Pkg(name, "1.0", "P.gha"), "P", "P");
                Check.Equal(expected, PluginNames.Read(PluginStore.Scan().Single(g => g.Key == "Packages|" + name)).Name, "package name: " + name);
            }
            Check.Equal("telepathy", PluginNames.StripVersion("telepathy-2"), "rule for Libraries and UserObjects is unchanged");
        }

        /// 9.27
        static void FolderName()
        {
            Fixtures.Assembly(Sandbox.Lib("ladybug 0.0.69", "Ironbug.gha"), "Ironbug",
                "public class I : Grasshopper.Kernel.GH_AssemblyInfo { public override string Name => \"Ironbug.LBHB_Legacy\"; public override string Version => \"0.4\"; }");
            PluginNames.Info Read() => PluginNames.Read(PluginStore.Scan().Single(g => g.Key == "Libraries|ladybug 0.0.69"));
            Check.Equal("Ironbug.LBHB_Legacy", Read().Name, "9.27: assembly name while there are no objects");
            for (int i = 0; i < 3; i++) Fixtures.GhUser(Sandbox.Obj("ladybug 0.0.69", i + ".ghuser"), i < 2 ? "Ladybug" : "Honeybee");
            var info = Read();
            Check.True(info.Name == "ladybug" && info.Version == "0.0.69" && info.AssemblyName == "Ironbug.LBHB_Legacy 0.4",
                       $"9.27: named by folder (got {info.Name} / {info.Version} / {info.AssemblyName})");

            // Вкладка общая, но сборка называется иначе — по-прежнему имя папки
            Fixtures.Assembly(Sandbox.Lib("legacy 0.0.69", "Iron.gha"), "Iron.LBHB_Legacy", Fixtures.Component("HB-Legacy"));
            for (int i = 0; i < 3; i++) Fixtures.GhUser(Sandbox.Obj("legacy 0.0.69", i + ".ghuser"), "HB-Legacy");
            Check.Equal("legacy", PluginNames.Read(PluginStore.Scan().Single(g => g.Key == "Libraries|legacy 0.0.69")).Name, "9.27: own tab but another assembly name, named by folder");

            // Объекты на вкладке самого плагина, сборка называется так же — имя сборки, даже если объектов больше
            const string own = "ladybug_grasshopper_dotnet";
            Fixtures.Assembly(Sandbox.Lib(own, "Ladybug.Tools.gha"), "LadybugGrasshopper", Fixtures.Component("Ladybug") +
                "public class I : Grasshopper.Kernel.GH_AssemblyInfo { public override string Name => \"LadybugGrasshopper\"; public override string Version => \"1.5\"; }");
            void Objects(int from, int count, string tab) { for (int i = from; i < from + count; i++) Fixtures.GhUser(Sandbox.Obj(own, i + ".ghuser"), tab); }
            PluginNames.Info Own() => PluginNames.Read(PluginStore.Scan().Single(g => g.Key == "Libraries|" + own));
            Objects(0, 3, "Ladybug");
            info = Own();
            Check.True(info.Name == "Ladybug" && info.FullName == "LadybugGrasshopper" && info.Version == "1.5" && info.AssemblyName == null,
                       $"9.27: objects on the plugin's own tab, assembly name (got {info.Name} / {info.Version} / {info.AssemblyName})");
            Objects(3, 3, "Honeybee");
            Check.Equal(own, Own().Name, "9.27: exactly half of the objects on its own tab, named by folder");
        }

        /// 9.26
        static void Binding()
        {
            Fixtures.Plugin(Sandbox.Lib("Wall", "Wall.gha"), "Wall", "WallTab");
            Fixtures.GhUser(Sandbox.Obj("HB-Energy", "a.ghuser"), "HB-Energy");
            Fixtures.GhUser(Sandbox.Obj("HB-Radiance", "a.ghuser"), "HB-Radiance");

            var m = new ManagerModel();
            PluginItem Item(string key) => m.Items.FirstOrDefault(i => i.Key == key);
            Check.True(m.BindTargets().Any(i => i.Key == "Libraries|Wall") && m.BindTargets().All(i => i.Group.Files.Count > 0), "bind targets are plugins with assemblies");
            m.Bind(Item("UserObjects|HB-Energy"), Item("Libraries|Wall"));
            m.Bind(Item("UserObjects|HB-Radiance"), Item("Libraries|Wall"));
            var wall = Item("Libraries|Wall");
            Check.Set(new[] { "UserObjects|HB-Energy", "UserObjects|HB-Radiance" }, wall.Sets.Select(s => s.Key), "9.26: two sets bound, keys unchanged");
            Check.True(wall.Sets.All(s => s.Binding == ObjectBinding.Manual) && Item("UserObjects|HB-Energy") == null, "9.26: no separate items left");

            Check.Equal(CheckState.On, wall.State, "main check box: all on");
            m.ToggleObjects(wall, wall.Sets[0]);
            Check.Equal(CheckState.Partial, wall.State, "main check box: partial");
            Check.Set(new[] { wall.Sets[0].Key }, m.CurrentObjectsOff(), "objects key of the set");
            Check.Equal(0, m.CurrentDisabled().Count, "assemblies stay enabled");
            m.ToggleMain(wall);
            m.ToggleMain(wall);
            Check.Equal(CheckState.Off, wall.State, "main check box: partial, on, off");
            m.ToggleMain(wall);

            Check.Set(new[] { "RIR_PluginManager" }, new[] { Path.GetFileName(Path.GetDirectoryName(ObjectBindings.FilePath)) }, "bindings file is shared by Revit versions");
            Check.Equal(DisabledJournal.AddinsRoot, Path.GetDirectoryName(Path.GetDirectoryName(ObjectBindings.FilePath)), "bindings file is outside the year folder");
            Check.True(new ManagerModel().Items.Single(i => i.Key == "Libraries|Wall").Sets.Count == 2, "binding is kept in a new window");

            // «Отвязать» сильнее автоматической привязки (вкладка объектов совпадает с вкладкой плагина)
            Fixtures.GhUser(Sandbox.Obj("AutoObjects", "a.ghuser"), "WallTab");
            m = new ManagerModel();
            m.Unbind(Item("Libraries|Wall").Sets.Single(s => s.Key == "UserObjects|AutoObjects"));
            Check.True(Item("UserObjects|AutoObjects") != null && new ManagerModel().Items.Any(i => i.Key == "UserObjects|AutoObjects"), "9.26: unbound set stays separate");
            m.Unbind(Item("Libraries|Wall").Sets.Single(s => s.Key == "UserObjects|HB-Energy"));
            Check.True(Item("UserObjects|HB-Energy") != null && Item("Libraries|Wall").Sets.Count == 1, "9.26: manual binding undone");

            Directory.Delete(Sandbox.Obj("HB-Radiance"), true);
            PluginStore.Scan();
            Check.True(!ObjectBindings.Read().ContainsKey("UserObjects|HB-Radiance") && ObjectBindings.Read().ContainsKey("UserObjects|HB-Energy"),
                       "9.26: entry removed only when the folder is gone");
        }

        /// 9.18
        static void OncePerSession()
        {
            const string Applied = " applied, files disabled";
            var profile = PluginStore.LoadProfile();
            profile.Disabled.Add("Libraries|Wall");
            PluginStore.SaveDisabled(profile.Name, profile.Disabled, profile.ObjectsOff);
            int Times() => Sandbox.Count(Sandbox.LogText(), Applied);
            int start = Times();

            PluginStore.Apply(PluginStore.LoadProfile(), "Button", false, out int moved, out bool skipped);
            Check.True(moved == 1 && !skipped && Times() == start + 1, "9.18: first time applied");
            PluginStore.Apply(PluginStore.LoadProfile(), "Button", false, out moved, out skipped);
            Check.True(skipped && Times() == start + 1, "9.18: second time skipped, nothing in the log");

            // Запуск Rhino после кнопки: тот же профиль повторно не применяется
            RhinoStartup.Arm();
            var rhino = Path.Combine(Sandbox.Host, "RhinoCommon.dll");
            Fixtures.Assembly(rhino, "RhinoCommon", "public class R { }", "8.36.0.0", grasshopper: false);
            Assembly.LoadFrom(rhino);
            Check.True(Session.RhinoExact && Session.RhinoVersionText == "8.36" && RhinoStartup.PreloadAtStart == true, "Rhino start detected");
            Check.Equal(start + 1, Times(), "9.18: Rhino start does not apply it again");

            PluginStore.Apply(PluginStore.LoadProfile(), "Window", true, out _, out skipped);
            Check.True(!skipped && Times() == start + 2 && Sandbox.LogText().Contains("Window: profile"), "9.18: the window always applies");
            profile.Disabled.Add("Libraries|ladybug 0.0.69");
            PluginStore.Apply(profile, "Button", false, out _, out skipped);
            Check.True(!skipped, "9.18: changed profile is applied");
            PluginStore.RestoreOwn();
            Check.Equal(0, Sandbox.OffFiles().Count, "files restored");
            PluginStore.Apply(profile, "Button", false, out moved, out skipped);
            Check.True(!skipped && moved == 2, "9.18: applied again after files were restored");
            PluginStore.RestoreOwn();
            Check.Equal(0, Sandbox.OffFiles().Count, "files restored at the end");
        }
    }
}
