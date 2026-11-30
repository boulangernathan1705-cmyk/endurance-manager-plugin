// Read-only probes for SimHub compatibility. Never a source of driving or strategy values.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace EnduranceManager.SimHub
{
    internal static class SimHubDiagnostics
    {
        internal static readonly string[] Properties = {
            "DataCorePlugin.GameData.ERSBatteryStored",
            "DataCorePlugin.GameData.ERSBatteryMax",
            "DataCorePlugin.GameData.ERSBatteryPercent",
            "DataCorePlugin.GameData.ERSPercent",
            "PersistantTrackerPlugin.DriverAhead_00_Gap",
            "PersistantTrackerPlugin.DriverAhead_00_Position",
            "PersistantTrackerPlugin.DriverBehind_00_Gap",
            "PersistantTrackerPlugin.DriverBehind_00_Position"
        };

        // Missing, invalid or failing properties are not zero. Numeric units stay as published;
        // TimeSpan is explicitly converted to seconds. Never log arbitrary property text.
        internal static double? Numeric(object value)
        {
            double number;
            if (value is TimeSpan time) number = time.TotalSeconds;
            else if (value is string text)
            {
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return null;
            }
            else if (value is byte || value is sbyte || value is short || value is ushort || value is int ||
                     value is uint || value is long || value is ulong || value is float || value is double || value is decimal)
                number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            else return null;
            return double.IsNaN(number) || double.IsInfinity(number) ? (double?)null : number;
        }

        internal static Dictionary<string, double?> Read(Func<string, object> get)
        {
            var result = new Dictionary<string, double?>();
            foreach (string name in Properties)
            {
                try { result[name] = Numeric(get?.Invoke(name)); }
                catch { result[name] = null; }
            }
            return result;
        }
    }
}
