using System;
using System.Collections.Generic;
using System.Linq;

namespace EnduranceManager.SimHub
{
    // The EM dash's figures (src/ecran/dash-lab.html?live=1), asked ten times a second at /ecran/dash on this PC.
    // Read from the last reading of the game (Sample, 10 Hz) and the race figures (CourseView, once a second). A value
    // the game does not give is null, never 0: the page shows « — ».
    public static class DashFeed
    {
        static double? R(double? v, int digits) => v.HasValue && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) ? Math.Round(v.Value, digits) : (double?)null;
        static double? Pos(double v, int digits) => v > 0 ? R(v, digits) : null;

        // The dash's category, chosen from the car being driven (CarCapabilities.cs): a hybrid shows its motor state.
        public static string Family(Sample s)
        {
            switch (CarCapabilities.Classify(s))
            {
                case CarCapabilities.Family.Hypercar: return s.MotorState > 0 ? "hyh" : "hy";
                case CarCapabilities.Family.Lmp2: return "lmp2";
                case CarCapabilities.Family.Lmp3: return "lmp3";
                case CarCapabilities.Family.Gte: return "gte";
                case CarCapabilities.Family.Gt3: return "gt3";
                default: return null;
            }
        }

        static object Setting(int value, int max) => max > 0 && value >= 0 && value <= max ? new[] { value, max } : null;

        // Sky of a forecast node from the game's own words (Course.cs ReadApi): rain, clouds or sun; unknown is null.
        static string Sky(object text)
        {
            string t = (text as string ?? "").ToLowerInvariant();
            if (t == "") return null;
            if (t.Contains("rain") || t.Contains("storm") || t.Contains("drizzle") || t.Contains("pluie") || t.Contains("orage")) return "rain";
            if (t.Contains("cloud") || t.Contains("overcast") || t.Contains("nuage") || t.Contains("couvert")) return "cloud";
            return "sun";
        }

