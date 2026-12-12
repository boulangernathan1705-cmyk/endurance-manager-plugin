// La migration unique des anciens noms vers ceux d'Endurance Manager (src/commands/Migration/, docs/identite-em.md),
// sur des copies de configurations dans un dossier temporaire : installation neuve, PUBLIC 0.4.7 (anciens noms seuls),
// DEV 0.4.9/0.4.10 (mélange), déjà migrée, conflits, échec d'écriture, interruption, retour arrière, Stream Deck.
// Les anciens noms des fixtures viennent de LegacyNames : ce sont des données de migration, pas du code actif.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using EnduranceManager.Commands;
using EnduranceManager.Commands.Migration;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub.Replay
{
    static partial class MigrationChecks
    {
        static bool ok = true;

        static void Is(bool condition, string what)
        {
            ok &= condition;
            Console.WriteLine((condition ? "OK    " : "ÉCHEC ") + "Migration EM : " + what);
        }

        static string Old(string id) => LegacyNames.RolePrefix + Catalog.Find(id).RoleSuffix;

        static string New(string id) => Identity.RolePrefix + Catalog.Find(id).RoleSuffix;

        sealed class Setup
        {
            public string Root, SimHub, Common, Deck, Backup, Mapper, LegacySettings, Settings, Page, Other, Broken, Dash;

            public MigrationOptions Options(Action<string> beforeWrite = null) => new MigrationOptions
            {
                SimHub = SimHub, StreamDeck = Deck, BackupRoot = Backup, Version = "test", BeforeWrite = beforeWrite ?? (_ => { }),
            };

            public Dictionary<string, string> Snapshot() => new[] { SimHub, Deck }
                .SelectMany(d => Directory.Exists(d) ? Directory.GetFiles(d, "*", SearchOption.AllDirectories) : new string[0])
                .ToDictionary(p => p, p => Migrator.Hash(File.ReadAllBytes(p)));
        }

        static void Write(string path, JToken json, bool indented = true)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, json.ToString(indented ? Newtonsoft.Json.Formatting.Indented : Newtonsoft.Json.Formatting.None), new UTF8Encoding(false));
        }

        static JToken Read(string path) => JToken.Parse(File.ReadAllText(path));

        // A pilot's PC as PUBLIC 0.4.7 leaves it (former names everywhere), or as DEV 0.4.10 does (mixed: some roles
        // already « EM - », the same role listed under both names).
        static Setup Make(bool legacy = true, bool mixed = false, bool collision = false, bool bothSettings = false)
        {
            string root = Path.Combine(Path.GetTempPath(), "em-migration-" + Guid.NewGuid().ToString("N"));
            var s = new Setup { Root = root, SimHub = Path.Combine(root, "SimHub"), Deck = Path.Combine(root, "Elgato", "StreamDeck"), Backup = Path.Combine(root, "Migration") };
            s.Common = Path.Combine(s.SimHub, "PluginsData", "Common");
            s.Mapper = Path.Combine(s.Common, ControlMapperFile.FileName);
            s.LegacySettings = Path.Combine(s.Common, LegacyNames.SettingsFile);
            s.Settings = Path.Combine(s.Common, Identity.SettingsFile);
            s.Page = Path.Combine(s.Deck, "ProfilesV2", "A1.sdProfile", "Profiles", "P1", "manifest.json");
            s.Other = Path.Combine(s.Common, "AutreOutil.Reglages.json");
            s.Broken = Path.Combine(s.Common, "Cassé.json");
            s.Dash = Path.Combine(s.SimHub, "DashTemplates", "Mon dash", "Mon dash.djson");
            Directory.CreateDirectory(s.Common);
            File.WriteAllText(Path.Combine(s.SimHub, "SimHubWPF.exe"), "");
            File.WriteAllText(s.Broken, "{ pas du json");
            if (!legacy && !mixed)
            {
                Write(s.Mapper, new JObject { ["OutputMode"] = 2, ["ControllerMappings"] = new JArray(), ["OutputMapping"] = new JObject { ["ControllerMapping"] = new JObject { ["Buttons"] = new JArray(), ["VirtualButtons"] = new JArray(new JObject { ["TargetRole"] = "EM - Profil 1" }) } } });
                return s;
            }
            string tc = mixed ? New("Key.TC.Next") : Old("Key.TC.Next");
            var outputs = new JArray(
                new JObject { ["ButtonId"] = 10, ["TargetRole"] = tc },
                new JObject { ["ButtonId"] = 11, ["TargetRole"] = Old("Key.Headlights") },
                new JObject { ["ButtonId"] = 12, ["TargetRole"] = "Rôle d'un autre outil" });
            if (collision) outputs.Add(new JObject { ["ButtonId"] = 13, ["TargetRole"] = New("Key.Headlights") });
            var virtuals = new JArray(
                new JObject { ["TargetRole"] = tc },
                new JObject { ["TargetRole"] = Old("Key.Headlights") },
                new JObject { ["TargetRole"] = LegacyNames.RolePrefix + Identity.SuspendSuffix },
                new JObject { ["TargetRole"] = LegacyNames.RolePrefix + Catalog.LegacyRoleSuffix("Refuel.Plus1") },
                new JObject { ["TargetRole"] = "EM - Black box - Monter" },
                new JObject { ["TargetRole"] = LegacyNames.RolePrefix + "Mon rôle perso" });
            if (mixed) virtuals.Add(new JObject { ["TargetRole"] = Old("Key.TC.Next") });
            Write(s.Mapper, new JObject
            {
                ["OutputMode"] = 2,
                ["ControllerMappings"] = new JArray(new JObject
                {
                    ["ControllerDescription"] = new JObject { ["DisplayName"] = "Volant" },
                    ["ControllerMapping"] = new JObject
                    {
                        ["Buttons"] = new JArray(
                            new JObject { ["ButtonId"] = 3, ["TargetRole"] = tc },
                            new JObject { ["ButtonId"] = 4, ["TargetRole"] = "EM - Profil 1" },
                            new JObject { ["ButtonId"] = 5, ["TargetRole"] = LegacyNames.RolePrefix + "Mon rôle perso" },
                            new JObject { ["ButtonId"] = 6, ["TargetRole"] = Old("Refuel.Next") }),
                        ["AxisToButtons"] = new JArray(),
                        ["POVDirections"] = new JArray(new JObject { ["Direction"] = 1, ["TargetRole"] = Old("Refuel.Previous") }),
                    },
                }),
                ["OutputMapping"] = new JObject { ["ControllerMapping"] = new JObject { ["Buttons"] = outputs, ["VirtualButtons"] = virtuals } },
                ["VJoyMapping"] = new JObject { ["TargetVJoyId"] = 1, ["ConfiguredButtons"] = 128 },
            });
            var engineSettings = new JObject
            {
                ["Shortcuts"] = new JArray(Enumerable.Range(0, 16).Select(_ => new JObject { ["Row"] = null, ["Text"] = null, ["Type"] = null })),
                ["VisibleCommands"] = new JArray("Key.TC.Next", "Key.Headlights", "Refuel.Next"),
                ["Prepared"] = new JArray(new JObject { ["Control"] = "Traction Control Up", ["Role"] = tc, ["Device"] = "vJoy", ["LmuId"] = 1, ["Button"] = 10, ["Bridge"] = true, ["Utc"] = "2026-11-23T10:00:00Z" }),
                ["ValidatedLmuVersion"] = "1.2",
                ["CatalogVersion"] = 5,
                ["Reused"] = new JObject { [Old("Key.Headlights")] = "Mes phares" },
            };
            Write(s.LegacySettings, engineSettings);
            if (bothSettings) Write(s.Settings, engineSettings);
            // A Stream Deck page as the profile Racing makes it (compact JSON, like Stream Deck writes it).
            Write(s.Page, new JObject
            {
                ["Controllers"] = new JArray(new JObject
                {
                    ["Actions"] = new JObject
                    {
                        ["0,0"] = new JObject
                        {
                            ["Name"] = "demande-stand",
                            ["Settings"] = new JObject
                            {
                                ["StreamDeckButtonSetting"] = new JObject
                                {
                                    ["States"] = new JArray(new JObject
                                    {
                                        ["OnPress"] = new JObject { ["ActionMode"] = 3, ["ControlMapperRoleName"] = Old("Key.PitRequest") },
                                        ["RichLabel"] = new JArray(new JObject { ["Formula"] = new JObject { ["Expression"] = "isnull([" + LegacyNames.PropertyPrefix + "Pit.VE.Percent],-1)" } }),
                                    }),
                                },
                            },
                        },
                        ["1,0"] = new JObject { ["Name"] = "perso", ["Settings"] = new JObject { ["rolename"] = Old("Refuel.Plus10"), ["title"] = "Mon bouton" } },
                    },
                }),
                ["Name"] = "Stand",
            }, indented: false);
            Write(s.Other, new JObject
            {
                ["event"] = "ControlMapperPlugin." + Old("Key.Headlights"),
                ["formula"] = "[InputStatus.ControlMapperPlugin." + Old("Refuel.Plus10") + "] and [" + LegacyNames.PropertyPrefix + "Last.Ok] = 1",
                ["label"] = LegacyNames.RolePrefix + "texte du pilote",
                ["number"] = 18.25m,
            });
            Write(s.Dash, new JObject { ["Screens"] = new JArray(new JObject { ["Text"] = new JObject { ["Expression"] = "[" + LegacyNames.PropertyPrefix + "Pit.Tyres.Name]" } }) });
            return s;
        }

        public static bool Run()
        {
            ok = true;
            Names();
            Rewriter();
            Fresh();
            Public047();
            DevMixed();
            Dev049SettingsOnly();
            Conflicts();
            WriteFailure();
            Interruption();
            StreamDeckProfile();
            RollbackSafety();
            InterruptedRollback();
            ConcurrencyAndCodes();
            Robustness();
            return ok;
        }

        // The map: complete, one to one, never on the plugin's other roles.
        static void Names()
        {
            int expected = Catalog.All.Select(f => f.RoleSuffix).Concat(Catalog.LegacyCommands.Select(Catalog.LegacyRoleSuffix)).Distinct().Count() + 2;
            Is(RoleMap.OldToNew.Count == expected && RoleMap.OldToNew.Values.Distinct().Count() == expected, "carte complète et un pour un (" + expected + " rôles)");
            Is(RoleMap.OldToNew.All(p => p.Key.StartsWith(LegacyNames.RolePrefix) && p.Value == Identity.RolePrefix + p.Key.Substring(LegacyNames.RolePrefix.Length)), "même famille et même libellé, seul le préfixe change");
            var others = new[] { "EM - Profil 1", "EM - Profil 2", "EM - Profil 3", "EM - Black box - Monter", "EM - Black box - Page suivante", "EM - Mur pilote - Ouvrir/Fermer" };
            Is(others.All(r => !RoleMap.IsNew(r) && !RoleMap.IsEngineRole(r)), "rôles des profils, de la black box et du mur jamais pris pour ceux du moteur");
            Identity.Legacy = true;
            bool legacy = Catalog.Find("Key.TC.Next").Role == Old("Key.TC.Next") && Identity.Suspend == LegacyNames.RolePrefix + Identity.SuspendSuffix;
            Identity.Legacy = false;
            Is(legacy && Catalog.Find("Key.TC.Next").Role == New("Key.TC.Next") && Catalog.LegacyRole("Refuel.Plus1").StartsWith(Identity.RolePrefix), "mode transitoire : anciens noms ; sinon noms EM");
        }

        static void Rewriter()
        {
            string plus10 = "[InputStatus.ControlMapperPlugin." + Old("Refuel.Plus10") + "]";
            Is(ConfigRewriter.Text(plus10) == "[InputStatus.ControlMapperPlugin." + New("Refuel.Plus10") + "]", "formule : +10 n'est pas lu comme +1");
            Is(ConfigRewriter.Text("Mon" + LegacyNames.PropertyPrefix + "X") == "Mon" + LegacyNames.PropertyPrefix + "X" && ConfigRewriter.Text("[" + LegacyNames.PropertyPrefix + "Deck.Ratio]") == "[" + Identity.PropertyPrefix + "Deck.Ratio]", "propriétés : seul le nom exact du moteur change");
            Is(ConfigRewriter.Text(LegacyNames.RolePrefix + "Mon rôle perso") == LegacyNames.RolePrefix + "Mon rôle perso", "rôle d'un pilote commençant pareil : laissé tel quel");
        }

        static void Fresh()
        {
            var s = Make(legacy: false);
            try
            {
                Is(IdentityState.Detect(s.Common).Kind == IdentityKind.Fresh, "installation neuve détectée");
                var before = s.Snapshot();
                var r = Migrator.Apply(s.Options());
                var after = s.Snapshot();
                Is(r.Result == "rien à faire" && File.Exists(Path.Combine(s.Common, Identity.MarkerFile)) && before.All(p => after[p.Key] == p.Value), "installation neuve : aucune migration, seulement le repère");
                Is(IdentityState.Detect(s.Common).Kind == IdentityKind.Migrated, "installation neuve : noms EM ensuite");
            }
            finally { Directory.Delete(s.Root, true); }
        }

        static void Public047()
        {
            var s = Make();
            try
            {
                var state = IdentityState.Detect(s.Common);
                Is(state.Kind == IdentityKind.Legacy && state.UseLegacyNames && !state.EngineBlocked, "PUBLIC 0.4.7 : anciens noms, moteur en mode transitoire");
                // Once the transitional mode is retired: a pilot back after a long absence (still 0.4.7 names) is paused,
                // told why, and migrated exactly the same way. Checked on a copy, the real run below keeps the mode.
                IdentityState.LegacyModeShipped = false;
                try
                {
                    var later = IdentityState.Detect(s.Common);
                    Is(later.Kind == IdentityKind.Legacy && !later.UseLegacyNames && later.EngineBlocked && later.NeedsMigration && IdentityState.Text(IdentityKind.Legacy).Contains("pause"),
                        "sans mode transitoire : retour après longue absence = commandes en pause, migration proposée");
                    var copy = Make();
                    try { Is(Migrator.Apply(copy.Options()).Result == "migrée" && IdentityState.Detect(copy.Common).Kind == IdentityKind.Migrated, "sans mode transitoire : la même migration remet tout en route"); }
                    finally { Directory.Delete(copy.Root, true); }
                }
                finally { IdentityState.LegacyModeShipped = true; }
                var mapperBefore = Read(s.Mapper);
                var settingsBefore = File.ReadAllBytes(s.LegacySettings);
                var broken = File.ReadAllBytes(s.Broken);
                var r = Migrator.Apply(s.Options());
                var mapper = Read(s.Mapper);
                var ids = (Func<JToken, string>)(m => string.Join(",", ((JContainer)m).Descendants().OfType<JProperty>().Where(p => p.Name == "ButtonId").Select(p => p.Value.ToString())));
                Is(r.Result == "migrée" && ids(mapperBefore) == ids(mapper), "associations physiques et de sortie : mêmes boutons, mêmes numéros");
                var roles = ControlMapperFile.Roles(mapper).ToList();
                Is(roles.Contains(New("Key.TC.Next")) && roles.Contains(Identity.Suspend.Replace(LegacyNames.RolePrefix, Identity.RolePrefix)) && !roles.Any(RoleMap.IsOld), "rôles du moteur renommés, aucun ancien nom restant");
                Is(roles.Contains(LegacyNames.RolePrefix + "Mon rôle perso") && roles.Contains("EM - Profil 1") && roles.Contains("EM - Black box - Monter") && roles.Contains("Rôle d'un autre outil"), "rôles du pilote, des profils, de la black box et d'un autre outil intacts");
                Is((string)mapper["OutputMode"] == "2" && (int)mapper["VJoyMapping"]["TargetVJoyId"] == 1, "mode de sortie et vJoy intacts");
                var settings = Read(s.Settings);
                Is(!File.Exists(s.LegacySettings) && (string)settings["Prepared"][0]["Role"] == New("Key.TC.Next") && (string)settings["Reused"][New("Key.Headlights")] == "Mes phares" && (string)settings["ValidatedLmuVersion"] == "1.2" && settings["Shortcuts"].Count() == 16, "réglages du moteur : nouveau fichier, préparations et réutilisations gardées");
                var page = Read(s.Page);
                Is((string)page.SelectToken("Controllers[0].Actions['0,0'].Settings.StreamDeckButtonSetting.States[0].OnPress.ControlMapperRoleName") == New("Key.PitRequest")
                    && (string)page.SelectToken("Controllers[0].Actions['0,0'].Settings.StreamDeckButtonSetting.States[0].RichLabel[0].Formula.Expression") == "isnull([" + Identity.PropertyPrefix + "Pit.VE.Percent],-1)"
                    && (string)page.SelectToken("Controllers[0].Actions['1,0'].Settings.rolename") == New("Refuel.Plus10") && (string)page.SelectToken("Controllers[0].Actions['1,0'].Settings.title") == "Mon bouton"
                    && !File.ReadAllText(s.Page).Contains("\n"), "Stream Deck : rôles et formules renommés, titres du pilote et format gardés");
                var other = Read(s.Other);
                Is((string)other["event"] == "ControlMapperPlugin." + New("Key.Headlights") && ((string)other["formula"]).Contains(New("Refuel.Plus10") + "]") && ((string)other["formula"]).Contains(Identity.PropertyPrefix + "Last.Ok") && (string)other["label"] == LegacyNames.RolePrefix + "texte du pilote" && (decimal)other["number"] == 18.25m, "autre outil SimHub : références exactes renommées, texte et nombres intacts");
                Is(r.Unknown.Any(u => u.Contains("texte du pilote")), "texte du pilote signalé, non modifié");
                Is(((string)Read(s.Dash).SelectToken("Screens[0].Text.Expression")) == "[" + Identity.PropertyPrefix + "Pit.Tyres.Name]", "dash : propriété renommée");
                Is(File.ReadAllBytes(s.Broken).SequenceEqual(broken), "JSON illisible d'un autre outil : ignoré, intact");
                var journal = JObject.Parse(File.ReadAllText(Path.Combine(r.BackupDir, "journal.json")));
                Is((string)journal["state"] == "terminée" && !File.Exists(s.Options().PendingFile), "journal terminé, rien en cours");
                var backupSettings = journal["files"].First(f => (string)f["Kind"] == "move");
                Is(File.ReadAllBytes(Path.Combine(r.BackupDir, (string)backupSettings["Backup"])).SequenceEqual(settingsBefore), "sauvegarde intégrale et identique à l'octet");
                Is(IdentityState.Detect(s.Common).Kind == IdentityKind.Migrated, "configuration migrée détectée");

                var snap = s.Snapshot();
                var again = Migrator.Apply(s.Options());
                Is(again.Result == "rien à faire" && s.Snapshot().All(p => snap.TryGetValue(p.Key, out var h) && h == p.Value), "deuxième exécution : aucune modification");

                Migrator.Rollback(s.Options(), r.BackupDir, force: false);
                Is(File.ReadAllBytes(s.LegacySettings).SequenceEqual(settingsBefore) && !File.Exists(s.Settings) && JToken.DeepEquals(Read(s.Mapper), mapperBefore) && IdentityState.Detect(s.Common).Kind == IdentityKind.Legacy, "retour arrière : fichiers d'avant remis, retour possible en 0.4.x");
                var redo = Migrator.Apply(s.Options());
                Is(redo.Result == "migrée" && IdentityState.Detect(s.Common).Kind == IdentityKind.Migrated, "nouvelle migration après retour arrière");
                // A change made after the migration is never lost by a rollback without « force ».
                File.AppendAllText(s.Other, " ");
                bool refused = false;
                try { Migrator.Rollback(s.Options(), redo.BackupDir, force: false); } catch (MigrationBlocked) { refused = true; }
                Is(refused && File.Exists(s.Settings), "retour arrière refusé si un fichier a changé depuis");
            }
            finally { Directory.Delete(s.Root, true); }
        }

        static void DevMixed()
        {
            var s = Make(mixed: true);
            try
            {
                var state = IdentityState.Detect(s.Common);
                Is(state.Kind == IdentityKind.Mixed && state.EngineBlocked && !state.UseLegacyNames, "DEV 0.4.10 (mélange) : moteur en attente de la migration");
                var r = Migrator.Apply(s.Options());
                var mapper = Read(s.Mapper);
                var virtuals = mapper.SelectToken("OutputMapping.ControllerMapping.VirtualButtons").Select(v => (string)v["TargetRole"]).ToList();
                Is(r.Result == "migrée" && virtuals.Count(v => v == New("Key.TC.Next")) == 1 && r.DuplicateRolesRemoved == 1, "rôle listé sous les deux noms : un seul gardé");
                Is((int)mapper.SelectToken("OutputMapping.ControllerMapping.Buttons[0].ButtonId") == 10 && (string)mapper.SelectToken("OutputMapping.ControllerMapping.Buttons[0].TargetRole") == New("Key.TC.Next"), "bouton de sortie gardé avec son numéro");
            }
            finally { Directory.Delete(s.Root, true); }
        }

        // DEV 0.4.9: Control Mapper already renamed in place, the engine's settings still under the former file.
        static void Dev049SettingsOnly()
        {
            var s = Make(mixed: true);
            try
            {
                var m = (JObject)Read(s.Mapper);
                foreach (var p in ((JContainer)m).Descendants().OfType<JProperty>().Where(p => p.Name == "TargetRole").ToList())
                    p.Value = RoleMap.ToNew((string)p.Value);
                foreach (var v in m.SelectToken("OutputMapping.ControllerMapping.VirtualButtons").Where(v => (string)v["TargetRole"] == New("Key.TC.Next")).Skip(1).ToList()) v.Remove();
                Write(s.Mapper, m);
                Is(IdentityState.Detect(s.Common).Kind == IdentityKind.Mixed, "DEV 0.4.9 : rôles déjà EM, réglages encore anciens = à finir");
                var r = Migrator.Apply(s.Options());
                Is(r.Result == "migrée" && File.Exists(s.Settings) && !File.Exists(s.LegacySettings) && IdentityState.Detect(s.Common).Kind == IdentityKind.Migrated, "DEV 0.4.9 : migration terminée");
            }
            finally { Directory.Delete(s.Root, true); }
        }

        static void Conflicts()
        {
            foreach (var (s, what) in new[] { (Make(collision: true), "deux boutons de sortie pour un même rôle"), (Make(bothSettings: true), "deux fichiers de réglages du moteur") })
            {
                try
                {
                    var snap = s.Snapshot();
                    bool blocked = false;
                    try { Migrator.Apply(s.Options()); } catch (MigrationBlocked) { blocked = true; }
                    Is(blocked && s.Snapshot().All(p => snap.TryGetValue(p.Key, out var h) && h == p.Value) && !Directory.EnumerateFiles(s.Backup, "journal.json", SearchOption.AllDirectories).Any(), "conflit (" + what + ") : bloquée avant toute écriture");
                }
                finally { Directory.Delete(s.Root, true); }
            }
        }

        static void WriteFailure()
        {
            var s = Make();
            try
            {
                var snap = s.Snapshot();
                int writes = 0;
                bool failed = false;
                try { Migrator.Apply(s.Options(path => { if (++writes == 4) throw new IOException("Disque plein (simulé)"); })); }
                catch (MigrationException) { failed = true; }
                var now = s.Snapshot();
                Is(failed && snap.All(p => now.TryGetValue(p.Key, out var h) && h == p.Value) && now.Keys.All(snap.ContainsKey), "échec d'écriture au milieu : tout restauré à l'octet, aucun fichier en plus");
                Is(!File.Exists(s.Options().PendingFile) && IdentityState.Detect(s.Common).Kind == IdentityKind.Legacy, "après échec : configuration d'avant, migration possible plus tard");
                int markerWrites = 0;
                failed = false;
                try { Migrator.Apply(s.Options(path => { if (path.EndsWith(Identity.MarkerFile)) { markerWrites++; throw new IOException("Coupure au repère (simulée)"); } })); }
                catch (MigrationException) { failed = true; }
                Is(failed && markerWrites == 1 && s.Snapshot().All(p => snap.TryGetValue(p.Key, out var h) && h == p.Value), "échec à la dernière étape : tout restauré, pas de repère");
            }
            finally { Directory.Delete(s.Root, true); }
        }

        // A migration cut by a power failure: some files written, the journal still pending.
        static void Interruption()
        {
            var s = Make();
            try
            {
                var original = s.Snapshot();
                var pageBytes = File.ReadAllBytes(s.Page);
                var r = Migrator.Apply(s.Options());
                File.WriteAllBytes(s.Page, pageBytes);
                File.Delete(Path.Combine(s.Common, Identity.MarkerFile));
                File.WriteAllText(s.Options().PendingFile, new JObject { ["backup"] = r.BackupDir }.ToString());
                Is(IdentityState.Detect(s.Common, s.Options().PendingFile).Kind == IdentityKind.Interrupted && IdentityState.Detect(s.Common, s.Options().PendingFile).EngineBlocked, "interruption détectée : moteur en attente");
                var redo = Migrator.Apply(s.Options());
                Is(redo.Result == "migrée" && IdentityState.Detect(s.Common, s.Options().PendingFile).Kind == IdentityKind.Migrated && (string)Read(s.Page).SelectToken("Controllers[0].Actions['1,0'].Settings.rolename") == New("Refuel.Plus10"), "reprise : restauration puis migration complète");
                Migrator.Rollback(s.Options(), redo.BackupDir, force: false);
                var now = s.Snapshot();
                Is(original.All(p => now.TryGetValue(p.Key, out var h) && h == p.Value), "après reprise et retour arrière : configuration d'origine à l'octet");
            }
            finally { Directory.Delete(s.Root, true); }
        }

        static bool Same(Dictionary<string, string> a, Dictionary<string, string> b) => a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var h) && h == p.Value);

        static Dictionary<string, string> UserFiles(Setup s) => s.Snapshot();

        // Rollback: only a finished migration, never over a later change, the marker as before, and Latest skips the rest.
        static void RollbackSafety()
        {
            var s = Make(mixed: true);
            try
            {
                // A « fresh » marker written by the engine before the DEV names: kept and put back by a rollback.
                File.WriteAllText(Path.Combine(s.Common, Identity.MarkerFile), "{\"state\":\"fresh\"}");
                var before = UserFiles(s);
                var r = Migrator.Apply(s.Options());
                Is(Migrator.Latest(s.Backup) == r.BackupDir, "dernière sauvegarde = migration terminée");

                File.WriteAllText(s.LegacySettings, "{}");
                bool blocked = false;
                try { Migrator.Rollback(s.Options(), r.BackupDir, force: false); } catch (MigrationBlocked) { blocked = true; }
                Is(blocked && File.Exists(s.Settings), "retour refusé : ancien fichier recréé depuis la migration");
                File.Delete(s.LegacySettings);

                File.Delete(s.Other);
                blocked = false;
                try { Migrator.Rollback(s.Options(), r.BackupDir, force: false); } catch (MigrationBlocked) { blocked = true; }
                Is(blocked, "retour refusé : fichier migré supprimé depuis");
                Migrator.Rollback(s.Options(), r.BackupDir, force: true);
                var now = UserFiles(s);
                Is(Same(before, now), "retour forcé : tout comme avant la migration, repère d'origine compris");
                Is(Migrator.Latest(s.Backup) == null, "après retour : plus aucune migration à annuler");
                blocked = false;
                try { Migrator.Rollback(s.Options(), r.BackupDir, force: true); } catch (MigrationBlocked) { blocked = true; }
                Is(blocked, "même forcé : pas de second retour sur une sauvegarde déjà remise");
                Is(Directory.GetDirectories(r.BackupDir, "avant-retour-*").Any(d => File.Exists(Path.Combine(d, "etat.json"))), "version d'avant le retour gardée avec ses empreintes");

                var r2 = Migrator.Apply(s.Options());
                File.AppendAllText(s.Other, " ");
                var r3 = Migrator.Apply(s.Options());
                blocked = false;
                try { Migrator.Rollback(s.Options(), r2.BackupDir, force: false); } catch (MigrationBlocked) { blocked = true; }
                Is(r3.Result == "rien à faire" && blocked, "retour refusé sur une migration plus ancienne qu'une autre");
            }
            finally { Directory.Delete(s.Root, true); }
        }

        // A rollback that fails, or is cut by a power failure: the files just before the rollback come back.
        static void InterruptedRollback()
        {
            var s = Make();
            try
            {
                var r = Migrator.Apply(s.Options());
                var migrated = UserFiles(s);
                int writes = 0;
                bool cancelled = false;
                try { Migrator.Rollback(s.Options(path => { if (++writes == 3) throw new IOException("Disque plein (simulé)"); }), r.BackupDir, force: false); }
                catch (MigrationCancelled) { cancelled = true; }
                Is(cancelled && Same(migrated, UserFiles(s)) && !File.Exists(s.Options().PendingFile), "retour en échec : configuration migrée remise à l'octet");

                // Power cut in the middle of a rollback: the state at that moment, pending journal included, kept as is.
                writes = 0;
                Dictionary<string, byte[]> cut = null;
                string pending = s.Options().PendingFile;
                try
                {
                    Migrator.Rollback(s.Options(path =>
                    {
                        if (++writes != 3) return;
                        cut = new[] { s.SimHub, s.Deck }.SelectMany(d => Directory.GetFiles(d, "*", SearchOption.AllDirectories)).ToDictionary(p => p, File.ReadAllBytes);
                        cut[pending] = File.ReadAllBytes(pending);
                        throw new IOException("Coupure (simulée)");
                    }), r.BackupDir, force: false);
                }
                catch (MigrationCancelled) { }
                foreach (var f in new[] { s.SimHub, s.Deck }.SelectMany(d => Directory.GetFiles(d, "*", SearchOption.AllDirectories))) File.Delete(f);
                foreach (var p in cut) { Directory.CreateDirectory(Path.GetDirectoryName(p.Key)); File.WriteAllBytes(p.Key, p.Value); }
                Is(IdentityState.Detect(s.Common, pending).Kind == IdentityKind.Interrupted, "retour coupé : détecté, moteur en attente");
                var again = Migrator.Apply(s.Options());
                Is(again.Result == "rien à faire" && Same(migrated, UserFiles(s)) && !File.Exists(pending), "reprise d'un retour coupé : configuration migrée remise, rien d'autre");
                Migrator.Rollback(s.Options(), r.BackupDir, force: false);
                Is(IdentityState.Detect(s.Common, pending).Kind == IdentityKind.Legacy, "retour refait ensuite : anciens noms");
            }
            finally { Directory.Delete(s.Root, true); }
        }

        static void ConcurrencyAndCodes()
        {
            var s = Make();
            try
            {
                var before = UserFiles(s);
                bool blocked = false;
                Directory.CreateDirectory(s.Backup);
                using (new FileStream(Path.Combine(s.Backup, "verrou"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                    try { Migrator.Apply(s.Options()); } catch (MigrationBlocked) { blocked = true; }
                Is(blocked && Same(before, UserFiles(s)), "deux migrations à la fois : la seconde est bloquée, rien modifié");

                var o = s.Options();
                o.Guard = _ => throw new MigrationException("SimHub est ouvert (simulé)");
                blocked = false;
                try { Migrator.Apply(o); } catch (MigrationBlocked) { blocked = true; }
                Is(blocked && Same(before, UserFiles(s)) && !Directory.EnumerateFiles(s.Backup, "journal.json", SearchOption.AllDirectories).Any(), "SimHub ouvert avant de commencer : bloquée, aucune sauvegarde laissée");

                int calls = 0;
                o.Guard = _ => { if (++calls == 4) throw new MigrationException("SimHub a démarré (simulé)"); };
                bool uncertain = false;
                try { Migrator.Apply(o); } catch (MigrationUncertain) { uncertain = true; }
                Is(uncertain && Same(before, UserFiles(s)), "SimHub démarré pendant les écritures : fichiers remis, état signalé incertain");

                // Restore impossible (backup damaged during the writes): code 3, the pending journal kept, the engine waits.
                int writes = 0;
                bool failure = false;
                try
                {
                    Migrator.Apply(s.Options(path =>
                    {
                        if (++writes != 3) return;
                        var copy = Directory.GetFiles(Directory.GetDirectories(s.Backup).OrderBy(d => d).Last(), "0000-*").First();
                        File.WriteAllText(copy, "abîmé");
                        throw new IOException("Disque plein (simulé)");
                    }));
                }
                catch (RecoveryFailure) { failure = true; }
                Is(failure && File.Exists(s.Options().PendingFile) && IdentityState.Detect(s.Common, s.Options().PendingFile).EngineBlocked, "restauration impossible : journal gardé, moteur en attente, jamais « annulée »");
            }
            finally { Directory.Delete(s.Root, true); }

            var t = Make();
            try
            {
                string[] Args(string verb) => new[] { verb, "simhub=" + t.SimHub, "deck=" + t.Deck, "backup-root=" + t.Backup, "no-guard" };
                var codes = new[] { Migrator.Cli(Args("apply")), Migrator.Cli(Args("apply")), Migrator.Cli(Args("rollback")), Migrator.Cli(Args("rollback")), Migrator.Cli(new[] { "inconnu", "simhub=" + t.SimHub }) };
                Is(codes.SequenceEqual(new[] { 0, 0, 0, 1, 1 }), "codes de sortie : migrée 0, rien à faire 0, retour 0, rien à annuler 1, commande inconnue 1 (" + string.Join(",", codes) + ")");
            }
            finally { Directory.Delete(t.Root, true); }
        }

        // The profile Racing of the repository: only Endurance Manager's names, every role one the engine or the plugin has.
        static void StreamDeckProfile()
        {
            string path = Path.Combine(Root(), "streamdeck", "Endurance Manager Racing.streamDeckProfile");
            if (!File.Exists(path)) { Is(false, "profil Racing introuvable : " + path); return; }
            var roles = new List<string>();
            var expressions = new List<string>();
            bool former = false;
            using (var zip = ZipFile.OpenRead(path))
                foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith("manifest.json")))
                {
                    string text;
                    using (var reader = new StreamReader(entry.Open())) text = reader.ReadToEnd();
                    former |= text.Contains(LegacyNames.RolePrefix) || text.Contains(LegacyNames.PropertyPrefix);
                    foreach (var p in ((JContainer)JToken.Parse(text)).Descendants().OfType<JProperty>())
                    {
                        if ((p.Name == "ControlMapperRoleName" || p.Name == "rolename") && p.Value.Type == JTokenType.String && (string)p.Value != "") roles.Add((string)p.Value);
                        if (p.Name == "Expression" && p.Value.Type == JTokenType.String) expressions.Add((string)p.Value);
                    }
                }
            bool known(string r) => RoleMap.IsNew(r) || r.StartsWith("EM - Profil ") || r.StartsWith("EM - Black box - ");
            Is(!former && roles.Count > 20 && roles.All(known), "profil Racing : " + roles.Distinct().Count() + " rôles, tous connus du moteur ou du plugin, aucun ancien nom" + (roles.All(known) ? "" : " (inconnus : " + string.Join(", ", roles.Where(r => !known(r)).Distinct()) + ")"));
            Is(expressions.Any(e => e.Contains(Identity.PropertyPrefix)) && expressions.All(e => !e.Contains(LegacyNames.PropertyPrefix)), "profil Racing : formules sur les propriétés EnduranceManagerCommandsPlugin");
        }

        static string Root()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "streamdeck"))) dir = dir.Parent;
            return dir?.FullName ?? ".";
        }
    }
}
