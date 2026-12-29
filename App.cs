using System;
using System.Diagnostics;
using System.Reflection;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;

namespace RIR_PluginManager
{
    public class App : IExternalApplication
    {
        // Вкладка Rhino.Inside (сами её не создаём). Команды Rhino.Inside ищет RirCommands.
        public const string RirTab = "Rhino.Inside";
        static UIControlledApplication _uiApp;

        /// Настройка IconFix при запуске Revit (изменение действует только после перезапуска).
        public static bool IconFixAtStart { get; private set; } = true;
        static bool _panelCreated;

        // Имя панели на ленте (на языке интерфейса; смена языка действует после перезапуска Revit)
        static string PanelName => L.T("Плагины GH", "GH Plugins");

        // Отключение нужно только на время, пока Grasshopper сканирует папки.
        // Как только он загрузился, файлы можно вернуть (таймер CrashMarker, запасной путь — Idling): GH в Revit их уже не перечитает,
        // а отдельный Rhino снова будет видеть все плагины.
        static readonly Stopwatch _throttle = Stopwatch.StartNew();
        static DateTime? _ghSeenAt;

        // Диагностика: записать в лог полный стек при PlatformNotSupportedException
        // (BinaryFormatter в .NET 10), чтобы понять, чей код его вызывает.
        [ThreadStatic] static bool _inFirstChance;
        static int _firstChanceCount;

        // Исключения, которые помогают понять причины проблем с плагинами на .NET 10.
        static bool IsInteresting(Exception ex)
        {
            switch (ex)
            {
                case PlatformNotSupportedException _:                 // BinaryFormatter и др. удалённые API
                case System.IO.FileLoadException _:                   // конфликт версий сборок
                case BadImageFormatException _:
                case TypeLoadException _:
                case MissingMethodException _:
                case MissingFieldException _:
                case TypeInitializationException _:                   // ошибка статического конструктора (например, Harmony/MonoMod в плагине)
                    return true;
                case System.IO.FileNotFoundException cecil when cecil.GetType().FullName.StartsWith("Mono.Cecil"):
                    return false;                                     // предварительный анализ сборок Grasshopper, безвреден
                case System.IO.FileNotFoundException fnf:             // только отсутствующие сборки, не любые файлы
                    var m = fnf.Message ?? "";
                    return m.IndexOf("assembly", StringComparison.OrdinalIgnoreCase) >= 0 &&
                           m.IndexOf(".resources", StringComparison.OrdinalIgnoreCase) < 0;
                default:
                    return false;
            }
        }

        static void OnFirstChance(object sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            if (_inFirstChance) return;
            _inFirstChance = true;
            try
            {
                // Маркер падения: ошибка в коде плагина (любого типа) во время загрузки и открытия Grasshopper
                CrashMarker.NoteException(e.Exception);

                if (!IsInteresting(e.Exception)) return;
                var stack = Environment.StackTrace;
                // Ошибки чтения иконок перехватывает IconFix: в лог они не пишутся, итог см. строку "IconFix: восстановлено ..."
                if (IconFix.Active && e.Exception is PlatformNotSupportedException &&
                    stack.Contains("System.Resources.ResourceManager.GetObject"))
                    return;

                int n = System.Threading.Interlocked.Increment(ref _firstChanceCount);
                // Полный стек вызова в момент исключения
                // У TypeInitializationException и подобных настоящая причина — во вложенных исключениях
                var inner = "";
                for (var x = e.Exception.InnerException; x != null; x = x.InnerException)
                    inner += Environment.NewLine + L.T("  причина: ", "  cause: ") + x.GetType().FullName + ": " + x.Message;
                PluginStore.Log($"FirstChance #{n} {e.Exception.GetType().FullName}: {e.Exception.Message}" + inner +
                                Environment.NewLine + stack);
            }
            catch { }
            finally { _inFirstChance = false; }
        }

        static void OnUnhandled(object sender, UnhandledExceptionEventArgs e)
        {
            try { PluginStore.Log("Unhandled exception: " + e.ExceptionObject); } catch { }
        }

