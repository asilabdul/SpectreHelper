using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace SpectreHelper.Native
{
    public class ColorProfileItem
    {
        public string FileName;
        public string DisplayName;
        public string FullPath;

        public override string ToString() { return DisplayName; }
    }

    public class DisplayMonitorInfo
    {
        public string DeviceName;       // e.g. \\.\DISPLAY1
        public string MonitorDeviceKey; // for WCS color profile association
        public string FriendlyName;
        public bool IsInternal;
        public bool IsPrimary;
        public int Width;
        public int Height;
        public int CurrentHz;

        public override string ToString()
        {
            string tag = IsInternal ? "Internal Laptop" : (IsPrimary ? "External (Primary)" : "External");
            string name = !string.IsNullOrEmpty(FriendlyName) ? FriendlyName : DeviceName;
            return string.Format("{0} — {1} ({2}x{3} @ {4}Hz)", tag, name, Width, Height, CurrentHz);
        }
    }

    public static class DisplayController
    {
        // --- Refresh Rate (User32) ---
        private const int ENUM_CURRENT_SETTINGS = -1;
        private const int CDS_UPDATEREGISTRY = 0x01;
        private const int DISP_CHANGE_SUCCESSFUL = 0;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool EnumDisplaySettingsEx(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode, int dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, int dwflags, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

        // --- Windows Color System (mscms.dll) ---
        private const int WCS_PROFILE_MANAGEMENT_SCOPE_CURRENT_USER = 1;
        private const int CPT_ICC = 0;
        private const int CPST_RGB_WORKING_SPACE = 6;
        private const int CPST_NONE = 7;

        [DllImport("mscms.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WcsSetUsePerUserProfiles(string pDeviceName, uint dwDeviceClass, bool usePerUserProfiles);

        [DllImport("mscms.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WcsAssociateColorProfileWithDevice(int scope, string pProfileName, string pDeviceName);

        [DllImport("mscms.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WcsSetDefaultColorProfile(int scope, string pDeviceName, int cptColorProfileType, int cpstColorProfileSubType, uint dwProfileID, string pProfileName);

        [DllImport("mscms.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WcsGetDefaultColorProfileSize(int scope, string pDeviceName, int cptColorProfileType, int cpstColorProfileSubType, uint dwProfileID, out uint pcbProfileName);

        [DllImport("mscms.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WcsGetDefaultColorProfile(int scope, string pDeviceName, int cptColorProfileType, int cpstColorProfileSubType, uint dwProfileID, uint cbProfileName, StringBuilder pProfileName);

        // --- DisplayConfig (Monitor Topology, Friendly Names & HDR) ---
        private const uint QDC_ONLY_ACTIVE_PATHS = 2;
        private const int DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME = 1;
        private const int DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME = 2;
        private const int DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO = 9;
        private const int DISPLAYCONFIG_DEVICE_INFO_SET_ADVANCED_COLOR_STATE = 10;

        private const uint DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED = 11;
        private const uint DISPLAYCONFIG_OUTPUT_TECHNOLOGY_UDI_EMBEDDED = 13;
        private const uint DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INTERNAL = 0x80000000u;

        [StructLayout(LayoutKind.Sequential)]
        private struct LUID { public uint LowPart; public int HighPart; }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_PATH_SOURCE_INFO
        {
            public LUID adapterId;
            public uint id;
            public uint modeInfoIdx;
            public uint statusFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_RATIONAL { public uint Numerator; public uint Denominator; }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_PATH_TARGET_INFO
        {
            public LUID adapterId;
            public uint id;
            public uint modeInfoIdx;
            public uint outputTechnology;
            public uint rotation;
            public uint scaling;
            public DISPLAYCONFIG_RATIONAL refreshRate;
            public uint scanLineOrdering;
            public bool targetAvailable;
            public uint statusFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_PATH_INFO
        {
            public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo;
            public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_MODE_INFO
        {
            public uint infoType;
            public uint id;
            public LUID adapterId;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 48)]
            public byte[] data;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_DEVICE_INFO_HEADER
        {
            public int type;
            public int size;
            public LUID adapterId;
            public uint id;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DISPLAYCONFIG_SOURCE_DEVICE_NAME
        {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string viewGdiDeviceName;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DISPLAYCONFIG_TARGET_DEVICE_NAME
        {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            public uint flags;
            public uint outputTechnology;
            public ushort edidManufactureId;
            public ushort edidProductCodeId;
            public uint connectorInstance;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string monitorFriendlyDeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string monitorDevicePath;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO
        {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            public uint value; // bit 0: supported, bit 1: enabled
            public int colorEncoding;
            public int bitsPerColorChannel;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE
        {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            public uint value; // bit 0: enableAdvancedColor
        }

        [DllImport("user32.dll")]
        private static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);

        [DllImport("user32.dll")]
        private static extern int QueryDisplayConfig(uint flags, ref uint numPathArrayElements, [Out] DISPLAYCONFIG_PATH_INFO[] pathArray, ref uint numModeInfoArrayElements, [Out] DISPLAYCONFIG_MODE_INFO[] modeInfoArray, IntPtr currentTopologyId);

        [DllImport("user32.dll")]
        private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_SOURCE_DEVICE_NAME requestPacket);

        [DllImport("user32.dll")]
        private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_TARGET_DEVICE_NAME requestPacket);

        [DllImport("user32.dll")]
        private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO requestPacket);

        [DllImport("user32.dll")]
        private static extern int DisplayConfigSetDeviceInfo(ref DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE setPacket);

        private static bool IsInternalTechnology(uint tech)
        {
            return tech == DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INTERNAL
                || tech == DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED
                || tech == DISPLAYCONFIG_OUTPUT_TECHNOLOGY_UDI_EMBEDDED;
        }

        private static bool TryGetActivePaths(out DISPLAYCONFIG_PATH_INFO[] paths)
        {
            paths = new DISPLAYCONFIG_PATH_INFO[0];
            try
            {
                uint pCount, mCount;
                if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out pCount, out mCount) != 0 || pCount == 0)
                    return false;
                var p = new DISPLAYCONFIG_PATH_INFO[pCount];
                var m = new DISPLAYCONFIG_MODE_INFO[mCount];
                if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pCount, p, ref mCount, m, IntPtr.Zero) != 0)
                    return false;
                paths = p;
                return true;
            }
            catch { return false; }
        }

        private static string GetSourceGdiName(DISPLAYCONFIG_PATH_INFO path)
        {
            var src = new DISPLAYCONFIG_SOURCE_DEVICE_NAME();
            src.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME;
            src.header.size = Marshal.SizeOf(src);
            src.header.adapterId = path.sourceInfo.adapterId;
            src.header.id = path.sourceInfo.id;
            if (DisplayConfigGetDeviceInfo(ref src) == 0)
                return src.viewGdiDeviceName ?? "";
            return "";
        }

        private static bool TryGetTargetInfo(DISPLAYCONFIG_PATH_INFO path, out string friendlyName, out bool isInternal)
        {
            friendlyName = "";
            isInternal = IsInternalTechnology(path.targetInfo.outputTechnology);
            var tgt = new DISPLAYCONFIG_TARGET_DEVICE_NAME();
            tgt.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME;
            tgt.header.size = Marshal.SizeOf(tgt);
            tgt.header.adapterId = path.targetInfo.adapterId;
            tgt.header.id = path.targetInfo.id;
            if (DisplayConfigGetDeviceInfo(ref tgt) == 0)
            {
                friendlyName = tgt.monitorFriendlyDeviceName ?? "";
                if (IsInternalTechnology(tgt.outputTechnology)) isInternal = true;
                return true;
            }
            return false;
        }

        public static List<DisplayMonitorInfo> GetActiveMonitors()
        {
            var list = new List<DisplayMonitorInfo>();

            // Gather friendly names & internal flags via DisplayConfig
            var pathMeta = new Dictionary<string, Tuple<string, bool>>(StringComparer.OrdinalIgnoreCase);
            DISPLAYCONFIG_PATH_INFO[] paths;
            if (TryGetActivePaths(out paths))
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    string gdi = GetSourceGdiName(paths[i]);
                    if (string.IsNullOrEmpty(gdi)) continue;
                    string fname; bool isInt;
                    TryGetTargetInfo(paths[i], out fname, out isInt);
                    pathMeta[gdi] = Tuple.Create(fname, isInt);
                }
            }

            var dd = new DISPLAY_DEVICE();
            dd.cb = Marshal.SizeOf(dd);
            for (uint i = 0; EnumDisplayDevices(null, i, ref dd, 0); i++)
            {
                if ((dd.StateFlags & 1) != 0) // DISPLAY_DEVICE_ATTACHED_TO_DESKTOP
                {
                    var mon = new DISPLAY_DEVICE();
                    mon.cb = Marshal.SizeOf(mon);
                    EnumDisplayDevices(dd.DeviceName, 0, ref mon, 0);

                    var cur = new DEVMODE();
                    cur.dmSize = (short)Marshal.SizeOf(cur);
                    EnumDisplaySettingsEx(dd.DeviceName, ENUM_CURRENT_SETTINGS, ref cur, 0);

                    var info = new DisplayMonitorInfo();
                    info.DeviceName = dd.DeviceName;
                    info.MonitorDeviceKey = !string.IsNullOrEmpty(mon.DeviceKey) ? mon.DeviceKey : dd.DeviceName;
                    info.IsPrimary = (dd.StateFlags & 4) != 0;
                    info.Width = cur.dmPelsWidth;
                    info.Height = cur.dmPelsHeight;
                    info.CurrentHz = cur.dmDisplayFrequency;

                    Tuple<string, bool> meta;
                    if (pathMeta.TryGetValue(dd.DeviceName, out meta))
                    {
                        info.FriendlyName = !string.IsNullOrEmpty(meta.Item1) ? meta.Item1 : (meta.Item2 ? "Built-in Display" : mon.DeviceString);
                        info.IsInternal = meta.Item2;
                    }
                    else
                    {
                        info.FriendlyName = mon.DeviceString;
                        info.IsInternal = false;
                    }

                    list.Add(info);
                }
                dd.cb = Marshal.SizeOf(dd);
            }

            // Put internal laptop display first so it is always the default
            list.Sort(delegate(DisplayMonitorInfo a, DisplayMonitorInfo b)
            {
                if (a.IsInternal != b.IsInternal) return a.IsInternal ? -1 : 1;
                if (a.IsPrimary != b.IsPrimary) return a.IsPrimary ? -1 : 1;
                return string.Compare(a.DeviceName, b.DeviceName, StringComparison.OrdinalIgnoreCase);
            });

            return list;
        }

        public static string GetPreferredDisplayName()
        {
            var mons = GetActiveMonitors();
            if (mons.Count > 0) return mons[0].DeviceName;
            return @"\\.\DISPLAY1";
        }

        public static string GetMonitorDeviceKey(string displayDeviceName)
        {
            if (string.IsNullOrEmpty(displayDeviceName)) displayDeviceName = GetPreferredDisplayName();
            var mon = new DISPLAY_DEVICE();
            mon.cb = Marshal.SizeOf(mon);
            if (EnumDisplayDevices(displayDeviceName, 0, ref mon, 0) && !string.IsNullOrEmpty(mon.DeviceKey))
                return mon.DeviceKey;
            return displayDeviceName;
        }

        public static int GetCurrentRefreshRate(string displayDeviceName)
        {
            if (string.IsNullOrEmpty(displayDeviceName)) displayDeviceName = GetPreferredDisplayName();
            var dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(dm);
            if (EnumDisplaySettingsEx(displayDeviceName, ENUM_CURRENT_SETTINGS, ref dm, 0))
                return dm.dmDisplayFrequency;
            return 60;
        }

        public static List<int> GetSupportedRefreshRates(string displayDeviceName)
        {
            var rates = new List<int>();
            if (string.IsNullOrEmpty(displayDeviceName)) displayDeviceName = GetPreferredDisplayName();
            var cur = new DEVMODE();
            cur.dmSize = (short)Marshal.SizeOf(cur);
            if (!EnumDisplaySettingsEx(displayDeviceName, ENUM_CURRENT_SETTINGS, ref cur, 0))
                return rates;

            var dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(dm);
            int idx = 0;
            while (EnumDisplaySettingsEx(displayDeviceName, idx++, ref dm, 0))
            {
                if (dm.dmPelsWidth == cur.dmPelsWidth && dm.dmPelsHeight == cur.dmPelsHeight && dm.dmBitsPerPel == cur.dmBitsPerPel)
                {
                    if (!rates.Contains(dm.dmDisplayFrequency))
                        rates.Add(dm.dmDisplayFrequency);
                }
                dm.dmSize = (short)Marshal.SizeOf(dm);
            }
            rates.Sort();
            return rates;
        }

        public static bool SetRefreshRate(string displayDeviceName, int hz, out string message)
        {
            if (string.IsNullOrEmpty(displayDeviceName)) displayDeviceName = GetPreferredDisplayName();
            var dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(dm);
            if (!EnumDisplaySettingsEx(displayDeviceName, ENUM_CURRENT_SETTINGS, ref dm, 0))
            {
                message = "Could not query display settings for " + displayDeviceName;
                return false;
            }
            dm.dmDisplayFrequency = hz;
            dm.dmFields = 0x00400000; // DM_DISPLAYFREQUENCY
            int rc = ChangeDisplaySettingsEx(displayDeviceName, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
            if (rc == DISP_CHANGE_SUCCESSFUL)
            {
                message = displayDeviceName + " refresh rate set to " + hz + " Hz.";
                return true;
            }
            message = "Refresh rate change failed (code " + rc + ").";
            return false;
        }

        public static List<ColorProfileItem> GetColorProfiles()
        {
            var list = new List<ColorProfileItem>();
            string colorDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"spool\drivers\color");
            if (!Directory.Exists(colorDir)) return list;

            string[] files = Directory.GetFiles(colorDir, "*.ic*");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string f in files)
            {
                string fn = Path.GetFileName(f);
                if (fn.Equals("RSWOP.icm", StringComparison.OrdinalIgnoreCase)) continue;
                string name = Path.GetFileNameWithoutExtension(fn);
                list.Add(new ColorProfileItem { FileName = fn, DisplayName = name, FullPath = f });
            }
            return list;
        }

        public static string GetCurrentColorProfile(string displayDeviceName)
        {
            try
            {
                string devKey = GetMonitorDeviceKey(displayDeviceName);
                uint cb = 0;
                WcsGetDefaultColorProfileSize(WCS_PROFILE_MANAGEMENT_SCOPE_CURRENT_USER, devKey, CPT_ICC, CPST_NONE, 0, out cb);
                if (cb > 0)
                {
                    var sb = new StringBuilder((int)cb);
                    if (WcsGetDefaultColorProfile(WCS_PROFILE_MANAGEMENT_SCOPE_CURRENT_USER, devKey, CPT_ICC, CPST_NONE, 0, cb, sb))
                        return Path.GetFileName(sb.ToString());
                }
            }
            catch { }
            return "";
        }

        public static bool ApplyColorProfile(string displayDeviceName, string profileFileName, out string message)
        {
            try
            {
                string devKey = GetMonitorDeviceKey(displayDeviceName);
                WcsSetUsePerUserProfiles(devKey, 0x6D6E7472u, true);
                WcsAssociateColorProfileWithDevice(WCS_PROFILE_MANAGEMENT_SCOPE_CURRENT_USER, profileFileName, devKey);
                bool ok = WcsSetDefaultColorProfile(WCS_PROFILE_MANAGEMENT_SCOPE_CURRENT_USER, devKey, CPT_ICC, CPST_NONE, 0, profileFileName);
                if (!ok)
                {
                    ok = WcsSetDefaultColorProfile(WCS_PROFILE_MANAGEMENT_SCOPE_CURRENT_USER, devKey, CPT_ICC, CPST_RGB_WORKING_SPACE, 0, profileFileName);
                }
                if (ok)
                {
                    message = "Display profile set to " + Path.GetFileNameWithoutExtension(profileFileName);
                    return true;
                }
                message = "WCS rejected profile (err " + Marshal.GetLastWin32Error() + ").";
                return false;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
        }

        private static bool TryFindPathForDisplay(string displayDeviceName, out DISPLAYCONFIG_PATH_INFO found)
        {
            found = new DISPLAYCONFIG_PATH_INFO();
            if (string.IsNullOrEmpty(displayDeviceName)) displayDeviceName = GetPreferredDisplayName();
            DISPLAYCONFIG_PATH_INFO[] paths;
            if (!TryGetActivePaths(out paths) || paths.Length == 0) return false;

            for (int i = 0; i < paths.Length; i++)
            {
                string gdi = GetSourceGdiName(paths[i]);
                if (gdi.Equals(displayDeviceName, StringComparison.OrdinalIgnoreCase))
                {
                    found = paths[i];
                    return true;
                }
            }
            found = paths[0];
            return true;
        }

        public static bool GetHdrState(string displayDeviceName, out bool supported, out bool enabled)
        {
            supported = false;
            enabled = false;
            try
            {
                DISPLAYCONFIG_PATH_INFO path;
                if (!TryFindPathForDisplay(displayDeviceName, out path)) return false;

                var info = new DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO();
                info.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO;
                info.header.size = Marshal.SizeOf(info);
                info.header.adapterId = path.targetInfo.adapterId;
                info.header.id = path.targetInfo.id;

                if (DisplayConfigGetDeviceInfo(ref info) == 0)
                {
                    supported = (info.value & 1u) != 0;
                    enabled = (info.value & 2u) != 0;
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static bool SetHdrState(string displayDeviceName, bool enable, out string message)
        {
            try
            {
                DISPLAYCONFIG_PATH_INFO path;
                if (!TryFindPathForDisplay(displayDeviceName, out path))
                {
                    message = "No active display path found.";
                    return false;
                }

                var req = new DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE();
                req.header.type = DISPLAYCONFIG_DEVICE_INFO_SET_ADVANCED_COLOR_STATE;
                req.header.size = Marshal.SizeOf(req);
                req.header.adapterId = path.targetInfo.adapterId;
                req.header.id = path.targetInfo.id;
                req.value = enable ? 1u : 0u;

                int rc = DisplayConfigSetDeviceInfo(ref req);
                if (rc == 0)
                {
                    message = displayDeviceName + (enable ? ": HDR Enabled" : ": HDR Disabled");
                    return true;
                }
                message = "HDR toggle failed (code " + rc + ").";
                return false;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
        }

        public static int GetBrightness()
        {
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                using (var c = s.Get())
                {
                    foreach (ManagementObject o in c)
                    {
                        using (o) { return Convert.ToInt32(o["CurrentBrightness"]); }
                    }
                }
            }
            catch { }
            return -1;
        }

        public static bool SetBrightness(int percent)
        {
            percent = AppSettings.Clamp(percent, 0, 100);
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods"))
                using (var c = s.Get())
                {
                    foreach (ManagementObject o in c)
                    {
                        using (o)
                        {
                            o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)percent });
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }
    }
}
