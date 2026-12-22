// Benchmarks du plugin sans SimHub ni LMU (voir docs/benchmark-0.3.0.md et tests/Benchmark/README.md).
//   dotnet run -c Release [-f net48] -- [--repetitions 3] [--sortie dossier] [--etiquette texte]
// Deux familles, jamais mélangées :
//   « rejeu »      le code du plugin sur les séances de tests/Replay/fixtures, dans l'ordre de Plugin.ReadGame, chaque
//                  module chronométré (temps CPU du fil, pas d'attente réseau : les réponses du jeu viennent de la séance).
//   « synthétique » le serveur local (mur, écran), la file d'envoi au site, le journal de diagnostic.
// Sortie : un JSON (toutes les valeurs) et un Markdown (résumé) dans --sortie, avec l'environnement de mesure.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EnduranceManager.SimHub.Replay;
using Newtonsoft.Json;

namespace EnduranceManager.SimHub.Benchmark
{
    // Durations of one kind of work: kept in a bounded list (at most 200 000 values), summarised at the end.
    sealed class Timings
    {
        readonly List<double> values = new List<double>();
        public long Count;
        public double Total;
        // Bytes allocated by the module on the replay thread (.NET 8: GC.GetAllocatedBytesForCurrentThread; net48 has
        // no per-thread counter, so 0 there). Point 12 of the 29/11/2026 ask: allocations by module, measured here and
        // not in SimHub, where only the whole process can be counted.
        public long Allocated;
        public void Add(double microseconds)
        {
            Count++; Total += microseconds;
            if (values.Count < 200000) values.Add(microseconds);
        }
        public object Summary()
        {
            if (Count == 0) return null;
            var sorted = values.OrderBy(x => x).ToArray();
            double P(double q) => sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(q * sorted.Length) - 1)];
            return new { n = Count, octets_alloues_par_appel = Math.Round(Allocated / (double)Count, 1), moyenne_us = R(Total / Count), p50_us = R(P(0.50)), p95_us = R(P(0.95)), p99_us = R(P(0.99)), max_us = R(sorted[sorted.Length - 1]) };
        }
        static double R(double x) => Math.Round(x, 2);
    }

    static class Program
    {
        static readonly double TickUs = 1_000_000.0 / Stopwatch.Frequency;

        static int Main(string[] args)
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            Console.OutputEncoding = Encoding.UTF8;
            int repetitions = 3;
            string outDir = Path.Combine(AppContext.BaseDirectory, "resultats"), label = "";
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--repetitions") repetitions = Math.Max(1, int.Parse(args[i + 1]));
                if (args[i] == "--sortie") outDir = args[i + 1];
                if (args[i] == "--etiquette") label = args[i + 1];
            }
            Directory.CreateDirectory(outDir);
            var result = new Dictionary<string, object>
            {
                ["environnement"] = Environment_(label, repetitions),
            };
            string fixtures = FindFixtures();
            var replays = new List<object>();
            foreach (var file in Directory.GetFiles(fixtures, "*.json").OrderBy(f => f))
            {
                var f = Fixture.Load(file);
                string tape = Path.Combine(Path.GetTempPath(), "em-bench-" + f.File + ".emrec");
                Synth.Write(f, tape);
                // The synthesised memory has no hybrid state: the class says whether the car has one (« Hyper » in the fixtures).
                bool hybrid = f.Class == "Hyper";
                Replay(tape, f.Name, hybrid, warmup: true);
                var runs = Enumerable.Range(0, repetitions).Select(_ => Replay(tape, f.Name, hybrid, warmup: false)).ToList();
                replays.Add(new { seance = f.Name, repetitions = runs });
                Console.WriteLine($"rejeu       {f.Name} : {repetitions} répétition(s)");
                try { File.Delete(tape); } catch { }
            }
            result["rejeu"] = replays;
            result["synthetique"] = new Dictionary<string, object>
            {
                ["serveur_local"] = Measure("serveur local", WallServerBench),
                ["file_envoi_site"] = Measure("file d'envoi", UploaderBench),
                ["journal_diagnostic"] = Measure("journal", ReportBench),
                ["code_de_liaison"] = Measure("code de liaison", LinkBench),
            };
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
            string name = "benchmark-" + (label.Length > 0 ? label + "-" : "") + stamp;
            File.WriteAllText(Path.Combine(outDir, name + ".json"), JsonConvert.SerializeObject(result, Formatting.Indented));
            File.WriteAllText(Path.Combine(outDir, name + ".md"), Markdown(result));
            Console.WriteLine("Résultats : " + Path.Combine(outDir, name + ".json"));
            return 0;
        }

        static object Measure(string what, Func<object> bench)
        {
            try { var r = bench(); Console.WriteLine("synthétique " + what + " : fait"); return r; }
            catch (Exception e) { Console.WriteLine("synthétique " + what + " : ÉCHEC " + e.Message); return new { erreur = e.GetType().Name + " " + e.Message }; }
        }

        static string FindFixtures()
        {
            foreach (var dir in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            {
                var d = new DirectoryInfo(dir);
                while (d != null)
                {
                    string candidate = Path.Combine(d.FullName, "tests", "Replay", "fixtures");
                    if (Directory.Exists(candidate)) return candidate;
                    d = d.Parent;
                }
            }
            throw new DirectoryNotFoundException("tests/Replay/fixtures introuvable");
        }

        static object Environment_(string label, int repetitions)
        {
            string cpu = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER");
            try { if (cpu == null && File.Exists("/proc/cpuinfo")) cpu = File.ReadAllLines("/proc/cpuinfo").FirstOrDefault(l => l.StartsWith("model name"))?.Split(':')[1].Trim(); } catch { }
            string commit = Environment.GetEnvironmentVariable("GITHUB_SHA");
            if (string.IsNullOrEmpty(commit))
                try
                {
                    var git = Process.Start(new ProcessStartInfo("git", "rev-parse HEAD") { RedirectStandardOutput = true, UseShellExecute = false });
                    commit = git.StandardOutput.ReadToEnd().Trim(); git.WaitForExit(3000);
                }
                catch { }
            return new
            {
                etiquette = label,
                famille = "rejeu et synthétique (sans SimHub, sans LMU)",
                commit,
                date_utc = DateTime.UtcNow.ToString("u"),
                systeme = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                moteur = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                processeur = cpu,
                coeurs = Environment.ProcessorCount,
                repetitions,
                note = "Temps CPU du fil de rejeu ; aucun résultat n'est valable pour le PC de référence (5800X3D) sans mesure faite sur lui.",
            };
        }

        static long ThreadAllocated() =>
#if NETFRAMEWORK
            0;
#else
            GC.GetAllocatedBytesForCurrentThread();
#endif

        static long Allocated() =>
#if NETFRAMEWORK
            AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
#else
            GC.GetAllocatedBytesForCurrentThread();
#endif

        // ── Rejeu : la boucle de Plugin.ReadGame, module par module ─────────────────────────────────────────────────
        static object Replay(string tape, string name, bool hybrid, bool warmup)
        {
#if NETFRAMEWORK
            AppDomain.MonitoringIsEnabled = true;
#endif
            var modules = new Dictionary<string, Timings>();
            Timings T(string key) { if (!modules.TryGetValue(key, out var t)) modules[key] = t = new Timings(); return t; }
            void Time(string key, Action action)
            {
                long bytes = ThreadAllocated();
                long start = Stopwatch.GetTimestamp();
                try { action(); } catch { T(key + " (erreur)").Add(0); }
                var timing = T(key);
                timing.Add((Stopwatch.GetTimestamp() - start) * TickUs);
                timing.Allocated += ThreadAllocated() - bytes;
            }
            var calls = new Dictionary<string, int>();
            var answers = new Dictionary<string, string>();
            DateTime started = DateTime.Now;
            double clock = 0;
            Tape.Clock = () => started.AddSeconds(clock);
            Tape.Answer = url =>
            {
                string path = new Uri(url).AbsolutePath;
                calls[path] = calls.TryGetValue(path, out int n) ? n + 1 : 1;
                return answers.TryGetValue(url, out var body) ? body : null;
            };
            var api = new LmuApi();
            var live = new LiveShare(() => null);
            var sessions = new List<LiveSession>();
            var recorder = new Recorder(() => Tape.Now, s => sessions.Add(s), () => api.Setup, api.CurrentLight);
            var menu = new PitMenu();
            var game = new GameApi();
            var course = new Course();
            var computed = new Computed();
            var wall = new Wall();
            var buffer = new byte[LmuMemory.Size];
            var frame = new Timings();
            long messageBytes = 0, messageMax = 0, messages = 0;
            double lastEt = -1, firstClock = -1;
            int frozen = 0, tick = 0, frames = 0, regenReads = 0;
            int gen0 = GC.CollectionCount(0), gen1 = GC.CollectionCount(1), gen2 = GC.CollectionCount(2);
            long allocated = Allocated();
            var cpu = Process.GetCurrentProcess().TotalProcessorTime;
            regenSchedule.Reset();
            var wallClock = Stopwatch.StartNew();
            try
            {
                foreach (var record in Tape.Read(tape))
                {
                    clock = record.Time;
                    if (firstClock < 0) firstClock = clock;
                    if (record.Kind == Tape.Http)
                    {
                        string text = record.Text;
                        int cut = text.IndexOf('\n');
                        if (cut > 0) answers[text.Substring(0, cut)] = text.Substring(cut + 1);
                        continue;
                    }
                    if (record.Kind != Tape.Memory) continue;
                    long start = Stopwatch.GetTimestamp();
                    Time("copie mémoire", () => Tape.Apply(buffer, record.Payload));
                    frames++;
                    Sample s = default;
                    bool ok = false;
                    Time("lecture LMU (LmuMemory.Read)", () => ok = LmuMemory.Read(buffer, out s));
                    frozen = ok && s.Realtime && s.ET == lastEt ? frozen + 1 : 0;
                    lastEt = s.ET;
                    bool driving = ok && s.Realtime && frozen < 50;
                    // The synthetic Hyper fixture is the Peugeot LMH, and has no motor fields in its memory.
                    // Exercise the new tracker with the known synthetic range, without inventing a garage API reply.
                    if (ok && hybrid && s.MotorState == 0) { s.MotorState = 1; s.MotorMapMax = 10; }
                    if (ok)
                    {
                        game.ObserveRegen(s);
                        if (s.Garage) regenSchedule.Reset();
                        s.RegenSettingLevel = game.DeckRegenLevel(GameApi.RegenKey(s));
                    }
                    Time("Télémétrie Mémo (Recorder.Feed)", () => recorder.Feed(s, driving));
                    if (driving) Time("calculs (Computed.Update)", () => computed.Update(buffer, s, recorder.Current));
                    if (driving) Time("mur : images voiture (LiveShare.Frame)", () => live.Frame(s));
                    if (driving && tick % 10 == 0)
                    {
                        Time("chiffres de course (Course.Update)", () => course.Update(buffer, s, recorder.Current, api.Service, menu, game, api.Refuel, null));
                        LiveShare.Snapshot shared=null;
                        Time("mur équipage : message (LiveShare)", () =>
                        {
                            shared=live.Build(buffer,s,recorder,api,computed);
                            string message = live.Message(buffer, s, recorder, api, computed,shared);
                            if (message == null) return;
                            int size = Encoding.UTF8.GetByteCount(message);
                            messages++; messageBytes += size; messageMax = Math.Max(messageMax, size);
                        });
                        Time("mur local (LiveShare.Local + Wall.Local)", () =>
                        {
                            var snap = live.LocalShared(buffer, s, recorder, api, computed, false,shared);
                            if (snap != null) wall.Local(snap, new object[] { Math.Round(s.LapDist), Math.Round(s.Speed, 1), Math.Round(s.Throttle * 100), Math.Round(s.BrakePedal * 100), Math.Round(s.Steer * 100), s.Gear });
                        });
                        Time("propriétés télémétrie", () => { foreach (var (_, get) in Telemetry.Properties) get(s); });
                        Time("propriétés chiffres de course", () => { foreach (var (_, get) in Course.Properties) get(course.View); });
                    }
                    else if (driving) Time("mur local : entrées", () => wall.Inputs(s.Speed, s.Throttle * 100, s.BrakePedal * 100, s.Steer * 100, s.Gear));
                    if (driving && s.InPits && s.Speed < 1 && tick % 300 == 0) Time("API LMU : stand (LmuApi.Read)", () => api.Read(s.FrontCompound));
                    if (driving && tick % 20 == 5) Time("API LMU : menu des stands", () => menu.Read());
                    if (driving && tick % 10 == 7) Time("API LMU : état du jeu (GameApi.Read)", () => game.Read(s.InPits && s.Speed < 1));
                    RegenTick(game, s, driving, ref regenReads);
                    frame.Add((Stopwatch.GetTimestamp() - start) * TickUs);
                    tick++;
                }
                Time("Télémétrie Mémo : fin de séance", () => recorder.Flush());
            }
            finally
            {
                live.Stop();
                Tape.Clock = null;
                Tape.Answer = null;
            }
            wallClock.Stop();
            var cpuUsed = Process.GetCurrentProcess().TotalProcessorTime - cpu;
            double simulated = Math.Max(1, clock - firstClock);
            double perHour = 3600 / simulated;
            if (warmup) return null;
            return new
            {
                seance = name,
                lectures = frames,
                duree_simulee_s = Math.Round(simulated),
                duree_reelle_ms = Math.Round(wallClock.Elapsed.TotalMilliseconds),
                cpu_processus_ms = Math.Round(cpuUsed.TotalMilliseconds),
                // CPU of one 10 Hz reading loop as a share of one core, at the real pace (simulated time).
                cpu_un_coeur_pct = Math.Round(100 * frame.Total / 1e6 / simulated, 4),
                boucle_principale = frame.Summary(),
                modules = modules.OrderByDescending(m => m.Value.Total).ToDictionary(m => m.Key, m => m.Value.Summary()),
                allocations_par_lecture_octets = Math.Round((Allocated() - allocated) / (double)Math.Max(1, frames)),
                gc = new { gen0 = GC.CollectionCount(0) - gen0, gen1 = GC.CollectionCount(1) - gen1, gen2 = GC.CollectionCount(2) - gen2 },
                api_lmu_par_heure = calls.OrderByDescending(c => c.Value).ToDictionary(c => c.Key, c => Math.Round(c.Value * perHour)),
                recharge_lectures_par_heure = Math.Round(regenReads * perHour),
                mur_equipage = new { messages_par_heure = Math.Round(messages * perHour), taille_moyenne_octets = messages == 0 ? 0 : messageBytes / messages, taille_max_octets = messageMax, octets_par_heure = Math.Round(messageBytes * perHour) },
                seances_ecrites = sessions.Count,
            };
        }

        // One accepted garage baseline; failed reads retry only in the same window as Plugin.ReadGame.
        static readonly RegenSchedule regenSchedule = new RegenSchedule();
        static void RegenTick(GameApi game, Sample s, bool driving, ref int reads)
        {
            if (!driving || s.Garage) return;
            if (!regenSchedule.Due(s.MotorState > 0, s.InPits, s.ET, out bool exit)) return;
            string key = GameApi.RegenKey(s);
            if (!game.TryRegenReadToken(key, out long token)) return;
            reads++;
            game.ReadDeckRegen(key, exit, token);
        }

        // ── Synthétique : serveur local du mur et de l'écran ────────────────────────────────────────────────────────
        static object WallServerBench()
        {
            var wall = new Wall();
            var server = new WallServer(() => new { vue = wall.View, profil = (string)null }, (x, y, w, h) => { }, q => new { ok = true }, b => new { ok = true });
            server.Start(false);
            if (!server.Running) throw new InvalidOperationException("serveur local non démarré : " + server.Error);
            string url = server.LocalUrl;
            try
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) })
                {
                    for (int i = 0; i < 20; i++) http.GetStringAsync(url + "vue").Wait();
                    var sequential = new Timings();
                    for (int i = 0; i < 300; i++)
                    {
                        long t = Stopwatch.GetTimestamp();
                        http.GetStringAsync(url + "vue").Wait();
                        sequential.Add((Stopwatch.GetTimestamp() - t) * TickUs);
                    }
                    var parallel = new Timings();
                    Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i =>
                    {
                        long t = Stopwatch.GetTimestamp();
                        http.GetStringAsync(url + "vue").Wait();
                        lock (parallel) parallel.Add((Stopwatch.GetTimestamp() - t) * TickUs);
                    });

                    // Slow clients: 48 connections that send one byte a second (never a full request), for 8 s. Does a normal
                    // request still get its answer, and how long do the slow ones stay connected?
                    int threadsBefore = Process.GetCurrentProcess().Threads.Count;
                    var slow = new List<TcpClient>();
                    var uri = new Uri(url);
                    for (int i = 0; i < 48; i++) { var c = new TcpClient(); c.Connect("127.0.0.1", uri.Port); slow.Add(c); }
                    var during = new Timings();
                    int failed = 0;
                    var clock = Stopwatch.StartNew();
                    while (clock.Elapsed < TimeSpan.FromSeconds(8))
                    {
                        foreach (var c in slow) try { c.GetStream().WriteByte((byte)'G'); } catch { }
                        long t = Stopwatch.GetTimestamp();
                        try { http.GetStringAsync(url + "vue").Wait(); during.Add((Stopwatch.GetTimestamp() - t) * TickUs); } catch { failed++; }
                        Thread.Sleep(1000);
                    }
                    int threadsDuring = Process.GetCurrentProcess().Threads.Count;
                    int stillOpen = slow.Count(c => { try { return !(c.Client.Poll(0, SelectMode.SelectRead) && c.Client.Available == 0); } catch { return false; } });
                    foreach (var c in slow) c.Dispose();

                    // An oversized request body: refused, or read whole?
                    string big;
                    using (var request = new HttpRequestMessage(HttpMethod.Post, url + "action") { Content = new StringContent(new string('x', 200000)) })
                    {
                        request.Headers.Add("X-EM", "1");
                        try { using (var response = http.SendAsync(request).Result) big = ((int)response.StatusCode).ToString(); }
                        catch (Exception e) { big = "connexion coupée (" + (e.InnerException?.GetType().Name ?? e.GetType().Name) + ")"; }
                    }
                    return new
                    {
                        vue_sequentielle = sequential.Summary(),
                        vue_16_en_parallele = parallel.Summary(),
                        clients_lents = new { connexions = 48, duree_s = 8, requete_normale = during.Summary(), requetes_normales_echouees = failed, fils_avant = threadsBefore, fils_pendant = threadsDuring, encore_ouvertes_apres_8s = stillOpen },
                        corps_200ko_reponse = big,
                    };
                }
            }
            finally { server.Stop(); }
        }

        // ── Synthétique : file d'envoi au site (Sync.cs) ────────────────────────────────────────────────────────────
        sealed class FakeSite : HttpMessageHandler
        {
            public int Requests;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref Requests);
                var response = new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("{\"created\":true,\"pilot\":\"x\",\"community\":\"y\"}") };
                return Task.FromResult(response);
            }
        }

        static object UploaderBench()
        {
            string home = Path.Combine(Path.GetTempPath(), "em-bench-sync-" + Guid.NewGuid().ToString("N"));
            try
            {
                var site = new FakeSite();
                var uploader = new Uploader(home, site);
                var code = new LinkCode { Origin = "https://dev.endurance-manager.app", Token = new string('a', 64) };
                // An empty queue: what the screen is told about the connection, and how many requests it took.
                uploader.SendAll(code, () => code);
                bool? emptyReached = uploader.Reached;
                int emptyRequests = site.Requests;
                var session = new LiveSession { At = 1790000000000, Track = "Spa", Car = "Ferrari" };
                var save = new Timings();
                for (int i = 0; i < 100; i++) { long t = Stopwatch.GetTimestamp(); uploader.Save(session, code); save.Add((Stopwatch.GetTimestamp() - t) * TickUs); }
                long start = Stopwatch.GetTimestamp();
                uploader.SendAll(code, () => code);
                double sendAll = (Stopwatch.GetTimestamp() - start) * TickUs;
                return new
                {
                    file_vide = new { reached = emptyReached, requetes = emptyRequests, note = "reached=true sans requête = fausse confirmation de connexion" },
                    ecriture_seance = save.Summary(),
                    envoi_100_seances_ms = Math.Round(sendAll / 1000, 1),
                    requetes_envoi = site.Requests - emptyRequests,
                };
            }
            finally { try { Directory.Delete(home, true); } catch { } }
        }

        // ── Synthétique : journal de l'aide au développement (Report.cs) ────────────────────────────────────────────
        static object ReportBench()
        {
            bool was = Report.On;
            Report.On = false;
            var off = new Timings();
            for (int i = 0; i < 100000; i++) { long t = Stopwatch.GetTimestamp(); Report.Log("test", "ligne " + i); off.Add((Stopwatch.GetTimestamp() - t) * TickUs); }
            Report.On = true;
            var on = new Timings();
            long allocated = Allocated();
            for (int i = 0; i < 100000; i++) { long t = Stopwatch.GetTimestamp(); Report.Log("test", "ligne " + i); on.Add((Stopwatch.GetTimestamp() - t) * TickUs); }
            long perLine = (Allocated() - allocated) / 100000;
            Report.On = was;
            return new { coupe = off.Summary(), allume = on.Summary(), allocations_par_ligne_octets = perLine };
        }

        // ── Synthétique : lecture du code de liaison (appelée à chaque accès à plugin.Link) ─────────────────────────
        static object LinkBench()
        {
            string text = new LinkCode { Origin = "https://dev.endurance-manager.app", Token = new string('a', 64) }.ToString();
            var parse = new Timings();
            for (int i = 0; i < 20000; i++) { long t = Stopwatch.GetTimestamp(); LinkCode.Parse(text); parse.Add((Stopwatch.GetTimestamp() - t) * TickUs); }
            return new { parse = parse.Summary() };
        }

        // ── Résumé lisible ──────────────────────────────────────────────────────────────────────────────────────────
        static string Markdown(Dictionary<string, object> result)
        {
            var json = Newtonsoft.Json.Linq.JObject.FromObject(result);
            var md = new StringBuilder();
            var env = json["environnement"];
            md.AppendLine($"# Benchmark {env["etiquette"]} — {env["date_utc"]}");
            md.AppendLine();
            md.AppendLine($"Commit `{env["commit"]}` · {env["systeme"]} · {env["moteur"]} · {env["processeur"]} ({env["coeurs"]} cœurs) · {env["repetitions"]} répétitions.");
            md.AppendLine($"Famille : {env["famille"]}. {env["note"]}");
            foreach (var replay in json["rejeu"])
            {
                md.AppendLine();
                md.AppendLine($"## Rejeu — {replay["seance"]}");
                md.AppendLine();
                md.AppendLine("| Rép. | Lectures | Boucle P50 µs | P95 | P99 | max | CPU 1 cœur % | Alloc/lecture o | GC 0/1/2 | API LMU /h | Recharge /h | Mur msg/h | Mur o/h |");
                md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|");
                int n = 1;
                foreach (var r in replay["repetitions"])
                {
                    var b = r["boucle_principale"];
                    double apiPerHour = r["api_lmu_par_heure"].Children<Newtonsoft.Json.Linq.JProperty>().Sum(p => (double)p.Value);
                    md.AppendLine($"| {n++} | {r["lectures"]} | {b["p50_us"]} | {b["p95_us"]} | {b["p99_us"]} | {b["max_us"]} | {r["cpu_un_coeur_pct"]} | {r["allocations_par_lecture_octets"]} | {r["gc"]["gen0"]}/{r["gc"]["gen1"]}/{r["gc"]["gen2"]} | {apiPerHour} | {r["recharge_lectures_par_heure"]} | {r["mur_equipage"]["messages_par_heure"]} | {r["mur_equipage"]["octets_par_heure"]} |");
                }
                var first = replay["repetitions"].First;
                md.AppendLine();
                md.AppendLine("Modules (1re répétition) :");
                md.AppendLine();
                md.AppendLine("| Module | Appels | Moyenne µs | P99 µs | Max µs | Octets alloués / appel |");
                md.AppendLine("|---|---|---|---|---|---|");
                foreach (Newtonsoft.Json.Linq.JProperty m in first["modules"])
                    if (m.Value.Type == Newtonsoft.Json.Linq.JTokenType.Object)
                        md.AppendLine($"| {m.Name} | {m.Value["n"]} | {m.Value["moyenne_us"]} | {m.Value["p99_us"]} | {m.Value["max_us"]} | {m.Value["octets_alloues_par_appel"]} |");
            }
            md.AppendLine();
            md.AppendLine("## Synthétique");
            md.AppendLine();
            md.AppendLine("```json");
            md.AppendLine(json["synthetique"].ToString(Formatting.Indented));
            md.AppendLine("```");
            return md.ToString();
        }
    }
}
