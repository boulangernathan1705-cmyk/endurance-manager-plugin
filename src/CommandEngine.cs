// Module « Black box sur boutons » : le moteur de commandes d'Endurance Manager (src/commands/, origine dans
// docs/identite-em.md), compilé par la CI en EnduranceManager.Commands.dll et embarqué dans la DLL du plugin (ressource
// « commands/EnduranceManager.Commands.dll ») : la mise à jour du plugin le donne à chaque pilote. Au lancement il est
// écrit à part (dossier EnduranceManager de SimHub, que SimHub ne charge pas tout seul, sinon %LOCALAPPDATA%\EnduranceManager
// si ce dossier demande les droits admin) et lancé d'ici quand le module est activé : SimHub ne voit qu'un plugin.
// Avant de le lancer, l'état des noms de la configuration du pilote est lu (Migration/IdentityState.cs) :
// - noms Endurance Manager (installation neuve ou migrée) : le moteur les utilise ;
// - anciens noms seulement : le moteur garde les anciens noms (mode transitoire), la migration est proposée ;
// - mélange ou migration interrompue : le moteur attend la migration (il ne répondrait qu'à une partie des boutons).
// La migration se fait SimHub fermé (Migrate, ou l'installeur). Activé ou coupé, le module change au prochain lancement.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using GameReaderCommon;
using SimHub.Plugins;

namespace EnduranceManager.SimHub
{
    public class CommandEngine
    {
        public const string FileName = "EnduranceManager.Commands.dll";
        public const string Resource = "commands/" + FileName;
        // The scripts that wait for SimHub to close, migrate with the engine's code, and start SimHub again (Migrate).
        static readonly string[] MigrationScripts = { "migration/migrer.ps1", "migration/lancer.ps1" };
        IPlugin plugin;

        // Where the DLL is run from: SimHub\EnduranceManager\, written there from the copy in this plugin;
        // %LOCALAPPDATA%\EnduranceManager when SimHub's folder needs admin rights.
        public static string Folder => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "EnduranceManager");
        public static string Kept => Path.Combine(Folder, FileName);
        public static string Spare => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EnduranceManager", FileName);

        public string Status { get; private set; } = "Module coupé.";
        public bool Running => plugin != null;
        // The engine itself, for its page in the plugin's screen (CommandsPage.cs): read and asked, never changed.
        public object Instance => plugin;
        // A failed start is not a change waiting for the next launch.
        public bool StartAttempted { get; private set; }

        // The names of the pilot's configuration, read before the engine starts (IdentityState): Fresh, Migrated, Legacy,
        // Mixed, Interrupted. Null before the first start.
        public string Identity { get; private set; }
        public bool NeedsMigration { get; private set; }
        public string IdentityText { get; private set; } = "";
        // Where the last migration's backup and report are (%LOCALAPPDATA%\EnduranceManager\Migration).
        public static string MigrationRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EnduranceManager", "Migration");

        // Endurance Manager's side: whether LMU runs, the pit menu each time this plugin reads it, and its page open.
        Action<string> offer;
        Action touch;
        string enginePath;
        string commonDir;

        // A verified migration whose backup can be put back (« Revenir aux anciens noms », before reinstalling a 0.4.x).
        public bool CanRollback => Identity == "Migrated" && Directory.Exists(MigrationRoot) && Directory.GetDirectories(MigrationRoot).Any(d => File.Exists(Path.Combine(d, "journal.json")));

        public void Offer(string menu) { try { offer?.Invoke(menu); } catch { } }
        public void Touch() { try { touch?.Invoke(); } catch { } }

