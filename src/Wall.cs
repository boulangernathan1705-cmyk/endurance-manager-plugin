// Le mur des stands dans SimHub, en solo (plugin 2.6) : la page du mur (src/mur, servie par WallServer.cs) montre notre
// voiture avec ce que le plugin lit sur ce PC, sans le site. Une fois par seconde en piste, la photo du jeu que le site
// recevrait (LiveShare.Local) passe par le salon refait ici (LocalRoom.cs, les règles de shared/live.mjs), et le mur en
// tire ses chiffres : classement de notre catégorie, piste à plat centrée sur notre voiture, relatif, pneus et dégâts,
// énergie et carburant, chrono, réglages, entrées. Rien n'est inventé : chaque case est une valeur du jeu ou un calcul
// simple dessus, vide quand elle manque.
//
// Module « Mur des stands » de l'écran du plugin (coupé par défaut). Partager sa voiture avec l'équipe, c'est le module
// « Mur des stands équipages » (LiveShare.cs) : les coéquipiers suivent sur le site.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    // What the dash shows, made once per message from the room. Strings are ready to print; null shows nothing.
    public class WallView
    {
        public bool Live;
        public long UpdatedAt, InputAt;
        public JObject Dash;
        public double? EngineRpm, EngineRpmMax, DashDelta;
        public Row[] FullStanding = new Row[0];
        public double? TrackLength, VeNeeded, FuelNeeded, SafeLaps, FuelCapacity, EnergyRate, FuelRate, ConnectTime, TyresTime, PitDriveLoss;
        public bool TyresAlong;
        public JArray WallRelative, WallSettings, WallMenu;
        public double? WallPitEstimate, LimitThreshold, PaceSpread;
        public bool DamageKnown;
        public double?[] SuspensionDamage = new double?[4];
        public double[][] MapOutline = new double[0][];
        public int? CurrentLap, RemainingStops, SessionCode, PredictedPlace, LapsToStart, TargetStops;
        public double? TargetFuel, TargetVe, RatioOptimal;
        public int RatioSamples;
        public string Model, Pole, GapP1;
        public bool Yellow;
        public int[] SectorFlags = new int[0];
        // End of our race as LMU reports it (mFinishStatus: 0 racing, 1 flag taken, 2 out, 3 disqualified), seconds left
        // on the session clock (may be 0 or less), laps left in a race over laps (null otherwise), whether a car has the flag.
        public int? Finish, RaceLapsLeft;
        public double? SecondsLeft;
        public int? EnergyStintLaps;
        public string DashTimeLeft;
        public bool FlagOut;
        public string Track, Session, TimeLeft, LapsLeft, Weather, TrackTemp, AirTemp, Driver, Car, Class, ClassColor, Place, Status = "";
        // Ready-made texts for the dash (its formulas only read properties): « P4 », « 4 », « Medium · 7 tours »,
        // « Relais : tour 7 », « Sec · piste 0 %  31° / 22° », « GAZ 100 % », « FREIN 0 % ».
        public string PlaceShort, PlaceNumber, TyreBand, StintText, Conditions, ThrottleText, BrakeText;
        // The class standings (our class only), up to Rows lines.
        public const int Rows = 12;
        public Row[] Standing = Enumerable.Range(0, Rows).Select(_ => new Row()).ToArray();
        // The flat track: every car on track, x from 0 to 1 with our car at 0.5.
        public const int Dots = 40;
        public Dot[] Track2 = Enumerable.Range(0, Dots).Select(_ => new Dot()).ToArray();
        public double? Sector1At, Sector2At, LineAt;
        // Relative: three ahead (1-3) and three behind (4-6) on track, whatever their class.
        public Row[] Relative = Enumerable.Range(0, 6).Select(_ => new Row()).ToArray();
        public Tyre[] Tyres = Enumerable.Range(0, 4).Select(_ => new Tyre()).ToArray();
        public int[] Dents = new int[8];
        public bool WingOff, WingKnown, DamageAlert;
        // Energy (VE, or fuel for a car without) and fuel.
        public string EnergyLabel, Energy, EnergyLast, EnergyAvg5, EnergyStint, EnergyLapsLeft, Fuel, FuelLast, FuelAvg5, FuelStint, FuelLapsLeft, Ratio;
        public double? EnergyFill;
        public bool EnergyAlert;
        // Pace: last, best, 5-lap average, delta to best, sectors (last and best), optimal and predicted.
        public string LastLap, BestLap, Avg5, Delta, DeltaColor, Optimal, Predicted, StintLaps, Stops;
        public string[] LastSectors = new string[3], BestSectors = new string[3];
        // Settings in the car.
        public string TC, TCCut, TCSlip, ABS, Map, Migration, Bias, Battery, Regen, Compound;
        // Inputs (0-100, steer -100 to 100), gear, km/h.
        public double Throttle, Brake, Steer;
        public string Gear, Speed;

        public class Row
        {
            public bool Visible, Us, Best, Down, Up;
            public string Pos, Num, Name, Car, Ahead, Leader, Last, BestLap, Stint, Tyres, Pit, PitColor, Gap, ClassColor;
            public string TankSource, ClassName, OverallPos, OverallGap, OverallAhead, Avg5, S1, S2, S3, Tank, StopCount, Id, TankKind, Completed, BestS1, BestS2, BestS3;
            public double? BestSeconds, Damage, PitLane, PitBox, Limits, PitElapsed, PitBoxNow;
            public int? PitLap, Finish;
            // Model: the car's model as LMU names it (« Oreca 07 »), never the entry or the team (Car).
            public string SelfGap, Penalty, Model;
            public string[] Compounds = new string[4];
            public double? X, Z, TankValue, UsePerLap;
        }

        public class Dot
        {
            public bool Visible, Us, Pit;
            public double X;
            public string Pos, Color, Num, Id;
        }

        public class Tyre
        {
            public string Left, In, Mid, Out, Tread, Carcass, Brake, Pressure, Wear5, Compound, GameCompound;
            public double? LeftValue, GameTemp, GameBrake, GameOptimalTemp;
            public bool Worn, VeryWorn, Flat, Off;
        }
    }

    public class Wall
    {
        readonly Dictionary<string, JToken> feeds = new Dictionary<string, JToken>();
        readonly LocalRoom room = new LocalRoom();
        List<JToken> lastFrames;
        public volatile WallView View = new WallView();
        public string Status { get; private set; } = "Coupé";

        // The last error making the dash's view (shown by the tests; in SimHub the previous view stays).
        internal Exception LastError;

        // Once a second while driving: our own snapshot (LiveShare.Local) through the room made on this PC, and our car
        // now for the inputs ([metres, km/h, throttle %, brake %, steering %, gear]).
        public void Local(JObject snap, object[] frame)
        {
            try
            {
                var feed = room.Add(snap, Tape.NowMs);
                View = Make(new[] { feed }, frame == null ? null : new List<JToken> { JArray.FromObject(frame) });
                Status = "En piste";
                LastError = null;
            }
            catch (Exception e) { LastError = e; Status = "Erreur : " + e.Message; }
        }

        // Off the track: the dash says it is no longer live.
        public void Pause()
        {
            if (View.Live) { var view = View; view.Live = false; view.Status = "Pas en piste"; }
            Status = "Pas en piste";
        }

        public void Clear() { View = new WallView(); Status = "Coupé"; }

        // Our car's pedals, steering, gear and speed now, for the mur's page between two full updates.
        public void Inputs(double speed, double throttle, double brake, double steer, int gear, double? rpm = null, double? delta = null)
        {
            var v = View;
            if (!v.Live) return;
            v.InputAt = Tape.NowMs;
            v.EngineRpm = rpm;
            v.DashDelta = v.Dash != null && !string.IsNullOrEmpty(v.BestLap) && v.BestLap != "—" && delta.HasValue && Math.Abs(delta.Value) < 60 ? delta : null;
            v.Speed = Math.Round(speed).ToString(CultureInfo.InvariantCulture); v.Throttle = Math.Round(throttle); v.Brake = Math.Round(brake); v.Steer = Math.Round(steer);
            v.Gear = gear < 0 ? "R" : gear == 0 ? "N" : gear.ToString(CultureInfo.InvariantCulture);
        }

        // hello: every feed; feed: one complete; patch: what changed in one; fast: our car's last frames. The room's
        // messages as the site sends them to a page: kept for the tests (tests/Replay), which check the same wall made
        // both ways.
        // One message from the room applied to the feeds held and the dash's view; false when everything is needed again
        // (a patch for a feed not held). Also what the tests feed (tests/Replay).
        internal bool Hear(string text)
        {
            JObject message;
            try { message = JObject.Parse(text); } catch { return true; }
            string type = (string)message["type"];
            if (type == "hello")
            {
                feeds.Clear();
                foreach (var feed in message["feeds"] as JArray ?? new JArray()) if (feed["key"] != null) feeds[(string)feed["key"]] = feed;
            }
            else if (type == "feed" && message["feed"]?["key"] != null) feeds[(string)message["feed"]["key"]] = message["feed"];
            else if (type == "patch")
            {
                string key = (string)message["key"];
                // A patch for a feed not held: everything again.
                if (key == null || !feeds.TryGetValue(key, out var before)) return false;
                feeds[key] = Patch(before, message["patch"]);
            }
            else if (type != "fast") return true;
            if (message["tm"] is JArray frames && frames.Count > 0) lastFrames = frames.ToList();
            try { View = Make(feeds.Values, lastFrames); LastError = null; } catch (Exception e) { LastError = e; }
            return true;
        }

        const string Size = "\u0001n", Gone = "\u0001d", Whole = "\u0001w";

        // shared/live.mjs patch(), the same rules: arrays by index with their new size, objects by key with the keys gone.
        public static JToken Patch(JToken before, JToken change)
        {
            if (!(change is JObject obj)) return change?.DeepClone();
            if (obj.TryGetValue(Whole, out var whole)) return whole.DeepClone();
            if (before is JArray array)
            {
                int size = obj.TryGetValue(Size, out var n) ? (int)n : array.Count;
                var after = new JArray(array.Take(size).Select(t => t.DeepClone()));
                while (after.Count < size) after.Add(JValue.CreateNull());
                foreach (var p in obj.Properties()) if (p.Name != Size && int.TryParse(p.Name, out int k) && k >= 0 && k < after.Count) after[k] = Patch(array.Count > k ? array[k] : null, p.Value);
                return after;
            }
            if (before is JObject old)
            {
                var after = (JObject)old.DeepClone();
                if (obj[Gone] is JArray gone) foreach (var key in gone) after.Remove((string)key);
                foreach (var p in obj.Properties()) if (p.Name != Gone) after[p.Name] = Patch(old[p.Name], p.Value);
                return after;
            }
            return before;
        }

        // ---------- What the dash shows ----------

        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        internal static double? SuspensionFraction(double? n) => n >= 0 && n <= 1 ? n : null;
        internal static int DentLevel(double? n) => n == 0 || n == 1 || n == 2 ? (int)n.Value : -1;
        // A source gives fractions (0 to 1) or percentages (0 to 100), the same for every car: one car above 1 makes the whole
        // source percentages. Deciding car by car would show a car at 0.8 % as 80 %, just when its tank matters most.
        static double? Level(double? n, bool percent) => percent ? (n >= 0 && n <= 100 ? n : null) : n >= 0 && n <= 1 ? n * 100 : n > 1 && n <= 100 ? n : null;
        internal static bool Percentages(IEnumerable<double?> values) => values.Any(x => x > 1 && x <= 100);
        internal static double? OpponentLevel(double? live, double? rest, double? scoring, out string source, bool livePercent = false, bool restPercent = false)
        {
            double? value = Level(live, livePercent);
            if (value.HasValue) { source = "LiveStandings LMU"; return value; }
            value = Level(rest, restPercent);
            if (value.HasValue) { source = "watch/standings LMU"; return value; }
            // Scoring : le niveau du réservoir lu en mémoire (0 à 255), déjà ramené en % par LiveShare. Zéro seul est ambigu (non alimenté).
            if (scoring > 0 && scoring <= 100) { source = "Scoring LMU : niveau réservoir, type à confirmer"; return scoring; }
            source = null; return null;
        }

        static double? D(JToken t) => t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) ? (double)t : (double?)null;
        static string S(JToken t) => t == null || t.Type == JTokenType.Null ? null : (string)t;
        static string N(double? value, int digits) => value.HasValue ? value.Value.ToString("F" + digits, Fr) : "—";
        // A figure with its unit, or only « — » when missing.
        static string U(double? value, int digits, string unit) => value.HasValue ? value.Value.ToString("F" + digits, Fr) + " " + unit : "—";
        static string Lap(double? seconds)
        {
            if (!seconds.HasValue || seconds <= 0) return "—";
            int minutes = (int)(seconds.Value / 60);
            return minutes > 0 ? minutes + ":" + (seconds.Value - minutes * 60).ToString("00.000", Fr) : seconds.Value.ToString("0.000", Fr);
        }
        static string Signed(double? value, int digits) => value.HasValue ? (value.Value > 0 ? "+" : value.Value < 0 ? "−" : "") + Math.Abs(value.Value).ToString("F" + digits, Fr) : "—";
        static string Clock(double seconds)
        {
            if (seconds < 0) seconds = 0;
            var t = TimeSpan.FromSeconds(seconds);
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
        }

        public static string ClassColor(string cls)
        {
            string c = (cls ?? "").ToLowerInvariant();
            return BlackBoxPages.Badge(cls).color;
        }

        // A compound's letter as the site writes it (S M H W), from the game's name.
        static string Letter(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string n = name.ToLowerInvariant();
            return n.Contains("wet") || n.Contains("rain") ? "W" : n.Contains("soft") ? "S" : n.Contains("hard") ? "H" : n.Contains("med") ? "M" : name.Substring(0, 1).ToUpperInvariant();
        }

        internal static readonly string[] Field = { "id", "place", "cls", "driver", "vehicle", "num", "laps", "dist", "pit", "stops", "pen", "last", "best",
            "ls1", "ls2", "bs1", "bs2", "cs1", "cs2", "behind", "lapsBehind", "next", "lapsNext", "finish", "x", "z", "tank", "cmp", "dmg", "veLap",
            "wcmp", "pst", "flag", "yellow", "outLaps", "lane", "box", "stopLap", "laneNow", "boxNow", "model" };
        static int F(string name) => Array.IndexOf(Field, name);
        static JToken V(JToken row, string name) { int k = F(name); return row is JArray a && k >= 0 && k < a.Count ? a[k] : null; }

        // The feed shown: the one of ours updated last (the car on track now).
        public static WallView Make(IEnumerable<JToken> feedList, List<JToken> lastFrames)
        {
            var feed = feedList.OrderByDescending(f => D(f["updated"]) ?? 0).FirstOrDefault();
            var v = new WallView();
            if (feed == null) { v.Status = "Personne de l'équipe en piste"; return v; }
            var snap = feed["snap"] as JObject;
            var me = snap?["me"] as JObject;
            var rows = (snap?["field"] as JArray)?.OfType<JArray>().ToList();
            if (snap == null || me == null || rows == null) return v;
            long now = Tape.NowMs;
            v.UpdatedAt = (long)(D(feed["updated"]) ?? 0);
            v.Live = now - v.UpdatedAt < 20000;
            v.Dash = snap["wallDash"] as JObject;
            v.EngineRpm = D(v.Dash?["rpm"]); v.EngineRpmMax = D(v.Dash?["rpmMax"]);
            v.Status = v.Live ? "" : "Plus de données depuis " + Clock((now - (D(feed["updated"]) ?? now)) / 1000.0);
            int myId = (int)(D(me["id"]) ?? -1);
            var mine = rows.FirstOrDefault(r => (int)(D(V(r, "id")) ?? -2) == myId);
            var cars = feed["cars"] as JObject ?? new JObject();
            var ours = feed["ours"] as JObject ?? new JObject();
            int session = (int)(D(snap["session"]) ?? 0);
            bool race = session >= 10 && session <= 13;
            double length = D(snap["length"]) ?? 0, et = D(snap["et"]) ?? 0;

            v.WallRelative = snap["wallRelative"] as JArray; v.WallSettings = snap["wallSettings"] as JArray; v.WallMenu = snap["wallMenu"] as JArray; v.WallPitEstimate = D(snap["wallPitEstimate"]); v.LimitThreshold = D(snap["wallLimitThreshold"]); v.PaceSpread = D(ours["sd5"]); v.DamageKnown = me["dents"] is JArray dz && dz.Count == 8;
            var suspension = snap["wallSuspension"] as JArray;
            for (int i = 0; i < 4; i++) v.SuspensionDamage[i] = SuspensionFraction(D(suspension?[i]));
            v.TrackLength = length > 0 ? length : (double?)null;
            v.SessionCode = session;
            v.Model = S(me["car"]);
            v.Yellow = D(me["underYellow"]) == 1;
            v.SectorFlags = (snap["sectorFlags"] as JArray)?.Select(x => (int)(D(x) ?? 0)).ToArray() ?? new int[0];
            v.CurrentLap = D(V(mine, "laps")) is double completed ? (int)completed + 1 : (int?)null;
            v.MapOutline = (snap["map"] as JArray)?.OfType<JArray>().Where(a => a.Count >= 2 && D(a[0]).HasValue && D(a[1]).HasValue).Select(a => new[] { D(a[0]).Value, D(a[1]).Value }).ToArray() ?? new double[0][];
            v.Track = S(snap["track"]);
            v.Session = race ? "Course" : session >= 5 && session <= 8 ? "Qualifications" : session == 9 ? "Warm-up" : "Essais";
            double? end = D(snap["end"]);
            v.TimeLeft = end.HasValue && end > et && end < 1e6 ? Clock(end.Value - et) : "—";
            v.SecondsLeft = end.HasValue && end > 0 && end < 1e6 ? end.Value - et : (double?)null;
            // Accept the native clock when it agrees with the timed session; older LMU builds may expose zero as a placeholder.
            double? nativeRemaining = D(v.Dash?["sessionRemaining"]);
            double? dashRemaining = v.SecondsLeft;
            if (dashRemaining.HasValue && nativeRemaining >= 0 && Math.Abs(nativeRemaining.Value - Math.Max(0, dashRemaining.Value)) <= 2)
                dashRemaining = nativeRemaining;
            v.DashTimeLeft = dashRemaining.HasValue ? (dashRemaining.Value <= 0 ? "00:00" : Clock(dashRemaining.Value)) : "—";
            v.EnergyStintLaps = (int?)D(ours["energyStintLaps"]);
            double maxLaps = D(snap["maxLaps"]) ?? 0;
            v.RaceLapsLeft = maxLaps > 0 && maxLaps < 10000 && rows.Count > 0 ? (int?)Math.Max(0, maxLaps - rows.Max(r => D(V(r, "laps")) ?? 0)) : null;
            v.Finish = (int?)D(V(mine, "finish"));
            v.FlagOut = rows.Any(r => D(V(r, "finish")) == 1);
            v.Driver = S(me["driver"]); v.Car = S(me["vehicle"]); v.Class = S(me["cls"]); v.ClassColor = ClassColor(v.Class);
            double? rain = D(snap["rain"]), wet = D(snap["wet"]);
            v.Weather = (rain > 0.05 ? "Pluie " + U(rain * 100, 0, "%") : "Sec") + (wet.HasValue ? " · piste " + U(wet * 100, 0, "%") : "");
            v.TrackTemp = U(D(snap["trackTemp"]), 0, "°").Replace(" °", "°"); v.AirTemp = U(D(snap["air"]), 0, "°").Replace(" °", "°");

            // ----- Class standings -----
            var cls = rows.Where(r => S(V(r, "cls")) == v.Class).OrderBy(r => D(V(r, "place")) ?? 999).ToList();
            double classBest = cls.Select(r => D(V(r, "best")) ?? 0).Where(t => t > 0).DefaultIfEmpty(0).Min();
            int myClassPlace = cls.FindIndex(r => (int)(D(V(r, "id")) ?? -2) == myId) + 1;
            v.Place = myClassPlace > 0 ? "P" + myClassPlace + " / " + cls.Count : "—";
            int first = Math.Max(0, Math.Min(myClassPlace - 1 - WallView.Rows / 2, cls.Count - WallView.Rows));
            for (int i = 0; i < WallView.Rows; i++)
            {
                var row = v.Standing[i];
                int index = first + i;
                if (index >= cls.Count) continue;
                var car = cls[index];
                int id = (int)(D(V(car, "id")) ?? -2);
                var info = cars[id.ToString()] as JObject ?? new JObject();
                row.Visible = true; row.Us = id == myId; row.Pos = "P" + (index + 1); row.Num = "#" + S(V(car, "num"));
                row.Name = S(V(car, "driver")); row.Car = S(V(car, "vehicle"));
                if (index == 0) { row.Leader = race ? "Leader" : "—"; row.Ahead = "—"; }
                else if (race)
                {
                    row.Leader = D(info["leadLaps"]) is double ll && ll > 0 ? "+" + ll + " T" : D(info["lead"]) is double l ? "+" + N(l, 1) : "—";
                    row.Ahead = D(info["aheadLaps"]) is double al && al > 0 ? "+" + al + " T" : D(info["ahead"]) is double a ? "+" + N(a, 1) : "—";
                }
                else
                {
                    double? best = D(V(car, "best")), leaderBest = D(V(cls[0], "best")), aheadBest = D(V(cls[index - 1], "best"));
                    row.Leader = best > 0 && leaderBest > 0 ? Signed(best - leaderBest, 3) : "—";
                    row.Ahead = best > 0 && aheadBest > 0 ? Signed(best - aheadBest, 3) : "—";
                }
                row.Last = Lap(D(V(car, "last")));
                double? b = D(V(car, "best"));
                row.BestLap = Lap(b); row.Best = b > 0 && Math.Abs(b.Value - classBest) < 0.0005;
                row.Stint = D(info["sinceStop"]) is double since ? since.ToString(Fr) : "—";
                string cmp = S(V(car, "cmp")) ?? (row.Us ? S(me["compound"]) : null);
                if (cmp != null)
                {
                    var parts = cmp.Split('/');
                    string front = Letter(parts[0].Trim()), rear = Letter(parts.Length > 1 ? parts[1].Trim() : parts[0].Trim());
                    row.Tyres = front + front + rear + rear;
                }
                row.Pit = PitText(car, out row.PitColor);
                row.ClassColor = ClassColor(v.Class);
            }

            // Full local timing, additive to the legacy class-only view.
            var overall = rows.OrderBy(r => D(V(r, "place")) ?? 999).ToList();
            var levels = (snap["wallLevels"] as JArray)?.OfType<JObject>().Where(x => D(x["slotID"] ?? x["slotId"] ?? x["id"]).HasValue).GroupBy(x => (int)D(x["slotID"] ?? x["slotId"] ?? x["id"]).Value).ToDictionary(g => g.Key, g => g.First()) ?? new Dictionary<int, JObject>();
            var liveLevels = (snap["wallLiveLevels"] as JArray)?.OfType<JObject>().Where(x => D(x["slotID"] ?? x["slotId"] ?? x["id"]).HasValue).GroupBy(x => (int)D(x["slotID"] ?? x["slotId"] ?? x["id"]).Value).ToDictionary(g => g.Key, g => g.First()) ?? new Dictionary<int, JObject>();
            // Identify each compound by the game's wheel code; only name codes supported by a known axle pair.
            var codeNames = new Dictionary<string, HashSet<string>>();
            foreach (var car in overall) {
                var codes = (S(V(car,"wcmp")) ?? "").Split(' ');
                var names = (S(V(car,"cmp")) ?? "").Split('/');
                if (codes.Length != 4) continue;
                for (int axle = 0; axle < 2; axle++) {
                    string letter = Letter(names[Math.Min(axle,names.Length-1)].Trim());
                    if (letter == "" || codes[axle*2] != codes[axle*2+1]) continue;
                    string key = (S(V(car,"vehicle")) ?? "").Split(new[] { " Custom Team" }, StringSplitOptions.None)[0] + "|" + codes[axle*2];
                    if (!codeNames.TryGetValue(key,out var labels)) codeNames[key] = labels = new HashSet<string>();
                    labels.Add(letter);
                }
            }
            v.FullStanding = overall.Select(car => {
                int id = (int)(D(V(car, "id")) ?? -2);
                string category = S(V(car, "cls"));
                var group = overall.Where(r => S(V(r, "cls")) == category).ToList();
                var info = cars[id.ToString()] as JObject ?? new JObject();
                var sec = info["lastSectors"] as JArray;
                string Gap(string seconds, string laps) => D(info[laps]) is double n && n > 0 ? "+" + n + " T" : D(info[seconds]) is double t ? "+" + N(t, 3) : "—";
                string OverallGap(string seconds, string laps) => D(V(car, laps)) is double n && n > 0 ? "+" + n + " T" : D(V(car, seconds)) is double t ? "+" + N(t, 3) : "—";
                string compound = S(V(car, "cmp"));
                var row = new WallView.Row { Visible = true, Us = id == myId, Pos = "P" + (group.IndexOf(car) + 1), OverallPos = "P" + (overall.IndexOf(car) + 1), Num = "#" + S(V(car, "num")), Name = S(V(car, "driver")), Car = S(V(car, "vehicle")), ClassName = category, ClassColor = ClassColor(category), Leader = race ? (group.IndexOf(car) == 0 ? "Leader" : Gap("lead", "leadLaps")) : "—", Ahead = race ? Gap("ahead", "aheadLaps") : "—", OverallGap = race ? OverallGap("behind", "lapsBehind") : "—", OverallAhead = race ? OverallGap("next", "lapsNext") : "—", Last = Lap(D(V(car,"last"))), BestLap = Lap(D(V(car,"best"))), Avg5 = Lap(D(info["avg5"])), S1 = N(D(sec?[0]),3), S2 = N(D(sec?[1]),3), S3 = N(D(sec?[2]),3), TankValue = D(V(car,"tank")), Tank = U(D(V(car,"tank")),0,"%"), Stint = N(D(info["sinceStop"]),0), StopCount = N(D(V(car,"stops")),0), Tyres = Letter(compound), X = D(V(car,"x")), Z = D(V(car,"z")), UsePerLap = D(V(car,"veLap")) };
                row.Finish = (int?)D(V(car,"finish")); string model = S(V(car,"model")); row.Model = !string.IsNullOrEmpty(model) ? model : id == myId ? v.Model : null;
                row.Damage = D(V(car,"dmg")); row.PitLane = D(V(car,"lane")); row.PitBox = D(V(car,"box")); row.PitLap = (int?)D(V(car,"stopLap")); row.PitElapsed = D(V(car,"laneNow")); row.PitBoxNow = D(V(car,"boxNow"));
                if (race) { string sign = (bool?)info["selfAhead"] == true ? "−" : "+"; row.SelfGap = row.Us ? "—" : D(info["selfLaps"]) is double lapGap && lapGap > 0 ? sign + N(lapGap,0) + "T" : D(info["self"]) is double selfGap ? sign + (selfGap >= 60 ? Math.Floor(selfGap / 60) + ":" + (selfGap % 60).ToString("00.0", Fr) : N(selfGap,1)) : "—"; if (row.Us) row.Limits = D(me["limits"]); if (liveLevels.TryGetValue(id, out var penaltyRow) || levels.TryGetValue(id, out penaltyRow)) { var penalties = penaltyRow["penalties"] as JObject; var parts = new List<string>(); if (D(penalties?["DT"]) > 0) parts.Add("DT"); if (D(penalties?["SG"]) > 0) parts.Add("SG"); if (D(penalties?["TIME"]) > 0) parts.Add("TEMPS"); if (S(penaltyRow["finishStatus"]) == "DQ") parts.Add("DQ"); row.Penalty = string.Join(" / ", parts); } if (string.IsNullOrEmpty(row.Penalty) && D(V(car,"pen")) > 0) row.Penalty = "PÉN."; }
                row.Id = id.ToString(); row.Completed = N(D(V(car,"laps")),0); row.BestSeconds = D(V(car,"best"));
                double? b1 = D(V(car,"bs1")), b2 = D(V(car,"bs2")), best = D(V(car,"best"));
                if (b1 > 0 && b2 > b1 && best > b2) { row.BestS1 = N(b1,3); row.BestS2 = N(b2-b1,3); row.BestS3 = N(best-b2,3); }
                double? gapBest(JArray reference) { double? other = D(V(reference,"best")); return best > 0 && other > 0 ? best-other : null; }
                if (!race) { row.Leader = Signed(gapBest(group[0]),3); row.Ahead = group.IndexOf(car)>0 ? Signed(gapBest(group[group.IndexOf(car)-1]),3) : "—"; row.OverallGap = Signed(gapBest(overall[0]),3); row.OverallAhead = overall.IndexOf(car)>0 ? Signed(gapBest(overall[overall.IndexOf(car)-1]),3) : "—"; }
                else { row.OverallGap = overall.IndexOf(car)==0 ? "Leader" : Gap("overallLead","overallLeadLaps"); row.OverallAhead = Gap("overallAhead","overallAheadLaps"); }
                var codes = (S(V(car,"wcmp")) ?? "").Split(' ');
                var names = (compound ?? "").Split('/');
                for (int w = 0; w < 4; w++) {
                    string label = Letter(names[Math.Min(w/2,names.Length-1)].Trim());
                    if (codes.Length != 4) { row.Compounds[w] = null; continue; }
                    string key = (row.Car ?? "").Split(new[] { " Custom Team" }, StringSplitOptions.None)[0] + "|" + codes[w];
                    if (codes[w/2*2] == codes[w/2*2+1] && label != "") row.Compounds[w] = label;
                    else if (codeNames.TryGetValue(key, out var labels) && labels.Count == 1) row.Compounds[w] = labels.First();
                }
                if (row.Us && snap["wallCompoundNames"] is JArray ownCompounds && ownCompounds.Count == 4)
                    for (int w = 0; w < 4; w++) row.Compounds[w] = Letter(S(ownCompounds[w]));
                string categoryKey = (category ?? "").ToLowerInvariant();
                var family = CarCapabilities.Classify(category);
                // A class whose energy rule is not known (LMU 1.5 Innovative, a future class): VE or fuel as for our car when it
                // is our class, otherwise neither is guessed and only the game's tank level is shown, as « NIVEAU ».
                bool unknownRule = family == CarCapabilities.Family.Unknown || family == CarCapabilities.Family.Innovative;
                bool ruleUnknown = !row.Us && unknownRule && !CarCapabilities.SameCategory(category, v.Class);
                bool virtualEnergy = row.Us || unknownRule
                    ? D(me["ve"]).HasValue
                    : categoryKey.Contains("hyper") || categoryKey.Contains("lmh") || categoryKey.Contains("lmdh") || categoryKey.Contains("gt3");
                row.TankKind = ruleUnknown ? "" : virtualEnergy ? "VE" : "FUEL";
                double? level = null;
                if (row.Us) { level = virtualEnergy ? D(me["ve"]) : D(me["capacity"]) > 0 ? D(me["fuel"])*100/D(me["capacity"]) : null; row.TankSource = "Télémétrie pilote LMU"; }
                else if (ruleUnknown) { level = OpponentLevel(null, null, D(V(car,"tank")), out string source); row.TankSource = source; }
                else {
                    liveLevels.TryGetValue(id, out var liveEntry); levels.TryGetValue(id, out var restEntry);
                    string field = virtualEnergy ? "veFraction" : "fuelFraction";
                    level = OpponentLevel(D(liveEntry?[field]), D(restEntry?[field]), D(V(car,"tank")), out string source,
                        Percentages(liveLevels.Values.Select(x => D(x[field]))), Percentages(levels.Values.Select(x => D(x[field]))));
                    row.TankSource = source;
                }
                row.TankValue = level >= 0 && level <= 100 ? level : null; row.Tank = U(row.TankValue,0,"%");
                row.Pit = PitText(car, out row.PitColor);
                return row;
            }).ToArray();

            // ----- Flat track: our car in the middle, the others where they are around it -----
            double myFrac = mine != null && length > 0 ? ((D(V(mine, "dist")) ?? 0) / length % 1 + 1) % 1 : 0;
            double Centre(double fraction) => ((fraction - myFrac + 0.5) % 1 + 1) % 1;
            var shown = rows.Where(r => (D(V(r, "pit")) ?? 0) != 2 && (D(V(r, "finish")) ?? 0) == 0).OrderByDescending(r => (int)(D(V(r, "id")) ?? -2) == myId).Take(WallView.Dots).ToList();
            for (int i = 0; i < shown.Count; i++)
            {
                var car = shown[i];
                int id = (int)(D(V(car, "id")) ?? -2);
                string carClass = S(V(car, "cls"));
                var order = rows.Where(r => S(V(r, "cls")) == carClass).OrderBy(r => D(V(r, "place")) ?? 999).ToList();
                var dot = v.Track2[i];
                dot.Visible = length > 0; dot.Us = id == myId; dot.Pit = (D(V(car, "pit")) ?? 0) == 1;
                dot.X = Math.Round(Centre(((D(V(car, "dist")) ?? 0) / length % 1 + 1) % 1), 4);
                dot.Pos = (order.FindIndex(r => (int)(D(V(r, "id")) ?? -2) == id) + 1).ToString();
                dot.Color = ClassColor(carClass); dot.Num = S(V(car, "num")); dot.Id = id.ToString();
            }
            // The line and the sector ends move along the bar (the game's sector ends, from our best lap's sectors).
            if (length > 0)
            {
                v.LineAt = Math.Round(Centre(0), 4);
                var profile = me["profile"] as JArray;
                double? bs1 = D(V(mine, "bs1")), bs2 = D(V(mine, "bs2")), best = D(V(mine, "best"));
                if (profile != null && profile.Count == 101 && bs1 > 0 && bs2 > bs1 && best > bs2)
                {
                    v.Sector1At = Math.Round(Centre(FractionAt(profile, bs1.Value / best.Value * D(profile[100]).Value)), 4);
                    v.Sector2At = Math.Round(Centre(FractionAt(profile, bs2.Value / best.Value * D(profile[100]).Value)), 4);
                }
            }

            // ----- Relative: seconds on track at our pace, three ahead and three behind -----
            double? pace = D(ours["avg5"]) ?? D(V(mine, "last")) ?? D(V(mine, "best"));
            var prof = me["profile"] as JArray;
            if (pace > 0 && length > 0 && prof != null && prof.Count == 101 && mine != null)
            {
                double lap = pace.Value;
                double At(JArray car) => TimeAt(prof, (((D(V(car, "dist")) ?? 0) / length) % 1 + 1) % 1, lap);
                double Run(JArray car) => (D(V(car, "laps")) ?? 0) + Math.Max(0, D(V(car, "dist")) ?? 0) / length;
                double mineAt = At(mine);
                var list = rows.Where(r => (D(V(r, "pit")) ?? 0) != 2 && (int)(D(V(r, "id")) ?? -2) != myId).Select(r =>
                {
                    double gap = At(r) - mineAt;
                    gap = ((gap % lap) + lap * 1.5) % lap - lap / 2;
                    return (row: r, gap, laps: (int)Math.Round(Run(r) - Run(mine) - gap / lap));
                }).ToList();
                var ahead = list.Where(x => x.gap > 0).OrderBy(x => x.gap).Take(3).ToList();
                var behind = list.Where(x => x.gap <= 0).OrderByDescending(x => x.gap).Take(3).ToList();
                for (int i = 0; i < 3; i++)
                {
                    if (i < ahead.Count) FillRelative(v.Relative[2 - i], ahead[i], rows);
                    if (i < behind.Count) FillRelative(v.Relative[3 + i], behind[i], rows);
                }
            }

            // ----- Tyres and damage -----
            var wheels = me["wheels"] as JArray;
            var wear5 = ours["wear5"] as JArray;
            string[] compounds = (S(me["compound"]) ?? "").Split('/').Select(x => x.Trim()).ToArray();
            for (int i = 0; i < 4; i++)
            {
                var w = wheels?[i] as JObject;
                var t = v.Tyres[i];
                if (w == null) continue;
                double? left = D(w["left"]);
                t.LeftValue = left; t.Left = U(left, 0, "%"); t.Worn = left < 30; t.VeryWorn = left < 15;
                var tread = w["tread"] as JArray;
                t.In = N(D(tread?[0]), 0); t.Mid = N(D(tread?[1]), 0); t.Out = N(D(tread?[2]), 0);
                t.Carcass = U(D(w["carcass"]), 0, "°").Replace(" °", "°"); t.Brake = U(D(w["brake"]), 0, "°").Replace(" °", "°"); t.Pressure = U(D(w["kpa"]), 0, "kPa");
                t.Tread = t.In + "  " + t.Mid + "  " + t.Out;
                t.Wear5 = D(wear5?[i]) is double per ? U(per, 2, "%") : "—";
                t.Flat = w["flat"]?.Type == JTokenType.Boolean && (bool)w["flat"];
                t.Off = w["off"]?.Type == JTokenType.Boolean && (bool)w["off"];
                t.GameTemp = D((snap["wallTyreTemps"] as JArray)?[i]); t.GameBrake = D((snap["wallBrakeTemps"] as JArray)?[i]);
                double? optimal = D(w["optimal"]);
                t.GameOptimalTemp = !t.Off && optimal > 0 && !double.IsInfinity(optimal.Value) ? optimal : null;
                var inner = w["inner"] as JArray;
                if (!t.GameTemp.HasValue && !t.Off && D(w["carcass"]) is double carcass && D(inner?[0]) is double ii && D(inner?[1]) is double im && D(inner?[2]) is double io) t.GameTemp = BlackBoxPages.TyreTemperature(carcass,ii,im,io);
                if (!t.GameBrake.HasValue) t.GameBrake = D(w["brake"]);
                t.Compound = Letter(compounds.Length > 1 && i >= 2 ? compounds[1] : compounds[0]); // legacy dash contract
                t.GameCompound = snap["wallCompoundNames"] is JArray ownNames && ownNames.Count == 4 ? Letter(S(ownNames[i])) : v.FullStanding.FirstOrDefault(r => r.Us)?.Compounds[i] ?? (S(V(mine,"wcmp")) == null ? t.Compound : null);
                if (t.Off) t.GameCompound = "";
                if (snap["wallCompoundNames"] is JArray) t.Compound = t.GameCompound;
            }
            if (me["dents"] is JArray dents && dents.Count == 8) for (int i = 0; i < 8; i++) v.Dents[i] = DentLevel(D(dents[i]));
            v.WingKnown = me["detached"]?.Type == JTokenType.Boolean;
            v.WingOff = me["detached"]?.Type == JTokenType.Boolean && (bool)me["detached"];
            v.DamageAlert = v.SuspensionDamage.Any(x => x > 0) || v.Dents.Any(x => x > 0) || v.WingOff || v.Tyres.Any(t => t.Flat || t.Off);

            // ----- Energy and fuel -----
            double? ve = D(me["ve"]), fuel = D(me["fuel"]);
            var energyModel = v.Dash?["energyModel"] as JObject ?? me["energyModel"] as JObject;
            if ((int?)energyModel?["version"] != 1) energyModel = null;
            bool hasVe = energyModel != null ? (bool?)energyModel["hasVe"] == true : ve.HasValue;
            double? ve5 = energyModel != null ? D(energyModel["veAvg"]) : D(ours["ve5"]);
            double? fuel5 = energyModel != null ? D(energyModel["fuelAvg"]) : D(ours["fuel5"]);
            double? veLast = energyModel != null ? D(energyModel["veLast"]) : D(ours["lastVe"]);
            double? fuelLast = energyModel != null ? D(energyModel["fuelLast"]) : D(ours["lastFuel"]);
            v.EnergyLabel = hasVe ? "ÉNERGIE VIRTUELLE" : "CARBURANT";
            v.Energy = hasVe ? U(ve, 1, "%") : U(fuel, 1, "L");
            v.EnergyFill = hasVe ? ve / 100 : fuel.HasValue && D(me["capacity"]) > 0 ? fuel / D(me["capacity"]) : null;
            v.EnergyLast = hasVe ? U(veLast, 2, "%") : U(fuelLast, 2, "L");
            v.EnergyAvg5 = hasVe ? U(ve5, 2, "%") : U(fuel5, 2, "L");
            v.EnergyStint = hasVe ? U(D(ours["stintVe"]), 2, "%") : U(D(ours["stintFuel"]), 2, "L");
            double? lapsLeft = energyModel != null ? D(energyModel[hasVe ? "veLaps" : "fuelLaps"]) : hasVe && ve5 > 0 ? ve / ve5 : !hasVe && fuel5 > 0 ? fuel / fuel5 : null;
            v.EnergyLapsLeft = N(lapsLeft, 1);
            v.EnergyAlert = lapsLeft.HasValue && lapsLeft < 2;
            v.Fuel = U(fuel, 1, "L"); v.FuelLast = U(fuelLast, 2, "L"); v.FuelAvg5 = U(fuel5, 2, "L"); v.FuelStint = U(D(ours["stintFuel"]), 2, "L");
            v.FuelLapsLeft = N(energyModel != null ? D(energyModel["fuelLaps"]) : fuel5 > 0 ? fuel / fuel5 : null, 1);
            v.Ratio = energyModel != null ? N(D(energyModel["ratio"]), 3) : ve5 > 0 && fuel5 > 0 ? N(fuel5 / ve5, 3) : "—";
            v.RatioSamples = (int)(D(energyModel != null ? energyModel["ratioSamples"] : ours["ratioSamples"]) ?? 0);
            v.RatioOptimal = hasVe && v.RatioSamples >= 2 ? SuggestedRatio(D(energyModel != null ? energyModel["ratio"] : ours["ratioPaired"])) : null;

            // ----- Pace -----
            v.LastLap = Lap(D(V(mine, "last"))); v.BestLap = Lap(D(V(mine, "best"))); v.Avg5 = Lap(energyModel != null ? D(energyModel["pacePerformance"]) : D(ours["avg5"]));
            double? delta = D(me["delta"]);
            var dashDelta = D(v.Dash?["rawDelta"]);
            v.DashDelta = D(V(mine,"best")) > 0 && v.Dash?["inPits"]?.Value<bool>() != true && dashDelta.HasValue && Math.Abs(dashDelta.Value) < 60 ? dashDelta : null;
            v.Delta = Signed(delta, 2); v.DeltaColor = delta < 0 ? "#FF00E676" : delta > 0 ? "#FFFF5252" : "#FFFFFFFF";
            v.Optimal = Lap(D(me["optimal"])); v.Predicted = Lap(D(me["predicted"]));
            v.Pole = Lap(classBest > 0 ? (double?)classBest : null); v.GapP1 = v.FullStanding.FirstOrDefault(r=>r.Us)?.Leader;
            if (!race && D(me["predicted"]) is double pred && pred>0) v.PredictedPlace = 1+cls.Count(r => (int)(D(V(r,"id")) ?? -2) != myId && D(V(r,"best")) > 0 && D(V(r,"best")) < pred);
            var lastSectors = cars[myId.ToString()]?["lastSectors"] as JArray;
            var bestSectors = ours["bestSectors"] as JArray;
            for (int k = 0; k < 3; k++) { v.LastSectors[k] = N(D(lastSectors?[k]), 3); v.BestSectors[k] = N(D(bestSectors?[k]), 3); }
            v.StintLaps = D(cars[myId.ToString()]?["sinceStop"]) is double st ? st.ToString(Fr) : "—";
            v.Stops = N(D(V(mine, "stops")), 0);
            double? lapsToGo = race && mine != null ? energyModel != null ? D(energyModel["raceLapsLeft"]) : LapsLeft(snap, rows, mine, pace) : null;
            v.LapsLeft = N(lapsToGo, 1);
            if (!race && mine != null) v.LapsToStart = LapsToStart(snap, mine, pace);
            v.VeNeeded = hasVe && lapsToGo == 0 ? 0 : ve.HasValue && ve5 > 0 && lapsToGo.HasValue ? lapsToGo * ve5 : null;
            v.FuelNeeded = lapsToGo == 0 ? 0 : fuel5 > 0 && lapsToGo.HasValue ? lapsToGo * fuel5 : null;
            v.FuelCapacity = D(me["capacity"]);
            double? safeVe = ve.HasValue && ve5 > 0 ? Math.Max(0, ve.Value - 2) / ve5 : null;
            double? safeFuel = fuel.HasValue && fuel5 > 0 ? Math.Max(0, fuel.Value - 1) / fuel5 : null;
            v.SafeLaps = energyModel != null ? D(energyModel["safeLaps"]) : safeVe.HasValue && safeFuel.HasValue ? Math.Min(safeVe.Value, safeFuel.Value) : safeVe ?? safeFuel;
            var service = me["service"] as JObject;
            v.EnergyRate = D(service?["energyRate"]); v.FuelRate = D(service?["fuelRate"]); v.ConnectTime = D(service?["connect"]); v.TyresTime = D(service?["tyres4"]);
            v.TyresAlong = service?["tyresAlong"]?.Type == JTokenType.Boolean && (bool)service["tyresAlong"];
            var driveLosses = (me["stops"] as JArray)?.OfType<JObject>().Select(x => D(x["drive"])).Where(x => x.HasValue && x.Value >= 0).Select(x => x.Value).OrderBy(x => x).ToArray();
            if (driveLosses != null && driveLosses.Length > 0) v.PitDriveLoss = driveLosses[driveLosses.Length / 2];
            if (lapsToGo.HasValue && v.SafeLaps.HasValue) {
                double? fullVe = ve.HasValue && ve5 > 0 ? 98 / ve5 : null;
                double? fullFuel = v.FuelCapacity > 1 && fuel5 > 0 ? (v.FuelCapacity - 1) / fuel5 : null;
                double? full = fullVe.HasValue && fullFuel.HasValue ? Math.Min(fullVe.Value, fullFuel.Value) : fullVe ?? fullFuel;
                if (full > 0) v.RemainingStops = (int)Math.Ceiling(Math.Max(0, lapsToGo.Value - v.SafeLaps.Value) / full.Value);
                if (v.RemainingStops.HasValue && lapsToGo > 0)
                {
                    v.TargetStops = Math.Max(0, v.RemainingStops.Value - 1);
                    v.TargetFuel = ConsumptionTarget(fuel, v.FuelCapacity, 1, lapsToGo, v.TargetStops);
                    v.TargetVe = ConsumptionTarget(ve, 100, 2, lapsToGo, v.TargetStops);
                }
            }

            if (energyModel != null)
            {
                v.VeNeeded = D(energyModel["veNeeded"]);
                v.FuelNeeded = D(energyModel["fuelNeeded"]);
                v.RemainingStops = (int?)D(energyModel["remainingStops"]);
                v.TargetStops = v.RemainingStops.HasValue && lapsToGo > 0 ? (int?)Math.Max(0,v.RemainingStops.Value-1) : null;
                v.TargetFuel = ConsumptionTarget(fuel,v.FuelCapacity,1,lapsToGo,v.TargetStops);
                v.TargetVe = hasVe ? ConsumptionTarget(ve,100,2,lapsToGo,v.TargetStops) : null;
            }

            // ----- Settings -----
            var control = me["control"] as JObject;
            v.TC = N(D(control?["tc"]), 0); v.TCCut = N(D(control?["cut"]), 0); v.TCSlip = N(D(control?["slip"]), 0); v.ABS = N(D(control?["abs"]), 0);
            v.Map = N(D(control?["map"]), 0); v.Migration = N(D(control?["mig"]), 0); v.Bias = N(D(control?["bias"]), 1);
            v.Battery = D(me["battery"]) is double bat ? U(bat, 0, "%") : "—"; v.Regen = N(D(me["regen"]), 0);
            v.Compound = S(me["compound"]);
            v.PlaceShort = myClassPlace > 0 ? "P" + myClassPlace : "—"; v.PlaceNumber = myClassPlace > 0 ? myClassPlace.ToString() : "";
            v.TyreBand = (v.Compound ?? "—") + " · " + v.StintLaps + " tours"; v.StintText = "Relais : tour " + v.StintLaps;
            v.Conditions = v.Weather + "  " + v.TrackTemp + " / " + v.AirTemp;

            // ----- Inputs (the last frame: dist, km/h, throttle, brake, steer, gear) -----
            var frame = lastFrames?.LastOrDefault() as JArray;
            if (frame != null && frame.Count >= 6)
            {
                v.InputAt = now;
                v.Speed = N(D(frame[1]), 0); v.Throttle = D(frame[2]) ?? 0; v.Brake = D(frame[3]) ?? 0; v.Steer = D(frame[4]) ?? 0;
                int gear = (int)(D(frame[5]) ?? 0);
                v.Gear = gear < 0 ? "R" : gear == 0 ? "N" : gear.ToString();
                v.ThrottleText = "GAZ " + N(v.Throttle, 0) + " %"; v.BrakeText = "FREIN " + N(v.Brake, 0) + " %";
            }
            return v;
        }

        // Theoretical resource budget to finish with N full refills and a reserve at each stop.
        // Fuel and virtual energy are independent constraints; no promise that a lower target is achievable.
        // Rounded upward to the hundredth of a litre per VE point, not a game-provided optimal setting.
        internal static double? SuggestedRatio(double? measured)
        {
            if (!(measured > 0) || double.IsInfinity(measured.Value)) return null;
            return Math.Ceiling(measured.Value * 100 - 1e-10) / 100;
        }

        internal static double? ConsumptionTarget(double? current, double? capacity, double reserve, double? laps, int? stops)
        {
            if (!current.HasValue || !capacity.HasValue || !laps.HasValue || !stops.HasValue ||
                !(current >= 0 && current <= capacity && capacity > reserve && laps > 0 && stops >= 0)) return null;
            double target = (Math.Max(0, current.Value - reserve) + stops.Value * (capacity.Value - reserve)) / laps.Value;
            return !double.IsNaN(target) && !double.IsInfinity(target) ? target : (double?)null;
        }

        static string PitText(JArray car, out string color)
        {
            color = "#FFFFAB00";
            if ((D(V(car, "pit")) ?? 0) == 2) return "GARAGE";
            if ((D(V(car, "pit")) ?? 0) == 1) return "AUX STANDS";
            double? outLaps = D(V(car, "outLaps"));
            if (outLaps.HasValue && outLaps < 3) { color = "#FF00E5FF"; return "SORTIE " + (outLaps + 1) + "/3"; }
            color = "#FFFFFFFF";
            return "";
        }

        static void FillRelative(WallView.Row row, (JArray row, double gap, int laps) item, List<JArray> rows)
        {
            var car = item.row;
            string cls = S(V(car, "cls"));
            var order = rows.Where(r => S(V(r, "cls")) == cls).OrderBy(r => D(V(r, "place")) ?? 999).ToList();
            row.Visible = true; row.Num = "#" + S(V(car, "num")); row.Name = S(V(car, "driver")); row.Car = S(V(car, "vehicle"));
            row.Pos = "P" + (order.IndexOf(car) + 1); row.ClassColor = ClassColor(cls);
            row.Gap = Signed(item.gap, 1); row.Down = item.laps < 0; row.Up = item.laps > 0;
            row.Pit = (D(V(car, "pit")) ?? 0) == 1 ? "STANDS" : "";
        }

        // Seconds from the line at a fraction of the lap on our profile, scaled to `lap`.
        static double TimeAt(JArray profile, double fraction, double lap)
        {
            double x = Math.Max(0, Math.Min(0.99999, fraction)) * 100;
            int k = (int)x;
            double a = D(profile[k]) ?? 0, b = D(profile[k + 1]) ?? a, total = D(profile[100]) ?? 1;
            return (a + (b - a) * (x - k)) / total * lap;
        }

        // The fraction of the lap where the profile reaches `seconds`.
        static double FractionAt(JArray profile, double seconds)
        {
            for (int k = 0; k < 100; k++)
            {
                double a = D(profile[k]) ?? 0, b = D(profile[k + 1]) ?? a;
                if (seconds <= b) return (k + (b > a ? (seconds - a) / (b - a) : 0)) / 100;
            }
            return 1;
        }

        // shared/live.mjs lapsLeft: laps to the flag at our pace.
        // Practice and qualifying: laps we can still start before the flag (a lap started before it is finished).
        static int? LapsToStart(JObject snap, JArray mine, double? lap)
        {
            double? end = D(snap["end"]), et = D(snap["et"]), length = D(snap["length"]);
            if (!end.HasValue || !et.HasValue || !lap.HasValue || lap <= 0 || end <= 0 || end > 100000) return null;
            double left = end.Value - et.Value, rest = 1 - (length > 0 ? Math.Min(1, (D(V(mine, "dist")) ?? 0) / length.Value) : 0);
            if (left <= 0) return 0;
            double afterThis = left - rest * lap.Value;
            return afterThis <= 0 ? 0 : (int)Math.Ceiling(afterThis / lap.Value);
        }

        static double? LapsLeft(JObject snap, List<JArray> rows, JArray mine, double? lap)
        {
            double maxLaps = D(snap["maxLaps"]) ?? 0;
            if (maxLaps > 0 && maxLaps < 10000) return Math.Max(0, maxLaps - rows.Max(r => D(V(r, "laps")) ?? 0));
            double? end = D(snap["end"]), et = D(snap["et"]), length = D(snap["length"]);
            if (!end.HasValue || !lap.HasValue || lap <= 0 || !et.HasValue) return null;
            double left = end.Value - et.Value, rest = 1 - (length > 0 ? Math.Min(1, (D(V(mine, "dist")) ?? 0) / length.Value) : 0);
            if (left <= 0) return Math.Round(rest, 1);
            return Math.Round(rest + Math.Ceiling(Math.Max(0, left - rest * lap.Value) / lap.Value), 1);
        }
    }
}
