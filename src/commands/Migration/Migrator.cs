// The one migration from the former names to Endurance Manager's (docs/identite-em.md, « Migration »). Runs only with
// SimHub closed (Control Mapper keeps its settings in memory and writes them back on exit) and Stream Deck closed when one
// of its pages must change. Started by the installer, or by the plugin's « Migrer vers EM » button (CommandEngine.cs),
// never while SimHub runs. Steps, each one checked:
//  1. a migration cut earlier (pending journal) is restored first;
//  2. detection (IdentityState) and inventory of the files to change, read and rewritten in memory (ConfigRewriter);
//  3. conflicts (two output buttons for one role, both settings files, unreadable JSON) stop everything before any write;
//  4. backup of every file that changes, with its fingerprint, and a journal written before the first write;
//  5. writes, each one atomic (temporary file then replace) and read back;
//  6. final check: every file as planned, Control Mapper's associations kept (ControlMapperFile.Verify), settings kept;
//  7. marker written last, journal closed. Any failure in 5–7 restores every file from the backup.
// Run again, it finds nothing to change: no write. Rollback puts the backup back (retour à une version 0.4.x).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.Commands.Migration;

public sealed class MigrationOptions
{
	public string SimHub;

	public string StreamDeck;

	public string BackupRoot;

	public string Version = "";

	// Throws while SimHub (or Stream Deck, when its pages change) is running. Tests: nothing.
	public Action<bool> Guard = _ => { };

	// Tests: called before each write with the file's path, to cut the migration where they want.
	public Action<string> BeforeWrite = _ => { };

	public Action<string> Log = _ => { };

	public string Common => Path.Combine(SimHub, "PluginsData", "Common");

	public string PendingFile => Path.Combine(BackupRoot, "en-cours.json");
}

public sealed class FileChange
{
	public string Path;

	public string Kind;

	public string Backup;

	public string Before;

	public string After;

	public string Area;

	public int Changes;

	[JsonIgnore] public byte[] Original;

	[JsonIgnore] public byte[] Result;

	[JsonIgnore] public JToken OldJson;

	[JsonIgnore] public JToken NewJson;
}

public sealed class MigrationReport
{
	public string State;

	public string Result;

	public string BackupDir;

	public List<FileChange> Files = new List<FileChange>();

	public List<string> Conflicts = new List<string>();

	public List<string> Unknown = new List<string>();

	public List<string> Notes = new List<string>();

	public int RolesRenamed;

	public int DuplicateRolesRemoved;
}

public static class Migrator
{
	static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

	const string Journal = "journal.json";

	public const string Report = "rapport.json";

	// ── Inventory ──────────────────────────────────────────────────────────────────────────────────────────────────

	public static MigrationReport Plan(MigrationOptions o) => Prepare(o, out _);