        public void Start(PluginManager manager, string version, Func<bool> lmuOpen = null)
        {
            StartAttempted = true;
            try
            {
                LegacyFiles.Retire();
                string standalone = LegacyFiles.Standalone;
                if (standalone != null) { Status = "Un ancien plugin de commandes est encore installé seul dans SimHub (" + Path.GetFileName(standalone) + ") : relance l'installeur du plugin, il le retire."; return; }
                var path = Unpack();
                if (path == null) { Status = FileName + " n'a pas pu être écrit dans " + Folder + " ni dans " + Path.GetDirectoryName(Spare) + "."; return; }
                enginePath = path;
                var assembly = Assembly.LoadFrom(path);

                // The names of the pilot's configuration, before anything registers a role or a property.
                commonDir = Path.GetDirectoryName(manager.GetCommonStoragePath("x.json"));
                var detect = assembly.GetType("EnduranceManager.Commands.Migration.IdentityState", true);
                object state = detect.GetMethod("Detect").Invoke(null, new object[] { commonDir, Path.Combine(MigrationRoot, "en-cours.json") });
                Identity = Field(state, "Kind")?.ToString();
                NeedsMigration = (bool)detect.GetProperty("NeedsMigration").GetValue(state, null);
                IdentityText = (string)detect.GetMethod("Text").Invoke(null, new[] { Field(state, "Kind") });
                EnduranceManager.SimHub.Report.State("identite", Identity + " · " + state);
                if ((bool)detect.GetProperty("EngineBlocked").GetValue(state, null)) { Status = IdentityText; return; }
                bool legacy = (bool)detect.GetProperty("UseLegacyNames").GetValue(state, null);
                assembly.GetType("EnduranceManager.Commands.Identity", true).GetProperty("Legacy").SetValue(null, legacy, null);
                if (Identity == "Fresh") detect.GetMethod("MarkFresh").Invoke(null, new object[] { commonDir, version });

                var type = assembly.GetType("EnduranceManager.Commands.EnduranceManagerCommandsPlugin", true);
                var instance = (IPlugin)Activator.CreateInstance(type);
                instance.PluginManager = manager;
                instance.Init(manager);
                plugin = instance;
                Hook(instance, lmuOpen);
                Status = "Moteur de commandes " + (assembly.GetName().Version?.ToString(3) ?? "") + " démarré" + (legacy ? " (anciens noms en attendant la migration)." : ".");
            }
            catch (Exception e)
            {
                plugin = null;
                Status = "Le moteur de commandes n'a pas pu démarrer : " + ((e as TargetInvocationException)?.InnerException ?? e.InnerException ?? e).Message;
            }
        }

        static object Field(object o, string name) => o?.GetType().GetField(name)?.GetValue(o);

        // The DLL carried in this plugin, written where it can run (same bytes already there: left as it is).
        static string Unpack()
        {
            byte[] carried;
            using (var stream = typeof(CommandEngine).Assembly.GetManifestResourceStream(Resource))
            {
                if (stream == null) return File.Exists(Kept) ? Kept : null;
                using (var memory = new MemoryStream()) { stream.CopyTo(memory); carried = memory.ToArray(); }
            }
            foreach (var path in new[] { Kept, Spare })
            {
                try
                {
                    if (File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(carried)) return path;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllBytes(path, carried);
                    return path;
                }
                catch (Exception failure) { Report.Error("Commands.Carry", failure); }
            }
            return File.Exists(Kept) ? Kept : null;
        }

        // The engine's hooks (LmuOpen, Touch, Service.Offer), by name.
        void Hook(IPlugin instance, Func<bool> lmuOpen)
        {
            const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            try
            {
                var type = instance.GetType();
                if (lmuOpen != null) type.GetField("LmuOpen", Any)?.SetValue(instance, lmuOpen);
                var touchMethod = type.GetMethod("Touch", Any, null, Type.EmptyTypes, null);
                if (touchMethod != null) touch = (Action)Delegate.CreateDelegate(typeof(Action), instance, touchMethod);
                var service = type.GetField("Service", Any)?.GetValue(instance);
                var offerMethod = service?.GetType().GetMethod("Offer", Any, null, new[] { typeof(string) }, null);
                if (offerMethod != null) offer = (Action<string>)Delegate.CreateDelegate(typeof(Action<string>), service, offerMethod);
            }
            catch (Exception failure) { Report.Error("Commands.Offer", failure); }
        }