        public Result OnStartup(UIControlledApplication application)
        {
            // 1. Если прошлая сессия упала, вернуть файлам исходные имена.
            // 2. Восстановление иконок (группы B и C: .NET 8 и .NET 10) ставится сразу, до запуска Rhino.
            // 3. Профиль (он свой для каждой версии Rhino) применяется при запуске Rhino.
            try
            {
                PluginStore.RevitVersion = application.ControlledApplication.VersionNumber;
                try { PluginStore.RevitSubVersion = application.ControlledApplication.SubVersionNumber; } catch { }
                // Язык интерфейса и журнала: выбор пользователя или язык Revit (до первой записи в журнал)
                string revitLanguage = "";
                try { revitLanguage = application.ControlledApplication.Language.ToString(); } catch { }
                L.Init(revitLanguage);
                PluginStore.Log(L.T("==== Запуск Revit: RIR_PluginManager ", "==== Revit start: RIR_PluginManager ") +
                                Assembly.GetExecutingAssembly().GetName().Version +
                                ", Revit " + application.ControlledApplication.VersionNumber +
                                " (" + application.ControlledApplication.VersionBuild + "), " +
                                Session.RuntimeText + " ====");
                PluginStore.Log(L.T($"Язык: {(L.English ? "английский" : "русский")} ({(L.FromRevit ? "первый запуск, по языку Revit" : "выбор пользователя")}, язык Revit: {revitLanguage})",
                                    $"Language: {(L.English ? "English" : "Russian")} ({(L.FromRevit ? "first start, from the Revit language" : "user choice")}, Revit language: {revitLanguage})"));
                PluginStore.MigrateLegacy();
                PluginStore.EnsureProfileFiles();
                var errors = PluginStore.RecoverOnStartup();
                foreach (var e in errors) PluginStore.Log("Startup: " + e);
                var profile = PluginStore.LoadSettings();
                IconFixAtStart = profile.IconFix;

                if (Session.IsNetFramework)
                    PluginStore.Log(L.T("IconFix не требуется: .NET Framework", "IconFix not needed: .NET Framework"));
                else if (profile.IconFix)
                    IconFix.Install();
                else
                    PluginStore.Log(L.T("IconFix выключен в настройках", "IconFix is turned off in settings"));

                // Маркер падения: разобрать прошлый запуск и следить за загрузкой Grasshopper
                CrashMarker.Arm();
                RhinoStartup.Arm();
            }
            catch (Exception ex)
            {
                PluginStore.Log("Startup error: " + ex);
            }

            application.Idling += OnIdling;
            application.ApplicationClosing += OnClosing;
            AppDomain.CurrentDomain.FirstChanceException += OnFirstChance;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandled;

            // Кнопки: на вкладке Rhino.Inside, если она уже создана. Если её ещё нет (Rhino.Inside загружается после нас),
            // повторить после ApplicationInitialized; если и тогда нет (режим CompactTab) — на вкладке «Надстройки».
            _uiApp = application;
            if (!TryCreatePanel(true))
            {
                PluginStore.Log(L.T("Вкладки Rhino.Inside пока нет: панель будет создана после загрузки Revit", "The Rhino.Inside tab does not exist yet: the panel will be created after Revit has loaded"));
                try { application.ControlledApplication.ApplicationInitialized += OnApplicationInitialized; }
                catch (Exception ex)
                {
                    PluginStore.Log("ApplicationInitialized: " + ex.Message);
                    TryCreatePanel(false);
                }
            }

            return Result.Succeeded;
        }

        static void OnApplicationInitialized(object sender, Autodesk.Revit.DB.Events.ApplicationInitializedEventArgs e)
        {
            try { _uiApp.ControlledApplication.ApplicationInitialized -= OnApplicationInitialized; } catch { }
            if (!TryCreatePanel(true)) TryCreatePanel(false);
        }

        /// Создать панель надстройки: onRirTab — на вкладке Rhino.Inside (если её нет — false), иначе на вкладке «Надстройки».
        static bool TryCreatePanel(bool onRirTab)
        {
            if (_panelCreated) return true;
            RibbonPanel panel;
            try { panel = onRirTab ? _uiApp.CreateRibbonPanel(RirTab, PanelName) : _uiApp.CreateRibbonPanel(PanelName); }
            catch (Exception ex)
            {
                if (!onRirTab) PluginStore.Log("Ribbon error: " + ex.Message);
                return false;
            }
            if (panel == null) return false;

            try
            {
                var data = new PushButtonData(
                    "RIR_PluginManager_Show",
                    "Plugin\nManager",
                    Assembly.GetExecutingAssembly().Location,
                    typeof(ShowManagerCommand).FullName)
                {
                    ToolTip = L.T("Выбрать, какие плагины Grasshopper загружать в Rhino.Inside. Сделайте это до первого открытия Grasshopper в сессии.",
                                  "Choose which Grasshopper plugins load in Rhino.Inside. Do this before Grasshopper is opened for the first time in the session."),
                    LargeImage = IconFactory.MakePuzzle(32),
                    Image = IconFactory.MakePuzzle(16)
                };
                panel.AddItem(data);

                var quick = new PushButtonData(
                    "RIR_PluginManager_QuickGH",
                    L.T("Grasshopper\nПрофиль", "Grasshopper\nProfile"),
                    Assembly.GetExecutingAssembly().Location,
                    typeof(QuickGrasshopperCommand).FullName)
                {
                    ToolTip = L.T("Применить профиль плагинов по умолчанию и открыть Grasshopper. Если Rhino.Inside ещё не запущен, сначала запускает его.",
                                  "Apply the default plugin profile and open Grasshopper. Starts Rhino.Inside first if it is not running yet."),
                    LargeImage = IconFactory.MakePuzzlePlay(32),
                    Image = IconFactory.MakePuzzlePlay(16)
                };
                panel.AddItem(quick);
            }
            catch (Exception ex) { PluginStore.Log("Ribbon error: " + ex.Message); }

            _panelCreated = true;
            PluginStore.Log(L.T($"Панель «{PanelName}» создана на вкладке {(onRirTab ? RirTab : "«Надстройки»")}",
                                $"Panel \"{PanelName}\" created on the {(onRirTab ? RirTab : "Add-Ins")} tab"));
            return true;
        }

