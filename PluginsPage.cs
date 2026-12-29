using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace RIR_PluginManager
{
    /// Состояние вида, которое сохраняется при перестройке окна после смены языка.
    internal sealed class ViewState
    {
        public int Page;                    // 0 — плагины, 1 — настройки
        public bool SortByResult = true;
        public int Filter;                  // 0 все, 1 с замечаниями, 2 отключённые
        public string Search = "";
        public string SelectedKey;
        public double Scroll;
    }

    /// Экран «Плагины»: счётчик, проверка, профиль, фильтры, таблица с подстроками, полоса прокрутки, карточка плагина.
    internal sealed class PluginsPage : Grid
    {
        readonly ManagerWindow _w;
        ManagerModel M => _w.Model;
        ViewState V => _w.View;

        // Ширины колонок. ВКЛ — постоянная; ПЛАГИН, ИСТОЧНИК, ФАЙЛОВ — заданные пользователем (сохраняются);
        // ОТМЕТКИ — остаток ширины таблицы. _d* — заданные ширины, _w* — фактические (при узкой таблице меньше заданных).
        const double WCheck = 52;
        double _dPlugin = 320, _dSource = 112, _dFiles = 84;
        double _wPlugin = 320, _wSource = 112, _wFiles = 84, _wMarks = 160;
        double _minSource, _minFiles, _minMarks, _minPlugin;

        // Ширина правой карточки (вместе с отступом справа): 360 … половина окна, по умолчанию 440
        const double CardMin = 360, CardDefault = 440;
        double _cardWidth = CardDefault;
        TextBlock _cardTitle;
        string _cardTitleText;
        readonly List<Grid> _columnGrids = new List<Grid>();

        TextBlock _counter, _counterCaption;
        FlatButton _check;
        DropDown _profiles;
        StackPanel _banners;
        StackPanel _categories;
        Grid _header;
        StackPanel _body;
        ScrollViewer _scroll;
        ScrollMap _map;
        Border _table;
        Border _card;
        TextBox _search;
        readonly List<(PluginItem item, Border row)> _mainRows = new List<(PluginItem, Border)>();
        bool _switchingProfile;

        // Автопрокрутка средней кнопкой
        DispatcherTimer _autoTimer;
        double _autoAnchorY;

        public PluginsPage(ManagerWindow window)
        {
            _w = window;
            LoadColumnWidths();
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(CardDefault) });
            try { var c = SharedSettings.GetNumbers("card"); if (c != null && c.Length > 0) _cardWidth = Math.Max(CardMin, c[0]); } catch { }

            var main = BuildMain();
            SetColumn(main, 0);
            Children.Add(main);

            _card = new Border
            {
                Background = Theme.Surface,
                BorderBrush = Theme.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Theme.RadiusCard),
                Padding = new Thickness(20),
                Margin = new Thickness(0, 20, 24, 16)
            };
            SetColumn(_card, 1);
            Children.Add(_card);
            _card.SizeChanged += (s, e) => { if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 0.5) FitTitle(); };

            // Левый край карточки тянется (курсор ↔): 360 … половина окна; ширина запоминается
            var cardGrip = new Border
            {
                Width = 9,
                Background = Brushes.Transparent,
                Cursor = Cursors.SizeWE,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(-5, 20, 0, 16),
                ToolTip = L.T("Потяните, чтобы изменить ширину карточки", "Drag to change the card width")
            };
            ToolTipService.SetInitialShowDelay(cardGrip, 900);
            SetColumn(cardGrip, 1);
            Panel.SetZIndex(cardGrip, 20);
            double gripStart = 0, width0 = 0;
            cardGrip.MouseLeftButtonDown += (s, e) =>
            {
                gripStart = e.GetPosition(this).X;
                width0 = ColumnDefinitions[1].ActualWidth;
                cardGrip.CaptureMouse();
                e.Handled = true;
            };
            cardGrip.MouseMove += (s, e) =>
            {
                if (!cardGrip.IsMouseCaptured) return;
                _cardWidth = width0 - (e.GetPosition(this).X - gripStart);
                ApplyCardWidth();
            };
            cardGrip.MouseLeftButtonUp += (s, e) =>
            {
                if (!cardGrip.IsMouseCaptured) return;
                cardGrip.ReleaseMouseCapture();
                _cardWidth = ColumnDefinitions[1].ActualWidth;
                try { SharedSettings.SetNumbers("card", _cardWidth); } catch { }
            };
            Children.Add(cardGrip);
            SizeChanged += (s, e) => ApplyCardWidth();

            Loaded += (s, e) =>
            {
                Refresh();
                if (V.Scroll > 0) _scroll.ScrollToVerticalOffset(V.Scroll);
            };
        }

        // ================= Построение =================

        FrameworkElement BuildMain()
        {
            var dock = new DockPanel { Margin = new Thickness(24, 20, 0, 16), LastChildFill = true };

            // Предупреждения: рыжий текст без фона, вверху экрана
            _banners = new StackPanel { Margin = new Thickness(0, 0, 24, 0) };
            DockPanel.SetDock(_banners, Dock.Top);
            dock.Children.Add(_banners);

            var top = BuildTopRow();
            top.Margin = new Thickness(0, 0, 24, 16);
            DockPanel.SetDock(top, Dock.Top);
            dock.Children.Add(top);

            var filters = BuildFilterRow();
            filters.Margin = new Thickness(0, 0, 24, 16);
            DockPanel.SetDock(filters, Dock.Top);
            dock.Children.Add(filters);

            // Таблица и справа от неё полоса прокрутки (в промежутке до карточки)
            var area = new Grid();
            area.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            area.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            _table = BuildTable();
            area.Children.Add(_table);
            _map = new ScrollMap { Margin = new Thickness(0, 73, 0, 0) };   // вровень со строками: категории 36 + шапка 36 + рамка
            _map.Attach(_scroll);
            SetColumn(_map, 1);
            area.Children.Add(_map);
            dock.Children.Add(area);
            return dock;
        }

        FrameworkElement BuildTopRow()
        {
            var row = new DockPanel { LastChildFill = true };

            var counter = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 16, 0) };
            _counter = new TextBlock
            {
                FontFamily = Theme.Mono,
                FontSize = 64,
                FontWeight = FontWeights.Medium,
                Foreground = Theme.Text,
                LineHeight = 52,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Height = 52
            };
            counter.Children.Add(_counter);
            _counterCaption = Ui.Caption("", Theme.Text2);
            _counterCaption.TextWrapping = TextWrapping.NoWrap;
            _counterCaption.Margin = new Thickness(0, 6, 0, 0);
            counter.Children.Add(_counterCaption);
            DockPanel.SetDock(counter, Dock.Left);
            row.Children.Add(counter);

            _check = new FlatButton(L.T("Проверить", "Check"), FlatButton.Kind.Primary, 52)
            {
                Padding = new Thickness(20, 0, 20, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 0, 16, 0),
                ToolTip = L.T("Проверить плагины: файлы читаются без загрузки, на работу Revit это не влияет",
                              "Check plugins: files are read without loading them; this does not affect Revit")
            };
            ((TextBlock)_check.Child).FontSize = 15;
            _check.Click += async (s, e) => await RunCheck();
            DockPanel.SetDock(_check, Dock.Left);
            row.Children.Add(_check);

            // Профиль
            var profile = new Border
            {
                Height = 52,
                VerticalAlignment = VerticalAlignment.Top,
                Background = Theme.Surface,
                BorderBrush = Theme.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Theme.RadiusControl),
                Padding = new Thickness(16, 0, 7, 0)
            };
            var pdock = new DockPanel { LastChildFill = true };
            var plabel = Ui.Caption(L.T("Профиль", "Profile"));
            plabel.TextWrapping = TextWrapping.NoWrap;
            plabel.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(plabel, Dock.Left);
            pdock.Children.Add(plabel);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var add = FlatButton.IconButton(Ui.IconPlus, Theme.Text, L.T("Новый профиль из текущих отметок", "New profile from the current checkmarks"));
            add.Click += (s, e) => NewProfile();
            var rename = FlatButton.IconButton(Ui.IconPencil, Theme.Text, L.T("Переименовать профиль", "Rename profile"));
            rename.Margin = new Thickness(4, 0, 0, 0);
            rename.Click += (s, e) => RenameProfile();
            var delete = FlatButton.IconButton(Ui.IconTrash, Theme.Error, L.T("Удалить профиль", "Delete profile"));
            delete.Margin = new Thickness(4, 0, 0, 0);
            delete.Click += (s, e) => DeleteProfile();
            buttons.Children.Add(add);
            buttons.Children.Add(rename);
            buttons.Children.Add(delete);
            DockPanel.SetDock(buttons, Dock.Right);
            pdock.Children.Add(buttons);
            _profiles = new DropDown(36, Theme.RadiusInner, false, 15)
            {
                ToolTip = L.T("Профиль, который применится в этом сеансе Revit. Профиль по умолчанию задаётся в настройках.",
                              "The profile that will be applied in this Revit session. The default profile is set in Settings."),
                VerticalAlignment = VerticalAlignment.Center
            };
            _profiles.SelectionChanged += (s, e) => OnProfileSelected();
            pdock.Children.Add(_profiles);
            profile.Child = pdock;
            row.Children.Add(profile);
            RefreshProfileList();
            return row;
        }

        FrameworkElement BuildFilterRow()
        {
            var row = new DockPanel { LastChildFill = true };

            var sort = new DropDown(40, Theme.RadiusControl, true, 11) { Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(12, 0, 12, 0) };
            sort.FieldContent = index =>
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(Ui.Icon(Ui.IconSort, 16, Theme.Text, 1.8));
                var t = Ui.Caption(index == 0 ? L.T("По результату", "By result") : L.T("А–Я", "A–Z"), Theme.Text);
                t.TextWrapping = TextWrapping.NoWrap;
                t.Margin = new Thickness(8, 0, 0, 0);
                sp.Children.Add(t);
                return sp;
            };
            sort.SetItems(new[] { L.T("ПО РЕЗУЛЬТАТУ", "BY RESULT"), L.T("А–Я", "A–Z") }, V.SortByResult ? 0 : 1);
            sort.SelectionChanged += (s, e) => { V.SortByResult = sort.Selected == 0; SaveSort(); Rebuild(); };
            DockPanel.SetDock(sort, Dock.Left);
            row.Children.Add(sort);

            var seg = new Segmented(new[] { L.T("Все", "All"), L.T("С замечаниями", "With notes"), L.T("Отключённые", "Disabled") }, V.Filter)
            {
                Margin = new Thickness(0, 0, 8, 0)
            };
            seg.SelectionChanged += (s, e) => { V.Filter = seg.Selected; Rebuild(); };
            DockPanel.SetDock(seg, Dock.Left);
            row.Children.Add(seg);

            var searchBorder = new Border
            {
                Height = 40,
                Background = Theme.Surface,
                BorderBrush = Theme.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Theme.RadiusControl),
                Padding = new Thickness(12, 0, 12, 0),
                MinWidth = 120
            };
            var sdock = new DockPanel();
            var lens = Ui.Icon(Ui.IconSearch, 16, Theme.Text2, 2);
            lens.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(lens, Dock.Left);
            sdock.Children.Add(lens);
            _search = new TextBox { Text = V.Search, FontFamily = Theme.Sans, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            if (_w.Resources.Contains("BareTextBox")) _search.Style = (Style)_w.Resources["BareTextBox"];
            _search.ToolTip = L.T("Поиск по названию плагина", "Search by plugin name");
            _search.TextChanged += (s, e) => { V.Search = _search.Text; Rebuild(); };
            sdock.Children.Add(_search);
            searchBorder.Child = sdock;
            searchBorder.MouseLeftButtonDown += (s, e) => _search.Focus();
            row.Children.Add(searchBorder);
            return row;
        }

        Border BuildTable()
        {
            var border = new Border
            {
                Background = Theme.Surface,
                BorderBrush = Theme.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Theme.RadiusCard),
                SnapsToDevicePixels = true
            };
            var dock = new DockPanel { LastChildFill = true };

            // Строка категорий
            _categories = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            var catBorder = new Border { Height = 36, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = _categories };
            DockPanel.SetDock(catBorder, Dock.Top);
            dock.Children.Add(catBorder);

            // Шапка колонок
            _header = BuildHeader();
            var headerBorder = new Border { Height = 36, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = _header };
            DockPanel.SetDock(headerBorder, Dock.Top);
            dock.Children.Add(headerBorder);

            _body = new StackPanel();
            _scroll = new ScrollViewer
            {
                Content = _body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                CanContentScroll = false
            };
            _scroll.ScrollChanged += (s, e) => V.Scroll = _scroll.VerticalOffset;
            _scroll.PreviewMouseDown += OnBodyMouseDown;
            _scroll.PreviewMouseUp += OnBodyMouseUp;
            _scroll.LostMouseCapture += (s, e) => StopAutoScroll();
            dock.Children.Add(_scroll);

            // Скруглённые углы: содержимое обрезается по рамке
            var clipHost = new Grid { Children = { dock } };
            clipHost.SizeChanged += (s, e) =>
            {
                clipHost.Clip = new RectangleGeometry(new Rect(0, 0, clipHost.ActualWidth, clipHost.ActualHeight), Theme.RadiusCard - 1, Theme.RadiusCard - 1);
                RecomputeWidths();
            };
            border.Child = clipHost;
            return border;
        }

        Grid NewColumnGrid(double height)
        {
            var g = new Grid { Height = height };
            for (int i = 0; i < 5; i++) g.ColumnDefinitions.Add(new ColumnDefinition());
            ApplyWidths(g);
            _columnGrids.Add(g);
            return g;
        }

        /// Ячейка с правой линией-разделителем.
        static Border Cell(UIElement child, int column, Brush line, bool separator = true, HorizontalAlignment align = HorizontalAlignment.Left, Thickness? padding = null)
        {
            if (child is FrameworkElement fe) fe.HorizontalAlignment = align;
            var c = new Border
            {
                Child = child,
                BorderBrush = line,
                BorderThickness = new Thickness(0, 0, separator ? 1 : 0, 0),
                Padding = padding ?? new Thickness(12, 0, 12, 0),
                SnapsToDevicePixels = true
            };
            SetColumn(c, column);
            return c;
        }

        Grid BuildHeader()
        {
            var g = NewColumnGrid(35);
            TextBlock H(string t)
            {
                var tb = Ui.Caption(t, Theme.Text, 11, FontWeights.SemiBold);
                tb.TextWrapping = TextWrapping.NoWrap;
                return tb;
            }
            g.Children.Add(Cell(H(L.T("Вкл", "On")), 0, Theme.Line, padding: new Thickness(16, 0, 4, 0)));
            g.Children.Add(Cell(H(L.T("Плагин", "Plugin")), 1, Theme.Line, padding: new Thickness(32, 0, 8, 0)));
            g.Children.Add(Cell(H(L.T("Источник", "Source")), 2, Theme.Line, align: HorizontalAlignment.Center, padding: new Thickness(4, 0, 4, 0)));
            g.Children.Add(Cell(H(L.T("Файлов", "Files")), 3, Theme.Line, align: HorizontalAlignment.Center, padding: new Thickness(4, 0, 4, 0)));
            g.Children.Add(Cell(H(L.T("Отметки", "Marks")), 4, Theme.Line, separator: false));

            // Захваты разделителей ПЛАГИН|ИСТОЧНИК, ИСТОЧНИК|ФАЙЛОВ, ФАЙЛОВ|ОТМЕТКИ (зона ±4 px)
            for (int col = 1; col <= 3; col++)
            {
                int boundary = col;
                var grip = new Border
                {
                    Width = 9,
                    Background = Brushes.Transparent,
                    Cursor = Cursors.SizeWE,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 0, -5, 0),
                    ToolTip = L.T("Потяните, чтобы изменить ширину; двойной щелчок — по содержимому", "Drag to change the width; double-click to fit the contents")
                };
                ToolTipService.SetInitialShowDelay(grip, 900);
                SetColumn(grip, col);
                Panel.SetZIndex(grip, 10);
                double startX = 0, p0 = 0, s0 = 0, f0 = 0;
                grip.MouseLeftButtonDown += (s, e) =>
                {
                    if (e.ClickCount == 2) { AutoFit(boundary); e.Handled = true; return; }
                    startX = e.GetPosition(_header).X;
                    FreezeWidths();
                    p0 = _dPlugin; s0 = _dSource; f0 = _dFiles;
                    grip.CaptureMouse();
                    e.Handled = true;
                };
                grip.MouseMove += (s, e) =>
                {
                    if (!grip.IsMouseCaptured) return;
                    // Двигается только этот разделитель: колонка слева и соседняя справа меняются на одну и ту же величину,
                    // остальные колонки стоят на месте. Сдвиг считается от ширин в момент нажатия.
                    _dPlugin = p0; _dSource = s0; _dFiles = f0;
                    RecomputeWidths();
                    MoveBoundary(boundary, e.GetPosition(_header).X - startX);
                };
                grip.MouseLeftButtonUp += (s, e) =>
                {
                    if (!grip.IsMouseCaptured) return;
                    grip.ReleaseMouseCapture();
                    SaveColumnWidths();
                };
                g.Children.Add(grip);
            }
            return g;
        }

        static double Clamp(double v, double min, double max) => Math.Max(min, Math.Min(Math.Max(min, max), v));

        double InnerWidth() => Math.Max(0, _table.ActualWidth - 2);

        void ApplyWidths(Grid g)
        {
            g.ColumnDefinitions[0].Width = new GridLength(WCheck);
            g.ColumnDefinitions[1].Width = new GridLength(Math.Max(0, _wPlugin));
            g.ColumnDefinitions[2].Width = new GridLength(Math.Max(0, _wSource));
            g.ColumnDefinitions[3].Width = new GridLength(Math.Max(0, _wFiles));
            g.ColumnDefinitions[4].Width = new GridLength(1, GridUnitType.Star);
        }

        double Actual(int column) => column == 1 ? _wPlugin : column == 2 ? _wSource : _wFiles;
        double MinOf(int column) => column == 1 ? _minPlugin : column == 2 ? _minSource : _minFiles;

        void SetDesired(int column, double width)
        {
            if (column == 1) _dPlugin = width;
            else if (column == 2) _dSource = width;
            else _dFiles = width;
        }

        /// Перед перетаскиванием: заданные ширины = фактическим, чтобы сжатые узким окном колонки не прыгали.
        void FreezeWidths()
        {
            _dPlugin = _wPlugin;
            _dSource = _wSource;
            _dFiles = _wFiles;
        }

        /// Фактические ширины по заданным. ОТМЕТКИ — остаток; если его не хватает до минимума,
        /// сужаются ПЛАГИН, потом ИСТОЧНИК и ФАЙЛОВ — каждая не уже своего заголовка.
        void RecomputeWidths()
        {
            if (_table == null || _table.ActualWidth <= 0) return;
            ComputeMinWidths();
            double avail = InnerWidth() - WCheck;
            double p = Math.Max(_dPlugin, _minPlugin), sw = Math.Max(_dSource, _minSource), f = Math.Max(_dFiles, _minFiles);
            double lack = _minMarks - (avail - p - sw - f);
            if (lack > 0)
            {
                double take = Math.Min(lack, p - _minPlugin); p -= take; lack -= take;
                take = Math.Min(lack, sw - _minSource); sw -= take; lack -= take;
                take = Math.Min(lack, f - _minFiles); f -= take; lack -= take;
            }
            _wPlugin = p; _wSource = sw; _wFiles = f;
            _wMarks = avail - p - sw - f;
            foreach (var g in _columnGrids) ApplyWidths(g);
        }

        void ComputeMinWidths()
        {
            if (_minPlugin > 0) return;
            double Head(string t) => Ui.Measure(t.ToUpper(), 11, true, FontWeights.SemiBold, this);
            _minSource = Head(L.T("Источник", "Source")) + 16;
            _minFiles = Head(L.T("Файлов", "Files")) + 16;
            // ОТМЕТКИ — не уже самой длинной одиночной отметки (составные и «ОТКЛЮЧЁН В REVIT …» — многоточие с подсказкой)
            double Mark(string t) => Ui.Measure(t, 11, true, null, this);
            var longest = new[]
            {
                L.T("ПАДЕНИЕ 28.08", "CRASH 08-28"), L.T("ОТКЛЮЧЁН", "DISABLED"), L.T("ТОЛЬКО ПРОВЕРКА", "CHECK ONLY")
            }.Max(Mark);
            _minMarks = Math.Max(Head(L.T("Отметки", "Marks")), longest) + 24 + 8;
            _minPlugin = Head(L.T("Плагин", "Plugin")) + 48;
        }

        /// Сдвинуть разделитель между колонкой column и соседней справа на d (в пределах минимальных ширин обеих).
        /// Возвращает фактический сдвиг. Справа от ФАЙЛОВ — ОТМЕТКИ (остаток ширины таблицы).
        double MoveBoundary(int column, double d)
        {
            double left = Actual(column);
            double right = column == 3 ? _wMarks : Actual(column + 1);
            double minRight = column == 3 ? _minMarks : MinOf(column + 1);
            d = Clamp(d, MinOf(column) - left, right - minRight);
            if (Math.Abs(d) < 0.01) return 0;
            SetDesired(column, left + d);
            if (column < 3) SetDesired(column + 1, right - d);
            RecomputeWidths();
            return d;
        }

        /// Двойной щелчок по разделителю: колонка слева — по самому длинному значению; разницу забирает соседняя справа.
        void AutoFit(int column)
        {
            ComputeMinWidths();
            double content;
            switch (column)
            {
                case 1:
                    content = M.Items.Select(i => Ui.Measure(i.Name, 14, false, null, this)).DefaultIfEmpty(0).Max() + 10 + 10 + 12 + 18 + 8 + 4;
                    break;
                case 2:
                    var sources = M.Items.Select(i => i.Group.Source).Concat(M.Items.Where(i => i.HasObjects).Select(i => i.Group.ObjectsSource ?? ""));
                    content = sources.Select(t => Ui.Measure(t, 12, true, null, this)).DefaultIfEmpty(0).Max() + 12;
                    break;
                default:
                    content = M.Items.Select(i => Ui.Measure(i.FilesText, 12, true, null, this)).DefaultIfEmpty(0).Max() + 12;
                    break;
            }
            FreezeWidths();
            MoveBoundary(column, Math.Max(content, MinOf(column)) - Actual(column));
            SaveColumnWidths();
        }

        void LoadColumnWidths()
        {
            var w = SharedSettings.GetNumbers("column_widths");      // ПЛАГИН;ИСТОЧНИК;ФАЙЛОВ
            if (w != null && w.Length >= 3)
            {
                _dPlugin = Math.Max(60, w[0]);
                _dSource = Math.Max(40, w[1]);
                _dFiles = Math.Max(40, w[2]);
            }
        }

        void SaveColumnWidths()
        {
            try { SharedSettings.SetNumbers("column_widths", _dPlugin, _dSource, _dFiles); } catch { }
        }

        /// Ширина карточки: заданная, но не меньше 360 и не больше половины окна.
        void ApplyCardWidth()
        {
            double max = Math.Max(CardMin, _w.ActualWidth / 2);
            double width = Math.Max(CardMin, Math.Min(max, _cardWidth));
            if (Math.Abs(ColumnDefinitions[1].Width.Value - width) > 0.5)
                ColumnDefinitions[1].Width = new GridLength(width);
        }

        void SaveSort()
        {
            try { SharedSettings.Set("sort", V.SortByResult ? "result" : "name"); } catch { }
        }

        // ================= Обновление =================

        /// Обновить всё: счётчик, профиль, категории, строки, карточку, нижнюю строку.
        public void Refresh()
        {
            UpdateBanners();
            UpdateCounter();
            UpdateCategories();
            Rebuild();
            _w.UpdateFooter();
        }

        void UpdateBanners()
        {
            _banners.Children.Clear();
            void Add(string text)
            {
                var t = Ui.Text(text, 13, Theme.Rust);
                t.Margin = new Thickness(0, 0, 0, 12);
                _banners.Children.Add(t);
            }
            if (M.GrasshopperLoaded)
                Add(L.T("Grasshopper уже загружен — изменения вступят в силу после перезапуска Revit",
                        "Grasshopper is already loaded — changes will take effect after restarting Revit"));
            else if (!Session.RhinoExact && Session.RhinoMajor == 0)
                Add(L.T($"Версия Rhino не определена ({Session.RhinoSource}). Показан профиль Rhino {Session.RhinoMajorOrDefault}; файлы будут отключены при запуске Rhino по профилю его версии.",
                        $"The Rhino version is not detected ({Session.RhinoSource}). The Rhino {Session.RhinoMajorOrDefault} profile is shown; files will be disabled when Rhino starts, using the profile of its version."));
        }

        void UpdateCounter()
        {
            _counter.Text = M.EnabledCount.ToString();
            _counterCaption.Text = L.T($"ВКЛЮЧЕНО ИЗ {M.Items.Count}", $"ENABLED OF {M.Items.Count}");
        }

        static readonly string[] CategoryNamesRu = { "Не загрузятся", "Возможны проблемы", "К сведению", "Без замечаний" };
        static readonly string[] CategoryNamesEn = { "Will not load", "Possible problems", "For information", "No notes" };

        void UpdateCategories()
        {
            _categories.Children.Clear();
            void Add(int cat)
            {
                var (on, total) = M.CategoryCount(cat);
                var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 24, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
                var box = new TriBox(M.CategoryState(cat)) { IsEnabled = total > 0 };
                box.Click += (s, e) => { M.ToggleCategory(cat); AfterMarksChanged(); };
                sp.Children.Add(box);
                if (cat >= 0)
                {
                    var dot = Ui.Dot(CategoryBrush(cat), 10);
                    dot.Margin = new Thickness(8, 0, 0, 0);
                    sp.Children.Add(dot);
                }
                var count = Ui.Text($"{on}/{total}", 11, Theme.Text2, mono: true, wrap: false);
                count.Margin = new Thickness(8, 0, 0, 0);
                sp.Children.Add(count);
                sp.ToolTip = cat < 0 ? L.T("Все плагины: включить или выключить", "All plugins: enable or disable")
                                     : (L.English ? CategoryNamesEn[cat] : CategoryNamesRu[cat]) + L.T(": включить или выключить", ": enable or disable");
                sp.MouseLeftButtonDown += (s, e) => { if (total > 0) { M.ToggleCategory(cat); AfterMarksChanged(); } e.Handled = true; };
                _categories.Children.Add(sp);
            }
            Add(-2);
            if (M.CheckedAt != null)
                for (int c = 0; c <= 3; c++) Add(c);
        }

        static Brush CategoryBrush(int cat) => cat switch
        {
            0 => Theme.Error,
            1 => Theme.Warning,
            2 => Theme.Info,
            3 => Theme.Ok,
            _ => Theme.Line
        };

        void AfterMarksChanged()
        {
            UpdateCounter();
            UpdateCategories();
            Rebuild();
            _w.UpdateFooter();
        }

        List<PluginItem> Visible()
        {
            IEnumerable<PluginItem> list = M.Items;
            if (V.Filter == 1) list = list.Where(i => (i.Checked && i.Issues.Count > 0) || i.Suspect != null);
            else if (V.Filter == 2) list = list.Where(i => i.State != CheckState.On);
            var q = (V.Search ?? "").Trim();
            // Поиск — по показанному и полному названию, имени папки, имени сборки и названиям наборов объектов
            bool Has(string text) => text != null && text.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0;
            if (q.Length > 0) list = list.Where(i => Has(i.Name) || Has(i.FullName) || Has(i.FolderName) || Has(i.AssemblyName) ||
                                                     i.Sets.Any(x => Has(x.Name) || Has(PluginNames.SetName(x))));
            var byName = StringComparer.CurrentCultureIgnoreCase;
            return V.SortByResult && M.CheckedAt != null
                ? list.OrderBy(i => i.Category < 0 ? 9 : i.Category).ThenBy(i => i.Name, byName).ToList()
                : list.OrderBy(i => i.Name, byName).ToList();
        }

        /// Перестроить строки таблицы (отметки, фильтр, сортировка, раскрытие).
        void Rebuild()
        {
            double keepOffset = _scroll.VerticalOffset;
            _columnGrids.RemoveAll(g => g != _header);
            _body.Children.Clear();
            _mainRows.Clear();
            _rowVisuals.Clear();
            var visible = Visible();

            if (M.Items.Count == 0 || visible.Count == 0)
            {
                var msg = Ui.Text(M.Items.Count == 0
                    ? L.T("Плагины не найдены. Дополнительные папки можно перечислить в файле folders.txt в папке надстройки.",
                          "No plugins found. Extra folders can be listed in folders.txt in the add-in folder.")
                    : L.T("Нет плагинов, подходящих под фильтр.", "No plugins match the filter."), 14, Theme.Text2);
                msg.Margin = new Thickness(16);
                _body.Children.Add(msg);
            }

            var marks = new List<ScrollMap.Mark>();
            double y = 0;
            int lastCat = int.MinValue;
            string lastLetter = null;
            var offsets = new List<(double y, PluginItem item)>();
            foreach (var item in visible)
            {
                offsets.Add((y, item));
                var row = BuildMainRow(item);
                _body.Children.Add(row);
                _mainRows.Add((item, row));
                y += 44;
                if (item.Expanded && item.HasSubRows)
                {
                    _body.Children.Add(BuildSubRow(item, null));
                    foreach (var set in item.Sets) _body.Children.Add(BuildSubRow(item, set));
                    y += 36 * item.SubRowCount;
                }
            }
            double total = Math.Max(1, y);
            foreach (var (top, item) in offsets)
            {
                if (V.SortByResult && M.CheckedAt != null)
                {
                    if (item.Category != lastCat) { marks.Add(new ScrollMap.Mark { Fraction = top / total, Dot = CategoryBrush(item.Category) }); lastCat = item.Category; }
                }
                else
                {
                    var letter = item.Name.Length > 0 ? char.ToUpper(item.Name[0]).ToString() : "";
                    if (letter != lastLetter) { marks.Add(new ScrollMap.Mark { Fraction = top / total, Letter = letter }); lastLetter = letter; }
                }
            }
            _map.SetMarks(marks);
            _scroll.ScrollToVerticalOffset(keepOffset);
            UpdateCard();
        }

        Border BuildMainRow(PluginItem item)
        {
            var g = NewColumnGrid(43);
            bool selected = item.Key == V.SelectedKey;

            var box = new TriBox(item.State) { HorizontalAlignment = HorizontalAlignment.Left };
            box.Click += (s, e) => { V.SelectedKey = item.Key; M.ToggleMain(item); AfterMarksChanged(); };
            ReadOnlyBox(box, item);
            g.Children.Add(Cell(box, 0, Theme.LineSoft, padding: new Thickness(16, 0, 4, 0)));

            // Статус, шеврон (если есть подстроки), название
            var dock = new DockPanel { LastChildFill = true };
            // Пункт из одних объектов не проверяется — пустое кольцо (серая точка — это категория ℹ)
            var dot = Ui.Dot(item.ObjectsOnly ? Brushes.Transparent : item.Checked ? Theme.LevelBrush(item.Level) : Brushes.Transparent, 10);
            if (item.ObjectsOnly)
            {
                dot.Stroke = Theme.Info;
                dot.StrokeThickness = 1.5;
                dot.ToolTip = L.T("Не проверяется: только пользовательские объекты, сборок нет", "Not checked: user objects only, no assemblies");
                ToolTipService.SetInitialShowDelay(dot, Theme.TooltipDelay);
            }
            dot.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(dot, Dock.Left);
            dock.Children.Add(dot);
            var chevronHost = new Border { Width = 18, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Stretch };
            if (item.HasSubRows)
            {
                var chevron = Ui.Icon(Ui.IconChevronRight, 14, Theme.Text2, 2);
                chevron.RenderTransformOrigin = new Point(0.5, 0.5);
                if (item.Expanded) chevron.RenderTransform = new RotateTransform(90);
                chevronHost.Child = chevron;
                chevronHost.Cursor = Cursors.Hand;
                chevronHost.ToolTip = L.T("Сборки и пользовательские объекты (→ / ←)", "Assemblies and user objects (→ / ←)");
                chevronHost.MouseLeftButtonDown += (s, e) => { item.Expanded = !item.Expanded; Select(item); e.Handled = true; };
            }
            DockPanel.SetDock(chevronHost, Dock.Left);
            dock.Children.Add(chevronHost);
            var nameText = Ui.Ellipsis(item.Name, 14);
            if (!string.Equals(item.Name, item.FolderName, StringComparison.Ordinal))
                nameText.ToolTip = item.Name + "\n" + L.T("Папка: ", "Folder: ") + item.FolderName;
            dock.Children.Add(nameText);
            g.Children.Add(Cell(dock, 1, Theme.LineSoft, padding: new Thickness(10, 0, 8, 0)));

            g.Children.Add(Cell(Ui.Ellipsis(item.Group.Source, 12, Theme.Text2, true), 2, Theme.LineSoft, align: HorizontalAlignment.Center, padding: new Thickness(4, 0, 4, 0)));
            g.Children.Add(Cell(Ui.Ellipsis(item.FilesText, 12, Theme.Text, true), 3, Theme.LineSoft, align: HorizontalAlignment.Center, padding: new Thickness(4, 0, 4, 0)));
            var marksText = MarksText(item);
            // Только «только проверка» — серым; падение и отключение — красным
            var marks = Ui.Ellipsis(marksText, 11, item.Suspect == null && !IsDisabledMark(item) ? Theme.Text2 : Theme.Error, true);
            g.Children.Add(Cell(marks, 4, Theme.LineSoft, separator: false));

            return WrapRow(item, g, selected, 44);
        }

        /// Подстрока: set == null — «Сборки», иначе набор объектов («Пользовательские объекты» или «Объекты · <название>»).
        Border BuildSubRow(PluginItem item, ObjectSet set)
        {
            var g = NewColumnGrid(35);
            bool objects = set != null;
            // Флажки подстрок независимы и доступны всегда
            bool on = objects ? item.SetOn(set) : item.Enabled;
            var box = new TriBox(on ? CheckState.On : CheckState.Off) { HorizontalAlignment = HorizontalAlignment.Left };
            box.Click += (s, e) =>
            {
                V.SelectedKey = item.Key;
                if (objects) M.ToggleObjects(item, set);
                else M.ToggleAssemblies(item);
                AfterMarksChanged();
            };
            ReadOnlyBox(box, item);
            g.Children.Add(Cell(box, 0, Theme.LineSoft, padding: new Thickness(16, 0, 4, 0)));

            var name = Ui.Ellipsis(objects ? SetLabel(item, set) : L.T("Сборки", "Assemblies"), 13, on ? Theme.Text2 : Theme.Muted);
            g.Children.Add(Cell(name, 1, Theme.LineSoft, padding: new Thickness(10 + 10 + 12 + 30, 0, 8, 0)));
            var source = objects ? set.Source ?? item.Group.Source : item.Group.Source;
            g.Children.Add(Cell(Ui.Ellipsis(source, 12, Theme.Text2, true), 2, Theme.LineSoft, align: HorizontalAlignment.Center, padding: new Thickness(4, 0, 4, 0)));
            var count = (objects ? set.Files.Count : item.Group.Files.Count).ToString();
            g.Children.Add(Cell(Ui.Ellipsis(count, 12, on ? Theme.Text : Theme.Muted, true), 3, Theme.LineSoft, align: HorizontalAlignment.Center, padding: new Thickness(4, 0, 4, 0)));
            g.Children.Add(Cell(new TextBlock(), 4, Theme.LineSoft, separator: false));

            var row = new Border
            {
                Height = 36,
                BorderBrush = Theme.LineSoft,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Background = Brushes.Transparent,
                Child = g
            };
            row.MouseLeftButtonDown += (s, e) => Select(item, rebuild: false);
            return row;
        }

        Border WrapRow(PluginItem item, Grid g, bool selected, double height)
        {
            var host = new Grid();
            host.Children.Add(g);
            var frame = new Rectangle
            {
                Stroke = Theme.Accent, StrokeThickness = 1, SnapsToDevicePixels = true, IsHitTestVisible = false,
                Margin = new Thickness(0, 0, 0, -1), Visibility = selected ? Visibility.Visible : Visibility.Collapsed
            };
            host.Children.Add(frame);
            var row = new Border
            {
                Height = height,
                BorderBrush = Theme.LineSoft,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Background = selected ? Theme.Selected : Brushes.Transparent,
                Child = host
            };
            row.MouseEnter += (s, e) => { if (item.Key != V.SelectedKey) row.Background = Theme.Hover; };
            row.MouseLeave += (s, e) => { if (item.Key != V.SelectedKey) row.Background = Brushes.Transparent; };
            row.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2 && item.HasSubRows) { item.Expanded = !item.Expanded; Select(item, rebuild: true); return; }
                Select(item, rebuild: false);
            };
            _rowVisuals[item.Key] = (row, frame);
            return row;
        }

        readonly Dictionary<string, (Border row, Rectangle frame)> _rowVisuals = new Dictionary<string, (Border, Rectangle)>(StringComparer.OrdinalIgnoreCase);

        /// Подпись подстроки набора объектов: один свой набор — «Пользовательские объекты», иначе «Объекты · <название>».
        static string SetLabel(PluginItem item, ObjectSet set)
        {
            if (item.Sets.Count == 1 && set.Binding == ObjectBinding.Own) return L.T("Пользовательские объекты", "User objects");
            var name = set.Binding == ObjectBinding.Own && set.Source != PluginStore.UserObjectsLabel ? item.Name : PluginNames.SetName(set);
            return L.T("Объекты · ", "Objects · ") + name;
        }

        void BindObjects(PluginItem objects)
        {
            var targets = M.BindTargets();
            if (targets.Count == 0) return;
            int pick = Dialog.Pick(_w, L.T("Привязать к плагину", "Bind to plugin"),
                L.T($"Объекты «{objects.Name}» станут подстрокой выбранного плагина. Выбор действует во всех версиях Revit.",
                    $"Objects \"{objects.Name}\" become a sub-row of the selected plugin. The choice applies to all Revit versions."),
                targets.Select(t => t.Name + "  ·  " + t.Group.Source).ToList(), 0, L.T("Привязать", "Bind"));
            if (pick < 0) return;
            try
            {
                var target = targets[pick];
                M.Bind(objects, target);
                V.SelectedKey = target.Key;
                var item = M.Items.FirstOrDefault(i => i.Key == target.Key);
                if (item != null) item.Expanded = true;
            }
            catch (Exception ex) { Error(L.T("Не удалось привязать объекты", "Could not bind the objects"), ex); }
            Refresh();
        }

        void UnbindObjects(ObjectSet set)
        {
            try
            {
                M.Unbind(set);
                V.SelectedKey = set.Key;
            }
            catch (Exception ex) { Error(L.T("Не удалось отвязать объекты", "Could not unbind the objects"), ex); }
            Refresh();
        }

        /// "ПАДЕНИЕ 23.10 · ОТКЛЮЧЁН".
        static string MarksText(PluginItem i)
        {
            var parts = new List<string>();
            if (i.Suspect != null)
                parts.Add(L.T($"ПАДЕНИЕ {i.Suspect.WhenUtc.ToLocalTime():dd.MM}", $"CRASH {i.Suspect.WhenUtc.ToLocalTime():MM-dd}"));
            var g = i.Group;
            if (g.DisabledFiles > 0 || (i.ObjectsOnly && g.DisabledObjectFiles > 0))   // по сборкам; у пункта из одних объектов — по объектам
                parts.Add(g.DisabledElsewhere != null ? L.T($"ОТКЛЮЧЁН В {g.DisabledElsewhere.ToUpper()}", $"DISABLED IN {g.DisabledElsewhere.ToUpper()}")
                                                      : L.T("ОТКЛЮЧЁН", "DISABLED"));
            if (g.ReadOnly) parts.Add(L.T("ТОЛЬКО ПРОВЕРКА", "CHECK ONLY"));
            return string.Join(" · ", parts);
        }

        static bool IsDisabledMark(PluginItem i) =>
            i.Group.DisabledFiles > 0 || (i.ObjectsOnly && i.Group.DisabledObjectFiles > 0);

        /// Флажок пункта из папки настроек Grasshopper: неактивен, подсказка объясняет почему.
        static void ReadOnlyBox(TriBox box, PluginItem item)
        {
            if (!item.Group.ReadOnly) return;
            box.IsEnabled = false;
            box.Cursor = Cursors.Arrow;
            box.ToolTip = ReadOnlyText;
            ToolTipService.SetShowOnDisabled(box, true);
        }

        static string ReadOnlyText => L.T("Только проверка: папка из настроек Grasshopper (GrasshopperDeveloperSettings → Library folders). Plugin Manager её плагины не отключает.",
                                          "Check only: a folder from the Grasshopper settings (GrasshopperDeveloperSettings → Library folders). Plugin Manager does not disable its plugins.");

        /// Выбрать плагин: rebuild — перестроить строки (раскрытие изменилось), иначе только перекрасить строки и обновить карточку.
        void Select(PluginItem item, bool rebuild = true)
        {
            if (rebuild)
            {
                V.SelectedKey = item.Key;
                double offset = _scroll.VerticalOffset;
                Rebuild();
                _scroll.ScrollToVerticalOffset(offset);
                return;
            }
            if (V.SelectedKey == item.Key) return;
            if (V.SelectedKey != null && _rowVisuals.TryGetValue(V.SelectedKey, out var old))
            {
                old.row.Background = Brushes.Transparent;
                old.frame.Visibility = Visibility.Collapsed;
            }
            V.SelectedKey = item.Key;
            if (_rowVisuals.TryGetValue(item.Key, out var cur))
            {
                cur.row.Background = Theme.Selected;
                cur.frame.Visibility = Visibility.Visible;
            }
            UpdateCard();
        }

        // ================= Клавиатура =================

        /// ↑/↓ (и W/S по положению клавиши) — выбор строки, Enter/пробел — включить/выключить, → / ← — раскрыть/свернуть.
        public bool HandleKey(Key key, uint scanCode)
        {
            const uint ScanW = 0x11, ScanS = 0x1F;
            var visible = _mainRows.Select(r => r.item).ToList();
            if (visible.Count == 0) return false;
            int index = visible.FindIndex(i => i.Key == V.SelectedKey);
            var current = index >= 0 ? visible[index] : null;

            if (key == Key.Up || scanCode == ScanW) { MoveSelection(visible, index, -1); return true; }
            if (key == Key.Down || scanCode == ScanS) { MoveSelection(visible, index, +1); return true; }
            if (current == null) return false;
            if (key == Key.Enter || key == Key.Space) { M.ToggleMain(current); AfterMarksChanged(); return true; }
            if (key == Key.Right && current.HasSubRows && !current.Expanded) { current.Expanded = true; Select(current); return true; }
            if (key == Key.Left && current.Expanded) { current.Expanded = false; Select(current); return true; }
            return false;
        }

        void MoveSelection(List<PluginItem> visible, int index, int delta)
        {
            int next = index < 0 ? 0 : Math.Max(0, Math.Min(visible.Count - 1, index + delta));
            Select(visible[next], rebuild: false);
            var row = _mainRows.FirstOrDefault(r => r.item == visible[next]).row;
            row?.BringIntoView();
        }

        // ================= Автопрокрутка средней кнопкой =================

        void OnBodyMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Middle) return;
            _autoAnchorY = e.GetPosition(_scroll).Y;
            _scroll.CaptureMouse();
            _scroll.Cursor = Cursors.ScrollNS;
            _autoTimer ??= new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
            _autoTimer.Tick -= OnAutoTick;
            _autoTimer.Tick += OnAutoTick;
            _autoTimer.Start();
            e.Handled = true;                 // строки не выделяются, флажки не переключаются
        }

        void OnBodyMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Middle || _autoTimer == null || !_autoTimer.IsEnabled) return;
            StopAutoScroll();
            e.Handled = true;
        }

        void StopAutoScroll()
        {
            if (_autoTimer == null || !_autoTimer.IsEnabled) return;
            _autoTimer.Stop();
            _scroll.Cursor = null;
            if (_scroll.IsMouseCaptured) _scroll.ReleaseMouseCapture();
        }

        void OnAutoTick(object sender, EventArgs e)
        {
            if (Mouse.MiddleButton != MouseButtonState.Pressed) { StopAutoScroll(); return; }
            double dy = Mouse.GetPosition(_scroll).Y - _autoAnchorY;
            const double dead = 6;
            if (Math.Abs(dy) <= dead) return;
            double speed = Math.Sign(dy) * Math.Pow(Math.Abs(dy) - dead, 1.25) * 0.12;   // растёт с расстоянием
            _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset + speed);
        }

        // ================= Проверка =================

        internal async System.Threading.Tasks.Task RunCheck()
        {
            _check.IsEnabled = false;
            ((TextBlock)_check.Child).Text = L.T("Проверка…", "Checking…");
            _w.UpdateFooter();
            try
            {
                await M.RunCheck();
            }
            catch (Exception ex)
            {
                PluginStore.Log("Check error: " + ex);
                Dialog.Show(_w, L.T("Проверку выполнить не удалось", "The check failed"), ex.Message, new[] { "OK" });
            }
            finally
            {
                ((TextBlock)_check.Child).Text = L.T("Проверить", "Check");
                _check.IsEnabled = true;
            }
            Refresh();
        }

        // ================= Профили =================

        void RefreshProfileList()
        {
            _switchingProfile = true;
            try
            {
                var names = M.Profiles();
                if (!names.Contains(M.ProfileName, StringComparer.OrdinalIgnoreCase)) names.Insert(0, M.ProfileName);
                _profiles.SetItems(names, names.FindIndex(n => string.Equals(n, M.ProfileName, StringComparison.OrdinalIgnoreCase)));
            }
            finally { _switchingProfile = false; }
        }

        void OnProfileSelected()
        {
            if (_switchingProfile) return;
            var name = _profiles.SelectedText;
            if (name == null || name == M.ProfileName) return;
            if (M.Dirty)
            {
                int answer = Dialog.Show(_w, L.T("Отметки изменены", "Checkmarks changed"),
                    L.T($"Отметки плагинов в профиле «{M.ProfileName}» изменены. Сохранить их перед переключением?",
                        $"Plugin checkmarks in profile \"{M.ProfileName}\" have changed. Save them before switching?"),
                    new[] { L.T("Отмена", "Cancel"), L.T("Не сохранять", "Don't save"), L.T("Сохранить", "Save") }, primary: 2, left: 1);
                if (answer == 0 || answer < 0) { RefreshProfileList(); return; }
                if (answer == 2)
                {
                    try { M.SaveMarks(); }
                    catch (Exception ex) { Error(L.T("Не удалось сохранить профиль", "Could not save the profile"), ex); RefreshProfileList(); return; }
                }
            }
            M.SwitchProfile(name);
            Refresh();
        }

        void NewProfile()
        {
            var name = Dialog.Ask(_w, L.T("Новый профиль", "New profile"),
                L.T("Имя нового профиля. В него попадут текущие отметки плагинов.", "Name of the new profile. It will get the current plugin checkmarks."),
                "", n => PluginStore.ValidateProfileName(n), PluginStore.MaxProfileNameLength);
            if (name == null) return;
            try { M.CreateProfile(name); }
            catch (Exception ex) { Error(L.T("Не удалось создать профиль", "Could not create the profile"), ex); }
            RefreshProfileList();
            _w.UpdateFooter();
        }

        void RenameProfile()
        {
            var old = M.ProfileName;
            var name = Dialog.Ask(_w, L.T("Переименовать профиль", "Rename profile"),
                L.T($"Новое имя профиля «{old}».", $"New name of profile \"{old}\"."),
                old, n => PluginStore.ValidateProfileName(n, old), PluginStore.MaxProfileNameLength);
            if (name == null || name == old) return;
            try { M.RenameProfile(name); }
            catch (Exception ex) { Error(L.T("Не удалось переименовать профиль", "Could not rename the profile"), ex); }
            RefreshProfileList();
        }

        void DeleteProfile()
        {
            if (M.Profiles().Count <= 1)
            {
                Dialog.Show(_w, L.T("Удаление профиля", "Delete profile"), L.T("Это единственный профиль, его нельзя удалить.", "This is the only profile; it cannot be deleted."), new[] { "OK" });
                return;
            }
            if (Dialog.Show(_w, L.T("Удаление профиля", "Delete profile"), L.T($"Удалить профиль «{M.ProfileName}»?", $"Delete profile \"{M.ProfileName}\"?"),
                    new[] { L.T("Отмена", "Cancel"), L.T("Удалить", "Delete") }, primary: 1) != 1) return;
            try { M.DeleteProfile(); }
            catch (Exception ex) { Error(L.T("Не удалось удалить профиль", "Could not delete the profile"), ex); }
            RefreshProfileList();
            Refresh();
        }

        void Error(string title, Exception ex) => Dialog.Show(_w, title, ex.Message, new[] { "OK" });

        // ================= Карточка плагина =================

        void UpdateCard()
        {
            var dock = new DockPanel { LastChildFill = true };

            // Кнопки внизу закреплены
            var buttons = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
            var primaryContent = new DockPanel();
            var arrow = Ui.Text("→", 18, Theme.OnAccent, wrap: false);
            DockPanel.SetDock(arrow, Dock.Right);
            primaryContent.Children.Add(arrow);
            primaryContent.Children.Add(Ui.Text(L.T("Применить и открыть Grasshopper", "Apply and open Grasshopper"), 15, Theme.OnAccent));
            var primary = new FlatButton(primaryContent, FlatButton.Kind.Primary, 48, Theme.RadiusInner) { Padding = new Thickness(16, 0, 16, 0) };
            primaryContent.HorizontalAlignment = HorizontalAlignment.Stretch;
            primary.ToolTip = M.GrasshopperLoaded
                ? L.T("Grasshopper уже загружен: профиль сохранится, окно Grasshopper откроется; изменения — после перезапуска Revit",
                      "Grasshopper is already loaded: the profile is saved and the Grasshopper window opens; changes take effect after restarting Revit")
                : L.T("Сохранить отметки в профиль, применить его в этом сеансе и открыть Grasshopper",
                      "Save the checkmarks to the profile, apply it in this session and open Grasshopper");
            primary.Click += (s, e) => _w.Finish(NextAction.Grasshopper);
            buttons.Children.Add(primary);
            var row = new UniformGrid3();
            var apply = new FlatButton(L.T("Применить", "Apply"), FlatButton.Kind.Outline, 40, Theme.RadiusInner)
            {
                ToolTip = L.T("Сохранить отметки в профиль и применить его в этом сеансе Revit", "Save the checkmarks to the profile and apply it in this Revit session")
            };
            apply.Click += (s, e) => _w.Finish(NextAction.None);
            var rhino = new FlatButton("→ Rhino", FlatButton.Kind.Outline, 40, Theme.RadiusInner)
            {
                ToolTip = L.T("Применить и открыть Rhino", "Apply and open Rhino")
            };
            rhino.Click += (s, e) => _w.Finish(NextAction.Rhino);
            var cancel = new FlatButton(L.T("Отмена", "Cancel"), FlatButton.Kind.Outline, 40, Theme.RadiusInner);
            cancel.Click += (s, e) => _w.Cancel();
            row.Add(apply); row.Add(rhino); row.Add(cancel);
            row.Margin = new Thickness(0, 8, 0, 0);
            buttons.Children.Add(row);
            DockPanel.SetDock(buttons, Dock.Bottom);
            dock.Children.Add(buttons);

            var item = M.Items.FirstOrDefault(i => i.Key == V.SelectedKey);
            if (item == null)
            {
                _cardTitle = null;
                var hint = Ui.Text(M.Items.Count == 0 ? "" : L.T("Выберите плагин в списке, чтобы увидеть замечания, папку и файлы.",
                                                                "Select a plugin in the list to see its notes, folder and files."), 14, Theme.Text2);
                hint.VerticalAlignment = VerticalAlignment.Top;
                dock.Children.Add(hint);
                _card.Child = dock;
                return;
            }

            var top = new StackPanel();
            DockPanel.SetDock(top, Dock.Top);
            dock.Children.Add(top);

            // Статус
            var (statusText, statusBrush) = StatusOf(item);
            var status = new StackPanel { Orientation = Orientation.Horizontal };
            var sdot = Ui.Dot(item.ObjectsOnly ? Brushes.Transparent : statusBrush, 8);
            if (item.ObjectsOnly) { sdot.Stroke = Theme.Info; sdot.StrokeThickness = 1.5; }     // не проверяется — пустое кольцо
            sdot.Margin = new Thickness(0, 0, 6, 0);
            status.Children.Add(sdot);
            status.Children.Add(Ui.Caption(statusText, statusBrush));
            top.Children.Add(status);

            // Название: крупно; если не помещается — шрифт меньше, затем многоточие
            var title = new TextBlock
            {
                Text = item.Name,
                FontFamily = Theme.Sans,
                FontWeight = FontWeights.Bold,
                FontSize = 36,
                Foreground = Theme.Text,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = string.Equals(item.Name, item.FolderName, StringComparison.Ordinal) ? item.Name
                          : item.Name + "\n" + L.T("Папка: ", "Folder: ") + item.FolderName,
                Margin = new Thickness(0, 16, 0, 16)
            };
            _cardTitle = title;
            _cardTitleText = item.Name;
            FitTitle();
            top.Children.Add(title);

            // Ячейки ИСТОЧНИК / ФАЙЛОВ / ВЕРСИЯ между линиями LineStrong
            var cells = new Grid();
            cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.8, GridUnitType.Star) });
            cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
            var src = item.HasObjects && item.Group.ObjectsSource != null && item.Group.ObjectsSource != item.Group.Source
                ? item.Group.Source + " + " + item.Group.ObjectsSource : item.Group.Source;
            void CardCell(int column, string caption, string value, bool mono)
            {
                var sp = new StackPanel { Margin = new Thickness(column == 0 ? 0 : 12, 10, 8, 10) };
                sp.Children.Add(Ui.Caption(caption));
                var t = Ui.Text(value, 14, Theme.Text, FontWeights.SemiBold, mono: mono);
                t.Margin = new Thickness(0, 4, 0, 0);
                sp.Children.Add(t);
                var cell = new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(column == 0 ? 0 : 1, 0, 0, 0), Child = sp };
                SetColumn(cell, column);
                cells.Children.Add(cell);
            }
            CardCell(0, L.T("Источник", "Source"), src, false);
            CardCell(1, L.T("Файлов", "Files"), item.FilesText, true);
            CardCell(2, L.T("Версия", "Version"), item.Version ?? "—", true);
            top.Children.Add(new Border { BorderBrush = Theme.LineStrong, BorderThickness = new Thickness(0, 1, 0, 1), Child = cells });

            // Пронумерованные пункты: замечания, падение, отключён, папка, файлы
            var list = new StackPanel();
            int n = 0;
            // Пункт карточки с кнопкой действия под текстом
            void ActionPoint(string caption, string text, string button, Action action)
            {
                Point(caption, text, false);
                var b = new FlatButton(button, FlatButton.Kind.Outline, 36, Theme.RadiusInner) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(36, 0, 0, 10) };
                b.Click += (s, e) => action();
                var last = (Border)list.Children[list.Children.Count - 1];
                list.Children.RemoveAt(list.Children.Count - 1);
                var stack = new StackPanel();
                last.BorderThickness = new Thickness(0);
                stack.Children.Add(last);
                stack.Children.Add(b);
                list.Children.Add(new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = stack });
            }

            void Point(string caption, string text, bool mono, Brush brush = null)
            {
                n++;
                var g = new Grid { Margin = new Thickness(0) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                var num = Ui.Text(n.ToString("00"), 12, Theme.Text2, mono: true);
                num.VerticalAlignment = VerticalAlignment.Top;
                g.Children.Add(num);
                var sp = new StackPanel();
                sp.Children.Add(Ui.Caption(caption));
                var body = Ui.Selectable(text, mono ? 12 : 14, mono, brush, _w.Resources);
                body.Margin = new Thickness(0, 4, 0, 0);
                sp.Children.Add(body);
                SetColumn(sp, 1);
                g.Children.Add(sp);
                list.Children.Add(new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 10, 0, 10), Child = g });
            }

            if (item.ObjectsOnly)
                Point(L.T("Проверка", "Check"), L.T("Только пользовательские объекты, сборок нет — проверять нечего. Флажок включает и выключает эти объекты на панелях Grasshopper.",
                                                    "User objects only, no assemblies — nothing to check. The checkbox turns these objects on or off in the Grasshopper panels."), false, Theme.Text2);
            else if (!item.Checked)
                Point(L.T("Проверка", "Check"), L.T("Проверка не выполнялась. Нажмите «Проверить».", "Not checked yet. Click \"Check\"."), false, Theme.Text2);
            else if (item.Issues.Count == 0)
                Point(L.T("Замечания", "Notes"), L.T("Замечаний нет.", "No notes."), false);
            else
                foreach (var issue in item.Issues.OrderByDescending(x => x.Level))
                    Point(L.T("Замечание", "Note"), issue.Text, false);

            if (item.Suspect != null)
                Point(L.T("Падение", "Crash"),
                      L.T($"На этом плагине Revit упал при загрузке или открытии Grasshopper {item.Suspect.WhenUtc.ToLocalTime():dd.MM.yyyy HH:mm}. Пометка снимется после запуска Grasshopper с этим плагином без сбоя.",
                          $"Revit crashed on this plugin while Grasshopper was loading or opening ({item.Suspect.WhenUtc.ToLocalTime():yyyy-MM-dd HH:mm}). The mark is cleared after Grasshopper starts with this plugin without a crash."),
                      false, Theme.Error);
            var g0 = item.Group;
            if (g0.ReadOnly) Point(L.T("Источник", "Source"), ReadOnlyText, false, Theme.Text2);
            if (g0.DisabledFiles > 0 || g0.DisabledObjectFiles > 0)
                Point(L.T("Сейчас", "Now"), g0.DisabledElsewhere != null
                    ? L.T($"Файлы отключены другим работающим Revit ({g0.DisabledElsewhere}); их вернёт тот Revit.", $"Files are disabled by another running Revit ({g0.DisabledElsewhere}); that Revit will restore them.")
                    : L.T("Файлы отключены этим сеансом Revit; имена вернутся после загрузки Grasshopper или при закрытии Revit.", "Files are disabled by this Revit session; the names are restored after Grasshopper loads or when Revit closes."), false);

            var folders = new List<string>();
            if (g0.Folder != null) folders.Add(ShortPath(g0.Folder));
            else if (g0.Files.Count > 0) folders.Add(ShortPath(System.IO.Path.GetDirectoryName(g0.Files[0])));
            if (g0.ObjectsFolder != null && !folders.Contains(ShortPath(g0.ObjectsFolder), StringComparer.OrdinalIgnoreCase))
                folders.Add(ShortPath(g0.ObjectsFolder));
            if (folders.Count > 0) Point(L.T("Папка", "Folder"), string.Join(Environment.NewLine, folders), true);

            if (item.FullName != null)
                Point(L.T("Полное название", "Full name"), item.FullName, false);
            if (item.AssemblyName != null)
                Point(L.T("Сборка", "Assembly"), L.T($"{item.AssemblyName}. Строка названа по папке: пользовательских объектов в ней больше, чем сборок.",
                                                     $"{item.AssemblyName}. The row is named after the folder: it has more user objects than assemblies."), false);

            // Привязка объектов (9.26): у пункта из одних объектов — «Привязать к плагину…», у привязанных наборов — «Отвязать»
            if (item.ObjectsOnly && !g0.ReadOnly)
                ActionPoint(L.T("Привязка", "Binding"),
                    L.T("Объекты не относятся ни к одному плагину. Если они часть плагина (например, Honeybee — Ladybug), привяжите их: они станут подстрокой плагина со своим флажком.",
                        "These objects do not belong to any plugin. If they are part of a plugin (e.g. Honeybee and Ladybug), bind them: they become a sub-row of the plugin with their own checkbox."),
                    L.T("Привязать к плагину…", "Bind to plugin…"), () => BindObjects(item));
            foreach (var set in item.Sets.Where(x => x.Binding != ObjectBinding.Own))
            {
                var how = set.Binding == ObjectBinding.Manual ? L.T("привязаны вручную", "bound manually")
                        : set.Binding == ObjectBinding.FolderName ? L.T("привязаны по имени папки", "bound by the folder name")
                        : L.T($"привязаны по вкладке {set.Tab}", $"bound by the tab {set.Tab}");
                var label = SetLabel(item, set);
                var captured = set;
                ActionPoint(label, L.T($"Объекты из {ShortPath(set.Folder ?? PluginStore.UserObjectsDir)} {how}.", $"Objects from {ShortPath(set.Folder ?? PluginStore.UserObjectsDir)} are {how}."),
                            L.T("Отвязать", "Unbind"), () => UnbindObjects(captured));
            }

            var files = g0.Files.Select(f => RelativeTo(f, g0.Folder))
                        .Concat(g0.ObjectFiles.Select(f => RelativeTo(f, IsUnder(f, g0.ObjectsFolder) ? g0.ObjectsFolder : g0.Folder)));
            Point(L.T("Файлы", "Files"), string.Join(Environment.NewLine, files), true);

            var scroll = new ScrollViewer
            {
                Content = list,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(0, 6, 0, 0),
                Focusable = false
            };
            dock.Children.Add(scroll);
            _card.Child = dock;
        }

        /// Размер названия в карточке — по фактической ширине карточки: 36, при нехватке места меньше (до 22), затем многоточие.
        void FitTitle()
        {
            if (_cardTitle == null) return;
            double width = _card.ActualWidth > 0 ? _card.ActualWidth : ColumnDefinitions[1].Width.Value - 24;
            double avail = width - 40 - 2;
            for (double size = 36; size >= 22; size -= 2)
            {
                _cardTitle.FontSize = size;
                if (Ui.Measure(_cardTitleText, size, false, FontWeights.Bold, this) <= avail) break;
            }
        }

        (string, Brush) StatusOf(PluginItem i)
        {
            if (i.ObjectsOnly) return (L.T("Пользовательские объекты", "User objects"), Theme.Text2);
            if (!i.Checked) return (L.T("Не проверен", "Not checked"), Theme.Text2);
            return i.Level switch
            {
                IssueLevel.Error => (L.T("Не загрузится", "Will not load"), Theme.Error),
                IssueLevel.Warning => (L.T("Возможны проблемы", "Possible problems"), Theme.Warning),
                IssueLevel.Info => (L.T("К сведению", "For information"), Theme.Text2),
                _ => (L.T("Замечаний нет", "No notes"), Theme.Ok)
            };
        }

        /// %APPDATA%\… вместо полного пути к профилю пользователя.
        internal static string ShortPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData).TrimEnd('\\');
            return path.StartsWith(appData, StringComparison.OrdinalIgnoreCase) ? "%APPDATA%" + path.Substring(appData.Length) : path;
        }

        static string RelativeTo(string file, string folder)
        {
            if (string.IsNullOrEmpty(folder)) return System.IO.Path.GetFileName(file);
            return IsUnder(file, folder) ? FileUtil.RelativePath(folder, file) : ShortPath(file);
        }

        static bool IsUnder(string file, string folder) =>
            !string.IsNullOrEmpty(folder) &&
            file.StartsWith(folder.TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// Три кнопки одинаковой ширины с промежутком 8 px.
    internal sealed class UniformGrid3 : Grid
    {
        public UniformGrid3()
        {
            for (int i = 0; i < 5; i++)
                ColumnDefinitions.Add(new ColumnDefinition { Width = i % 2 == 1 ? new GridLength(8) : new GridLength(1, GridUnitType.Star) });
        }

        public void Add(UIElement e)
        {
            SetColumn(e, Children.Count * 2);
            Children.Add(e);
        }
    }
}
