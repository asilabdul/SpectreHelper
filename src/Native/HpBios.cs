using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Security.Principal;
using System.Text;

namespace SpectreHelper.Native
{
    public class WmiCallResult
    {
        public bool Success;
        public uint ReturnCode;
        public byte[] Data;
        public string Error;

        public WmiCallResult()
        {
            Data = new byte[0];
            Error = "";
        }
    }

    public static class HpBios
    {
        public const uint CmdRead = 1;
        public const uint CmdWrite = 2;
        public const uint CmdGaming = 0x20008; // 131080

        // System Control (myHP HP.SystemControl.BiosWmi)
        public const uint TypeSysCtrlSupported = 0x0D; // 13
        public const uint TypeSysCtrlMode = 0x4C;      // 76

        // Fan / Thermal (0x20008)
        public const uint TypeGetFanCount = 0x10;      // 16
        public const uint TypeSetPerfMode = 0x1A;      // 26
        public const uint TypeGetThermalPolicy = 0x1B; // 27
        public const uint TypeGetMaxFan = 0x26;        // 38
        public const uint TypeSetMaxFan = 0x27;        // 39
        public const uint TypeGetIrSensor = 0x28;      // 40
        public const uint TypeGetCpuThermalPwr = 0x2A; // 42
        public const uint TypeGetFanLevel = 0x2D;      // 45
        public const uint TypeSetFanLevel = 0x2E;      // 46
        public const uint TypeGetFanTable = 0x2F;      // 47

