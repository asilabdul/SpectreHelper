using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.ServiceProcess;
using Microsoft.Win32;

namespace SpectreHelper.Native
{
    public class HpServiceInfo
    {
        public string ServiceName;
        public string Description;
        public string Status;
        public string StartMode;
        public bool Exists;
    }

    public static class BloatManager
    {
        private const string StartupTaskName = "SpectreHelperStartup";

        private static readonly string[,] KnownHpServices = new string[,]
        {
            { "HPAppHelperCap", "HP App Helper HSA Service (myHP backend)" },
            { "HPSysInfoCap", "HP System Info HSA Service (myHP telemetry/bridge)" },
            { "HPDCService", "HP Display Control Service (Portrait Displays)" },
            { "HPDiagsCap", "HP Diagnostics HSA Service" },
            { "HPNetworkCap", "HP Network Booster HSA Service" },
            { "hp-one-agent-service", "HP One Agent Service" },
            { "HpTouchpointAnalyticsService", "HP Insights Analytics (telemetry)" },
            { "HP Comm Recover", "HP Comm Recovery Service" },
            { "hpqcaslwmiex", "HP CASL Framework Service" }
        };

        public static List<HpServiceInfo> GetHpServices()
        {
            var list = new List<HpServiceInfo>();
            int count = KnownHpServices.GetLength(0);
            for (int i = 0; i < count; i++)
            {
                string name = KnownHpServices[i, 0];
                string desc = KnownHpServices[i, 1];
                var info = new HpServiceInfo { ServiceName = name, Description = desc, Exists = false, Status = "Not Installed", StartMode = "-" };
                try
                {
                    using (var sc = new ServiceController(name))
                    {
                        info.Status = sc.Status.ToString();
                        info.Exists = true;
                    }
                    info.StartMode = ReadServiceStartMode(name);
                }
                catch { }
                if (info.Exists) list.Add(info);
            }
            return list;
        }

        private static string ReadServiceStartMode(string svcName)
        {
            try
            {
                using (var rk = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + svcName))
                {
                    if (rk != null)
                    {
                        int v = Convert.ToInt32(rk.GetValue("Start", -1));
                        if (v == 2) return "Automatic";
                        if (v == 3) return "Manual";
                        if (v == 4) return "Disabled";
                    }
                }
            }
            catch { }
            return "Unknown";
        }

        public static bool SetAllHpServicesDisabled(bool disable, out string summary)
        {
            if (!HpBios.IsElevated())
            {
                summary = "Administrator privileges required to manage Windows services.";
                return false;
            }
            int changed = 0;
            var svcs = GetHpServices();
            foreach (var s in svcs)
            {
                if (disable)
                {
                    RunHidden("sc.exe", "stop \"" + s.ServiceName + "\"");
                    if (RunHidden("sc.exe", "config \"" + s.ServiceName + "\" start= disabled") == 0) changed++;
                }
                else
                {
                    if (RunHidden("sc.exe", "config \"" + s.ServiceName + "\" start= demand") == 0) changed++;
                    RunHidden("sc.exe", "start \"" + s.ServiceName + "\"");
                }
            }
            summary = disable
                ? string.Format("Stopped and disabled {0} HP background services.", changed)
                : string.Format("Restored {0} HP background services to Manual.", changed);
            return true;
        }

        public static bool IsStartupTaskInstalled()
        {
            return RunHidden("schtasks.exe", "/Query /TN \"" + StartupTaskName + "\"") == 0;
        }

        public static bool SetStartupTask(bool enable, string exePath, out string message)
        {
            if (!HpBios.IsElevated())
            {
                message = "Run as Administrator once to register the silent Admin startup task.";
                return false;
            }
            if (enable)
            {
                string args = string.Format(
                    "/Create /F /TN \"{0}\" /TR \"\\\"{1}\\\" --tray\" /SC ONLOGON /RL HIGHEST /DELAY 0000:05",
                    StartupTaskName, exePath);
                int rc = RunHidden("schtasks.exe", args);
                if (rc == 0)
                {
                    message = "Silent Admin startup task installed (no UAC prompt on boot!).";
                    return true;
                }
                message = "schtasks failed with exit code " + rc;
                return false;
            }
            else
            {
                RunHidden("schtasks.exe", "/Delete /F /TN \"" + StartupTaskName + "\"");
                message = "Startup task removed.";
                return true;
            }
        }

        public static int RunHidden(string fileName, string args)
        {
            try
            {
                var psi = new ProcessStartInfo(fileName, args);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                using (var p = Process.Start(psi))
                {
                    if (p != null)
                    {
                        p.WaitForExit(6000);
                        return p.ExitCode;
                    }
                }
            }
            catch { }
            return -1;
        }
    }
}
