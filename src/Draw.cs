using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Gostergeler
{
    /// <summary>How a value maps onto a dial.</summary>
    public class Scale
    {
        public double Min, Max, Step; public int Minor = 5; public bool Log;
        public double RedFrom = double.NaN;
        public Func<double, string> Label = delegate(double v) { return v.ToString("0.##", Ui.Tr); };

        public Scale(double min, double max, double step) { Min = min; Max = max; Step = step; }
        public static Scale Decades(double min, double max)
        {
            Scale s = new Scale(min, max, 10); s.Log = true;
            s.Label = delegate(double v) { return v >= 1000 ? (v / 1000).ToString("0") + "k" : v.ToString("0.##", Ui.Tr); };
            return s;
        }
        public Scale Red(double from) { RedFrom = from; return this; }
        public Scale Minors(int n) { Minor = n; return this; }

        public double Frac(double v)
        {
            if (double.IsNaN(v)) return 0;
            double f = Log ? (v <= Min ? 0 : Math.Log10(v / Min) / Math.Log10(Max / Min)) : (v - Min) / (Max - Min);
            return f < -0.015 ? -0.015 : f > 1.025 ? 1.025 : f;   // the needle rests on a stop pin
        }
        public List<double> Majors()
        {
            List<double> l = new List<double>();
            if (Log) for (double v = Min; v <= Max * 1.001; v *= 10) l.Add(v);
            else for (int i = 0; Min + i * Step <= Max + Step * 1e-6; i++) l.Add(Min + i * Step);
            return l;
        }
        public List<double> Minors()
        {
            List<double> l = new List<double>();
            foreach (double m in Majors())
            {
                if (Log) { for (int k = 2; k < 10; k++) if (m * k < Max) l.Add(m * k); }
                else for (int k = 1; k < Minor; k++) if (m + Step * k / Minor < Max) l.Add(m + Step * k / Minor);
            }
            return l;
        }
    }

    /// <summary>A moving needle: a damped spring, so it swings and settles like a real movement.</summary>
    public class Needle
    {
        public Func<Snapshot, double> Get; public Func<Snapshot, double> GetPeak;
        public Func<double, string> Format; public Scale Scale;
        public double A0, A1;
        public RotateTransform Rot = new RotateTransform(), ShadowRot = new RotateTransform(), PeakRot;
        public TextBlock Read;
        public string Tip; public double Lo = double.NaN, Hi = double.NaN, Last = double.NaN;
        double pos = -0.015, vel, target = -0.015;

        public void Aim(Snapshot s, bool digits)
        {
            double v; try { v = Get(s); } catch (Exception) { v = double.NaN; }
            Last = v;
            if (!double.IsNaN(v)) { if (!(Lo <= v)) Lo = v; if (!(Hi >= v)) Hi = v; }
            target = double.IsNaN(v) ? -0.015 : Scale.Frac(v);
            if (digits && Read != null)
            {
                string t = double.IsNaN(v) ? "—" : Format(v);
                if (Read.Text != t) Read.Text = t;
            }
            if (PeakRot != null && GetPeak != null)
            {
                double p = GetPeak(s);
                PeakRot.Angle = A0 + (A1 - A0) * Scale.Frac(p);
            }
        }
        /// <summary>Advances the spring; false when it has come to rest.</summary>
        public bool Step(double dt)
        {
            if (Math.Abs(target - pos) < 0.0006 && Math.Abs(vel) < 0.004) { vel = 0; return false; }
            const double w = 24, z = 0.78;
            int n = 1 + (int)(dt / 0.012); double h = dt / n;
            for (int i = 0; i < n; i++)
            {
                vel += (w * w * (target - pos) - 2 * z * w * vel) * h; pos += vel * h;
                if (pos < -0.02) { pos = -0.02; vel = 0; }
                if (pos > 1.03) { pos = 1.03; vel = 0; }
            }
            Place(); return true;
        }
        public void Place() { Rot.Angle = ShadowRot.Angle = A0 + (A1 - A0) * pos; }
    }

    public class Counter { public Func<Snapshot, string> Get; public TextBlock Read; }
    public class Lamp { public Func<Snapshot, bool> On; public Shape Glow; }

    public static class Ui
    {
        public static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        public static readonly FontFamily Din = new FontFamily("Bahnschrift, Segoe UI");
        static readonly Typeface Normal = new Typeface(Din, FontStyles.Normal, FontWeights.Normal, FontStretches.SemiCondensed);
        static readonly Typeface Bold = new Typeface(Din, FontStyles.Normal, FontWeights.SemiBold, FontStretches.SemiCondensed);

        // Only the dials give light: everything drawn with these brushes is lit from behind.
        public static Brush Ink, Red, Pointer, Halo, Drum; static double glow;
        public static readonly Color CPlate = C("#0B0B0A");
        public static readonly Brush Engrave = B(C("#8F897A")), Black = B(C("#050504"));
        static Ui() { SetGlow(.8); }
        /// <summary>Strength of the lamps behind the dials, 0..1.</summary>
        public static void SetGlow(double k)
        {
            glow = k; Ink = B(Lit("#FFC63A")); Red = B(Lit("#FF4B1F")); Pointer = B(Lit("#FFDD6E")); Drum = B(Lit("#E0A93A"));
            Color h = C("#FFB01E"); Halo = B(Color.FromArgb((byte)(70 * k), h.R, h.G, h.B));
        }
        static Color Lit(string s) { Color c = C(s); return Color.FromRgb((byte)(c.R * glow), (byte)(c.G * glow), (byte)(c.B * glow)); }

        public static Color C(string s) { return (Color)ColorConverter.ConvertFromString(s); }
        public static Brush B(Color c) { SolidColorBrush b = new SolidColorBrush(c); b.Freeze(); return b; }
        public static Brush A(byte a, Color c) { return B(Color.FromArgb(a, c.R, c.G, c.B)); }
        public static Pen P(Brush b, double w) { Pen p = new Pen(b, w); p.Freeze(); return p; }
        public static Brush Lin(string a, string b, double angle)
        {
            LinearGradientBrush g = new LinearGradientBrush(C(a), C(b), angle); g.Freeze(); return g;
        }

        public static void Text(DrawingContext dc, string s, double x, double y, double size, Brush b, bool bold, int align, double maxW)
        {
            FormattedText f = new FormattedText(s, Tr, FlowDirection.LeftToRight, bold ? Bold : Normal, size, b, 1.0);
            if (maxW > 0) { f.MaxTextWidth = maxW; f.MaxLineCount = 1; f.Trimming = TextTrimming.CharacterEllipsis; }
            double w = f.Width;
            dc.DrawText(f, new Point(align == 0 ? x - w / 2 : align > 0 ? x - w : x, y - f.Height / 2));
        }

        public static Point Pol(double cx, double cy, double r, double deg)
        {
            double a = deg * Math.PI / 180; return new Point(cx + r * Math.Sin(a), cy - r * Math.Cos(a));
        }

        static void Arc(DrawingContext dc, Pen p, double cx, double cy, double r, double a0, double a1)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(Pol(cx, cy, r, a0), false, false);
                c.ArcTo(Pol(cx, cy, r, a1), new Size(r, r), 0, Math.Abs(a1 - a0) > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze(); dc.DrawGeometry(null, p, g);
        }

        // ---------- panel furniture ----------
        static ImageBrush hammer;
        /// <summary>Hammertone enamel: smooth seamless noise lit from the top left.</summary>
        public static Brush Hammertone()
        {
            if (hammer != null) return hammer;
            const int N = 384; Random rnd = new Random(7);
            double[,] h = new double[N, N];
            foreach (int cell in new int[] { 12, 6 })
            {
                int g = N / cell; double[,] v = new double[g, g];
                for (int i = 0; i < g; i++) for (int j = 0; j < g; j++) v[i, j] = rnd.NextDouble();
                double amp = cell == 12 ? 1.0 : 0.35;
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                    {
                        int gx = x / cell, gy = y / cell;
                        double fx = (x % cell) / (double)cell, fy = (y % cell) / (double)cell;
                        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
                        double a = v[gx, gy] * (1 - fx) + v[(gx + 1) % g, gy] * fx;
                        double b = v[gx, (gy + 1) % g] * (1 - fx) + v[(gx + 1) % g, (gy + 1) % g] * fx;
                        h[x, y] += amp * (a * (1 - fy) + b * fy);
                    }
            }
            byte[] px = new byte[N * N * 4]; Color c0 = C("#1D2020");
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                {
                    double d = (h[(x + 1) % N, y] - h[(x + N - 1) % N, y]) + (h[x, (y + 1) % N] - h[x, (y + N - 1) % N]);
                    double k = 1.0 + d * 0.42; int o = (y * N + x) * 4;
                    px[o] = Clip(c0.B * k); px[o + 1] = Clip(c0.G * k); px[o + 2] = Clip(c0.R * k); px[o + 3] = 255;
                }
            BitmapSource bmp = BitmapSource.Create(N, N, 96, 96, PixelFormats.Bgra32, null, px, N * 4); bmp.Freeze();
            hammer = new ImageBrush(bmp);
            hammer.TileMode = TileMode.Tile; hammer.ViewportUnits = BrushMappingMode.Absolute; hammer.Viewport = new Rect(0, 0, 256, 256);
            hammer.Freeze(); return hammer;
        }
        static byte Clip(double v) { return (byte)(v < 0 ? 0 : v > 255 ? 255 : v); }

        public static void Module(DrawingContext dc, Rect r)
        {
            dc.DrawRoundedRectangle(Hammertone(), null, r, 5, 5);
            LinearGradientBrush sheen = new LinearGradientBrush(Color.FromArgb(12, 255, 255, 240), Color.FromArgb(90, 0, 0, 0), 90);
            dc.DrawRoundedRectangle(sheen, null, r, 5, 5);
            Rect i = r; i.Inflate(-0.75, -0.75);
            dc.DrawRoundedRectangle(null, P(Lin("#3B4140", "#080909", 90), 1.5), i, 4.5, 4.5);
            Screw(dc, r.Left + 13, r.Top + 13, 25); Screw(dc, r.Right - 13, r.Top + 13, 110);
            Screw(dc, r.Left + 13, r.Bottom - 13, 70); Screw(dc, r.Right - 13, r.Bottom - 13, 160);
        }

        static void Screw(DrawingContext dc, double x, double y, double slot)
        {
            dc.DrawEllipse(A(110, Colors.Black), null, new Point(x + .6, y + 1.2), 6.4, 6.4);
            dc.DrawEllipse(Lin("#55534D", "#24231F", 60), P(B(C("#0E0E0D")), .6), new Point(x, y), 5.6, 5.6);
            Point a = Pol(x, y, 4.6, slot), b = Pol(x, y, 4.6, slot + 180);
            dc.DrawLine(P(B(C("#0C0C0B")), 1.5), a, b);
        }

        /// <summary>Engraved black label plate.</summary>
        public static void Plate(DrawingContext dc, Rect r)
        {
            dc.DrawRoundedRectangle(A(90, Colors.Black), null, new Rect(r.X + 1, r.Y + 1.5, r.Width, r.Height), 3, 3);
            dc.DrawRoundedRectangle(B(CPlate), P(B(C("#2A2825")), .8), r, 3, 3);
        }

        static void DrumWindow(DrawingContext dc, Rect r)
        {
            dc.DrawRoundedRectangle(Black, P(Lin("#030303", "#35332E", 90), 1), r, 2, 2);
            LinearGradientBrush g = new LinearGradientBrush();
            g.StartPoint = new Point(0, 0); g.EndPoint = new Point(0, 1);
            g.GradientStops.Add(new GradientStop(C("#060505"), 0)); g.GradientStops.Add(new GradientStop(C("#1B1814"), .5));
            g.GradientStops.Add(new GradientStop(C("#060505"), 1));
            Rect i = r; i.Inflate(-1.5, -1.5); dc.DrawRectangle(g, null, i);
        }

        /// <summary>Dark dial with a lamp behind the pivot, fading towards the rim.</summary>
        static Brush Face(double lampY, double reach)
        {
            RadialGradientBrush g = new RadialGradientBrush();
            g.GradientOrigin = g.Center = new Point(.5, lampY); g.RadiusX = .62; g.RadiusY = reach;
            g.GradientStops.Add(new GradientStop(Dim("#7A4C08"), 0)); g.GradientStops.Add(new GradientStop(Dim("#4A2D06"), .4));
            g.GradientStops.Add(new GradientStop(Dim("#241603"), .75)); g.GradientStops.Add(new GradientStop(C("#0C0803"), 1)); g.Freeze(); return g;
        }
        static Color Dim(string s) { Color c = Lit(s), d = C("#0C0803"); return Color.FromRgb(Math.Max(c.R, d.R), Math.Max(c.G, d.G), Math.Max(c.B, d.B)); }
        // ---------- views under construction ----------
        public static Rect ToolRect(View v, Rect r, Needle n)
        {
            Rectangle hit = new Rectangle(); hit.Width = r.Width; hit.Height = r.Height; hit.Fill = Brushes.Transparent;
            Canvas.SetLeft(hit, r.X); Canvas.SetTop(hit, r.Y); hit.ToolTip = n.Tip;
            hit.ToolTipOpening += delegate
            {
                hit.ToolTip = n.Tip + "\nŞimdi: " + Show(n, n.Last) + "\nEn düşük: " + Show(n, n.Lo) + "\nEn yüksek: " + Show(n, n.Hi) + "\n(panel açıldığından beri)";
            };
            v.Hits.Children.Add(hit); return r;
        }
        static string Show(Needle n, double x) { return double.IsNaN(x) ? "okunamıyor" : n.Format(x); }

        static TextBlock Read(View v, double x, double y, double w, double size, Brush b, TextAlignment al)
        {
            TextBlock t = new TextBlock();
            t.FontFamily = Din; t.FontSize = size; t.Foreground = b; t.Width = w; t.TextAlignment = al; t.Text = "—";
            t.FontStretch = FontStretches.SemiCondensed;
            t.LineHeight = size * 1.2; t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            Canvas.SetLeft(t, x); Canvas.SetTop(t, y - size * .6); v.Texts.Children.Add(t); return t;
        }

        static void AddNeedle(View v, Needle n, double cx, double cy, double len, double tail, double w, Brush color, Geometry clip)
        {
            Canvas layer = v.Needles;
            if (clip != null) { layer = new Canvas(); layer.Clip = clip; v.Needles.Children.Add(layer); }
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(new Point(-w / 2, tail), true, true);
                c.LineTo(new Point(-w * .18, -len), true, false); c.LineTo(new Point(w * .18, -len), true, false);
                c.LineTo(new Point(w / 2, tail), true, false);
            }
            g.Freeze();
            StreamGeometry hg = new StreamGeometry(); double hw = w * .5 + 2.6;
            using (StreamGeometryContext c = hg.Open())
            {
                c.BeginFigure(new Point(-hw, tail), true, true); c.LineTo(new Point(-hw * .7, -len), true, false);
                c.LineTo(new Point(0, -len - 3), true, false); c.LineTo(new Point(hw * .7, -len), true, false); c.LineTo(new Point(hw, tail), true, false);
            }
            hg.Freeze();
            Path sh = new Path(); sh.Data = hg; sh.Fill = Halo; sh.RenderTransform = n.ShadowRot;
            Canvas.SetLeft(sh, cx); Canvas.SetTop(sh, cy); layer.Children.Add(sh);
            if (n.GetPeak != null)
            {
                n.PeakRot = new RotateTransform(n.A0);
                Path pk = new Path(); pk.Data = new LineGeometry(new Point(0, 0), new Point(0, -len)); pk.Stroke = Red; pk.StrokeThickness = .9;
                pk.RenderTransform = n.PeakRot; Canvas.SetLeft(pk, cx); Canvas.SetTop(pk, cy); layer.Children.Add(pk);
            }
            Path nd = new Path(); nd.Data = g; nd.Fill = color; nd.RenderTransform = n.Rot;
            Canvas.SetLeft(nd, cx); Canvas.SetTop(nd, cy); layer.Children.Add(nd);
            n.Place(); v.Meters.Add(n);
        }

        static void Ticks(DrawingContext dc, Scale s, double cx, double cy, double rOut, double major, double minor, double a0, double a1,
            double rNum, double numSize)
        {
            if (!double.IsNaN(s.RedFrom))
                Arc(dc, P(Red, major * .55), cx, cy, rOut - major * .28, a0 + (a1 - a0) * s.Frac(s.RedFrom), a1);
            Arc(dc, P(Ink, .8), cx, cy, rOut, a0, a1);
            foreach (double m in s.Minors()) { double a = a0 + (a1 - a0) * s.Frac(m); dc.DrawLine(P(Ink, .7), Pol(cx, cy, rOut, a), Pol(cx, cy, rOut - minor, a)); }
            foreach (double m in s.Majors())
            {
                double a = a0 + (a1 - a0) * s.Frac(m);
                dc.DrawLine(P(Ink, 1.7), Pol(cx, cy, rOut, a), Pol(cx, cy, rOut - major, a));
                if (numSize > 0)
                {
                    Point p = Pol(cx, cy, rNum, a);
                    bool red = !double.IsNaN(s.RedFrom) && m >= s.RedFrom - 1e-9;
                    Text(dc, s.Label(m), p.X, p.Y, numSize, red ? Red : Ink, true, 0, 0);
                }
            }
        }

        /// <summary>Large round instrument, 270° sweep.</summary>
        public static void Round(View v, double cx, double cy, double r, string label, string unit, Needle n)
        {
            n.A0 = -135; n.A1 = 135; double f = r - 12;
            n.Read = Read(v, cx - 36, cy + f * .73, 72, 15, Drum, TextAlignment.Center);
            v.Under.Add(delegate(DrawingContext dc)
            {
                dc.DrawEllipse(A(100, Colors.Black), null, new Point(cx + 2, cy + 4), r + 1, r + 1);
                dc.DrawEllipse(Lin("#2A2826", "#060606", 70), null, new Point(cx, cy), r, r);
                dc.DrawEllipse(null, P(Lin("#050505", "#2E2C29", 70), 1.5), new Point(cx, cy), r - 4, r - 4);
                dc.DrawEllipse(Face(.5, .62), P(Lin("#4C4943", "#1A1917", 60), 2.2), new Point(cx, cy), f + 1, f + 1);
                RadialGradientBrush sh = new RadialGradientBrush();
                sh.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), .88)); sh.GradientStops.Add(new GradientStop(Color.FromArgb(95, 30, 20, 0), 1));
                dc.DrawEllipse(sh, null, new Point(cx, cy + 1), f, f);
                DrumWindow(dc, new Rect(cx - 36, cy + f * .73 - 11, 72, 22));
            });
            v.Lit.Add(delegate(DrawingContext dc)
            {
                Ticks(dc, n.Scale, cx, cy, f - 7, 13, 7, -135, 135, f - 32, 13.5);
                Text(dc, label, cx, cy - f * .33, 11.5, Ink, true, 0, 0);
                Text(dc, unit, cx, cy - f * .33 + 13, 10, Ink, false, 0, 0);
            });
            AddNeedle(v, n, cx, cy, f - 11, 22, 5.2, Pointer, null);
            v.Over.Add(delegate(DrawingContext dc)
            {
                dc.DrawEllipse(A(80, Colors.Black), null, new Point(cx + 1.5, cy + 2.5), 11, 11);
                dc.DrawEllipse(Lin("#2C2A27", "#080807", 60), P(B(C("#040404")), .8), new Point(cx, cy), 10.5, 10.5);
                dc.DrawEllipse(Lin("#5A564D", "#25231F", 60), null, new Point(cx, cy), 3, 3);
                dc.PushClip(new EllipseGeometry(new Point(cx, cy), f, f));
                dc.DrawEllipse(new LinearGradientBrush(Color.FromArgb(15, 255, 255, 255), Color.FromArgb(1, 255, 255, 255), 90), null,
                    new Point(cx - f * .1, cy - f * .78), f * 1.05, f * .62);
                dc.Pop();
            });
            ToolRect(v, new Rect(cx - r, cy - r, 2 * r, 2 * r), n);
        }

        /// <summary>Rectangular panel meter. size: 0 = thread mini, 1 = normal, 2 = catalogue tile (two-line caption).</summary>
        public static void Meter(View v, Rect r, string label, Needle n, int size)
        {
            double strip = size == 0 ? 17 : size == 1 ? 25 : 31, sweep = size == 0 ? 44 : 47;
            n.A0 = -sweep; n.A1 = sweep;
            Rect face = new Rect(r.X + 4, r.Y + 4, r.Width - 8, r.Height - 4 - strip);
            double num = size == 0 ? 0 : size == 1 ? 9.5 : 8, drop = size == 0 ? 5 : 9;
            double top = size == 0 ? 5 : num + 8;
            double cx = r.X + r.Width / 2, cy = face.Bottom + drop;
            double R = Math.Min(face.Height + drop - top, (face.Width / 2 - (num > 0 ? 16 : 5)) / Math.Sin(sweep * Math.PI / 180));
            double sy = face.Bottom + strip / 2;
            if (size == 2) n.Read = Read(v, r.X + 4, sy + 7, r.Width - 8, 11, Drum, TextAlignment.Center);
            else n.Read = Read(v, r.X + 4, sy, r.Width - 12, size == 0 ? 10 : 12.5, Drum, TextAlignment.Right);
            v.Under.Add(delegate(DrawingContext dc)
            {
                dc.DrawRoundedRectangle(A(100, Colors.Black), null, new Rect(r.X + 1.5, r.Y + 2.5, r.Width, r.Height), 4, 4);
                dc.DrawRoundedRectangle(Lin("#1A1918", "#090908", 90), P(Lin("#383632", "#030303", 90), .9), r, 4, 4);
                dc.DrawRectangle(Face(1.0, 1.15), null, face);
                dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(80, 30, 20, 0), Color.FromArgb(0, 30, 20, 0), 90), null, new Rect(face.X, face.Y, face.Width, 7));
            });
            v.Lit.Add(delegate(DrawingContext dc)
            {
                Ticks(dc, n.Scale, cx, cy, R, size == 1 ? 8 : 6, size == 1 ? 4.5 : 3.5, -sweep, sweep, R + num * .5 + 3, num);
            });
            AddNeedle(v, n, cx, cy, R - 1.5, 0, size == 1 ? 2.8 : 2.2, Pointer, new RectangleGeometry(face));
            v.Over.Add(delegate(DrawingContext dc)
            {
                dc.PushClip(new RectangleGeometry(face));
                dc.DrawEllipse(Lin("#201E1C", "#090908", 90), null, new Point(cx, cy), size == 0 ? 9 : 17, size == 0 ? 9 : 17);
                StreamGeometry g = new StreamGeometry();
                using (StreamGeometryContext c = g.Open())
                {
                    c.BeginFigure(face.TopLeft, true, true); c.LineTo(new Point(face.X + face.Width * .55, face.Y), true, false);
                    c.LineTo(new Point(face.X + face.Width * .25, face.Bottom), true, false); c.LineTo(face.BottomLeft, true, false);
                }
                dc.DrawGeometry(A(8, Colors.White), null, g);
                dc.Pop();
                dc.DrawRectangle(null, P(Lin("#030303", "#2B2926", 90), 1), face);
                if (size == 2) Text(dc, label, cx, sy - 6, 9, Engrave, false, 0, r.Width - 8);
                else Text(dc, label, r.X + 8, sy, size == 0 ? 9 : 10.5, Engrave, false, -1, 0);
            });
            ToolRect(v, r, n);
        }

        /// <summary>Mechanical drum counter for totals and fixed values, where a needle says nothing.</summary>
        public static void Drums(View v, Rect r, string label, Func<Snapshot, string> get)
        {
            Counter c = new Counter(); c.Get = get;
            c.Read = Read(v, r.X + 3, r.Bottom - 11.5, r.Width - 6, 13.5, Drum, TextAlignment.Center);
            v.Counters.Add(c);
            v.Under.Add(delegate(DrawingContext dc)
            {
                Text(dc, label, r.X + r.Width / 2, r.Y + 6.5, 10, Engrave, false, 0, r.Width);
                DrumWindow(dc, new Rect(r.X, r.Bottom - 23, r.Width, 23));
            });
        }

        public static void AddLamp(View v, double x, double y, string label, Color color, Func<Snapshot, bool> on)
        {
            v.Under.Add(delegate(DrawingContext dc)
            {
                dc.DrawEllipse(Lin("#4A4842", "#1F1E1B", 60), null, new Point(x, y), 7.5, 7.5);
                dc.DrawEllipse(B(Color.FromRgb((byte)(color.R / 4), (byte)(color.G / 4), (byte)(color.B / 4))), null, new Point(x, y), 5.6, 5.6);
                Text(dc, label, x + 12, y, 10, Engrave, false, -1, 0);
            });
            RadialGradientBrush g = new RadialGradientBrush();
            g.GradientOrigin = new Point(.4, .35);
            g.GradientStops.Add(new GradientStop(Color.FromRgb((byte)((color.R + 255) / 2), (byte)((color.G + 255) / 2), (byte)((color.B + 200) / 2)), 0)); g.GradientStops.Add(new GradientStop(color, .55)); g.GradientStops.Add(new GradientStop(color, 1));
            Ellipse e = new Ellipse(); e.Width = e.Height = 11.2; e.Fill = g; e.Opacity = .75; e.Visibility = Visibility.Hidden;
            Canvas.SetLeft(e, x - 5.6); Canvas.SetTop(e, y - 5.6); v.Needles.Children.Add(e);
            Lamp l = new Lamp(); l.On = on; l.Glow = e; v.Lamps.Add(l);
        }

        public static TextBlock PlateText(View v, Rect r)
        {
            v.Under.Add(delegate(DrawingContext dc) { Plate(dc, r); });
            TextBlock t = Read(v, r.X + 6, r.Y + r.Height / 2, r.Width - 12, 12.5, Engrave, TextAlignment.Center);
            t.TextTrimming = TextTrimming.CharacterEllipsis; return t;
        }

        /// <summary>Two-position lever switching between the main panel and the full sensor list.</summary>
        public static void Switch(View v, double x, double y, bool all, Action flip)
        {
            v.Under.Add(delegate(DrawingContext dc)
            {
                Brush w = Engrave;
                Text(dc, "ANA", x - 25, y, 10.5, w, !all, 1, 0); Text(dc, "TÜMÜ", x + 25, y, 10.5, w, all, -1, 0);
                dc.DrawRoundedRectangle(Lin("#4A4842", "#1F1E1B", 80), null, new Rect(x - 20, y - 9, 40, 18), 9, 9);
                dc.DrawRoundedRectangle(Black, null, new Rect(x - 17, y - 6, 34, 12), 6, 6);
                double k = all ? x + 10 : x - 10;
                dc.DrawEllipse(A(120, Colors.Black), null, new Point(k + 1, y + 2), 8.5, 8.5);
                dc.DrawEllipse(Lin("#8B877C", "#3A3833", 60), P(B(C("#141312")), .6), new Point(k, y), 8, 8);
            });
            Rectangle hit = new Rectangle(); hit.Width = 130; hit.Height = 28; hit.Fill = Brushes.Transparent;
            hit.Cursor = System.Windows.Input.Cursors.Hand; hit.ToolTip = all ? "Ana panele dön" : "Tüm sensörleri göster";
            Canvas.SetLeft(hit, x - 65); Canvas.SetTop(hit, y - 14);
            hit.MouseLeftButtonDown += delegate(object o, System.Windows.Input.MouseButtonEventArgs e) { e.Handled = true; flip(); };
            v.Hits.Children.Add(hit);
        }
    }

    /// <summary>Static artwork is baked into two bitmaps; only needles and readouts move between them.</summary>
    public class View
    {
        public double W, H;
        public Canvas Root = new Canvas(), Needles = new Canvas(), Texts = new Canvas(), Hits = new Canvas();
        public List<Action<DrawingContext>> Under = new List<Action<DrawingContext>>(), Lit = new List<Action<DrawingContext>>(), Over = new List<Action<DrawingContext>>();
        public List<Needle> Meters = new List<Needle>();
        public List<Counter> Counters = new List<Counter>();
        public List<Lamp> Lamps = new List<Lamp>();
        Image under = new Image(), over = new Image();

        public View(double w, double h)
        {
            W = w; H = h; Root.Width = w; Root.Height = h;
            Root.Children.Add(under); Root.Children.Add(Needles); Root.Children.Add(over);
            Root.Children.Add(Texts); Root.Children.Add(Hits);
        }
        public void Bake(double pxPerUnit)
        {
            ContainerVisual c = new ContainerVisual(); c.Children.Add(Paint(Under));
            DrawingVisual bloom = Paint(Lit);
            System.Windows.Media.Effects.BlurEffect b = new System.Windows.Media.Effects.BlurEffect(); b.Radius = 9 * pxPerUnit;
            bloom.Effect = b; bloom.Opacity = .75; c.Children.Add(bloom); c.Children.Add(Paint(Lit));
            Bake(under, c, pxPerUnit); Bake(over, Paint(Over), pxPerUnit);
        }
        static DrawingVisual Paint(List<Action<DrawingContext>> acts)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen()) foreach (Action<DrawingContext> a in acts) a(dc);
            return dv;
        }
        void Bake(Image img, Visual dv, double k)
        {
            RenderTargetBitmap b = new RenderTargetBitmap((int)Math.Ceiling(W * k), (int)Math.Ceiling(H * k), 96 * k, 96 * k, PixelFormats.Pbgra32);
            b.Render(dv); b.Freeze();
            img.Source = b; img.Width = b.PixelWidth / k; img.Height = b.PixelHeight / k; img.Stretch = Stretch.Fill;
        }
        /// <summary>Needles follow every reading; digits change ten times a second, or nobody could read them.</summary>
        public void Aim(Snapshot s, bool digits)
        {
            foreach (Needle n in Meters) n.Aim(s, digits);
            if (!digits) return;
            foreach (Counter c in Counters)
            {
                string t; try { t = c.Get(s); } catch (Exception) { t = "—"; }
                if (c.Read.Text != t) c.Read.Text = t;
            }
            foreach (Lamp l in Lamps) l.Glow.Visibility = l.On(s) ? Visibility.Visible : Visibility.Hidden;
        }
        public bool Step(double dt) { bool any = false; foreach (Needle n in Meters) any |= n.Step(dt); return any; }
    }
}
