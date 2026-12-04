// Les stands de chaque circuit, gardés d'une séance à l'autre (01/12/2026). Le mur pilote trace la voie des stands dès
// que les passages en piste l'ont confirmée ; il l'envoie ici (/pits) et la retrouve à la séance suivante, sur ce PC
// comme sur la tablette. Un fichier, Documents\Endurance Manager\Stands.json : circuit + longueur -> entrée, longueur,
// et la zone limitée (début, fin en mètres depuis l'entrée) que le mur déduit de la vitesse des voitures dans la voie.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;

namespace EnduranceManager.SimHub
{
    public static class PitMemory
    {
        public class Pit { public double Entry; public double Span; public double? LimitIn; public double? LimitOut; public string Saved; }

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
            if (PitCatalog.Get(track,length)!=null) return false;
            if (string.IsNullOrWhiteSpace(track) || !(length > 100) || !(entry >= 0 && entry < length) || !(span > 5 && span < length / 2)) return false;
            lock (Gate)
            {
                var all = All();
                Pit old;
                string key = Key(track, length);
                if (all.TryGetValue(key, out old) && Math.Abs(old.Entry - entry) < 1 && Math.Abs(old.Span - span) < 1) return true;
                // Same lane give or take a few metres: the limited zone already learnt stays.
                bool sameLane = old != null && Math.Abs(old.Entry - entry) < 10 && Math.Abs(old.Span - span) < 10;
                all[key] = new Pit { Entry = Math.Round(entry, 1), Span = Math.Round(span, 1), LimitIn = sameLane ? old.LimitIn : null, LimitOut = sameLane ? old.LimitOut : null, Saved = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) };
                return Write(all);
            }
        }

        // The limited zone needs the stands of that circuit first, and must sit inside the lane.
        public static bool SaveLimit(string track, double length, double limitIn, double limitOut)
        {
            if(PitCatalog.Get(track,length)!=null)return false;
            lock (Gate)
            {
                var all = All();
                Pit pit;
                if (!all.TryGetValue(Key(track, length), out pit) || !(limitIn >= 0 && limitOut > limitIn && limitOut <= pit.Span)) return false;
                if (pit.LimitIn.HasValue && pit.LimitOut.HasValue && Math.Abs(pit.LimitIn.Value - limitIn) < 1 && Math.Abs(pit.LimitOut.Value - limitOut) < 1) return true;
                pit.LimitIn = Math.Round(limitIn); pit.LimitOut = Math.Round(limitOut);
                return Write(all);
            }
        }

        static bool Write(Dictionary<string, Pit> all)
        {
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

        // /pits?track=…&length=… gives the stands kept for that circuit (or null);
        // with &entry=…&span=… it keeps them first; with &limitIn=…&limitOut=… it keeps the limited zone.
        public static object Answer(Func<string, string> query)
        {
            double length, entry, span, limitIn, limitOut;
            string track = query("track");
            if (!double.TryParse(query("length"), NumberStyles.Float, CultureInfo.InvariantCulture, out length) || double.IsNaN(length) || double.IsInfinity(length)) return null;
            var validated=PitCatalog.Get(track,length);
            if(validated!=null)return new { entry=validated.Entry, span=validated.Span, slipIn=validated.SlipIn, slipOut=validated.SlipOut, validated=true, revision=validated.Revision };
#if EM_DEV
            // Never insert this local experiment into PitCatalog, or write it to Stands.json.
            var preview=PitPreview.Answer(track,length);
            if(preview!=null)return preview;
#endif
            if (double.TryParse(query("entry"), NumberStyles.Float, CultureInfo.InvariantCulture, out entry) && double.TryParse(query("span"), NumberStyles.Float, CultureInfo.InvariantCulture, out span))
                Save(track, length, entry, span);
            if (double.TryParse(query("limitIn"), NumberStyles.Float, CultureInfo.InvariantCulture, out limitIn) && double.TryParse(query("limitOut"), NumberStyles.Float, CultureInfo.InvariantCulture, out limitOut))
                SaveLimit(track, length, limitIn, limitOut);
            var pit = Get(track, length);
            return pit == null ? null : new { entry = pit.Entry, span = pit.Span, limitIn = pit.LimitIn, limitOut = pit.LimitOut, saved = pit.Saved };
        }
    }
}
