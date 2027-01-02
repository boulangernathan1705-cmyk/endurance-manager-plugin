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
        public readonly string Key, Label, Name, File, EssentialFile;
        // It has the « Accueil » key, back to the pilot's own menu.
        public readonly bool Home;
        readonly string[] models;

        DeckSize(string key, string label, string name, string file, string essentialFile, bool home, params string[] models)
        {
            Key = key; Label = label; Name = name; File = file; EssentialFile = essentialFile; Home = home; this.models = models;
        }

        public static readonly DeckSize Keys15 = new DeckSize("15", "15 touches", "Endurance Manager · Racing", "Endurance Manager Racing.streamDeckProfile", "Endurance Manager Racing Essentiel.streamDeckProfile", false, "20GAA", "20GBA", "20GBL");
        public static readonly DeckSize Keys32 = new DeckSize("32", "Stream Deck XL, 32 touches", "Endurance Manager · Racing XL", "Endurance Manager Racing XL.streamDeckProfile", "Endurance Manager Racing XL Essentiel.streamDeckProfile", true, "20GAT");
        public static readonly DeckSize[] All = { Keys15, Keys32 };

        public static DeckSize Find(string key) => All.FirstOrDefault(s => s.Key == key) ?? Keys15;
        public static string NormalizePack(string pack) => string.Equals(pack, "complet", StringComparison.OrdinalIgnoreCase) ? "complet" : "essentiel";
        public string FileFor(string pack) => NormalizePack(pack) == "essentiel" ? EssentialFile : File;

        // The product id of the profile's device ("20GBA9901"): its family says the grid.
        public bool Fits(string model) => model != null && models.Any(m => model.StartsWith(m, StringComparison.OrdinalIgnoreCase));

        // Our name, or the one Stream Deck gives a second import (« … copie », « … copy 2 »). A profile the pilot renamed
        // is theirs: never touched.
        public bool Named(string name) => name != null && name.StartsWith("Endurance Manager · Racing", StringComparison.Ordinal)
            && Regex.IsMatch(name.Substring("Endurance Manager · Racing".Length), @"^( XL)?( Essentiel)?( (copie|copy|kopie|copia|cópia))?( \(?\d+\)?)?$", RegexOptions.IgnoreCase);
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
        public const string StampFile = "em-empreinte.txt";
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
            return ours.Count == 0 ? ours : ours.Where(p => p.Device == ours[0].Device).ToList();
        }

        // The pack and 12-hex profile fingerprint stamped directly inside ProfilesV3 (em-empreinte.txt).
        public static (string Pack, string Fingerprint) InstalledStamp(Installed profile)
        {
            if (profile == null || string.IsNullOrEmpty(profile.Folder)) return (null, null);
            string stampPath = Path.Combine(profile.Folder, StampFile);
            if (File.Exists(stampPath))
            {
                try
                {
                    string[] parts = File.ReadAllText(stampPath).Trim().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 2
                        && (string.Equals(parts[0], "essentiel", StringComparison.OrdinalIgnoreCase) || string.Equals(parts[0], "complet", StringComparison.OrdinalIgnoreCase))
                        && Regex.IsMatch(parts[1], "^[0-9a-fA-F]{12}$"))
                    {
                        return (DeckSize.NormalizePack(parts[0]), parts[1].ToLowerInvariant());
                    }
                }
                catch (Exception e)
                {
                    Report.Error("Stream Deck, empreinte", e);
                }
            }
            return (InstalledPackFromPages(profile), null);
        }

        // The pack currently installed ("essentiel" or "complet"), read from em-empreinte.txt or inferred from page names.
        public static string InstalledPack(Installed profile) => InstalledStamp(profile).Pack ?? "essentiel";

        static string InstalledPackFromPages(Installed profile)
        {
            if (profile == null || string.IsNullOrEmpty(profile.Folder)) return "essentiel";
            string profilesDir = Path.Combine(profile.Folder, "Profiles");
            if (!Directory.Exists(profilesDir)) return "essentiel";
            try
            {
                foreach (var page in Directory.GetDirectories(profilesDir))
                {
                    string manifest = Path.Combine(page, "manifest.json");
                    if (!File.Exists(manifest)) continue;
                    string name = (string)JObject.Parse(File.ReadAllText(manifest))["Name"];
                    if (IsCompletPageName(name)) return "complet";
                }
            }
            catch (Exception e)
            {
                Report.Error("Stream Deck, lecture pack", e);
            }
            return "essentiel";
        }

        static bool IsCompletPageName(string name) =>
            string.Equals(name, "Caméra", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Poste", StringComparison.OrdinalIgnoreCase);

        // Whether the installed profile in ProfilesV3 is behind the carried archive for its pack.
        // Never installed: false (no alert). Stamped: compares directly against carried hash, independent of Documents.
        // Legacy installed profile without em-empreinte.txt: falls back to Documents export comparison, or true if missing.
        public static bool IsOutdated(DeckSize size, Installed profile)
        {
            if (profile == null) return false;
            var (pack, stamp) = InstalledStamp(profile);
            string carried = DeckCheck.Carried(size, pack);
            if (string.IsNullOrEmpty(carried)) return false;
            if (stamp != null) return !string.Equals(stamp, carried, StringComparison.OrdinalIgnoreCase);
            string exported = DeckCheck.Fingerprint(size, pack);
            return exported == null || DeckCheck.NewProfile(exported, carried);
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
                var first = ours.FirstOrDefault();
                string installedPack = first != null ? InstalledPack(first) : "essentiel";
                var menus = size.Home && ours.Count > 0 ? Menus(size, profiles, ours[0]) : new List<Installed>();
                string menu = menus.Count == 0 ? null : Menu(ours[0]);
                return new
                {
                    key = size.Key,
                    label = size.Label,
                    present = profiles.Any(p => size.Fits(p.Model)),
                    installed = ours.Count > 0,
                    pack = installedPack,
                    copies = Math.Max(0, ours.Count - 1),
                    menus = menus.Select(p => new { id = Id(p), name = p.Name }).ToArray(),
                    menu = menus.Any(p => Id(p) == menu) ? menu : menus.Select(Id).FirstOrDefault(),
                    outdated = IsOutdated(size, first),
                    exported = DeckCheck.Exported(size, installedPack),
                };
            }).ToArray();
        }

        // Replaces the keys of the installed profile with those of this file. Says what happened, never throws half-way:
        // the old profile is put back.
        public static (bool Ok, string Message) Update(DeckSize size, string file, bool removeCopies, string menu = null, string pack = null)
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
                try { message = Replace(size, ours, file, removeCopies, menu, pack); ok = true; }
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

        const string DynamicButton = "com.wotever.simhubdynamicbutton";

        sealed class CarriedAction
        {
            public JObject Action;
            public string ImageKey;
            public byte[] ImageBytes;
        }

        static string Replace(DeckSize size, List<Installed> ours, string file, bool removeCopies, string menu, string pack)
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

            string existingPack = InstalledPack(target);
            string filePack = pages.Where(p => p.Key.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase))
                .Select(p => (string)JObject.Parse(Encoding.UTF8.GetString(p.Value))["Name"])
                .Any(IsCompletPageName) ? "complet" : "essentiel";
            string chosenPack = !string.IsNullOrEmpty(pack) ? DeckSize.NormalizePack(pack) : filePack;
            bool packSwitch = !string.IsNullOrEmpty(pack) && !string.Equals(chosenPack, existingPack, StringComparison.OrdinalIgnoreCase);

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

            var (byActionId, byUid, byName, switchTemplate) = IndexCarried(pages);
            string profilesDir = Path.Combine(target.Folder, "Profiles");
            var existingPages = new List<(string Folder, string ManifestPath, JObject Json)>();
            int matchedEmCount = 0;
            if (!packSwitch && Directory.Exists(profilesDir))
            {
                foreach (var folder in Directory.GetDirectories(profilesDir))
                {
                    string manifestPath = Path.Combine(folder, "manifest.json");
                    if (!File.Exists(manifestPath)) continue;
                    try
                    {
                        var pageJson = JObject.Parse(File.ReadAllText(manifestPath));
                        existingPages.Add((folder, manifestPath, pageJson));
                        foreach (var action in AllActions(pageJson))
                            if (FindCarried(action, byActionId, byUid, byName) != null) matchedEmCount++;
                    }
                    catch (Exception failure)
                    {
                        Report.Error("Stream Deck, lecture page", failure);
                    }
                }
            }

            string backup = Path.Combine(BackupRoot, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
            for (int n = 2; Directory.Exists(backup); n++) backup = Path.Combine(BackupRoot, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + " " + n);
            string kept = Path.Combine(backup, Path.GetFileName(target.Folder));
            CopyFolder(target.Folder, kept);

            var copies = ours.Skip(1).ToList();
            bool renameRoot = removeCopies || copies.All(p => p.Name != size.Name);
            int updatedKeys = 0;
            bool softUpdate = !packSwitch && matchedEmCount > 0;
            try
            {
                if (softUpdate)
                {
                    // Soft update: refresh each recognized EM key in place without moving, deleting, or re-adding keys.
                    foreach (var page in existingPages)
                    {
                        bool changed = false;
                        foreach (var action in AllActions(page.Json))
                        {
                            var carriedAction = FindCarried(action, byActionId, byUid, byName);
                            if (carriedAction != null)
                            {
                                foreach (string field in new[] { "Settings", "States", "Plugin", "Name", "LinkedTitle", "State" })
                                {
                                    if (carriedAction[field] != null) action[field] = carriedAction[field].DeepClone();
                                }
                                updatedKeys++;
                                changed = true;
                            }
                            else if ((string)action["UUID"] == SwitchProfile && home != null)
                            {
                                if (!(action["Settings"] is JObject settings))
                                    action["Settings"] = settings = new JObject();
                                settings["ProfileUUID"] = home;
                                if (switchTemplate?.ImageKey != null && switchTemplate.ImageBytes != null)
                                {
                                    string imgPath = Path.Combine(page.Folder, switchTemplate.ImageKey.Replace('/', Path.DirectorySeparatorChar));
                                    if (!File.Exists(imgPath))
                                    {
                                        Directory.CreateDirectory(Path.GetDirectoryName(imgPath));
                                        File.WriteAllBytes(imgPath, switchTemplate.ImageBytes);
                                    }
                                }
                                changed = true;
                            }
                        }
                        if (changed)
                            File.WriteAllText(page.ManifestPath, page.Json.ToString(Formatting.None), new UTF8Encoding(false));
                    }
                    if (renameRoot) manifest["Name"] = size.Name;
                    File.WriteAllText(Path.Combine(target.Folder, "manifest.json"), manifest.ToString(Formatting.None), new UTF8Encoding(false));
                }
                else
                {
                    // Full replace: pack switch (Essentiel <-> Complet) or profile with no recognized EM key.
                    manifest["Pages"] = carried["Pages"];
                    manifest["Version"] = carried["Version"];
                    if (renameRoot) manifest["Name"] = size.Name;
                    if (Directory.Exists(profilesDir)) Directory.Delete(profilesDir, true);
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
                // Stamp the installed profile directly in ProfilesV3 so update checks work even if Documents is empty.
                string stamp = UpdateTrust.Sha256File(file).Substring(0, 12).ToLowerInvariant();
                File.WriteAllText(Path.Combine(target.Folder, StampFile), chosenPack + " " + stamp, new UTF8Encoding(false));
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
            string core = packSwitch
                ? $"Profil Stream Deck passé en mode {(chosenPack == "complet" ? "Complet" : "Essentiel")}."
                : softUpdate
                    ? $"Profil Stream Deck à jour ({updatedKeys} {(updatedKeys > 1 ? "touches mises" : "touche mise")} à jour, ta mise en page est gardée)."
                    : "Profil Stream Deck à jour.";
            return core + (removed == 0 ? "" : removed == 1 ? " Une ancienne copie retirée." : " " + removed + " anciennes copies retirées.") + (removeCopies && removed < copies.Count ? " Une copie n’a pas pu être retirée." : "");
        }

        static IEnumerable<JObject> AllActions(JObject page) =>
            (page["Controllers"] as JArray ?? new JArray())
                .Select(c => c["Actions"] as JObject)
                .Where(a => a != null)
                .SelectMany(a => a.Properties())
                .Select(p => p.Value as JObject)
                .Where(a => a != null);

        static (Dictionary<string, JObject> ByActionId, Dictionary<string, JObject> ByUid, Dictionary<string, JObject> ByName, CarriedAction SwitchTemplate) IndexCarried(Dictionary<string, byte[]> pages)
        {
            var byActionId = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
            var byUid = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
            var byName = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var nameCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            CarriedAction switchTemplate = null;

            foreach (var entry in pages.Where(p => p.Key.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase)))
            {
                string pagePrefix = entry.Key.Substring(0, entry.Key.Length - "manifest.json".Length);
                var page = JObject.Parse(Encoding.UTF8.GetString(entry.Value));
                foreach (var action in AllActions(page))
                {
                    string uuid = (string)action["UUID"];
                    if (uuid == DynamicButton)
                    {
                        string actionId = (string)action["ActionID"];
                        if (!string.IsNullOrEmpty(actionId)) byActionId[actionId] = action;
                        foreach (string uid in UidsOf(action)) byUid[uid] = action;
                        string name = (string)action["Name"];
                        if (!string.IsNullOrEmpty(name))
                        {
                            nameCounts.TryGetValue(name, out int count);
                            nameCounts[name] = count + 1;
                            if (count == 0) byName[name] = action;
                            else byName.Remove(name);
                        }
                    }
                    else if (uuid == SwitchProfile && switchTemplate == null)
                    {
                        string imgKey = (string)(action["States"] as JArray)?.FirstOrDefault()?["Image"];
                        byte[] imgBytes = imgKey != null && pages.TryGetValue(pagePrefix + imgKey, out var bytes) ? bytes : null;
                        switchTemplate = new CarriedAction { Action = action, ImageKey = imgKey, ImageBytes = imgBytes };
                    }
                }
            }
            return (byActionId, byUid, byName, switchTemplate);
        }

        static IEnumerable<string> UidsOf(JObject action)
        {
            var settings = action["Settings"] as JObject;
            if (settings == null) yield break;
            if ((string)settings["Uid"] is string uid && !string.IsNullOrEmpty(uid)) yield return uid;
            if ((string)settings["StreamDeckButtonSetting"]?["Uid"] is string settingUid && !string.IsNullOrEmpty(settingUid)) yield return settingUid;
        }

        static JObject FindCarried(JObject action, Dictionary<string, JObject> byActionId, Dictionary<string, JObject> byUid, Dictionary<string, JObject> byName)
        {
            string actionId = (string)action["ActionID"];
            if (!string.IsNullOrEmpty(actionId) && byActionId.TryGetValue(actionId, out var found)) return found;
            foreach (string uid in UidsOf(action))
                if (byUid.TryGetValue(uid, out found)) return found;
            if ((string)action["UUID"] == DynamicButton && (string)action["Name"] is string name && byName.TryGetValue(name, out found)) return found;
            return null;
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
