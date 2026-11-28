// Mesure avancée (0.3.0, Diagnostic › Mesure avancée) : le temps de chaque partie de la lecture du jeu, mesuré sur le PC
// du pilote, dans SimHub et LMU réels (la famille « SimHub réel » du benchmark, tests/Benchmark/README.md).
// Coupée par défaut : coupée, elle coûte une lecture de booléen par partie. Allumée, chaque mesure va dans un
// histogramme fixe (aucune liste qui grandit : la mémoire reste la même sur 24 h). Export JSON et CSV dans
// Documents\Endurance Manager\Benchmark, à joindre à un retour ou à comparer avec Comparer.ps1.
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
        // 0 to 100 ms in 1/4 ms steps, then one bucket for anything slower (exact maximum kept apart).
        const int Buckets = 401;
        const double Step = 0.25;

        public sealed class Part
        {
            public readonly string Name;
            readonly long[] counts = new long[Buckets];
            long n;
            double total, max;
            public Part(string name) { Name = name; }

            public void Add(double ms)
            {
                lock (counts)
                {
                    int k = (int)(ms / Step);
                    counts[k < 0 ? 0 : k >= Buckets ? Buckets - 1 : k]++;
                    n++; total += ms; if (ms > max) max = ms;
                }
            }

            public Stats Summary()
            {
                lock (counts)
                    return new Stats { name = Name, count = n, avg = n == 0 ? 0 : Math.Round(total / n, 3), p50 = Pct(0.50), p95 = Pct(0.95), p99 = Pct(0.99), max = Math.Round(max, 3), total = Math.Round(total, 1) };
            }

            double Pct(double q)
            {
                if (n == 0) return 0;
                long want = (long)Math.Ceiling(q * n), seen = 0;
                for (int k = 0; k < Buckets; k++) { seen += counts[k]; if (seen >= want) return k == Buckets - 1 ? Math.Round(max, 3) : Math.Round((k + 1) * Step, 2); }
                return Math.Round(max, 3);
            }
        }

        public sealed class Stats { public string name; public long count; public double avg, p50, p95, p99, max, total; }

        static volatile bool on;
        static readonly Dictionary<string, Part> parts = new Dictionary<string, Part>();
        static DateTime startedAt;
        static TimeSpan cpuAtStart;
        static long gcAtStart;
        public static bool On => on;
        public static DateTime? StartedAt => on || parts.Count > 0 ? startedAt : (DateTime?)null;

        public static void Start()
        {
            lock (parts) { parts.Clear(); startedAt = DateTime.Now; }
            try { cpuAtStart = Process.GetCurrentProcess().TotalProcessorTime; } catch { }
            gcAtStart = GC.CollectionCount(0);
            on = true;
        }

        public static void Stop() => on = false;

        // A part's clock: Perf.Begin() before, Perf.End("name", t) after. Off: no clock read.
        public static long Begin() => on ? Stopwatch.GetTimestamp() : 0;
        public static void End(string name, long begin)
        {
            if (!on || begin == 0) return;
            double ms = (Stopwatch.GetTimestamp() - begin) * 1000.0 / Stopwatch.Frequency;
            Part p;
            lock (parts) { if (!parts.TryGetValue(name, out p)) parts[name] = p = new Part(name); }
            p.Add(ms);
        }

        public static object State()
        {
            List<Part> list;
            lock (parts) list = parts.Values.ToList();
            double seconds = StartedAt is DateTime at ? Math.Max(1, (DateTime.Now - at).TotalSeconds) : 0;
            double cpu = 0;
            long memory = 0;
            try
            {
                var me = Process.GetCurrentProcess();
                if (seconds > 0) cpu = (me.TotalProcessorTime - cpuAtStart).TotalSeconds / seconds / Environment.ProcessorCount * 100;
                memory = me.PrivateMemorySize64;
            }
            catch { }
            return new
            {
                on,
                startedAt = StartedAt?.ToString("yyyy-MM-dd HH:mm:ss"),
                seconds = Math.Round(seconds),
                simhubCpu = Math.Round(cpu, 2),
                simhubMemoryMb = Math.Round(memory / 1048576.0, 1),
                gen0 = GC.CollectionCount(0) - gcAtStart,
                parts = list.OrderBy(p => p.Name).Select(p => p.Summary()).ToList(),
            };
        }

        // The measure as JSON and CSV in the folder; returns the JSON file's path.
        public static string Export(string folder = null)
        {
            folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Endurance Manager", "Benchmark");
            Directory.CreateDirectory(folder);
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            var state = State();
            string json = Path.Combine(folder, "mesure-plugin-" + stamp + ".json");
            File.WriteAllText(json, JsonConvert.SerializeObject(new { version = Updater.Build, machine = Environment.ProcessorCount + " cœurs", state }, Formatting.Indented));
            var csv = new StringBuilder("partie;nombre;moyenne_ms;p50_ms;p95_ms;p99_ms;max_ms\n");
            List<Part> list;
            lock (parts) list = parts.Values.OrderBy(p => p.Name).ToList();
            foreach (var p in list)
            {
                var s = p.Summary();
                csv.AppendLine(string.Join(";", new object[] { s.name, s.count, s.avg, s.p50, s.p95, s.p99, s.max }.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture))));
            }
            File.WriteAllText(Path.ChangeExtension(json, ".csv"), csv.ToString(), new UTF8Encoding(true));
            return json;
        }
    }
}
