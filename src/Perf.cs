// Mesure avancée (0.3.0, Diagnostic › Mesure avancée) : le temps de chaque partie du plugin, mesuré sur le PC du pilote,
// dans SimHub et LMU réels (la famille « SimHub réel » du benchmark, tests/Benchmark/README.md).
// Coupée par défaut : coupée, elle coûte une lecture de booléen par partie et par compteur. Allumée, chaque mesure va
// dans un histogramme fixe (aucune liste qui grandit : la mémoire reste la même sur 24 h). « Arrêter » fige tout : les
// parties, les compteurs, la mémoire, le CPU et le GC (29/11/2026, première mesure PC où la durée continuait).
// Export JSON et CSV dans Documents\Endurance Manager\Benchmark.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json;

namespace EnduranceManager.SimHub
{
    public static class Perf
    {
        // ── Histogramme ─────────────────────────────────────────────────────────────────────────────────────────────
        // Classes géométriques de 1 µs à 60 s, chacune 4 % plus large que la précédente (≈ 450 classes, 3,6 Ko par
        // partie) : ±2 % sur toute la plage, aussi bien à 0,01 ms qu'à 150 ms. En dessous de 1 µs : première classe ;
        // au-delà de 60 s : dernière. Le minimum et le maximum exacts sont gardés à part.
        const double Floor = 0.001, Ratio = 1.04, Ceiling = 60000;
        static readonly double LogRatio = Math.Log(Ratio);
        internal static readonly int Buckets = (int)Math.Ceiling(Math.Log(Ceiling / Floor) / LogRatio) + 2;

        internal static int Bucket(double ms)
        {
            if (!(ms >= Floor)) return 0;
            int k = 1 + (int)(Math.Log(ms / Floor) / LogRatio);
            return k >= Buckets ? Buckets - 1 : k;
        }
        // The value shown for a class: its middle (geometric), the exact minimum or maximum at the ends.
        internal static double Middle(int k) => k <= 0 ? Floor : Floor * Math.Pow(Ratio, k - 0.5);

        public sealed class Part
        {
            public readonly string Name;
            readonly long[] counts = new long[Buckets];
            long n;
            double total, max, min = double.MaxValue;
            public Part(string name) { Name = name; }

            public void Add(double ms)
            {
                lock (counts)
                {
                    counts[Bucket(ms)]++;
                    n++; total += ms;
                    if (ms > max) max = ms;
                    if (ms < min) min = ms;
                }
            }

            public long Count { get { lock (counts) return n; } }
            public double Total { get { lock (counts) return total; } }

            public Stats Summary()
            {
                lock (counts)
                    return new Stats { name = Name, count = n, avg = n == 0 ? 0 : R(total / n), min = n == 0 ? 0 : R(min), p50 = Pct(0.50), p95 = Pct(0.95), p99 = Pct(0.99), max = R(max), total = Math.Round(total, 1) };
            }

            double Pct(double q)
            {
                if (n == 0) return 0;
                long want = Math.Max(1, (long)Math.Ceiling(q * n)), seen = 0;
                for (int k = 0; k < Buckets; k++)
                {
                    seen += counts[k];
                    if (seen >= want) return R(Math.Min(max, Math.Max(min, Middle(k))));
                }
                return R(max);
            }
        }

        // 4 significant digits: 0.01234 ms stays readable, 152.3 ms too.
        static double R(double ms) => ms == 0 ? 0 : Math.Round(ms, Math.Max(0, Math.Min(6, 3 - (int)Math.Floor(Math.Log10(Math.Abs(ms))))));

        public sealed class Stats { public string name; public long count; public double avg, min, p50, p95, p99, max, total; }

        // ── État ────────────────────────────────────────────────────────────────────────────────────────────────────
        static volatile bool on;
        static readonly Dictionary<string, Part> parts = new Dictionary<string, Part>();
        static readonly Dictionary<string, long[]> counters = new Dictionary<string, long[]>();
        static readonly Dictionary<string, Func<long>> gauges = new Dictionary<string, Func<long>>();
        static readonly Dictionary<string, Gauge> gaugeStats = new Dictionary<string, Gauge>();
        static readonly Dictionary<int, string> threads = new Dictionary<int, string>();
        static readonly Dictionary<string, TimeSpan> threadCpu = new Dictionary<string, TimeSpan>(), threadCpuAtStart = new Dictionary<string, TimeSpan>();
        static readonly object gate = new object();
        static DateTime startedAt, stoppedAt;
        static TimeSpan cpuAtStart, cpuNow;
        static int gen0AtStart, gen1AtStart, gen2AtStart;
        static Memory memory;
        static Timer sampler;
        static int samples;
        static object frozen, frozenFull;
        // Reading frequency while driving: the gaps between two readings on track, shorter than 1 s, summed.
        static long lastDriving, drivingGaps;
        static double drivingSeconds;

