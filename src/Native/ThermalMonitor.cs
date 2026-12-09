using System;
using System.Collections.Generic;
using System.Management;

namespace SpectreHelper.Native
{
    public class ThermalSnapshot
    {
        public double TempC;
        public double AvgTempC;
        public double CpuLoadPct;
        public double AvgLoadPct;
        public bool Throttling;
        public int Fan1Rpm;
        public int Fan2Rpm;
        public string BiosError;

        public ThermalSnapshot()
        {
            TempC = double.NaN;
            AvgTempC = double.NaN;
            Fan1Rpm = -1;
            Fan2Rpm = -1;
            BiosError = "";
        }
    }

    public class ThermalMonitor
    {
        private readonly Queue<double> _tempHistory = new Queue<double>();
        private readonly Queue<double> _loadHistory = new Queue<double>();
        private readonly object _lock = new object();

        private const int TempWindow = 3;
        private const int LoadWindow = 5;

        public ThermalSnapshot Sample(bool includeFanRpm)
        {
            var snap = new ThermalSnapshot();
            double maxTemp = double.NaN;
            bool throttling = false;

            // 1. ThermalZoneInformation (same reliable source as SpectreControl, works non-elevated too!)
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\cimv2",
                    "SELECT HighPrecisionTemperature, PercentPassiveLimit, ThrottleReasons FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"))
                using (var col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            double raw = Convert.ToDouble(o["HighPrecisionTemperature"]);
                            if (raw > 2000 && raw < 4500)
                            {
                                double c = (raw / 10.0) - 273.15;
                                if (double.IsNaN(maxTemp) || c > maxTemp) maxTemp = c;
                            }
                            uint passive = 100;
                            uint reasons = 0;
                            try { passive = Convert.ToUInt32(o["PercentPassiveLimit"]); } catch { }
                            try { reasons = Convert.ToUInt32(o["ThrottleReasons"]); } catch { }
                            if (passive < 100 || reasons != 0) throttling = true;
                        }
                    }
                }
            }
            catch { }

            // Fallback: MSAcpi_ThermalZoneTemperature (requires admin)
            if (double.IsNaN(maxTemp))
            {
                try
                {
                    using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                    using (var col = s.Get())
                    {
                        foreach (ManagementObject o in col)
                        {
                            using (o)
                            {
                                double raw = Convert.ToDouble(o["CurrentTemperature"]);
                                if (raw > 2000 && raw < 4500)
                                {
                                    double c = (raw / 10.0) - 273.15;
                                    if (double.IsNaN(maxTemp) || c > maxTemp) maxTemp = c;
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            // 2. CPU Load
            double load = 0;
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\cimv2",
                    "SELECT PercentProcessorUtility FROM Win32_PerfFormattedData_Counters_ProcessorInformation WHERE Name='_Total'"))
                using (var col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            load = Math.Min(100.0, Convert.ToDouble(o["PercentProcessorUtility"]));
                            break;
                        }
                    }
                }
            }
            catch { }

            snap.TempC = maxTemp;
            snap.CpuLoadPct = load;
            snap.Throttling = throttling;

            lock (_lock)
            {
                if (!double.IsNaN(maxTemp))
                {
                    _tempHistory.Enqueue(maxTemp);
                    while (_tempHistory.Count > TempWindow) _tempHistory.Dequeue();
                    double sumT = 0;
                    foreach (double v in _tempHistory) sumT += v;
                    snap.AvgTempC = sumT / _tempHistory.Count;
                }

                _loadHistory.Enqueue(load);
                while (_loadHistory.Count > LoadWindow) _loadHistory.Dequeue();
                double sumL = 0;
                foreach (double v in _loadHistory) sumL += v;
                snap.AvgLoadPct = sumL / _loadHistory.Count;
            }

            // 3. Fan RPM via HP BIOS WMI
            if (includeFanRpm)
            {
                string err;
                int[] rpm = HpBios.GetFanRpm(out err);
                snap.Fan1Rpm = rpm[0];
                snap.Fan2Rpm = rpm[1];
                snap.BiosError = err;
            }

            return snap;
        }
    }
}
