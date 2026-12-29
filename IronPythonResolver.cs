#if NETFRAMEWORK
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace RIR_PluginManager
{
    /// Библиотеки IronPython для плагинов .ghpy с Rhino 7 (Revit 2021–2024).
    ///
    /// Rhino 7 держит их в Plug-ins\IronPython, а Rhino.Inside ищет только в System и Plug-ins\Grasshopper. Поэтому
    /// запрос плагина остаётся без ответа, или на него отвечает другая надстройка Revit своей, более старой копией.
    /// Обработчик стоит первым в очереди AssemblyResolve и отвечает только плагинам .ghpy и самим этим библиотекам;
    /// остальным (например, Dynamo со своим IronPython) — нет, их запросы идут дальше по очереди.
    internal static class IronPythonResolver
    {
        internal static readonly string[] Names =
        {
            "IronPython", "IronPython.Modules", "IronPython.SQLite", "IronPython.Wpf",
            "Microsoft.Dynamic", "Microsoft.Scripting", "Microsoft.Scripting.Metadata"
        };

        static readonly object _lock = new object();
        static bool _enabled;
        static string _folder;                                        // ...\Rhino 7\Plug-ins\IronPython
        static Dictionary<string, string> _pluginByName;              // для .ghpy, загруженных из памяти: имя сборки → файл
        static readonly HashSet<string> _logged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        [ThreadStatic] static bool _inside;                           // защита от рекурсии

        /// Только подписывается, библиотеки не загружает. Вызывается один раз, при запуске Rhino 7.
        public static void Enable(Assembly rhinoCommon)
        {
            lock (_lock)
            {
                if (_enabled) return;
                try
                {
                    var folder = FolderFor(rhinoCommon.Location);
                    if (folder == null || !Directory.Exists(folder))
                    {
                        PluginStore.Log(L.T("IronPython для Rhino 7: обработчик не включён, папки нет: ", "IronPython for Rhino 7: handler not enabled, folder not found: ") + folder);
                        return;
                    }
                    _folder = folder;
                    if (!AddFirst(Resolve))
                    {
                        PluginStore.Log(L.T("IronPython для Rhino 7: обработчик не включён, очередь AssemblyResolve недоступна",
                                            "IronPython for Rhino 7: handler not enabled, the AssemblyResolve queue is not accessible"));
                        return;
                    }
                    _enabled = true;
                    PluginStore.Log(L.T("IronPython для Rhino 7: обработчик включён, папка ", "IronPython for Rhino 7: handler enabled, folder ") + folder);
                }
                catch (Exception ex)
                {
                    PluginStore.Log(L.T("IronPython для Rhino 7: обработчик не включён: ", "IronPython for Rhino 7: handler not enabled: ") + ex.Message);
                }
            }
        }

        /// ...\System\RhinoCommon.dll → ...\Plug-ins\IronPython
        internal static string FolderFor(string rhinoCommonPath)
        {
            var root = string.IsNullOrEmpty(rhinoCommonPath) ? null : Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(rhinoCommonPath)));
            return root == null ? null : Path.Combine(root, "Plug-ins", "IronPython");
        }

        /// Поставить обработчик первым, порядок остальных сохраняется. Подписка через += поставила бы его последним.
        /// Очередь заменяется одним присваиванием (под той же блокировкой, что у самого события), поэтому другие потоки
        /// ни на миг не остаются без обработчиков. false — поле недоступно, очередь не изменена.
        static bool AddFirst(ResolveEventHandler handler)
        {
            var field = typeof(AppDomain).GetField("_AssemblyResolve", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null || field.FieldType != typeof(ResolveEventHandler)) return false;
            var domain = AppDomain.CurrentDomain;
            lock (domain)
                field.SetValue(domain, Delegate.Combine(handler, (ResolveEventHandler)field.GetValue(domain)));
            return true;
        }

        // ---------- Правила (без обращения к Rhino, проверяются тестами) ----------

        /// Отвечать ли на запрос. known — известно, кто запросил; path — файл запросившей сборки ("" — нет файла).
        /// Плагин .ghpy или одна из этих библиотек из папки Rhino 7 — да; другой известный — нет;
        /// неизвестный — только пока Grasshopper загружает плагины.
        internal static bool ShouldAnswer(bool known, string path, string folder, bool grasshopperLoading)
        {
            if (!known) return grasshopperLoading;
            if (string.IsNullOrEmpty(path)) return false;
            return path.EndsWith(".ghpy", StringComparison.OrdinalIgnoreCase) || Names.Any(n => SamePath(path, FileOf(folder, n)));
        }

        /// Версию ниже запрошенной не отдаём.
        internal static bool VersionFits(Version requested, Version available) =>
            available != null && (requested == null || available >= requested);

        /// Номер подходящей копии среди загруженных: из этой папки и не старше запрошенной; -1 — нет.
        internal static int FindLoaded(IList<(string path, Version version)> loaded, string folder, string name, Version requested)
        {
            for (int i = 0; i < loaded.Count; i++)
                if (SamePath(loaded[i].path, FileOf(folder, name)) && VersionFits(requested, loaded[i].version)) return i;
            return -1;
        }

        static string FileOf(string folder, string name) => Path.Combine(folder, name + ".dll");
        static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        // ---------- Ответ на запрос ----------

        internal static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            if (_inside) return null;
            _inside = true;
            try
            {
                var requested = new AssemblyName(args.Name);
                var name = Names.FirstOrDefault(n => string.Equals(n, requested.Name, StringComparison.OrdinalIgnoreCase));
                if (name == null) return null;

                var requester = args.RequestingAssembly;
                var answer = ShouldAnswer(requester != null, PathOf(requester), _folder, CrashMarker.NeedsLoadedMark) ? Find(name, requested.Version) : null;
                if (answer != null)
                    LogOnce("answer|" + name, () =>
                        L.T($"IronPython для Rhino 7: запрошено {args.Name}, кем: {Describe(requester)}, отдано {answer.GetName().Version} из {answer.Location}",
                            $"IronPython for Rhino 7: requested {args.Name}, by: {Describe(requester)}, returned {answer.GetName().Version} from {answer.Location}"));
                else if (requester == null)
                    LogOnce("none|" + args.Name, () =>
                        L.T($"IronPython для Rhino 7: запрошено {args.Name}, кем — неизвестно, оставлено без ответа",
                            $"IronPython for Rhino 7: requested {args.Name}, requester unknown, left unanswered"));
                return answer;
            }
            catch (Exception ex)
            {
                PluginStore.Log(L.T($"IronPython для Rhino 7: ошибка при запросе {args.Name}: ", $"IronPython for Rhino 7: error on request {args.Name}: ") + ex.Message);
                return null;
            }
            finally { _inside = false; }
        }

        /// Копия, уже загруженная из папки Rhino 7, иначе загрузить её оттуда.
        static Assembly Find(string name, Version requested)
        {
            var loaded = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => !a.IsDynamic && string.Equals(a.GetName().Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
            int i = FindLoaded(loaded.Select(a => (a.Location, a.GetName().Version)).ToList(), _folder, name, requested);
            if (i >= 0) return loaded[i];

            var file = FileOf(_folder, name);
            if (!File.Exists(file) || !VersionFits(requested, AssemblyName.GetAssemblyName(file).Version)) return null;
            return Assembly.LoadFrom(file);
        }

        /// Файл сборки. Плагин, загруженный из памяти (режим Grasshopper COFF), ищется по имени среди файлов плагинов.
        static string PathOf(Assembly a)
        {
            if (a == null || a.IsDynamic) return "";
            if (!string.IsNullOrEmpty(a.Location)) return a.Location;
            var map = _pluginByName ?? (_pluginByName = PluginStore.GhaByAssemblyName(7));
            return map.TryGetValue(a.GetName().Name ?? "", out var file) ? file : "";
        }

        static string Describe(Assembly a)
        {
            if (a == null) return L.T("неизвестно", "unknown");
            var path = PathOf(a);
            return path.Length > 0 ? path : a.GetName().Name;
        }

        static void LogOnce(string key, Func<string> text)
        {
            lock (_logged) if (!_logged.Add(key)) return;
            PluginStore.Log(text());
        }
    }
}
#endif
