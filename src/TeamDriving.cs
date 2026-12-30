// « Mon équipe » : qui de l'équipe roule et partage en ce moment (30/12/2026). Lu seulement pendant que la page est
// ouverte, à côté, toutes les 30 s au plus : un laissez-passer du site (le même que pour regarder le mur, gardé 4 min),
// puis une simple question au relais (relay/worker.ts du site, /drivers), sans ouvrir le direct : les plugins des pilotes
// n'envoient rien de plus. Sans relais, sans réponse ou si personne ne roule : rien d'affiché, aucune erreur.
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public class TeamDriving
    {
        public sealed class Driver { public string name, track, car; }

        const int Most = 12, MaxAnswer = 64 * 1024;
        readonly HttpClient client;
        readonly Func<DateTime> clock;
        volatile Tuple<string, List<Driver>> known;
        int busy;
        DateTime nextAt = DateTime.MinValue, passUntil = DateTime.MinValue;
        string asked, passLink, door;

        public TeamDriving(HttpMessageHandler transport = null, Func<DateTime> clock = null)
        {
            client = new HttpClient(new Perf.SiteHandler(transport)) { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = MaxAnswer };
            this.clock = clock ?? (() => DateTime.UtcNow);
        }

        // What is known for this code, asked again aside when due. Never waits.
        public List<Driver> For(LinkCode code)
        {
            if (code == null) return null;
            string link = code.QueueId;
            if ((clock() >= nextAt || asked != link) && Interlocked.Exchange(ref busy, 1) == 0)
            {
                asked = link;
                nextAt = clock().AddSeconds(30);
                ThreadPool.QueueUserWorkItem(_ => { try { Read(code); } finally { Volatile.Write(ref busy, 0); } });
            }
            var k = known;
            return k != null && k.Item1 == link ? k.Item2 : null;
        }

        // The question itself, on the calling thread (tests, and the pool from For).
        public void Read(LinkCode code)
        {
            List<Driver> drivers = null;
            try
            {
                if (passLink != code.QueueId || clock() >= passUntil)
                {
                    door = null;
                    using (var request = new HttpRequestMessage(HttpMethod.Get, code.Origin + "/api/combos/plugin/live/watch/pass"))
                    {
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", code.Token);
                        string url = (string)Json(request)?["url"];
                        // Same rule as the live: the team's relay only, and the pilot's key never goes there.
                        if (LiveShare.RelayAllowed(url)) door = new UriBuilder(url) { Scheme = "https", Port = -1, Path = "/drivers" }.Uri.AbsoluteUri;
                    }
                    passLink = code.QueueId;
                    passUntil = clock().AddMinutes(4);
                }
                if (door != null)
                    using (var request = new HttpRequestMessage(HttpMethod.Get, door))
                        if (Json(request)?["drivers"] is JArray list)
                        {
                            drivers = new List<Driver>();
                            foreach (var item in list)
                                if (item is JObject d && drivers.Count < Most && Text(d["name"]) is string name)
                                    drivers.Add(new Driver { name = name, track = Text(d["track"]), car = Text(d["car"]) });
                        }
            }
            catch { }
            known = Tuple.Create(code.QueueId, drivers);
        }

        JObject Json(HttpRequestMessage request)
        {
            using (var response = client.SendAsync(request).GetAwaiter().GetResult())
                return response.IsSuccessStatusCode ? JObject.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult()) : null;
        }

        static string Text(JToken value)
        {
            string text = value?.Type == JTokenType.String ? ((string)value).Trim() : null;
            return string.IsNullOrEmpty(text) ? null : text.Length > 120 ? text.Substring(0, 120) : text;
        }
    }
}
