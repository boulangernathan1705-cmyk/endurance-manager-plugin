// Voie des stands du mur pilote, d'après la carte de LMU (DEV, 08/12/2026, docs/stands-carte-lmu.md).
// LMU donne le tracé de la piste (type 0) et celui de la voie des stands (type 1) dans /rest/watch/trackmap.
// 1. Bretelles : là où la voie s'écarte de la piste de plus de 8 m, puis la rejoint. Calculées sur la carte.
// 2. Leur distance au tour : les voitures en piste autour de ces deux points (x/z et distance LMU) recalent la carte
//    sur la distance du jeu, sans attendre de passage aux stands.
// 3. Une voiture dans la voie est placée par sa position x/z projetée sur la voie, pas par la distance LMU.
// 4. Seules les lignes du limiteur sont apprises : l'endroit où LMU fait passer une voiture « aux stands » et l'en
//    fait sortir, dix passages concordants par sens, toutes voitures confondues, gardés par empreinte de circulation.
// Rien n'est compté par famille ni envoyé. Carte absente ou incohérente : le mur garde son dessin de secours.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public sealed class PitSpatialRoute
    {
        public sealed class Geometry
        {
            public double entry, span, slipIn, slipOut;
            // limitEstimate: the limiter lines are not measured yet (drawn dashed); the slips are from the map.
            public bool spatial = true, preview = true, validated = false, limitEstimate = true;
            public int entries, exits;
            public bool entryMeasured, exitMeasured, ready, conflict;
        }
        public sealed class Point
        {
            public readonly double X, Y, Z;
            public Point(double x, double y, double z) { X = x; Y = y; Z = z; }
        }
        sealed class Segment
        {
            public Point A, B;
            public double Start, Length;
            public double Project(Point p, out double at)
            {
                double x = B.X - A.X, y = B.Y - A.Y, z = B.Z - A.Z;
                double t = Math.Max(0, Math.Min(1, ((p.X - A.X) * x + (p.Y - A.Y) * y + (p.Z - A.Z) * z) / (Length * Length)));
                at = Start + t * Length;
                x = p.X - A.X - t * x; y = p.Y - A.Y - t * y; z = p.Z - A.Z - t * z;
                return x * x + y * y + z * z;
            }
        }
        sealed class Last { public double Et, Lap; public bool Pits; public Point Point; public double Along; public bool OnLane, EnteredSlip; public double? PendingExit; }

        public const string MapUrl = "http://localhost:6397/rest/watch/trackmap";
        // Corridor that defines a slip (the pit line more than 8 m from the track), calibration window around each slip,
        // agreement of two limiter observations.
        internal const double Corridor = 8, Fork = 2.5, Window = 150, Agree = 5;
        internal const int RequiredPassages = 10, MaxObservations = 40;
        internal const int CalibrationSamples = 8;
        static readonly HttpClient Client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };

        readonly object loadGate = new object();
        readonly string track;
        readonly double length;
        readonly int session;
        static int resetEpoch;
        readonly int epoch = Volatile.Read(ref resetEpoch);
        public bool Matches(string name, double metres, int code) => epoch == Volatile.Read(ref resetEpoch) && track == name && length == metres && session == code;
        public string CurrentFingerprint => prepared?.key ?? key;
        volatile PitSpatialRoute prepared;
        int attempts;
        bool loading;
        DateTime retry;
        // Why the last map was refused (shown on the mur), thread-local to the loader.
        [ThreadStatic] static string Why;
        volatile string refusal;
        public string Refusal { get { var p = prepared; return p == null ? refusal : p.Result == null ? p.Waiting : null; } }
        public bool CollectionFinished => prepared?.Complete == true;
        internal bool Complete => Result?.ready == true;
        string calibrationWhy;
        // While being placed on the lap: what is missing.
        string Waiting => calibrationWhy ?? ("voitures en piste près des bretelles " + Math.Min(CalibrationSamples, Math.Min(offsets[0].Count, offsets[2].Count)) + "/" + CalibrationSamples);
        public PitSpatialRoute(string track, double length, int session) { this.track = track; this.length = length; this.session = session; }

        public PitSpatialRoute GetOrLoad()
        {
            if (prepared != null) return prepared;
            lock (loadGate)
            {
                // LMU may answer an empty map in the garage: keep asking, less and less often (5 s to 1 min).
                if (prepared != null || loading || DateTime.UtcNow < retry) return prepared;
                loading = true; attempts++;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { prepared = Prepare(MapPoints(Client.GetStringAsync(MapUrl).GetAwaiter().GetResult()), length, track); if (prepared == null) refusal = Why; }
                    catch (Exception failure) { refusal = "carte LMU sans réponse"; if (attempts == 1) Report.Error("PitSpatialRoute.Map", failure); }
                    finally { lock (loadGate) { loading = false; retry = DateTime.UtcNow.AddSeconds(Math.Min(60, 5 * attempts)); } }
                });
                return null;
            }
        }
        // loading: map asked; unavailable: no usable map (fallback drawing); learning: slips found, being placed on the
        // lap; active: drawn from the map.
        public string Status
        {
            get { var p = prepared; if (p != null) return p.Result != null ? "active" : "learning"; lock (loadGate) return attempts >= 3 ? "unavailable" : "loading"; }
        }

        // ----- The map -----
        string key;
        Segment[] road, lane, nearRoad, displayLane, displayRoad;
        double displayMinX, displayMaxX, displayMinZ, displayMaxZ;
        double perimeter, scale, start, end, roadSplit, roadJoin, minX, maxX, minZ, maxZ, calMinX, calMaxX, calMinZ, calMaxZ;
        // ----- Placed on the lap -----
        readonly List<double>[] offsets = { new List<double>(), new List<double>(), new List<double>(), new List<double>() };
        double? split, join;
        // The map's points may run against the lap: then the pit line is driven from its end to its start.
        bool laneForward = true;
        double Fraction(double along) => laneForward ? (along - start) / (end - start) : (end - along) / (end - start);
        // ----- Limiter lines (along the pit line, metres from its start) -----
        double? limitIn, limitOut;
        readonly List<double> seenIn = new List<double>(), seenOut = new List<double>();
        readonly Dictionary<int, Last> last = new Dictionary<int, Last>();
        readonly Dictionary<int, double> lastEntry = new Dictionary<int, double>(), lastExit = new Dictionary<int, double>();
        public Geometry Result { get; private set; }
        static int adjustmentVersion;
        int seenAdjustmentVersion = -1, entryAdjustment, exitAdjustment;
        Geometry displaySource, displayGeometry;
        // Only reload persisted offsets after an edit; no disk reads or lock per scoring frame.
        void SyncAdjustments()
        {
            if (key == null) return;
            int version = Volatile.Read(ref adjustmentVersion);
            if (seenAdjustmentVersion == version) return;
            lock (FileGate)
            {
                version = Volatile.Read(ref adjustmentVersion);
                var p = AllProgress(FilePath)[key] as JObject;
                ReadAdjustments(p, out entryAdjustment, out exitAdjustment);
                seenAdjustmentVersion = version;
                displaySource = null;
            }
        }
        public Geometry DisplayResult
        {
            get
            {
                SyncAdjustments();
                var g = Result;
                if (g == null || !g.ready || (entryAdjustment == 0 && exitAdjustment == 0)) return g;
                if (displaySource == g) return displayGeometry;
                displaySource = g;
                if (!ValidAdjustment(length, g.span, g.slipIn, g.slipOut, entryAdjustment, exitAdjustment))
                    return displayGeometry = g;
                return displayGeometry = new Geometry { entry = g.entry, span = g.span,
                    slipIn = g.slipIn - entryAdjustment, slipOut = g.slipOut + exitAdjustment,
                    spatial = g.spatial, preview = g.preview, validated = g.validated, limitEstimate = g.limitEstimate,
                    entries = g.entries, exits = g.exits, entryMeasured = g.entryMeasured, exitMeasured = g.exitMeasured,
                    ready = g.ready, conflict = g.conflict };
            }
        }

        static bool Finite(double d) => !double.IsNaN(d) && !double.IsInfinity(d);
        static double Mod(double d, double l) => (d % l + l) % l;
        static double Delta(double a, double b, double l) => Mod(b - a + l / 2, l) - l / 2;
        static double Dist(Point a, Point b) { double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z; return Math.Sqrt(x * x + y * y + z * z); }
        static Segment[] Segments(Point[] pts, bool loop)
        {
            var list = new List<Segment>(); double d = 0;
            for (int i = 0; i < pts.Length - (loop ? 0 : 1); i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % pts.Length]; double n = Dist(a, b);
                if (n > .001) { list.Add(new Segment { A = a, B = b, Start = d, Length = n }); d += n; }
            }
            return list.ToArray();
        }
        static double Nearest(Segment[] line, Point p, out double along)
        {
            double best = double.PositiveInfinity; along = 0;
            foreach (var s in line) { double d = s.Project(p, out double a); if (d < best) { best = d; along = a; } }
            return best;
        }

        // The game's answer, kept as points with x, y, z and type (at least 100 points).
        public static JArray MapPoints(string raw)
        {
            var answer = JToken.Parse(raw);
            var points = answer as JArray ?? answer.Children<JProperty>().Select(p => p.Value).OfType<JArray>().FirstOrDefault();
            if (points == null) return null;
            bool Number(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) && Finite((double)t);
            var clean = new JArray();
            foreach (var p in points)
            {
                if (!(p is JObject) || !Number(p["x"]) || !Number(p["z"])) continue;
                clean.Add(new JObject { ["x"] = p["x"].DeepClone(), ["y"] = Number(p["y"]) ? p["y"].DeepClone() : new JValue(0.0), ["z"] = p["z"].DeepClone(), ["type"] = p["type"]?.DeepClone() ?? JValue.CreateNull() });
            }
            return clean.Count >= 100 ? clean : null;
        }

        // Where the pit line leaves the track and where it comes back: first and last sustained step more than 8 m away
        // from the track (the type-1 line shares the track at both ends). Null for an open, broken or odd map.
        static double[] Slips(Point[] track, Point[] pit, out Segment[] lane)
        {
            lane = null;
            if (track.Length < 100 || pit.Length < 8 || (long)track.Length * pit.Length > 10000000) return null;
            if (track.Where((p, i) => Dist(p, track[(i + 1) % track.Length]) > 20).Any() || pit.Take(pit.Length - 1).Where((p, i) => Dist(p, pit[i + 1]) > 20).Any()) return null;
            var roadLine = Segments(track, true);
            var gap = pit.Select(p => Math.Sqrt(Nearest(roadLine, p, out _))).ToArray();
            // A pit line that starts or ends away from the track (no shared section): its own end is the slip.
            bool openStart = gap.Take(3).Any(d => d > Corridor), openEnd = gap.Skip(gap.Length - 3).Any(d => d > Corridor);
            int Find(bool entry)
            {
                var order = (entry ? Enumerable.Range(0, pit.Length) : Enumerable.Range(0, pit.Length).Reverse()).ToArray();
                for (int i = 2; i < order.Length - 3; i++)
                    if (order.Skip(i - 2).Take(3).All(j => gap[j] <= Corridor) && order.Skip(i + 1).Take(3).All(j => gap[j] > Corridor)) return Math.Min(order[i], order[i + 1]);
                return -1;
            }
            int first = openStart ? 0 : Find(true), lastIndex = openEnd ? pit.Length - 2 : Find(false);
            if (first < 0 || lastIndex <= first) { Why = "bretelles introuvables"; return null; }
            // The 8 m departure only proves a real branch. The slip itself is where the pit line leaves the track's line
            // (Fork): a pit exit that runs beside the track, a few metres away, is part of the pit line up to there.
            if (!openStart) while (first > 0 && gap[first] > Fork) first--;
            if (!openEnd) while (lastIndex < pit.Length - 2 && gap[lastIndex + 1] > Fork) lastIndex++;
            lane = Segments(pit, false);
            var segments = lane;
            double Cross(int i)
            {
                double den = gap[i + 1] - gap[i];
                double f = Math.Abs(den) < .001 ? .5 : Math.Max(0, Math.Min(1, (Fork - gap[i]) / den));
                var a = pit[i]; var b = pit[i + 1];
                var at = new Point(a.X + f * (b.X - a.X), a.Y + f * (b.Y - a.Y), a.Z + f * (b.Z - a.Z));
                Nearest(segments, at, out double along); return along;
            }
            return new[] { openStart ? 0 : Cross(first), openEnd ? lane[lane.Length - 1].Start + lane[lane.Length - 1].Length : Cross(lastIndex) };
        }

        public static PitSpatialRoute Prepare(JArray map, double length, string track = null)
        {
            Why = null;
            if (!Finite(length) || length <= 100) { Why = "longueur du tour inconnue"; return null; }
            var lines = PitFingerprint.Circulation(map);
            if (lines == null) { Why = map == null ? "carte vide" : "pas de voie des stands sur la carte"; return null; }
            Point[] Read(int type) => lines.Where(p => (int)p["type"] == type).Select(p => new Point((double)p["x"], (double)p["y"], (double)p["z"])).ToArray();
            var trackPoints = Read(0); var pitPoints = Read(1);
            var slips = Slips(trackPoints, pitPoints, out var lane);
            if (slips == null) { Why = Why ?? "tracé incomplet"; return null; }
            double start = slips[0], end = slips[1];
            if (end - start < 30 || end - start > length / 2) { Why = "voie des stands de " + Math.Round(end - start) + " m"; return null; }
            var road = Segments(trackPoints, true);
            double perimeter = road.Sum(s => s.Length);
            // The map's track and the game's lap must be the same loop (5 % at most).
            if (!(Math.Abs(perimeter - length) <= length * .05)) { Why = "carte de " + Math.Round(perimeter) + " m pour un tour de " + Math.Round(length) + " m"; return null; }
            var local = lane.Where(s => s.Start + s.Length >= start - 20 && s.Start <= end + 20).ToArray();
            // Manual offsets are not capped at a fixed distance. Keep the entire mapped pit line for
            // display only; the original learning/calibration corridor remains unchanged.
            var extended = lane;
            double exMinX = extended.Min(s => Math.Min(s.A.X, s.B.X)) - 14, exMaxX = extended.Max(s => Math.Max(s.A.X, s.B.X)) + 14;
            double exMinZ = extended.Min(s => Math.Min(s.A.Z, s.B.Z)) - 14, exMaxZ = extended.Max(s => Math.Max(s.A.Z, s.B.Z)) + 14;
            var extendedRoad = road.Where(s => Math.Max(s.A.X, s.B.X) >= exMinX - 15 && Math.Min(s.A.X, s.B.X) <= exMaxX + 15 && Math.Max(s.A.Z, s.B.Z) >= exMinZ - 15 && Math.Min(s.A.Z, s.B.Z) <= exMaxZ + 15).ToArray();
            Point At(double along) { var s = lane.First(x => x.Start + x.Length >= along); double f = (along - s.Start) / s.Length; return new Point(s.A.X + f * (s.B.X - s.A.X), s.A.Y + f * (s.B.Y - s.A.Y), s.A.Z + f * (s.B.Z - s.A.Z)); }
            Nearest(road, At(start), out double roadSplit); Nearest(road, At(end), out double roadJoin);
            double minX = local.Min(s => Math.Min(s.A.X, s.B.X)) - 14, maxX = local.Max(s => Math.Max(s.A.X, s.B.X)) + 14;
            double minZ = local.Min(s => Math.Min(s.A.Z, s.B.Z)) - 14, maxZ = local.Max(s => Math.Max(s.A.Z, s.B.Z)) + 14;
            var near = road.Where(s => Math.Max(s.A.X, s.B.X) >= minX - 15 && Math.Min(s.A.X, s.B.X) <= maxX + 15 && Math.Max(s.A.Z, s.B.Z) >= minZ - 15 && Math.Min(s.A.Z, s.B.Z) <= maxZ + 15).ToArray();
            // Road around both slips for the calibration (Window metres of track on each side).
            bool AroundSlip(Segment s) => Math.Abs(Delta(roadSplit, s.Start, perimeter)) <= Window + 20 || Math.Abs(Delta(roadJoin, s.Start, perimeter)) <= Window + 20;
            var calibration = road.Where(AroundSlip).ToArray();
            if (near.Length == 0 || calibration.Length == 0) { Why = "piste introuvable près des bretelles"; return null; }
            var route = new PitSpatialRoute(track, length, 0)
            {
                key = PitFingerprint.Create(map, length),
                road = calibration, lane = local, nearRoad = near, perimeter = perimeter, scale = length / perimeter, start = start, end = end, roadSplit = roadSplit, roadJoin = roadJoin,
                minX = minX, maxX = maxX, minZ = minZ, maxZ = maxZ,
                displayLane = extended, displayRoad = extendedRoad.Length > 0 ? extendedRoad : near,
                displayMinX = exMinX, displayMaxX = exMaxX, displayMinZ = exMinZ, displayMaxZ = exMaxZ,
                calMinX = calibration.Min(s => Math.Min(s.A.X, s.B.X)) - 10, calMaxX = calibration.Max(s => Math.Max(s.A.X, s.B.X)) + 10,
                calMinZ = calibration.Min(s => Math.Min(s.A.Z, s.B.Z)) - 10, calMaxZ = calibration.Max(s => Math.Max(s.A.Z, s.B.Z)) + 10
            };
            if (track != null) { route.LoadLimits(); route.SaveLimits(); if (!route.Complete) route.OpenJournal(map); }
            return route;
        }

        bool Locate(Point p, out double along, out double distance)
        {
            along = 0; distance = double.PositiveInfinity;
            if (!Finite(p.X) || !Finite(p.Y) || !Finite(p.Z) || p.X < minX || p.X > maxX || p.Z < minZ || p.Z > maxZ) return false;
            distance = Nearest(lane, p, out along);
            return distance <= 144 && along >= start - 15 && along <= end + 15;
        }
        // Clearly on the pit line rather than on the track (4 m from the track's line, 2 m closer to the pit line).
        // The pit line of the map is its centre: a car may drive up to 12 m from it (Locate).
        bool Separate(Point p, double distance)
        {
            double roadDistance = Nearest(nearRoad, p, out _);
            return roadDistance >= 16 && Math.Sqrt(roadDistance) - Math.Sqrt(distance) >= 2;
        }
        // Distance along the lap of a point of the pit line: in proportion between the two slips.
        double LapAt(double along) => Mod(split.Value + Fraction(along) * Mod(join.Value - split.Value, length), length);

        // Each car on each scoring update (5 Hz): cars on the track near a slip place the map on the lap; cars in the pit
        // line show the limiter lines. inPits: mInPits of the scoring (LMU's own « in the pits »).
        public void Observe(int id, double et, double d, double x, double y, double z, bool inPits) => Observe(id, et, d, x, y, z, inPits, 0, out _);
        // pitState: mPitState of the scoring (2 entering, 4 leaving). display: the car's distance along the lap to draw,
        // from its place on the pit line when it is on it (returns true), otherwise d.
        public bool Observe(int id, double et, double d, double x, double y, double z, bool inPits, int pitState, out double display)
        {
            display = d;
            if (!Finite(et) || !Finite(d) || d < 0 || d > length) { last.Remove(id); return false; }
            var p = new Point(x, y, z);
            last.TryGetValue(id, out var before);
            // On the pit line: LMU's in-pits flag, or clearly away from the track, or closer to the pit line than to the
            // track while entering/leaving the pits or already on the pit line (a pit exit running beside the track).
            bool onLane = Locate(p, out double along, out double laneDistance) && (inPits || Separate(p, laneDistance)
                || (pitState == 2 || pitState == 4 || before?.OnLane == true && Finite(before.Et) && et > before.Et && et - before.Et <= 2) && Nearest(nearRoad, p, out _) > laneDistance);
            if ((split == null || join == null) && !inPits && !onLane) Calibrate(p, d);
            var current = new Last { Et = et, Lap = d, Pits = inPits, Point = p, Along = along, OnLane = onLane };
            last[id] = current;
            bool drawn = onLane && split != null && join != null && along >= start && along <= end;
            if (drawn) display = LapAt(along);
            // Once collection is complete, the manual fork/merge changes only the display classification.
            // Raw onLane, transitions, split/join and limiter consensus are untouched.
            if (Complete) drawn = AdjustedDisplay(p, onLane, inPits, along, d, drawn, ref display);
            if (!Complete && journal != null && laneDistance <= 900) Journal(et, id, p, d, inPits, pitState, along, laneDistance, onLane, drawn ? display : (double?)null);
            if (Complete || split == null || join == null || before == null) return drawn;
            // Do not count a flag transition alone. Independently prove the corresponding branch:
            // entry: track -> approach -> limiter; exit: limiter -> departure -> track.
            double dt = et - before.Et;
            if (dt == 0) { last[id] = before; return drawn; }
            if (!(dt > 0 && dt <= .5) || Dist(before.Point, p) > 100 * dt + 8) return drawn;
            double AlongFromStart(double position) => laneForward ? position - start : end - position;
            bool forward = onLane && before.OnLane && AlongFromStart(along) - AlongFromStart(before.Along) > .1
                && AlongFromStart(along) - AlongFromStart(before.Along) <= 100 * dt + 8;
            // A branch must be entered from the main track near the mapped split.
            if (onLane && !before.OnLane && !before.Pits && !inPits && AlongFromStart(along) >= -15
                && AlongFromStart(along) <= 30 && Math.Abs(Delta(split.Value, before.Lap, length)) <= 50)
                current.EnteredSlip = true;
            if (onLane && before.OnLane)
            {
                double advance = AlongFromStart(along) - AlongFromStart(before.Along);
                if (advance >= -2 && advance <= 100 * dt + 8)
                { current.EnteredSlip = before.EnteredSlip; current.PendingExit = before.PendingExit; }
                if (forward && before.Pits != inPits)
                {
                    double at = (before.Along + along) / 2;
                    if (at > start && at < end)
                    {
                        if (inPits && current.EnteredSlip) RecordPassage(id, et, true, at);
                        if (!inPits) current.PendingExit = at;
                    }
                    current.EnteredSlip = false;
                    if (inPits) current.PendingExit = null;
                }
            }
            // An exit is accepted only after the car reaches the main track near the mapped merge.
            // It need not have entered the lane in this session: a normal AI garage departure can count.
            if (!onLane && before.OnLane && !inPits && !before.Pits && before.PendingExit.HasValue
                && (end - start) - AlongFromStart(before.Along) <= 35
                && Math.Abs(Delta(join.Value, d, length)) <= 50)
                RecordPassage(id, et, false, before.PendingExit.Value);
            return drawn;
        }

        void RecordPassage(int id, double et, bool entering, double at)
        {
            if (Complete) return;
            var cooldown = entering ? lastEntry : lastExit;
            if (cooldown.TryGetValue(id, out double previous) && et >= previous && et - previous < 15) return;
            if ((entering ? limitIn.HasValue : limitOut.HasValue) && Result?.conflict != true) return;
            cooldown[id] = et;
            var observations = entering ? seenIn : seenOut;
            observations.Add(at);
            if (observations.Count > MaxObservations) observations.RemoveAt(0);
            limitIn = Consensus(seenIn, out _);
            limitOut = Consensus(seenOut, out _);
            Refresh();
            SaveLimits();
        }

        // Ten distinct passages within +/-5 m of their median, with at least 80% agreement.
        // An outlier stays in the evidence; it never becomes a tenth accepted measurement.
        internal static double? Consensus(List<double> seen, out int count)
        {
            count = 0;
            if (seen == null || seen.Count == 0) return null;
            var sorted = seen.Where(Finite).OrderBy(x => x).ToArray();
            if (sorted.Length == 0) return null;
            double median = (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
            count = sorted.Count(x => Math.Abs(x - median) <= Agree);
            return count >= RequiredPassages && count * 5 >= sorted.Length * 4 ? Math.Round(median, 1) : (double?)null;
        }

        void Calibrate(Point p, double d)
        {
            if (p.X < calMinX || p.X > calMaxX || p.Z < calMinZ || p.Z > calMaxZ) return;
            if (Nearest(road, p, out double along) > 36) return;
            // Two directions are tried: the map's points may run with or against the lap.
            for (int k = 0; k < 2; k++)
            {
                double slip = k == 0 ? roadSplit : roadJoin;
                if (Math.Abs(Delta(slip, along, perimeter)) > Window) continue;
                offsets[k * 2].Add(Mod(d - scale * along, length));
                offsets[k * 2 + 1].Add(Mod(d + scale * along, length));
                for (int j = k * 2; j < k * 2 + 2; j++) if (offsets[j].Count > 60) offsets[j].RemoveAt(0);
            }
            if (offsets[0].Count < CalibrationSamples || offsets[2].Count < CalibrationSamples) return;
            double Centre(List<double> v, out double spread)
            {
                double c0 = v[0]; var rel = v.Select(o => Delta(c0, o, length)).OrderBy(o => o).ToList();
                double median = rel[rel.Count / 2]; spread = rel.Select(o => Math.Abs(o - median)).OrderBy(o => o).ElementAt(rel.Count / 2);
                return Mod(c0 + median, length);
            }
            double f0 = Centre(offsets[0], out double fs0), f1 = Centre(offsets[2], out double fs1);
            double r0 = Centre(offsets[1], out double rs0), r1 = Centre(offsets[3], out double rs1);
            bool forward = fs0 + fs1 <= rs0 + rs1;
            double spread0 = forward ? fs0 : rs0, spread1 = forward ? fs1 : rs1;
            if (spread0 > 10 || spread1 > 10) { calibrationWhy = "relevés dispersés (" + Math.Round(Math.Max(spread0, spread1)) + " m)"; return; }
            double atSplit = forward ? Mod(f0 + scale * roadSplit, length) : Mod(r0 - scale * roadSplit, length);
            double atJoin = forward ? Mod(f1 + scale * roadJoin, length) : Mod(r1 - scale * roadJoin, length);
            // Driven entry first: against the lap, the map's first slip is the exit.
            double a = forward ? atSplit : atJoin, b = forward ? atJoin : atSplit;
            double span = Mod(b - a, length);
            // The pit line runs between the slips, forward, and is about as long as the track between them.
            if (!(span > 30 && span < length / 2 && span / (end - start) > .5 && span / (end - start) < 2)) { calibrationWhy = "calage refusé (" + Math.Round(span) + " m pour une voie de " + Math.Round(end - start) + " m)"; foreach (var o in offsets) o.Clear(); return; }
            split = a; join = b; laneForward = forward; calibrationWhy = null;
            Refresh();
            SaveLimits();
        }

        void Refresh()
        {
            if (split == null || join == null) return;
            double total = Mod(join.Value - split.Value, length);
            double f(double along) => Fraction(along) * total;
            double margin = Math.Min(80, total * .15);
            double a = limitIn.HasValue ? f(limitIn.Value) : margin;
            double b = limitOut.HasValue ? f(limitOut.Value) : total - margin;
            bool conflict = limitIn.HasValue && limitOut.HasValue && (!(b - a > 5) || a <= 0 || b >= total);
            bool measured = limitIn.HasValue && limitOut.HasValue && !conflict;
            // Keep a provisional drawing when only one direction is known, without inventing a confirmed line.
            if (!(a > 0 && b < total && b - a > 5)) { a = margin; b = total - margin; }
            Consensus(seenIn, out int entries);
            Consensus(seenOut, out int exits);
            Result = new Geometry { entry = Mod(split.Value + a, length), span = b - a, slipIn = a, slipOut = total - b,
                limitEstimate = !measured, entries = Math.Min(RequiredPassages, entries), exits = Math.Min(RequiredPassages, exits),
                entryMeasured = limitIn.HasValue && !conflict, exitMeasured = limitOut.HasValue && !conflict,
                ready = measured, conflict = conflict };
        }

        bool AdjustedDisplay(Point p, bool onLane, bool inPits, double along, double raw, bool drawn, ref double display)
        {
            var g = DisplayResult;
            if (g == null || g == Result || split == null || join == null) return drawn;
            // Keep the original projection for cars already on the mapped pit line.
            if (drawn)
            {
                double offset = Mod(display - g.entry + g.slipIn, length) - g.slipIn;
                if (offset <= g.span + g.slipOut) return true;
                display = raw; return false;
            }
            if (entryAdjustment >= 0 && exitAdjustment <= 0) return false;
            // Do not assign a car on the main road to the pit path merely because of a longitudinal offset.
            if (!Finite(p.X) || !Finite(p.Y) || !Finite(p.Z) || p.X < displayMinX || p.X > displayMaxX || p.Z < displayMinZ || p.Z > displayMaxZ) return drawn;
            double distance = Nearest(displayLane, p, out along);
            if (distance > 144) return drawn;
            double projected = LapAt(along);
            double off = Mod(projected - g.entry + g.slipIn, length) - g.slipIn;
            if (off > g.span + g.slipOut) { display = raw; return false; }
            bool extendsEntry = entryAdjustment < 0 && off < 0;
            bool extendsExit = exitAdjustment > 0 && off > g.span;
            double roadDistance = Nearest(displayRoad, p, out _);
            bool nearerBranch = roadDistance > .25 && roadDistance > distance + .01;
            if (drawn || inPits || (extendsEntry || extendsExit) && nearerBranch)
            { display = projected; return true; }
            return false;
        }

        // A car on the pit line now: its distance along the lap from its real place on the line.
        public bool TryProject(double x, double y, double z, double raw, out double corrected, bool inPits = false)
        {
            corrected = raw;
            if (split == null || join == null || !Finite(raw)) return false;
            var p = new Point(x, y, z);
            bool onLane = Locate(p, out double along, out double distance) && (inPits || Separate(p, distance));
            bool drawn = onLane && along >= start && along <= end;
            if (drawn) corrected = LapAt(along);
            return Complete ? AdjustedDisplay(p, onLane, inPits, along, raw, drawn, ref corrected) : drawn;
        }

        public void ResetPassages() { if (prepared != null) prepared.ResetPassages(); last.Clear(); lastEntry.Clear(); lastExit.Clear(); }
        public void Retain(HashSet<int> seen)
        {
            if (last.Count == 0) return;
            foreach (var id in last.Keys.Where(id => !seen.Contains(id)).ToArray()) last.Remove(id);
        }

        // ----- DEV journal of the cars near the pit line (Documents\Endurance Manager\Stands-journal), to check the method
        // on a real circuit: first line = the map and the route, then one line per car and scoring update within 30 m.
        internal static string JournalFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Endurance Manager", "Stands-journal");
        System.Text.StringBuilder journal;
        string journalPath;
        long journalBytes;
        double journalFlush;
        JArray journalMap;
        void OpenJournal(JArray map)
        {
            if (track == null) return;
            try
            {
                Directory.CreateDirectory(JournalFolder);
                string name = new string(track.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());
                journalPath = Path.Combine(JournalFolder, name + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".jsonl");
                journalMap = map;
                journal = new System.Text.StringBuilder();
                journal.Append(new JObject { ["kind"] = "map", ["track"] = track, ["length"] = length, ["start"] = start, ["end"] = end, ["roadSplit"] = roadSplit, ["roadJoin"] = roadJoin, ["perimeter"] = perimeter, ["points"] = map }.ToString(Formatting.None)).Append('\n');
            }
            catch (Exception failure) { journal = null; Report.Error("PitSpatialRoute.Journal", failure); }
        }
        internal void FlushJournal()
        {
            if (journal == null || journal.Length == 0) return;
            string text = journal.ToString(); journal.Clear(); journalBytes += text.Length;
            lock (FileGate) File.AppendAllText(journalPath, text);
        }
        void Journal(double et, int id, Point p, double d, bool inPits, int pitState, double along, double laneDistance, bool onLane, double? display)
        {
            if (journalBytes > 20_000_000) return;
            string F(double v) => Math.Round(v, 2).ToString(CultureInfo.InvariantCulture);
            journal.Append("{\"t\":").Append(F(et)).Append(",\"id\":").Append(id).Append(",\"x\":").Append(F(p.X)).Append(",\"y\":").Append(F(p.Y)).Append(",\"z\":").Append(F(p.Z))
                .Append(",\"d\":").Append(F(d)).Append(",\"pits\":").Append(inPits ? 1 : 0).Append(",\"state\":").Append(pitState).Append(",\"along\":").Append(F(along))
                .Append(",\"lane\":").Append(F(Math.Sqrt(laneDistance))).Append(",\"road\":").Append(F(Math.Sqrt(Nearest(nearRoad, p, out _)))).Append(",\"on\":").Append(onLane ? 1 : 0)
                .Append(",\"split\":").Append(split.HasValue ? F(split.Value) : "null").Append(",\"join\":").Append(join.HasValue ? F(join.Value) : "null")
                .Append(",\"show\":").Append(display.HasValue ? F(display.Value) : "null").Append("}\n");
            if (journal.Length < 64_000 && et - journalFlush < 10 && et >= journalFlush) return;
            journalFlush = et;
            string text = journal.ToString(), path = journalPath; journal.Clear(); journalBytes += text.Length;
            ThreadPool.QueueUserWorkItem(_ => { try { lock (FileGate) File.AppendAllText(path, text); } catch (Exception failure) { Report.Error("PitSpatialRoute.Journal", failure); } });
        }

        // ----- The limiter lines kept for this circuit (Documents\Endurance Manager\Stands-collecte-v3.json) -----
        internal static string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Endurance Manager", "Stands-collecte-v3.json");
        static readonly object FileGate = new object();
        static readonly Dictionary<string, Dictionary<string, JObject>> Pending = new Dictionary<string, Dictionary<string, JObject>>();
        static string cachedPath;
        static JObject cachedProgress;
        // Called only under FileGate. Read once per process/path, not at every UI poll or scoring update.
        static JObject AllProgress(string path)
        {
            if (cachedProgress != null && cachedPath == path) return cachedProgress;
            JObject Read(string file)
            {
                try
                {
                    if (!File.Exists(file)) return null;
                    return SafeFile.ParseObject(File.ReadAllText(file));
                }
                catch { return null; }
            }
            cachedPath = path;
            return cachedProgress = Read(path) ?? Read(path + ".bak") ?? new JObject();
        }
        public static object Progress
        {
            get
            {
                lock (FileGate)
                {
                    var all = (JObject)AllProgress(FilePath).DeepClone();
                    if (Pending.TryGetValue(FilePath, out var updates)) foreach (var update in updates) all[update.Key] = update.Value.DeepClone();
                    var local = all.Properties().Select(p => p.Value as JObject).Where(p => p != null && p["format"]?.Value<int>() == 3).Select(p => new {
                        fingerprint = (string)p["fingerprint"], track = (string)p["track"], length = (double?)p["length"],
                        entries = (int?)(p["candidate"] as JObject)?["entries"] ?? 0, exits = (int?)(p["candidate"] as JObject)?["exits"] ?? 0,
                        entryMeasured = (bool?)(p["candidate"] as JObject)?["entryMeasured"] == true, exitMeasured = (bool?)(p["candidate"] as JObject)?["exitMeasured"] == true,
                        ready = (bool?)(p["candidate"] as JObject)?["ready"] == true, conflict = (bool?)(p["candidate"] as JObject)?["conflict"] == true,
                        validated = PitCatalog.Get((string)p["track"], (double?)p["length"] ?? 0) != null,
                        catalogOnly = false,
                        rawEntries = (p["entries"] as JArray)?.Count ?? 0, rawExits = (p["exits"] as JArray)?.Count ?? 0,
                        reviewed = ReviewMatches(p), reviewedAt = ReviewMatches(p) ? (string)p["review"]["at"] : null,
                        publications = ReviewMatches(p) ? p["review"]["publications"] : null,
                        entryAdjustment = Adjustment(p, "entry"), exitAdjustment = Adjustment(p, "exit"),
                        candidate = p["candidate"], at = (string)p["at"]
                    }).ToList();
                    var seenKeys = new HashSet<string>(local.Where(x => !string.IsNullOrWhiteSpace(x.track) && x.length.HasValue).Select(x => PitMemory.Key(x.track, x.length.Value)));
                    var seenFps = new HashSet<string>(local.Where(x => !string.IsNullOrWhiteSpace(x.fingerprint)).Select(x => x.fingerprint));
                    foreach (var g in PitCatalog.All())
                    {
                        if (seenKeys.Contains(PitMemory.Key(g.Track, g.Length)) || (!string.IsNullOrWhiteSpace(g.Revision) && seenFps.Contains(g.Revision))) continue;
                        local.Add(new {
                            fingerprint = g.Revision, track = g.Track, length = (double?)g.Length,
                            entries = RequiredPassages, exits = RequiredPassages,
                            entryMeasured = true, exitMeasured = true,
                            ready = true, conflict = false,
                            validated = true,
                            catalogOnly = true,
                            rawEntries = RequiredPassages, rawExits = RequiredPassages,
                            reviewed = true, reviewedAt = (string)null,
                            publications = (JToken)null,
                            entryAdjustment = 0, exitAdjustment = 0,
                            candidate = (JToken)null, at = (string)null
                        });
                    }
                    var layouts = local.OrderBy(p => p.track).ThenBy(p => p.length).ToArray();
                    return new { target = RequiredPassages, layouts };
                }
            }
        }
        // Local DEV approval is distinct from a distributed catalogue entry. The collector evidence is never
        // edited by approval; the exact four reviewed geometry values are retained with the record.
        static int Adjustment(JObject p, string direction)
        {
            var token = (p?["adjustments"] as JObject)?[direction];
            if (token?.Type != JTokenType.Integer) return 0;
            return int.TryParse(token.ToString(Formatting.None), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0;
        }
        static void ReadAdjustments(JObject p, out int entry, out int exit)
        { entry = Adjustment(p, "entry"); exit = Adjustment(p, "exit"); }
        static bool ValidAdjustment(double length, double span, double slipIn, double slipOut, int entry, int exit)
        {
            double a = slipIn - entry, b = slipOut + exit;
            // Only the existing catalogue geometry contract applies; no fixed offset limit.
            return Finite(a) && Finite(b) && a > 0 && b > 0 && span + a + b < length / 2;
        }
        static JObject ReviewGeometry(JObject p)
        {
            if (p == null || p["format"]?.Value<int>() != 3 || !(p["candidate"] is JObject c)) return null;
            if ((bool?)c["ready"] != true || (bool?)c["entryMeasured"] != true || (bool?)c["exitMeasured"] != true ||
                (bool?)c["conflict"] == true || (bool?)c["limitEstimate"] != false ||
                (int?)c["entries"] < RequiredPassages || (int?)c["exits"] < RequiredPassages) return null;
            foreach (var k in new[] { "entry", "span", "slipIn", "slipOut" })
                if (c[k] == null || (c[k].Type != JTokenType.Float && c[k].Type != JTokenType.Integer)) return null;
            foreach (var direction in new[] { "entries", "exits" })
            {
                if (!(p[direction] is JArray observations) || observations.Count > MaxObservations ||
                    observations.Any(v => (v.Type != JTokenType.Float && v.Type != JTokenType.Integer) || !Finite((double)v)) ||
                    !Consensus(observations.Select(v => (double)v).ToList(), out _).HasValue) return null;
            }
            string fingerprint = (string)p["fingerprint"], name = (string)p["track"];
            if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.Length > 200 ||
                fingerprint == null || !System.Text.RegularExpressions.Regex.IsMatch(fingerprint, "^v2:[0-9a-f]{64}$")) return null;
            var g = new PitCatalog.Geometry { Track = name, Length = (double?)p["length"] ?? 0, Revision = fingerprint,
                Entry = (double)c["entry"], Span = (double)c["span"], SlipIn = (double)c["slipIn"], SlipOut = (double)c["slipOut"], Validated = true };
            if (!PitCatalog.Valid(g) || g.Length > 50000) return null;
            ReadAdjustments(p, out int entryOffset, out int exitOffset);
            if (!ValidAdjustment(g.Length, g.Span, g.SlipIn, g.SlipOut, entryOffset, exitOffset)) return null;
            g.SlipIn -= entryOffset; g.SlipOut += exitOffset;
            return new JObject { ["track"] = g.Track, ["length"] = g.Length, ["revision"] = g.Revision, ["entry"] = g.Entry,
                ["span"] = g.Span, ["slipIn"] = g.SlipIn, ["slipOut"] = g.SlipOut, ["validated"] = true };
        }
        static bool ReviewMatches(JObject p)
        {
            if (!(p?["review"] is JObject review) || !(review["geometry"] is JObject geometry)) return false;
            var current = ReviewGeometry(p);
            return current != null && JToken.DeepEquals(current, geometry);
        }
        static bool PersistReview(JObject all, out string message)
        {
            string error = SafeFile.Save(FilePath, all);
            if (error != null) { message = "Écriture refusée : " + error; return false; }
            cachedPath = FilePath; cachedProgress = all;
            message = null; return true;
        }
        static JObject ReviewSnapshot(string fingerprint, string expectedAt, out JObject all, out string message)
        {
            all = null; message = null;
            if (string.IsNullOrEmpty(fingerprint) || string.IsNullOrEmpty(expectedAt)) { message = "Configuration non identifiée."; return null; }
            FlushPending(FilePath);
            if (Pending.ContainsKey(FilePath)) { message = "La sauvegarde des observations n'est pas terminée."; return null; }
            all = (JObject)AllProgress(FilePath).DeepClone();
            var p = all[fingerprint] as JObject;
            if (p == null || (string)p["fingerprint"] != fingerprint || (string)p["at"] != expectedAt)
            { message = "Le candidat a changé. Recharge les mesures et contrôle les repères."; return null; }
            if (PitCatalog.Get((string)p["track"], (double?)p["length"] ?? 0) != null)
            { message = "Configuration déjà publiée dans le catalogue commun."; return null; }
            return p;
        }
        internal static bool AdjustSlips(string fingerprint, string expectedAt, int entry, int exit, out string message)
            => AdjustSlips(fingerprint, expectedAt, entry, exit, out message, out _);
        internal static bool AdjustSlips(string fingerprint, string expectedAt, int entry, int exit, out string message, out string revision)
        {
            revision = null;
            lock (FileGate)
            {
                var p = ReviewSnapshot(fingerprint, expectedAt, out var all, out message);
                if (p == null) return false;
                if (ReviewGeometry(p) == null || !(p["candidate"] is JObject c))
                { message = "La collecte concordante 10/10 est requise."; return false; }
                if (!ValidAdjustment((double)p["length"], (double)c["span"], (double)c["slipIn"], (double)c["slipOut"], entry, exit))
                { message = "Géométrie incohérente : les bretelles doivent rester avant/après les bornes du limiteur et l’ensemble des stands doit couvrir moins d’un demi-tour."; return false; }
                ReadAdjustments(p, out int oldEntry, out int oldExit);
                if (entry == oldEntry && exit == oldExit) { revision = (string)p["at"]; message = "Aucun changement."; return true; }
                p["adjustments"] = new JObject { ["entry"] = entry, ["exit"] = exit };
                p.Remove("review"); // a different geometry needs a new visual confirmation
                p["at"] = DateTime.UtcNow.ToString("o");
                if (!PersistReview(all, out message)) return false;
                Interlocked.Increment(ref adjustmentVersion);
                revision = (string)p["at"];
                message = "Bretelles ajustées. Mesures et bornes limiteur inchangées.";
                return true;
            }
        }
        internal static bool Approve(string fingerprint, string expectedAt, out string message)
        {
            lock (FileGate)
            {
                var p = ReviewSnapshot(fingerprint, expectedAt, out var all, out message);
                if (p == null) return false;
                var geometry = ReviewGeometry(p);
                if (geometry == null) { message = "Les 10 passages concordants par sens et les quatre repères sont requis."; return false; }
                if (!ReviewMatches(p))
                {
                    p["review"] = new JObject { ["at"] = DateTime.UtcNow.ToString("o"), ["geometry"] = geometry };
                    if (!PersistReview(all, out message)) return false;
                }
                message = "Validé localement. Non publié dans le catalogue commun.";
                return true;
            }
        }
        internal static bool Reject(string fingerprint, string expectedAt, out string message)
        {
            lock (FileGate)
            {
                var p = ReviewSnapshot(fingerprint, expectedAt, out var all, out message);
                if (p == null) return false;
                if (!System.Text.RegularExpressions.Regex.IsMatch(fingerprint, "^v2:[0-9a-f]{64}$"))
                { message = "Empreinte invalide."; return false; }
                string archive = Path.Combine(Path.GetDirectoryName(FilePath), "Stands-rejets",
                    fingerprint.Replace(':', '-') + "-" + Guid.NewGuid().ToString("N") + ".json");
                string error = SafeFile.Save(archive, p);
                if (error != null) { message = "Sauvegarde du candidat refusée : " + error; return false; }
                all.Remove(fingerprint);
                if (!PersistReview(all, out message)) return false;
                Interlocked.Increment(ref resetEpoch);
                Interlocked.Increment(ref adjustmentVersion);
                message = "Candidat archivé. Collecte réouverte pour cette configuration uniquement.";
                return true;
            }
        }
        internal static bool RecordPublication(string fingerprint, JObject geometry, string origin, long revision, out string message)
        {
            lock(FileGate)
            {
                FlushPending(FilePath);
                if(Pending.ContainsKey(FilePath)){message="Sauvegarde locale en attente.";return false;}
                var all=(JObject)AllProgress(FilePath).DeepClone();
                var p=all[fingerprint] as JObject;
                if(!ReviewMatches(p)||!JToken.DeepEquals(p["review"]["geometry"],geometry))
                {message="La géométrie locale a changé pendant la publication.";return false;}
                var review=(JObject)p["review"];
                var receipts=review["publications"] as JObject ?? new JObject();
                receipts[origin]=new JObject {["revision"]=revision,["at"]=DateTime.UtcNow.ToString("o")};
                review["publications"]=receipts;
                return PersistReview(all,out message);
            }
        }
        // Has this validation already been received by that site (receipt kept by RecordPublication)?
        internal static bool Published(string fingerprint, string origin)
        {
            lock (FileGate)
            {
                var p = AllProgress(FilePath)[fingerprint ?? ""] as JObject;
                return ReviewMatches(p) && p["review"]["publications"]?[origin] is JObject;
            }
        }
        // Circuits waiting for Nathan (Collecte menu badge, 29/12/2026): to check on the mur, or validated and not yet in production.
        internal static int Todo(string productionOrigin)
        {
            lock (FileGate)
            {
                int n = 0;
                foreach (var row in AllProgress(FilePath).Properties())
                {
                    if (!(row.Value is JObject p) || p["format"]?.Value<int>() != 3) continue;
                    if (PitCatalog.Get((string)p["track"], (double?)p["length"] ?? 0) != null) continue;
                    if (ReviewMatches(p)) { if (!(p["review"]["publications"]?[productionOrigin] is JObject)) n++; }
                    else if ((bool?)(p["candidate"] as JObject)?["ready"] == true || (bool?)(p["candidate"] as JObject)?["conflict"] == true) n++;
                }
                return n;
            }
        }
        internal static JArray ReviewedGeometries(string fingerprint = null)
        {
            lock (FileGate)
            {
                return new JArray(AllProgress(FilePath).Properties()
                    .Where(x => fingerprint == null || x.Name == fingerprint)
                    .Select(x => x.Value as JObject).Where(p => p != null && ReviewMatches(p) &&
                        PitCatalog.Get((string)p["track"], (double?)p["length"] ?? 0) == null)
                    .Select(p => p["review"]["geometry"].DeepClone()));
            }
        }
        void LoadLimits()
        {
            try
            {
                lock (FileGate)
                {
                    JObject kept = null;
                    if (Pending.TryGetValue(FilePath, out var updates)) updates.TryGetValue(key, out kept);
                    if (kept == null) kept = AllProgress(FilePath)[key] as JObject;
                    if (kept == null || kept["format"]?.Value<int>() != 3 || kept["fingerprint"]?.Value<string>() != key) return;
                    void Read(string name, List<double> into)
                    {
                        if (!(kept[name] is JArray values)) return;
                        foreach (var value in values.Take(MaxObservations))
                            if ((value.Type == JTokenType.Float || value.Type == JTokenType.Integer) && Finite((double)value) && (double)value > start && (double)value < end) into.Add((double)value);
                    }
                    Read("entries", seenIn); Read("exits", seenOut);
                    limitIn = Consensus(seenIn, out _); limitOut = Consensus(seenOut, out _);
                    double? a = kept["split"]?.Value<double?>(), b = kept["join"]?.Value<double?>();
                    if (a.HasValue && b.HasValue && Finite(a.Value) && Finite(b.Value) && a.Value >= 0 && a.Value < length && b.Value >= 0 && b.Value < length
                        && kept["forward"]?.Type == JTokenType.Boolean)
                    {
                        double span = Mod(b.Value - a.Value, length);
                        if (span > 30 && span < length / 2 && span / (end - start) > .5 && span / (end - start) < 2)
                        { split = a; join = b; laneForward = (bool)kept["forward"]; Refresh(); }
                    }
                }
            }
            catch (Exception failure) { Report.Error("PitSpatialRoute.LoadLimits", failure); }
        }
        void SaveLimits()
        {
            if (track == null || key == null) return;
            var snapshot = new JObject { ["format"] = 3, ["fingerprint"] = key, ["track"] = track, ["length"] = length,
                ["entries"] = JArray.FromObject(seenIn), ["exits"] = JArray.FromObject(seenOut), ["split"] = split, ["join"] = join,
                ["forward"] = laneForward, ["candidate"] = Result == null ? JValue.CreateNull() : JToken.FromObject(Result),
                ["at"] = DateTime.UtcNow.ToString("o") };
            string path = FilePath;
            lock (FileGate)
            {
                if (epoch != Volatile.Read(ref resetEpoch)) return; // a rejected route must not restore its archived evidence
                if (!Pending.TryGetValue(path, out var updates)) Pending[path] = updates = new Dictionary<string, JObject>();
                var previous = updates.TryGetValue(key, out var queued) ? queued : AllProgress(path)[key] as JObject;
                if (previous?["adjustments"] is JObject adjustments)
                    snapshot["adjustments"] = adjustments.DeepClone();
                if (previous?["review"] is JObject review)
                {
                    snapshot["review"] = review.DeepClone();
                    if (!ReviewMatches(snapshot)) snapshot.Remove("review");
                }
                updates[key] = snapshot;
            }
            ThreadPool.QueueUserWorkItem(_ => FlushPending(path));
        }
        internal static void FlushProgress() => FlushPending(FilePath);
        static void FlushPending(string path)
        {
            try
            {
                lock (FileGate)
                {
                    if (!Pending.TryGetValue(path, out var updates) || updates.Count == 0) return;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    var all = (JObject)AllProgress(path).DeepClone();
                    foreach (var update in updates) all[update.Key] = update.Value.DeepClone();
                    string temp = path + ".tmp";
                    File.WriteAllText(temp, all.ToString(Formatting.Indented));
                    if (File.Exists(path)) File.Replace(temp, path, path + ".bak"); else File.Move(temp, path);
                    cachedPath = path; cachedProgress = all;
                    Pending.Remove(path);
                }
            }
            catch (Exception failure) { Report.Error("PitSpatialRoute.SaveLimits", failure); }
        }
    }
}