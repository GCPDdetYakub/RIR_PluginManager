using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace RIR_PluginManager
{
    [Transaction(TransactionMode.Manual)]
    public class ShowManagerCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var uiapp = commandData.Application;

            ManagerWindow window;
            try
            {
                window = new ManagerWindow();
                new System.Windows.Interop.WindowInteropHelper(window) { Owner = uiapp.MainWindowHandle };
            }
            catch (Exception ex)
            {
                PluginStore.Log("ManagerWindow error: " + ex);
                message = ex.Message;
                return Result.Failed;
            }
            if (window.ShowDialog() != true) return Result.Cancelled;

            string command = window.Next switch
            {
                NextAction.Rhino => RirCommands.Rhino,
                NextAction.Grasshopper => RirCommands.Grasshopper,
                _ => null
            };
            if (command == null) return Result.Succeeded;

            // Команда RiR запустится сразу после завершения этой команды
            try
            {
                var id = RirCommands.Find(command);
                if (id == null)
                {
                    TaskDialog.Show("RIR_PluginManager",
                        L.T("Не найдена команда Rhino.Inside:\n", "Rhino.Inside command not found:\n") + command +
                        L.T("\n\nПлагины уже применены, нажмите кнопку Rhino или Grasshopper вручную.",
                            "\n\nPlugins have been applied; click the Rhino or Grasshopper button manually."));
                    return Result.Succeeded;
                }
                // Rhino ещё не запущен: сначала Start, команда — сама после загрузки Rhino
                if (!RirLaunch.Post(uiapp, id, window.Next == NextAction.Rhino ? "Rhino" : "Grasshopper"))
                {
                    TaskDialog.Show("RIR_PluginManager",
                        L.T("Плагины применены, но команда Rhino.Inside сейчас недоступна.\n\nНажмите Start на вкладке Rhino.Inside, затем Rhino или Grasshopper.",
                            "Plugins applied, but the Rhino.Inside command is not available now.\n\nClick Start on the Rhino.Inside tab, then Rhino or Grasshopper."));
                }
            }
            catch (Exception ex)
            {
                PluginStore.Log("PostCommand error: " + ex.Message);
                TaskDialog.Show("RIR_PluginManager", L.T("Не удалось запустить команду Rhino.Inside: ", "Could not start the Rhino.Inside command: ") + ex.Message);
            }
            return Result.Succeeded;
        }
    }
}