        static double? Number(Dictionary<string, object> d, string key) =>
            d != null && d.TryGetValue(key, out var v) && v != null ? (double?)Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture) : null;
        static object Get(Dictionary<string, object> d, string key) => d != null && d.TryGetValue(key, out var v) ? v : null;

        public static object Build(object reading, CourseView c, LiveSession session)
        {
            if (!(reading is Sample s)) return new { live = false };
            c = c ?? new CourseView();
            bool course = !c.Empty;
            string fam = Family(s);
            // Sectors: this lap's ends (cumulated from the line), the ones not done yet are null. In the first
            // sector the last lap's three show instead. The deltas are against the driver's best sectors.
            double? b1 = Pos(s.BestSector1, 3), b2 = s.BestSector2 > 0 && s.BestSector1 > 0 ? R(s.BestSector2 - s.BestSector1, 3) : null,
                b3 = s.BestLap > 0 && s.BestSector2 > 0 ? R(s.BestLap - s.BestSector2, 3) : null;
            double? t1, t2, t3; bool lastLap = s.Sector == 1;
            if (lastLap)
            {
                t1 = Pos(s.LastSector1, 3); t2 = s.LastSector2 > 0 && s.LastSector1 > 0 ? R(s.LastSector2 - s.LastSector1, 3) : null;
                t3 = s.LastLap > 0 && s.LastSector2 > 0 ? R(s.LastLap - s.LastSector2, 3) : null;
            }
            else
            {
                t1 = Pos(s.CurSector1, 3); t2 = s.Sector == 0 && s.CurSector2 > 0 && s.CurSector1 > 0 ? R(s.CurSector2 - s.CurSector1, 3) : null; t3 = null;
            }
            object Sec(double? t, double? b) => new object[] { t, t.HasValue && b.HasValue ? R(t - b, 3) : null };
            // Stint: the laps since the last one through the pits in this session.
            int? stint = null;
            var laps = session?.Laps;
            if (laps != null && laps.Count > 0) { int n = 0; for (int i = laps.Count - 1; i >= 0 && !laps[i].Pit; i--) n++; stint = n; }
            // The hybrid's power from the motor's torque and revs (kW, + deploying, - recovering).
            double? kw = s.MotorState > 0 ? R(s.MotorTorque * s.MotorRpm * 2 * Math.PI / 60 / 1000, 0) : null;
            string[] nodes = { "START", "NODE_25", "NODE_50", "NODE_75", "FINISH" };
            var w = c.Weather;
            var forecast = nodes.Select(n => new object[] {
                n == "START" ? "DÉBUT" : Get(w, "Weather.TimeUntil_" + n),
                Sky(Get(w, "Weather." + n + "_WNV_SKYStr")),
                R(Number(w, "Weather." + n + "_WNV_RAIN_CHANCE"), 0) }).ToArray();
            bool anyForecast = forecast.Any(f => f[1] != null || f[2] != null);
            int sector = s.Sector == 0 ? 3 : s.Sector;
            bool yellow = s.UnderYellow != 0 || (s.SectorFlags != null && sector >= 1 && sector <= 3 && s.SectorFlags[sector - 1] == 1);
            return new
            {
                live = true,
                fam, cls = s.Class, car = s.Car,
                qual = s.Session >= 5 && s.Session <= 8,
                pos = course ? c.PosInClass : null, cars = course ? c.CarsInClass : null,
                left = s.SessionLeft >= 0 ? R(s.SessionLeft, 0) : null,
                lap = s.LapsDone + 1, lapsLeft = course ? c.LapsLeft : null, stint,
                clock = s.TimeOfDay >= 0 && s.TimeOfDay <= 86400 ? R(s.TimeOfDay, 0) : null,
                wear = s.Wheels?.Select(x => R(x.Wear * 100, 0)).ToArray(),
                temp = s.Wheels?.Select(x => R(x.Temp, 0)).ToArray(),
                brake = s.Wheels?.Select(x => R(x.Brake, 0)).ToArray(),
                comp = new[] { s.FrontCompound, s.FrontCompound, string.IsNullOrEmpty(s.RearCompound) ? s.FrontCompound : s.RearCompound, string.IsNullOrEmpty(s.RearCompound) ? s.FrontCompound : s.RearCompound },
                flat = s.Wheels?.Select(x => x.Flat || x.Off).ToArray(),
                dents = s.Dents, detached = s.Detached,
                water = R(s.Water, 0), oil = R(s.Oil, 0),
                set = new Dictionary<string, object>
                {
                    ["tc"] = Setting(s.TC, s.TCMax), ["tccut"] = Setting(s.TCCut, s.TCCutMax), ["tcslip"] = Setting(s.TCSlip, s.TCSlipMax),
                    ["abs"] = Setting(s.ABS, s.ABSMax), ["map"] = Setting(s.MotorMap, s.MotorMapMax), ["mig"] = Setting(s.Migration, s.MigrationMax),
                    ["bb"] = s.RearBrakeBias > 0 && s.RearBrakeBias < 1 ? R((1 - s.RearBrakeBias) * 100, 1) : null,
                    ["mapText"] = CarCapabilities.MapText(s)
                },
                batt = Telemetry.BatteryPercent(s, 0), kw,
                gear = s.Gear, speed = R(s.Speed, 0), rpm = s.EngineRpm >= 0 ? R(s.EngineRpm, 0) : null, rpmMax = Pos(s.EngineMaxRpm, 0),
                delta = s.BestLap > 0 ? R(s.DeltaBest, 3) : null,
                cur = s.IntoLap > 0 ? R(s.IntoLap, 3) : null, last = Pos(s.LastLap, 3), best = Pos(s.BestLap, 3),
                sec = new[] { Sec(t1, b1), Sec(t2, b2), Sec(t3, b3) }, secLast = lastLap,
                track = R(s.TrackTemp, 0), air = R(s.AirTemp, 0),
                rain = course ? R(c.RainChance ?? Number(w, "Weather.CURRENTNODE_WNV_RAIN_CHANCE"), 0) : null,
                fc = anyForecast ? forecast : null,
                fuel = R(s.Fuel, 1), fuelMax = Pos(s.FuelCapacity, 1), ve = s.Energy >= 0 && s.Energy <= 100 ? R(s.Energy, 1) : null,
                fuelAvg = course ? c.FuelAvg5 : null, fuelLast = course ? c.FuelLastLap : null, fuelLaps = course ? c.FuelLapsLeft : null, fuelNeed = course ? c.FuelNeeded : null,
                veAvg = course ? c.VeAvg5 : null, veLast = course ? c.VeLastLap : null, veLaps = course ? c.VeLapsLeft : null, veNeed = course ? c.VeNeeded : null,
                flag = s.Flag == 6 ? "blue" : yellow ? "yellow" : null, flagSector = sector,
                pit = s.InPits || s.PitLimiter, limiter = s.PitLimiter,
                stop = course ? c.EstimateTotal : null
            };
        }
    }
}
