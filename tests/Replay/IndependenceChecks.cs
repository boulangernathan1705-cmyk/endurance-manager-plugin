// Indépendance du plugin (consolidation 0.5) : plus aucune adresse Lovely Sim Racing, aucune adresse réseau hors de
// la liste connue (jeu en local, site Endurance Manager), les 8 chiffres de course alimentés par Lovely retirés, et
// l'ancien cache Lovely effacé sans toucher au reste.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
namespace EnduranceManager.SimHub.Replay
{
    static class IndependenceChecks
    {
        // The race figures that came from Lovely's sheets, removed on purpose (docs/credits.md).
        public static readonly string[] RetiredCourseNames =
        {
            "Course.Piste.NomFichier", "Course.Piste.NombreVirages", "Course.Piste.Segment.Nom", "Course.Piste.Segment.NumeroTexte",
            "Course.Stands.TempsReference.DriveThrough", "Course.Stands.TempsReference.StopAndGo", "Course.Stands.TempsReference.Arret",
            "Course.Moteur.RegimeLimiteRapport_tr_min",
        };
        // Every address the plugin's code may name: the game's local API, this PC, our site, the SVG namespace.
        static readonly string[] KnownHosts = { "localhost", "127.0.0.1", "endurance-manager.app", "dev.endurance-manager.app", "www.w3.org" };

        public static bool Run()
        {
            bool ok = true;
            void Is(bool c, string what) { if (!c) { ok = false; Console.WriteLine("      écart : " + what); } }

            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Replay.csproj"))) dir = dir.Parent;
            string src = dir == null ? null : Path.GetFullPath(Path.Combine(dir.FullName, "..", "..", "src"));
            Is(src != null && Directory.Exists(src), "sources du plugin introuvables");
            if (src != null && Directory.Exists(src))
            {
                var code = Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories)
                    .Where(f => !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) && !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
                    .Where(f => Regex.IsMatch(f, @"\.(cs|html|js|mjs|json|cmd|ps1|csproj)$", RegexOptions.IgnoreCase)).ToArray();
                Is(code.Length > 50, "sources du plugin : trop peu de fichiers lus (" + code.Length + ")");
                foreach (var file in code)
                {
                    string text = File.ReadAllText(file), name = file.Substring(src.Length + 1);
                    Is(!Regex.IsMatch(text, @"lovely-sim-racing|lovely-(track|car)-data", RegexOptions.IgnoreCase), "adresse Lovely dans " + name);
                    foreach (Match m in Regex.Matches(text, @"https?://([A-Za-z0-9.-]+)"))
                        Is(KnownHosts.Contains(m.Groups[1].Value.ToLowerInvariant()), "adresse réseau inconnue dans " + name + " : " + m.Value);
                }
                // Mechanisms retired during the 0.5 consolidation: never back (docs/credits.md, docs/neored.md, docs/identite-em.md).
                foreach (var gone in new[] { "LovelyData.cs", "TrackCarData.cs", "Lovely.cs", "WallDash.cs", "Companion.cs", "Convertir un dash NeoRed.ps1", "RoleNames.cs" })
                    Is(!File.Exists(Path.Combine(src, gone)), "mécanisme retiré revenu : src/" + gone);
            }
            Is(Type.GetType("EnduranceManager.SimHub.LovelyData") == null && Type.GetType("EnduranceManager.SimHub.ITrackCarData") == null, "types Lovely encore compilés");
            var published = Course.Properties.Select(p => p.Name).ToArray();
            Is(!RetiredCourseNames.Any(published.Contains), "chiffre de course alimenté par Lovely encore publié");

            // The old cache: only the files 0.4.x wrote there, then the folder if empty; anything else stays.
            string home = Path.Combine(Path.GetTempPath(), "em-lovely-" + Guid.NewGuid().ToString("N"));
            try
            {
                Is(LovelyCacheCleanup.Remove(home) == 0, "cache absent : rien à faire");
                string cache = Path.Combine(home, "lovely");
                Directory.CreateDirectory(cache);
                File.WriteAllText(Path.Combine(home, "laps.json"), "{}");
                foreach (var f in new[] { "track-manifest.json", "car-manifest.json", "track-lmu-imola.json", "car-lmu-oreca07.json" }) File.WriteAllText(Path.Combine(cache, f), "{}");
                Is(LovelyCacheCleanup.Remove(home) == 4 && !Directory.Exists(cache) && File.Exists(Path.Combine(home, "laps.json")), "cache Lovely : 4 fichiers et le dossier retirés, le reste gardé");
                Directory.CreateDirectory(cache);
                File.WriteAllText(Path.Combine(cache, "track-x.json"), "{}");
                File.WriteAllText(Path.Combine(cache, "notes.txt"), "à moi");
                Is(LovelyCacheCleanup.Remove(home) == 1 && File.Exists(Path.Combine(cache, "notes.txt")) && Directory.Exists(cache), "cache Lovely : fichier inconnu gardé, dossier gardé");
                Directory.CreateDirectory(Path.Combine(cache, "sous-dossier"));
                File.WriteAllText(Path.Combine(cache, "car-y.json"), "{}");
                Is(LovelyCacheCleanup.Remove(home) == 0 && File.Exists(Path.Combine(cache, "car-y.json")), "cache Lovely : sous-dossier présent, rien touché");
            }
            finally { try { Directory.Delete(home, true); } catch { } }

            Console.WriteLine((ok ? "OK    " : "ÉCHEC ") + "Indépendance : aucune adresse Lovely ni inconnue, 8 chiffres Lovely retirés, ancien cache effacé sans toucher au reste");
            return ok;
        }
    }
}
