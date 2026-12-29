using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RIR_PluginManager
{
    /// Полоса прокрутки списка плагинов: серые штрихи, метки групп (цветные кружки при сортировке по результату,
    /// буквы при сортировке А–Я) и оранжевая черта — текущее положение.
    /// Щелчок или средняя кнопка — переход к месту; зажатая кнопка — список идёт за мышью; колесо — прокрутка.
    internal sealed class ScrollMap : FrameworkElement
    {
        /// Метка группы: доля высоты списка (0…1), где группа начинается, и что рисовать.
        public sealed class Mark
        {
            public double Fraction;
            public Brush Dot;        // кружок (сортировка по результату)
            public string Letter;    // буква (сортировка А–Я)
        }

        ScrollViewer _target;
        List<Mark> _marks = new List<Mark>();
        bool _dragging;
        const double PadTop = 4, PadBottom = 10;

        public ScrollMap()
        {
            Width = 24;
            Cursor = Cursors.Hand;
            ToolTip = L.T("Щёлкните или нажмите среднюю кнопку, чтобы перейти", "Click or press the middle button to jump");
            ToolTipService.SetInitialShowDelay(this, 900);
        }

        public void Attach(ScrollViewer target)
        {
            _target = target;
            target.ScrollChanged += (s, e) => InvalidateVisual();
        }

        public void SetMarks(List<Mark> marks)
        {
            _marks = marks ?? new List<Mark>();
            InvalidateVisual();
        }

        double TrackHeight => Math.Max(1, ActualHeight - PadTop - PadBottom);

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));   // ловить мышь по всей полосе
            double h = TrackHeight, cx = ActualWidth / 2;
            var markYs = new List<double>();

            // Метки групп; буквы, которые налезли бы на предыдущую, пропускаются
            double lastLetter = double.NegativeInfinity;
            foreach (var m in _marks)
            {
                double y = PadTop + Math.Max(0, Math.Min(1, m.Fraction)) * h;
                if (m.Dot != null)
                {
                    dc.DrawEllipse(m.Dot, null, new Point(cx, y + 3.5), 3.5, 3.5);
                    markYs.Add(y + 3.5);
                }
                else if (!string.IsNullOrEmpty(m.Letter))
                {
                    if (y - lastLetter < 12) continue;
                    lastLetter = y;
#pragma warning disable CS0618
                    var ft = new FormattedText(m.Letter, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                        new Typeface(Theme.Mono, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 10, Theme.Text2,
                        VisualTreeHelper.GetDpi(this).PixelsPerDip);
#pragma warning restore CS0618
                    dc.DrawText(ft, new Point(cx - ft.Width / 2, y));
                    markYs.Add(y + ft.Height / 2);
                }
            }

            // Серые штрихи с равным шагом, кроме мест у меток
            var pen = new Pen(Theme.Tick, 1);
            pen.Freeze();
            for (double y = PadTop + 12; y < PadTop + h; y += 25)
            {
                if (markYs.Any(my => Math.Abs(my - y) < 8)) continue;
                double py = Math.Round(y) + 0.5;
                dc.DrawLine(pen, new Point(cx - 4, py), new Point(cx + 4, py));
            }

            // Текущее положение — как у обычной полосы прокрутки: вверху списка черта вверху полосы, внизу — внизу.
            // Метка группы, щелчок по которой переводит к ней, всегда попадает в видимую часть списка.
            if (_target != null)
            {
                double frac = _target.ScrollableHeight > 0 ? _target.VerticalOffset / _target.ScrollableHeight : 0;
                double y = PadTop + Math.Max(0, Math.Min(1, frac)) * h;
                dc.DrawRectangle(Theme.Accent, null, new Rect(cx - 7, Math.Round(y) - 1, 14, 2));
            }
        }

        void JumpTo(double y)
        {
            if (_target == null) return;
            double frac = Math.Max(0, Math.Min(1, (y - PadTop) / TrackHeight));
            _target.ScrollToVerticalOffset(frac * _target.ScrollableHeight);
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left || e.ChangedButton == MouseButton.Middle)
            {
                _dragging = true;
                CaptureMouse();
                JumpTo(e.GetPosition(this).Y);
                e.Handled = true;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging && (e.LeftButton == MouseButtonState.Pressed || e.MiddleButton == MouseButtonState.Pressed))
                JumpTo(e.GetPosition(this).Y);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (_dragging && e.LeftButton == MouseButtonState.Released && e.MiddleButton == MouseButtonState.Released)
            {
                _dragging = false;
                ReleaseMouseCapture();
                e.Handled = true;
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (_target != null)
            {
                _target.ScrollToVerticalOffset(_target.VerticalOffset - e.Delta / 120.0 * 48);
                e.Handled = true;
            }
            base.OnMouseWheel(e);
        }
    }
}
