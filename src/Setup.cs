// Le suivi de configuration de l'accueil (0.3.0) : ce que le plugin ne peut pas vérifier tout seul (un dash placé dans
// Dash Studio, des boutons essayés dans LMU, un profil importé dans Stream Deck) est confirmé par le pilote, et gardé
// dans les réglages du plugin (Settings.Setup), plus seulement dans la mémoire de l'écran.
// Une confirmation porte sa date et, quand il y en a un, ce qu'elle concerne (l'empreinte du profil Stream Deck
// exporté) : si cette chose change, la confirmation est « à refaire ». « Repartir de zéro » et « Retirer les touches »
// effacent la confirmation des boutons.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public static class SetupMarks
    {
        // dash: affichage placé · bb: boutons essayés dans LMU · deck: le pilote utilise un Stream Deck (sinon aucune
        // étape Stream Deck) · deckImported / deckTested: profil importé, touches essayées · mur: mur ouvert et vérifié.
        public static readonly string[] Keys = { "dash", "bb", "deck", "deckImported", "deckTested", "mur" };

        // Choice is separate from the explicit real-LMU test confirmation. Never infer a test from associations.
        public static bool ValidCommandMethod(string method) => method=="keep" || method=="reset" || method=="existing";
        public static string CommandMethod(IDictionary<string,string> marks)
        {
            string chosen=Context(marks,"bbMethod");
            return ValidCommandMethod(chosen)?chosen:Has(marks,"bb")?"existing":null;
        }

        // "2026-11-28 23:10|contexte"
        public static string Mark(string context = null, DateTime? at = null) => (at ?? DateTime.Now).ToString("yyyy-MM-dd HH:mm") + "|" + (context ?? "");

        public static bool Has(IDictionary<string, string> marks, string key) => marks != null && marks.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v);

        public static string Date(IDictionary<string, string> marks, string key) => Has(marks, key) ? marks[key].Split('|')[0] : null;

        public static string Context(IDictionary<string, string> marks, string key)
        {
            if (!Has(marks, key)) return null;
            int bar = marks[key].IndexOf('|');
            return bar < 0 ? "" : marks[key].Substring(bar + 1);
        }

        // Confirmed for something that has changed since (the context is known and different).
        public static bool Stale(IDictionary<string, string> marks, string key, string current)
        {
            string was = Context(marks, key);
            return was != null && was != "" && current != null && was != current;
        }

        public static object State(IDictionary<string, string> marks, string deckProfile)
        {
            var result = new Dictionary<string, object>();
            foreach (var key in Keys)
            {
                if (!Has(marks, key)) continue;
                bool stale = (key == "deckImported" || key == "deckTested") && Stale(marks, key, deckProfile);
                result[key] = new { at = Date(marks, key), stale };
            }
            return result;
        }
    }

    // Ce que ce PC a pour le Stream Deck, lu seulement sur la page Stream Deck (quelques fichiers, aucun réseau).
    public static class DeckCheck
    {
        public const string DynamicButton = "com.wotever.simhubdynamicbutton.sdPlugin";

        // Folders replaced by the tests.
        public static string ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        public static string ProgramFiles64 = Environment.GetEnvironmentVariable("ProgramW6432");
        public static string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        public static string Documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        public static Func<bool> Running = () => { try { return Process.GetProcessesByName("StreamDeck").Length > 0; } catch { return false; } };
        internal static Func<string, string> ReadVersion = Version;

        public static string ExportFolder => Path.Combine(Documents, "Endurance Manager");
        public static string ExportedFile(DeckSize size, string pack = null) => Path.Combine(ExportFolder, pack == null ? size.File : size.FileFor(pack));

        // The exported profile's fingerprint (12 hex), null when not exported yet.
        public static string Fingerprint(DeckSize size, string pack = null)
        {
            try { string file = ExportedFile(size, pack); return File.Exists(file) ? UpdateTrust.Sha256File(file).Substring(0, 12) : null; } catch { return null; }
        }

        // What the pilot confirms (« importé », « essayé ») is about the profiles installed or exported here.
        public static string ProfileFingerprint()
        {
            var prints = DeckSize.All.Select(s => DeckInstall.InstalledStamp(DeckInstall.Ours(s).FirstOrDefault()).Fingerprint ?? Fingerprint(s)).Where(p => p != null).ToArray();
            return prints.Length == 0 ? null : string.Concat(prints.Select(p => p.Substring(0, 12 / prints.Length)));
        }

        // The fingerprint of the profiles this version of the plugin carries, a line each (written at build time, EmpreinteStreamDeck.targets).
        static readonly Lazy<Dictionary<string, string>> carried = new Lazy<Dictionary<string, string>>(() =>
        {
            using (var stream = typeof(DeckCheck).Assembly.GetManifestResourceStream("empreinte-streamdeck.txt"))
                return stream == null ? new Dictionary<string, string>() : new StreamReader(stream).ReadToEnd().Split('\n').Select(l => l.Trim().Split(' ')).Where(l => l.Length == 2).ToDictionary(l => l[0], l => l[1]);
        });
        public static string Carried(DeckSize size, string pack = null)
        {
            string key = string.Equals(pack, "essentiel", StringComparison.OrdinalIgnoreCase) ? size.Key + "-essentiel" : size.Key;
            return carried.Value.TryGetValue(key, out var print) ? print : null;
        }
        public static bool AnyNew() => DeckSize.All.Any(size => DeckInstall.IsOutdated(size, DeckInstall.Ours(size).FirstOrDefault()));

        public static string Exported(DeckSize size, string pack = null)
        {
            try { string file = ExportedFile(size, pack); return File.Exists(file) ? File.GetLastWriteTime(file).ToString("dd/MM HH:mm") : null; } catch { return null; }
        }

        // A new profile came with an update (Nathan, 27/12/2026): the pilot exported one, and this version carries another.
        // Never exported (no Stream Deck), or unknown: nothing to say.
        public static bool NewProfile(string exportedPrint, string carriedPrint) =>
            !string.IsNullOrEmpty(exportedPrint) && !string.IsNullOrEmpty(carriedPrint) && !string.Equals(exportedPrint, carriedPrint, StringComparison.OrdinalIgnoreCase);

        static string FindStreamDeckExe()
        {
            foreach (var root in new[] { ProgramFiles64, ProgramFiles })
            {
                if (string.IsNullOrEmpty(root)) continue;
                foreach (var folder in new[] { "StreamDeck", "Stream Deck" })
                {
                    string exe = Path.Combine(root, "Elgato", folder, "StreamDeck.exe");
                    if (File.Exists(exe)) return exe;
                }
            }
            return null;
        }

        public static object State(string simhubFolder)
        {
            string exe = FindStreamDeckExe();
            bool running = Running();
            string app = exe == null ? null : ReadVersion(exe);
            if (app == null && running) app = RunningVersion();
            string plugin = null;
            try
            {
                string manifest = Path.Combine(AppData, "Elgato", "StreamDeck", "Plugins", DynamicButton, "manifest.json");
                if (File.Exists(manifest)) plugin = (string)JObject.Parse(File.ReadAllText(manifest))["Version"] ?? "installée";
            }
            catch { plugin = "installée"; }
            string simhub = simhubFolder == null ? null : SimHubVersion(Path.Combine(simhubFolder, "SimHubWPF.exe"));
            string installer = simhubFolder == null ? null : Path.Combine(simhubFolder, "_Addons", "StreamDeckPlugins", "com.wotever.simhubdynamicbutton.streamDeckPlugin");
            return new
            {
                app,
                appOk = AtLeast(app, 7, 6),
                running,
                plugin,
                simhub,
                simhubOk = AtLeast(simhub, 9, 13, 6),
                installer = installer != null && File.Exists(installer),
                sizes = DeckInstall.State(),
            };
        }

        static string RunningVersion()
        {
            try { foreach (var process in Process.GetProcessesByName("StreamDeck")) using (process) { try { var version = ReadVersion(process.MainModule.FileName); if (version != null) return version; } catch { } } } catch { }
            return null;
        }
        public static string KnownSimHubVersion(string product, string file)
        {
            foreach (var raw in new[] { product, file })
            {
                var v = (raw ?? "").Split(' ', '+')[0];
                if (System.Version.TryParse(v, out var parsed) && parsed.Major >= 6) return v;
            }
            return null;
        }
        static string SimHubVersion(string exe)
        {
            try { if (!File.Exists(exe)) return null; var info = FileVersionInfo.GetVersionInfo(exe); return KnownSimHubVersion(info.ProductVersion, info.FileVersion); } catch { return null; }
        }

        static string Version(string exe)
        {
            try
            {
                if (!File.Exists(exe)) return null;
                var info = FileVersionInfo.GetVersionInfo(exe);
                return (info.ProductVersion ?? info.FileVersion ?? "").Split(' ', '+')[0];
            }
            catch { return null; }
        }

        // null (not found) is not « too old »: unknown.
        public static bool? AtLeast(string version, params int[] min)
        {
            if (string.IsNullOrEmpty(version)) return null;
            var parts = version.Split('.').Select(p => int.TryParse(new string(p.TakeWhile(char.IsDigit).ToArray()), out int n) ? n : 0).ToArray();
            for (int i = 0; i < min.Length; i++)
            {
                int have = i < parts.Length ? parts[i] : 0;
                if (have != min[i]) return have > min[i];
            }
            return true;
        }
    }
}
