using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SpectreHelper.Native
{
    public class AudioState
    {
        public string OutputDeviceName;
        public int OutputVolumePct;
        public bool OutputMuted;
        public string InputDeviceName;
        public int InputVolumePct;
        public bool InputMuted;
        public bool AudioEnhancementsEnabled;
        public bool HasDts;

        public AudioState()
        {
            OutputDeviceName = "Default Output";
            InputDeviceName = "Default Microphone";
        }
    }

    public static class AudioController
    {
        private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
        private enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject { }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IntPtr ppDevices);
            int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            int OpenPropertyStore(uint stgmAccess, out IPropertyStore ppProperties);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            int GetState(out uint pdwState);
        }

        [Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            int GetCount(out uint cProps);
            int GetAt(uint iProp, out PROPERTYKEY pkey);
            int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
            int SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
            int Commit();
        }

        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr pNotify);
            int UnregisterControlChangeNotify(IntPtr pNotify);
            int GetChannelCount(out uint pnChannelCount);
            int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
            int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
            int GetMasterVolumeLevel(out float pfLevelDB);
            int GetMasterVolumeLevelScalar(out float pfLevel);
            int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
            int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
            int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct PROPVARIANT
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public IntPtr ptrVal;
            [FieldOffset(8)] public uint uintVal;
        }

        private static readonly Guid IID_IAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        private static readonly PROPERTYKEY PKEY_Device_FriendlyName = new PROPERTYKEY
        {
            fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
            pid = 14
        };

        private static IMMDevice GetDefaultDevice(EDataFlow flow)
        {
            var enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
            IMMDevice dev;
            int hr = enumerator.GetDefaultAudioEndpoint(flow, ERole.eMultimedia, out dev);
            Marshal.ReleaseComObject(enumerator);
            return hr == 0 ? dev : null;
        }

        private static string GetDeviceName(IMMDevice dev)
        {
            if (dev == null) return "None";
            try
            {
                IPropertyStore store;
                if (dev.OpenPropertyStore(0, out store) == 0 && store != null)
                {
                    var key = PKEY_Device_FriendlyName;
                    PROPVARIANT pv;
                    if (store.GetValue(ref key, out pv) == 0 && pv.vt == 31 && pv.ptrVal != IntPtr.Zero)
                    {
                        string name = Marshal.PtrToStringUni(pv.ptrVal);
                        Marshal.ReleaseComObject(store);
                        return name;
                    }
                    Marshal.ReleaseComObject(store);
                }
            }
            catch { }
            return "Audio Device";
        }

        private static string GetEndpointGuid(IMMDevice dev)
        {
            if (dev == null) return "";
            try
            {
                string id;
                if (dev.GetId(out id) == 0 && !string.IsNullOrEmpty(id))
                {
                    int idx = id.LastIndexOf('.');
                    return idx >= 0 ? id.Substring(idx + 1) : id;
                }
            }
            catch { }
            return "";
        }

        public static AudioState GetState()
        {
            var st = new AudioState();
            try
            {
                var render = GetDefaultDevice(EDataFlow.eRender);
                if (render != null)
                {
                    st.OutputDeviceName = GetDeviceName(render);
                    object o;
                    Guid iid = IID_IAudioEndpointVolume;
                    if (render.Activate(ref iid, 23, IntPtr.Zero, out o) == 0)
                    {
                        var vol = (IAudioEndpointVolume)o;
                        float scalar; bool muted;
                        vol.GetMasterVolumeLevelScalar(out scalar);
                        vol.GetMute(out muted);
                        st.OutputVolumePct = (int)Math.Round(scalar * 100.0f);
                        st.OutputMuted = muted;
                        Marshal.ReleaseComObject(vol);
                    }
                    st.AudioEnhancementsEnabled = ReadSysFxEnabled("Render", GetEndpointGuid(render));
                    Marshal.ReleaseComObject(render);
                }

                var cap = GetDefaultDevice(EDataFlow.eCapture);
                if (cap != null)
                {
                    st.InputDeviceName = GetDeviceName(cap);
                    object o;
                    Guid iid = IID_IAudioEndpointVolume;
                    if (cap.Activate(ref iid, 23, IntPtr.Zero, out o) == 0)
                    {
                        var vol = (IAudioEndpointVolume)o;
                        float scalar; bool muted;
                        vol.GetMasterVolumeLevelScalar(out scalar);
                        vol.GetMute(out muted);
                        st.InputVolumePct = (int)Math.Round(scalar * 100.0f);
                        st.InputMuted = muted;
                        Marshal.ReleaseComObject(vol);
                    }
                    Marshal.ReleaseComObject(cap);
                }

                // Check if DTS APO4x / Sound Unbound is present
                using (var rk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\DTS"))
                {
                    st.HasDts = (rk != null);
                }
            }
            catch { }
            return st;
        }

        public static bool SetOutputVolume(int pct)
        {
            return SetEndpointVolume(EDataFlow.eRender, pct);
        }

        public static bool SetInputVolume(int pct)
        {
            return SetEndpointVolume(EDataFlow.eCapture, pct);
        }

        public static bool SetOutputMute(bool mute)
        {
            return SetEndpointMute(EDataFlow.eRender, mute);
        }

        public static bool SetInputMute(bool mute)
        {
            return SetEndpointMute(EDataFlow.eCapture, mute);
        }

        public static bool ToggleMicMute(out bool newMuted)
        {
            var st = GetState();
            newMuted = !st.InputMuted;
            return SetInputMute(newMuted);
        }

        private static bool SetEndpointVolume(EDataFlow flow, int pct)
        {
            pct = AppSettings.Clamp(pct, 0, 100);
            try
            {
                var dev = GetDefaultDevice(flow);
                if (dev == null) return false;
                object o;
                Guid iid = IID_IAudioEndpointVolume;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) == 0)
                {
                    var vol = (IAudioEndpointVolume)o;
                    Guid ctx = Guid.Empty;
                    vol.SetMasterVolumeLevelScalar(pct / 100.0f, ref ctx);
                    Marshal.ReleaseComObject(vol);
                    Marshal.ReleaseComObject(dev);
                    return true;
                }
                Marshal.ReleaseComObject(dev);
            }
            catch { }
            return false;
        }

        private static bool SetEndpointMute(EDataFlow flow, bool mute)
        {
            try
            {
                var dev = GetDefaultDevice(flow);
                if (dev == null) return false;
                object o;
                Guid iid = IID_IAudioEndpointVolume;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) == 0)
                {
                    var vol = (IAudioEndpointVolume)o;
                    Guid ctx = Guid.Empty;
                    vol.SetMute(mute, ref ctx);
                    Marshal.ReleaseComObject(vol);
                    Marshal.ReleaseComObject(dev);
                    return true;
                }
                Marshal.ReleaseComObject(dev);
            }
            catch { }
            return false;
        }

        private static bool ReadSysFxEnabled(string direction, string guid)
        {
            if (string.IsNullOrEmpty(guid)) return true;
            try
            {
                string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\" + direction + @"\" + guid + @"\FxProperties";
                using (var rk = Registry.LocalMachine.OpenSubKey(path))
                {
                    if (rk != null)
                    {
                        object v = rk.GetValue("{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5");
                        if (v != null && Convert.ToInt32(v) == 1) return false; // 1 = Disable_SysFx
                    }
                }
            }
            catch { }
            return true;
        }

        public static bool SetSysFxEnabled(bool enable, out string message)
        {
            try
            {
                var render = GetDefaultDevice(EDataFlow.eRender);
                if (render == null) { message = "No default speaker found."; return false; }
                string guid = GetEndpointGuid(render);
                Marshal.ReleaseComObject(render);

                string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + guid + @"\FxProperties";
                using (var rk = Registry.LocalMachine.OpenSubKey(path, true))
                {
                    if (rk == null) { message = "Cannot open FxProperties (Admin required)."; return false; }
                    rk.SetValue("{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5", enable ? 0 : 1, RegistryValueKind.DWord);
                }
                message = enable ? "Audio Enhancements (DTS/APO) enabled." : "Audio Enhancements bypassed (raw output).";
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                message = "Admin rights required to toggle Audio Enhancements.";
                return false;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
        }

        public static void OpenSoundSettings()
        {
            try { Process.Start("ms-settings:sound"); } catch { }
        }

        public static void OpenDtsApp()
        {
            try
            {
                Process.Start("explorer.exe", "shell:AppsFolder\\DTSInc.DTSSoundUnbound_t5j2fzbtdg37r!App");
            }
            catch
            {
                OpenSoundSettings();
            }
        }
    }
}
