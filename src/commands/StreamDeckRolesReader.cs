using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.Commands;

// Reads Stream Deck role names from installed ProfilesV3/V2 folders and embedded .streamDeckProfile archives.
// Shared between EnduranceManagerCommandsPlugin and tests/Replay so D3 behavior is directly unit-tested.
internal static class StreamDeckRolesReader
{
	internal static HashSet<string> ReadInstalledRoles(string elgatoRoot)
	{
		var roles = new HashSet<string>(StringComparer.Ordinal);
		try
		{
			if (string.IsNullOrEmpty(elgatoRoot))
			{
				return roles;
			}
			foreach (string versionFolder in new[] { "ProfilesV3", "ProfilesV2" })
			{
				string root = Path.Combine(elgatoRoot, versionFolder);
				if (!Directory.Exists(root))
				{
					continue;
				}
				foreach (string manifest in Directory.GetFiles(root, "manifest.json", SearchOption.AllDirectories))
				{
					try
					{
						ExtractRoles(File.ReadAllText(manifest), roles, includeLegacyRoleName: true);
					}
					catch (Exception failure)
					{
						_ = failure;
					}
				}
			}
		}
		catch (Exception failure)
		{
			_ = failure;
		}
		return roles;
	}

	internal static HashSet<string> ReadArchiveRoles(byte[] archiveBytes)
	{
		var roles = new HashSet<string>(StringComparer.Ordinal);
		if (archiveBytes == null || archiveBytes.Length == 0)
		{
			return roles;
		}
		try
		{
			using (var memory = new MemoryStream(archiveBytes))
			using (var zip = new ZipArchive(memory, ZipArchiveMode.Read))
			{
				foreach (ZipArchiveEntry entry in zip.Entries.Where(e => e.FullName.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase)))
				{
					using (var reader = new StreamReader(entry.Open()))
					{
						ExtractRoles(reader.ReadToEnd(), roles, includeLegacyRoleName: false);
					}
				}
			}
		}
		catch (Exception failure)
		{
			_ = failure;
		}
		return roles;
	}

	internal static List<string> ProfileCommands(byte[] carried, Stream fallbackStream)
	{
		HashSet<string> roles = ReadArchiveRoles(carried);
		if (roles.Count > 0)
		{
			return Catalog.All.Where(f => roles.Contains(f.Role)).Select(f => f.Id).ToList();
		}
		if (fallbackStream == null)
		{
			return new List<string>();
		}
		using (var reader = new StreamReader(fallbackStream))
		{
			return reader.ReadToEnd().Split('\n')
				.Select(l => l.Trim())
				.Where(l => l.Length > 0 && Catalog.Find(l) != null)
				.ToList();
		}
	}

	private static void ExtractRoles(string json, HashSet<string> roles, bool includeLegacyRoleName)
	{
		if (JToken.Parse(json) is not JContainer container)
		{
			return;
		}
		foreach (JProperty item in container.Descendants().OfType<JProperty>())
		{
			bool match = item.Name == "ControlMapperRoleName" || (includeLegacyRoleName && item.Name == "rolename");
			if (match && item.Value.Type == JTokenType.String)
			{
				string role = (string)item.Value;
				if (!string.IsNullOrEmpty(role))
				{
					roles.Add(role);
				}
			}
		}
	}
}
