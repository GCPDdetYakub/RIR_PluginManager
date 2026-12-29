using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace RIR_PluginManager
{
    /// Окно Plugin Manager: шапка (пазл, название, строка версий, RU | EN, закрыть), слева разделы «Плагины» и «Настройки»,
    /// внизу строка состояния. Без системной рамки; размер меняется за любой край и угол (WindowChrome).
    public sealed class ManagerWindow : Window
    {
        internal readonly ManagerModel Model;
        internal readonly ViewState View = new ViewState();
        public NextAction Next { get; private set; } = NextAction.None;

        Border _pageHost;
        StackPanel _footer;
        readonly List<Border> _navItems = new List<Border>();
        PluginsPage _plugins;

        const double DefaultWidth = 1280, DefaultHeight = 820;

        public ManagerWindow()
        {
            Model = new ManagerModel();
            View.SortByResult = !string.Equals(SharedSettings.Get("sort"), "name", StringComparison.OrdinalIgnoreCase);

            Title = "Plugin Manager";
            ShowInTaskbar = false;
            Resources = Theme.Load();
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            Background = Theme.Bg;
            Foreground = Theme.Text;
            FontFamily = Theme.Sans;
            FontSize = 14;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            BorderBrush = Theme.Text;
            BorderThickness = new Thickness(1);
            MinWidth = 1040;
            MinHeight = 640;

            // Изменение размера за все края и углы; заголовок рисуем сами
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                ResizeBorderThickness = new Thickness(6),
                CaptionHeight = 0,
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false
            });

            RestoreGeometry();
            Build();

            SourceInitialized += (s, e) =>
            {
                try { HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc); } catch { }
            };
            StateChanged += (s, e) => BorderThickness = WindowState == WindowState.Maximized ? new Thickness(0) : new Thickness(1);
            Closing += (s, e) => SaveGeometry();
            PreviewKeyDown += OnKey;
            Ui.FastTooltips(this);
        }

        // ================= Построение =================

        void Build()
        {
            var root = new DockPanel { LastChildFill = true };

            var header = BuildHeader();
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            _footer = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 24, 0) };
            var footerBorder = new Border { Height = 32, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Child = _footer };
            DockPanel.SetDock(footerBorder, Dock.Bottom);
            root.Children.Add(footerBorder);

            var nav = BuildNav();
            DockPanel.SetDock(nav, Dock.Left);
            root.Children.Add(nav);

            _pageHost = new Border();
            root.Children.Add(_pageHost);
            Content = root;
            ShowPage(View.Page);
        }

        FrameworkElement BuildHeader()
        {
            var dock = new DockPanel { LastChildFill = true, Margin = new Thickness(12, 0, 24, 0) };
            var border = new Border
            {
                Height = 64,
                Background = Theme.Bg,
                BorderBrush = Theme.Line,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = dock
            };

            var logo = new Border
            {
                Width = 32, Height = 32,
                CornerRadius = new CornerRadius(Theme.RadiusControl),
                Background = Theme.Text,
                Child = Ui.Icon(IconFactory.PuzzlePath, 20, Brushes.White, 1.8),
                Margin = new Thickness(0, 0, 16, 0)
            };
            DockPanel.SetDock(logo, Dock.Left);
            dock.Children.Add(logo);

            var close = FlatButton.IconButton(Ui.IconClose, Theme.Text, L.T("Закрыть (Esc)", "Close (Esc)"), 40, Theme.RadiusControl);
            close.Click += (s, e) => Cancel();
            DockPanel.SetDock(close, Dock.Right);
            dock.Children.Add(close);

            var lang = new Segmented(new[] { "RU", "EN" }, L.English ? 1 : 0) { Margin = new Thickness(0, 0, 16, 0), ToolTip = "Язык / Language" };
            lang.SelectionChanged += (s, e) => SwitchLanguage(lang.Selected == 1 ? L.En : L.Ru);
            DockPanel.SetDock(lang, Dock.Right);
            dock.Children.Add(lang);

            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(Ui.Text("Plugin Manager", 16, Theme.Text, FontWeights.Bold, wrap: false));
            var versions = Ui.Text(Session.HeaderLine(), 11, Theme.Text2, mono: true, wrap: false);
            versions.Margin = new Thickness(0, 2, 0, 0);
            versions.ToolTip = L.T("Версия Rhino: ", "Rhino version: ") + Session.RhinoSource + "\n" + Session.RuntimeText;
            titles.Children.Add(versions);
            dock.Children.Add(titles);

            // Перетаскивание окна за шапку, двойной щелчок — развернуть / вернуть
            border.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2) { ToggleMaximize(); e.Handled = true; return; }
                try { DragMove(); } catch { }
            };
            return border;
        }

        FrameworkElement BuildNav()
        {
            _navItems.Clear();
            var stack = new StackPanel { Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            AddNav(stack, Ui.IconGrid, L.T("Плагины", "Plugins"), 0);
            AddNav(stack, Ui.IconSliders, L.T("Настройки", "Settings"), 1);
            return new Border { Width = 56, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 1, 0), Child = stack };
        }

        void AddNav(StackPanel stack, string icon, string tooltip, int page)
        {
            var item = new Border
            {
                Width = 40, Height = 40,
                CornerRadius = new CornerRadius(Theme.RadiusControl),
                Margin = new Thickness(0, 0, 0, 4),
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                Tag = icon
            };
            item.MouseLeftButtonDown += (s, e) => { ShowPage(page); e.Handled = true; };
            _navItems.Add(item);
            stack.Children.Add(item);
        }

        void PaintNav()
        {
            for (int i = 0; i < _navItems.Count; i++)
            {
                bool on = i == View.Page;
                var item = _navItems[i];
                item.Background = on ? Theme.Surface : Brushes.Transparent;
                item.BorderBrush = Theme.Accent;
                item.BorderThickness = new Thickness(on ? 2 : 0, 0, 0, 0);
                item.Child = Ui.Icon((string)item.Tag, 20, on ? Theme.Accent : Theme.Text2, 1.6);
            }
        }

        void ShowPage(int page)
        {
            View.Page = page;
            PaintNav();
            if (page == 1)
            {
                _plugins = null;
                _pageHost.Child = new SettingsPage(this);
            }
            else
            {
                _plugins = new PluginsPage(this);
                _pageHost.Child = _plugins;
            }
            UpdateFooter();
        }

        /// Нижняя строка: время проверки, счётчики статусов, IconFix (группы B, C), общие библиотеки.
        internal void UpdateFooter()
        {
            if (_footer == null) return;
            _footer.Children.Clear();
            TextBlock T(string text)
            {
                var t = Ui.Text(text, 11, Theme.Text2, mono: true, wrap: false);
                t.Margin = new Thickness(0, 0, 20, 0);
                return t;
            }
            _footer.Children.Add(T(L.T("ПРОВЕРКА: ", "CHECK: ") + (Model.Checking ? "…" : Model.CheckedAt?.ToString("HH:mm") ?? "—")));
            if (Model.CheckedAt != null)
            {
                var counts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 0) };
                for (int cat = 0; cat <= 3; cat++)
                {
                    var brush = cat == 0 ? Theme.Error : cat == 1 ? Theme.Warning : cat == 2 ? Theme.Info : Theme.Ok;
                    var dot = Ui.Dot(brush, 7);
                    dot.Margin = new Thickness(0, 0, 5, 0);
                    counts.Children.Add(dot);
                    var n = Ui.Text(Model.CountLevel(cat).ToString(), 11, Theme.Text2, mono: true, wrap: false);
                    n.Margin = new Thickness(0, 0, 12, 0);
                    counts.Children.Add(n);
                }
                _footer.Children.Add(counts);
            }
            if (!Session.IsNetFramework)
                _footer.Children.Add(T("ICONFIX: " + (Model.IconFixSetting ? L.T("ВКЛ", "ON") : L.T("ВЫКЛ", "OFF"))));
            _footer.Children.Add(T(L.T("ОБЩИЕ БИБЛИОТЕКИ: ", "SHARED LIBRARIES: ") + (Model.PreloadSetting ? L.T("ВКЛ", "ON") : L.T("ВЫКЛ", "OFF"))));
        }

        // ================= Язык =================

        async void SwitchLanguage(string lang)
        {
            if (lang == L.Setting) return;
            try { L.Save(lang); }
            catch (Exception ex)
            {
                Dialog.Show(this, "RIR_PluginManager", ex.Message, new[] { "OK" });
                return;
            }
            PluginStore.Log(L.T("Язык интерфейса: русский", "Interface language: English") + L.T(" (надписи на ленте сменятся после перезапуска Revit)", " (ribbon labels change after restarting Revit)"));
            // Окно перестраивается на новом языке с теми же отметками, фильтром и выбранным плагином.
            // Тексты замечаний проверки и названия, составленные надстройкой, были получены на прежнем языке —
            // пересобрать их: названия сразу, проверку — заново (метаданные файлов уже в кэше, это быстро).
            Model.RefreshNames();
            Build();
            if (Model.CheckedAt == null) return;
            try
            {
                if (_plugins != null) await _plugins.RunCheck();
                else { await Model.RunCheck(); UpdateFooter(); }
            }
            catch (Exception ex) { PluginStore.Log("Recheck after language switch: " + ex.Message); }
        }

        // ================= Применение =================

        internal void Cancel()
        {
            DialogResult = false;
        }

        internal void Finish(NextAction next)
        {
            // Включены плагины, на которых Revit уже падал при загрузке или открытии Grasshopper — предупредить
            if (!Model.GrasshopperLoaded)
            {
                var risky = Model.EnabledSuspects();
                if (risky.Count > 0)
                {
                    // Кнопки в одну строку: «Назад к списку» слева, справа «Продолжить как есть» и главная «Отключить и продолжить»
                    int answer = Dialog.Show(this, CrashMarker.SuspectsTitle(risky.Count),
                        CrashMarker.SuspectsText(risky) + "\n\n" + CrashMarker.SuspectsQuestion(risky.Count),
                        new[] { L.T("Назад к списку", "Back to the list"), L.T("Продолжить как есть", "Continue as is"), L.T("Отключить и продолжить", "Disable and continue") },
                        primary: 2, left: 1);
                    if (answer == 0 || answer < 0) return;
                    if (answer == 2) Model.DisableSuspects();
                }
            }

            List<string> errors;
            try { errors = Model.Apply(); }
            catch (Exception ex)
            {
                Dialog.Show(this, L.T("Не удалось сохранить профиль", "Could not save the profile"), ex.Message, new[] { "OK" });
                return;
            }
            if (errors.Count > 0)
            {
                var text = string.Join(Environment.NewLine, errors.Take(15));
                if (errors.Count > 15) text += Environment.NewLine + L.T($"... и ещё {errors.Count - 15} (см. лог в папке logs)", $"... and {errors.Count - 15} more (see the log in the logs folder)");
                foreach (var e in errors) PluginStore.Log("Apply: " + e);
                Dialog.Show(this, L.T("Часть файлов обработать не удалось", "Some files could not be processed"), text, new[] { "OK" });
            }

            Next = next;
            DialogResult = true;
        }

        // ================= Клавиатура =================

        [DllImport("user32.dll")]
        static extern uint MapVirtualKey(uint uCode, uint uMapType);

        static uint ScanCodeOf(Key key)
        {
            try { return MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(key), 0); }
            catch { return 0; }
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (!DropDown.CloseOpen()) Cancel();      // сначала закрыть открытый список
                e.Handled = true;
                return;
            }
            if (e.OriginalSource is TextBox || e.OriginalSource is DropDown || e.OriginalSource is FlatButton) return;
            if (Keyboard.Modifiers != ModifierKeys.None || _plugins == null || View.Page != 0) return;
            var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
            if (_plugins.HandleKey(key, ScanCodeOf(key))) e.Handled = true;
        }

        // ================= Размер и положение =================

        void ToggleMaximize() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        void RestoreGeometry()
        {
            var work = SystemParameters.WorkArea;
            Width = Math.Min(DefaultWidth, Math.Max(MinWidth, work.Width * 0.95));
            Height = Math.Min(DefaultHeight, Math.Max(MinHeight, work.Height * 0.95));
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            var g = SharedSettings.GetNumbers("window");
            if (g == null || g.Length < 4) return;
            double left = g[0], top = g[1], width = Math.Max(MinWidth, g[2]), height = Math.Max(MinHeight, g[3]);
            // Положение за пределами экранов (монитор отключён) — открыть по центру Revit
            var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                                  SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            var titleBar = new Rect(left + 40, top, Math.Max(1, width - 80), 40);
            Width = width;
            Height = height;
            if (screen.IntersectsWith(titleBar) && screen.Contains(new Point(left + width / 2, top + 20)))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = left;
                Top = top;
            }
            if (g.Length >= 5 && g[4] > 0) Loaded += (s, e) => WindowState = WindowState.Maximized;
        }

        void SaveGeometry()
        {
            try
            {
                var r = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
                if (r.IsEmpty || r.Width <= 0) return;
                SharedSettings.SetNumbers("window", r.Left, r.Top, r.Width, r.Height, WindowState == WindowState.Maximized ? 1 : 0);
            }
            catch { }
        }

        // Развёрнутое окно без системной рамки не должно закрывать панель задач и выходить за край монитора
        const int WM_GETMINMAXINFO = 0x0024;

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct MINMAXINFO { public POINT Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != WM_GETMINMAXINFO) return IntPtr.Zero;
            try
            {
                var mmi = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO));
                var monitor = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
                if (monitor != IntPtr.Zero)
                {
                    var info = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) };
                    if (GetMonitorInfo(monitor, ref info))
                    {
                        mmi.MaxPosition.X = info.Work.Left - info.Monitor.Left;
                        mmi.MaxPosition.Y = info.Work.Top - info.Monitor.Top;
                        mmi.MaxSize.X = info.Work.Right - info.Work.Left;
                        mmi.MaxSize.Y = info.Work.Bottom - info.Work.Top;
                        Marshal.StructureToPtr(mmi, lParam, true);
                    }
                }
            }
            catch { }
            return IntPtr.Zero;   // минимальный размер задаёт WPF (MinWidth, MinHeight)
        }
    }
}
