using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace RIR_PluginManager
{
    /// Небольшие элементы окна в стиле YakUI, собранные из Border/TextBlock без шаблонов XAML:
    /// кнопки, флажок с тремя состояниями, сегментный переключатель, выпадающий список, значки, диалоги.
    internal static class Ui
    {
        // ---------- Значки (контур 24×24, линия) ----------
        public const string IconGrid = "M5,4 H10 A1,1 0 0 1 11,5 V10 A1,1 0 0 1 10,11 H5 A1,1 0 0 1 4,10 V5 A1,1 0 0 1 5,4 Z M14,4 H19 A1,1 0 0 1 20,5 V10 A1,1 0 0 1 19,11 H14 A1,1 0 0 1 13,10 V5 A1,1 0 0 1 14,4 Z M5,13 H10 A1,1 0 0 1 11,14 V19 A1,1 0 0 1 10,20 H5 A1,1 0 0 1 4,19 V14 A1,1 0 0 1 5,13 Z M14,13 H19 A1,1 0 0 1 20,14 V19 A1,1 0 0 1 19,20 H14 A1,1 0 0 1 13,19 V14 A1,1 0 0 1 14,13 Z";
        public const string IconSliders = "M4,7 H14 M18,7 H20 M4,17 H8 M12,17 H20 M18,7 A2,2 0 1 1 14,7 A2,2 0 1 1 18,7 Z M12,17 A2,2 0 1 1 8,17 A2,2 0 1 1 12,17 Z";
        public const string IconClose = "M5,5 L19,19 M19,5 L5,19";
        public const string IconPlus = "M12,5 V19 M5,12 H19";
        public const string IconPencil = "M4,20 H8 L19,9 L15,5 L4,16 Z";
        public const string IconTrash = "M4,7 H20 M9,7 V4 H15 V7 M6,7 L7,20 H17 L18,7";
        public const string IconSort = "M7,4 V20 M3,16 L7,20 L11,16 M17,20 V4 M13,8 L17,4 L21,8";
        public const string IconChevronDown = "M6,9 L12,15 L18,9";
        public const string IconChevronRight = "M9,6 L15,12 L9,18";
        public const string IconSearch = "M17,11 A6,6 0 1 1 5,11 A6,6 0 1 1 17,11 Z M20,20 L15.5,15.5";
        public const string IconCheck = "M5,12 L10,17 L19,7";
        public const string IconDash = "M6,12 H18";

        public static FrameworkElement Icon(string data, double size, Brush stroke, double thickness = 1.8)
        {
            var path = new Path
            {
                Data = Geometry.Parse(data),
                Stroke = stroke,
                StrokeThickness = thickness,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 24,
                Height = 24,
                Stretch = Stretch.None
            };
            return new Viewbox { Width = size, Height = size, Child = path, Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
        }

        // ---------- Текст ----------

        public static TextBlock Text(string text, double size = 14, Brush brush = null, FontWeight? weight = null, bool mono = false, bool wrap = true)
        {
            var tb = new TextBlock
            {
                Text = text ?? "",
                FontSize = size,
                Foreground = brush ?? Theme.Text,
                FontFamily = mono ? Theme.Mono : Theme.Sans,
                FontWeight = weight ?? FontWeights.Normal,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            return tb;
        }

        /// Подпись-заголовок ЗАГЛАВНЫМИ моноширинным (IBM Plex Mono 11).
        public static TextBlock Caption(string text, Brush brush = null, double size = 11, FontWeight? weight = null) =>
            Text((text ?? "").ToUpper(), size, brush ?? Theme.Text2, weight, mono: true);

        /// Данные плагина: в одну строку, многоточие и полный текст в подсказке.
        public static TextBlock Ellipsis(string text, double size = 14, Brush brush = null, bool mono = false)
        {
            var tb = Text(text, size, brush, mono: mono, wrap: false);
            tb.TextTrimming = TextTrimming.CharacterEllipsis;
            tb.ToolTip = text;
            ToolTipService.SetInitialShowDelay(tb, Theme.TooltipDelay);
            return tb;
        }

        /// Подсказки окна появляются через Theme.TooltipDelay. ToolTipService.InitialShowDelay не наследуется, а менять его
        /// для всех элементов процесса нельзя (это Revit): перед тем как подсказка начнёт ждать, у элемента под мышью
        /// с подсказкой ставится своя задержка, если её не задали явно (у разделителей колонок она дольше).
        public static void FastTooltips(Window window)
        {
            window.PreviewMouseMove += (s, e) =>
            {
                for (var d = e.OriginalSource as DependencyObject; d != null; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                {
                    if (d is FrameworkElement fe && fe.ToolTip != null)
                    {
                        if (fe.ReadLocalValue(ToolTipService.InitialShowDelayProperty) == DependencyProperty.UnsetValue)
                            ToolTipService.SetInitialShowDelay(fe, Theme.TooltipDelay);
                        return;
                    }
                }
            };
        }

        /// Текст, который можно выделить и скопировать (замечания, пути).
        public static TextBox Selectable(string text, double size = 14, bool mono = false, Brush brush = null, ResourceDictionary res = null)
        {
            var box = new TextBox
            {
                Text = text ?? "",
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                FontSize = size,
                FontFamily = mono ? Theme.Mono : Theme.Sans,
                Foreground = brush ?? Theme.Text,
                IsTabStop = false
            };
            if (res != null && res.Contains("BareTextBox")) box.Style = (Style)res["BareTextBox"];
            else { box.BorderThickness = new Thickness(0); box.Background = Brushes.Transparent; box.Padding = new Thickness(0); }
            // Колесо мыши над текстом прокручивает карточку, если самому тексту прокручивать нечего
            box.PreviewMouseWheel += (s, e) =>
            {
                if (e.Handled || box.ExtentHeight > box.ViewportHeight + 1) return;
                e.Handled = true;
                (VisualTreeHelper.GetParent(box) as UIElement)?.RaiseEvent(
                    new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = box });
            };
            return box;
        }

        public static Ellipse Dot(Brush fill, double size) => new Ellipse
        {
            Width = size,
            Height = size,
            Fill = fill,
            VerticalAlignment = VerticalAlignment.Center
        };

        public static Border HLine(Brush brush = null) => new Border { Height = 1, Background = brush ?? Theme.Line, SnapsToDevicePixels = true };

        /// Ширина текста (для подбора ширины колонок).
        public static double Measure(string text, double size, bool mono, FontWeight? weight = null, Visual visual = null)
        {
            var typeface = new Typeface(mono ? Theme.Mono : Theme.Sans, FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal);
            double ppd = 1.0;
            try { if (visual != null) ppd = VisualTreeHelper.GetDpi(visual).PixelsPerDip; } catch { }
#pragma warning disable CS0618
            var ft = new FormattedText(text ?? "", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                                       typeface, size, Brushes.Black, ppd);
#pragma warning restore CS0618
            return ft.WidthIncludingTrailingWhitespace;
        }

        public static DropShadowEffect Shadow() => new DropShadowEffect
        {
            BlurRadius = 24, ShadowDepth = 8, Direction = 270, Opacity = 0.12, Color = Colors.Black
        };
    }

    /// Кнопка без шаблонов: рамка, фон, наведение, щелчок.
    internal sealed class FlatButton : Border
    {
        public enum Kind { Outline, Primary, Ghost }

        readonly Kind _kind;
        bool _pressed;
        public event EventHandler Click;

        public FlatButton(object content, Kind kind = Kind.Outline, double height = 40, double radius = Theme.RadiusControl)
        {
            _kind = kind;
            Height = height;
            CornerRadius = new CornerRadius(radius);
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            Focusable = true;
            FocusVisualStyle = null;
            Padding = new Thickness(14, 0, 14, 0);
            Child = content is UIElement ui ? ui : new TextBlock
            {
                Text = content?.ToString() ?? "",
                FontFamily = Theme.Sans,
                FontSize = 13,
                Foreground = kind == Kind.Primary ? Theme.OnAccent : Theme.Text,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Paint(false);
            MouseEnter += (s, e) => Paint(true);
            MouseLeave += (s, e) => { _pressed = false; Paint(false); };
            MouseLeftButtonDown += (s, e) => { if (!IsEnabled) return; _pressed = true; CaptureMouse(); e.Handled = true; };
            MouseLeftButtonUp += (s, e) =>
            {
                if (!_pressed) return;
                _pressed = false;
                ReleaseMouseCapture();
                var p = e.GetPosition(this);
                if (IsEnabled && p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight) Click?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
            };
            KeyDown += (s, e) =>
            {
                if (IsEnabled && (e.Key == Key.Enter || e.Key == Key.Space)) { Click?.Invoke(this, EventArgs.Empty); e.Handled = true; }
            };
            IsEnabledChanged += (s, e) => { Opacity = IsEnabled ? 1.0 : 0.45; Cursor = IsEnabled ? Cursors.Hand : Cursors.Arrow; };
        }

        void Paint(bool hover)
        {
            switch (_kind)
            {
                case Kind.Primary:
                    Background = hover ? Theme.AccentHover : Theme.Accent;
                    BorderThickness = new Thickness(0);
                    break;
                case Kind.Ghost:
                    Background = hover ? Theme.Hover : Brushes.Transparent;
                    BorderThickness = new Thickness(0);
                    break;
                default:
                    Background = hover ? Theme.Hover : Theme.Surface;
                    BorderBrush = hover ? Theme.Text : Theme.Line;
                    BorderThickness = new Thickness(1);
                    break;
            }
        }

        /// Квадратная кнопка со значком.
        public static FlatButton IconButton(string icon, Brush stroke, string tooltip, double size = 36, double radius = Theme.RadiusInner)
        {
            var b = new FlatButton(Ui.Icon(icon, 16, stroke, 1.8), Kind.Outline, size, radius)
            {
                Width = size,
                Padding = new Thickness(0),
                ToolTip = tooltip
            };
            ((FrameworkElement)b.Child).HorizontalAlignment = HorizontalAlignment.Center;
            return b;
        }
    }

    internal enum CheckState { Off, On, Partial }

    /// Флажок 20×20: пустой, с галочкой или с чёрточкой (частично включено).
    internal sealed class TriBox : Border
    {
        CheckState _state;
        readonly Viewbox _glyphOn, _glyphPartial;
        public event EventHandler Click;

        public TriBox(CheckState state = CheckState.Off)
        {
            Width = 20; Height = 20;
            CornerRadius = new CornerRadius(4);
            BorderThickness = new Thickness(1);
            SnapsToDevicePixels = true;
            Cursor = Cursors.Hand;
            VerticalAlignment = VerticalAlignment.Center;
            HorizontalAlignment = HorizontalAlignment.Center;
            _glyphOn = (Viewbox)Ui.Icon(Ui.IconCheck, 12, Brushes.White, 3);
            _glyphPartial = (Viewbox)Ui.Icon(Ui.IconDash, 12, Brushes.White, 3);
            var grid = new Grid();
            grid.Children.Add(_glyphOn);
            grid.Children.Add(_glyphPartial);
            Child = grid;
            State = state;
            MouseLeftButtonDown += (s, e) => { if (IsEnabled) { Click?.Invoke(this, EventArgs.Empty); } e.Handled = true; };
            IsEnabledChanged += (s, e) => Paint();
        }

        public CheckState State
        {
            get => _state;
            set { _state = value; Paint(); }
        }

        void Paint()
        {
            bool filled = _state != CheckState.Off;
            if (!IsEnabled)
            {
                Background = Theme.Bg;
                BorderBrush = Theme.Line;
                _glyphOn.Visibility = Visibility.Collapsed;
                _glyphPartial.Visibility = Visibility.Collapsed;
                Cursor = Cursors.Arrow;
                return;
            }
            Cursor = Cursors.Hand;
            Background = filled ? Theme.Text : Theme.Surface;
            BorderBrush = filled ? Theme.Text : Theme.Info;
            _glyphOn.Visibility = _state == CheckState.On ? Visibility.Visible : Visibility.Collapsed;
            _glyphPartial.Visibility = _state == CheckState.Partial ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// Сегментный переключатель: подложка Surface2, выбранный сегмент — белый с тонкой чёрной рамкой.
    internal sealed class Segmented : Border
    {
        readonly List<Border> _items = new List<Border>();
        int _selected = -1;
        public event EventHandler SelectionChanged;

        public Segmented(IEnumerable<string> labels, int selected, double height = 40)
        {
            Height = height;
            Background = Theme.Surface2;
            BorderBrush = Theme.Line;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(Theme.RadiusControl);
            Padding = new Thickness(2);
            SnapsToDevicePixels = true;
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var label in labels)
            {
                int index = _items.Count;
                var item = new Border
                {
                    CornerRadius = new CornerRadius(Theme.RadiusInner),
                    Padding = new Thickness(12, 0, 12, 0),
                    Margin = new Thickness(index == 0 ? 0 : 2, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    BorderThickness = new Thickness(1),
                    Child = Ui.Caption(label)
                };
                item.MouseLeftButtonDown += (s, e) => { Selected = index; e.Handled = true; };
                _items.Add(item);
                panel.Children.Add(item);
            }
            Child = panel;
            _selected = selected;
            Paint();
        }

        public int Selected
        {
            get => _selected;
            set
            {
                if (value == _selected) return;
                _selected = value;
                Paint();
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        void Paint()
        {
            for (int i = 0; i < _items.Count; i++)
            {
                bool on = i == _selected;
                _items[i].Background = on ? Theme.Surface : Brushes.Transparent;
                _items[i].BorderBrush = on ? Theme.Text : Brushes.Transparent;
                ((TextBlock)_items[i].Child).Foreground = on ? Theme.Text : Theme.Text2;
            }
        }
    }

    /// Выпадающий список: поле с текстом и шевроном, список во всплывающем окне.
    internal sealed class DropDown : Border
    {
        readonly TextBlock _text;
        readonly Popup _popup;
        readonly StackPanel _list;
        readonly bool _mono;
        List<string> _items = new List<string>();
        int _selected = -1;
        DateTime _closedAt = DateTime.MinValue; // когда список закрылся (щелчок по полю, который его закрыл, не открывает снова)
        static DropDown _open;                 // открытый сейчас список (Esc в окне закрывает его, а не окно)
        public event EventHandler SelectionChanged;
        /// Не null — вместо выбранного текста в поле показывается эта надпись (меню сортировки).
        public Func<int, UIElement> FieldContent;

        public DropDown(double height = 40, double radius = Theme.RadiusControl, bool mono = false, double fontSize = 14)
        {
            _mono = mono;
            Height = height;
            CornerRadius = new CornerRadius(radius);
            Background = Theme.Surface;
            BorderBrush = Theme.Line;
            BorderThickness = new Thickness(1);
            Padding = new Thickness(12, 0, 10, 0);
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            Focusable = true;
            FocusVisualStyle = null;

            var dock = new DockPanel { LastChildFill = true };
            var chevron = Ui.Icon(Ui.IconChevronDown, 14, Theme.Text, 2);
            chevron.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(chevron, Dock.Right);
            dock.Children.Add(chevron);
            _text = Ui.Text("", fontSize, Theme.Text, mono: mono, wrap: false);
            _text.TextTrimming = TextTrimming.CharacterEllipsis;
            dock.Children.Add(_text);
            Child = dock;

            _list = new StackPanel();
            _popup = new Popup
            {
                PlacementTarget = this,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true,
                PopupAnimation = PopupAnimation.None,
                Child = new Border
                {
                    Margin = new Thickness(0, 4, 12, 16),
                    Background = Theme.Surface,
                    BorderBrush = Theme.Line,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(Theme.RadiusControl),
                    Padding = new Thickness(4),
                    Effect = Ui.Shadow(),
                    Child = new ScrollViewer
                    {
                        Content = _list,
                        MaxHeight = 360,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                    }
                }
            };

            _popup.Opened += (s, e) => _open = this;
            _popup.Closed += (s, e) =>
            {
                _closedAt = DateTime.UtcNow;
                if (_open == this) _open = null;
            };

            MouseEnter += (s, e) => BorderBrush = Theme.Text;
            MouseLeave += (s, e) => BorderBrush = Theme.Line;
            // Открывать по отпусканию кнопки: при открытии по нажатию отпускание той же кнопки сразу закрывало список.
            // Повторный щелчок по полю закрывает список.
            MouseLeftButtonDown += (s, e) =>
            {
                if (!IsEnabled) return;
                Focus();
                e.Handled = true;
            };
            MouseLeftButtonUp += (s, e) =>
            {
                if (!IsEnabled) return;
                e.Handled = true;
                if (_popup.IsOpen) { _popup.IsOpen = false; return; }
                if ((DateTime.UtcNow - _closedAt).TotalMilliseconds < 250) return;   // этот же щелчок только что закрыл список
                Open();
            };
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape && _popup.IsOpen) { _popup.IsOpen = false; e.Handled = true; }
                else if (e.Key == Key.Down && Keyboard.Modifiers == ModifierKeys.Alt || e.Key == Key.F4 || e.Key == Key.Enter || e.Key == Key.Space) { Open(); e.Handled = true; }
                else if (e.Key == Key.Down && _selected < _items.Count - 1) { Selected = _selected + 1; e.Handled = true; }
                else if (e.Key == Key.Up && _selected > 0) { Selected = _selected - 1; e.Handled = true; }
            };
            IsEnabledChanged += (s, e) => Opacity = IsEnabled ? 1.0 : 0.45;
        }

        public IReadOnlyList<string> Items => _items;

        /// Закрыть открытый список, если он есть (Esc в окне). true — список был открыт.
        public static bool CloseOpen()
        {
            if (_open == null || !_open._popup.IsOpen) return false;
            _open._popup.IsOpen = false;
            return true;
        }

        public void SetItems(IEnumerable<string> items, int selected)
        {
            _items = items.ToList();
            _selected = Math.Min(selected, _items.Count - 1);
            UpdateField();
        }

        public int Selected
        {
            get => _selected;
            set
            {
                if (value == _selected || value < 0 || value >= _items.Count) return;
                _selected = value;
                UpdateField();
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public string SelectedText => _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;

        /// Выбрать без события SelectionChanged.
        public void SetSelectedSilently(int index)
        {
            _selected = index;
            UpdateField();
        }

        void UpdateField()
        {
            if (FieldContent != null)
            {
                var dock = (DockPanel)Child;
                if (dock.Children.Count > 1) dock.Children.RemoveAt(1);
                dock.Children.Add(FieldContent(_selected));
                return;
            }
            _text.Text = SelectedText ?? "";
            _text.ToolTip = SelectedText;
        }

        void Open()
        {
            _list.Children.Clear();
            for (int i = 0; i < _items.Count; i++)
            {
                int index = i;
                var row = new Border
                {
                    Height = 36,
                    CornerRadius = new CornerRadius(Theme.RadiusInner),
                    Padding = new Thickness(10, 0, 10, 0),
                    Background = i == _selected ? Theme.Selected : Brushes.Transparent,
                    Cursor = Cursors.Hand,
                    Child = Ui.Text(_items[i], _mono ? 12 : 14, Theme.Text, i == _selected ? FontWeights.SemiBold : FontWeights.Normal, _mono, wrap: false)
                };
                row.MouseEnter += (s, e) => row.Background = Theme.Hover;
                row.MouseLeave += (s, e) => row.Background = index == _selected ? Theme.Selected : Brushes.Transparent;
                row.MouseLeftButtonUp += (s, e) => { _popup.IsOpen = false; Selected = index; e.Handled = true; };
                _list.Children.Add(row);
            }
            ((Border)_popup.Child).MinWidth = Math.Max(ActualWidth, 160);
            _popup.IsOpen = true;
        }
    }

    /// Диалоги в стиле окна: сообщение с кнопками и ввод строки.
    internal static class Dialog
    {
        /// Возвращает индекс нажатой кнопки или -1 (закрыто клавишей Esc). primary — индекс оранжевой кнопки (-1 — нет).
        /// Кнопки — в одну строку в порядке массива: первые left штук прижаты влево, остальные вправо;
        /// главное действие ставится последним (крайнее справа). Окно расширяется, чтобы строка поместилась.
        public static int Show(Window owner, string title, string message, string[] buttons, int primary = 0, Brush messageBrush = null, int left = 0)
        {
            int result = -1;
            var win = MakeWindow(owner);
            var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            panel.Children.Add(Ui.Text(title, 16, Theme.Text, FontWeights.Bold));
            if (!string.IsNullOrEmpty(message))
            {
                var msg = Ui.Selectable(message, 14, false, messageBrush ?? Theme.Text, owner?.Resources);
                msg.Margin = new Thickness(0, 10, 0, 0);
                msg.MaxHeight = 420;
                msg.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                panel.Children.Add(msg);
            }
            var row = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 20, 0, 0) };
            var leftPanel = new StackPanel { Orientation = Orientation.Horizontal };
            var rightPanel = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(leftPanel, Dock.Left);
            DockPanel.SetDock(rightPanel, Dock.Right);
            row.Children.Add(leftPanel);
            row.Children.Add(rightPanel);
            double rowWidth = 0;
            for (int i = 0; i < buttons.Length; i++)
            {
                int index = i;
                bool onLeft = i < left;
                var b = new FlatButton(buttons[i], i == primary ? FlatButton.Kind.Primary : FlatButton.Kind.Outline, 40)
                {
                    Margin = new Thickness(onLeft ? (i == 0 ? 0 : 8) : 8, 0, onLeft ? 8 : 0, 0),
                    MinWidth = 96
                };
                ((TextBlock)b.Child).TextWrapping = TextWrapping.NoWrap;
                b.Click += (s, e) => { result = index; win.DialogResult = true; };
                (onLeft ? leftPanel : rightPanel).Children.Add(b);
                rowWidth += Math.Max(96, Ui.Measure(buttons[i], 13, false) + 30) + 8;
            }
            panel.Children.Add(row);
            win.Width = Math.Max(win.Width, Math.Ceiling(rowWidth + (left > 0 ? 24 : 0) + 48));
            Frame(win, panel);
            win.ShowDialog();
            return result;
        }

        /// Ввод строки (имя профиля). validate возвращает текст ошибки или null. Возвращает null при отмене.
        public static string Ask(Window owner, string title, string prompt, string initial, Func<string, string> validate, int maxLength)
        {
            string result = null;
            var win = MakeWindow(owner);
            var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            panel.Children.Add(Ui.Text(title, 16, Theme.Text, FontWeights.Bold));
            var p = Ui.Text(prompt, 14, Theme.Text2);
            p.Margin = new Thickness(0, 8, 0, 12);
            panel.Children.Add(p);
            var box = new TextBox
            {
                Text = initial ?? "",
                MaxLength = maxLength,
                FontFamily = Theme.Sans,
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (owner?.Resources.Contains("BareTextBox") == true) box.Style = (Style)owner.Resources["BareTextBox"];
            panel.Children.Add(new Border
            {
                Height = 40,
                CornerRadius = new CornerRadius(Theme.RadiusControl),
                BorderBrush = Theme.Line,
                BorderThickness = new Thickness(1),
                Background = Theme.Surface,
                Padding = new Thickness(12, 0, 12, 0),
                Child = box
            });
            var error = Ui.Text("", 13, Theme.Rust);
            error.Margin = new Thickness(0, 6, 0, 0);
            panel.Children.Add(error);

            void Accept()
            {
                var name = box.Text.Trim();
                var err = validate?.Invoke(name);
                if (err != null) { error.Text = err; box.Focus(); return; }
                result = name;
                win.DialogResult = true;
            }

            // Главное действие — крайнее справа
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var cancel = new FlatButton(L.T("Отмена", "Cancel"), FlatButton.Kind.Outline, 40) { MinWidth = 96 };
            cancel.Click += (s, e) => win.DialogResult = false;
            var ok = new FlatButton("OK", FlatButton.Kind.Primary, 40) { MinWidth = 96, Margin = new Thickness(8, 0, 0, 0) };
            ok.Click += (s, e) => Accept();
            row.Children.Add(cancel);
            row.Children.Add(ok);
            panel.Children.Add(row);
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { Accept(); e.Handled = true; } };
            Frame(win, panel);
            win.Loaded += (s, e) => { box.Focus(); box.SelectAll(); };
            return win.ShowDialog() == true ? result : null;
        }

        /// Выбор из списка (выпадающий список и кнопки «Отмена» / action). Возвращает индекс или -1 при отмене.
        public static int Pick(Window owner, string title, string prompt, IList<string> items, int selected, string action)
        {
            int result = -1;
            var win = MakeWindow(owner);
            var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            panel.Children.Add(Ui.Text(title, 16, Theme.Text, FontWeights.Bold));
            var p = Ui.Text(prompt, 14, Theme.Text2);
            p.Margin = new Thickness(0, 8, 0, 12);
            panel.Children.Add(p);
            var list = new DropDown(40);
            list.SetItems(items, Math.Max(0, selected));
            panel.Children.Add(list);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
            var cancel = new FlatButton(L.T("Отмена", "Cancel"), FlatButton.Kind.Outline, 40) { MinWidth = 96 };
            cancel.Click += (s, e) => win.DialogResult = false;
            var ok = new FlatButton(action, FlatButton.Kind.Primary, 40) { MinWidth = 96, Margin = new Thickness(8, 0, 0, 0) };
            ok.Click += (s, e) => { result = list.Selected; win.DialogResult = true; };
            row.Children.Add(cancel);
            row.Children.Add(ok);
            panel.Children.Add(row);
            Frame(win, panel);
            win.Loaded += (s, e) => list.Focus();
            return win.ShowDialog() == true ? result : -1;
        }

        static Window MakeWindow(Window owner)
        {
            var win = new Window
            {
                Owner = owner,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                SizeToContent = SizeToContent.Height,
                Width = 460,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                FontFamily = Theme.Sans,
                FontSize = 14,
                Foreground = Theme.Text,
                Title = "RIR_PluginManager"
            };
            if (owner != null) win.Resources = owner.Resources;
            Ui.FastTooltips(win);
            win.KeyDown += (s, e) => { if (e.Key == Key.Escape) { win.DialogResult = false; e.Handled = true; } };
            return win;
        }

        static void Frame(Window win, UIElement content)
        {
            var border = new Border
            {
                Margin = new Thickness(16),
                Background = Theme.Surface,
                BorderBrush = Theme.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Theme.RadiusCard),
                Effect = Ui.Shadow(),
                Child = content
            };
            border.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == border || e.OriginalSource is StackPanel) try { win.DragMove(); } catch { } };
            win.Width += 32;
            win.Content = border;
        }
    }
}
