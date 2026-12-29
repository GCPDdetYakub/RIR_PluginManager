using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace RIR_PluginManager.Tests
{
    /// Проверки: ошибка не прерывает набор, в конце — общий итог.
    static class Check
    {
        public static int Passed, Failed;

        public static void True(bool ok, string what)
        {
            if (ok) { Passed++; return; }
            Failed++;
            Console.WriteLine("    FAIL: " + what);
        }

        public static void Equal<T>(T expected, T actual, string what) =>
            True(EqualityComparer<T>.Default.Equals(expected, actual), $"{what}: expected <{expected}>, got <{actual}>");

        public static void Set(IEnumerable<string> expected, IEnumerable<string> actual, string what)
        {
            var e = string.Join(" ; ", expected.OrderBy(x => x, StringComparer.Ordinal));
            var a = string.Join(" ; ", actual.OrderBy(x => x, StringComparer.Ordinal));
            Equal(e, a, what);
        }
    }

    /// Папка одного набора тестов: поддельный %APPDATA%, внутри него — своя папка данных надстройки (рядом с DLL).
    static class Sandbox
    {
        public static string AppData { get; private set; }
        public static string Libraries => Path.Combine(AppData, "Grasshopper", "Libraries");
        public static string UserObjects => Path.Combine(AppData, "Grasshopper", "UserObjects");
        public static string Packages => Path.Combine(AppData, "McNeel", "Rhinoceros", "packages", "8.0");
        /// Сборки, которые «загружает Rhino» (не плагины).
        public static string Host => Path.Combine(AppData, "host");

        public static string DataDirIn(string appData) =>
            Path.Combine(appData, "Autodesk", "Revit", "Addins", "2024", "RIR_PluginManager");

        public static void Enter(string appData)
        {
            AppData = Path.GetFullPath(appData);
            Environment.AppData = AppData;
            // Без этих проверок тест мог бы тронуть настоящие плагины
            var real = System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData);
            if (AppData.StartsWith(real, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Sandbox is inside the real %APPDATA%");
            if (!string.Equals(PluginStore.DataDir, DataDirIn(AppData), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Data folder is outside the sandbox: " + PluginStore.DataDir);
            foreach (var p in PluginStore.Roots(8).Select(r => r.path).Concat(new[] { PluginStore.UserObjectsDir, DisabledJournal.Dir, ObjectBindings.FilePath, PluginStore.LogsDir }))
                if (!p.StartsWith(AppData, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Path is outside the sandbox: " + p);
            PluginStore.RevitVersion = "2024";
            DisabledJournal.RevitVersion = "2024";
        }

        public static string Lib(params string[] parts) => Path.Combine(new[] { Libraries }.Concat(parts).ToArray());
        public static string Pkg(params string[] parts) => Path.Combine(new[] { Packages }.Concat(parts).ToArray());
        public static string Obj(params string[] parts) => Path.Combine(new[] { UserObjects }.Concat(parts).ToArray());

        public static void Text(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        public static string Md5(string path)
        {
            using (var md5 = MD5.Create()) return BitConverter.ToString(md5.ComputeHash(File.ReadAllBytes(path)));
        }

        public static List<string> OffFiles() =>
            Directory.GetFiles(AppData, "*.off", SearchOption.AllDirectories).Select(f => f.Substring(AppData.Length + 1)).ToList();

        public static string LogText() => File.ReadAllText(PluginStore.LogFile);

        public static int Count(string text, string part)
        {
            int n = 0;
            for (int i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal)) n++;
            return n;
        }
    }
}
