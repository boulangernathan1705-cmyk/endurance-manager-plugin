// La vraie connexion au site (0.3.0) : un code enregistré n'est jamais une connexion confirmée. Le code est vérifié
// auprès du site (GET /api/combos/plugin/status, server/combos.mjs : la liaison existe, la communauté a le module et le
// pilote a encore le droit « Plugin SimHub ») :
//   - juste après l'enregistrement d'un code, à côté (jamais sur le fil de l'écran) ;
//   - toutes les 30 min tant qu'il est bon, plus souvent (1 → 10 min) quand le site ne répond pas ;
//   - et chaque réponse du site aux autres envois (séances, rapports, partage) met l'état à jour.
// L'écran lit seulement l'état gardé : aucune requête à chaque rafraîchissement. Le résultat est lié au code (QueueId) :
// un autre code repart de « vérification en cours ».
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public class LinkCheck
    {
        // none: pas de code · checking: code enregistré, vérification en cours · ok: connecté et authentifié ·
        // offline: site injoignable pour l'instant · refused: code retiré (401) · forbidden: droits insuffisants (403).
        public const string None = "none", Checking = "checking", Ok = "ok", Offline = "offline", Refused = "refused", Forbidden = "forbidden";

        public sealed class Result
        {
            public string Link, State = None, Message, Pilot, Community;
            public DateTime? CheckedAt, OkAt;
            public int Failures;
        }

        readonly HttpClient client;
        readonly Func<DateTime> clock;
        volatile Result result = new Result();
        int busy;
        DateTime nextAt = DateTime.MinValue;

        public LinkCheck(HttpMessageHandler transport = null, Func<DateTime> clock = null)
        {
            client = new HttpClient(transport ?? new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10) };
            this.clock = clock ?? (() => DateTime.Now);
        }

        // The state for this code (another code than the one checked: « checking », nothing reused).
        public Result For(LinkCode code)
        {
            if (code == null) return new Result();
            var r = result;
            return r.Link == code.QueueId ? r : new Result { Link = code.QueueId, State = Checking };
        }

        // The site refused or accepted the key while sending something else (séances, rapports, partage).
        public void Heard(LinkCode code, HttpStatusCode status, string reason = null)
        {
            if (code == null) return;
            int s = (int)status;
            if (s == 401) Set(code, Refused, reason ?? "Cette liaison a été retirée. Crée un nouveau code sur le site.");
            else if (s == 403) Set(code, Forbidden, reason ?? "Le site refuse cette liaison : vérifie ton accès au Plugin SimHub.");
            else if (s >= 200 && s < 300) { var r = For(code); Set(code, Ok, null, r.Pilot, r.Community); }
        }

        // The code changed: checked again at once, aside.
        public void Changed(LinkCode code)
        {
            result = code == null ? new Result() : new Result { Link = code.QueueId, State = Checking };
            nextAt = DateTime.MinValue;
            Tick(code);
        }

        // Called about once a minute (and at a new code): checks when due, aside. Never throws, never waits.
        public void Tick(LinkCode code)
        {
            if (code == null) { if (result.Link != null) result = new Result(); return; }
            var r = For(code);
            if (r.State == Refused) return; // a removed code stays refused until a new one is pasted
            if (clock() < nextAt && r.Link == result.Link) return;
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            ThreadPool.QueueUserWorkItem(_ => { try { Verify(code); } finally { busy = 0; } });
        }

        // The check itself, on the calling thread (tests, and the pool from Tick).
        public void Verify(LinkCode code)
        {
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, code.Origin + "/api/combos/plugin/status"))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", code.Token);
                    Perf.Site("vérification de liaison");
                    using (var response = client.SendAsync(request).GetAwaiter().GetResult())
                    {
                        int s = (int)response.StatusCode;
                        string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        string reason = null;
                        JObject json = null;
                        try { json = JObject.Parse(body); reason = (string)json["error"]; } catch { }
                        if (s == 200 && json?["pilot"] != null) { Set(code, Ok, null, (string)json["pilot"], (string)json["community"]); return; }
                        if (s == 401 || s == 403) { Heard(code, response.StatusCode, reason); return; }
                        if (s >= 300 && s < 400) { Fail(code, "le site a répondu par une redirection"); return; }
                        if (s == 200) { Fail(code, "réponse du site illisible"); return; }
                        Fail(code, s == 429 ? "le site limite les demandes" : s == 404 ? "le site ne connaît pas cette adresse" : "erreur " + s + " du site");
                    }
                }
            }
            catch (Exception e)
            {
                var inner = e is AggregateException a ? a.InnerException ?? e : e;
                Fail(code, inner is System.Threading.Tasks.TaskCanceledException ? "le site ne répond pas" : inner is HttpRequestException ? "pas de connexion au site" : inner.Message);
            }
        }

        void Set(LinkCode code, string state, string message, string pilot = null, string community = null)
        {
            var now = clock();
            var before = For(code);
            result = new Result
            {
                Link = code.QueueId, State = state, Message = message, Pilot = pilot ?? before.Pilot, Community = community ?? before.Community,
                CheckedAt = now, OkAt = state == Ok ? now : before.OkAt, Failures = 0,
            };
            nextAt = now.AddMinutes(state == Ok ? 30 : state == Forbidden ? 10 : 60);
        }

        // Not reached: « offline », checked again in 1, 2, 4… up to 10 min. A code once confirmed keeps its names.
        void Fail(LinkCode code, string why)
        {
            var now = clock();
            var before = For(code);
            int failures = before.Failures + 1;
            result = new Result
            {
                Link = code.QueueId, State = Offline, Message = why, Pilot = before.Pilot, Community = before.Community,
                CheckedAt = now, OkAt = before.OkAt, Failures = failures,
            };
            nextAt = now.AddMinutes(Math.Min(10, 1 << Math.Min(failures - 1, 4)));
        }
    }
}
