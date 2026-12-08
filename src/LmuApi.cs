// Ce que LMU dit de la voiture dans son API locale (http://localhost:6397, en lecture seule) : ses temps de service,
// les mêmes pour tous ceux qui la conduisent, sa prévision pour un tour, le nom du réglage chargé et la lumière du jour
// (jour ou nuit). Envoyés avec chaque séance ;
// le site les lit dans cleanService / cleanGame (shared/combos.mjs). Rien ici ne modifie le jeu.
using System;
using System.Linq;
using System.Net.Http;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    // Seconds, litres per second and percent of energy per second, as the game's own table (pitStopTimes). The
    // "…Along" flags are the game's "…Concurrent": 1 when the job runs during the refuelling, 0 when it comes after.
    public class ServiceTimes
    {
        [JsonProperty("fuelRate")] public double? FuelRate;
        [JsonProperty("energyRate")] public double? EnergyRate;
        [JsonProperty("connect")] public double? Connect;
        [JsonProperty("tyres4")] public double? Tyres4;
        [JsonProperty("tyres2")] public double? Tyres2;
        [JsonProperty("wing")] public double? Wing;
        [JsonProperty("brakes")] public double? Brakes;
        [JsonProperty("driver")] public double? Driver;
        [JsonProperty("wingNew")] public double? WingNew;
        [JsonProperty("frontWing")] public double? FrontWing;
        [JsonProperty("frontWingNew")] public double? FrontWingNew;
        [JsonProperty("repair")] public double? Repair;
        [JsonProperty("aeroRepair")] public double? AeroRepair;
        [JsonProperty("pressure")] public double? Pressure;
        [JsonProperty("radiator")] public double? Radiator;
        [JsonProperty("tyresAlong")] public double? TyresAlong;
        [JsonProperty("brakesAlong")] public double? BrakesAlong;
        [JsonProperty("driverAlong")] public double? DriverAlong;
        [JsonProperty("repairAlong")] public double? RepairAlong;
        [JsonProperty("fuelRandom")] public double? FuelRandom;
        [JsonProperty("tyresRandom")] public double? TyresRandom;
        [JsonProperty("driverRandom")] public double? DriverRandom;
        [JsonProperty("repairRandom")] public double? RepairRandom;
    }

    // The game's forecast for one lap (litres, percent of energy) and the ideal temperature of the compound (°C).
    public class GameForecast
    {
        [JsonProperty("fuel")] public double? Fuel;
        [JsonProperty("ve")] public double? Energy;
        [JsonProperty("ideal")] public double? Ideal;
    }

    public class LmuApi
    {
        const string Root = "http://localhost:6397/rest/";
        readonly HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };

        public ServiceTimes Service { get; private set; }
        public GameForecast Game { get; private set; }
        // The setup loaded in the garage (garage › summary › activeSetup), as the pilot named it.
        public string Setup { get; private set; }
        // Daylight from the game's weather (currentWeather › lightLevel: 0 at night, 1 in full day), and when it was read.
        public double? Light { get; private set; }
        public DateTime LightAt { get; private set; }
        public DateTime? ReadAt { get; private set; }
        // The whole pit screen last read (fuelInfo, wearables, currentWeather, teamInfo…), for the race figures (Course.cs).
        public volatile JObject Refuel;
        // One read at a time: a slow answer never piles up calls to the game.
        public bool Busy => busy != 0;
        int busy;
        // Catalogue scoped to the actual car and session. Read only on the API worker, never on the telemetry thread.
        sealed class TyreCatalogue
        {
            public string Key;
            public JObject Source;
            public System.Collections.Generic.Dictionary<int, string>[] Wheels;
        }
        volatile TyreCatalogue tyreCatalogue;
        public static string TyreKey(Sample s) => s.Track + "|" + s.Session + "|" + s.Vehicle + "|" + s.Car;
        internal static System.Collections.Generic.Dictionary<int, string>[] ParseTyreCatalogue(JObject answer)
        {
            var result = Enumerable.Range(0, 4).Select(_ => new System.Collections.Generic.Dictionary<int, string>()).ToArray();
            var options = answer?["tireInvGarageOptions"]?["tireOptions"] as JArray;
            var raw = answer?["pitMenu"]?["pitMenu"];
            JArray menu = raw as JArray;
            if (menu == null && raw?.Type == JTokenType.String) try { menu = JArray.Parse((string)raw); } catch (JsonException failure) { Report.Error("LmuApi.ParseTyreCatalogue", failure); return result; }
            if (options?.Count != 4 || menu == null) return result;
            var names = new[] { "FL TIRE:", "FR TIRE:", "RL TIRE:", "RR TIRE:" };
            for (int i = 0; i < 4; i++)
            {
                var settings = menu.OfType<JObject>().FirstOrDefault(r => string.Equals((string)r["name"], names[i], StringComparison.OrdinalIgnoreCase))?["settings"] as JArray;
                if (settings == null || !(options[i] is JArray choices)) continue;
                foreach (var group in choices.OfType<JObject>().Where(o => o["compoundIndex"]?.Type == JTokenType.Integer && o["index"]?.Type == JTokenType.Integer && o["isUsed"]?.Type == JTokenType.Boolean && !(bool)o["isUsed"]).GroupBy(o => (int)o["compoundIndex"]))
                {
                    var labels = group.Select(o => (int)o["index"]).Where(n => n >= 0 && n < settings.Count)
                        .Select(n => settings[n] as JObject).Where(o => o != null && o["isUsed"]?.Type == JTokenType.Boolean && !(bool)o["isUsed"]).Select(o => (string)o["type"]).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    if (labels.Length == 1) result[i][group.Key] = labels[0];
                }
            }
            return result;
        }
        // Reuse GameApi's existing TireManagement response. No extra REST request for the dash.
        public void RememberTyreCatalogue(string key, JObject answer)
        {
            var current = tyreCatalogue;
            if (answer == null) { if (current != null && current.Key != key) tyreCatalogue = null; return; }
            if (current != null && current.Key == key && ReferenceEquals(current.Source, answer)) return;
            try { tyreCatalogue = new TyreCatalogue { Key = key, Source = answer, Wheels = ParseTyreCatalogue(answer) }; }
            catch (Exception failure) { tyreCatalogue = null; Report.Error("LmuApi.RememberTyreCatalogue", failure); }
        }
        // Use the already acquired, vehicle/session-scoped native estimates. They are NOT the HUD's lap count.
        internal GameForecast ForecastFor(Sample s)
        {
            var current = tyreCatalogue;
            if (current == null || current.Key != TyreKey(s)) return null;
            var usage = current.Source?["expectedUsage"];
            var fuel = Number(usage?["fuelConsumption"]);
            var fraction = Number(usage?["virtualEnergyFractionPerLap"]);
            return new GameForecast {
                Fuel = fuel > 0 && fuel <= s.FuelCapacity ? fuel : null,
                Energy = fraction > 0 && fraction <= 1 ? fraction * 100 : null
            };
        }

        internal static string AxleCompound(Sample s, int i)
        {
            if (s.Wheels == null || s.Wheels.Length != 4) return null;
            var w = s.Wheels[i]; var other = s.Wheels[i ^ 1];
            return !w.Off && !other.Off && w.CompoundIndex == other.CompoundIndex && w.CompoundType == other.CompoundType
                ? (i < 2 ? s.FrontCompound : s.RearCompound) : null;
        }
        // The compound index is read from the current shared-memory wheel, not from its neighbour or a pending pit choice.
        public string[] WheelCompounds(Sample s)
        {
            var result = new string[4];
            if (s.Wheels == null || s.Wheels.Length != 4) return result;
            var c = tyreCatalogue;
            bool matched = c != null && c.Key == TyreKey(s);
            for (int i = 0; i < 4; i++)
            {
                var w = s.Wheels[i];
                if (w.Off) continue;
                if (matched && c.Wheels[i].TryGetValue(w.CompoundIndex, out string label)) { result[i] = label; continue; }
                result[i] = AxleCompound(s, i);
            }
            return result;
        }

        JObject Get(string path)
        {
            try { return JObject.Parse(Tape.Get(client, Root + path)); }
            catch { return null; }
        }

        static double? Number(JToken token) => token != null && token.Type != JTokenType.Null && double.TryParse(token.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : (double?)null;

        // One read of the setup and, with the car in the pits, of the two screens; what is missing keeps its last value.
        // Never throws: it runs on a pool thread, where an error would close SimHub.
        public void Read(string compound, bool setupOnly = false)
        {
            if (System.Threading.Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                ReadSetup();
                if (!setupOnly) ReadScreens(compound);
            }
            catch (Exception failure) { Report.Error("LmuApi.Read", failure); }
            finally { busy = 0; }
        }

        // Only the daylight, read while driving (every minute) so night laps are told from day laps. The game gives it
        // on the pit screen (currentWeather › lightLevel, about 15 KB), not in the smaller game state.
        public void ReadLight()
        {
            if (System.Threading.Interlocked.Exchange(ref busy, 1) == 1) return;
            try { TakeLight(Get("garage/UIScreen/RepairAndRefuel")); }
            catch (Exception failure) { Report.Error("LmuApi.ReadLight", failure); }
            finally { busy = 0; }
        }

        bool TakeLight(JObject answer)
        {
            if (answer != null) Refuel = answer;
            double? light = Number(answer?.SelectToken("$..lightLevel"));
            if (light == null || light < 0 || light > 1) return false;
            Light = light;
            LightAt = Tape.Now;
            return true;
        }

        // The daylight for a lap ending now: the last reading, when it is recent enough to tell day from night.
        public double? CurrentLight() => Light.HasValue && Tape.Now - LightAt < TimeSpan.FromMinutes(3) ? Light : null;

        void ReadSetup()
        {
            var name = Get("garage/summary")?["activeSetup"];
            if (name != null && name.Type == JTokenType.String && ((string)name).Trim() != "") Setup = ((string)name).Trim();
        }

        void ReadScreens(string compound)
        {
            var refuel = Get("garage/UIScreen/RepairAndRefuel");
            TakeLight(refuel);
            var times = refuel?["pitStopTimes"]?["times"];
            if (times != null)
            {
                double? insert = Number(times["FuelInsert"]), remove = Number(times["FuelRemove"]), energy = Number(times["virtualEnergyFillRate"]);
                Service = new ServiceTimes
                {
                    FuelRate = Number(times["FuelFillRate"]), EnergyRate = energy > 0 ? energy * 100 : null,
                    Connect = insert.HasValue || remove.HasValue ? (insert ?? 0) + (remove ?? 0) : (double?)null,
                    Tyres4 = Number(times["FourTireChange"]), Tyres2 = Number(times["TwoTireChange"]), Wing = Number(times["RearWingAdjust"]),
                    Brakes = Number(times["BrakeChange"]), Driver = Number(times["DriverChange"]),
                    WingNew = Number(times["RearWingReplace"]), FrontWing = Number(times["FrontWingAdjust"]), FrontWingNew = Number(times["FrontWingReplace"]),
                    Repair = Number(times["FixAllDamage"]), AeroRepair = Number(times["FixAeroDamage"]), Pressure = Number(times["PressureChange"]),
                    Radiator = Number(times["RadiatorChange"]), TyresAlong = Number(times["TireTimeConcurrent"]), BrakesAlong = Number(times["BrakeTimeConcurrent"]),
                    DriverAlong = Number(times["DriverConcurrent"]), RepairAlong = Number(times["FixTimeConcurrent"]), FuelRandom = Number(times["FuelRandomDelay"]),
                    TyresRandom = Number(times["RandomTireDelay"]), DriverRandom = Number(times["DriverRandom"]), RepairRandom = Number(times["FixRandomDelay"])
                };
                ReadAt = Tape.Now;
            }
            var tyres = Get("garage/UIScreen/TireManagement");
            var usage = tyres?["expectedUsage"];
            if (usage != null)
            {
                var ideal = (tyres["optimalCompoundConditions"]?["compounds"] as JArray)?
                    .FirstOrDefault(item => string.Equals((string)item["type"], compound, StringComparison.OrdinalIgnoreCase));
                double? fraction = Number(usage["virtualEnergyFractionPerLap"]);
                Game = new GameForecast { Fuel = Number(usage["fuelConsumption"]), Energy = fraction > 0 ? fraction * 100 : null, Ideal = Number(ideal?["optimalTemperature"]) };
            }
        }
    }
}
