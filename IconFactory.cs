using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RIR_PluginManager
{
    // Иконка рисуется в коде, чтобы не возиться с файлами ресурсов.
    internal static class IconFactory
    {
        /// Контур пазла (24×24, линия): иконка кнопки «Grasshopper Профиль» и шапки окна Plugin Manager.
        public const string PuzzlePath =
            "M15.39,4.39 A1,1 0 0 0 17.07,3.916 A2.5,2.5 0 1 1 20.084,6.931 A1,1 0 0 0 19.61,8.611 L21.293,10.293 " +
            "A2.414,2.414 0 0 1 21.293,13.707 L19.61,15.39 A1,1 0 0 1 17.93,14.916 A2.5,2.5 0 1 0 14.916,17.931 " +
            "A1,1 0 0 1 15.39,19.611 L13.707,21.293 A2.414,2.414 0 0 1 10.293,21.293 L8.61,19.61 A1,1 0 0 0 6.93,20.084 " +
            "A2.5,2.5 0 1 1 3.916,17.069 A1,1 0 0 0 4.39,15.389 L2.707,13.707 A2.414,2.414 0 0 1 2.707,10.293 L4.39,8.61 " +
            "A1,1 0 0 1 6.07,9.084 A2.5,2.5 0 1 0 9.084,6.069 A1,1 0 0 1 8.61,4.389 L10.293,2.707 A2.414,2.414 0 0 1 13.707,2.707 Z";

        /// «Grasshopper Профиль»: пазл Plugin Manager поменьше, смещён влево-вверх, и оранжевый «пуск» в правом нижнем углу
        /// (образец — «1.21.0 — макет\design\Grasshopper Профиль 32.svg» / «16.svg», сетка 32×32).
        public static ImageSource MakePuzzlePlay(int size)
        {
            double k = size / 32.0;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C)), null, new Rect(0, 0, size, size), 8 * k, 8 * k);

                // Внутренняя сетка 24×24: translate(6,6) scale(0.8333); пазл в ней: translate(-1,-1) scale(0.82)
                var geo = Geometry.Parse(PuzzlePath).Clone();
                var tg = new TransformGroup();
                tg.Children.Add(new ScaleTransform(0.82, 0.82));
                tg.Children.Add(new TranslateTransform(-1, -1));
                tg.Children.Add(new ScaleTransform(0.8333, 0.8333));
                tg.Children.Add(new TranslateTransform(6, 6));
                tg.Children.Add(new ScaleTransform(k, k));
                geo.Transform = tg;
                // Толщина линии в образце: 1.8 (32 px) и 2.4 (16 px) в сетке пазла
                double stroke = (size <= 16 ? 2.4 : 1.8) * 0.82 * 0.8333 * k;
                var pen = new Pen(Brushes.White, Math.Max(0.9, stroke)) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawGeometry(null, pen, geo);

                Point P(double x, double y) => new Point((x * 0.8333 + 6) * k, (y * 0.8333 + 6) * k);
                var accent = new SolidColorBrush(Color.FromRgb(0xFF, 0x5B, 0x14));
                double r = 6.2 * 0.8333 * k;
                dc.DrawEllipse(accent, null, P(18, 18), r, r);
                var tri = new StreamGeometry();
                using (var ctx = tri.Open())
                {
                    ctx.BeginFigure(P(16.3, 15.2), true, true);
                    ctx.LineTo(P(16.3, 20.8), true, false);
                    ctx.LineTo(P(20.9, 18.0), true, false);
                }
                tri.Freeze();
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C)), null, tri);
            }
            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Freeze();
            return bmp;
        }

        /// Пазл: белый контур на чёрном квадрате со скруглением (как в шапке окна) — кнопка Plugin Manager
        /// (образец — «1.21.0 — макет\design\Plugin Manager 32.svg» / «16.svg», сетка 32×32).
        public static ImageSource MakePuzzle(int size)
        {
            double k = size / 32.0;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C)), null, new Rect(0, 0, size, size), 8 * k, 8 * k);
                // Пазл 24×24: translate(6,6) scale(0.8333) в сетке 32×32
                var geo = Geometry.Parse(PuzzlePath).Clone();
                var tg = new TransformGroup();
                tg.Children.Add(new ScaleTransform(0.8333, 0.8333));
                tg.Children.Add(new TranslateTransform(6, 6));
                tg.Children.Add(new ScaleTransform(k, k));
                geo.Transform = tg;
                // Толщина линии в образце: 1.8 (32 px) и 2.4 (16 px) в сетке пазла
                double stroke = (size <= 16 ? 2.4 : 1.8) * 0.8333 * k;
                var pen = new Pen(Brushes.White, stroke) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawGeometry(null, pen, geo);
            }
            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Freeze();
            return bmp;
        }

        public static ImageSource MakePlay(int size)
        {
            double s = size;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var bg = new SolidColorBrush(Color.FromRgb(46, 125, 50));
                dc.DrawRoundedRectangle(bg, null, new Rect(0, 0, s, s), s * 0.18, s * 0.18);
                var tri = new StreamGeometry();
                using (var g = tri.Open())
                {
                    g.BeginFigure(new Point(s * 0.36, s * 0.24), true, true);
                    g.LineTo(new Point(s * 0.36, s * 0.76), true, false);
                    g.LineTo(new Point(s * 0.78, s * 0.50), true, false);
                }
                tri.Freeze();
                dc.DrawGeometry(Brushes.White, null, tri);
            }
            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Freeze();
            return bmp;
        }

        public static ImageSource Make(int size)
        {
            double s = size;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var bg = new SolidColorBrush(Color.FromRgb(46, 125, 50));
                dc.DrawRoundedRectangle(bg, null, new Rect(0, 0, s, s), s * 0.18, s * 0.18);

                var pen = new Pen(Brushes.White, Math.Max(1.0, s / 12.0));
                for (int i = 0; i < 3; i++)
                {
                    double y = s * (0.28 + i * 0.22);
                    dc.DrawRectangle(Brushes.White, null, new Rect(s * 0.16, y - s * 0.06, s * 0.12, s * 0.12));
                    dc.DrawLine(pen, new Point(s * 0.38, y), new Point(s * 0.84, y));
                }
            }

            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Freeze();
            return bmp;
        }
    }
}
