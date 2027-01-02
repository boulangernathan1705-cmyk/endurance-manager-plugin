using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.Commands;

// Exports individual SimHub dynamic buttons (.shsdb) from an embedded .streamDeckProfile archive
// so pilots with a Stream Deck Mini, Neo, Plus, or any custom layout can import only the keys they want.
internal static class StreamDeckKeyExporter
{
	private const string DynamicButtonUuid = "com.wotever.simhubdynamicbutton";
	internal const string ReadmeFileName = "LISEZ-MOI.txt";

	internal sealed class ExportResult
	{
		public int Count { get; set; }
		public int RoleCount { get; set; }
		public List<string> Files { get; } = new List<string>();
	}

	internal static ExportResult Export(byte[] archiveBytes, string outputFolder)
	{
		if (archiveBytes == null || archiveBytes.Length == 0)
		{
			throw new InvalidDataException("Profil Stream Deck absent ou vide.");
		}
		if (string.IsNullOrWhiteSpace(outputFolder))
		{
			throw new ArgumentException("Dossier de destination manquant.", nameof(outputFolder));
		}

		Directory.CreateDirectory(outputFolder);
		string rootFull = Path.GetFullPath(outputFolder);
		if (!rootFull.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
		{
			rootFull += Path.DirectorySeparatorChar;
		}

		var pages = ReadPages(archiveBytes);
		var result = new ExportResult();
		var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var utf8 = new UTF8Encoding(false);

		foreach (var page in pages)
		{
			foreach (var item in page.Actions)
			{
				string baseName = Sanitize(page.Name) + " - " + Sanitize(item.Name);
				string fileName = UniqueName(baseName, ".shsdb", usedNames);
				string fullPath = Path.GetFullPath(Path.Combine(outputFolder, fileName));
				if (!fullPath.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
				{
					throw new InvalidDataException("Nom de touche invalide.");
				}
				File.WriteAllText(fullPath, item.Setting.ToString(Formatting.Indented), utf8);
				result.Files.Add(fullPath);
				result.Count++;
				if (item.HasRole)
				{
					result.RoleCount++;
				}
			}
		}

		string readme = string.Join(Environment.NewLine, new[]
		{
			"Touches Stream Deck à la carte — Endurance Manager (Essentiel)",
			"================================================================",
			"",
			"Chaque fichier .shsdb est une touche dynamique SimHub complète",
			"(image SVG, valeur en direct et rôle Control Mapper LMU).",
			"Compatible avec Stream Deck Mini, Neo, Plus, MK.2 et XL.",
			"",
			"Comment importer une touche :",
			"1. Ouvre ton profil dans le logiciel Stream Deck.",
			"2. Ajoute une action « Simhub dynamic button » à l'emplacement voulu.",
			"3. Clique sur « Edit in SimHub ».",
			"4. Dans l'éditeur de bouton SimHub, clique sur « Import button (.shsdb) »",
			"   et choisis le fichier voulu dans ce dossier.",
			"",
			"Remarque : ne définis pas d'image fixe dans Stream Deck, sinon elle",
			"masque le rendu dynamique de SimHub.",
			"",
			"Touches exportées : " + result.Count + " (" + result.RoleCount + " avec commande LMU, "
				+ (result.Count - result.RoleCount) + " indicateur en lecture seule).",
		});
		File.WriteAllText(Path.Combine(outputFolder, ReadmeFileName), readme + Environment.NewLine, utf8);

		return result;
	}

	private sealed class PageEntry
	{
		public string Name { get; set; }
		public List<ActionEntry> Actions { get; } = new List<ActionEntry>();
	}

	private sealed class ActionEntry
	{
		public int Row { get; set; }
		public int Col { get; set; }
		public string Name { get; set; }
		public JObject Setting { get; set; }
		public bool HasRole { get; set; }
	}

	private static List<PageEntry> ReadPages(byte[] archiveBytes)
	{
		var pages = new List<PageEntry>();
		using (var memory = new MemoryStream(archiveBytes))
		using (var zip = new ZipArchive(memory, ZipArchiveMode.Read))
		{
			foreach (ZipArchiveEntry entry in zip.Entries.Where(e => e.FullName.Contains("/Profiles/") && e.FullName.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase)))
			{
				JObject pageJson;
				using (var reader = new StreamReader(entry.Open()))
				{
					pageJson = JObject.Parse(reader.ReadToEnd());
				}
				string pageName = (string)pageJson["Name"];
				if (string.IsNullOrWhiteSpace(pageName))
				{
					continue;
				}
				var page = new PageEntry { Name = pageName.Trim() };
				if (pageJson["Controllers"] is JArray controllers)
				{
					foreach (JObject controller in controllers.OfType<JObject>())
					{
						if (controller["Actions"] is not JObject actions)
						{
							continue;
						}
						foreach (JProperty prop in actions.Properties())
						{
							if (prop.Value is not JObject action || (string)action["UUID"] != DynamicButtonUuid)
							{
								continue;
							}
							if (action["Settings"]?["StreamDeckButtonSetting"] is not JObject setting)
							{
								continue;
							}
							string keyName = (string)action["Name"];
							if (string.IsNullOrWhiteSpace(keyName))
							{
								keyName = prop.Name;
							}
							var (col, row) = ParsePos(prop.Name);
							bool hasRole = setting.Descendants().OfType<JProperty>()
								.Any(p => p.Name == "ControlMapperRoleName" && p.Value.Type == JTokenType.String && !string.IsNullOrEmpty((string)p.Value));
							page.Actions.Add(new ActionEntry
							{
								Col = col,
								Row = row,
								Name = keyName.Trim(),
								Setting = (JObject)setting.DeepClone(),
								HasRole = hasRole,
							});
						}
					}
				}
				if (page.Actions.Count > 0)
				{
					page.Actions.Sort((a, b) => a.Row != b.Row ? a.Row.CompareTo(b.Row) : a.Col.CompareTo(b.Col));
					pages.Add(page);
				}
			}
		}

		pages.Sort((a, b) =>
		{
			int oa = PageOrder(a.Name), ob = PageOrder(b.Name);
			return oa != ob ? oa.CompareTo(ob) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
		});
		return pages;
	}

	private static int PageOrder(string name)
	{
		if (string.Equals(name, "Stand", StringComparison.OrdinalIgnoreCase)) return 0;
		if (string.Equals(name, "Garage", StringComparison.OrdinalIgnoreCase)) return 1;
		return 2;
	}

	private static (int Col, int Row) ParsePos(string pos)
	{
		if (string.IsNullOrEmpty(pos)) return (99, 99);
		string[] parts = pos.Split(',');
		if (parts.Length == 2 && int.TryParse(parts[0], out int c) && int.TryParse(parts[1], out int r))
		{
			return (c, r);
		}
		return (99, 99);
	}

	private static string Sanitize(string value)
	{
		if (string.IsNullOrWhiteSpace(value)) return "touche";
		var invalid = Path.GetInvalidFileNameChars();
		var sb = new StringBuilder(value.Length);
		foreach (char ch in value.Trim())
		{
			if (Array.IndexOf(invalid, ch) >= 0 || ch == '/' || ch == '\\' || ch == '.')
			{
				sb.Append('-');
			}
			else
			{
				sb.Append(ch);
			}
		}
		string cleaned = sb.ToString().Trim(' ', '-');
		while (cleaned.Contains("  ")) cleaned = cleaned.Replace("  ", " ");
		return cleaned.Length == 0 ? "touche" : cleaned;
	}

	private static string UniqueName(string baseName, string ext, HashSet<string> used)
	{
		string candidate = baseName + ext;
		int index = 2;
		while (!used.Add(candidate))
		{
			candidate = baseName + " (" + index + ")" + ext;
			index++;
		}
		return candidate;
	}
}