        static void OnIdling(object sender, IdlingEventArgs e)
        {
            try
            {
                if (_throttle.ElapsedMilliseconds < 2000) return;
                _throttle.Restart();

                // Прошлый запуск упал при загрузке или открытии Grasshopper — сообщить, когда Revit готов к работе
                if (CrashMarker.Pending != null) ShowCrashReport();
                CrashMarker.Tick();

                if (!PluginStore.HasDisabledFiles && !CrashMarker.NeedsLoadedMark) { _ghSeenAt = null; return; }
                if (!PluginStore.GrasshopperPluginsLoaded()) return;

                // Grasshopper загружает плагины синхронно в UI-потоке, поэтому к первому Idling
                // после загрузки сканирование уже закончено. Небольшая пауза для надёжности.
                if (_ghSeenAt == null) { _ghSeenAt = DateTime.Now; return; }
                if ((DateTime.Now - _ghSeenAt.Value).TotalSeconds < 3) return;

                _ghSeenAt = null;
                CrashMarker.MarkLoaded();
                // Запасной путь: обычно имена уже вернул таймер маркера падения (CrashMarker.OnLoadTimer)
                if (PluginStore.RestoreNames(L.T("Grasshopper загружен, простой Revit", "Grasshopper loaded, Revit idle")) && IconFix.Active)
                    PluginStore.Log(IconFix.Summary());
            }
            catch (Exception ex)
            {
                PluginStore.Log("Idling error: " + ex.Message);
            }
        }

