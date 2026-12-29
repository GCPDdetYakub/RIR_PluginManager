using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace RIR_PluginManager
{
    /// Сведения о текущем сеансе: рантайм процесса Revit и версия Rhino, с которой работает Rhino.Inside.
    public static class Session
    {
        /// Revit 2021–2024 работают на .NET Framework 4.8; Revit 2025.5+ — на .NET 10.
        public static bool IsNetFramework { get; } =
            RuntimeInformation.FrameworkDescription.StartsWith(".NET Framework", StringComparison.OrdinalIgnoreCase);

        /// Основной номер версии рантайма: 4 для .NET Framework, 8/10/... для .NET.
        public static int RuntimeMajor { get; } = IsNetFramework ? 4 : Environment.Version.Major;

        public static string RuntimeText => RuntimeInformation.FrameworkDescription.Trim();

        /// Короткое имя рантайма для шапки окна: ".NET FX 4.8", ".NET 8", ".NET 10".
        public static string RuntimeShort => IsNetFramework ? ".NET FX 4.8" : ".NET " + Environment.Version.Major;

        /// Группа версий: A — .NET Framework, B — .NET 8, C — .NET 10 и новее.
        public static char Group => IsNetFramework ? 'A' : RuntimeMajor >= 10 ? 'C' : 'B';

        static int _rhino;
        static string _rhinoVersion;        // "8.36" — для шапки окна
        static string _rhinoSource;
        static string _rhinoProduct;        // ProductName из Rhino.exe ("Rhino 8") — имя панели Rhino.Inside
        static bool _exact;                 // версия взята из загруженного RhinoCommon
        static DateTime _detectedUtc = DateTime.MinValue;   // определение без RhinoCommon повторяется не чаще раза в 2 с:
                                                            // Rhino.Inside может записать свои данные позже нашего запуска

        /// Основной номер версии Rhino (7, 8, 9...). 0 — определить не удалось.
        public static int RhinoMajor { get { Detect(); return _rhino; } }

        /// Версия Rhino для путей и имени профиля: если определить не удалось, считается Rhino 8.
        public static int RhinoMajorOrDefault => RhinoMajor > 0 ? RhinoMajor : 8;

        /// Версия Rhino для показа ("8.36"), "?" — не определена.
        public static string RhinoVersionText { get { Detect(); return _rhinoVersion ?? (_rhino > 0 ? _rhino.ToString() : "?"); } }

        /// Откуда взята версия Rhino (для лога).
        public static string RhinoSource { get { Detect(); return _rhinoSource ?? L.T("не определена", "not detected"); } }

        /// ProductName найденного Rhino (для имени панели Rhino.Inside), null — неизвестно.
        public static string RhinoProductName { get { Detect(); return _rhinoProduct; } }

        /// Версия Rhino точно известна: Rhino уже запущен в этом сеансе Revit.
        public static bool RhinoExact { get { Detect(); return _exact; } }

        /// Вызывается при загрузке RhinoCommon: это точное значение.
        public static void SetRhinoFromRhinoCommon(Version v)
        {
            if (v == null || v.Major <= 0) return;
            _rhino = v.Major;
            _exact = true;
            _rhinoSource = "RhinoCommon " + v;
            // RhinoCommon 8.36.25xxx.xxxxx → "8.36"
            _rhinoVersion = v.Major + "." + v.Minor;
            if (_rhinoProduct == null)
            {
                var info = FindInstall(v.Major);
                _rhinoProduct = info?.product;
            }
        }

        /// Порядок источников (по правилам Rhino.Inside, только внешние договорённости):
        /// 1) загруженный RhinoCommon — точно;
        /// 2) переменная процесса RhinoInside_CurrentKey — Rhino.Inside записывает её при запуске Revit;
        /// 3) HKCU\Software\McNeel\Rhino.Inside\Revit\&lt;год&gt;\RhinoKey — Rhino по умолчанию, выбранный пользователем;
        /// 4) установленные Rhino, подходящие этому рантайму (как Distribution.cs): если подходит ровно один;
        /// 5) папка R7/R8/R9 сборки Rhino.Inside.
        static void Detect()
        {
            if (_exact) return;

            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    var name = a.GetName();
                    if (string.Equals(name.Name, "RhinoCommon", StringComparison.OrdinalIgnoreCase))
                    {
                        SetRhinoFromRhinoCommon(name.Version);
                        return;
                    }
                }
                catch { }
            }

            if ((DateTime.UtcNow - _detectedUtc).TotalSeconds < 2) return;
            _detectedUtc = DateTime.UtcNow;
            _rhino = 0; _rhinoVersion = null; _rhinoSource = null; _rhinoProduct = null;

            try
            {
                // 2. Переменная процесса
                var current = Environment.GetEnvironmentVariable("RhinoInside_CurrentKey");
                if (FromKey(current, "RhinoInside_CurrentKey")) return;

                // 3. Rhino по умолчанию для Rhino.Inside этой версии Revit
                var year = PluginStore.RevitVersion;
                string def = null;
                try { def = Microsoft.Win32.Registry.GetValue($@"HKEY_CURRENT_USER\Software\McNeel\Rhino.Inside\Revit\{year}", "RhinoKey", null) as string; }
                catch { }
                if (FromKey(def, "RhinoKey")) return;

                // 4. Установленные Rhino, подходящие рантайму Revit
                var available = Candidates().Select(c => (c.major, c.minMinor, info: FindInstall(c.major)))
                                            .Where(c => c.info != null && c.info.Value.version.Minor >= c.minMinor)
                                            .ToList();
                if (available.Count == 1)
                {
                    Set(available[0].major, available[0].info, L.T("установлен один подходящий Rhino", "one suitable Rhino installed"));
                    return;
                }
                if (available.Count > 1)
                    _rhinoSource = L.T("не определена: установлено несколько подходящих Rhino (", "not detected: several suitable Rhino versions installed (") +
                                   string.Join(", ", available.Select(c => c.major)) + L.T("), Rhino.Inside спросит при запуске", "), Rhino.Inside will ask at start");
            }
            catch (Exception ex) { _rhinoSource = L.T("ошибка определения: ", "detection error: ") + ex.Message; }

            // 5. Папка Rhino.Inside R7/R8/R9
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    if (a.IsDynamic) continue;
                    var n = a.GetName().Name;
                    if (n == null || !n.StartsWith("RhinoInside.Revit", StringComparison.OrdinalIgnoreCase)) continue;
                    int major = MajorFromPath(a.Location);
                    if (major > 0)          // и когда установлено несколько подходящих Rhino: папка показывает выбор Rhino.Inside
                    {
                        Set(major, FindInstall(major), L.T("папка Rhino.Inside R", "Rhino.Inside folder R") + major);
                        return;
                    }
                }
                catch { }
            }
        }

        /// Значение ключа вида "HKEY_LOCAL_MACHINE\SOFTWARE\McNeel\Rhinoceros\8.0": основной номер — из последней части.
        static bool FromKey(string key, string source)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;
            var last = key.TrimEnd('\\').Split('\\').LastOrDefault() ?? "";
            var digits = new string(last.TakeWhile(ch => char.IsDigit(ch)).ToArray());
            if (!int.TryParse(digits, out int major) || major < 5 || major > 20) return false;
            Set(major, FindInstall(major, key), source + " = " + key);
            return true;
        }

        static void Set(int major, (Version version, string product)? info, string source)
        {
            _rhino = major;
            _rhinoSource = source;
            _rhinoVersion = info != null && info.Value.version.Major == major
                ? info.Value.version.Major + "." + info.Value.version.Minor
                : major.ToString();
            _rhinoProduct = info?.product;
        }

        /// Версии Rhino, которые Rhino.Inside может запустить в этом рантайме (как Distribution.Distributions):
        /// .NET 10 → 9 и 8 (8.32+); .NET 8 → 8; .NET Framework → 8 и 7.
        static IEnumerable<(int major, int minMinor)> Candidates()
        {
            if (IsNetFramework) { yield return (8, 0); yield return (7, 0); }
            else if (RuntimeMajor >= 10) { yield return (9, 0); yield return (8, 32); }
            else if (RuntimeMajor >= 8) yield return (8, 0);
        }

        /// Установленный Rhino: версия и ProductName из Rhino.exe по ключу реестра ...\Rhinoceros\N.0\Install, значение Path.
        static (Version version, string product)? FindInstall(int major, string registryKey = null)
        {
            try
            {
                var key = registryKey;
                if (string.IsNullOrEmpty(key) || key.IndexOf("Rhinoceros", StringComparison.OrdinalIgnoreCase) < 0)
                    key = $@"HKEY_LOCAL_MACHINE\SOFTWARE\McNeel\Rhinoceros\{major}.0";
                var path = Microsoft.Win32.Registry.GetValue(key.TrimEnd('\\') + @"\Install", "Path", null) as string;
                if (string.IsNullOrEmpty(path)) return null;
                var exe = Path.Combine(path, "Rhino.exe");
                if (!File.Exists(exe)) return null;
                var fvi = FileVersionInfo.GetVersionInfo(exe);
                return (new Version(fvi.FileMajorPart, fvi.FileMinorPart, Math.Max(0, fvi.FileBuildPart)), fvi.ProductName);
            }
            catch { return null; }
        }

        /// Ищет в пути папку вида R7, R8, R9.
        static int MajorFromPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return 0;
            var dir = Path.GetDirectoryName(path);
            while (!string.IsNullOrEmpty(dir))
            {
                var seg = Path.GetFileName(dir);
                if (seg != null && seg.Length >= 2 && (seg[0] == 'R' || seg[0] == 'r') &&
                    int.TryParse(seg.Substring(1), out int n) && n >= 5 && n <= 20)
                    return n;
                dir = Path.GetDirectoryName(dir);
            }
            return 0;
        }

        /// Строка вида "Revit 2027 · Rhino 8.36 · .NET 10.0.12".
        public static string Describe() =>
            $"Revit {PluginStore.RevitSubVersion} · Rhino {RhinoVersionText} · {RuntimeText}";

        /// Строка версий для шапки окна: "REVIT 2027.3|.NET 10 → RHINO 8.36|.NET 10".
        /// Rhino внутри Revit работает в процессе Revit, поэтому его рантайм — рантайм Revit.
        public static string HeaderLine() =>
            $"REVIT {PluginStore.RevitSubVersion}|{RuntimeShort} → RHINO {RhinoVersionText}|{RuntimeShort}".ToUpperInvariant();
    }
}
