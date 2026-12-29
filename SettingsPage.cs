using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RIR_PluginManager
{
    /// Экран «Настройки»: 01 профиль по умолчанию, 02 новейшие общие библиотеки, 03 IconFix (группы B и C), «О программе».
    /// Изменения сохраняются сразу.
    internal sealed class SettingsPage : ScrollViewer
    {
        readonly ManagerWindow _w;
        ManagerModel M => _w.Model;
        TextBlock _preloadWarn, _iconFixWarn, _updateResult;
        FlatButton _updateButton;

        public SettingsPage(ManagerWindow window)
        {
            _w = window;
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Focusable = false;

            var stack = new StackPanel { Margin = new Thickness(24, 20, 24, 16) };
            stack.Children.Add(BuildSettings());
            var about = BuildAbout();
            about.Margin = new Thickness(0, 12, 0, 0);
            stack.Children.Add(about);
            Content = stack;
        }

        static Border Section(string caption, out StackPanel body)
        {
            body = new StackPanel();
            var head = Ui.Caption(caption);
            head.Margin = new Thickness(0, 0, 0, 12);
            body.Children.Add(head);
            body.Children.Add(Ui.HLine(Theme.LineStrong));
            return new Border
            {
                Background = Theme.Surface,
                BorderBrush = Theme.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Theme.RadiusCard),
                Padding = new Thickness(20, 16, 20, 16),
                Child = body
            };
        }

        /// Пункт настроек: номер, заголовок, подсказка, (дополнительно) строка статуса и предупреждение; справа — элемент управления.
        static Border Item(string number, string title, string hint, FrameworkElement control, double controlWidth, params UIElement[] extra)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(controlWidth + 16) });
            var num = Ui.Text(number, 12, Theme.Text2, mono: true);
            num.VerticalAlignment = VerticalAlignment.Top;
            num.Margin = new Thickness(0, 2, 0, 0);
            g.Children.Add(num);
            var text = new StackPanel();
            text.Children.Add(Ui.Text(title, 14, Theme.Text, FontWeights.SemiBold));
            var h = Ui.Text(hint, 12, Theme.Text2);
            h.Margin = new Thickness(0, 4, 0, 0);
            h.LineHeight = 17;
            text.Children.Add(h);
            foreach (var e in extra) text.Children.Add(e);
            Grid.SetColumn(text, 1);
            g.Children.Add(text);
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(control, 2);
            g.Children.Add(control);
            return new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 10, 0, 10), Child = g };
        }

        static TextBlock Warn()
        {
            var t = Ui.Text("", 13, Theme.Rust);
            t.Margin = new Thickness(0, 6, 0, 0);
            t.Visibility = Visibility.Collapsed;
            return t;
        }

        FrameworkElement BuildSettings()
        {
            var section = Section(L.T("Настройки", "Settings"), out var body);

            // 01 Профиль по умолчанию
            var profiles = new DropDown(36, Theme.RadiusControl) { Width = 240 };
            var names = M.Profiles();
            profiles.SetItems(names, Math.Max(0, names.FindIndex(n => string.Equals(n, M.DefaultProfile, StringComparison.OrdinalIgnoreCase))));
            profiles.SelectionChanged += (s, e) =>
            {
                try { M.SetDefaultProfile(profiles.SelectedText); }
                catch (Exception ex) { Dialog.Show(_w, L.T("Не удалось сохранить настройку", "Could not save the setting"), ex.Message, new[] { "OK" }); }
            };
            body.Children.Add(Item("01", L.T("Профиль по умолчанию", "Default profile"),
                L.T("Выбранный профиль будет применён автоматически при запуске Grasshopper через «Grasshopper Профиль».",
                    "The selected profile will be applied automatically when Grasshopper is started with \"Grasshopper Profile\"."),
                profiles, 240));

            // 02 Новейшие общие библиотеки
            _preloadWarn = Warn();
            var preload = new TriBox(M.PreloadSetting ? CheckState.On : CheckState.Off);
            preload.Click += (s, e) =>
            {
                try { M.SetPreload(!M.PreloadSetting); }
                catch (Exception ex) { Dialog.Show(_w, L.T("Не удалось сохранить настройку", "Could not save the setting"), ex.Message, new[] { "OK" }); }
                preload.State = M.PreloadSetting ? CheckState.On : CheckState.Off;
                UpdateWarnings();
                _w.UpdateFooter();
            };
            body.Children.Add(Item("02", L.T("Новейшие общие библиотеки", "Newest shared libraries"),
                L.T("Если несколько плагинов используют одну и ту же библиотеку, загружается самая новая.",
                    "If several plugins use the same library, the newest version is loaded."),
                preload, 20, _preloadWarn));

            // 03 IconFix — только группы B и C (на .NET Framework старые иконки читаются сами)
            if (!Session.IsNetFramework)
            {
                _iconFixWarn = Warn();
                var status = Ui.Text("", 11, Theme.Ok, mono: true);
                status.Margin = new Thickness(0, 6, 0, 0);
                if (IconFix.Active)
                {
                    status.Text = L.T($"● РАБОТАЕТ · ВОССТАНОВЛЕНО {IconFix.Restored} · ОШИБОК {IconFix.Failed}",
                                      $"● ACTIVE · RESTORED {IconFix.Restored} · ERRORS {IconFix.Failed}");
                }
                else if (!App.IconFixAtStart)
                {
                    status.Text = L.T("● ВЫКЛЮЧЕН", "● OFF");
                    status.Foreground = Theme.Text2;
                }
                else
                {
                    status.Text = "● " + IconFix.Status.ToUpper();
                    status.Foreground = Theme.Error;
                }
                var iconFix = new TriBox(M.IconFixSetting ? CheckState.On : CheckState.Off);
                iconFix.Click += (s, e) =>
                {
                    try { M.SetIconFix(!M.IconFixSetting); }
                    catch (Exception ex) { Dialog.Show(_w, L.T("Не удалось сохранить настройку", "Could not save the setting"), ex.Message, new[] { "OK" }); }
                    iconFix.State = M.IconFixSetting ? CheckState.On : CheckState.Off;
                    UpdateWarnings();
                    _w.UpdateFooter();
                };
                body.Children.Add(Item("03", "IconFix",
                    L.T("Старые плагины хранят иконки компонентов в формате, который современный .NET больше не читает. Без этой настройки такие компоненты в Grasshopper останутся без значков.",
                        "Old plugins store component icons in a format that modern .NET can no longer read. Without this setting such components in Grasshopper have no icons."),
                    iconFix, 20, status, _iconFixWarn));
            }
            UpdateWarnings();
            return section;
        }

        void UpdateWarnings()
        {
            _preloadWarn.Text = L.T("Rhino в этом сеансе уже запущен: изменение применится после перезапуска Revit.",
                                    "Rhino has already started in this session: the change will take effect after restarting Revit.");
            _preloadWarn.Visibility = M.PreloadPending ? Visibility.Visible : Visibility.Collapsed;
            if (_iconFixWarn != null)
            {
                _iconFixWarn.Text = L.T("IconFix изменён: изменение применится после перезапуска Revit.", "IconFix changed: the change will take effect after restarting Revit.");
                _iconFixWarn.Visibility = M.IconFixPending ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        FrameworkElement BuildAbout()
        {
            var section = Section(L.T("О программе", "About"), out var body);
            var title = Ui.Text("Plugin Manager v" + UpdateCheck.CurrentText, 16, Theme.Text, FontWeights.Bold);
            title.Margin = new Thickness(0, 12, 0, 0);
            body.Children.Add(title);

            // Пути — полностью, без %APPDATA%; длинный путь переносится, не обрезается
            body.Children.Add(PathRow(L.T("Данные", "Data"), PluginStore.DataDir, 8));
            body.Children.Add(PathRow(L.T("Профили", "Profiles"), PluginStore.ProfilesDir, 6));
            body.Children.Add(PathRow(L.T("Логи", "Logs"), PluginStore.LogsDir, 6));

            var row = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            _updateButton = new FlatButton(L.T("Проверить обновления", "Check for updates"), FlatButton.Kind.Outline, 36);
            _updateButton.Click += async (s, e) =>
            {
                _updateButton.IsEnabled = false;
                _updateResult.Text = L.T("Проверка…", "Checking…");
                _updateResult.Foreground = Theme.Text2;
                _updateResult.Cursor = null;
                _updateResult.TextDecorations = null;
                var r = await UpdateCheck.CheckAsync();
                _updateButton.IsEnabled = true;
                switch (r.Outcome)
                {
                    case UpdateCheck.Outcome.Newer:
                        _updateResult.Text = L.T($"Доступна v{r.Version} ↗", $"v{r.Version} is available ↗");
                        _updateResult.Foreground = Theme.Rust;
                        _updateResult.Cursor = Cursors.Hand;
                        _updateResult.TextDecorations = TextDecorations.Underline;
                        _updateResult.Tag = r.Url;
                        _updateResult.ToolTip = r.Url;
                        break;
                    case UpdateCheck.Outcome.Latest:
                        _updateResult.Text = L.T("Установлена последняя версия", "The latest version is installed");
                        _updateResult.Foreground = Theme.Text2;
                        _updateResult.Tag = null;
                        break;
                    default:
                        _updateResult.Text = L.T("Не удалось проверить обновления", "Could not check for updates");
                        _updateResult.Foreground = Theme.Rust;
                        _updateResult.Tag = null;
                        _updateResult.ToolTip = r.Error;
                        break;
                }
            };
            row.Children.Add(_updateButton);
            _updateResult = Ui.Text("", 13, Theme.Text2, wrap: false);
            _updateResult.Margin = new Thickness(12, 0, 0, 0);
            _updateResult.MouseLeftButtonUp += (s, e) => { if (_updateResult.Tag is string url) UpdateCheck.Open(url); };
            row.Children.Add(_updateResult);
            var link = Ui.Text("GitHub ↗", 13, Theme.Text, wrap: false);
            link.TextDecorations = TextDecorations.Underline;
            link.Cursor = Cursors.Hand;
            link.Margin = new Thickness(16, 0, 0, 0);
            link.ToolTip = UpdateCheck.RepoUrl;
            link.MouseEnter += (s, e) => link.Foreground = Theme.Accent;
            link.MouseLeave += (s, e) => link.Foreground = Theme.Text;
            link.MouseLeftButtonUp += (s, e) => UpdateCheck.Open(UpdateCheck.RepoUrl);
            row.Children.Add(link);
            body.Children.Add(row);
            return section;
        }

        static FrameworkElement PathRow(string label, string path, double top)
        {
            var g = new Grid { Margin = new Thickness(0, top, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 72 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var l = Ui.Text(label, 14, Theme.Text2, wrap: false);
            l.Margin = new Thickness(0, 0, 12, 0);
            g.Children.Add(l);
            // Перенос после «\»: в пути нет пробелов, поэтому после каждой косой черты — точка переноса нулевой ширины
            var p = Ui.Text((path ?? "").Replace("\\", "\\\u200B"), 12, Theme.Text, mono: true);
            p.ToolTip = path;
            p.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetColumn(p, 1);
            g.Children.Add(p);
            var open = new FlatButton(L.T("Открыть папку", "Open folder"), FlatButton.Kind.Outline, 36);
            open.Click += (s, e) => UpdateCheck.OpenFolder(path);
            Grid.SetColumn(open, 2);
            g.Children.Add(open);
            return g;
        }
    }
}
