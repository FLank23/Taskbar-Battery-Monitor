// Uniwersalny monitor baterii na pasku zadan Windows (wiele monitorow, wiele marek):
//   - Bluetooth LE / Classic (Windows PnP DEVPKEY_Bluetooth_Battery — sluchawki, myszki, klawiatury, pady)
//   - Logitech HID++ 2.0 (wszystkie myszki, klawiatury, sluchawki: Unifying / Bolt / LIGHTSPEED / USB + DPI i Hz)
//   - KRUX / SPC Gear / ODM 0xFF60 (m.in. KRUX Drox USB & 2.4G)
//   - Airoha RACE 0xFF13 (m.in. ENDORFY Viro Wireless, Audeze Maxwell, Skullcandy PLYR, HyperX Cloud III itp.)
//   - Razer HID Feature Report (bezprzewodowe myszki i klawiatury Razer + DPI i Hz)
//   - SteelSeries HID (sluchawki Arctis Nova / Arctis 7)

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

[assembly: System.Reflection.AssemblyTitle("Taskbar Battery Monitor")]
[assembly: System.Reflection.AssemblyVersion("3.0.0.0")]

namespace TaskbarBatteryMonitor
{
    internal enum DeviceKind
    {
        Keyboard = 0,
        Mouse = 1,
        Headset = 2,
        Gamepad = 3
    }

    internal enum IconStyle
    {
        RingDevice = 0,
        RingPercent = 1
    }

    internal sealed class DiscoveredReading
    {
        public string Key;          // stabilny identyfikator (do zapisu pozycji i widocznosci)
        public string Name;         // czytelna nazwa urzadzenia
        public DeviceKind Kind;
        public int Percent;         // 0..100, albo -1 jesli odbiornik jest podlaczony ale urzadzenie spi/off
        public bool Charging;
        public string Mode;         // "USB", "2.4G", "Bluetooth"
        public string Detail;       // np. "3,77 V"
        public int Dpi;
        public int PollingHz;
        public bool PresentOnly;    // true = odbiornik podlaczony, ale brak aktualnej odpowiedzi
    }

    internal sealed class DeviceState
    {
        public readonly string Key;
        public string Name;
        public DeviceKind Kind;
        public bool Enabled = true;
        public bool Active = true;
        public DiscoveredReading LastGood;
        public DateTime LastGoodAt;
        public bool HasLiveData;
        public bool IsSleeping;
        public int LastWarned = 101;
        public string TipText;

        public DeviceState(string key, string name, DeviceKind kind)
        {
            Key = key;
            Name = name;
            Kind = kind;
            TipText = name + ": sprawdzam...";
        }

        public void GetDisplayState(out int pct, out bool charging, out bool sleeping)
        {
            if (HasLiveData && LastGood != null)
            {
                pct = LastGood.Percent;
                charging = LastGood.Charging;
                sleeping = false;
            }
            else if (IsSleeping && LastGood != null)
            {
                pct = LastGood.Percent;
                charging = false;
                sleeping = true;
            }
            else
            {
                pct = -1;
                charging = false;
                sleeping = false;
            }
        }

        public void GetCardTexts(out int pct, out bool charging, out bool sleeping, out string mode, out string sub)
        {
            if (LastGood != null && (HasLiveData || IsSleeping))
            {
                pct = LastGood.Percent;
                charging = LastGood.Charging && !IsSleeping;
                sleeping = IsSleeping;
                if (IsSleeping)
                {
                    mode = "Uśpione / wyłączone";
                    sub = string.Format("Ostatni odczyt: {0:HH:mm}", LastGoodAt);
                }
                else
                {
                    string via = LastGood.Mode == "USB" ? "Kabel USB"
                               : LastGood.Mode == "Bluetooth" ? "Bluetooth"
                               : "Tryb 2.4 GHz";
                    mode = via + (LastGood.Charging ? " • ładowanie" : "");
                    if (LastGood.Dpi > 0 || LastGood.PollingHz > 0)
                    {
                        var parts = new List<string>();
                        if (LastGood.Dpi > 0) parts.Add(LastGood.Dpi + " DPI");
                        if (LastGood.PollingHz > 0) parts.Add(LastGood.PollingHz + " Hz");
                        if (!string.IsNullOrEmpty(LastGood.Detail)) parts.Add(LastGood.Detail);
                        sub = string.Join(" • ", parts.ToArray());
                    }
                    else if (!string.IsNullOrEmpty(LastGood.Detail))
                        sub = (LastGood.Charging ? "Ładowanie" : "Bateria") + " (" + LastGood.Detail + ")";
                    else
                        sub = LastGood.Charging ? "Podłączone do zasilania" : "Zasilanie bateryjne";
                }
            }
            else
            {
                pct = -1;
                charging = false;
                sleeping = false;
                mode = "Brak połączenia";
                sub = Kind == DeviceKind.Headset ? "Włącz słuchawki" : "Sprawdź połączenie";
            }
        }
    }

    internal sealed class HistorySample
    {
        public DateTime Utc;
        public int Percent;
        public bool Charging;
    }

    internal sealed class BatteryEstimate
    {
        public string ShortTime;    // np. "~16 godz."
        public string FullTime;     // np. "~16 godz. 20 min"
        public string RateText;     // np. "Zużycie: -2,1% / godz."
        public bool IsMeasured;
    }

    internal static class BatteryHistory
    {
        static readonly object Sync = new object();
        static readonly Dictionary<string, List<HistorySample>> Data = new Dictionary<string, List<HistorySample>>(StringComparer.OrdinalIgnoreCase);
        static bool loaded;

