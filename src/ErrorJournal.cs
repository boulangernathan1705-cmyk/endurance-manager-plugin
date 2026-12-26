// Journal local des erreurs (audit du 23/12/2026, choix D4 de Nathan) : toujours actif, même quand « Aide au
// développement » est coupé. Chaque sorte d'erreur est écrite une fois par lancement de SimHub dans
// %LOCALAPPDATA%\EnduranceManager\erreurs.log, nettoyée comme un rapport (Report.Clean : ni code, ni jeton, ni nom
// Windows). Rien n'est envoyé : le pilote le lit, ou le colle avec « Copier mon diagnostic ». 256 Ko au plus, l'ancien
// fichier devient erreurs-precedent.log. Une écriture impossible (disque plein, droits) est ignorée : le journal ne doit
// jamais gêner le plugin.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace EnduranceManager.SimHub
{
    public static class ErrorJournal
    {
        public const long MaxBytes = 256 * 1024;
        const int MaxKinds = 200;
        static readonly object gate = new object();
        static readonly HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        static bool full;

        // Tests set their own folder.
        public static string FolderOverride;
        public static string Folder => FolderOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EnduranceManager");
        public static string FilePath => Path.Combine(Folder, "erreurs.log");
        public static string PreviousPath => Path.Combine(Folder, "erreurs-precedent.log");

        // Once per SimHub run: the version, so each error below it is tied to a build.
        public static void Started(string build) => Write("démarrage", "Endurance Manager " + build);

        // A fact worth finding later, written each time (rare: the Control Mapper check at startup).
        public static void Note(string what, string text) => Write(what, text);

        // An error the plugin went past (Report.Error): each kind once per run.
        public static void Error(string where, Exception e)
        {
            if (e == null) return;
            string key = where + ":" + e.GetType().Name + ":" + e.Message;
            lock (gate)
            {
                if (seen.Contains(key)) return;
                if (seen.Count >= MaxKinds)
                {
                    if (full) return;
                    full = true;
                    key = null;
                }
                else seen.Add(key);
            }
            if (key == null) Write("erreur", "plus de " + MaxKinds + " sortes d'erreurs : les suivantes ne sont plus notées avant le prochain lancement de SimHub");
            else Write("erreur", where + " : " + e.GetType().Name + " " + e.Message + " " + e.StackTrace?.Split('\n').FirstOrDefault()?.Trim());
        }

        // The latest lines, for « Copier mon diagnostic ».
        public static List<string> Last(int count)
        {
            lock (gate)
            {
                try { return File.Exists(FilePath) ? LastLines(File.ReadAllLines(FilePath, Encoding.UTF8), count) : new List<string>(); }
                catch (Exception) { return new List<string>(); }
            }
        }

        static List<string> LastLines(string[] all, int count) => all.Skip(Math.Max(0, all.Length - count)).ToList();

        // For the tests: a fresh run.
        public static void Reset() { lock (gate) { seen.Clear(); full = false; } }

        static void Write(string what, string text)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + what + " · " + Report.Clean(text).Replace("\r", " ").Replace("\n", " ") + Environment.NewLine;
            lock (gate)
            {
                try
                {
                    Directory.CreateDirectory(Folder);
                    var file = new FileInfo(FilePath);
                    if (file.Exists && file.Length + line.Length > MaxBytes)
                    {
                        File.Copy(FilePath, PreviousPath, true);
                        File.Delete(FilePath);
                    }
                    File.AppendAllText(FilePath, line, new UTF8Encoding(false));
                }
                // The journal itself: nowhere else to note it (docs/catch-silencieux.md).
                catch (Exception) { }
            }
        }
    }
}
