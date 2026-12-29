using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.UI;

namespace RIR_PluginManager
{
    /// Поиск команд Rhino.Inside на ленте Revit.
    ///
    /// ID кнопки надстройки Revit строит из вкладки, панели и имени команды:
    /// "CustomCtrl_%CustomCtrl_%&lt;вкладка&gt;%&lt;панель&gt;%&lt;команда&gt;".
    /// У Rhino.Inside вкладка "Rhino.Inside"; в режиме CompactTab кнопка Start стоит на вкладке «Надстройки»
    /// (панель "Rhino.Inside"), а остальные панели появляются после запуска. Панель Rhino называется по ProductName
    /// установленного Rhino. Поэтому ID проверяются по списку кандидатов, а если ни один не найден —
    /// по кнопкам на ленте (имя команды в конце ID). Найденный ID пишется в лог.
    public static class RirCommands
    {
        public const string Rhino = "CommandRhino";
        public const string Grasshopper = "CommandGrasshopper";
        public const string Start = "CommandStart";

        const string Prefix = "CustomCtrl_%CustomCtrl_%";
        const string Tab = "Rhino.Inside";
        static readonly Dictionary<string, string> _found = new Dictionary<string, string>();

        /// Команда Rhino.Inside или null, если её нет на ленте.
        public static RevitCommandId Find(string command)
        {
            if (_found.TryGetValue(command, out var known))
            {
                var id = Lookup(known);
                if (id != null) return id;
                _found.Remove(command);
            }

            foreach (var candidate in Candidates(command))
            {
                var id = Lookup(candidate);
                if (id == null) continue;
                Remember(command, candidate, L.T("по списку", "from the list"));
                return id;
            }

            foreach (var candidate in FromRibbon(command))
            {
                var id = Lookup(candidate);
                if (id == null) continue;
                Remember(command, candidate, L.T("по ленте", "from the ribbon"));
                return id;
            }

            PluginStore.Log(L.T($"Команда Rhino.Inside {command} не найдена на ленте", $"Rhino.Inside command {command} not found on the ribbon"));
            return null;
        }

        static void Remember(string command, string id, string how)
        {
            _found[command] = id;
            PluginStore.Log(L.T($"Команда Rhino.Inside {command}: {id} ({how})", $"Rhino.Inside command {command}: {id} ({how})"));
        }

        static RevitCommandId Lookup(string id)
        {
            try { return RevitCommandId.LookupCommandId(id); }
            catch { return null; }
        }

        static IEnumerable<string> Candidates(string command)
        {
            var tabs = new[] { Tab, "Add-Ins" };
            IEnumerable<string> panels;
            switch (command)
            {
                case Rhino:
                    var list = new List<string>();
                    if (!string.IsNullOrEmpty(Session.RhinoProductName)) list.Add(Session.RhinoProductName);
                    list.Add("Rhinoceros");
                    foreach (var major in new[] { Session.RhinoMajor, 8, 7, 9 }.Where(m => m > 0).Distinct())
                    {
                        list.Add("Rhino " + major);
                        list.Add("Rhinoceros " + major);
                    }
                    panels = list.Distinct();
                    break;
                case Grasshopper:
                    panels = new[] { "Grasshopper" };
                    break;
                default:
                    panels = new[] { "More", Tab };
                    break;
            }
            foreach (var tab in tabs)
                foreach (var panel in panels)
                    yield return $"{Prefix}{tab}%{panel}%{command}";
        }

        /// ID кнопок на ленте Revit, которые заканчиваются на имя команды (через AdWindows, без ссылки на сборку).
        static List<string> FromRibbon(string command)
        {
            var result = new List<string>();
            try
            {
                var cm = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => { try { return a.GetType("Autodesk.Windows.ComponentManager", false); } catch { return null; } })
                    .FirstOrDefault(t => t != null);
                var ribbon = cm?.GetProperty("Ribbon")?.GetValue(null);
                var tabs = ribbon?.GetType().GetProperty("Tabs")?.GetValue(ribbon) as IEnumerable;
                if (tabs == null) return result;
                var suffix = "%" + command;
                foreach (var tab in tabs)
                    Walk(tab, 0, id =>
                    {
                        if (id.StartsWith(Prefix, StringComparison.Ordinal) && id.EndsWith(suffix, StringComparison.Ordinal) && !result.Contains(id))
                            result.Add(id);
                    });
            }
            catch (Exception ex) { PluginStore.Log(L.T("Поиск команд на ленте: ", "Searching the ribbon for commands: ") + ex.Message); }
            return result;
        }

        static void Walk(object node, int depth, Action<string> onId)
        {
            if (node == null || depth > 8) return;
            var type = node.GetType();
            try
            {
                if (type.GetProperty("Id")?.GetValue(node) is string id && id.Length > 0) onId(id);
            }
            catch { }
            foreach (var name in new[] { "Panels", "Source", "Items" })
            {
                object child;
                try { child = type.GetProperty(name)?.GetValue(node); }
                catch { continue; }
                if (child == null || child is string) continue;
                if (child is IEnumerable many)
                    foreach (var item in many) Walk(item, depth + 1, onId);
                else Walk(child, depth + 1, onId);
            }
        }
    }
}
