// Which names the pilot's configuration uses, read from the files themselves (docs/identite-em.md, « Détection »):
// - Fresh: nothing of the former names (new install): Endurance Manager's names at once, no migration;
// - Migrated: nothing of the former names left, migration done (marker present);
// - Legacy: the former names only (PUBLIC 0.4.7 and older): the engine keeps them (Identity.Legacy) until the migration;
// - Mixed: both (DEV 0.4.9/0.4.10 tests, or a former configuration restored after migration): the engine waits for the
//   migration, which knows how to finish it;
// - Interrupted: a migration was cut (journal still pending): the next run restores, then migrates again.
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.Commands.Migration;

public enum IdentityKind { Fresh, Migrated, Legacy, Mixed, Interrupted }

public sealed class IdentityState
{
	public IdentityKind Kind;

	public int OldRoles;

	public int NewRoles;

	public bool LegacySettings;

	public bool Settings;

	public bool Marker;

	public string Error;

	public bool NeedsMigration => Kind == IdentityKind.Legacy || Kind == IdentityKind.Mixed || Kind == IdentityKind.Interrupted;

	// Transitional mode (docs/identite-em.md, « Fin du mode Legacy »): while it ships, a configuration with the former
	// names only keeps working under them until its migration. Retiring it = false here, then Legacy/ and the
	// LegacyOwner calls go: such a configuration then pauses the engine, exactly like Mixed, and is migrated (automatically
	// when SimHub closes, or by the button, or by the installer). Nothing of the pilot's is lost either way: the migration
	// keeps recognising the former names. Settable for the tests only.
	public static bool LegacyModeShipped { get; internal set; } = true;

	// The engine runs under the former names only for a configuration that has nothing else.
	public bool UseLegacyNames => Kind == IdentityKind.Legacy && LegacyModeShipped;

	// The engine stays off until the migration: it would answer to one half of the pilot's buttons only.
	public bool EngineBlocked => Kind == IdentityKind.Mixed || Kind == IdentityKind.Interrupted || (Kind == IdentityKind.Legacy && !LegacyModeShipped);

	public override string ToString() => Kind + " (rôles anciens " + OldRoles + ", rôles EM " + NewRoles + ", réglages anciens " + (LegacySettings ? "oui" : "non") + ", réglages EM " + (Settings ? "oui" : "non") + ", repère " + (Marker ? "oui" : "non") + ")";

	public static string Text(IdentityKind kind) => kind switch
	{
		IdentityKind.Fresh => "Installation neuve : noms Endurance Manager.",
		IdentityKind.Migrated => "Configuration Endurance Manager.",
		IdentityKind.Legacy => LegacyModeShipped ? "Anciens noms des commandes : migration à faire (les commandes marchent comme avant en attendant)."
			: "Anciens noms des commandes : commandes en pause. La migration se fait toute seule quand tu fermes SimHub, ou tout de suite avec le bouton.",
		IdentityKind.Mixed => "Configuration à moitié migrée : commandes en pause jusqu'à la migration.",
		_ => "Migration interrompue : commandes en pause, relancer la migration (elle restaure d'abord).",
	};

	// commonDir: SimHub's PluginsData\Common; pendingFile: the migration's pending journal pointer (Migrator.PendingFile).
	public static IdentityState Detect(string commonDir, string pendingFile = null)
	{
		var state = new IdentityState();
		// An operation cut in the middle comes first: its files may be half written (an in-place write cut by a power
		// failure leaves unreadable JSON), and only the restore from its backup makes them readable again (0.4.17).
		bool pending = pendingFile != null && File.Exists(pendingFile);
		try
		{
			state.Marker = File.Exists(Path.Combine(commonDir, Identity.MarkerFile));
			state.LegacySettings = File.Exists(Path.Combine(commonDir, LegacyNames.SettingsFile));
			state.Settings = File.Exists(Path.Combine(commonDir, Identity.SettingsFile));
			string mapper = Path.Combine(commonDir, ControlMapperFile.FileName);
			if (File.Exists(mapper))
			{
				var roles = ControlMapperFile.Roles(JToken.Parse(File.ReadAllText(mapper))).ToList();
				state.OldRoles = roles.Count(RoleMap.IsOld);
				state.NewRoles = roles.Count(RoleMap.IsNew);
			}
		}
		catch (Exception e)
		{
			// Unreadable: never guess the former names. The engine waits; the migration says what it cannot read.
			state.Error = e.Message;
			state.Kind = pending ? IdentityKind.Interrupted : IdentityKind.Mixed;
			return state;
		}
		bool old = state.OldRoles > 0 || state.LegacySettings;
		bool modern = state.NewRoles > 0 || state.Settings || state.Marker;
		if (pending) state.Kind = IdentityKind.Interrupted;
		else if (!old) state.Kind = state.Marker ? IdentityKind.Migrated : IdentityKind.Fresh;
		else if (!modern) state.Kind = IdentityKind.Legacy;
		else state.Kind = IdentityKind.Mixed;
		return state;
	}

	// The marker of a configuration that never had the former names, written at the engine's first start.
	public static void MarkFresh(string commonDir, string version)
	{
		Directory.CreateDirectory(commonDir);
		string path = Path.Combine(commonDir, Identity.MarkerFile);
		if (File.Exists(path)) return;
		File.WriteAllText(path, new JObject { ["schema"] = 1, ["identity"] = "EM", ["state"] = "fresh", ["at"] = DateTime.UtcNow.ToString("O"), ["version"] = version ?? "" }.ToString());
	}
}
