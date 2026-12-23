// Module « Aide au développement » (ex « Retours de test ») : ce que fait le plugin chez un pilote qui l'essaie, pour continuer le développement.
// Un journal léger (erreurs du plugin, appuis sur les boutons de profil et leur résultat, états des modules quand ils
// changent, chiffres du dash toutes les 5 minutes), écrit à la fin de chaque séance, et « Signaler un problème » : une
// phrase du pilote avec le journal du moment. Les fichiers vont dans Documents\Endurance Manager\Retours ; avec le module
// Site, ils partent tout seuls sur le site (POST /api/combos/plugin/report), hors piste. Coupé, rien n'est noté.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using Newtonsoft.Json;

namespace EnduranceManager.SimHub
{
    public static class Report
    {
        // Set by the plugin from its switch.
        public static volatile bool On;
        public static string Version = "";
        const int Kept = 3000, SignalLines = 400, MaxBytes = 240 * 1024;
        static readonly object gate = new object();
        static List<object[]> lines = new List<object[]>();
        static readonly Dictionary<string, string> states = new Dictionary<string, string>();
        static readonly Dictionary<string, int> errors = new Dictionary<string, int>();
        static HttpClient client = new HttpClient(new Perf.SiteHandler(null)) { Timeout = TimeSpan.FromSeconds(30) };
        static DateTime opened = DateTime.Now;

        // Tests set their own folder.
        public static string FolderOverride;
        public static string Folder => FolderOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Endurance Manager", "Retours");
        // The client the reports go through (tests: a pretend site).
        public static HttpMessageHandler Transport { set => client = new HttpClient(new Perf.SiteHandler(value)) { Timeout = TimeSpan.FromSeconds(30) }; }
        static string Waiting => Path.Combine(Folder, "a envoyer");
        static string Sent => Path.Combine(Folder, "envoyes");
        public static string LastSent { get; private set; }

        static double Clock => Math.Round((DateTime.Now - opened).TotalSeconds, 1);

        // Keys, link codes, relay passes and the Windows user name never go into a report (0.3.0).
        static readonly System.Text.RegularExpressions.Regex Secrets = new System.Text.RegularExpressions.Regex(
            @"EMCOMBO1 \S+ \S+ EMCOMBO1|(?<=[?&]pass=)[^&\s""']+|(?<=Bearer )\S+|\b[a-fA-F0-9]{64}\b|(?<=\\Users\\)[^\\/:*?""<>|\s]+|(?<=/Users/)[^/\s]+",
            System.Text.RegularExpressions.RegexOptions.Compiled);
        public static string Clean(string text) => string.IsNullOrEmpty(text) ? text : Secrets.Replace(text, m =>
            m.Value.StartsWith("EMCOMBO1") ? "[code de liaison]" : m.Value.Length == 64 ? "[jeton]" : m.Value == Environment.UserName || m.Index > 0 && (text[m.Index - 1] == '\\' || text[m.Index - 1] == '/') ? "[pilote]" : "[masqué]");

        // The link reports belong to (its QueueId), set by the plugin: a report written now goes to that link only.
        public static Func<LinkCode> Destination = () => null;
        // Called with the site's answer to each report sent (LinkCheck.Heard).
        public static Action<LinkCode, System.Net.HttpStatusCode, string> Heard;

        // One line: when (seconds since the journal opened), what, and the text.
        public static void Log(string what, string text)
        {
            if (!On) return;
            text = Clean(text);
            lock (gate)
            {
                lines.Add(new object[] { Clock, DateTime.Now.ToString("HH:mm:ss"), what, text });
                if (lines.Count > Kept) lines.RemoveRange(0, lines.Count - Kept);
            }
        }

