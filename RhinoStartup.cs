using System;
using System.Linq;
using System.Reflection;

namespace RIR_PluginManager
{
    /// Действия в момент запуска Rhino внутри Revit (загрузка RhinoCommon), то есть до того,
    /// как Grasshopper начнёт загружать плагины. В этот момент точно известна версия Rhino,
    /// поэтому здесь применяется профиль этой версии и выполняется предзагрузка общих библиотек.
    public static class RhinoStartup
    {
        static bool _done;

        /// Настройка «Новейшие общие библиотеки» в момент запуска Rhino; null — Rhino в этом сеансе ещё не запускался.
        public static bool? PreloadAtStart { get; private set; }
        static readonly object _lock = new object();

        public static void Arm()
        {
            var rc = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => { try { return a.GetName().Name == "RhinoCommon"; } catch { return false; } });
            if (rc != null)
            {
                Run(rc, L.T("Rhino уже загружен", "Rhino already loaded"));
                return;
            }
            AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
            PluginStore.Log(L.T("Ожидание запуска Rhino (применение профиля и предзагрузка библиотек)", "Waiting for Rhino to start (profile and library preload)"));
        }

        static void OnAssemblyLoad(object sender, AssemblyLoadEventArgs args)
        {
            try
            {
                var name = args.LoadedAssembly.GetName();
                if (!string.Equals(name.Name, "RhinoCommon", StringComparison.OrdinalIgnoreCase)) return;
                AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
                Run(args.LoadedAssembly, L.T("запуск Rhino", "Rhino start"));
            }
            catch (Exception ex)
            {
                PluginStore.Log(L.T("Запуск Rhino: ошибка ", "Rhino start: error ") + ex.Message);
            }
        }

        static void Run(Assembly rhinoCommon, string reason)
        {
            lock (_lock)
            {
                if (_done) return;
                _done = true;
            }

            try
            {
                Session.SetRhinoFromRhinoCommon(rhinoCommon.GetName().Version);
#if NETFRAMEWORK
                if (Session.RhinoMajor == 7) IronPythonResolver.Enable(rhinoCommon);
#endif
                PluginStore.Log($"{reason}: {Session.Describe()}");
                try { PreloadAtStart = PluginStore.LoadSettings().PreloadShared; } catch { PreloadAtStart = true; }

                if (PluginStore.GrasshopperPluginsLoaded()) return;

                var profile = PluginStore.LoadProfile();
                var suspects = CrashMarker.EnabledSuspects(profile.Disabled);
                if (suspects.Count > 0)
                    PluginStore.Log(L.T("Внимание: включены плагины, на которых Revit уже падал при загрузке или открытии Grasshopper: ",
                                        "Warning: enabled plugins on which Revit already crashed while loading or opening Grasshopper: ") + CrashMarker.List(suspects));
                // Профиль применяется всегда (настройки autoapply с 1.21.0 нет): профиль по умолчанию
                // или профиль, применённый в окне в этом сеансе Revit
                // Уже применён в этом сеансе тем же содержимым (кнопка «Grasshopper Профиль», окно) — повторно не применяется и не пишется
                var which = PluginStore.SessionProfileName != null ? L.T("выбран в окне", "chosen in the window") : L.T("по умолчанию", "default");
                var errors = PluginStore.Apply(profile, L.T($"Запуск Rhino ({which})", $"Rhino start ({which})"), false, out _, out _);
                foreach (var e in errors) PluginStore.Log("AutoApply: " + e);

                SharedLibPreloader.Run(reason);
            }
            catch (Exception ex)
            {
                PluginStore.Log(L.T("Запуск Rhino: ошибка ", "Rhino start: error ") + ex);
            }
        }
    }
}
