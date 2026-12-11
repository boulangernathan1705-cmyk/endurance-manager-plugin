using System;

namespace EnduranceManager.SimHub.Replay
{
    // LMU 1.5 (08/12/2026): Innovative class (Camaro Garage 56) and any class the plugin does not know.
    // Known families keep their values; nothing is assumed for the others.
    public static class CategoryChecks
    {
        public static bool Run()
        {
            int errors = 0;
            void Is(bool ok, string what) { if (!ok) { errors++; Console.WriteLine("ÉCHEC Catégories : " + what); } }
            Sample S(string cls, int motor = 0) => new Sample { Class = cls, MotorState = motor };
            // Existing families unchanged (enum values too: added last).
            Is((int)CarCapabilities.Family.Gt3 == 5 && (int)CarCapabilities.Family.Innovative == 6, "valeurs de l'énumération");
            Is(CarCapabilities.DashCategory(S("Hyper", 1)) == "hyh" && CarCapabilities.DashCategory(S("Hyper")) == "hy"
                && CarCapabilities.DashCategory(S("LMP2")) == "lmp2" && CarCapabilities.DashCategory(S("LMP2_ELMS")) == "lmp2"
                && CarCapabilities.DashCategory(S("LMP3")) == "lmp3" && CarCapabilities.DashCategory(S("GTE")) == "gte"
                && CarCapabilities.DashCategory(S("LMGT3")) == "gt3", "dashs des six familles");
            // Innovative: never a GTE nor a GT3, nothing forbidden (the game's maxima decide), same text as an unknown car.
            foreach (var name in new[] { "Innovative", "INNOVATIVE", "Garage 56", "Garage56" })
                Is(CarCapabilities.Classify(name) == CarCapabilities.Family.Innovative && CarCapabilities.DashCategory(S(name)) == "inn", "Innovative : " + name);
            foreach (var key in new[] { "TC", "TCSlip", "ABS", "MotorMap", "FrontARB", "Migration", "Regen" })
                Is(CarCapabilities.Allows(S("Innovative"), key), "Innovative n'interdit rien : " + key);
            // Our car: LMU's class number 7 (InternalsPlugin.hpp of 1.5.0.0) is Innovative whatever its name; 0xFF = by name.
            Is(CarCapabilities.Classify(new Sample { Class = "Whatever", ClassId = 7, ClassIdRead = true }) == CarCapabilities.Family.Innovative
                && CarCapabilities.Classify(new Sample { Class = "LMGT3", ClassId = 5, ClassIdRead = true }) == CarCapabilities.Family.Gt3
                && CarCapabilities.Classify(new Sample { Class = "LMGT3", ClassId = 7 }) == CarCapabilities.Family.Gt3
                && CarCapabilities.Classify("IC") == CarCapabilities.Family.Innovative
                && CarCapabilities.Classify("Hypercar") == CarCapabilities.Family.Hypercar, "numéro de classe LMU");
            Is(CarCapabilities.DashCategory(S("Mystery")) == "auto" && CarCapabilities.DashCategory(S("")) == null && CarCapabilities.DashCategory(S(null)) == null, "classe inconnue");
            // Same category: known families by family, unknown ones by name.
            Is(CarCapabilities.SameCategory("LMGT3", "GT3") && !CarCapabilities.SameCategory("LMGT3", "GTE") && !CarCapabilities.SameCategory("Innovative", "LMGT3")
                && CarCapabilities.SameCategory("Mystery", "mystery ") && !CarCapabilities.SameCategory("Mystery", "Other") && !CarCapabilities.SameCategory("Mystery", "Hyper"), "même catégorie");
            // Badge: unknown classes keep the neutral grey; known badges unchanged.
            Is(BlackBoxPages.Badge("Hyper").badge == "HY" && BlackBoxPages.Badge("LMGT3").badge == "GT3" && BlackBoxPages.Badge("Innovative").color == "#FF8A909C", "badges");
            Is(CarCapabilities.DashHybridMap(new Sample { MotorState = 2, MotorMapMax = 5 })
                && CarCapabilities.DashMapText(new Sample { MotorState = 2, MotorMap = 3, MotorMapMax = 5 }) == "30kW"
                && CarCapabilities.DashMapText(new Sample { MotorState = 2, MotorMap = 3, MotorMapMax = 10 }) == "60kW"
                && CarCapabilities.DashMapText(new Sample { MotorState = 2, MotorMap = 3, MotorMapMax = 12 }) == "3"
                && CarCapabilities.DashMapText(new Sample { MotorState = 0, MotorMap = 3, MotorMapMax = 10 }) == "3"
                && CarCapabilities.DashMapText(new Sample { MotorState = 2, MotorMap = 6, MotorMapMax = 5 }) == "—", "cartographies dash, unités et maxima");
            Is(CarCapabilities.DashMigrationText(new Sample { Car = "Peugeot 9X8", Migration = 1, MigrationMax = 5 }) == "2.0% F"
                && CarCapabilities.DashMigrationText(new Sample { Car = "Peugeot 9X8", Migration = 5, MigrationMax = 5 }) == "OFF"
                && CarCapabilities.DashMigrationText(new Sample { Car = "BMW", Migration = 1, MigrationMax = 5 }) == "1"
                && CarCapabilities.DashMigrationText(new Sample { Car = "Peugeot 9X8", Migration = 6, MigrationMax = 5 }) == "—", "migration sans extrapolation");
            errors += Traffic() ? 0 : 1;
            return errors == 0;
        }

        // Closing traffic from the real scoring reader: a Camaro (Innovative) is traffic for a Hypercar, and a car of a class
        // the plugin does not know still sees the other classes closing (before 1.5 it saw none).
        static bool Traffic()
        {
            var raw = new byte[LmuMemory.Size];
            void D(int offset, double value) => BitConverter.GetBytes(value).CopyTo(raw, offset);
            void I(int offset, int value) => BitConverter.GetBytes(value).CopyTo(raw, offset);
            void T(int offset, string value) { Array.Clear(raw, offset, 32); System.Text.Encoding.UTF8.GetBytes(value).CopyTo(raw, offset); }
            int m = LmuMemory.VehScoring, f = m + LmuMemory.VehSize;
            I(LmuMemory.ScoringInfo + 104, 2); D(LmuMemory.ScoringInfo + 88, 1000);
            I(m, 1); I(f, 2); D(f + 288, 45);
            bool Run(string own, string other, bool expected)
            {
                T(m + 200, own); T(f + 200, other);
                var me = new Sample { Id = 1, Track = "fixture", Session = 10, Class = own, Car = "fixture", Speed = 200 };
                var tracker = new LiveShare.DashTrafficTracker();
                LiveShare.DashTrafficTracker.Frame result = null;
                for (int i = 0; i <= 10; i++)
                {
                    double position = (950 + i * 10) % 1000;
                    D(LmuMemory.ScoringInfo + 68, 10 + i * .2);
                    D(m + 104, position);
                    D(f + 104, (position + 100 - i * 3) % 1000);
                    result = tracker.Update(raw, me);
                }
                bool ok = result != null && (result.front.Length == 1) == expected;
                if (!ok) Console.WriteLine("ÉCHEC Catégories : trafic " + own + " / " + other);
                return ok;
            }
            return Run("Hyper", "Innovative", true) & Run("Innovative", "LMGT3", true) & Run("Mystery", "LMP2", true)
                & Run("Mystery", "Mystery", false) & Run("LMGT3", "GT3", false);
        }
    }
}
