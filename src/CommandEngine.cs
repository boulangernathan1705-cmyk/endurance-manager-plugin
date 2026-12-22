// Module « Black box sur boutons » : le moteur de commandes d'Endurance Manager (src/commands/, origine dans
// docs/identite-em.md), compilé par la CI en EnduranceManager.Commands.dll et embarqué dans la DLL du plugin (ressource
// « commands/EnduranceManager.Commands.dll ») : la mise à jour du plugin le donne à chaque pilote. Au lancement il est
// écrit à part (dossier EnduranceManager de SimHub, que SimHub ne charge pas tout seul, sinon %LOCALAPPDATA%\EnduranceManager
// si ce dossier demande les droits admin) et lancé d'ici quand le module est activé : SimHub ne voit qu'un plugin.
// Le moteur utilise exclusivement les identifiants Endurance Manager.
using System;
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

        // Endurance Manager's side: whether LMU runs, the pit menu each time this plugin reads it, and its page open.
        Action<string> offer;
        Action touch;
        public Action<int> RegenStep { get; set; }
        public void Offer(string menu) { try { offer?.Invoke(menu); } catch { } }
        public void Touch() { try { touch?.Invoke(); } catch { } }

        public void Start(PluginManager manager, string version, Func<bool> lmuOpen = null)
        {
            StartAttempted = true;
            try
            {
                var path = Unpack();
                if (path == null) { Status = FileName + " n'a pas pu être écrit dans " + Folder + " ni dans " + Path.GetDirectoryName(Spare) + "."; return; }
                var assembly = Assembly.LoadFrom(path);

                var type = assembly.GetType("EnduranceManager.Commands.EnduranceManagerCommandsPlugin", true);
                var instance = (IPlugin)Activator.CreateInstance(type);
                instance.PluginManager = manager;
                instance.Init(manager);
                plugin = instance;
                Hook(instance, lmuOpen);
                Status = "Moteur de commandes " + (assembly.GetName().Version?.ToString(3) ?? "") + " démarré" + ".";
            }
            catch (Exception e)
            {
                plugin = null;
                Status = "Le moteur de commandes n'a pas pu démarrer : " + ((e as TargetInvocationException)?.InnerException ?? e.InnerException ?? e).Message;
            }
        }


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
                var mapper = type.GetField("Mapper", Any)?.GetValue(instance);
                if (mapper != null) mapper.GetType().GetField("RegenStep", Any)?.SetValue(mapper, RegenStep);
                var service = type.GetField("Service", Any)?.GetValue(instance);
                var offerMethod = service?.GetType().GetMethod("Offer", Any, null, new[] { typeof(string) }, null);
                if (offerMethod != null) offer = (Action<string>)Delegate.CreateDelegate(typeof(Action<string>), service, offerMethod);
            }
            catch (Exception failure) { Report.Error("Commands.Offer", failure); }
        }

        // A role of the engine (Nettoyage.cs, Repartir.cs): asked to the engine's own map.
        public bool IsEngineRole(string role)
        {
            try
            {
                var map = plugin?.GetType().Assembly.GetType("EnduranceManager.Commands.RoleMap");
                return map != null && (bool)map.GetMethod("IsEngineRole").Invoke(null, new object[] { role });
            }
            catch { return false; }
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
