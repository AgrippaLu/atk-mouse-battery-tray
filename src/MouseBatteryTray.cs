// ATK A9 Plus mouse battery monitor for the Windows notification area.
// Reads the battery level over HID (usage page 0xFF05, ATK BITMOUSE frames)
// from the 2.4 GHz dongle or from the mouse on its USB-C cable, no vendor software required.
//
// Build:
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /codepage:65001
//       /target:winexe /optimize+ /out:MouseBatteryTray.exe
//       /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll MouseBatteryTray.cs

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MouseBatteryTray
{
    internal static class Native
    {
        public const int GENERIC_READ = unchecked((int)0x80000000);
        public const int GENERIC_WRITE = 0x40000000;
        public const int FILE_SHARE_READ = 0x1;
        public const int FILE_SHARE_WRITE = 0x2;
        public const int OPEN_EXISTING = 3;
        public const int FILE_FLAG_OVERLAPPED = 0x40000000;
        public const int ERROR_IO_PENDING = 997;
        public const int DIGCF_PRESENT = 0x02;
        public const int DIGCF_DEVICEINTERFACE = 0x10;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int RegisterWindowMessage(string lpString);

        [StructLayout(LayoutKind.Sequential)]
        public struct Guid { public uint Data1; public ushort Data2; public ushort Data3; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public byte[] Data4; }

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID; public ushort ProductID; public ushort VersionNumber; }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage; public ushort UsagePage;
            public ushort InputReportByteLength; public ushort OutputReportByteLength; public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps; public ushort NumberInputValueCaps; public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps; public ushort NumberOutputValueCaps; public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps; public ushort NumberFeatureValueCaps; public ushort NumberFeatureDataIndices;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct OVERLAPPED { public IntPtr Internal; public IntPtr InternalHigh; public int Offset; public int OffsetHigh; public IntPtr hEvent; }

        public static readonly Guid GUID_DEVINTERFACE_HID =
            new Guid { Data1 = 0x4D1E55B2, Data2 = 0xF16F, Data3 = 0x11CF, Data4 = new byte[] { 0x88, 0xCB, 0x00, 0x11, 0x11, 0x00, 0x00, 0x30 } };

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, int memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData, int detailSize, out int requiredSize, IntPtr deviceInfoData);
        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetPreparsedData(IntPtr hFile, out IntPtr preparsedData);
        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_FreePreparsedData(IntPtr preparsedData);
        [DllImport("hid.dll", SetLastError = true)]
        public static extern int HidP_GetCaps(IntPtr preparsedData, ref HIDP_CAPS capabilities);
        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetAttributes(IntPtr hFile, ref HIDD_ATTRIBUTES attributes);
        [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool HidD_GetProductString(IntPtr hFile, byte[] buffer, int bufferLength);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFile(string fileName, int desiredAccess, int shareMode, IntPtr securityAttributes, int creationDisposition, int flagsAndAttributes, IntPtr templateFile);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(IntPtr hFile, byte[] buffer, int bytesToRead, out int bytesRead, ref OVERLAPPED overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(IntPtr hFile, byte[] buffer, int bytesToWrite, out int bytesWritten, ref OVERLAPPED overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(IntPtr hFile, ref OVERLAPPED overlapped, out int bytesTransferred, bool wait);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr CreateEvent(IntPtr securityAttributes, bool manualReset, bool initialState, IntPtr name);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ResetEvent(IntPtr hEvent);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern int WaitForSingleObject(IntPtr handle, int milliseconds);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelIo(IntPtr hFile);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);
    }

    /// <summary>One HID interface of the dongle, opened for overlapped read/write.</summary>
    internal sealed class HidInterface : IDisposable
    {
        private IntPtr _handle = new IntPtr(-1);
        private IntPtr _event;
        public string Path { get; private set; }
        public ushort VendorId { get; private set; }
        public ushort ProductId { get; private set; }
        public ushort UsagePage { get; private set; }
        public int InputLength { get; private set; }
        public int OutputLength { get; private set; }

        public static List<HidInterface> Enumerate(ushort vendorId)
        {
            var result = new List<HidInterface>();
            var guid = Native.GUID_DEVINTERFACE_HID;
            IntPtr set = Native.SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero,
                                                    Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1)) return result;
            try
            {
                var did = new Native.SP_DEVICE_INTERFACE_DATA();
                did.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA));
                for (int i = 0; Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref did); i++)
                {
                    int required;
                    Native.SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out required, IntPtr.Zero);
                    if (required <= 0) continue;
                    IntPtr buffer = Marshal.AllocHGlobal(required);
                    try
                    {
                        Marshal.WriteInt32(buffer, 0, IntPtr.Size == 8 ? 8 : 6);
                        if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref did, buffer, required, out required, IntPtr.Zero))
                            continue;
                        string path = Marshal.PtrToStringUni(new IntPtr(buffer.ToInt64() + 4));
                        if (string.IsNullOrEmpty(path)) continue;
                        var info = Describe(path);
                        if (info != null && info.VendorId == vendorId) result.Add(info);
                    }
                    finally { Marshal.FreeHGlobal(buffer); }
                }
            }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }
            return result;
        }

        private static HidInterface Describe(string path)
        {
            IntPtr h = Native.CreateFile(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                                         IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
            if (h == new IntPtr(-1)) return null;
            IntPtr preparsed = IntPtr.Zero;
            try
            {
                if (!Native.HidD_GetPreparsedData(h, out preparsed)) return null;
                var caps = new Native.HIDP_CAPS();
                if (Native.HidP_GetCaps(preparsed, ref caps) != 0x110000) return null;
                var attrs = new Native.HIDD_ATTRIBUTES();
                attrs.Size = Marshal.SizeOf(typeof(Native.HIDD_ATTRIBUTES));
                Native.HidD_GetAttributes(h, ref attrs);
                return new HidInterface
                {
                    Path = path,
                    VendorId = attrs.VendorID,
                    ProductId = attrs.ProductID,
                    UsagePage = caps.UsagePage,
                    InputLength = caps.InputReportByteLength,
                    OutputLength = caps.OutputReportByteLength,
                };
            }
            finally
            {
                if (preparsed != IntPtr.Zero) Native.HidD_FreePreparsedData(preparsed);
                Native.CloseHandle(h);
            }
        }

        public void Open()
        {
            _handle = Native.CreateFile(Path, Native.GENERIC_READ | Native.GENERIC_WRITE,
                                        Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero,
                                        Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (_handle == new IntPtr(-1)) throw new InvalidOperationException("cannot open " + Path);
            _event = Native.CreateEvent(IntPtr.Zero, true, false, IntPtr.Zero);
        }

        public void Write(byte[] data)
        {
            var ov = new Native.OVERLAPPED();
            ov.hEvent = _event;
            Native.ResetEvent(_event);
            int written;
            if (!Native.WriteFile(_handle, data, data.Length, out written, ref ov))
            {
                if (Marshal.GetLastWin32Error() != Native.ERROR_IO_PENDING)
                    throw new InvalidOperationException("WriteFile failed: " + Marshal.GetLastWin32Error());
                if (Native.WaitForSingleObject(_event, 500) != 0) { Native.CancelIo(_handle); return; }
                if (!Native.GetOverlappedResult(_handle, ref ov, out written, false))
                    throw new InvalidOperationException("write incomplete");
            }
        }

        /// <summary>Reads one input report; returns null on timeout.</summary>
        public byte[] Read(int timeoutMs)
        {
            var buffer = new byte[Math.Max(InputLength, 64)];
            var ov = new Native.OVERLAPPED();
            ov.hEvent = _event;
            Native.ResetEvent(_event);
            int read;
            if (!Native.ReadFile(_handle, buffer, buffer.Length, out read, ref ov))
            {
                if (Marshal.GetLastWin32Error() != Native.ERROR_IO_PENDING)
                    throw new InvalidOperationException("ReadFile failed: " + Marshal.GetLastWin32Error());
                if (Native.WaitForSingleObject(_event, timeoutMs) != 0) { Native.CancelIo(_handle); return null; }
                if (!Native.GetOverlappedResult(_handle, ref ov, out read, false)) return null;
            }
            if (read <= 0) return null;
            var result = new byte[read];
            Array.Copy(buffer, result, read);
            return result;
        }

        public void Dispose()
        {
            if (_event != IntPtr.Zero) { Native.CloseHandle(_event); _event = IntPtr.Zero; }
            if (_handle != new IntPtr(-1)) { Native.CloseHandle(_handle); _handle = new IntPtr(-1); }
        }
    }

    internal sealed class BatteryReading
    {
        public bool Connected;
        public bool Charging;
        public bool Wired;
        public int Percent;
        public int Millivolts;
        public string Detail = "";
        public static BatteryReading Offline() { return new BatteryReading { Connected = false, Percent = -1, Detail = "接收器未连接" }; }
    }

    internal static class BatteryReader
    {
        public const ushort AtkVendorId = 0x373B;
        public const ushort AtkUsagePage = 0xFF05;
        public const ushort DongleProductId = 0x1216;
        // 0x01 = mouse behind the 2.4G dongle; 0x00 = mouse on its USB-C cable.
        private static readonly byte[] Targets = new byte[] { 0x01, 0x00 };

        private static byte[] BuildRequest(byte target, byte command)
        {
            // Output report 08, 64 bytes: [08][checksum][72][02][00][target][cmd][01][00...]
            var request = new byte[] { 0x08, 0x00, 0x72, 0x02, 0x00, target, command, 0x01 };
            int sum = 0;
            for (int i = 2; i < request.Length; i++) sum += request[i];
            request[1] = (byte)(sum & 0xFF);
            return request;
        }

        private static byte[] Query(HidInterface device, byte target, byte command)
        {
            var report = new byte[device.OutputLength];
            byte[] request = BuildRequest(target, command);
            Array.Copy(request, report, Math.Min(request.Length, report.Length));
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try { device.Write(report); }
                catch { return null; }
                long deadline = Environment.TickCount + 700;
                while (Environment.TickCount < deadline)
                {
                    byte[] reply = device.Read(250);
                    if (reply == null) continue;
                    // valid reply: report id 0x08, marker 0x72, echo of the command, status not 0xFF
                    if (reply.Length <= 7 || reply[0] != 0x08 || reply[1] != 0x72 || reply[5] != command || reply[2] == 0xFF) continue;
                    return reply;
                }
                Thread.Sleep(60);
            }
            return null;
        }

        public static BatteryReading Read()
        {
            List<HidInterface> interfaces;
            try { interfaces = HidInterface.Enumerate(AtkVendorId); }
            catch (Exception ex) { return new BatteryReading { Connected = false, Percent = -1, Detail = "枚举设备失败：" + ex.Message }; }

            var candidates = new List<HidInterface>();
            foreach (var candidate in interfaces)
                if (candidate.UsagePage == AtkUsagePage && candidate.OutputLength >= 8 && candidate.InputLength >= 8)
                    candidates.Add(candidate);
            if (candidates.Count == 0) return BatteryReading.Offline();
            // Try a cabled mouse before the dongle so an idle receiver cannot answer first.
            candidates.Sort((a, b) => (a.ProductId == DongleProductId ? 1 : 0).CompareTo(b.ProductId == DongleProductId ? 1 : 0));

            bool hadDevice = false;
            string failure = "设备在，但没拿到电量回复（鼠标可能已休眠，晃一下即可）";
            foreach (var candidate in candidates)
            {
                using (candidate)
                {
                    hadDevice = true;
                    try { candidate.Open(); }
                    catch (Exception ex) { failure = "打不开设备：" + ex.Message; continue; }
                    bool wired = candidate.ProductId != DongleProductId;
                    foreach (byte target in Targets)
                    {
                        byte[] reply = Query(candidate, target, 0x07);
                        if (reply == null) continue;
                        int percent = reply[7];
                        if (percent < 0 || percent > 100) continue;
                        int millivolts = reply.Length > 9 ? (reply[8] | (reply[9] << 8)) : 0;
                        if (millivolts < 2000 || millivolts > 5000) millivolts = 0;
                        // While the mouse is asleep / radio-idle the dongle sometimes answers
                        // with a placeholder 0% and no voltage; that is not a real reading.
                        // (A real empty battery would still report a voltage, and we must not
                        // overwrite the last good percentage with this placeholder.)
                        if (percent == 0 && millivolts == 0) continue;
                        byte[] chargeReply = Query(candidate, target, 0x0F);
                        bool charging = chargeReply != null && chargeReply.Length > 7 && chargeReply[7] == 1;
                        if (wired) charging = true; // cabled mice charge; the vendor tool does the same
                        return new BatteryReading
                        {
                            Connected = true,
                            Charging = charging,
                            Wired = wired,
                            Percent = percent,
                            Millivolts = millivolts,
                            Detail = string.Format("电量 {0}%{1}，{2}{3}", percent,
                                                   millivolts > 0 ? string.Format("，电压 {0:0.00} V", millivolts / 1000.0) : "",
                                                   wired ? "USB 有线" : "2.4G 无线",
                                                   charging ? "，充电中" : ""),
                        };
                    }
                }
            }
            if (!hadDevice) return BatteryReading.Offline();
            return new BatteryReading { Connected = true, Percent = -1, Detail = failure };
        }
    }

    /// <summary>
    /// Hidden top-level window that listens for the shell's "TaskbarCreated" broadcast
    /// (sent when explorer.exe starts or restarts) so the tray icon can be added again.
    /// A message-only window would not receive broadcasts, so this one is a real
    /// top-level window that is simply never shown.
    /// </summary>
    internal sealed class TrayHostWindow : NativeWindow, IDisposable
    {
        private static readonly int TaskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        private readonly Action _onTaskbarCreated;

        public TrayHostWindow(Action onTaskbarCreated)
        {
            _onTaskbarCreated = onTaskbarCreated;
            var cp = new CreateParams();
            cp.Caption = "AtkMouseBatteryTrayHost";
            cp.Style = 0;
            cp.ExStyle = 0;
            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            if (TaskbarCreated != 0 && m.Msg == TaskbarCreated && _onTaskbarCreated != null)
            {
                try { _onTaskbarCreated(); }
                catch { }
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero) DestroyHandle();
        }
    }

    /// <summary>
    /// Registers a tray icon through the raw Shell_NotifyIcon API (bypassing WinForms,
    /// which hides failures) and reports the exact result. Diagnostic helper only; it is
    /// NOT called at startup because its temporary icon shows up as a second tray icon.
    /// </summary>
    internal static class NativeTrayTest
    {
        private const int NIM_ADD = 0;
        private const int NIM_DELETE = 2;
        private const int NIF_MESSAGE = 0x01;
        private const int NIF_ICON = 0x02;
        private const int NIF_TIP = 0x04;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NOTIFYICONDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uID;
            public uint uFlags;
            public uint uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
            public uint dwState;
            public uint dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
            public uint uVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
            public uint dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Shell_NotifyIcon(int message, ref NOTIFYICONDATA data);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWindowEx(int exStyle, string cls, string title, int style,
            int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);

        [DllImport("user32.dll")]
        private static extern bool DestroyWindow(IntPtr hWnd);

        public static void Run(Icon icon)
        {
            IntPtr hwnd = CreateWindowEx(0, "STATIC", "AtkNativeTrayTest", 0, 0, 0, 0, 0,
                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            TrayContext.Log("native-test: hwnd=0x" + hwnd.ToInt64().ToString("X") + " iconHandle=0x" + icon.Handle.ToInt64().ToString("X"));

            var nid = new NOTIFYICONDATA();
            nid.cbSize = Marshal.SizeOf(typeof(NOTIFYICONDATA));
            nid.hWnd = hwnd;
            nid.uID = 1;
            nid.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
            nid.uCallbackMessage = 0x800 + 1;
            nid.hIcon = icon.Handle;
            nid.szTip = "ATK 鼠标电量（自检）";
            nid.szInfo = "";
            nid.szInfoTitle = "";

            bool added = Shell_NotifyIcon(NIM_ADD, ref nid);
            int err = Marshal.GetLastWin32Error();
            TrayContext.Log("native-test: Shell_NotifyIcon(NIM_ADD)=" + added + " lastError=" + err
                + " (" + new System.ComponentModel.Win32Exception(err).Message + ")");

            if (added)
            {
                System.Threading.Thread.Sleep(150);
                TraySelfCheck.RECT r;
                int hr = TraySelfCheck.QueryRect(hwnd, 1, out r);
                TrayContext.Log("native-test: GetRect after add hr=0x" + hr.ToString("X8")
                    + (hr == 0 ? (" rect=(" + r.Left + "," + r.Top + ")-(" + r.Right + "," + r.Bottom + ")") : ""));
                System.Threading.Thread.Sleep(1200);
                bool deleted = Shell_NotifyIcon(NIM_DELETE, ref nid);
                TrayContext.Log("native-test: Shell_NotifyIcon(NIM_DELETE)=" + deleted + " lastError=" + Marshal.GetLastWin32Error());
            }

            if (hwnd != IntPtr.Zero) DestroyWindow(hwnd);
        }
    }

    /// <summary>
    /// Asks the shell where it thinks our notification icon is (Shell_NotifyIconGetRect).
    /// Run from inside our own process, which is the only way this works: the call is
    /// proxied through the tray window and gets rejected for foreign, lower-integrity callers.
    /// </summary>
    internal static class TraySelfCheck
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct NOTIFYICONIDENTIFIER
        {
            public uint cbSize;
            public IntPtr hWnd;
            public uint uID;
            public Guid guidItem;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("shell32.dll")]
        private static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER identifier, out RECT iconLocation);

        internal static int QueryRect(IntPtr hwnd, uint id, out RECT rect)
        {
            var nid = new NOTIFYICONIDENTIFIER();
            nid.cbSize = (uint)Marshal.SizeOf(typeof(NOTIFYICONIDENTIFIER));
            nid.hWnd = hwnd;
            nid.uID = id;
            nid.guidItem = System.Guid.Empty;
            return Shell_NotifyIconGetRect(ref nid, out rect);
        }

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        private delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);

        public static int Run()
        {
            uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            var windows = new List<IntPtr>();
            EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (pid != me) return true;
                var cls = new StringBuilder(256);
                GetClassName(h, cls, cls.Capacity);
                string name = cls.ToString();
                if (name.StartsWith("WindowsForms10.Window", StringComparison.Ordinal))
                {
                    windows.Add(h);
                    TrayContext.Log("self-check: candidate icon window hwnd=0x" + h.ToInt64().ToString("X") + " class=" + name);
                }
                return true;
            }, IntPtr.Zero);

            if (windows.Count == 0)
            {
                TrayContext.Log("self-check: no WinForms notify window found in this process -> NotifyIcon was never created");
                return -1;
            }

            int found = 0;
            foreach (IntPtr hwnd in windows)
            {
                for (uint id = 0; id <= 40; id++)
                {
                    TraySelfCheck.RECT r;
                    int hr = QueryRect(hwnd, id, out r);
                    if (hr == 0)
                    {
                        found++;
                        TrayContext.Log("self-check: REGISTERED hwnd=0x" + hwnd.ToInt64().ToString("X") + " uID=" + id
                            + " rect=(" + r.Left + "," + r.Top + ")-(" + r.Right + "," + r.Bottom + ")");
                    }
                }
            }
            TrayContext.Log(found > 0
                ? ("self-check: shell knows " + found + " icon(s) for this process")
                : "self-check: shell reports NO icon registered for this process");
            return found;
        }
    }

    internal sealed class TrayContext : ApplicationContext
    {
        private const string AppName = "ATK 鼠标电量";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValue = "AtkMouseBatteryTray";
        private const string SettingsKey = @"Software\AtkMouseBatteryTray";
        private const string StyleValue = "IconStyle";
        private const int ConnectedIntervalMs = 120000;
        private const int OfflineIntervalMs = 20000;

        private readonly NotifyIcon _icon;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _autoStartItem;
        private readonly ToolStripMenuItem _styleCircleItem;
        private readonly ToolStripMenuItem _styleBatteryItem;
        private readonly System.Windows.Forms.Timer _timer;
        private readonly Icon _blank;
        private readonly TrayHostWindow _host;
        private Icon _current;
        private BatteryReading _reading = BatteryReading.Offline();
        private BatteryReading _lastReading;
        private bool _stale;
        private DateTime _lastOk = DateTime.MinValue;
        private readonly SynchronizationContext _sync;
        internal static string IconStyle = "circle";
        internal static bool ElevationTried;

        internal static readonly string LogPath =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tray.log");

        internal static void Log(string message)
        {
            try
            {
                File.AppendAllText(LogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            catch { }
        }

        public TrayContext()
        {
            _sync = SynchronizationContext.Current;
            IconStyle = LoadIconStyle();
            _blank = MakeIcon(-1, false);
            _statusItem = new ToolStripMenuItem("尚未读取") { Enabled = false };
            _autoStartItem = new ToolStripMenuItem("开机自动启动") { CheckOnClick = true, Checked = IsAutoStartEnabled() };

            _styleCircleItem = new ToolStripMenuItem("圆圈 + 数字") { Checked = IconStyle == "circle" };
            _styleBatteryItem = new ToolStripMenuItem("竖向电池") { Checked = IconStyle == "battery" };
            _styleCircleItem.Click += delegate { ApplyIconStyle("circle"); };
            _styleBatteryItem.Click += delegate { ApplyIconStyle("battery"); };
            var styleMenu = new ToolStripMenuItem("图标样式(&S)");
            styleMenu.DropDownItems.Add(_styleCircleItem);
            styleMenu.DropDownItems.Add(_styleBatteryItem);

            var menu = new ContextMenuStrip();
            menu.Items.Add(_statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("立即刷新(&R)", null, delegate { RefreshNow(); }));
            menu.Items.Add(_autoStartItem);
            menu.Items.Add(styleMenu);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("退出(&X)", null, delegate { ExitThread(); }));

            _autoStartItem.CheckedChanged += delegate
            {
                string problem;
                if (SetAutoStart(_autoStartItem.Checked, out problem)) return;
                _autoStartItem.Checked = !_autoStartItem.Checked;
                MessageBox.Show(problem, AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };

            _icon = new NotifyIcon
            {
                Icon = _blank,
                Text = AppName,
                ContextMenuStrip = menu,
            };
            _icon.DoubleClick += delegate { RefreshNow(); ShowBalloon(); };
            _current = _blank;

            LogStartup();
            ShowIconSafe();

            _host = new TrayHostWindow(delegate
            {
                Log("TaskbarCreated received -> re-adding tray icon");
                ShowIconSafe();
                RefreshNow();
            });
            Log("TaskbarCreated listener installed (hwnd=0x" + _host.Handle.ToInt64().ToString("X") + ")");

            _timer = new System.Windows.Forms.Timer();
            _timer.Tick += delegate { RefreshNow(); };
            _timer.Interval = OfflineIntervalMs;
            _timer.Start();

            RefreshNow();

            var checkTimer = new System.Windows.Forms.Timer();
            checkTimer.Interval = 1500;
            checkTimer.Tick += delegate
            {
                checkTimer.Stop();
                checkTimer.Dispose();

                int found = -1;
                try { found = TraySelfCheck.Run(); }
                catch (Exception ex) { Log("self-check crashed: " + ex.GetType().Name + ": " + ex.Message); }

                if (found == 0) OfferElevation();
            };
            checkTimer.Start();
        }

        private void OfferElevation()
        {
            if (ElevationTried)
            {
                Log("elevate: already tried once, skipping UAC offer");
                return;
            }
            string message =
                "任务栏图标没能注册。\n\n" +
                "当前进程：完整性级别 " + IntegrityLevel() + "，父进程 " + ParentInfo() + "。\n" +
                "Windows 不允许低完整性进程向任务栏添加图标（UIPI 限制）。\n\n" +
                "要以管理员权限重新启动吗？会弹一次 UAC 确认，启动后图标就能正常显示。\n\n" +
                "选「否」程序继续在后台运行，但不会有托盘图标。";
            Log("elevate: offering UAC restart (integrity=" + IntegrityLevel() + ")");
            DialogResult answer = MessageBox.Show(message, AppName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1);
            if (answer != DialogResult.Yes)
            {
                Log("elevate: declined by user");
                return;
            }

            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(ExecutablePath(), "--elevated --elevation-tried");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                System.Diagnostics.Process.Start(psi);
                Log("elevate: elevated instance started");
            }
            catch (Exception ex)
            {
                Log("elevate failed: " + ex.GetType().Name + ": " + ex.Message);
                MessageBox.Show("提权启动失败：" + ex.Message, AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            ExitThread();
        }

        private static void LogStartup()
        {
            try
            {
                using (var p = System.Diagnostics.Process.GetCurrentProcess())
                {
                    Log("start: exe=" + ExecutablePath() + " pid=" + p.Id + " session=" + p.SessionId
                        + " user=" + Environment.UserName + " elevated=" + IsElevated()
                        + " integrity=" + IntegrityLevel() + " parent=" + ParentInfo());
                }
            }
            catch (Exception ex)
            {
                Log("start: exe=" + ExecutablePath() + " (process info failed: " + ex.Message + ")"
                    + " integrity=" + IntegrityLevel());
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool Process32First(IntPtr snapshot, ref PROCESSENTRY32 entry);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool Process32Next(IntPtr snapshot, ref PROCESSENTRY32 entry);

        internal static string ParentInfo()
        {
            try
            {
                uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
                IntPtr snap = CreateToolhelp32Snapshot(2 /*TH32CS_SNAPPROCESS*/, 0);
                if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return "unknown";
                try
                {
                    var entry = new PROCESSENTRY32();
                    entry.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
                    uint parentPid = 0;
                    if (!Process32First(snap, ref entry)) return "unknown";
                    do
                    {
                        if (entry.th32ProcessID == me)
                        {
                            parentPid = entry.th32ParentProcessID;
                            break;
                        }
                    }
                    while (Process32Next(snap, ref entry));

                    if (parentPid == 0) return "none";
                    entry = new PROCESSENTRY32();
                    entry.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
                    if (Process32First(snap, ref entry))
                    {
                        do
                        {
                            if (entry.th32ProcessID == parentPid)
                                return entry.szExeFile + "(" + parentPid + ")";
                        }
                        while (Process32Next(snap, ref entry));
                    }
                    return "pid " + parentPid;
                }
                finally { CloseHandle(snap); }
            }
            catch { return "unknown"; }
        }

        private static bool IsElevated()
        {
            try
            {
                var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                var principal = new System.Security.Principal.WindowsPrincipal(identity);
                return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr buffer, int bufferLength, out int returnLength);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("advapi32.dll")]
        private static extern IntPtr GetSidSubAuthority(IntPtr sid, uint index);

        [DllImport("advapi32.dll")]
        private static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);

        /// <summary>Integrity level of the current process (Low/Medium/High/System) plus its RID.</summary>
        private static string IntegrityLevel()
        {
            IntPtr token = IntPtr.Zero;
            IntPtr buffer = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), 0x0008 /*TOKEN_QUERY*/, out token)) return "unknown(err=" + Marshal.GetLastWin32Error() + ")";
                int size;
                GetTokenInformation(token, 25 /*TokenIntegrityLevel*/, IntPtr.Zero, 0, out size);
                if (size <= 0) return "unknown(size)";
                buffer = Marshal.AllocHGlobal(size);
                if (!GetTokenInformation(token, 25, buffer, size, out size)) return "unknown(err=" + Marshal.GetLastWin32Error() + ")";
                IntPtr sid = Marshal.ReadIntPtr(buffer); // TOKEN_MANDATORY_LABEL.Sid
                byte count = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
                uint rid = (uint)Marshal.ReadInt32(GetSidSubAuthority(sid, (uint)(count - 1)));
                string name = rid == 0x1000 ? "Low" : rid == 0x2000 ? "Medium" : rid == 0x3000 ? "High" : rid == 0x4000 ? "System" : "?";
                return name + "(0x" + rid.ToString("X") + ")";
            }
            catch (Exception ex) { return "unknown(" + ex.Message + ")"; }
            finally
            {
                if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                if (token != IntPtr.Zero) CloseHandle(token);
            }
        }

        private void ShowIconSafe()
        {
            try
            {
                _icon.Visible = true;
                Log("icon.Visible = true -> ok (NotifyIcon.Visible=" + _icon.Visible + ")");
            }
            catch (Exception ex)
            {
                Log("icon.Visible = true -> FAILED: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private void RefreshNow()
        {
            if (!_icon.Visible) ShowIconSafe();
            try { _reading = BatteryReader.Read(); }
            catch (Exception ex) { _reading = new BatteryReading { Connected = false, Percent = -1, Detail = "读取异常：" + ex.Message }; }

            // A device that is present but does not answer (mouse asleep) keeps the
            // last successful reading on screen, drawn in grey.
            if (_reading.Connected && _reading.Percent >= 0)
            {
                _lastOk = DateTime.Now;
                _lastReading = _reading;
                _stale = false;
            }
            else
            {
                _stale = _reading.Connected && _lastReading != null;
            }

            string text;
            int iconPercent;
            bool iconConnected;
            if (_stale)
            {
                text = FormatReading(_lastReading);
                iconPercent = _lastReading.Percent;
                iconConnected = true;
            }
            else
            {
                if (!_reading.Connected) text = "接收器未连接，鼠标可能已关机或没插好";
                else if (_reading.Percent < 0) text = _reading.Detail;
                else text = FormatReading(_reading);
                iconPercent = _reading.Percent;
                iconConnected = _reading.Connected;
            }

            _statusItem.Text = text;
            _icon.Text = Truncate(text, 62);

            Icon next = MakeIcon(iconPercent, iconConnected, IconStyle, _stale);
            _icon.Icon = next;
            if (_current != null && !ReferenceEquals(_current, _blank)) _current.Dispose();
            _current = next;

            _timer.Interval = _reading.Connected ? ConnectedIntervalMs : OfflineIntervalMs;
            Log("refresh: " + text + " (visible=" + _icon.Visible + (_stale ? ", stale" : "") + ")");
        }

        private static string FormatReading(BatteryReading reading)
        {
            return string.Format("ATK A9 Plus 2.0：{0}%{1}{2}{3}", reading.Percent,
                                 reading.Millivolts > 0 ? string.Format("，{0:0.00} V", reading.Millivolts / 1000.0) : "",
                                 reading.Wired ? "，USB 有线" : "，2.4G 无线",
                                 reading.Charging ? "，充电中" : "");
        }

        private void ShowBalloon()
        {
            if (_reading.Connected && _reading.Percent >= 0)
                _icon.ShowBalloonTip(4000, "ATK A9 Plus 2.0", _reading.Detail +
                                     (_lastOk > DateTime.MinValue ? "\n更新于 " + _lastOk.ToString("HH:mm:ss") : ""), ToolTipIcon.Info);
            else if (_stale && _lastReading != null)
                _icon.ShowBalloonTip(4000, "ATK A9 Plus 2.0",
                    FormatReading(_lastReading),
                    ToolTipIcon.Info);
            else
                _icon.ShowBalloonTip(4000, "ATK A9 Plus 2.0", _reading.Detail, ToolTipIcon.Warning);
        }

        private static string Truncate(string value, int max)
        {
            if (string.IsNullOrEmpty(value)) return AppName;
            return value.Length <= max ? value : value.Substring(0, max - 1) + "…";
        }

        internal static Icon MakeIcon(int percent, bool connected)
        {
            return MakeIcon(percent, connected, IconStyle, false);
        }

        internal static Icon MakeIcon(int percent, bool connected, string style)
        {
            return MakeIcon(percent, connected, style, false);
        }

        internal static Icon MakeIcon(int percent, bool connected, string style, bool stale)
        {
            using (var bitmap = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                Color color;
                if (!connected) color = Color.FromArgb(120, 120, 120);
                else if (percent < 0) color = Color.FromArgb(130, 130, 130);
                else if (stale) color = Color.FromArgb(128, 128, 128);
                else if (percent >= 50) color = Color.FromArgb(38, 158, 66);
                else if (percent >= 20) color = Color.FromArgb(224, 142, 0);
                else color = Color.FromArgb(200, 40, 40);

                if (style == "battery") DrawBatteryIcon(g, percent, connected, color);
                else DrawCircleIcon(g, percent, connected, color);

                IntPtr handle = bitmap.GetHicon();
                try
                {
                    using (var created = Icon.FromHandle(handle)) return (Icon)created.Clone();
                }
                finally { Native.DestroyIcon(handle); }
            }
        }

        private static void DrawCircleIcon(Graphics g, int percent, bool connected, Color background)
        {
            using (var brush = new SolidBrush(background))
                g.FillEllipse(brush, 0, 0, 31, 31);

            string text = connected && percent >= 0 ? percent.ToString() : "?";
            float size = text.Length >= 3 ? 10f : (text.Length == 2 ? 13f : 16f);
            using (var font = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var white = new SolidBrush(Color.White))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(text, font, white, new RectangleF(0, 1, 32, 32), format);
        }

        private static void DrawBatteryIcon(Graphics g, int percent, bool connected, Color color)
        {
            Color shell = Color.FromArgb(238, 238, 238);
            Color backdrop = Color.FromArgb(58, 58, 58);
            bool known = connected && percent >= 0;
            int level = known ? Math.Max(0, Math.Min(100, percent)) : -1;

            // Terminal on top of a vertical battery.
            using (var terminal = new SolidBrush(backdrop))
            using (var terminalOutline = new Pen(shell, 1.6f))
            using (var terminalPath = RoundedRect(12, 2, 8, 9, 2))
            {
                g.FillPath(terminal, terminalPath);
                g.DrawPath(terminalOutline, terminalPath);
            }

            // Body: dark backing keeps the outline readable on light taskbars,
            // the white outline does the same on dark taskbars.
            using (var backing = new SolidBrush(backdrop))
            using (var bodyPath = RoundedRect(5, 8, 22, 22, 5))
            {
                g.FillPath(backing, bodyPath);

                if (level > 0)
                {
                    int fillHeight = Math.Max(2, (int)Math.Round(18 * (level / 100.0)));
                    using (var fill = new SolidBrush(color))
                    using (var interior = RoundedRect(7, 10, 18, 18, 3))
                    {
                        GraphicsState state = g.Save();
                        g.SetClip(interior);
                        g.FillRectangle(fill, 7, 28 - fillHeight, 18, fillHeight);
                        g.Restore(state);
                    }
                }
            }

            using (var outline = new Pen(shell, 2f))
            using (var body = RoundedRect(5, 8, 22, 22, 5))
                g.DrawPath(outline, body);

            if (level <= 0)
            {
                using (var font = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var brush = new SolidBrush(shell))
                using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("?", font, brush, new RectangleF(5, 10, 22, 18), format);
            }
        }

        private static GraphicsPath RoundedRect(float x, float y, float width, float height, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2f;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + width - d, y, d, d, 270, 90);
            path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
            path.AddArc(x, y + height - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void ApplyIconStyle(string style)
        {
            if (IconStyle == style) return;
            IconStyle = style;
            SaveIconStyle(style);
            _styleCircleItem.Checked = style == "circle";
            _styleBatteryItem.Checked = style == "battery";
            Log("icon style -> " + style);
            RefreshNow();
        }

        private static string LoadIconStyle()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey, false))
                {
                    string value = key == null ? null : key.GetValue(StyleValue) as string;
                    return value == "battery" ? "battery" : "circle";
                }
            }
            catch { return "circle"; }
        }

        private static void SaveIconStyle(string style)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    if (key != null) key.SetValue(StyleValue, style == "battery" ? "battery" : "circle");
                }
            }
            catch { }
        }

        private static string ExecutablePath()
        {
            return System.Reflection.Assembly.GetExecutingAssembly().Location;
        }

        private static bool IsAutoStartEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
            {
                if (key == null) return false;
                var value = key.GetValue(RunValue) as string;
                return !string.IsNullOrEmpty(value);
            }
        }

        internal static bool SetAutoStart(bool enable, out string problem)
        {
            problem = null;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null)
                    {
                        problem = "打不开注册表启动项（当前账户无权写入）。";
                        return false;
                    }
                    if (enable) key.SetValue(RunValue, "\"" + ExecutablePath() + "\"");
                    else key.DeleteValue(RunValue, false);
                }
                return true;
            }
            catch (Exception ex)
            {
                problem = "写开机启动项失败：" + ex.Message;
                return false;
            }
        }

        protected override void ExitThreadCore()
        {
            _timer.Stop();
            Log("exit requested");
            _icon.Visible = false;
            _icon.Dispose();
            if (_host != null) _host.Dispose();
            if (_current != null) _current.Dispose();
            base.ExitThreadCore();
        }
    }

    internal static class Program
    {
        private static void SavePreview(string path, int percent, bool connected, string style, bool stale = false)
        {
            using (Icon icon = TrayContext.MakeIcon(percent, connected, style, stale))
            using (Bitmap bitmap = icon.ToBitmap())
                bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length > 0 && (args[0] == "--once" || args[0] == "-once"))
            {
                BatteryReading reading = BatteryReader.Read();
                if (!reading.Connected) Console.WriteLine("offline");
                else if (reading.Percent < 0) Console.WriteLine("no-reply: " + reading.Detail);
                else Console.WriteLine("{0} {1} {2}", reading.Percent, reading.Millivolts, reading.Detail);
                return;
            }
            if (args.Length > 0 && args[0] == "--install-autostart")
            {
                string problem;
                if (TrayContext.SetAutoStart(true, out problem)) Console.WriteLine("autostart installed");
                else { Console.WriteLine("autostart failed: " + problem); Environment.ExitCode = 2; }
                return;
            }
            if (args.Length > 0 && args[0] == "--remove-autostart")
            {
                string problem;
                if (TrayContext.SetAutoStart(false, out problem)) Console.WriteLine("autostart removed");
                else { Console.WriteLine("autostart removal failed: " + problem); Environment.ExitCode = 2; }
                return;
            }

            if (args.Length > 0 && args[0] == "--icon-preview")
            {
                string dir = args.Length > 1 ? args[1] : ".";
                SavePreview(System.IO.Path.Combine(dir, "icon-95.png"), 95, true, "circle");
                SavePreview(System.IO.Path.Combine(dir, "icon-57.png"), 57, true, "circle");
                SavePreview(System.IO.Path.Combine(dir, "icon-15.png"), 15, true, "circle");
                SavePreview(System.IO.Path.Combine(dir, "icon-offline.png"), -1, false, "circle");
                SavePreview(System.IO.Path.Combine(dir, "battery-95.png"), 95, true, "battery");
                SavePreview(System.IO.Path.Combine(dir, "battery-57.png"), 57, true, "battery");
                SavePreview(System.IO.Path.Combine(dir, "battery-15.png"), 15, true, "battery");
                SavePreview(System.IO.Path.Combine(dir, "battery-offline.png"), -1, false, "battery");
                SavePreview(System.IO.Path.Combine(dir, "icon-stale-57.png"), 57, true, "circle", true);
                SavePreview(System.IO.Path.Combine(dir, "battery-stale-57.png"), 57, true, "battery", true);
                Console.WriteLine("previews written to " + dir);
                return;
            }

            bool created;
            bool elevatedRun = Array.IndexOf(args, "--elevated") >= 0;
            TrayContext.ElevationTried = Array.IndexOf(args, "--elevation-tried") >= 0;
            string mutexName = elevatedRun
                ? "AtkMouseBatteryTray.SingleInstance.elevated"
                : "AtkMouseBatteryTray.SingleInstance";
            using (var mutex = new Mutex(true, mutexName, out created))
            {
                if (!created) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayContext());
                GC.KeepAlive(mutex);
            }
        }
    }
}
