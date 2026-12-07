// COMPATIBILITÉ TRANSITOIRE (voir LegacyNames.cs). SimHub nomme les propriétés, les actions et le fichier de réglages
// d'après la classe qui les déclare. Tant qu'un pilote n'a pas migré (Identity.Legacy), le moteur les déclare au nom de
// cette classe vide pour que ses touches Stream Deck, ses dashs et ses réglages gardent exactement les noms d'avant.
// Jamais chargée par SimHub comme plugin (la DLL du moteur est lancée par CommandEngine.cs), jamais utilisée après migration.
using System;
using SimHub.Plugins;

namespace EnduranceManager.Commands.Legacy;

public sealed class FMTCompanionPlugin : IPlugin
{
	public PluginManager PluginManager { get; set; }

	public void Init(PluginManager pluginManager) => PluginManager = pluginManager;

	public void End(PluginManager pluginManager) { }
}

// What the engine declares under the former owner while Identity.Legacy is on.
public static class LegacyOwner
{
	static readonly FMTCompanionPlugin owner = new FMTCompanionPlugin();

	public static void Init(PluginManager manager) => owner.Init(manager);

	public static void AddAction(string name, Action<PluginManager, string> start) => owner.AddAction(name, start);

	public static void Attach<T>(string name, Func<T> get) => owner.AttachDelegate(name, get);

	public static T Read<T>(string name, Func<T> make) => owner.ReadCommonSettings(name, make);

	public static void Save<T>(string name, T settings) => owner.SaveCommonSettings(name, settings);
}
