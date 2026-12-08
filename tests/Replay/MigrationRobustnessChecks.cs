// 0.4.17 : la migration face à un vrai PC (incident du 08/12/2026 chez le deuxième pilote : « Impossible de supprimer le
// fichier à remplacer », migration annulée et restaurée). Configuration réelle anonymisée (fixtures/
// migration-pilote-anonyme.zip, fabriquée par tools/migration/anonymiser.py), noms descriptifs Stream Deck, échecs de
// File.Replace (simulés partout, réels sous Windows : verrou, droits refusés), lecture seule, coupure pendant une
// écriture sur place, diagnostic complet. Chaque test dit s'il tourne sous Windows ou en synthétique.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using EnduranceManager.Commands;
using EnduranceManager.Commands.Migration;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub.Replay
{
    static partial class MigrationChecks
    {
        static bool Windows => FileWriter.IsWindows;

        static void Robustness()
        {
            var delay = FileWriter.Delay;
            FileWriter.Delay = _ => 1;
            try
            {
                RealPilotConfig();
                DescriptiveNames();
                ReplaceRetried();
                ReplaceFallsBackInPlace();
                ReplaceNeverWorks();
                ReadOnlyFiles();
                CutDuringInPlaceWrite();
                PreflightRefusal();
                StatusLine();
                if (Windows) { WindowsLock(); WindowsDeniedDelete(); WindowsEvidence(); }
                else Console.WriteLine("INFO  Migration EM : verrous et droits Windows réels non joués (pas Windows) — joués par la CI Windows");
            }
            finally
            {
                FileWriter.Delay = delay;
                FileWriter.ReplaceHook = null;
                FileWriter.InPlaceHook = null;
            }
        }

        // The pilot's own configuration (178 roles, 20 Stream Deck pages), anonymized: everything migrated, every button
        // number and every other value identical, nothing of the former names left, and a second run changes nothing.
        static void RealPilotConfig()
        {
            string zip = Path.Combine(AppContext.BaseDirectory, "fixtures", "migration-pilote-anonyme.zip");
            if (!File.Exists(zip)) { Is(false, "configuration réelle anonymisée introuvable : " + zip); return; }
            string root = Path.Combine(Path.GetTempPath(), "em-pilote-" + Guid.NewGuid().ToString("N"));
            try
            {
                ZipFile.ExtractToDirectory(zip, root);
                string simhub = Path.Combine(root, "SimHub");
                File.WriteAllText(Path.Combine(simhub, "SimHubWPF.exe"), "");
                var o = new MigrationOptions { SimHub = simhub, StreamDeck = Path.Combine(root, "StreamDeck"), BackupRoot = Path.Combine(root, "Migration"), Version = "test" };
                var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(p => p, File.ReadAllBytes);
                var plan = Migrator.Plan(o);
                Is(plan.State == "Legacy" && plan.Files.Count == 23 && plan.RolesRenamed == 178 && plan.Files.Count(f => f.Area == "Stream Deck") == 20 && plan.Conflicts.Count == 0,
                    "config réelle anonymisée : 23 fichiers, 178 rôles, 20 pages Stream Deck, aucun conflit (" + plan.Files.Count + ", " + plan.RolesRenamed + ", " + plan.Files.Count(f => f.Area == "Stream Deck") + ", " + plan.Conflicts.Count + ")");
                Is(plan.Files.Sum(f => f.Changes) == 527 && plan.Unknown.Count == 0, "config réelle : 393 références + 134 noms descriptifs = 527, aucun ancien nom laissé (" + plan.Files.Sum(f => f.Changes) + ", " + plan.Unknown.Count + " laissé(s))");
                var r = Migrator.Apply(o);
                Is(r.Result == "migrée" && IdentityState.Detect(o.Common).Kind == IdentityKind.Migrated, "config réelle : migrée et vérifiée");
                // The oracle: the original with only the former names replaced, compared as JSON (every number, every id).
                bool same = true, leftover = false;
                foreach (var f in files)
                {
                    string path = f.Key.EndsWith(LegacyNames.SettingsFile) ? Path.Combine(Path.GetDirectoryName(f.Key), Identity.SettingsFile) : f.Key;
                    if (path.EndsWith("SimHubWPF.exe")) continue;
                    string text = File.ReadAllText(path);
                    leftover |= text.Contains(LegacyNames.RolePrefix) || text.Contains(LegacyNames.PropertyPrefix);
                    string expected = new System.Text.UTF8Encoding(false).GetString(f.Value).TrimStart('﻿').Replace(LegacyNames.RolePrefix, Identity.RolePrefix).Replace(LegacyNames.PropertyPrefix, Identity.PropertyPrefix);
                    same &= JToken.DeepEquals(JToken.Parse(expected), JToken.Parse(text));
                }
                Is(same && !leftover, "config réelle : seuls les noms changent (boutons, numéros, rotaries, formules, pages identiques), plus aucun ancien nom");
                var snap = Directory.GetFiles(Path.Combine(root, "SimHub"), "*", SearchOption.AllDirectories).Concat(Directory.GetFiles(Path.Combine(root, "StreamDeck"), "*", SearchOption.AllDirectories)).ToDictionary(p => p, p => Migrator.Hash(File.ReadAllBytes(p)));
                var again = Migrator.Apply(o);
                var now = Directory.GetFiles(Path.Combine(root, "SimHub"), "*", SearchOption.AllDirectories).Concat(Directory.GetFiles(Path.Combine(root, "StreamDeck"), "*", SearchOption.AllDirectories)).ToDictionary(p => p, p => Migrator.Hash(File.ReadAllBytes(p)));
                Is(again.Result == "rien à faire" && Same(snap, now), "config réelle : deuxième passage, aucune modification");
                Migrator.Rollback(o, r.BackupDir, force: false);
                bool back = files.All(f => File.Exists(f.Key) && File.ReadAllBytes(f.Key).SequenceEqual(f.Value)) && !File.Exists(Path.Combine(o.Common, Identity.SettingsFile));
                Is(back, "config réelle : retour arrière à l'octet près");
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }

        // A key's descriptive name: renamed for what the key itself triggers or reads, never a pilot's own role in it.
        static void DescriptiveNames()
        {
            string role = Old("Key.Headlights");
            var key = new JObject
            {
                ["Name"] = role + "PHARES" + LegacyNames.PropertyPrefix + "Deck.X",
                ["UUID"] = "com.wotever.simhubdynamicbutton",
                ["Settings"] = new JObject { ["States"] = new JArray(new JObject { ["OnPress"] = new JObject { ["ControlMapperRoleName"] = role } }) },
            };
            var other = new JObject
            {
                ["Name"] = Old("Refuel.Next") + "texte",
                ["UUID"] = "com.wotever.simhubdynamicbutton",
                ["Settings"] = new JObject { ["rolename"] = role },
            };
            var mine = new JObject { ["Name"] = LegacyNames.RolePrefix + "Mon rôle perso" + "X", ["UUID"] = "u", ["Settings"] = new JObject { ["rolename"] = LegacyNames.RolePrefix + "Mon rôle perso" } };
            var r = ConfigRewriter.Apply(new JArray(key, other, mine));
            Is((string)r.Result[0]["Name"] == New("Key.Headlights") + "PHARES" + Identity.PropertyPrefix + "Deck.X", "nom descriptif d'une touche : son rôle et la propriété du moteur renommés");
            Is((string)r.Result[1]["Name"] == Old("Refuel.Next") + "texte" && r.Unknown.Any(u => u.Contains("texte")), "nom descriptif : un rôle que la touche ne déclenche pas reste et est signalé");
            Is((string)r.Result[2]["Name"] == LegacyNames.RolePrefix + "Mon rôle perso" + "X", "nom descriptif : rôle personnel du pilote jamais touché");
        }

        static IOException Win32(int code) => new IOException("simulé (code " + code + ")", unchecked((int)(0x80070000 | (uint)code)));

        // File.Replace refused twice with 1175 (an antivirus reading the file): tried again, written, no stray file.
        static void ReplaceRetried()
        {
            var s = Make();
            try
            {
                var counts = new Dictionary<string, int>();
                FileWriter.ReplaceHook = (path, n) => { if (path == s.Mapper && n <= 2) throw Win32(1175); };
                var r = Migrator.Apply(s.Options());
                var mapper = r.Files.First(f => f.Path == s.Mapper);
                Is(r.Result == "migrée" && mapper.Route == "remplacement (3 essais)" && !Directory.GetFiles(s.Common, "*.em-*").Any(),
                    "File.Replace refusé deux fois (1175, synthétique) : troisième essai, écrit, aucun fichier temporaire laissé (" + mapper.Route + ")");
            }
            finally { FileWriter.ReplaceHook = null; Directory.Delete(s.Root, true); }
        }

        // File.Replace always refused (the 08/12 case): written in place through an exclusive handle, checked to the byte.
        static void ReplaceFallsBackInPlace()
        {
            var s = Make();
            try
            {
                FileWriter.ReplaceHook = (path, n) => throw Win32(1175);
                var r = Migrator.Apply(s.Options());
                Is(r.Result == "migrée" && r.Files.Where(f => f.Kind == "rewrite").All(f => f.Route.StartsWith("écriture sur place")) && IdentityState.Detect(s.Common).Kind == IdentityKind.Migrated,
                    "File.Replace toujours refusé (1175, synthétique) : écriture sur place, migration vérifiée");
                FileWriter.ReplaceHook = null;
                var again = Migrator.Apply(s.Options());
                Is(again.Result == "rien à faire", "après écriture sur place : deuxième passage sans modification");
            }
            finally { FileWriter.ReplaceHook = null; Directory.Delete(s.Root, true); }
        }

        // Nothing works (replace and in-place both refused): cancelled, every file back to the byte, and the report says
        // exactly what happened (file, operation, Windows code, attempts, processes, restore).
        static void ReplaceNeverWorks()
        {
            var s = Make();
            try
            {
                var snap = s.Snapshot();
                FileWriter.ReplaceHook = (path, n) => { if (path == s.Page) throw Win32(1175); };
                FileWriter.InPlaceHook = path => { if (path == s.Page) throw Win32(32); };
                MigrationCancelled cancelled = null;
                try { Migrator.Apply(s.Options()); } catch (MigrationCancelled e) { cancelled = e; }
                Is(cancelled != null && Same(snap, s.Snapshot()), "échec total d'écriture (synthétique) : annulée, tout remis à l'octet");
                var report = JObject.Parse(File.ReadAllText(Path.Combine(s.Backup, "dernier-rapport.json")));
                var f = report["Failure"];
                Is(f != null && (string)f["File"] == s.Page && (string)f["Operation"] == "Remplacement" && (int)f["Win32"] == 32 && (int)f["Attempts"] == FileWriter.ReplaceAttempts + FileWriter.InPlaceAttempts
                    && ((JArray)f["Tries"]).Any(t => (int)t["Win32"] == 1175) && ((string)f["HResult"]).StartsWith("0x8007") && f["Attributes"] != null && ((string)f["Processes"]).Contains("SimHubWPF")
                    && ((string)f["Restore"]).StartsWith("faite et vérifiée"),
                    "rapport d'échec : fichier, opération, exception, HRESULT, code Windows, attributs, tentatives, processus, restauration");
                Is(((JArray)report["Trace"]).Count > 5 && report["Trace"].Any(t => ((string)t).Contains("Sauvegarde vérifiée")), "journal technique horodaté dans le rapport");
            }
            finally { FileWriter.ReplaceHook = null; FileWriter.InPlaceHook = null; Directory.Delete(s.Root, true); }
        }

        // Read-only files (synthetic on Linux, real attribute on Windows): migrated, the attribute put back, and the
        // rollback leaves them read-only too.
        static void ReadOnlyFiles()
        {
            var s = Make();
            try
            {
                var before = s.Snapshot();
                foreach (var p in new[] { s.Mapper, s.Page, s.LegacySettings }) File.SetAttributes(p, File.GetAttributes(p) | FileAttributes.ReadOnly);
                var r = Migrator.Apply(s.Options());
                bool ro(string p) => (File.GetAttributes(p) & FileAttributes.ReadOnly) != 0;
                Is(r.Result == "migrée" && ro(s.Mapper) && ro(s.Page) && !File.Exists(s.LegacySettings), "fichiers en lecture seule : migrés, attribut remis");
                Migrator.Rollback(s.Options(), r.BackupDir, force: false);
                Is(Same(before, s.Snapshot()) && ro(s.Mapper) && ro(s.Page), "retour arrière : contenu à l'octet, lecture seule gardée");
                foreach (var p in new[] { s.Mapper, s.Page, s.LegacySettings }) if (File.Exists(p)) File.SetAttributes(p, FileAttributes.Normal);
            }
            finally { foreach (var p in Directory.GetFiles(s.Root, "*", SearchOption.AllDirectories)) File.SetAttributes(p, FileAttributes.Normal); Directory.Delete(s.Root, true); }
        }

        // Power cut in the middle of an in-place write: the file is half written, the pending journal is there. The next run
        // puts the original back from the backup, then migrates; a rollback gives the original to the byte.
        static void CutDuringInPlaceWrite()
        {
            var s = Make();
            try
            {
                var original = s.Snapshot();
                byte[] mapperBefore = File.ReadAllBytes(s.Mapper);
                Dictionary<string, byte[]> cut = null;
                FileWriter.ReplaceHook = (path, n) => throw Win32(1175);
                FileWriter.InPlaceHook = path =>
                {
                    if (path != s.Mapper || cut != null) return;
                    cut = Directory.GetFiles(s.Root, "*", SearchOption.AllDirectories).Where(p => Path.GetFileName(p) != "verrou" && p != s.Mapper).ToDictionary(p => p, File.ReadAllBytes);
                    cut[s.Mapper] = mapperBefore.Take(mapperBefore.Length / 2).ToArray();
                    throw new IOException("Coupure (simulée)");
                };
                try { Migrator.Apply(s.Options()); } catch (MigrationException e) { if (cut == null) Console.WriteLine("INFO  " + e); }
                FileWriter.ReplaceHook = null; FileWriter.InPlaceHook = null;
                if (cut == null) { Is(false, "coupure pendant une écriture sur place : écriture sur place jamais atteinte"); return; }
                foreach (var f in Directory.GetFiles(s.Root, "*", SearchOption.AllDirectories).Where(p => Path.GetFileName(p) != "verrou")) File.Delete(f);
                foreach (var p in cut) { Directory.CreateDirectory(Path.GetDirectoryName(p.Key)); File.WriteAllBytes(p.Key, p.Value); }
                Is(IdentityState.Detect(s.Common, s.Options().PendingFile).Kind == IdentityKind.Interrupted, "coupure pendant une écriture sur place (synthétique) : détectée, moteur en attente");
                var redo = Migrator.Apply(s.Options());
                Is(redo.Result == "migrée" && IdentityState.Detect(s.Common, s.Options().PendingFile).Kind == IdentityKind.Migrated, "reprise : fichier à moitié écrit remis depuis la sauvegarde, puis migration complète");
                Migrator.Rollback(s.Options(), redo.BackupDir, force: false);
                var now = s.Snapshot();
                Is(original.All(p => now.TryGetValue(p.Key, out var h) && h == p.Value), "après reprise et retour arrière : configuration d'origine à l'octet");
            }
            finally { FileWriter.ReplaceHook = null; FileWriter.InPlaceHook = null; Directory.Delete(s.Root, true); }
        }

        // A refusal found before any change (rights, a program holding a file): blocked, nothing written, no backup left.
        static void PreflightRefusal()
        {
            var s = Make();
            try
            {
                var snap = s.Snapshot();
                var o = s.Options();
                o.PreflightHook = path => path == s.Page ? "Droits : impossible d'écrire " + path + " — Windows refuse (droits) (code Windows 5)." : null;
                MigrationBlocked blocked = null;
                try { Migrator.Apply(o); } catch (MigrationBlocked e) { blocked = e; }
                Is(blocked != null && blocked.Report.Conflicts.Any(c => c.StartsWith("Droits")) && Same(snap, s.Snapshot()) && !Directory.EnumerateFiles(s.Backup, "journal.json", SearchOption.AllDirectories).Any(),
                    "refus au contrôle préalable : bloquée avant toute écriture, aucune sauvegarde laissée");
            }
            finally { Directory.Delete(s.Root, true); }
        }

        // The status line the installer reads: rights and writability.
        static void StatusLine()
        {
            var s = Make();
            try
            {
                var output = new StringWriter();
                var previous = Console.Out;
                Console.SetOut(output);
                int code;
                try { code = Migrator.Cli(new[] { "status", "simhub=" + s.SimHub, "deck=" + s.Deck, "backup-root=" + s.Backup, "no-guard" }); }
                finally { Console.SetOut(previous); }
                string text = output.ToString();
                Is(code == 0 && text.Contains("ECRITURE=1 DROITS=1") && text.Contains("DECK=1"), "état pour l'installeur : écriture possible, droits suffisants, Stream Deck concerné");
            }
            finally { Directory.Delete(s.Root, true); }
        }

        // ── Windows only: real locks and rights ─────────────────────────────────────────────────────────────────────

        // Another program holds Control Mapper's file open without sharing writes (what an antivirus or a stuck process
        // does): the preflight names it and blocks; held only during the first writes: tried again, then written.
        static void WindowsLock()
        {
            var s = Make();
            try
            {
                var snap = s.Snapshot();
                MigrationBlocked blocked = null;
                using (new FileStream(s.Mapper, FileMode.Open, FileAccess.Read, FileShare.Read))
                    try { Migrator.Apply(s.Options()); } catch (MigrationBlocked e) { blocked = e; }
                string why = blocked?.Report.Conflicts.FirstOrDefault(c => c.Contains(s.Mapper)) ?? "";
                Is(blocked != null && why.StartsWith("Fichier occupé") && why.Contains("PID " + Process.GetCurrentProcess().Id) && Same(snap, s.Snapshot()),
                    "Windows : fichier verrouillé par un autre programme, bloquée avant toute écriture, programme nommé (" + why + ")");

                FileStream held = null;
                var o = s.Options(path => { if (path == s.Mapper && held == null) held = new FileStream(s.Mapper, FileMode.Open, FileAccess.Read, FileShare.Read); });
                FileWriter.ReplaceHook = (path, n) => { if (path == s.Mapper && n == 3) { held?.Dispose(); } };
                var r = Migrator.Apply(o);
                var mapper = r.Files.First(f => f.Path == s.Mapper);
                Is(r.Result == "migrée" && mapper.Route == "remplacement (3 essais)", "Windows : verrou réel pendant deux essais, troisième essai écrit (" + mapper.Route + ")");
                foreach (string line in r.Trace.Where(t => t.Contains("refusé"))) Console.WriteLine("INFO  Migration EM : Windows a répondu : " + line);
            }
            finally { FileWriter.ReplaceHook = null; Directory.Delete(s.Root, true); }
        }

        // The rights allow writing a Stream Deck page but not deleting it (so not File.Replace): the preflight sees it, the
        // page is written in place; the rollback too. Rights set with icacls on a test folder, removed after.
        static void WindowsDeniedDelete()
        {
            var s = Make();
            string dir = Path.GetDirectoryName(s.Page);
            try
            {
                var before = s.Snapshot();
                Icacls(dir, "/deny", "*S-1-1-0:(DC)");
                Icacls(s.Page, "/deny", "*S-1-1-0:(DE)");
                bool? canDelete = FileWriter.CanDelete(s.Page, out int code);
                var r = Migrator.Apply(s.Options());
                var page = r.Files.First(f => f.Path == s.Page);
                Is(canDelete == false && code == 5 && r.Result == "migrée" && page.Route.StartsWith("écriture sur place"), "Windows : suppression refusée par les droits (code " + code + "), page écrite sur place (" + page.Route + ")");
                Migrator.Rollback(s.Options(), r.BackupDir, force: false);
                Is(Same(before, s.Snapshot()), "Windows : retour arrière sur le fichier sans droit de suppression, à l'octet");
            }
            finally
            {
                Icacls(s.Page, "/remove:d", "*S-1-1-0");
                Icacls(dir, "/remove:d", "*S-1-1-0");
                Directory.Delete(s.Root, true);
            }
        }

        static void Icacls(string path, string verb, string who)
        {
            var p = Process.Start(new ProcessStartInfo("icacls", "\"" + path + "\" " + verb + " " + who) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true });
            p.StandardOutput.ReadToEnd();
            p.WaitForExit();
        }

        // What Windows answers to File.Replace in each situation (evidence for the 08/12 diagnosis, printed in the CI log).
        static void WindowsEvidence()
        {
            string dir = Path.Combine(Path.GetTempPath(), "em-preuve-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                foreach (var (what, share, readOnly) in new[] { ("ouvert sans partage", (FileShare?)FileShare.None, false), ("ouvert en lecture partagée", FileShare.Read, false), ("ouvert lecture+écriture partagées", FileShare.ReadWrite, false), ("ouvert tout partagé", FileShare.ReadWrite | FileShare.Delete, false), ("lecture seule", null, true) })
                {
                    string target = Path.Combine(dir, "cible.json"), temp = Path.Combine(dir, "nouveau.tmp");
                    File.WriteAllText(target, "{}"); File.WriteAllText(temp, "{\"a\":1}");
                    if (readOnly) File.SetAttributes(target, FileAttributes.ReadOnly);
                    string answer;
                    FileStream holder = share.HasValue ? new FileStream(target, FileMode.Open, FileAccess.Read, share.Value) : null;
                    try { File.Replace(temp, target, null); answer = "accepté"; }
                    catch (Exception e) { answer = FileWriter.Describe(e); }
                    finally { holder?.Dispose(); }
                    Console.WriteLine("INFO  Migration EM : File.Replace sur un fichier " + what + " → " + answer);
                    foreach (var f in Directory.GetFiles(dir)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
                }
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
