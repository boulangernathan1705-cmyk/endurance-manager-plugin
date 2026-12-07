// What the migration must keep in Control Mapper's file (PluginsData\Common\ControlMapperPlugin.GeneralSettingsV2.json):
// - ControllerMappings[…]: the pilot's physical buttons, each with ButtonId and TargetRole (the role it presses);
// - OutputMapping.ControllerMapping.Buttons: the output (vJoy or bridge) buttons, ButtonId and TargetRole. LMU is bound to
//   these numbers, not to the names: a renamed role keeping its number keeps its LMU binding;
// - OutputMapping.ControllerMapping.VirtualButtons: the list of roles (TargetRole only).
// Renaming changes TargetRole values only. Checked after the rewrite: same buttons, same numbers, same order.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.Commands.Migration;

public static class ControlMapperFile
{
	public const string FileName = "ControlMapperPlugin.GeneralSettingsV2.json";

	public static IEnumerable<string> Roles(JToken root) => TargetRoles(root).Select(p => (string)p.Value);

	static IEnumerable<JProperty> TargetRoles(JToken root) =>
		root is JContainer c
			? c.Descendants().OfType<JProperty>().Where(p => p.Name.Equals("TargetRole", StringComparison.OrdinalIgnoreCase) && p.Value.Type == JTokenType.String)
			: Enumerable.Empty<JProperty>();

	static JToken Output(JToken root) => root.SelectToken("OutputMapping", false) ?? root.SelectToken("outputMapping", false);

	static JArray List(JToken root, string name) => Output(root)?.SelectToken("ControllerMapping." + name, false) as JArray;

	// Output buttons (the numbers LMU sees) whose role would be the same once renamed: two numbers for one role, LMU may
	// use either. Never merged: the migration stops and says which.
	public static List<string> Conflicts(JToken before)
	{
		var conflicts = new List<string>();
		var buttons = List(before, "Buttons");
		if (buttons == null) return conflicts;
		var roles = buttons.OfType<JObject>().Select(b => (string)b["TargetRole"]).Where(r => r != null).ToList();
		foreach (var group in roles.GroupBy(RoleMap.ToNew, StringComparer.Ordinal))
		{
			var names = group.Distinct(StringComparer.Ordinal).ToList();
			if (names.Count > 1)
				conflicts.Add(string.Join(" / ", names) + " : deux boutons de sortie pour le même rôle");
		}
		return conflicts;
	}

	// After the rewrite: the list of roles may hold a role twice (« FMT - X » and « EM - X » were both listed, a DEV 0.4.9
	// or 0.4.10 install). A role in that list is only a name: the second one goes, the first one keeps its place.
	public static int DeduplicateRoles(JToken after)
	{
		var list = List(after, "VirtualButtons");
		if (list == null) return 0;
		var seen = new HashSet<string>(StringComparer.Ordinal);
		int removed = 0;
		foreach (var item in list.OfType<JObject>().ToList())
		{
			string role = (string)item["TargetRole"];
			if (role == null || !RoleMap.IsNew(role)) continue;
			if (!seen.Add(role)) { item.Remove(); removed++; }
		}
		return removed;
	}

	// The check that the pilot's associations are kept: every button (physical and output) in the same place, same id,
	// pressing the same role under its new name; the list of roles the same set once renamed; no engine role left under
	// its former name.
	public static void Verify(JToken before, JToken after)
	{
		string[] expected = Buttons(before).Select(b => RoleMap.ToNew(b.role)).ToArray();
		var got = Buttons(after).ToArray();
		var origin = Buttons(before).ToArray();
		if (got.Length != origin.Length)
			throw new MigrationException("Control Mapper : nombre de boutons différent après migration (" + origin.Length + " → " + got.Length + ").");
		for (int i = 0; i < got.Length; i++)
		{
			if (got[i].path != origin[i].path || got[i].id != origin[i].id || !string.Equals(got[i].role, expected[i], StringComparison.Ordinal))
				throw new MigrationException("Control Mapper : association modifiée (" + origin[i].path + ", bouton " + origin[i].id + ").");
		}
		var rolesBefore = new HashSet<string>((List(before, "VirtualButtons") ?? new JArray()).OfType<JObject>().Select(o => RoleMap.ToNew((string)o["TargetRole"])).Where(r => r != null), StringComparer.Ordinal);
		var rolesAfter = new HashSet<string>((List(after, "VirtualButtons") ?? new JArray()).OfType<JObject>().Select(o => (string)o["TargetRole"]).Where(r => r != null), StringComparer.Ordinal);
		if (!rolesBefore.SetEquals(rolesAfter))
			throw new MigrationException("Control Mapper : liste des rôles différente après migration.");
		string left = Roles(after).FirstOrDefault(RoleMap.IsOld);
		if (left != null)
			throw new MigrationException("Control Mapper : rôle encore sous son ancien nom (" + left + ").");
		if (OutputMode(before) != OutputMode(after))
			throw new MigrationException("Control Mapper : mode de sortie modifié.");
	}

	static string OutputMode(JToken root) => (root.SelectToken("OutputMode", false) ?? root.SelectToken("outputMode", false))?.ToString();

	// Every object carrying a TargetRole other than the list of roles: physical buttons, axes, hats, output buttons.
	static IEnumerable<(string path, string id, string role)> Buttons(JToken root)
	{
		foreach (var p in TargetRoles(root))
		{
			var owner = p.Parent as JObject;
			string path = owner?.Path ?? p.Path;
			if (path.IndexOf("VirtualButtons", StringComparison.OrdinalIgnoreCase) >= 0) continue;
			string id = owner?.Properties().Where(x => x.Name.EndsWith("Id", StringComparison.OrdinalIgnoreCase) && x.Value.Type != JTokenType.Object && x.Value.Type != JTokenType.Array)
				.Select(x => x.Name + "=" + x.Value.ToString()).DefaultIfEmpty("").Aggregate((a, b) => a + ";" + b);
			yield return (path, id, (string)p.Value);
		}
	}
}
