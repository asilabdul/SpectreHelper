# SpectreHelper

A lightweight, native Windows system-tray utility (~100 KB, zero Electron/WebView2, zero external dependencies) designed to replace **myHP**, **HP Command Center**, and **Spectre Control** on modern HP Spectre laptops (built and verified on an **HP Spectre x360 14-eu0xxx**, Board `8C15`, BIOS `F.16`).

> Built with the help of **Gemini Neon**.

---

## Why It Was Made

1. **Replacing bloated OEM software:** HP's official **myHP** app ships with WebView2/Electron overhead and ~9 always-on background services (`HPAppHelperCap`, `HPSysInfoCap`, `HPDCService`, `HpTouchpointAnalyticsService`, `hp-one-agent-service`, etc.) just to toggle thermal profiles, display color modes, touchpad edge gestures, and hardware settings.
2. **Solving the "stuck in manual fan control" problem:** Lightweight fan utilities like *Spectre Control* send direct manual fan levels via HP's WMI BIOS command `0x20008 / 0x2E` (`SetFanLevel`), but send no command when switching back to Automatic — forcing a full PC restart to restore normal fan behavior. **SpectreHelper** solves this both by invoking HP's BIOS thermal/auto-release commands directly **and** by including a built-in temperature-driven **Smart Auto Fan Curve** with hysteresis.

---

## How It Works

SpectreHelper is compiled with Windows' built-in .NET Framework 4.x C# compiler (`csc.exe`) into a single self-contained x64 executable that talks directly to your laptop's native hardware interfaces — no HP helper services required:

| Module | Underlying Hardware / Windows Interface | What It Controls |
| --- | --- | --- |
| **Thermal Modes** (`HpBios.cs`) | `root\wmi` → `hpqBIntM` (`Command 1/2`, `CommandType 0x4C`) | Switches native HP BIOS thermal profiles (**Smart Sense**, **Balanced**, **Performance**, **Cool**, **Quiet**, **Power Saver**) — the exact WMI mailbox command used by `myHP` |
| **Fan Control & Auto Reset** (`HpBios.cs`, `FanCurveEngine.cs`) | `root\wmi` → `hpqBIntM` (`Command 0x20008`: `0x10` FanCount, `0x2D` FanRPM, `0x2E` SetFanLevel, `0x27` MaxFan, `0x1A` Policy) | Dual-fan RPM telemetry, manual linked/separate speed sliders, multi-stage **BIOS Auto (No Reboot)** release sequence, plus a built-in **Smart Auto Fan Curve** (draggable 5-point temp-to-RPM curve with hysteresis and keep-alive) |
| **CPU Performance** (`HpBios.cs`) | Windows `powercfg.exe` | Unlocks/toggles aggressive CPU turbo boost & processor performance policy on AC power |
| **Display Control** (`DisplayController.cs`) | `mscms.dll` (WCS), `EnumDisplaySettingsEx` / `ChangeDisplaySettingsEx`, `DisplayConfig`, `WmiMonitorBrightnessMethods` | Switches installed OLED `.icm`/`.icc` color profiles (`Native`, `sRGB`, `Display P3`, `Adobe RGB`, `Low Blue Light`, etc.) without `HPDCService`, toggles refresh rate (`60 Hz` / `120 Hz` / supported modes), toggles **HDR**, and adjusts panel brightness |
| **Battery & BIOS Toggles** (`BatteryBiosController.cs`) | `root\HP\InstrumentedBIOS` (`HP_BIOSEnumeration` & `HP_BIOSSettingInterface`), `root\wmi` Battery classes | Live charge %, watts, wear/health %, cycle count, plus direct BIOS writes for **Adaptive Battery Extender**, **Fan Always On**, **Action Keys (Fn) Mode**, and **Intel Hyper-Threading** |
| **Haptic Touchpad Edge Gestures** (`TouchpadController.cs`) | Direct Win32 `CreateFile` + `DeviceIoControl` on `\\.\ETDPTP` (ELAN) / `\\.\SYNTP` (Synaptics) | Toggles HP haptic touchpad edge volume/brightness swipe gestures using IOCTLs `0x9C41204C` (Get) / `0x9C412050` (Set) — no `myHP` or admin needed |
| **Audio Control** (`AudioController.cs`) | Windows Core Audio COM (`IMMDeviceEnumerator`, `IAudioEndpointVolume`) & Endpoint `FxProperties` | Output & microphone volume/mute, Audio Enhancements (`DTS/APO` SysFx) toggle, and quick launchers for DTS Sound Unbound & Windows Studio Effects |
| **Programmable Key & Pen** (`HotkeyPenController.cs`) | Low-level Windows keyboard hook (`WH_KEYBOARD_LL`) | Remaps the HP Programmable Key (with 1-click key capture + `Shift`/`Ctrl`/`Alt` combos) and MPP 2.0 ELAN pen top-button clicks (`Win+F20`, `Win+F19`, `Win+F18`) to launch apps, send keystrokes, type text, or trigger SpectreHelper actions |
| **HP Bloat Manager & Startup** (`BloatManager.cs`) | `ServiceController` / `sc.exe` & `schtasks.exe` | Reversible 1-click **Stop & Disable** / **Restore** for HP background services, plus a 1-click silent Administrator logon task (`--tray`, zero UAC prompts on boot) |

---

## Requirements

- Windows 10 / 11 (x64)
- Compatible HP laptop with the `hpqBIntM` BIOS WMI interface (tested on **HP Spectre x360 2-in-1 Laptop 14-eu0xxx**; may also work on other modern HP Spectre, Envy, Omen, and Victus models)
- Administrator privileges for BIOS WMI thermal/fan control, BIOS toggles, battery wear WMI, and managing HP services (touchpad gestures, display profiles, refresh rate, HDR, audio, and hotkeys work even without elevation)

---

## Building from Source

No Visual Studio or .NET SDK download is required — Windows ships with the .NET Framework 4.x compiler (`csc.exe`):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This compiles `bin\SpectreHelper.exe` (~102 KB).

---

## Usage

1. Run `bin\SpectreHelper.exe` (use `--tray` to start minimized in the system tray).
2. Click **Elevate (Admin)** in the top-right corner to unlock BIOS WMI fan/thermal control and BIOS hardware toggles.
3. In the **Thermal** tab:
   - Pick an **HP BIOS Thermal Mode** (`Smart Sense`, `Balanced`, `Performance`, `Cool`, `Quiet`, `Power Saver`).
   - Choose **BIOS Auto (No Reboot)** to hand fan control back to BIOS, **Smart Auto Curve** for custom temperature-driven fan speeds with hysteresis, or **Manual** sliders.
   - Use **BIOS Auto-Reset Diagnostics** to inspect live WMI return codes on your exact firmware.
4. Once satisfied, open the **HP Bloat** tab to enable **Silent Admin Startup** and safely disable HP's background services (fully reversible at any time).

---

## Disclaimer

This tool communicates directly with HP BIOS WMI interfaces and hardware drivers. Use at your own risk — always verify temperatures under load when configuring custom manual fan speeds or curves.
