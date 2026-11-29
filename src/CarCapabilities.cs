// Race Dash V4.8: what a car IS (class, hybrid), what it CAN set (electronics), kept apart from what the telemetry
// says right now. A value missing for a moment never removes a box or the hybrid block: it shows « — ».
// One source for the hybrid map in kW (Race Dash, rotary, Black Box, Stream Deck: Telemetry.Cartography).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace EnduranceManager.SimHub
{
    public static class CarIdentity
    {
        // LMU model names (telemetry mVehicleModel, e.g. « Toyota GR010 », « Peugeot 9x8 »). Several versions of a car
        // (2023, 2024 « EVO », 2025) keep the model words, so a Contains match covers them.
        static readonly string[] LmdhModels = { "963", "HYBRID V8", "V-SERIES", "A424", "ARX-06", "GMR-001", "SC63" };
        static readonly string[] LmhHybridModels = { "GR010", "499P", "9X8", "TIPO6", "ISOTTA" };
        // LMH without an electric motor: never given a battery from the class alone.
        static readonly string[] LmhThermalModels = { "SCG 007", "GLICKENHAUS", "007 LMH", "VALKYRIE", "VANDERVELL", "VANWALL" };

        static bool Any(string name, string[] words) => words.Any(w => name.Contains(w));

        public static string Class(Sample s)
        {
            string c = (s.Class ?? "").ToUpperInvariant(), name = (s.Car ?? "").ToUpperInvariant();
            if (c.Contains("GT3")) return "GT3";
            if (c.Contains("GTE")) return "GTE";
            if (c.Contains("LMP2")) return "LMP2";
            if (c.Contains("LMP3")) return "LMP3";
            if (c.Contains("LMDH")) return "LMDH";
            if (c.Contains("LMH")) return "LMH";
            if (Any(name, LmdhModels)) return "LMDH";
            if (Any(name, LmhHybridModels) || Any(name, LmhThermalModels) || name.Contains("007")) return "LMH";
            // An unknown hypercar: LMU's map range tells the two rule sets apart (LMH 0-10, LMDh 0-5).
            if (s.MotorMapMax == 10) return "LMH";
            if (s.MotorMapMax == 5 && (c.Contains("HYPER") || s.MotorState > 0)) return "LMDH";
            return c;
        }

        // true: hybrid by model; false: thermal LMH by model; null: unknown model (decided by the telemetry).
        public static bool? KnownHybrid(Sample s)
        {
            string name = (s.Car ?? "").ToUpperInvariant();
            if (Any(name, LmdhModels) || Any(name, LmhHybridModels)) return true;
            if (Any(name, LmhThermalModels)) return false;
            return null;
        }

        // The selected hybrid map, not the instantaneous electric power. LMH 0..10 = 0..200 kW (20 kW a step, Nathan's
        // captures on the Peugeot: 10 is « 200kW »); LMDh 0..5 = 0..50 kW (10 kW a step). Null when not applicable.
        public static int? MapKw(string cls, int level, int max)
        {
            if (max <= 0 || level < 0 || level > max) return null;
            if (cls == "LMDH") return level <= 5 ? level * 10 : (int?)null;
            if (cls == "LMH" || ((cls == "" || cls == "HYPER") && max >= 10)) return level <= 10 ? level * 20 : (int?)null;
            return null;
        }

        public static string MapKwText(int? kw) => kw.HasValue ? kw.Value.ToString(CultureInfo.InvariantCulture) + " kW" : null;
    }

    // The car's permanent traits and electronics, learnt over the session and never lost on one bad frame.
    public sealed class CarCapabilities
    {
        public static readonly string[] Keys = { "tc", "cut", "slip", "abs", "map", "arbF", "arbR", "migration", "bb" };
        string car;
        readonly Dictionary<string, int> max = new Dictionary<string, int>();
        bool motorSeen;
        public string Cls { get; private set; } = "";
        public bool Hybrid { get; private set; }
        public bool Changed { get; private set; }
        public IReadOnlyDictionary<string, int> Max => max;

        public static string Key(Sample s) => (s.Car ?? "") + "|" + (s.Class ?? "");

        public void Observe(Sample s)
        {
            string id = Key(s);
            Changed = id != car;
            if (Changed) { car = id; max.Clear(); motorSeen = false; Cls = ""; Hybrid = false; foreach (var k in Keys) max[k] = 0; }
            string cls = CarIdentity.Class(s);
            // A class found by the model or the class name stays; the map-range fallback may only upgrade it.
            if (Cls == "" || ((Cls == "HYPER" || Cls == s.Class?.ToUpperInvariant()) && (cls == "LMH" || cls == "LMDH"))) Cls = cls;
            motorSeen |= s.MotorState >= 1 && s.MotorState <= 3;
            var known = CarIdentity.KnownHybrid(s);
            bool was = Hybrid;
            Hybrid = known == true || motorSeen || (known == null && Cls == "LMDH");
            Changed |= was != Hybrid;
            void Grow(string k, int v) { if (v > 0 && v <= 30 && v > max[k]) { max[k] = v; Changed = true; } }
            Grow("tc", s.TCMax); Grow("cut", s.TCCutMax); Grow("slip", s.TCSlipMax); Grow("abs", s.ABSMax);
            Grow("map", s.MotorMapMax); Grow("arbF", s.AntiSwayFrontMax); Grow("arbR", s.AntiSwayRearMax); Grow("migration", s.MigrationMax);
            if (s.RearBrakeBias > 0 && s.RearBrakeBias < 1) Grow("bb", 1);
        }

        // Shown boxes. The map: hybrid = the selected kW (in the hybrid block); thermal = only LMU's 0/1 « SC / COURSE »
        // map of the prototypes, never a « Carto » box on GT3 and GTE.
        public bool Has(string k)
        {
            if (!max.TryGetValue(k, out int m) || m <= 0) return false;
            if (k == "map" && !Hybrid) return m <= 2 && Cls != "GT3" && Cls != "GTE";
            return true;
        }

        public string[] Capabilities => Keys.Where(Has).ToArray();

        public string MapText(Sample s)
        {
            if (!Has("map")) return null;
            int m = max["map"];
            if (s.MotorMap < 0 || s.MotorMap > m || s.MotorMapMax <= 0) return null;
            if (Hybrid) return CarIdentity.MapKwText(CarIdentity.MapKw(Cls, s.MotorMap, m));
            return m <= 2 && s.MotorMap <= 1 ? (s.MotorMap == 0 ? "SC" : "COURSE") : null;
        }
    }
}
