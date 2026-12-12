# SpectreHelper

A lightweight, native Windows system-tray utility (**~102 KB**, zero Electron/WebView2, zero external dependencies) designed to replace **myHP**, **HP Command Center**, and **Spectre Control** on HP Spectre laptops (built and verified on an **HP Spectre x360 14-eu0xxx**, Board `8C15`, BIOS `F.16`).

> Built with the help of **Gemini Neon**.

---

## Why SpectreHelper Exists

1. **Replaces bloated HP software:** HP's official **myHP** app uses a heavy WebView2/Electron interface and runs ~9 background services (`HPAppHelperCap`, `HPSysInfoCap`, `HPDCService`, `HpTouchpointAnalyticsService`, `hp-one-agent-service`, etc.) just to change thermal profiles, OLED color presets, touchpad gestures, and BIOS toggles.
2. **Fixes the "stuck in manual fan mode" problem:** Utilities like *Spectre Control* can set manual fan speeds via HP's BIOS WMI interface (`0x20008 / 0x2E`), but send no reset command when you switch back to Automatic — forcing you to restart your laptop to get normal fan control back. **SpectreHelper** fixes this in two ways:
   - Sending HP's BIOS auto-release and thermal profile commands directly (no restart needed).
   - Providing a built-in, customizable **Smart Auto Fan Curve** with temperature hysteresis.

---

## How It Works (Big Picture)

Instead of routing requests through heavy HP background services, **SpectreHelper** compiles into a single native `.exe` that talks directly to your laptop's firmware and Windows APIs:

```mermaid
flowchart LR
    UI["SpectreHelper.exe (~102 KB Tray App)"]

    UI -->|"WMI root\wmi hpqBIntM"| BIOS["HP BIOS Thermal & Dual Fans"]
    UI -->|"WMI root\HP\InstrumentedBIOS"| BIOSSet["BIOS Toggles (Fan Always On, Battery, Fn Keys)"]
    UI -->|"Win32 IOCTL 0x9C41204C/50"| TP["ELAN / Synaptics Haptic Touchpad"]
    UI -->|"WCS + DisplayConfig + DevMode"| DISP["OLED Color Profiles, 60/120Hz, HDR, Brightness"]
    UI -->|"Windows Core Audio COM"| AUD["Speakers, Mic Mute, DTS/APO Enhancements"]
    UI -->|"WH_KEYBOARD_LL Hook"| KEYS["HP Programmable Key & ELAN MPP 2.0 Pen"]
    UI -->|"ServiceController + schtasks"| SVC["Reversible HP Bloat Manager & Silent Startup"]
```

### Before vs. After

| | Stock HP Stack (`myHP` + `Spectre Control`) | `SpectreHelper` |
| --- | --- | --- |
| **Memory / Footprint** | Hundreds of MB + WebView2 + 9 always-on services | Single ~102 KB `.exe`, ~15–25 MB RAM, ~0% idle CPU |
| **Return to Auto Fans** | Requires full PC restart | **BIOS Auto (No Reboot)** + **Smart Auto Fan Curve** |
| **All-in-One Controls** | Split across `myHP`, `HP Programmable Key`, `Spectre Control` | One compact tray popup anchored near your clock |
| **Startup Elevation** | Manual UAC prompts or heavy OEM services | Optional 1-click Task Scheduler logon task (Admin, zero UAC prompts) |

---

## How Automatic Fan Control Works

SpectreHelper gives you **two** automatic fan options in the **Thermal** tab, plus manual linked/separate dual-fan sliders:

```mermaid
flowchart TD
    Pick["Choose Fan Mode in Thermal Tab"]

    Pick -->|"BIOS Auto (No Reboot)"| S1["1. Clear Max Fan flag (0x20008 / 0x27 = 0)"]
    S1 --> S2["2. Send Auto Sentinel (0x20008 / 0x2E = 0xFF, 0xFF)"]
    S2 --> S3["3. Re-enable BIOS Thermal Policy (0x20008 / 0x1A)"]
    S3 --> S4["4. Re-apply HP System Control Mode (Cmd 2 / 0x4C)"]
    S4 --> DoneBios["EC / BIOS resumes native automatic fan control"]

    Pick -->|"Smart Auto Curve"| Poll["Poll CPU Temp & Load every 2s"]
    Poll --> Interp["Interpolate 5-point draggable curve (30C - 100C)"]
    Interp --> Hyst{"Temp rising or dropped past hysteresis?"}
    Hyst -->|"Yes (or 60s keep-alive)"| Write["Write Fan 1 & Fan 2 levels (0x20008 / 0x2E)"]
    Hyst -->|"No"| Wait["Hold current speed smoothly (no fan hunting)"]
    Write --> Poll
    Wait --> Poll
```

- **BIOS Auto (No Reboot):** Hands fan speed management back to HP's Embedded Controller (EC) using the same `Command 2 / 0x4C` thermal profile command that `myHP` uses, combined with the `0x20008` auto-release sequence. You can click **BIOS Auto-Reset Diagnostics** inside the app to inspect live BIOS return codes on your exact firmware.
- **Smart Auto Curve:** If you want quieter idle behavior, more aggressive cooling under load, or your specific BIOS version refuses to release `0x2E` until reboot, **Smart Auto Curve** smoothly adjusts both fans based on live CPU temperature with configurable hysteresis (default `3°C`) so fans ramp up quickly under load without constantly pulsing up and down.
- **Sleep / Wake Persistence:** Automatically re-applies your chosen thermal profile, fan mode, and CPU boost policy after booting or waking from sleep.

---

## Easy Installation Guide

You do **not** need Visual Studio or any `.NET SDK` download — SpectreHelper builds using the C# compiler (`csc.exe`) that is already built into Windows 10 and 11.

```mermaid
flowchart LR
    Step1["1. Clone or Download ZIP"] --> Step2["2. Run build.ps1"]
    Step2 --> Step3["3. Launch bin\SpectreHelper.exe"]
    Step3 --> Step4["4. Click Elevate (Admin)"]
    Step4 --> Step5["5. Optional: Enable Silent Startup & Disable HP Bloat"]
```

### Step 1 — Download the Code

**Option A (Using Git):**
```powershell
git clone https://github.com/asilabdul/SpectreHelper.git
cd SpectreHelper
```

**Option B (No Git needed):**
1. Click the green **Code** button on GitHub → **Download ZIP**.
2. Extract the ZIP folder anywhere permanent (for example, `C:\Tools\SpectreHelper`).
3. Open **PowerShell** inside that extracted folder (Shift + Right-Click in the folder → *Open PowerShell window here* / *Open in Terminal*).

### Step 2 — Build `SpectreHelper.exe`

Run this single command in PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

In about 2 seconds, it compiles `bin\SpectreHelper.exe` (~102 KB).

### Step 3 — Run & Elevate

1. Double-click `bin\SpectreHelper.exe` (or run `.\bin\SpectreHelper.exe` in PowerShell).
2. Click the **Elevate (Admin)** button in the top-right corner of the app window.
   - *Why Admin?* Windows requires Administrator access for HP's BIOS WMI mailbox (`hpqBIntM`), BIOS settings writes, battery wear WMI, and stopping HP services.
   - *What works without Admin?* Haptic touchpad edge gestures, OLED color profiles, refresh rate switching, HDR, brightness, audio/mic control, and keyboard/pen remapping.

### Step 4 — Optional: Silent Startup & Disabling `myHP` Bloat

1. Open the **HP Bloat** tab inside SpectreHelper.
2. Check **Run SpectreHelper at Windows logon as Admin (Silent — zero UAC prompts!)**. This creates a Windows Scheduled Task (`SpectreHelperStartup`) that launches SpectreHelper minimized in your system tray (`--tray`) on every login with full BIOS access and no UAC popup.
3. Once you've confirmed everything works for your laptop, click **Stop & Disable HP Bloat Services** to disable HP's 9 background services. *(Completely reversible anytime with the **Restore HP Services** button.)*