	static MigrationReport Prepare(MigrationOptions o, out List<FileChange> changes)
	{
		var report = new MigrationReport();
		changes = new List<FileChange>();
		if (!Directory.Exists(Path.Combine(o.SimHub, "PluginsData")) && !File.Exists(Path.Combine(o.SimHub, "SimHubWPF.exe")))
			throw new MigrationException("Dossier SimHub introuvable : " + o.SimHub);
		var state = IdentityState.Detect(o.Common, o.PendingFile);
		report.State = state.Kind.ToString();
		if (state.Error != null) throw new MigrationException("Fichier Control Mapper illisible : " + state.Error);

		string mapper = Path.Combine(o.Common, ControlMapperFile.FileName);
		string legacySettings = Path.Combine(o.Common, LegacyNames.SettingsFile);
		string settings = Path.Combine(o.Common, Identity.SettingsFile);
		var skip = new HashSet<string>(new[] { legacySettings, settings, Path.Combine(o.Common, Identity.MarkerFile) }, StringComparer.OrdinalIgnoreCase);

		// The engine's own settings: a new file under the new name, the former one removed (kept in the backup).
		if (File.Exists(legacySettings))
		{
			if (File.Exists(settings))
				report.Conflicts.Add("Deux fichiers de réglages du moteur (" + LegacyNames.SettingsFile + " et " + Identity.SettingsFile + ") : lequel garder ? Rien n'est changé.");
			else
			{
				var c = Read(legacySettings, "réglages", report);
				if (c != null)
				{
					var rewrite = ConfigRewriter.Apply(c.OldJson);
					c.NewJson = rewrite.Result;
					c.Changes = rewrite.Changes;
					c.Result = Serialize(c.NewJson, c.Original);
					c.Kind = "move";
					changes.Add(c);
					changes.Add(new FileChange { Path = settings, Kind = "create", Area = "réglages", Result = c.Result, NewJson = c.NewJson, After = Hash(c.Result) });
				}
			}
		}

		var files = new List<(string path, string area)>();
		if (File.Exists(mapper)) files.Add((mapper, "Control Mapper"));
		files.AddRange(Walk(Path.Combine(o.SimHub, "PluginsData"), "*.json").Where(p => !skip.Contains(p) && !p.Equals(mapper, StringComparison.OrdinalIgnoreCase)).Select(p => (p, "SimHub")));
		files.AddRange(Walk(Path.Combine(o.SimHub, "DashTemplates"), "*.djson").Select(p => (p, "dash")));
		if (!string.IsNullOrEmpty(o.StreamDeck))
			foreach (string profiles in new[] { "ProfilesV3", "ProfilesV2" })
				files.AddRange(Walk(Path.Combine(o.StreamDeck, profiles), "manifest.json").Select(p => (p, "Stream Deck")));

		long total = 0;
		foreach (var (path, area) in files)
		{
			var info = new FileInfo(path);
			if (info.Length > 64L * 1024 * 1024 || (total += info.Length) > 1024L * 1024 * 1024)
				throw new MigrationException("Configuration trop volumineuse pour être vérifiée : " + path);
			bool isMapper = path.Equals(mapper, StringComparison.OrdinalIgnoreCase);
			byte[] raw = File.ReadAllBytes(path);
			string text = Decode(raw);
			if (!isMapper && text.IndexOf(LegacyNames.RolePrefix, StringComparison.Ordinal) < 0 && text.IndexOf(LegacyNames.PropertyPrefix, StringComparison.Ordinal) < 0)
				continue;
			var c = Read(path, area, report, raw);
			if (c == null) continue;
			Rewrite rewrite;
			try { rewrite = ConfigRewriter.Apply(c.OldJson); }
			catch (MigrationException e) { report.Conflicts.Add(path + " : " + e.Message); continue; }
			report.Unknown.AddRange(rewrite.Unknown.Distinct().Take(20).Select(u => area + " · " + System.IO.Path.GetFileName(path) + " : " + u));
			if (isMapper)
			{
				report.Conflicts.AddRange(ControlMapperFile.Conflicts(c.OldJson));
				report.DuplicateRolesRemoved = ControlMapperFile.DeduplicateRoles(rewrite.Result);
				report.RolesRenamed = ControlMapperFile.Roles(c.OldJson).Count(RoleMap.IsOld);
				if (report.DuplicateRolesRemoved > 0) report.Notes.Add(report.DuplicateRolesRemoved + " rôle(s) listé(s) sous les deux noms dans Control Mapper : un seul gardé (aucun bouton ne change).");
				try { ControlMapperFile.Verify(c.OldJson, rewrite.Result); }
				catch (MigrationException e) { report.Conflicts.Add(e.Message); }
			}
			if (rewrite.Changes == 0 && JToken.DeepEquals(c.OldJson, rewrite.Result)) continue;
			c.NewJson = rewrite.Result;
			c.Changes = rewrite.Changes;
			c.Result = Serialize(c.NewJson, c.Original);
			if (!JToken.DeepEquals(c.NewJson, Parse(c.Result))) throw new MigrationException("Écriture JSON non fidèle : " + path);
			c.Kind = "rewrite";
			changes.Add(c);
		}
		report.Files = changes;
		return report;
	}

