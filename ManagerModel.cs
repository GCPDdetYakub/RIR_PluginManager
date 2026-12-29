using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RIR_PluginManager
{
    public enum NextAction { None, Rhino, Grasshopper }

    /// Плагин в окне: независимые отметки — сборки и каждый набор пользовательских объектов.
    internal sealed class PluginItem
    {
        public PluginGroup Group;
        public bool Enabled = true;          // сборки; по ним считаются счётчик, категории и отметка «ОТКЛЮЧЁН»
        // Наборы объектов (подстроки «Объекты · …»): ключ набора → включён. Ключ набора — его ключ в objects_off=.
        public readonly Dictionary<string, bool> ObjectsOn = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public bool Expanded;
        public List<Issue> Issues;           // null — проверка не выполнялась
        public IssueLevel? Level;            // худшее замечание; null — замечаний нет или не проверен
        public CrashMarker.Suspect Suspect;  // на плагине уже падал Revit

        public string Key => Group.Key;
        public string Name = "";             // название для показа (PluginNames), без версии и служебных слов
        public string Version;               // версия для карточки или null
        public string FullName;              // полное название, если отличается (карточка, поиск)
        public string AssemblyName;          // имя сборки, если строка названа по папке (карточка)
        public string FolderName => Group.Name;   // имя папки или файла — часть ключа профиля
        public bool Checked => Issues != null;
        public bool HasObjects => Group.HasObjects;
        public IReadOnlyList<ObjectSet> Sets => Group.ObjectSets;
        public bool SetOn(ObjectSet set) => !ObjectsOn.TryGetValue(set.Key, out var on) || on;
        /// Все наборы объектов включены.
        public bool ObjectsEnabled => Sets.All(SetOn);
        /// Пункт из одних пользовательских объектов (папка UserObjects, не привязанная к плагину; пакет без сборок).
        public bool ObjectsOnly => Group.Files.Count == 0 && HasObjects;
        /// Подстроки «Сборки» и «Объекты» — только у плагина, где есть и то и другое.
        public bool HasSubRows => Group.Files.Count > 0 && HasObjects;
        public int SubRowCount => HasSubRows ? 1 + Sets.Count : 0;
        /// Включён для счётчика и категорий: по сборкам, у пункта из одних объектов — по объектам.
        public bool CountsEnabled => ObjectsOnly ? ObjectsEnabled : Enabled;

        /// Флажок основной строки: включено всё (сборки и все наборы объектов) — галочка, часть — чёрточка, ничего — пусто.
        public CheckState State
        {
            get
            {
                int on = 0, total = 0;
                if (Group.Files.Count > 0) { total++; if (Enabled) on++; }
                foreach (var set in Sets) { total++; if (SetOn(set)) on++; }
                if (total == 0) return Enabled ? CheckState.On : CheckState.Off;
                return on == total ? CheckState.On : on == 0 ? CheckState.Off : CheckState.Partial;
            }
        }

        /// Категория для строки категорий и сортировки: 0 ✖, 1 ⚠, 2 ℹ, 3 ✔; -1 — не проверен.
        public int Category => !Checked ? -1 : Level switch
        {
            IssueLevel.Error => 0,
            IssueLevel.Warning => 1,
            IssueLevel.Info => 2,
            _ => 3
        };

        /// Всего файлов плагина: сборки + объекты (частные числа — в подстроках).
        public string FilesText => (Group.Files.Count + Group.ObjectFiles.Count).ToString();
    }

    /// Данные и действия окна Plugin Manager без вида: список плагинов, профиль, проверка, применение.
    internal sealed class ManagerModel
    {
        public readonly List<PluginItem> Items = new List<PluginItem>();
        public string ProfileName { get; private set; }
        HashSet<string> _savedDisabled, _savedObjectsOff;
        public bool GrasshopperLoaded { get; }
        public DateTime? CheckedAt { get; private set; }
        public bool Checking { get; private set; }

        // Настройки (пункты 02, 03), читаются из settings-revitГГГГ.txt и сохраняются сразу при изменении
        public bool IconFixSetting { get; private set; }
        public bool PreloadSetting { get; private set; }
        public string DefaultProfile { get; private set; }
        readonly HashSet<string> _preloadExclude;

        public ManagerModel()
        {
            GrasshopperLoaded = PluginStore.GrasshopperPluginsLoaded();
            var profile = PluginStore.LoadProfile();
            ProfileName = profile.Name;
            IconFixSetting = profile.IconFix;
            PreloadSetting = profile.PreloadShared;
            _preloadExclude = profile.PreloadExclude;
            DefaultProfile = PluginStore.DefaultProfileForRhino();
            _savedDisabled = new HashSet<string>(profile.Disabled, StringComparer.OrdinalIgnoreCase);
            _savedObjectsOff = new HashSet<string>(profile.ObjectsOff, StringComparer.OrdinalIgnoreCase);

            var suspects = CrashMarker.SuspectsForCurrentRhino();
            foreach (var g in PluginStore.Scan())
            {
                suspects.TryGetValue(g.Key, out var s);
                Items.Add(NewItem(g, s));
            }
            ApplyMarks(_savedDisabled, _savedObjectsOff);
            PluginStore.Log(L.T($"Окно Plugin Manager: {Session.Describe()}, версия Rhino: {Session.RhinoSource}, плагинов: {Items.Count}, профиль «{ProfileName}»",
                                $"Plugin Manager window: {Session.Describe()}, Rhino version: {Session.RhinoSource}, plugins: {Items.Count}, profile \"{ProfileName}\""));
        }

        static PluginItem NewItem(PluginGroup g, CrashMarker.Suspect suspect)
        {
            var item = new PluginItem { Group = g, Suspect = suspect };
            SetNames(item);
            return item;
        }

        static void SetNames(PluginItem i)
        {
            var info = PluginNames.Read(i.Group);
            i.Name = info.Name;
            i.Version = info.Version;
            i.FullName = info.FullName;
            i.AssemblyName = info.AssemblyName;
        }

        /// После смены языка: названия, которые составляет надстройка («UserObjects без плагина» и т. п.), — на новом языке.
        public void RefreshNames()
        {
            foreach (var i in Items) SetNames(i);
        }

        void ApplyMarks(ISet<string> disabled, ISet<string> objectsOff)
        {
            foreach (var i in Items)
            {
                i.Enabled = !disabled.Contains(i.Key);
                i.ObjectsOn.Clear();
                foreach (var set in i.Sets) i.ObjectsOn[set.Key] = !objectsOff.Contains(set.Key);
            }
        }

        // ---------- Привязка объектов (9.26) ----------

        /// Плагины, к которым можно привязать объекты: со сборками, не «только проверка».
        public List<PluginItem> BindTargets() =>
            Items.Where(i => i.Group.Files.Count > 0 && !i.Group.ReadOnly)
                 .OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        /// Привязать пункт из одних объектов к плагину; отметки (в том числе несохранённые) не меняются.
        public void Bind(PluginItem objects, PluginItem plugin)
        {
            ObjectBindings.Set(objects.Key, plugin.Key);
            Reload();
        }

        /// Отвязать набор объектов от плагина: он снова отдельный пункт (и автоматическая привязка его больше не трогает).
        public void Unbind(ObjectSet set)
        {
            ObjectBindings.Set(set.Key, "");
            Reload();
        }

        /// Пересканировать после смены привязки: текущие отметки, результаты проверки и раскрытие строк сохраняются.
        void Reload()
        {
            var disabled = CurrentDisabled();
            var objectsOff = CurrentObjectsOff();
            var old = Items.ToDictionary(i => i.Key, StringComparer.OrdinalIgnoreCase);
            var suspects = CrashMarker.SuspectsForCurrentRhino();
            Items.Clear();
            foreach (var g in PluginStore.Scan())
            {
                suspects.TryGetValue(g.Key, out var s);
                var item = NewItem(g, s);
                if (old.TryGetValue(g.Key, out var was))
                {
                    item.Issues = item.ObjectsOnly ? null : was.Issues;
                    item.Level = item.ObjectsOnly ? null : was.Level;
                    item.Expanded = was.Expanded;
                }
                Items.Add(item);
            }
            ApplyMarks(disabled, objectsOff);
        }

        // ---------- Отметки ----------

        public int EnabledCount => Items.Count(i => i.CountsEnabled);

        /// Отключённые плагины по отметкам. Плагины профиля, которых сейчас нет на диске, сохраняются.
        public HashSet<string> CurrentDisabled()
        {
            var present = new HashSet<string>(Items.Select(i => i.Key), StringComparer.OrdinalIgnoreCase);
            var set = new HashSet<string>(_savedDisabled.Where(k => !present.Contains(k)), StringComparer.OrdinalIgnoreCase);
            foreach (var i in Items) if (!i.Enabled) set.Add(i.Key);
            return set;
        }

        /// Выключенные наборы пользовательских объектов (независимо от сборок). Ключи, которых сейчас нет на диске, сохраняются.
        public HashSet<string> CurrentObjectsOff()
        {
            var present = new HashSet<string>(Items.Select(i => i.Key).Concat(Items.SelectMany(i => i.Sets.Select(x => x.Key))), StringComparer.OrdinalIgnoreCase);
            var result = new HashSet<string>(_savedObjectsOff.Where(k => !present.Contains(k)), StringComparer.OrdinalIgnoreCase);
            foreach (var i in Items)
                foreach (var set in i.Sets)
                    if (!i.SetOn(set)) result.Add(set.Key);
            return result;
        }

        public bool Dirty => !CurrentDisabled().SetEquals(_savedDisabled) || !CurrentObjectsOff().SetEquals(_savedObjectsOff);

        /// Щелчок по флажку плагина: галочка → выключить обе части; чёрточка или пусто → включить обе.
        public void ToggleMain(PluginItem i) => SetBoth(i, i.State != CheckState.On);

        static void SetBoth(PluginItem i, bool on)
        {
            if (i.Group.ReadOnly) return;            // папка из настроек Grasshopper: только проверка
            i.Enabled = on;
            foreach (var set in i.Sets) i.ObjectsOn[set.Key] = on;
        }

        /// Подстроки «Сборки» и «Объекты …» — независимо друг от друга и от основного флажка.
        public void ToggleAssemblies(PluginItem i) { if (!i.Group.ReadOnly) i.Enabled = !i.Enabled; }
        public void ToggleObjects(PluginItem i, ObjectSet set) { if (!i.Group.ReadOnly) i.ObjectsOn[set.Key] = !i.SetOn(set); }

        /// Состояние флажка категории (cat = -2 — все плагины).
        public CheckState CategoryState(int cat)
        {
            // Пункты «только проверка» не переключаются — состояние флажка категории по остальным
            var all = InCategory(cat).ToList();
            var list = all.Where(i => !i.Group.ReadOnly).ToList();
            if (list.Count == 0) list = all;
            if (list.Count == 0) return CheckState.Off;
            int on = list.Count(i => i.CountsEnabled);
            return on == 0 ? CheckState.Off : on == list.Count ? CheckState.On : CheckState.Partial;
        }

        public (int on, int total) CategoryCount(int cat)
        {
            var list = InCategory(cat).ToList();
            return (list.Count(i => i.CountsEnabled), list.Count);
        }

        /// Флажок категории (считается по сборкам): все включены → выключить все плагины целиком;
        /// иначе (пусто или чёрточка) → включить всю категорию целиком, как основной флажок.
        public void ToggleCategory(int cat)
        {
            bool enable = CategoryState(cat) != CheckState.On;
            foreach (var i in InCategory(cat)) SetBoth(i, enable);
        }

        IEnumerable<PluginItem> InCategory(int cat) => cat == -2 ? Items : Items.Where(i => i.Category == cat);

        // ---------- Проверка ----------

        public async Task RunCheck()
        {
            Checking = true;
            try
            {
                var loaded = PluginChecker.SnapshotLoaded();
                var groups = Items.Select(i => i.Group).ToList();
                bool preloadOn = PreloadSetting;
                var disabledNow = CurrentDisabled();
                var exclude = _preloadExclude;
                var results = await Task.Run(() =>
                {
                    Dictionary<string, SharedLibPreloader.Item> preload = null;
                    if (preloadOn)
                        preload = SharedLibPreloader.Plan(groups, disabledNow, exclude, loaded)
                                                    .ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);
                    return PluginChecker.Check(groups, loaded, new CheckContext { Preload = preload });
                });
                foreach (var i in Items)
                {
                    results.TryGetValue(i.Key, out var issues);
                    // Пункт из одних объектов не проверяется: сборок нет
                    i.Issues = i.ObjectsOnly ? null : issues ?? new List<Issue>();
                    if (i.Issues == null) { i.Level = null; continue; }
                    i.Level = i.Issues.Count == 0 ? (IssueLevel?)null : i.Issues.Max(x => x.Level);
                }
                CheckedAt = DateTime.Now;
                LogResults();
            }
            finally { Checking = false; }
        }

        void LogResults()
        {
            var sb = new StringBuilder();
            sb.AppendLine(L.T("Результаты проверки плагинов:", "Plugin check results:"));
            foreach (var i in Items.Where(x => x.Checked).OrderBy(x => x.Category).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                sb.AppendLine($"  {Theme.Glyph(i.Level)} {i.Name} [{i.Group.Source}]");
                foreach (var issue in i.Issues.OrderByDescending(x => x.Level))
                    sb.AppendLine($"      {Theme.Glyph(issue.Level)} {issue.Text}");
            }
            PluginStore.Log(sb.ToString().TrimEnd());
        }

        public int CountLevel(int cat) => Items.Count(i => i.Category == cat);

        // ---------- Профили ----------

        public List<string> Profiles() => PluginStore.ListProfiles();

        public void SwitchProfile(string name)
        {
            var p = PluginStore.LoadProfileByName(name);
            ProfileName = name;
            _savedDisabled = new HashSet<string>(p.Disabled, StringComparer.OrdinalIgnoreCase);
            _savedObjectsOff = new HashSet<string>(p.ObjectsOff, StringComparer.OrdinalIgnoreCase);
            ApplyMarks(_savedDisabled, _savedObjectsOff);
        }

        public void SaveMarks()
        {
            var d = CurrentDisabled();
            var o = CurrentObjectsOff();
            PluginStore.SaveDisabled(ProfileName, d, o);
            _savedDisabled = d;
            _savedObjectsOff = o;
        }

        public void CreateProfile(string name)
        {
            var d = CurrentDisabled();
            var o = CurrentObjectsOff();
            PluginStore.CreateProfile(name, d, o);
            ProfileName = name;
            _savedDisabled = d;
            _savedObjectsOff = o;
        }

        public void RenameProfile(string name)
        {
            PluginStore.RenameProfile(ProfileName, name);
            if (string.Equals(DefaultProfile, ProfileName, StringComparison.OrdinalIgnoreCase)) DefaultProfile = name;
            ProfileName = name;
        }

        public void DeleteProfile()
        {
            PluginStore.DeleteProfile(ProfileName);
            DefaultProfile = PluginStore.DefaultProfileForRhino();
            SwitchProfile(PluginStore.LoadProfile().Name);
        }

        // ---------- Настройки ----------

        public void SetDefaultProfile(string name)
        {
            PluginStore.SetDefaultProfile(name);
            DefaultProfile = name;
        }

        public void SetIconFix(bool on)
        {
            IconFixSetting = on;
            PluginStore.SaveSettings(IconFixSetting, PreloadSetting);
            PluginStore.Log(L.T($"Настройка IconFix: {(on ? "вкл" : "выкл")} (действует после перезапуска Revit)", $"IconFix setting: {(on ? "on" : "off")} (takes effect after restarting Revit)"));
        }

        public void SetPreload(bool on)
        {
            PreloadSetting = on;
            PluginStore.SaveSettings(IconFixSetting, PreloadSetting);
            PluginStore.Log(L.T($"Настройка «Новейшие общие библиотеки»: {(on ? "вкл" : "выкл")}", $"\"Newest shared libraries\" setting: {(on ? "on" : "off")}"));
        }

        /// IconFix изменён после запуска Revit: действует только после перезапуска.
        public bool IconFixPending => IconFixSetting != App.IconFixAtStart;

        /// Rhino в этом сеансе уже запускался, а настройку общих библиотек изменили.
        public bool PreloadPending => RhinoStartup.PreloadAtStart.HasValue && RhinoStartup.PreloadAtStart.Value != PreloadSetting;

        // ---------- Применение ----------

        /// Включённые плагины, на которых Revit уже падал.
        public List<CrashMarker.Suspect> EnabledSuspects() =>
            Items.Where(i => i.Enabled && i.Suspect != null).Select(i => i.Suspect).ToList();

        public void DisableSuspects()
        {
            foreach (var i in Items.Where(i => i.Suspect != null)) SetBoth(i, false);
        }

        /// Сохранить отметки в выбранный профиль и применить его в этом сеансе.
        /// Возвращает ошибки переименования (пустой список — всё хорошо).
        public List<string> Apply()
        {
            SaveMarks();
            PluginStore.UseSessionProfile(ProfileName);
            PluginStore.Log(L.T($"Окно: профиль «{ProfileName}» применяется в этом сеансе (по умолчанию: «{DefaultProfile}»)",
                                $"Window: profile \"{ProfileName}\" is applied in this session (default: \"{DefaultProfile}\")"));
            if (GrasshopperLoaded) return new List<string>();
            if (!Session.RhinoExact && Session.RhinoMajor == 0)
            {
                PluginStore.Log(L.T($"Версия Rhino не определена ({Session.RhinoSource}): файлы будут отключены при запуске Rhino",
                                    $"Rhino version not detected ({Session.RhinoSource}): files will be disabled when Rhino starts"));
                return new List<string>();
            }
            var profile = PluginStore.LoadProfile();
            return PluginStore.Apply(profile, L.T("Окно", "Window"), true, out _, out _);
        }
    }
}