        sealed class Gauge { public long Last, Max, Sum, N; }

        sealed class Memory
        {
            public double First, Min = double.MaxValue, Max, Sum, Last, ManagedFirst, ManagedMax, ManagedLast;
            public long N;
            // One point a minute for the trend (24 h at most, then the oldest go): bounded memory.
            public readonly Queue<double[]> Minutes = new Queue<double[]>();
        }

        public static bool On => on;
        public static DateTime? StartedAt => on || frozen != null ? startedAt : (DateTime?)null;

        public static void Start()
        {
            lock (gate)
            {
                lock (parts) parts.Clear();
                lock (counters) counters.Clear();
                gaugeStats.Clear(); threadCpu.Clear(); threadCpuAtStart.Clear();
                lock (threads) threads.Clear();
                frozen = frozenFull = null;
                startedAt = DateTime.Now;
                memory = new Memory();
                samples = 0;
                lastDriving = 0; drivingGaps = 0; drivingSeconds = 0;
                try { using (var me = Process.GetCurrentProcess()) cpuAtStart = cpuNow = me.TotalProcessorTime; } catch { }
                gen0AtStart = GC.CollectionCount(0); gen1AtStart = GC.CollectionCount(1); gen2AtStart = GC.CollectionCount(2);
                on = true;
                Sample();
                sampler?.Dispose();
                sampler = new Timer(_ => { try { Sample(); } catch { } }, null, 1000, 1000);
            }
        }

        // Everything is frozen as it is now: the page and the export show the same figures afterwards.
        public static void Stop()
        {
            lock (gate)
            {
                if (!on) return;
                sampler?.Dispose(); sampler = null;
                Sample(final: true);
                on = false;
                stoppedAt = DateTime.Now;
                frozen = Build(stoppedAt, false);
                frozenFull = Build(stoppedAt, true);
            }
        }

        // ── Mesures ─────────────────────────────────────────────────────────────────────────────────────────────────
        // A part's clock: Perf.Begin() before, Perf.End("name", t) after. Off: no clock read.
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

        // One full reading of the game (Plugin.ReadGame): its time, and on track the gap since the previous one (the
        // real reading frequency, and any stall, without touching the loop's own timing).
        public static void Loop(bool driving, long begin)
        {
            if (!on || begin == 0) return;
            long now = Stopwatch.GetTimestamp();
            Add(driving ? "0 lecture complète (en piste)" : "0 lecture complète (hors piste)", (now - begin) * 1000.0 / Stopwatch.Frequency);
            if (!driving) { lastDriving = 0; return; }
            long previous = lastDriving;
            lastDriving = now;
            if (previous == 0) return;
            double gap = (now - previous) * 1000.0 / Stopwatch.Frequency;
            Add("0 intervalle entre deux lectures (en piste)", gap);
            if (gap < 1000) { drivingGaps++; drivingSeconds += gap / 1000; }
        }

        // The kind of reading, for the Mesure avancée: what the screen (/etat) asked beyond the light state.
        public static string ScreenKind(string query)
        {
            query = query ?? "";
            if (query.Contains("rows=1")) return "Commandes";
            if (query.Contains("deckdiag=1")) return "Diagnostic";
            if (query.Contains("deck=1")) return "Stream Deck";
            if (query.Contains("dash=1")) return "Dashs";
            if (query.Contains("bb=1")) return "léger + commandes sans la liste";
            return "léger";
        }

        // A counter: requests, messages, bytes. Off: one boolean read.
        public static void Count(string name, long n = 1)
        {
            if (!on) return;
            long[] c;
            lock (counters) { if (!counters.TryGetValue(name, out c)) counters[name] = c = new long[1]; }
            Interlocked.Add(ref c[0], n);
        }

        // A request to LMU's local API (Tape.Get and the pit menu's writes): counted in all and by path, without its query.
        public static void Api(string url)
        {
            if (!on || url == null) return;
            int at = url.IndexOf("/rest/", StringComparison.Ordinal);
            string path = at >= 0 ? url.Substring(at + 6) : url;
            int q = path.IndexOf('?');
            if (q >= 0) path = path.Substring(0, q);
            Count("API LMU : toutes les requêtes");
            Count("API LMU · " + path);
        }