	static FileChange Read(string path, string area, MigrationReport report, byte[] raw = null)
	{
		raw = raw ?? File.ReadAllBytes(path);
		try { return new FileChange { Path = path, Area = area, Original = raw, Before = Hash(raw), OldJson = Parse(raw) }; }
		catch (Exception e)
		{
			// A file of ours that cannot be read stops the migration; another plugin's unreadable JSON without our names
			// was already skipped (no former name in it).
			report.Conflicts.Add("JSON illisible : " + path + " (" + e.Message + ")");
			return null;
		}
	}

	static IEnumerable<string> Walk(string root, string pattern)
	{
		if (!Directory.Exists(root)) yield break;
		var pending = new Stack<string>();
		pending.Push(root);
		int dirs = 0;
		while (pending.Count > 0)
		{
			string dir = pending.Pop();
			if (++dirs > 20000) throw new MigrationException("Trop de dossiers sous " + root);
			if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0 && dir != root) continue;
			foreach (string child in Directory.GetDirectories(dir))
			{
				string n = System.IO.Path.GetFileName(child);
				if (n.IndexOf("backup", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("sauvegarde", StringComparison.OrdinalIgnoreCase) >= 0 ||
					n.Equals("logs", StringComparison.OrdinalIgnoreCase) || n.Equals("EnduranceManager", StringComparison.OrdinalIgnoreCase)) continue;
				pending.Push(child);
			}
			foreach (string file in Directory.GetFiles(dir, pattern)) yield return file;
		}
	}

	// ── Apply ──────────────────────────────────────────────────────────────────────────────────────────────────────