        // An error the plugin went past: each kind once in full, then only counted.
        // Always noted on this PC too (ErrorJournal.cs), even with the module off.
        public static void Error(string where, Exception e)
        {
            if (e == null) return;
            ErrorJournal.Error(where, e);
            if (!On) return;
            string key = where + ":" + e.GetType().Name + ":" + e.Message;
            int seen;
            lock (gate)
            {
                // At most 200 kinds kept: a message that changes every time is counted under one line, never a growing list.
                if (!errors.ContainsKey(key) && errors.Count >= 200) key = where + ":autres";
                errors.TryGetValue(key, out seen); errors[key] = seen + 1;
            }
            if (seen == 0) Log("erreur", where + " : " + e.GetType().Name + " " + e.Message + " " + e.StackTrace?.Split('\n').FirstOrDefault()?.Trim());
        }

        // A state written when it changes (game, link, modules, mur, profiles, command engine).
        public static void State(string name, string value)
        {
            if (!On) return;
            value = value ?? "";
            lock (gate)
            {
                if (states.TryGetValue(name, out var before) && before == value) return;
                states[name] = value;
            }
            Log(name, value);
        }

        // The dash's figures at one moment, as the dash reads them.
        public static void Figures(IEnumerable<KeyValuePair<string, object>> values)
        {
            if (!On) return;
            Log("chiffres", JsonConvert.SerializeObject(values.Where(x => x.Value != null && !(x.Value is string text && text == "")).ToDictionary(x => x.Key, x => x.Value)));
        }

        // The session's journal to a file, then a fresh journal. Nothing new since the last one: nothing written.
        public static void Close(string why, object modules)
        {
            if (!On) return;
            List<object[]> taken;
            Dictionary<string, int> counted;
            lock (gate)
            {
                if (lines.Count == 0) return;
                taken = lines; lines = new List<object[]>();
                counted = new Dictionary<string, int>(errors); errors.Clear();
                opened = DateTime.Now;
            }
            Write("journal", why, new { modules, errors = counted, lines = Fit(taken) });
        }

        // « Signaler un problème »: the pilot's sentence with the latest lines, sent at once when the site is there.
        public static void Signal(string note, object modules)
        {
            List<object[]> taken;
            lock (gate) taken = lines.Skip(Math.Max(0, lines.Count - SignalLines)).ToList();
            Write("signal", note, new { modules, states = Copy(), lines = Fit(taken) });
        }

        static Dictionary<string, string> Copy() { lock (gate) return new Dictionary<string, string>(states); }

        // Under the site's size limit: the oldest lines go first.
        static List<object[]> Fit(List<object[]> taken)
        {
            while (taken.Count > 1 && Encoding.UTF8.GetByteCount(JsonConvert.SerializeObject(taken)) > MaxBytes) taken = taken.Skip(taken.Count / 4).ToList();
            return taken;
        }

        static string Queue(LinkCode code) => Path.Combine(Waiting, code?.QueueId ?? "sans-liaison");
        static string RefusedFolder => Path.Combine(Folder, "refuses");
        const int MaxWaiting = 200, MaxKept = 100, Days = 30;

        // Written aside then renamed (never read half written), in the folder of the link of the moment.
        static void Write(string kind, string note, object data)
        {
            try
            {
                string queue = Queue(Destination?.Invoke());
                Directory.CreateDirectory(queue);
                string file = Path.Combine(queue, $"{DateTime.Now:yyyy-MM-dd HH-mm-ss} {kind} {Guid.NewGuid().ToString("N").Substring(0, 6)}.json");
                File.WriteAllText(file + ".tmp", Clean(JsonConvert.SerializeObject(new { kind, version = Version, note = note ?? "", data }, Formatting.Indented)));
                File.Move(file + ".tmp", file);
                Trim(queue, MaxWaiting);
            }
            catch { }
        }

