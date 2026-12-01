// SimHub 9.13.9 battery bridge. LMU remains authoritative; no legacy ERS or VE substitution.
using System;

namespace EnduranceManager.SimHub
{
    internal sealed class SimHubBatteryReading
    {
        internal readonly DateTime At;
        internal readonly double Percent;
        internal SimHubBatteryReading(DateTime at, double percent) { At = at; Percent = percent; }
    }

    // Only the actual battery property, checked against stored/max when available.
    // The bridge is enabled for a session only after independent agreement with LMU.
    internal sealed class HybridTelemetry
    {
        internal const string BatteryProperty = "DataCorePlugin.GameData.ERSBatteryPercent";
        string car, track, driver;
        int session, id, agreements;
        double elapsed = double.NaN;
        DateTime lastProbe;
        bool verified;

        internal static SimHubBatteryReading Read(Func<string, object> get, DateTime now)
        {
            try
            {
                double? p = SimHubDiagnostics.Numeric(get(BatteryProperty));
                if (!p.HasValue || p < 0 || p > 100) return null;
                double? stored = SimHubDiagnostics.Numeric(get("DataCorePlugin.GameData.ERSBatteryStored"));
                double? max = SimHubDiagnostics.Numeric(get("DataCorePlugin.GameData.ERSBatteryMax"));
                if (max > 0 && stored.HasValue && (stored < 0 || stored > max || Math.Abs(100 * stored.Value / max.Value - p.Value) > 2)) return null;
                return new SimHubBatteryReading(now, p.Value);
            }
            catch { return null; }
        }

        internal void Reset()
        {
            car = track = driver = null; elapsed = double.NaN; agreements = 0; verified = false; lastProbe = default;
        }

        // Called on the LMU reader thread. A change of car, track, driver, session or clock resets the proof.
        internal void Apply(ref Sample s, SimHubBatteryReading reading, DateTime now)
        {
            s.SimHubBattery = null;
            if (car != s.Car || track != s.Track || driver != s.Driver || session != s.Session || id != s.Id ||
                double.IsNaN(elapsed) || s.ET < elapsed)
            {
                Reset();
                car = s.Car; track = s.Track; driver = s.Driver; session = s.Session; id = s.Id;
                elapsed = s.ET;
                return;
            }
            elapsed = s.ET;
            if (s.MotorState < 1 || s.MotorState > 3 || reading == null || reading.At > now ||
                (now - reading.At).TotalMilliseconds > 500)
            { agreements = 0; verified = false; return; }
            double? native = Telemetry.NativeBatteryPercent(s, 3);
            if (native.HasValue)
            {
                if (Math.Abs(native.Value - reading.Percent) > 2) { agreements = 0; verified = false; }
                else if (reading.At != lastProbe && native.Value > 1 && native.Value < 99)
                { if (agreements < 3) agreements++; verified = agreements >= 3; }
                lastProbe = reading.At;
                return;
            }
            // Never replace a valid native value, including zero; no stale or unverified fallback.
            if (verified) s.SimHubBattery = reading.Percent;
        }
    }

    // VE capability is not its current amount: zero is meaningful after positive native evidence.
    internal sealed class VirtualEnergyTracker
    {
        string car, track;
        int session, id;
        double elapsed = double.NaN;
        bool known;
        internal bool Observe(Sample s)
        {
            if (car != s.Car || track != s.Track || session != s.Session || id != s.Id ||
                double.IsNaN(elapsed) || s.ET < elapsed)
            { known = false; car = s.Car; track = s.Track; session = s.Session; id = s.Id; }
            elapsed = s.ET;
            if (s.Energy > 0 && s.Energy <= 100) known = true;
            return known && s.Energy >= 0 && s.Energy <= 100;
        }
    }
}
