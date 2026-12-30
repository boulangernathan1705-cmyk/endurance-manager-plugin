// Le profil Stream Deck déjà installé, mis à jour sur place (Nathan, 30/12/2026 : « ça me fait des copies que je dois
// supprimer à chaque mise à jour »).
//
// Stream Deck n'a pas d'import qui remplace : ouvrir un .streamDeckProfile crée toujours un profil de plus. Ses profils
// sont des dossiers (%APPDATA%\Elgato\StreamDeck\ProfilesV3\<identifiant>.sdProfile), au même format que notre fichier.
// On remplace donc les pages dans le dossier du profil Endurance Manager : même identifiant, donc même place dans la
// liste et même profil actif. Stream Deck garde ses profils en mémoire et les réécrit en se fermant : il est fermé avant
// (à sa demande, jamais de force), puis relancé. L'ancien profil est d'abord copié dans Documents ; tout échec le remet.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    // One profile file of the plugin, for one size of Stream Deck.
    public sealed class DeckSize
    {
        public readonly string Key, Label, Name, File;
        // It has the « Accueil » key, back to the pilot's own menu.
        public readonly bool Home;
        readonly string[] models;

        DeckSize(string key, string label, string name, string file, bool home, params string[] models) { Key = key; Label = label; Name = name; File = file; Home = home; this.models = models; }

        public static readonly DeckSize Keys15 = new DeckSize("15", "15 touches", "Endurance Manager · Racing", "Endurance Manager Racing.streamDeckProfile", false, "20GAA", "20GBA", "20GBL");
        public static readonly DeckSize Keys32 = new DeckSize("32", "Stream Deck XL, 32 touches", "Endurance Manager · Racing XL", "Endurance Manager Racing XL.streamDeckProfile", true, "20GAT");
        public static readonly DeckSize[] All = { Keys15, Keys32 };

        public static DeckSize Find(string key) => All.FirstOrDefault(s => s.Key == key) ?? Keys15;

        // The product id of the profile's device ("20GBA9901"): its family says the grid.
        public bool Fits(string model) => model != null && models.Any(m => model.StartsWith(m, StringComparison.OrdinalIgnoreCase));

        // Our name, or the one Stream Deck gives a second import (« … copie », « … copy 2 »). A profile the pilot renamed
        // is theirs: never touched.
        public bool Named(string name) => name != null && name.StartsWith("Endurance Manager · Racing", StringComparison.Ordinal)
            && Regex.IsMatch(name.Substring("Endurance Manager · Racing".Length), @"^( XL)?( (copie|copy|kopie|copia|cópia))?( \(?\d+\)?)?$", RegexOptions.IgnoreCase);
    }

    public static class DeckInstall
    {
        // Replaced by the tests.
        public static Func<string> Program = FindProgram;
        public static Action Quit = () => Process.Start(new ProcessStartInfo("streamdeck://app/quit") { UseShellExecute = true });
        public static Action<string> Start = Launch;
        public static Action<int> Pause = Thread.Sleep;
        public static int QuitSeconds = 12;

        public static string ProfilesFolder => Path.Combine(DeckCheck.AppData, "Elgato", "StreamDeck", "ProfilesV3");
        public static string BackupRoot => Path.Combine(DeckCheck.Documents, "Endurance Manager", "Sauvegardes Stream Deck");

        public sealed class Installed { public string Folder, Name, Model, Device; public DateTime Used; }

        // Our « Accueil » key: Stream Deck's own « Switch Profile », to the pilot's menu.
        const string SwitchProfile = "com.elgato.streamdeck.profile.rotate";
        static string Id(Installed profile) => Path.GetFileNameWithoutExtension(profile.Folder).ToUpperInvariant();

        static int busy;

        // Every profile of this PC's Stream Deck, whoever made it (only its name, its device and its date are read).
        public static List<Installed> Profiles()
        {
            var list = new List<Installed>();
            string root = ProfilesFolder;
            if (!Directory.Exists(root)) return list;
            foreach (var folder in Directory.GetDirectories(root, "*.sdProfile"))
            {
                try
                {
                    string manifest = Path.Combine(folder, "manifest.json");
                    if (!File.Exists(manifest)) continue;
                    var j = JObject.Parse(File.ReadAllText(manifest));
                    list.Add(new Installed { Folder = folder, Name = (string)j["Name"], Model = (string)j["Device"]?["Model"], Device = (string)j["Device"]?["UUID"] ?? "", Used = File.GetLastWriteTimeUtc(manifest) });
                }
                catch { /* an unreadable profile is not ours to judge */ }
            }
            return list;
        }

        // Ours for this size: the one last used first (Stream Deck rewrites its manifest), then the copies left on the same device.
        public static List<Installed> Ours(DeckSize size, List<Installed> profiles = null)
        {
            var ours = (profiles ?? Profiles()).Where(p => size.Fits(p.Model) && size.Named(p.Name)).OrderByDescending(p => p.Used).ToList();
            return ours.Where(p => p.Device == ours[0].Device).ToList();
        }

        // The pilot's own profiles on this deck, where « Accueil » may lead: the one last used first.
        static List<Installed> Menus(DeckSize size, List<Installed> profiles, Installed ours) =>
            profiles.Where(p => size.Fits(p.Model) && !size.Named(p.Name) && (ours == null || p.Device == ours.Device)).OrderByDescending(p => p.Used).ToList();

        // Where the « Accueil » key of an installed profile leads now, null without such a key or before any choice.
        static string Menu(Installed profile)
        {
            try
            {
                foreach (var page in Directory.GetDirectories(Path.Combine(profile.Folder, "Profiles")))
                {
                    string manifest = Path.Combine(page, "manifest.json");
                    if (!File.Exists(manifest)) continue;
                    string text = File.ReadAllText(manifest);
                    if (!text.Contains(SwitchProfile)) continue;
                    foreach (var key in Switches(JObject.Parse(text)))
                        if ((string)key["Settings"]?["ProfileUUID"] is string id && id != "") return id.ToUpperInvariant();
                }
            }
            catch { /* unreadable: nothing chosen */ }
            return null;
        }
        static IEnumerable<JObject> Switches(JObject page) => (page["Controllers"] as JArray ?? new JArray()).Select(c => c["Actions"] as JObject).Where(a => a != null)
            .SelectMany(a => a.Properties()).Select(p => p.Value as JObject).Where(a => a != null && (string)a["UUID"] == SwitchProfile);

        // For the Stream Deck page: each size, whether this PC has such a deck, our profile on it and its leftover copies.
        public static object State()
        {
            var profiles = Profiles();
            return DeckSize.All.Select(size =>
            {
                var ours = Ours(size, profiles);
                var menus = size.Home && ours.Count > 0 ? Menus(size, profiles, ours[0]) : new List<Installed>();
                string menu = menus.Count == 0 ? null : Menu(ours[0]);
                return new
                {
                    key = size.Key,
                    label = size.Label,
                    present = profiles.Any(p => size.Fits(p.Model)),
                    installed = ours.Count > 0,
                    copies = Math.Max(0, ours.Count - 1),
                    menus = menus.Select(p => new { id = Id(p), name = p.Name }).ToArray(),
                    menu = menus.Any(p => Id(p) == menu) ? menu : menus.Select(Id).FirstOrDefault(),
                    outdated = DeckCheck.NewProfile(DeckCheck.Fingerprint(size), DeckCheck.Carried(size)),
                    exported = DeckCheck.Exported(size),
                };
            }).ToArray();
        }

        // Replaces the keys of the installed profile with those of this file. Says what happened, never throws half-way:
        // the old profile is put back.
        public static (bool Ok, string Message) Update(DeckSize size, string file, bool removeCopies, string menu = null)
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return (false, "Mise à jour déjà en cours.");
            try
            {
                var ours = Ours(size);
                if (ours.Count == 0) return (false, "Profil Endurance Manager introuvable dans Stream Deck. Installe-le d’abord.");
                string program = Program();
                bool wasRunning = DeckCheck.Running();
                if (wasRunning && !Close()) return (false, "Stream Deck ne s’est pas fermé. Ferme-le (icône près de l’heure, clic droit, Quitter), puis réessaie. Rien n’a changé.");
                bool ok = false;
                string message;
                try { message = Replace(size, ours, file, removeCopies, menu); ok = true; }
                catch (Exception e) { Report.Error("Stream Deck", e); message = "Mise à jour impossible : " + e.Message + " Ton ancien profil est remis."; }
                // Whatever happened, Stream Deck comes back.
                bool back = false;
                if (wasRunning && program != null) try { Start(program); back = true; } catch (Exception e) { Report.Error("Stream Deck, relance", e); }
                return (ok, message + (back ? "" : " Ouvre Stream Deck pour le voir."));
            }
            catch (Exception e)
            {
                Report.Error("Stream Deck", e);
                return (false, "Mise à jour impossible : " + e.Message + " Rien n’a changé.");
            }
            finally { Interlocked.Exchange(ref busy, 0); }
        }

        static bool Close()
        {
            Quit();
            for (int i = 0; i < QuitSeconds * 4; i++)
            {
                Pause(250);
                // Closed: one more moment for its last writes.
                if (!DeckCheck.Running()) { Pause(700); return true; }
            }
            return false;
        }

        static string Replace(DeckSize size, List<Installed> ours, string file, bool removeCopies, string menu)
        {
            var target = ours[0];
            // Read again: Stream Deck has just written its profiles.
            var manifest = JObject.Parse(File.ReadAllText(Path.Combine(target.Folder, "manifest.json")));
            var pages = new Dictionary<string, byte[]>();
            JObject carried = null;
            using (var zip = ZipFile.OpenRead(file))
                foreach (var entry in zip.Entries)
                {
                    int at = entry.FullName.IndexOf(".sdProfile/", StringComparison.Ordinal);
                    if (at < 0 || entry.FullName.EndsWith("/")) continue;
                    string name = entry.FullName.Substring(at + ".sdProfile/".Length);
                    using (var stream = entry.Open()) using (var memory = new MemoryStream())
                    {
                        stream.CopyTo(memory);
                        if (name == "manifest.json") carried = JObject.Parse(Encoding.UTF8.GetString(memory.ToArray()));
                        else pages[name] = memory.ToArray();
                    }
                }
            if (carried?["Pages"] == null || pages.Count == 0) throw new InvalidDataException("profil du plugin illisible.");

            // « Accueil »: the profile asked for, or the one it led to, or the pilot's last used one.
            var menus = Menus(size, Profiles(), target).Select(Id).ToList();
            string home = new[] { menu?.ToUpperInvariant(), Menu(target) }.FirstOrDefault(id => id != null && menus.Contains(id)) ?? menus.FirstOrDefault();
            if (home != null)
                foreach (string name in pages.Keys.Where(n => n.EndsWith("manifest.json")).ToList())
                {
                    string text = Encoding.UTF8.GetString(pages[name]);
                    if (!text.Contains(SwitchProfile)) continue;
                    var page = JObject.Parse(text);
                    foreach (var key in Switches(page)) key["Settings"]["ProfileUUID"] = home;
                    pages[name] = new UTF8Encoding(false).GetBytes(page.ToString(Formatting.None));
                }

            string backup = Path.Combine(BackupRoot, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
            for (int n = 2; Directory.Exists(backup); n++) backup = Path.Combine(BackupRoot, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + " " + n);
            string kept = Path.Combine(backup, Path.GetFileName(target.Folder));
            CopyFolder(target.Folder, kept);

            var copies = ours.Skip(1).ToList();
            // The device, and anything else Stream Deck keeps on the profile, stay as they are.
            manifest["Pages"] = carried["Pages"];
            manifest["Version"] = carried["Version"];
            if (removeCopies || copies.All(p => p.Name != size.Name)) manifest["Name"] = size.Name;
            try
            {
                string inside = Path.Combine(target.Folder, "Profiles");
                if (Directory.Exists(inside)) Directory.Delete(inside, true);
                string full = Path.GetFullPath(target.Folder) + Path.DirectorySeparatorChar;
                foreach (var page in pages)
                {
                    string path = Path.GetFullPath(Path.Combine(target.Folder, page.Key.Replace('/', Path.DirectorySeparatorChar)));
                    if (!path.StartsWith(full, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("profil du plugin illisible.");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllBytes(path, page.Value);
                }
                // Last: until then the profile on disk is not the new one.
                File.WriteAllText(Path.Combine(target.Folder, "manifest.json"), manifest.ToString(Formatting.None), new UTF8Encoding(false));
            }
            catch
            {
                CopyFolder(kept, target.Folder, true);
                throw;
            }

            int removed = 0;
            if (removeCopies)
                foreach (var copy in copies)
                    try { CopyFolder(copy.Folder, Path.Combine(backup, Path.GetFileName(copy.Folder))); Directory.Delete(copy.Folder, true); removed++; }
                    catch (Exception e) { Report.Error("Stream Deck, ancienne copie", e); }
            return "Profil Stream Deck à jour." + (removed == 0 ? "" : removed == 1 ? " Une ancienne copie retirée." : " " + removed + " anciennes copies retirées.") + (removeCopies && removed < copies.Count ? " Une copie n’a pas pu être retirée." : "");
        }

        static void CopyFolder(string from, string to, bool clean = false)
        {
            if (clean && Directory.Exists(to)) Directory.Delete(to, true);
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
            foreach (var folder in Directory.GetDirectories(from)) CopyFolder(folder, Path.Combine(to, Path.GetFileName(folder)));
        }

        // Where Stream Deck is: SimHub is a 32-bit program, so its own « Program Files » is the (x86) one.
        static string FindProgram()
        {
            foreach (var root in new[] { Environment.GetEnvironmentVariable("ProgramW6432"), DeckCheck.ProgramFiles })
            {
                if (string.IsNullOrEmpty(root)) continue;
                foreach (var folder in new[] { "StreamDeck", "Stream Deck" })
                {
                    string exe = Path.Combine(root, "Elgato", folder, "StreamDeck.exe");
                    if (File.Exists(exe)) return exe;
                }
            }
            try
            {
                foreach (var process in Process.GetProcessesByName("StreamDeck"))
                    using (process) if (File.Exists(process.MainModule.FileName)) return process.MainModule.FileName;
            }
            catch { }
            return null;
        }

        static void Launch(string exe)
        {
            bool admin = false;
            try { using (var me = System.Security.Principal.WindowsIdentity.GetCurrent()) admin = new System.Security.Principal.WindowsPrincipal(me).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator); } catch { }
            // SimHub as administrator: opened by the explorer, or Stream Deck would be administrator too.
            if (admin) Process.Start(new ProcessStartInfo("explorer.exe", "\"" + exe + "\"") { UseShellExecute = true });
            else Process.Start(new ProcessStartInfo(exe, "--runinbk") { UseShellExecute = true });
        }
    }
}