        // A request to the site (endurance-manager.app): counted in all and by kind.
        public static void Site(string kind)
        {
            if (!on) return;
            Count("Site : toutes les requêtes");
            Count("Site · " + kind);
        }

        // A size read every 30 s while measuring (queues): last, average and largest.
        public static void Watch(string name, Func<long> read) { lock (gate) gauges[name] = read; }

        // The thread calling this is named in the measure: its own CPU time is read every 10 s (the reading of the game,
        // apart from the rest of SimHub).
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

        // Every second: memory. Every 30 s: queues. Every 10 s: CPU of the named threads.
        static void Sample(bool final = false)
        {
            lock (gate)
            {
                if (!on || memory == null) return;
                samples++;
                using (var me = Process.GetCurrentProcess())
                {
                    double mb = me.PrivateMemorySize64 / 1048576.0, managed = GC.GetTotalMemory(false) / 1048576.0;
                    cpuNow = me.TotalProcessorTime;
                    var m = memory;
                    if (m.N == 0) { m.First = mb; m.ManagedFirst = managed; }
                    m.N++; m.Sum += mb; m.Last = mb; m.ManagedLast = managed;
                    if (mb > m.Max) m.Max = mb;
                    if (mb < m.Min) m.Min = mb;
                    if (managed > m.ManagedMax) m.ManagedMax = managed;
                    if (samples % 60 == 1) { m.Minutes.Enqueue(new[] { Math.Round((DateTime.Now - startedAt).TotalMinutes, 1), Math.Round(mb, 1), Math.Round(managed, 1) }); while (m.Minutes.Count > 1440) m.Minutes.Dequeue(); }
                    if (final || samples % 10 == 1)
                    {
                        Dictionary<int, string> named;
                        lock (threads) named = new Dictionary<int, string>(threads);
                        if (named.Count > 0)
                            foreach (ProcessThread t in me.Threads)
                                if (named.TryGetValue(t.Id, out var name))
                                    try { var cpu = t.TotalProcessorTime; if (!threadCpuAtStart.ContainsKey(name)) threadCpuAtStart[name] = cpu; threadCpu[name] = cpu; } catch { }
                    }
                }
                if (final || samples % 30 == 1)
                    foreach (var g in gauges)
                    {
                        long v;
                        try { v = g.Value(); } catch { continue; }
                        if (!gaugeStats.TryGetValue(g.Key, out var s)) gaugeStats[g.Key] = s = new Gauge();
                        s.Last = v; s.N++; s.Sum += v; if (v > s.Max) s.Max = v;
                    }
            }
        }

        // ── Lecture ─────────────────────────────────────────────────────────────────────────────────────────────────
        // full: with the memory's minute by minute trend (the export; the page does not show it, kept light).
        public static object State(bool full = false)
        {
            lock (gate) return !on && frozen != null ? (full ? frozenFull : frozen) : on ? Build(DateTime.Now, full) : null;
        }

        // « 10 mur » after « 9 commandes »: the parts are sorted by their leading number.
        static int Lead(string name) { int n = 0, i = 0; while (i < name.Length && char.IsDigit(name[i])) n = n * 10 + (name[i++] - '0'); return i == 0 ? int.MaxValue : n; }

