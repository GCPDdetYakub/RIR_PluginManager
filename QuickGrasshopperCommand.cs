using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace RIR_PluginManager
{
    // Кнопка «Grasshopper Профиль»: повторяет «Применить и открыть Grasshopper» без окна —
    // применяет профиль по умолчанию (или профиль, применённый в окне в этом сеансе) и открывает GH через PostCommand.
    [Transaction(TransactionMode.Manual)]
    public class QuickGrasshopperCommand : IExternalCommand
    {
        /// Подпись действий этой кнопки в логе.
        static string Who => L.T("Grasshopper Профиль", "Grasshopper Profile");

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var uiapp = commandData.Application;
            try
            {
                if (!PluginStore.GrasshopperPluginsLoaded())
                {
                    var profile = PluginStore.LoadProfile();

                    // Включены плагины, на которых Revit уже падал при загрузке или открытии Grasshopper (маркер падения)
                    var present = new System.Collections.Generic.HashSet<string>(
                        System.Linq.Enumerable.Select(PluginStore.Scan(), g => g.Key), StringComparer.OrdinalIgnoreCase);
                    var suspects = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(
                        CrashMarker.EnabledSuspects(profile.Disabled), s => present.Contains(s.Key)));
                    if (suspects.Count > 0)
                    {
                        int n = suspects.Count;
                        var td = new TaskDialog("RIR_PluginManager")
                        {
                            MainInstruction = CrashMarker.SuspectsTitle(n),
                            MainContent = CrashMarker.SuspectsText(suspects) + "\n\n" + CrashMarker.SuspectsQuestion(n),
                            CommonButtons = TaskDialogCommonButtons.Cancel
                        };
                        td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, L.T("Отключить и продолжить", "Disable and continue"),
                            n == 1 ? L.T($"Плагин будет отключён в профиле «{profile.Name}».", $"The plugin will be disabled in profile \"{profile.Name}\".")
                                   : L.T($"Плагины будут отключены в профиле «{profile.Name}».", $"The plugins will be disabled in profile \"{profile.Name}\"."));
                        td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, L.T("Продолжить как есть", "Continue as is"));
                        var answer = td.Show();
                        if (answer == TaskDialogResult.CommandLink1)
                        {
                            foreach (var s in suspects) { profile.Disabled.Add(s.Key); profile.ObjectsOff.Add(s.Key); }
                            PluginStore.SaveDisabled(profile.Name, profile.Disabled, profile.ObjectsOff);
                            PluginStore.Log(Who + L.T(": отключены плагины, на которых падал Revit: ", ": disabled plugins on which Revit crashed: ") + CrashMarker.List(suspects));
                        }
                        else if (answer != TaskDialogResult.CommandLink2) return Result.Cancelled;
                    }

                    if (Session.RhinoMajor == 0)
                    {
                        // Версия Rhino не определена: профиль не применяется наугад, его применит запуск Rhino (RhinoStartup)
                        PluginStore.Log(L.T($"{Who}: версия Rhino не определена ({Session.RhinoSource}) — профиль будет применён при запуске Rhino",
                                            $"{Who}: Rhino version not detected ({Session.RhinoSource}) — the profile will be applied when Rhino starts"));
                    }
                    else
                    {
                        // Повторное нажатие с тем же профилем: файлы уже отключены, ничего не делается и в лог не пишется
                        var errors = PluginStore.Apply(profile, Who, false, out _, out bool skipped);
                        if (!skipped) SharedLibPreloader.Run(L.T("кнопка Grasshopper Профиль", "Grasshopper Profile button"));
                        foreach (var e in errors) PluginStore.Log(Who + ": " + e);
                    }
                }

                var gh = RirCommands.Find(RirCommands.Grasshopper);
                if (gh == null)
                {
                    TaskDialog.Show("RIR_PluginManager", L.T("Не найдена команда Grasshopper в Rhino.Inside.", "The Grasshopper command of Rhino.Inside was not found."));
                    return Result.Failed;
                }

                // Rhino не запущен — сначала Start, Grasshopper откроется сам после загрузки Rhino (с первого нажатия)
                if (!RirLaunch.Post(uiapp, gh, "Grasshopper"))
                {
                    TaskDialog.Show("RIR_PluginManager",
                        L.T("Команда Grasshopper сейчас недоступна. Нажмите Start на вкладке Rhino.Inside и повторите.",
                            "The Grasshopper command is not available now. Click Start on the Rhino.Inside tab and try again."));
                }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                PluginStore.Log(Who + L.T(": ошибка ", ": error ") + ex);
                message = ex.Message;
                return Result.Failed;
            }
        }
    }
}
