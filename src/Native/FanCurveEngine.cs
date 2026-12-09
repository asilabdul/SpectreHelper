using System;
using System.Collections.Generic;

namespace SpectreHelper.Native
{
    public class FanCurveEngine
    {
        private int _lastAppliedLevel1 = -1;
        private int _lastAppliedLevel2 = -1;
        private double _lastRampUpTemp = 0;
        private DateTime _lastWriteUtc = DateTime.MinValue;
        private bool _manualEverApplied = false;

        public bool ManualEverApplied { get { return _manualEverApplied; } }
        public int LastTargetFan1 { get { return _lastAppliedLevel1; } }
        public int LastTargetFan2 { get { return _lastAppliedLevel2; } }

        public void ResetState()
        {
            _lastAppliedLevel1 = -1;
            _lastAppliedLevel2 = -1;
            _lastRampUpTemp = 0;
            _lastWriteUtc = DateTime.MinValue;
        }

        public static int EvaluateCurve(List<CurvePoint> points, double tempC)
        {
            if (points == null || points.Count == 0 || double.IsNaN(tempC)) return 22;

            var sorted = new List<CurvePoint>(points);
            sorted.Sort(delegate(CurvePoint a, CurvePoint b) { return a.TempC.CompareTo(b.TempC); });

            if (tempC <= sorted[0].TempC) return AppSettings.Clamp(sorted[0].Level, 0, 51);
            int last = sorted.Count - 1;
            if (tempC >= sorted[last].TempC) return AppSettings.Clamp(sorted[last].Level, 0, 51);

            for (int i = 0; i < last; i++)
            {
                CurvePoint p0 = sorted[i];
                CurvePoint p1 = sorted[i + 1];
                if (tempC >= p0.TempC && tempC <= p1.TempC)
                {
                    if (p1.TempC == p0.TempC) return AppSettings.Clamp(p1.Level, 0, 51);
                    double ratio = (tempC - p0.TempC) / (double)(p1.TempC - p0.TempC);
                    int lv = (int)Math.Round(p0.Level + ratio * (p1.Level - p0.Level));
                    return AppSettings.Clamp(lv, 0, 51);
                }
            }
            return 25;
        }

        public string ApplyModeNow(AppSettings settings, double currentTempC)
        {
            if (settings.FanMode == FanControlMode.BiosAuto)
            {
                ResetState();
                bool ok;
                string report = HpBios.RestoreBiosAuto(settings.ThermalMode, out ok);
                if (ok)
                {
                    _manualEverApplied = false;
                    return "BIOS Auto (" + settings.ThermalMode + ") applied [" + report + "]";
                }
                return "BIOS Auto failed: " + report;
            }

            if (settings.FanMode == FanControlMode.ManualLinked)
            {
                return WriteManual(settings.ManualFan1, settings.ManualFan1);
            }

            if (settings.FanMode == FanControlMode.ManualSeparate)
            {
                return WriteManual(settings.ManualFan1, settings.ManualFan2);
            }

            // SmartCurve mode
            ResetState();
            return TickSmartCurve(settings, currentTempC, true);
        }

        public string TickSmartCurve(AppSettings settings, double tempC, bool forceWrite)
        {
            if (settings.FanMode != FanControlMode.SmartCurve) return "";
            if (double.IsNaN(tempC)) return "";

            int desired1 = EvaluateCurve(settings.Curve, tempC);

            // Hysteresis: ramp UP immediately, ramp DOWN only when temp drops by HysteresisC
            if (!forceWrite && _lastAppliedLevel1 >= 0 && desired1 < _lastAppliedLevel1)
            {
                if (tempC > (_lastRampUpTemp - settings.FanHysteresisC))
                {
                    desired1 = _lastAppliedLevel1;
                }
            }

            if (desired1 > _lastAppliedLevel1 || _lastAppliedLevel1 < 0)
            {
                _lastRampUpTemp = tempC;
            }
            else if (desired1 < _lastAppliedLevel1)
            {
                _lastRampUpTemp = tempC;
            }

            int desired2 = desired1 == 0 ? 0 : AppSettings.Clamp(desired1 + settings.Fan2Offset, 0, 51);

            // Re-send every 60s as keep-alive in case BIOS watchdog tries to drop it,
            // or immediately if level changed by >= 2 steps (or forced)
            bool needWrite = forceWrite
                || _lastAppliedLevel1 < 0
                || Math.Abs(desired1 - _lastAppliedLevel1) >= 2
                || Math.Abs(desired2 - _lastAppliedLevel2) >= 2
                || (desired1 == 0 && _lastAppliedLevel1 != 0)
                || (desired1 == 51 && _lastAppliedLevel1 != 51)
                || (DateTime.UtcNow - _lastWriteUtc).TotalSeconds >= 60;

            if (!needWrite) return "";

            return WriteManual(desired1, desired2);
        }

        private string WriteManual(int fan1, int fan2)
        {
            var r = HpBios.SetFanLevels(fan1, fan2);
            if (r.Success)
            {
                _manualEverApplied = true;
                _lastAppliedLevel1 = fan1;
                _lastAppliedLevel2 = fan2;
                _lastWriteUtc = DateTime.UtcNow;
                return string.Format("Fans set to L{0} / L{1}", fan1, fan2);
            }
            return "Fan write failed: " + (!string.IsNullOrEmpty(r.Error) ? r.Error : ("RC=" + r.ReturnCode));
        }
    }
}
