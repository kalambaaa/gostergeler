using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("Göstergeler")]
[assembly: AssemblyProduct("Göstergeler")]
[assembly: AssemblyDescription("Masaüstünde ibreli sensör paneli")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace Gostergeler
{
    public class App : Application
    {
        [STAThread]
        public static void Main()
        {
            bool first;
            using (Mutex m = new Mutex(true, "Gostergeler.TekKopya", out first))
            {
                if (!first) return;
                App a = new App(); a.Run(new PanelWindow());
            }
        }
    }

    public class PanelWindow : Window
    {
        const double PW = 2270, PH = 508;
        readonly string iniPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ayarlar.ini");
        readonly Dictionary<string, string> ini = new Dictionary<string, string>();
        readonly SensorReader reader = new SensorReader();
        readonly DispatcherTimer anim = new DispatcherTimer(DispatcherPriority.Render);
        readonly Stopwatch clock = new Stopwatch();
        readonly Grid host = new Grid();
        View mainView, allTop, allBody; TextBlock cpuPlate, gpuPlate, allPlate;
        string allKeys = ""; bool showAll, onTop; double scale = 1, glow = .8; Snapshot snap = new Snapshot(), pending;
        IntPtr hwnd; WinEventProc foreProc;
        bool raised;   // lifted above the desktop while "show desktop" is active

        public PanelWindow()
        {
            Title = "Göstergeler"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Background = Ui.B(Ui.C("#050505"));
            UseLayoutRounding = false; WindowStartupLocation = WindowStartupLocation.Manual;
            LoadIni();
            Rect wa = SystemParameters.WorkArea;
            scale = Num("Olcek", Math.Min(1, Math.Round(wa.Width * .62 / PW, 2)));
            scale = Math.Max(.4, Math.Min(2, scale));
            glow = Math.Max(.3, Math.Min(1, Num("Isik", .8))); Ui.SetGlow(glow);
            onTop = Get("Ustte") == "1"; showAll = Get("Gorunum") == "tumu";
            Width = PW * scale; Height = PH * scale;
            Left = Num("X", wa.Right - Width - 24); Top = Num("Y", wa.Bottom - Height - 24);
            // a saved position may belong to a monitor that is gone
            double vx = SystemParameters.VirtualScreenLeft, vy = SystemParameters.VirtualScreenTop;
            if (Left > vx + SystemParameters.VirtualScreenWidth - 80 || Left + Width < vx + 80) Left = Math.Max(wa.Left, wa.Right - Width - 24);
            if (Top > vy + SystemParameters.VirtualScreenHeight - 60 || Top < vy - 20) Top = wa.Bottom - Height - 24;

            Content = host;
            ContextMenu = new ContextMenu(); ContextMenu.Resources = DarkMenu.Load(); ContextMenuOpening += delegate { BuildMenu(); }; BuildMenu();
            MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed) { try { DragMove(); } catch (InvalidOperationException) { } SaveIni(); }
            };
            PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e)
            {
                if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
                e.Handled = true; SetScale(scale + (e.Delta > 0 ? .05 : -.05));
            };
            SourceInitialized += OnSource;
            anim.Interval = TimeSpan.FromMilliseconds(15); anim.Tick += Tick;
            reader.Updated += delegate(Snapshot s)
            {
                // if the window is busy, only the newest reading waits for it
                if (Interlocked.Exchange(ref pending, s) == null)
                    Dispatcher.BeginInvoke(new Action(delegate { OnData(Interlocked.Exchange(ref pending, null)); }));
            };
            Closed += delegate { SaveIni(); };
        }

        // ---------- main panel ----------
        static Needle N(string tip, Scale s, string fmt, string unit, Func<Snapshot, double> get)
        {
            Needle n = new Needle(); n.Tip = tip; n.Scale = s; n.Get = get;
            n.Format = delegate(double v) { return v.ToString(fmt, Ui.Tr) + unit; };
            return n;
        }
        static Needle Rate(string tip, Scale s, Func<Snapshot, double> get)
        {
            Needle n = N(tip, s, "0", "", get); n.Format = RateText; return n;
        }
        static string RateText(double v)
        {
            return v < 1 ? (v * 1024).ToString("0", Ui.Tr) + " KB/s" : v.ToString(v < 100 ? "0.0" : "0", Ui.Tr) + " MB/s";
        }
        static double Or(double a, double b) { return double.IsNaN(a) ? b : a; }
        static string Txt(double v, string fmt, string unit) { return double.IsNaN(v) ? "—" : v.ToString(fmt, Ui.Tr) + unit; }
        static Scale Pct() { return new Scale(0, 100, 20); }

        View BuildMain()
        {
            View v = new View(PW, PH);
            double[] mx = { 10, 656, 1302, 1856 }, mw = { 640, 640, 548, 404 };
            v.Under.Add(delegate(DrawingContext dc) { for (int i = 0; i < 4; i++) Ui.Module(dc, new Rect(mx[i], 10, mw[i], PH - 20)); });
            const double R1 = 58, R2 = 296, R3 = 440; double x;

            // --- işlemci
            x = mx[0] + 16;
            cpuPlate = Ui.PlateText(v, new Rect(x + 14, 21, 300, 24));
            Ui.AddLamp(v, x + 344, 33, "SENSÖR", Ui.C("#4CC26A"), delegate(Snapshot s) { return s.Linked; });
            Ui.AddLamp(v, x + 424, 33, "ŞEBEKE", Ui.C("#F2A93B"), delegate(Snapshot s) { return s.OnMains; });
            Ui.AddLamp(v, x + 504, 33, "SICAK", Ui.C("#E5341F"), delegate(Snapshot s) { return s.Val("cpu/0/temperature/", null) >= 90 || s.Val("/gpu-nvidia/0/temperature/0", null) >= 85; });
            Ui.Round(v, x + 112, R1 + 112, 112, "YÜK", "%", N("İşlemci yükü", new Scale(0, 100, 10).Red(90), "0", " %",
                delegate(Snapshot s) { return s.Val("cpu/0/load/0", null); }));
            Needle ct = N("İşlemci sıcaklığı\nİnce kırmızı ibre: ölçülen en yüksek", new Scale(0, 110, 10).Red(90), "0.0", " °C", delegate(Snapshot s) { return s.Val("cpu/0/temperature/", null); });
            ct.GetPeak = delegate(Snapshot s) { return s.Peak("cpu/0/temperature/", null); };
            Ui.Round(v, x + 348, R1 + 112, 112, "SICAKLIK", "°C", ct);
            Ui.Meter(v, new Rect(x + 472, R1, 136, 108), "SAAT", N("Ortalama çekirdek saati (GHz)", new Scale(0, 5, 1), "0.00", " GHz",
                delegate(Snapshot s) { return s.Val("cpu/0/clock/", "Cores (Average)") / 1000; }), 1);
            Ui.Meter(v, new Rect(x + 472, R1 + 116, 136, 108), "GÜÇ", N("İşlemci paket gücü (W)", new Scale(0, 100, 25), "0.0", " W",
                delegate(Snapshot s) { return s.Val("cpu/0/power/0", null); }), 1);
            for (int i = 0; i < 16; i++)
            {
                int k = i;
                Ui.Meter(v, new Rect(x + (i % 8) * 76.4, R2 + (i / 8) * 67, 72, 63), "T" + (i + 1),
                    N("İş parçacığı " + (i + 1) + " yükü", new Scale(0, 100, 50).Minors(5).Red(90), "0", "", delegate(Snapshot s) { return s.Val("cpu/0/load/" + (k + 2), "Core #" + (k + 1)); }), 0);
            }
            Ui.Drums(v, new Rect(x + 14, R3, 138, 42), "AÇIK KALMA SÜRESİ", delegate(Snapshot s)
            { return (s.Uptime.Days > 0 ? s.Uptime.Days + " g " : "") + s.Uptime.Hours.ToString("00") + ":" + s.Uptime.Minutes.ToString("00"); });
            Ui.Drums(v, new Rect(x + 162, R3, 138, 42), "ÇALIŞAN İŞLEM", delegate(Snapshot s) { return s.Processes.ToString("N0", Ui.Tr); });
            Ui.Drums(v, new Rect(x + 310, R3, 138, 42), "İŞ PARÇACIĞI", delegate(Snapshot s) { return s.Threads.ToString("N0", Ui.Tr); });
            Ui.Drums(v, new Rect(x + 458, R3, 138, 42), "ÇEKİRDEK GERİLİMİ (VID)", delegate(Snapshot s) { return Txt(s.Val("cpu/0/voltage/", "Core #1 VID"), "0.000", " V"); });

            // --- ekran kartı
            x = mx[1] + 16; const string G = "/gpu-nvidia/0/";
            gpuPlate = Ui.PlateText(v, new Rect(x + 154, 21, 300, 24));
            Ui.Round(v, x + 112, R1 + 112, 112, "YÜK", "%", N("Ekran kartı yükü", new Scale(0, 100, 10).Red(95), "0", " %", delegate(Snapshot s) { return s.Val(G + "load/0", null); }));
            Needle gt = N("Ekran kartı sıcaklığı\nİnce kırmızı ibre: ölçülen en yüksek", new Scale(0, 110, 10).Red(85), "0.0", " °C", delegate(Snapshot s) { return s.Val(G + "temperature/0", null); });
            gt.GetPeak = delegate(Snapshot s) { return s.Peak(G + "temperature/0", null); };
            Ui.Round(v, x + 348, R1 + 112, 112, "SICAKLIK", "°C", gt);
            Ui.Meter(v, new Rect(x + 472, R1, 136, 108), "SAAT", N("Ekran kartı çekirdek saati (GHz)", new Scale(0, 2.5, .5), "0.00", " GHz", delegate(Snapshot s) { return s.Val(G + "clock/0", null) / 1000; }), 1);
            Ui.Meter(v, new Rect(x + 472, R1 + 116, 136, 108), "GÜÇ", N("Ekran kartı gücü (W)", new Scale(0, 120, 30).Minors(3).Red(95), "0.0", " W", delegate(Snapshot s) { return s.Val(G + "power/0", null); }), 1);
            Ui.Meter(v, new Rect(x, R2, 146, 130), "VRAM", N("Kullanılan ekran kartı belleği (GB)", new Scale(0, 6, 1).Red(5.5), "0.0", " GB", delegate(Snapshot s) { return s.Val(G + "smalldata/1", null) / 1024; }), 1);
            Ui.Meter(v, new Rect(x + 154, R2, 146, 130), "SICAK NOKTA", N("Çipin en sıcak noktası (°C)", new Scale(0, 120, 20).Red(100), "0", " °C", delegate(Snapshot s) { return s.Val(G + "temperature/", "Hot Spot"); }), 1);
            Ui.Meter(v, new Rect(x + 308, R2, 146, 130), "GERİLİM", N("Ekran kartı çekirdek gerilimi (V)", new Scale(0.4, 1.2, .2), "0.00", " V", delegate(Snapshot s) { return s.Val(G + "voltage/0", null); }), 1);
            Ui.Meter(v, new Rect(x + 462, R2, 146, 130), "PCIe", Rate("PCIe trafiği, iki yön toplam (MB/s)", Scale.Decades(1, 10000), delegate(Snapshot s) { return s.Val(G + "throughput/0", null) + s.Val(G + "throughput/1", null); }), 1);
            Ui.Drums(v, new Rect(x + 14, R3, 138, 42), "BELLEK SAATİ", delegate(Snapshot s) { return Txt(s.Val(G + "clock/4", null), "N0", " MHz"); });
            Ui.Drums(v, new Rect(x + 162, R3, 138, 42), "BELLEK DENETLEYİCİ", delegate(Snapshot s) { return Txt(s.Val(G + "load/1", null), "0", " %"); });
            Ui.Drums(v, new Rect(x + 310, R3, 138, 42), "VİDEO ÇÖZME", delegate(Snapshot s) { return Txt(Or(s.VideoDecode, s.Val(G + "load/", "Video Decode")), "0", " %"); });
            Ui.Drums(v, new Rect(x + 458, R3, 138, 42), "VİDEO KODLAMA", delegate(Snapshot s) { return Txt(Or(s.VideoEncode, s.Val(G + "load/", "Video Encode")), "0", " %"); });

            // --- bellek ve depolama
            x = mx[2] + 16; const string D = "/nvme/0/";
            TextBlock mp = Ui.PlateText(v, new Rect(x + 138, 21, 240, 24)); mp.Text = "BELLEK · DEPOLAMA";
            Ui.Round(v, x + 112, R1 + 112, 112, "BELLEK (RAM)", "GB", N("Kullanılan bellek (GB)", new Scale(0, 16, 2).Minors(4).Red(14), "0.0", " GB",
                delegate(Snapshot s) { return Or(s.Val("/ram/data/0", null), s.SysRamUsed); }));
            Ui.Meter(v, new Rect(x + 236, R1, 136, 108), "SANAL", N("Sanal bellek doluluğu (%)", Pct().Red(90), "0", " %", delegate(Snapshot s) { return s.Val("/vram/load/1", null); }), 1);
            Ui.Meter(v, new Rect(x + 380, R1, 136, 108), "SSD ISISI", N("SSD sıcaklığı (°C)", Pct().Red(80), "0", " °C", delegate(Snapshot s) { return s.Val(D + "temperature/0", null); }), 1);
            for (int i = 0; i < 2 && i < reader.Drives.Length; i++)
            {
                int k = i;
                Ui.Meter(v, new Rect(x + 236 + i * 144, R1 + 116, 136, 108), reader.Drives[i].Substring(0, 2) + " DOLULUK",
                    N(reader.Drives[i].Substring(0, 2) + " sürücüsü doluluğu (%)", Pct().Red(90), "0.0", " %", delegate(Snapshot s) { return k < s.DrivePct.Length ? s.DrivePct[k] : double.NaN; }), 1);
            }
            Ui.Meter(v, new Rect(x, R2, 166, 130), "OKUMA", Rate("SSD okuma hızı (MB/s)", Scale.Decades(.1, 10000), delegate(Snapshot s) { return s.Val(D + "throughput/54", null); }), 1);
            Ui.Meter(v, new Rect(x + 175, R2, 166, 130), "YAZMA", Rate("SSD yazma hızı (MB/s)", Scale.Decades(.1, 10000), delegate(Snapshot s) { return s.Val(D + "throughput/55", null); }), 1);
            Ui.Meter(v, new Rect(x + 350, R2, 166, 130), "ETKİNLİK", N("SSD meşguliyeti (%)", Pct().Red(90), "0", " %", delegate(Snapshot s) { return s.Val(D + "load/53", null); }), 1);
            Ui.Drums(v, new Rect(x + 14, R3, 115, 42), "TOPLAM YAZILAN", delegate(Snapshot s) { return Txt(s.Val(D + "data/22", null) / 1000, "0.0", " TB"); });
            Ui.Drums(v, new Rect(x + 138, R3, 115, 42), "TOPLAM OKUNAN", delegate(Snapshot s) { return Txt(s.Val(D + "data/21", null) / 1000, "0.0", " TB"); });
            Ui.Drums(v, new Rect(x + 262, R3, 115, 42), "ÇALIŞMA SAATİ", delegate(Snapshot s) { return Txt(s.Val(D + "factor/24", null), "N0", " sa"); });
            Ui.Drums(v, new Rect(x + 386, R3, 115, 42), "KALAN ÖMÜR", delegate(Snapshot s) { return Txt(s.Val(D + "level/20", null), "0", " %"); });

            // --- ağ ve pil
            x = mx[3] + 16; const string P = "/battery/";
            TextBlock np = Ui.PlateText(v, new Rect(x + 14, 21, 200, 24)); np.Text = "AĞ · PİL";
            Ui.Switch(v, x + 294, 33, false, delegate { ShowView(true); });
            Ui.Round(v, x + 112, R1 + 112, 112, "İNDİRME", "MB/s", Rate("İndirme hızı, tüm ağ kartları (MB/s)", Scale.Decades(.01, 100), delegate(Snapshot s) { return s.SumNics("Throughput", "Download Speed"); }));
            Ui.Meter(v, new Rect(x + 236, R1, 136, 108), "YÜKLEME", Rate("Yükleme hızı, tüm ağ kartları (MB/s)", Scale.Decades(.01, 100), delegate(Snapshot s) { return s.SumNics("Throughput", "Upload Speed"); }), 1);
            Ui.Meter(v, new Rect(x + 236, R1 + 116, 136, 108), "PİL", N("Pil doluluğu (%)", Pct(), "0", " %", delegate(Snapshot s) { return Or(s.Val(P, "Charge Level"), s.BatteryPct); }), 1);
            Ui.Meter(v, new Rect(x, R2, 182, 130), "PİL AKIŞI", N("Pil akışı (W)\nSağ: şarj oluyor · Sol: pilden harcıyor", new Scale(-100, 100, 50), "+0.0;-0.0;0", " W", delegate(Snapshot s)
            { double w = s.Val("/power/0", "charge"); return s.OnMains ? w : -Math.Abs(w); }), 1);
            Ui.Meter(v, new Rect(x + 190, R2, 182, 130), "PİL GERİLİMİ", N("Pil gerilimi (V)", new Scale(12, 18, 1), "0.00", " V", delegate(Snapshot s) { return s.Val(P, "Voltage"); }), 1);
            Ui.Drums(v, new Rect(x + 14, R3, 108, 42), "TOPLAM İNEN", delegate(Snapshot s) { return Txt(s.SumNics("Data", "Data Downloaded"), "0.0", " GB"); });
            Ui.Drums(v, new Rect(x + 132, R3, 108, 42), "TOPLAM GİDEN", delegate(Snapshot s) { return Txt(s.SumNics("Data", "Data Uploaded"), "0.0", " GB"); });
            Ui.Drums(v, new Rect(x + 250, R3, 108, 42), "PİL YIPRANMASI", delegate(Snapshot s) { return Txt(s.Val(P, "Degradation"), "0.0", " %"); });
            return v;
        }

        // ---------- every sensor there is ----------
        static bool Dial(Sensor s)
        {
            if (s.Type == "Data" || s.Type == "SmallData" || s.Type == "Timing" || s.Type == "Energy" || s.Type == "Factor" || s.Type == "TimeSpan") return false;
            return !(s.Type == "Temperature" && (s.Text.StartsWith("Warning") || s.Text.StartsWith("Critical")));
        }
        static Scale AutoScale(Sensor s)
        {
            switch (s.Type)
            {
                case "Load": case "Level": case "Control": case "Humidity": return new Scale(0, 100, 50);
                case "Temperature": return new Scale(0, 100, 50).Red(85);
                case "Throughput": { Scale q = Scale.Decades(.01, 10000); Func<double, string> l = q.Label; q.Label = delegate(double v) { return Math.Abs(Math.Log10(v) % 2) < .01 ? l(v) : ""; }; return q; }
                case "Current": return new Scale(-5, 5, 5);
            }
            double top = double.IsNaN(s.Max) ? s.Value : Math.Max(Math.Abs(s.Max), Math.Abs(s.Value)); if (!(top > 0)) top = 10; top *= 1.08; if (s.Type == "Voltage") top = Math.Max(top, 1.5);
            double p = Math.Pow(10, Math.Floor(Math.Log10(top))), nice = 10 * p;
            foreach (double m in new double[] { 1.5, 2, 4, 6, 8, 10 }) if (top <= m * p) { nice = m * p; break; }
            Scale r = new Scale(0, nice, nice / 2); if (nice >= 1000) r.Label = delegate(double v) { return v == 0 ? "0" : (v / 1000).ToString("0.##", Ui.Tr) + "k"; }; return r;
        }

        void BuildAll(Snapshot s)
        {
            allTop = new View(PW, 52);
            allTop.Under.Add(delegate(DrawingContext dc) { Ui.Module(dc, new Rect(10, 8, PW - 20, 42)); });
            allPlate = Ui.PlateText(allTop, new Rect(PW / 2 - 200, 17, 400, 24));
            Ui.Switch(allTop, PW - 120, 29, true, delegate { ShowView(false); });

            const double tw = 107, step = 112.5, th = 94, dh = 41; const int most = 19;
            List<string> order = new List<string>(); Dictionary<string, List<Sensor>> g = new Dictionary<string, List<Sensor>>();
            foreach (Sensor q in s.All)
            {
                string h = q.Id.Substring(0, q.Id.LastIndexOf('/')); h = h.Substring(0, h.LastIndexOf('/')) + "\n" + q.Hardware;   // two sticks of RAM may share a name
                if (!g.ContainsKey(h)) { g[h] = new List<Sensor>(); order.Add(h); }
                g[h].Add(q);
            }
            // first pass: heights, so the view can be sized
            double y = 4, px = 10, rowH = 0, right = PW - 24; int rowStart = 0; List<Rect> mods = new List<Rect>(); List<int> cols = new List<int>();
            Action endRow = delegate   // same height for the whole row, last module runs to the edge
            {
                for (int i = rowStart; i < mods.Count; i++)
                {
                    Rect a = mods[i]; a.Height = rowH; if (i == mods.Count - 1) a.Width = right - a.X; mods[i] = a;
                }
                y += rowH + 6; px = 10; rowH = 0; rowStart = mods.Count;
            };
            foreach (string h in order)
            {
                int d = 0, c = 0; foreach (Sensor q in g[h]) if (Dial(q)) d++; else c++;
                int per = Math.Max(3, Math.Min(most, Math.Max(d, c)));
                double hh = 46 + ((d + per - 1) / per) * (th + 6) + ((c + per - 1) / per) * (dh + 8) + 14;
                double ww = Math.Min(right - 10, 56 + per * step);
                if (px > 10 && px + ww > right) endRow();
                mods.Add(new Rect(px, y, ww, hh)); cols.Add(per); px += ww + 6; rowH = Math.Max(rowH, hh);
            }
            if (rowH > 0) endRow();
            View b = new View(PW - 14, Math.Max(y, 40)); allBody = b;
            for (int m = 0; m < order.Count; m++)
            {
                Rect r = mods[m]; int perRow = cols[m]; double inset = perRow == most ? 52 : 30; bool nic = order[m].StartsWith("/nic/");
                b.Under.Add(delegate(DrawingContext dc) { Ui.Module(dc, r); });
                TextBlock t = Ui.PlateText(b, new Rect(r.X + 30, r.Y + 11, Math.Min(420, r.Width - 60), 24)); t.Text = order[m].Split('\n')[1].ToUpper(nic ? Ui.Tr : CultureInfo.InvariantCulture);
                double yy = r.Y + 46; int i = 0, dials = 0;
                foreach (Sensor q in g[order[m]])
                {
                    if (!Dial(q)) continue; dials++;
                    string key = q.Key; bool rate = q.Type == "Throughput"; string unit = q.Unit;
                    string fmt = q.Type == "Voltage" ? "0.000" : q.Type == "Clock" ? "0" : q.Type == "Current" ? "0.00" : "0.0";
                    Needle n = new Needle(); n.Tip = q.Text + "\n" + q.Hardware; n.Scale = AutoScale(q);
                    n.Get = delegate(Snapshot z) { Sensor w; return z.ByKey.TryGetValue(key, out w) ? w.Value : double.NaN; };
                    if (rate) n.Format = RateText; else n.Format = delegate(double x) { return x.ToString(fmt, Ui.Tr) + " " + unit; };
                    Ui.Meter(b, new Rect(r.X + inset + (i % perRow) * step, yy + (i / perRow) * (th + 6), tw, th), q.Text, n, 2); i++;
                }
                yy += ((dials + perRow - 1) / perRow) * (th + 6); i = 0;
                foreach (Sensor q in g[order[m]])
                {
                    if (Dial(q)) continue; string key = q.Key;
                    Ui.Drums(b, new Rect(r.X + inset + (i % perRow) * step, yy + (i / perRow) * (dh + 8), tw, dh), q.Text,
                        delegate(Snapshot z)
                        {
                            Sensor w; if (!z.ByKey.TryGetValue(key, out w) || double.IsNaN(w.Value)) return "—";
                            return w.Value.ToString(w.Type == "Timing" ? "0.###" : w.Value % 1 == 0 ? "N0" : "N1", Ui.Tr) + (w.Unit != "" ? " " + w.Unit : w.Type == "Factor" && w.Id.Contains("cpu/") ? " ×" : "");
                        }); i++;
                }
            }
            allKeys = Keys(s);
        }
        static string Keys(Snapshot s) { StringBuilder b = new StringBuilder(); foreach (Sensor q in s.All) b.Append(q.Key).Append(';'); return b.ToString(); }

        static readonly string ScrollStyle = "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'><Setter Property='Width' Value='14'/><Setter Property='MinWidth' Value='14'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Border Background='#0A0A0A'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#4A4133' CornerRadius='4' Margin='3,2'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Border></ControlTemplate></Setter.Value></Setter></Style>";

        // ---------- switching, scaling ----------
        void ShowView(bool all)
        {
            showAll = all; SaveIni(); Rebuild();
        }

        void Rebuild()
        {
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX, k = dpi * scale;
            fresh = true; host.Children.Clear(); mainView = null; allTop = null; allBody = null; allKeys = "";
            if (!showAll)
            {
                mainView = BuildMain(); mainView.Bake(k);
                mainView.Root.LayoutTransform = new ScaleTransform(scale, scale);
                mainView.Root.HorizontalAlignment = HorizontalAlignment.Left; mainView.Root.VerticalAlignment = VerticalAlignment.Top;
                host.Children.Add(mainView.Root);
            }
            else
            {
                BuildAll(snap); allTop.Bake(k); allBody.Bake(k);
                DockPanel dp = new DockPanel(); dp.Width = PW; dp.Height = PH; dp.LayoutTransform = new ScaleTransform(scale, scale);
                dp.HorizontalAlignment = HorizontalAlignment.Left; dp.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(allTop.Root, Dock.Top); dp.Children.Add(allTop.Root);
                ScrollViewer sv = new ScrollViewer(); sv.VerticalScrollBarVisibility = ScrollBarVisibility.Visible; sv.Focusable = false;
                sv.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), XamlReader.Parse(ScrollStyle));
                sv.Content = allBody.Root; dp.Children.Add(sv); host.Children.Add(dp);
            }
            if (snap.All.Count > 0 || snap.Processes > 0) Feed(snap);
        }

        void SetScale(double s)
        {
            s = Math.Max(.4, Math.Min(2, Math.Round(s, 2))); if (Math.Abs(s - scale) < .001) return;
            double r = Left + Width, b = Top + Height;   // keep the lower right corner in place
            scale = s; Width = PW * s; Height = PH * s; Left = r - Width; Top = b - Height;
            // growing must not push it off the screen it is on
            double vx = SystemParameters.VirtualScreenLeft, vy = SystemParameters.VirtualScreenTop;
            Left = Math.Max(vx, Math.Min(Left, vx + SystemParameters.VirtualScreenWidth - Width));
            Top = Math.Max(vy, Math.Min(Top, vy + SystemParameters.VirtualScreenHeight - Height));
            SaveIni(); Rebuild();
        }

        // ---------- data and motion ----------
        void OnData(Snapshot s)
        {
            snap = s;
            if (showAll && s.Linked && (s.All.Count != allCount || ++sinceCheck >= 60) && Changed(s)) { Rebuild(); return; }
            Feed(s);
        }

        int allCount, sinceCheck; bool fresh = true; readonly Stopwatch sinceDigits = new Stopwatch();
        bool Changed(Snapshot s) { sinceCheck = 0; allCount = s.All.Count; return Keys(s) != allKeys; }

        void Feed(Snapshot s)
        {
            bool hidden = Covered(); reader.Resting = hidden;
            if (hidden) return;
            bool digits = fresh || sinceDigits.ElapsedMilliseconds >= 90 || !sinceDigits.IsRunning; fresh = false;
            if (digits) sinceDigits.Restart();
            if (mainView != null)
            {
                mainView.Aim(s, digits);
                string c = s.CpuName.Replace(" with Radeon Graphics", "").Trim(), g = s.GpuName.Replace("NVIDIA GeForce ", "").Replace("Laptop GPU", "LAPTOP").Trim();
                cpuPlate.Text = "İŞLEMCİ" + (c == "" ? "" : " · " + c.ToUpper(CultureInfo.InvariantCulture));
                gpuPlate.Text = "EKRAN KARTI" + (g == "" ? "" : " · " + g.ToUpper(CultureInfo.InvariantCulture));
            }
            if (allBody != null)
            {
                allTop.Aim(s, digits); allBody.Aim(s, digits);
                allPlate.Text = s.Linked ? "TÜM SENSÖRLER · " + s.All.Count + " ÖLÇÜM" : "LIBREHARDWAREMONITOR YANIT VERMİYOR";
            }
            if (!anim.IsEnabled) { clock.Restart(); anim.Start(); }
        }

        void Tick(object o, EventArgs e)
        {
            double dt = Math.Min(.1, clock.Elapsed.TotalSeconds); clock.Restart();
            bool moving = false;
            if (mainView != null) moving |= mainView.Step(dt);
            if (allBody != null) moving |= allBody.Step(dt);
            if (!moving) anim.Stop();
        }

        /// <summary>True when the active window hides the whole panel (a game, a maximised window): then nothing is drawn.</summary>
        bool Covered()
        {
            if (onTop || raised || hwnd == IntPtr.Zero) return false;
            IntPtr f = GetForegroundWindow(); if (f == IntPtr.Zero || f == hwnd || IsDesktop(f) || IsIconic(f)) return false;
            RECT a, b; if (!GetWindowRect(f, out a) || !GetWindowRect(hwnd, out b)) return false;
            return a.L <= b.L && a.T <= b.T && a.R >= b.R && a.B >= b.B;
        }

        // ---------- living on the desktop ----------
        void OnSource(object o, EventArgs e)
        {
            hwnd = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(hwnd).AddHook(Hook);
            int ex = GetWindowLong(hwnd, -20); SetWindowLong(hwnd, -20, ex | 0x80);   // tool window: not in Alt+Tab
            int round = 2; DwmSetWindowAttribute(hwnd, 33, ref round, 4);
            foreProc = OnForeground; SetWinEventHook(3, 3, IntPtr.Zero, foreProc, 0, 0, 0);
            Rebuild(); ApplyLayer(); reader.Start();
        }

        void ApplyLayer()
        {
            raised = false;
            SetWindowPos(hwnd, onTop ? new IntPtr(-1) : new IntPtr(-2), 0, 0, 0, 0, 0x13);
            if (!onTop) SetWindowPos(hwnd, new IntPtr(1), 0, 0, 0, 0, 0x13);
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 0x46 && !onTop && !raised)   // WM_WINDOWPOSCHANGING: stay at the bottom of the stack
            {
                WINDOWPOS p = (WINDOWPOS)Marshal.PtrToStructure(lp, typeof(WINDOWPOS));
                if ((p.flags & 4) == 0 && p.after != new IntPtr(-2)) { p.after = new IntPtr(1); Marshal.StructureToPtr(p, lp, false); }
            }
            return IntPtr.Zero;
        }

        void OnForeground(IntPtr hook, uint ev, IntPtr w, int obj, int child, uint thread, uint time)
        {
            if (onTop) return;
            DispatcherTimer t = new DispatcherTimer(); t.Interval = TimeSpan.FromMilliseconds(120);
            t.Tick += delegate { t.Stop(); CheckShowDesktop(); }; t.Start();
        }

        /// <summary>"Show desktop" (Win+D) lifts the wallpaper over every window; follow it up, and go back down afterwards.</summary>
        void CheckShowDesktop()
        {
            if (onTop) return;
            IntPtr f = GetForegroundWindow();
            if (!raised)
            {
                bool below = false;
                for (IntPtr h = GetWindow(hwnd, 3); h != IntPtr.Zero; h = GetWindow(h, 3)) if (IsWindowVisible(h) && IsDesktop(h)) { below = true; break; }
                if (below) { raised = true; SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13); }
            }
            else if (f != IntPtr.Zero && f != hwnd && !IsDesktop(f)) ApplyLayer();
        }

        static bool IsDesktop(IntPtr h)
        {
            StringBuilder b = new StringBuilder(64); GetClassName(h, b, 64); string c = b.ToString(); return c == "Progman" || c == "WorkerW";
        }

        // ---------- menu ----------
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static MenuItem Item(string text, bool check, Action act)
        {
            MenuItem m = new MenuItem(); m.Header = text; m.IsChecked = check; if (act != null) m.Click += delegate { act(); }; return m;
        }
        void BuildMenu()
        {
            ItemCollection c = ContextMenu.Items; c.Clear();
            c.Add(Item("Ana panel", !showAll, delegate { ShowView(false); }));
            c.Add(Item("Tüm sensörler", showAll, delegate { ShowView(true); }));
            c.Add(new Separator());
            MenuItem size = Item("Boyut (Ctrl + tekerlek)", false, null);
            foreach (int p in new int[] { 50, 65, 80, 90, 100, 120, 145 }) { double s = p / 100.0; size.Items.Add(Item("%" + p, Math.Abs(scale - s) < .001, delegate { SetScale(s); })); }
            c.Add(size);
            MenuItem lamp = Item("Işık şiddeti", false, null);
            string[] ln = { "Çok kısık", "Kısık", "Normal", "Parlak" }; double[] lv = { .45, .62, .8, 1 };
            for (int i = 0; i < 4; i++) { double g = lv[i]; lamp.Items.Add(Item(ln[i], Math.Abs(glow - g) < .001, delegate { glow = g; Ui.SetGlow(g); SaveIni(); Rebuild(); })); }
            c.Add(lamp);
            c.Add(Item("Pencerelerin üstünde tut", onTop, delegate { onTop = !onTop; SaveIni(); ApplyLayer(); }));
            bool auto = false;
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) auto = k != null && k.GetValue("Gostergeler") != null;
            c.Add(Item("Windows ile birlikte başlat", auto, delegate
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (auto) k.DeleteValue("Gostergeler", false);
                    else k.SetValue("Gostergeler", "\"" + Assembly.GetExecutingAssembly().Location + "\"");
            }));
            c.Add(new Separator()); c.Add(Item("Kapat", false, Close));
        }

        // ---------- settings next to the exe ----------
        string Get(string k) { string v; return ini.TryGetValue(k, out v) ? v : ""; }
        double Num(string k, double def)
        {
            double v; return double.TryParse(Get(k), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
        }
        void LoadIni()
        {
            try { foreach (string l in File.ReadAllLines(iniPath)) { int i = l.IndexOf('='); if (i > 0) ini[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim(); } }
            catch (IOException) { }
        }
        void SaveIni()
        {
            CultureInfo n = CultureInfo.InvariantCulture;
            try
            {
                File.WriteAllLines(iniPath, new string[] { "X=" + Left.ToString("0", n), "Y=" + Top.ToString("0", n), "Olcek=" + scale.ToString("0.00", n), "Isik=" + glow.ToString("0.00", n),
                "Ustte=" + (onTop ? "1" : "0"), "Gorunum=" + (showAll ? "tumu" : "ana") });
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ---------- Win32 ----------
        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr hwnd, after; public int x, y, cx, cy; public uint flags; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc p, uint pid, uint tid, uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
    }
}
