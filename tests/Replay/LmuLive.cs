// « Replay lmu [secondes] [dossier LMU] » : à lancer après une mise à jour de LMU, en piste. Lit la mémoire du jeu dix
// fois par seconde avec le code du plugin et dit ce que la garde en pense, compare la version au jeu installé, puis lit
// une fois chaque route utilisée (GET seulement). Ne change rien au jeu. Outil de développement, pas dans les zips.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Net.Http;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub.Replay
{
    static class LmuLive
    {
        // The routes the plugin reads, with the fields it needs (none: any answer).
        static readonly (string Path, string[] Fields)[] Routes =
        {
            ("rest/sessions/GetGameState", new[] { "PitEntryDist", "PitState" }), ("rest/strategy/pitstop-estimate", new[] { "total" }),
            ("rest/garage/getVehicleCondition", new[] { "suspensionDamage" }), ("rest/watch/sessionInfo", new[] { "session", "trackName" }),
            ("rest/sessions/weather", new string[0]), ("rest/sessions", new string[0]), ("navigation/GetLoadingScreen", new[] { "selectedCar", "trackInfo" }),
            ("rest/garage/UIScreen/TireManagement", new[] { "expectedUsage", "optimalCompoundConditions" }), ("rest/garage/UIScreen/RepairAndRefuel", new[] { "pitStopTimes", "currentWeather" }),
            ("rest/garage/UIScreen/CarSetupOverview", new string[0]), ("rest/garage/summary", new[] { "activeSetup" }),
            ("rest/garage/PitMenu/receivePitMenu", new[] { "name", "currentSetting", "settings" }), ("rest/watch/standings", new[] { "slotID", "carNumber" }), ("rest/strategy/usage", new string[0])
        };

        public static int Run(int seconds, string folder)
        {
            var guard = new LmuGuard();
            bool fine = true;
            try
            {
                using (var memory = MemoryMappedFile.OpenExisting(LmuMemory.Name, MemoryMappedFileRights.Read))
                using (var view = memory.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                {
                    Console.WriteLine("Mémoire : " + view.Capacity + " octets (" + LmuMemory.Size + " lus)");
                    if (view.Capacity < LmuMemory.Size) { Console.WriteLine("TROP COURTE"); return 1; }
                    var buffer = new byte[LmuMemory.Size];
                    var read = new List<double>(); var check = new List<double>(); var layout = new List<double>();
                    var states = new Dictionary<string, int>(); var layouts = new Dictionary<string, int>();
                    for (int i = 0; i < seconds * 10; i++)
                    {
                        view.ReadArray(0, buffer, 0, buffer.Length);
                        long t0 = Stopwatch.GetTimestamp();
                        bool ok = LmuMemory.Read(buffer, out var s);
                        long t1 = Stopwatch.GetTimestamp();
                        bool usable = guard.Check(buffer, ok, s);
                        long t2 = Stopwatch.GetTimestamp();
                        string state = guard.State + (usable ? "" : " refusée : " + guard.Reason);
                        states[state] = states.TryGetValue(state, out int n) ? n + 1 : 1;
                        read.Add((t1 - t0) * 1e6 / Stopwatch.Frequency); check.Add((t2 - t1) * 1e6 / Stopwatch.Frequency);
                        // What an unknown version would have to prove, tried on this one too.
                        if (ok && s.Realtime)
                        {
                            long t3 = Stopwatch.GetTimestamp();
                            string proof = LmuGuard.Layout(buffer, s) ?? "prouvée";
                            layout.Add((Stopwatch.GetTimestamp() - t3) * 1e6 / Stopwatch.Frequency);
                            layouts[proof] = layouts.TryGetValue(proof, out n) ? n + 1 : 1;
                        }
                        Thread.Sleep(100);
                    }
                    Console.WriteLine("Version : " + guard.VersionText + " (" + guard.Version + ")" + (guard.VersionKnown ? ", vérifiée" : ", NON VÉRIFIÉE"));
                    fine &= guard.VersionKnown && guard.Rejected * 50 <= seconds * 10;
                    foreach (var p in states) Console.WriteLine("  " + p.Value + " lectures : " + p.Key);
                    foreach (var p in layouts) Console.WriteLine("  disposition " + p.Key + " : " + p.Value);
                    // A reading or two as the car appears may not hold yet.
                    fine &= layouts.Where(p => p.Key != "prouvée").Sum(p => p.Value) * 50 <= layouts.Values.Sum();
                    Show("LmuMemory.Read", read); Show("garde, version connue", check); Show("garde, preuve d'une version inconnue", layout);
                }
                if (folder != null)
                {
                    string exe = Path.Combine(folder, "Le Mans Ultimate.exe");
                    Console.WriteLine("Jeu installé : " + FileVersionInfo.GetVersionInfo(exe).FileVersion);
                    foreach (var f in Directory.GetFiles(Path.Combine(folder, "Support", "SharedMemoryInterface"), "*.hpp"))
                        using (var sha = System.Security.Cryptography.SHA256.Create()) Console.WriteLine("  " + Path.GetFileName(f) + " " + BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(f))).Replace("-", "").ToLowerInvariant());
                }
            }
            catch (FileNotFoundException) { Console.WriteLine("LMU n'est pas lancé."); return 1; }
            using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
                foreach (var (path, fields) in Routes)
                    try
                    {
                        var clock = Stopwatch.StartNew();
                        var json = JToken.Parse(client.GetStringAsync("http://127.0.0.1:6397/" + path).GetAwaiter().GetResult());
                        var first = json is JArray list ? list.FirstOrDefault() as JObject : json as JObject;
                        var missing = fields.Where(f => first?[f] == null).ToList();
                        fine &= missing.Count == 0;
                        Console.WriteLine((missing.Count == 0 ? "OK    " : "ÉCART ") + path + " " + clock.ElapsedMilliseconds + " ms" + (missing.Count > 0 ? " : manque " + string.Join(", ", missing) : ""));
                    }
                    catch (Exception e) { fine = false; Console.WriteLine("ÉCHEC " + path + " : " + e.Message); }
            Console.WriteLine(fine ? "Tout correspond." : "Des écarts : voir docs/compatibilite-lmu.md.");
            return fine ? 0 : 1;
        }

        static void Show(string what, List<double> us)
        {
            if (us.Count == 0) return;
            us.Sort();
            Console.WriteLine($"  {what} : moyenne {us.Average():0.0} µs, p50 {us[us.Count / 2]:0.0}, p95 {us[us.Count * 95 / 100]:0.0}, p99 {us[us.Count * 99 / 100]:0.0}");
        }
    }
}
