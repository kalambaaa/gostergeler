# Draws the logo (a G that is also a gauge) and writes logo.png and gostergeler.ico next to this script.
Add-Type -AssemblyName PresentationCore, WindowsBase, System.Xaml
Add-Type -ReferencedAssemblies PresentationCore, WindowsBase, System.Xaml -TypeDefinition @'
using System; using System.Collections.Generic; using System.IO; using System.Windows; using System.Windows.Media; using System.Windows.Media.Effects; using System.Windows.Media.Imaging;
public static class Logo
{
    static Color C(string s) { return (Color)ColorConverter.ConvertFromString(s); }
    static Brush B(string s) { return new SolidColorBrush(C(s)); }
    static Point Pol(double r, double deg) { double a = deg * Math.PI / 180; return new Point(50 + r * Math.Sin(a), 50 - r * Math.Cos(a)); }
    static void Arc(DrawingContext dc, Brush b, double w, double r, double from, double to)   // clockwise, 0 = up
    {
        StreamGeometry g = new StreamGeometry();
        using (StreamGeometryContext c = g.Open()) { c.BeginFigure(Pol(r, from), false, false); c.ArcTo(Pol(r, to), new Size(r, r), 0, to - from > 180, SweepDirection.Clockwise, true, false); }
        dc.DrawGeometry(null, new Pen(b, w), g);
    }
    // everything on a 100 x 100 field; small icons lose the notches and gain weight
    static void Lit(DrawingContext dc, bool small)
    {
        double w = small ? 15 : 11.5, r = small ? 30 : 31.5;
        LinearGradientBrush amber = new LinearGradientBrush(C("#FFD867"), C("#F2A21C"), 90);
        amber.MappingMode = BrushMappingMode.Absolute; amber.StartPoint = new Point(50, 15); amber.EndPoint = new Point(50, 85);
        Arc(dc, B("#FF4B1F"), w, r, 90, 136); Arc(dc, amber, w, r, 140, 408);
        double h = small ? 5 : 3.6;
        StreamGeometry n = new StreamGeometry();
        using (StreamGeometryContext c = n.Open())
        {
            c.BeginFigure(new Point(50, 50 - h), true, true); c.LineTo(new Point(50 + r + w / 2, 50 - h * .42), true, false);
            c.LineTo(new Point(50 + r + w / 2, 50 + h * .42), true, false); c.LineTo(new Point(50, 50 + h), true, false);
        }
        dc.DrawGeometry(B("#FFE9A6"), null, n);
    }
    static void Draw(DrawingContext dc, bool small)
    {
        dc.DrawRoundedRectangle(new LinearGradientBrush(C("#2A2C2B"), C("#0D0E0E"), 90), null, new Rect(2, 2, 96, 96), 21, 21);
        if (!small) dc.DrawRoundedRectangle(null, new Pen(new LinearGradientBrush(C("#5A5D5A"), C("#151615"), 90), 1.2), new Rect(2.6, 2.6, 94.8, 94.8), 20.5, 20.5);
        RadialGradientBrush lamp = new RadialGradientBrush();
        lamp.GradientStops.Add(new GradientStop(C("#8A5608"), 0)); lamp.GradientStops.Add(new GradientStop(C("#3A2305"), .6)); lamp.GradientStops.Add(new GradientStop(C("#100A03"), 1));
        dc.DrawEllipse(lamp, small ? null : new Pen(B("#070707"), 1.5), new Point(50, 50), 42, 42);
    }
    static DrawingVisual V(Action<DrawingContext> a) { DrawingVisual v = new DrawingVisual(); using (DrawingContext dc = v.RenderOpen()) a(dc); return v; }
    public static byte[] Png(int px)
    {
        bool small = px <= 32; double k = px / 100.0;
        ContainerVisual all = new ContainerVisual(); all.Transform = new ScaleTransform(k, k);
        all.Children.Add(V(delegate(DrawingContext dc) { Draw(dc, small); }));
        if (px >= 48)
        {
            DrawingVisual glow = V(delegate(DrawingContext dc) { Lit(dc, small); });
            BlurEffect e = new BlurEffect(); e.Radius = 12 * k; glow.Effect = e; glow.Opacity = .7; all.Children.Add(glow);
        }
        all.Children.Add(V(delegate(DrawingContext dc)
        {
            Lit(dc, small);
            if (!small) for (int a = 160; a <= 390; a += 23) dc.DrawLine(new Pen(B("#1A1004"), 1.9), Pol(31.5, a), Pol(37.6, a));
            dc.DrawEllipse(B("#0B0B0A"), new Pen(B("#FFC63A"), small ? 3.5 : 2), new Point(50, 50), small ? 7 : 7.5, small ? 7 : 7.5);
        }));
        RenderTargetBitmap b = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32); b.Render(all);
        PngBitmapEncoder enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(b));
        using (MemoryStream m = new MemoryStream()) { enc.Save(m); return m.ToArray(); }
    }
    public static void Ico(string path, int[] sizes)
    {
        List<byte[]> img = new List<byte[]>(); foreach (int s in sizes) img.Add(Png(s));
        using (BinaryWriter w = new BinaryWriter(File.Create(path)))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length); int at = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] % 256)); w.Write((byte)(sizes[i] % 256)); w.Write((short)0); w.Write((short)1); w.Write((short)32);
                w.Write(img[i].Length); w.Write(at); at += img[i].Length;
            }
            foreach (byte[] b in img) w.Write(b);
        }
    }
}
'@
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'logo.png'), [Logo]::Png(512))
[Logo]::Ico((Join-Path $PSScriptRoot 'gostergeler.ico'), [int[]](16, 20, 24, 32, 48, 64, 128, 256))
