// Endurance Manager's names for the command engine, as SimHub, Control Mapper, the Stream Deck and the pilot's dashes see
// them (docs/identite-em.md). These names are contracts: a pilot's buttons, Stream Deck keys and formulas point at them.
// These names are stable across releases.
namespace EnduranceManager.Commands;

public static class Identity
{
	// Control Mapper roles: « EM - <famille> - <libellé> » (families: Voiture, Stand, Caméra, Poste, Commandes, and the
	// former pit roles kept for old mappings: Ravitaillement, Pneus, Reparations…).
	public const string RolePrefix = "EM - ";

	// SimHub properties and actions: « EnduranceManagerCommandsPlugin.<nom> ». SimHub takes this from the engine's class name.
	public const string PluginType = "EnduranceManagerCommandsPlugin";

	public const string PropertyPrefix = PluginType + ".";

	// The engine's settings in SimHub's common storage (PluginsData\Common), named by SimHub after the class.
	public const string SettingsFile = PluginType + ".Settings.json";

	public static string Prefix => RolePrefix;

	public static string Role(string suffix) => Prefix + suffix;

	public static string Suspend => Role(SuspendSuffix);

	public static string Resume => Role(ResumeSuffix);

	public const string SuspendSuffix = "Commandes - Suspendre";

	public const string ResumeSuffix = "Commandes - Activer";
}
