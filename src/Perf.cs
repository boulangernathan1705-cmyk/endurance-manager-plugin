// Mesure avancée (0.3.0, Diagnostic › Mesure avancée) : ce que fait le plugin sur le PC du pilote, dans SimHub et LMU
// réels (la famille « SimHub réel » du benchmark, tests/Benchmark/README.md et docs/benchmark-0.3.0.md).
//
// Coupée par défaut. Coupée, chaque point de mesure coûte une lecture de booléen ; aucun minuteur, aucun fichier, aucune
// requête. Allumée :
//  - les durées vont dans des histogrammes fixes (classes géométriques, mémoire bornée, aucune liste qui grandit) ;
//  - un minuteur d'une seconde compte le temps passé dans chaque état (jeu, fenêtre de SimHub, partage) ; toutes les
//    5 s il lit le processus (CPU, mémoire, fils, poignées, GC) ; toutes les 10 s les processus WebView2 de SimHub, le
//    CPU du fil de lecture et la taille des files ;
//  - « Arrêter » fige tout dans un seul instantané (horloge monotone) : la page, le JSON et le CSV le montrent tel quel,
//    tout de suite ou dix minutes après (29/11/2026 : la première mesure PC continuait d'avancer après l'arrêt).
// Le temps passé dans une méthode n'est pas du CPU : une attente (fil de SimHub, disque, réseau) y compte. Seul le CPU du
// fil de lecture (lu dans Windows) est une consommation propre du plugin.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public static class Perf
    {
        // ── Histogramme ─────────────────────────────────────────────────────────────────────────────────────────────
        // Classes géométriques de 1 µs à 60 s, chacune 4 % plus large que la précédente (≈ 450 classes, 3,6 Ko par
        // partie) : erreur au plus ±2 % sur un centile, aussi bien à 5 µs, 0,5 ms qu'à 500 ms. En dessous de 1 µs : la
        // première classe ; au-delà de 60 s : la dernière. Minimum et maximum exacts gardés à part, et chaque centile est
        // ramené entre eux (jamais un P99 au-dessus du maximum mesuré).
        const double Floor = 0.001, Ratio = 1.04, Ceiling = 60000;
        static readonly double LogRatio = Math.Log(Ratio);
        internal static readonly int Buckets = (int)Math.Ceiling(Math.Log(Ceiling / Floor) / LogRatio) + 2;

        internal static int Bucket(double value)
        {
            if (!(value >= Floor)) return 0;
            int k = 1 + (int)(Math.Log(value / Floor) / LogRatio);
            return k >= Buckets ? Buckets - 1 : k;
        }
        internal static double Middle(int k) => k <= 0 ? Floor : Floor * Math.Pow(Ratio, k - 0.5);

        public sealed class Part
        {
            public readonly string Name;
            readonly long[] counts = new long[Buckets];
            long n;
            double total, max, min = double.MaxValue;
            public Part(string name) { Name = name; }

            public void Add(double value)
            {
                lock (counts)
                {
                    counts[Bucket(value)]++;
                    n++; total += value;
                    if (value > max) max = value;
                    if (value < min) min = value;
                }
            }

            public long Count { get { lock (counts) return n; } }

            public Stats Summary()
            {
                lock (counts)
                    return new Stats { name = Name, count = n, avg = n == 0 ? 0 : R(total / n), min = n == 0 ? 0 : R(min), p50 = Pct(0.50), p90 = Pct(0.90), p95 = Pct(0.95), p99 = Pct(0.99), max = R(max), total = Math.Round(total, 1) };
            }

            double Pct(double q)
            {
                if (n == 0) return 0;
                long want = Math.Max(1, (long)Math.Ceiling(q * n)), seen = 0;
                for (int k = 0; k < Buckets; k++)
                {
                    seen += counts[k];
                    if (seen >= want) return k == Buckets - 1 ? R(max) : R(Math.Min(max, Math.Max(min, Middle(k))));
                }
                return R(max);
            }
        }

        // 4 significant digits: 0.01234 ms stays readable, 152.3 ms too.
        internal static double R(double v) => v == 0 || double.IsNaN(v) || double.IsInfinity(v) ? 0 : Math.Round(v, Math.Max(0, Math.Min(6, 3 - (int)Math.Floor(Math.Log10(Math.Abs(v))))));

        public sealed class Stats { public string name; public long count; public double avg, min, p50, p90, p95, p99, max, total; }

        // First, last, smallest, average, largest of a value read now and then (memory, threads, queues).
        sealed class Agg
        {
            public double First, Last, Min = double.MaxValue, Max, Sum;
            public long N;
            public void Add(double v) { if (N == 0) First = v; N++; Sum += v; Last = v; if (v > Max) Max = v; if (v < Min) Min = v; }
            public object Out(int digits = 1) => N == 0 ? null : (object)new { first = Math.Round(First, digits), last = Math.Round(Last, digits), min = Math.Round(Min, digits), avg = Math.Round(Sum / N, digits), max = Math.Round(Max, digits) };
        }

        // ── État ────────────────────────────────────────────────────────────────────────────────────────────────────
        static volatile bool on;
        static readonly object gate = new object();
        static readonly Dictionary<string, Part> parts = new Dictionary<string, Part>();
        static readonly Dictionary<string, long[]> counters = new Dictionary<string, long[]>();
        static readonly Dictionary<string, long[]> maxima = new Dictionary<string, long[]>();
        // Registered once by the plugin (they stay between measures): sizes, states, context.
        static readonly Dictionary<string, Func<long>> gauges = new Dictionary<string, Func<long>>();
        static readonly Dictionary<string, Func<string>> trackers = new Dictionary<string, Func<string>>();
        static Func<Dictionary<string, string>> context;
        static readonly Dictionary<int, string> threads = new Dictionary<int, string>();

        // One measure (null when none): everything Start resets.
        sealed class Run
        {
            public string Scenario;
            public DateTime StartedAt, StoppedAt;
            public long StartTs, StopTs;
            public TimeSpan CpuStart, CpuNow, CpuLast;
            public long CpuLastTs;
            public int Gen0, Gen1, Gen2, Gen0End, Gen1End, Gen2End;
            public readonly Part Cpu = new Part("cpu");
            public readonly Agg Private = new Agg(), WorkingSet = new Agg(), Managed = new Agg(), Threads = new Agg(), Handles = new Agg();
            public readonly Agg WebCpu = new Agg(), WebMemory = new Agg(), WebCount = new Agg();
            public readonly Dictionary<int, TimeSpan> WebLast = new Dictionary<int, TimeSpan>();
            public long WebLastTs;
            public readonly Dictionary<string, Gauge> Gauges = new Dictionary<string, Gauge>();
            public readonly Dictionary<string, Dictionary<string, double>> States = new Dictionary<string, Dictionary<string, double>>();
            public readonly Dictionary<string, string> Current = new Dictionary<string, string>();
            public long StateTs;
            public readonly Dictionary<string, TimeSpan> ThreadCpu = new Dictionary<string, TimeSpan>(), ThreadCpuStart = new Dictionary<string, TimeSpan>();
            public readonly Queue<object[]> Minutes = new Queue<object[]>();
            public readonly List<object> Events = new List<object>();
            public Dictionary<string, string> ContextStart, ContextLast;
            public int Ticks;
            public double MeasureNs;
            public long LastMain, LastAny, MainGaps, AnyGaps, MainLate, MainStalls, AnyLate;
            public double MainSeconds, AnySeconds;
        }

        sealed class Gauge { public long Last, Max, Sum, N; }

        static Run run;
        // SimHub's window seen reduced at the last second (the « fenêtre SimHub » state), for the screen's requests.
        static volatile bool windowReduced;
        static Timer sampler;
        static object frozen, frozenFull;

        public static bool On => on;
        public static DateTime? StartedAt => run?.StartedAt;

        // ── Démarrer, arrêter, remettre à zéro ──────────────────────────────────────────────────────────────────────
        public static void Start(string scenario = null)
        {
            lock (gate)
            {
                on = false;
                sampler?.Dispose(); sampler = null;
                lock (parts) parts.Clear();
                lock (counters) { counters.Clear(); maxima.Clear(); }
                lock (threads) threads.Clear();
                frozen = frozenFull = null;
                var r = new Run { Scenario = string.IsNullOrWhiteSpace(scenario) ? null : scenario.Trim().Substring(0, Math.Min(60, scenario.Trim().Length)), StartedAt = DateTime.Now, StartTs = Stopwatch.GetTimestamp() };
                try { using (var me = Process.GetCurrentProcess()) r.CpuStart = r.CpuNow = r.CpuLast = me.TotalProcessorTime; } catch { }
                r.CpuLastTs = r.StateTs = r.WebLastTs = r.StartTs;
                r.Gen0 = GC.CollectionCount(0); r.Gen1 = GC.CollectionCount(1); r.Gen2 = GC.CollectionCount(2);
                r.MeasureNs = Calibrate();
                r.ContextStart = r.ContextLast = ReadContext();
                run = r;
                on = true;
                Sample(r, first: true);
                sampler = new Timer(_ => Tick(), null, 1000, 1000);
            }
        }

        // Everything is frozen now, in one snapshot: the page, the JSON and the CSV show the same figures afterwards.
        public static void Stop()
        {
            lock (gate)
            {
                if (!on || run == null) return;
                sampler?.Dispose(); sampler = null;
                Sample(run, final: true);
                run.Gen0End = GC.CollectionCount(0); run.Gen1End = GC.CollectionCount(1); run.Gen2End = GC.CollectionCount(2);
                on = false;
                run.StopTs = Stopwatch.GetTimestamp();
                run.StoppedAt = DateTime.Now;
                frozen = Build(run, false);
                frozenFull = Build(run, true);
            }
        }

        // No measure at all (the page shows « Lancer la mesure » again).
        public static void Reset()
        {
            lock (gate)
            {
                on = false;
                sampler?.Dispose(); sampler = null;
                run = null; frozen = frozenFull = null;
                lock (parts) parts.Clear();
                lock (counters) { counters.Clear(); maxima.Clear(); }
            }
        }

        // The cost of one Begin/End pair on this PC, measured at Start on a part of its own (not in the results).
        static double Calibrate()
        {
            var scratch = new Part("étalonnage");
            const int loops = 2000;
            long t0 = Stopwatch.GetTimestamp();
            for (int i = 0; i < loops; i++) { long b = Stopwatch.GetTimestamp(); scratch.Add((Stopwatch.GetTimestamp() - b) * 1000.0 / Stopwatch.Frequency); }
            return (Stopwatch.GetTimestamp() - t0) * 1e9 / Stopwatch.Frequency / loops;
        }

        // ── Points de mesure ────────────────────────────────────────────────────────────────────────────────────────
        public static long Begin() => on ? Stopwatch.GetTimestamp() : 0;
        public static void End(string name, long begin)
        {
            if (!on || begin == 0) return;
            Add(name, (Stopwatch.GetTimestamp() - begin) * 1000.0 / Stopwatch.Frequency);
        }

        public static void Add(string name, double ms)
        {
            if (!on) return;
            Part p;
            lock (parts) { if (!parts.TryGetValue(name, out p)) parts[name] = p = new Part(name); }
            p.Add(ms);
        }

        // One main reading of the game (Plugin.ReadGame, 10 Hz expected on track): its time and, on track, the gap since
        // the previous one. watched: a page watches the car, so two extra readings come in between (30 Hz expected).
        public static void Loop(bool driving, long begin, bool watched = false)
        {
            if (!on || begin == 0) return;
            var r = run;
            if (r == null) return;
            long now = Stopwatch.GetTimestamp();
            Add(driving ? "0 lecture complète (en piste)" : "0 lecture complète (hors piste)", (now - begin) * 1000.0 / Stopwatch.Frequency);
            Count(driving ? "Lecture · lectures principales en piste" : "Lecture · lectures principales hors piste");
            if (!driving) { r.LastMain = r.LastAny = 0; return; }
            double gap = Gap(ref r.LastMain, now);
            if (gap > 0)
            {
                Add("0 intervalle entre deux lectures principales (en piste, 100 ms attendus)", gap);
                if (gap < 1000) { r.MainGaps++; r.MainSeconds += gap / 1000; if (gap > 200) r.MainLate++; }
                else r.MainStalls++;
            }
            AnyRead(r, now, watched);
        }

        // One extra reading for the wall's curves (a page watches the car).
        public static void Extra()
        {
            if (!on) return;
            var r = run;
            if (r == null) return;
            Count("Lecture · lectures rapides (mur regardé)");
            AnyRead(r, Stopwatch.GetTimestamp(), true);
        }

        static void AnyRead(Run r, long now, bool watched)
        {
            if (!watched) { r.LastAny = 0; return; }
            double gap = Gap(ref r.LastAny, now);
            if (gap <= 0) return;
            Add("0 intervalle entre deux lectures (mur regardé, 33 ms attendus)", gap);
            if (gap < 1000) { r.AnyGaps++; r.AnySeconds += gap / 1000; if (gap > 100) r.AnyLate++; }
        }

        static double Gap(ref long last, long now)
        {
            long previous = last;
            last = now;
            return previous == 0 ? 0 : (now - previous) * 1000.0 / Stopwatch.Frequency;
        }

        public static void Count(string name, long n = 1)
        {
            if (!on) return;
            long[] c;
            lock (counters) { if (!counters.TryGetValue(name, out c)) counters[name] = c = new long[1]; }
            Interlocked.Add(ref c[0], n);
        }

        // The largest value seen (a message's size, a queue's length).
        public static void Max(string name, long value)
        {
            if (!on) return;
            long[] c;
            lock (counters) { if (!maxima.TryGetValue(name, out c)) maxima[name] = c = new long[1]; }
            long seen;
            while (value > (seen = Interlocked.Read(ref c[0])) && Interlocked.CompareExchange(ref c[0], value, seen) != seen) { }
        }

        // ── API locale de LMU ───────────────────────────────────────────────────────────────────────────────────────
        // A request to LMU's API (Tape.Get, the pit menu's writes): counted in all and by path (without its query), with
        // its time, its answer's size, and whether it failed or timed out.
        public static void Lmu(string url, double ms, long received, bool ok, bool timeout)
        {
            if (!on || url == null) return;
            string path = LmuPath(url);
            Count("API LMU : requêtes");
            Count("API LMU · " + path);
            if (!ok) Count(timeout ? "API LMU : délais dépassés" : "API LMU : échecs");
            if (received > 0) Count("API LMU : octets reçus", received);
            Add("13 API LMU · temps de réponse", ms);
        }

        // A write without timing (kept for the pit menu's loads).
        public static void Api(string url) => Lmu(url, 0, 0, true, false);

        internal static string LmuPath(string url)
        {
            int at = url.IndexOf("/rest/", StringComparison.Ordinal);
            string path = at >= 0 ? url.Substring(at + 6) : url;
            int q = path.IndexOf('?');
            return q >= 0 ? path.Substring(0, q) : path;
        }

        // ── Site ────────────────────────────────────────────────────────────────────────────────────────────────────
        // The site's requests: wraps the HttpClient's handler (LinkCheck, Sync, Report, Update, Practice, LiveShare). It
        // only counts: no request is added, none is changed, the answer is not read twice. Bytes received: the size the
        // site announces (Content-Length); an answer without it is counted apart, never guessed.
        public sealed class SiteHandler : DelegatingHandler
        {
            public SiteHandler(HttpMessageHandler inner) : base(inner ?? new HttpClientHandler { AllowAutoRedirect = false }) { }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
            {
                // LMU's local API goes through the same client in LiveShare: counted by Tape.Get, not here.
                if (!on || request.RequestUri == null || request.RequestUri.IsLoopback) return await base.SendAsync(request, cancel).ConfigureAwait(false);
                string kind = SiteKind(request.RequestUri);
                long begin = Stopwatch.GetTimestamp();
                long sent = request.Content?.Headers.ContentLength ?? 0;
                try
                {
                    var response = await base.SendAsync(request, cancel).ConfigureAwait(false);
                    Site(kind, Since(begin), sent, response.Content?.Headers.ContentLength, response.IsSuccessStatusCode, false);
                    return response;
                }
                catch (Exception e)
                {
                    Site(kind, Since(begin), sent, null, false, e is TaskCanceledException || e is OperationCanceledException);
                    throw;
                }
            }
        }

        static double Since(long begin) => (Stopwatch.GetTimestamp() - begin) * 1000.0 / Stopwatch.Frequency;

        internal static string SiteKind(Uri uri)
        {
            string path = uri?.AbsolutePath ?? "";
            if (path.EndsWith("/plugin/status", StringComparison.Ordinal)) return "vérification de liaison";
            if (path.EndsWith("/plugin/live/pass", StringComparison.Ordinal)) return "laissez-passer du relais";
            if (path.EndsWith("/plugin/session", StringComparison.Ordinal)) return "séance Mémo envoyée";
            if (path.EndsWith("/plugin/report", StringComparison.Ordinal)) return "rapport envoyé";
            if (path.EndsWith("/plugin/sheet", StringComparison.Ordinal)) return "fiche de l'équipe";
            if (path.Contains("/downloads/simhub/")) return "mise à jour";
            return "autre";
        }

        static void Site(string kind, double ms, long sent, long? received, bool ok, bool timeout)
        {
            Count("Site : requêtes");
            Count("Site · " + kind);
            if (!ok) Count(timeout ? "Site : délais dépassés" : "Site : erreurs");
            if (sent > 0) Count("Site : octets envoyés", sent);
            if (received is long got) Count("Site : octets reçus (annoncés)", got);
            else if (ok) Count("Site : réponses sans taille annoncée");
            Add("14 site · temps de réponse", ms);
        }

        // ── Écran du plugin ─────────────────────────────────────────────────────────────────────────────────────────
        // The kind of /etat reading: the page open (p=, sent by the page for the measure only) and what it asked.
        public static string ScreenKind(string query)
        {
            query = query ?? "";
            string page = Query(query, "p") ?? "?";
            string ask = query.Contains("rows=1") ? "bb=1 avec la liste" : query.Contains("bb=1") ? "bb=1" : "léger";
            if (query.Contains("dash=1")) ask += " + dash=1";
            if (query.Contains("deck=1")) ask += " + deck=1";
            if (query.Contains("deckdiag=1")) ask += " + diagnostic détaillé";
            return page + " · " + ask;
        }

        static string Query(string query, string key)
        {
            foreach (var pair in query.Split('&'))
            {
                int eq = pair.IndexOf('=');
                if (eq > 0 && pair.Substring(0, eq) == key) { try { return Uri.UnescapeDataString(pair.Substring(eq + 1)); } catch { return null; } }
            }
            return null;
        }

        // What the page says of itself while the measure runs (ui=): renderings of the page since its last reading
        // (milliseconds each, at most 20) and whether the page was hidden (document.hidden) when it asked.
        public static void Ui(string query)
        {
            if (!on) return;
            string ui = Query(query ?? "", "ui");
            if (ui == null) return;
            foreach (var item in ui.Split(','))
            {
                int colon = item.IndexOf(':');
                if (colon <= 0) continue;
                string key = item.Substring(0, colon), value = item.Substring(colon + 1);
                if (key == "r")
                    foreach (var one in value.Split(';').Take(20))
                        if (double.TryParse(one, NumberStyles.Float, CultureInfo.InvariantCulture, out double ms) && ms >= 0 && ms < 60000) { Add("11 page · rendu (calcul de la page)", ms); Count("Écran · rendus de la page"); }
                if (key == "f")
                    foreach (var one in value.Split(';').Take(20))
                        if (double.TryParse(one, NumberStyles.Float, CultureInfo.InvariantCulture, out double ms) && ms >= 0 && ms < 60000) Add("11 page · de la reconstruction à l'image suivante (WebView2)", ms);
                if (key == "b" && long.TryParse(value, out long rebuilt) && rebuilt > 0 && rebuilt < 1000) Count("Écran · reconstructions de la page (DOM)", rebuilt);
                if (key == "h" && value == "1") Count("Écran · /etat demandés page masquée (document.hidden)");
            }
            if (windowReduced) Count("Écran · /etat demandés fenêtre SimHub réduite");
        }

        // ── Échantillonnage ─────────────────────────────────────────────────────────────────────────────────────────
        // A size read every 10 s (queues): last, average, largest.
        public static void Watch(string name, Func<long> read) { lock (gate) gauges[name] = read; }
        // A state read every second (the game, SimHub's window, the sharing): the time spent in each value.
        public static void Track(string name, Func<string> read) { lock (gate) trackers[name] = read; }
        // Version, car, track, session, modules: kept at Start and at Stop, each change noted with its time.
        public static void Context(Func<Dictionary<string, string>> read) { lock (gate) context = read; }

        public static void NameThread(string name)
        {
            if (!on) return;
            int id = NativeThreadId();
            if (id == 0) return;
            lock (threads) { if (threads.TryGetValue(id, out var known) && known == name) return; threads[id] = name; }
        }

#pragma warning disable 618
        static int NativeThreadId() { try { return AppDomain.GetCurrentThreadId(); } catch { return 0; } }
#pragma warning restore 618

        static Dictionary<string, string> ReadContext()
        {
            try
            {
                var read = context?.Invoke();
                return read == null ? new Dictionary<string, string>() : read.Where(p => p.Value != null).ToDictionary(p => p.Key, p => Report.Clean(p.Value));
            }
            catch { return new Dictionary<string, string>(); }
        }

        static void Tick()
        {
            lock (gate)
            {
                var r = run;
                if (!on || r == null) return;
                long begin = Stopwatch.GetTimestamp();
                try { Sample(r); } catch { }
                Add("12 mesure · échantillonnage", Since(begin));
            }
        }

        // Every second: the states. Every 5 s: SimHub's process, the context. Every 10 s: WebView2, the reading thread,
        // the queues. Every minute: one point of the trend (24 h at most).
        static void Sample(Run r, bool first = false, bool final = false)
        {
            long now = Stopwatch.GetTimestamp();
            double elapsed = (now - r.StateTs) / (double)Stopwatch.Frequency;
            r.StateTs = now;
            if (!first) r.Ticks++;
            foreach (var t in trackers)
            {
                string value;
                try { value = t.Value() ?? "?"; } catch { value = "?"; }
                if (!r.States.TryGetValue(t.Key, out var times)) r.States[t.Key] = times = new Dictionary<string, double>();
                // The second that just went by belongs to the state seen at its start.
                if (!first && r.Current.TryGetValue(t.Key, out var before)) times[before] = (times.TryGetValue(before, out var s) ? s : 0) + elapsed;
                if (!first && (!r.Current.TryGetValue(t.Key, out var was) || was != value)) Note(r, t.Key, value);
                r.Current[t.Key] = value;
                if (t.Key == "fenêtre SimHub") windowReduced = value == "réduite";
            }
            if (first || final || r.Ticks % 5 == 0) Process5(r, now);
            if (first || final || r.Ticks % 10 == 0) Process10(r, now);
            if (first || r.Ticks % 60 == 0) Minute(r);
        }

        static void Note(Run r, string what, string value)
        {
            if (r.Events.Count >= 300) return;
            r.Events.Add(new { s = Math.Round((Stopwatch.GetTimestamp() - r.StartTs) / (double)Stopwatch.Frequency), what, value });
        }

        static void Process5(Run r, long now)
        {
            using (var me = Process.GetCurrentProcess())
            {
                var cpu = me.TotalProcessorTime;
                double span = (now - r.CpuLastTs) / (double)Stopwatch.Frequency;
                if (span >= 1) { r.Cpu.Add((cpu - r.CpuLast).TotalSeconds / span / Environment.ProcessorCount * 100); r.CpuLast = cpu; r.CpuLastTs = now; }
                r.CpuNow = cpu;
                r.Private.Add(me.PrivateMemorySize64 / 1048576.0);
                r.WorkingSet.Add(me.WorkingSet64 / 1048576.0);
                r.Managed.Add(GC.GetTotalMemory(false) / 1048576.0);
                r.Threads.Add(me.Threads.Count);
                r.Handles.Add(me.HandleCount);
            }
            var c = ReadContext();
            foreach (var p in c) if (!r.ContextLast.TryGetValue(p.Key, out var old) || old != p.Value) Note(r, p.Key, p.Value);
            r.ContextLast = c;
        }

        static void Process10(Run r, long now)
        {
            Dictionary<int, string> named;
            lock (threads) named = new Dictionary<int, string>(threads);
            if (named.Count > 0)
                using (var me = Process.GetCurrentProcess())
                    foreach (ProcessThread t in me.Threads)
                        if (named.TryGetValue(t.Id, out var name))
                            try { var cpu = t.TotalProcessorTime; if (!r.ThreadCpuStart.ContainsKey(name)) r.ThreadCpuStart[name] = cpu; r.ThreadCpu[name] = cpu; } catch { }
            WebView(r, now);
            foreach (var g in gauges)
            {
                long v;
                try { v = g.Value(); } catch { continue; }
                if (!r.Gauges.TryGetValue(g.Key, out var s)) r.Gauges[g.Key] = s = new Gauge();
                s.Last = v; s.N++; s.Sum += v; if (v > s.Max) s.Max = v;
            }
        }

        static void Minute(Run r)
        {
            r.Minutes.Enqueue(new object[]
            {
                Math.Round((Stopwatch.GetTimestamp() - r.StartTs) / 60.0 / Stopwatch.Frequency, 1),
                Math.Round(r.Private.Last, 1), Math.Round(r.WorkingSet.Last, 1), Math.Round(r.Managed.Last, 1), (long)r.Threads.Last, (long)r.Handles.Last,
                GC.CollectionCount(0) - r.Gen0, GC.CollectionCount(1) - r.Gen1, GC.CollectionCount(2) - r.Gen2,
            });
            while (r.Minutes.Count > 1440) r.Minutes.Dequeue();
        }

        // SimHub's WebView2 processes (the plugin's screen and any other web page SimHub shows): msedgewebview2 whose
        // parent is SimHub, then their children. Windows only (parent read with NtQueryInformationProcess).
        static void WebView(Run r, long now)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try
            {
                int me = Process.GetCurrentProcess().Id;
                var all = Process.GetProcessesByName("msedgewebview2");
                var parents = new HashSet<int> { me };
                var mine = new List<Process>();
                for (int depth = 0; depth < 4; depth++)
                {
                    var next = all.Where(p => !mine.Contains(p) && parents.Contains(Parent(p))).ToList();
                    if (next.Count == 0) break;
                    mine.AddRange(next);
                    parents = new HashSet<int>(next.Select(p => p.Id));
                }
                double span = (now - r.WebLastTs) / (double)Stopwatch.Frequency;
                double cpu = 0, memory = 0;
                var seen = new Dictionary<int, TimeSpan>();
                foreach (var p in mine)
                {
                    try
                    {
                        var t = p.TotalProcessorTime;
                        seen[p.Id] = t;
                        if (r.WebLast.TryGetValue(p.Id, out var before)) cpu += (t - before).TotalSeconds;
                        memory += p.PrivateMemorySize64 / 1048576.0;
                    }
                    catch { }
                }
                if (r.WebLastTs != r.StartTs || r.WebLast.Count > 0) { if (span >= 1) r.WebCpu.Add(cpu / span / Environment.ProcessorCount * 100); }
                r.WebLast.Clear(); foreach (var s in seen) r.WebLast[s.Key] = s.Value;
                r.WebLastTs = now;
                r.WebMemory.Add(memory);
                r.WebCount.Add(mine.Count);
                foreach (var p in all) p.Dispose();
            }
            catch { }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BasicInfo { public IntPtr Reserved1, PebBaseAddress, Reserved2a, Reserved2b, UniqueProcessId, InheritedFromUniqueProcessId; }

        [DllImport("ntdll.dll")]
        static extern int NtQueryInformationProcess(IntPtr process, int infoClass, ref BasicInfo info, int size, out int returned);

        static int Parent(Process p)
        {
            try
            {
                var info = new BasicInfo();
                return NtQueryInformationProcess(p.Handle, 0, ref info, Marshal.SizeOf(info), out _) == 0 ? info.InheritedFromUniqueProcessId.ToInt32() : -1;
            }
            catch { return -1; }
        }

        // ── Lecture ─────────────────────────────────────────────────────────────────────────────────────────────────
        // full: with the minute by minute trend and the events (the export); the page shows a lighter version.
        public static object State(bool full = false)
        {
            lock (gate)
            {
                if (run == null) return null;
                if (!on) return full ? frozenFull : frozen;
                return Build(run, full);
            }
        }

        // Cheap UI state without histogram/percentile reconstruction.
        public static object LightState()
        {
            lock(gate)
            {
                var r=run;if(r==null)return null;
                double seconds=Math.Max(1,((on?Stopwatch.GetTimestamp():r.StopTs)-r.StartTs)/(double)Stopwatch.Frequency);
                return new {on,scenario=r.Scenario,startedAt=r.StartedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                    stoppedAt=on?null:r.StoppedAt.ToString("yyyy-MM-dd HH:mm:ss"),seconds=Math.Round(seconds),
                    simhub=new {cpuAllCores=Math.Round((r.CpuNow-r.CpuStart).TotalSeconds/seconds/Environment.ProcessorCount*100,2),privateMb=r.Private.Out()},
                    webview=new {cpuAllCores=r.WebCpu.Out(2),privateMb=r.WebMemory.Out()},
                    reading=new {activeSeconds=Math.Round(r.MainSeconds),mainHz=r.MainSeconds>0?Math.Round(r.MainGaps/r.MainSeconds,2):0,mainLate=r.MainLate,mainStalls=r.MainStalls}};
            }
        }

        // « 10 mur » after « 9 commandes »: the parts are sorted by their leading number.
        static int Lead(string name) { int n = 0, i = 0; while (i < name.Length && char.IsDigit(name[i])) n = n * 10 + (name[i++] - '0'); return i == 0 ? int.MaxValue : n; }

        static object Build(Run r, bool full)
        {
            long until = on ? Stopwatch.GetTimestamp() : r.StopTs;
            double seconds = Math.Max(1, (until - r.StartTs) / (double)Stopwatch.Frequency);
            List<Stats> list;
            lock (parts) list = parts.Values.OrderBy(p => Lead(p.Name)).ThenBy(p => p.Name, StringComparer.Ordinal).Select(p => p.Summary()).ToList();
            Dictionary<string, long> counts, peaks;
            lock (counters)
            {
                counts = counters.OrderBy(c => c.Key, StringComparer.Ordinal).ToDictionary(c => c.Key, c => Interlocked.Read(ref c.Value[0]));
                peaks = maxima.OrderBy(c => c.Key, StringComparer.Ordinal).ToDictionary(c => c.Key, c => Interlocked.Read(ref c.Value[0]));
            }
            int cores = Environment.ProcessorCount;
            double simhubCpuSeconds = (r.CpuNow - r.CpuStart).TotalSeconds;
            var cpu = r.Cpu.Summary();
            // The plugin's own measured time: the reading of the game and the screen's /etat (outer parts only, never a
            // part inside another). Wall time, not CPU: a wait (the WPF thread, the disk) counts in it.
            double pluginMs = list.Where(p => p.name.StartsWith("0 lecture complète", StringComparison.Ordinal) || p.name.StartsWith("8 écran · total", StringComparison.Ordinal)).Sum(p => p.total);
            long measures = list.Where(p => !p.name.StartsWith("12 ", StringComparison.Ordinal)).Sum(p => p.count);
            double sampling = list.Where(p => p.name.StartsWith("12 ", StringComparison.Ordinal)).Sum(p => p.total);
            double costMs = measures * r.MeasureNs / 1e6 + sampling;
            int gen0 = (on ? GC.CollectionCount(0) : r.Gen0End) - r.Gen0, gen1 = (on ? GC.CollectionCount(1) : r.Gen1End) - r.Gen1, gen2 = (on ? GC.CollectionCount(2) : r.Gen2End) - r.Gen2;
            double minutes = seconds / 60;
            var states = r.States.ToDictionary(s => s.Key, s => s.Value.OrderByDescending(v => v.Value).ToDictionary(v => v.Key, v => Math.Round(v.Value)));
            return new
            {
                on,
                scenario = r.Scenario,
                startedAt = r.StartedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                stoppedAt = on ? null : r.StoppedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                seconds = Math.Round(seconds),
                cores,
                context = r.ContextStart,
                contextAtEnd = r.ContextLast,
                // 1. SimHub as a whole: all its plugins, its screens, its dashs (Windows' figures for the process).
                simhub = new
                {
                    cpuAllCores = Math.Round(simhubCpuSeconds / seconds / cores * 100, 2),
                    cpuOneCore = Math.Round(simhubCpuSeconds / seconds * 100, 1),
                    cpuSeconds = Math.Round(simhubCpuSeconds, 1),
                    cpuSamples = new { count = cpu.count, avg = cpu.avg, p95 = cpu.p95, p99 = cpu.p99, max = cpu.max },
                    privateMb = r.Private.Out(), workingSetMb = r.WorkingSet.Out(), managedMb = r.Managed.Out(), threads = r.Threads.Out(0), handles = r.Handles.Out(0),
                    privatePerHour = r.Private.N < 2 ? 0 : Math.Round((r.Private.Last - r.Private.First) / Math.Max(1.0 / 60, seconds / 3600), 1),
                    gc = new { gen0, gen1, gen2, total = gen0 + gen1 + gen2, perMinute = Math.Round(gen0 / minutes, 1), gen2PerHour = Math.Round(gen2 / (minutes / 60), 1) },
                },
                // 2. WebView2 processes started by SimHub (the plugin's screen, and any other web page SimHub shows).
                webview = new { processes = r.WebCount.Out(0), cpuAllCores = r.WebCpu.Out(2), privateMb = r.WebMemory.Out() },
                // 3. The plugin's instrumented time (not CPU), 4. its own CPU where Windows gives it (the reading thread).
                plugin = new
                {
                    measuredMsPerSecond = Math.Round(pluginMs / seconds, 2),
                    shareOfSimhubCpu = simhubCpuSeconds > 0 ? Math.Round(pluginMs / 1000 / simhubCpuSeconds * 100, 1) : 0,
                    threads = r.ThreadCpu.Select(t => new { name = t.Key, cpuOneCore = Math.Round((t.Value - (r.ThreadCpuStart.TryGetValue(t.Key, out var s) ? s : TimeSpan.Zero)).TotalSeconds / seconds * 100, 3) }).ToList(),
                },
                reading = new
                {
                    states = states.TryGetValue("jeu", out var game) ? game : null,
                    activeSeconds = Math.Round(r.MainSeconds),
                    mainHz = r.MainSeconds > 0 ? Math.Round(r.MainGaps / r.MainSeconds, 2) : 0,
                    mainLate = r.MainLate,
                    mainStalls = r.MainStalls,
                    watchedSeconds = Math.Round(r.AnySeconds),
                    watchedHz = r.AnySeconds > 0 ? Math.Round(r.AnyGaps / r.AnySeconds, 2) : 0,
                    watchedLate = r.AnyLate,
                },
                states,
                // The tool's own cost: the Begin/End pairs (calibrated at Start) and its sampling every second.
                cost = new { measures, nsPerMeasure = Math.Round(r.MeasureNs), totalMs = Math.Round(costMs, 1), msPerSecond = Math.Round(costMs / seconds, 3) },
                counters = counts.Select(c => new { name = c.Key, total = c.Value, perHour = Math.Round(c.Value / (seconds / 3600)) }).ToList(),
                maxima = peaks.Select(c => new { name = c.Key, max = c.Value }).ToList(),
                queues = r.Gauges.OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new { name = g.Key, last = g.Value.Last, max = g.Value.Max, avg = g.Value.N == 0 ? 0 : Math.Round(g.Value.Sum / (double)g.Value.N, 1) }).ToList(),
                parts = list,
                minutes = full ? r.Minutes.ToList() : null,
                events = full ? r.Events.ToList() : null,
            };
        }

        // ── Export ──────────────────────────────────────────────────────────────────────────────────────────────────
        // JSON and CSV from one snapshot (taken once, under the lock). format: "json", "csv" or both (null).
        static readonly object exportGate = new object();
        public static string Export(string folder = null, string format = null)
        {
            object state;
            lock (gate) state = State(full: true);
            if (state == null) throw new InvalidOperationException("Aucune mesure à exporter.");
            folder = folder ?? Folder;
            Directory.CreateDirectory(folder);
            var snapshot = JObject.FromObject(new { version = Updater.Build, machine = Environment.ProcessorCount + " cœurs", state });
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            string name = "mesure-plugin-" + stamp + (snapshot["state"]?["scenario"]?.Type == JTokenType.String ? "-" + Safe((string)snapshot["state"]["scenario"]) : "");
            // Two exports in the same second never write the same file (Windows refuses a file another export is
            // writing): one export writes at a time, and a name already taken gets -2, -3…
            lock (exportGate)
            {
                string json = Path.Combine(folder, name + ".json");
                for (int n = 2; File.Exists(json) || File.Exists(Path.ChangeExtension(json, ".csv")); n++) json = Path.Combine(folder, name + "-" + n + ".json");
                string csv = Path.ChangeExtension(json, ".csv");
                if (format != "csv") File.WriteAllText(json, snapshot.ToString(Formatting.Indented));
                if (format != "json") File.WriteAllText(csv, Csv(snapshot), new UTF8Encoding(true));
                return format == "csv" ? csv : json;
            }
        }

        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Endurance Manager", "Benchmark");

        static string Safe(string text) => new string(text.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());

        // Safe walk in the snapshot: a missing or null step gives null (WebView2 absent, a measure without samples).
        static JToken G(JToken t, params string[] path)
        {
            foreach (var key in path) { if (!(t is JObject o)) return null; t = o[key]; }
            return t;
        }

        static string V(JToken t) => t == null || t.Type == JTokenType.Null ? "" : Convert.ToString(((JValue)t).Value, CultureInfo.InvariantCulture);

        // The CSV is written from the JSON snapshot itself: both always say the same.
        internal static string Csv(JObject snapshot)
        {
            var s = snapshot["state"];
            var csv = new StringBuilder();
            csv.AppendLine("partie;nombre;moyenne_ms;min_ms;p50_ms;p90_ms;p95_ms;p99_ms;max_ms;total_ms");
            foreach (var p in G(s, "parts") ?? new JArray())
                csv.AppendLine(string.Join(";", new[] { "name", "count", "avg", "min", "p50", "p90", "p95", "p99", "max", "total" }.Select(k => V(p[k]))));
            csv.AppendLine();
            csv.AppendLine("compteur;total;par_heure");
            foreach (var c in G(s, "counters") ?? new JArray()) csv.AppendLine(V(c["name"]) + ";" + V(c["total"]) + ";" + V(c["perHour"]));
            foreach (var c in G(s, "maxima") ?? new JArray()) csv.AppendLine(V(c["name"]) + " (maximum);" + V(c["max"]) + ";");
            csv.AppendLine();
            csv.AppendLine("mesure;valeur");
            var h = G(s, "simhub");
            foreach (var (label, token) in new (string, JToken)[]
            {
                ("durée_s", G(s, "seconds")), ("scénario", G(s, "scenario")), ("simhub_cpu_pct_tous_coeurs", G(h, "cpuAllCores")), ("simhub_cpu_pct_p95", G(h, "cpuSamples", "p95")), ("simhub_cpu_pct_p99", G(h, "cpuSamples", "p99")),
                ("simhub_cpu_pct_max", G(h, "cpuSamples", "max")), ("simhub_temps_cpu_s", G(h, "cpuSeconds")), ("simhub_prive_mo_debut", G(h, "privateMb", "first")), ("simhub_prive_mo_fin", G(h, "privateMb", "last")),
                ("simhub_prive_mo_max", G(h, "privateMb", "max")), ("simhub_prive_mo_par_heure", G(h, "privatePerHour")), ("simhub_working_set_mo_max", G(h, "workingSetMb", "max")), ("simhub_manage_mo_max", G(h, "managedMb", "max")),
                ("simhub_fils_max", G(h, "threads", "max")), ("simhub_poignees_max", G(h, "handles", "max")), ("gc_gen0", G(h, "gc", "gen0")), ("gc_gen1", G(h, "gc", "gen1")), ("gc_gen2", G(h, "gc", "gen2")),
                ("webview2_cpu_pct_moyen", G(s, "webview", "cpuAllCores", "avg")), ("webview2_prive_mo_max", G(s, "webview", "privateMb", "max")), ("plugin_ms_mesurees_par_s", G(s, "plugin", "measuredMsPerSecond")),
                ("lecture_hz_principale", G(s, "reading", "mainHz")), ("lecture_s_active", G(s, "reading", "activeSeconds")), ("lecture_hz_mur_regarde", G(s, "reading", "watchedHz")), ("cout_mesure_ms_par_s", G(s, "cost", "msPerSecond")),
            })
                csv.AppendLine(label + ";" + V(token));
            return csv.ToString();
        }

        // A short text of the measure (« Copier le résumé »): no code, no name, no folder.
        public static string SummaryText()
        {
            var state = State();
            if (state == null) return "Aucune mesure.";
            var s = JObject.FromObject(state);
            var h = G(s, "simhub"); var r = G(s, "reading"); var p = G(s, "plugin");
            var text = new StringBuilder();
            text.AppendLine($"Mesure avancée {Updater.Build}{(G(s, "scenario")?.Type == JTokenType.String ? " · scénario " + G(s, "scenario") : "")} · {G(s, "startedAt")}{(G(s, "stoppedAt")?.Type == JTokenType.String ? " → " + G(s, "stoppedAt") : " (en cours)")} · {G(s, "seconds")} s");
            text.AppendLine($"SimHub entier : CPU {V(G(h, "cpuAllCores"))} % (P95 {V(G(h, "cpuSamples", "p95"))}, max {V(G(h, "cpuSamples", "max"))}) · privée {V(G(h, "privateMb", "first"))} → {V(G(h, "privateMb", "last"))} Mo (max {V(G(h, "privateMb", "max"))}) · GC {V(G(h, "gc", "gen0"))}/{V(G(h, "gc", "gen1"))}/{V(G(h, "gc", "gen2"))}");
            text.AppendLine($"WebView2 : CPU {V(G(s, "webview", "cpuAllCores", "avg"))} % · {V(G(s, "webview", "privateMb", "max"))} Mo max");
            text.AppendLine($"Plugin mesuré : {V(G(p, "measuredMsPerSecond"))} ms/s · lecture {V(G(r, "mainHz"))} Hz sur {V(G(r, "activeSeconds"))} s en piste ({V(G(r, "mainLate"))} retards > 200 ms) · mur regardé {V(G(r, "watchedHz"))} Hz");
            foreach (var part in G(s, "parts").Where(x => ((string)x["name"]).StartsWith("8 écran · total", StringComparison.Ordinal) || ((string)x["name"]).StartsWith("0 lecture complète", StringComparison.Ordinal) || ((string)x["name"]).StartsWith("9a ", StringComparison.Ordinal)))
                text.AppendLine($"{G(part, "name")} : {G(part, "count")} · moy {V(G(part, "avg"))} · P50 {V(G(part, "p50"))} · P95 {V(G(part, "p95"))} · P99 {V(G(part, "p99"))} · max {V(G(part, "max"))} ms");
            text.AppendLine($"Coût de la mesure : {V(G(s, "cost", "msPerSecond"))} ms/s");
            return text.ToString();
        }
    }
}
