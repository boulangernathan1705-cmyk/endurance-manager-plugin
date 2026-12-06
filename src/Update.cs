// Mise à jour du plugin, toute dans SimHub (22/11/2026, maquette validée par Nathan) : le site publie la dernière version
// (/downloads/simhub/v0/plugin.json : version, taille, empreinte, changements ; la DLL à côté). Une petite fenêtre
// (ecran/index.html) l'annonce dans le plugin avec ses changements ; « Mettre à jour » télécharge la DLL, la vérifie, la met à la place
// de celle de SimHub (Windows laisse renommer une DLL chargée), puis SimHub se ferme et revient tout seul. Aucune fenêtre
// noire ; Windows demande les droits seulement si le dossier de SimHub l'exige. Jamais pendant que le pilote roule.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public class Updater
    {
        readonly HttpClient client;
        readonly string folder;
        readonly IDictionary<string, (string X, string Y)> keys;
        DateTime checkedAt = DateTime.MinValue;
        int busy, installing;

        public static readonly Version Current = typeof(Updater).Assembly.GetName().Version;
        // The public site, for the links of the screen (never an update source chosen by the link code any more).
        public const string PublicSite = UpdateTrust.StableSite;
        public const string Channel = UpdateTrust.Folder;
        public const string DllName = "EnduranceManager.SimHub.dll";
        // « 2.6.0 (abc1234) »: the version and the commit it was built from, one build told from another.
        public static string Build
        {
            get
            {
                string commit = Commit;
                return Current.ToString(3) + (BuildEdition.Developer ? " DEV" : "") + (commit.Length > 0 ? " (" + (commit.Length > 7 ? commit.Substring(0, 7) : commit) + ")" : "");
            }
        }

        // The commit the DLL was built from (CI: GITHUB_SHA), "" for a local build.
        public static string Commit
        {
            get
            {
                string info = (typeof(Updater).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false) is object[] a && a.Length > 0
                    ? ((System.Reflection.AssemblyInformationalVersionAttribute)a[0]).InformationalVersion : null) ?? "";
                int plus = info.IndexOf('+');
                return plus > 0 ? info.Substring(plus + 1) : "";
            }
        }

        // One line of « Ce qui change » (src/changements.json): nouveau, mieux or corrige; the page of the plugin's screen
        // where it is (index.html, PAGES), or null.
        public class Change
        {
            public string Type { get; set; }
            public string Text { get; set; }
            public string Page { get; set; }
        }

        // The latest version on the site, when it is newer than this one, and what it changes.
        public Version Available { get; private set; }
        public List<Change> Changes { get; private set; } = new List<Change>();
        // A newer version exists but cannot be installed from here (keys set, no valid signature): to install by hand.
        public volatile bool ManualOnly;
        // While « Mettre à jour » runs: "telechargement", then "redemarrage". Error: why it stopped (nothing was changed).
        public volatile string Phase;
        public volatile string Error;
        public volatile bool CheckSucceeded;
        public volatile string CheckError;
        // The previous version kept by the last update, to go back to it (« Revenir à la version précédente »).
        public string Backup => Path.Combine(folder, "precedente", DllName);
        // After an update: did the DLL SimHub loaded match the one expected? null when there was no update to check.
        public static string LastInstall { get; private set; }

        // transport and keys: for the tests.
        public Updater(string home, HttpMessageHandler transport = null, IDictionary<string, (string X, string Y)> keys = null)
        {
            folder = Path.Combine(home, "update");
            this.keys = keys ?? UpdateTrust.Production;
            // No redirect is followed: an update comes from the official site itself, or not at all.
            client = new HttpClient(new Perf.SiteHandler(transport)) { Timeout = TimeSpan.FromSeconds(60) };
        }

        // The pictures of the screen (tests/Preview): a version as if the site gave it.
        public void Pretend(Version version, List<Change> changes) { Available = version; Changes = changes; }

        static Version Full(Version version) => UpdateTrust.Full(version);

        public static List<Change> Read(JToken list) => (list as JArray ?? new JArray()).OfType<JObject>()
            .Select(c => new Change { Type = (string)c["type"] ?? "mieux", Text = (string)c["text"] ?? "", Page = (string)c["page"] })
            .Where(c => c.Text.Length > 0).ToList();


        // One file of the update folder, from an allowed site only, no redirect, at most max bytes.
        byte[] Fetch(string url, long max)
        {
            var uri = new Uri(url);
            if (!UpdateTrust.Allowed(uri)) throw new UpdateRefused("source de mise à jour non autorisée");
            using (var response = client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
            {
                int status = (int)response.StatusCode;
                if (status >= 300 && status < 400) throw new UpdateRefused("redirection refusée");
                if (status == 404) throw new FileNotFoundException("absent du site");
                if (!response.IsSuccessStatusCode) throw new HttpRequestException("erreur " + status);
                if (response.Content.Headers.ContentLength > max) throw new UpdateRefused("fichier trop gros");
                using (var stream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                using (var memory = new MemoryStream())
                {
                    var buffer = new byte[81920];
                    int n;
                    while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        memory.Write(buffer, 0, n);
                        if (memory.Length > max) throw new UpdateRefused("fichier trop gros");
                    }
                    return memory.ToArray();
                }
            }
        }

        // The signed manifest of the official site, verified (UpdateTrust.Verify). Without any trusted key (Nathan's choice,
        // 01/12/2026: « faire confiance au site »), plugin.json of the allowed site stands for it: version, size and
        // fingerprint are still checked against the DLL downloaded, on disk and in SimHub's folder.
        UpdateTrust.Manifest Manifest(string site, out List<Change> changes)
        {
            if (keys == null || keys.Count == 0)
            {
                var info = JObject.Parse(Encoding.UTF8.GetString(Fetch(site + Channel + "plugin.json", UpdateTrust.MaxManifest)).TrimStart('\uFEFF'));
                var announced = UpdateTrust.FromSite(info);
                changes = Read(info["changes"]);
                return announced;
            }
            string envelope = Encoding.UTF8.GetString(Fetch(site + Channel + "manifeste.json", UpdateTrust.MaxManifest)).TrimStart('\uFEFF');
            var manifest = UpdateTrust.Verify(envelope, keys);
            var payload = JObject.Parse(Encoding.UTF8.GetString(Convert.FromBase64String((string)JObject.Parse(envelope)["payload"]))) ;
            changes = Read(payload["changes"]);
            return manifest;
        }

        // At most once an hour, aside: a slow site never holds up anything. Never throws.
        public void Check(LinkCode code, bool force = false)
        {
            if(BuildEdition.Developer){ CheckError = "Canal DEV : installer uniquement le ZIP DEV de GitHub."; CheckSucceeded=true; return; }
            if (!force && DateTime.Now - checkedAt < TimeSpan.FromHours(1)) return;
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            checkedAt = DateTime.Now;
            ThreadPool.QueueUserWorkItem(_ => { try { CheckNow(code); } finally { busy = 0; } });
        }

        // The check itself (also for the tests, on the calling thread).
        public void CheckNow(LinkCode code)
        {
            if(BuildEdition.Developer){ CheckError = "Canal DEV : installer uniquement le ZIP DEV de GitHub."; CheckSucceeded=true; return; }
            string site = PublicSite;
            try
            {
                try
                {
                    var manifest = Manifest(site, out var changes);
                    bool newer = Full(manifest.Version) > Full(Current);
                    Changes = newer ? changes : new List<Change>();
                    Available = newer ? manifest.Version : null;
                    ManualOnly = false;
                }
                catch (Exception e) when (e is UpdateRefused || e is FileNotFoundException)
                {
                    // No valid signed manifest: the version is still told (plugin.json), to install by hand only.
                    var info = JObject.Parse(Encoding.UTF8.GetString(Fetch(site + Channel + "plugin.json", UpdateTrust.MaxManifest)).TrimStart('\uFEFF'));
                    if (!Version.TryParse((string)info["version"], out var latest)) throw new InvalidDataException("la version publiée est illisible");
                    bool newer = Full(latest) > Full(Current);
                    Available = newer ? latest : null;
                    Changes = newer ? Read(info["changes"]) : new List<Change>();
                    ManualOnly = newer;
                    if (newer) { CheckError = "Version " + latest.ToString(3) + " à installer à la main : " + (e is FileNotFoundException ? "pas de manifeste signé sur le site" : e.Message) + "."; CheckSucceeded = true; return; }
                }
                CheckError = null;
                CheckSucceeded = true;
            }
            catch (Exception e)
            {
                CheckSucceeded = false;
                CheckError = "Vérification impossible : " + Plain(e) + ".";
            }
        }

        // The version just installed and its changes, for the window « Tu as la version… » after SimHub came back.
        public (string Version, List<Change> Changes)? Installed()
        {
            try
            {
                string path = Path.Combine(folder, "changements.json");
                if (!File.Exists(path)) return null;
                var saved = JObject.Parse(File.ReadAllText(path));
                if ((string)saved["version"] != Current.ToString(3)) return null;
                return (Current.ToString(3), Read(saved["changes"]));
            }
            catch { return null; }
        }

        // At SimHub's start, after an update: the DLL loaded is the one expected (same fingerprint)? Then the DLL put
        // aside (.old) goes. Not the same: it is kept, and the screen says so (« Revenir à la version précédente »).
        public static void Tidy(string home = null)
        {
            string location = typeof(Updater).Assembly.Location;
            string old = location + ".old";
            string expected = home == null ? null : Path.Combine(home, "update", "attendu.json");
            try
            {
                if (expected != null && File.Exists(expected))
                {
                    var wanted = JObject.Parse(File.ReadAllText(expected));
                    bool same = string.Equals((string)wanted["sha256"], UpdateTrust.Sha256File(location), StringComparison.OrdinalIgnoreCase);
                    LastInstall = same ? "Version " + (string)wanted["version"] + " installée et vérifiée."
                        : "La DLL chargée n'est pas celle attendue pour la " + (string)wanted["version"] + " : reviens à la version précédente.";
                    File.Delete(expected);
                    if (!same) { Report.Log("mise à jour", LastInstall); return; }
                }
                if (File.Exists(old)) File.Delete(old);
            }
            catch (Exception e) { Report.Error("Mise à jour (vérification au démarrage)", e); }
        }

        // « Mettre à jour »: aside, never twice. quit closes SimHub (its settings saved), which then comes back by itself.
        public void Install(LinkCode code, Action quit)
        {
            if (Interlocked.Exchange(ref installing, 1) == 1) return;
            Error = null;
            Phase = "telechargement";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string target = typeof(Updater).Assembly.Location;
                    Prepare(code, target);
                    Phase = "redemarrage";
                    Restart(quit);
                }
                catch (Exception e)
                {
                    Report.Error("Mise à jour", e);
                    Error = Phase == "redemarrage" ? "DLL installée, mais redémarrage impossible (" + Plain(e) + "). Ferme puis relance SimHub." : "La mise à jour n'a pas marché (" + Plain(e) + "). Rien n'a changé.";
                    Phase = null;
                    installing = 0;
                }
            });
        }

        // Everything but the restart (also for the tests, with a target file of their own): the signed manifest, the DLL
        // checked against it, written, checked again on disk, swapped, checked once more in SimHub's folder. Any check
        // that fails puts the previous DLL back. Returns the version installed.
        public Version Prepare(LinkCode code, string target)
        {
            if(BuildEdition.Developer) throw new UpdateRefused("Le canal DEV ne peut pas installer une version publique.");
            string site = PublicSite;
            var manifest = Manifest(site, out var changes);
            // Never an older or the same version: a replayed old manifest cannot take a pilot back.
            if (Full(manifest.Version) <= Full(Current)) throw new UpdateRefused("version " + manifest.Version.ToString(3) + " pas plus récente que la " + Current.ToString(3));
            byte[] dll = Fetch(site + Channel + DllName, UpdateTrust.MaxDll);
            if (dll.Length != manifest.Size || UpdateTrust.Sha256(dll) != manifest.Sha256)
                throw new InvalidDataException("le fichier reçu ne correspond pas au manifeste signé, réessaie");
            Directory.CreateDirectory(folder);
            string fresh = Path.Combine(folder, DllName);
            File.WriteAllBytes(fresh, dll);
            if (UpdateTrust.Sha256File(fresh) != manifest.Sha256) throw new IOException("le fichier écrit sur le disque est abîmé (disque plein ?)");
            // The version running now, kept to go back to it.
            if (File.Exists(target))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Backup));
                File.Copy(target, Backup, true);
            }
            File.WriteAllText(Path.Combine(folder, "changements.json"), new JObject { ["version"] = manifest.Version.ToString(3), ["changes"] = JArray.FromObject(changes) }.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(folder, "attendu.json"), new JObject { ["version"] = manifest.Version.ToString(3), ["sha256"] = manifest.Sha256 }.ToString(), new UTF8Encoding(false));
            Put(fresh, target, manifest.Sha256);
            return manifest.Version;
        }

        // The fresh DLL in place of the target: written next to it and checked first, then swapped by two renames (allowed
        // on a loaded DLL), else with Windows' administrator prompt; then the target read again. Not the expected
        // fingerprint: the previous one goes back, and that is checked too.
        void Put(string fresh, string target, string sha)
        {
            string before = File.Exists(target) ? UpdateTrust.Sha256File(target) : "";
            if (!Swap(fresh, target)) SwapAsAdmin(fresh, target);
            string now = File.Exists(target) ? UpdateTrust.Sha256File(target) : "";
            if (now == sha) return;
            string old = target + ".old";
            try { if (File.Exists(old)) { if (File.Exists(target)) File.Delete(target); File.Move(old, target); } } catch (Exception failure) { Report.Error("Update.Restore", failure); }
            try { File.Delete(Path.Combine(folder, "attendu.json")); } catch { }
            bool back = (File.Exists(target) ? UpdateTrust.Sha256File(target) : "") == before;
            if (!back) Report.Log("mise à jour", "Ancienne DLL non remise à l'identique : réinstalle avec l'installeur du site.");
            throw new IOException(now == "" ? "la copie dans le dossier de SimHub n'a pas pu se faire" : back ? "la DLL copiée ne correspond pas, l'ancienne est remise" : "la DLL copiée ne correspond pas et l'ancienne n'a pas pu être remise : réinstalle avec l'installeur du site");
        }

        // « Revenir à la version précédente »: the DLL kept by the last update goes back, checked the same way.
        public bool CanRollBack => !BuildEdition.Developer && File.Exists(Backup);
        public void RollBack(Action quit)
        {
            if(BuildEdition.Developer) throw new UpdateRefused("Retour de version DEV par ZIP uniquement.");
            if (Interlocked.Exchange(ref installing, 1) == 1) return;
            Error = null;
            Phase = "redemarrage";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (!File.Exists(Backup)) throw new FileNotFoundException("aucune version précédente gardée");
                    string target = typeof(Updater).Assembly.Location;
                    string sha = UpdateTrust.Sha256File(Backup);
                    string fresh = Path.Combine(folder, DllName);
                    File.Copy(Backup, fresh, true);
                    Put(fresh, target, sha);
                    Restart(quit);
                }
                catch (Exception e)
                {
                    Report.Error("Retour à la version précédente", e);
                    Error = "Retour ou redémarrage impossible (" + Plain(e) + "). Vérifie la version après relance.";
                    Phase = null;
                    installing = 0;
                }
            });
        }

        // The external helper must acknowledge the exact process before we ask WPF to shut down.
        // The commit marker is unique per attempt; without it the helper never stops or starts a process.
        public static string RestartScript(int pid, long startedUtcTicks, string executable, string log, string ready, string go, int graceMs = 30000)
        {
            return string.Join("\n", new[] {
                "$ErrorActionPreference = 'Stop'",
                $"$log = {Quote(log)}",
                $"$ready = {Quote(ready)}",
                $"$go = {Quote(go)}",
                "function Write-RestartLog($message) { try { Add-Content -LiteralPath $log -Encoding UTF8 -Value ((Get-Date -Format o) + ' ' + $message) } catch {} }",
                "$p = $null",
                "try {",
                "  Write-RestartLog 'Assistant de redémarrage démarré'",
                $"  $p = [System.Diagnostics.Process]::GetProcessById({pid})",
                "  $null = $p.Handle",
                $"  if ($p.StartTime.ToUniversalTime().Ticks -ne [long]::Parse('{startedUtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture)}', [System.Globalization.CultureInfo]::InvariantCulture)) {{ throw 'Processus SimHub différent' }}",
                "  [System.IO.File]::WriteAllText($ready, 'ready')",
                "  $clock = [System.Diagnostics.Stopwatch]::StartNew()",
                "  while (-not [System.IO.File]::Exists($go)) { if ($clock.ElapsedMilliseconds -gt 20000) { throw 'Fermeture non confirmée' }; Start-Sleep -Milliseconds 100 }",
                "  Write-RestartLog 'Fermeture normale demandée'",
                $"  if (-not $p.WaitForExit({graceMs})) {{",
                "    Write-RestartLog 'Arrêt forcé du processus SimHub identifié'",
                "    try { $p.Kill() } catch { if (-not $p.HasExited) { throw } }",
                "    if (-not $p.WaitForExit(15000)) { throw 'SimHub est toujours actif' }",
                "  }",
                "  Write-RestartLog 'Arrêt complet confirmé'",
                $"  Start-Process -FilePath {Quote(executable)} -WorkingDirectory {Quote(Path.GetDirectoryName(executable))} -ErrorAction Stop",
                "  Write-RestartLog 'SimHub relancé'",
                "} catch { Write-RestartLog ('Redémarrage impossible : ' + $_.Exception.Message); exit 1 }",
                "finally { if ($null -ne $p) { $p.Dispose() }; Remove-Item -LiteralPath $ready,$go -Force -ErrorAction SilentlyContinue }"
            });
        }

        static void RestartLog(string path, string message)
        {
            // Trace even if PowerShell cannot start or is blocked by Windows.
            try { File.AppendAllText(path, DateTimeOffset.Now.ToString("o") + " " + message + Environment.NewLine); }
            catch (Exception e) { Report.Error("Journal redémarrage", e); }
        }

        void Restart(Action quit)
        {
            Directory.CreateDirectory(folder);
            string log = Path.Combine(folder, "redemarrage.log");
            string token = Guid.NewGuid().ToString("N");
            string ready = Path.Combine(folder, "restart-" + token + ".ready"), go = Path.Combine(folder, "restart-" + token + ".go");
            RestartLog(log, "DLL vérifiée · préparation du redémarrage");
            try
            {
                using (var simhub = Process.GetCurrentProcess())
                {
                    string script = RestartScript(simhub.Id, simhub.StartTime.ToUniversalTime().Ticks, simhub.MainModule.FileName, log, ready, go);
                    using (var helper = Hidden(script, admin: false))
                    {
                        if (helper == null) throw new IOException("impossible de lancer le processus de redémarrage");
                        var clock = Stopwatch.StartNew();
                        while (!File.Exists(ready))
                        {
                            if (helper.HasExited) throw new IOException("assistant de redémarrage arrêté (code " + helper.ExitCode + ")");
                            if (clock.ElapsedMilliseconds >= 10000) throw new IOException("assistant de redémarrage sans réponse");
                            Thread.Sleep(100);
                        }
                        if (helper.HasExited) throw new IOException("assistant de redémarrage arrêté");
                        RestartLog(log, "Assistant prêt · fermeture demandée");
                        File.WriteAllText(go, "go");
                        quit();
                    }
                }
            }
            catch (Exception e) { RestartLog(log, "Redémarrage impossible : " + Plain(e)); throw; }
        }

        // The new DLL is first written next to the one SimHub runs (same folder: a rename, never a copy, puts it in place),
        // then the running one is renamed (allowed while loaded) and the new one renamed into its place. A cut in the
        // middle leaves either the old DLL or the complete new one, never half a file. false: no rights.
        static bool Swap(string fresh, string target)
        {
            string old = target + ".old", next = target + ".em-new";
            try { File.Copy(fresh, next, true); }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
            try
            {
                if (File.Exists(old)) File.Delete(old);
                if (File.Exists(target)) File.Move(target, old);
            }
            catch (Exception e) when (e is UnauthorizedAccessException || e is IOException) { TryDelete(next); return false; }
            try { File.Move(next, target); return true; }
            catch
            {
                try { if (!File.Exists(target) && File.Exists(old)) File.Move(old, target); } catch (Exception failure) { Report.Error("Update.Restore", failure); }
                TryDelete(next);
                return false;
            }
        }
        static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }

        // The same, by Windows' administrator prompt (SimHub's folder under Program Files). Waits for it.
        static void SwapAsAdmin(string fresh, string target)
        {
            string old = target + ".old", next = target + ".em-new";
            var process = Hidden(Script(
                $"Copy-Item -LiteralPath {Quote(fresh)} -Destination {Quote(next)} -Force",
                $"Remove-Item -LiteralPath {Quote(old)} -Force -ErrorAction SilentlyContinue",
                $"Move-Item -LiteralPath {Quote(target)} -Destination {Quote(old)} -Force",
                $"try {{ Move-Item -LiteralPath {Quote(next)} -Destination {Quote(target)} -Force }} catch {{ Move-Item -LiteralPath {Quote(old)} -Destination {Quote(target)} -Force }}",
                $"Remove-Item -LiteralPath {Quote(next)} -Force -ErrorAction SilentlyContinue"), admin: true);
            if (process == null || !process.WaitForExit(60000)) throw new IOException("Windows n'a pas donné les droits");
        }

        static string Script(params string[] lines) => string.Join("; ", lines);
        static string Quote(string text) => "'" + text.Replace("'", "''") + "'";

        // PowerShell without a window. As administrator: Windows asks first (UseShellExecute is needed for it).
        static Process Hidden(string script, bool admin)
        {
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            var start = new ProcessStartInfo(powershell, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " + encoded);
            if (admin) { start.UseShellExecute = true; start.Verb = "runas"; start.WindowStyle = ProcessWindowStyle.Hidden; }
            else { start.UseShellExecute = false; start.CreateNoWindow = true; }
            try { return Process.Start(start); }
            catch (System.ComponentModel.Win32Exception) when (admin) { return null; }
        }

        static string Plain(Exception e)
        {
            var inner = e is AggregateException a ? a.InnerException ?? e : e;
            if (inner is UpdateRefused) return inner.Message;
            if (inner is HttpRequestException || inner is System.Threading.Tasks.TaskCanceledException) return "le site ne répond pas, vérifie ta connexion";
            return inner.Message.TrimEnd('.');
        }
    }
}