        /// Сообщение о падении прошлого запуска с предложением отключить подозреваемый плагин
        /// (или, если виновник не определён, загружавшиеся несовместимые плагины).
        static void ShowCrashReport()
        {
            var r = CrashMarker.Pending;
            CrashMarker.ClearPending();
            try
            {
                var when = r.WhenUtc == DateTime.MinValue ? "" : " (" + r.WhenUtc.ToLocalTime().ToString(L.T("dd.MM.yyyy HH:mm", "yyyy-MM-dd HH:mm")) + ")";
                // «Во время загрузки» — только когда виновник определён по последнему загружавшемуся плагину;
                // ошибка плагина или падение без виновника могли случиться и при открытии окна Grasshopper.
                var phase = r.AfterLoad ? L.T("при открытии Grasshopper", "while Grasshopper was opening")
                          : r.Kind == CrashMarker.CrashKind.LastLoaded ? L.T("во время загрузки Grasshopper", "while Grasshopper was loading")
                          : L.T("при загрузке или открытии Grasshopper", "while Grasshopper was loading or opening");
                var td = new TaskDialog("RIR_PluginManager")
                {
                    MainInstruction = L.T($"Прошлый запуск Revit завершился аварийно {phase}{when}", $"The previous Revit session crashed {phase}{when}")
                };

                var keys = new System.Collections.Generic.List<string>();
                string disableLabel = null;
                string keepDescription = null;
                switch (r.Kind)
                {
                    case CrashMarker.CrashKind.PluginError:
                        td.MainContent = L.T($"Перед падением произошла ошибка в коде плагина «{r.Name}». Вероятно, Revit упал из-за него.",
                                              $"Before the crash an error occurred in the code of plugin \"{r.Name}\". Revit most likely crashed because of it.") +
                                         "\n\n" + r.Error + (string.IsNullOrEmpty(r.File) ? "" : "\n\n" + r.File);
                        keys.Add(r.Key);
                        disableLabel = L.T($"Отключить «{r.Name}»", $"Disable \"{r.Name}\"");
                        keepDescription = L.T("Перед запуском Grasshopper надстройка напомнит об этом плагине.", "The add-in will remind you about this plugin before Grasshopper starts.");
                        break;

                    case CrashMarker.CrashKind.LastLoaded:
                        td.MainContent = L.T($"Последним загружался плагин «{r.Name}». Вероятно, Revit упал из-за него.",
                                              $"The last plugin loaded was \"{r.Name}\". Revit most likely crashed because of it.") +
                                         (string.IsNullOrEmpty(r.File) ? "" : "\n\n" + r.File);
                        keys.Add(r.Key);
                        disableLabel = L.T($"Отключить «{r.Name}»", $"Disable \"{r.Name}\"");
                        keepDescription = L.T("Перед запуском Grasshopper надстройка напомнит об этом плагине.", "The add-in will remind you about this plugin before Grasshopper starts.");
                        break;

                    default:
                        td.MainContent = L.T("Определить плагин, из-за которого упал Revit, не удалось.", "The plugin that crashed Revit could not be determined.") +
                                         (string.IsNullOrEmpty(r.File) ? "" : L.T($"\n\nПоследним загружался: {r.File}", $"\n\nLast loaded: {r.File}"));
                        if (r.Candidates.Count > 0)
                        {
                            var names = string.Join(", ", r.Candidates.ConvertAll(c => c.name));
                            td.MainContent += L.T($"\n\nВ той сессии загружались плагины, несовместимые с этой версией Revit (✖ в проверке плагинов): {names}. Вероятнее всего, причина в одном из них.",
                                                  $"\n\nPlugins incompatible with this Revit version (✖ in the plugin check) were loaded in that session: {names}. Most likely one of them is the cause.");
                            keys.AddRange(r.Candidates.ConvertAll(c => c.key));
                            disableLabel = r.Candidates.Count == 1 ? L.T($"Отключить «{r.Candidates[0].name}»", $"Disable \"{r.Candidates[0].name}\"")
                                                                    : L.T($"Отключить их ({r.Candidates.Count})", $"Disable them ({r.Candidates.Count})");
                        }
                        else
                            td.MainContent += L.T("\n\nНесовместимых плагинов среди загружавшихся не найдено. Запись загрузки сохранена в файле last-crash.txt в папке надстройки.",
                                                  "\n\nNo incompatible plugins were among those loaded. The loading record is saved in last-crash.txt in the add-in folder.");
                        break;
                }

                bool profileExists = !string.IsNullOrEmpty(r.ProfilePath) && System.IO.File.Exists(r.ProfilePath);
                bool canDisable = keys.Count > 0 && profileExists;
                if (canDisable)
                {
                    var profileName = System.IO.Path.GetFileNameWithoutExtension(r.ProfilePath);
                    td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, disableLabel,
                        L.T($"В профиле «{profileName}» (Rhino {r.Rhino}). Подействует при следующем запуске Grasshopper.",
                            $"In profile \"{profileName}\" (Rhino {r.Rhino}). Takes effect the next time Grasshopper starts."));
                    if (keepDescription != null)
                        td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, L.T("Оставить включённым", "Keep enabled"), keepDescription);
                    else
                        td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, L.T("Оставить как есть", "Leave as is"));
                }
                else
                {
                    if (keys.Count > 0)
                        td.MainContent += L.T("\n\nПрофиль той сессии не найден: отключить плагин можно в окне Plugin Manager.", "\n\nThe profile of that session was not found: you can disable the plugin in the Plugin Manager window.");
                    td.CommonButtons = TaskDialogCommonButtons.Close;
                }
                if (td.Show() == TaskDialogResult.CommandLink1 && canDisable)
                    foreach (var key in keys) PluginStore.AddDisabledToProfileFile(r.ProfilePath, key);
            }
            catch (Exception ex) { PluginStore.Log(L.T("Сообщение о падении: ", "Crash message: ") + ex.Message); }
        }

        /// Приходит раньше закрытия надстроек: с Rhino 8 оно может остановиться на Rhino.Inside, и OnShutdown не вызывается.
        static void OnClosing(object sender, ApplicationClosingEventArgs e) =>
            PluginStore.CloseSession(L.T("закрытие Revit (ApplicationClosing)", "Revit closing (ApplicationClosing)"));

        public Result OnShutdown(UIControlledApplication application)
        {
            // Запасной путь: обычно всё уже сделано на ApplicationClosing
            PluginStore.CloseSession(L.T("закрытие Revit (OnShutdown)", "Revit closing (OnShutdown)"));
            return Result.Succeeded;
        }
    }
}
