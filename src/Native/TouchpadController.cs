using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SpectreHelper.Native
{
    public static class TouchpadController
    {
        private const uint GENERIC_READ = 0x80000000u;
        private const uint GENERIC_WRITE = 0x40000000u;
        private const uint OPEN_EXISTING = 3;

        // Exact IOCTL codes extracted from HP.TouchpadGestureCore.TouchpadController
        private const uint IOCTL_HP_APP_GET_HAPTIC_SCROLL_ON_OFF = 0x9C41204Cu;
        private const uint IOCTL_HP_APP_SET_HAPTIC_SCROLL_ON_OFF = 0x9C412050u;

        private const string ELAN_TP = @"\\.\ETDPTP";
        private const string SYNAPTICS_TP = @"\\.\SYNTP";

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern SafeFileHandle CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            SafeFileHandle hDevice,
            uint dwIoControlCode,
            IntPtr lpInBuffer,
            uint nInBufferSize,
            out byte lpOutBuffer,
            uint nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            SafeFileHandle hDevice,
            uint dwIoControlCode,
            ref byte lpInBuffer,
            uint nInBufferSize,
            IntPtr lpOutBuffer,
            uint nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        private static SafeFileHandle OpenTouchpad(out string vendor)
        {
            var h = CreateFile(ELAN_TP, GENERIC_READ | GENERIC_WRITE, 0, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (!h.IsInvalid)
            {
                vendor = "ELAN Haptic Precision Touchpad";
                return h;
            }
            h.Dispose();

            h = CreateFile(SYNAPTICS_TP, GENERIC_READ | GENERIC_WRITE, 0, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (!h.IsInvalid)
            {
                vendor = "Synaptics Touchpad";
                return h;
            }
            h.Dispose();

            vendor = "Not detected";
            return null;
        }

        public static bool TryGetEdgeGestures(out bool enabled, out string vendor, out string error)
        {
            enabled = false;
            error = "";
            using (var h = OpenTouchpad(out vendor))
            {
                if (h == null || h.IsInvalid)
                {
                    error = "Haptic touchpad driver device not found.";
                    return false;
                }
                byte val = 0;
                uint bytesRet = 0;
                bool ok = DeviceIoControl(h, IOCTL_HP_APP_GET_HAPTIC_SCROLL_ON_OFF, IntPtr.Zero, 0, out val, 1, out bytesRet, IntPtr.Zero);
                if (!ok)
                {
                    error = "IOCTL get failed (err " + Marshal.GetLastWin32Error() + ").";
                    return false;
                }
                enabled = (val == 1);
                return true;
            }
        }

        public static bool SetEdgeGestures(bool enable, out string message)
        {
            string vendor;
            using (var h = OpenTouchpad(out vendor))
            {
                if (h == null || h.IsInvalid)
                {
                    message = "Haptic touchpad driver device not found.";
                    return false;
                }
                byte val = enable ? (byte)1 : (byte)0;
                uint bytesRet = 0;
                bool ok = DeviceIoControl(h, IOCTL_HP_APP_SET_HAPTIC_SCROLL_ON_OFF, ref val, 1, IntPtr.Zero, 0, out bytesRet, IntPtr.Zero);
                if (!ok)
                {
                    message = "IOCTL set failed (err " + Marshal.GetLastWin32Error() + ").";
                    return false;
                }
                message = enable
                    ? "Touchpad edge volume/brightness gestures enabled (" + vendor + ")."
                    : "Touchpad edge volume/brightness gestures disabled.";
                return true;
            }
        }
    }
}
