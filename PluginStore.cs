using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RIR_PluginManager
{
    public sealed class PluginGroup
    {
        public string Key { get; init; }      // "Источник|ИмяПапки", хранится в профиле
        public string Name { get; init; }
        public string Source { get; init; }
        public string Folder { get; init; }                        // папка плагина (null, если это одиночный файл в корне)
        public bool ReadOnly { get; init; }                        // папка чужая (настройки Grasshopper): только проверка, не отключается
        public string VersionFolder { get; init; }                 // пакеты: папка активной версии (packages\N.0\<пакет>\<версия>), иначе null
        public List<string> Files { get; } = new List<string>();   // сборки плагина .gha, .ghpy — исходные пути (без .off)
        public int DisabledFiles { get; set; }                    // сколько из них сейчас переименовано в .off
        public string DisabledElsewhere { get; set; }             // отключён другим работающим Revit ("Revit 2027"), иначе null

        // Пользовательские объекты плагина (.ghuser): в папке активной версии пакета или в UserObjects.
        // .ghuser из Libraries и дополнительных папок Grasshopper не грузит — они не объекты.
        // Не проверяются и не участвуют в маркере падения.
        // ObjectFiles / DisabledObjectFiles — все объекты плагина вместе; ObjectSets — они же по наборам (подстрокам):
        // у каждого набора свой ключ в objects_off= (у объектов пакета — ключ пакета, у папки UserObjects —
        // UserObjects|<папка>), поэтому привязка меняет только показ, а не профили.
        public List<string> ObjectFiles { get; } = new List<string>();
        public int DisabledObjectFiles { get; set; }
        public string ObjectsSource { get; set; }                 // "UserObjects" или источник плагина
        public string ObjectsFolder { get; set; }                 // папка объектов (несколько папок UserObjects — сама UserObjects)
        public bool HasObjects => ObjectFiles.Count > 0;
        public List<ObjectSet> ObjectSets { get; } = new List<ObjectSet>();

        /// Набор объектов с ключом key (создаётся при первом обращении).
        internal ObjectSet SetFor(string key, string name, string source, string folder, ObjectBinding binding)
        {
            var set = ObjectSets.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
            if (set == null)
            {
                set = new ObjectSet { Key = key, Name = name, Source = source, Folder = folder, Binding = binding };
                ObjectSets.Add(set);
            }
            return set;
        }

        internal void AddObject(ObjectSet set, string file, bool disabled)
        {
            set.Files.Add(file);
            ObjectFiles.Add(file);
            if (disabled) { set.Disabled++; DisabledObjectFiles++; }
            ObjectsSource ??= set.Source;
            if (set.Folder != null)
            {
                if (ObjectsFolder == null) ObjectsFolder = set.Folder;
                else if (!string.Equals(ObjectsFolder, set.Folder, StringComparison.OrdinalIgnoreCase) && set.Source == PluginStore.UserObjectsLabel)
                    ObjectsFolder = PluginStore.UserObjectsDir;
            }
        }
    }

    /// Как набор объектов попал к плагину.
    public enum ObjectBinding { Own, FolderName, Tab, Manual }

    /// Набор пользовательских объектов плагина (подстрока «Объекты · …»).
    public sealed class ObjectSet
    {
        public string Key;                     // ключ в objects_off=
        public string Name;                    // имя папки UserObjects, вкладка (корень UserObjects) или имя плагина (свои)
        public string Source;                  // Packages / UserObjects
        public string Folder;                  // папка набора или null
        public ObjectBinding Binding;
        public string Tab;                     // вкладка, по которой привязан (Binding = Tab)
        public List<string> Files = new List<string>();
        public int Disabled;
    }

    public sealed class Profile
    {
        public bool IconFix = true;            // восстанавливать ресурсы старых плагинов без BinaryFormatter
        public bool PreloadShared = true;      // заранее загружать новейшие версии общих библиотек плагинов
        public HashSet<string> PreloadExclude = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Плагины с выключенными пользовательскими объектами (.ghuser). Не зависит от Disabled:
        // disabled= — сборки, objects_off= — объекты (решение 9 ноября: допустимы все четыре сочетания).
        // В профиле без строки objects_off= (до 1.21.0) объекты следуют за сборками.
        public HashSet<string> ObjectsOff = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string Name;                    // имя профиля (файл profiles\rhinoN\Имя.txt)
        // активные профили по версиям Rhino: "profile_rhino8" -> "Имя" (хранится в настройках)
        public Dictionary<string, string> ActiveProfiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public static class PluginStore
    {
        public const string OffSuffix = ".off";
        static readonly string[] Extensions = { ".gha", ".ghpy" };            // сборки плагина
        public const string ObjectExtension = ".ghuser";                      // пользовательские объекты
        public const string UserObjectsLabel = "UserObjects";

        // Стандартные библиотеки компонентов GH: если они загружены, Grasshopper уже стартовал.
        static readonly string[] GhCoreLibs = { "MathComponents", "CurveComponents", "SurfaceComponents", "VectorComponents" };

        static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        // Данные хранятся рядом с DLL: %APPDATA%\Autodesk\Revit\Addins\2027\RIR_PluginManager
        public static string DataDir => Path.GetDirectoryName(typeof(PluginStore).Assembly.Location);
        static string LegacyDir => Path.Combine(AppData, "RirPluginManager");   // версии 1.0–1.2
        /// Версия запущенного Revit ("2021" ... "2027"), задаётся при старте надстройки.
        public static string RevitVersion { get; set; } = "unknown";
        /// Полная версия Revit для показа ("2027.3"); если неизвестна — год.
        public static string RevitSubVersion { get => string.IsNullOrEmpty(_revitSub) ? RevitVersion : _revitSub; set => _revitSub = value; }
        static string _revitSub;
        // Настройки надстройки — общие для версии Revit; профили — в папке profiles (см. «Профили»)
        static string SettingsName => $"settings-revit{RevitVersion}.txt";
        static string SettingsPath => Path.Combine(DataDir, SettingsName);
        static string FoldersPath => Path.Combine(DataDir, "folders.txt");
        public static string LogsDir => Path.Combine(DataDir, "logs");
        const int MaxSessionLogs = 5;                        // хранятся логи только последних запусков Revit

        /// Есть ли файлы, отключённые этим процессом Revit (единый журнал, см. DisabledJournal).
        public static bool HasDisabledFiles => DisabledJournal.HasOwnEntries;

        // ---------- Где искать плагины ----------

        internal static IEnumerable<(string label, string path)> Roots() => Roots(Session.RhinoMajorOrDefault);

        internal static IEnumerable<(string label, string path)> Roots(int rhino)
        {
            yield return ("Libraries", Path.Combine(AppData, "Grasshopper", "Libraries"));
            // Пакеты Package Manager — своя папка у каждой версии Rhino (7.0, 8.0, 9.0)
            yield return ("Packages", Path.Combine(AppData, "McNeel", "Rhinoceros", "packages", rhino + ".0"));

            var seen = new List<string>
            {
                FullDir(Path.Combine(AppData, "Grasshopper", "Libraries")),
                FullDir(Path.Combine(AppData, "McNeel", "Rhinoceros", "packages", rhino + ".0"))
            };

            // Дополнительные папки, по одной на строку (ручной список Plugin Manager; отключаются, как Libraries)
            if (File.Exists(FoldersPath))
            {
                foreach (var raw in File.ReadAllLines(FoldersPath))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    var path = Environment.ExpandEnvironmentVariables(line);
                    seen.Add(FullDir(path));
                    yield return ("Extra:" + Path.GetFileName(path.TrimEnd('\\', '/')), path);
                }
            }

            // Папки из настроек Grasshopper (GrasshopperDeveloperSettings → Library folders): папка чужая —
            // только проверка, не отключается. Папка, которая уже есть выше (или внутри такой), не повторяется:
            // папка из folders.txt остаётся папкой folders.txt.
            foreach (var path in GrasshopperSettingsFolders())
            {
                var full = FullDir(path);
                if (full == null || seen.Any(r => r != null && full.StartsWith(r, StringComparison.OrdinalIgnoreCase))) continue;
                seen.Add(full);
                yield return (SettingsLabel + ":" + Path.GetFileName(path.TrimEnd('\\', '/')), path);
            }
        }

        /// Источник папок из настроек Grasshopper.
        public const string SettingsLabel = "Settings";
        public static bool IsSettingsLabel(string label) => label != null && label.StartsWith(SettingsLabel + ":", StringComparison.Ordinal);

        /// Полный путь папки с разделителем в конце (для сравнения «та же или внутри»); null — путь неверный.
        static string FullDir(string path)
        {
            try { return Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar; }
            catch { return null; }
        }

        // ---------- Папки из настроек Grasshopper ----------

        static string GrasshopperKernelXml => Path.Combine(AppData, "Grasshopper", "grasshopper_kernel.xml");
        static (DateTime time, long length, List<string> folders) _kernelFolders;
        static readonly HashSet<string> _kernelWarned = new HashSet<string>(StringComparer.Ordinal);

        /// Список Assemblies:Folders из %APPDATA%\Grasshopper\grasshopper_kernel.xml (только чтение).
        /// Не разобрать — строка в лог (один раз за сеанс), пустой список.
        internal static List<string> GrasshopperSettingsFolders()
        {
            var empty = new List<string>();
            try
            {
                var fi = new FileInfo(GrasshopperKernelXml);
                if (!fi.Exists) return empty;
                var cached = _kernelFolders;
                if (cached.folders != null && cached.time == fi.LastWriteTimeUtc && cached.length == fi.Length) return cached.folders;

                string value = null;
                var doc = new System.Xml.XmlDocument { XmlResolver = null };
                using (var fs = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var xr = System.Xml.XmlReader.Create(fs, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null }))
                    doc.Load(xr);
                // Элемент, у которого какой-либо атрибут равен «Assemblies:Folders»: значение — его текст
                foreach (System.Xml.XmlElement e in doc.GetElementsByTagName("*"))
                {
                    if (e.Attributes.Cast<System.Xml.XmlAttribute>().Any(a => string.Equals(a.Value, "Assemblies:Folders", StringComparison.OrdinalIgnoreCase)))
                    {
                        value = e.InnerText;
                        break;
                    }
                }
                var folders = SplitFolderList(value);
                var missing = folders.Where(f => !Directory.Exists(f)).ToList();
                if (missing.Count > 0)
                    lock (_kernelWarned)
                        if (_kernelWarned.Add("missing|" + string.Join("|", missing)))
                            Log(L.T("Настройки Grasshopper (Assemblies:Folders): папки нет — ", "Grasshopper settings (Assemblies:Folders): folder not found — ") + string.Join("; ", missing));
                if (folders.Count > 0)
                    lock (_kernelWarned)
                        if (_kernelWarned.Add("found|" + string.Join("|", folders)))
                            Log(L.T("Настройки Grasshopper (Assemblies:Folders): ", "Grasshopper settings (Assemblies:Folders): ") + string.Join("; ", folders));
                folders = folders.Where(Directory.Exists).ToList();
                _kernelFolders = (fi.LastWriteTimeUtc, fi.Length, folders);
                return folders;
            }
            catch (Exception ex)
            {
                lock (_kernelWarned)
                    if (_kernelWarned.Add("error|" + ex.Message))
                        Log(L.T("Настройки Grasshopper (grasshopper_kernel.xml) не разобраны: ", "Grasshopper settings (grasshopper_kernel.xml) could not be parsed: ") + ex.Message);
                return empty;
            }
        }

        /// Значение Assemblies:Folders → папки. Разделитель ещё не подтверждён на реальном файле, поэтому:
        /// всегда делим по символам, которых не бывает в путях Windows (перевод строки, «|», «"», «<», «>», «?», «*»);
        /// «;» и «,» бывают в именах папок — по ним делим, только если каждая часть — полный путь (C:\…, \\server\…).
        internal static List<string> SplitFolderList(string value)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(value)) return result;
            foreach (var piece in value.Split(new[] { '\r', '\n', '|', '"', '<', '>', '?', '*' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = piece.Trim();
                if (p.Length == 0) continue;
                List<string> parts = null;
                foreach (var sep in new[] { ';', ',' })
                {
                    var split = p.Split(new[] { sep }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                    if (split.Count > 1 && split.All(LooksRooted)) { parts = split; break; }
                }
                foreach (var x in parts ?? new List<string> { p })
                {
                    var path = Environment.ExpandEnvironmentVariables(x);
                    if (LooksRooted(path) && !result.Contains(path, StringComparer.OrdinalIgnoreCase)) result.Add(path);
                }
            }
            return result;
        }

        static bool LooksRooted(string p) =>
            (p.Length >= 3 && char.IsLetter(p[0]) && p[1] == ':' && (p[2] == '\\' || p[2] == '/')) || p.StartsWith(@"\\") || p.StartsWith("%") || p.StartsWith("/");

        public static List<PluginGroup> Scan() => Scan(Session.RhinoMajorOrDefault);

        /// Плагины в папках указанной версии Rhino (например, версии Rhino упавшего запуска).
        public static List<PluginGroup> Scan(int rhino)
        {
            var groups = new Dictionary<string, PluginGroup>(StringComparer.OrdinalIgnoreCase);
            // Файлы, которые отключила надстройка (этот или другой процесс Revit, по единому журналу):
            // их тоже показываем как отключённые. Чужие *.off (переименованные вручную) не трогаем и не показываем.
            var tracked = DisabledJournal.ReadAll(out _);
            var activeVersions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (label, root) in Roots(rhino))
            {
                if (!Directory.Exists(root)) continue;

                List<string> files;
                try { files = FileUtil.EnumerateFiles(root, "*"); }
                catch (Exception ex) { Log($"Scan {root}: {ex.Message}"); continue; }

                foreach (var file in files)
                {
                    if (!TrackedOrPlain(file, tracked, out var f, out bool disabled)) continue;

                    // Группа = первая папка внутри корня (для пакетов это имя пакета)
                    var rel = FileUtil.RelativePath(root, f);
                    var first = rel.Split(Path.DirectorySeparatorChar)[0];
                    bool rootFile = first == rel;
                    bool isObject = IsObjectFile(f);
                    // .ghuser Grasshopper грузит только из UserObjects и из папок пакетов; в Libraries и дополнительных
                    // папках (рядом с .gha, в корне, во вложенных папках) они не загружаются — не объекты, не трогаем.
                    if (isObject && label != "Packages") continue;

                    // Пакет: Rhino грузит только активную версию (packages\N.0\<пакет>\<версия>\..., версия — в manifest.txt);
                    // файлы других версий и вне папок версий не учитываются.
                    string versionDir = null;
                    if (label == "Packages")
                    {
                        if (!InActivePackageVersion(root, rel, activeVersions, out versionDir)) continue;
                    }
                    var seg = rootFile ? Path.GetFileNameWithoutExtension(first) : first;

                    var key = label + "|" + seg;
                    if (!groups.TryGetValue(key, out var g))
                    {
                        bool settings = IsSettingsLabel(label);
                        g = new PluginGroup { Key = key, Name = seg, Source = settings ? SettingsLabel : label, ReadOnly = settings,
                                              Folder = rootFile ? null : Path.Combine(root, first), VersionFolder = versionDir };
                        groups[key] = g;
                    }
                    if (isObject)
                    {
                        g.AddObject(g.SetFor(g.Key, g.Name, label, null, ObjectBinding.Own), f, disabled);
                        continue;
                    }
                    g.Files.Add(f);
                    if (disabled)
                    {
                        g.DisabledFiles++;
                        // Отключён только другим работающим Revit — показать, каким
                        var owners = tracked[f];
                        if (!owners.Any(o => o.Own))
                        {
                            var others = owners.Where(o => o.Alive).Select(o => "Revit " + o.Entry.Revit).Distinct().ToList();
                            if (others.Count > 0) g.DisabledElsewhere = string.Join(", ", others);
                        }
                    }
                }
            }

            // UserObjects: каждая подпапка — свой набор объектов (ключ UserObjects|<папка>), .ghuser в корне —
            // по вкладке Grasshopper, записанной в файле (ключ UserObjects|:<вкладка>; без вкладки — «UserObjects без плагина»).
            // Сначала это отдельные пункты; затем BindObjects привязывает их к плагинам (вручную, по имени папки, по вкладке).
            var userObjects = UserObjectsDir;
            if (Directory.Exists(userObjects))
            {
                string[] subdirs;
                try { subdirs = Directory.GetDirectories(userObjects); }
                catch (Exception ex) { Log($"Scan {userObjects}: {ex.Message}"); subdirs = new string[0]; }
                foreach (var dir in subdirs)
                {
                    var name = Path.GetFileName(dir);
                    var objects = ObjectFilesIn(dir, tracked);
                    if (objects.Count == 0) continue;
                    var g = new PluginGroup { Key = UserObjectsLabel + "|" + name, Name = name, Source = UserObjectsLabel, Folder = dir };
                    var set = g.SetFor(g.Key, name, UserObjectsLabel, dir, ObjectBinding.Own);
                    foreach (var (f, disabled) in objects) g.AddObject(set, f, disabled);
                    groups[g.Key] = g;
                }

                List<string> rootFiles;
                try { rootFiles = Directory.GetFiles(userObjects).ToList(); }
                catch { rootFiles = new List<string>(); }
                foreach (var file in rootFiles)
                {
                    if (!TrackedOrPlain(file, tracked, out var f, out bool disabled) || !IsObjectFile(f)) continue;
                    var category = PluginNames.GhUserCategory(f) ?? "";
                    var key = UserObjectsLabel + "|:" + category;
                    if (!groups.TryGetValue(key, out var g))
                    {
                        g = new PluginGroup { Key = key, Name = category, Source = UserObjectsLabel };
                        groups[key] = g;
                    }
                    g.AddObject(g.SetFor(key, category, UserObjectsLabel, userObjects, ObjectBinding.Own), f, disabled);
                }
            }
            BindObjects(groups);

            return groups.Values.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static readonly HashSet<string> _tabWarned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// Пункты из одних объектов UserObjects привязываются к плагину (становятся его подстрокой «Объекты · …»):
        /// 1) вручную (ObjectBindings — выбор пользователя, имеет приоритет; «отвязан» — остаётся отдельным пунктом);
        /// 2) по имени папки: UserObjects\X ↔ Libraries\X (задача 2);
        /// 3) по вкладке Grasshopper: вкладка большинства .ghuser совпала с вкладкой компонентов ровно одного плагина
        ///    (из IL его .gha, PluginNames.ComponentTabs); у нескольких — отдельный пункт и строка в лог.
        /// Ключи наборов при этом не меняются (UserObjects|…): профили работают как раньше.
        static void BindObjects(Dictionary<string, PluginGroup> groups)
        {
            var objectGroups = groups.Values.Where(g => g.Source == UserObjectsLabel && g.Files.Count == 0 && g.HasObjects).ToList();
            ObjectBindings.Prune(objectGroups.Select(g => g.Key));
            if (objectGroups.Count == 0) return;
            // Кандидаты — плагины со сборками, которые надстройка может отключать
            var candidates = groups.Values.Where(g => g.Source != UserObjectsLabel && !g.ReadOnly && g.Files.Count > 0).ToList();
            if (candidates.Count == 0) return;
            var manual = ObjectBindings.Read();

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var tabsOf = new Dictionary<PluginGroup, HashSet<string>>();
            HashSet<string> Tabs(PluginGroup g)
            {
                if (tabsOf.TryGetValue(g, out var t)) return t;
                t = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in g.Files.Where(f => f.EndsWith(".gha", StringComparison.OrdinalIgnoreCase) && !PluginChecker.IsInactiveTargetFolder(f)))
                    t.UnionWith(PluginNames.ComponentTabs(f));
                return tabsOf[g] = t;
            }

            int byTab = 0;
            foreach (var og in objectGroups)
            {
                bool root = og.Key.StartsWith(UserObjectsLabel + "|:", StringComparison.Ordinal);
                PluginGroup target = null;
                var binding = ObjectBinding.Manual;
                string tab = null;

                if (manual.TryGetValue(og.Key, out var chosen))
                {
                    if (chosen.Length == 0) continue;                                  // отвязан пользователем
                    target = candidates.FirstOrDefault(c => string.Equals(c.Key, chosen, StringComparison.OrdinalIgnoreCase));
                }
                if (target == null && !root)
                {
                    target = candidates.FirstOrDefault(c => c.Source == "Libraries" && c.Folder != null &&
                                                            string.Equals(Path.GetFileName(c.Folder), og.Name, StringComparison.OrdinalIgnoreCase));
                    binding = ObjectBinding.FolderName;
                }
                if (target == null)
                {
                    binding = ObjectBinding.Tab;
                    tab = root ? og.Name : PluginNames.MajorityCategory(og.ObjectFiles);
                    if (string.IsNullOrWhiteSpace(tab)) continue;
                    tab = tab.Trim();
                    var matches = candidates.Where(c => c.Files.Any(f => f.EndsWith(".gha", StringComparison.OrdinalIgnoreCase)) && Tabs(c).Contains(tab)).ToList();
                    if (matches.Count == 0) continue;
                    if (matches.Count > 1)
                    {
                        lock (_tabWarned)
                            if (_tabWarned.Add(og.Key + "|" + string.Join("|", matches.Select(m => m.Key))))
                                Log(L.T($"Объекты {og.Key}: вкладка «{tab}» есть у нескольких плагинов ({string.Join(", ", matches.Select(m => m.Key))}) — отдельный пункт",
                                        $"Objects {og.Key}: tab \"{tab}\" belongs to several plugins ({string.Join(", ", matches.Select(m => m.Key))}) — separate item"));
                        continue;
                    }
                    target = matches[0];
                    byTab++;
                }

                foreach (var src in og.ObjectSets)
                {
                    var set = target.SetFor(src.Key, src.Name, src.Source, src.Folder, binding);
                    set.Tab = tab;
                    for (int i = 0; i < src.Files.Count; i++) target.AddObject(set, src.Files[i], false);
                    set.Disabled += src.Disabled;
                    target.DisabledObjectFiles += src.Disabled;
                }
                groups.Remove(og.Key);
            }
            if (byTab > 0 || watch.ElapsedMilliseconds > 500)
                lock (_tabWarned)
                    if (_tabWarned.Add("summary|" + byTab + "|" + objectGroups.Count))
                        Log(L.T($"Привязка объектов по вкладке Grasshopper: привязано пунктов {byTab} из {objectGroups.Count}, {watch.ElapsedMilliseconds} мс",
                                $"User objects bound by Grasshopper tab: {byTab} of {objectGroups.Count} items, {watch.ElapsedMilliseconds} ms"));
        }

        /// .ghuser в папке со вложенными (исходные имена; отключённые надстройкой — тоже).
        static List<(string file, bool disabled)> ObjectFilesIn(string dir, Dictionary<string, List<DisabledJournal.Owner>> tracked)
        {
            var result = new List<(string, bool)>();
            List<string> files;
            try { files = FileUtil.EnumerateFiles(dir, "*"); }
            catch (Exception ex) { Log($"Scan {dir}: {ex.Message}"); return result; }
            foreach (var file in files)
                if (TrackedOrPlain(file, tracked, out var f, out bool disabled) && IsObjectFile(f)) result.Add((f, disabled));
            return result;
        }

        // ---------- Пакеты: активная версия ----------

        static readonly HashSet<string> _packageWarned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// Файл (путь относительно корня packages\N.0) лежит в папке активной версии своего пакета:
        /// <пакет>\<версия>\... (во всех подпапках сред net48 / net7.0 / ...). cache: пакет → активная версия.
        static bool InActivePackageVersion(string root, string rel, Dictionary<string, string> cache, out string versionDir)
        {
            versionDir = null;
            var parts = rel.Split(Path.DirectorySeparatorChar);
            if (parts.Length < 3) return false;                       // файл вне папок версий
            if (!cache.TryGetValue(parts[0], out var active))
                cache[parts[0]] = active = ActivePackageVersion(Path.Combine(root, parts[0]));
            if (active == null || !string.Equals(parts[1], active, StringComparison.OrdinalIgnoreCase)) return false;
            versionDir = Path.Combine(root, parts[0], active);
            return true;
        }

        /// Имя папки активной версии пакета packages\N.0\<пакет>. Его записывает менеджер пакетов Rhino
        /// в <пакет>\manifest.txt (одна строка: «40.2.6» → папка 40.2.6); остальные версии Rhino не грузит.
        /// Файла нет, он не читается или такой папки нет: одна папка версии — она; несколько — новейшая
        /// (предупреждение в лог один раз за сеанс). manifest.txt и manifest.yml только читаются, никогда не
        /// переименовываются: менеджер пакетов удаляет папки пакетов без манифеста.
        public static string ActivePackageVersion(string packageDir)
        {
            string[] dirs;
            try { dirs = Directory.GetDirectories(packageDir).Select(Path.GetFileName).ToArray(); }
            catch { return null; }
            if (dirs.Length == 0) return null;

            string problem;
            var manifest = Path.Combine(packageDir, "manifest.txt");
            try
            {
                if (!File.Exists(manifest)) problem = L.T("нет manifest.txt", "no manifest.txt");
                else
                {
                    string line;
                    using (var fs = new FileStream(manifest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var sr = new StreamReader(fs, detectEncodingFromByteOrderMarks: true))
                    {
                        do line = sr.ReadLine()?.Trim(); while (line != null && line.Length == 0);
                    }
                    var wanted = string.IsNullOrEmpty(line) ? null : Path.GetFileName(line.TrimEnd('\\', '/'));
                    var match = wanted == null ? null : dirs.FirstOrDefault(d => string.Equals(d, wanted, StringComparison.OrdinalIgnoreCase));
                    if (match != null) return match;
                    problem = wanted == null ? L.T("manifest.txt пустой", "manifest.txt is empty")
                                             : L.T($"в manifest.txt версия «{wanted}», такой папки нет", $"manifest.txt names version \"{wanted}\", no such folder");
                }
            }
            catch (Exception ex) { problem = L.T("manifest.txt не читается: ", "manifest.txt cannot be read: ") + ex.Message; }

            if (dirs.Length == 1) return dirs[0];
            var newest = dirs.OrderByDescending(d => d, VersionNameComparer.Instance).First();
            lock (_packageWarned)
                if (_packageWarned.Add(packageDir + "|" + problem + "|" + newest))
                    Log(L.T($"Пакет {Path.GetFileName(packageDir)}: {problem}; папок версий {dirs.Length}, учитывается новейшая — {newest}",
                            $"Package {Path.GetFileName(packageDir)}: {problem}; {dirs.Length} version folders, the newest is used — {newest}"));
            return newest;
        }

        /// Сравнение имён папок версий: «40.10.1» > «40.2.6»; числовые части — как числа, прочие — как текст.
        sealed class VersionNameComparer : IComparer<string>
        {
            public static readonly VersionNameComparer Instance = new VersionNameComparer();
            static readonly char[] Separators = { '.', '-', '_', '+', ' ' };
            public int Compare(string a, string b)
            {
                var x = (a ?? "").Split(Separators);
                var y = (b ?? "").Split(Separators);
                for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
                {
                    if (i >= x.Length) return -1;
                    if (i >= y.Length) return 1;
                    bool nx = long.TryParse(x[i], out var vx), ny = long.TryParse(y[i], out var vy);
                    int c = nx && ny ? vx.CompareTo(vy)
                          : nx ? 1 : ny ? -1                       // на одном месте число старше текста
                          : string.Compare(x[i], y[i], StringComparison.OrdinalIgnoreCase);
                    if (c != 0) return c;
                }
                return 0;
            }
        }

        /// Файлы манифестов пакетов: никогда не переименовываются и не изменяются (правило 2).
        public static bool IsProtectedFile(string path)
        {
            var name = Path.GetFileName(path ?? "");
            return name.Equals("manifest.txt", StringComparison.OrdinalIgnoreCase) || name.Equals("manifest.yml", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("manifest.txt.", StringComparison.OrdinalIgnoreCase) || name.StartsWith("manifest.yml.", StringComparison.OrdinalIgnoreCase);
        }

        /// Папка пользовательских объектов Grasshopper.
        public static string UserObjectsDir => Path.Combine(AppData, "Grasshopper", "UserObjects");

        /// Файл плагина (сборка или .ghuser) с исходным именем; для *.off — только отключённые надстройкой
        /// (по единому журналу), если исходного файла нет.
        static bool TrackedOrPlain(string file, Dictionary<string, List<DisabledJournal.Owner>> tracked, out string original, out bool disabled)
        {
            original = file;
            disabled = false;
            if (file.EndsWith(OffSuffix, StringComparison.OrdinalIgnoreCase))
            {
                var orig = file.Substring(0, file.Length - OffSuffix.Length);
                if (!IsManagedFile(orig) || !tracked.ContainsKey(orig) || File.Exists(orig)) return false;
                original = orig;
                disabled = true;
                return true;
            }
            return IsManagedFile(file);
        }

        /// Группа плагина (ключ профиля и имя), к которой относится файл; null — файл вне папок плагинов.
        /// Правило то же, что в Scan: группа — первая папка внутри корня или имя файла в корне.
        public static (string key, string name)? GroupOfFile(string path, int rhino)
        {
            if (string.IsNullOrEmpty(path)) return null;
            foreach (var (label, root) in Roots(rhino))
            {
                var full = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                if (!Path.GetFullPath(path).StartsWith(full, StringComparison.OrdinalIgnoreCase)) continue;
                var rel = FileUtil.RelativePath(root, path);
                var first = rel.Split(Path.DirectorySeparatorChar)[0];
                var seg = first == rel ? Path.GetFileNameWithoutExtension(first) : first;
                return (label + "|" + seg, seg);
            }
            return null;
        }

        /// Файл плагина (.gha, .ghpy) в папках плагинов, у которого такое имя сборки (для сборок, загруженных из памяти,
        /// у которых нет пути к файлу — режим Grasshopper «COFF»).
        public static string FindGhaByAssemblyName(string assemblyName, int rhino)
        {
            if (string.IsNullOrEmpty(assemblyName)) return null;
            return GhaByAssemblyName(rhino).TryGetValue(assemblyName, out var f) ? f : null;
        }

        /// Все файлы плагинов (.gha и .ghpy) в папках плагинов: имя сборки → путь (первый найденный).
        /// У пакетов — только активная версия (неактивные Rhino не грузит).
        public static Dictionary<string, string> GhaByAssemblyName(int rhino)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var activeVersions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (label, root) in Roots(rhino))
            {
                if (!Directory.Exists(root)) continue;
                var files = new List<string>();
                try { files.AddRange(FileUtil.EnumerateFiles(root, "*.gha")); } catch { }
                try { files.AddRange(FileUtil.EnumerateFiles(root, "*.ghpy")); } catch { }
                foreach (var f in files)
                {
                    if (label == "Packages" && !InActivePackageVersion(root, FileUtil.RelativePath(root, f), activeVersions, out _)) continue;
                    try
                    {
                        var name = System.Reflection.AssemblyName.GetAssemblyName(f).Name;
                        if (!string.IsNullOrEmpty(name) && !map.ContainsKey(name)) map[name] = f;
                    }
                    catch { }
                }
            }
            return map;
        }

        /// DLL, лежащие прямо в корне Libraries (общие зависимости нескольких плагинов).
        internal static List<string> RootLibraryDlls()
        {
            var list = new List<string>();
            foreach (var (label, root) in Roots())
            {
                if (label != "Libraries" || !Directory.Exists(root)) continue;
                try { list.AddRange(Directory.EnumerateFiles(root, "*.dll", SearchOption.TopDirectoryOnly)); }
                catch { }
            }
            return list;
        }

        static bool IsPluginFile(string f) =>
            Extensions.Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase));

        public static bool IsObjectFile(string f) => f.EndsWith(ObjectExtension, StringComparison.OrdinalIgnoreCase);

        /// Файлы, которые надстройка может отключать: сборки плагинов и пользовательские объекты.
        static bool IsManagedFile(string f) => IsPluginFile(f) || IsObjectFile(f);

        /// Файлы, которые нужно отключить по профилю: сборки (disabled=) и пользовательские объекты (objects_off=) — независимо.
        public static List<string> FilesToDisable(IEnumerable<PluginGroup> groups, Profile profile)
        {
            var files = new List<string>();
            foreach (var g in groups)
            {
                if (g.ReadOnly) continue;                    // папка из настроек Grasshopper: только проверка
                if (profile.Disabled.Contains(g.Key)) files.AddRange(g.Files);
                foreach (var set in g.ObjectSets)
                    if (profile.ObjectsOff.Contains(set.Key)) files.AddRange(set.Files);
            }
            return files;
        }

        // ---------- Отключение / восстановление ----------

        /// Возвращает свои ранее отключённые файлы, затем отключает группы из профиля.
        /// Запись в единый журнал делается до переименования (см. DisabledJournal).
        public static List<string> Apply(Profile profile, out int moved) => Apply(profile, null, true, out moved, out _);

        static readonly object _applyLock = new object();
        static string _appliedSignature;          // профиль, уже применённый в этом сеансе Revit (null — нет или файлы возвращены)

        /// То же, с подписью для лога (who: «Окно», «Grasshopper Профиль», «Запуск Rhino»). force = false: если этот же профиль
        /// (то же содержимое, та же версия Rhino) уже применён в этом сеансе и файлы с тех пор не возвращались,
        /// ничего не делается и в лог не пишется (skipped = true). Из окна — всегда (force = true).
        public static List<string> Apply(Profile profile, string who, bool force, out int moved, out bool skipped)
        {
            moved = 0;
            skipped = false;
            var signature = Session.RhinoMajorOrDefault + "|" + profile.Name + "|" +
                            string.Join(";", profile.Disabled.OrderBy(k => k, StringComparer.OrdinalIgnoreCase)) + "|" +
                            string.Join(";", profile.ObjectsOff.OrderBy(k => k, StringComparer.OrdinalIgnoreCase));
            lock (_applyLock)
            {
                if (!force && signature == _appliedSignature) { skipped = true; return new List<string>(); }

                var errors = DisabledJournal.RestoreOwn();
                if (profile.Disabled.Count > 0 || profile.ObjectsOff.Count > 0)
                {
                    var files = FilesToDisable(Scan(), profile);
                    moved = DisabledJournal.Disable(files, errors);
                }
                _appliedSignature = errors.Count == 0 ? signature : null;
                Log(who == null
                    ? L.T($"Apply: отключено файлов: {moved}, ошибок: {errors.Count}", $"Apply: files disabled: {moved}, errors: {errors.Count}")
                    : L.T($"{who}: профиль «{profile.Name}» применён, отключено файлов: {moved}, ошибок: {errors.Count}",
                          $"{who}: profile \"{profile.Name}\" applied, files disabled: {moved}, errors: {errors.Count}"));
                return errors;
            }
        }

        /// Возвращает имена файлам, которые отключил этот процесс Revit (после загрузки Grasshopper и при выходе).
        /// Файл, который ещё нужен другому работающему Revit, остаётся отключённым.
        public static List<string> RestoreOwn()
        {
            lock (_applyLock)
            {
                _appliedSignature = null;          // файлы возвращены — следующее применение выполняется заново
                return DisabledJournal.RestoreOwn();
            }
        }

        /// Вернуть имена своим файлам и записать в лог, каким путём (how). Вызывается с таймера маркера падения, из Idling и
        /// при закрытии Revit, в том числе одновременно: имена возвращает первый вызов, остальные ничего не делают.
        /// true — имена возвращены этим вызовом.
        public static bool RestoreNames(string how)
        {
            try
            {
                lock (_applyLock)
                {
                    if (!HasDisabledFiles) return false;
                    var errors = RestoreOwn();
                    bool done = !HasDisabledFiles;          // false — журнал занят другим процессом, повторит следующий вызов
                    Log(done ? L.T($"Файлам возвращены имена: {how} (ошибок: {errors.Count})", $"File names restored: {how} (errors: {errors.Count})")
                             : L.T($"Имена файлам не возвращены: {how}", $"File names not restored: {how}"));
                    foreach (var e in errors) Log("Restore: " + e);
                    return done;
                }
            }
            catch (Exception ex)
            {
                Log("Restore error: " + ex.Message);
                return false;
            }
        }

        static int _closed;

        /// Закрытие Revit: вернуть имена и закончить сеанс маркера падения. Вызывается на ApplicationClosing и, запасным путём,
        /// из OnShutdown (с Rhino 8 до него очередь может не дойти). Повторный вызов делает только то, что не удалось в первый раз.
        public static void CloseSession(string how)
        {
            RestoreNames(how);
            CrashMarker.EndSession();
            if (System.Threading.Interlocked.Exchange(ref _closed, 1) == 0 && IconFix.Active)
                Log(IconFix.Summary() + L.T(" (за сессию)", " (per session)"));
        }

        /// Свои файлы и файлы завершившихся процессов Revit (кнопка «Вернуть все файлы»).
        /// Файлы, отключённые другим работающим Revit, не трогаются.
        public static List<string> RestoreAll()
        {
            var errors = RestoreOwn();
            errors.AddRange(DisabledJournal.RestoreOrphans());
            return errors;
        }

        /// При запуске Revit: перенос старых журналов renamed.txt (до 1.18) и возврат файлов,
        /// которые остались отключёнными после сбоя любой версии Revit.
        public static List<string> RecoverOnStartup()
        {
            try
            {
                DisabledJournal.RevitVersion = RevitVersion;
                DisabledJournal.ImportLegacy(new[] { Path.Combine(LegacyDir, "renamed.txt") }, Log);
            }
            catch (Exception ex) { Log(L.T("Перенос старых журналов: ", "Migrating old journals: ") + ex.Message); }
            var errors = DisabledJournal.RestoreOrphans();
            Log(L.T($"Единый журнал: {DisabledJournal.FilePath}; восстановление после сбоя, ошибок: {errors.Count}",
                     $"Shared journal: {DisabledJournal.FilePath}; recovery after a crash, errors: {errors.Count}"));
            return errors;
        }

        // ---------- Профили ----------
        // Настройки надстройки (settings-revitГГГГ.txt) — общие для версии Revit.
        // Профили — именованные списки отключённых плагинов, свои для каждой версии Rhino:
        //   profiles\rhino7\<имя>.txt, profiles\rhino8\<имя>.txt ...
        // Профиль по умолчанию для каждой версии Rhino записан в настройках (profile_rhino8=Имя).
        // Он применяется при любом запуске Rhino и кнопкой «Grasshopper Профиль».
        // Профиль, применённый в окне, действует только в этом сеансе Revit (SessionProfileName)
        // и профиль по умолчанию не меняет.

        /// Имя профиля, создаваемого по умолчанию (на языке интерфейса). Уже существующие профили не переименовываются.
        public static string DefaultProfileName => L.T("Основной", "Main");
        public const int MaxProfileNameLength = 60;
        public static string ProfilesRoot => Path.Combine(DataDir, "profiles");
        public static string ProfilesDir => ProfilesDirFor(DataDir, Session.RhinoMajorOrDefault);
        static string ProfilesDirFor(string dataDir, int rhino) => Path.Combine(dataDir, "profiles", "rhino" + rhino);
        static string ProfileFile(string name) => Path.Combine(ProfilesDir, name + ".txt");
        static string ActiveKey => "profile_rhino" + Session.RhinoMajorOrDefault;

        /// Профиль, применённый в окне в этом сеансе Revit (null — действует профиль по умолчанию).
        public static string SessionProfileName { get; private set; }

        /// Запомнить профиль, применённый в окне: до конца сеанса Revit применяется он, а не профиль по умолчанию.
        public static void UseSessionProfile(string name)
        {
            SessionProfileName = string.IsNullOrEmpty(name) ? null : name;
        }

        /// Настройки и профиль, который действует сейчас: применённый в окне в этом сеансе, иначе профиль по умолчанию.
        public static Profile LoadProfile()
        {
            EnsureProfileFiles();
            var p = ReadSettings();
            var all = ListProfiles();
            var session = SessionProfileName == null ? null
                : all.FirstOrDefault(n => string.Equals(n, SessionProfileName, StringComparison.OrdinalIgnoreCase));
            p.Name = session ?? ResolveActiveName(p, all);
            ReadProfileFile(ProfileFile(p.Name), p);
            return p;
        }

        /// Только настройки (без списка плагинов профиля).
        public static Profile LoadSettings()
        {
            EnsureProfileFiles();
            var p = ReadSettings();
            p.Name = ResolveActiveName(p, ListProfiles());
            return p;
        }

        /// Имя профиля по умолчанию для текущей версии Rhino.
        public static string DefaultProfileForRhino() => LoadSettings().Name;

        /// Сделать профиль профилем по умолчанию для текущей версии Rhino (пункт 01 в настройках).
        public static void SetDefaultProfile(string name)
        {
            var s = ReadSettings();
            s.ActiveProfiles[ActiveKey] = name;
            WriteSettings(s);
            Log(L.T($"Профиль по умолчанию для Rhino {Session.RhinoMajorOrDefault}: «{name}»", $"Default profile for Rhino {Session.RhinoMajorOrDefault}: \"{name}\""));
        }

        /// Сохранить настройки надстройки (IconFix, общие библиотеки). Профили по умолчанию других версий Rhino сохраняются.
        public static void SaveSettings(bool iconFix, bool preloadShared)
        {
            var s = ReadSettings();
            s.IconFix = iconFix;
            s.PreloadShared = preloadShared;
            WriteSettings(s);
        }

        /// Файл профиля, который действует сейчас (для маркера падения).
        public static string ActiveProfilePath() => ProfileFile(LoadProfile().Name);

        /// Добавить плагин в отключённые в указанном файле профиля (из сообщения о падении).
        public static void AddDisabledToProfileFile(string path, string key)
        {
            var p = new Profile();
            ReadProfileFile(path, p);
            // Как основной флажок: выключается весь плагин — сборки и пользовательские объекты
            bool changed = p.Disabled.Add(key) | p.ObjectsOff.Add(key);
            if (!changed) return;
            var dir = Path.GetFileName(Path.GetDirectoryName(path) ?? "");            // rhinoN
            int.TryParse(dir.StartsWith("rhino", StringComparison.OrdinalIgnoreCase) ? dir.Substring(5) : "", out var rhino);
            WriteDisabled(p.Disabled, p.ObjectsOff, path, Path.GetFileNameWithoutExtension(path), rhino);
            Log(L.T($"Плагин {key} отключён в профиле {Path.GetFileNameWithoutExtension(path)} (Rhino {rhino})",
                     $"Plugin {key} disabled in profile {Path.GetFileNameWithoutExtension(path)} (Rhino {rhino})"));
        }

        /// Имена профилей текущей версии Rhino (по алфавиту).
        public static List<string> ListProfiles()
        {
            var list = new List<string>();
            try
            {
                if (Directory.Exists(ProfilesDir))
                    list.AddRange(Directory.GetFiles(ProfilesDir, "*.txt").Select(f => Path.GetFileNameWithoutExtension(f)));
            }
            catch (Exception ex) { Log("ListProfiles: " + ex.Message); }
            return list.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// Отключённые плагины и плагины с выключенными объектами указанного профиля.
        public static Profile LoadProfileByName(string name)
        {
            var p = new Profile { Name = name };
            ReadProfileFile(ProfileFile(name), p);
            return p;
        }

        /// Записывает списки профиля (профиль по умолчанию не меняется).
        public static void SaveDisabled(string name, IEnumerable<string> disabled, IEnumerable<string> objectsOff)
        {
            Directory.CreateDirectory(ProfilesDir);
            WriteDisabled(disabled, objectsOff, ProfileFile(name), name, Session.RhinoMajorOrDefault);
        }

        /// Проверка имени нового профиля. null — имя подходит, иначе текст ошибки.
        public static string ValidateProfileName(string name, string renaming = null)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) return L.T("Введите имя профиля.", "Enter a profile name.");
            if (name.Length > MaxProfileNameLength) return L.T($"Имя длиннее {MaxProfileNameLength} символов.", $"The name is longer than {MaxProfileNameLength} characters.");
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                return L.T("Имя не может содержать символы \\ / : * ? \" < > |", "The name cannot contain \\ / : * ? \" < > |");
            if (name.EndsWith(".")) return L.T("Имя не может заканчиваться точкой.", "The name cannot end with a dot.");
            var upper = name.ToUpperInvariant();
            if (new[] { "CON", "PRN", "AUX", "NUL" }.Contains(upper) ||
                ((upper.StartsWith("COM") || upper.StartsWith("LPT")) && upper.Length == 4 && char.IsDigit(upper[3])))
                return L.T("Это имя зарезервировано Windows.", "This name is reserved by Windows.");
            bool sameAsOld = renaming != null && string.Equals(name, renaming, StringComparison.OrdinalIgnoreCase);
            if (!sameAsOld && ListProfiles().Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
                return L.T("Профиль с таким именем уже есть.", "A profile with this name already exists.");
            return null;
        }

        public static void CreateProfile(string name, IEnumerable<string> disabled, IEnumerable<string> objectsOff)
        {
            name = name.Trim();
            var err = ValidateProfileName(name);
            if (err != null) throw new InvalidOperationException(err);
            SaveDisabled(name, disabled, objectsOff);
            Log(L.T($"Профиль «{name}» создан (Rhino {Session.RhinoMajorOrDefault})", $"Profile \"{name}\" created (Rhino {Session.RhinoMajorOrDefault})"));
        }

        public static void RenameProfile(string oldName, string newName)
        {
            newName = newName.Trim();
            var err = ValidateProfileName(newName, oldName);
            if (err != null) throw new InvalidOperationException(err);
            if (newName == oldName) return;

            var src = ProfileFile(oldName);
            var dst = ProfileFile(newName);
            if (string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase))
            {
                // Меняется только регистр букв: через временное имя
                var tmp = Path.Combine(ProfilesDir, Guid.NewGuid().ToString("N") + ".tmp");
                File.Move(src, tmp);
                File.Move(tmp, dst);
            }
            else File.Move(src, dst);

            // Заголовок файла содержит имя профиля
            var p = LoadProfileByName(newName);
            WriteDisabled(p.Disabled, p.ObjectsOff, dst, newName, Session.RhinoMajorOrDefault);

            var s = ReadSettings();
            if (s.ActiveProfiles.TryGetValue(ActiveKey, out var active) &&
                string.Equals(active, oldName, StringComparison.OrdinalIgnoreCase))
            {
                s.ActiveProfiles[ActiveKey] = newName;
                WriteSettings(s);
            }
            if (SessionProfileName != null && string.Equals(SessionProfileName, oldName, StringComparison.OrdinalIgnoreCase))
                SessionProfileName = newName;
            Log(L.T($"Профиль «{oldName}» переименован в «{newName}» (Rhino {Session.RhinoMajorOrDefault})", $"Profile \"{oldName}\" renamed to \"{newName}\" (Rhino {Session.RhinoMajorOrDefault})"));
        }

        /// Удаляет профиль. Последний профиль удалить нельзя.
        public static void DeleteProfile(string name)
        {
            var all = ListProfiles();
            if (all.Count <= 1) throw new InvalidOperationException(L.T("Нельзя удалить единственный профиль.", "The only profile cannot be deleted."));
            File.Delete(ProfileFile(name));

            var s = ReadSettings();
            if (s.ActiveProfiles.TryGetValue(ActiveKey, out var active) &&
                string.Equals(active, name, StringComparison.OrdinalIgnoreCase))
            {
                s.ActiveProfiles[ActiveKey] = ListProfiles().First();
                WriteSettings(s);
            }
            if (SessionProfileName != null && string.Equals(SessionProfileName, name, StringComparison.OrdinalIgnoreCase))
                SessionProfileName = null;
            Log(L.T($"Профиль «{name}» удалён (Rhino {Session.RhinoMajorOrDefault})", $"Profile \"{name}\" deleted (Rhino {Session.RhinoMajorOrDefault})"));
        }

        static Profile ReadSettings()
        {
            var p = new Profile();
            ReadProfileFile(SettingsPath, p);
            return p;
        }

        /// Профиль по умолчанию из настроек; если его файла нет — «Основной» или первый по алфавиту.
        static string ResolveActiveName(Profile settings, List<string> all)
        {
            if (settings.ActiveProfiles.TryGetValue(ActiveKey, out var name))
            {
                var match = all.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
                if (match != null) return match;
            }
            return all.FirstOrDefault(n => n == DefaultProfileName) ?? all.FirstOrDefault() ?? DefaultProfileName;
        }

        static void ReadProfileFile(string path, Profile p)
        {
            if (!File.Exists(path)) return;
            bool objectsLine = false;
            var disabledHere = new List<string>();
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int i = line.IndexOf('=');
                if (i < 0) continue;
                var k = line.Substring(0, i).Trim();
                var v = line.Substring(i + 1).Trim();

                // autoapply= (до 1.21.0) больше не читается: профиль по умолчанию применяется всегда
                if (k.Equals("iconfix", StringComparison.OrdinalIgnoreCase))
                    p.IconFix = !v.Equals("false", StringComparison.OrdinalIgnoreCase);
                else if (k.Equals("preloadshared", StringComparison.OrdinalIgnoreCase))
                    p.PreloadShared = !v.Equals("false", StringComparison.OrdinalIgnoreCase);
                else if (k.Equals("preload_exclude", StringComparison.OrdinalIgnoreCase) && v.Length > 0)
                    p.PreloadExclude.Add(v);
                else if (k.StartsWith("profile_rhino", StringComparison.OrdinalIgnoreCase) && v.Length > 0)
                    p.ActiveProfiles[k.ToLowerInvariant()] = v;
                else if (k.Equals("disabled", StringComparison.OrdinalIgnoreCase) && v.Length > 0)
                {
                    p.Disabled.Add(v);
                    disabledHere.Add(v);
                }
                else if (k.Equals("objects_off", StringComparison.OrdinalIgnoreCase))
                {
                    objectsLine = true;
                    if (v.Length > 0) p.ObjectsOff.Add(v);
                }
            }
            // Профиль без строки objects_off= записан до 1.21.0: объекты следуют за сборками
            if (!objectsLine)
                foreach (var d in disabledHere) p.ObjectsOff.Add(d);
        }

        static void WriteSettings(Profile p)
        {
            Directory.CreateDirectory(DataDir);
            var lines = new List<string>
            {
                L.T($"# Настройки RIR_PluginManager для Revit {RevitVersion}", $"# RIR_PluginManager settings for Revit {RevitVersion}"),
                L.T("# iconfix=true        - восстанавливать иконки старых плагинов (группы B и C: Revit на .NET 8 и .NET 10); действует после перезапуска Revit",
                    "# iconfix=true        - restore icons of old plugins (groups B and C: Revit on .NET 8 and .NET 10); takes effect after restarting Revit"),
                L.T("# preloadshared=true  - заранее загружать новейшие версии общих библиотек плагинов; действует со следующего запуска Rhino",
                    "# preloadshared=true  - preload the newest versions of libraries shared by plugins; takes effect at the next Rhino start"),
                L.T("# preload_exclude=Имя - не загружать заранее эту библиотеку (можно несколько строк)",
                    "# preload_exclude=Name - do not preload this library (several lines allowed)"),
                L.T("# profile_rhino8=Имя  - профиль по умолчанию для Rhino 8 (файл profiles\\rhino8\\Имя.txt), применяется при каждом запуске Rhino",
                    "# profile_rhino8=Name - default profile for Rhino 8 (file profiles\\rhino8\\Name.txt), applied at every Rhino start"),
                "iconfix=" + (p.IconFix ? "true" : "false"),
                "preloadshared=" + (p.PreloadShared ? "true" : "false")
            };
            lines.AddRange(p.PreloadExclude.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Select(x => "preload_exclude=" + x));
            lines.AddRange(p.ActiveProfiles.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => kv.Key + "=" + kv.Value));
            File.WriteAllLines(SettingsPath, lines);
        }

        static void WriteDisabled(IEnumerable<string> disabled, IEnumerable<string> objectsOff, string path, string name, int rhino)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var off = new HashSet<string>(disabled, StringComparer.OrdinalIgnoreCase);
            var objects = new HashSet<string>(objectsOff ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var lines = new List<string>
            {
                L.T($"# Профиль «{name}»: плагины, которые НЕ загружаются в Rhino.Inside (Revit {RevitVersion}, Rhino {rhino})",
                    $"# Profile \"{name}\": plugins that are NOT loaded in Rhino.Inside (Revit {RevitVersion}, Rhino {rhino})"),
                L.T("# disabled=Источник|Имя    - отключены сборки плагина (.gha, .ghpy)",
                    "# disabled=Source|Name     - the plugin's assemblies (.gha, .ghpy) are disabled"),
                L.T("# objects_off=Источник|Имя - отключены пользовательские объекты плагина (.ghuser); пустая строка objects_off= — новый формат профиля",
                    "# objects_off=Source|Name  - the plugin's user objects (.ghuser) are disabled; an empty objects_off= line marks the new profile format")
            };
            lines.AddRange(off.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Select(x => "disabled=" + x));
            // Строка objects_off= есть всегда, даже пустая: по ней новый профиль отличается от старого
            if (objects.Count == 0) lines.Add("objects_off=");
            lines.AddRange(objects.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Select(x => "objects_off=" + x));
            File.WriteAllLines(path, lines);
        }

        /// Готовит настройки и профили для текущих версий Revit и Rhino:
        /// 1) единый профиль profile-revitГГГГ.txt (до 1.16) делится на настройки и профиль Rhino 8;
        /// 2) профили profile-revitГГГГ-rhinoN.txt (1.16) переносятся в profiles\rhinoN\Основной.txt;
        /// 3) если настроек нет — копируются настройки другой версии Revit из этой же папки;
        /// 4) если профилей текущей версии Rhino нет — копируются профили из папки надстройки
        ///    другой версии Revit (…\Addins\ГГГГ\RIR_PluginManager), иначе создаётся пустой «Основной».
        public static void EnsureProfileFiles()
        {
            try
            {
                if (!Directory.Exists(DataDir)) return;

                // 1. Единый профиль до 1.16
                var legacy = Directory.GetFiles(DataDir, "profile-revit*.txt")
                                      .Where(f => Path.GetFileName(f).IndexOf("-rhino", StringComparison.OrdinalIgnoreCase) < 0)
                                      .OrderByDescending(f => string.Equals(Path.GetFileName(f), $"profile-revit{RevitVersion}.txt", StringComparison.OrdinalIgnoreCase))
                                      .ThenByDescending(f => File.GetLastWriteTimeUtc(f))
                                      .FirstOrDefault();
                if (legacy != null && !File.Exists(SettingsPath))
                {
                    var old = new Profile();
                    ReadProfileFile(legacy, old);
                    var rhino8 = Path.Combine(ProfilesDirFor(DataDir, 8), DefaultProfileName + ".txt");
                    WriteSettings(old);
                    if (!File.Exists(rhino8)) WriteDisabled(old.Disabled, old.ObjectsOff, rhino8, DefaultProfileName, 8);
                    File.Delete(legacy);
                    Log(L.T($"Профиль {Path.GetFileName(legacy)} разделён на {SettingsName} и profiles\\rhino8\\{DefaultProfileName}.txt",
                             $"Profile {Path.GetFileName(legacy)} split into {SettingsName} and profiles\\rhino8\\{DefaultProfileName}.txt"));
                }

                // 2. Профили 1.16: profile-revitГГГГ-rhinoN.txt -> profiles\rhinoN\Основной.txt
                var v116 = Directory.GetFiles(DataDir, "profile-revit*-rhino*.txt");
                foreach (var byRhino in v116.GroupBy(RhinoOfV116File).Where(gr => gr.Key > 0))
                {
                    var dir = ProfilesDirFor(DataDir, byRhino.Key);
                    var src = byRhino.OrderByDescending(f => string.Equals(Path.GetFileName(f),
                                                         $"profile-revit{RevitVersion}-rhino{byRhino.Key}.txt", StringComparison.OrdinalIgnoreCase))
                                     .ThenByDescending(f => File.GetLastWriteTimeUtc(f))
                                     .First();
                    bool empty = !Directory.Exists(dir) || Directory.GetFiles(dir, "*.txt").Length == 0;
                    if (empty)
                    {
                        var p = new Profile();
                        ReadProfileFile(src, p);
                        WriteDisabled(p.Disabled, p.ObjectsOff, Path.Combine(dir, DefaultProfileName + ".txt"), DefaultProfileName, byRhino.Key);
                        Log(L.T($"Профиль {Path.GetFileName(src)} перенесён в profiles\\rhino{byRhino.Key}\\{DefaultProfileName}.txt",
                                 $"Profile {Path.GetFileName(src)} moved to profiles\\rhino{byRhino.Key}\\{DefaultProfileName}.txt"));
                    }
                    foreach (var f in byRhino) File.Delete(f);
                }

                // 3. Настройки другой версии Revit из этой же папки
                if (!File.Exists(SettingsPath))
                {
                    var other = Directory.GetFiles(DataDir, "settings-revit*.txt")
                                         .OrderByDescending(f => File.GetLastWriteTimeUtc(f)).FirstOrDefault();
                    if (other != null) { File.Copy(other, SettingsPath); Log(L.T($"Настройки скопированы из {Path.GetFileName(other)}", $"Settings copied from {Path.GetFileName(other)}")); }
                }

                // 4. Профили текущей версии Rhino
                if (ListProfiles().Count == 0)
                {
                    if (!CopyProfilesFromOtherRevit())
                    {
                        WriteDisabled(new string[0], null, ProfileFile(DefaultProfileName), DefaultProfileName, Session.RhinoMajorOrDefault);
                        Log(L.T($"Создан пустой профиль «{DefaultProfileName}» для Rhino {Session.RhinoMajorOrDefault}", $"Empty profile \"{DefaultProfileName}\" created for Rhino {Session.RhinoMajorOrDefault}"));
                    }
                }
            }
            catch (Exception ex) { Log("EnsureProfileFiles: " + ex.Message); }
        }

        static int RhinoOfV116File(string path)
        {
            var n = Path.GetFileNameWithoutExtension(path);
            int i = n.LastIndexOf("-rhino", StringComparison.OrdinalIgnoreCase);
            return i >= 0 && int.TryParse(n.Substring(i + 6), out var r) ? r : 0;
        }

        /// Копирует профили текущей версии Rhino из папки надстройки другой версии Revit
        /// (самой недавно изменённой). Понимает и прежний формат 1.16.
        static bool CopyProfilesFromOtherRevit()
        {
            int rhino = Session.RhinoMajorOrDefault;
            var addins = Path.GetDirectoryName(Path.GetDirectoryName(DataDir));   // …\Revit\Addins
            if (string.IsNullOrEmpty(addins) || !Directory.Exists(addins)) return false;

            var candidates = new List<(DateTime time, string[] files, bool v116, string from)>();
            foreach (var yearDir in Directory.GetDirectories(addins))
            {
                var other = Path.Combine(yearDir, Path.GetFileName(DataDir));
                if (string.Equals(Path.GetFullPath(other).TrimEnd('\\'), Path.GetFullPath(DataDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    continue;
                var dir = ProfilesDirFor(other, rhino);
                if (Directory.Exists(dir))
                {
                    var files = Directory.GetFiles(dir, "*.txt");
                    if (files.Length > 0)
                    {
                        candidates.Add((files.Max(f => File.GetLastWriteTimeUtc(f)), files, false, dir));
                        continue;
                    }
                }
                if (Directory.Exists(other))
                {
                    var old = Directory.GetFiles(other, $"profile-revit*-rhino{rhino}.txt");
                    if (old.Length > 0)
                    {
                        var newest = old.OrderByDescending(f => File.GetLastWriteTimeUtc(f)).First();
                        candidates.Add((File.GetLastWriteTimeUtc(newest), new[] { newest }, true, other));
                    }
                }
            }
            if (candidates.Count == 0) return false;

            var best = candidates.OrderByDescending(c => c.time).First();
            if (best.v116)
            {
                var p = new Profile();
                ReadProfileFile(best.files[0], p);
                WriteDisabled(p.Disabled, p.ObjectsOff, ProfileFile(DefaultProfileName), DefaultProfileName, rhino);
            }
            else
            {
                Directory.CreateDirectory(ProfilesDir);
                foreach (var f in best.files) File.Copy(f, Path.Combine(ProfilesDir, Path.GetFileName(f)));
            }
            Log(L.T($"Профили Rhino {rhino} скопированы из {best.from}", $"Rhino {rhino} profiles copied from {best.from}"));
            return true;
        }

        // ---------- Служебное ----------

        /// Папка надстройки до переименования в RIR_PluginManager (версии до 1.11), рядом с текущей.
        static string OldAddinDir => Path.Combine(Path.GetDirectoryName(DataDir) ?? "", "RirPluginManager");

        /// Переносит профиль и список папок из прежних мест:
        /// %APPDATA%\RirPluginManager (версии 1.0–1.2) и ...\Addins\<версия>\RirPluginManager (до 1.11).
        public static void MigrateLegacy()
        {
            foreach (var dir in new[] { LegacyDir, OldAddinDir })
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    // Профиль прежнего формата копируется как есть; EnsureProfileFiles разделит его
                    if (!File.Exists(SettingsPath))
                    {
                        var prof = Directory.GetFiles(dir, "profile-revit*.txt")
                                            .OrderByDescending(f => File.GetLastWriteTimeUtc(f))
                                            .FirstOrDefault();
                        var dst = prof == null ? null : Path.Combine(DataDir, Path.GetFileName(prof));
                        if (prof != null && !File.Exists(dst))
                        {
                            Directory.CreateDirectory(DataDir);
                            File.Copy(prof, dst);
                            Log(L.T($"Migrate: профиль {Path.GetFileName(prof)} из {dir}", $"Migrate: profile {Path.GetFileName(prof)} from {dir}"));
                        }
                    }

                    // Папки пользователя копируем. Старые списки отключённых файлов (renamed.txt)
                    // переносит в единый журнал DisabledJournal.ImportLegacy.
                    foreach (var name in new[] { "folders.txt" })
                    {
                        var src = Path.Combine(dir, name);
                        if (!File.Exists(src)) continue;
                        var dst = Path.Combine(DataDir, name);
                        if (!File.Exists(dst)) File.Copy(src, dst);
                        File.Delete(src);
                        Log(L.T($"Migrate: {name} из {dir}", $"Migrate: {name} from {dir}"));
                    }
                }
                catch (Exception ex) { Log($"Migrate {dir}: {ex.Message}"); }
            }
        }

        public static bool GrasshopperPluginsLoaded()
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    var name = a.GetName().Name;
                    if (GhCoreLibs.Contains(name, StringComparer.OrdinalIgnoreCase)) return true;
                    if (!a.IsDynamic && a.Location.EndsWith(".gha", StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch { /* некоторые сборки не отдают имя или путь */ }
            }
            return false;
        }

        const long MaxLogBytes = 20L * 1024 * 1024;       // предел одного лога; дальше запись прекращается
        static readonly object _logLock = new object();
        static string _sessionLog;
        static bool _logFull;

        /// Лог текущего запуска Revit: logs\log_ГГГГ-ММ-ДД_чч-мм-сс.txt.
        /// При создании нового лога самые старые удаляются, остаются последние MaxSessionLogs.
        public static string LogFile
        {
            get
            {
                lock (_logLock)
                {
                    if (_sessionLog == null) StartSessionLog();
                    return _sessionLog;
                }
            }
        }

        static void StartSessionLog()
        {
            Directory.CreateDirectory(LogsDir);

            // Общий log.txt прежних версий переносится в папку logs и дальше удаляется по общему правилу
            try
            {
                var oldLog = Path.Combine(DataDir, "log.txt");
                if (File.Exists(oldLog))
                    File.Move(oldLog, Path.Combine(LogsDir, $"log_{File.GetLastWriteTime(oldLog):yyyy-MM-dd_HH-mm-ss}_old.txt"));
                var oldLog2 = Path.Combine(DataDir, "log.old.txt");
                if (File.Exists(oldLog2)) File.Delete(oldLog2);
            }
            catch { }

            var name = $"log_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}";
            var path = Path.Combine(LogsDir, name + ".txt");
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(LogsDir, $"{name}_{i}.txt");

            // Оставить место для нового лога: удалить самые старые сверх лимита
            try
            {
                var existing = Directory.GetFiles(LogsDir, "log_*.txt")
                                        .OrderByDescending(f => File.GetLastWriteTimeUtc(f))
                                        .ToList();
                foreach (var f in existing.Skip(MaxSessionLogs - 1))
                {
                    try { File.Delete(f); } catch { }
                }
            }
            catch { }

            File.WriteAllText(path, "");
            _sessionLog = path;
        }

        public static void Log(string message)
        {
            try
            {
                lock (_logLock)
                {
                    if (_sessionLog == null) StartSessionLog();
                    if (_logFull) return;
                    var fi = new FileInfo(_sessionLog);
                    if (fi.Exists && fi.Length > MaxLogBytes)
                    {
                        _logFull = true;
                        File.AppendAllText(_sessionLog, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  " + L.T("Лог достиг 20 МБ, запись остановлена до следующего запуска Revit", "The log reached 20 MB, logging stopped until the next Revit start") + Environment.NewLine);
                        return;
                    }
                    File.AppendAllText(_sessionLog, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}{Environment.NewLine}");
                }
            }
            catch { }
        }
    }

    /// Ручная привязка объектов к плагину (задача 9.26): ключ набора объектов → ключ плагина; пустой ключ плагина —
    /// пользователь отвязал набор (остаётся отдельным пунктом, автоматическая привязка его не трогает).
    /// Один файл для всех версий Revit: %APPDATA%\Autodesk\Revit\Addins\RIR_PluginManager\object-bindings.txt.
    /// Запись удаляется, только если папки (файлов) объектов больше нет.
    public static class ObjectBindings
    {
        static readonly object _lock = new object();
        public static string FilePath => Path.Combine(DisabledJournal.Dir, "object-bindings.txt");

        public static Dictionary<string, string> Read()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            lock (_lock)
            {
                try
                {
                    if (!File.Exists(FilePath)) return map;
                    foreach (var raw in File.ReadAllLines(FilePath))
                    {
                        if (raw.Length == 0 || raw.StartsWith("#")) continue;
                        int tab = raw.IndexOf('\t');
                        if (tab <= 0) continue;
                        map[raw.Substring(0, tab)] = raw.Substring(tab + 1).Trim();
                    }
                }
                catch (Exception ex) { PluginStore.Log(L.T("Привязка объектов: файл не читается: ", "Object bindings: file cannot be read: ") + ex.Message); }
            }
            return map;
        }

        /// pluginKey: ключ плагина — привязать; "" — отвязать (отдельный пункт); null — забыть выбор.
        public static void Set(string objectsKey, string pluginKey)
        {
            lock (_lock)
            {
                var map = Read();
                if (pluginKey == null) map.Remove(objectsKey);
                else map[objectsKey] = pluginKey;
                Write(map);
            }
            PluginStore.Log(pluginKey == null ? L.T($"Привязка объектов {objectsKey}: сброшена", $"Object binding {objectsKey}: reset")
                          : pluginKey.Length == 0 ? L.T($"Объекты {objectsKey} отвязаны", $"Objects {objectsKey} unbound")
                          : L.T($"Объекты {objectsKey} привязаны к {pluginKey}", $"Objects {objectsKey} bound to {pluginKey}"));
        }

        /// Убрать записи, чьих объектов больше нет (existing — ключи всех найденных наборов объектов UserObjects).
        public static void Prune(IEnumerable<string> existing)
        {
            lock (_lock)
            {
                if (!File.Exists(FilePath)) return;
                var map = Read();
                var keep = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
                var gone = map.Keys.Where(k => !keep.Contains(k)).ToList();
                if (gone.Count == 0) return;
                foreach (var k in gone) map.Remove(k);
                try { Write(map); } catch { return; }
                PluginStore.Log(L.T("Привязка объектов: папок больше нет, записи удалены: ", "Object bindings: folders are gone, entries removed: ") + string.Join(", ", gone));
            }
        }

        static void Write(Dictionary<string, string> map)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var lines = new List<string>
            {
                "# RIR_PluginManager: user objects bound to plugins by the user (all Revit versions)",
                "# <objects key><TAB><plugin key>; empty plugin key - unbound by the user"
            };
            lines.AddRange(map.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => kv.Key + "\t" + kv.Value));
            var tmp = FilePath + ".tmp";
            File.WriteAllLines(tmp, lines, new System.Text.UTF8Encoding(false));
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
            else File.Move(tmp, FilePath);
        }
    }
}