        static string FilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskbarBatteryMonitor");
                return Path.Combine(dir, "history.csv");
            }
        }

        public static void Load()
        {
            lock (Sync)
            {
                if (loaded) return;
                loaded = true;
                try
                {
                    string fp = FilePath;
                    if (!File.Exists(fp)) return;
                    DateTime cutoff = DateTime.UtcNow.AddHours(-48);
                    foreach (var line in File.ReadAllLines(fp))
                    {
                        var parts = line.Split(';');
                        if (parts.Length < 4) continue;
                        long ticks; int pct; int chg;
                        if (!long.TryParse(parts[1], out ticks) || !int.TryParse(parts[2], out pct) || !int.TryParse(parts[3], out chg)) continue;
                        var dt = new DateTime(ticks, DateTimeKind.Utc);
                        if (dt < cutoff || pct < 0 || pct > 100) continue;
                        List<HistorySample> list;
                        if (!Data.TryGetValue(parts[0], out list)) { list = new List<HistorySample>(); Data[parts[0]] = list; }
                        list.Add(new HistorySample { Utc = dt, Percent = pct, Charging = chg != 0 });
                    }
                }
                catch { }
            }
        }

        public static void Record(string key, int percent, bool charging)
        {
            if (string.IsNullOrEmpty(key) || percent < 0 || percent > 100) return;
            lock (Sync)
            {
                Load();
                List<HistorySample> list;
                if (!Data.TryGetValue(key, out list)) { list = new List<HistorySample>(); Data[key] = list; }
                DateTime now = DateTime.UtcNow;
                bool shouldStore = list.Count == 0;
                if (!shouldStore)
                {
                    var last = list[list.Count - 1];
                    if (last.Percent != percent || last.Charging != charging || (now - last.Utc).TotalMinutes >= 5)
                        shouldStore = true;
                }
                if (!shouldStore) return;

                list.Add(new HistorySample { Utc = now, Percent = percent, Charging = charging });
                DateTime cutoff = now.AddHours(-48);
                while (list.Count > 400 || (list.Count > 2 && list[0].Utc < cutoff))
                    list.RemoveAt(0);

                try
                {
                    string fp = FilePath;
                    Directory.CreateDirectory(Path.GetDirectoryName(fp));
                    File.AppendAllText(fp, string.Format("{0};{1};{2};{3}\r\n", key, now.Ticks, percent, charging ? 1 : 0));
                }
                catch { }
            }
        }

        public static List<HistorySample> GetSamples(string key)
        {
            lock (Sync)
            {
                Load();
                List<HistorySample> list;
                if (!Data.TryGetValue(key, out list)) return new List<HistorySample>();
                return new List<HistorySample>(list);
            }
        }

        // Domyslny realistyczny czas pracy na pelnej baterii (100% -> 0%), uzywany zanim zbierze sie historia
        static double BaselineFullHours(DeviceState d)
        {
            string n = (d.Name ?? "").ToLowerInvariant();
            if (n.Contains("g pro wireless") || n.Contains("superlight")) return 48.0;
            if (n.Contains("drox")) return 32.0;
            if (n.Contains("viro")) return 24.0;
            if (n.Contains("cloud alpha")) return 250.0;
            if (n.Contains("cloud iii") || n.Contains("cloud 3")) return 100.0;
            if (n.Contains("cloud ii") || n.Contains("cloud flight")) return 30.0;
            if (d.Kind == DeviceKind.Mouse) return 45.0;
            if (d.Kind == DeviceKind.Keyboard) return 36.0;
            if (d.Kind == DeviceKind.Gamepad) return 30.0;
            return 25.0;
        }

        public static BatteryEstimate Estimate(DeviceState d)
        {
            var est = new BatteryEstimate { ShortTime = "", FullTime = "Brak danych", RateText = "Brak odczytu", IsMeasured = false };
            int pct; bool chg, slp;
            d.GetDisplayState(out pct, out chg, out slp);
            if (pct < 0) return est;

            var samples = GetSamples(d.Key);

            if (chg)
            {
                if (pct >= 100)
                {
                    est.ShortTime = "Pełna";
                    est.FullTime = "W pełni naładowana";
                    est.RateText = "Podłączona do ładowania";
                    return est;
                }
                double rateCharge = 0;
                // Szukamy ostatniego ciaglego segmentu ladowania
                int idx = samples.Count - 1;
                while (idx > 0 && samples[idx - 1].Charging && samples[idx - 1].Percent <= samples[idx].Percent) idx--;
                if (idx < samples.Count - 1)
                {
                    double hrs = (samples[samples.Count - 1].Utc - samples[idx].Utc).TotalHours;
                    int gain = samples[samples.Count - 1].Percent - samples[idx].Percent;
                    if (hrs >= 0.08 && gain >= 2)
                    {
                        double r = gain / hrs;
                        if (r >= 5.0 && r <= 200.0) { rateCharge = r; est.IsMeasured = true; }
                    }
                }
                if (rateCharge <= 0) rateCharge = 55.0; // ~1h 50m od 0 do 100%
                double hrsToFull = (100 - pct) / rateCharge;
                est.ShortTime = "Ładowanie";
                est.FullTime = FormatDuration(hrsToFull) + " do 100%";
                est.RateText = est.IsMeasured
                    ? string.Format("Ładowanie: +{0:0.0}% / godz.", rateCharge)
                    : "Szacunek ładowania • uczy się tempa";
                return est;
            }

            // Rozladowywanie — szukamy realnego tempa z ostatniego ciaglego segmentu bez ladowania (max 24h)
            double drainPerHour = 0;
            if (samples.Count >= 2)
            {
                DateTime limit = DateTime.UtcNow.AddHours(-24);
                int end = samples.Count - 1;
                while (end >= 0 && samples[end].Charging) end--;
                if (end >= 1)
                {
                    int start = end;
                    while (start > 0 && !samples[start - 1].Charging && samples[start - 1].Utc >= limit &&
                           samples[start - 1].Percent >= samples[start].Percent - 2)
                        start--;

                    double hrs = (samples[end].Utc - samples[start].Utc).TotalHours;
                    int drop = samples[start].Percent - samples[end].Percent;
                    if (hrs >= 0.15 && drop >= 2)
                    {
                        double r = drop / hrs;
                        if (r >= 0.2 && r <= 35.0)
                        {
                            drainPerHour = r;
                            est.IsMeasured = true;
                        }
                    }
                }
            }

            if (drainPerHour <= 0)
            {
                drainPerHour = 100.0 / BaselineFullHours(d);
                est.IsMeasured = false;
            }

            double hrsLeft = pct / drainPerHour;
            est.ShortTime = "~" + FormatShortDuration(hrsLeft);
            est.FullTime = "~" + FormatDuration(hrsLeft);
            est.RateText = est.IsMeasured
                ? string.Format("Zużycie: -{0:0.0}% / godz.", drainPerHour)
                : string.Format("Szac. -{0:0.0}% / godz. (uczy się zużycia)", drainPerHour);
            return est;
        }

        static string FormatShortDuration(double hours)
        {
            if (hours < 0.05) return "< 5 min";
            if (hours < 1.0) return string.Format("{0} min", Math.Max(1, (int)Math.Round(hours * 60)));
            if (hours < 48.0) return string.Format("{0} godz.", (int)Math.Round(hours));
            return string.Format("{0:0.0} dni", hours / 24.0);
        }

        static string FormatDuration(double hours)
        {
            if (hours < 0.05) return "poniżej 5 min";
            int totalMin = Math.Max(1, (int)Math.Round(hours * 60));
            int h = totalMin / 60;
            int m = totalMin % 60;
            if (h == 0) return m + " min";
            if (h >= 72) return string.Format("{0} dni {1} godz.", h / 24, h % 24);
            if (m < 5) return h + " godz.";
            return string.Format("{0} godz. {1} min", h, m);
        }
    }

    internal static class HidCommon
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid g; public int Flags; public IntPtr Reserved; }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID, ProductID, VersionNumber; }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort n1, n2, n3, n4, n5, n6, n7, n8, n9, n10;
        }

        public sealed class HidEntry
        {
            public string Path;
            public ushort Vid, Pid;
            public ushort UsagePage, Usage;
            public ushort InLen, OutLen, FeatLen;
            public string ProductName;
        }

        [DllImport("hid.dll")] public static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] public static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll")] public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr p, ref HIDP_CAPS c);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] public static extern bool HidD_GetProductString(SafeFileHandle h, StringBuilder buf, int bytes);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetInputReport(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_SetOutputReport(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("setupapi.dll", SetLastError = true)] public static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr hw, int flags);
        [DllImport("setupapi.dll", SetLastError = true)] public static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref SP_DEVICE_INTERFACE_DATA di);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref SP_DEVICE_INTERFACE_DATA di, IntPtr det, int size, out int req, IntPtr dev);
        [DllImport("setupapi.dll")] public static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern SafeFileHandle CreateFile(string n, uint acc, uint share, IntPtr sa, uint disp, uint flags, IntPtr t);

        public static List<HidEntry> EnumVendorInterfaces()
        {
            var list = new List<HidEntry>();
            Guid g; HidD_GetHidGuid(out g);
            IntPtr set = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return list;
            try
            {
                for (int i = 0; ; i++)
                {
                    var di = new SP_DEVICE_INTERFACE_DATA(); di.cbSize = Marshal.SizeOf(di);
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref di)) break;
                    int req; SetupDiGetDeviceInterfaceDetail(set, ref di, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    if (req <= 0) continue;
                    string path = null;
                    IntPtr buf = Marshal.AllocHGlobal(req);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetail(set, ref di, buf, req, out req, IntPtr.Zero))
                            path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                    if (string.IsNullOrEmpty(path)) continue;

                    using (var h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                    {
                        if (h.IsInvalid) continue;
                        var attr = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES)) };
                        if (!HidD_GetAttributes(h, ref attr)) continue;
                        IntPtr pre;
                        if (!HidD_GetPreparsedData(h, out pre)) continue;
                        var caps = new HIDP_CAPS();
                        HidP_GetCaps(pre, ref caps);
                        HidD_FreePreparsedData(pre);

                        // Interesuja nas strony vendor (>= 0xFF00), HyperX (0x01C0), lub Battery System (0x0085)
                        bool keep = caps.UsagePage >= 0xFF00 || caps.UsagePage == 0x0085 ||
                                    (caps.UsagePage == 0x01C0 && attr.VendorID == 0x03F0);
                        if (!keep) continue;

                        var sb = new StringBuilder(128);
                        string pname = HidD_GetProductString(h, sb, 256) ? sb.ToString().Trim() : "";

                        list.Add(new HidEntry
                        {
                            Path = path,
                            Vid = attr.VendorID,
                            Pid = attr.ProductID,
                            UsagePage = caps.UsagePage,
                            Usage = caps.Usage,
                            InLen = caps.InputReportByteLength,
                            OutLen = caps.OutputReportByteLength,
                            FeatLen = caps.FeatureReportByteLength,
                            ProductName = pname
                        });
                    }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return list;
        }

        public static DeviceKind GuessKindFromName(string name, DeviceKind fallback)
        {
            if (string.IsNullOrEmpty(name)) return fallback;
            string n = name.ToLowerInvariant();
            if (n.Contains("xbox") || n.Contains("controller") || n.Contains("gamepad") || n.Contains("dualsense") || n.Contains("dualshock") || n.Contains("joy-con"))
                return DeviceKind.Gamepad;
            if (n.Contains("headset") || n.Contains("headphone") || n.Contains("earbud") || n.Contains("airpod") || n.Contains("buds") ||
                n.Contains("arctis") || n.Contains("viro") || n.Contains("cloud") || n.Contains("soundcore") || n.Contains("wh-1000") ||
                n.Contains("wf-1000") || n.Contains("jbl") || n.Contains("bose") || n.Contains("marshall") || n.Contains("maxwell") ||
                n.Contains("plyr") || n.Contains("barracuda") || n.Contains("blackshark") || n.Contains("kraken") || n.Contains("słuchaw") || n.Contains("audio") || n.Contains("g733") || n.Contains("g535") || n.Contains("g435"))
                return DeviceKind.Headset;
            if (n.Contains("keyboard") || n.Contains("klawiat") || n.Contains("keychron") || n.Contains("drox") || n.Contains("blackwidow") ||
                n.Contains("huntsman") || n.Contains("deathstalker") || n.Contains("apex") || n.Contains("g915") || n.Contains("mx keys") || n.Contains("k380") || n.Contains("aula") || n.Contains("akko"))
                return DeviceKind.Keyboard;
            if (n.Contains("mouse") || n.Contains("mysz") || n.Contains("deathadder") || n.Contains("viper") || n.Contains("basilisk") ||
                n.Contains("naga") || n.Contains("superlight") || n.Contains("pro wireless") || n.Contains("mx master") || n.Contains("mx anywhere") ||
                n.Contains("aerox") || n.Contains("rival") || n.Contains("g502") || n.Contains("g305") || n.Contains("g703") || n.Contains("g903") || n.Contains("lamzu") || n.Contains("pulsar"))
                return DeviceKind.Mouse;
            return fallback;
        }
    }

    // 1) Klawiatury KRUX / SPC Gear / ODM na protokole 0xFF60 (0xAA 0x10 -> 0x30 -> 0x11)
    internal static class KruxProtocolReader
    {
        const byte REPORT = 0xAA;
        const byte CMD_START_COMM = 0x10;
        const byte CMD_STOP_COMM = 0x11;
        const byte CMD_BATTERY = 0x30;
        const byte CMD_GET_KEYBOARD = 0xD0;
        const byte STATUS_OK = 0x55;

        public static void Poll(List<HidCommon.HidEntry> entries, List<DiscoveredReading> results)
        {
            var candidates = new List<HidCommon.HidEntry>();
            foreach (var e in entries)
            {
                if (e.UsagePage != 0xFF60 || e.Usage != 0x0061 || e.OutLen < 33 || e.InLen < 33) continue;
                if (e.Vid != 0x3299 && e.Vid != 0x36B0 && e.Vid != 0x36B1) continue;
                candidates.Add(e);
            }
            if (candidates.Count == 0) return;

            // Kabel (65 B) sprawdzamy przed odbiornikiem 2.4G (33 B)
            candidates.Sort(delegate (HidCommon.HidEntry a, HidCommon.HidEntry b) { return b.OutLen.CompareTo(a.OutLen); });

            var foundByVendor = new HashSet<ushort>();
            var dongleOnlyByVendor = new Dictionary<ushort, HidCommon.HidEntry>();

            foreach (var e in candidates)
            {
                if (foundByVendor.Contains(e.Vid)) continue;
                bool isDongle = e.OutLen == 33 || e.Pid == 0x2736 || e.Pid == 0x3002;
                var r = TryRead(e, isDongle);
                if (r != null)
                {
                    foundByVendor.Add(e.Vid);
                    results.Add(r);
                }
                else if (isDongle && !dongleOnlyByVendor.ContainsKey(e.Vid))
                {
                    dongleOnlyByVendor[e.Vid] = e;
                }
            }

            foreach (var kv in dongleOnlyByVendor)
            {
                if (foundByVendor.Contains(kv.Key)) continue;
                string name = CleanName(kv.Value.ProductName, "KRUX Keyboard");
                results.Add(new DiscoveredReading
                {
                    Key = string.Format("krux:{0:x4}", kv.Key),
                    Name = name,
                    Kind = DeviceKind.Keyboard,
                    Percent = -1,
                    PresentOnly = true
                });
            }
        }

        static string CleanName(string raw, string fallback)
        {
            if (string.IsNullOrEmpty(raw)) return fallback;
            string s = raw.Replace(" 2.4", "").Trim();
            return string.IsNullOrEmpty(s) ? fallback : s;
        }

        static byte[] Transact(FileStream fs, int len, byte cmd)
        {
            var outb = new byte[len];
            outb[0] = 0; outb[1] = REPORT; outb[2] = cmd;
            if (!fs.WriteAsync(outb, 0, len).Wait(900)) return null;
            for (int k = 0; k < 8; k++)
            {
                var inb = new byte[len];
                var t = fs.ReadAsync(inb, 0, len);
                if (!t.Wait(550)) return null;
                if (t.Result >= 11 && inb[1] == REPORT && inb[2] == cmd) return inb;
            }
            return null;
        }

        static DiscoveredReading TryRead(HidCommon.HidEntry e, bool dongle)
        {
            FileStream fs = null;
            bool commStarted = false;
            try
            {
                var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (h.IsInvalid) return null;
                fs = new FileStream(h, FileAccess.ReadWrite, e.OutLen, true);

                if (dongle)
                {
                    var st = Transact(fs, e.OutLen, CMD_GET_KEYBOARD);
                    if (st == null || st[14] != 4) return null;
                }

                var start = Transact(fs, e.OutLen, CMD_START_COMM);
                commStarted = start != null;

                int maxAttempts = dongle ? 3 : 2;
                for (int attempt = 0; attempt < maxAttempts; attempt++)
                {
                    if (attempt > 0) Thread.Sleep(attempt * 200);
                    var resp = Transact(fs, e.OutLen, CMD_BATTERY);
                    if (resp == null || resp[8] != STATUS_OK) continue;
                    int pct = resp[9];
                    if (pct > 100) continue;
                    return new DiscoveredReading
                    {
                        Key = string.Format("krux:{0:x4}", e.Vid),
                        Name = CleanName(e.ProductName, "KRUX Keyboard"),
                        Kind = DeviceKind.Keyboard,
                        Percent = pct,
                        Charging = resp[10] != 0,
                        Mode = dongle ? "2.4G" : "USB"
                    };
                }
                return null;
            }
            catch { return null; }
            finally
            {
                if (fs != null)
                {
                    if (commStarted) { try { Transact(fs, e.OutLen, CMD_STOP_COMM); } catch { } }
                    fs.Dispose();
                }
            }
        }
    }

    // 2) Uniwersalny czytnik Logitech HID++ 2.0 (myszki, klawiatury, sluchawki + nazwa + DPI + Hz)
    internal static class LogitechReader
    {
        const ushort VID = 0x046D;
        const byte REPORT_LONG = 0x11;
        const byte SW_ID = 0x0B;

        static readonly int[] LiIonMv = { 4186, 4067, 3989, 3922, 3859, 3811, 3778, 3751, 3717, 3671, 3646, 3579, 3500 };
        static readonly int[] LiIonPct = { 100, 90, 80, 70, 60, 50, 40, 30, 20, 10, 5, 2, 0 };

        static int VoltageToPercent(int mv)
        {
            if (mv >= LiIonMv[0]) return 100;
            if (mv <= LiIonMv[LiIonMv.Length - 1]) return 0;
            for (int i = 0; i < LiIonMv.Length - 1; i++)
            {
                if (mv <= LiIonMv[i] && mv >= LiIonMv[i + 1])
                {
                    double frac = (double)(mv - LiIonMv[i + 1]) / (LiIonMv[i] - LiIonMv[i + 1]);
                    return (int)Math.Round(LiIonPct[i + 1] + frac * (LiIonPct[i] - LiIonPct[i + 1]));
                }
            }
            return 0;
        }

        static byte[] Call(FileStream fs, byte devIdx, byte featureIdx, byte fn, byte p0, byte p1, byte p2)
        {
            var req = new byte[20];
            req[0] = REPORT_LONG;
            req[1] = devIdx;
            req[2] = featureIdx;
            req[3] = (byte)((fn << 4) | SW_ID);
            req[4] = p0; req[5] = p1; req[6] = p2;
            if (!fs.WriteAsync(req, 0, 20).Wait(450)) return null;

            for (int k = 0; k < 20; k++)
            {
                var ib = new byte[20];
                var t = fs.ReadAsync(ib, 0, 20);
                if (!t.Wait(320)) return null;
                if (ib[0] != REPORT_LONG || ib[1] != devIdx) continue;
                if (ib[2] == 0xFF && ib[3] == featureIdx && (ib[4] & 0x0F) == SW_ID) return null;
                if (ib[2] == featureIdx && (ib[3] & 0x0F) == SW_ID) return ib;
            }
            return null;
        }

        static byte FindFeature(FileStream fs, byte devIdx, ushort featureId)
        {
            var r = Call(fs, devIdx, 0x00, 0x00, (byte)(featureId >> 8), (byte)(featureId & 0xFF), 0);
            return (r != null && r[4] != 0) ? r[4] : (byte)0;
        }

        static readonly object CacheLock = new object();
        static readonly Dictionary<string, string> CachedNames = new Dictionary<string, string>();
        static readonly Dictionary<string, DeviceKind> CachedKinds = new Dictionary<string, DeviceKind>();

        static bool ReadDeviceNameAndKind(FileStream fs, ushort pid, byte devIdx, string fallbackName, out string name, out DeviceKind kind)
        {
            string slotTag = string.Format("{0:X4}:{1:X2}", pid, devIdx);
            lock (CacheLock)
            {
                string cn;
                if (CachedNames.TryGetValue(slotTag, out cn))
                {
                    name = cn;
                    kind = CachedKinds[slotTag];
                    return true;
                }
            }

            name = null;
            kind = HidCommon.GuessKindFromName(fallbackName, DeviceKind.Mouse);

            for (int attempt = 0; attempt < 2 && string.IsNullOrEmpty(name); attempt++)
            {
                byte fName = FindFeature(fs, devIdx, 0x0005); // DEVICE_NAME
                if (fName == 0) continue;

                var rLen = Call(fs, devIdx, fName, 0x00, 0, 0, 0);
                if (rLen != null && rLen[4] > 0 && rLen[4] <= 64)
                {
                    int total = rLen[4];
                    var bytes = new List<byte>(total);
                    bool complete = true;
                    for (int off = 0; off < total; )
                    {
                        var chunk = Call(fs, devIdx, fName, 0x01, (byte)off, 0, 0);
                        if (chunk == null) { complete = false; break; }
                        int take = Math.Min(16, total - off);
                        for (int j = 0; j < take; j++) bytes.Add(chunk[4 + j]);
                        off += take;
                    }
                    if (complete && bytes.Count == total)
                    {
                        string s = Encoding.UTF8.GetString(bytes.ToArray()).Trim('\0', ' ');
                        if (!string.IsNullOrEmpty(s)) name = s;
                    }
                }

                var rType = Call(fs, devIdx, fName, 0x02, 0, 0, 0);
                if (rType != null)
                {
                    byte t = rType[4];
                    if (t == 0 || t == 2) kind = DeviceKind.Keyboard;
                    else if (t == 3 || t == 4 || t == 5) kind = DeviceKind.Mouse;
                    else if (t == 8) kind = DeviceKind.Headset;
                    else if (!string.IsNullOrEmpty(name)) kind = HidCommon.GuessKindFromName(name, DeviceKind.Mouse);
                }
                else if (!string.IsNullOrEmpty(name))
                {
                    kind = HidCommon.GuessKindFromName(name, kind);
                }
            }

            if (string.IsNullOrEmpty(name))
            {
                if (!string.IsNullOrEmpty(fallbackName) &&
                    !fallbackName.Equals("USB Receiver", StringComparison.OrdinalIgnoreCase) &&
                    !fallbackName.Equals("Logitech Device", StringComparison.OrdinalIgnoreCase))
                {
                    name = fallbackName;
                    kind = HidCommon.GuessKindFromName(name, kind);
                }
                else
                {
                    return false; // Nie twórz duplikatu "Logitech Device" przy chwilowym timoucie
                }
            }

            lock (CacheLock)
            {
                CachedNames[slotTag] = name;
                CachedKinds[slotTag] = kind;
            }
            return true;
        }

        static void ReadDpiAndHz(FileStream fs, byte devIdx, DiscoveredReading r)
        {
            byte fDpi = FindFeature(fs, devIdx, 0x2201);
            if (fDpi != 0)
            {
                var d = Call(fs, devIdx, fDpi, 0x02, 0, 0, 0);
                if (d != null)
                {
                    int dpi = (d[5] << 8) | d[6];
                    if (dpi >= 50 && dpi <= 50000) r.Dpi = dpi;
                }
            }
            byte fRr = FindFeature(fs, devIdx, 0x8060);
            if (fRr != 0)
            {
                var rr = Call(fs, devIdx, fRr, 0x01, 0, 0, 0);
                if (rr != null && rr[4] > 0 && rr[4] <= 20) r.PollingHz = 1000 / rr[4];
            }
            else
            {
                byte fErr = FindFeature(fs, devIdx, 0x8061);
                if (fErr != 0)
                {
                    var rr = Call(fs, devIdx, fErr, 0x02, 0, 0, 0);
                    int[] rates = { 125, 250, 500, 1000, 2000, 4000, 8000 };
                    if (rr != null && rr[4] < rates.Length) r.PollingHz = rates[rr[4]];
                }
            }
        }

        static bool IsReceiverPid(ushort pid)
        {
            return (pid >= 0xC52B && pid <= 0xC54D) || pid == 0xC539 || pid == 0xC547 || pid == 0xC548;
        }

        public static void Poll(List<HidCommon.HidEntry> entries, List<DiscoveredReading> results)
        {
            var logi = new List<HidCommon.HidEntry>();
            foreach (var e in entries)
            {
                if (e.Vid != VID || e.UsagePage != 0xFF00 || e.OutLen != 20 || e.InLen != 20) continue;
                if (e.Pid == 0xC232) continue;
                logi.Add(e);
            }
            if (logi.Count == 0) return;

            // Przewodowe przed odbiornikami
            logi.Sort(delegate (HidCommon.HidEntry a, HidCommon.HidEntry b) { return IsReceiverPid(a.Pid).CompareTo(IsReceiverPid(b.Pid)); });

            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var e in logi)
            {
                FileStream fs = null;
                try
                {
                    var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                    if (h.IsInvalid) continue;
                    fs = new FileStream(h, FileAccess.ReadWrite, 20, true);

                    bool recv = IsReceiverPid(e.Pid);
                    byte[] indices = recv ? new byte[] { 1, 2, 3, 4, 5, 6 } : new byte[] { 0xFF, 1 };

                    foreach (byte devIdx in indices)
                    {
                        var ping = Call(fs, devIdx, 0x00, 0x01, 0, 0, 0xAA);
                        if (ping == null)
                        {
                            // Jesli nie ma urzadzenia na slocie 1 w jednoslotowym odbiorniku LIGHTSPEED, nie marnuj czasu na 3..6
                            if (recv && devIdx >= 2) break;
                            continue;
                        }

                        string fallback = string.IsNullOrEmpty(e.ProductName) || e.ProductName.Equals("USB Receiver", StringComparison.OrdinalIgnoreCase)
                            ? "" : e.ProductName;
                        string name;
                        DeviceKind kind;
                        if (!ReadDeviceNameAndKind(fs, e.Pid, devIdx, fallback, out name, out kind)) continue;
                        string key = "logi:" + name.ToLowerInvariant().Replace(" ", "_");
                        if (seenKeys.Contains(key)) continue;

                        string mode = devIdx == 0xFF ? "USB" : "2.4G";
                        DiscoveredReading reading = null;

                        byte fUnified = FindFeature(fs, devIdx, 0x1004);
                        if (fUnified != 0)
                        {
                            var r = Call(fs, devIdx, fUnified, 0x01, 0, 0, 0);
                            if (r != null && r[4] <= 100)
                            {
                                byte st = r[6];
                                reading = new DiscoveredReading { Key = key, Name = name, Kind = kind, Percent = r[4], Charging = st == 1 || st == 2 || st == 3, Mode = mode };
                            }
                        }

                        if (reading == null)
                        {
                            byte fStatus = FindFeature(fs, devIdx, 0x1000);
                            if (fStatus != 0)
                            {
                                var r = Call(fs, devIdx, fStatus, 0x00, 0, 0, 0);
                                if (r != null && r[4] <= 100)
                                {
                                    byte st = r[6];
                                    reading = new DiscoveredReading { Key = key, Name = name, Kind = kind, Percent = r[4], Charging = st == 1 || st == 2 || st == 3, Mode = mode };
                                }
                            }
                        }

                        if (reading == null)
                        {
                            byte fVolt = FindFeature(fs, devIdx, 0x1001);
                            if (fVolt != 0)
                            {
                                var r = Call(fs, devIdx, fVolt, 0x00, 0, 0, 0);
                                if (r != null)
                                {
                                    int mv = (r[4] << 8) | r[5];
                                    if (mv >= 2500 && mv <= 4500)
                                    {
                                        reading = new DiscoveredReading
                                        {
                                            Key = key,
                                            Name = name,
                                            Kind = kind,
                                            Percent = VoltageToPercent(mv),
                                            Charging = (r[6] & 0x80) != 0,
                                            Mode = mode,
                                            Detail = string.Format("{0:0.00} V", mv / 1000.0)
                                        };
                                    }
                                }
                            }
                        }

                        if (reading != null)
                        {
                            if (kind == DeviceKind.Mouse) ReadDpiAndHz(fs, devIdx, reading);
                            seenKeys.Add(key);
                            results.Add(reading);
                        }
                    }
                }
                catch { }
                finally { if (fs != null) fs.Dispose(); }
            }
        }
    }

    // 3) Uniwersalny czytnik sluchawek Airoha RACE (ENDORFY Viro Wireless, Audeze Maxwell, Skullcandy PLYR, HyperX Cloud III itd.)
    internal static class AirohaHeadsetReader
    {
        const byte OUT_ID = 0x06;
        const byte IN_ID = 0x07;
        const int REPORT_LEN = 62;

        static int ParseRaceBattery(byte[] r)
        {
            if (r == null || r.Length < 10 || r[0] != IN_ID) return -1;
            int i = 3;
            while (i + 6 <= r.Length)
            {
                if (r[i] != 0x05) { i++; continue; }
                int len = r[i + 2] | (r[i + 3] << 8);
                if (len < 2 || i + 4 + len > r.Length) break;
                ushort op = (ushort)(r[i + 4] | (r[i + 5] << 8));
                if (r[i + 1] == 0x5D && op == 0x0CD6 && len >= 5 && r[i + 6] == 0 && r[i + 8] <= 100)
                    return r[i + 8];
                i += 4 + len;
            }
            return -1;
        }

        static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public static void Poll(List<HidCommon.HidEntry> entries, List<DiscoveredReading> results)
        {
            var seen = new HashSet<string>();
            foreach (var e in entries)
            {
                if (e.UsagePage != 0xFF13 || e.Usage != 0x0001 || e.InLen != REPORT_LEN || e.OutLen != REPORT_LEN) continue;
                string key = string.Format("airoha:{0:x4}_{1:x4}", e.Vid, e.Pid);
                if (seen.Contains(key)) continue;
                seen.Add(key);

                string name = string.IsNullOrEmpty(e.ProductName) ? "Wireless Headset" : e.ProductName;
                if (e.Vid == 0x3738 && e.Pid == 0x0072 && name.Equals("Viro Wireless", StringComparison.OrdinalIgnoreCase))
                    name = "ENDORFY Viro Wireless";

                SafeFileHandle h = null;
                try
                {
                    h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    if (h.IsInvalid) continue;

                    var before = new byte[REPORT_LEN];
                    before[0] = IN_ID;
                    bool hasBefore = HidCommon.HidD_GetInputReport(h, before, REPORT_LEN);

                    var req = new byte[REPORT_LEN];
                    byte[] ask = { OUT_ID, 0x07, 0x80, 0x05, 0x5A, 0x03, 0x00, 0xD6, 0x0C, 0x00 };
                    Array.Copy(ask, req, ask.Length);
                    if (!HidCommon.HidD_SetOutputReport(h, req, REPORT_LEN)) continue;

                    int found = -1;
                    const int tries = 10;
                    for (int k = 0; k < tries; k++)
                    {
                        Thread.Sleep(60);
                        var r = new byte[REPORT_LEN];
                        r[0] = IN_ID;
                        if (!HidCommon.HidD_GetInputReport(h, r, REPORT_LEN)) continue;
                        if (hasBefore && BytesEqual(r, before) && k + 1 < tries) continue;
                        int pct = ParseRaceBattery(r);
                        if (pct >= 0) { found = pct; break; }
                    }

                    if (found >= 0)
                        results.Add(new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = found, Charging = false, Mode = "2.4G" });
                    else
                        results.Add(new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = -1, PresentOnly = true });
                }
                catch { }
                finally { if (h != null) h.Dispose(); }
            }
        }
    }

    // 4) Razer bezprzewodowe myszki i klawiatury (VID 0x1532, 90B Feature Report)
    internal static class RazerReader
    {
        const ushort VID = 0x1532;

        static byte[] SendFeature(SafeFileHandle h, byte txId, byte cmdClass, byte cmdId, byte dataSize, byte arg0)
        {
            var buf = new byte[91]; // [0]=ReportID 0x00, [1..90]=Razer 90B packet
            buf[0] = 0x00;
            buf[1] = 0x00; // status
            buf[2] = txId;
            buf[6] = dataSize;
            buf[7] = cmdClass;
            buf[8] = cmdId;
            buf[9] = arg0;
            byte crc = 0;
            for (int i = 3; i <= 88; i++) crc ^= buf[i];
            buf[89] = crc;

            if (!HidCommon.HidD_SetFeature(h, buf, 91)) return null;
            Thread.Sleep(40);
            var resp = new byte[91];
            resp[0] = 0x00;
            if (!HidCommon.HidD_GetFeature(h, resp, 91)) return null;
            if (resp[1] != 0x02 || resp[7] != cmdClass || resp[8] != cmdId) return null;
            return resp;
        }

        public static void Poll(List<HidCommon.HidEntry> entries, List<DiscoveredReading> results)
        {
            var seen = new HashSet<ushort>();
            foreach (var e in entries)
            {
                if (e.Vid != VID || e.FeatLen != 91 || seen.Contains(e.Pid)) continue;
                SafeFileHandle h = null;
                try
                {
                    h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    if (h.IsInvalid) continue;

                    byte[] txIds = { 0x1F, 0x3F, 0xFF };
                    byte[] bat = null;
                    byte usedTx = 0x1F;
                    foreach (byte tx in txIds)
                    {
                        bat = SendFeature(h, tx, 0x07, 0x80, 0x02, 0x00);
                        if (bat != null) { usedTx = tx; break; }
                    }
                    if (bat == null) continue;

                    seen.Add(e.Pid);
                    int raw = bat[10]; // 0..255
                    int pct = Math.Max(0, Math.Min(100, (int)Math.Round(raw * 100.0 / 255.0)));
                    var chgResp = SendFeature(h, usedTx, 0x07, 0x84, 0x02, 0x00);
                    bool chg = chgResp != null && chgResp[10] != 0;

                    string name = string.IsNullOrEmpty(e.ProductName) ? string.Format("Razer {0:X4}", e.Pid) : e.ProductName;
                    var kind = HidCommon.GuessKindFromName(name, DeviceKind.Mouse);
                    var dr = new DiscoveredReading
                    {
                        Key = string.Format("razer:{0:x4}", e.Pid),
                        Name = name,
                        Kind = kind,
                        Percent = pct,
                        Charging = chg,
                        Mode = name.ToLowerInvariant().Contains("wired") ? "USB" : "2.4G"
                    };

                    if (kind == DeviceKind.Mouse)
                    {
                        var dpiR = SendFeature(h, usedTx, 0x04, 0x85, 0x07, 0x00);
                        if (dpiR != null)
                        {
                            int dpi = (dpiR[10] << 8) | dpiR[11];
                            if (dpi >= 50 && dpi <= 50000) dr.Dpi = dpi;
                        }
                        var pollR = SendFeature(h, usedTx, 0x00, 0x85, 0x01, 0x00);
                        if (pollR != null && pollR[9] > 0 && pollR[9] <= 16)
                            dr.PollingHz = 1000 / pollR[9];
                    }
                    results.Add(dr);
                }
                catch { }
                finally { if (h != null) h.Dispose(); }
            }
        }
    }

    // 5) Sluchawki bezprzewodowe HyperX (Cloud Alpha, Cloud II HP/Kingston, Cloud III S, Cloud Flight;
    //    Cloud III Wireless 03F0:05B7 obsluguje juz AirohaHeadsetReader)
    internal static class HyperXHeadsetReader
    {
        const ushort VID_HP = 0x03F0;
        const ushort VID_KINGSTON = 0x0951;

        static byte[] WriteAndRead(FileStream fs, byte[] req, int readLen, int writeWaitMs, int readTimeoutMs)
        {
            if (!fs.WriteAsync(req, 0, req.Length).Wait(600)) return null;
            if (writeWaitMs > 0) Thread.Sleep(writeWaitMs);
            var ib = new byte[readLen];
            var t = fs.ReadAsync(ib, 0, readLen);
            if (!t.Wait(readTimeoutMs)) return null;
            return ib;
        }

        static int FlightVoltageToPercent(int mv)
        {
            if (mv <= 3648) return Math.Max(0, (int)Math.Round(0.00125 * mv));
            if (mv > 3975) return 100;
            double v = mv;
            double p = 0.00000002547505 * Math.Pow(v, 4) - 0.0003900299 * Math.Pow(v, 3)
                     + 2.238321 * Math.Pow(v, 2) - 5706.256 * v + 5452299.0;
            return Math.Max(0, Math.Min(100, (int)Math.Round(p)));
        }

        public static void Poll(List<HidCommon.HidEntry> entries, List<DiscoveredReading> results)
        {
            var seen = new HashSet<string>();
            foreach (var e in entries)
            {
                if (e.Vid != VID_HP && e.Vid != VID_KINGSTON) continue;
                string key = string.Format("hyperx:{0:x4}_{1:x4}", e.Vid, e.Pid);
                if (seen.Contains(key)) continue;

                // Cloud III S Wireless (03F0:02CC, UP 0x01C0, 64B)
                if (e.Vid == VID_HP && e.Pid == 0x02CC && e.UsagePage == 0x01C0 && e.OutLen >= 64 && e.InLen >= 64)
                {
                    seen.Add(key);
                    string name = string.IsNullOrEmpty(e.ProductName) ? "HyperX Cloud III S Wireless" : e.ProductName;
                    var dr = ReadCloud3S(e, key, name);
                    results.Add(dr ?? new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = -1, PresentOnly = true });
                    continue;
                }

                // Cloud Alpha Wireless (03F0:098D, 31B)
                if (e.Vid == VID_HP && e.Pid == 0x098D && e.OutLen >= 31 && e.InLen >= 31)
                {
                    seen.Add(key);
                    string name = string.IsNullOrEmpty(e.ProductName) ? "HyperX Cloud Alpha Wireless" : e.ProductName;
                    var dr = ReadCloudAlpha(e, key, name);
                    results.Add(dr ?? new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = -1, PresentOnly = true });
                    continue;
                }

                // Cloud II Wireless HP (03F0:0696 / 03F0:018B, UP 0xFF90, 52B out / 20B in)
                if (e.Vid == VID_HP && (e.Pid == 0x0696 || e.Pid == 0x018B) && e.UsagePage == 0xFF90 && e.OutLen >= 52 && e.InLen >= 20)
                {
                    seen.Add(key);
                    string name = string.IsNullOrEmpty(e.ProductName) ? "HyperX Cloud II Wireless" : e.ProductName;
                    var dr = ReadCloud2Hp(e, key, name);
                    results.Add(dr ?? new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = -1, PresentOnly = true });
                    continue;
                }

                // Cloud II Wireless Kingston (0951:1718, 62B out / 64B in)
                if (e.Vid == VID_KINGSTON && e.Pid == 0x1718 && e.OutLen >= 62 && e.InLen >= 64)
                {
                    seen.Add(key);
                    string name = string.IsNullOrEmpty(e.ProductName) ? "HyperX Cloud II Wireless" : e.ProductName;
                    var dr = ReadCloud2Kingston(e, key, name);
                    results.Add(dr ?? new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = -1, PresentOnly = true });
                    continue;
                }

                // Cloud Flight (0951:16C4 / 0951:1723, 20B)
                if (e.Vid == VID_KINGSTON && (e.Pid == 0x16C4 || e.Pid == 0x1723) && e.OutLen >= 20 && e.InLen >= 20)
                {
                    seen.Add(key);
                    string name = string.IsNullOrEmpty(e.ProductName) ? "HyperX Cloud Flight" : e.ProductName;
                    var dr = ReadCloudFlight(e, key, name);
                    results.Add(dr ?? new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = -1, PresentOnly = true });
                }
            }
        }

        static DiscoveredReading ReadCloud3S(HidCommon.HidEntry e, string key, string name)
        {
            FileStream fs = null;
            try
            {
                var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (h.IsInvalid) return null;
                fs = new FileStream(h, FileAccess.ReadWrite, e.InLen, true);
                var req = new byte[e.OutLen];
                req[0] = 0x0C; req[1] = 0x02; req[2] = 0x03; req[3] = 0x01; req[4] = 0x00; req[5] = 0x06;
                var rb = WriteAndRead(fs, req, e.InLen, 30, 800);
                if (rb == null || rb[0] != 0x0C || rb[5] != 0x06 || rb[6] > 100) return null;
                int pct = rb[6];
                int mv = (rb[7] << 8) | rb[8];

                req[5] = 0x48;
                var rc = WriteAndRead(fs, req, e.InLen, 30, 800);
                bool chg = rc != null && rc[0] == 0x0C && rc[5] == 0x48 && rc[6] == 1;
                return new DiscoveredReading
                {
                    Key = key, Name = name, Kind = DeviceKind.Headset, Percent = pct, Charging = chg, Mode = "2.4G",
                    Detail = (mv >= 2500 && mv <= 4500) ? string.Format("{0:0.00} V", mv / 1000.0) : null
                };
            }
            catch { return null; }
            finally { if (fs != null) fs.Dispose(); }
        }

        static DiscoveredReading ReadCloudAlpha(HidCommon.HidEntry e, string key, string name)
        {
            FileStream fs = null;
            try
            {
                var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (h.IsInvalid) return null;
                fs = new FileStream(h, FileAccess.ReadWrite, e.InLen, true);
                var req = new byte[e.OutLen];
                req[0] = 0x21; req[1] = 0xBB; req[2] = 0x03;
                var conn = WriteAndRead(fs, req, e.InLen, 20, 800);
                if (conn == null || conn[3] == 0x01) return null;

                req[2] = 0x0C;
                var rc = WriteAndRead(fs, req, e.InLen, 20, 800);
                bool chg = rc != null && rc[3] == 0x01;

                req[2] = 0x0B;
                var rb = WriteAndRead(fs, req, e.InLen, 20, 800);
                if (rb == null || rb[3] > 100) return null;
                return new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = rb[3], Charging = chg, Mode = "2.4G" };
            }
            catch { return null; }
            finally { if (fs != null) fs.Dispose(); }
        }

        static DiscoveredReading ReadCloud2Hp(HidCommon.HidEntry e, string key, string name)
        {
            FileStream fs = null;
            try
            {
                var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (h.IsInvalid) return null;
                fs = new FileStream(h, FileAccess.ReadWrite, Math.Max(e.InLen, e.OutLen), true);
                var req = new byte[e.OutLen];
                req[0] = 0x06; req[1] = 0xFF; req[2] = 0xBB; req[3] = 0x02;
                var rb = WriteAndRead(fs, req, e.InLen, 80, 800);
                if (rb == null || rb[0] != 0x06 || rb[1] != 0xFF || rb[2] != 0xBB || rb[3] != 0x02 || rb[7] > 100) return null;
                int pct = rb[7];

                req[3] = 0x03;
                var rc = WriteAndRead(fs, req, e.InLen, 80, 800);
                bool chg = rc != null && rc[3] == 0x03 && rc[4] == 1;
                return new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = pct, Charging = chg, Mode = "2.4G" };
            }
            catch { return null; }
            finally { if (fs != null) fs.Dispose(); }
        }

        static DiscoveredReading ReadCloud2Kingston(HidCommon.HidEntry e, string key, string name)
        {
            FileStream fs = null;
            try
            {
                var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (h.IsInvalid) return null;
                fs = new FileStream(h, FileAccess.ReadWrite, Math.Max(e.InLen, e.OutLen), true);
                byte[] hdr = { 0x06, 0x00, 0x02, 0x00, 0x9A, 0x00, 0x00, 0x68, 0x4A, 0x8E, 0x0A, 0x00, 0x00, 0x00, 0xBB };
                var req = new byte[e.OutLen];
                Array.Copy(hdr, req, hdr.Length);
                req[15] = 0x02;
                var rb = WriteAndRead(fs, req, e.InLen, 80, 800);
                if (rb == null || rb[0] != 0x0B || rb[2] != 0xBB || rb[3] != 0x02 || rb[7] > 100) return null;
                int pct = rb[7];

                req[15] = 0x03;
                var rc = WriteAndRead(fs, req, e.InLen, 80, 800);
                bool chg = rc != null && rc[0] == 0x0B && rc[3] == 0x03 && rc[4] == 1;
                return new DiscoveredReading { Key = key, Name = name, Kind = DeviceKind.Headset, Percent = pct, Charging = chg, Mode = "2.4G" };
            }
            catch { return null; }
            finally { if (fs != null) fs.Dispose(); }
        }

        static DiscoveredReading ReadCloudFlight(HidCommon.HidEntry e, string key, string name)
        {
            FileStream fs = null;
            try
            {
                var h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (h.IsInvalid) return null;
                fs = new FileStream(h, FileAccess.ReadWrite, e.InLen, true);
                var req = new byte[e.OutLen];
                req[0] = 0x21; req[1] = 0xFF; req[2] = 0x05;
                var rb = WriteAndRead(fs, req, e.InLen, 30, 1000);
                if (rb == null) return null;
                int mv = (rb[3] << 8) | rb[4];
                if (mv < 2500 || mv > 5000) return null;
                bool chg = mv > 0x100B;
                int pct = chg ? 100 : FlightVoltageToPercent(mv);
                return new DiscoveredReading
                {
                    Key = key, Name = name, Kind = DeviceKind.Headset, Percent = pct, Charging = chg, Mode = "2.4G",
                    Detail = string.Format("{0:0.00} V", mv / 1000.0)
                };
            }
            catch { return null; }
            finally { if (fs != null) fs.Dispose(); }
        }
    }

    // 6) Redragon i inne myszki 2.4G na ukladach CompX / Areson (VID 0x25A7 / 0x3554, 17B GetPower 0x08/0x04)
    internal static class CompXRedragonReader
    {
        const ushort VID_ARESON = 0x25A7;
        const ushort VID_COMPX = 0x3554;

        public static void Poll(List<HidCommon.HidEntry> entries, List<DiscoveredReading> results)
        {
            var seen = new HashSet<string>();
            foreach (var e in entries)
            {
                if (e.Vid != VID_ARESON && e.Vid != VID_COMPX) continue;
                if (e.FeatLen != 17 && e.OutLen != 17) continue;
                string key = string.Format("compx:{0:x4}_{1:x4}", e.Vid, e.Pid);
                if (seen.Contains(key)) continue;

                SafeFileHandle h = null;
                try
                {
                    h = HidCommon.CreateFile(e.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    if (h.IsInvalid) continue;

                    // 17-bajtowe zapytanie GetPower: [0]=0x08, [1]=0x04, [16]=0x49 (suma mod 256 == 0x55)
                    var req = new byte[17];
                    req[0] = 0x08; req[1] = 0x04; req[16] = 0x49;
                    bool sent = (e.FeatLen == 17) && HidCommon.HidD_SetFeature(h, req, 17);
                    if (!sent && e.OutLen == 17) sent = HidCommon.HidD_SetOutputReport(h, req, 17);
                    if (!sent) continue;

                    Thread.Sleep(50);
                    var resp = new byte[17];
                    resp[0] = 0x08;
                    bool got = (e.FeatLen == 17) && HidCommon.HidD_GetFeature(h, resp, 17);
                    if (!got || resp[1] != 0x04)
                    {
                        resp = new byte[17];
                        resp[0] = 0x09;
                        got = (e.InLen == 17) && HidCommon.HidD_GetInputReport(h, resp, 17);
                    }
                    if (!got || resp[1] != 0x04 || resp[2] != 0x00) continue;

                    int raw = resp[6];
                    if (raw == 0 || raw > 100) continue;
                    int pct = raw <= 10 ? raw * 10 : raw;
                    bool chg = resp[7] != 0;

                    seen.Add(key);
                    string name = string.IsNullOrEmpty(e.ProductName) ? "Redragon / CompX Mouse" : e.ProductName;
                    var kind = HidCommon.GuessKindFromName(name, DeviceKind.Mouse);
                    results.Add(new DiscoveredReading
                    {
                        Key = key, Name = name, Kind = kind, Percent = pct, Charging = chg, Mode = "2.4G"
                    });
                }
                catch { }
                finally { if (h != null) h.Dispose(); }
            }
        }
    }

    // 7) Uniwersalny czytnik Bluetooth (Windows PnP DEVPKEY_Bluetooth_Battery — dowolne sluchawki, myszki, klawiatury, pady BT)
    internal static class BluetoothPnPReader
    {
        [StructLayout(LayoutKind.Sequential)] struct DEVPROPKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)] struct SP_DEVINFO_DATA { public int cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr SetupDiGetClassDevs(IntPtr g, string enumerator, IntPtr hw, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint idx, ref SP_DEVINFO_DATA data);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool SetupDiGetDeviceProperty(IntPtr set, ref SP_DEVINFO_DATA data, ref DEVPROPKEY key, out uint propType, byte[] buf, int bufSize, out int reqSize, uint flags);
        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        static readonly DEVPROPKEY PKEY_NAME = new DEVPROPKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14 };
        static readonly DEVPROPKEY PKEY_DESC = new DEVPROPKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 2 };
        static readonly DEVPROPKEY PKEY_BATT = new DEVPROPKEY { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };
        static readonly DEVPROPKEY PKEY_CONN = new DEVPROPKEY { fmtid = new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), pid = 15 };

        static string GetStr(IntPtr set, ref SP_DEVINFO_DATA d, DEVPROPKEY k)
        {
            uint t; int req; var b = new byte[512];
            if (!SetupDiGetDeviceProperty(set, ref d, ref k, out t, b, b.Length, out req, 0) || req < 2) return null;
            return Encoding.Unicode.GetString(b, 0, req).TrimEnd('\0').Trim();
        }

        static int GetByte(IntPtr set, ref SP_DEVINFO_DATA d, DEVPROPKEY k)
        {
            uint t; int req; var b = new byte[16];
            if (!SetupDiGetDeviceProperty(set, ref d, ref k, out t, b, b.Length, out req, 0) || req < 1) return -1;
            return b[0];
        }

        public static void Poll(List<DiscoveredReading> results)
        {
            IntPtr set = SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, 0x06); // DIGCF_ALLCLASSES | DIGCF_PRESENT
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return;
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                for (uint i = 0; ; i++)
                {
                    var d = new SP_DEVINFO_DATA(); d.cbSize = Marshal.SizeOf(d);
                    if (!SetupDiEnumDeviceInfo(set, i, ref d)) break;
                    int bat = GetByte(set, ref d, PKEY_BATT);
                    if (bat < 0 || bat > 100) continue;
                    int conn = GetByte(set, ref d, PKEY_CONN);
                    if (conn == 0) continue; // niepolaczone — nie zasmiecaj paska zadan

                    string name = GetStr(set, ref d, PKEY_NAME) ?? GetStr(set, ref d, PKEY_DESC);
                    if (string.IsNullOrEmpty(name)) continue;
                    // Usuwamy dopiski Windows typu " Hands-Free AG Audio"
                    int hf = name.IndexOf(" Hands-Free", StringComparison.OrdinalIgnoreCase);
                    if (hf > 0) name = name.Substring(0, hf).Trim();

                    if (seenNames.Contains(name)) continue;
                    seenNames.Add(name);

                    var kind = HidCommon.GuessKindFromName(name, DeviceKind.Headset);
                    results.Add(new DiscoveredReading
                    {
                        Key = "bt:" + name.ToLowerInvariant().Replace(" ", "_"),
                        Name = name,
                        Kind = kind,
                        Percent = bat,
                        Charging = false,
                        Mode = "Bluetooth"
                    });
                }
            }
            catch { }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }
    }

    internal static class DeviceScanner
    {
        public static List<DiscoveredReading> ScanAll()
        {
            var hidEntries = HidCommon.EnumVendorInterfaces();
            var lKrux = new List<DiscoveredReading>();
            var lLogi = new List<DiscoveredReading>();
            var lAiroha = new List<DiscoveredReading>();
            var lRazer = new List<DiscoveredReading>();
            var lHyperX = new List<DiscoveredReading>();
            var lCompX = new List<DiscoveredReading>();
            var lBt = new List<DiscoveredReading>();

            using (var done = new CountdownEvent(7))
            {
                ThreadPool.QueueUserWorkItem(delegate { try { KruxProtocolReader.Poll(hidEntries, lKrux); } catch { } done.Signal(); });
                ThreadPool.QueueUserWorkItem(delegate { try { LogitechReader.Poll(hidEntries, lLogi); } catch { } done.Signal(); });
                ThreadPool.QueueUserWorkItem(delegate { try { AirohaHeadsetReader.Poll(hidEntries, lAiroha); } catch { } done.Signal(); });
                ThreadPool.QueueUserWorkItem(delegate { try { RazerReader.Poll(hidEntries, lRazer); } catch { } done.Signal(); });
                ThreadPool.QueueUserWorkItem(delegate { try { HyperXHeadsetReader.Poll(hidEntries, lHyperX); } catch { } done.Signal(); });
                ThreadPool.QueueUserWorkItem(delegate { try { CompXRedragonReader.Poll(hidEntries, lCompX); } catch { } done.Signal(); });
                ThreadPool.QueueUserWorkItem(delegate { try { BluetoothPnPReader.Poll(lBt); } catch { } done.Signal(); });
                done.Wait(5500);
            }

            var all = new List<DiscoveredReading>();
            all.AddRange(lKrux);
            all.AddRange(lLogi);
            all.AddRange(lRazer);
            all.AddRange(lCompX);
            all.AddRange(lAiroha);
            all.AddRange(lHyperX);
            all.AddRange(lBt);

            // Stabilne sortowanie: Klawiatura -> Myszka -> Sluchawki -> Pad, potem po nazwie
            all.Sort(delegate (DiscoveredReading a, DiscoveredReading b)
            {
                int c = a.Kind.CompareTo(b.Kind);
                return c != 0 ? c : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            });
            return all;
        }
    }

    internal static class TaskbarHelper
    {
        public delegate bool EnumProc(IntPtr h, IntPtr l);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc p, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr child, IntPtr newParent);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        public sealed class TaskbarTarget
        {
            public Screen Screen;
            public IntPtr TaskbarHwnd;
            public Rectangle TaskbarRect;
            public int DefaultRightOffset;
        }

        public static List<TaskbarTarget> FindTaskbars()
        {
            var raw = new List<KeyValuePair<IntPtr, Rectangle>>();
            EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                var sb = new StringBuilder(64);
                GetClassName(h, sb, sb.Capacity);
                string cls = sb.ToString();
                if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd")
                {
                    RECT r;
                    if (GetWindowRect(h, out r) && r.Right > r.Left && r.Bottom > r.Top)
                        raw.Add(new KeyValuePair<IntPtr, Rectangle>(h, Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)));
                }
                return true;
            }, IntPtr.Zero);

            var result = new List<TaskbarTarget>();
            foreach (var scr in Screen.AllScreens)
            {
                IntPtr bestHwnd = IntPtr.Zero;
                Rectangle bestRect = Rectangle.Empty;
                int bestOverlap = 0;

                foreach (var kv in raw)
                {
                    var inter = Rectangle.Intersect(scr.Bounds, kv.Value);
                    int area = inter.Width * inter.Height;
                    if (area > bestOverlap)
                    {
                        bestOverlap = area;
                        bestHwnd = kv.Key;
                        bestRect = kv.Value;
                    }
                }

                if (bestHwnd == IntPtr.Zero) continue;

                result.Add(new TaskbarTarget
                {
                    Screen = scr,
                    TaskbarHwnd = bestHwnd,
                    TaskbarRect = bestRect,
                    DefaultRightOffset = CalcDefaultRightOffset(bestHwnd, bestRect, scr.Primary)
                });
            }
            return result;
        }

        static int CalcDefaultRightOffset(IntPtr tbHwnd, Rectangle tbRect, bool isPrimary)
        {
            if (isPrimary)
            {
                int leftEdge = tbRect.Right - 220;
                bool foundTray = false;
                EnumChildWindows(tbHwnd, delegate (IntPtr ch, IntPtr l)
                {
                    var sb = new StringBuilder(64);
                    GetClassName(ch, sb, sb.Capacity);
                    string cls = sb.ToString();
                    if (cls == "TrayNotifyWnd" || cls == "HaloBattery.OneRing")
                    {
                        RECT r;
                        if (GetWindowRect(ch, out r) && r.Right > r.Left && r.Left >= tbRect.Left)
                        {
                            if (!foundTray || r.Left < leftEdge)
                            {
                                leftEdge = r.Left;
                                foundTray = true;
                            }
                        }
                    }
                    return true;
                }, IntPtr.Zero);

                if (foundTray)
                    return Math.Max(4, tbRect.Right - leftEdge + 2);
                return 260;
            }
            return 94;
        }

        public static string DescribeScreen(Screen scr, int index)
        {
            string pos = "";
            if (scr.Primary) pos = "główny";
            else if (scr.Bounds.X < 0) pos = "lewy";
            else if (scr.Bounds.X > 0) pos = "prawy";
            else if (scr.Bounds.Y < 0) pos = "górny";
            else if (scr.Bounds.Y > 0) pos = "dolny";

            string orient = scr.Bounds.Height > scr.Bounds.Width ? ", pionowy" : "";
            return string.Format("Monitor {0} ({1}{2}, {3}×{4})",
                index, pos, orient, scr.Bounds.Width, scr.Bounds.Height);
        }
    }

    internal static class GlyphRenderer
    {
        public static Bitmap RenderRingBitmap(int width, int height, int ringDiameter, DeviceKind kind, int percent, bool charging, bool sleeping, IconStyle iconStyle, bool lightTaskbar, bool hovered, bool clickableHitBg)
        {
            int scale = 2;
            int hw = width * scale;
            int hh = height * scale;
            int hd = ringDiameter * scale;

            using (var hiBmp = new Bitmap(hw, hh, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(hiBmp))
                {
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    g.Clear(clickableHitBg ? Color.FromArgb(1, 0, 0, 0) : Color.Transparent);

                    if (hovered)
                    {
                        Color hoverBg = lightTaskbar ? Color.FromArgb(24, 0, 0, 0) : Color.FromArgb(26, 255, 255, 255);
                        int padH = 3 * scale, padV = 4 * scale;
                        using (var path = RoundRect(new RectangleF(padH, padV, hw - padH * 2, hh - padV * 2), 6 * scale))
                        using (var br = new SolidBrush(hoverBg))
                            g.FillPath(br, path);
                    }

                    Color fgBase = lightTaskbar ? Color.FromArgb(24, 24, 24) : Color.FromArgb(242, 242, 242);
                    Color trackColor = lightTaskbar ? Color.FromArgb(72, 0, 0, 0) : Color.FromArgb(78, 255, 255, 255);
                    Color fgIcon = (percent < 0 || sleeping) ? Color.FromArgb(145, fgBase) : fgBase;
                    Color arcColor = GetAccentColor(percent, charging, sleeping, fgBase);

                    float ox = (hw - hd) / 2f;
                    float oy = (hh - hd) / 2f;
                    float stroke = hd * 0.082f;
                    float inset = stroke / 2f + 1f;
                    var ring = new RectangleF(ox + inset, oy + inset, hd - inset * 2, hd - inset * 2);

                    using (var pTrack = new Pen(trackColor, stroke))
                        g.DrawEllipse(pTrack, ring);

                    if (percent > 0)
                    {
                        using (var pArc = new Pen(arcColor, stroke))
                        {
                            pArc.StartCap = LineCap.Round;
                            pArc.EndCap = LineCap.Round;
                            float sweep = percent >= 100 ? 360f : Math.Max(8f, percent * 3.6f);
                            g.DrawArc(pArc, ring, -90f, sweep);
                        }
                    }

                    if (iconStyle == IconStyle.RingDevice)
                    {
                        if (kind == DeviceKind.Keyboard) DrawKeyboardGlyph(g, ox, oy, hd, fgIcon, percent < 0);
                        else if (kind == DeviceKind.Mouse) DrawMouseGlyph(g, ox, oy, hd, fgIcon, percent < 0);
                        else if (kind == DeviceKind.Gamepad) DrawGamepadGlyph(g, ox, oy, hd, fgIcon, percent < 0);
                        else DrawHeadsetGlyph(g, ox, oy, hd, fgIcon, percent < 0);

                        if (charging && percent >= 0 && !sleeping)
                            DrawChargingBolt(g, ox, oy, hd);
                    }
                    else
                    {
                        string txt = percent >= 0 ? percent.ToString() : "--";
                        float fSize = txt.Length >= 3 ? hd * 0.35f : hd * 0.46f;
                        using (var f = new Font("Segoe UI", fSize, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        using (var br = new SolidBrush(fgIcon))
                            g.DrawString(txt, f, br, new RectangleF(ox - 2, oy + 1, hd + 4, hd), sf);
                    }
                }

                var outBmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                using (var g2 = Graphics.FromImage(outBmp))
                {
                    g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g2.SmoothingMode = SmoothingMode.HighQuality;
                    g2.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g2.DrawImage(hiBmp, 0, 0, width, height);
                }
                return outBmp;
            }
        }

        public static Color GetAccentColor(int percent, bool charging, bool sleeping, Color normalColor)
        {
            if (percent < 0 || sleeping) return Color.FromArgb(150, normalColor);
            if (charging) return Color.FromArgb(56, 189, 248);
            if (percent <= 15) return Color.FromArgb(239, 68, 68);
            if (percent <= 25) return Color.FromArgb(245, 158, 11);
            return normalColor;
        }

        public static void DrawDeviceSymbol(Graphics g, DeviceKind kind, float ox, float oy, float s, Color fg, bool disconnected)
        {
            if (kind == DeviceKind.Keyboard) DrawKeyboardGlyph(g, ox, oy, s, fg, disconnected);
            else if (kind == DeviceKind.Mouse) DrawMouseGlyph(g, ox, oy, s, fg, disconnected);
            else if (kind == DeviceKind.Gamepad) DrawGamepadGlyph(g, ox, oy, s, fg, disconnected);
            else DrawHeadsetGlyph(g, ox, oy, s, fg, disconnected);
        }

        static void DrawKeyboardGlyph(Graphics g, float ox, float oy, float s, Color fg, bool disconnected)
        {
            float kw = s * 0.56f, kh = s * 0.38f;
            float kx = ox + (s - kw) / 2f, ky = oy + (s - kh) / 2f;
            using (var pen = new Pen(fg, s * 0.056f))
            using (var path = RoundRect(new RectangleF(kx, ky, kw, kh), s * 0.075f))
                g.DrawPath(pen, path);

            using (var br = new SolidBrush(fg))
            {
                if (disconnected)
                {
                    float lh = s * 0.055f;
                    g.FillRectangle(br, kx + kw * 0.28f, ky + (kh - lh) / 2f, kw * 0.44f, lh);
                    return;
                }
                float dotW = s * 0.066f, dotH = s * 0.058f, gap = s * 0.042f;
                float startX = ox + (s - (4 * dotW + 3 * gap)) / 2f;
                for (int i = 0; i < 4; i++)
                    g.FillRectangle(br, startX + i * (dotW + gap), ky + kh * 0.22f, dotW, dotH);
                float spW = kw * 0.50f;
                g.FillRectangle(br, ox + (s - spW) / 2f, ky + kh * 0.58f, spW, dotH);
            }
        }

        static void DrawMouseGlyph(Graphics g, float ox, float oy, float s, Color fg, bool disconnected)
        {
            float mw = s * 0.35f, mh = s * 0.52f;
            float mx = ox + (s - mw) / 2f, my = oy + (s - mh) / 2f;
            using (var pen = new Pen(fg, s * 0.058f))
            using (var path = RoundRect(new RectangleF(mx, my, mw, mh), mw * 0.48f))
                g.DrawPath(pen, path);
            if (!disconnected)
            {
                float ww = s * 0.062f, wh = s * 0.125f;
                using (var br = new SolidBrush(fg))
                using (var wp = RoundRect(new RectangleF(ox + (s - ww) / 2f, my + mh * 0.17f, ww, wh), ww * 0.45f))
                    g.FillPath(br, wp);
            }
        }

        static void DrawHeadsetGlyph(Graphics g, float ox, float oy, float s, Color fg, bool disconnected)
        {
            float u = s / 64f;
            float arcW = 32f * u, arcH = 30f * u;
            float ax = ox + (s - arcW) / 2f, ay = oy + 16f * u;
            using (var pen = new Pen(fg, 3.6f * u))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawArc(pen, ax, ay, arcW, arcH, 180f, 180f);
            }
            float cupW = 8.2f * u, cupH = 14.5f * u, cupY = oy + 30.5f * u;
            using (var br = new SolidBrush(fg))
            using (var leftCup = RoundRect(new RectangleF(ax - 1.5f * u, cupY, cupW, cupH), 3.4f * u))
            using (var rightCup = RoundRect(new RectangleF(ax + arcW - cupW + 1.5f * u, cupY, cupW, cupH), 3.4f * u))
            {
                g.FillPath(br, leftCup);
                g.FillPath(br, rightCup);
            }
            if (disconnected)
            {
                using (var br = new SolidBrush(fg))
                    g.FillRectangle(br, ox + 26f * u, oy + 36f * u, 12f * u, 3.2f * u);
            }
        }

        static void DrawGamepadGlyph(Graphics g, float ox, float oy, float s, Color fg, bool disconnected)
        {
            float u = s / 64f;
            float gw = 36f * u, gh = 22f * u;
            float gx = ox + (s - gw) / 2f, gy = oy + (s - gh) / 2f;
            using (var pen = new Pen(fg, 3.4f * u))
            using (var path = RoundRect(new RectangleF(gx, gy, gw, gh), 9f * u))
                g.DrawPath(pen, path);

            if (!disconnected)
            {
                using (var br = new SolidBrush(fg))
                {
                    // Krzyzak po lewej
                    g.FillRectangle(br, gx + 7f * u, gy + 9.5f * u, 9f * u, 3f * u);
                    g.FillRectangle(br, gx + 10f * u, gy + 6.5f * u, 3f * u, 9f * u);
                    // Dwa przyciski po prawej
                    g.FillEllipse(br, gx + 23f * u, gy + 7f * u, 3.8f * u, 3.8f * u);
                    g.FillEllipse(br, gx + 27f * u, gy + 11f * u, 3.8f * u, 3.8f * u);
                }
            }
        }

        static void DrawChargingBolt(Graphics g, float ox, float oy, float s)
        {
            float u = s / 64f;
            PointF[] bolt = {
                new PointF(ox + 49f * u, oy + 9f * u),
                new PointF(ox + 40f * u, oy + 22f * u),
                new PointF(ox + 46f * u, oy + 22f * u),
                new PointF(ox + 42f * u, oy + 33f * u),
                new PointF(ox + 53f * u, oy + 19f * u),
                new PointF(ox + 47f * u, oy + 19f * u)
            };
            using (var yb = new SolidBrush(Color.FromArgb(56, 189, 248)))
                g.FillPolygon(yb, bolt);
        }

        public static GraphicsPath RoundRect(RectangleF rc, float r)
        {
            var p = new GraphicsPath();
            float d = Math.Min(r * 2, Math.Min(rc.Width, rc.Height));
            if (d <= 0.1f) { p.AddRectangle(rc); return p; }
            p.AddArc(rc.X, rc.Y, d, d, 180, 90);
            p.AddArc(rc.Right - d, rc.Y, d, d, 270, 90);
            p.AddArc(rc.Right - d, rc.Bottom - d, d, d, 0, 90);
            p.AddArc(rc.X, rc.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    internal sealed class HoverTooltip : Form
    {
        string text = "";

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008;
                return cp;
            }
        }

        public HoverTooltip()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(36, 36, 36);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int r = 3; DwmSetWindowAttribute(Handle, 33, ref r, sizeof(int)); } catch { }
        }

        public void ShowAbove(Rectangle anchor, string tipText)
        {
            text = tipText ?? "";
            string[] lines = text.Split('\n');
            int maxW = 0, totalH = 0;
            using (var f = new Font("Segoe UI", 9f))
            {
                foreach (var ln in lines)
                {
                    var sz = TextRenderer.MeasureText(ln, f);
                    if (sz.Width > maxW) maxW = sz.Width;
                    totalH += sz.Height;
                }
            }
            Width = maxW + 18;
            Height = totalH + 12 + (lines.Length > 1 ? (lines.Length - 1) * 2 : 0);

            var scr = Screen.FromPoint(new Point(anchor.Left + anchor.Width / 2, anchor.Top + anchor.Height / 2));
            var wa = scr.WorkingArea;
            int x = Math.Max(wa.Left + 6, Math.Min(anchor.Left + (anchor.Width - Width) / 2, wa.Right - Width - 6));
            int y = anchor.Top - Height - 6;
            if (y < scr.Bounds.Top + 4) y = anchor.Bottom + 6;
            Location = new Point(x, y);

            Invalidate();
            ShowWindow(Handle, 4);
        }

        public void HideTip() { if (Visible) Hide(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var pen = new Pen(Color.FromArgb(72, 72, 72), 1f))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            string[] lines = text.Split('\n');
            int y = 6;
            using (var f = new Font("Segoe UI", 9f))
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    var sz = TextRenderer.MeasureText(lines[i], f);
                    Color col = i == 0 ? Color.FromArgb(242, 242, 242) : Color.FromArgb(160, 210, 255);
                    TextRenderer.DrawText(g, lines[i], f, new Rectangle(0, y, Width, sz.Height), col,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    y += sz.Height + 2;
                }
            }
        }
    }

    internal sealed class TaskbarRingWindow : NativeWindow, IDisposable
    {
        const int WS_POPUP = unchecked((int)0x80000000);
        const int WS_CHILD = 0x40000000;
        const int WS_VISIBLE = 0x10000000;
        const int WS_CLIPSIBLINGS = 0x04000000;
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int WS_EX_LAYERED = 0x00080000;
        const int WS_EX_TOOLWINDOW = 0x00000080;
        const int WS_EX_NOPARENTNOTIFY = 0x00000004;
        const int GWL_STYLE = -16;

        const int WM_MOUSEMOVE = 0x0200;
        const int WM_MOUSELEAVE = 0x02A3;
        const int WM_LBUTTONDOWN = 0x0201;
        const int WM_LBUTTONUP = 0x0202;
        const int WM_RBUTTONUP = 0x0205;

        const byte AC_SRC_OVER = 0;
        const byte AC_SRC_ALPHA = 1;
        const int ULW_ALPHA = 2;

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)] struct TRACKMOUSEEVENT { public int cbSize, dwFlags; public IntPtr hwndTrack; public int dwHoverTime; }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT tme);
        [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr h);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out TaskbarHelper.RECT r);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int idx, int val);

        public readonly string DeviceKey;
        public readonly DeviceKind Kind;
        public readonly string MonitorName;
        public readonly IntPtr TaskbarHwnd;
        public Rectangle TaskbarRect { get; private set; }
        public int RightOffset { get; private set; }

        readonly int winW = 36;
        readonly int winH;
        readonly int ringDia = 24;

        bool hovered;
        bool trackingMouse;
        bool mouseDown;
        bool dragging;
        int dragStartCursorX;
        int dragStartRightOffset;

        int lastPercent = -1;
        bool lastCharging;
        bool lastSleeping = true;
        IconStyle lastStyle = IconStyle.RingDevice;
        bool lastLight;

        public event Action<TaskbarRingWindow> LeftClicked;
        public event Action<TaskbarRingWindow, Point> RightClicked;
        public event Action<TaskbarRingWindow, bool> HoverChanged;
        public event Action<TaskbarRingWindow, int> OffsetCommitted;

        public TaskbarRingWindow(string deviceKey, DeviceKind kind, TaskbarHelper.TaskbarTarget target, int rightOffset)
        {
            DeviceKey = deviceKey;
            Kind = kind;
            MonitorName = target.Screen.DeviceName;
            TaskbarHwnd = target.TaskbarHwnd;
            TaskbarRect = target.TaskbarRect;
            winH = Math.Max(32, Math.Min(64, target.TaskbarRect.Height));
            RightOffset = ClampOffset(rightOffset);

            var cp = new CreateParams();
            cp.Caption = "TaskbarBatteryRing_" + deviceKey;
            cp.Style = WS_POPUP | WS_CLIPSIBLINGS;
            cp.ExStyle = WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOPARENTNOTIFY;
            cp.Parent = IntPtr.Zero;
            cp.X = target.TaskbarRect.Left + CalcLocalX();
            cp.Y = target.TaskbarRect.Top + Math.Max(0, (TaskbarRect.Height - winH) / 2);
            cp.Width = winW;
            cp.Height = winH;
            CreateHandle(cp);

            SetWindowLong(Handle, GWL_STYLE, WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS);
            TaskbarHelper.SetParent(Handle, TaskbarHwnd);
            BringToTop();
        }

        public void BringToTop()
        {
            if (Handle == IntPtr.Zero) return;
            int x = CalcLocalX();
            int y = Math.Max(0, (TaskbarRect.Height - winH) / 2);
            TaskbarHelper.SetWindowPos(Handle, IntPtr.Zero, x, y, winW, winH, 0x0070);
        }

        int ClampOffset(int off)
        {
            int max = Math.Max(0, TaskbarRect.Width - winW);
            return Math.Max(0, Math.Min(off, max));
        }

        int CalcLocalX() { return Math.Max(0, TaskbarRect.Width - RightOffset - winW); }

        public Rectangle GetScreenRect()
        {
            TaskbarHelper.RECT r;
            if (Handle != IntPtr.Zero && GetWindowRect(Handle, out r))
                return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return new Rectangle(TaskbarRect.Left + CalcLocalX(), TaskbarRect.Top, winW, winH);
        }

        public void Render(int percent, bool charging, bool sleeping, IconStyle style, bool lightTaskbar)
        {
            lastPercent = percent;
            lastCharging = charging;
            lastSleeping = sleeping;
            lastStyle = style;
            lastLight = lightTaskbar;
            Redraw();
        }

        void Redraw()
        {
            if (Handle == IntPtr.Zero) return;
            using (var bmp = GlyphRenderer.RenderRingBitmap(winW, winH, ringDia, Kind, lastPercent, lastCharging, lastSleeping, lastStyle, lastLight, hovered, true))
            {
                IntPtr screenDc = GetDC(IntPtr.Zero);
                IntPtr memDc = CreateCompatibleDC(screenDc);
                IntPtr hBmp = IntPtr.Zero;
                IntPtr oldObj = IntPtr.Zero;
                try
                {
                    hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                    oldObj = SelectObject(memDc, hBmp);
                    var size = new SIZE { cx = winW, cy = winH };
                    var srcPt = new POINT { X = 0, Y = 0 };
                    var dstPt = new POINT { X = CalcLocalX(), Y = Math.Max(0, (TaskbarRect.Height - winH) / 2) };
                    var blend = new BLENDFUNCTION { BlendOp = AC_SRC_OVER, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
                    UpdateLayeredWindow(Handle, screenDc, ref dstPt, ref size, memDc, ref srcPt, 0, ref blend, ULW_ALPHA);
                }
                finally
                {
                    if (oldObj != IntPtr.Zero) SelectObject(memDc, oldObj);
                    if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
                    DeleteDC(memDc);
                    ReleaseDC(IntPtr.Zero, screenDc);
                }
            }
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_MOUSEMOVE:
                    if (!trackingMouse)
                    {
                        trackingMouse = true;
                        var tme = new TRACKMOUSEEVENT { cbSize = Marshal.SizeOf(typeof(TRACKMOUSEEVENT)), dwFlags = 2, hwndTrack = Handle };
                        TrackMouseEvent(ref tme);
                    }
                    if (!hovered)
                    {
                        hovered = true;
                        Redraw();
                        var hc = HoverChanged;
                        if (hc != null) hc(this, true);
                    }
                    if (mouseDown)
                    {
                        POINT pt;
                        if (GetCursorPos(out pt))
                        {
                            int dx = pt.X - dragStartCursorX;
                            if (!dragging && Math.Abs(dx) > 5)
                            {
                                dragging = true;
                                var hc2 = HoverChanged;
                                if (hc2 != null) hc2(this, false);
                            }
                            if (dragging)
                            {
                                RightOffset = ClampOffset(dragStartRightOffset - dx);
                                BringToTop();
                            }
                        }
                    }
                    return;

                case WM_MOUSELEAVE:
                    trackingMouse = false;
                    if (hovered)
                    {
                        hovered = false;
                        Redraw();
                        var hc = HoverChanged;
                        if (hc != null) hc(this, false);
                    }
                    return;

                case WM_LBUTTONDOWN:
                    POINT downPt;
                    GetCursorPos(out downPt);
                    mouseDown = true;
                    dragging = false;
                    dragStartCursorX = downPt.X;
                    dragStartRightOffset = RightOffset;
                    SetCapture(Handle);
                    return;

                case WM_LBUTTONUP:
                    if (mouseDown)
                    {
                        mouseDown = false;
                        ReleaseCapture();
                        if (dragging)
                        {
                            dragging = false;
                            var oc = OffsetCommitted;
                            if (oc != null) oc(this, RightOffset);
                        }
                        else
                        {
                            var lc = LeftClicked;
                            if (lc != null) lc(this);
                        }
                    }
                    return;

                case WM_RBUTTONUP:
                    POINT rpt;
                    GetCursorPos(out rpt);
                    var rc = RightClicked;
                    if (rc != null) rc(this, new Point(rpt.X, rpt.Y));
                    return;
            }
            base.WndProc(ref m);
        }

        public void Dispose() { if (Handle != IntPtr.Zero) DestroyHandle(); }
    }

    internal sealed class PopupCard : Form
    {
        const int WM_DEVICECHANGE = 0x0219;
        const int DBT_DEVICEARRIVAL = 0x8000;
        const int DBT_DEVICEREMOVECOMPLETE = 0x8004;
        const int DBT_DEVNODES_CHANGED = 0x0007;
        const int DBT_DEVTYP_DEVICEINTERFACE = 5;

        [StructLayout(LayoutKind.Sequential)]
        struct DEV_BROADCAST_DEVICEINTERFACE
        {
            public int dbcc_size, dbcc_devicetype, dbcc_reserved;
            public Guid dbcc_classguid;
            public short dbcc_name;
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr RegisterDeviceNotification(IntPtr recipient, IntPtr notificationFilter, int flags);
        [DllImport("user32.dll", SetLastError = true)] static extern bool UnregisterDeviceNotification(IntPtr handle);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);

        readonly int wmTaskbarCreated;
        IntPtr devNotifyHandle = IntPtr.Zero;
        public event EventHandler DeviceChanged;
        public event EventHandler TaskbarRecreated;
        public event EventHandler RefreshRequested;

        readonly List<DeviceState> rows = new List<DeviceState>();
        readonly List<Rectangle> rowRects = new List<Rectangle>();
        Rectangle anchorRect;
        Rectangle refreshBtnRect;
        Rectangle backBtnRect;

        string selectedKey; // null = widok listy, non-null = widok szczegolowy tego urzadzenia
        int hoverRow = -1;
        bool hoverRefresh;
        bool hoverBack;

        const int CardWidth = 368;
        const int HeaderH = 44;
        const int FooterH = 26;
        const int RowH = 68;
        const int RowGap = 8;
        const int DetailHeight = 360;

        // Kolory Windows 11 Fluent Dark
        static readonly Color ColBg = Color.FromArgb(32, 32, 32);
        static readonly Color ColCard = Color.FromArgb(43, 43, 43);
        static readonly Color ColCardHover = Color.FromArgb(53, 53, 53);
        static readonly Color ColCardBorder = Color.FromArgb(58, 58, 58);
        static readonly Color ColText = Color.FromArgb(245, 245, 245);
        static readonly Color ColMuted = Color.FromArgb(166, 166, 166);
        static readonly Color ColSubtle = Color.FromArgb(128, 128, 128);
        static readonly Color ColAccentBlue = Color.FromArgb(96, 205, 255);
        static readonly Color ColAccentGreen = Color.FromArgb(108, 203, 95);

        public PopupCard()
        {
            wmTaskbarCreated = RegisterWindowMessage("TaskbarCreated");
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(CardWidth, 240);
            DoubleBuffered = true;
            BackColor = ColBg;
            Deactivate += delegate { Hide(); };
            MouseMove += OnCardMouseMove;
            MouseLeave += delegate { hoverRow = -1; hoverRefresh = false; hoverBack = false; Cursor = Cursors.Default; Invalidate(); };
            MouseClick += OnCardMouseClick;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(Handle, 20 /*DWMWA_USE_IMMERSIVE_DARK_MODE*/, ref dark, sizeof(int));
                int round = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(Handle, 33 /*DWMWA_WINDOW_CORNER_PREFERENCE*/, ref round, sizeof(int));
                int borderCol = 0x00464646; // COLORREF BGR
                DwmSetWindowAttribute(Handle, 34 /*DWMWA_BORDER_COLOR*/, ref borderCol, sizeof(int));
            }
            catch { }
            try
            {
                var dbi = new DEV_BROADCAST_DEVICEINTERFACE();
                dbi.dbcc_size = Marshal.SizeOf(dbi);
                dbi.dbcc_devicetype = DBT_DEVTYP_DEVICEINTERFACE;
                dbi.dbcc_classguid = new Guid("4D1E55B2-F16F-11CF-88CB-001111000030");
                IntPtr buf = Marshal.AllocHGlobal(dbi.dbcc_size);
                try { Marshal.StructureToPtr(dbi, buf, false); devNotifyHandle = RegisterDeviceNotification(Handle, buf, 0); }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch { }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (devNotifyHandle != IntPtr.Zero) { UnregisterDeviceNotification(devNotifyHandle); devNotifyHandle = IntPtr.Zero; }
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_DEVICECHANGE)
            {
                int ev = m.WParam.ToInt32();
                if (ev == DBT_DEVICEARRIVAL || ev == DBT_DEVICEREMOVECOMPLETE || ev == DBT_DEVNODES_CHANGED)
                {
                    var h = DeviceChanged;
                    if (h != null) h(this, EventArgs.Empty);
                }
            }
            else if (wmTaskbarCreated != 0 && m.Msg == wmTaskbarCreated)
            {
                var h = TaskbarRecreated;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        DeviceState FindSelected()
        {
            if (string.IsNullOrEmpty(selectedKey)) return null;
            foreach (var d in rows)
                if (string.Equals(d.Key, selectedKey, StringComparison.OrdinalIgnoreCase)) return d;
            return null;
        }

        void RecalcLayoutAndBounds(bool reposition)
        {
            var sel = FindSelected();
            if (sel == null) selectedKey = null;

            int newH;
            if (sel != null)
            {
                newH = DetailHeight;
                rowRects.Clear();
            }
            else
            {
                int count = Math.Max(1, rows.Count);
                newH = HeaderH + count * RowH + (count - 1) * RowGap + 8 + FooterH;
                rowRects.Clear();
                for (int i = 0; i < rows.Count; i++)
                    rowRects.Add(new Rectangle(12, HeaderH + i * (RowH + RowGap), CardWidth - 24, RowH));
            }

            refreshBtnRect = new Rectangle(CardWidth - 40, 8, 28, 28);
            backBtnRect = new Rectangle(12, 8, 96, 28);

            if (Height != newH) Height = newH;

            if (reposition && !anchorRect.IsEmpty)
            {
                var center = new Point(anchorRect.Left + anchorRect.Width / 2, anchorRect.Top + anchorRect.Height / 2);
                var scr = Screen.FromPoint(center);
                var wa = scr.WorkingArea;
                int x = Math.Max(wa.Left + 8, Math.Min(center.X - Width / 2, wa.Right - Width - 8));
                int y = wa.Bottom - Height - 10;
                if (anchorRect.Top < scr.Bounds.Top + scr.Bounds.Height / 2) y = wa.Top + 10;
                Location = new Point(x, y);
            }
            Invalidate();
        }

        public void UpdateRows(List<DeviceState> devices)
        {
            rows.Clear();
            foreach (var d in devices) if (d.Active && d.Enabled) rows.Add(d);
            if (rows.Count == 0)
                foreach (var d in devices) if (d.Active) rows.Add(d);
            RecalcLayoutAndBounds(Visible);
        }

        public void ShowAbove(Rectangle anchor, List<DeviceState> devices, string focusDeviceKey)
        {
            anchorRect = anchor;
            selectedKey = focusDeviceKey;
            hoverRow = -1; hoverRefresh = false; hoverBack = false;
            UpdateRows(devices);
            RecalcLayoutAndBounds(true);
            Show();
            Activate();
        }

        void OnCardMouseMove(object sender, MouseEventArgs e)
        {
            int newRow = -1;
            bool newRef = refreshBtnRect.Contains(e.Location);
            bool newBack = selectedKey != null && backBtnRect.Contains(e.Location);

            if (selectedKey == null)
            {
                for (int i = 0; i < rowRects.Count; i++)
                    if (rowRects[i].Contains(e.Location)) { newRow = i; break; }
            }

            if (newRow != hoverRow || newRef != hoverRefresh || newBack != hoverBack)
            {
                hoverRow = newRow;
                hoverRefresh = newRef;
                hoverBack = newBack;
                Cursor = (newRow >= 0 || newRef || newBack) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        void OnCardMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (refreshBtnRect.Contains(e.Location))
            {
                var h = RefreshRequested;
                if (h != null) h(this, EventArgs.Empty);
                return;
            }
            if (selectedKey != null && backBtnRect.Contains(e.Location))
            {
                selectedKey = null;
                hoverBack = false;
                RecalcLayoutAndBounds(true);
                return;
            }
            if (selectedKey == null)
            {
                for (int i = 0; i < rowRects.Count; i++)
                {
                    if (rowRects[i].Contains(e.Location))
                    {
                        selectedKey = rows[i].Key;
                        hoverRow = -1;
                        RecalcLayoutAndBounds(true);
                        return;
                    }
                }
            }
        }

        static Color FluentAccent(int pct, bool chg, bool slp)
        {
            if (pct < 0 || slp) return Color.FromArgb(135, 135, 135);
            if (chg) return ColAccentBlue;
            if (pct <= 15) return Color.FromArgb(255, 107, 107);
            if (pct <= 25) return Color.FromArgb(252, 185, 45);
            return ColAccentGreen;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(ColBg);

            // Przycisk odswiezania w prawym gornym rogu
            if (hoverRefresh)
            {
                using (var p = GlyphRenderer.RoundRect(refreshBtnRect, 6))
                using (var b = new SolidBrush(ColCardHover))
                    g.FillPath(b, p);
            }
            using (var fRef = new Font("Segoe UI Symbol", 11f, FontStyle.Regular))
                TextRenderer.DrawText(g, "↻", fRef, refreshBtnRect, hoverRefresh ? ColText : ColMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            var sel = FindSelected();
            if (sel != null)
                PaintDetailView(g, sel);
            else
                PaintListView(g);
        }

        void PaintListView(Graphics g)
        {
            using (var fHead = new Font("Segoe UI Semibold", 10.5f))
                TextRenderer.DrawText(g, "Bateria urządzeń", fHead, new Rectangle(16, 11, CardWidth - 64, 24), ColText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            if (rows.Count == 0)
            {
                using (var fEmpty = new Font("Segoe UI", 9.5f))
                    TextRenderer.DrawText(g, "Brak wykrytych urządzeń", fEmpty, new Rectangle(16, HeaderH, CardWidth - 32, RowH), ColMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            using (var fName = new Font("Segoe UI Semibold", 9.8f))
            using (var fMeta = new Font("Segoe UI", 8.4f))
            using (var fPct = new Font("Segoe UI Semibold", 12f))
            using (var fTime = new Font("Segoe UI", 8.0f))
            using (var fChev = new Font("Segoe UI", 12f))
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    var d = rows[i];
                    var rc = rowRects[i];
                    bool isHover = i == hoverRow;

                    using (var cardPath = GlyphRenderer.RoundRect(rc, 8))
                    using (var fill = new SolidBrush(isHover ? ColCardHover : ColCard))
                    using (var pen = new Pen(isHover ? Color.FromArgb(82, 82, 82) : ColCardBorder, 1f))
                    {
                        g.FillPath(fill, cardPath);
                        g.DrawPath(pen, cardPath);
                    }

                    int pct; bool chg, slp; string mode, sub;
                    d.GetCardTexts(out pct, out chg, out slp, out mode, out sub);
                    var est = BatteryHistory.Estimate(d);
                    Color acc = FluentAccent(pct, chg, slp);

                    // Pierscien z symbolem urzadzenia po lewej
                    int rSz = 42;
                    int rx = rc.Left + 12;
                    int ry = rc.Top + (rc.Height - rSz) / 2;
                    var ringRc = new RectangleF(rx, ry, rSz, rSz);
                    using (var tp = new Pen(Color.FromArgb(66, 255, 255, 255), 3.4f))
                        g.DrawEllipse(tp, ringRc);
                    if (pct > 0)
                    {
                        using (var ap = new Pen(acc, 3.4f))
                        {
                            ap.StartCap = LineCap.Round;
                            ap.EndCap = LineCap.Round;
                            g.DrawArc(ap, ringRc, -90f, Math.Max(6f, pct * 3.6f));
                        }
                    }
                    Color iconCol = (pct < 0 || slp) ? Color.FromArgb(145, 240, 240, 240) : Color.FromArgb(240, 240, 240);
                    GlyphRenderer.DrawDeviceSymbol(g, d.Kind, rx + 5, ry + 5, rSz - 10, iconCol, pct < 0);

                    // Prawa kolumna: procent + szacowany czas + strzalka
                    int rightColW = 64;
                    int chevW = 14;
                    int rightX = rc.Right - chevW - rightColW - 4;

                    string pctStr = pct >= 0 ? (pct + "%") : "--";
                    TextRenderer.DrawText(g, pctStr, fPct, new Rectangle(rightX, rc.Top + 12, rightColW, 24),
                        pct < 0 || slp ? ColMuted : ColText,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

                    string shortT = slp ? "uśpione" : est.ShortTime;
                    Color timeCol = chg ? ColAccentBlue : (pct >= 0 && pct <= 20 && !slp ? acc : ColMuted);
                    TextRenderer.DrawText(g, shortT, fTime, new Rectangle(rightX, rc.Top + 37, rightColW, 18), timeCol,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

                    TextRenderer.DrawText(g, "›", fChev, new Rectangle(rc.Right - chevW - 4, rc.Top, chevW, rc.Height),
                        isHover ? ColText : ColSubtle,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

                    // Srodkowa kolumna: nazwa + opis
                    int tx = rx + rSz + 12;
                    int tw = Math.Max(60, rightX - tx - 6);
                    TextRenderer.DrawText(g, d.Name, fName, new Rectangle(tx, rc.Top + 12, tw, 22), ColText,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

                    string line2;
                    if (slp) line2 = string.Format("Uśpione • ost. {0:HH:mm}", d.LastGoodAt);
                    else if (d.LastGood != null && (d.LastGood.Dpi > 0 || d.LastGood.PollingHz > 0))
                        line2 = string.Format("{0} • {1} DPI • {2} Hz", d.LastGood.Mode == "USB" ? "USB" : "2.4 GHz", d.LastGood.Dpi, d.LastGood.PollingHz);
                    else
                        line2 = mode;

                    TextRenderer.DrawText(g, line2, fMeta, new Rectangle(tx, rc.Top + 36, tw, 18),
                        chg ? ColAccentBlue : ColMuted,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
            }

            // Stopka
            using (var fFoot = new Font("Segoe UI", 8.0f))
                TextRenderer.DrawText(g, "Kliknij urządzenie, aby zobaczyć zużycie i czas pracy", fFoot,
                    new Rectangle(12, Height - FooterH, CardWidth - 24, FooterH - 4), ColSubtle,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        void PaintDetailView(Graphics g, DeviceState d)
        {
            // Przycisk "<- Wszystkie"
            if (hoverBack)
            {
                using (var bp = GlyphRenderer.RoundRect(backBtnRect, 6))
                using (var bb = new SolidBrush(ColCardHover))
                    g.FillPath(bb, bp);
            }
            using (var fBack = new Font("Segoe UI Semibold", 9.2f))
                TextRenderer.DrawText(g, "←  Wszystkie", fBack, backBtnRect, hoverBack ? ColText : ColMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.LeftAndRightPadding);

            int pct; bool chg, slp; string mode, sub;
            d.GetCardTexts(out pct, out chg, out slp, out mode, out sub);
            var est = BatteryHistory.Estimate(d);
            Color acc = FluentAccent(pct, chg, slp);

            // 1) Karta glowna (Hero)
            var heroRc = new Rectangle(12, HeaderH, CardWidth - 24, 108);
            using (var hp = GlyphRenderer.RoundRect(heroRc, 8))
            using (var hb = new SolidBrush(ColCard))
            using (var hpen = new Pen(ColCardBorder, 1f))
            {
                g.FillPath(hb, hp);
                g.DrawPath(hpen, hp);
            }

            int rSz = 72;
            int rx = heroRc.Left + 16;
            int ry = heroRc.Top + (heroRc.Height - rSz) / 2;
            var ringRc = new RectangleF(rx, ry, rSz, rSz);
            using (var tp = new Pen(Color.FromArgb(66, 255, 255, 255), 5.5f))
                g.DrawEllipse(tp, ringRc);
            if (pct > 0)
            {
                using (var ap = new Pen(acc, 5.5f))
                {
                    ap.StartCap = LineCap.Round;
                    ap.EndCap = LineCap.Round;
                    g.DrawArc(ap, ringRc, -90f, Math.Max(6f, pct * 3.6f));
                }
            }
            using (var fBigPct = new Font("Segoe UI Semibold", 15.5f))
                TextRenderer.DrawText(g, pct >= 0 ? (pct + "%") : "--", fBigPct,
                    new Rectangle(rx - 4, ry, rSz + 8, rSz), ColText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            int tx = rx + rSz + 16;
            int tw = heroRc.Right - tx - 12;
            using (var fTitle = new Font("Segoe UI Semibold", 10.5f))
            using (var fTimeVal = new Font("Segoe UI Semibold", 12.5f))
            using (var fSmall = new Font("Segoe UI", 8.3f))
            {
                TextRenderer.DrawText(g, d.Name, fTitle, new Rectangle(tx, heroRc.Top + 12, tw, 22), ColText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, mode, fSmall, new Rectangle(tx, heroRc.Top + 34, tw, 17), acc,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, slp ? "Uśpione" : est.FullTime, fTimeVal, new Rectangle(tx, heroRc.Top + 55, tw, 24), ColText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, est.RateText, fSmall, new Rectangle(tx, heroRc.Top + 80, tw, 17), ColMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }

            // 2) Rzad 3 kafelkow parametrow
            int tileY = heroRc.Bottom + 8;
            int tileH = 54;
            int gap = 8;
            int tileW = (CardWidth - 24 - gap * 2) / 3;

            string[] labels = new string[3];
            string[] values = new string[3];
            if (d.Kind == DeviceKind.Mouse && d.LastGood != null && (d.LastGood.Dpi > 0 || d.LastGood.PollingHz > 0))
            {
                labels[0] = "DPI";          values[0] = d.LastGood.Dpi > 0 ? d.LastGood.Dpi.ToString() : "—";
                labels[1] = "Odświeżanie";  values[1] = d.LastGood.PollingHz > 0 ? (d.LastGood.PollingHz + " Hz") : "—";
                labels[2] = "Napięcie";     values[2] = !string.IsNullOrEmpty(d.LastGood.Detail) ? d.LastGood.Detail : (d.LastGood.Mode ?? "—");
            }
            else
            {
                labels[0] = "Połączenie";
                values[0] = d.LastGood == null ? "—" : (d.LastGood.Mode == "USB" ? "USB" : d.LastGood.Mode == "Bluetooth" ? "Bluetooth" : "2.4 GHz");
                labels[1] = "Zasilanie";
                values[1] = chg ? "Ładowanie" : (slp ? "Uśpione" : "Bateria");
                labels[2] = !string.IsNullOrEmpty(d.LastGood != null ? d.LastGood.Detail : null) ? "Napięcie" : "Odczyt";
                values[2] = !string.IsNullOrEmpty(d.LastGood != null ? d.LastGood.Detail : null)
                    ? d.LastGood.Detail
                    : (d.LastGoodAt != DateTime.MinValue ? d.LastGoodAt.ToString("HH:mm") : "—");
            }

            using (var fLbl = new Font("Segoe UI", 7.8f))
            using (var fVal = new Font("Segoe UI Semibold", 10f))
            {
                for (int i = 0; i < 3; i++)
                {
                    int x = 12 + i * (tileW + gap);
                    int w = (i == 2) ? (CardWidth - 12 - x) : tileW;
                    var trc = new Rectangle(x, tileY, w, tileH);
                    using (var tp = GlyphRenderer.RoundRect(trc, 8))
                    using (var tb = new SolidBrush(ColCard))
                    using (var tpen = new Pen(ColCardBorder, 1f))
                    {
                        g.FillPath(tb, tp);
                        g.DrawPath(tpen, tp);
                    }
                    TextRenderer.DrawText(g, labels[i], fLbl, new Rectangle(x + 8, tileY + 7, w - 16, 16), ColMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    TextRenderer.DrawText(g, values[i], fVal, new Rectangle(x + 6, tileY + 25, w - 12, 22), ColText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
            }

            // 3) Karta wykresu historii baterii
            int chartY = tileY + tileH + 8;
            var chartCard = new Rectangle(12, chartY, CardWidth - 24, Height - chartY - 12);
            using (var cp = GlyphRenderer.RoundRect(chartCard, 8))
            using (var cb = new SolidBrush(ColCard))
            using (var cpen = new Pen(ColCardBorder, 1f))
            {
                g.FillPath(cb, cp);
                g.DrawPath(cpen, cp);
            }

            var samples = BatteryHistory.GetSamples(d.Key);
            string rangeLbl = "bieżąca sesja";
            if (samples.Count >= 2)
            {
                double spanMin = (samples[samples.Count - 1].Utc - samples[0].Utc).TotalMinutes;
                if (spanMin >= 120) rangeLbl = string.Format("ostatnie {0:0} godz.", spanMin / 60.0);
                else if (spanMin >= 2) rangeLbl = string.Format("ostatnie {0:0} min", spanMin);
            }

            using (var fChTitle = new Font("Segoe UI Semibold", 8.6f))
            using (var fChSub = new Font("Segoe UI", 7.8f))
            {
                TextRenderer.DrawText(g, "Historia poziomu baterii", fChTitle,
                    new Rectangle(chartCard.Left + 12, chartCard.Top + 8, 170, 18), ColText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, rangeLbl, fChSub,
                    new Rectangle(chartCard.Right - 130, chartCard.Top + 8, 118, 18), ColSubtle, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }

            var plot = new Rectangle(chartCard.Left + 36, chartCard.Top + 36, chartCard.Width - 50, chartCard.Height - 48);
            // Linie siatki 100%, 50%, 0%
            using (var gridPen = new Pen(Color.FromArgb(56, 56, 56), 1f))
            using (var fAxis = new Font("Segoe UI", 7.2f))
            {
                int[] levels = { 100, 50, 0 };
                foreach (int lv in levels)
                {
                    int gy = plot.Bottom - (int)Math.Round(plot.Height * (lv / 100.0));
                    g.DrawLine(gridPen, plot.Left, gy, plot.Right, gy);
                    TextRenderer.DrawText(g, lv + "%", fAxis, new Rectangle(chartCard.Left + 2, gy - 8, 30, 16), ColSubtle,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                }
            }

            if (samples.Count >= 2)
            {
                DateTime t0 = samples[0].Utc;
                double totalSec = Math.Max(1.0, (samples[samples.Count - 1].Utc - t0).TotalSeconds);
                var pts = new List<PointF>();
                foreach (var s in samples)
                {
                    float px = plot.Left + (float)((s.Utc - t0).TotalSeconds / totalSec) * plot.Width;
                    float py = plot.Bottom - (float)(s.Percent / 100.0) * plot.Height;
                    pts.Add(new PointF(px, py));
                }

                // Gradient pod linia wykresu
                using (var areaPath = new GraphicsPath())
                {
                    areaPath.AddLines(pts.ToArray());
                    areaPath.AddLine(pts[pts.Count - 1].X, plot.Bottom, pts[0].X, plot.Bottom);
                    areaPath.CloseFigure();
                    using (var lgb = new LinearGradientBrush(plot, Color.FromArgb(95, acc), Color.FromArgb(5, acc), LinearGradientMode.Vertical))
                        g.FillPath(lgb, areaPath);
                }

                using (var linePen = new Pen(acc, 2.2f))
                {
                    linePen.LineJoin = LineJoin.Round;
                    g.DrawLines(linePen, pts.ToArray());
                }

                var lastPt = pts[pts.Count - 1];
                using (var dotB = new SolidBrush(acc))
                using (var dotRing = new Pen(ColCard, 2f))
                {
                    g.FillEllipse(dotB, lastPt.X - 4, lastPt.Y - 4, 8, 8);
                    g.DrawEllipse(dotRing, lastPt.X - 4, lastPt.Y - 4, 8, 8);
                }
            }
            else if (pct >= 0)
            {
                // Jeden punkt — narysuj pozioma linie biezacego poziomu
                float py = plot.Bottom - (float)(pct / 100.0) * plot.Height;
                using (var lp = new Pen(Color.FromArgb(140, acc), 1.8f))
                {
                    lp.DashStyle = DashStyle.Dash;
                    g.DrawLine(lp, plot.Left, py, plot.Right, py);
                }
                using (var dotB = new SolidBrush(acc))
                    g.FillEllipse(dotB, plot.Right - 4, py - 4, 8, 8);
            }
        }
    }

    internal sealed class TrayApp : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "TaskbarBatteryMonitor";
        const string AppKey = @"Software\TaskbarBatteryMonitor";
        const int PollMs = 10000;

        readonly NotifyIcon tray = new NotifyIcon();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer burstTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer hoverTimer = new System.Windows.Forms.Timer();

        readonly List<DeviceState> devices = new List<DeviceState>();
        readonly Dictionary<string, DeviceState> deviceMap = new Dictionary<string, DeviceState>(StringComparer.OrdinalIgnoreCase);

        readonly PopupCard popup = new PopupCard();
        readonly HoverTooltip hoverTip = new HoverTooltip();
        readonly List<TaskbarRingWindow> ringWindows = new List<TaskbarRingWindow>();
        readonly SynchronizationContext ui;

        Icon currentTrayIcon;
        IconStyle style;
        string selectedMonitor;
        bool showTrayIcon;
        TaskbarRingWindow hoveredWin;
        DateTime lastHoverRefresh = DateTime.MinValue;
        string lastLayoutSignature = "";

        int busy;
        int pendingRefresh;
        int burstStage;

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        public TrayApp()
        {
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            style = LoadStyle();
            selectedMonitor = LoadSelectedMonitor();
            showTrayIcon = LoadShowTray();

            menu.Opening += delegate { BuildContextMenu(); };

            tray.ContextMenuStrip = menu;
            tray.Text = "Baterie urządzeń: sprawdzam...";
            UpdateTrayIconBitmap();
            tray.Visible = showTrayIcon;
            tray.MouseClick += delegate (object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    var cur = Cursor.Position;
                    popup.ShowAbove(new Rectangle(cur.X - 16, cur.Y - 16, 32, 32), devices, null);
                    Refresh();
                }
            };

            IntPtr _ = popup.Handle;
            popup.DeviceChanged += delegate { ScheduleReconnectBurst(); };
            popup.TaskbarRecreated += delegate { ui.Post(delegate { RebuildTaskbarWindows(); }, null); };
            popup.RefreshRequested += delegate { Refresh(); };
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            hoverTimer.Interval = 400;
            hoverTimer.Tick += delegate
            {
                hoverTimer.Stop();
                if (hoveredWin != null && !popup.Visible && !menu.Visible)
                {
                    DeviceState st;
                    if (deviceMap.TryGetValue(hoveredWin.DeviceKey, out st))
                        hoverTip.ShowAbove(hoveredWin.GetScreenRect(), st.TipText);
                }
            };

            burstTimer.Tick += OnBurstTick;

            timer.Interval = PollMs;
            timer.Tick += delegate
            {
                EnsureTaskbarWindowsAlive();
                Refresh();
            };
            timer.Start();
            Refresh();
        }

        void BuildContextMenu()
        {
            menu.Items.Clear();

            int activeShown = 0;
            foreach (var d in devices)
            {
                if (!d.Active) continue;
                menu.Items.Add(new ToolStripMenuItem(d.TipText.Replace("\n", " | ")) { Enabled = false });
                activeShown++;
            }
            if (activeShown == 0)
                menu.Items.Add(new ToolStripMenuItem("Brak wykrytych urządzeń") { Enabled = false });

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Odśwież teraz", null, delegate { Refresh(); });

            var monitorMenu = new ToolStripMenuItem("Monitor (pasek zadań)");
            var screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                var scr = screens[i];
                string dev = scr.DeviceName;
                var item = new ToolStripMenuItem(TaskbarHelper.DescribeScreen(scr, i + 1), null, delegate { SelectMonitor(dev); });
                item.Checked = string.Equals(selectedMonitor, dev, StringComparison.OrdinalIgnoreCase);
                monitorMenu.DropDownItems.Add(item);
            }
            monitorMenu.DropDownItems.Add(new ToolStripSeparator());
            var allItem = new ToolStripMenuItem("Wszystkie monitory", null, delegate { SelectMonitor("ALL"); });
            allItem.Checked = string.Equals(selectedMonitor, "ALL", StringComparison.OrdinalIgnoreCase);
            monitorMenu.DropDownItems.Add(allItem);
            monitorMenu.DropDownItems.Add(new ToolStripSeparator());
            monitorMenu.DropDownItems.Add("Resetuj pozycje na pasku", null, delegate { ResetOffsets(); });
            monitorMenu.DropDownItems.Add(new ToolStripMenuItem("Wskazówka: przeciągnij ikonę myszką wzdłuż paska") { Enabled = false });
            menu.Items.Add(monitorMenu);

            var devMenu = new ToolStripMenuItem("Urządzenia na pasku");
            foreach (var d in devices)
            {
                if (!d.Active) continue;
                var dev = d;
                var item = new ToolStripMenuItem(dev.Name, null, delegate { ToggleDevice(dev); });
                item.Checked = dev.Enabled;
                devMenu.DropDownItems.Add(item);
            }
            if (devMenu.DropDownItems.Count == 0)
                devMenu.DropDownItems.Add(new ToolStripMenuItem("(brak)") { Enabled = false });
            menu.Items.Add(devMenu);

            menu.Items.Add(new ToolStripSeparator());
            var stDev = new ToolStripMenuItem("Ikona: pierścień + symbol urządzenia", null, delegate { SetStyle(IconStyle.RingDevice); });
            stDev.Checked = style == IconStyle.RingDevice;
            var stPct = new ToolStripMenuItem("Ikona: pierścień + procent", null, delegate { SetStyle(IconStyle.RingPercent); });
            stPct.Checked = style == IconStyle.RingPercent;
            menu.Items.Add(stDev);
            menu.Items.Add(stPct);

            var trItem = new ToolStripMenuItem("Pokaż też ikonę w zasobniku (tray)", null, delegate { ToggleShowTray(); });
            trItem.Checked = showTrayIcon;
            menu.Items.Add(trItem);

            menu.Items.Add(new ToolStripSeparator());
            var autoItem = new ToolStripMenuItem("Uruchamiaj razem z Windows", null, delegate { ToggleAutostart(); });
            autoItem.Checked = IsAutostart();
            menu.Items.Add(autoItem);

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Zamknij", null, delegate { ExitThread(); });
        }

        void ToggleDevice(DeviceState dev)
        {
            int visibleCount = 0;
            foreach (var d in devices) if (d.Active && d.Enabled) visibleCount++;
            if (dev.Enabled && visibleCount <= 1 && !showTrayIcon) return;

            dev.Enabled = !dev.Enabled;
            SaveDeviceEnabled(dev.Key, dev.Enabled);
            RebuildTaskbarWindows();
        }

        void SelectMonitor(string dev)
        {
            selectedMonitor = dev;
            SaveSelectedMonitor(dev);
            RebuildTaskbarWindows();
        }

        void ResetOffsets()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
                    foreach (var name in k.GetValueNames())
                        if (name.StartsWith("Offset_", StringComparison.OrdinalIgnoreCase))
                            k.DeleteValue(name, false);
            }
            catch { }
            RebuildTaskbarWindows();
        }

        string ComputeLayoutSignature()
        {
            var sb = new StringBuilder();
            sb.Append(selectedMonitor).Append('|');
            foreach (var d in devices)
                if (d.Active && d.Enabled)
                    sb.Append(d.Key).Append(':').Append((int)d.Kind).Append(',');
            return sb.ToString();
        }

        void RebuildTaskbarWindows()
        {
            hoverTip.HideTip();
            hoveredWin = null;
            foreach (var w in ringWindows) w.Dispose();
            ringWindows.Clear();

            lastLayoutSignature = ComputeLayoutSignature();
            var targets = TaskbarHelper.FindTaskbars();
            if (targets.Count == 0)
            {
                tray.Visible = true;
                return;
            }

            var chosen = new List<TaskbarHelper.TaskbarTarget>();
            if (string.Equals(selectedMonitor, "ALL", StringComparison.OrdinalIgnoreCase))
            {
                chosen.AddRange(targets);
            }
            else
            {
                foreach (var t in targets)
                    if (string.Equals(t.Screen.DeviceName, selectedMonitor, StringComparison.OrdinalIgnoreCase))
                        chosen.Add(t);
                if (chosen.Count == 0)
                {
                    foreach (var t in targets) if (t.Screen.Primary) { chosen.Add(t); break; }
                    if (chosen.Count == 0) chosen.Add(targets[0]);
                }
            }

            foreach (var t in chosen)
            {
                int slot = 0;
                foreach (var d in devices)
                {
                    if (!d.Active || !d.Enabled) continue;
                    try
                    {
                        int defaultOff = t.DefaultRightOffset + slot * 38;
                        int off = LoadOffset(d.Key, t.Screen.DeviceName, defaultOff);
                        var win = new TaskbarRingWindow(d.Key, d.Kind, t, off);
                        win.LeftClicked += OnRingLeftClick;
                        win.RightClicked += OnRingRightClick;
                        win.HoverChanged += OnRingHoverChanged;
                        string kCopy = d.Key;
                        win.OffsetCommitted += delegate (TaskbarRingWindow w, int newOff) { SaveOffset(kCopy, w.MonitorName, newOff); };
                        ringWindows.Add(win);
                        slot++;
                    }
                    catch { }
                }
            }

            tray.Visible = showTrayIcon || ringWindows.Count == 0;
            RedrawAllIcons();
        }

        void EnsureTaskbarWindowsAlive()
        {
            if (ringWindows.Count == 0)
            {
                if (devices.Count > 0) RebuildTaskbarWindows();
                return;
            }
            foreach (var w in ringWindows)
            {
                if (!TaskbarHelper.IsWindow(w.TaskbarHwnd) || !TaskbarHelper.IsWindow(w.Handle))
                {
                    RebuildTaskbarWindows();
                    return;
                }
                w.BringToTop();
            }
        }

        void OnRingLeftClick(TaskbarRingWindow win)
        {
            hoverTip.HideTip();
            // Klikniecie konkretnej ikony (np. myszki) od razu otwiera jej szczegoly (z przyciskiem "<- Wszystkie")
            popup.ShowAbove(win.GetScreenRect(), devices, win.DeviceKey);
            Refresh();
        }

        void OnRingRightClick(TaskbarRingWindow win, Point pt)
        {
            hoverTip.HideTip();
            if (popup.Visible) popup.Hide();
            SetForegroundWindow(popup.Handle);
            menu.Show(pt);
        }

        void OnRingHoverChanged(TaskbarRingWindow win, bool entering)
        {
            hoverTimer.Stop();
            if (entering)
            {
                hoveredWin = win;
                hoverTimer.Start();
                if (win.Kind == DeviceKind.Mouse && (DateTime.Now - lastHoverRefresh).TotalSeconds >= 2)
                {
                    lastHoverRefresh = DateTime.Now;
                    Refresh();
                }
            }
            else
            {
                if (hoveredWin == win) hoveredWin = null;
                hoverTip.HideTip();
            }
        }

        void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            ui.Post(delegate { RebuildTaskbarWindows(); }, null);
        }

        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
                ui.Post(delegate { RebuildTaskbarWindows(); ScheduleReconnectBurst(); }, null);
        }

        void ScheduleReconnectBurst()
        {
            burstStage = 0;
            burstTimer.Stop();
            burstTimer.Interval = 700;
            burstTimer.Start();
        }

        void OnBurstTick(object sender, EventArgs e)
        {
            burstTimer.Stop();
            Refresh();
            burstStage++;
            if (burstStage == 1) { burstTimer.Interval = 1500; burstTimer.Start(); }
            else if (burstStage == 2) { burstTimer.Interval = 2500; burstTimer.Start(); }
        }

        void Refresh()
        {
            if (Interlocked.Exchange(ref busy, 1) == 1)
            {
                Interlocked.Exchange(ref pendingRefresh, 1);
                return;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<DiscoveredReading> scanned = null;
                try { scanned = DeviceScanner.ScanAll(); } catch { scanned = new List<DiscoveredReading>(); }
                ui.Post(delegate
                {
                    ApplyScan(scanned);
                    Interlocked.Exchange(ref busy, 0);
                    if (Interlocked.Exchange(ref pendingRefresh, 0) == 1) Refresh();
                }, null);
            });
        }

        void ApplyScan(List<DiscoveredReading> scanned)
        {
            var seenNow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var r in scanned)
            {
                seenNow.Add(r.Key);
                DeviceState d;
                if (!deviceMap.TryGetValue(r.Key, out d))
                {
                    d = new DeviceState(r.Key, r.Name, r.Kind);
                    d.Enabled = LoadDeviceEnabled(r.Key, true);
                    deviceMap[r.Key] = d;
                    devices.Add(d);
                }
                else
                {
                    d.Name = r.Name;
                    d.Kind = r.Kind;
                }
                d.Active = true;

                if (r.PresentOnly || r.Percent < 0)
                {
                    d.HasLiveData = false;
                    if (d.LastGood != null && (DateTime.Now - d.LastGoodAt).TotalMinutes < 60)
                    {
                        d.IsSleeping = true;
                        string baseTip = string.Format("{0}: {1}% (uśpione, ost. {2:HH:mm})", d.Name, d.LastGood.Percent, d.LastGoodAt);
                        string extra = FormatDpiHz(d.LastGood);
                        d.TipText = string.IsNullOrEmpty(extra) ? baseTip : (baseTip + "\n" + extra);
                    }
                    else
                    {
                        d.IsSleeping = false;
                        d.TipText = d.Name + ": wyłączone / brak odpowiedzi";
                    }
                }
                else
                {
                    d.LastGood = r;
                    d.LastGoodAt = DateTime.Now;
                    d.HasLiveData = true;
                    d.IsSleeping = false;
                    BatteryHistory.Record(d.Key, r.Percent, r.Charging);
                    string baseTip = string.Format("{0}: {1}%{2} ({3})", d.Name, r.Percent, r.Charging ? " - ładowanie" : "", r.Mode);
                    string extra = FormatDpiHz(r);
                    d.TipText = string.IsNullOrEmpty(extra) ? baseTip : (baseTip + "\n" + extra);

                    if (d.Enabled)
                    {
                        if (r.Charging || r.Percent > d.LastWarned + 5) d.LastWarned = 101;
                        else if (!r.Charging)
                        {
                            int[] levels = { 20, 10, 5 };
                            foreach (int lvl in levels)
                            {
                                if (r.Percent <= lvl && d.LastWarned > lvl)
                                {
                                    ShowLowBatteryWarning(d.Name, r.Percent);
                                    d.LastWarned = lvl;
                                    break;
                                }
                            }
                        }
                    }
                }
            }

            // Urzadzenia nieobecne w tym skanie (np. uspiona myszka Logitech albo odlaczone BT)
            foreach (var d in devices)
            {
                if (seenNow.Contains(d.Key)) continue;
                d.HasLiveData = false;
                if (d.LastGood != null && d.LastGood.Mode != "Bluetooth" && (DateTime.Now - d.LastGoodAt).TotalMinutes < 30)
                {
                    // Krotka pamiec na uspione urzadzenie 2.4G
                    d.IsSleeping = true;
                    d.Active = true;
                    string baseTip = string.Format("{0}: {1}% (uśpione, ost. {2:HH:mm})", d.Name, d.LastGood.Percent, d.LastGoodAt);
                    string extra = FormatDpiHz(d.LastGood);
                    d.TipText = string.IsNullOrEmpty(extra) ? baseTip : (baseTip + "\n" + extra);
                }
                else
                {
                    d.IsSleeping = false;
                    d.Active = false;
                }
            }

            devices.Sort(delegate (DeviceState a, DeviceState b)
            {
                int c = a.Kind.CompareTo(b.Kind);
                return c != 0 ? c : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            });

            if (ComputeLayoutSignature() != lastLayoutSignature)
                RebuildTaskbarWindows();
            else
                RedrawAllIcons();

            var tipParts = new List<string>();
            foreach (var d in devices)
            {
                if (!d.Active) continue;
                int pct; bool chg, slp;
                d.GetDisplayState(out pct, out chg, out slp);
                tipParts.Add(string.Format("{0}: {1}", d.Name.Split(' ')[0], pct >= 0 ? (pct + "%" + (chg ? "+" : "")) : "--"));
            }
            string combined = tipParts.Count > 0 ? string.Join(" | ", tipParts.ToArray()) : "Brak wykrytych urządzeń";
            tray.Text = combined.Length > 63 ? combined.Substring(0, 63) : combined;

            if (popup.Visible) popup.UpdateRows(devices);
            if (hoverTip.Visible && hoveredWin != null)
            {
                DeviceState st;
                if (deviceMap.TryGetValue(hoveredWin.DeviceKey, out st))
                    hoverTip.ShowAbove(hoveredWin.GetScreenRect(), st.TipText);
            }
        }

        static string FormatDpiHz(DiscoveredReading r)
        {
            if (r == null || (r.Dpi <= 0 && r.PollingHz <= 0)) return "";
            if (r.Dpi > 0 && r.PollingHz > 0) return string.Format("{0} DPI • {1} Hz", r.Dpi, r.PollingHz);
            if (r.Dpi > 0) return r.Dpi + " DPI";
            return r.PollingHz + " Hz";
        }

        void ShowLowBatteryWarning(string devName, int pct)
        {
            bool wasVisible = tray.Visible;
            if (!wasVisible) tray.Visible = true;
            tray.ShowBalloonTip(5000, devName + " - niski poziom baterii",
                string.Format("Zostało {0}%. Podłącz ładowanie.", pct), ToolTipIcon.Warning);
            if (!wasVisible)
            {
                var hideTimer = new System.Windows.Forms.Timer { Interval = 6000 };
                hideTimer.Tick += delegate
                {
                    hideTimer.Stop();
                    hideTimer.Dispose();
                    if (!showTrayIcon && ringWindows.Count > 0) tray.Visible = false;
                };
                hideTimer.Start();
            }
        }

        void RedrawAllIcons()
        {
            bool light = IsLightTaskbar();
            foreach (var w in ringWindows)
            {
                DeviceState d;
                if (!deviceMap.TryGetValue(w.DeviceKey, out d)) continue;
                int pct; bool chg, slp;
                d.GetDisplayState(out pct, out chg, out slp);
                w.Render(pct, chg, slp, style, light);
            }
            UpdateTrayIconBitmap();
        }

        void UpdateTrayIconBitmap()
        {
            DeviceState first = null;
            foreach (var d in devices) if (d.Active) { first = d; break; }
            int pct = -1; bool chg = false, slp = true;
            DeviceKind kind = DeviceKind.Keyboard;
            if (first != null) { first.GetDisplayState(out pct, out chg, out slp); kind = first.Kind; }

            int sz = Math.Max(32, SystemInformation.SmallIconSize.Width * 2);
            using (var bmp = GlyphRenderer.RenderRingBitmap(sz, sz, sz - 2, kind, pct, chg, slp, style, IsLightTaskbar(), false, false))
            {
                IntPtr h = bmp.GetHicon();
                using (var tmp = Icon.FromHandle(h))
                {
                    var copy = (Icon)tmp.Clone();
                    DestroyIcon(h);
                    var old = currentTrayIcon;
                    currentTrayIcon = copy;
                    tray.Icon = copy;
                    if (old != null) old.Dispose();
                }
            }
        }

        void SetStyle(IconStyle newStyle)
        {
            style = newStyle;
            SaveStyle(newStyle);
            RedrawAllIcons();
        }

        void ToggleShowTray()
        {
            showTrayIcon = !showTrayIcon;
            SaveShowTray(showTrayIcon);
            tray.Visible = showTrayIcon || ringWindows.Count == 0;
        }

        static string SafeKey(string s)
        {
            return (s ?? "").Replace("\\", "_").Replace(".", "_").Replace(":", "_").Replace(" ", "_");
        }

        static IconStyle LoadStyle()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
                    if (k != null && k.GetValue("IconStyle") is int && (int)k.GetValue("IconStyle") == 1)
                        return IconStyle.RingPercent;
            }
            catch { }
            return IconStyle.RingDevice;
        }

        static void SaveStyle(IconStyle st)
        {
            try { using (var k = Registry.CurrentUser.CreateSubKey(AppKey)) k.SetValue("IconStyle", (int)st, RegistryValueKind.DWord); } catch { }
        }

        static string LoadSelectedMonitor()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
                {
                    var v = k != null ? k.GetValue("Monitor") as string : null;
                    if (!string.IsNullOrEmpty(v)) return v;
                }
            }
            catch { }
            return Screen.PrimaryScreen.DeviceName;
        }

        static void SaveSelectedMonitor(string dev)
        {
            try { using (var k = Registry.CurrentUser.CreateSubKey(AppKey)) k.SetValue("Monitor", dev ?? "", RegistryValueKind.String); } catch { }
        }

        static bool LoadShowTray()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
                    if (k != null && k.GetValue("ShowTray") is int)
                        return (int)k.GetValue("ShowTray") != 0;
            }
            catch { }
            return false;
        }

        static void SaveShowTray(bool v)
        {
            try { using (var k = Registry.CurrentUser.CreateSubKey(AppKey)) k.SetValue("ShowTray", v ? 1 : 0, RegistryValueKind.DWord); } catch { }
        }

        static bool LoadDeviceEnabled(string devKey, bool fallback)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
                    if (k != null && k.GetValue("En_" + SafeKey(devKey)) is int)
                        return (int)k.GetValue("En_" + SafeKey(devKey)) != 0;
            }
            catch { }
            return fallback;
        }

        static void SaveDeviceEnabled(string devKey, bool v)
        {
            try { using (var k = Registry.CurrentUser.CreateSubKey(AppKey)) k.SetValue("En_" + SafeKey(devKey), v ? 1 : 0, RegistryValueKind.DWord); } catch { }
        }

        static int LoadOffset(string devKey, string monitorDev, int fallback)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
                {
                    string name = "Offset_" + SafeKey(devKey) + "_" + SafeKey(monitorDev);
                    if (k != null && k.GetValue(name) is int) return (int)k.GetValue(name);
                }
            }
            catch { }
            return fallback;
        }

        static void SaveOffset(string devKey, string monitorDev, int off)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
                    k.SetValue("Offset_" + SafeKey(devKey) + "_" + SafeKey(monitorDev), off, RegistryValueKind.DWord);
            }
            catch { }
        }

        static bool IsLightTaskbar()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    if (k != null && k.GetValue("SystemUsesLightTheme") is int && (int)k.GetValue("SystemUsesLightTheme") == 1)
                        return true;
            }
            catch { }
            return false;
        }

        static bool IsAutostart()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && k.GetValue(RunName) != null;
        }

        void ToggleAutostart()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (IsAutostart()) k.DeleteValue(RunName, false);
                else k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
            }
        }

        protected override void ExitThreadCore()
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            timer.Stop();
            burstTimer.Stop();
            hoverTimer.Stop();
            hoverTip.Dispose();
            foreach (var w in ringWindows) w.Dispose();
            ringWindows.Clear();
            popup.Dispose();
            tray.Visible = false;
            tray.Dispose();
            if (currentTrayIcon != null) currentTrayIcon.Dispose();
            base.ExitThreadCore();
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--test")
            {
                var list = DeviceScanner.ScanAll();
                if (list.Count == 0) { Console.WriteLine("BRAK"); return; }
                foreach (var r in list)
                    Console.WriteLine(string.Format("[{0}] {1} ({2}) : {3} chg={4} mode={5} {6} {7} {8}",
                        r.Kind, r.Name, r.Key, r.Percent >= 0 ? (r.Percent + "%") : "present", r.Charging, r.Mode ?? "-",
                        r.Detail ?? "", r.Dpi > 0 ? (r.Dpi + "DPI") : "", r.PollingHz > 0 ? (r.PollingHz + "Hz") : "").Trim());
                return;
            }
            bool created;
            using (var m = new Mutex(true, "TaskbarBatteryMonitor_SingleInstance", out created))
            {
                if (!created) return;
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp());
            }
        }
    }
}
