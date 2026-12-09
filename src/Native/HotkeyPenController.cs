using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SpectreHelper.Native
{
    public class HotkeyPenController : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private IntPtr _hookId = IntPtr.Zero;
        private LowLevelKeyboardProc _proc;
        private AppSettings _settings;
        private bool _capturingKey;
        private Action<int, int> _onCaptured;

        public event Action<ActionBinding> BindingTriggered;

        public HotkeyPenController(AppSettings settings)
        {
            _settings = settings;
            _proc = HookCallback;
        }

        public void Start()
        {
            if (_hookId != IntPtr.Zero) return;
            using (var curProcess = Process.GetCurrentProcess())
            using (var curModule = curProcess.MainModule)
            {
                _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        public void Stop()
        {
            if (_hookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookId);
                _hookId = IntPtr.Zero;
            }
        }

        public void BeginCaptureKey(Action<int, int> onCaptured)
        {
            _onCaptured = onCaptured;
            _capturingKey = true;
        }

        public void CancelCaptureKey()
        {
            _capturingKey = false;
            _onCaptured = null;
        }

        private static bool IsDown(int vk)
        {
            return (GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
            {
                var info = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                int vk = (int)info.vkCode;
                int sc = (int)info.scanCode;

                // Ignore pure modifier keys during capture
                if (_capturingKey)
                {
                    bool isMod = (vk == 0x10 || vk == 0x11 || vk == 0x12 || vk == 0xA0 || vk == 0xA1 || vk == 0xA2 || vk == 0xA3 || vk == 0xA4 || vk == 0xA5 || vk == 0x5B || vk == 0x5C);
                    if (!isMod)
                    {
                        _capturingKey = false;
                        var cb = _onCaptured;
                        _onCaptured = null;
                        if (cb != null)
                        {
                            ThreadPool.QueueUserWorkItem(delegate { cb(vk, sc); });
                        }
                        return (IntPtr)1;
                    }
                }

                if (_settings != null && _settings.Bindings != null)
                {
                    bool ctrl = IsDown(0x11);  // VK_CONTROL
                    bool alt = IsDown(0x12);   // VK_MENU
                    bool shift = IsDown(0x10); // VK_SHIFT
                    bool win = IsDown(0x5B) || IsDown(0x5C);

                    for (int i = 0; i < _settings.Bindings.Count; i++)
                    {
                        ActionBinding b = _settings.Bindings[i];
                        if (b.ActionType == BindingActionType.None) continue;

                        bool isPen = b.Id.StartsWith("pen_");
                        if (isPen && !_settings.EnablePenHooks) continue;
                        if (!isPen && !_settings.EnableHotkeys) continue;

                        bool keyMatch = (b.VirtualKey > 0 && b.VirtualKey == vk)
                            || (b.VirtualKey == 0 && b.ScanCode > 0 && b.ScanCode == sc);
                        if (!keyMatch) continue;
                        if (b.ScanCode > 0 && b.VirtualKey > 0 && sc != b.ScanCode && !isPen) continue;

                        if (b.NeedCtrl != ctrl || b.NeedAlt != alt || b.NeedShift != shift || b.NeedWin != win)
                            continue;

                        var handler = BindingTriggered;
                        if (handler != null)
                        {
                            ActionBinding matched = b;
                            ThreadPool.QueueUserWorkItem(delegate { handler(matched); });
                        }
                        return (IntPtr)1; // swallow key so HP bloat doesn't also react
                    }
                }
            }
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        public static void ExecuteExternalAction(ActionBinding b)
        {
            if (b == null) return;
            try
            {
                if (b.ActionType == BindingActionType.LaunchApp && !string.IsNullOrWhiteSpace(b.ActionParam))
                {
                    var psi = new ProcessStartInfo(b.ActionParam.Trim());
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
                else if (b.ActionType == BindingActionType.KeySequence && !string.IsNullOrEmpty(b.ActionParam))
                {
                    Thread.Sleep(60);
                    SendKeys.SendWait(b.ActionParam);
                }
                else if (b.ActionType == BindingActionType.TypeText && !string.IsNullOrEmpty(b.ActionParam))
                {
                    Thread.Sleep(60);
                    string escaped = b.ActionParam
                        .Replace("{", "{{}").Replace("}", "{}}")
                        .Replace("+", "{+}").Replace("^", "{^}")
                        .Replace("%", "{%}").Replace("~", "{~}")
                        .Replace("(", "{(}").Replace(")", "{)}");
                    SendKeys.SendWait(escaped);
                }
            }
            catch { }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
