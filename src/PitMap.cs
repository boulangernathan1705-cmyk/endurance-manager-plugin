// Voie des stands du mur pilote, d'après la carte de LMU (DEV, 08/12/2026, docs/stands-carte-lmu.md).
// LMU donne le tracé de la piste (type 0) et celui de la voie des stands (type 1) dans /rest/watch/trackmap.
// 1. Bretelles : là où la voie s'écarte de la piste de plus de 8 m, puis la rejoint. Calculées sur la carte.
// 2. Leur distance au tour : les voitures en piste autour de ces deux points (x/z et distance LMU) recalent la carte
//    sur la distance du jeu, sans attendre de passage aux stands.
// 3. Une voiture dans la voie est placée par sa position x/z projetée sur la voie, pas par la distance LMU.
// 4. Seules les lignes du limiteur sont apprises : l'endroit où LMU fait passer une voiture « aux stands » et l'en
//    fait sortir, deux passages concordants de n'importe quelle voiture (IA comprises), gardés pour ce circuit.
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
        sealed class Last { public double Et; public bool Pits; public Point Point; public double Along; public bool OnLane; }

        public const string MapUrl = "http://localhost:6397/rest/watch/trackmap";
        // Corridor that defines a slip (the pit line more than 8 m from the track), calibration window around each slip,
        // agreement of two limiter observations.
        internal const double Corridor = 8, Fork = 2.5, Window = 150, Agree = 8;
        internal const int CalibrationSamples = 8;
        static readonly HttpClient Client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };

        readonly object loadGate = new object();
        readonly string track;
        readonly double length;
        readonly int session;
        public bool Matches(string name, double metres, int code) => track == name && length == metres && session == code;
        volatile PitSpatialRoute prepared;
        int attempts;
        bool loading;
        DateTime retry;
        // Why the last map was refused (shown on the mur), thread-local to the loader.
        [ThreadStatic] static string Why;
        volatile string refusal;
        public string Refusal { get { var p = prepared; return p == null ? refusal : p.Result == null ? p.Waiting : null; } }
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
        Segment[] road, lane, nearRoad;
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
        public Geometry Result { get; private set; }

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
                key = track + "|" + Math.Round(length, 1).ToString("F1", CultureInfo.InvariantCulture),
                road = calibration, lane = local, nearRoad = near, perimeter = perimeter, scale = length / perimeter, start = start, end = end, roadSplit = roadSplit, roadJoin = roadJoin,
                minX = minX, maxX = maxX, minZ = minZ, maxZ = maxZ,
                calMinX = calibration.Min(s => Math.Min(s.A.X, s.B.X)) - 10, calMaxX = calibration.Max(s => Math.Max(s.A.X, s.B.X)) + 10,
                calMinZ = calibration.Min(s => Math.Min(s.A.Z, s.B.Z)) - 10, calMaxZ = calibration.Max(s => Math.Max(s.A.Z, s.B.Z)) + 10
            };
            if (track != null) { route.LoadLimits(); route.OpenJournal(map); }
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
                || (pitState == 2 || pitState == 4 || before?.OnLane == true && Finite(before.Et) && et - before.Et <= 2) && Nearest(nearRoad, p, out _) > laneDistance);
            if ((split == null || join == null) && !inPits && !onLane) Calibrate(p, d);
            last[id] = new Last { Et = et, Pits = inPits, Point = p, Along = along, OnLane = onLane };
            bool drawn = onLane && split != null && join != null && along >= start && along <= end;
            if (drawn) display = LapAt(along);
            if (journal != null && laneDistance <= 900) Journal(et, id, p, d, inPits, pitState, along, laneDistance, onLane, drawn ? display : (double?)null);
            if (before == null || before.Pits == inPits) return drawn;
            // A real crossing: same car a moment later, a short continuous move, on the pit line both times. A car sent
            // back to the garage by LMU (AI in practice) jumps and is never a limiter line.
            double dt = et - before.Et;
            if (!(dt > 0 && dt <= .5) || Dist(before.Point, p) > 100 * dt + 8 || !onLane || !before.OnLane) return drawn;
            double at = (before.Along + along) / 2;
            if (at < start || at > end) return drawn;
            if (inPits && limitIn == null) limitIn = Confirm(seenIn, at);
            else if (!inPits && limitOut == null) limitOut = Confirm(seenOut, at);
            else return drawn;
            if (limitIn.HasValue && limitOut.HasValue && (Fraction(limitOut.Value) - Fraction(limitIn.Value)) * (end - start) < 5) { limitIn = limitOut = null; seenIn.Clear(); seenOut.Clear(); }
            if (limitIn.HasValue && limitOut.HasValue) SaveLimits();
            Refresh();
            return drawn;
        }
        static double? Confirm(List<double> seen, double at)
        {
            var match = seen.FirstOrDefault(s => Math.Abs(s - at) <= Agree);
            if (seen.Any(s => Math.Abs(s - at) <= Agree)) return Math.Round((match + at) / 2, 1);
            seen.Add(at); if (seen.Count > 20) seen.RemoveAt(0);
            return null;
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
        }

        void Refresh()
        {
            if (split == null || join == null) return;
            double total = Mod(join.Value - split.Value, length);
            double f(double along) => Fraction(along) * total;
            bool measured = limitIn.HasValue && limitOut.HasValue;
            double margin = Math.Min(80, total * .15);
            double a = measured ? f(limitIn.Value) : margin, b = measured ? f(limitOut.Value) : total - margin;
            Result = new Geometry { entry = Mod(split.Value + a, length), span = b - a, slipIn = Math.Max(1, a), slipOut = Math.Max(1, total - b), limitEstimate = !measured };
        }

        // A car on the pit line now: its distance along the lap from its real place on the line.
        public bool TryProject(double x, double y, double z, double raw, out double corrected, bool inPits = false)
        {
            corrected = raw;
            if (split == null || join == null || !Finite(raw)) return false;
            var p = new Point(x, y, z);
            if (!Locate(p, out double along, out double distance) || along < start || along > end || !(inPits || Separate(p, distance))) return false;
            corrected = LapAt(along);
            return true;
        }

        public void ResetPassages() { prepared?.last.Clear(); last.Clear(); }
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

        // ----- The limiter lines kept for this circuit (Documents\Endurance Manager\Stands-limiteur.json) -----
        internal static string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Endurance Manager", "Stands-limiteur.json");
        static readonly object FileGate = new object();
        void LoadLimits()
        {
            try
            {
                lock (FileGate)
                {
                    if (!File.Exists(FilePath)) return;
                    var all = JObject.Parse(File.ReadAllText(FilePath));
                    if (all[key] is JObject kept && kept["start"]?.Value<double>() is double s && Math.Abs(s - start) < 1 && kept["end"]?.Value<double>() is double e && Math.Abs(e - end) < 1)
                    { limitIn = kept["in"]?.Value<double>(); limitOut = kept["out"]?.Value<double>(); }
                }
            }
            catch (Exception failure) { Report.Error("PitSpatialRoute.LoadLimits", failure); }
        }
        void SaveLimits()
        {
            if (track == null || key == null) return;
            try
            {
                lock (FileGate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    var all = File.Exists(FilePath) ? JObject.Parse(File.ReadAllText(FilePath)) : new JObject();
                    // The map's own slips are kept with the lines: a changed circuit (same name and length) is relearnt.
                    all[key] = new JObject { ["in"] = limitIn, ["out"] = limitOut, ["start"] = Math.Round(start, 1), ["end"] = Math.Round(end, 1), ["at"] = DateTime.UtcNow.ToString("o") };
                    string temp = FilePath + ".tmp";
                    File.WriteAllText(temp, all.ToString(Formatting.Indented));
                    if (File.Exists(FilePath)) File.Replace(temp, FilePath, null); else File.Move(temp, FilePath);
                }
            }
            catch (Exception failure) { Report.Error("PitSpatialRoute.SaveLimits", failure); }
        }
    }
}
