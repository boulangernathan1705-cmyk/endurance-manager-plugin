using System;
namespace EnduranceManager.SimHub
{
    // Eight in-game references, 04/12/2026; the setup range is not proof of live adjustability.
    public static class CarCapabilities
    {
        public enum Family { Unknown, Hypercar, Lmp2, Lmp3, Gte, Gt3 }
        public static Family Classify(Sample s)
        {
            string c = s.Class ?? "";
            bool Has(string value) => c.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
            if (Has("LMP2")) return Family.Lmp2;
            if (Has("LMP3")) return Family.Lmp3;
            if (Has("GT3")) return Family.Gt3;
            if (Has("GTE")) return Family.Gte;
            if (Has("HYPER") || Has("LMH") || Has("LMDH")) return Family.Hypercar;
            return Family.Unknown;
        }
        public static bool Allows(Sample s, string key)
        {
            var family = Classify(s);
            if (family == Family.Unknown) return true;
            switch (key)
            {
                case "TC": case "TC2": case "Bias": return true;
                case "TCSlip": return family == Family.Hypercar || family == Family.Gte || family == Family.Gt3;
                case "FrontARB": case "RearARB": case "Migration": return family == Family.Hypercar;
                case "ABS": return family == Family.Gt3;
                case "MotorMap": return family != Family.Lmp3;
                case "Regen": return family == Family.Hypercar && s.MotorState > 0;
                default: return true;
            }
        }
        public static bool LiveArb(Sample s) => Allows(s, "FrontARB");
        public static string MapText(Sample s)
        {
            if (s.MotorMapMax <= 0 || s.MotorMap < 0 || s.MotorMap > s.MotorMapMax) return "—";
            var family = Classify(s);
            if (family == Family.Unknown || (family == Family.Hypercar && s.MotorState > 0))
                return Telemetry.Cartography(s).Replace(" kW","kW");
            // Only the existing 0/1 thermal-map convention is verified. Don't invent other labels.
            if (s.MotorMapMax <= 2 && s.MotorMap <= 1)
                return s.MotorMap == 0 ? "SAFETY CAR" : family == Family.Gt3 ? "Race" : "Course";
            return s.MotorMap.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