        static object Build(DateTime until, bool full)
        {
            List<Stats> list;
            lock (parts) list = parts.Values.OrderBy(p => Lead(p.Name)).ThenBy(p => p.Name, StringComparer.Ordinal).Select(p => p.Summary()).ToList();
            Dictionary<string, long> counts;
            lock (counters) counts = counters.OrderBy(c => c.Key, StringComparer.Ordinal).ToDictionary(c => c.Key, c => Interlocked.Read(ref c.Value[0]));
            double seconds = Math.Max(1, (until - startedAt).TotalSeconds);
            int cores = Environment.ProcessorCount;
            double simhubCpuSeconds = (cpuNow - cpuAtStart).TotalSeconds;
            // The plugin's own measured time: the reading of the game and the screen's /etat (outer parts only, never
            // a part inside another). Wall time, not CPU: a wait (the WPF thread) counts in it.
            double pluginMs = list.Where(p => p.name.StartsWith("0 lecture complète", StringComparison.Ordinal) || p.name.StartsWith("8 écran · total", StringComparison.Ordinal)).Sum(p => p.total);
            var m = memory ?? new Memory();
            double hours = Math.Max(1.0 / 60, seconds / 3600);
            return new
            {
                on,
                startedAt = startedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                stoppedAt = on ? null : stoppedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                seconds = Math.Round(seconds),
                cores,
                // SimHub as a whole (all its plugins, its screens, its dashs) against the plugin's measured parts.
                simhub = new
                {
                    cpuAllCores = Math.Round(simhubCpuSeconds / seconds / cores * 100, 2),
                    cpuOneCore = Math.Round(simhubCpuSeconds / seconds * 100, 1),
                    gen0 = GC.CollectionCount(0) - gen0AtStart,
                    gen1 = GC.CollectionCount(1) - gen1AtStart,
                    gen2 = GC.CollectionCount(2) - gen2AtStart,
                },
                plugin = new
                {
                    measuredMsPerSecond = Math.Round(pluginMs / seconds, 2),
                    measuredOneCore = Math.Round(pluginMs / 10 / seconds, 2),
                    shareOfSimhub = simhubCpuSeconds > 0 ? Math.Round(pluginMs / 1000 / simhubCpuSeconds * 100, 1) : 0,
                    threads = threadCpu.Select(t => new { name = t.Key, cpuOneCore = Math.Round((t.Value - (threadCpuAtStart.TryGetValue(t.Key, out var s) ? s : TimeSpan.Zero)).TotalSeconds / seconds * 100, 2) }).ToList(),
                },
                memory = new
                {
                    privateFirst = Math.Round(m.First, 1),
                    privateAvg = m.N == 0 ? 0 : Math.Round(m.Sum / m.N, 1),
                    privateMax = Math.Round(m.Max, 1),
                    privateLast = Math.Round(m.Last, 1),
                    privatePerHour = Math.Round((m.Last - m.First) / hours, 1),
                    managedFirst = Math.Round(m.ManagedFirst, 1),
                    managedMax = Math.Round(m.ManagedMax, 1),
                    managedLast = Math.Round(m.ManagedLast, 1),
                    minutes = full ? m.Minutes.ToList() : null,
                },
                reading = new
                {
                    drivingSeconds = Math.Round(drivingSeconds),
                    hz = drivingSeconds > 0 ? Math.Round(drivingGaps / drivingSeconds, 2) : 0,
                },
                counters = counts.Select(c => new { name = c.Key, total = c.Value, perHour = Math.Round(c.Value / (seconds / 3600)) }).ToList(),
                queues = gaugeStats.OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new { name = g.Key, last = g.Value.Last, max = g.Value.Max, avg = g.Value.N == 0 ? 0 : Math.Round(g.Value.Sum / (double)g.Value.N, 1) }).ToList(),
                parts = list,
            };
        }

        // The measure as JSON and CSV in the folder; returns the JSON file's path.
        public static string Export(string folder = null)
        {
            folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Endurance Manager", "Benchmark");
            Directory.CreateDirectory(folder);
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            var state = State(full: true);
            string json = Path.Combine(folder, "mesure-plugin-" + stamp + ".json");
            File.WriteAllText(json, JsonConvert.SerializeObject(new { version = Updater.Build, machine = Environment.ProcessorCount + " cœurs", state }, Formatting.Indented));
            var csv = new StringBuilder("partie;nombre;moyenne_ms;min_ms;p50_ms;p95_ms;p99_ms;max_ms;total_ms\n");
            var parsed = Newtonsoft.Json.Linq.JObject.FromObject(state ?? new { parts = new Stats[0] });
            foreach (var p in parsed["parts"] ?? new Newtonsoft.Json.Linq.JArray())
                csv.AppendLine(string.Join(";", new[] { "name", "count", "avg", "min", "p50", "p95", "p99", "max", "total" }.Select(k => Convert.ToString(((Newtonsoft.Json.Linq.JValue)p[k]).Value, CultureInfo.InvariantCulture))));
            csv.AppendLine();
            csv.AppendLine("compteur;total;par_heure");
            foreach (var c in parsed["counters"] ?? new Newtonsoft.Json.Linq.JArray())
                csv.AppendLine(string.Join(";", new[] { "name", "total", "perHour" }.Select(k => Convert.ToString(((Newtonsoft.Json.Linq.JValue)c[k]).Value, CultureInfo.InvariantCulture))));
            File.WriteAllText(Path.ChangeExtension(json, ".csv"), csv.ToString(), new UTF8Encoding(true));
            return json;
        }
    }
}
