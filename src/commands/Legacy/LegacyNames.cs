// COMPATIBILITÉ TRANSITOIRE (docs/identite-em.md, « Références historiques »). Les seuls noms hérités de FMT companion que
// le code actif connaît encore, tous ici : la migration (Migration/) les reconnaît pour les remplacer, et le mode
// transitoire (Identity.Legacy) y répond tant qu'un pilote n'a pas migré. Rien d'autre ne doit les écrire.
// Retrait : quand plus aucune installation n'a besoin de migrer (conditions dans docs/identite-em.md). La migration hors
// ligne garde alors ces noms pour reconnaître une ancienne configuration ; seul le mode transitoire disparaît.
namespace EnduranceManager.Commands;

public static class LegacyNames
{
	// Former Control Mapper roles: « FMT - <famille> - <libellé> ».
	public const string RolePrefix = "FMT - ";

	// Former SimHub property and action owner (the class name of FMT companion 0.5).
	public const string PluginType = "FMTCompanionPlugin";

	public const string PropertyPrefix = PluginType + ".";

	// Former settings file in SimHub's common storage.
	public const string SettingsFile = PluginType + ".Settings.json";

	// Former engine DLL: written by plugins up to 0.4.x in SimHub\EnduranceManager (or %LOCALAPPDATA%\EnduranceManager),
	// and the standalone FMT companion plugin that a pilot may still have in SimHub's own folder.
	public const string DllName = "FMTCompanion.dll";

	// Former folder in Documents (exported Stream Deck profile, mapping backups). Pilot data: read only, never deleted.
	public const string DocumentsFolder = "FMT companion";
}
