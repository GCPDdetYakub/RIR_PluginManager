using System.IO;
using System.Linq;

namespace RIR_PluginManager.Tests
{
    static class T8
    {
        static string Kernel => Path.Combine(Sandbox.AppData, "Grasshopper", "grasshopper_kernel.xml");

        static void WriteKernel(string folders) => Sandbox.Text(Kernel,
            "<?xml version=\"1.0\"?><Archive><items><item name=\"Other\">C:\\Other</item>" +
            $"<item name=\"Assemblies:Folders\" type_name=\"gh_string\">{folders}</item></items></Archive>");

        public static void Run()
        {
            Split();

            var own = Path.Combine(Sandbox.AppData, "own");
            var shared = Path.Combine(Sandbox.AppData, "shared");
            Fixtures.Plugin(Path.Combine(own, "PlugA", "A.gha"), "PlugA", "A");
            Fixtures.Plugin(Path.Combine(shared, "PlugB", "B.gha"), "PlugB", "B");
            Fixtures.Plugin(Sandbox.Lib("PlugC", "C.gha"), "PlugC", "C");

            Check.Equal(0, PluginStore.GrasshopperSettingsFolders().Count, "no kernel file");
            WriteKernel(own + "\n" + shared + "\n" + Path.Combine(Sandbox.AppData, "missing") + "\n" + Sandbox.Lib("PlugC"));
            Check.Set(new[] { own, shared, Sandbox.Lib("PlugC") }, PluginStore.GrasshopperSettingsFolders(), "existing folders from the kernel file");
            Check.True(Sandbox.LogText().Contains("folder not found"), "missing folder is logged");

            var groups = PluginStore.Scan();
            Check.Set(new[] { "Settings:own|PlugA", "Settings:shared|PlugB", "Libraries|PlugC" }, groups.Select(g => g.Key), "folder inside Libraries is not repeated");
            var a = groups.Single(g => g.Key == "Settings:own|PlugA");
            Check.True(a.ReadOnly && a.Source == "Settings", "Settings: check only");
            var profile = new Profile { Name = "Test" };
            profile.Disabled.Add(a.Key);
            profile.ObjectsOff.Add(a.Key);
            Check.Equal(0, PluginStore.FilesToDisable(groups, profile).Count, "Settings files are never disabled");
            PluginStore.Apply(profile, out int moved);
            Check.True(moved == 0 && File.Exists(Path.Combine(own, "PlugA", "A.gha")), "Settings file untouched after applying");

            // Та же папка в folders.txt: остаётся папкой folders.txt и отключается
            var foldersTxt = Path.Combine(PluginStore.DataDir, "folders.txt");
            File.WriteAllLines(foldersTxt, new[] { "# comment", "", shared });
            groups = PluginStore.Scan();
            Check.Set(new[] { "Settings:own|PlugA", "Extra:shared|PlugB", "Libraries|PlugC" }, groups.Select(g => g.Key), "folders.txt has priority");
            var b = groups.Single(g => g.Key == "Extra:shared|PlugB");
            Check.True(!b.ReadOnly, "folders.txt plugin can be disabled");
            profile = new Profile { Name = "Test" };
            profile.Disabled.Add(b.Key);
            PluginStore.Apply(profile, out moved);
            Check.Equal(1, moved, "folders.txt plugin disabled");
            PluginStore.RestoreOwn();
            Check.Equal(0, Sandbox.OffFiles().Count, "restored");
            File.Delete(foldersTxt);

            Sandbox.Text(Kernel, "<Archive><broken");
            Check.Equal(0, PluginStore.GrasshopperSettingsFolders().Count, "broken kernel file: empty list");
            Check.True(Sandbox.LogText().Contains("could not be parsed"), "broken kernel file is logged");
        }

        static void Split()
        {
            void Case(string value, params string[] expected) => Check.Set(expected, PluginStore.SplitFolderList(value), "split <" + value + ">");
            Case(null);
            Case("  ");
            Case(@"C:\A", @"C:\A");
            Case("C:\\A\r\nD:\\B", @"C:\A", @"D:\B");
            Case(@"C:\A|D:\B", @"C:\A", @"D:\B");
            Case(@"C:\A; D:\B", @"C:\A", @"D:\B");
            Case(@"C:\A,\\server\share", @"C:\A", @"\\server\share");
            Case(@"C:\A;B", @"C:\A;B");                 // «;» и «,» бывают в именах папок
            Case(@"C:\Smith, John\GH", @"C:\Smith, John\GH");
            Case("C:\\A\nc:\\a", @"C:\A");
            Case("relative");
        }
    }
}
