using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Gostergeler
{
    /// <summary>
    /// Readings taken ten times a second straight from Windows and the NVIDIA driver.
    /// They carry the ids LibreHardwareMonitor uses, so they replace its once-a-second values
    /// and also stand in for it when it is not running.
    /// </summary>
    public class FastSource
    {
        /// <summary>Change per second of a running total, over a short sliding window.</summary>
        class Rate
        {
            readonly double window; readonly Queue<double[]> q = new Queue<double[]>();
            public Rate(double seconds) { window = seconds; }
            public double Add(double t, double v)
            {
                if (q.Count > 0 && v < Newest) q.Clear();   // counter was reset
                Newest = v; q.Enqueue(new double[] { t, v });
                while (q.Count > 2 && t - q.Peek()[0] > window + 0.03) q.Dequeue();
                double[] a = q.Peek(); return t - a[0] < 0.02 ? double.NaN : (v - a[1]) / (t - a[0]);
            }
            double Newest;
        }

        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly string cpu;
        List<Sensor> list;

        public double VideoDecode = double.NaN, VideoEncode = double.NaN;

        public FastSource()
        {
            string id = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "";
            cpu = id.Contains("AMD") ? "/amdcpu/0/" : "/intelcpu/0/";
            object mhz = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "~MHz", 0);
            baseMhz = mhz is int ? (int)mhz : 0;
            try
            {
                if (PdhOpenQuery(IntPtr.Zero, IntPtr.Zero, out query) != 0 ||
                    PdhAddEnglishCounter(query, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out perf) != 0) query = IntPtr.Zero;
            }
            catch (DllNotFoundException) { query = IntPtr.Zero; }
            try { nv = nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out gpu) == 0; }
            catch (DllNotFoundException) { nv = false; }
            catch (EntryPointNotFoundException) { nv = false; }
            if (nv) { Thread t = new Thread(PcieLoop); t.IsBackground = true; t.Start(); }
            // zero access rights are enough for the performance counters, so no administrator is needed
            disk = CreateFile(@"\\.\PhysicalDrive0", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        }

        void Put(string id, string text, string type, string unit, double v)
        {
            if (double.IsNaN(v)) return;
            Sensor s = new Sensor();
            s.Id = id; s.Text = text; s.Type = type; s.Unit = unit; s.Value = s.Min = s.Max = v; s.Key = id + "|" + text; s.Hardware = "";
            list.Add(s);
        }

        public List<Sensor> Read(Snapshot sys)
        {
            list = new List<Sensor>(); double t = clock.Elapsed.TotalSeconds;
            Guard(delegate { Cpu(t); }); Guard(delegate { Memory(sys); }); Guard(Gpu); Guard(delegate { Disk(t); }); Guard(delegate { Net(t); });
            return list;
        }
        static void Guard(Action a) { try { a(); } catch (Exception) { } }

        // ---------- processor ----------
        Rate[] idle; IntPtr query, perf; readonly int baseMhz;
        void Cpu(double t)
        {
            int n = Environment.ProcessorCount; long[] buf = new long[n * 6]; int got;   // 48 bytes per logical processor
            if (NtQuerySystemInformation(8, buf, buf.Length * 8, out got) == 0)
            {
                if (idle == null) { idle = new Rate[n]; for (int i = 0; i < n; i++) idle[i] = new Rate(0.3); }
                double sum = 0, max = 0; bool ok = true;
                for (int i = 0; i < n; i++)
                {
                    double r = idle[i].Add(t, buf[i * 6] / 1e7); if (double.IsNaN(r)) { ok = false; continue; }
                    double load = Math.Max(0, Math.Min(100, 100 * (1 - r))); sum += load; max = Math.Max(max, load);
                    Put(cpu + "load/" + (i + 2), "CPU Core #" + (i + 1), "Load", "%", load);
                }
                if (ok) { Put(cpu + "load/0", "CPU Total", "Load", "%", sum / n); Put(cpu + "load/1", "CPU Core Max", "Load", "%", max); }
            }
            PDH_VALUE v; uint type;
            if (query != IntPtr.Zero && baseMhz > 0 && PdhCollectQueryData(query) == 0 &&
                PdhGetFormattedCounterValue(perf, 0x8200, out type, out v) == 0 && v.Status <= 1 && v.Value > 0)
                Put(cpu + "clock/1", "Cores (Average)", "Clock", "MHz", baseMhz * v.Value / 100);
        }

        void Memory(Snapshot s)
        {
            const double G = 1073741824.0;
            Put("/ram/data/0", "Memory Used", "Data", "GB", s.SysRamUsed);
            Put("/ram/data/1", "Memory Available", "Data", "GB", s.SysRamTotal - s.SysRamUsed);
            Put("/ram/load/0", "Memory", "Load", "%", 100 * s.SysRamUsed / s.SysRamTotal);
            Put("/vram/load/1", "Memory", "Load", "%", 100 * s.CommitUsed / s.CommitLimit);
            Put("/vram/data/2", "Memory Used", "Data", "GB", s.CommitUsed / G);
            Put("/vram/data/3", "Memory Available", "Data", "GB", (s.CommitLimit - s.CommitUsed) / G);
        }

        // ---------- NVIDIA ----------
        readonly bool nv; IntPtr gpu; double rx = double.NaN, tx = double.NaN; public volatile bool Idle;
        void Gpu()
        {
            VideoDecode = VideoEncode = double.NaN;
            if (!nv) return; const string G = "/gpu-nvidia/0/"; uint a, b; UTIL u; NVMEM m;
            if (nvmlDeviceGetUtilizationRates(gpu, out u) == 0)
            {
                Put(G + "load/0", "GPU Core", "Load", "%", u.Gpu);   // u.Mem is stuck at 100 on some laptops, so it is left to LibreHardwareMonitor
            }
            if (nvmlDeviceGetTemperature(gpu, 0, out a) == 0) Put(G + "temperature/0", "GPU Core", "Temperature", "°C", a);
            if (nvmlDeviceGetPowerUsage(gpu, out a) == 0) Put(G + "power/0", "GPU Package", "Power", "W", a / 1000.0);
            if (nvmlDeviceGetClockInfo(gpu, 0, out a) == 0) Put(G + "clock/0", "GPU Core", "Clock", "MHz", a);
            if (nvmlDeviceGetClockInfo(gpu, 2, out a) == 0) Put(G + "clock/4", "GPU Memory", "Clock", "MHz", a);
            if (nvmlDeviceGetMemoryInfo(gpu, out m) == 0)
            {
                Put(G + "smalldata/0", "GPU Memory Free", "SmallData", "MB", m.Free / 1048576.0);
                Put(G + "smalldata/1", "GPU Memory Used", "SmallData", "MB", m.Used / 1048576.0);
                Put(G + "load/3", "GPU Memory", "Load", "%", 100.0 * m.Used / m.Total);
            }
            if (nvmlDeviceGetDecoderUtilization(gpu, out a, out b) == 0) VideoDecode = a;
            if (nvmlDeviceGetEncoderUtilization(gpu, out a, out b) == 0) VideoEncode = a;
            Put(G + "throughput/0", "GPU PCIe Rx", "Throughput", "MB/s", Volatile.Read(ref rx));
            Put(G + "throughput/1", "GPU PCIe Tx", "Throughput", "MB/s", Volatile.Read(ref tx));
        }
        /// <summary>The driver measures PCIe traffic for ~25 ms per call, so it gets a thread of its own.</summary>
        void PcieLoop()
        {
            while (true)
            {
                uint v;
                Volatile.Write(ref rx, nvmlDeviceGetPcieThroughput(gpu, 1, out v) == 0 ? v / 1024.0 : double.NaN);
                Volatile.Write(ref tx, nvmlDeviceGetPcieThroughput(gpu, 0, out v) == 0 ? v / 1024.0 : double.NaN);
                Thread.Sleep(Idle ? 1000 : 45);
            }
        }

        // ---------- disk ----------
        readonly SafeFileHandle disk; readonly Rate rd = new Rate(0.3), wr = new Rate(0.3), di = new Rate(0.3);
        void Disk(double t)
        {
            byte[] o = new byte[88]; int n;
            if (disk.IsInvalid || !DeviceIoControl(disk, 0x70020, IntPtr.Zero, 0, o, o.Length, out n, IntPtr.Zero)) return;   // IOCTL_DISK_PERFORMANCE
            const string D = "/nvme/0/";
            Put(D + "throughput/54", "Read Rate", "Throughput", "MB/s", rd.Add(t, BitConverter.ToInt64(o, 0) / 1048576.0));
            Put(D + "throughput/55", "Write Rate", "Throughput", "MB/s", wr.Add(t, BitConverter.ToInt64(o, 8) / 1048576.0));
            double free = di.Add(BitConverter.ToInt64(o, 56) / 1e7, BitConverter.ToInt64(o, 32) / 1e7);
            if (!double.IsNaN(free)) Put(D + "load/53", "Total Activity", "Load", "%", Math.Max(0, Math.Min(100, 100 * (1 - free))));
        }

        // ---------- network ----------
        class Card { public NetworkInterface Ni; public Rate Up = new Rate(0.3), Down = new Rate(0.3); }
        readonly Dictionary<string, Card> cards = new Dictionary<string, Card>(); double nextScan;
        public HashSet<string> Physical = new HashSet<string>();
        void Net(double t)
        {
            if (t >= nextScan)   // listing the cards is slow, so only every few seconds
            {
                nextScan = t + 5; HashSet<string> ids = new HashSet<string>();
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || !Real(ni)) continue;
                    ids.Add(ni.Id.Trim('{', '}'));
                    if (!cards.ContainsKey(ni.Id)) cards[ni.Id] = new Card();
                    cards[ni.Id].Ni = ni;
                }
                foreach (string k in new List<string>(cards.Keys)) if (!ids.Contains(k.Trim('{', '}'))) cards.Remove(k);
                Physical = ids;
            }
            foreach (KeyValuePair<string, Card> c in cards)
            {
                IPInterfaceStatistics st = c.Value.Ni.GetIPStatistics();
                string id = "/nic/%7B" + c.Key.Trim('{', '}') + "%7D/";
                Put(id + "throughput/7", "Upload Speed", "Throughput", "MB/s", c.Value.Up.Add(t, st.BytesSent / 1048576.0));
                Put(id + "throughput/8", "Download Speed", "Throughput", "MB/s", c.Value.Down.Add(t, st.BytesReceived / 1048576.0));
            }
        }
        static bool Real(NetworkInterface ni)
        {
            if (ni.NetworkInterfaceType != NetworkInterfaceType.Ethernet && ni.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet &&
                ni.NetworkInterfaceType != NetworkInterfaceType.Wireless80211) return false;
            string d = ni.Description.ToLowerInvariant();
            foreach (string w in new string[] { "virtual", "vpn", "fortinet", "tap-", "hyper-v", "vmware", "wintun", "bluetooth" }) if (d.Contains(w)) return false;
            return true;
        }

        // ---------- native ----------
        [StructLayout(LayoutKind.Explicit, Size = 16)] struct PDH_VALUE { [FieldOffset(0)] public uint Status; [FieldOffset(8)] public double Value; }
        [StructLayout(LayoutKind.Sequential)] struct UTIL { public uint Gpu, Mem; }
        [StructLayout(LayoutKind.Sequential)] struct NVMEM { public ulong Total, Free, Used; }
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, [Out] long[] buf, int len, out int ret);
        [DllImport("pdh.dll")] static extern uint PdhOpenQuery(IntPtr src, IntPtr user, out IntPtr q);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")] static extern uint PdhAddEnglishCounter(IntPtr q, string path, IntPtr user, out IntPtr c);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr q);
        [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterValue(IntPtr c, uint fmt, out uint type, out PDH_VALUE v);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string n, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr i, int il, [Out] byte[] o, int ol, out int ret, IntPtr ov);
        [DllImport("nvml.dll")] static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr d);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr d, out uint mw);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr d, int s, out uint t);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr d, out UTIL u);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetClockInfo(IntPtr d, int type, out uint mhz);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(IntPtr d, out NVMEM m);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPcieThroughput(IntPtr d, int counter, out uint kbs);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetDecoderUtilization(IntPtr d, out uint u, out uint period);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetEncoderUtilization(IntPtr d, out uint u, out uint period);
    }
}
