// The one migration from the former names to Endurance Manager's (docs/identite-em.md, « Migration »). Runs only with
// SimHub closed (Control Mapper keeps its settings in memory and writes them back on exit) and Stream Deck closed when one
// of its pages must change. Started by the installer, or by the plugin's « Migrer vers EM » button (CommandEngine.cs),
// never while SimHub runs. Steps, each one checked:
//  1. a migration cut earlier (pending journal) is restored first;
//  2. detection (IdentityState) and inventory of the files to change, read and rewritten in memory (ConfigRewriter);
//  3. conflicts (two output buttons for one role, both settings files, unreadable JSON) stop everything before any write;
//  4. backup of every file that changes, with its fingerprint, and a journal written before the first write;
//  4b. preflight (0.4.17): every file to change opened for writing, its rights and attributes checked, the programs
//      holding it named; a refusal stops everything before any write (FileWriter.cs);
//  5. writes, each one atomic (temporary file then replace) and read back, transient refusals tried again (FileWriter);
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

	// Tests: the preflight's answer for a file (null: ask Windows).
	public Func<string, string> PreflightHook;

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

	// Windows attributes before the migration (read-only, hidden…) and how the file was written (0.4.17, for support).
	public string Attributes;

	public string Route;

	[JsonIgnore] public bool InPlaceFirst;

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

	// What stopped the migration, precisely (file, operation, Windows code, attempts, processes, restore). Null if none.
	public FileFailure Failure;

	// What the preflight found before any change (rights, attributes, routes): one line per file concerned.
	public List<string> Preflight = new List<string>();

	// Every step with its time, for support (rapport.json).
	public List<string> Trace = new List<string>();

	internal void Step(MigrationOptions o, string line)
	{
		Trace.Add(DateTime.Now.ToString("HH:mm:ss.fff") + " " + line);
		if (Trace.Count > 2000) Trace.RemoveAt(0);
	}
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
		using (new OperationLock(o))
		{
			Recover(o);
			var report = new MigrationReport();
			List<FileChange> changes;
			string backup = null;
			bool deck;
			// Before the first write: any failure leaves the pilot's files as they were (blocked, code 1).
			try
			{
				report = Prepare(o, out changes);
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
				deck = changes.Any(c => c.Area == "Stream Deck");
				o.Guard(deck);
				report.Step(o, "Inventaire : " + changes.Count + " fichier(s), " + changes.Sum(c => c.Changes) + " référence(s), état " + report.State);
				var problems = Preflight(o, changes, report);
				if (problems.Count > 0)
				{
					report.Result = "bloquée";
					report.Conflicts.AddRange(problems);
					o.Log("Migration bloquée avant toute modification :");
					foreach (string c in problems) o.Log(" - " + c);
					SaveReport(o, report, null);
					throw new MigrationBlocked(report);
				}
				backup = NewBackupDir(o);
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
			}
			catch (MigrationBlocked) { throw; }
			catch (Exception e)
			{
				if (backup != null) try { Directory.Delete(backup, true); } catch { }
				report.Result = "bloquée";
				report.Conflicts.Add("Avant toute modification : " + e.Message);
				throw new MigrationBlocked(report);
			}

			var journal = new JournalData { State = "en cours", Files = changes, Common = o.Common, Marker = SaveMarker(o, backup) };
			WriteJournal(backup, journal);
			WritePending(o, new JObject { ["kind"] = "migration", ["backup"] = backup });
			o.Log("Sauvegarde : " + backup);
			report.Step(o, "Sauvegarde vérifiée (" + changes.Count(c => c.Original != null) + " copie(s) SHA-256) et journal écrit : " + backup);

			string current = null, operation = null;
			Action<string> trace = line => { report.Step(o, line); o.Log("   " + line); };
			try
			{
				foreach (var c in changes)
				{
					current = c.Path;
					operation = c.Kind == "rewrite" ? "Remplacement" : c.Kind == "create" ? "Création" : "Suppression de l'ancien fichier";
					Guarded(o, deck);
					o.BeforeWrite(c.Path);
					switch (c.Kind)
					{
						case "rewrite":
							c.Route = FileWriter.Replace(c.Path, c.Result, c.Before, operation, () => Guarded(o, deck), trace, c.InPlaceFirst);
							break;
						case "create":
							if (File.Exists(c.Path)) throw new MigrationException("Fichier apparu pendant la migration : " + c.Path);
							FileWriter.Create(c.Path, c.Result, operation, trace);
							c.Route = "création";
							break;
						case "move":
							FileWriter.Delete(c.Path, c.Before, operation, () => Guarded(o, deck), trace);
							c.Route = "suppression";
							break;
					}
					report.Step(o, operation + " fait (" + c.Route + ") : " + c.Path);
				}
				current = null; operation = "Vérification finale";
				Guarded(o, deck);
				Check(changes);
				current = Path.Combine(o.Common, Identity.MarkerFile); operation = "Écriture du repère d'identité";
				o.BeforeWrite(Path.Combine(o.Common, Identity.MarkerFile));
				WriteNew(Path.Combine(o.Common, Identity.MarkerFile), Utf8.GetBytes(new JObject
				{
					["schema"] = 1, ["identity"] = "EM", ["state"] = "migrated", ["at"] = DateTime.UtcNow.ToString("O"), ["version"] = o.Version,
					["backup"] = backup, ["files"] = changes.Count, ["roles"] = report.RolesRenamed,
				}.ToString()), replace: true);
				current = null; operation = "Contrôle final";
				var after = IdentityState.Detect(o.Common);
				if (after.OldRoles > 0 || after.LegacySettings) throw new MigrationException("Contrôle final : anciens noms encore présents (" + after + ").");
				journal.State = "terminée";
				WriteJournal(backup, journal);
				File.Delete(o.PendingFile);
				report.Step(o, "Migration vérifiée et journal fermé.");
				report.Result = "migrée";
				SaveReport(o, report, backup);
				o.Log(changes.Count + " fichier(s) migré(s), " + report.RolesRenamed + " rôle(s) Control Mapper renommé(s).");
				return report;
			}
			catch (Exception e)
			{
				var failure = e is ConcurrentStart ? FileWriter.From(e, current, operation ?? "Écriture") : FileWriter.From(e, current, operation ?? "Écriture");
				report.Failure = failure;
				o.Log("Erreur : " + e.Message + " — restauration de la sauvegarde.");
				foreach (string line in failure.Lines()) o.Log("   " + line);
				report.Step(o, "Échec : " + e.GetType().Name + " · " + e.Message);
				try
				{
					Restore(o, backup, journal, log: trace);
					VerifyRestored(o, backup, journal);
					journal.State = "annulée";
					WriteJournal(backup, journal);
					File.Delete(o.PendingFile);
				}
				catch (Exception recovery)
				{
					// The pending journal stays: the engine waits and the next run restores again before anything else.
					failure.Restore = "incomplète : " + recovery.GetType().Name + " · " + recovery.Message;
					report.Result = "restauration incomplète";
					report.Step(o, "Restauration incomplète : " + recovery.Message);
					o.Log("   Restauration : " + failure.Restore);
					SaveReport(o, report, backup);
					throw new RecoveryFailure("Restauration incomplète : ne relance pas SimHub ni Stream Deck. Sauvegarde : " + backup, recovery);
				}
				failure.Restore = "faite et vérifiée à l'octet (" + journal.Files.Count + " fichier(s), SHA-256)";
				o.Log("   Restauration : " + failure.Restore);
				report.Step(o, "Restauration " + failure.Restore);
				report.Result = "annulée";
				SaveReport(o, report, backup);
				if (e is ConcurrentStart) throw new MigrationUncertain("SimHub ou Stream Deck a démarré pendant la migration : fichiers remis, mais le logiciel a pu lire une configuration à moitié migrée. Ferme-le, puis relance la migration (elle vérifie tout).", e);
				throw new MigrationCancelled("Migration annulée, fichiers d'origine restaurés et vérifiés : " + e.Message, e);
			}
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

	// An operation cut in the middle (power cut, process killed): its pending journal is still there. A migration is undone
	// (files before it); a rollback is undone too (files as they were just before the rollback). Then the pilot starts again.
	static void Recover(MigrationOptions o)
	{
		if (!File.Exists(o.PendingFile)) return;
		JObject pending;
		try { pending = JObject.Parse(Decode(File.ReadAllBytes(o.PendingFile))); }
		catch (Exception e) { throw new RecoveryFailure("Journal d'opération en cours illisible : " + o.PendingFile, e); }
		string backup = (string)pending["backup"];
		string kind = (string)pending["kind"] ?? "migration";
		try
		{
			if (kind == "retour")
			{
				string snapshot = (string)pending["snapshot"];
				o.Log("Retour arrière précédent interrompu : remise des fichiers d'avant ce retour (" + snapshot + ").");
				o.Guard(true);
				PutBack(snapshot);
			}
			else
			{
				o.Log("Migration précédente interrompue : restauration de " + backup);
				var journal = ReadJournal(backup);
				o.Guard(journal.Files.Any(c => c.Area == "Stream Deck"));
				Restore(o, backup, journal);
				VerifyRestored(o, backup, journal);
				journal.State = "annulée";
				WriteJournal(backup, journal);
			}
			File.Delete(o.PendingFile);
		}
		catch (MigrationException e) when (e is ConcurrentStart) { throw; }
		catch (Exception e) { throw new RecoveryFailure("Reprise de l'opération interrompue impossible. Sauvegarde : " + backup, e); }
	}

	// Back to the files before a finished migration (a return to plugin 0.4.x). Refused, unless force, when a file changed
	// after the migration, was deleted, or an old file came back: the pilot's later changes are never lost silently (they
	// are copied first anyway). Transactional like the migration: the files just before the rollback are saved, and put
	// back if anything fails or the rollback is cut (Recover).
	public static MigrationReport Rollback(MigrationOptions o, string backup, bool force)
	{
		using (new OperationLock(o))
		{
			Recover(o);
			var report = new MigrationReport { State = "retour", BackupDir = backup };
			JournalData journal;
			try { journal = ReadJournal(backup); }
			catch (Exception e) { report.Conflicts.Add(e.Message); report.Result = "bloquée"; throw new MigrationBlocked(report); }
			if (journal.State != "terminée") report.Conflicts.Add("Cette sauvegarde n'est pas une migration terminée (état : " + journal.State + ").");
			string newer = Completed(o.BackupRoot).FirstOrDefault(d => string.CompareOrdinal(Path.GetFileName(d), Path.GetFileName(backup)) > 0);
			if (newer != null && !force) report.Conflicts.Add("Une migration plus récente existe : " + newer);
			if (report.Conflicts.Count == 0 && !force)
				foreach (var c in journal.Files)
				{
					bool exists = File.Exists(c.Path);
					if (c.Kind == "move" && exists) report.Conflicts.Add("Recréé depuis la migration : " + c.Path);
					if (c.Kind == "rewrite" && !exists) report.Conflicts.Add("Supprimé depuis la migration : " + c.Path);
					if (c.Kind != "move" && exists && Hash(File.ReadAllBytes(c.Path)) != c.After) report.Conflicts.Add("Modifié depuis la migration : " + c.Path);
				}
			if (report.Conflicts.Count > 0 && (!force || journal.State != "terminée"))
			{
				report.Result = "bloquée";
				throw new MigrationBlocked(report);
			}
			bool deck = journal.Files.Any(c => c.Area == "Stream Deck");
			try { o.Guard(deck); }
			catch (Exception e) { report.Conflicts.Add(e.Message); report.Result = "bloquée"; throw new MigrationBlocked(report); }

			string keep = Path.Combine(backup, "avant-retour-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
			Snapshot(journal.Files.Select(c => c.Path).Concat(new[] { Path.Combine(o.Common, Identity.MarkerFile) }), keep);
			WritePending(o, new JObject { ["kind"] = "retour", ["backup"] = backup, ["snapshot"] = keep });
			try
			{
				Restore(o, backup, journal, () => Guarded(o, deck), o.BeforeWrite);
				VerifyRestored(o, backup, journal);
				journal.State = "retour fait";
				WriteJournal(backup, journal);
				File.Delete(o.PendingFile);
			}
			catch (Exception e)
			{
				try { PutBack(keep); File.Delete(o.PendingFile); }
				catch (Exception recovery) { throw new RecoveryFailure("Retour arrière interrompu et remise impossible : ne relance pas SimHub ni Stream Deck. Copie : " + keep, recovery); }
				if (e is ConcurrentStart) throw new MigrationUncertain("SimHub ou Stream Deck a démarré pendant le retour arrière : fichiers remis comme avant le retour, mais le logiciel a pu les lire entre-temps. Ferme-le, puis recommence.", e);
				throw new MigrationCancelled("Retour arrière annulé, fichiers remis comme avant le retour et vérifiés : " + e.Message, e);
			}
			report.Result = "restaurée";
			o.Log("Fichiers d'avant la migration remis (" + journal.Files.Count + "). Version d'avant le retour gardée dans " + keep);
			return report;
		}
	}

	// Every file of a migration back as it was before it, newest change first; the marker as it was.
	static void Restore(MigrationOptions o, string backup, JournalData journal, Action guard = null, Action<string> beforeWrite = null, Action<string> log = null)
	{
		foreach (var c in journal.Files.AsEnumerable().Reverse())
		{
			guard?.Invoke();
			beforeWrite?.Invoke(c.Path);
			if (c.Kind == "create")
			{
				if (File.Exists(c.Path)) FileWriter.Delete(c.Path, null, "Restauration (retrait du fichier créé)", guard, log);
				continue;
			}
			byte[] original = File.ReadAllBytes(Path.Combine(backup, c.Backup));
			if (Hash(original) != c.Before) throw new MigrationException("Sauvegarde abîmée : " + c.Backup);
			if (File.Exists(c.Path) && Hash(File.ReadAllBytes(c.Path)) == c.Before) { RestoreAttributes(c); continue; }
			if (File.Exists(c.Path)) FileWriter.Replace(c.Path, original, null, "Restauration", guard, log);
			else FileWriter.Create(c.Path, original, "Restauration", log);
			RestoreAttributes(c);
		}
		guard?.Invoke();
		string marker = Path.Combine(o.Common, Identity.MarkerFile);
		beforeWrite?.Invoke(marker);
		if (journal.Marker != null) WriteNew(marker, File.ReadAllBytes(Path.Combine(backup, journal.Marker)), replace: true);
		else if (File.Exists(marker)) File.Delete(marker);
	}

	// The Windows attributes the file had before the migration (read-only, hidden…), put back as they were.
	static void RestoreAttributes(FileChange c)
	{
		if (string.IsNullOrEmpty(c.Attributes) || !Enum.TryParse(c.Attributes, out FileAttributes before)) return;
		const FileAttributes kept = FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive;
		var now = File.GetAttributes(c.Path);
		if ((now & kept) != (before & kept)) File.SetAttributes(c.Path, (now & ~kept) | (before & kept));
	}

	// Read back after a restore: each file exactly as before the migration, created files gone, the marker as before.
	static void VerifyRestored(MigrationOptions o, string backup, JournalData journal)
	{
		foreach (var c in journal.Files)
		{
			if (c.Kind == "create") { if (File.Exists(c.Path)) throw new MigrationException("Restauration non conforme, fichier encore présent : " + c.Path); continue; }
			if (!File.Exists(c.Path) || Hash(File.ReadAllBytes(c.Path)) != c.Before) throw new MigrationException("Restauration non conforme : " + c.Path);
		}
		string marker = Path.Combine(o.Common, Identity.MarkerFile);
		if (journal.Marker == null ? File.Exists(marker) : !File.Exists(marker) || Hash(File.ReadAllBytes(marker)) != Hash(File.ReadAllBytes(Path.Combine(backup, journal.Marker))))
			throw new MigrationException("Restauration non conforme : repère d'identité.");
	}

	// The marker before the migration (a « fresh » one written by the engine, rare): kept in the backup.
	static string SaveMarker(MigrationOptions o, string backup)
	{
		string marker = Path.Combine(o.Common, Identity.MarkerFile);
		if (!File.Exists(marker)) return null;
		WriteNew(Path.Combine(backup, "repere-avant.json"), File.ReadAllBytes(marker));
		return "repere-avant.json";
	}

	// A copy of each path as it is now (or the fact it does not exist), with fingerprints: what PutBack restores.
	static void Snapshot(IEnumerable<string> paths, string dir)
	{
		Directory.CreateDirectory(dir);
		var list = new JArray();
		int n = 0;
		foreach (string path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			var entry = new JObject { ["path"] = path, ["exists"] = File.Exists(path) };
			if (File.Exists(path))
			{
				byte[] bytes = File.ReadAllBytes(path);
				string copy = (n++).ToString("D4") + "-" + Safe(Path.GetFileName(path));
				WriteNew(Path.Combine(dir, copy), bytes);
				if (Hash(File.ReadAllBytes(Path.Combine(dir, copy))) != Hash(bytes)) throw new MigrationException("Copie non conforme : " + path);
				entry["copy"] = copy;
				entry["hash"] = Hash(bytes);
			}
			list.Add(entry);
		}
		AtomicWrite(Path.Combine(dir, "etat.json"), Utf8.GetBytes(list.ToString()), create: true);
	}

	static void PutBack(string dir)
	{
		var list = JArray.Parse(Decode(File.ReadAllBytes(Path.Combine(dir, "etat.json"))));
		foreach (JObject entry in list)
		{
			string path = (string)entry["path"];
			if (!(bool)entry["exists"]) { if (File.Exists(path)) FileWriter.Delete(path, null, "Remise (retrait)", null, null); continue; }
			byte[] bytes = File.ReadAllBytes(Path.Combine(dir, (string)entry["copy"]));
			if (Hash(bytes) != (string)entry["hash"]) throw new MigrationException("Copie abîmée : " + entry["copy"]);
			if (File.Exists(path) && Hash(File.ReadAllBytes(path)) == (string)entry["hash"]) continue;
			if (File.Exists(path)) FileWriter.Replace(path, bytes, null, "Remise", null, null); else FileWriter.Create(path, bytes, "Remise", null);
		}
		foreach (JObject entry in list)
		{
			string path = (string)entry["path"];
			bool ok = (bool)entry["exists"] ? File.Exists(path) && Hash(File.ReadAllBytes(path)) == (string)entry["hash"] : !File.Exists(path);
			if (!ok) throw new MigrationException("Remise non conforme : " + path);
		}
	}

	// The newest finished migration (journal « terminée »): the only kind a rollback takes by default.
	public static string Latest(string backupRoot) => Completed(backupRoot).FirstOrDefault();

	static IEnumerable<string> Completed(string backupRoot)
	{
		if (!Directory.Exists(backupRoot)) return new string[0];
		return Directory.GetDirectories(backupRoot).OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal).Where(d =>
		{
			try { return File.Exists(Path.Combine(d, Journal)) && ReadJournal(d).State == "terminée"; } catch { return false; }
		}).ToList();
	}

	static string NewBackupDir(MigrationOptions o)
	{
		string backup = Path.Combine(o.BackupRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
		while (Directory.Exists(backup)) backup += "b";
		Directory.CreateDirectory(backup);
		return backup;
	}

	// SimHub or Stream Deck started during the writes: not a plain failure, the software may have read half-written files.
	static void Guarded(MigrationOptions o, bool deck)
	{
		try { o.Guard(deck); }
		catch (Exception e) { throw new ConcurrentStart(e.Message); }
	}

	static void WritePending(MigrationOptions o, JObject pending) => WriteNew(o.PendingFile, Utf8.GetBytes(pending.ToString()), replace: true);

	// ── Files ──────────────────────────────────────────────────────────────────────────────────────────────────────

	static void WriteJournal(string backup, JournalData journal) =>
		AtomicWrite(Path.Combine(backup, Journal), Utf8.GetBytes(JsonConvert.SerializeObject(new { state = journal.State, common = journal.Common, marker = journal.Marker, files = journal.Files }, Formatting.Indented)), create: true);

	static JournalData ReadJournal(string backup)
	{
		string path = Path.Combine(backup, Journal);
		if (!File.Exists(path)) throw new MigrationException("Journal de migration absent : " + path);
		var json = JObject.Parse(Decode(File.ReadAllBytes(path)));
		return new JournalData { State = (string)json["state"], Common = (string)json["common"], Marker = (string)json["marker"], Files = json["files"].ToObject<List<FileChange>>() };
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

	// The migration's own files (journal, report, pending journal, snapshot index): a full temporary copy then a rename,
	// or the same safe replace as the pilot's files when one is already there.
	static void AtomicWrite(string path, byte[] content, bool create = false)
	{
		if (File.Exists(path)) { FileWriter.Replace(path, content, null, "Écriture", null, null); return; }
		if (!create) throw new MigrationException("Fichier disparu : " + path);
		string temp = path + ".em-" + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { stream.Write(content, 0, content.Length); stream.Flush(true); }
			File.Move(temp, path);
		}
		finally { if (File.Exists(temp)) File.Delete(temp); }
	}

	static void WriteNew(string path, byte[] content, bool replace = false)
	{
		if (replace && File.Exists(path)) { AtomicWrite(path, content); return; }
		FileWriter.Create(path, content, "Création", null);
	}

	// ── Preflight ──────────────────────────────────────────────────────────────────────────────────────────────────

	// Before the backup and the first write: can each planned change be made, by this process, now? Each file to rewrite
	// is opened for writing (shared, so nothing is disturbed), its attributes read, the right to delete it and to create
	// a file next to it tested; the file to remove must be deletable; the folders of the new files writable. Returns the
	// reasons to stop (empty: go), and notes the route each file will take (InPlaceFirst) and its attributes.
	static List<string> Preflight(MigrationOptions o, List<FileChange> changes, MigrationReport report)
	{
		var problems = new List<string>();
		var folders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		string Folder(string dir)
		{
			if (!folders.TryGetValue(dir, out string error)) { FileWriter.CanCreateIn(dir, out error); folders[dir] = error; }
			return error;
		}
		foreach (var c in changes)
		{
			string hook = o.PreflightHook?.Invoke(c.Path);
			if (hook != null) { problems.Add(hook); continue; }
			string dir = Path.GetDirectoryName(c.Path);
			if (c.Kind == "create")
			{
				string error = Folder(dir);
				if (error != null) problems.Add("Droits : impossible de créer un fichier dans " + dir + " (" + error + ").");
				continue;
			}
			FileAttributes attributes;
			try { attributes = File.GetAttributes(c.Path); }
			catch (Exception e) { problems.Add("Attributs illisibles : " + c.Path + " (" + FileWriter.Describe(e) + ")."); continue; }
			c.Attributes = attributes.ToString();
			if ((attributes & FileAttributes.ReparsePoint) != 0) { problems.Add("Lien symbolique ou fichier en ligne seulement (" + attributes + ") : " + c.Path + " n'est pas modifié par sécurité."); continue; }
			bool readOnly = (attributes & FileAttributes.ReadOnly) != 0;
			string note = readOnly ? "lecture seule (levée le temps de l'écriture, puis remise)" : null;
			if (c.Kind == "move")
			{
				bool? delete = FileWriter.CanDelete(c.Path, out int code);
				if (delete == false) problems.Add(Refusal(c.Path, "supprimer l'ancien fichier", code));
				if (note != null) report.Preflight.Add(c.Path + " : " + note);
				continue;
			}
			// Opened for writing as another program would allow it (shared): a refusal is the rights, or a program holding
			// it without sharing (tried again for a few seconds: an antivirus scan ends by itself).
			Exception open = null;
			for (int n = 1; n <= 4; n++)
			{
				try
				{
					using (new FileStream(c.Path, FileMode.Open, readOnly ? FileAccess.Read : FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete)) { }
					open = null;
					break;
				}
				catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
				{
					open = e;
					if (n < 4) System.Threading.Thread.Sleep(FileWriter.Delay(n));
				}
			}
			if (open != null) { problems.Add(Refusal(c.Path, "écrire", FileWriter.Win32Of(open), open)); continue; }
			bool? canDelete = FileWriter.CanDelete(c.Path, out int deleteError);
			string folderError = Folder(dir);
			if (canDelete == false || folderError != null)
			{
				// No right to replace (delete) the file or to put a copy next to it: written in place, the file alone open.
				c.InPlaceFirst = true;
				note = (note != null ? note + ", " : "") + "écriture sur place (" + (canDelete == false ? "remplacement refusé, code " + deleteError + " " + FileWriter.Win32Name(deleteError) : "dossier : " + folderError) + ")";
			}
			if (note != null) report.Preflight.Add(c.Path + " : " + note);
		}
		string marker = Path.Combine(o.Common, Identity.MarkerFile);
		if (!File.Exists(marker) && Folder(o.Common) != null) problems.Add("Droits : impossible de créer le repère dans " + o.Common + " (" + folders[o.Common] + ").");
		foreach (string line in report.Preflight) report.Step(o, "Contrôle préalable : " + line);
		report.Step(o, problems.Count == 0 ? "Contrôle préalable : " + changes.Count + " fichier(s) modifiables." : "Contrôle préalable : " + problems.Count + " refus.");
		return problems;
	}

	// A refusal said plainly: what, where, why (Windows code), and who holds the file when Windows can tell.
	static string Refusal(string path, string what, int code, Exception e = null)
	{
		var lockers = FileWriter.Lockers(path);
		string why = code == 5 ? "Windows refuse (droits)" : code == 32 || code == 33 ? "fichier ouvert par un autre programme" : e != null ? FileWriter.Describe(e) : "code " + code + " " + FileWriter.Win32Name(code);
		return (code == 5 || (e is UnauthorizedAccessException) ? "Droits : " : "Fichier occupé : ") + "impossible de " + what + " " + path + " — " + why
			+ (code != 0 ? " (code Windows " + code + ")" : "") + (lockers.Count > 0 ? " ; ouvert par : " + string.Join(", ", lockers) : "") + ".";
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
	// status|apply|rollback|recover simhub=<dir> [deck=<dir>] [backup-root=<dir>] [backup=<dir>] [version=x] [force] [no-guard]
	// (name=value: no leading dashes, which PowerShell would read as its own parameters).
	// Exit codes, each a different thing to do (migrer.ps1, the installer):
	//  0 done, or nothing to do;                         1 blocked before any change (files as they were);
	//  2 cancelled, every file restored and read back;   3 restore incomplete (pending journal kept: never restart);
	//  4 state not known for sure (SimHub started during the writes, unexpected error): never restart, recover first.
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
			if (string.IsNullOrEmpty(o.SimHub)) throw new MigrationBlocked(new MigrationReport { Result = "bloquée", Conflicts = { "simhub=<dossier SimHub> manquant" } });
			switch (args.Length > 0 ? args[0] : "")
			{
				case "status":
				{
					var state = IdentityState.Detect(o.Common, o.PendingFile);
					Console.WriteLine("ETAT=" + state.Kind);
					Console.WriteLine(IdentityState.Text(state.Kind) + " " + state);
					if (state.Kind == IdentityKind.Interrupted) { Console.WriteLine("DECK=1"); return 0; }
					var plan = Prepare(o, out var changes);
					foreach (var f in plan.Files) Console.WriteLine(" - " + f.Area + " : " + f.Path + " (" + f.Changes + " nom(s))");
					foreach (var c in plan.Conflicts) Console.WriteLine(" ! " + c);
					foreach (var u in plan.Unknown) Console.WriteLine(" ? " + u);
					// Rights and locks, read only: the installer asks for administrator rights when Windows refuses (DROITS=0).
					var refused = changes.Count > 0 ? Preflight(o, changes, plan) : new List<string>();
					foreach (var line in plan.Preflight) Console.WriteLine(" · " + line);
					foreach (var r in refused) Console.WriteLine(" ! " + r);
					Console.WriteLine("A_MIGRER=" + plan.Files.Count + " CONFLITS=" + plan.Conflicts.Count + " DECK=" + (plan.Files.Any(f => f.Area == "Stream Deck") ? 1 : 0)
						+ " ECRITURE=" + (refused.Count == 0 ? 1 : 0) + " DROITS=" + (refused.Any(r => r.StartsWith("Droits")) ? 0 : 1));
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
				case "recover":
				{
					// Only finishes an interrupted operation (restore), nothing else: the repair step after codes 3 and 4.
					using (new OperationLock(o)) Recover(o);
					var state = IdentityState.Detect(o.Common, o.PendingFile);
					Console.WriteLine("ETAT=" + state.Kind);
					return state.Kind == IdentityKind.Interrupted ? 3 : 0;
				}
				case "rollback":
				{
					string backup = Arg("backup") ?? Latest(o.BackupRoot);
					if (backup == null) throw new MigrationBlocked(new MigrationReport { Result = "bloquée", Conflicts = { "Aucune migration terminée à annuler dans " + o.BackupRoot } });
					Rollback(o, backup, Flag("force"));
					return 0;
				}
				default:
					throw new MigrationBlocked(new MigrationReport { Result = "bloquée", Conflicts = { "status|apply|rollback simhub=<dossier>" } });
			}
		}
		catch (MigrationBlocked e)
		{
			foreach (var c in e.Report.Conflicts) Console.WriteLine(" ! " + c);
			if (e.Report.Conflicts.Any(c => c.StartsWith("Droits"))) Console.WriteLine("DROITS=0");
			return 1;
		}
		catch (MigrationCancelled e) { Console.WriteLine(e.Message); return 2; }
		catch (RecoveryFailure e) { Console.WriteLine(e.Message + " (" + e.InnerException?.Message + ")"); return 3; }
		catch (Exception e) { Console.WriteLine("État incertain : " + e.Message); return 4; }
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

// Cancelled after the first write, every file restored and read back (exit code 2).
public sealed class MigrationCancelled : MigrationException
{
	public MigrationCancelled(string message, Exception inner) : base(message, inner) { }
}

// Restored, but SimHub or Stream Deck started during the writes and may hold a half-migrated configuration (exit code 4).
public sealed class MigrationUncertain : MigrationException
{
	public MigrationUncertain(string message, Exception inner) : base(message, inner) { }
}

sealed class ConcurrentStart : MigrationException
{
	public ConcurrentStart(string message) : base(message) { }
}

sealed class JournalData
{
	public string State;
	public string Common;
	public string Marker;
	public List<FileChange> Files;
}

// One migration or rollback at a time on this PC: a lock file held open (no sharing) for the whole operation.
sealed class OperationLock : IDisposable
{
	readonly FileStream stream;

	public OperationLock(MigrationOptions o)
	{
		Directory.CreateDirectory(o.BackupRoot);
		try { stream = new FileStream(Path.Combine(o.BackupRoot, "verrou"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
		catch (IOException) { throw new MigrationBlocked(new MigrationReport { Result = "bloquée", Conflicts = { "Une autre migration ou un retour arrière est déjà en cours sur ce PC." } }); }
	}

	public void Dispose() => stream.Dispose();
}
