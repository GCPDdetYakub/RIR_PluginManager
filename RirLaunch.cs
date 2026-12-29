using System;
using System.Linq;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;

namespace RIR_PluginManager
{
    /// Запуск команды Rhino.Inside (Grasshopper или Rhino), когда Rhino ещё не запущен.
    /// UIApplication.CanPostCommand отвечает «да» для любой зарегистрированной команды, поэтому по нему нельзя понять,
    /// запущен ли Rhino (журнал Revit 11.11: «cannot be invoked in this context»). Признак — загружен RhinoCommon.
    /// Если Rhino не запущен: PostCommand(Start); на первом Idling Revit, когда RhinoCommon уже загружен, — PostCommand(команда).
    /// Start возвращает управление, когда Rhino готов, а Idling приходит только после него, поэтому отдельно ждать
    /// готовности не нужно. RhinoApp.Idle не годится: внутри Revit оно не приходит, пока окна Rhino не активны.
    /// 60 с — предел до появления RhinoCommon: Rhino не начал загружаться — ожидание отменяется,
    /// сообщение на экране и строка в лог.
    public static class RirLaunch
    {
        static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
        static UIApplication _app;
        static RevitCommandId _command;
        static string _what;
        static DateTime _startedUtc;
        static bool _armed;

        /// Rhino запущен внутри Revit: в процессе загружен RhinoCommon.
        public static bool RhinoRunning() =>
            AppDomain.CurrentDomain.GetAssemblies().Any(a => { try { return a.GetName().Name == "RhinoCommon"; } catch { return false; } });

        /// Rhino запущен — сразу PostCommand(command). Не запущен — Start, а команда после загрузки Rhino.
        /// false — ни команду, ни Start вызвать нельзя (кнопки Rhino.Inside нет на ленте).
        public static bool Post(UIApplication app, RevitCommandId command, string what)
        {
            if (RhinoRunning())
            {
                Stop();                                 // прежнее ожидание больше не нужно: команда вызывается сейчас
                app.PostCommand(command);
                return true;
            }
            var start = RirCommands.Find(RirCommands.Start);
            if (start == null || !app.CanPostCommand(start)) return false;
            app.PostCommand(start);
            Arm(app, command, what);
            return true;
        }

        static void Arm(UIApplication app, RevitCommandId command, string what)
        {
            Stop();
            _app = app;
            _command = command;
            _what = what;
            _startedUtc = DateTime.UtcNow;
            _armed = true;
            app.Idling += OnIdling;
            PluginStore.Log(L.T($"Rhino не запущен: запуск Rhino, {what} откроется после его загрузки",
                                $"Rhino is not running: starting Rhino, {what} will open once it has loaded"));
        }

        static void OnIdling(object sender, IdlingEventArgs e)
        {
            if (!_armed) return;
            try
            {
                // Сначала проверка RhinoCommon, потом предел: Start загружает Rhino, не отдавая управления,
                // и первый Idling после него может прийти позже 60 с
                if (RhinoRunning())
                {
                    var app = _app;
                    var command = _command;
                    var waited = (DateTime.UtcNow - _startedUtc).TotalSeconds;
                    Stop();
                    app.PostCommand(command);
                    PluginStore.Log(L.T($"Rhino загружен ({waited:0.0} с): открывается {_what}", $"Rhino loaded ({waited:0.0} s): opening {_what}"));
                    return;
                }
                if (DateTime.UtcNow - _startedUtc > Timeout)
                {
                    Stop();
                    PluginStore.Log(L.T($"Rhino не начал загружаться за {Timeout.TotalSeconds:0} с: {_what} не открыт",
                                        $"Rhino did not start loading within {Timeout.TotalSeconds:0} s: {_what} was not opened"));
                    TaskDialog.Show("RIR_PluginManager",
                        L.T($"Rhino не начал загружаться за {Timeout.TotalSeconds:0} с, {_what} не открыт. Нажмите Start на вкладке Rhino.Inside и повторите.",
                            $"Rhino did not start loading within {Timeout.TotalSeconds:0} s, {_what} was not opened. Click Start on the Rhino.Inside tab and try again."));
                    return;
                }
                e.SetRaiseWithoutDelay();               // ждать, не дожидаясь движения мыши
            }
            catch (Exception ex)
            {
                Stop();
                PluginStore.Log(L.T("Запуск после загрузки Rhino: ошибка ", "Command after Rhino start: error ") + ex.Message);
            }
        }

        static void Stop()
        {
            if (_app != null) { try { _app.Idling -= OnIdling; } catch { } }
            _armed = false;
            _app = null;
        }
    }
}
