using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Gostergeler
{
    public class Sensor
    {
        public string Key, Id, Hardware, Text, Type, Unit, Raw;
        public double Value, Min, Max;
    }

    /// <summary>One reading of everything, immutable once published.</summary>
    public class Snapshot
    {
        public bool Linked;                       // LibreHardwareMonitor answered
        public List<Sensor> All = new List<Sensor>();
        public Dictionary<string, Sensor> ByKey = new Dictionary<string, Sensor>();
        public string CpuName = "", GpuName = "";

        // Read straight from Windows, available without LibreHardwareMonitor
        public double SysRamUsed = double.NaN, SysRamTotal = double.NaN, CommitUsed = double.NaN, CommitLimit = double.NaN;
        public double VideoDecode = double.NaN, VideoEncode = double.NaN;
        public double[] DrivePct = new double[0];
        public double[] DriveFree = new double[0];
        public bool OnMains;
        public double BatteryPct = double.NaN;
        public TimeSpan Uptime;
        public int Processes, Threads;
        public HashSet<string> PhysicalNics = new HashSet<string>();

        public Sensor Find(string idPart, string textPart)
        {
            foreach (Sensor s in All)
                if (s.Id.IndexOf(idPart, StringComparison.Ordinal) >= 0 &&
                    (textPart == null || s.Text.IndexOf(textPart, StringComparison.OrdinalIgnoreCase) >= 0))
                    return s;
            return null;
        }

        public double Val(string idPart, string textPart)
        {
            Sensor s = Find(idPart, textPart);
            return s == null ? double.NaN : s.Value;
        }

        public double Peak(string idPart, string textPart)
        {
            Sensor s = Find(idPart, textPart);
            return s == null ? double.NaN : s.Max;
        }

        /// <summary>Adds the same reading over real network cards only, so VPN traffic is not counted twice.</summary>
        public double SumNics(string type, string text)
        {
            double sum = 0; bool any = false;
            foreach (Sensor s in All)
            {
                if (!s.Id.StartsWith("/nic/") || s.Type != type || s.Text != text) continue;
                bool real = false;
                foreach (string g in PhysicalNics) if (s.Id.IndexOf(g, StringComparison.OrdinalIgnoreCase) >= 0) { real = true; break; }
                if (!real || double.IsNaN(s.Value)) continue;
                sum += s.Value; any = true;
            }
            return any ? sum : double.NaN;
        }
    }

    public class SensorReader
    {
        const string Url = "http://localhost:8085/data.json";
        public event Action<Snapshot> Updated;
        public volatile string[] Drives = new string[0];

        public SensorReader()
        {
            List<string> d = new List<string>();
            foreach (DriveInfo di in DriveInfo.GetDrives())
                if (di.DriveType == DriveType.Fixed && d.Count < 2) d.Add(di.Name);
            Drives = d.ToArray();
        }

        readonly FastSource fast = new FastSource();
        volatile Snapshot lhm;                 // latest full list, null while LibreHardwareMonitor is silent
        volatile bool resting;
        /// <summary>Set while the panel is hidden: one reading a second is plenty then.</summary>
        public bool Resting { set { resting = value; fast.Idle = value; } }

        public void Start()
        {
            foreach (ThreadStart f in new ThreadStart[] { FastLoop, LhmLoop })
            {
                Thread t = new Thread(f); t.IsBackground = true; t.Start();
            }
        }

        void FastLoop()
        {
            Stopwatch w = Stopwatch.StartNew(); long due = 0;
            while (true)
            {
                Snapshot s = new Snapshot();
                try { ReadWindows(s); } catch (Exception) { }
                List<Sensor> quick = fast.Read(s);
                s.VideoDecode = fast.VideoDecode; s.VideoEncode = fast.VideoEncode; s.PhysicalNics = fast.Physical;
                Snapshot full = lhm;
                if (full != null)
                {
                    s.Linked = true; s.CpuName = full.CpuName; s.GpuName = full.GpuName;
                    Dictionary<string, Sensor> now = new Dictionary<string, Sensor>();
                    foreach (Sensor q in quick) now[q.Key] = q;
                    foreach (Sensor o in full.All)
                    {
                        Sensor q, use = o;
                        if (now.TryGetValue(o.Key, out q))
                        {
                            q.Hardware = o.Hardware; q.Min = Math.Min(o.Min, q.Value); q.Max = Math.Max(o.Max, q.Value); use = q;
                        }
                        s.All.Add(use); s.ByKey[use.Key] = use;
                    }
                }
                else foreach (Sensor q in quick) { s.All.Add(q); s.ByKey[q.Key] = q; }
                Action<Snapshot> h = Updated;
                if (h != null) h(s);
                due += resting ? 1000 : 33;
                long wait = due - w.ElapsedMilliseconds;
                if (wait > 0) Thread.Sleep((int)wait); else due = w.ElapsedMilliseconds;
            }
        }

        /// <summary>It renews its values at its own pace; ask often so new ones show without delay, parse only changes.</summary>
        void LhmLoop()
        {
            string last = "";
            while (true)
            {
                try
                {
                    string json = Fetch();
                    if (json != last)
                    {
                        Snapshot s = new Snapshot();
                        JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 16 * 1024 * 1024;
                        Walk(js.DeserializeObject(json) as Dictionary<string, object>, "", s);
                        lhm = s.All.Count > 0 ? s : null; last = json;
                    }
                }
                catch (Exception) { lhm = null; last = ""; }
                Thread.Sleep(resting || lhm == null ? 1000 : 150);
            }
        }

        static string Fetch()
        {
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(Url);
            rq.Proxy = null; rq.Timeout = 1500; rq.ReadWriteTimeout = 1500;
            using (WebResponse rs = rq.GetResponse())
            using (StreamReader r = new StreamReader(rs.GetResponseStream(), Encoding.UTF8)) return r.ReadToEnd();
        }

        static string Str(Dictionary<string, object> n, string k)
        {
            object o; return n.TryGetValue(k, out o) && o != null ? o.ToString() : "";
        }

        void Walk(Dictionary<string, object> n, string hw, Snapshot snap)
        {
            if (n == null) return;
            string text = Str(n, "Text"), hid = Str(n, "HardwareId"), sid = Str(n, "SensorId");
            if (hid != "")
            {
                hw = text;
                if (hid.Contains("cpu/") && snap.CpuName == "") snap.CpuName = text;
                if (hid.StartsWith("/gpu") && (snap.GpuName == "" || hid.StartsWith("/gpu-nvidia"))) snap.GpuName = text;
            }
            if (sid != "")
            {
                Sensor s = new Sensor();
                s.Id = sid; s.Hardware = hw; s.Text = text; s.Type = Str(n, "Type");
                string unit, u2;
                s.Raw = Str(n, "Value");
                s.Value = Parse(s.Raw, out unit); s.Unit = unit;
                s.Min = Parse(Str(n, "Min"), out u2);
                s.Max = Parse(Str(n, "Max"), out u2);
                // LibreHardwareMonitor reuses some ids, so number the repeats
                string key = sid + "|" + text; int i = 2;
                while (snap.ByKey.ContainsKey(key)) key = sid + "|" + text + "|" + (i++);
                s.Key = key;
                snap.ByKey[key] = s; snap.All.Add(s);
            }
            object kids;
            if (n.TryGetValue("Children", out kids) && kids is IEnumerable)
                foreach (object c in (IEnumerable)kids) Walk(c as Dictionary<string, object>, hw, snap);
        }

        /// <summary>"254.7 KB/s" -> 0.249 with unit MB/s. All rates come out in MB/s.</summary>
        static double Parse(string raw, out string unit)
        {
            unit = "";
            if (string.IsNullOrEmpty(raw)) return double.NaN;
            raw = raw.Trim();
            int sp = raw.IndexOf(' ');
            string num = sp < 0 ? raw : raw.Substring(0, sp);
            if (sp >= 0) unit = raw.Substring(sp + 1).Trim();
            double v;
            if (!double.TryParse(num.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return double.NaN;
            if (unit == "B/s") { v /= 1048576.0; unit = "MB/s"; }
            else if (unit == "KB/s") { v /= 1024.0; unit = "MB/s"; }
            else if (unit == "GB/s") { v *= 1024.0; unit = "MB/s"; }
            return v;
        }

        // ---------- Windows itself ----------
        Snapshot slow; readonly Stopwatch slowAge = new Stopwatch();
        void ReadWindows(Snapshot s)
        {
            MEMORYSTATUSEX m = new MEMORYSTATUSEX(); m.Length = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            if (GlobalMemoryStatusEx(ref m))
            {
                s.SysRamTotal = m.TotalPhys / 1073741824.0;
                s.SysRamUsed = (m.TotalPhys - m.AvailPhys) / 1073741824.0;
            }
            PERFORMANCE_INFORMATION p = new PERFORMANCE_INFORMATION(); p.cb = (uint)Marshal.SizeOf(typeof(PERFORMANCE_INFORMATION));
            if (K32GetPerformanceInfo(ref p, p.cb))
            {
                s.Processes = (int)p.ProcessCount; s.Threads = (int)p.ThreadCount; double page = p.PageSize.ToUInt64();
                s.CommitUsed = p.CommitTotal.ToUInt64() * page; s.CommitLimit = p.CommitLimit.ToUInt64() * page;
            }
            s.Uptime = TimeSpan.FromMilliseconds(GetTickCount64());

            // drives and mains power change slowly: once a second will do
            if (slow != null && slowAge.ElapsedMilliseconds < 1000)
            {
                s.OnMains = slow.OnMains; s.BatteryPct = slow.BatteryPct; s.DrivePct = slow.DrivePct; s.DriveFree = slow.DriveFree; return;
            }
            slow = s; slowAge.Restart();

            SYSTEM_POWER_STATUS ps;
            if (GetSystemPowerStatus(out ps))
            {
                s.OnMains = ps.ACLineStatus == 1;
                if (ps.BatteryLifePercent <= 100) s.BatteryPct = ps.BatteryLifePercent;
            }

            string[] dr = Drives;
            s.DrivePct = new double[dr.Length]; s.DriveFree = new double[dr.Length];
            for (int k = 0; k < dr.Length; k++)
            {
                s.DrivePct[k] = double.NaN; s.DriveFree[k] = double.NaN;
                try
                {
                    DriveInfo di = new DriveInfo(dr[k]);
                    s.DriveFree[k] = di.TotalFreeSpace / 1073741824.0;
                    s.DrivePct[k] = 100.0 * (di.TotalSize - di.TotalFreeSpace) / di.TotalSize;
                }
                catch (Exception) { }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX
        {
            public uint Length, MemoryLoad;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct PERFORMANCE_INFORMATION
        {
            public uint cb;
            public UIntPtr CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache,
                KernelTotal, KernelPaged, KernelNonpaged, PageSize;
            public uint HandleCount, ProcessCount, ThreadCount;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
            public int BatteryLifeTime, BatteryFullLifeTime;
        }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("kernel32.dll")] static extern bool K32GetPerformanceInfo(ref PERFORMANCE_INFORMATION p, uint cb);
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
    }
}