        // At most max files in a folder (the oldest go first), and none older than 30 days.
        static void Trim(string folder, int max)
        {
            try
            {
                if (!Directory.Exists(folder)) return;
                var files = Directory.GetFiles(folder, "*.json").OrderBy(x => x, StringComparer.Ordinal).ToList();
                foreach (var old in files.Take(Math.Max(0, files.Count - max)).Concat(files.Where(x => File.GetLastWriteTime(x) < DateTime.Now.AddDays(-Days))).Distinct())
                {
                    File.Delete(old);
                    if (File.Exists(old + ".txt")) File.Delete(old + ".txt");
                }
            }
            catch { }
        }

        // Reports from before 0.3.0 (directly in « a envoyer »): their link is unknown, so they are never sent; kept
        // aside 30 days, visible and deletable.
        public static void Migrate()
        {
            try
            {
                if (!Directory.Exists(Waiting)) return;
                var loose = Directory.GetFiles(Waiting, "*.json");
                if (loose.Length == 0) return;
                string unbound = Queue(null);
                Directory.CreateDirectory(unbound);
                foreach (var file in loose) File.Move(file, Path.Combine(unbound, Path.GetFileName(file)));
            }
            catch { }
        }

        public static int WaitingCount => Count(Queue(Destination?.Invoke()));
        // Reports kept for another link or none: never sent with this one.
        public static int HeldCount
        {
            get
            {
                try
                {
                    string current = Queue(Destination?.Invoke());
                    return Directory.Exists(Waiting) ? Directory.GetDirectories(Waiting).Where(d => d != current).Sum(Count) : 0;
                }
                catch { return 0; }
            }
        }
        public static int RefusedCount => Count(RefusedFolder);
        public static string LastRefusal { get; private set; }
        static int Count(string folder) { try { return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json").Length : 0; } catch { return 0; } }

        // « Supprimer mes rapports »: everything written by the module on this PC goes (waiting, refused, sent).
        public static void DeleteAll()
        {
            lock (gate) { lines.Clear(); errors.Clear(); }
            foreach (var folder in new[] { Waiting, Sent, RefusedFolder })
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch { }
            LastRefusal = null;
        }

        // The files waiting for this link, to its site, oldest first; only while the module is on. Sent ones are kept
        // 30 days; refused ones (400, 413) aside with the reason, at most 100, 30 days.
        public static void SendAll(LinkCode code)
        {
            if (!On || code == null) return;
            string queue = Queue(code);
            if (!Directory.Exists(queue)) return;
            foreach (var file in Directory.GetFiles(queue, "*.json").OrderBy(x => x, StringComparer.Ordinal))
            {
                try
                {
                    var request = new HttpRequestMessage(HttpMethod.Post, code.Origin + "/api/combos/plugin/report")
                    { Content = new StringContent(File.ReadAllText(file), Encoding.UTF8, "application/json") };
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", code.Token);
                    using (request)
                    using (var response = client.SendAsync(request).GetAwaiter().GetResult())
                    {
                        int status = (int)response.StatusCode;
                        string reason = null;
                        try { reason = (string)Newtonsoft.Json.Linq.JObject.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult())["error"]; } catch { }
                        Heard?.Invoke(code, response.StatusCode, reason);
                        if (status == 400 || status == 413)
                        {
                            Directory.CreateDirectory(RefusedFolder);
                            string target = Path.Combine(RefusedFolder, Path.GetFileName(file));
                            File.Move(file, target);
                            LastRefusal = DateTime.Now.ToString("dd/MM HH:mm") + " · erreur " + status + (reason == null ? "" : " : " + reason);
                            File.WriteAllText(target + ".txt", LastRefusal);
                            Trim(RefusedFolder, MaxKept);
                            continue;
                        }
                        if (!response.IsSuccessStatusCode) return;
                    }
                    Directory.CreateDirectory(Sent);
                    File.Move(file, Path.Combine(Sent, Path.GetFileName(file)));
                    LastSent = DateTime.Now.ToString("HH:mm");
                }
                catch { return; }
            }
            Trim(Sent, MaxKept);
        }
    }
}
