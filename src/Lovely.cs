// Les fiches circuit et voiture de Lovely Sim Racing (sur GitHub, les mêmes que NeoRed) : virages et lignes droites
// du circuit, temps de drive-through, de stop-and-go et d'arrêt par catégorie, régime de passage par rapport. Chaque
// fiche est téléchargée une fois puis gardée dans %LOCALAPPDATA%\EnduranceManager\Combos\lovely : sans connexion,
// la copie gardée sert. Lu hors du fil de lecture du jeu, une fiche à la fois.
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public class Lovely
    {
        const string Tracks = "https://raw.githubusercontent.com/Lovely-Sim-Racing/lovely-track-data/main/data/";
        const string Cars = "https://raw.githubusercontent.com/Lovely-Sim-Racing/lovely-car-data/main/data/";
        readonly HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        readonly string folder;
        int busy;
        string trackAsked, carAsked;
        DateTime carChecked;
        DateTime overrideStamp;

        public volatile JObject Track, Car;
        sealed class RaceCarProfile { public string Key; public JObject Data; }
        volatile RaceCarProfile raceCar;
        static string RaceKey(string model, string cls) => (model ?? "") + "|" + (cls ?? "");
        public JObject RaceCar(string model, string cls)
        {
            var profile = raceCar;
            return profile != null && profile.Key == RaceKey(model, cls) ? profile.Data : null;
        }
        public bool Busy => busy != 0;

        public Lovely(string home) { folder = Path.Combine(home, "lovely"); }

        // The track and car being driven (SimHub's TrackId and CarId, the names Lovely files them under, and the game's
        // track name). Loads what changed. Never throws: it runs on a pool thread.
        public void Load(string trackId, string trackName, string carId, string model = null, string cls = null)
        {
            if (System.Threading.Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                Directory.CreateDirectory(folder);
                string track = (trackId ?? "") + "|" + (trackName ?? "");
                if (track != trackAsked && (trackId != null || trackName != null))
                {
                    trackAsked = track;
                    var entry = Find(Tracks, "tracks", "trackId", trackId, trackName);
                    Track = entry != null ? File(Tracks, (string)entry["path"]) : null;
                    // Not found (offline, no copy yet): asked again at the next call.
                    if (Track == null) trackAsked = null;
                }
                string asked = (carId ?? "") + "|" + RaceKey(model, cls);
                string overrides = Path.Combine(folder,"race-dash-rpm-overrides.json");
                DateTime stamp = System.IO.File.Exists(overrides) ? System.IO.File.GetLastWriteTimeUtc(overrides) : DateTime.MinValue;
                if ((carId != null || model != null) && (asked != carAsked || stamp != overrideStamp || DateTime.UtcNow-carChecked>TimeSpan.FromDays(1)))
                {
                    carAsked = asked;
                    if (raceCar?.Key != RaceKey(model,cls)) { Car = null; raceCar = null; }
                    carChecked=DateTime.UtcNow; overrideStamp=stamp;
                    var data = LocalOverride(overrides, model, cls) ?? FindCar(carId, model, cls);
                    Car = data;
                    if (data == null) { carAsked = null; raceCar=null; }
                    else raceCar = new RaceCarProfile { Key = RaceKey(model, cls), Data = data };
                }
            }
            catch { }
            finally { busy = 0; }
        }

        // Optional complete user-supplied profile, scoped to the exact LMU model and class.
        JObject LocalOverride(string path,string model,string cls)
        {
            try
            {
                if (!System.IO.File.Exists(path) || string.IsNullOrWhiteSpace(model)) return null;
                var data=JObject.Parse(System.IO.File.ReadAllText(path))[RaceKey(model,cls)] as JObject;
                if (data==null || !(data["ledRpm"] is JArray) || !(data["ledColor"] is JArray)) return null;
                data=(JObject)data.DeepClone(); data["emLocalOverride"]=true; data["carId"]=model;
                return data;
            }
            catch { return null; }
        }
        // Exact model or SimHub ID, never the first entry of an ambiguous livery name.
        JObject FindCar(string id, string model, string cls)
        {
            var list = File(Cars, "manifest.json", TimeSpan.FromDays(1))?["cars"]?["lmu"] as JArray;
            if (list == null) return null;
            bool Same(JToken value, string key) => !string.IsNullOrWhiteSpace(key) &&
                string.Equals(((string)value ?? "").Trim(), key.Trim(), StringComparison.OrdinalIgnoreCase);
            var exact = list.OfType<JObject>().Where(x => Same(x["carId"], id)).ToArray();
            var models = list.OfType<JObject>().Where(x => Same(x["carId"], model) || Same(x["carName"], model)).ToArray();
            var candidates = models.Length == 1 ? models : exact.Length == 1 ? exact : exact.Length > 0 ? exact : models;
            var profiles = candidates.Select(x => File(Cars, (string)x["path"], TimeSpan.FromDays(7))).Where(x => x != null).ToArray();
            if (profiles.Length == 0 || profiles.Length != candidates.Length) return null;
            string group = (cls ?? "").ToLowerInvariant();
            bool Match(JObject x)
            {
                string c = ((string)x["carClass"] ?? "").ToLowerInvariant();
                if (group.Contains("gt3")) return c.Contains("gt3") || c.Contains("lmgt");
                if (group.Contains("gte")) return c.Contains("gte");
                if (group.Contains("lmp2")) return c.Contains("lmp2");
                if (group.Contains("lmp3")) return c.Contains("lmp3");
                if (group.Contains("hyper") || group.Contains("lmh") || group.Contains("lmdh")) return c == "hyp" || c.Contains("hyper") || c.Contains("lmh") || c.Contains("lmdh");
                return true;
            }
            profiles = profiles.Where(Match).ToArray();
            if (profiles.Length == 1) return profiles[0];
            if (profiles.Length > 1 && profiles[0]["ledRpm"] != null &&
                profiles.All(x => JToken.DeepEquals(x["ledRpm"], profiles[0]["ledRpm"]) && JToken.DeepEquals(x["ledColor"], profiles[0]["ledColor"]) && JToken.DeepEquals(x["redlineBlinkInterval"],profiles[0]["redlineBlinkInterval"]) && JToken.DeepEquals(x["ledNumber"],profiles[0]["ledNumber"]))) return profiles[0];
            return null;
        }

        // The game's line in Lovely's list (manifest.json): by SimHub's id, else by the track's name.
        JObject Find(string root, string kind, string key, string id, string name)
        {
            var list = File(root, "manifest.json", TimeSpan.FromDays(1))?[kind]?["lmu"] as JArray;
            if (list == null) return null;
            bool Same(JToken token, string text) => text != null && string.Equals(((string)token ?? "").Trim(), text.Trim(), StringComparison.OrdinalIgnoreCase);
            return list.OfType<JObject>().FirstOrDefault(item => Same(item[key], id))
                ?? list.OfType<JObject>().FirstOrDefault(item => Same(item[key], name) || Same(item["trackName"], name));
        }

        // A file from the site, kept on disk; again from the site when older than maxAge (never, by default).
        JObject File(string root, string path, TimeSpan? maxAge = null)
        {
            string local = Path.Combine(folder, (root == Tracks ? "track-" : "car-") + path.Replace('/', '-'));
            bool fresh = System.IO.File.Exists(local) && (maxAge == null || DateTime.Now - System.IO.File.GetLastWriteTime(local) < maxAge);
            if (!fresh)
            {
                try
                {
                    string text = client.GetStringAsync(root + path).GetAwaiter().GetResult();
                    JObject.Parse(text);
                    System.IO.File.WriteAllText(local, text);
                }
                catch { }
            }
            try { return System.IO.File.Exists(local) ? JObject.Parse(System.IO.File.ReadAllText(local)) : null; }
            catch { return null; }
        }
    }
}