---

## Feature & Hardware Reference

| Tab | What You Can Control | Underlying Interface |
| --- | --- | --- |
| **Thermal** | HP BIOS Thermal Modes (*Smart Sense, Balanced, Performance, Cool, Quiet, Power Saver*), automatic **AC → Performance / Battery → Smart Sense** switching on plug/unplug, **BIOS Auto (No Reboot)**, draggable 5-point **Smart Auto Curve** + hysteresis, Manual Linked/Separate fan sliders, **CPU Max Performance** toggle, live BIOS Diagnostics | `root\wmi` `hpqBIntM` (`Cmd 1/2 Type 0x4C`, `Cmd 0x20008 Types 0x10/0x1A/0x27/0x2D/0x2E/0x2F`) + `powercfg.exe` |
| **Display** | Instant refresh-rate switcher (`60 Hz` / `120 Hz` / supported modes), installed OLED `.icm`/`.icc` color profiles (*Native, sRGB, Display P3, Adobe RGB, Low Blue Light*, etc.), **HDR** toggle, internal panel brightness | `EnumDisplaySettingsEx` / `ChangeDisplaySettingsEx`, `mscms.dll` (WCS), `DisplayConfig`, `WmiMonitorBrightnessMethods` |
| **Battery** | Live charge %, AC/DC watts, voltage, battery health % (design vs. full capacity), cycle count, direct BIOS toggles (*Adaptive Battery Extender*, *Fan Always On*, *Action Keys Fn Mode*, *Intel Hyper-Threading*) | `root\HP\InstrumentedBIOS` (`HP_BIOSEnumeration` & `HP_BIOSSettingInterface`), `root\wmi` Battery classes |
| **Audio/Pad** | **ELAN / Synaptics Haptic Touchpad Edge Gestures** (volume/brightness swipe) toggle, master speaker & microphone volume/mute, Audio Enhancements (`DTS/APO` SysFx) toggle, quick launch for DTS Sound Unbound & Windows Studio Effects | Direct Win32 `DeviceIoControl` on `\\.\ETDPTP` / `\\.\SYNTP` (`0x9C41204C` / `0x9C412050`), Windows Core Audio COM (`IAudioEndpointVolume`) |
| **Keys/Pen** | 1-click **Capture HP Key** (+ `Shift`/`Ctrl`/`Alt` combos) & **ELAN MPP 2.0 Pen Top Button** (`Win+F20` single, `Win+F19` double, `Win+F18` hold) mapped to launch apps, send keystrokes, type text, or trigger SpectreHelper actions | Low-level Windows keyboard hook (`WH_KEYBOARD_LL`) |
| **HP Bloat** | Silent Admin startup task toggle, auto-reapply on boot/wake, live list of HP background services with 1-click **Stop & Disable** and **Restore** | `ServiceController` / `sc.exe`, `schtasks.exe` |

---

## Requirements & Compatibility

- **OS:** Windows 10 or Windows 11 (x64)
- **Hardware:** Tested and verified on **HP Spectre x360 2-in-1 Laptop 14-eu0xxx** (Board `8C15`, BIOS `F.16`). Likely compatible with other modern HP Spectre, Envy, Omen, and Victus laptops exposing `hpqBIntM` and `root\HP\InstrumentedBIOS`.
- **Command-line flag:** Launch with `--tray` to start minimized in the system tray.
- **Configuration file:** Stored automatically at `C:\ProgramData\SpectreHelper\config.ini` (or `%LocalAppData%\SpectreHelper\config.ini` when run non-elevated).

---

## Disclaimer

SpectreHelper interacts directly with HP BIOS WMI interfaces, hardware drivers, and Windows services. Use at your own risk, and always keep an eye on CPU temperatures under heavy load when using custom manual fan speeds or curves.