	public static MigrationReport Apply(MigrationOptions o)
	{
		Directory.CreateDirectory(o.BackupRoot);
		Recover(o);
		var report = Prepare(o, out var changes);
		if (report.Conflicts.Count > 0)
		{
			report.Result = "bloquée";
			o.Log("Migration bloquée, rien n'a été modifié :");
			foreach (string c in report.Conflicts) o.Log(" - " + c);
			SaveReport(o, report, null);
			throw new MigrationBlocked(report);
		}
		var state = (IdentityKind)Enum.Parse(typeof(IdentityKind), report.State);
		if (changes.Count == 0)
		{
			if (state == IdentityKind.Fresh) IdentityState.MarkFresh(o.Common, o.Version);
			report.Result = "rien à faire";
			o.Log(state == IdentityKind.Fresh ? "Installation neuve : rien à migrer." : "Déjà migrée : rien à changer.");
			return report;
		}
		bool deck = changes.Any(c => c.Area == "Stream Deck");
		o.Guard(deck);

		string backup = Path.Combine(o.BackupRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
		if (Directory.Exists(backup)) throw new MigrationException("Dossier de sauvegarde déjà présent : " + backup);
		Directory.CreateDirectory(backup);
		report.BackupDir = backup;
		for (int i = 0; i < changes.Count; i++)
		{
			var c = changes[i];
			if (c.Original == null) continue;
			c.Backup = i.ToString("D4") + "-" + Safe(System.IO.Path.GetFileName(c.Path));
			WriteNew(Path.Combine(backup, c.Backup), c.Original);
			if (Hash(File.ReadAllBytes(Path.Combine(backup, c.Backup))) != c.Before) throw new MigrationException("Sauvegarde non conforme : " + c.Path);
		}
		foreach (var c in changes) if (c.After == null) c.After = Hash(c.Result);
		WriteJournal(backup, changes, "en cours");
		WriteNew(o.PendingFile, Utf8.GetBytes(new JObject { ["backup"] = backup }.ToString()), replace: true);
		o.Log("Sauvegarde : " + backup);

		try
		{
			foreach (var c in changes)
			{
				o.Guard(deck);
				o.BeforeWrite(c.Path);
				switch (c.Kind)
				{
					case "rewrite":
						if (Hash(File.ReadAllBytes(c.Path)) != c.Before) throw new MigrationException("Fichier modifié pendant la migration : " + c.Path);
						AtomicWrite(c.Path, c.Result);
						break;
					case "create":
						if (File.Exists(c.Path)) throw new MigrationException("Fichier apparu pendant la migration : " + c.Path);
						WriteNew(c.Path, c.Result);
						break;
					case "move":
						if (Hash(File.ReadAllBytes(c.Path)) != c.Before) throw new MigrationException("Fichier modifié pendant la migration : " + c.Path);
						File.Delete(c.Path);
						break;
				}
			}
			o.Guard(deck);
			Check(changes);
			o.BeforeWrite(Path.Combine(o.Common, Identity.MarkerFile));
			WriteNew(Path.Combine(o.Common, Identity.MarkerFile), Utf8.GetBytes(new JObject
			{
				["schema"] = 1, ["identity"] = "EM", ["state"] = "migrated", ["at"] = DateTime.UtcNow.ToString("O"), ["version"] = o.Version,
				["backup"] = backup, ["files"] = changes.Count, ["roles"] = report.RolesRenamed,
			}.ToString()), replace: true);
			var after = IdentityState.Detect(o.Common);
			if (after.OldRoles > 0 || after.LegacySettings) throw new MigrationException("Contrôle final : anciens noms encore présents (" + after + ").");
			WriteJournal(backup, changes, "terminée");
			File.Delete(o.PendingFile);
			report.Result = "migrée";
			SaveReport(o, report, backup);
			o.Log(changes.Count + " fichier(s) migré(s), " + report.RolesRenamed + " rôle(s) Control Mapper renommé(s).");
			return report;
		}
		catch (Exception e)
		{
			o.Log("Erreur : " + e.Message + " — restauration de la sauvegarde.");
			try
			{
				Restore(backup, changes, force: true);
				string marker = Path.Combine(o.Common, Identity.MarkerFile);
				if (File.Exists(marker) && Decode(File.ReadAllBytes(marker)).Contains(Path.GetFileName(backup))) File.Delete(marker);
				WriteJournal(backup, changes, "annulée");
				File.Delete(o.PendingFile);
			}
			catch (Exception recovery)
			{
				throw new RecoveryFailure("Restauration incomplète : ne relance pas SimHub ni Stream Deck. Sauvegarde : " + backup, recovery);
			}
			report.Result = "annulée";
			SaveReport(o, report, backup);
			throw new MigrationException("Migration annulée, fichiers d'origine restaurés : " + e.Message, e);
		}
	}

	// The final read-back: each file as planned, and what it means kept.
	static void Check(List<FileChange> changes)
	{
		foreach (var c in changes)
		{
			if (c.Kind == "move")
			{
				if (File.Exists(c.Path)) throw new MigrationException("Ancien fichier encore présent : " + c.Path);
				continue;
			}
			byte[] now = File.ReadAllBytes(c.Path);
			if (Hash(now) != c.After) throw new MigrationException("Vérification non conforme : " + c.Path);
			var json = Parse(now);
			if (c.Area == "Control Mapper") ControlMapperFile.Verify(c.OldJson, json);
		}
		var moved = changes.FirstOrDefault(c => c.Kind == "move");
		if (moved != null)
		{
			var created = changes.First(c => c.Kind == "create");
			var before = moved.OldJson;
			var after = Parse(File.ReadAllBytes(created.Path));
			if (Count(before["Prepared"]) != Count(after["Prepared"]) || Count(before["Reused"]) != Count(after["Reused"]) || Count(before["Shortcuts"]) != Count(after["Shortcuts"]) || Count(before["VisibleCommands"]) != Count(after["VisibleCommands"]))
				throw new MigrationException("Réglages du moteur : contenu différent après migration.");
			if (Descendants(after).Any(s => RoleMap.IsOld(s))) throw new MigrationException("Réglages du moteur : rôle encore sous son ancien nom.");
		}
	}

	static int Count(JToken t) => t is JContainer c ? c.Count : 0;

	static IEnumerable<string> Descendants(JToken t) => t is JContainer c
		? c.DescendantsAndSelf().SelectMany(x => x is JProperty p ? new[] { p.Name } : x.Type == JTokenType.String ? new[] { (string)x } : new string[0])
		: new string[0];

	// ── Restore ────────────────────────────────────────────────────────────────────────────────────────────────────

	// A migration cut in the middle (power cut, SimHub killed): its journal is still pending. Put everything back first.
	static void Recover(MigrationOptions o)
	{
		if (!File.Exists(o.PendingFile)) return;
		string backup = (string)JObject.Parse(Decode(File.ReadAllBytes(o.PendingFile)))["backup"];
		o.Log("Migration précédente interrompue : restauration de " + backup);
		var changes = ReadJournal(backup);
		o.Guard(changes.Any(c => c.Area == "Stream Deck"));
		try { Restore(backup, changes, force: true); }
		catch (Exception e) { throw new RecoveryFailure("Restauration de la migration interrompue impossible. Sauvegarde : " + backup, e); }
		string marker = Path.Combine(o.Common, Identity.MarkerFile);
		if (File.Exists(marker) && Decode(File.ReadAllBytes(marker)).Contains(Path.GetFileName(backup))) File.Delete(marker);
		WriteJournal(backup, changes, "annulée");
		File.Delete(o.PendingFile);
	}

	// Back to the files before the migration (a return to plugin 0.4.x, or a migration to undo). A file changed since the
	// migration is not overwritten unless force: its current version is kept in the backup first anyway.
	public static MigrationReport Rollback(MigrationOptions o, string backup, bool force)
	{
		var changes = ReadJournal(backup);
		o.Guard(changes.Any(c => c.Area == "Stream Deck"));
		var changed = changes.Where(c => c.Kind != "move" && File.Exists(c.Path) && Hash(File.ReadAllBytes(c.Path)) != c.After).Select(c => c.Path).ToList();
		var report = new MigrationReport { State = "retour", BackupDir = backup };
		if (changed.Count > 0 && !force)
		{
			report.Conflicts.AddRange(changed.Select(p => "Modifié depuis la migration : " + p));
			report.Result = "bloquée";
			throw new MigrationBlocked(report);
		}
		string keep = Path.Combine(backup, "avant-retour-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
		Directory.CreateDirectory(keep);
		int n = 0;
		foreach (var c in changes)
			if (c.Kind != "move" && File.Exists(c.Path)) File.Copy(c.Path, Path.Combine(keep, (n++).ToString("D4") + "-" + Safe(Path.GetFileName(c.Path))));
		Restore(backup, changes, force: true);
		string marker = Path.Combine(o.Common, Identity.MarkerFile);
		if (File.Exists(marker)) File.Move(marker, Path.Combine(keep, Identity.MarkerFile));
		WriteJournal(backup, changes, "retour fait");
		report.Result = "restaurée";
		o.Log("Fichiers d'avant la migration remis (" + changes.Count + "). Version actuelle gardée dans " + keep);
		return report;
	}

	static void Restore(string backup, List<FileChange> changes, bool force)
	{
		foreach (var c in changes.AsEnumerable().Reverse())
		{
			switch (c.Kind)
			{
				case "create":
					if (File.Exists(c.Path) && (force || Hash(File.ReadAllBytes(c.Path)) == c.After)) File.Delete(c.Path);
					break;
				default:
					byte[] original = File.ReadAllBytes(Path.Combine(backup, c.Backup));
					if (Hash(original) != c.Before) throw new MigrationException("Sauvegarde abîmée : " + c.Backup);
					if (File.Exists(c.Path) && Hash(File.ReadAllBytes(c.Path)) == c.Before) break;
					if (File.Exists(c.Path)) AtomicWrite(c.Path, original);
					else WriteNew(c.Path, original);
					if (Hash(File.ReadAllBytes(c.Path)) != c.Before) throw new MigrationException("Restauration non conforme : " + c.Path);
					break;
			}
		}
	}

	public static string Latest(string backupRoot) =>
		Directory.Exists(backupRoot) ? Directory.GetDirectories(backupRoot).Where(d => File.Exists(Path.Combine(d, Journal))).OrderBy(d => d, StringComparer.Ordinal).LastOrDefault() : null;

	// ── Files ──────────────────────────────────────────────────────────────────────────────────────────────────────

	static void WriteJournal(string backup, List<FileChange> changes, string state) =>
		AtomicWrite(Path.Combine(backup, Journal), Utf8.GetBytes(JsonConvert.SerializeObject(new { state, files = changes }, Formatting.Indented)), create: true);

	static List<FileChange> ReadJournal(string backup)
	{
		string path = Path.Combine(backup, Journal);
		if (!File.Exists(path)) throw new MigrationException("Journal de migration absent : " + path);
		return JObject.Parse(Decode(File.ReadAllBytes(path)))["files"].ToObject<List<FileChange>>();
	}

	static void SaveReport(MigrationOptions o, MigrationReport report, string backup)
	{
		try
		{
			byte[] bytes = Utf8.GetBytes(JsonConvert.SerializeObject(report, Formatting.Indented));
			if (backup != null) AtomicWrite(Path.Combine(backup, Report), bytes, create: true);
			AtomicWrite(Path.Combine(o.BackupRoot, "dernier-" + Report), bytes, create: true);
		}
		catch { }
	}

	static void AtomicWrite(string path, byte[] content, bool create = false)
	{
		string temp = path + ".em-" + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { stream.Write(content, 0, content.Length); stream.Flush(true); }
			if (File.Exists(path)) File.Replace(temp, path, null);
			else if (create) File.Move(temp, path);
			else throw new MigrationException("Fichier disparu : " + path);
		}
		finally { if (File.Exists(temp)) File.Delete(temp); }
	}

	static void WriteNew(string path, byte[] content, bool replace = false)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		if (replace && File.Exists(path)) { AtomicWrite(path, content); return; }
		using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { stream.Write(content, 0, content.Length); stream.Flush(true); }
	}

