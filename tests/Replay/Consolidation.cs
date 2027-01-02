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
                ("Mesure avancée : coupée ne coûte rien, précise, figée à l'arrêt, concurrence, compteurs, export", PerfRules),
                ("Partage : files bornées aux images récentes, rien de l'ancien code après un changement", LiveQueues),
                ("Journal local des erreurs : toujours actif, une fois par sorte, secrets masqués, taille bornée", LocalErrors),
                ("Garde du Control Mapper : noms internes de SimHub vérifiés avant toute écriture", MapperGuard),
            })
            {
                failures = 0;
                try { test(); } catch (Exception e) { failures++; Console.WriteLine("      exception : " + e); }
                Console.WriteLine((failures == 0 ? "OK    " : "ÉCHEC ") + name);
                ok &= failures == 0;
            }
            return ok;
        }

        // ── Garde du Control Mapper (MapperShape.cs, audit du 23/12/2026) ─────────────────────────────────────────────
        // Copies réduites des classes internes de SimHub, avec les noms que les outils de maintenance lisent et écrivent.
        class FakeButton { public string TargetRole; public int ButtonId; }
        class FakeReadOnlyButton { public string TargetRole { get; } = "EM - Profil 1"; public int ButtonId; }
        class FakeIdButton { public int TargetRole; public int ButtonId; }
        class FakeMap { public List<object> Buttons = new List<object>(); public List<object> POVDirections; public List<object> AxisToButtons = new List<object>(); public List<object> VirtualButtons = new List<object>(); }
        class FakeSource { public FakeMap ControllerMapping = new FakeMap(); }
        class FakeOutput { public FakeMap ControllerMapping = new FakeMap(); }
        class FakeSettings { public string OutputMode = "VJoy"; public List<FakeSource> ControllerMappings = new List<FakeSource>(); public FakeOutput OutputMapping = new FakeOutput(); }
        class FakeMapper { public FakeSettings controlMapperPluginSettings = new FakeSettings(); public void SaveSettings() { } }
        class FakeMapperNoSave { public FakeSettings controlMapperPluginSettings = new FakeSettings(); }
        static FakeMapper Mapper(object sourceButton = null, object outputButton = null)
        {
            var m = new FakeMapper();
            var source = new FakeSource(); source.ControllerMapping.Buttons.Add(sourceButton ?? new FakeButton { TargetRole = "EM - Black box - Plus" });
            m.controlMapperPluginSettings.ControllerMappings.Add(source);
            m.controlMapperPluginSettings.OutputMapping.ControllerMapping.Buttons.Add(outputButton ?? new FakeButton { ButtonId = 3 });
            return m;
        }
        static void MapperGuard()
        {
            Is(MapperShape.Check(Mapper()) == null, "forme actuelle du Control Mapper acceptée");
            Is(MapperShape.Check(null) != null, "Control Mapper absent refusé");
            Is(MapperShape.Check(new FakeMapperNoSave()) is string a && a.Contains("SaveSettings"), "sans SaveSettings : refusé, le nom manquant est dit");
            Is(MapperShape.Check(Mapper(new FakeReadOnlyButton())) is string b && b.Contains("TargetRole"), "TargetRole en lecture seule : refusé");
            Is(MapperShape.Check(Mapper(null, new FakeIdButton())) is string c && c.Contains("TargetRole"), "TargetRole d'un autre type : refusé");
            var renamed = Mapper(); renamed.controlMapperPluginSettings = null;
            Is(MapperShape.Check(renamed) is string d && d.Contains("controlMapperPluginSettings"), "réglages introuvables : refusé");
            var button = new FakeButton { TargetRole = "EM - Black box - Plus" };
            MapperShape.Set(button, "TargetRole", null);
            Is(button.TargetRole == null && (string)MapperShape.Member(new FakeButton { TargetRole = "x" }, "TargetRole") == "x", "lecture et écriture par nom inchangées");
        }

        // ── Journal local des erreurs (ErrorJournal.cs, audit du 23/12/2026) ─────────────────────────────────────────
        static void LocalErrors()
        {
            string home = Temp();
            bool wasOn = Report.On;
            try
            {
                ErrorJournal.FolderOverride = home;
                ErrorJournal.Reset();
                Report.On = false;
                Report.Error("Lecture du jeu", new InvalidOperationException("copie instable"));
                Report.Error("Lecture du jeu", new InvalidOperationException("copie instable"));
                Report.Error("Partage", new Exception("Bearer " + new string('b', 64) + " EMCOMBO1 https://endurance-manager.app " + new string('c', 64) + " EMCOMBO1"));
                var lines = System.IO.File.ReadAllLines(ErrorJournal.FilePath);
                Is(lines.Length == 2, "module coupé : deux sortes d'erreurs notées une fois chacune (" + lines.Length + " lignes)");
                Is(lines[0].Contains("Lecture du jeu") && lines[0].Contains("copie instable"), "la première erreur est lisible");
                Is(!lines[1].Contains(new string('b', 64)) && !lines[1].Contains(new string('c', 64)) && !lines[1].Contains("EMCOMBO1"), "jeton et code de liaison masqués");
                Is(ErrorJournal.Last(1).Count == 1 && ErrorJournal.Last(1)[0] == lines[1], "dernières lignes pour le diagnostic");
                for (int i = 0; i < 400; i++) ErrorJournal.Error("Charge " + i, new Exception(new string('x', 2000)));
                Is(new System.IO.FileInfo(ErrorJournal.FilePath).Length <= ErrorJournal.MaxBytes, "fichier borné à 256 Ko");
                Is(System.IO.File.Exists(ErrorJournal.PreviousPath), "l'ancien fichier est gardé à côté");
                Is(ErrorJournal.Last(1)[0].Contains("plus de 200 sortes"), "au-delà de 200 sortes, une seule ligne le dit");
                string blocked = System.IO.Path.Combine(home, "bloque");
                System.IO.File.WriteAllText(blocked, "un fichier à la place du dossier");
                ErrorJournal.FolderOverride = blocked;
                ErrorJournal.Reset();
                Report.Error("Disque", new Exception("rien")); // ne doit jamais lever
            }
            finally { Report.On = wasOn; ErrorJournal.FolderOverride = null; ErrorJournal.Reset(); try { Directory.Delete(home, true); } catch { } }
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
                web.Add(status, HttpStatusCode.OK, "{\"pilot\":\"Max\",\"community\":\"Équipe EM\"}");
                check.Verify(code);
                var ok = check.For(code);
                Is(ok.State == LinkCheck.Ok && ok.Pilot == "Max" && ok.Community == "Équipe EM" && ok.OkAt == now, "code valide confirmé");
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
                // « Mon équipe »: who is driving (TeamDriving.cs). The pilot's key goes to the site only, the relay gets the pass.
                var team = new TeamDriving(web, () => now);
                string passUrl = code.Origin + "/api/combos/plugin/live/watch/pass", drivers = "https://relais-dev.endurance-manager.app/drivers?pass=abc.def";
                web.Add(passUrl, HttpStatusCode.OK, "{\"url\":\"wss://relais-dev.endurance-manager.app/socket?pass=abc.def\"}");
                web.Add(drivers, HttpStatusCode.OK, "{\"drivers\":[{\"name\":\"Leo\",\"track\":\"Spa\",\"car\":\"Ferrari 499P\"},{\"name\":5}]}");
                web.Seen.Clear();
                team.Read(code);
                Is(web.Seen.Count == 2 && web.Seen[0].Auth == "Bearer " + code.Token && web.Seen[1].Url == drivers && web.Seen[1].Auth == null, "qui roule : clé au site seulement, laissez-passer au relais");
                now = now.AddSeconds(30);
                team.Read(code);
                Is(web.Seen.Count == 3, "qui roule : laissez-passer gardé");
                now = now.AddMinutes(5);
                web.Add(passUrl, HttpStatusCode.OK, "{\"url\":\"wss://evil.example/socket?pass=abc.def\"}");
                team.Read(code);
                Is(!web.Seen.Any(r => r.Url.Contains("evil")), "qui roule : autre adresse jamais suivie");
                web.Routes.Remove(passUrl); web.Routes.Remove(drivers);
                Is(team.For(null) == null, "qui roule : rien sans code");
                now = new DateTime(2026, 11, 28, 20, 0, 0);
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
            // SimHub open with the plugin: its own server holds 8686 on every address. The test's must take another port,
            // never share that one on 127.0.0.1 only (the tablet tests would then reach SimHub's: failure of 06/12/2026).
            Is(server.Network, "serveur de test sur le réseau (port " + port + ", sinon un autre programme garde ce port)");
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
            Is(SetupMarks.CommandMethod(marks)==null,"nouveau pilote : aucun choix implicite");
            marks["bbMethod"]=SetupMarks.Mark("keep");
            Is(SetupMarks.CommandMethod(marks)=="keep"&&!SetupMarks.Has(marks,"bb"),"choix de conserver ne confirme pas le test");
            marks.Remove("bbMethod");marks["bb"]=SetupMarks.Mark();
            Is(SetupMarks.CommandMethod(marks)=="existing","pilote déjà confirmé : pas de nouveau parcours imposé");
            marks.Remove("bb");
            Is(!SetupMarks.ValidCommandMethod("invalid"),"méthode inconnue refusée");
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
            Is(DeckCheck.KnownSimHubVersion("1.0.0.0", "9.13.9") == "9.13.9" && DeckCheck.KnownSimHubVersion("1.0.0.0", "1.0.0.0") == null, "métadonnées génériques SimHub ignorées");
            string dir = Temp();
            try
            {
                DeckCheck.Documents = dir; DeckCheck.ProgramFiles = dir; DeckCheck.AppData = dir; DeckCheck.Running = () => false;
                var d15 = DeckSize.Keys15; var d32 = DeckSize.Keys32;
                Is(DeckCheck.ProfileFingerprint() == null, "pas exporté : pas d'empreinte");
                Directory.CreateDirectory(Path.Combine(dir, "Endurance Manager"));
                File.WriteAllText(DeckCheck.ExportedFile(d15), "profil 1");
                string first = DeckCheck.ProfileFingerprint();
                File.WriteAllText(DeckCheck.ExportedFile(d15), "profil 2");
                string second = DeckCheck.ProfileFingerprint();
                Is(first != null && first.Length == 12 && second != first, "empreinte du profil exporté");
                File.WriteAllText(DeckCheck.ExportedFile(d32), "profil XL");
                Is(DeckCheck.ProfileFingerprint().Length == 12 && DeckCheck.ProfileFingerprint() != second, "deux tailles exportées : l'empreinte suit les deux");
                File.Delete(DeckCheck.ExportedFile(d32));
                string carried = DeckCheck.Carried(d15);
                string carriedXl = DeckCheck.Carried(d32);
                string carriedEss = DeckCheck.Carried(d15, "essentiel");
                string carriedXlEss = DeckCheck.Carried(d32, "essentiel");
                var hashes = new[] { carried, carriedXl, carriedEss, carriedXlEss };
                Is(hashes.All(h => System.Text.RegularExpressions.Regex.IsMatch(h ?? "", "^[0-9a-f]{12}$")) && hashes.Distinct().Count() == 4, "empreintes distinctes des quatre profils livrés avec le plugin (complet et essentiel)");
                Is(DeckCheck.NewProfile(first, carried) && !DeckCheck.NewProfile(carried, carried)
                    && !DeckCheck.NewProfile(null, carried) && !DeckCheck.NewProfile(first, null), "nouveau profil Stream Deck : dit seulement s'il diffère de celui exporté");
                // D4: never installed in ProfilesV3 -> no alert even if Documents holds an older copy.
                Is(!DeckCheck.AnyNew(), "D4 : aucun profil installé dans ProfilesV3 = aucune alerte même avec un vieux fichier dans Documents");
                // D3: fonctions-du-profil.txt matches ControlMapperRoleName in the shipped 15-key profile (no obsolete entries).
                string repoRoot = AppContext.BaseDirectory;
                while (repoRoot != null && !File.Exists(Path.Combine(repoRoot, "streamdeck", d15.File))) repoRoot = Path.GetDirectoryName(repoRoot);
                var shippedRoles = Commands.StreamDeckRolesReader.ReadArchiveRoles(File.ReadAllBytes(Path.Combine(repoRoot, "streamdeck", d15.File)));
                var expectedIds = new System.Collections.Generic.HashSet<string>(Commands.Catalog.All.Where(f => shippedRoles.Contains(f.Role)).Select(f => f.Id), StringComparer.Ordinal);
                var listedIds = new System.Collections.Generic.HashSet<string>(File.ReadAllLines(Path.Combine(repoRoot, "src", "commands", "fonctions-du-profil.txt")).Select(l => l.Trim()).Where(l => l.Length > 0), StringComparer.Ordinal);
                Is(listedIds.SetEquals(expectedIds) && !listedIds.Contains("Key.TC.Previous") && !listedIds.Contains("Wing.Previous") && !listedIds.Contains("Grille.Cycle") && !listedIds.Contains("Refuel.Minus10"),
                    "D3 : fonctions-du-profil.txt aligné sur ControlMapperRoleName du profil livré (" + listedIds.Count + " commandes)");
                // D3: ProfileCommands on Essentiel returns only Essentiel command IDs (no camera or mirror commands).
                var essBytes = File.ReadAllBytes(Path.Combine(repoRoot, "streamdeck", d15.EssentialFile));
                var essIds = Commands.StreamDeckRolesReader.ProfileCommands(essBytes, null);
                Is(essIds.Contains("Brakes.Toggle") && !essIds.Contains("Key.Camera.Cycle") && !essIds.Any(id => id.StartsWith("Mirror.", StringComparison.Ordinal)),
                    "D3 : ProfileCommands(Essentiel) ne coche que les commandes de course (" + essIds.Count + ")");
                // D3: ReadInstalledRoles reads both ControlMapperRoleName (ProfilesV3) and legacy rolename (ProfilesV2).
                string elgatoTest = Path.Combine(dir, "ElgatoRolesTest");
                string v3Dir = Path.Combine(elgatoTest, "ProfilesV3", "REAL.sdProfile", "Profiles", "P1");
                string v2Dir = Path.Combine(elgatoTest, "ProfilesV2", "LEGACY.sdProfile", "Profiles", "P2");
                Directory.CreateDirectory(v3Dir);
                Directory.CreateDirectory(v2Dir);
                using (var z = System.IO.Compression.ZipFile.OpenRead(Path.Combine(repoRoot, "streamdeck", d15.EssentialFile)))
                {
                    foreach (var entry in z.Entries.Where(e => e.FullName.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase)))
                    {
                        string outName = Path.Combine(v3Dir, Guid.NewGuid().ToString("N"));
                        Directory.CreateDirectory(outName);
                        using (var src = entry.Open()) using (var dst = File.Create(Path.Combine(outName, "manifest.json"))) src.CopyTo(dst);
                    }
                }
                File.WriteAllText(Path.Combine(v2Dir, "manifest.json"), "{\"Controllers\":[{\"Actions\":{\"0,0\":{\"Settings\":{\"rolename\":\"EM - Legacy - Test\"}}}}]}");
                var installedRoles = Commands.StreamDeckRolesReader.ReadInstalledRoles(elgatoTest);
                Is(installedRoles.Contains("EM - Voiture - Demande d'arrêt") && installedRoles.Contains("EM - Stand - Freins changer ou garder") && installedRoles.Contains("EM - Legacy - Test") && installedRoles.Count >= 25,
                    "D3 : ReadInstalledRoles lit ControlMapperRoleName (ProfilesV3) et rolename (ProfilesV2) (" + installedRoles.Count + " rôles)");
                // D2: role parity between 15-key Essentiel and XL Essentiel.
                var ess15Roles = Commands.StreamDeckRolesReader.ReadArchiveRoles(essBytes);
                var ess32Roles = Commands.StreamDeckRolesReader.ReadArchiveRoles(File.ReadAllBytes(Path.Combine(repoRoot, "streamdeck", d32.EssentialFile)));
                Is(ess15Roles.SetEquals(ess32Roles) && ess15Roles.Count > 0, "D2 : parité des rôles entre les profils Essentiel 15 touches et XL");
                // D6: export Essentiel dynamic buttons as individual .shsdb files for Mini / Neo / Plus.
                string shsdbDir = Path.Combine(dir, "TouchesShsdb");
                var exported = Commands.StreamDeckKeyExporter.Export(essBytes, shsdbDir);
                var exportedFiles = Directory.GetFiles(shsdbDir, "*.shsdb");
                bool allValidShsdb = exportedFiles.Length == 25 && exportedFiles.All(f =>
                {
                    var j = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(f));
                    return (int?)j["DesignWidth"] == 144 && (int?)j["DesignHeight"] == 144 && (int?)j["FormatVersion"] == 1 && (j["States"] as Newtonsoft.Json.Linq.JArray)?.Count > 0;
                });
                string pitShsdb = Path.Combine(shsdbDir, "Stand - demande-stand.shsdb");
                string readmePath = Path.Combine(shsdbDir, Commands.StreamDeckKeyExporter.ReadmeFileName);
                var exportedAgain = Commands.StreamDeckKeyExporter.Export(essBytes, shsdbDir);
                Is(exported.Count == 25 && exported.RoleCount == 24 && allValidShsdb
                    && File.Exists(pitShsdb) && File.ReadAllText(pitShsdb).Contains("EM - Voiture - Demande d'arrêt")
                    && File.Exists(readmePath) && File.ReadAllText(readmePath).Contains(".shsdb")
                    && exportedAgain.Count == 25 && Directory.GetFiles(shsdbDir, "*.shsdb").Length == 25,
                    "D6 : export .shsdb Essentiel valide et idempotent (25 fichiers, 24 commandes + pneus neufs)");
                DeckInPlace(dir);
                var plugins = Path.Combine(dir, "Elgato", "StreamDeck", "Plugins", DeckCheck.DynamicButton);
                Directory.CreateDirectory(plugins);
                File.WriteAllText(Path.Combine(plugins, "manifest.json"), "{\"Version\":\"1.4.2\"}");
                var prevPf64 = DeckCheck.ProgramFiles64;
                var prevReadVersion = DeckCheck.ReadVersion;
                try
                {
                    DeckCheck.ProgramFiles64 = null;
                    var state = Newtonsoft.Json.Linq.JObject.FromObject(DeckCheck.State(null));
                    Is((string)state["plugin"] == "1.4.2" && state["app"].Type == Newtonsoft.Json.Linq.JTokenType.Null && state["appOk"].Type == Newtonsoft.Json.Linq.JTokenType.Null, "extension lue, Stream Deck absent = inconnu");
                    // D3: 32-bit SimHub sees 64-bit Stream Deck via ProgramW6432 even when closed.
                    string pf64 = Path.Combine(dir, "ProgramW6432");
                    string exe64 = Path.Combine(pf64, "Elgato", "StreamDeck", "StreamDeck.exe");
                    Directory.CreateDirectory(Path.GetDirectoryName(exe64));
                    File.WriteAllText(exe64, "fake-exe");
                    DeckCheck.ProgramFiles = Path.Combine(dir, "EmptyX86");
                    DeckCheck.ProgramFiles64 = pf64;
                    DeckCheck.Running = () => false;
                    DeckCheck.ReadVersion = path => path == exe64 ? "7.6.1" : null;
                    var state64 = Newtonsoft.Json.Linq.JObject.FromObject(DeckCheck.State(null));
                    Is((string)state64["app"] == "7.6.1" && (bool)state64["appOk"] && !(bool)state64["running"], "D3 : Stream Deck 64 bits détecté via ProgramW6432 même fermé");
                }
                finally
                {
                    DeckCheck.ProgramFiles64 = prevPf64;
                    DeckCheck.ReadVersion = prevReadVersion;
                }
            }
            finally { Directory.Delete(dir, true); }
        }

        // The installed profile updated in place (DeckInstall.cs), with invented Stream Deck folders and a program that is
        // never really closed.
        static void DeckInPlace(string dir)
        {
            var size = DeckSize.Keys15;
            string root = DeckInstall.ProfilesFolder;
            string Profile(string id, string name, string model, string device, int hoursAgo)
            {
                string folder = Path.Combine(root, id + ".sdProfile");
                Directory.CreateDirectory(Path.Combine(folder, "Profiles", "OLD", "Images"));
                File.WriteAllText(Path.Combine(folder, "Profiles", "OLD", "manifest.json"), id);
                File.WriteAllText(Path.Combine(folder, "Profiles", "OLD", "Images", "a.png"), id);
                string manifest = Path.Combine(folder, "manifest.json");
                File.WriteAllText(manifest, new Newtonsoft.Json.Linq.JObject { ["Device"] = new Newtonsoft.Json.Linq.JObject { ["Model"] = model, ["UUID"] = device }, ["Name"] = name, ["AppIdentifier"] = "lmu.exe",
                    ["Pages"] = new Newtonsoft.Json.Linq.JObject { ["Current"] = "old" }, ["Version"] = "3.0" }.ToString());
                File.SetLastWriteTimeUtc(manifest, DateTime.UtcNow.AddHours(-hoursAgo));
                return folder;
            }
            string Name(string folder) => (string)Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(folder, "manifest.json")))["Name"];
            string repo = AppContext.BaseDirectory;
            while (repo != null && !File.Exists(Path.Combine(repo, "streamdeck", size.File))) repo = Path.GetDirectoryName(repo);
            string file = Path.Combine(repo, "streamdeck", size.File);

            var program = DeckInstall.Program; var quit = DeckInstall.Quit; var start = DeckInstall.Start; var pause = DeckInstall.Pause; var running = DeckCheck.Running;
            bool on = true, obeys = true; int started = 0;
            try
            {
                DeckInstall.Program = () => "StreamDeck.exe"; DeckInstall.Pause = ms => { }; DeckCheck.Running = () => on;
                DeckInstall.Quit = () => { if (obeys) on = false; };
                DeckInstall.Start = exe => { on = true; started++; };

                Is(DeckInstall.Ours(size).Count == 0 && !DeckInstall.Update(size, file, false).Ok && on, "aucun profil installé : rien n'est fermé");
                string first = Profile("AAA", "Endurance Manager · Racing", "20GBA9901", "deck", 90), copy = Profile("BBB", "Endurance Manager · Racing copie", "20GBA9901", "deck", 9),
                    current = Profile("CCC", "Endurance Manager · Racing copie 1", "20GBA9901", "deck", 1), mine = Profile("DDD", "Endurance Manager · Racing Spa perso", "20GBA9901", "deck", 0),
                    other = Profile("EEE", "Bureau", "20GBA9901", "deck", 0), xl = Profile("FFF", "Endurance Manager · Racing", "20GAT9901", "xl", 0);
                Is(DeckInstall.Ours(size).Select(p => p.Folder).SequenceEqual(new[] { current, copy, first }), "le profil utilisé en dernier, puis ses copies ; jamais ceux du pilote ni ceux d'un autre Stream Deck");
                Is(DeckInstall.Ours(DeckSize.Keys32).Single().Folder == xl, "Stream Deck XL reconnu à son modèle");

                obeys = false;
                var stuck = DeckInstall.Update(size, file, true);
                Is(!stuck.Ok && File.Exists(Path.Combine(current, "Profiles", "OLD", "manifest.json")) && Directory.Exists(copy) && started == 0, "Stream Deck ne se ferme pas : rien ne change");
                obeys = true;

                string bad = Path.Combine(dir, "mauvais.streamDeckProfile"); File.WriteAllText(bad, "pas une archive");
                Is(!DeckInstall.Update(size, bad, true).Ok && File.Exists(Path.Combine(current, "Profiles", "OLD", "manifest.json")) && Directory.Exists(copy) && started == 1, "fichier illisible : l'ancien profil reste, Stream Deck revient");

                var done = DeckInstall.Update(size, file, false);
                var manifest = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(current, "manifest.json")));
                Is(done.Ok && started == 2 && on, "profil mis à jour, Stream Deck relancé : " + done.Message);
                Is((string)manifest["Device"]["UUID"] == "deck" && (string)manifest["AppIdentifier"] == "lmu.exe", "le Stream Deck du profil et ses autres réglages restent");
                string page = ((string)manifest["Pages"]["Current"]).ToUpperInvariant();
                Is(!Directory.Exists(Path.Combine(current, "Profiles", "OLD")) && File.Exists(Path.Combine(current, "Profiles", page, "manifest.json")), "les anciennes touches laissent la place aux nouvelles");
                Is(Name(current) == "Endurance Manager · Racing copie 1" && Directory.GetDirectories(root).Length == 6, "aucun profil de plus ; le nom reste tant qu'un autre porte le nom d'origine");
                Is(Directory.GetFiles(DeckInstall.BackupRoot, "a.png", SearchOption.AllDirectories).Any(f => File.ReadAllText(f) == "CCC"), "l'ancien profil est gardé dans Documents");

                Is(DeckInstall.Update(size, file, true).Ok && !Directory.Exists(first) && !Directory.Exists(copy) && Name(current) == "Endurance Manager · Racing", "copies retirées, le profil reprend son nom");
                Is(Directory.Exists(mine) && Directory.Exists(other) && Directory.Exists(xl) && Directory.GetFiles(DeckInstall.BackupRoot, "a.png", SearchOption.AllDirectories).Select(File.ReadAllText).Intersect(new[] { "AAA", "BBB" }).Count() == 2, "les autres profils restent, les copies retirées sont gardées");
                // « Accueil » (XL): the pilot's own profile, the last used one, then the one chosen, kept by the next update.
                var big = DeckSize.Keys32; string bigFile = Path.Combine(repo, "streamdeck", big.File);
                Profile("G1", "Bureau XL", "20GAT9901", "xl", 5); Profile("G2", "Stream", "20GAT9901", "xl", 2); Profile("G3", "Ailleurs", "20GAT9901", "autre", 0);
                string Home() => Directory.GetFiles(Path.Combine(xl, "Profiles"), "manifest.json", SearchOption.AllDirectories).Select(File.ReadAllText).Where(t => t.Contains("profile.rotate"))
                    .SelectMany(t => Newtonsoft.Json.Linq.JObject.Parse(t).Descendants().OfType<Newtonsoft.Json.Linq.JObject>()).Where(o => ((string)o["UUID"] ?? "").EndsWith("profile.rotate") && o["Settings"] != null)
                    .Select(o => (string)o["Settings"]["ProfileUUID"]).Single();
                Is(DeckInstall.Update(big, bigFile, false).Ok && Home() == "G2", "touche Accueil : le profil du pilote utilisé en dernier, sur le même Stream Deck");
                Is(DeckInstall.Update(big, bigFile, false, "g1").Ok && Home() == "G1", "touche Accueil : le profil choisi");
                Is(DeckInstall.Update(big, bigFile, false).Ok && Home() == "G1" && DeckInstall.Update(big, bigFile, false, "G3").Ok && Home() == "G1", "touche Accueil : le choix reste à la mise à jour suivante, un profil d'un autre Stream Deck est ignoré");
                on = false; started = 0;
                Is(DeckInstall.Update(size, file, false).Ok && started == 0 && !on, "Stream Deck fermé : mis à jour sans l'ouvrir");

                // Soft update (D1, 02/01/2027): moved keys stay where the pilot put them, their settings refresh,
                // deleted EM keys do not come back, custom keys stay untouched.
                void ExtractReal(string zipPath, string folder)
                {
                    if (Directory.Exists(folder)) Directory.Delete(folder, true);
                    using (var zip = System.IO.Compression.ZipFile.OpenRead(zipPath))
                        foreach (var entry in zip.Entries)
                        {
                            int at = entry.FullName.IndexOf(".sdProfile/", StringComparison.Ordinal);
                            if (at < 0 || entry.FullName.EndsWith("/")) continue;
                            string dest = Path.Combine(folder, entry.FullName.Substring(at + ".sdProfile/".Length).Replace('/', Path.DirectorySeparatorChar));
                            Directory.CreateDirectory(Path.GetDirectoryName(dest));
                            using (var src = entry.Open()) using (var dst = File.Create(dest)) src.CopyTo(dst);
                        }
                }
                (string PagePath, Newtonsoft.Json.Linq.JObject Page, Newtonsoft.Json.Linq.JObject Actions) FindPageByName(string folder, string pageName)
                {
                    foreach (var pdir in Directory.GetDirectories(Path.Combine(folder, "Profiles")))
                    {
                        string mp = Path.Combine(pdir, "manifest.json");
                        if (!File.Exists(mp)) continue;
                        var j = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(mp));
                        if ((string)j["Name"] == pageName) return (mp, j, (Newtonsoft.Json.Linq.JObject)j["Controllers"][0]["Actions"]);
                    }
                    throw new InvalidOperationException("Page introuvable : " + pageName);
                }
                string FindPos(Newtonsoft.Json.Linq.JObject actions, string name) =>
                    actions.Properties().First(p => (string)p.Value["Name"] == name).Name;

                string soft15 = Path.Combine(root, "SOFT15.sdProfile");
                ExtractReal(file, soft15);
                var root15 = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(soft15, "manifest.json")));
                root15["Device"] = new Newtonsoft.Json.Linq.JObject { ["Model"] = "20GBA9901", ["UUID"] = "soft-deck" };
                root15["Name"] = size.Name;
                string root15Manifest = Path.Combine(soft15, "manifest.json");
                File.WriteAllText(root15Manifest, root15.ToString());
                File.SetLastWriteTimeUtc(root15Manifest, DateTime.UtcNow.AddMinutes(5));

                var stand15 = FindPageByName(soft15, "Stand");
                string pitPos = FindPos(stand15.Actions, "demande-stand"), brakesPos = FindPos(stand15.Actions, "freins"), newTyresPos = FindPos(stand15.Actions, "pneus-neufs");
                var pitObj = (Newtonsoft.Json.Linq.JObject)stand15.Actions[pitPos];
                var brakesObj = (Newtonsoft.Json.Linq.JObject)stand15.Actions[brakesPos];
                // Swap demande-stand (2,0) and freins (4,2), alter demande-stand's formula, delete pneus-neufs and put a custom key there.
                stand15.Actions[brakesPos] = pitObj;
                stand15.Actions[pitPos] = brakesObj;
                pitObj["Settings"]["StreamDeckButtonSetting"]["States"][0]["RichLabel"][0]["Formula"]["Expression"] = "'ANCIENNE_FORMULE'";
                stand15.Actions.Remove(newTyresPos);
                stand15.Actions[newTyresPos] = new Newtonsoft.Json.Linq.JObject { ["UUID"] = "com.elgato.custom.discord", ["Name"] = "Discord Mute", ["ActionID"] = "custom-1", ["Settings"] = new Newtonsoft.Json.Linq.JObject { ["channel"] = "course" } };
                File.WriteAllText(stand15.PagePath, stand15.Page.ToString());

                // Remove the earlier 15-key profile so Ours() selects SOFT15.
                Directory.Delete(current, true);
                var softDone = DeckInstall.Update(size, file, false);
                var stand15After = FindPageByName(soft15, "Stand");
                string pitFormulaAfter = (string)stand15After.Actions[brakesPos]["Settings"]["StreamDeckButtonSetting"]["States"][0]["RichLabel"][0]["Formula"]["Expression"];
                Is(softDone.Ok && softDone.Message.Contains("ta mise en page est gardée"), "mise à jour douce 15 touches : message clair : " + softDone.Message);
                Is((string)stand15After.Actions[brakesPos]["Name"] == "demande-stand" && pitFormulaAfter.Contains("PitKeyTime"), "mise à jour douce 15 touches : demande-stand reste déplacée et sa formule est actualisée");
                Is((string)stand15After.Actions[pitPos]["Name"] == "freins", "mise à jour douce 15 touches : freins reste déplacée");
                Is((string)stand15After.Actions[newTyresPos]["UUID"] == "com.elgato.custom.discord" && (string)stand15After.Actions[newTyresPos]["Settings"]["channel"] == "course", "mise à jour douce 15 touches : la touche perso reste intacte");
                Is(!stand15After.Actions.Properties().Any(p => (string)p.Value["Name"] == "pneus-neufs"), "mise à jour douce 15 touches : une touche retirée n'est pas réajoutée");
                Directory.Delete(soft15, true);

                // Soft update on XL: moved demande-stand stays put and Accueil still points to G1.
                string softXl = Path.Combine(root, "SOFTXL.sdProfile");
                ExtractReal(bigFile, softXl);
                var rootXl = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(softXl, "manifest.json")));
                rootXl["Device"] = new Newtonsoft.Json.Linq.JObject { ["Model"] = "20GAT9901", ["UUID"] = "xl" };
                rootXl["Name"] = big.Name;
                string rootXlManifest = Path.Combine(softXl, "manifest.json");
                File.WriteAllText(rootXlManifest, rootXl.ToString());
                File.SetLastWriteTimeUtc(rootXlManifest, DateTime.UtcNow.AddMinutes(5));
                var standXl = FindPageByName(softXl, "Stand");
                string xlPitPos = FindPos(standXl.Actions, "demande-stand");
                var xlPitObj = (Newtonsoft.Json.Linq.JObject)standXl.Actions[xlPitPos];
                standXl.Actions.Remove(xlPitPos);
                standXl.Actions["4,1"] = xlPitObj;
                File.WriteAllText(standXl.PagePath, standXl.Page.ToString());
                Directory.Delete(xl, true);
                var xlSoft = DeckInstall.Update(big, bigFile, false, "g1");
                var standXlAfter = FindPageByName(softXl, "Stand");
                string xlHome = (string)standXlAfter.Actions.Properties().Select(p => (Newtonsoft.Json.Linq.JObject)p.Value).Single(o => (string)o["UUID"] == "com.elgato.streamdeck.profile.rotate")["Settings"]["ProfileUUID"];
                Is(xlSoft.Ok && (string)standXlAfter.Actions["4,1"]["Name"] == "demande-stand" && xlHome == "G1", "mise à jour douce XL : touche déplacée gardée et Accueil mis à jour vers G1");
                Directory.Delete(softXl, true);

                // D4 & D2: ProfilesV3 stamp (em-empreinte.txt) independent of Documents, and Essentiel <-> Complet pack switch.
                string essFile = Path.Combine(repo, "streamdeck", size.EssentialFile);
                string d4Profile = Path.Combine(root, "D4PACK.sdProfile");
                ExtractReal(essFile, d4Profile);
                var d4Root = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(d4Profile, "manifest.json")));
                d4Root["Device"] = new Newtonsoft.Json.Linq.JObject { ["Model"] = "20GBA9901", ["UUID"] = "d4-deck" };
                d4Root["Name"] = size.Name;
                string d4RootPath = Path.Combine(d4Profile, "manifest.json");
                File.WriteAllText(d4RootPath, d4Root.ToString());
                File.SetLastWriteTimeUtc(d4RootPath, DateTime.UtcNow.AddMinutes(10));
                if (Directory.Exists(DeckCheck.ExportFolder)) Directory.Delete(DeckCheck.ExportFolder, true);
                var d4Inst = DeckInstall.Ours(size).First();
                Is(DeckInstall.InstalledPack(d4Inst) == "essentiel", "D2 : profil installé détecté comme Essentiel");
                Is(DeckInstall.IsOutdated(size, d4Inst) && DeckCheck.AnyNew(), "D4 : profil sans empreinte et Documents vide = à mettre à jour");
                // Stamp as up-to-date Essentiel: no alert even with Documents completely empty.
                File.WriteAllText(Path.Combine(d4Profile, DeckInstall.StampFile), "essentiel " + DeckCheck.Carried(size, "essentiel"));
                Is(!DeckInstall.IsOutdated(size, d4Inst) && !DeckCheck.AnyNew(), "D4 : profil à jour dans ProfilesV3 = aucune alerte même avec Documents vide");
                // Stamp as old hash: alert even with Documents empty.
                File.WriteAllText(Path.Combine(d4Profile, DeckInstall.StampFile), "essentiel 000000000000");
                Is(DeckInstall.IsOutdated(size, d4Inst) && DeckCheck.AnyNew(), "D4 : ancienne empreinte dans ProfilesV3 = alerte même avec Documents vide");
                // Update in place stamps the profile so deleting Documents leaves it up-to-date.
                var d4Updated = DeckInstall.Update(size, essFile, false, null, "essentiel");
                if (Directory.Exists(DeckCheck.ExportFolder)) Directory.Delete(DeckCheck.ExportFolder, true);
                Is(d4Updated.Ok && !DeckInstall.IsOutdated(size, d4Inst) && !DeckCheck.AnyNew(), "D4 : après mise à jour et Documents vidé, le profil reste à jour");
                // Switch Essentiel -> Complet replaces pages and updates stamp to complet.
                var toComplet = DeckInstall.Update(size, file, false, null, "complet");
                var afterComplet = DeckInstall.InstalledStamp(d4Inst);
                Is(toComplet.Ok && toComplet.Message.Contains("Complet") && afterComplet.Pack == "complet" && afterComplet.Fingerprint == DeckCheck.Carried(size, "complet"), "D2 : passage Essentiel → Complet remplace les pages et met à jour l'empreinte");
                // Switch Complet -> Essentiel restores 2-page layout and stamps essentiel.
                var toEss = DeckInstall.Update(size, essFile, false, null, "essentiel");
                var afterEss = DeckInstall.InstalledStamp(d4Inst);
                Is(toEss.Ok && toEss.Message.Contains("Essentiel") && afterEss.Pack == "essentiel" && afterEss.Fingerprint == DeckCheck.Carried(size, "essentiel"), "D2 : passage Complet → Essentiel revient aux 2 pages et met à jour l'empreinte");
                Directory.Delete(d4Profile, true);
            }
            finally
            {
                DeckInstall.Program = program; DeckInstall.Quit = quit; DeckInstall.Start = start; DeckInstall.Pause = pause; DeckCheck.Running = running;
            }
        }

        sealed class Probe { public bool GuideDone { get; set; } public System.Collections.Generic.Dictionary<string, string> Setup { get; set; } = new System.Collections.Generic.Dictionary<string, string>(); }

        // ── Mesure avancée (Perf.cs) ───────────────────────────────────────────────────────────────────────────────
        static void PerfRules()
        {
            Perf.Reset();
            Is(Perf.Begin() == 0 && Perf.State() == null, "coupée : aucune horloge lue, aucune mesure");
            // Precision: a few microseconds, 0,1–10 ms, 10–1000 ms, and the exceptional (29/11/2026: the first PC measure
            // said « 0,25 » for a 0,039 ms maximum and « > 100 » beyond).
            foreach (var (lo, hi) in new[] { (0.002, 0.004), (0.010, 0.020), (0.1, 10.0), (10.0, 1000.0) })
            {
                var part = new Perf.Part("plage");
                for (int i = 0; i < 1000; i++) part.Add(lo + (hi - lo) * i / 999.0);
                var st = part.Summary();
                double Truth(double q) => lo + (hi - lo) * (Math.Ceiling(q * 1000) - 1) / 999.0;
                bool close(double got, double q) => Math.Abs(got - Truth(q)) <= Truth(q) * 0.03 + 0.000001;
                Is(close(st.p50, 0.5) && close(st.p90, 0.9) && close(st.p95, 0.95) && close(st.p99, 0.99) && st.min == Math.Round(lo, 6) && st.max <= hi && st.p99 <= st.max && st.p50 >= st.min,
                    $"précision {lo}–{hi} ms : P50 {st.p50} P90 {st.p90} P95 {st.p95} P99 {st.p99} (min {st.min}, max {st.max})");
            }
            var quick = new Perf.Part("rapide");
            for (int i = 0; i < 100; i++) quick.Add(0.001 + i * 0.00038);   // up to 0,039 ms, the case of the first measure
            var qs = quick.Summary();
            Is(qs.p99 <= qs.max && qs.max < 0.04 && qs.p99 > 0.03, $"P99 jamais au-dessus du maximum ({qs.p99} / {qs.max})");
            var huge = new Perf.Part("exceptionnel");
            huge.Add(5); huge.Add(90000);
            Is(huge.Summary().max == 90000 && huge.Summary().p99 == 90000, "valeur au-delà de 60 s : maximum exact");
            Is(Perf.Buckets < 600, $"histogramme borné ({Perf.Buckets} classes par partie)");

            // A measure: counters, LMU's API, the site (through the handler), the reading frequency.
            Perf.Start("test");
            for (int i = 0; i < 1000; i++) { long b = Perf.Begin(); Perf.End("test", b); }
            Perf.Lmu("http://localhost:6397/rest/garage/UIScreen/RepairAndRefuel?x=1", 2.5, 1000, true, false);
            Perf.Lmu("http://localhost:6397/rest/garage/UIScreen/RepairAndRefuel", 3000, 0, false, true);
            Perf.Lmu("http://localhost:6397/rest/watch/sessionInfo", 1, 0, false, false);
            var web = new FakeHttp();
            web.Add("https://endurance-manager.app/api/combos/plugin/status", HttpStatusCode.OK, "{\"pilot\":\"Max\"}");
            web.Add("https://endurance-manager.app/api/combos/plugin/session", HttpStatusCode.Forbidden, "non");
            using (var client = new HttpClient(new Perf.SiteHandler(web)))
            {
                client.GetAsync("https://endurance-manager.app/api/combos/plugin/status").GetAwaiter().GetResult().Dispose();
                client.PostAsync("https://endurance-manager.app/api/combos/plugin/session", new StringContent("12345")).GetAwaiter().GetResult().Dispose();
                try { client.GetAsync("https://endurance-manager.app/api/combos/plugin/report").GetAwaiter().GetResult(); } catch { }
                try { client.GetAsync("http://localhost:6397/rest/x").GetAwaiter().GetResult(); } catch { }
            }
            Perf.Count("Partage · octets utiles envoyés", 1200);
            Perf.Max("Partage · plus gros message complet (octets)", 300); Perf.Max("Partage · plus gros message complet (octets)", 4200); Perf.Max("Partage · plus gros message complet (octets)", 10);
            long queue = 7;
            Perf.Watch("file de test", () => queue);
            string state = "en piste";
            Perf.Track("état de test", () => state);
            for (int i = 0; i < 20; i++) { long b = Perf.Begin(); Perf.Loop(true, b, watched: i >= 10); if (i >= 10) { Thread.Sleep(3); Perf.Extra(); } Thread.Sleep(10); }
            Thread.Sleep(1100);
            state = "menus";
            Thread.Sleep(1100);
            Perf.Stop();
            var frozen = JObject.FromObject(Perf.State());
            Func<string, long> counter = name => (long?)frozen["counters"].FirstOrDefault(c => (string)c["name"] == name)?["total"] ?? -1;
            Is(counter("API LMU : requêtes") == 3 && counter("API LMU · garage/UIScreen/RepairAndRefuel") == 2 && counter("API LMU : délais dépassés") == 1 && counter("API LMU : échecs") == 1 && counter("API LMU : octets reçus") == 1000, "API LMU : par chemin, délais, échecs, octets");
            Is(counter("Site : requêtes") == 3 && counter("Site · vérification de liaison") == 1 && counter("Site · séance Mémo envoyée") == 1 && counter("Site : erreurs") == 2 && counter("Site : octets envoyés") == 5, $"site : sortes, erreurs, octets envoyés ({counter("Site : requêtes")}, {counter("Site : erreurs")})");
            Is(frozen["maxima"].Any(m => (string)m["name"] == "Partage · plus gros message complet (octets)" && (long)m["max"] == 4200), "partage : plus gros message");
            double hz = (double)frozen["reading"]["mainHz"];
            Is(hz > 20 && hz < 110 && (long)frozen["reading"]["mainStalls"] == 0, $"fréquence réelle des lectures principales ({hz} Hz)");
            Is((double)frozen["reading"]["watchedHz"] > (double)frozen["reading"]["mainHz"], $"mur regardé : lectures rapides comptées ({frozen["reading"]["watchedHz"]} Hz)");
            var times = frozen["states"]["état de test"];
            Is(times != null && (double?)times["en piste"] >= 1 && (double?)times["menus"] >= 0, $"temps par état ({times})");
            Is(frozen["simhub"]["gc"]["gen1"] != null && frozen["simhub"]["privateMb"]["first"] != null && frozen["simhub"]["threads"]["max"] != null && frozen["simhub"]["handles"] != null && frozen["simhub"]["cpuSamples"]["p99"] != null, "CPU, mémoire, fils, poignées, GC 0/1/2");
            Is(frozen["queues"].Any(q => (string)q["name"] == "file de test" && (long)q["max"] == 7), "taille des files");
            Is((double)frozen["cost"]["nsPerMeasure"] > 0 && frozen["cost"]["msPerSecond"] != null, "coût de la mesure");
            Is((string)frozen["scenario"] == "test" && frozen["context"] != null, "scénario et contexte");

            // Stop freezes everything: an export now and one later say the same, even if the process keeps running.
            string before = frozen.ToString();
            Thread.Sleep(1200);
            long late = Perf.Begin(); Perf.End("test", late); Perf.Count("Partage · octets utiles envoyés", 5); Perf.Loop(true, 1);
            var garbage = new List<byte[]>(); for (int i = 0; i < 50; i++) garbage.Add(new byte[100000]);
            GC.Collect(0);
            Is(JObject.FromObject(Perf.State()).ToString() == before && (bool)frozen["on"] == false && (string)frozen["stoppedAt"] != null, "arrêt : tout est figé (durée, CPU, mémoire, GC, compteurs)");
            string dir = Temp();
            try
            {
                string json1 = Perf.Export(dir, "json");
                Thread.Sleep(1100);
                string csv = Perf.Export(dir, "csv");
                var exported = JObject.Parse(File.ReadAllText(json1));
                string csvText = File.ReadAllText(csv);
                Is(exported["state"]["seconds"].ToString() == frozen["seconds"].ToString() && exported["state"]["minutes"] != null, "export JSON : le même instantané, avec la tendance");
                Is(csvText == Perf.Csv(exported).Replace("\r\n", Environment.NewLine) || csvText.Contains("durée_s;" + frozen["seconds"]), "export CSV : mêmes chiffres que le JSON");
                Is(csvText.Contains("test;1000;") && csvText.Contains("compteur;total;par_heure") && csvText.Contains("API LMU : requêtes;3;") && csvText.Contains("p90_ms"), "CSV : parties (P90), compteurs, mesures");
            }
            finally { Directory.Delete(dir, true); }

            // Start, Stop, State and Export at the same time, from several threads: no exception, never half a snapshot.
            int errors = 0; string first = null;
            string dir2 = Temp();
            try
            {
                var workers = Enumerable.Range(0, 6).Select(w => new Thread(() =>
                {
                    for (int i = 0; i < 40; i++)
                        try
                        {
                            switch ((w + i) % 6)
                            {
                                case 0: Perf.Start("concurrence"); break;
                                case 1: Perf.Stop(); break;
                                case 2: { var st = Perf.State(); if (st != null) JObject.FromObject(st); break; }
                                case 3: try { Perf.Export(dir2); } catch (InvalidOperationException) { } break;
                                case 4: { long b = Perf.Begin(); Perf.End("x", b); Perf.Count("y"); Perf.Loop(true, b); break; }
                                case 5: Perf.Reset(); break;
                            }
                        }
                        catch (Exception e) { if (Interlocked.Increment(ref errors) == 1) first = e.GetType().Name + " " + e.Message; }
                })).ToList();
                workers.ForEach(t => t.Start());
                workers.ForEach(t => t.Join());
            }
            finally { Perf.Reset(); Directory.Delete(dir2, true); }
            Is(errors == 0, $"Start/Stop/State/Export/Reset en même temps : {errors} erreur(s) {first}");

            // Off: nothing is allocated, nothing runs.
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100000; i++) { long b = Perf.Begin(); Perf.End("test", b); Perf.Loop(true, b); Perf.Extra(); Perf.Count("x"); Perf.Max("x", i); Perf.Lmu("http://localhost:6397/rest/a", 1, 1, true, false); }
            Is(GC.GetAllocatedBytesForCurrentThread() - allocated < 4096, "coupée : rien d'alloué");
            Is(Perf.State() == null, "coupée : aucune mesure ne se crée seule");
        }

        // The car's frames waiting to go stay bounded, the most recent kept (LiveShare.Recent), whatever the sender does.
        static void LiveQueues()
        {
            var many = Enumerable.Range(0, 500).Select(i => new object[] { i }).ToList();
            var kept = LiveShare.Recent(many);
            Is(kept.Count == LiveShare.MaxFrames && (int)kept[0][0] == 500 - LiveShare.MaxFrames && (int)kept.Last()[0] == 499, "images en attente : 60 au plus, les plus récentes");
            var live = new LiveShare(() => null);
            var sample = new Sample { LapDist = 1, Speed = 10 };
            for (int i = 0; i < 1000; i++) live.Frame(sample);
            var buffer = new byte[LmuMemory.Size];
            for (int i = 0; i < 200; i++) { live.Fast(buffer); for (int k = 0; k < 3; k++) live.Frame(sample); }
            var pending = typeof(LiveShare).GetField("fastPending", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(live) as Dictionary<string, object>;
            int frames = pending != null && pending.TryGetValue("tm", out var tm) ? ((List<object[]>)tm).Count : 0;
            Is(frames <= LiveShare.MaxFrames, $"message rapide jamais envoyé : {frames} images gardées au plus (sans limite avant)");
            live.LinkChanged();
            pending = typeof(LiveShare).GetField("fastPending", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(live) as Dictionary<string, object>;
            Is(pending == null, "changement de code : rien de l'ancien code ne reste en file");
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

        // Exercise the real PowerShell watchdog on a disposable sleeping process, never SimHub.
        static void RestartProcessCheck()
        {
            string root = Temp();
            string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            string exe = Path.Combine(Environment.SystemDirectory, "where.exe");
            try {
                foreach (bool stuck in new[] { false, true }) {
                    string log = Path.Combine(root, stuck ? "stuck.log" : "normal.log");
                    string ready = log + ".ready", go = log + ".go";
                    using (var target = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ps, "-NoProfile -NonInteractive -Command \"Start-Sleep -Seconds 60\"") { UseShellExecute=false, CreateNoWindow=true }))
                    {
                        try {
                            var script = Updater.RestartScript(target.Id, target.StartTime.ToUniversalTime().Ticks, exe, log, ready, go, 500);
                            var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                            using (var helper = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ps, "-NoProfile -NonInteractive -EncodedCommand " + encoded) { UseShellExecute=false, CreateNoWindow=true }))
                            {
                                try {
                                    var clock = System.Diagnostics.Stopwatch.StartNew();
                                    while (!File.Exists(ready) && !helper.HasExited && clock.ElapsedMilliseconds < 15000) Thread.Sleep(50);
                                    Is(File.Exists(ready) && !target.HasExited, "assistant réellement lancé avant fermeture");
                                    if (!File.Exists(ready)) continue;
                                    if (!stuck) { target.Kill(); target.WaitForExit(5000); }
                                    File.WriteAllText(go, "go");
                                    Is(helper.WaitForExit(20000) && helper.ExitCode == 0, "assistant termine normalement");
                                    Is(target.HasExited, "ancien processus effectivement terminé");
                                    string trace = File.Exists(log) ? File.ReadAllText(log) : "";
                                    Is(trace.Contains("Arrêt complet confirmé") && trace.Contains("SimHub relancé") &&
                                        trace.Contains("Arrêt forcé") == stuck, "journal fermeture normale / processus resté en arrière-plan : " + trace);
                                } finally { if (!helper.HasExited) helper.Kill(); }
                            }
                        } finally { if (!target.HasExited) target.Kill(); }
                    }
                }
            } finally { try { Directory.Delete(root, true); } catch { } }
        }

        static void UpdateSigned()
        {
            var restart = Updater.RestartScript(123, 456, @"C:\SimHub\SimHubWPF.exe", @"C:\SimHub\redemarrage.log", @"C:\SimHub\ready", @"C:\SimHub\go");
            Is(restart.Contains("GetProcessById(123)") && restart.Contains("::Parse('456'") &&
                restart.Contains("WriteAllText($ready") && restart.Contains("Exists($go)") &&
                restart.Contains("WaitForExit(30000)") && restart.Contains("$p.Kill()") &&
                restart.Contains("WaitForExit(15000)") && restart.IndexOf("WaitForExit(15000)") < restart.IndexOf("Start-Process"),
                "redémarrage : assistant prêt, confirmation, arrêt normal puis ciblé, vérification avant relance");
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) RestartProcessCheck();
            string home = Temp();
            try
            {
                const string site = "https://endurance-manager.app/downloads/simhub/v0/";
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
                var updater = new Updater(home, web, trusted);
                Reset();
                var evil = new LinkCode { Origin = "https://evil.example", Token = new string('e', 64) };
                updater.CheckNow(evil);
                Is(updater.Available?.ToString(3) == "9.1.0" && !updater.ManualOnly && updater.Changes.Count == 1, "version signée annoncée");
                var installed = updater.Prepare(evil, target);
                Is(installed.ToString(3) == "9.1.0" && File.ReadAllBytes(target).SequenceEqual(dll), "DLL installée");
                Is(File.Exists(updater.Backup) && File.ReadAllBytes(updater.Backup).SequenceEqual(before), "ancienne version gardée");
                Is(!File.Exists(target + ".em-new") && File.ReadAllBytes(target + ".old").SequenceEqual(before), "DLL mise en place par renommage, rien de partiel laissé");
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

                // 5. A beta build is refused even when the pilot is linked to dev.
                web.Add(site + "manifeste.json", HttpStatusCode.OK, Envelope(key, "test-1", Payload("9.1.0", "beta")));
                Is(Throws<UpdateRefused>(() => updater.Prepare(null, target)) && Untouched(), "version bêta refusée");
                web.Add(site + "manifeste.json", HttpStatusCode.OK, Envelope(key, "test-1", Payload("9.1.0")));
                var devLink = new LinkCode { Origin = "https://dev.endurance-manager.app", Token = new string('d', 64) };
                Reset();
                updater.CheckNow(devLink);
                Is(updater.Available?.ToString(3) == "9.1.0" && updater.Prepare(devLink, target).ToString(3) == "9.1.0"
                    && web.Seen.All(r => r.Url.StartsWith(site) && r.Auth == null), "liaison dev : mise à jour officielle exclusivement");
                // 6. A redirect is never followed.
                web.Add(site + "manifeste.json", HttpStatusCode.Found, null, "https://evil.example/manifeste.json");
                Reset();
                Is(Throws<UpdateRefused>(() => updater.Prepare(null, target)) && Untouched() && !web.Seen.Any(r => r.Url.Contains("evil")), "redirection refusée");

                // 7. No trusted key (Nathan's choice: trust the site): plugin.json stands for the manifest, installed when
                //    the DLL matches its size and fingerprint; a DLL that does not match or a plugin.json without them: refused.
                var noKey = new Updater(home, web, new Dictionary<string, (string, string)>());
                web.Add(site + "plugin.json", HttpStatusCode.OK, "{\"version\":\"9.1.0\",\"size\":" + dll.Length + ",\"sha256\":\"" + sha.ToLowerInvariant() + "\",\"changes\":[{\"type\":\"corrige\",\"text\":\"Test\"}]}");
                noKey.CheckNow(null);
                Reset();
                Is(!noKey.ManualOnly && noKey.Available?.ToString(3) == "9.1.0" && noKey.Changes.Count == 1 && noKey.Prepare(null, target).ToString(3) == "9.1.0" && File.ReadAllBytes(target).SequenceEqual(dll), "sans clé : installée d'après le site");
                web.Add(site + "EnduranceManager.SimHub.dll", HttpStatusCode.OK, Encoding.ASCII.GetBytes("DLL piégée"));
                Reset();
                Is(Throws<InvalidDataException>(() => noKey.Prepare(null, target)) && Untouched(), "sans clé : DLL différente de plugin.json refusée");
                web.Add(site + "EnduranceManager.SimHub.dll", HttpStatusCode.OK, dll);
                web.Add(site + "plugin.json", HttpStatusCode.OK, "{\"version\":\"9.1.0\",\"changes\":[]}");
                Is(Throws<UpdateRefused>(() => noKey.Prepare(null, target)) && Untouched(), "sans clé : plugin.json sans empreinte refusé");
                web.Add(site + "plugin.json", HttpStatusCode.OK, "{\"version\":\"0.0.1\",\"size\":" + dll.Length + ",\"sha256\":\"" + sha + "\"}");
                Is(Throws<UpdateRefused>(() => noKey.Prepare(null, target)) && Untouched(), "sans clé : rétrogradation refusée");

                // 8. Size limit and sources allowed.
                Is(!UpdateTrust.Allowed(new Uri("http://endurance-manager.app/x")) && !UpdateTrust.Allowed(new Uri("https://endurance-manager.app.evil.example/x"))
                    && !UpdateTrust.Allowed(new Uri("https://endurance-manager.app:8443/x")) && !UpdateTrust.Allowed(new Uri("https://user@endurance-manager.app/x"))
                    && !UpdateTrust.Allowed(new Uri("https://dev.endurance-manager.app/downloads/simhub/v0/x")) && UpdateTrust.Allowed(new Uri(site + "plugin.json")), "site officiel seul autorisé");
                web.Add(site + "manifeste.json", HttpStatusCode.OK, Envelope(key, "test-1", Payload("9.1.0", size: UpdateTrust.MaxDll + 1)));
                Is(Throws<UpdateRefused>(() => updater.Prepare(null, target)), "taille annoncée excessive refusée");
            }
            finally { try { Directory.Delete(home, true); } catch { } }
        }
    }
}
