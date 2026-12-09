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

        // --- HDR (DisplayConfig) ---
        private const uint QDC_ONLY_ACTIVE_PATHS = 2;
        private const int DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO = 9;
        private const int DISPLAYCONFIG_DEVICE_INFO_SET_ADVANCED_COLOR_STATE = 10;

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

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO
        {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            public uint value; // bit 0: supported, bit 1: enabled, bit 2: wideColorEnforced, bit 3: forceDisabled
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
        private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO requestPacket);

        [DllImport("user32.dll")]
        private static extern int DisplayConfigSetDeviceInfo(ref DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE setPacket);

        public static string GetPrimaryDisplayName()
        {
            var dd = new DISPLAY_DEVICE();
            dd.cb = Marshal.SizeOf(dd);
            for (uint i = 0; EnumDisplayDevices(null, i, ref dd, 0); i++)
            {
                if ((dd.StateFlags & 4) != 0) // DISPLAY_DEVICE_PRIMARY_DEVICE
                    return dd.DeviceName;
                dd.cb = Marshal.SizeOf(dd);
            }
            return @"\\.\DISPLAY1";
        }

        public static string GetPrimaryMonitorDeviceKey()
        {
            string disp = GetPrimaryDisplayName();
            var mon = new DISPLAY_DEVICE();
            mon.cb = Marshal.SizeOf(mon);
            if (EnumDisplayDevices(disp, 0, ref mon, 0))
                return mon.DeviceKey;
            return disp;
        }

        public static int GetCurrentRefreshRate()
        {
            string disp = GetPrimaryDisplayName();
            var dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(dm);
            if (EnumDisplaySettingsEx(disp, ENUM_CURRENT_SETTINGS, ref dm, 0))
                return dm.dmDisplayFrequency;
            return 60;
        }

        public static List<int> GetSupportedRefreshRates()
        {
            var rates = new List<int>();
            string disp = GetPrimaryDisplayName();
            var cur = new DEVMODE();
            cur.dmSize = (short)Marshal.SizeOf(cur);
            if (!EnumDisplaySettingsEx(disp, ENUM_CURRENT_SETTINGS, ref cur, 0))
                return rates;

            var dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(dm);
            int idx = 0;
            while (EnumDisplaySettingsEx(disp, idx++, ref dm, 0))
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

        public static bool SetRefreshRate(int hz, out string message)
        {
            string disp = GetPrimaryDisplayName();
            var dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(dm);
            if (!EnumDisplaySettingsEx(disp, ENUM_CURRENT_SETTINGS, ref dm, 0))
            {
                message = "Could not query display settings.";
                return false;
            }
            dm.dmDisplayFrequency = hz;
            dm.dmFields = 0x00400000; // DM_DISPLAYFREQUENCY
            int rc = ChangeDisplaySettingsEx(disp, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
            if (rc == DISP_CHANGE_SUCCESSFUL)
            {
                message = "Refresh rate set to " + hz + " Hz.";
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

        public static string GetCurrentColorProfile()
        {
            try
            {
                string devKey = GetPrimaryMonitorDeviceKey();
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

        public static bool ApplyColorProfile(string profileFileName, out string message)
        {
            try
            {
                string devKey = GetPrimaryMonitorDeviceKey();
                // CLASS_MONITOR = 'mntr' = 0x6D6E7472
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

        public static bool GetHdrState(out bool supported, out bool enabled)
        {
            supported = false;
            enabled = false;
            try
            {
                uint pCount, mCount;
                if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out pCount, out mCount) != 0 || pCount == 0)
                    return false;
                var paths = new DISPLAYCONFIG_PATH_INFO[pCount];
                var modes = new DISPLAYCONFIG_MODE_INFO[mCount];
                if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pCount, paths, ref mCount, modes, IntPtr.Zero) != 0)
                    return false;

                var info = new DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO();
                info.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO;
                info.header.size = Marshal.SizeOf(info);
                info.header.adapterId = paths[0].targetInfo.adapterId;
                info.header.id = paths[0].targetInfo.id;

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

        public static bool SetHdrState(bool enable, out string message)
        {
            try
            {
                uint pCount, mCount;
                if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out pCount, out mCount) != 0 || pCount == 0)
                {
                    message = "No active display path found.";
                    return false;
                }
                var paths = new DISPLAYCONFIG_PATH_INFO[pCount];
                var modes = new DISPLAYCONFIG_MODE_INFO[mCount];
                if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pCount, paths, ref mCount, modes, IntPtr.Zero) != 0)
                {
                    message = "QueryDisplayConfig failed.";
                    return false;
                }

                var req = new DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE();
                req.header.type = DISPLAYCONFIG_DEVICE_INFO_SET_ADVANCED_COLOR_STATE;
                req.header.size = Marshal.SizeOf(req);
                req.header.adapterId = paths[0].targetInfo.adapterId;
                req.header.id = paths[0].targetInfo.id;
                req.value = enable ? 1u : 0u;

                int rc = DisplayConfigSetDeviceInfo(ref req);
                if (rc == 0)
                {
                    message = enable ? "HDR Enabled" : "HDR Disabled";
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
