using System;
namespace EnduranceManager.SimHub
{
    // Eight in-game references, 04/12/2026; the setup range is not proof of live adjustability.
    // Innovative (LMU 1.5, 08/12/2026, Chevrolet Camaro ZL1 Garage 56): our car by LMU's class number (confirmed in the
    // game's header); other cars by their class name, still to be read in game (« Innov », « Garage 56 » or « IC », the
    // prefix of its livery template). Nothing is known of its settings: treated like an unknown car (nothing forbidden, the
    // game's maxima decide), never like a GTE or a GT3. Added last: the other values keep theirs.
    public static class CarCapabilities
    {
        public enum Family { Unknown, Hypercar, Lmp2, Lmp3, Gte, Gt3, Innovative }
        // IP_VehicleClass 7 = Innovative (InternalsPlugin.hpp of LMU 1.5.0.0). The other families stay recognised by name.
        public const byte InnovativeId = 7;
        public static Family Classify(Sample s) => s.ClassIdRead && s.ClassId == InnovativeId ? Family.Innovative : Classify(s.Class);
        public static Family Classify(string name)
        {
            string c = name ?? "";
            bool Has(string value) => c.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
            if (Has("LMP2")) return Family.Lmp2;
            if (Has("LMP3")) return Family.Lmp3;
            if (Has("GT3")) return Family.Gt3;
            if (Has("GTE")) return Family.Gte;
            if (Has("HYPER") || Has("LMH") || Has("LMDH")) return Family.Hypercar;
            if (Has("INNOV") || Has("GARAGE 56") || Has("GARAGE56") || Has("G56") || c.Trim().Equals("IC", StringComparison.OrdinalIgnoreCase)) return Family.Innovative;
            return Family.Unknown;
        }
        public static bool Allows(Sample s, string key)
        {
            var family = Classify(s);
            if (family == Family.Unknown || family == Family.Innovative) return true;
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
        // The dash layout of the car: one per known family; « inn » and « auto » (another class) take the validated layout and
        // show only what the game gives for this car (settings with a maximum, VE, hybrid). Null when no class is read.
        public static string DashCategory(Sample s)
        {
            switch (Classify(s))
            {
                case Family.Hypercar: return s.MotorState > 0 ? "hyh" : "hy";
                case Family.Lmp2: return "lmp2";
                case Family.Lmp3: return "lmp3";
                case Family.Gte: return "gte";
                case Family.Gt3: return "gt3";
                case Family.Innovative: return "inn";
                default: return string.IsNullOrWhiteSpace(s.Class) ? null : "auto";
            }
        }
        // Two classes are the same category: same known family, or for unknown ones the same name as the game writes it.
        public static bool SameCategory(string a, string b)
        {
            var fa = Classify(a); var fb = Classify(b);
            if (fa != Family.Unknown || fb != Family.Unknown) return fa == fb;
            return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }
        // A verified deployment range only. Other hybrid maps remain raw levels, not invented kW.
        public static bool DashHybridMap(Sample s) => s.MotorState > 0 && (s.MotorMapMax == 5 || s.MotorMapMax == 10);
        public static string DashMapText(Sample s)
        {
            if (s.MotorMapMax <= 0 || s.MotorMap < 0 || s.MotorMap > s.MotorMapMax) return "—";
            if (DashHybridMap(s)) return (s.MotorMap * (s.MotorMapMax == 5 ? 10 : 20)).ToString(System.Globalization.CultureInfo.InvariantCulture) + "kW";
            if (s.MotorState > 0 || Classify(s) == Family.Unknown || Classify(s) == Family.Innovative)
                return s.MotorMap.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return MapText(s);
        }
        // Shared mathematical conversion; only callers with a verified vehicle convention may use the percentage.
        internal static double? MigrationFrontPercent(Sample s) =>
            s.MigrationMax > 0 && s.Migration >= 0 && s.Migration <= s.MigrationMax ? (double?)((s.MigrationMax - s.Migration) * 0.5) : null;
        // Confirmed on the Peugeot 9X8, 5 steps. Do not extend the conversion to other cars without evidence.
        public static string DashMigrationText(Sample s)
        {
            if (s.MigrationMax <= 0 || s.Migration < 0 || s.Migration > s.MigrationMax) return "—";
            bool peugeot = (s.Car ?? "").IndexOf("9X8", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           (s.Vehicle ?? "").IndexOf("9X8", StringComparison.OrdinalIgnoreCase) >= 0;
            if (peugeot && s.MigrationMax == 5)
            {
                double percent = MigrationFrontPercent(s).Value;
                return percent > 0 ? percent.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "% F" : "OFF";
            }
            return s.Migration.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        public static string MapText(Sample s)
        {
            if (s.MotorMapMax <= 0 || s.MotorMap < 0 || s.MotorMap > s.MotorMapMax) return "—";
            var family = Classify(s);
            if (family == Family.Unknown || family == Family.Innovative || (family == Family.Hypercar && s.MotorState > 0))
                return Telemetry.Cartography(s).Replace(" kW","kW");
            // Only the existing 0/1 thermal-map convention is verified. Don't invent other labels.
            if (s.MotorMapMax <= 2 && s.MotorMap <= 1)
                return s.MotorMap == 0 ? "SAFETY CAR" : family == Family.Gt3 ? "Race" : "Course";
            return s.MotorMap.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
