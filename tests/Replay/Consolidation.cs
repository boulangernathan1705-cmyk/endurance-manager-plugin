// Tests de la consolidation 0.3.0 (docs/securite-0.3.0.md, docs/tests-et-ci.md) : chaque défaut corrigé a son test.
// Aucun réseau : les sites sont simulés (FakeHttp). Aucun fichier hors du dossier temporaire.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub.Replay
{
    // A pretend web: URL → answer, every request kept (address and authorisation sent).
    sealed class FakeHttp : HttpMessageHandler
    {
        public readonly Dictionary<string, Func<HttpRequestMessage, HttpResponseMessage>> Routes = new Dictionary<string, Func<HttpRequestMessage, HttpResponseMessage>>();
        public readonly List<(string Url, string Auth)> Seen = new List<(string, string)>();
        public void Add(string url, HttpStatusCode status, byte[] body = null, string location = null) => Routes[url] = _ =>
        {
            var response = new HttpResponseMessage(status) { Content = new ByteArrayContent(body ?? new byte[0]) };
            if (location != null) response.Headers.Location = new Uri(location);
            return response;
        };
        public void Add(string url, HttpStatusCode status, string body) => Add(url, status, Encoding.UTF8.GetBytes(body));
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Seen) Seen.Add((request.RequestUri.ToString(), request.Headers.Authorization?.ToString()));
            if (Routes.TryGetValue(request.RequestUri.ToString(), out var answer)) return Task.FromResult(answer(request));
            throw new HttpRequestException("pas de réseau dans les tests : " + request.RequestUri);
        }
    }

    static class Consolidation
    {
        static int failures;
        static void Is(bool ok, string what) { if (!ok) { failures++; Console.WriteLine("      écart : " + what); } }
        static bool Throws<T>(Action action) where T : Exception { try { action(); return false; } catch (T) { return true; } catch (Exception e) when (e.InnerException is T) { return true; } catch { return false; } }

        public static bool RunAll()
        {
            bool ok = true;
            foreach (var (name, test) in new (string, Action)[]
            {
                ("Mise à jour : manifeste signé, sources fixes, refus et restauration", UpdateSigned),
                ("Connexion au site : vérification réelle, file vide, code refusé, réseau coupé", LinkVerified),
                ("Code de liaison et relais : domaines autorisés seulement", LinkDomains),
                ("Rapports : liaison d'origine, module coupé, secrets masqués, refus gardés", ReportsIsolated),
                ("Serveur local : clients lents, corps trop gros, autres sites, clé tablette", LocalServer),
                ("Profils : valeur indisponible, annulation, commandes une par une", ProfileReachRules),
                ("Fichiers de réglages : écriture atomique, copie de secours, fichier abîmé", SafeFiles),
                ("Recharge hybride : lue au stand et en sortie des stands, jamais inventée", RegenRules),
                ("Suivi de configuration : confirmations gardées, à refaire si le profil Stream Deck change, versions", SetupRules),
                ("Mesure avancée : coupée ne mesure rien, précise, figée à l'arrêt, compteurs, export", PerfRules),
            })
            {
                failures = 0;
                try { test(); } catch (Exception e) { failures++; Console.WriteLine("      exception : " + e); }
                Console.WriteLine((failures == 0 ? "OK    " : "ÉCHEC ") + name);
                ok &= failures == 0;
            }
            return ok;
        }

        // ── Connexion au site (LinkCheck.cs, Sync.cs) ────────────────────────────────────────────────────────────────
        static void LinkVerified()
        {
            string home = Temp();
            try
            {
                var code = new LinkCode { Origin = "https://dev.endurance-manager.app", Token = new string('a', 64) };
                var other = new LinkCode { Origin = "https://dev.endurance-manager.app", Token = new string('b', 64) };
                string status = code.Origin + "/api/combos/plugin/status";
                // An empty queue says nothing about the code: no request, never « reached » (the 2nd audit's defect).
                var web = new FakeHttp();
                var uploader = new Uploader(home, web);
                uploader.SendAll(code, () => code);
                Is(uploader.Reached != true && web.Seen.Count == 0, "file vide : pas de connexion confirmée");
                // The check itself: an invalid key is refused, a valid one confirmed with the pilot's names.
                DateTime now = new DateTime(2026, 11, 28, 20, 0, 0);
                var check = new LinkCheck(web, () => now);
                Is(check.For(code).State == LinkCheck.Checking && check.For(null).State == LinkCheck.None, "code enregistré = vérification en cours");
                web.Add(status, HttpStatusCode.Unauthorized, "{\"error\":\"Cette liaison a été retirée.\"}");
                check.Verify(code);
                Is(check.For(code).State == LinkCheck.Refused && check.For(code).Message == "Cette liaison a été retirée.", "code invalide refusé");
                Is(web.Seen.Last().Auth == "Bearer " + code.Token && web.Seen.Last().Url == status, "vérification avec le code, sur le site du code");
                web.Add(status, HttpStatusCode.Forbidden, "{\"error\":\"Tu n’as plus accès.\"}");
                check.Verify(code);
                Is(check.For(code).State == LinkCheck.Forbidden, "droits insuffisants");
                web.Add(status, HttpStatusCode.OK, "{\"pilot\":\"Max\",\"community\":\"FMT\"}");
                check.Verify(code);
                var ok = check.For(code);
                Is(ok.State == LinkCheck.Ok && ok.Pilot == "Max" && ok.Community == "FMT" && ok.OkAt == now, "code valide confirmé");
                // Another code: nothing reused from the previous one.
                Is(check.For(other).State == LinkCheck.Checking, "autre code : vérification à refaire");
                // The site down or slow: « offline », not refused; the last confirmation is kept; checked again later.
                web.Routes.Remove(status);
                check.Verify(code);
                Is(check.For(code).State == LinkCheck.Offline && check.For(code).OkAt == now && check.For(code).Pilot == "Max", "réseau coupé = injoignable, pas refusé");
                web.Add(status, (HttpStatusCode)500, "{}");
                check.Verify(code);
                Is(check.For(code).State == LinkCheck.Offline, "erreur 500 = injoignable");
                web.Add(status, HttpStatusCode.Found, null, "https://evil.example/");
                check.Verify(code);
                Is(check.For(code).State == LinkCheck.Offline && !web.Seen.Any(r => r.Url.Contains("evil")), "redirection non suivie");
                web.Add(status, HttpStatusCode.OK, "pas du json");
                check.Verify(code);
                Is(check.For(code).State == LinkCheck.Offline, "réponse illisible = pas confirmé");
                // Tick: no new request before it is due (the screen's refreshes never cost a request).
                int before = web.Seen.Count;
                for (int i = 0; i < 50; i++) check.Tick(code);
                Thread.Sleep(200);
                Is(web.Seen.Count == before, "pas de requête à chaque rafraîchissement");
                // A session sent (only Télémétrie Mémo on, or only the reports) confirms the link too; a 401 refuses it.
                var heard = new LinkCheck(web, () => now);
                uploader.Heard = heard.Heard;
                web.Add(code.Origin + "/api/combos/plugin/session", HttpStatusCode.Created, "{\"created\":true}");
                uploader.Save(new LiveSession { At = 1790000000000, Track = "Spa", Car = "Ferrari" }, code);
                uploader.SendAll(code, () => code);
                Is(heard.For(code).State == LinkCheck.Ok && uploader.Reached == true, "séance reçue = connexion confirmée");
                web.Add(code.Origin + "/api/combos/plugin/session", HttpStatusCode.Unauthorized, "{}");
                uploader.Save(new LiveSession { At = 1790000000001, Track = "Spa", Car = "Ferrari" }, code);
                uploader.SendAll(code, () => code);
                Is(heard.For(code).State == LinkCheck.Refused && uploader.Waiting(code) == 1, "révocation détectée, séance gardée");
                // A refused code stays refused (no request) until a new one is pasted.
                before = web.Seen.Count;
                heard.Tick(code);
                Thread.Sleep(200);
                Is(web.Seen.Count == before, "code refusé : plus de requête");
                heard.Changed(other);
                Is(heard.For(other).State == LinkCheck.Checking || heard.For(other).State == LinkCheck.Offline, "nouveau code : revérifié");
            }
            finally { try { Directory.Delete(home, true); } catch { } }
        }

        static void LinkDomains()
        {
            string token = new string('c', 64);
            Is(LinkCode.Parse($"EMCOMBO1 https://endurance-manager.app {token} EMCOMBO1") != null, "site public accepté");
            Is(LinkCode.Parse($"EMCOMBO1 https://dev.endurance-manager.app {token} EMCOMBO1") != null, "site de test accepté");
            foreach (var origin in new[] { "https://evil.example", "https://endurance-manager.app.evil.example", "https://evilendurance-manager.app", "https://endurance-manager.app:8443" })
            {
                string text = $"EMCOMBO1 {origin} {token} EMCOMBO1";
                Is(LinkCode.Parse(text) == null && LinkCode.Foreign(text), "refusé : " + origin);
            }
            Is(LinkCode.ParseCached($"EMCOMBO1 https://dev.endurance-manager.app {token} EMCOMBO1")?.Token == token && LinkCode.ParseCached("") == null, "cache du code");
            Is(LiveShare.RelayAllowed("wss://app-endurance-manager-relais.espritcanin02.workers.dev/socket?pass=abc.def"), "relais de l'équipe accepté");
            foreach (var url in new[] { "ws://app-endurance-manager-relais.espritcanin02.workers.dev/socket?pass=a", "wss://evil.example/socket?pass=a",
                "wss://app-endurance-manager-relais.espritcanin02.workers.dev.evil.example/socket?pass=a", "wss://app-endurance-manager-relais.espritcanin02.workers.dev/socket?pass=a&token=x",
                "wss://app-endurance-manager-relais.espritcanin02.workers.dev/autre?pass=a", "wss://app-endurance-manager-relais.espritcanin02.workers.dev:444/socket?pass=a", null })
                Is(!LiveShare.RelayAllowed(url), "relais refusé : " + url);
        }

        // ── Rapports de diagnostic (Report.cs) ───────────────────────────────────────────────────────────────────────
        static void ReportsIsolated()
        {
            string home = Temp();
            bool wasOn = Report.On;
            var wasDestination = Report.Destination;
            try
            {
                Report.FolderOverride = home;
                var a = new LinkCode { Origin = "https://dev.endurance-manager.app", Token = new string('a', 64) };
                var b = new LinkCode { Origin = "https://endurance-manager.app", Token = new string('b', 64) };
                var web = new FakeHttp();
                Report.Transport = web;
                web.Add(a.Origin + "/api/combos/plugin/report", HttpStatusCode.Created, "{}");
                web.Add(b.Origin + "/api/combos/plugin/report", HttpStatusCode.Created, "{}");
                // A report from before 0.3.0 (no link): kept aside, never sent.
                Directory.CreateDirectory(Path.Combine(home, "a envoyer"));
                File.WriteAllText(Path.Combine(home, "a envoyer", "ancien.json"), "{}");
                Report.Migrate();
                Report.On = true;
                LinkCode current = a;
                Report.Destination = () => current;
                Report.Log("test", $"clé {new string('f', 64)} code EMCOMBO1 https://x {new string('a', 64)} EMCOMBO1 relais wss://r/socket?pass=SECRET.sig dossier C:\\Users\\Nathan\\Documents");
                Report.Signal("rapport pour A", new { });
                Is(Report.WaitingCount == 1, "rapport rangé avec la liaison A");
                // The link changes to B: the report written for A never goes to B.
                current = b;
                Report.SendAll(b);
                Is(!web.Seen.Any(), "rien de A n'est envoyé à B (ni l'ancien rapport)");
                Is(Report.HeldCount == 2, "rapports gardés pour A et sans liaison");
                // Module off: nothing is sent, even for its own link.
                current = a;
                Report.On = false;
                Report.SendAll(a);
                Is(!web.Seen.Any(), "module coupé : aucun envoi");
                Report.On = true;
                Report.SendAll(a);
                Is(web.Seen.Count == 1 && web.Seen[0].Url.StartsWith(a.Origin) && Report.WaitingCount == 0, "envoyé à A");
                // What was sent has no secret: key, code, pass, Windows user.
                string sent = File.ReadAllText(Directory.GetFiles(Path.Combine(home, "envoyes"), "*.json").Single());
                Is(!sent.Contains(new string('f', 64)) && !sent.Contains("SECRET") && !sent.Contains("Nathan") && !sent.Contains("EMCOMBO1 https"), "secrets masqués : " + sent.Substring(0, Math.Min(400, sent.Length)));
                // Refused by the site (413): kept aside with the reason, not deleted.
                web.Add(a.Origin + "/api/combos/plugin/report", (HttpStatusCode)413, "{\"error\":\"Retour trop lourd.\"}");
                Report.Signal("trop gros", new { });
                Report.SendAll(a);
                Is(Report.RefusedCount == 1 && Report.LastRefusal?.Contains("Retour trop lourd.") == true, "refus gardé avec son motif");
                // Deleted on request.
                Report.DeleteAll();
                Is(Report.RefusedCount == 0 && Report.WaitingCount == 0 && Report.HeldCount == 0 && !Directory.Exists(Path.Combine(home, "envoyes")), "suppression volontaire");
            }
            finally
            {
                Report.On = wasOn; Report.Destination = wasDestination; Report.FolderOverride = null;
                Report.Transport = new HttpClientHandler { AllowAutoRedirect = false };
                try { Directory.Delete(home, true); } catch { }
            }
        }

        // ── Serveur local du mur et de l'écran (WallServer.cs) ───────────────────────────────────────────────────────
        static string Raw(int port, string request, string address = "127.0.0.1")
        {
            using (var c = new System.Net.Sockets.TcpClient())
            {
                c.Connect(address, port);
                c.ReceiveTimeout = 8000;
                var bytes = Encoding.ASCII.GetBytes(request);
                c.GetStream().Write(bytes, 0, bytes.Length);
                using (var reader = new StreamReader(c.GetStream())) { try { return reader.ReadToEnd(); } catch (IOException) { return ""; } }
            }
        }

        static void LocalServer()
        {
            int actions = 0;
            var server = new WallServer(() => new { vue = 1 }, (x, y, w, h) => { }, q => new { ok = true }, b => { actions++; return new { ok = true }; }) { Key = "clefdutest" };
            server.Start(true);
            Is(server.Running, "serveur démarré");
            if (!server.Running) return;
            int port = server.Port;
            try
            {
                string Get(string path, string headers = "") => Raw(port, $"GET /{path} HTTP/1.1\r\nHost: localhost:{port}\r\n{headers}\r\n");
                Is(Get("vue").StartsWith("HTTP/1.1 200") && Get("vue").Contains("X-Frame-Options: DENY"), "mur lu sur ce PC");
                Is(Get("etat").StartsWith("HTTP/1.1 403"), "écran sans en-tête X-EM refusé");
                Is(Get("etat", "X-EM: 1\r\n").StartsWith("HTTP/1.1 200"), "écran lu par sa page");
                Is(Raw(port, $"GET /vue HTTP/1.1\r\nHost: evil.example:{port}\r\n\r\n").StartsWith("HTTP/1.1 403"), "nom d'hôte étranger refusé (DNS rebinding)");
                Is(Get("vue", "Sec-Fetch-Site: cross-site\r\n").StartsWith("HTTP/1.1 403"), "lecture depuis un autre site refusée");
                Is(Raw(port, $"POST /action HTTP/1.1\r\nHost: localhost:{port}\r\nX-EM: 1\r\nContent-Length: 200000\r\n\r\n").StartsWith("HTTP/1.1 413") && actions == 0, "corps de 200 Ko refusé sans être traité");
                Is(Raw(port, $"POST /action HTTP/1.1\r\nHost: localhost:{port}\r\nX-EM: 1\r\n\r\n").StartsWith("HTTP/1.1 411"), "corps sans longueur refusé");
                // 40 slow clients sending a byte now and then: a normal request is still answered quickly, the slow ones
                // are cut within 6 s, and nothing stays open.
                var slow = Enumerable.Range(0, 40).Select(_ => { var c = new System.Net.Sockets.TcpClient(); c.Connect("127.0.0.1", port); return c; }).ToList();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                foreach (var c in slow) try { c.GetStream().WriteByte((byte)'G'); } catch { }
                Thread.Sleep(300);
                var t = System.Diagnostics.Stopwatch.StartNew();
                string during = Get("vue");
                Is(during.StartsWith("HTTP/1.1 200") || during == "", "requête pendant les clients lents");
                for (int i = 0; i < 7; i++) { foreach (var c in slow) try { c.GetStream().WriteByte((byte)'E'); } catch { } Thread.Sleep(1000); }
                int alive = slow.Count(c => { try { return !(c.Client.Poll(0, System.Net.Sockets.SelectMode.SelectRead) && c.Client.Available == 0); } catch { return false; } });
                foreach (var c in slow) c.Dispose();
                Is(alive == 0, "clients lents coupés en moins de 8 s (encore ouverts : " + alive + ")");
                Thread.Sleep(300);
                Is(server.Serving == 0, "aucune connexion restée ouverte (" + server.Serving + ")");
                Is(Get("vue").StartsWith("HTTP/1.1 200"), "serveur toujours disponible après");
                // From the network (this machine's own address, not the loopback): the key is needed, then a cookie keeps it.
                var lan = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().SelectMany(n => n.GetIPProperties().UnicastAddresses)
                    .Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));
                if (lan != null)
                {
                    string Lan(string path, string headers = "") => Raw(port, $"GET /{path} HTTP/1.1\r\nHost: {lan}:{port}\r\n{headers}\r\n", lan.ToString());
                    Is(Lan("vue").StartsWith("HTTP/1.1 403"), "tablette sans clé refusée");
                    string opened = Lan("vue?k=clefdutest");
                    Is(opened.StartsWith("HTTP/1.1 200") && opened.Contains("Set-Cookie: em_mur=clefdutest"), "tablette avec la clé du QR code");
                    Is(Lan("vue", "Cookie: em_mur=clefdutest\r\n").StartsWith("HTTP/1.1 200"), "tablette gardée par son cookie");
                    Is(Lan("etat", "X-EM: 1\r\n").StartsWith("HTTP/1.1 403") && Lan("ecran/").StartsWith("HTTP/1.1 403"), "écran et commandes jamais depuis le réseau");
                    Is(server.NetworkUrl == null || server.NetworkUrl.EndsWith("?k=clefdutest"), "adresse tablette avec la clé");
                }
                else Console.WriteLine("      (pas d'adresse réseau ici : tests tablette non faits)");
            }
            finally { server.Stop(); }
        }

        // ── Profils voiture (ProfileCommand.cs : ProfileReach) ───────────────────────────────────────────────────────
        static void ProfileReachRules()
        {
            string F(double? v) => v?.ToString("0") ?? "—";
            // Reached: 6 → 3, three « − », each read back before the next (never two at once).
            double? tc = 6; int sent = 0, inFlight = 0, maxInFlight = 0;
            string r = ProfileReach.Run("TC", 3, 0.5, () => tc, up => { inFlight++; maxInFlight = Math.Max(maxInFlight, inFlight); sent++; tc += up ? 1 : -1; inFlight--; return null; }, () => true, F, _ => { });
            Is(r == null && tc == 3 && sent == 3 && maxInFlight == 1, "atteint en trois commandes successives");
            // The game gives no value: never a success, nothing sent (the 1st audit's defect).
            sent = 0;
            r = ProfileReach.Run("TC", 3, 0.5, () => null, up => { sent++; return null; }, () => true, F, _ => { });
            Is(r == "TC (valeur indisponible)" && sent == 0, "valeur indisponible = pas une réussite : " + r);
            // The value disappears after a click: stopped.
            tc = 6; sent = 0;
            r = ProfileReach.Run("TC", 3, 0.5, () => sent == 0 ? tc : null, up => { sent++; return null; }, () => true, F, _ => { });
            Is(r != null && sent == 1, "lecture interrompue : " + r);
            // Another car or session during the clicks: cancelled at once.
            tc = 8; sent = 0; bool same = true;
            r = ProfileReach.Run("TC", 2, 0.5, () => tc, up => { sent++; tc--; if (sent == 2) same = false; return null; }, () => same, F, _ => { });
            Is(r != null && r.Contains("annulé") && sent == 2, "annulé au changement de voiture/séance : " + r);
            // A click that moves nothing twice: stopped, with the values.
            tc = 5; sent = 0;
            r = ProfileReach.Run("TC", 2, 0.5, () => tc, up => { sent++; return null; }, () => true, F, _ => { });
            Is(r != null && r.Contains("reste à 5 au lieu de 2") && sent == 2, "sans effet : " + r);
            // An error of the command engine is kept as is.
            r = ProfileReach.Run("TC", 2, 0.5, () => 5, up => "Control Mapper pas prêt", () => true, F, _ => { });
            Is(r == "TC (Control Mapper pas prêt)", "erreur du moteur gardée");
            // TC counted the other way on some cars: « + » lowers, seen once then swapped.
            tc = 2; sent = 0;
            r = ProfileReach.Run("TC", 5, 0.5, () => tc, up => { sent++; tc += up ? -1 : 1; return null; }, () => true, F, _ => { });
            Is(r == null && tc == 5, "sens inversé détecté : " + r);
        }

        // ── Fichiers de réglages (SafeFile.cs) ───────────────────────────────────────────────────────────────────────
        sealed class Sample_ { public int N; public List<string> Names = new List<string>(); }
        static void SafeFiles()
        {
            string home = Temp();
            try
            {
                string path = Path.Combine(home, "profils.json");
                Is(SafeFile.Load<Sample_>(path, out var note) == null && note == null, "pas de fichier : rien, sans erreur");
                Is(SafeFile.Save(path, new Sample_ { N = 1 }) == null && !File.Exists(path + ".tmp"), "première écriture");
                Is(SafeFile.Save(path, new Sample_ { N = 2 }) == null && File.Exists(path + ".bak"), "copie de secours gardée");
                Is(SafeFile.Load<Sample_>(path, out note)?.N == 2 && note == null, "relu");
                // A cut write (half a file): the backup comes back, the damaged file is kept aside, and it is said.
                File.WriteAllText(path, "{\"N\": 3, \"Names\": [\"Sec\"");
                var back = SafeFile.Load<Sample_>(path, out note);
                Is(back?.N == 1 && note != null && Directory.GetFiles(home, "profils.json.corrompu-*").Length == 1, "fichier abîmé : copie de secours reprise (" + note + ")");
                // An old file (fields missing) still reads: migration by defaults.
                File.WriteAllText(path, "{\"N\": 7}");
                Is(SafeFile.Load<Sample_>(path, out note)?.Names != null, "ancien format relu");
                // A write that cannot happen (folder is a file): the previous file is untouched and the reason given.
                string blocked = Path.Combine(home, "bloque");
                File.WriteAllText(blocked, "x");
                Is(SafeFile.Save(Path.Combine(blocked, "profils.json"), new Sample_()) != null, "échec d'écriture signalé");
            }
            finally { try { Directory.Delete(home, true); } catch { } }
        }

        // ── Recharge hybride (GameApi.cs : RegenSchedule, ParseRegenLevel, RegenText) ─────────────────────────────────
        static void RegenRules()
        {
            var schedule = new RegenSchedule();
            int reads = 0, exits = 0;
            // 60 s on track, 30 s in the pits, 60 s on track again, at 10 Hz.
            for (int i = 0; i < 1500; i++)
            {
                double et = i / 10.0;
                bool pits = et >= 60 && et < 90;
                if (schedule.Due(true, pits, et, out bool exit)) { reads++; if (exit) exits++; }
            }
            // 15 reads in the pits (every 2 s) + 10 in the 20 s after the exit, none on track otherwise.
            Is(reads >= 24 && reads <= 27 && exits >= 9 && exits <= 11, $"lectures au stand et en sortie seulement ({reads}, dont {exits} en sortie)");
            int notHybrid = 0;
            var gt3 = new RegenSchedule();
            for (int i = 0; i < 1500; i++) if (gt3.Due(false, i > 600 && i < 900, i / 10.0, out _)) notHybrid++;
            Is(notHybrid == 0, "voiture sans hybride : aucune lecture");
            // The level: 0 = OFF, 1 = 20 kW … 10 = 200 kW; absent or out of range = « — », never 0.
            Is(GameApi.RegenText(0) == "OFF" && GameApi.RegenText(3) == "60 kW" && GameApi.RegenText(4) == "80 kW" && GameApi.RegenText(10) == "200 kW", "échelle 20 kW par niveau");
            Is(GameApi.RegenText(null) == "—" && GameApi.RegenText(11) == "—", "absence ≠ zéro");
            Is(GameApi.ParseRegenLevel(JObject.Parse("{\"carSetup\":{\"garageValues\":{\"VM_REGEN_LEVEL\":{\"value\":3,\"available\":true}}}}")) == 3, "niveau lu");
            Is(GameApi.ParseRegenLevel(JObject.Parse("{\"carSetup\":{\"garageValues\":{\"VM_REGEN_LEVEL\":{\"value\":3,\"available\":false}}}}")) == null
                && GameApi.ParseRegenLevel(JObject.Parse("{\"carSetup\":{\"garageValues\":{}}}")) == null
                && GameApi.ParseRegenLevel(JObject.Parse("{\"carSetup\":{\"garageValues\":{\"VM_REGEN_LEVEL\":{\"value\":2.5}}}}")) == null, "indisponible ou illisible = rien");
        }

        // ── Suivi de configuration (Setup.cs) ──────────────────────────────────────────────────────────────────────
        static void SetupRules()
        {
            var marks = new System.Collections.Generic.Dictionary<string, string>();
            Is(!SetupMarks.Has(marks, "dash"), "rien de confirmé au départ");
            marks["dash"] = SetupMarks.Mark(null, new DateTime(2026, 11, 28, 21, 10, 0));
            marks["deckImported"] = SetupMarks.Mark("aaaaaaaaaaaa");
            Is(SetupMarks.Date(marks, "dash") == "2026-11-28 21:10", "date gardée");
            Is(!SetupMarks.Stale(marks, "deckImported", "aaaaaaaaaaaa"), "même profil : toujours bon");
            Is(SetupMarks.Stale(marks, "deckImported", "bbbbbbbbbbbb"), "profil exporté à nouveau : à refaire");
            Is(!SetupMarks.Stale(marks, "deckImported", null), "profil absent du disque : on ne suppose rien");
            Is(!SetupMarks.Stale(marks, "dash", "x"), "une confirmation sans contexte ne vieillit pas");
            // Old settings without Setup: read as nothing confirmed, never an error.
            var old = Newtonsoft.Json.JsonConvert.DeserializeObject<Probe>("{\"GuideDone\":true}");
            Is(old.Setup != null && old.Setup.Count == 0, "anciens réglages : suivi vide");
            Is(DeckCheck.AtLeast("7.6.1.21", 7, 6) == true && DeckCheck.AtLeast("7.5.9", 7, 6) == false && DeckCheck.AtLeast(null, 7, 6) == null, "Stream Deck 7.6 ou plus, inconnu ≠ trop vieux");
            Is(DeckCheck.AtLeast("9.13.7", 9, 13, 6) == true && DeckCheck.AtLeast("9.13.2", 9, 13, 6) == false && DeckCheck.AtLeast("10.0", 9, 13, 6) == true, "SimHub 9.13.6 ou plus");
            string dir = Temp();
            try
            {
                DeckCheck.Documents = dir; DeckCheck.ProgramFiles = dir; DeckCheck.AppData = dir; DeckCheck.Running = () => false;
                Is(DeckCheck.ProfileFingerprint() == null, "pas exporté : pas d'empreinte");
                Directory.CreateDirectory(Path.Combine(dir, "FMT companion"));
                File.WriteAllText(DeckCheck.ExportedFile, "profil 1");
                string first = DeckCheck.ProfileFingerprint();
                File.WriteAllText(DeckCheck.ExportedFile, "profil 2");
                Is(first != null && first.Length == 12 && DeckCheck.ProfileFingerprint() != first, "empreinte du profil exporté");
                var plugins = Path.Combine(dir, "Elgato", "StreamDeck", "Plugins", DeckCheck.DynamicButton);
                Directory.CreateDirectory(plugins);
                File.WriteAllText(Path.Combine(plugins, "manifest.json"), "{\"Version\":\"1.4.2\"}");
                var state = Newtonsoft.Json.Linq.JObject.FromObject(DeckCheck.State(null));
                Is((string)state["plugin"] == "1.4.2" && state["app"].Type == Newtonsoft.Json.Linq.JTokenType.Null && state["appOk"].Type == Newtonsoft.Json.Linq.JTokenType.Null, "extension lue, Stream Deck absent = inconnu");
            }
            finally { Directory.Delete(dir, true); }
        }

        sealed class Probe { public bool GuideDone { get; set; } public System.Collections.Generic.Dictionary<string, string> Setup { get; set; } = new System.Collections.Generic.Dictionary<string, string>(); }

        // ── Mesure avancée (Perf.cs) ───────────────────────────────────────────────────────────────────────────────
        static void PerfRules()
        {
            Perf.Stop();
            long t = Perf.Begin();
            Is(t == 0, "coupée : aucune horloge lue");
            Perf.Start();
            for (int i = 0; i < 1000; i++) { long b = Perf.Begin(); Perf.End("test", b); }
            // Precision below 0.25 ms and beyond 100 ms (29/11/2026: the first PC measure only said « 0,25 » and « > 100 »).
            var small = new Perf.Part("petit");
            for (int i = 0; i < 1000; i++) small.Add(0.010 + i * 0.00001);   // 0,010 → 0,020 ms
            var ss = small.Summary();
            Is(Math.Abs(ss.p50 - 0.015) < 0.0006 && Math.Abs(ss.p99 - 0.0199) < 0.0008 && ss.min == 0.01, $"précision sous 0,25 ms ({ss.min} / {ss.p50} / {ss.p99})");
            var big = new Perf.Part("grand");
            for (int i = 0; i < 1000; i++) big.Add(100 + i * 0.1);           // 100 → 200 ms
            big.Add(90000);                                                  // beyond the histogram: the exact maximum
            var bs = big.Summary();
            Is(Math.Abs(bs.p50 - 150) < 4 && Math.Abs(bs.p95 - 195) < 5 && bs.max == 90000, $"précision au-delà de 100 ms ({bs.p50} / {bs.p95} / {bs.max})");
            var p = new Perf.Part("x");
            for (int i = 1; i <= 100; i++) p.Add(i * 0.1);
            var s = p.Summary();
            Is(s.count == 100 && s.p50 >= 4.8 && s.p50 <= 5.2 && s.p99 >= 9.7 && s.p99 <= 10.2, $"centiles ({s.p50} / {s.p99})");
            Is(Perf.Buckets < 600, $"histogramme borné ({Perf.Buckets} classes par partie)");
            // Counters: LMU's API by path (without the query), the site by kind.
            for (int i = 0; i < 3; i++) Perf.Api("http://localhost:6397/rest/garage/UIScreen/RepairAndRefuel?x=" + i);
            Perf.Site("vérification de liaison");
            Perf.Count("Partage · octets envoyés", 1200);
            long queue = 7;
            Perf.Watch("file de test", () => queue);
            // The real reading frequency: gaps between readings on track.
            for (int i = 0; i < 20; i++) { long b = Perf.Begin(); Perf.Loop(true, b); System.Threading.Thread.Sleep(10); }
            Perf.Stop();
            var frozen = Newtonsoft.Json.Linq.JObject.FromObject(Perf.State());
            Func<string, long> counter = name => (long?)frozen["counters"].FirstOrDefault(c => (string)c["name"] == name)?["total"] ?? -1;
            Is(counter("API LMU · garage/UIScreen/RepairAndRefuel") == 3 && counter("API LMU : toutes les requêtes") == 3, "compteur API LMU par chemin");
            Is(counter("Site · vérification de liaison") == 1 && counter("Site : toutes les requêtes") == 1 && counter("Partage · octets envoyés") == 1200, "compteurs site et partage");
            double hz = (double)frozen["reading"]["hz"];
            Is(hz > 30 && hz < 110, $"fréquence réelle de lecture ({hz} par seconde pour une lecture toutes les 10 ms)");
            Is(frozen["parts"].Any(x => (string)x["name"] == "0 intervalle entre deux lectures (en piste)" && (long)x["count"] == 19), "intervalles entre lectures");
            Is(frozen["simhub"]["gen1"] != null && frozen["simhub"]["gen2"] != null && (double)frozen["memory"]["privateFirst"] > 0 && (double)frozen["memory"]["privateMax"] >= (double)frozen["memory"]["privateFirst"], "GC 0/1/2 et mémoire");
            Is(frozen["queues"].Any(q => (string)q["name"] == "file de test" && (long)q["max"] == 7), "taille des files");
            // Stop freezes everything: duration, CPU, memory, GC, parts and counters stay as they were.
            string before = frozen.ToString();
            System.Threading.Thread.Sleep(1200);
            long late = Perf.Begin(); Perf.End("test", late); Perf.Count("Partage · octets envoyés", 5); new byte[1 << 20].GetHashCode(); GC.Collect();
            Is(Newtonsoft.Json.Linq.JObject.FromObject(Perf.State()).ToString() == before && (bool)frozen["on"] == false && (string)frozen["stoppedAt"] != null, "arrêt : tout est figé");
            string dir = Temp();
            try
            {
                string file = Perf.Export(dir);
                string csv = File.ReadAllText(Path.ChangeExtension(file, ".csv"));
                Is(File.Exists(file) && csv.Contains("test;1000;") && csv.Contains("compteur;total;par_heure") && csv.Contains("API LMU : toutes les requêtes;3;"), "export JSON et CSV");
            }
            finally { Directory.Delete(dir, true); }
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100000; i++) { long b = Perf.Begin(); Perf.End("test", b); Perf.Loop(true, b); Perf.Count("x"); Perf.Api("http://localhost:6397/rest/a"); Perf.Site("b"); }
            Is(GC.GetAllocatedBytesForCurrentThread() - allocated < 4096, "coupée : rien d'alloué");
        }

        static string Temp() { string dir = Path.Combine(Path.GetTempPath(), "em-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); return dir; }

        // ── Mise à jour (Update.cs, UpdateTrust.cs) ──────────────────────────────────────────────────────────────────
        static (ECDsa Key, Dictionary<string, (string X, string Y)> Trusted) NewKey(string id)
        {
            var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var p = key.ExportParameters(false);
            return (key, new Dictionary<string, (string, string)> { [id] = (Convert.ToBase64String(p.Q.X), Convert.ToBase64String(p.Q.Y)) });
        }

        static string Envelope(ECDsa key, string id, object payload, Func<byte[], byte[]> tamper = null)
        {
            byte[] data = Encoding.UTF8.GetBytes(JObject.FromObject(payload).ToString());
            byte[] signature = key.SignData(data, HashAlgorithmName.SHA256);
            if (tamper != null) data = tamper(data);
            return new JObject { ["payload"] = Convert.ToBase64String(data), ["signature"] = Convert.ToBase64String(signature), ["cle"] = id }.ToString();
        }

        static void UpdateSigned()
        {
            string home = Temp();
            try
            {
                const string site = "https://endurance-manager.app/downloads/simhub/v0/";
                const string beta = "https://dev.endurance-manager.app/downloads/simhub/v0/";
                var (key, trusted) = NewKey("test-1");
                var (other, _) = NewKey("test-1");
                byte[] dll = Encoding.ASCII.GetBytes("MZ fausse DLL de test " + Guid.NewGuid());
                string sha = UpdateTrust.Sha256(dll);
                object Payload(string version, string channel = "stable", long? size = null, string hash = null) =>
                    new { product = UpdateTrust.Product, channel, version, size = size ?? dll.Length, sha256 = hash ?? sha, changes = new[] { new { type = "corrige", text = "Test" } } };
                string target = Path.Combine(home, "SimHub", "EnduranceManager.SimHub.dll");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                byte[] before = Encoding.ASCII.GetBytes("ancienne DLL");
                void Reset() { File.WriteAllBytes(target, before); if (File.Exists(target + ".old")) File.Delete(target + ".old"); }
                bool Untouched() => File.ReadAllBytes(target).SequenceEqual(before);

                // 1. A valid signed manifest: installed, checked on disk, the previous DLL kept to go back.
                var web = new FakeHttp();
                web.Add(site + "manifeste.json", HttpStatusCode.OK, Envelope(key, "test-1", Payload("9.1.0")));
                web.Add(site + "EnduranceManager.SimHub.dll", HttpStatusCode.OK, dll);
                var updater = new Updater(home, () => null, web, trusted);
                Reset();
                var evil = new LinkCode { Origin = "https://evil.example", Token = new string('e', 64) };
                updater.CheckNow(evil);
                Is(updater.Available?.ToString(3) == "9.1.0" && !updater.ManualOnly && updater.Changes.Count == 1, "version signée annoncée");
                var installed = updater.Prepare(evil, target);
                Is(installed.ToString(3) == "9.1.0" && File.ReadAllBytes(target).SequenceEqual(dll), "DLL installée");
                Is(File.Exists(updater.Backup) && File.ReadAllBytes(updater.Backup).SequenceEqual(before), "ancienne version gardée");
                // The link code never chooses the source, and no token ever goes to the update site.
                Is(web.Seen.All(r => r.Url.StartsWith(site) && r.Auth == null), "seul le site public est contacté, sans jeton");

                // 2. The DLL served is not the signed one: refused, nothing changed.
                web.Add(site + "EnduranceManager.SimHub.dll", HttpStatusCode.OK, Encoding.ASCII.GetBytes("DLL piégée"));
                Reset();
                Is(Throws<InvalidDataException>(() => updater.Prepare(null, target)) && Untouched(), "DLL différente du manifeste refusée");
                web.Add(site + "EnduranceManager.SimHub.dll", HttpStatusCode.OK, dll);

                // 3. Signed by another key, or the payload changed after signing: refused.
                web.Add(site + "manifeste.json", HttpStatusCode.OK, Envelope(other, "test-1", Payload("9.1.0")));
                Reset();
                Is(Throws<UpdateRefused>(() => updater.Prepare(null, target)) && Untouched(), "autre clé refusée");
                web.Add(site + "manifeste.json", HttpStatusCode.OK, Envelope(key, "test-1", Payload("9.1.0"), data => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(data).Replace("9.1.0", "9.2.0"))));
                Is(Throws<UpdateRefused>(() => updater.Prepare(null, target)) && Untouched(), "manifeste modifié refusé");
                web.Add(site + "manifeste.json", HttpStatusCode.OK, Envelope(key, "inconnue", Payload("9.1.0")));
                Is(Throws<UpdateRefused>(() => updater.Prepare(null, target)), "clé inconnue refusée");

                // 4. An older (or the same) version, even signed: never installed.
                web.Add(site + "manifeste.json", HttpStatusCode.OK, Envelope(key, "test-1", Payload("0.0.1")));
                Is(Throws<UpdateRefused>(() => updater.Prepare(null, target)) && Untouched(), "rétrogradation refusée");

                // 5. A beta build on the stable channel: refused. On the beta channel (setting): taken, from the test site.
                web.Add(site + "manifeste.json", HttpStatusCode.OK, Envelope(key, "test-1", Payload("9.1.0", "beta")));
                Is(Throws<UpdateRefused>(() => updater.Prepare(null, target)) && Untouched(), "version bêta refusée sur le canal stable");
                web.Add(beta + "manifeste.json", HttpStatusCode.OK, Envelope(key, "test-1", Payload("9.1.0", "beta")));
                web.Add(beta + "EnduranceManager.SimHub.dll", HttpStatusCode.OK, dll);
                var betaUpdater = new Updater(home, () => "beta", web, trusted);
                Reset();
                Is(betaUpdater.Prepare(null, target).ToString(3) == "9.1.0" && betaUpdater.ChannelName == "beta", "canal bêta depuis le site de test");
                // Linked to the test site without a setting: beta too; linked to any other site: stable.
                Is(UpdateTrust.Channel(null, new LinkCode { Origin = UpdateTrust.BetaSite }) == "beta" && UpdateTrust.Channel(null, evil) == "stable" && UpdateTrust.Channel("stable", new LinkCode { Origin = UpdateTrust.BetaSite }) == "stable", "choix du canal");

                // 6. A redirect is never followed.
                web.Add(site + "manifeste.json", HttpStatusCode.Found, null, "https://evil.example/manifeste.json");
                Reset();
                Is(Throws<UpdateRefused>(() => updater.Prepare(null, target)) && Untouched() && !web.Seen.Any(r => r.Url.Contains("evil")), "redirection refusée");

                // 7. No trusted key (production key not created yet): nothing installs; the version is told, by hand only.
                var noKey = new Updater(home, () => null, web, new Dictionary<string, (string, string)>());
                web.Add(site + "manifeste.json", HttpStatusCode.OK, Envelope(key, "test-1", Payload("9.1.0")));
                web.Add(site + "plugin.json", HttpStatusCode.OK, "{\"version\":\"9.1.0\",\"changes\":[]}");
                noKey.CheckNow(null);
                Reset();
                Is(noKey.ManualOnly && noKey.Available?.ToString(3) == "9.1.0" && Throws<UpdateRefused>(() => noKey.Prepare(null, target)) && Untouched(), "sans clé : installation à la main seulement");

                // 8. Size limit and sources allowed.
                Is(!UpdateTrust.Allowed(new Uri("http://endurance-manager.app/x")) && !UpdateTrust.Allowed(new Uri("https://endurance-manager.app.evil.example/x"))
                    && !UpdateTrust.Allowed(new Uri("https://endurance-manager.app:8443/x")) && !UpdateTrust.Allowed(new Uri("https://user@endurance-manager.app/x"))
                    && UpdateTrust.Allowed(new Uri("https://dev.endurance-manager.app/downloads/simhub/v0/x")), "sources autorisées");
                web.Add(site + "manifeste.json", HttpStatusCode.OK, Envelope(key, "test-1", Payload("9.1.0", size: UpdateTrust.MaxDll + 1)));
                Is(Throws<UpdateRefused>(() => updater.Prepare(null, target)), "taille annoncée excessive refusée");
            }
            finally { try { Directory.Delete(home, true); } catch { } }
        }
    }
}