	static string Safe(string name) => new string(name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray());

	public static string Hash(byte[] bytes)
	{
		using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(bytes));
	}

	static string Decode(byte[] bytes)
	{
		using (var reader = new StreamReader(new MemoryStream(bytes), Utf8, true)) return reader.ReadToEnd();
	}

	static JToken Parse(byte[] bytes)
	{
		using (var reader = new StreamReader(new MemoryStream(bytes), Utf8, true))
		using (var json = new JsonTextReader(reader) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal })
		{
			var token = JToken.Load(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
			if (json.Read() && json.TokenType != JsonToken.Comment) throw new MigrationException("Contenu après la fin du JSON.");
			return token;
		}
	}

	// Same layout as the original: indented if it was, the same byte order mark.
	static byte[] Serialize(JToken token, byte[] original)
	{
		string text = Decode(original);
		bool indented = text.IndexOf('\n') >= 0;
		string json = token.ToString(indented ? Formatting.Indented : Formatting.None);
		bool bom = original.Length >= 3 && original[0] == 0xEF && original[1] == 0xBB && original[2] == 0xBF;
		byte[] body = Utf8.GetBytes(json);
		return bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(body).ToArray() : body;
	}

	// ── Command line (installer, plugin button, support) ───────────────────────────────────────────────────────────
	// status|apply|rollback simhub=<dir> [deck=<dir>] [backup-root=<dir>] [backup=<dir>] [version=x] [force] [no-guard]
	// (name=value: no leading dashes, which PowerShell would read as its own parameters).
	// Exit: 0 done or nothing to do, 1 blocked (nothing changed), 2 failed and restored, 3 restore incomplete.
	public static int Cli(string[] args)
	{
		args = args ?? new string[0];
		string Arg(string name) => args.Where(a => a != null && a.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase)).Select(a => a.Substring(name.Length + 1)).LastOrDefault();
		bool Flag(string name) => args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
		var o = new MigrationOptions
		{
			SimHub = Arg("simhub"),
			StreamDeck = Arg("deck") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Elgato", "StreamDeck"),
			BackupRoot = Arg("backup-root") ?? DefaultBackupRoot,
			Version = Arg("version") ?? "",
			Log = Console.WriteLine,
		};
		if (!Flag("no-guard")) o.Guard = ProcessGuard;
		try
		{
			if (string.IsNullOrEmpty(o.SimHub)) throw new MigrationException("simhub=<dossier SimHub> manquant");
			switch (args.Length > 0 ? args[0] : "")
			{
				case "status":
				{
					var state = IdentityState.Detect(o.Common, o.PendingFile);
					Console.WriteLine("ETAT=" + state.Kind);
					Console.WriteLine(IdentityState.Text(state.Kind) + " " + state);
					if (state.Kind == IdentityKind.Interrupted) { Console.WriteLine("DECK=1"); return 0; }
					var plan = Plan(o);
					foreach (var f in plan.Files) Console.WriteLine(" - " + f.Area + " : " + f.Path + " (" + f.Changes + " nom(s))");
					foreach (var c in plan.Conflicts) Console.WriteLine(" ! " + c);
					foreach (var u in plan.Unknown) Console.WriteLine(" ? " + u);
					Console.WriteLine("A_MIGRER=" + plan.Files.Count + " CONFLITS=" + plan.Conflicts.Count + " DECK=" + (plan.Files.Any(f => f.Area == "Stream Deck") ? 1 : 0));
					return plan.Conflicts.Count > 0 ? 1 : 0;
				}
				case "apply":
				{
					var r = Apply(o);
					foreach (var n in r.Notes) Console.WriteLine(n);
					foreach (var u in r.Unknown) Console.WriteLine("Laissé tel quel (pas un nom du plugin) : " + u);
					Console.WriteLine("MIGRE=" + (r.Result == "migrée" ? 1 : 0));
					if (r.BackupDir != null) Console.WriteLine("SAUVEGARDE=" + r.BackupDir);
					return 0;
				}
				case "rollback":
				{
					string backup = Arg("backup") ?? Latest(o.BackupRoot);
					if (backup == null) throw new MigrationException("Aucune sauvegarde de migration dans " + o.BackupRoot);
					Rollback(o, backup, Flag("force"));
					return 0;
				}
				default:
					throw new MigrationException("status|apply|rollback simhub=<dossier>");
			}
		}
		catch (MigrationBlocked e)
		{
			foreach (var c in e.Report.Conflicts) Console.WriteLine(" ! " + c);
			return 1;
		}
		catch (RecoveryFailure e) { Console.WriteLine(e.Message + " (" + e.InnerException?.Message + ")"); return 3; }
		catch (Exception e) { Console.WriteLine(e.Message); return 2; }
	}

	public static string DefaultBackupRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EnduranceManager", "Migration");

	// SimHub always; Stream Deck when one of its pages changes. Both keep their settings in memory and write them on exit.
	public static void ProcessGuard(bool deck)
	{
		foreach (string name in deck ? new[] { "SimHubWPF", "StreamDeck" } : new[] { "SimHubWPF" })
		{
			var running = Process.GetProcessesByName(name);
			try { if (running.Length > 0) throw new MigrationException((name == "StreamDeck" ? "Stream Deck" : "SimHub") + " est ouvert : le fermer complètement (icône près de l'horloge › Quitter)."); }
			finally { foreach (var p in running) p.Dispose(); }
		}
	}
}

public sealed class MigrationBlocked : Exception
{
	public MigrationReport Report;

	public MigrationBlocked(MigrationReport report) : base("Migration bloquée : " + string.Join(" ; ", report.Conflicts)) => Report = report;
}

public sealed class RecoveryFailure : Exception
{
	public RecoveryFailure(string message, Exception inner) : base(message, inner) { }
}
