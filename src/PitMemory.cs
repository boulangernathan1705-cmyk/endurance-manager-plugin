// Les stands de chaque circuit, gardés d'une séance à l'autre (01/12/2026). Le mur pilote trace la voie des stands dès
// que les passages en piste l'ont confirmée ; il l'envoie ici (/pits) et la retrouve à la séance suivante, sur ce PC
// comme sur la tablette. Un fichier, Documents\Endurance Manager\Stands.json : circuit + longueur -> entrée, longueur.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;

namespace EnduranceManager.SimHub
{
    public static class PitMemory
    {
        public class Pit { public double Entry; public double Span; public string Saved; }

        static string fileOverride;
        // Tests: another file (the memory read before is forgotten).
        public static string FileOverride { get => fileOverride; set { lock (Gate) { fileOverride = value; known = null; } } }
        static string FilePath => FileOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Endurance Manager", "Stands.json");
        static readonly object Gate = new object();
        static Dictionary<string, Pit> known;

        // Same track, same length to the metre: another layout of the same circuit gets its own stands.
        public static string Key(string track, double length) => (track ?? "").Trim() + "|" + Math.Round(length).ToString(CultureInfo.InvariantCulture);

        static Dictionary<string, Pit> All()
        {
            if (known != null) return known;
            try { known = File.Exists(FilePath) ? JsonConvert.DeserializeObject<Dictionary<string, Pit>>(File.ReadAllText(FilePath)) : null; }
            catch { known = null; }
            if (known == null) known = new Dictionary<string, Pit>();
            return known;
        }

        public static Pit Get(string track, double length)
        {
            lock (Gate) { Pit pit; return All().TryGetValue(Key(track, length), out pit) ? pit : null; }
        }

        // Kept only when it makes sense on that lap: inside the lap, and shorter than half of it.
        public static bool Save(string track, double length, double entry, double span)
        {
            if (string.IsNullOrWhiteSpace(track) || !(length > 100) || !(entry >= 0 && entry < length) || !(span > 5 && span < length / 2)) return false;
            lock (Gate)
            {
                var all = All();
                Pit old;
                string key = Key(track, length);
                if (all.TryGetValue(key, out old) && Math.Abs(old.Entry - entry) < 1 && Math.Abs(old.Span - span) < 1) return true;
                all[key] = new Pit { Entry = Math.Round(entry, 1), Span = Math.Round(span, 1), Saved = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) };
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    File.WriteAllText(FilePath + ".tmp", JsonConvert.SerializeObject(all, Formatting.Indented));
                    if (File.Exists(FilePath)) File.Delete(FilePath);
                    File.Move(FilePath + ".tmp", FilePath);
                }
                catch { return false; }
                return true;
            }
        }

        // /pits?track=…&length=… gives the stands kept for that circuit (or null);
        // with &entry=…&span=… it keeps them first.
        public static object Answer(Func<string, string> query)
        {
            double length, entry, span;
            string track = query("track");
            if (!double.TryParse(query("length"), NumberStyles.Float, CultureInfo.InvariantCulture, out length)) return null;
            if (double.TryParse(query("entry"), NumberStyles.Float, CultureInfo.InvariantCulture, out entry) && double.TryParse(query("span"), NumberStyles.Float, CultureInfo.InvariantCulture, out span))
                Save(track, length, entry, span);
            var pit = Get(track, length);
            return pit == null ? null : new { entry = pit.Entry, span = pit.Span, saved = pit.Saved };
        }
    }
}
