// How one configuration file (JSON: Control Mapper, another SimHub plugin, a dash, a Stream Deck page) is rewritten.
// Only these exact references change, in values and in property names:
// - an engine role, alone (« FMT - Voiture - Phares ») or qualified (« ControlMapperPlugin.FMT - Voiture - Phares »,
//   « InputStatus.ControlMapperPlugin.… »), also inside a formula when it is closed by ], ' or ";
// - the engine's SimHub namespace « FMTCompanionPlugin. » (properties and actions): it belongs to the engine alone.
// Everything else is copied as it is: numbers, button ids, the pilot's own names and texts.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.Commands.Migration;

public sealed class Rewrite
{
	public JToken Result;

	public int Changes;

	// Values still mentioning the former names after the rewrite, not ours (a pilot's role « FMT - Perso »): reported.
	public List<string> Unknown = new List<string>();
}

public static class ConfigRewriter
{
	static readonly string[] Qualifiers = { "InputStatus.ControlMapperPlugin.", "ControlMapperPlugin." };

	static readonly Lazy<KeyValuePair<string, string>[]> longestFirst = new Lazy<KeyValuePair<string, string>[]>(() =>
		RoleMap.OldToNew.OrderByDescending(p => p.Key.Length).ToArray());

	public static Rewrite Apply(JToken root)
	{
		var rewrite = new Rewrite();
		rewrite.Result = Walk(root, rewrite);
		return rewrite;
	}

	static JToken Walk(JToken token, Rewrite rewrite)
	{
		switch (token)
		{
			case JObject obj:
			{
				var result = new JObject();
				foreach (JProperty p in obj.Properties())
				{
					string name = Text(p.Name, rewrite);
					if (result.Property(name, StringComparison.Ordinal) != null)
						throw new MigrationException("Deux propriétés « " + name + " » après renommage : fichier laissé tel quel.");
					result.Add(name, Walk(p.Value, rewrite));
				}
				return result;
			}
			case JArray array:
				return new JArray(array.Select(t => Walk(t, rewrite)));
			case JValue value when value.Type == JTokenType.String:
				return new JValue(Text((string)value.Value, rewrite));
			default:
				return token.DeepClone();
		}
	}

	// One string: an exact role, a qualified role, or a text (formula) with qualified roles and engine properties in it.
	public static string Text(string input, Rewrite rewrite = null)
	{
		if (string.IsNullOrEmpty(input)) return input;
		string output = Exact(input) ?? Embedded(input);
		if (rewrite != null)
		{
			if (!string.Equals(output, input, StringComparison.Ordinal)) rewrite.Changes++;
			if (output.IndexOf(LegacyNames.RolePrefix, StringComparison.Ordinal) >= 0 || output.IndexOf(LegacyNames.PropertyPrefix, StringComparison.Ordinal) >= 0)
				rewrite.Unknown.Add(output.Length > 120 ? output.Substring(0, 120) + "…" : output);
		}
		return output;
	}

	static string Exact(string input)
	{
		if (RoleMap.IsOld(input)) return RoleMap.ToNew(input);
		foreach (string q in Qualifiers)
			if (input.StartsWith(q, StringComparison.Ordinal) && RoleMap.IsOld(input.Substring(q.Length)))
				return q + RoleMap.ToNew(input.Substring(q.Length));
		return null;
	}

	static string Embedded(string input)
	{
		string text = input;
		if (text.IndexOf("ControlMapperPlugin." + LegacyNames.RolePrefix, StringComparison.Ordinal) >= 0)
		{
			foreach (var pair in longestFirst.Value)
			{
				string old = "ControlMapperPlugin." + pair.Key;
				if (text.IndexOf(old, StringComparison.Ordinal) < 0) continue;
				var sb = new StringBuilder();
				int at = 0;
				while (true)
				{
					int i = text.IndexOf(old, at, StringComparison.Ordinal);
					if (i < 0) break;
					int end = i + old.Length;
					bool closed = end == text.Length || text[end] == ']' || text[end] == '\'' || text[end] == '"';
					sb.Append(text, at, i - at).Append(closed ? "ControlMapperPlugin." + pair.Value : old);
					at = end;
				}
				sb.Append(text, at, text.Length - at);
				text = sb.ToString();
			}
		}
		return ReplaceNamespace(text);
	}

	// « FMTCompanionPlugin.Pit.VE.Percent » → « EnduranceManagerCommandsPlugin.Pit.VE.Percent », wherever the token starts
	// a name (not in the middle of a longer identifier).
	public static string ReplaceNamespace(string text)
	{
		string old = LegacyNames.PropertyPrefix;
		int i = text.IndexOf(old, StringComparison.Ordinal);
		if (i < 0) return text;
		var sb = new StringBuilder();
		int at = 0;
		while (i >= 0)
		{
			bool starts = i == 0 || !(char.IsLetterOrDigit(text[i - 1]) || text[i - 1] == '_');
			sb.Append(text, at, i - at).Append(starts ? Identity.PropertyPrefix : old);
			at = i + old.Length;
			i = text.IndexOf(old, at, StringComparison.Ordinal);
		}
		sb.Append(text, at, text.Length - at);
		return sb.ToString();
	}
}

public sealed class MigrationException : Exception
{
	public MigrationException(string message, Exception inner = null) : base(message, inner) { }
}
