using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TempTray
{
    public sealed class Palette
    {
        public bool IsLight { get; set; }
        public Color PillBg { get; set; }
        public Color PillHoverBg { get; set; }
        public Color PillActiveBg { get; set; }
        public Color PillBorder { get; set; }
        public Color PillHoverBorder { get; set; }
        public Color PillCriticalBorder { get; set; }
        public Color LabelText { get; set; }
        public Color ValueText { get; set; }
        public Color MutedText { get; set; }
        public Color Divider { get; set; }
        public Color PopupBg { get; set; }
        public Color PopupBorder { get; set; }
        public Color CardBg { get; set; }
        public Color CardBorder { get; set; }
        public Color BarTrack { get; set; }
        public Color ChartGrid { get; set; }
        public Color ButtonBg { get; set; }
        public Color ButtonHoverBg { get; set; }
        public Color ButtonActiveBg { get; set; }

        public static Palette Create(bool isLight)
        {
            Palette p = new Palette();
            p.IsLight = isLight;
            if (isLight)
            {
                p.PillBg = Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF);
                p.PillHoverBg = Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF);
                p.PillActiveBg = Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF);
                p.PillBorder = Color.FromArgb(0x28, 0x00, 0x00, 0x00);
                p.PillHoverBorder = Color.FromArgb(0x42, 0x00, 0x00, 0x00);
                p.PillCriticalBorder = Color.FromArgb(0xC0, 0xDC, 0x26, 0x26);
                p.LabelText = Color.FromRgb(0x4B, 0x55, 0x63);
                p.ValueText = Color.FromRgb(0x11, 0x18, 0x27);
                p.MutedText = Color.FromRgb(0x6B, 0x72, 0x80);
                p.Divider = Color.FromArgb(0x26, 0x00, 0x00, 0x00);
                p.PopupBg = Color.FromArgb(0xF6, 0xF5, 0xF7, 0xFA);
                p.PopupBorder = Color.FromArgb(0x30, 0x00, 0x00, 0x00);
                p.CardBg = Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF);
                p.CardBorder = Color.FromArgb(0x1A, 0x00, 0x00, 0x00);
                p.BarTrack = Color.FromArgb(0x1E, 0x00, 0x00, 0x00);
                p.ChartGrid = Color.FromArgb(0x16, 0x00, 0x00, 0x00);
                p.ButtonBg = Color.FromArgb(0x14, 0x00, 0x00, 0x00);
                p.ButtonHoverBg = Color.FromArgb(0x22, 0x00, 0x00, 0x00);
                p.ButtonActiveBg = Color.FromArgb(0x32, 0x02, 0x84, 0xC7);
            }
            else
            {
                p.PillBg = Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF);
                p.PillHoverBg = Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF);
                p.PillActiveBg = Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF);
                p.PillBorder = Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF);
                p.PillHoverBorder = Color.FromArgb(0x34, 0xFF, 0xFF, 0xFF);
                p.PillCriticalBorder = Color.FromArgb(0xB8, 0xF8, 0x71, 0x71);
                p.LabelText = Color.FromRgb(0x9C, 0xA3, 0xAF);
                p.ValueText = Color.FromRgb(0xF3, 0xF4, 0xF6);
                p.MutedText = Color.FromRgb(0x8B, 0x92, 0xA0);
                p.Divider = Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF);
                p.PopupBg = Color.FromArgb(0xF4, 0x1A, 0x1C, 0x22);
                p.PopupBorder = Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF);
                p.CardBg = Color.FromArgb(0xFF, 0x23, 0x26, 0x2E);
                p.CardBorder = Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF);
                p.BarTrack = Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF);
                p.ChartGrid = Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF);
                p.ButtonBg = Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF);
                p.ButtonHoverBg = Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF);
                p.ButtonActiveBg = Color.FromArgb(0x44, 0x38, 0xBD, 0xF8);
            }
            return p;
        }
    }

    public static class Theme
    {
        public static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily DisplayFont = new FontFamily("Segoe UI Variable Display, Segoe UI");
        public static readonly FontFamily NumFont = new FontFamily("Segoe UI Variable Text, Segoe UI");

        public static Color GetTempAccentColor(int tempC, bool available, AppConfig cfg, bool isLight)
        {
            if (!available)
                return isLight ? Color.FromRgb(0x9C, 0xA3, 0xAF) : Color.FromRgb(0x6B, 0x72, 0x80);
            if (tempC >= cfg.CriticalTemp)
                return isLight ? Color.FromRgb(0xDC, 0x26, 0x26) : Color.FromRgb(0xF8, 0x71, 0x71);
            if (tempC >= cfg.HotTemp)
                return isLight ? Color.FromRgb(0xEA, 0x58, 0x0C) : Color.FromRgb(0xFB, 0x92, 0x3C);
            if (tempC >= cfg.WarmTemp)
                return isLight ? Color.FromRgb(0xD9, 0x77, 0x06) : Color.FromRgb(0xFB, 0xBF, 0x24);
            if (tempC >= 52)
                return isLight ? Color.FromRgb(0x05, 0x96, 0x69) : Color.FromRgb(0x34, 0xD3, 0x99);
            return isLight ? Color.FromRgb(0x02, 0x84, 0xC7) : Color.FromRgb(0x38, 0xBD, 0xF8);
        }

        public static Color GetTempTextColor(int tempC, bool available, AppConfig cfg, Palette p)
        {
            if (!available) return p.MutedText;
            if (tempC >= cfg.CriticalTemp)
                return p.IsLight ? Color.FromRgb(0xB9, 0x1C, 0x1C) : Color.FromRgb(0xFC, 0xA5, 0xA5);
            if (tempC >= cfg.HotTemp)
                return p.IsLight ? Color.FromRgb(0xC2, 0x41, 0x0C) : Color.FromRgb(0xFD, 0xBA, 0x74);
            if (tempC >= cfg.WarmTemp)
                return p.IsLight ? Color.FromRgb(0xB4, 0x53, 0x09) : Color.FromRgb(0xFD, 0xE6, 0x8A);
            return p.ValueText;
        }

        public static SolidColorBrush FreezeBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static string FormatTemp(int tempC, bool available, bool showDegree)
        {
            if (!available) return showDegree ? "—°" : "—";
            return showDegree ? (tempC + "°") : tempC.ToString();
        }

        public static FrameworkElement CreateCpuIcon(double size, Color color)
        {
            // High-contrast unmistakable CPU microchip icon (stays sharp even at 14px / 100% DPI)
            Brush b = FreezeBrush(color);
            Canvas c = new Canvas();
            c.Width = 16;
            c.Height = 16;

            // Outer chip frame
            Rectangle outer = new Rectangle { Width = 10, Height = 10, RadiusX = 1.6, RadiusY = 1.6, Stroke = b, StrokeThickness = 1.6 };
            Canvas.SetLeft(outer, 3);
            Canvas.SetTop(outer, 3);
            c.Children.Add(outer);

            // Solid inner silicon die
            Rectangle die = new Rectangle { Width = 4.4, Height = 4.4, RadiusX = 0.8, RadiusY = 0.8, Fill = b };
            Canvas.SetLeft(die, 5.8);
            Canvas.SetTop(die, 5.8);
            c.Children.Add(die);

            // Clean 2-pin leads on each side
            double[] pinPos = new double[] { 5.4, 9.2 };
            for (int i = 0; i < pinPos.Length; i++)
            {
                double p = pinPos[i];
                c.Children.Add(MakePin(p, 0.4, 1.5, 2.7, b));   // top
                c.Children.Add(MakePin(p, 12.9, 1.5, 2.7, b));  // bottom
                c.Children.Add(MakePin(0.4, p, 2.7, 1.5, b));   // left
                c.Children.Add(MakePin(12.9, p, 2.7, 1.5, b));  // right
            }

            Viewbox vb = new Viewbox();
            vb.Width = size;
            vb.Height = size;
            vb.Stretch = Stretch.Uniform;
            vb.Child = c;
            return vb;
        }

        private static Rectangle MakePin(double x, double y, double w, double h, Brush fill)
        {
            Rectangle r = new Rectangle { Width = w, Height = h, RadiusX = 0.6, RadiusY = 0.6, Fill = fill };
            Canvas.SetLeft(r, x);
            Canvas.SetTop(r, y);
            return r;
        }

        private static readonly object _gpuGeoLock = new object();
        private static Geometry _gpuGeometry;

        private static Geometry GetGpuGeometry()
        {
            if (_gpuGeometry != null) return _gpuGeometry;
            lock (_gpuGeoLock)
            {
                if (_gpuGeometry != null) return _gpuGeometry;

                // Iconic NVIDIA RTX Founders Edition X-frame dual-turbine silhouette with true transparent cutouts
                Geometry g = new RectangleGeometry(new Rect(0.5, 1.0, 29.0, 12.6), 2.3, 2.3);
                g = Geometry.Combine(g, new EllipseGeometry(new Point(6.6, 7.3), 4.7, 4.7), GeometryCombineMode.Exclude, null);
                g = Geometry.Combine(g, new EllipseGeometry(new Point(23.4, 7.3), 4.7, 4.7), GeometryCombineMode.Exclude, null);

                // Signature hourglass X-frame lines
                Pen xPen = new Pen(Brushes.Black, 1.25);
                xPen.Freeze();
                g = Geometry.Combine(g, Geometry.Parse("M11.6,0.2 L18.4,14.4").GetWidenedPathGeometry(xPen), GeometryCombineMode.Exclude, null);
                g = Geometry.Combine(g, Geometry.Parse("M18.4,0.2 L11.6,14.4").GetWidenedPathGeometry(xPen), GeometryCombineMode.Exclude, null);

                // Hubs + 6 curved turbine blades in each fan
                Pen bPen = new Pen(Brushes.Black, 0.85);
                bPen.StartLineCap = PenLineCap.Round;
                bPen.EndLineCap = PenLineCap.Round;
                bPen.Freeze();
                double[] centers = new double[] { 6.6, 23.4 };
                for (int cIdx = 0; cIdx < centers.Length; cIdx++)
                {
                    double cx = centers[cIdx];
                    g = Geometry.Combine(g, new EllipseGeometry(new Point(cx, 7.3), 1.45, 1.45), GeometryCombineMode.Union, null);
                    for (int i = 0; i < 6; i++)
                    {
                        double a0 = i * 60.0 * Math.PI / 180.0;
                        double aM = (i * 60.0 + 28.0) * Math.PI / 180.0;
                        double a1 = (i * 60.0 + 46.0) * Math.PI / 180.0;
                        PathFigure pf = new PathFigure(
                            new Point(cx + 1.25 * Math.Cos(a0), 7.3 + 1.25 * Math.Sin(a0)),
                            new PathSegment[]
                            {
                                new QuadraticBezierSegment(
                                    new Point(cx + 3.2 * Math.Cos(aM), 7.3 + 3.2 * Math.Sin(aM)),
                                    new Point(cx + 4.75 * Math.Cos(a1), 7.3 + 4.75 * Math.Sin(a1)),
                                    true)
                            },
                            false);
                        PathGeometry pg = new PathGeometry(new PathFigure[] { pf });
                        g = Geometry.Combine(g, pg.GetWidenedPathGeometry(bPen), GeometryCombineMode.Union, null);
                    }
                }

                // Bottom PCIe connector tabs
                g = Geometry.Combine(g, new RectangleGeometry(new Rect(4.2, 14.3, 6.2, 1.5), 0.4, 0.4), GeometryCombineMode.Union, null);
                g = Geometry.Combine(g, new RectangleGeometry(new Rect(11.6, 14.3, 2.6, 1.5), 0.4, 0.4), GeometryCombineMode.Union, null);
                g.Freeze();

                _gpuGeometry = g;
                return _gpuGeometry;
            }
        }

        public static FrameworkElement CreateGpuIcon(double size, Color color)
        {
            Path p = new Path();
            p.Data = GetGpuGeometry();
            p.Fill = FreezeBrush(color);

            Canvas c = new Canvas();
            c.Width = 30;
            c.Height = 16;
            c.Children.Add(p);

            Viewbox vb = new Viewbox();
            vb.Width = size * 1.72;
            vb.Height = size * 0.94;
            vb.Stretch = Stretch.Uniform;
            vb.Child = c;
            return vb;
        }

        public static string FormatVramGb(ulong bytes)
        {
            double gb = bytes / (1024.0 * 1024.0 * 1024.0);
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0}", gb);
        }
    }

    public sealed class SparklineGraph : FrameworkElement
    {
        private float[] _values = new float[0];
        private Color _lineColor = Color.FromRgb(0x38, 0xBD, 0xF8);
        private Color _gridColor = Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF);
        private int _capacity = 60;
        private bool _fixedRange;
        private float _fixedMin;
        private float _fixedMax = 100f;

        public SparklineGraph()
        {
            SnapsToDevicePixels = true;
            ClipToBounds = true;
        }

        public void Update(float[] values, Color lineColor, Color gridColor, int capacity)
        {
            Update(values, lineColor, gridColor, capacity, false, 0f, 100f);
        }

        public void Update(float[] values, Color lineColor, Color gridColor, int capacity, bool fixedRange, float fixedMin, float fixedMax)
        {
            _values = values ?? new float[0];
            _lineColor = lineColor;
            _gridColor = gridColor;
            _capacity = Math.Max(20, capacity);
            _fixedRange = fixedRange;
            _fixedMin = fixedMin;
            _fixedMax = fixedMax;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 8 || h <= 6) return;

            double padLeft = 2.0;
            double padRight = 5.0;
            double padTop = 5.0;
            double padBot = 3.0;
            double plotW = w - padLeft - padRight;
            double plotH = h - padTop - padBot;

            // Subtle horizontal guide lines
            Pen gridPen = new Pen(Theme.FreezeBrush(_gridColor), 1.0);
            gridPen.Freeze();
            dc.DrawLine(gridPen, new Point(0, Math.Round(h * 0.25) + 0.5), new Point(w, Math.Round(h * 0.25) + 0.5));
            dc.DrawLine(gridPen, new Point(0, Math.Round(h * 0.55) + 0.5), new Point(w, Math.Round(h * 0.55) + 0.5));
            dc.DrawLine(gridPen, new Point(0, Math.Round(h * 0.85) + 0.5), new Point(w, Math.Round(h * 0.85) + 0.5));

            if (_values == null || _values.Length < 1) return;

            float minV;
            float maxV;
            float range;
            if (_fixedRange)
            {
                minV = _fixedMin;
                maxV = _fixedMax;
                range = Math.Max(1f, maxV - minV);
            }
            else
            {
                float minVal = _values[0];
                float maxVal = _values[0];
                for (int i = 1; i < _values.Length; i++)
                {
                    if (_values[i] < minVal) minVal = _values[i];
                    if (_values[i] > maxVal) maxVal = _values[i];
                }
                minV = Math.Max(15f, minVal - 4f);
                maxV = Math.Min(108f, maxVal + 4f);
                float span = maxV - minV;
                if (span < 16f)
                {
                    float mid = (minV + maxV) * 0.5f;
                    minV = Math.Max(15f, mid - 8f);
                    maxV = Math.Min(108f, minV + 16f);
                }
                range = Math.Max(12f, maxV - minV);
            }

            int count = _values.Length;
            if (count == 1)
            {
                double y = padTop + plotH * (1.0 - (_values[0] - minV) / range);
                Brush dot = Theme.FreezeBrush(_lineColor);
                dc.DrawEllipse(dot, null, new Point(padLeft + plotW, y), 2.4, 2.4);
                return;
            }

            double stepX = plotW / (double)(Math.Max(_capacity, count) - 1);
            double startX = padLeft + plotW - (count - 1) * stepX;

            StreamGeometry lineGeom = new StreamGeometry();
            StreamGeometry fillGeom = new StreamGeometry();

            Point firstPt = new Point();
            Point lastPt = new Point();

            using (StreamGeometryContext lc = lineGeom.Open())
            using (StreamGeometryContext fc = fillGeom.Open())
            {
                for (int i = 0; i < count; i++)
                {
                    double x = startX + i * stepX;
                    double norm = (_values[i] - minV) / range;
                    if (norm < 0) norm = 0;
                    if (norm > 1) norm = 1;
                    double y = padTop + plotH * (1.0 - norm);
                    Point pt = new Point(x, y);
                    if (i == 0)
                    {
                        firstPt = pt;
                        lc.BeginFigure(pt, false, false);
                        fc.BeginFigure(new Point(x, h), true, true);
                        fc.LineTo(pt, false, false);
                    }
                    else
                    {
                        lc.LineTo(pt, true, true);
                        fc.LineTo(pt, false, false);
                    }
                    lastPt = pt;
                }
                fc.LineTo(new Point(lastPt.X, h), false, false);
            }
            lineGeom.Freeze();
            fillGeom.Freeze();

            LinearGradientBrush fillBrush = new LinearGradientBrush(
                Color.FromArgb(0x52, _lineColor.R, _lineColor.G, _lineColor.B),
                Color.FromArgb(0x04, _lineColor.R, _lineColor.G, _lineColor.B),
                new Point(0, 0),
                new Point(0, 1));
            fillBrush.Freeze();

            dc.DrawGeometry(fillBrush, null, fillGeom);

            Pen linePen = new Pen(Theme.FreezeBrush(_lineColor), 1.6);
            linePen.LineJoin = PenLineJoin.Round;
            linePen.StartLineCap = PenLineCap.Round;
            linePen.EndLineCap = PenLineCap.Round;
            linePen.Freeze();
            dc.DrawGeometry(null, linePen, lineGeom);

            // Live glow dot at the latest point
            Brush glow = Theme.FreezeBrush(Color.FromArgb(0x45, _lineColor.R, _lineColor.G, _lineColor.B));
            dc.DrawEllipse(glow, null, lastPt, 4.5, 4.5);
            dc.DrawEllipse(Theme.FreezeBrush(_lineColor), null, lastPt, 2.3, 2.3);
        }
    }
}
