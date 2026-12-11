// Fichiers de réglages écrits sans risque de corruption (0.3.0) : profils.json et les confirmations de configuration.
// Écrit à côté (.tmp), relu et vérifié, puis mis en place d'un coup en gardant la version précédente (.bak). À la
// lecture, un fichier abîmé est mis de côté (.corrompu-date) et la copie de secours reprise : rien n'est perdu en
// silence, la raison est dite sur l'écran.
using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public static class SafeFile
    {
        // JSON string values (including ISO timestamps used as opaque revision tokens) must remain strings.
        internal static JObject ParseObject(string text)
        {
            using (var stream = new StringReader(text))
            using (var reader = new JsonTextReader(stream) { DateParseHandling = DateParseHandling.None })
                return JObject.Load(reader);
        }
        // The object read, or null when there is none; note says what happened (restored from the backup…), or null.
        public static T Load<T>(string path, out string note) where T : class
        {
            note = null;
            if (TryRead<T>(path, out var value, out bool exists)) return value;
            string backup = path + ".bak";
            if (exists)
            {
                // Damaged: kept aside for a look, never overwritten.
                try { File.Copy(path, path + ".corrompu-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true); } catch { }
            }
            if (TryRead<T>(backup, out var saved, out bool backupExists))
            {
                note = exists ? "Fichier abîmé : la copie de secours a été reprise." : "Fichier absent : la copie de secours a été reprise.";
                return saved;
            }
            if (exists) note = "Fichier abîmé et pas de copie de secours : il a été mis de côté.";
            return null;
        }

        static bool TryRead<T>(string path, out T value, out bool exists) where T : class
        {
            value = null;
            exists = File.Exists(path);
            if (!exists) return false;
            try
            {
                string text = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(text)) return false;
                value = JsonConvert.DeserializeObject<T>(text);
                return value != null;
            }
            catch { return false; }
        }

        // null when written and checked; else why not (the previous file is untouched).
        public static string Save<T>(string path, T value)
        {
            string temp = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                string text = JsonConvert.SerializeObject(value, Formatting.Indented);
                File.WriteAllText(temp, text);
                // Read back: the disk has the whole file (a full disk or a cut write shows here).
                if (File.ReadAllText(temp) != text || JsonConvert.DeserializeObject<T>(text) == null) throw new IOException("relecture différente");
                if (File.Exists(path)) File.Replace(temp, path, path + ".bak", true);
                else File.Move(temp, path);
                return null;
            }
            catch (Exception e)
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                return e.Message;
            }
        }
    }
}
