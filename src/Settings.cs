using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SpectreHelper
{
    public enum FanControlMode
    {
        BiosAuto = 0,
        SmartCurve = 1,
        ManualLinked = 2,
        ManualSeparate = 3
    }

    public enum BiosThermalMode
    {
        Performance = 0,
        Balanced = 1,
        Cool = 2,
        Quiet = 3,
        PowerSaver = 4,
        SmartSense = 5,
        Silent = 6
    }

    public enum BindingActionType
    {
        None = 0,
        LaunchApp = 1,
        KeySequence = 2,
        TypeText = 3,
        CycleThermalMode = 4,
        ToggleAutoMaxFan = 5,
        ToggleRefreshRate = 6,
        ToggleMicMute = 7,
        OpenSpectreHelper = 8
    }

    public class CurvePoint
    {
        public int TempC;
        public int Level; // 0..51

        public CurvePoint(int tempC, int level)
        {
            TempC = tempC;
            Level = level;
        }
    }

    public class ActionBinding
    {
        public string Id;
        public string DisplayName;
        public int VirtualKey;     // e.g. 0x7B (F12) or custom captured VK
        public int ScanCode;       // optional scancode filter (0 = any)
        public bool NeedCtrl;
        public bool NeedAlt;
        public bool NeedShift;
        public bool NeedWin;
        public BindingActionType ActionType;
        public string ActionParam; // exe path, URL, SendKeys/keyseq, or text

        public ActionBinding()
        {
            Id = "";
            DisplayName = "";
            ActionParam = "";
        }

        public string HotkeyLabel()
        {
            var parts = new List<string>();
            if (NeedWin) parts.Add("Win");
            if (NeedCtrl) parts.Add("Ctrl");
            if (NeedAlt) parts.Add("Alt");
            if (NeedShift) parts.Add("Shift");
            if (VirtualKey > 0)
            {
                parts.Add(((System.Windows.Forms.Keys)VirtualKey).ToString());
            }
            else if (ScanCode > 0)
            {
                parts.Add(string.Format("SC:0x{0:X2}", ScanCode));
            }
            else
            {
                parts.Add("Unbound");
            }
            return string.Join("+", parts.ToArray());
        }
    }

    public class AppSettings
    {
        public static readonly string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "SpectreHelper");
        public static readonly string UserFallbackDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SpectreHelper");

        public BiosThermalMode ThermalMode;
        public bool AutoSwitchThermalOnPower;
        public BiosThermalMode AcThermalMode;
        public BiosThermalMode BatteryThermalMode;
        public FanControlMode FanMode;
        public int ManualFan1;
        public int ManualFan2;
        public bool CpuMaxPerformance;
        public int FanHysteresisC;
        public int FanPollSeconds;
        public int Fan2Offset;
        public bool ApplyOnStartup;
        public bool StartMinimized;
        public bool EnableHotkeys;
        public bool EnablePenHooks;
        public int ProgrammableKeyVk;
        public int ProgrammableKeyScan;
        public int WindowWidth;
        public int WindowHeight;
        public List<CurvePoint> Curve;
        public List<ActionBinding> Bindings;

        public AppSettings()
        {
            ThermalMode = BiosThermalMode.SmartSense;
            AutoSwitchThermalOnPower = true;
            AcThermalMode = BiosThermalMode.Performance;
            BatteryThermalMode = BiosThermalMode.SmartSense;
            FanMode = FanControlMode.BiosAuto;
            ManualFan1 = 28;
            ManualFan2 = 28;
            CpuMaxPerformance = false;
            FanHysteresisC = 3;
            FanPollSeconds = 2;
            Fan2Offset = 0;
            ApplyOnStartup = true;
            StartMinimized = false;
            EnableHotkeys = true;
            EnablePenHooks = true;
            ProgrammableKeyVk = 0x7B; // F12 default, user can re-capture HP key
            ProgrammableKeyScan = 0;
            WindowWidth = 0;
            WindowHeight = 0;

            Curve = DefaultCurve();
            Bindings = DefaultBindings();
        }

        public static List<CurvePoint> DefaultCurve()
        {
            return new List<CurvePoint>
            {
                new CurvePoint(45, 0),
                new CurvePoint(58, 22),
                new CurvePoint(70, 32),
                new CurvePoint(82, 42),
                new CurvePoint(92, 51)
            };
        }

        public static List<ActionBinding> DefaultBindings()
        {
            return new List<ActionBinding>
            {
                new ActionBinding { Id = "pk_plain", DisplayName = "HP Key (Plain)", VirtualKey = 0x7B, ActionType = BindingActionType.OpenSpectreHelper, ActionParam = "" },
                new ActionBinding { Id = "pk_shift", DisplayName = "Shift + HP Key", VirtualKey = 0x7B, NeedShift = true, ActionType = BindingActionType.CycleThermalMode, ActionParam = "" },
                new ActionBinding { Id = "pk_ctrl",  DisplayName = "Ctrl + HP Key",  VirtualKey = 0x7B, NeedCtrl = true,  ActionType = BindingActionType.ToggleAutoMaxFan, ActionParam = "" },
                new ActionBinding { Id = "pk_alt",   DisplayName = "Alt + HP Key",   VirtualKey = 0x7B, NeedAlt = true,   ActionType = BindingActionType.ToggleRefreshRate, ActionParam = "" },
                new ActionBinding { Id = "pen_single", DisplayName = "Pen Top Click (Single)", VirtualKey = 0x83, NeedWin = true, ActionType = BindingActionType.None, ActionParam = "" }, // Win+F20
                new ActionBinding { Id = "pen_double", DisplayName = "Pen Top Click (Double)", VirtualKey = 0x82, NeedWin = true, ActionType = BindingActionType.None, ActionParam = "" }, // Win+F19
                new ActionBinding { Id = "pen_long",   DisplayName = "Pen Top Press (Hold)",   VirtualKey = 0x81, NeedWin = true, ActionType = BindingActionType.None, ActionParam = "" }  // Win+F18
            };
        }

        public static string GetConfigPath()
        {
            try
            {
                if (!Directory.Exists(Dir)) Directory.CreateDirectory(Dir);
                string test = Path.Combine(Dir, ".write_test");
                File.WriteAllText(test, "ok");
                File.Delete(test);
                return Path.Combine(Dir, "config.ini");
            }
            catch
            {
                if (!Directory.Exists(UserFallbackDir)) Directory.CreateDirectory(UserFallbackDir);
                return Path.Combine(UserFallbackDir, "config.ini");
            }
        }

        public static AppSettings Load()
        {
            var s = new AppSettings();
            string path = File.Exists(Path.Combine(Dir, "config.ini"))
                ? Path.Combine(Dir, "config.ini")
                : Path.Combine(UserFallbackDir, "config.ini");

            if (!File.Exists(path)) return s;

            try
            {
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }

                s.ThermalMode = (BiosThermalMode)GetInt(map, "ThermalMode", (int)s.ThermalMode);
                s.AutoSwitchThermalOnPower = GetBool(map, "AutoSwitchThermalOnPower", s.AutoSwitchThermalOnPower);
                s.AcThermalMode = (BiosThermalMode)GetInt(map, "AcThermalMode", (int)s.AcThermalMode);
                s.BatteryThermalMode = (BiosThermalMode)GetInt(map, "BatteryThermalMode", (int)s.BatteryThermalMode);
                s.FanMode = (FanControlMode)GetInt(map, "FanMode", (int)s.FanMode);
                s.ManualFan1 = Clamp(GetInt(map, "ManualFan1", s.ManualFan1), 0, 51);
                s.ManualFan2 = Clamp(GetInt(map, "ManualFan2", s.ManualFan2), 0, 51);
                s.CpuMaxPerformance = GetBool(map, "CpuMaxPerformance", s.CpuMaxPerformance);
                s.FanHysteresisC = Clamp(GetInt(map, "FanHysteresisC", s.FanHysteresisC), 1, 10);
                s.FanPollSeconds = Clamp(GetInt(map, "FanPollSeconds", s.FanPollSeconds), 1, 15);
                s.Fan2Offset = Clamp(GetInt(map, "Fan2Offset", s.Fan2Offset), -15, 15);
                s.ApplyOnStartup = GetBool(map, "ApplyOnStartup", s.ApplyOnStartup);
                s.StartMinimized = GetBool(map, "StartMinimized", s.StartMinimized);
                s.EnableHotkeys = GetBool(map, "EnableHotkeys", s.EnableHotkeys);
                s.EnablePenHooks = GetBool(map, "EnablePenHooks", s.EnablePenHooks);
                s.ProgrammableKeyVk = GetInt(map, "ProgrammableKeyVk", s.ProgrammableKeyVk);
                s.ProgrammableKeyScan = GetInt(map, "ProgrammableKeyScan", s.ProgrammableKeyScan);
                s.WindowWidth = GetInt(map, "WindowWidth", 0);
                s.WindowHeight = GetInt(map, "WindowHeight", 0);

                string curveStr;
                if (map.TryGetValue("Curve", out curveStr) && !string.IsNullOrEmpty(curveStr))
                {
                    var parsed = new List<CurvePoint>();
                    foreach (string seg in curveStr.Split(';'))
                    {
                        string[] kv = seg.Split(':');
                        int tc, lv;
                        if (kv.Length == 2 && int.TryParse(kv[0], out tc) && int.TryParse(kv[1], out lv))
                        {
                            parsed.Add(new CurvePoint(Clamp(tc, 30, 100), Clamp(lv, 0, 51)));
                        }
                    }
                    if (parsed.Count >= 2) s.Curve = parsed;
                }

                for (int i = 0; i < s.Bindings.Count; i++)
                {
                    ActionBinding b = s.Bindings[i];
                    string prefix = "Bind." + b.Id + ".";
                    if (b.Id.StartsWith("pk_"))
                    {
                        b.VirtualKey = s.ProgrammableKeyVk;
                        b.ScanCode = s.ProgrammableKeyScan;
                    }
                    b.ActionType = (BindingActionType)GetInt(map, prefix + "Type", (int)b.ActionType);
                    string pval;
                    if (map.TryGetValue(prefix + "Param", out pval)) b.ActionParam = Unescape(pval);
                }
            }
            catch { }

            return s;
        }

        public void Save()
        {
            try
            {
                string path = GetConfigPath();
                var sb = new StringBuilder();
                sb.AppendLine("# SpectreHelper Configuration");
                sb.AppendLine("ThermalMode=" + (int)ThermalMode);
                sb.AppendLine("AutoSwitchThermalOnPower=" + (AutoSwitchThermalOnPower ? "1" : "0"));
                sb.AppendLine("AcThermalMode=" + (int)AcThermalMode);
                sb.AppendLine("BatteryThermalMode=" + (int)BatteryThermalMode);
                sb.AppendLine("FanMode=" + (int)FanMode);
                sb.AppendLine("ManualFan1=" + ManualFan1);
                sb.AppendLine("ManualFan2=" + ManualFan2);
                sb.AppendLine("CpuMaxPerformance=" + (CpuMaxPerformance ? "1" : "0"));
                sb.AppendLine("FanHysteresisC=" + FanHysteresisC);
                sb.AppendLine("FanPollSeconds=" + FanPollSeconds);
                sb.AppendLine("Fan2Offset=" + Fan2Offset);
                sb.AppendLine("ApplyOnStartup=" + (ApplyOnStartup ? "1" : "0"));
                sb.AppendLine("StartMinimized=" + (StartMinimized ? "1" : "0"));
                sb.AppendLine("EnableHotkeys=" + (EnableHotkeys ? "1" : "0"));
                sb.AppendLine("EnablePenHooks=" + (EnablePenHooks ? "1" : "0"));
                sb.AppendLine("ProgrammableKeyVk=" + ProgrammableKeyVk);
                sb.AppendLine("ProgrammableKeyScan=" + ProgrammableKeyScan);
                sb.AppendLine("WindowWidth=" + WindowWidth);
                sb.AppendLine("WindowHeight=" + WindowHeight);

                var cParts = new List<string>();
                for (int i = 0; i < Curve.Count; i++)
                {
                    cParts.Add(string.Format(CultureInfo.InvariantCulture, "{0}:{1}", Curve[i].TempC, Curve[i].Level));
                }
                sb.AppendLine("Curve=" + string.Join(";", cParts.ToArray()));

                for (int i = 0; i < Bindings.Count; i++)
                {
                    ActionBinding b = Bindings[i];
                    string prefix = "Bind." + b.Id + ".";
                    sb.AppendLine(prefix + "Type=" + (int)b.ActionType);
                    sb.AppendLine(prefix + "Param=" + Escape(b.ActionParam ?? ""));
                }

                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        private static string Escape(string s)
        {
            return s.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        private static string Unescape(string s)
        {
            return s.Replace("\\n", "\n").Replace("\\r", "\r").Replace("\\\\", "\\");
        }

        private static int GetInt(Dictionary<string, string> m, string k, int def)
        {
            string v; int n;
            return (m.TryGetValue(k, out v) && int.TryParse(v, out n)) ? n : def;
        }

        private static bool GetBool(Dictionary<string, string> m, string k, bool def)
        {
            string v;
            if (!m.TryGetValue(k, out v)) return def;
            return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        public static int Clamp(int v, int min, int max)
        {
            return v < min ? min : (v > max ? max : v);
        }
    }
}
