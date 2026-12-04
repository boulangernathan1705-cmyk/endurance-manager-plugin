using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace EnduranceManager.SimHub.Replay
{
    static class DashStartupChecks
    {
        const string Legacy = "Endurance Manager · Mur";
        static string Hash(string s)
        {
            using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(s)));
        }

        public static bool Run()
        {
            int failures = 0;
            void Is(bool ok, string why) { if (!ok) { failures++; Console.WriteLine("ÉCHEC installation : " + why); } }
            string root = Path.Combine(Path.GetTempPath(), "em-dash-check-" + Guid.NewGuid().ToString("N"));
            string home = Path.Combine(root, "home"), templates = Path.Combine(root, "DashTemplates");
            string folder = Path.Combine(templates, Legacy), file = Path.Combine(folder, Legacy + ".djson");
            string ledger = Path.Combine(home, "dashes.json");
            var expected = new[] { "Endurance Manager · Bandeau", "Endurance Manager · Colonne", "Endurance Manager · Black box" };
            try
            {
                Directory.CreateDirectory(home);
                Directory.CreateDirectory(templates);
                foreach (bool svg in new[] { false, true })
                    Is(Dashes.All(svg).Select(x => x.name).SequenceEqual(expected), "seuls les trois dashs actuels, SVG ou non");
                Dashes.InstallCore(home, templates, false);
                Is(!Directory.Exists(folder), "installation neuve sans ancien mur");
                foreach (var name in expected)
                    Is(File.Exists(Path.Combine(templates, name, name + ".djson")), "installation " + name);
                string custom = Path.Combine(templates, expected[0], expected[0] + ".djson");
                File.WriteAllText(custom, "personnalisé");
                Directory.CreateDirectory(folder);
                File.WriteAllText(file, "ancien mur livré");
                File.WriteAllText(file + ".metadata", "metadata");
                var written = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(ledger));
                written[Legacy] = Hash("ancien mur livré");
                File.WriteAllText(ledger, JsonConvert.SerializeObject(written));
                Dashes.InstallCore(home, templates, false);
                Is(!File.Exists(file), "migration du mur identifié");
                Is(Directory.GetFiles(Path.Combine(home, "Dashs-retirés"), Legacy + ".djson", SearchOption.AllDirectories)
                    .Any(p => File.ReadAllText(p) == "ancien mur livré" && File.Exists(p + ".metadata")), "sauvegarde avant retrait");
                Is(File.ReadAllText(custom) == "personnalisé", "autre dash personnalisé intact");
                Is(!JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(ledger)).ContainsKey(Legacy), "registre nettoyé");
                Dashes.InstallCore(home, templates, false);
                Is(!File.Exists(file), "second démarrage sans réinstallation");
                Directory.CreateDirectory(folder);
                File.WriteAllText(file, "mur modifié par pilote");
                Dashes.InstallCore(home, templates, false);
                Is(File.ReadAllText(file) == "mur modifié par pilote", "ancien mur personnalisé non effacé");
                var known = new Dictionary<string, string> { [Legacy] = Hash("mur modifié par pilote") };
                File.WriteAllText(Path.Combine(folder, "note-pilote.txt"), "à garder");
                Is(!Dashes.RetireLegacyWall(templates, home, known) && File.Exists(file), "dossier contenant des fichiers personnels préservé");
                Is(File.ReadAllText(custom) == "personnalisé", "second démarrage ne remplace pas le dash personnalisé");
                File.Delete(Path.Combine(folder, "note-pilote.txt"));
                string rewritten = "{\"Id\":\"0b5c6c9e-4f0a-4d39-9d3e-6a1d2b7c1a05\",\"Metadata\":{\"Title\":\"Endurance Manager · Mur\",\"Author\":\"Endurance Manager\",\"Category\":\"Endurance Manager\"},\"Extra\":true}";
                File.WriteAllText(file, rewritten);
                Is(Dashes.RetireLegacyWall(templates, home, new Dictionary<string, string>()), "ancien modèle identifié malgré re-sérialisation et registre absent");
                Is(Directory.GetFiles(Path.Combine(home, "Dashs-retirés"), Legacy + ".djson", SearchOption.AllDirectories)
                    .Any(p => File.ReadAllText(p) == rewritten), "contenu exact du modèle archivé");
                Is(!Dashes.LegacyWallIdentity(rewritten.Replace("0b5c6c9e-4f0a-4d39-9d3e-6a1d2b7c1a05", Guid.NewGuid().ToString())), "copie avec autre identité préservée");
            }
            catch (Exception e) { Is(false, e.ToString()); }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
            Console.WriteLine(failures == 0 ? "OK    Installation / migration des dashs" : "ÉCHEC Installation : " + failures);
            return failures == 0;
        }
    }
}
