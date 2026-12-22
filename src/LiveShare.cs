// Mur des stands : pendant que le pilote roule, le plugin partage sa voiture et tout le classement avec son équipe,
// une fois par seconde, par une connexion WebSocket au site (GET /api/combos/plugin/live, server/live.mjs). Les
// coéquipiers le suivent sur la page « Mur des stands ». Le format est celui de shared/live.mjs (FIELD pour les lignes
// du classement, mergeSnapshot pour les changements). Activé par défaut, un interrupteur de l'écran du plugin le coupe.
//
// Quand une page regarde, la voiture est aussi lue trente fois par seconde (vitesse, pédales, volant, rapport ; dix
// avant la 2.4.0). Ces instants partent dix fois par seconde : avec l'envoi de chaque seconde, et entre deux dans un
// petit message rapide (Fast) qui porte aussi la position des voitures quand une page montre la carte. Le reste
// (classement, énergie, pneus…) part toujours une fois par seconde. Dix messages par seconde, seulement quand on regarde.
//
// Pour envoyer le moins possible : tout à l'ouverture de la connexion, puis seulement ce qui a changé. Le site dit si
// quelqu'un regarde (message « mode ») : personne, seulement ce que l'historique demande (tours, arrêts, pilotes…), et
// les positions des voitures seulement quand une page montre la carte.
//
// Tout vient de la même copie de la mémoire du jeu que l'enregistrement des séances (lue dix fois par seconde) ; en
// plus, l'API locale du jeu est lue toutes les 20 s pour les numéros des voitures, et une fois par circuit pour le
// tracé. L'envoi a son propre fil, en priorité minimale : une connexion lente ne retient jamais la lecture du jeu.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public class LiveShare
    {
        const int ScoringInfo = 1632, VehScoring = 2192, VehSize = 584, MaxVehicles = 104,
            TelemetryOff = 128464, TelemInfo = 128468, TelemSize = 1888;
        const string Api = "http://localhost:6397/rest/";

        readonly Func<LinkCode> code;
        readonly HttpClient client = new HttpClient(new Perf.SiteHandler(null)) { Timeout = TimeSpan.FromSeconds(3) };
        // The track's map is big (250 Ko at Le Mans) and the game is slow to give it while driving: more time, and it is
        // asked again 20 s later when it did not come.
        readonly HttpClient mapClient = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly object gate = new object();
        Snapshot pending;
        // The quick message between two snapshots (2.4.0): our car's last frames and, map shown, where the cars are.
        Dictionary<string, object> fastPending;
        List<object[]> fastPositions;
        double fastPositionsEt=double.NaN,fastPositionsLength;
        int fastPositionsSession,fastPositionsCount;
        // Our car thirty times a second while someone watches, sent with the next message (snapshot or quick one).
        // Each: metres into the lap, km/h, throttle %, brake %, steering %, gear.
        List<object[]> frames = new List<object[]>();
        DateTime offeredAt, retryAt;
        int backoff = 5;
        ClientWebSocket socket;
        volatile bool running = true, needMap;
        Thread sender;
        // What the site asks for: someone watching, someone on the map, everything again (it lost what it had).
        volatile bool watching = true, mapShown = true, needFull = true;
        // What the site has, on the sending thread: the changes are worked out against it.
        Dictionary<string, string> sentTop, sentMe;
        Dictionary<int, object[]> sentRows;
        DateTime sentFullAt, lastSentAt;

        // For the settings screen.
        public string Status { get; private set; } = "Pas encore partagé";
        public DateTime? SentAt { get; private set; }

        // Car numbers from the game's standings (slot → number), refreshed aside every 20 s.
        Dictionary<int, string> numbers = new Dictionary<int, string>();
        // Each driver's energy (or fuel) used on his last lap, % of the tank, from the game's strategy screen
        // (strategy/usage keeps every driver's level lap by lap, the other cars' too), read with the numbers.
        Dictionary<string, double> usage = new Dictionary<string, double>();
        DateTime numbersAt;
        int reading;
        sealed class LocalLevels { public string Track; public int Session; public DateTime At; public JArray Rows; }
        volatile LocalLevels localLevels;
        // The track's outline from the game (watch/trackmap), once per track, kept when it matches the car's position.
        string mapTrack;
        List<double[]> mapPoints, mapRaw;
        // The time at each percent of the lap from the best lap driven, kept per car and track while SimHub runs:
        // the qualifying lap still serves in the race, and after a driver swap.
        readonly Dictionary<string, double[]> profiles = new Dictionary<string, double[]>();
        WeakReference<LapTrace> lastProfileTrace;
        string lastProfileKey;
        double lastProfileLength;
        readonly VirtualEnergyTracker energyTracker = new VirtualEnergyTracker();

        public LiveShare(Func<LinkCode> code)
        {
            this.code = code;
            sender = new Thread(SendLoop) { IsBackground = true, Name = "EnduranceManager.Live", Priority = ThreadPriority.Lowest };
            sender.Start();
        }

        public void Stop()
        {
            running = false;
            wake.Set();
        }

        static double F64(byte[] b, int at) => BitConverter.ToDouble(b, at);
        static float F32(byte[] b, int at) => BitConverter.ToSingle(b, at);
        static int I32(byte[] b, int at) => BitConverter.ToInt32(b, at);
        static short I16(byte[] b, int at) => BitConverter.ToInt16(b, at);
        static string Text(byte[] b, int at, int size)
        {
            int end = Array.IndexOf(b, (byte)0, at, size);
            return Encoding.UTF8.GetString(b, at, (end < 0 ? at + size : end) - at).Trim();
        }
        static double? R(double value, int digits) => double.IsNaN(value) || double.IsInfinity(value) ? (double?)null : Math.Round(value, digits, MidpointRounding.AwayFromZero);
        // A lap or sector time, null when the game has none (-1 or 0).
        static double? T(double value) => value > 0 && value < 3600 ? R(value, 3) : null;

        // One snapshot of the game: the session (Top), our car (Me) and the field's rows (FIELD order, id first).
        internal sealed class Snapshot
        {
            public Dictionary<string, object> Top, Me;
            public List<object[]> Field;
        }

        public bool Watching => watching;
        public bool Connected => socket?.State == WebSocketState.Open;

        // The car's frames waiting to go: 2 s at most (30 a second), the most recent kept. A slow or blocked send never
        // lets them pile up (29/11/2026 audit: the frames of a quick message not sent yet were added up without a limit).
        internal const int MaxFrames = 60;
        internal static List<object[]> Recent(List<object[]> all)
        {
            if (all.Count <= MaxFrames) return all;
            Perf.Count("Partage · images voiture abandonnées (plus de 2 s)", all.Count - MaxFrames);
            return all.GetRange(all.Count - MaxFrames, MaxFrames);
        }

        // Called on every reading of the game (thirty a second while watched, 2.4.0): kept only while a page watches,
        // at most 2 s of them.
        public void Frame(Sample s)
        {
            if (!watching) return;
            var frame = new object[] { R(s.LapDist, 0), R(s.Speed, 1), R(s.Throttle * 100, 0), R(s.BrakePedal * 100, 0), R(s.Steer * 100, 0), s.Gear };
            lock (gate) { frames.Add(frame); if (frames.Count > MaxFrames) { frames.RemoveAt(0); Perf.Count("Partage · images voiture abandonnées (plus de 2 s)"); } }
        }

        // Nine times a second between two snapshots, while a page watches: the frames read since the last message and,
        // when a page shows the map, every car's position ([id, x, z] to the metre). Replaced if not sent yet.
        public void Fast(byte[] b)
        {
            if (!watching) return;
            List<object[]> positions = null;
            if (mapShown)
            {
                int count = Math.Max(0,Math.Min(I32(b, ScoringInfo + 104), MaxVehicles)),session=I32(b,ScoringInfo+64);
                double et=F64(b,ScoringInfo+68),length=F64(b,ScoringInfo+88);
                if(fastPositions==null||fastPositionsEt!=et||fastPositionsLength!=length||fastPositionsSession!=session||fastPositionsCount!=count)
                {
                    positions = new List<object[]>(count);
                    for (int i = 0; i < count; i++)
                    {
                        int at = VehScoring + i * VehSize;
                        double x = F64(b, at + 264), z = F64(b, at + 280);
                        if (!double.IsNaN(x) && !double.IsNaN(z)) positions.Add(new object[] { I32(b, at), Math.Round(x), Math.Round(z) });
                    }
                    fastPositions=positions;fastPositionsEt=et;fastPositionsLength=length;fastPositionsSession=session;fastPositionsCount=count;
                }
                else positions=fastPositions;
            }
            else fastPositions=null;
            lock (gate)
            {
                var message = new Dictionary<string, object> { ["v"] = 2, ["f"] = 1, ["et"] = R(F64(b, ScoringInfo + 68), 2) };
                if (frames.Count > 0) { message["tm"] = frames; frames = new List<object[]>(); }
                if (positions != null) message["pos"] = positions;
                if (fastPending != null && fastPending.TryGetValue("tm", out var older) && message.TryGetValue("tm", out var newer))
                    message["tm"] = Recent(((List<object[]>)older).Concat((List<object[]>)newer).ToList());
                else if (fastPending != null && fastPending.ContainsKey("tm") && !message.ContainsKey("tm")) message["tm"] = fastPending["tm"];
                if (fastPending != null) Perf.Count("Partage · messages rapides remplacés avant envoi");
                fastPending = message;
            }
            wake.Set();
        }

        // One snapshot from the copy of the game's memory, handed to the sending thread; the previous one, if not
        // sent yet, is replaced (only the latest state matters).
        public void Offer(byte[] b, Sample s, Recorder recorder, LmuApi api, Computed computed = null)
            => OfferShared(b,s,recorder,api,computed);

        // Only the reader can reuse this snapshot in the same tick; the sender treats it as immutable.
        internal Snapshot OfferShared(byte[] b, Sample s, Recorder recorder, LmuApi api, Computed computed = null)
        {
            if (s.Control < 0 || s.Control > 1) return null;
            Snapshot message;
            try { message = Build(b, s, recorder, api, computed); } catch { return null; }
            lock (gate) { if (pending != null) Perf.Count("Partage · instantanés remplacés avant envoi"); pending = message; offeredAt = DateTime.Now; }
            wake.Set();
            Numbers(s);
            return message;
        }

        // Sharing on but no team code: nothing is built nor read from the game, the screen says why.
        public void Unlinked() => Status = "Colle ton code de liaison pour partager";

        // The snapshot the site would get, for the mur des stands on this PC (Wall.Local, solo): nothing is sent, and what
        // the site connection keeps (the track's map, what was sent) is left alone. Null when nobody drives our car.
        // read: the game's API for the cars' numbers too (not in the replay tests, whose answers come from the recording).
        public JObject Local(byte[] b, Sample s, Recorder recorder, LmuApi api, Computed computed = null, bool read = true)
            => LocalShared(b,s,recorder,api,computed,read,null);

        internal JObject LocalShared(byte[] b, Sample s, Recorder recorder, LmuApi api, Computed computed, bool read, Snapshot shared, CourseView course = null)
        {
            if (s.Control < 0 || s.Control > 1) return null;
            var snap = shared ?? Build(b, s, recorder, api, computed, false);
            if (read) Numbers(s, false);
            var all = JObject.FromObject(snap.Top);
            all["v"] = 2;
            all["me"] = JObject.FromObject(snap.Me);
            all["field"] = JArray.FromObject(snap.Field);
            // Local output has never included site map/XY fields. Modify only our JSON projection, not the shared snapshot.
            if(shared!=null){all.Remove("map");foreach(var row in (JArray)all["field"]){row[24]=JValue.CreateNull();row[25]=JValue.CreateNull();}}
            // Local wall uses the identical full-precision calculation as the black box.
            all["wallTyreTemps"] = JArray.FromObject(s.Wheels.Select(w => w.Off ? (double?)null : R(BlackBoxPages.TyreTemperature(w.Temp, w.InnerIn, w.InnerMid, w.InnerOut), 1)).ToArray());
            all["wallBrakeTemps"] = JArray.FromObject(s.Wheels.Select(w => R(w.Brake, 1)).ToArray());
            all["me"]["underYellow"] = s.UnderYellow;
            all["wallCompoundNames"] = JArray.FromObject(s.WheelCompounds ?? api.WheelCompounds(s));
#if EM_DEV
            string dashClass = CarCapabilities.DashCategory(s);
            bool rpmKnown = s.EngineRpmMax >= 1000 && s.EngineRpmMax <= 30000 && s.EngineRpm >= 0 && s.EngineRpm <= s.EngineRpmMax * 1.2;
            object forecast = null, pitPlan = null;
            double? pitEntry = null;
            double? plannedService = null;
            var energyModel = (JObject)snap.Me["energyModel"];
            double? safe = (double?)energyModel["safeLaps"];
            var sectorLive = DashSectors(s, snap, recorder.Current);
            if (course != null && !course.Empty && course.Track == s.Track && course.Car == s.Car && course.SessionCode == s.Session)
            {
                pitEntry = course.PitEntryDist;
                plannedService = course.NativeEstimateTotal ?? course.EstimateTotal;
                object W(string k) => course.Weather.TryGetValue("Weather." + k, out var value) ? value : null;
                var nodes = new[] { "START", "NODE_25", "NODE_50", "NODE_75", "FINISH" };
                int current = Array.IndexOf(nodes, W("CurrentNodeName") as string);
                pitPlan = new { fuel = course.MenuFuel, energy = course.MenuVe, ratio = course.MenuRatioNumber, tyres = course.MenuTyreType, repairs = course.MenuRepair, estimate = course.EstimateTotal, repairTime = course.EstimateDamage };
                forecast = nodes.Select((node, i) => new {
                    phase = new[] { "DÉBUT", "25%", "50%", "75%", "FIN" }[i],
                    current = i == current, index = i, seconds = W("TimeUntilSeconds_" + node),
                    rain = W(node + "_WNV_RAIN_CHANCEStr"), sky = W(node + "_WNV_SKYStr")
                }).Where(n => current < 0 || n.index >= current).ToArray();
            }
            int? pitEndLap = !s.InPits && !s.Garage ? EnergyMath.LastEntry(s.LapsDone + 1, s.LapDist, F64(b, ScoringInfo + 88), pitEntry, safe) : null;
            bool hasVe = (bool?)energyModel["hasVe"] == true;
            var pitOptions = !s.InPits && !s.Garage && s.Session>=10 && s.Session<=13
                ? EnergyMath.PitOptions(s.LapsDone+1,s.LapDist,F64(b,ScoringInfo+88),pitEntry,
                    (double?)energyModel["raceLapsLeft"],(int?)energyModel["remainingStops"],safe,
                    s.Fuel,s.FuelCapacity,(double?)energyModel["fuelStrategic"],hasVe,
                    snap.Me.TryGetValue("ve",out var pitVeKnown)&&pitVeKnown!=null?(double?)s.Energy:null,
                    (double?)energyModel["veStrategic"]) : new EnergyMath.PitOption[0];
            var nextStop = Computed.ProjectNextStop(b,s,recorder.Current,plannedService);
            all["wallDash"] = JObject.FromObject(new {
                energyModel, pitEndLap, pitOptions, sectorLive, invalid = s.Invalid, motorState = s.MotorState,
                category = dashClass, rejoinLoss = nextStop.loss, rejoinPlace = nextStop.place, wet = s.WetAverage >= 0 && s.WetAverage <= 1 ? R(s.WetAverage * 100, 1) : null, maxLaps = snap.Top.TryGetValue("maxLaps", out var ml) ? ml : null, rawDelta = R(s.DeltaBest, 3), inPits = s.InPits, garage = s.Garage, pitPlan, tyresRenewed = computed?.TyresRenewed, repairObserved = computed?.RepairObserved, fuelDelivered = computed?.FuelDelivered, veDelivered = snap.Me.TryGetValue("ve", out var energyKnown) && energyKnown != null ? computed?.VeDelivered : null, stintSeconds = computed?.StintSeconds(s.Id), boxElapsed = s.PitStateScoring == 3 && !s.Garage ? computed?.ServiceElapsed : null, rpm = rpmKnown ? R(s.EngineRpm, 0) : null, rpmMax = rpmKnown ? R(s.EngineRpmMax, 0) : null, forecast, water = R(s.Water, 1), oil = R(s.Oil, 1), rain = s.Rain >= 0 && s.Rain <= 1 ? R(s.Rain * 100, 1) : null,
                timeOfDay = s.TimeOfDay >= 0 && s.TimeOfDay < 86400 ? R(s.TimeOfDay, 0) : null,
                sessionRemaining = s.SessionLeft >= 0 && s.SessionLeft < 1e6 ? R(s.SessionLeft, 2) : null,
                lapTime = DashLapTime(s), fuelFill = s.FuelCapacity > 0 ? R(s.Fuel / s.FuelCapacity, 4) : null,
                pitLimiter = s.PitLimiter, pitState = s.PitStateScoring, map = CarCapabilities.DashMapText(s), hybridMap = CarCapabilities.DashHybridMap(s), migrationText = CarCapabilities.DashMigrationText(s),
                tcMax = s.TCMax, cutMax = s.TCCutMax, slipMax = s.TCSlipMax, absMax = s.ABSMax, mapMax = s.MotorMapMax, migrationMax = s.MigrationMax,
                mapLevel = s.MotorMapMax > 0 && s.MotorMap >= 0 && s.MotorMap <= s.MotorMapMax ? (int?)s.MotorMap : null,
                motorPowerScale = s.MotorState > 0 && s.MotorMapMax == 5 ? (int?)50 : s.MotorState > 0 && s.MotorMapMax == 10 ? (int?)200 : null,
                motorPower = DashMotorPower(s)
            });
#endif
            var levels = localLevels;
            if (levels != null && levels.Track == s.Track && levels.Session == s.Session && DateTime.UtcNow-levels.At <= TimeSpan.FromSeconds(25)) all["wallLevels"] = levels.Rows.DeepClone();
            return all;
        }

        // Immutable, small local snapshot: no standings, strategy or wheel calculations.
        // Versioned payload shared by the DEV dash, local wall and (after site compatibility update) team wall.
        internal static JObject MakeEnergyModel(byte[] b, Sample s, LiveSession session, LmuApi api, bool veKnown)
        {
            var laps = session?.Laps;
            var fuelUses = EnergyMath.Recent(laps, EnergyMath.Fuel);
            var veUses = EnergyMath.Recent(laps, EnergyMath.Ve);
            double? fuelUse = EnergyMath.Average(fuelUses), veUse = EnergyMath.Average(veUses);
            var strategicFuel = EnergyMath.StrategicRecent(laps,EnergyMath.Fuel);
            var strategicVe = EnergyMath.StrategicRecent(laps,EnergyMath.Ve);
            double? fuelPlan = EnergyMath.Average(strategicFuel), vePlan = EnergyMath.Average(strategicVe);
            double? ratio = EnergyMath.Ratio(laps, out int ratioSamples);
            var nativeForecast = api.ForecastFor(s);
            double? fuelNow = s.Fuel >= 0 && s.FuelCapacity > 0 && s.Fuel <= s.FuelCapacity ? (double?)s.Fuel : null;
            var family = CarCapabilities.Classify(s);
            bool hasVe = veKnown || family == CarCapabilities.Family.Hypercar || family == CarCapabilities.Family.Gt3 || nativeForecast?.Energy > 0;
            double? veNow = veKnown && s.Energy >= 0 && s.Energy <= 100 ? (double?)s.Energy : null;
            double? safe = EnergyMath.SafeRange(fuelNow, fuelPlan, hasVe, veNow, vePlan);
            double? pace = EnergyMath.Pace(laps, false);
            double? raceLaps = Course.ProjectRaceLaps(b, s, pace);
            return JObject.FromObject(new {
                version = 1, fuelAvg = fuelUse, veAvg = veUse, fuelLast = EnergyMath.Latest(fuelUses), veLast = EnergyMath.Latest(veUses),
                ratio, ratioSamples, hasVe, fuelSamples = fuelUses.Length, veSamples = veUses.Length,
                fuelStrategic = fuelPlan, veStrategic = vePlan, fuelStrategicSamples = strategicFuel.Length, veStrategicSamples = strategicVe.Length,
                // Both are estimates until the exact HUD fields are identified. The game's own expectedUsage is the startup fallback.
                fuelLaps = EnergyMath.Range(fuelNow, fuelUse ?? nativeForecast?.Fuel),
                veLaps = EnergyMath.Range(veNow, veUse ?? nativeForecast?.Energy),
                fuelLapsSource = fuelUse.HasValue ? "EM" : nativeForecast?.Fuel > 0 ? "LMU_EXPECTED_USAGE" : null,
                veLapsSource = veUse.HasValue ? "EM" : nativeForecast?.Energy > 0 ? "LMU_EXPECTED_USAGE" : null,
                safeLaps = safe, pacePerformance = EnergyMath.Pace(laps, true), paceStrategic = pace,
                raceLapsLeft = raceLaps, fuelNeeded = EnergyMath.Needed(raceLaps, fuelPlan), veNeeded = hasVe ? EnergyMath.Needed(raceLaps,vePlan) : null,
                remainingStops = EnergyMath.RequiredStops(raceLaps, fuelNow, s.FuelCapacity, fuelPlan, hasVe, veNow, vePlan)
            });
        }

        // Sector times from scoring, against the valid PERSONAL references that existed before this lap.
        // Leave purple/class-best out until the native sector semantics have been verified.
        internal static object DashSectors(Sample s, Snapshot snap, LiveSession session)
        {
            var laps = session?.Laps ?? new List<LiveLap>();
            var row = snap.Field.FirstOrDefault(x => Convert.ToInt32(x[0]) == s.Id);
            var last = laps.LastOrDefault(l => l.N == s.LapsDone && l.S1 > 0 && l.S2 > 0 && l.S3 > 0);
            double? time = DashLapTime(s);
            bool showLast = last != null && time >= 0 && time <= 2.5;
            var current = new double?[3];
            if (showLast) current = new[] {last.S1,last.S2,last.S3};
            else if (row != null && row.Length > 18 && (s.Sector == 2 || s.Sector == 0))
            {
                double? first = row[17] as double?, second = row[18] as double?;
                if (first > 0 && first < 3600) current[0] = first;
                if (s.Sector == 0 && first > 0 && second > first && second < 3600) current[1] = second-first;
            }
            int beforeLap = showLast ? s.LapsDone : s.LapsDone+1;
            var valid = laps.Where(l => l.N < beforeLap && !l.Pit && !l.Invalid).ToList();
            double? Best(int i)
            {
                var values = valid.Select(l => i == 0 ? l.S1 : i == 1 ? l.S2 : l.S3).Where(v => v > 0 && v < 3600).ToArray();
                return values.Length > 0 ? values.Min() : null;
            }
            return Enumerable.Range(0,3).Select(i => new {
                time = current[i], reference = Best(i), invalid = showLast ? last.Invalid : s.Invalid
            }).ToArray();
        }

        // UTC stamp is the read time, ET is the game's own clock. Never interpolate gear or speed.
        internal static object DashFast(Sample s, byte[] memory = null, CourseView course = null, object shift = null)
        {
            bool rpmKnown = s.EngineRpmMax >= 1000 && s.EngineRpmMax <= 30000 && s.EngineRpm >= 0 && s.EngineRpm <= s.EngineRpmMax * 1.2;
            double? boxGap = memory != null && course != null && !course.Empty && course.Track == s.Track && course.Car == s.Car && course.SessionCode == s.Session && s.InPits && !s.Garage && s.PitStateScoring == 2 ? PitBoxLongitudinal(s.LapDist, s.PitLapDist, F64(memory, ScoringInfo + 88), course.PitEntryDist) : null;
            return new {
                boxGap, shift, pitLimiter = s.PitLimiter, inPits = s.InPits, lapTime = DashLapTime(s), at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), et = R(s.ET, 6), track = s.Track, session = s.Session, car = s.Car,
                speed = s.Speed >= 0 && s.Speed <= 600 ? R(s.Speed, 0) : null,
                gear = s.Gear >= -1 && s.Gear <= 12 ? (s.Gear < 0 ? "R" : s.Gear == 0 ? "N" : s.Gear.ToString(System.Globalization.CultureInfo.InvariantCulture)) : null,
                rpm = rpmKnown ? R(s.EngineRpm, 0) : null, rpmMax = rpmKnown ? R(s.EngineRpmMax, 0) : null,
                delta = !s.InPits && Math.Abs(s.DeltaBest) < 60 ? R(s.DeltaBest, 3) : null,
                power = DashMotorPower(s), motorState = s.MotorState
            };
        }

        internal static double? DashMotorPower(Sample s)
        {
            if (s.MotorState < 1 || s.MotorState > 3) return null;
            // Keep the measured sign until the game's separate state and torque convention are verified on track.
            return R(s.MotorTorque * s.MotorRpm * Math.PI / 30000, 1);
        }

        // The lap running now from the telemetry clock (mElapsedTime - mLapStartET), as fast as speed and gear; the
        // scoring's mTimeIntoLap only when the telemetry gives no lap start.
        internal static double? DashLapTime(Sample s)
        {
            double t = s.ET - s.LapStartET;
            if (s.LapStartET > 0 && t >= 0 && !double.IsNaN(t) && !double.IsInfinity(t)) return R(t, 3);
            return s.IntoLap >= 0 ? R(s.IntoLap, 3) : null;
        }

        // Native scoring coordinates are longitudinal track references, NOT the physical pit-lane path.
        // Require an official entry reference and plausible positions in the same forward half-lap.
        internal static double? PitBoxLongitudinal(double position, double box, double length, double? entry)
        {
            if (!(length > 100 && length < 100000 && entry >= 0 && entry < length && box > 0 && box < length && position >= 0 && position < length)) return null;
            double FromEntry(double p) => (p - entry.Value + length) % length;
            double target = FromEntry(box), current = FromEntry(position);
            if (!(target > 0 && target < Math.Min(length / 2, 1500) && current < Math.Min(length / 2, 1700))) return null;
            return R(target - current, 0);
        }

        // Dash-only catch alerts. Use scoring clock and measured change of signed distance,
        // never the instantaneous difference in speed in a corner. No additional LMU read.
        internal sealed class DashTrafficTracker
        {
            internal sealed class Alert
            {
                public int id;
                public string badge, color, name;
                public double seconds, metres;
            }
            internal sealed class Frame
            {
                public long at;
                public string track, car;
                public int session;
                public Alert[] front, rear;
            }
            sealed class History
            {
                public double time, gap;
                public string cls;
            }
            readonly Dictionary<int, Queue<History>> histories = new Dictionary<int, Queue<History>>();
            readonly Dictionary<int, (double et, double gap, Alert alert)> lastGood = new Dictionary<int, (double, double, Alert)>();
            string key;
            double lastEt = -1;
            Frame last;
            public void Clear() { histories.Clear(); lastGood.Clear(); key = null; lastEt = -1; last = null; }
            static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
            internal static double SignedGap(double own, double other, double length)
            {
                double d = (other - own) % length;
                if (d > length / 2) d -= length;
                if (d < -length / 2) d += length;
                return d;
            }
            internal static double? Catch(double previous, double current, double elapsed)
            {
                if (!Finite(previous) || !Finite(current) || elapsed < 1.2 || elapsed > 4 || Math.Sign(previous) != Math.Sign(current)
                    || Math.Abs(current) < 3 || Math.Abs(current) > 780) return null;
                double closing = (Math.Abs(previous) - Math.Abs(current)) / elapsed;
                if (closing < 2 || closing > 65) return null;
                double eta = Math.Abs(current) / closing;
                return eta <= 12 ? Math.Round(eta, 1) : (double?)null;
            }
            public Frame Update(byte[] b, Sample s)
            {
                if (s.InPits || s.Garage || s.PitStateScoring >= 2 || s.UnderYellow == 1) { Clear(); return null; }
                double length = F64(b, ScoringInfo + 88), et = F64(b, ScoringInfo + 68);
                string nowKey = s.Track + "|" + s.Session + "|" + s.Id + "|" + s.Car;
                if (!Finite(et) || !Finite(length) || length < 100 || !Finite(s.Speed) || s.Speed < 50) { Clear(); return null; }
                if (nowKey != key || et < lastEt || et - lastEt > 1.5) { Clear(); key = nowKey; }
                if (et == lastEt) return last;
                lastEt = et;
                int count = Math.Max(0, Math.Min(I32(b, ScoringInfo + 104), MaxVehicles));
                int mine = -1;
                for (int i = 0; i < count; i++) if (I32(b, VehScoring + i * VehSize) == s.Id) { mine = VehScoring + i * VehSize; break; }
                if (mine < 0) { Clear(); return null; }
                double own = F64(b, mine + 104);
                // Another category: another known family, or an unknown class with another name (LMU 1.5 Innovative, a
                // future class). A car whose class is not read is never an alert.
                if (!Finite(own) || string.IsNullOrWhiteSpace(s.Class)) { Clear(); return null; }
                var present = new HashSet<int>();
                var front = new List<Alert>(); var rear = new List<Alert>();
                for (int i = 0; i < count; i++)
                {
                    int p = VehScoring + i * VehSize, id = I32(b, p);
                    if (id == s.Id || b[p + 198] != 0 || b[p + 507] != 0 || b[p + 457] >= 2 || (sbyte)b[p + 103] != 0) continue;
                    string cls = Text(b, p + 200, 32);
                    if (string.IsNullOrWhiteSpace(cls) || CarCapabilities.SameCategory(cls, s.Class)) continue;
                    double pos = F64(b, p + 104);
                    if (!Finite(pos)) continue;
                    double gap = SignedGap(own, pos, length);
                    if (Math.Abs(gap) > 900 || Math.Abs(gap) < 3) continue;
                    // Discard any stopped or extremely slow car: this is a closing-traffic alert, not a yellow flag.
                    double vx = F64(b, p + 288), vy = F64(b, p + 296), vz = F64(b, p + 304);
                    double speed = Math.Sqrt(vx * vx + vy * vy + vz * vz) * 3.6;
                    if (!Finite(speed) || speed < 50 || speed > 600) continue;
                    present.Add(id);
                    if (!histories.TryGetValue(id, out var q)) histories[id] = q = new Queue<History>();
                    if (q.Count > 0 && (q.Peek().cls != cls || Math.Sign(q.Peek().gap) != Math.Sign(gap))) { q.Clear(); lastGood.Remove(id); }
                    q.Enqueue(new History { time = et, gap = gap, cls = cls });
                    while (q.Count > 1 && et - q.Peek().time > 3) q.Dequeue();
                    var old = q.Peek(); var eta = Catch(old.gap, gap, et - old.time);
                    // Both halves of the observation must be closing: reject transient braking/oscillation.
                    bool stable = false;
                    if (eta.HasValue && q.Count >= 4)
                    {
                        var mid = q.ElementAt(q.Count / 2);
                        stable = Math.Abs(old.gap) > Math.Abs(mid.gap) && Math.Abs(mid.gap) > Math.Abs(gap);
                    }
                    Alert alert;
                    if (stable)
                    {
                        var (badge, color) = BlackBoxPages.Badge(cls);
                        alert = new Alert { id = id, badge = badge, color = color, name = BlackBoxPages.Short(Text(b, p + 4, 32)), seconds = eta.Value, metres = Math.Round(Math.Abs(gap)) };
                        lastGood[id] = (et, gap, alert);
                    }
                    else if (lastGood.TryGetValue(id, out var previous) && et-previous.et <= .5 && Math.Sign(previous.gap)==Math.Sign(gap)
                        && Math.Abs(gap) <= Math.Abs(previous.gap)+5)
                    {
                        // Brief anti-flicker hold only for a still-present car, not a passed/stopped/in-pit rival.
                        alert = new Alert { id=id, badge=previous.alert.badge, color=previous.alert.color, name=previous.alert.name,
                            seconds=Math.Round(Math.Max(.1,previous.alert.seconds-(et-previous.et)),1), metres=Math.Round(Math.Abs(gap)) };
                    }
                    else { lastGood.Remove(id); continue; }
                    (gap > 0 ? front : rear).Add(alert);
                }
                foreach (int id in histories.Keys.Where(id => !present.Contains(id)).ToArray()) { histories.Remove(id); lastGood.Remove(id); }
                return last = new Frame { at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), track = s.Track, session = s.Session, car = s.Car,
                    front = front.OrderBy(a => a.seconds).Take(2).ToArray(), rear = rear.OrderBy(a => a.seconds).Take(2).ToArray() };
            }
        }

        // Lightweight local traffic only; no room calculations, no network sharing.
        // pitEntry: the game's official start of the pit lane (REST GetGameState.PitEntryDist), null when unknown.
        public sealed class TrafficFieldCache
        {
            internal string Track;
            internal int Session, Player;
            internal double Length, Et;
            internal double? Entry, Own;
            internal List<object[]> Cars;
            internal object Pit;
#if EM_DEV
            internal PitSpatialRoute Spatial;
            internal PitSpatialRoute.Geometry SpatialGeometry;
            internal double? DisplayOwn;
#endif
            public void Clear(){Cars=null;Pit=null;Own=null;
#if EM_DEV
                Spatial?.ResetPassages();SpatialGeometry=null;DisplayOwn=null;
#endif
            }
        }

        public static bool NeedsPitCollection(byte[] b, Sample s, TrafficFieldCache cache)
        {
#if EM_DEV
            double length = F64(b, ScoringInfo + 88);
            return length > 100 && !double.IsInfinity(length) && PitCatalog.Get(s.Track, length) == null
                && (cache.Spatial == null || !cache.Spatial.Matches(s.Track, length, s.Session) || !cache.Spatial.CollectionFinished);
#else
            return false;
#endif
        }

        public static object LocalTraffic(byte[] b, Sample s, double? pitEntry = null, BlackBoxRow[] relative = null, TrafficFieldCache cache = null, bool allowSpatial = true)
        {
            double length = F64(b, ScoringInfo + 88);
            if (!(length > 0) || double.IsInfinity(length)) return null;
            double et = F64(b, ScoringInfo + 68);
            if (double.IsNaN(et) || double.IsInfinity(et)) return null;
            bool cached=cache?.Cars!=null && cache.Track==s.Track && cache.Session==s.Session && cache.Player==s.Id && cache.Length==length && cache.Et==et && cache.Entry==pitEntry;
            int count = Math.Max(0, Math.Min(I32(b, ScoringInfo + 104), MaxVehicles));
            var cars = cached?cache.Cars:new List<object[]>(count);
            double? own = cached?cache.Own:null, farthestBox = null;
            bool entryKnown = pitEntry >= 0 && pitEntry < length;
#if EM_DEV
            // A published layout always wins. Never reopen collection for a validated geometry.
            bool experimental=allowSpatial&&cache!=null&&PitCatalog.Get(s.Track,length)==null;
            if(!experimental&&cache!=null&&cache.Spatial!=null){cache.Spatial.ResetPassages();cache.Spatial=null;cache.SpatialGeometry=null;cache.DisplayOwn=null;cached=false;cars=new List<object[]>(count);own=null;}
            if(experimental&&(!cached&&(cache.Spatial==null||!cache.Spatial.Matches(s.Track,length,s.Session)||et<cache.Et)))
                cache.Spatial=new PitSpatialRoute(s.Track,length,s.Session);
            var route=experimental&&!cached?cache.Spatial.GetOrLoad():null;
            var seen=route!=null?new HashSet<int>():null;
            double? displayOwn=experimental&&cached?cache.DisplayOwn:null;
#endif
            if(!cached)for (int i = 0; i < count; i++)
            {
                int at = VehScoring + i * VehSize;
                // mPitLapDist (+524, float): where each car's own pit box is along the lap. The farthest box after the
                // official entry gives the official length of the box area.
                double box = F32(b, at + 524);
                if (entryKnown && box > 0 && box < length) { double from = ((box - pitEntry.Value) % length + length) % length; if (from < length / 2 && (farthestBox == null || from > farthestBox)) farthestBox = from; }
                double d = F64(b, at + 104);
                if (double.IsNaN(d) || double.IsInfinity(d) || b[at + 507] != 0 || (sbyte)b[at + 103] != 0) continue;
                // mLocalVel (+288, 3 doubles, m/s): the game's own speed of every car, equal to the REST API's.
                double vx = F64(b, at + 288), vy = F64(b, at + 296), vz = F64(b, at + 304), v = Math.Sqrt(vx * vx + vy * vy + vz * vz) * 3.6;
                int id = I32(b, at);
#if EM_DEV
                double display=d;
                bool spatialRoute=false;
                if(route!=null && (sbyte)b[at+197]>=0 && (sbyte)b[at+197]<=2)
                {
                    // Map of LMU (PitMap.cs): every car seen places the map on the lap and shows the limiter lines;
                    // a car on the pit line is drawn from its real place on it.
                    double x=F64(b,at+264),y=F64(b,at+272),z=F64(b,at+280);bool inPits=b[at+198]!=0;
                    seen.Add(id);spatialRoute=route.Observe(id,et,d,x,y,z,inPits,b[at+457],out display);
                }
#endif
                if (id == s.Id) own = d;
#if EM_DEV
                if(id==s.Id&&spatialRoute)displayOwn=display;
#endif
                // mPitState (+457), already used in Field(): 0 none, 1 asked, 2 entering, 3 stopped, 4 leaving.
                // Append it to the local wall only; the existing six fields retain their indices.
#if EM_DEV
                if(spatialRoute) cars.Add(new object[] { id, R(d, 1), b[at + 198] != 0, b[at + 505] == 1, (sbyte)b[at + 102], double.IsNaN(v) || double.IsInfinity(v) ? (double?)null : R(v, 1), b[at + 457], false, R(display,1), true });
                else
#endif
                cars.Add(new object[] { id, R(d, 1), b[at + 198] != 0, b[at + 505] == 1, (sbyte)b[at + 102], double.IsNaN(v) || double.IsInfinity(v) ? (double?)null : R(v, 1), b[at + 457] });
            }
 #if EM_DEV
            if(route!=null)route.Retain(seen);
            var spatialGeometry=experimental?(cached?cache.SpatialGeometry:route?.DisplayResult):null;
            if(!cached&&cache!=null){cache.SpatialGeometry=spatialGeometry;cache.DisplayOwn=displayOwn;}
#endif
            // Positions come from the scoring block (5 Hz): they carry its clock mCurrentET, never the 100 Hz telemetry
            // clock, so a frame whose positions did not move keeps the same time and the page skips it.
            object pit = cached?cache.Pit:entryKnown ? new { entry = R(pitEntry.Value, 1), boxes = farthestBox.HasValue ? R(farthestBox.Value, 1) : (double?)null } : null;
            if(!cached && cache!=null){cache.Track=s.Track;cache.Session=s.Session;cache.Player=s.Id;cache.Length=length;cache.Et=et;cache.Entry=pitEntry;cache.Own=own;cache.Cars=cars;cache.Pit=pit;}
            return new { track = s.Track, session = s.Session, et = R(et, 3), length, me = s.Id, dist = R(own ?? s.LapDist, 1), pit,
#if EM_DEV
                spatialPit=spatialGeometry, spatialStatus=experimental?cache.Spatial?.Status:null, spatialWhy=experimental?cache.Spatial?.Refusal:null, displayDist=displayOwn.HasValue?R(displayOwn.Value,1):(double?)null,
#endif
                yellow = s.UnderYellow == 1, sectors = s.SectorFlags, cars, relative, inputs = new[] { R(s.Throttle * 100, 1), R(s.BrakePedal * 100, 1), R(s.Steer * 100, 1), R(s.Speed, 1) } };
        }

        // The game's API every 20 s for the cars' numbers (and once per track for its map).
        void Numbers(Sample s, bool wantMap = true)
        {
            if (DateTime.Now - numbersAt > TimeSpan.FromSeconds(20) && Interlocked.Exchange(ref reading, 1) == 0)
            {
                numbersAt = DateTime.Now;
                string track = s.Track; int session = s.Session;
                double x = s.X, z = s.Z;
                bool onTrack = !s.InPits && s.Speed > 50;
                ThreadPool.QueueUserWorkItem(_ => { try { ReadGame(track, session, x, z, onTrack, wantMap); } catch (Exception failure) { Report.Error("LiveShare.ReadGame", failure); } finally { reading = 0; } });
            }
        }

        // site: for the site (positions only when a page shows the map, the track's map once); else for this PC.
        internal Snapshot Build(byte[] b, Sample s, Recorder recorder, LmuApi api, Computed computed, bool site = true)
        {
            int count = Math.Min(I32(b, ScoringInfo + 104), MaxVehicles);
            double length = F64(b, ScoringInfo + 88);
            bool positions = site && mapShown;
            var field = new List<object[]>(count);
            // Each car's telemetry slot, by id: the compound it runs and its body damage (8 zones, 0 to 2 each), as the
            // game shows them on track. To check online: whether LMU fills them for the other drivers' cars.
            var telemetry = new Dictionary<int, int>();
            for (int k = 0, active = Math.Min((int)b[TelemetryOff], MaxVehicles); k < active; k++) telemetry[I32(b, TelemInfo + k * TelemSize)] = TelemInfo + k * TelemSize;
            var used = usage;
            for (int i = 0; i < count; i++)
            {
                int at = VehScoring + i * VehSize, id = I32(b, at);
                string vehicle = Text(b, at + 36, 64), driver = Text(b, at + 4, 32);
                string compound = null, wheels = null, model = null;
                double? damage = null;
                if (telemetry.TryGetValue(id, out int t))
                {
                    // Plugin 2.5: the compound of each wheel (FL, FR, RL, RR) as the game's index and type, « 1.0 1.0 2.0 2.0 ».
                    wheels = string.Join(" ", Enumerable.Range(0, 4).Select(w => b[t + 848 + w * 260 + 240] + "." + b[t + 848 + w * 260 + 241]));
                    string front = Text(b, t + 620, 18), rear = Text(b, t + 638, 18);
                    compound = front == "" ? null : rear == "" || rear == front ? front : front + " / " + rear;
                    int dents = 0;
                    for (int d = 0; d < 8; d++) dents += b[t + 544 + d];
                    damage = R(dents / 16.0 * 100, 0);
                    // The car's model as LMU names it (« Oreca 07 »), same place as our own car's (Live.cs), for its logo.
                    // The entry name above is often the team's: a logo is never taken from it.
                    string named = Text(b, t + 796, 30);
                    model = named == "" ? null : named;
                }
                field.Add(new object[]
                {
                    id, b[at + 199], Text(b, at + 200, 32), driver, vehicle, Number(id, vehicle), I16(b, at + 100), R(F64(b, at + 104), 1),
                    b[at + 507] != 0 ? 2 : b[at + 198] != 0 ? 1 : 0, I16(b, at + 192), I16(b, at + 194), T(F64(b, at + 168)), T(F64(b, at + 144)),
                    T(F64(b, at + 152)), T(F64(b, at + 160)), T(F64(b, at + 128)), T(F64(b, at + 136)), T(F64(b, at + 176)), T(F64(b, at + 184)),
                    // The game's gaps are not sent: the site measures them on track (0 for a lapped car in LMU).
                    null, null, null, null, (sbyte)b[at + 103], positions ? R(F64(b, at + 264), 1) : null, positions ? R(F64(b, at + 280), 1) : null,
                    // What the game says the car has left in its tank (or of its virtual energy), 0 to 255.
                    R(b[at + 578] / 2.55, 1),
                    compound, damage, used.TryGetValue(DriverKey(driver), out double lap) ? R(lap, 2) : null,
                    // Plugin 2.5: wheels' compounds, the game's pit state (0 none, 1 asked, 2 entering, 3 stopped, 4 leaving),
                    // the flag shown to the car (6 blue) and under yellow.
                    wheels, b[at + 457], b[at + 504], b[at + 505],
                    // Computed.cs: laps since the car left the pits, its last lane and box times (s).
                    computed?.OutLaps(id, I16(b, at + 100)), computed?.Pit(id)?.Lane, computed?.Pit(id)?.Box,
                    // Plugin mur: lap of the last stop, and while in the lane, lane and box times so far (s).
                    computed?.StopLap(id), computed?.LaneNow(id), computed?.BoxNow(id),
                    // Plugin mur and site: the car's model (FIELD « model » of shared/live.mjs, after the three above).
                    model
                });
            }
            // A car without virtual energy (LMP2) shows its fuel instead: energy counts once the game gave some.
            bool hasEnergy = energyTracker.Observe(s);
            var session = recorder.Current;
            string profileKey = s.Track + "|" + s.Car;
            if (session?.Trace != null && length > 100 &&
                (lastProfileTrace==null || !lastProfileTrace.TryGetTarget(out var oldTrace) || !ReferenceEquals(oldTrace,session.Trace) || lastProfileLength!=length || lastProfileKey!=profileKey))
            {
                lastProfileTrace=new WeakReference<LapTrace>(session.Trace);lastProfileLength=length;lastProfileKey=profileKey;
                var made = Profile(session.Trace, length);
                if (made != null && (!profiles.TryGetValue(profileKey, out var known) || made[100] < known[100])) profiles[profileKey] = made;
            }
            profiles.TryGetValue(profileKey, out var profile);
            var service = api.Service;
            var top = new Dictionary<string, object>
            {
                ["track"] = s.Track, ["session"] = s.Session, ["et"] = R(F64(b, ScoringInfo + 68), 2), ["end"] = R(F64(b, ScoringInfo + 76), 1),
                ["maxLaps"] = I32(b, ScoringInfo + 84), ["length"] = R(length, 1), ["phase"] = b[ScoringInfo + 108], ["yellow"] = (sbyte)b[ScoringInfo + 109],
                ["air"] = R(s.AirTemp, 1), ["trackTemp"] = R(s.TrackTemp, 1), ["rain"] = R(s.Rain, 2), ["wet"] = s.Wet >= 0 && s.Wet <= 1 ? R(s.Wet, 2) : null,
                ["light"] = api.CurrentLight(),
                // Plugin 2.5: yellow per sector, start lights, the track's grip and cloud cover (the game's levels), the
                // time of day (hours), the line's average wetness, the wind (m/s), track limits steps for a penalty.
                ["sectorFlags"] = s.SectorFlags, ["lights"] = s.StartLight, ["grip"] = s.TrackGrip, ["clouds"] = s.Clouds,
                ["tod"] = s.TimeOfDay >= 0 && s.TimeOfDay <= 86400 ? R(s.TimeOfDay, 0) : null, ["wetAvg"] = s.WetAverage >= 0 && s.WetAverage <= 1 ? R(s.WetAverage, 2) : null, ["wind"] = R(s.Wind, 1),
                ["limitsPenalty"] = s.LimitsPerPenalty
            };
            var me = new Dictionary<string, object>
            {
#if EM_DEV
                ["energyModel"] = MakeEnergyModel(b, s, session, api, hasEnergy),
#endif
                ["id"] = s.Id, ["driver"] = s.Driver, ["car"] = s.Car, ["vehicle"] = s.Vehicle, ["cls"] = s.Class,
                ["compound"] = string.IsNullOrEmpty(s.RearCompound) || s.RearCompound == s.FrontCompound ? s.FrontCompound : s.FrontCompound + " / " + s.RearCompound,
                ["cur"] = R(s.IntoLap, 2), ["pit"] = s.Garage ? 2 : s.InPits ? 1 : 0, ["ve"] = hasEnergy ? R(s.Energy, 2) : null,
                ["fuel"] = R(s.Fuel, 2), ["capacity"] = R(s.FuelCapacity, 1),
                // Per wheel: wear, carcass, pressure, brake and (2.4.0) the tread's inner, middle and outer temperatures.
                ["wheels"] = s.Wheels.Select(w => new object[] { R(w.Wear * 100, 1), R(w.Temp, 0), R(w.Pressure, 1), R(w.Brake, 0),
                    new[] { R(w.TreadIn, 0), R(w.TreadMid, 0), R(w.TreadOut, 0) },
                    // Plugin 2.5: inner layer (inner, middle, outer), the compound's best temperature, its index and type,
                    // puncture, lost wheel.
                    new[] { R(w.InnerIn, 0), R(w.InnerMid, 0), R(w.InnerOut, 0) }, w.Optimal > 0 ? R(w.Optimal, 0) : null,
                    w.CompoundIndex, w.CompoundType, w.Flat, w.Off }).ToArray(),
                // The eight dent zones, 0 to 2 each.
                ["damage"] = R(s.Damage / 16.0 * 100, 0), ["dents"] = s.Dents, ["detached"] = s.Detached,
                ["stops"] = (session?.Stops ?? new List<LiveStop>()).Select(stop => new Dictionary<string, object>
                {
                    ["lap"] = stop.Lap, ["lane"] = stop.Lane, ["stopped"] = stop.Stationary, ["ve"] = stop.Energy, ["fuel"] = stop.Fuel,
                    ["tyres"] = stop.Tyres, ["drive"] = Drive(stop, profile, length), ["driver"] = stop.Driver
                }).ToArray(),
                ["service"] = service == null ? null : new Dictionary<string, object>
                {
                    ["connect"] = service.Connect, ["energyRate"] = service.EnergyRate, ["fuelRate"] = service.FuelRate, ["tyres4"] = service.Tyres4,
                    ["tyresAlong"] = service.TyresAlong, ["driver"] = service.Driver, ["driverAlong"] = service.DriverAlong
                },
                ["profile"] = profile,
                // The settings in the car (levels, 0 steps: the car has none), the hybrid and the track limits.
                ["control"] = new Dictionary<string, object>
                {
                    ["tc"] = Level(s.TC, s.TCMax), ["cut"] = Level(s.TCCut, s.TCCutMax), ["slip"] = Level(s.TCSlip, s.TCSlipMax), ["abs"] = Level(s.ABS, s.ABSMax),
                    ["map"] = Level(s.MotorMap, s.MotorMapMax), ["mig"] = Level(s.Migration, s.MigrationMax),
                    ["arbF"] = Level(s.AntiSwayFront, s.AntiSwayFrontMax), ["arbR"] = Level(s.AntiSwayRear, s.AntiSwayRearMax),
                    ["bias"] = s.RearBrakeBias > 0 && s.RearBrakeBias < 1 ? R((1 - s.RearBrakeBias) * 100, 1) : null
                },
                ["limits"] = b[ScoringInfo + 352] > 0 ? R((double)s.TrackLimitsSteps / b[ScoringInfo + 352], 2) : null,
                ["battery"] = Telemetry.BatteryPercent(s), ["regen"] = GameApi.RegenKw(s.RegenSettingLevel, s.MotorMapMax), ["regenSource"] = s.RegenSettingLevel.HasValue ? "estimated" : null, ["delta"] = R(s.DeltaBest, 2),
                ["water"] = R(s.Water, 1), ["oil"] = R(s.Oil, 1),
                // Plugin 2.5: the aids at work, limiters, wipers, lift and coast, the hybrid motor, the game's gaps to the
                // cars ahead and behind (s), the last impact, the flag shown to us.
                ["aids"] = new Dictionary<string, object> { ["abs"] = s.AbsOn, ["tc"] = s.TcOn, ["pitLimiter"] = s.PitLimiter, ["limiter"] = s.SpeedLimiter, ["wipers"] = s.Wipers, ["lights"] = s.Headlights },
                ["liftCoast"] = s.LiftCoast,
                ["motor"] = s.MotorState == 0 ? null : new Dictionary<string, object> { ["state"] = s.MotorState, ["temp"] = R(s.MotorTemp, 1), ["water"] = R(s.MotorWater, 1), ["rpm"] = R(s.MotorRpm, 0), ["torque"] = R(s.MotorTorque, 1), ["soc"] = Telemetry.BatteryPercent(s) },
                ["gaps"] = new[] { R(Math.Abs(s.GapAhead), 3), R(s.GapBehind, 3) },
                ["impact"] = s.ImpactET > 0 ? new[] { R(s.ImpactET, 2), R(s.ImpactForce, 0) } : null,
                ["flag"] = s.Flag, ["pitState"] = s.PitStateScoring,
                ["optimal"] = computed?.Optimal, ["predicted"] = computed?.Predicted, ["impacts"] = computed?.Impacts, ["lockups"] = computed?.LockupsLastLap
            };
            // The outline once per connection (the room keeps it).
            if (site && needMap && mapPoints != null && mapTrack == s.Track) { top["map"] = mapPoints; needMap = false; }
            return new Snapshot { Top = top, Me = me, Field = field };
        }

        static int? Level(int level, int max) => max > 0 ? level : (int?)null;

        // ---------- Only what changed ----------

        // While nobody watches: the field's values the history needs (place, names, laps, pit, stops, penalties, lap
        // and sector times, finish), not where the cars are; our car's in full only when its lap or pit state changes.
        static readonly HashSet<int> HistoryValues = new HashSet<int> { 1, 2, 3, 4, 5, 6, 8, 9, 10, 11, 12, 13, 14, 15, 16, 23, 27, 28, 29 };
        static readonly HashSet<string> SteadyMe = new HashSet<string> { "id", "driver", "car", "vehicle", "cls", "compound", "pit", "stops", "service", "profile" };

        // The message for the site: everything (version 2, full), or only what changed since the last one (null when
        // nothing worth sending changed: then a sign of life every 15 s). Our car's last second goes with it while watched.
        string Encode(Snapshot snap, List<object[]> moments)
        {
            bool withFrames = moments != null && moments.Count > 0;
            var now = Tape.Now;
            if (needFull || sentRows == null || now - sentFullAt > TimeSpan.FromMinutes(5))
            {
                needFull = false;
                sentFullAt = lastSentAt = now;
                sentTop = snap.Top.ToDictionary(kv => kv.Key, kv => JsonConvert.SerializeObject(kv.Value));
                sentMe = snap.Me.ToDictionary(kv => kv.Key, kv => JsonConvert.SerializeObject(kv.Value));
                sentRows = snap.Field.ToDictionary(row => (int)row[0], row => (object[])row.Clone());
                var all = new Dictionary<string, object>(snap.Top) { ["v"] = 2, ["full"] = true, ["me"] = snap.Me, ["field"] = snap.Field };
                if (withFrames) all["tm"] = moments;
                return JsonConvert.SerializeObject(all);
            }
            bool watched = watching, changed = false;
            var message = new Dictionary<string, object> { ["v"] = 2, ["et"] = snap.Top["et"] };
            foreach (var kv in snap.Top)
            {
                if (kv.Key == "et") continue;
                string json = JsonConvert.SerializeObject(kv.Value);
                if (sentTop.TryGetValue(kv.Key, out var known) && known == json) continue;
                sentTop[kv.Key] = json;
                message[kv.Key] = kv.Value;
                changed = true;
            }
            // The field: again in full when its cars changed, else per car [id, index, value, index, value…].
            int ourId = Convert.ToInt32(snap.Me["id"]);
            bool ourHistory = false;
            if (snap.Field.Count != sentRows.Count || snap.Field.Any(row => !sentRows.ContainsKey((int)row[0])))
            {
                sentRows = snap.Field.ToDictionary(row => (int)row[0], row => (object[])row.Clone());
                message["field"] = snap.Field;
                changed = ourHistory = true;
            }
            else
            {
                var changes = new List<object[]>();
                foreach (var row in snap.Field)
                {
                    int id = (int)row[0];
                    var sent = sentRows[id];
                    List<object> change = null;
                    for (int k = 1; k < row.Length; k++)
                    {
                        if (Equals(row[k], sent[k]) || (!watched && !HistoryValues.Contains(k))) continue;
                        if (change == null) change = new List<object> { id };
                        change.Add(k);
                        change.Add(row[k]);
                        sent[k] = row[k];
                        if (id == ourId && HistoryValues.Contains(k)) ourHistory = true;
                    }
                    if (change != null) changes.Add(change.ToArray());
                }
                if (changes.Count > 0) { message["fd"] = changes; changed = true; }
            }
            var me = new Dictionary<string, object>();
            foreach (var kv in snap.Me)
            {
                if (!watched && !ourHistory && !SteadyMe.Contains(kv.Key)) continue;
                string json = JsonConvert.SerializeObject(kv.Value);
                if (sentMe.TryGetValue(kv.Key, out var known) && known == json) continue;
                sentMe[kv.Key] = json;
                me[kv.Key] = kv.Value;
            }
            if (me.Count > 0) { message["me"] = me; changed = true; }
            // Watched: every second (the game's clock moves the page's). Else only when something changed.
            if (withFrames) message["tm"] = moments;
            if (!watched && !changed && now - lastSentAt < TimeSpan.FromSeconds(15)) return null;
            lastSentAt = now;
            return JsonConvert.SerializeObject(message);
        }

        // The message the plugin would send now for this copy of the game's memory (tests/Replay: the mur des stands
        // without the site, nothing sent).
        internal string Message(byte[] b, Sample s, Recorder recorder, LmuApi api, Computed computed, Snapshot shared = null)
        {
            List<object[]> moments;
            lock (gate) { moments = frames; frames = new List<object[]>(); }
            return Encode(shared ?? Build(b, s, recorder, api, computed), moments);
        }

        // What the site says: {type:'mode', watch, map} or {type:'full'}.
        void Heard(string text)
        {
            JObject said;
            try { said = JObject.Parse(text); } catch { return; }
            var type = said["type"]?.ToString();
            if (type == "full") needFull = true;
            else if (type == "mode")
            {
                watching = said["watch"]?.Type == JTokenType.Boolean ? (bool)said["watch"] : true;
                mapShown = said["map"]?.Type == JTokenType.Boolean ? (bool)said["map"] : true;
            }
            else return;
            wake.Set();
        }

        // Seconds from the line at each percent of the lap, from the best lap's points (time and distance).
        internal static double[] Profile(LapTrace trace, double length)
        {
            if (trace.Dist.Count < 50 || trace.Time <= 0) return null;
            var times = new double[101];
            int j = 0;
            for (int k = 0; k < 100; k++)
            {
                double target = k / 100.0 * length;
                while (j < trace.Dist.Count - 1 && trace.Dist[j + 1] < target) j++;
                if (j >= trace.Dist.Count - 1) return null;
                double d0 = trace.Dist[j], d1 = trace.Dist[j + 1];
                double f = d1 > d0 ? Math.Max(0, Math.Min(1, (target - d0) / (d1 - d0))) : 0;
                times[k] = trace.Clock[j] + (trace.Clock[j + 1] - trace.Clock[j]) * f;
            }
            times[0] = 0;
            times[100] = trace.Time;
            for (int k = 1; k <= 100; k++) if (times[k] < times[k - 1]) return null;
            return times.Select(t => Math.Round(t, 2)).ToArray();
        }

        // What the lane costs on top of the same stretch at racing speed (the stretch from our best lap), without the
        // time stopped: the part of a stop that does not depend on the service.
        internal static double? Drive(LiveStop stop, double[] profile, double length)
        {
            if (profile == null || length <= 100) return null;
            double At(double dist) { double x = Math.Max(0, Math.Min(0.99999, dist / length)) * 100; int k = (int)x; return profile[k] + (profile[k + 1] - profile[k]) * (x - k); }
            double stretch = At(stop.ExitDist) - At(stop.EntryDist);
            if (stretch < 0) stretch += profile[100];
            double drive = stop.Lane - stop.Stationary - stretch;
            return drive > -30 && drive < 300 ? Math.Round(drive, 2) : (double?)null;
        }

        static readonly Regex HashNumber = new Regex(@"#\s*(\d{1,4})");
        string Number(int id, string vehicle)
        {
            var known = numbers;
            if (known.TryGetValue(id, out var number)) return number;
            var match = HashNumber.Match(vehicle ?? "");
            return match.Success ? match.Groups[1].Value : "";
        }

        static JToken Get(HttpClient client, string path)
        {
            try { return JToken.Parse(Tape.Get(client, Api + path)); }
            catch { return null; }
        }

        static double? Value(JToken token) => token != null && (token.Type == JTokenType.Float || token.Type == JTokenType.Integer) ? (double)token : (double?)null;

        // A driver's name as both the scoring and the strategy screen give it (« Lewis Evans#2652 » there).
        static string DriverKey(string name)
        {
            int hash = (name ?? "").IndexOf('#');
            return (hash < 0 ? name ?? "" : name.Substring(0, hash)).Trim().ToLowerInvariant();
        }

        // The game's standings for the car numbers, every driver's last lap from the strategy screen, and its map of the track once per track.
        void ReadGame(string track, int session, double x, double z, bool onTrack, bool wantMap)
        {
            var standings = Get(client, "watch/standings");
            var list = standings as JArray ?? standings?.Children<JProperty>().Select(p => p.Value).OfType<JArray>().FirstOrDefault();
            if (list != null)
            {
                var found = new Dictionary<int, string>();
                foreach (var car in list.OfType<JObject>())
                {
                    var slot = Value(car["slotID"] ?? car["slotId"] ?? car["id"]);
                    var number = car["carNumber"] ?? car["vehicleNumber"] ?? car["number"];
                    if (slot.HasValue && number != null && number.Type != JTokenType.Null && number.ToString().Trim() != "") found[(int)slot.Value] = number.ToString().Trim();
                }
                if (found.Count > 0) numbers = found;
                var levelRows = new JArray(list.OfType<JObject>().Where(car => Value(car["slotID"] ?? car["slotId"] ?? car["id"]).HasValue).Select(car => new JObject { ["slotID"] = (car["slotID"] ?? car["slotId"] ?? car["id"]).DeepClone(), ["veFraction"] = car["veFraction"]?.DeepClone(), ["fuelFraction"] = car["fuelFraction"]?.DeepClone() }));
                localLevels = new LocalLevels { Track = track, Session = session, At = DateTime.UtcNow, Rows = levelRows };
            }
            var levels = Get(client, "strategy/usage") as JObject;
            if (levels != null)
            {
                var found = new Dictionary<string, double>();
                foreach (var driver in levels.Properties())
                {
                    // The last two laps in a row, the second away from the pits: the drop of the level between them.
                    var laps = (driver.Value as JArray)?.OfType<JObject>().Where(l => Value(l["lap"]).HasValue && Value(l["ve"]).HasValue)
                        .OrderBy(l => Value(l["lap"]).Value).ToList();
                    if (laps == null || laps.Count < 2) continue;
                    JObject before = laps[laps.Count - 2], last = laps[laps.Count - 1];
                    double drop = (Value(before["ve"]).Value - Value(last["ve"]).Value) * 100;
                    if (Value(last["lap"]) - Value(before["lap"]) == 1 && (bool?)last["pit"] != true && drop > 0 && drop < 50) found[DriverKey(driver.Name)] = drop;
                }
                usage = found;
            }
            if (!wantMap) return;
            if (mapTrack != track) { mapTrack = track; mapRaw = null; mapPoints = null; }
            if (mapRaw == null && mapPoints == null)
            {
                var answer = Get(mapClient, "watch/trackmap");
                var points = answer as JArray ?? answer?.Children<JProperty>().Select(p => p.Value).OfType<JArray>().FirstOrDefault();
                var items = points?.OfType<JObject>().Where(p => Value(p["x"]).HasValue && Value(p["z"]).HasValue).ToList();
                if (items != null && items.Count >= 100)
                {
                    // The track itself: the most frequent kind of point (the others are the pit lane and such).
                    var main = items.GroupBy(p => p["type"]?.ToString() ?? "").OrderByDescending(g => g.Count()).First().ToList();
                    mapRaw = main.Select(p => new[] { Value(p["x"]).Value, Value(p["y"]) ?? 0, Value(p["z"]).Value }).ToList();
                }
                // No answer (too slow, game busy): asked again at the next read. A game that answers without points has no map.
                else if (answer != null) mapRaw = new List<double[]>();
            }
            // Which of the map's axes match the car's (x, z) seen from above: the one passing within 25 m of the car.
            if (mapPoints == null && mapRaw != null && mapRaw.Count >= 100 && onTrack)
            {
                var variants = new Func<double[], double[]>[] { p => new[] { p[0], p[2] }, p => new[] { p[0], p[1] }, p => new[] { p[0], -p[2] }, p => new[] { p[0], -p[1] } };
                foreach (var variant in variants)
                {
                    double best = mapRaw.Min(p => { var q = variant(p); return (q[0] - x) * (q[0] - x) + (q[1] - z) * (q[1] - z); });
                    if (best > 25 * 25) continue;
                    int step = Math.Max(1, mapRaw.Count / 600);
                    mapPoints = mapRaw.Where((p, i) => i % step == 0).Select(p => variant(p).Select(v => Math.Round(v, 1)).ToArray()).ToList();
                    needMap = true;
                    break;
                }
            }
        }

        // ---------- Sending ----------

        void SendLoop()
        {
            while (running)
            {
                wake.WaitOne(2000);
                Snapshot snap;
                List<object[]> last;
                Dictionary<string, object> fast;
                lock (gate)
                {
                    snap = pending; pending = null; fast = fastPending; fastPending = null;
                    last = frames; frames = new List<object[]>();
                    // A quick message not sent yet: its frames go with the snapshot, or back with the next quick one.
                    if (fast != null && fast.TryGetValue("tm", out var early)) last = Recent(((List<object[]>)early).Concat(last).ToList());
                    if (snap == null && fast != null) { if (last.Count > 0) fast["tm"] = last; else fast.Remove("tm"); last = new List<object[]>(); }
                }
                if (snap == null && fast != null)
                {
                    // Only on a connection already open, and only while a page watches.
                    if (socket == null || socket.State != WebSocketState.Open || !watching) continue;
                    try
                    {
                        var quick = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(fast));
                        Perf.Count("Partage · messages rapides"); Perf.Count("Partage · octets utiles envoyés", quick.Length); Perf.Max("Partage · plus gros message rapide (octets)", quick.Length);
                        if (!socket.SendAsync(new ArraySegment<byte>(quick), WebSocketMessageType.Text, true, CancellationToken.None).Wait(2000)) throw new TimeoutException();
                    }
                    catch { Drop("Coupé, nouvel essai dans " + backoff + " s"); }
                    continue;
                }
                if (snap == null)
                {
                    // Nothing to send for a minute (out of the car, game closed): the connection is let go.
                    if (socket != null && DateTime.Now - offeredAt > TimeSpan.FromSeconds(60)) { Close(); Status = "En attente : partage dès que tu roules"; }
                    continue;
                }
                try
                {
                    if (!Open()) continue;
                    string message = Encode(snap, watching ? last : null);
                    if (message == null) continue;
                    var bytes = Encoding.UTF8.GetBytes(message);
                    Perf.Count("Partage · messages complets"); Perf.Count("Partage · octets utiles envoyés", bytes.Length); Perf.Max("Partage · plus gros message complet (octets)", bytes.Length);
                    if (!socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).Wait(5000)) throw new TimeoutException();
                    SentAt = DateTime.Now;
                    backoff = 5;
                    Status = watching ? "En direct avec l'équipe" : "Connecté, personne ne regarde : envoi réduit";
                }
                catch { Drop("Coupé, nouvel essai dans " + backoff + " s"); }
            }
            Close();
        }

        // The link the open connection belongs to (LinkCode.QueueId): another code, the connection and what waits go.
        string socketLink;

        // The code changed (or was removed) since the connection opened: closed at once, and nothing built for the old
        // link is sent with the new one. Called by the plugin when the code changes, and before each message.
        public void LinkChanged()
        {
            lock (gate) { pending = null; fastPending = null; frames = new List<object[]>(); }
            Close();
            socketLink = null;
            needFull = needMap = true;
            backoff = 5;
            retryAt = DateTime.MinValue;
            wake.Set();
        }

        bool Open()
        {
            string current = code()?.QueueId;
            if (socket != null && socketLink != current) LinkChanged();
            if (socket != null && socket.State == WebSocketState.Open) return true;
            if (DateTime.Now < retryAt) return false;
            var link = code();
            if (link == null) { Status = "Colle ton code de liaison pour partager"; retryAt = DateTime.Now.AddSeconds(30); return false; }
            Close();
            var opened = new ClientWebSocket();
            opened.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
            string relay = RelayUrl(link);
            Uri uri;
            if (relay != null) uri = new Uri(relay);
            else
            {
                // No relay: the site itself, the only place the pilot's permanent key is ever sent (LinkCode.TrustedOrigin).
                uri = new Uri(Regex.Replace(link.Origin, "^https://", "wss://") + "/api/combos/plugin/live");
                opened.Options.SetRequestHeader("Authorization", "Bearer " + link.Token);
            }
            Perf.Count("Partage · connexions au relais");
            if (!opened.ConnectAsync(uri, CancellationToken.None).Wait(10000) || opened.State != WebSocketState.Open) { opened.Dispose(); throw new TimeoutException(); }
            socket = opened;
            socketLink = link.QueueId;
            // A new connection: everything again, as if watched with the map until the site says otherwise.
            needMap = needFull = watching = mapShown = true;
            ThreadPool.QueueUserWorkItem(_ => Listen(opened));
            return true;
        }

        // The relay's address with a pass from the site, when the site has a relay (a second Cloudflare account, so the
        // live never weighs on the site); null otherwise, and the plugin connects to the site itself.
        string RelayUrl(LinkCode link)
        {
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, link.Origin + "/api/combos/plugin/live/pass"))
                {
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", link.Token);
                    using (var response = client.SendAsync(request).GetAwaiter().GetResult())
                    {
                        if (!response.IsSuccessStatusCode) return null;
                        string url = (string)JObject.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult())["url"];
                        return RelayAllowed(url) ? url : null;
                    }
                }
            }
            catch { return null; }
        }

        // The relay's address handed by the site: wss on the team's relay (second Cloudflare account) or a subdomain of
        // the site, with only a short pass in it (5 min, one community room, shared/relay-pass.mjs). Nothing else is
        // followed: a site answering any other address would not get the plugin to connect there.
        public const string RelayHost = "app-endurance-manager-relais.espritcanin02.workers.dev";
        public static bool RelayAllowed(string url)
        {
            if (url == null || url.Length > 4096 || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            if (uri.Scheme != "wss" || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo) || uri.AbsolutePath != "/socket") return false;
            if (!(uri.Host == RelayHost || uri.Host == "endurance-manager.app" || uri.Host.EndsWith(".endurance-manager.app", StringComparison.Ordinal))) return false;
            var query = uri.Query.TrimStart('?').Split('&');
            return query.Length == 1 && query[0].StartsWith("pass=", StringComparison.Ordinal) && query[0].Length > 5;
        }

        // The site's messages, until it closes the connection (then it is let go, and opened again at the next snapshot).
        void Listen(ClientWebSocket opened)
        {
            var buffer = new byte[4096];
            try
            {
                while (opened.State == WebSocketState.Open)
                {
                    using (var text = new System.IO.MemoryStream())
                    {
                        WebSocketReceiveResult part;
                        do
                        {
                            part = opened.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None).GetAwaiter().GetResult();
                            if (part.MessageType == WebSocketMessageType.Close) throw new WebSocketException();
                            text.Write(buffer, 0, part.Count);
                        } while (!part.EndOfMessage && text.Length < 65536);
                        Perf.Count("Partage · messages reçus"); Perf.Count("Partage · octets utiles reçus", text.Length);
                        Heard(Encoding.UTF8.GetString(text.ToArray()));
                    }
                }
            }
            catch (Exception failure) { Report.Error("LiveShare.Receive", failure); }
            if (socket == opened) try { opened.Abort(); } catch { }
        }

        void Drop(string status)
        {
            Perf.Count("Partage · coupures (nouvel essai)");
            Close();
            retryAt = DateTime.Now.AddSeconds(backoff);
            Status = status;
            backoff = Math.Min(backoff * 2, 60);
        }

        void Close()
        {
            var old = socket;
            socket = null;
            if (old == null) return;
            try { if (old.State == WebSocketState.Open) old.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None).Wait(2000); } catch { }
            try { old.Dispose(); } catch { }
        }
    }
}