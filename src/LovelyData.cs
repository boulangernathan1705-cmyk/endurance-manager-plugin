// Source des fiches circuit et voiture : Lovely Sim Racing (lovely-track-data et lovely-car-data sur GitHub, licence
// CC BY-NC-SA 4.0 indiquée par Lovely Sim Racing ; crédit dans l'écran Aide et docs/credits.md). Virages et lignes
// droites, temps de drive-through, de stop-and-go et d'arrêt par catégorie, régime de passage par rapport.
// Chaque fiche est téléchargée puis gardée dans %LOCALAPPDATA%\EnduranceManager\Combos\lovely : la liste est relue chaque
// jour, une fiche chaque semaine ; sans connexion, la copie gardée sert. Lu hors du fil de lecture du jeu, une fiche à la fois.
// Seul fichier qui connaît le format et les adresses de Lovely : Course.cs lit TrackSheet et CarSheet (TrackCarData.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public sealed class LovelyData : ITrackCarData
    {
        const string Tracks = "https://raw.githubusercontent.com/Lovely-Sim-Racing/lovely-track-data/main/data/";
        const string Cars = "https://raw.githubusercontent.com/Lovely-Sim-Racing/lovely-car-data/main/data/";
        static readonly TimeSpan ListAge = TimeSpan.FromDays(1), SheetAge = TimeSpan.FromDays(7);
        readonly HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        readonly string folder;
        int busy;
        string trackAsked, carAsked;
        volatile TrackSheet track;
        volatile CarSheet car;

        public TrackSheet Track => track;
        public CarSheet Car => car;
        public bool Busy => busy != 0;
        public string Credit => "Fiches circuit et voiture : Lovely Sim Racing (CC BY-NC-SA 4.0)";

        public LovelyData(string home) { folder = Path.Combine(home, "lovely"); }

        public void Load(string trackId, string trackName, string carId)
        {
            if (System.Threading.Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                Directory.CreateDirectory(folder);
                string wanted = (trackId ?? "") + "|" + (trackName ?? "");
                if (wanted != trackAsked && (trackId != null || trackName != null))
                {
                    trackAsked = wanted;
                    var entry = Find(Tracks, "tracks", "trackId", trackId, trackName);
                    track = entry != null ? ReadTrack(File(Tracks, (string)entry["path"], SheetAge, out var at), at) : null;
                    // Not found (offline, no copy yet): asked again at the next call.
                    if (track == null) trackAsked = null;
                }
                if (carId != null && carId != carAsked)
                {
                    carAsked = carId;
                    var entry = Find(Cars, "cars", "carId", carId, null);
                    car = entry != null ? ReadCar(File(Cars, (string)entry["path"], SheetAge, out var at), at) : null;
                    if (car == null) carAsked = null;
                }
            }
            catch (Exception e) { Report.Error("Fiches circuit et voiture", e); }
            finally { busy = 0; }
        }

        // Lovely's track file → TrackSheet. Public for the tests.
        public static TrackSheet ReadTrack(JObject json, DateTime fetched = default)
        {
            if (json == null) return null;
            TrackPart Part(JObject p) => N(p["start"]) is double from && N(p["end"]) is double to
                ? new TrackPart { Number = (string)p["number"], Name = (string)p["name"], Start = from, End = to } : null;
            var sheet = new TrackSheet { Name = (string)json["name"], Corners = (json["turn"] as JArray)?.Count ?? 0, Fetched = fetched };
            sheet.Turns.AddRange((json["turn"] as JArray)?.OfType<JObject>().Select(Part).Where(p => p != null) ?? Enumerable.Empty<TrackPart>());
            sheet.Straights.AddRange((json["straight"] as JArray)?.OfType<JObject>().Select(Part).Where(p => p != null) ?? Enumerable.Empty<TrackPart>());
            var classes = (json["time"] as JArray)?.OfType<JObject>().FirstOrDefault()?.Properties() ?? Enumerable.Empty<JProperty>();
            foreach (var cls in classes)
            {
                var times = cls.Value as JArray;
                double? Time(params string[] names) => N(times?.OfType<JObject>().FirstOrDefault(t => names.Contains((string)t["name"]))?["time"]);
                sheet.Times[cls.Name] = (Time("dt"), Time("sng10", "sg30", "sng"), Time("pit"));
            }
            return sheet;
        }

        // Lovely's car file → CarSheet (first shift-light set). Public for the tests.
        public static CarSheet ReadCar(JObject json, DateTime fetched = default)
        {
            if (json == null) return null;
            var sheet = new CarSheet { Fetched = fetched };
            if ((json["ledRpm"] as JArray)?.FirstOrDefault() is JObject gears)
                foreach (var gear in gears.Properties())
                    if ((gear.Value as JArray)?.Select(N).LastOrDefault(rpm => rpm > 0) is double rpm) sheet.Redline[gear.Name] = rpm;
            return sheet;
        }

        static double? N(JToken t) => t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) ? (double?)(double)t : null;

        // The game's line in Lovely's list (manifest.json): by SimHub's id, else by the track's name.
        JObject Find(string root, string kind, string key, string id, string name)
        {
            var list = File(root, "manifest.json", ListAge, out _)?[kind]?["lmu"] as JArray;
            if (list == null) return null;
            bool Same(JToken token, string text) => text != null && string.Equals(((string)token ?? "").Trim(), text.Trim(), StringComparison.OrdinalIgnoreCase);
            return list.OfType<JObject>().FirstOrDefault(item => Same(item[key], id))
                ?? list.OfType<JObject>().FirstOrDefault(item => Same(item[key], name) || Same(item["trackName"], name));
        }

        // A file from the source, kept on disk; fetched again when older than maxAge. Unreachable: the copy kept serves.
        JObject File(string root, string path, TimeSpan maxAge, out DateTime fetched)
        {
            string local = Path.Combine(folder, (root == Tracks ? "track-" : "car-") + path.Replace('/', '-'));
            bool fresh = System.IO.File.Exists(local) && DateTime.Now - System.IO.File.GetLastWriteTime(local) < maxAge;
            if (!fresh)
            {
                try
                {
                    string text = client.GetStringAsync(root + path).GetAwaiter().GetResult();
                    JObject.Parse(text);
                    System.IO.File.WriteAllText(local, text);
                }
                catch (Exception e) { Report.State("fiches " + (root == Tracks ? "circuit" : "voiture"), "copie gardée (" + e.GetType().Name + ")"); }
            }
            fetched = System.IO.File.Exists(local) ? System.IO.File.GetLastWriteTime(local) : default;
            try { return System.IO.File.Exists(local) ? JObject.Parse(System.IO.File.ReadAllText(local)) : null; }
            catch { return null; }
        }
    }
}
