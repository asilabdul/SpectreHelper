using System;
using System.Collections.Generic;
using System.Management;
using System.Windows.Forms;

namespace SpectreHelper.Native
{
    public class BatterySnapshot
    {
        public int ChargePercent;
        public bool OnAcPower;
        public bool IsCharging;
        public int DesignCapacityMwh;
        public int FullChargedMwh;
        public int RemainingMwh;
        public double RateWatts;
        public double VoltageV;
        public int CycleCount;

        public double HealthPercent
        {
            get
            {
                if (DesignCapacityMwh > 0 && FullChargedMwh > 0)
                    return Math.Min(100.0, (FullChargedMwh * 100.0) / DesignCapacityMwh);
                return -1;
            }
        }
    }

    public class BiosSettingItem
    {
        public string Name;
        public string CurrentValue;
        public List<string> PossibleValues;

        public BiosSettingItem()
        {
            Name = "";
            CurrentValue = "";
            PossibleValues = new List<string>();
        }
    }

    public static class BatteryBiosController
    {
        public static BatterySnapshot GetBatteryInfo()
        {
            var snap = new BatterySnapshot();
            var ps = SystemInformation.PowerStatus;
            snap.ChargePercent = (int)Math.Round(ps.BatteryLifePercent * 100.0);
            if (snap.ChargePercent > 100) snap.ChargePercent = 100;
            snap.OnAcPower = (ps.PowerLineStatus == PowerLineStatus.Online);
            snap.IsCharging = (ps.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0;
            snap.CycleCount = -1;

            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT DesignedCapacity FROM BatteryStaticData"))
                using (var c = s.Get())
                {
                    foreach (ManagementObject o in c)
                    {
                        using (o) { snap.DesignCapacityMwh = Convert.ToInt32(o["DesignedCapacity"]); break; }
                    }
                }
            }
            catch { }

            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity"))
                using (var c = s.Get())
                {
                    foreach (ManagementObject o in c)
                    {
                        using (o) { snap.FullChargedMwh = Convert.ToInt32(o["FullChargedCapacity"]); break; }
                    }
                }
            }
            catch { }

            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT RemainingCapacity, Charging, Discharging, ChargeRate, DischargeRate, Voltage FROM BatteryStatus"))
                using (var c = s.Get())
                {
                    foreach (ManagementObject o in c)
                    {
                        using (o)
                        {
                            snap.RemainingMwh = Convert.ToInt32(o["RemainingCapacity"]);
                            bool chg = Convert.ToBoolean(o["Charging"]);
                            bool dis = Convert.ToBoolean(o["Discharging"]);
                            int chgRate = Convert.ToInt32(o["ChargeRate"]);
                            int disRate = Convert.ToInt32(o["DischargeRate"]);
                            int volt = Convert.ToInt32(o["Voltage"]);
                            snap.VoltageV = volt / 1000.0;
                            if (chg && chgRate > 0 && chgRate < 300000) snap.RateWatts = chgRate / 1000.0;
                            else if (dis && disRate > 0 && disRate < 300000) snap.RateWatts = -(disRate / 1000.0);
                            break;
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT CycleCount FROM BatteryCycleCount"))
                using (var c = s.Get())
                {
                    foreach (ManagementObject o in c)
                    {
                        using (o) { snap.CycleCount = Convert.ToInt32(o["CycleCount"]); break; }
                    }
                }
            }
            catch { }

            return snap;
        }

        public static Dictionary<string, BiosSettingItem> ReadHpBiosSettings(string[] names)
        {
            var map = new Dictionary<string, BiosSettingItem>(StringComparer.OrdinalIgnoreCase);
            var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\HP\InstrumentedBIOS", "SELECT * FROM HP_BIOSEnumeration"))
                using (var c = s.Get())
                {
                    foreach (ManagementObject o in c)
                    {
                        using (o)
                        {
                            string n = o["Name"] != null ? o["Name"].ToString().Trim() : "";
                            if (n.Length == 0 || !wanted.Contains(n)) continue;
                            var item = new BiosSettingItem();
                            item.Name = n;
                            item.CurrentValue = o["CurrentValue"] != null ? o["CurrentValue"].ToString().Trim() : "";
                            var pv = o["PossibleValues"] as string[];
                            if (pv != null)
                            {
                                foreach (string v in pv)
                                {
                                    if (!string.IsNullOrWhiteSpace(v) && !item.PossibleValues.Contains(v.Trim()))
                                        item.PossibleValues.Add(v.Trim());
                                }
                            }
                            map[n] = item;
                        }
                    }
                }
            }
            catch { }
            return map;
        }

        public static bool SetHpBiosSetting(string name, string value, string password, out string message)
        {
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\HP\InstrumentedBIOS", "SELECT * FROM HP_BIOSSettingInterface"))
                using (var c = s.Get())
                {
                    foreach (ManagementObject o in c)
                    {
                        using (o)
                        {
                            var inParams = o.GetMethodParameters("SetBIOSSetting");
                            inParams["Name"] = name;
                            inParams["Value"] = value;
                            inParams["Password"] = string.IsNullOrEmpty(password) ? "" : ("<utf-16/>" + password);
                            var outParams = o.InvokeMethod("SetBIOSSetting", inParams, null);
                            uint rc = Convert.ToUInt32(outParams["Return"]);
                            if (rc == 0)
                            {
                                message = name + " = " + value + " (saved to BIOS).";
                                return true;
                            }
                            message = "BIOS returned code " + rc + " (" + BiosReturnText(rc) + ").";
                            return false;
                        }
                    }
                }
                message = "HP_BIOSSettingInterface not found.";
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                message = "Access denied (run SpectreHelper as Administrator).";
                return false;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
        }

        private static string BiosReturnText(uint rc)
        {
            switch (rc)
            {
                case 0: return "Success";
                case 1: return "Not Supported";
                case 2: return "Unspecified Error";
                case 3: return "Timeout";
                case 4: return "Failed";
                case 5: return "Invalid Parameter";
                case 6: return "Access Denied (BIOS password or Admin required)";
                default: return "Code " + rc;
            }
        }
    }
}