        // A role of the engine under either name (Nettoyage.cs, Repartir.cs): asked to the engine's own map.
        public bool IsEngineRole(string role)
        {
            try
            {
                var map = plugin?.GetType().Assembly.GetType("EnduranceManager.Commands.Migration.RoleMap");
                return map != null && (bool)map.GetMethod("IsEngineRole").Invoke(null, new object[] { role });
            }
            catch { return false; }
        }

        // Automatic migration stopped after a failed attempt (blocked, cancelled): only the button starts it again.
        static string AutoStop => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EnduranceManager", "migration", "auto-arret.txt");

        // Nathan's choice (06/12/2026): the migration starts by itself when the pilot closes SimHub (Plugin.End), once
        // SimHub is gone; SimHub is not started again. A failure stops the automatic tries until the button is used.
        public void MigrateOnClose(string version)
        {
            try { if (NeedsMigration && !File.Exists(AutoStop)) Migrate(version, auto: true); }
            catch (Exception e) { EnduranceManager.SimHub.Report.Error("Migration automatique", e); }
        }

        // « Migrer vers EM »: a PowerShell window waits for SimHub (and Stream Deck if its pages change) to be closed by the
        // pilot, migrates with the engine's own code, then starts them again. Nothing is changed while SimHub runs.
        public string Migrate(string version, bool rollback = false, bool auto = false)
        {
            if (!rollback && !NeedsMigration) return "Rien à migrer : la configuration utilise déjà les noms Endurance Manager.";
            if (!auto) try { File.Delete(AutoStop); } catch { }
            if (enginePath == null || !File.Exists(enginePath) || commonDir == null) return "Moteur de commandes introuvable : relance SimHub.";
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EnduranceManager", "migration");
            Directory.CreateDirectory(folder);
            string script = Path.Combine(folder, "migrer.ps1");
            foreach (string name in MigrationScripts)
                using (var stream = typeof(CommandEngine).Assembly.GetManifestResourceStream(name))
                {
                    if (stream == null) return "Script de migration absent de cette version.";
                    using (var file = File.Create(Path.Combine(folder, Path.GetFileName(name)))) stream.CopyTo(file);
                }
            string simhub = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            string Quote(string s) => "'" + s.Replace("'", "''") + "'";
            string command = "& " + Quote(script) + " -SimHub " + Quote(simhub) + " -Engine " + Quote(enginePath) + " -Version " + Quote(version ?? "") + " -SimHubPid " + Process.GetCurrentProcess().Id + (rollback ? " -Rollback" : "") + (auto ? " -Auto" : "");
            var start = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + command.Replace("\"", "\\\"") + "\"") { UseShellExecute = true };
            if (auto) start.WindowStyle = ProcessWindowStyle.Minimized;
            Process.Start(start);
            return "Fenêtre ouverte. Quitte SimHub (icône près de l'horloge › Quitter), et Stream Deck si elle le demande : " + (rollback ? "les anciens fichiers sont remis" : "la migration se fait") + " puis SimHub redémarre.";
        }

        // SimHub's sixty updates a second, passed on as SimHub would.
        public void DataUpdate(PluginManager manager, ref GameData data)
        {
            if (plugin is IDataPlugin data2)
                try { data2.DataUpdate(manager, ref data); } catch (Exception failure) { Report.Error("Commands.DataUpdate", failure); }
        }

        // The engine's own WPF screen, inside our « Black box sur boutons » tab.
        public System.Windows.Controls.Control Screen(PluginManager manager)
        {
            if (plugin is IWPFSettings settings)
                try { return settings.GetWPFSettingsControl(manager); } catch (Exception e) { Status = "Écran du moteur de commandes : " + e.Message; }
            return null;
        }

        public void End(PluginManager manager)
        {
            offer = null; touch = null;
            try { plugin?.End(manager); } catch (Exception failure) { Report.Error("Commands.End", failure); }
            plugin = null;
        }
    }
}
