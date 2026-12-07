// The complete map from the former names to Endurance Manager's (docs/identite-em.md, « Cartographie »). Exact names only:
// a role is renamed because it is one of the engine's, never because it starts with « FMT ». A pilot's own role that
// happens to start with « FMT - » is not ours and stays as it is.
using System;
using System.Collections.Generic;
using System.Linq;

namespace EnduranceManager.Commands.Migration;

public static class RoleMap
{
	static readonly Lazy<string[]> suffixes = new Lazy<string[]>(() =>
		Catalog.All.Select(f => f.RoleSuffix)
			.Concat(Catalog.LegacyCommands.Select(Catalog.LegacyRoleSuffix))
			.Concat(new[] { Identity.SuspendSuffix, Identity.ResumeSuffix })
			.Distinct(StringComparer.Ordinal).ToArray());

	static readonly Lazy<Dictionary<string, string>> oldToNew = new Lazy<Dictionary<string, string>>(() =>
		suffixes.Value.ToDictionary(s => LegacyNames.RolePrefix + s, s => Identity.RolePrefix + s, StringComparer.Ordinal));

	static readonly Lazy<HashSet<string>> newNames = new Lazy<HashSet<string>>(() =>
		new HashSet<string>(oldToNew.Value.Values, StringComparer.Ordinal));

	// Every role of the engine, without prefix (« Voiture - TC suivant »…).
	public static IReadOnlyList<string> Suffixes => suffixes.Value;

	// « FMT - Voiture - TC suivant » → « EM - Voiture - TC suivant », for every role of the engine.
	public static IReadOnlyDictionary<string, string> OldToNew => oldToNew.Value;

	public static bool IsOld(string role) => role != null && oldToNew.Value.ContainsKey(role);

	public static bool IsNew(string role) => role != null && newNames.Value.Contains(role);

	public static string ToNew(string role) => role != null && oldToNew.Value.TryGetValue(role, out string next) ? next : role;

	// A role the engine created, under either name (Nettoyage.cs « Retirer les touches », Repartir.cs). Roles of FMT
	// companion's older catalogues, no longer in this one, also start with its prefix: they were the engine's too.
	public static bool IsEngineRole(string role) =>
		role != null && (IsNew(role) || IsOld(role) || role.StartsWith(LegacyNames.RolePrefix, StringComparison.OrdinalIgnoreCase));
}
