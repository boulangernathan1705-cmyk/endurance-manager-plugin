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
            })
            {
                failures = 0;
                try { test(); } catch (Exception e) { failures++; Console.WriteLine("      exception : " + e); }
                Console.WriteLine((failures == 0 ? "OK    " : "ÉCHEC ") + name);
                ok &= failures == 0;
            }
            return ok;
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