        public static bool IsElevated()
        {
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                {
                    var p = new WindowsPrincipal(id);
                    return p.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static WmiCallResult Call(uint command, uint commandType, byte[] data, int outSize)
        {
            var result = new WmiCallResult();
            if (data == null) data = new byte[0];
            try
            {
                using (var inClass = new ManagementClass(@"root\wmi", "hpqBDataIn", null))
                using (var inData = inClass.CreateInstance())
                using (var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM hpqBIntM"))
                {
                    inData["Sign"] = Encoding.ASCII.GetBytes("SECU");
                    inData["Command"] = command;
                    inData["CommandType"] = commandType;
                    inData["Size"] = (uint)data.Length;
                    inData["hpqBData"] = data;

                    using (var col = searcher.Get())
                    {
                        foreach (ManagementObject obj in col)
                        {
                            using (obj)
                            {
                                string method = "hpqBIOSInt" + outSize;
                                var inParams = obj.GetMethodParameters(method);
                                inParams["InData"] = inData;
                                var outParams = obj.InvokeMethod(method, inParams, null);
                                var outObj = (ManagementBaseObject)outParams["OutData"];

                                uint rc = 0;
                                try { rc = Convert.ToUInt32(outObj["rwReturnCode"]); } catch { }
                                result.ReturnCode = rc;
                                if (outSize > 0)
                                {
                                    var raw = outObj["Data"] as byte[];
                                    result.Data = raw != null ? raw : new byte[0];
                                }
                                result.Success = (rc == 0);
                                return result;
                            }
                        }
                    }
                }
                result.Error = "HP BIOS WMI interface (hpqBIntM) not found.";
            }
            catch (UnauthorizedAccessException)
            {
                result.Error = "Access denied (run SpectreHelper as Administrator).";
            }
            catch (ManagementException mex)
            {
                if (mex.ErrorCode == ManagementStatus.AccessDenied)
                    result.Error = "Access denied (run SpectreHelper as Administrator).";
                else
                    result.Error = "WMI error: " + mex.Message;
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }

        public static int GetFanCount()
        {
            var r = Call(CmdGaming, TypeGetFanCount, new byte[4], 128);
            if (r.Success && r.Data.Length > 0 && r.Data[0] > 0)
                return r.Data[0];
            return 2; // Spectre x360 14-eu has dual fans
        }

        public static int[] GetFanRpm(out string error)
        {
            error = "";
            var r = Call(CmdGaming, TypeGetFanLevel, new byte[4], 128);
            if (!r.Success)
            {
                error = !string.IsNullOrEmpty(r.Error) ? r.Error : ("RC=" + r.ReturnCode);
                return new int[] { -1, -1 };
            }
            int f1 = r.Data.Length > 0 ? r.Data[0] * 100 : 0;
            int f2 = r.Data.Length > 1 ? r.Data[1] * 100 : 0;
            return new int[] { f1, f2 };
        }

        public static byte ToBiosLevel(int level)
        {
            if (level < 0) level = 0;
            if (level > 51) level = 51;
            return level >= 51 ? (byte)60 : (byte)level;
        }

        public static WmiCallResult SetFanLevels(int fan1, int fan2)
        {
            byte[] payload = new byte[] { ToBiosLevel(fan1), ToBiosLevel(fan2), 0, 0 };
            return Call(CmdGaming, TypeSetFanLevel, payload, 0);
        }

        public static WmiCallResult SetMaxFan(bool on)
        {
            byte[] payload = new byte[] { (byte)(on ? 1 : 0), 0, 0, 0 };
            return Call(CmdGaming, TypeSetMaxFan, payload, 0);
        }

        public static bool TryGetThermalMode(out BiosThermalMode mode, out string error)
        {
            mode = BiosThermalMode.SmartSense;
            error = "";
            var r = Call(CmdRead, TypeSysCtrlMode, new byte[0], 4);
            if (!r.Success)
            {
                // Some BIOS versions expect 4 zero bytes as input
                r = Call(CmdRead, TypeSysCtrlMode, new byte[4], 4);
            }
            if (!r.Success)
            {
                error = !string.IsNullOrEmpty(r.Error) ? r.Error : ("RC=" + r.ReturnCode);
                return false;
            }
            if (r.Data.Length > 0)
            {
                mode = (BiosThermalMode)r.Data[0];
                return true;
            }
            error = "Empty return data";
            return false;
        }

        public static WmiCallResult SetThermalMode(BiosThermalMode mode)
        {
            byte[] payload = new byte[] { (byte)mode, 0, 0, 0 };
            return Call(CmdWrite, TypeSysCtrlMode, payload, 0);
        }

        /// <summary>
        /// Attempts every known HP BIOS WMI command to hand fan control back to BIOS Automatic
        /// without requiring a reboot. Returns a summary of BIOS return codes.
        /// </summary>
        public static string RestoreBiosAuto(BiosThermalMode targetMode, out bool anySucceeded)
        {
            anySucceeded = false;
            var parts = new List<string>();

            // 1. Clear Max Fan flag (0x20008 / 0x27 -> 0)
            var rMax = SetMaxFan(false);
            if (rMax.Success) anySucceeded = true;
            parts.Add("MaxOff:" + (rMax.Success ? "OK" : "RC" + rMax.ReturnCode));

            // 2. Send HP_FAN_SPEED_AUTOMATIC sentinel (0x20008 / 0x2E -> [0xFF, 0xFF, 0, 0])
            var rAuto = Call(CmdGaming, TypeSetFanLevel, new byte[] { 0xFF, 0xFF, 0, 0 }, 0);
            if (rAuto.Success) anySucceeded = true;
            parts.Add("AutoFF:" + (rAuto.Success ? "OK" : "RC" + rAuto.ReturnCode));

            // 3. Send BIOS-controlled performance mode packet (0x20008 / 0x1A -> [0xFF, policy, 0x01, 0x00])
            byte policy = 0x30; // Default/Balanced
            if (targetMode == BiosThermalMode.Performance) policy = 0x31;
            else if (targetMode == BiosThermalMode.Cool || targetMode == BiosThermalMode.Quiet || targetMode == BiosThermalMode.Silent) policy = 0x50;
            var r1A = Call(CmdGaming, TypeSetPerfMode, new byte[] { 0xFF, policy, 0x01, 0x00 }, 0);
            if (r1A.Success) anySucceeded = true;
            parts.Add("Policy1A:" + (r1A.Success ? "OK" : "RC" + r1A.ReturnCode));

            // 4. Re-apply HP System Control thermal mode (Cmd 2 / 0x4C)
            // Briefly nudge if needed so EC re-latches its automatic thermal table
            var rMode = SetThermalMode(targetMode);
            if (rMode.Success) anySucceeded = true;
            parts.Add("SysCtrl4C(" + targetMode + "):" + (rMode.Success ? "OK" : "RC" + rMode.ReturnCode));

            return string.Join(" | ", parts.ToArray());
        }

        public static string GetModelName()
        {
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Model FROM Win32_ComputerSystem"))
                using (var c = s.Get())
                {
                    foreach (ManagementObject o in c)
                    {
                        using (o)
                        {
                            object v = o["Model"];
                            if (v != null) return v.ToString().Trim();
                        }
                    }
                }
            }
            catch { }
            return "HP Spectre";
        }

        public static void ApplyCpuPerformance(bool maxPerf)
        {
            // Unhide hidden Windows processor boost/idle attributes & apply exact SpectreControl AC values
            string sub = "54533251-82be-4824-96c1-47b60b740d00";
            string gBoost = "be337238-0d82-4146-a960-4f3749d470c7";
            string gPerfInc = "36687f9e-e3a5-4dbf-b1dc-15eb381c6863";
            string gMinProc = "0cc5b647-c1df-4637-891a-dec35c318583";

            RunPowerCfg("-attributes " + sub + " " + gBoost + " -ATTRIB_HIDE");
            RunPowerCfg("-attributes " + sub + " " + gPerfInc + " -ATTRIB_HIDE");
            RunPowerCfg("-attributes " + sub + " " + gMinProc + " -ATTRIB_HIDE");

            // maxPerf=true -> Aggressive Boost (2), Min=100%, PerfInc=0
            // maxPerf=false -> Enabled (1) / normal defaults (Min=5%, PerfInc=25)
            RunPowerCfg("/setacvalueindex SCHEME_CURRENT " + sub + " " + gBoost + (maxPerf ? " 2" : " 1"));
            RunPowerCfg("/setacvalueindex SCHEME_CURRENT " + sub + " " + gPerfInc + (maxPerf ? " 0" : " 25"));
            RunPowerCfg("/setacvalueindex SCHEME_CURRENT " + sub + " " + gMinProc + (maxPerf ? " 100" : " 5"));
            RunPowerCfg("/setactive SCHEME_CURRENT");
        }

        private static void RunPowerCfg(string args)
        {
            try
            {
                var psi = new ProcessStartInfo("powercfg.exe", args);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                using (var p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(3000);
                }
            }
            catch { }
        }

        public static string RunDiagnostics()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Elevated (Admin): " + IsElevated());
            sb.AppendLine("Model: " + GetModelName());
            sb.AppendLine("--- BIOS WMI Read-Only Probe ---");

            ProbeLine(sb, "SysCtrlSupported (1/0x0D)", CmdRead, TypeSysCtrlSupported, new byte[4], 128);
            ProbeLine(sb, "GetThermalMode   (1/0x4C)", CmdRead, TypeSysCtrlMode, new byte[0], 4);
            ProbeLine(sb, "GetFanCount  (0x20008/10)", CmdGaming, TypeGetFanCount, new byte[4], 128);
            ProbeLine(sb, "GetFanLevel  (0x20008/2D)", CmdGaming, TypeGetFanLevel, new byte[4], 128);
            ProbeLine(sb, "GetFanTable  (0x20008/2F)", CmdGaming, TypeGetFanTable, new byte[4], 128);
            ProbeLine(sb, "GetMaxFan    (0x20008/26)", CmdGaming, TypeGetMaxFan, new byte[4], 128);
            ProbeLine(sb, "GetPolicy    (0x20008/1B)", CmdGaming, TypeGetThermalPolicy, new byte[4], 128);
            ProbeLine(sb, "GetIRSensor  (0x20008/28)", CmdGaming, TypeGetIrSensor, new byte[] { 2, 0, 0, 0 }, 128);
            ProbeLine(sb, "GetCpuTherm  (0x20008/2A)", CmdGaming, TypeGetCpuThermalPwr, new byte[4], 128);

            return sb.ToString();
        }

        private static void ProbeLine(StringBuilder sb, string label, uint cmd, uint type, byte[] data, int outSize)
        {
            var r = Call(cmd, type, data, outSize);
            if (!string.IsNullOrEmpty(r.Error))
            {
                sb.AppendLine(string.Format("{0,-26} ERR={1}", label, r.Error));
            }
            else
            {
                int len = Math.Min(16, r.Data.Length);
                string hex = len > 0 ? BitConverter.ToString(r.Data, 0, len) : "(empty)";
                sb.AppendLine(string.Format("{0,-26} RC={1} Data={2}", label, r.ReturnCode, hex));
            }
        }
    }
}
