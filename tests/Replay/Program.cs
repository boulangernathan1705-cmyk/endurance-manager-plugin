// Point d'entrée des tests de rejeu :
//   dotnet run -c Release                       tous les tests (séances de fixtures/), résultats dans out/
//   dotnet run -c Release -- rejouer <f.emrec>   rejoue un enregistrement du plugin, chiffres du dash dans out/
//   dotnet run -c Release -- controles           les contrôles seuls, sans rejouer les séances (rapide)
//   dotnet run -c Release -- fabriquer <f.json> <sortie.emrec>   la mémoire de LMU refaite depuis une séance
using System;
using System.IO;
using System.Linq;

namespace EnduranceManager.SimHub.Replay
{
    static class Program
    {
        static int Main(string[] args)
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            string here = AppContext.BaseDirectory;
            string out_ = Path.GetFullPath(Environment.GetEnvironmentVariable("REPLAY_OUT") ?? Path.Combine(here, "out"));
            Directory.CreateDirectory(out_);
            try
            {
                if (args.Length >= 3 && args[0] == "fabriquer")
                {
                    Synth.Write(Fixture.Load(args[1]), args[2]);
                    Console.WriteLine("Écrit : " + args[2]);
                    return 0;
                }
                // The dash « Endurance Manager · Mur » as SimHub's Dash Studio gets it (its items), for the picture (dash-render.mjs).
                if (args.Length >= 2 && args[0] == "dash-mur")
                {
                    File.WriteAllText(args[1], WallDash.Items().ToString(Newtonsoft.Json.Formatting.None));
                    Console.WriteLine("Écrit : " + args[1]);
                    return 0;
                }
                // Our dashes' items (Bandeau, Colonne, Black box) for their pictures in the plugin's screen (tests/apercus-dashs.mjs).
                if (args.Length >= 2 && args[0] == "dashs")
                {
                    Directory.CreateDirectory(args[1]);
                    foreach (var (name, dash, _) in Dashes.All())
                    {
                        var screens = (Newtonsoft.Json.Linq.JArray)Newtonsoft.Json.Linq.JObject.Parse(dash)["Screens"];
                        string file = Path.Combine(args[1], name.Replace("Endurance Manager · ", "") + ".json");
                        File.WriteAllText(file, screens[0]["Items"].ToString(Newtonsoft.Json.Formatting.None));
                        Console.WriteLine("Écrit : " + file);
                    }
                    // Example values: an overlay after a lap in practice, and the game's pit menu on the black box.
                    var view = new PracticeView();
                    view.Lap = new PracticeView.Block { Title = "DERNIER TOUR", Value = "3:31.842", Delta = "+0.412", DeltaColor = Practice.Amber, Target = "vs 3:31.430", Me = "Moi 3:31.2", Team = "Équipe 3:30.9", Best = "Meilleur 3:30.1", Number = 211.8, TargetNumber = 211.4 };
                    view.Energy = new PracticeView.Block { Title = "ÉNERGIE DU TOUR", Value = "8,21 %", Delta = "−0,12", DeltaColor = "#FF3ECF8E", Target = "vs 8,33 % (12 t.)", Me = "Moi 8,30 %", Team = "Équipe 8,26 %", Best = "Meilleur 8,05 %", Number = 8.21, TargetNumber = 8.33 };
                    view.Wear = new PracticeView.Block { Title = "USURE DU TOUR (4 PNEUS)", Value = "1,9 %", Delta = "+0,1", DeltaColor = Practice.Amber, Target = "vs 1,8 %", Me = "Moi 1,8 %", Team = "Équipe 1,9 %", Best = "Meilleur 1,6 %", Number = 1.9, TargetNumber = 1.8 };
                    var values = new Newtonsoft.Json.Linq.JObject { ["Essais.EnPiste"] = true, ["Essais.EnEssais"] = true, ["Essais.EnCourse"] = false, ["Essais.NonCompte"] = false, ["Essais.Couleur"] = view.Color, ["Essais.ToursParRelais"] = 12 };
                    foreach (var (n, block) in new[] { ("Tour", view.Lap), ("Energie", view.Energy), ("Usure", view.Wear) })
                    {
                        string at = "Essais." + n + ".";
                        values[at + "Titre"] = block.Title; values[at + "Valeur"] = block.Value; values[at + "Ecart"] = block.Delta; values[at + "EcartCouleur"] = block.DeltaColor;
                        values[at + "Vise"] = block.Target; values[at + "Moi"] = block.Me; values[at + "MoiCouleur"] = block.MeColor; values[at + "Equipe"] = block.Team;
                        values[at + "Meilleur"] = block.Best; values[at + "MeilleurCouleur"] = Practice.Violet; values[at + "Nombre"] = block.Number; values[at + "ViseNombre"] = block.TargetNumber;
                    }
                    File.WriteAllText(Path.Combine(args[1], "Bandeau.valeurs.json"), values.ToString());
                    File.WriteAllText(Path.Combine(args[1], "Colonne.valeurs.json"), values.ToString());
                    var box = new BlackBox();
                    box.Update(new[] { ("DAMAGE", "Repair All"), ("VIRTUAL ENERGY", "78%"), ("FUEL RATIO", "1.02"), ("TIRES", "Medium"), ("FL TIRE", "No Change"), ("FR TIRE", "No Change"), ("RL TIRE", "New"), ("RR TIRE", "New"), ("REPLACE BRAKES", "No") }
                        .Select((x, k) => new MenuItem { Name = x.Item1, Label = x.Item1, Text = x.Item2, Index = k == 1 ? 3 : 0 }).ToList());
                    var boxValues = new Newtonsoft.Json.Linq.JObject();
                    foreach (var prop in new BlackBoxPages(box).Properties()) { try { var v = prop.get(); boxValues[prop.name] = v == null ? null : Newtonsoft.Json.Linq.JToken.FromObject(v); } catch { } }
                    File.WriteAllText(Path.Combine(args[1], "Black box.valeurs.json"), boxValues.ToString());
                    return 0;
                }
                if (args.Length >= 2 && args[0] == "mur-replay")
                {
                    double start = args.Length > 2 ? double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 0;
                    double seconds = args.Length > 3 ? double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 20;
                    if (double.IsNaN(start) || double.IsInfinity(start) || start < 0 || double.IsNaN(seconds) || seconds < 5 || seconds > 60)
                        throw new ArgumentException("mur-replay <f.emrec|fixture.json> [début >= 0] [durée 5 à 60 s]");
                    bool fixture = Path.GetExtension(args[1]).Equals(".json", StringComparison.OrdinalIgnoreCase);
                    string tape = args[1]; ServiceTimes service = null;
                    if (fixture)
                    {
                        var f = Fixture.Load(tape); service = f.Service?.ToObject<ServiceTimes>();
                        tape = Path.Combine(out_, f.File + ".emrec"); Synth.Write(f, tape);
                    }
                    var run = Replayer.Run(tape, service, out_, wallStart: start, wallSeconds: seconds, wallSource: fixture ? "fixture-reconstituee" : "enregistrement-emrec");
                    foreach (var e in run.Errors.Take(20)) Console.WriteLine(e);
                    Console.WriteLine("Mur visuel : " + Path.Combine(out_, "mur-replay.json"));
                    return run.Errors.Count == 0 ? 0 : 1;
                }
                if (args.Length >= 2 && args[0] == "rejouer")
                {
                    var run = Replayer.Run(args[1], null, out_);
                    Console.WriteLine($"{run.Frames} lectures, {run.Sessions.Count} séance(s), {run.Errors.Count} erreur(s). Chiffres du dash : {run.DashFile}");
                    foreach (var e in run.Errors.Take(20)) Console.WriteLine("  " + e);
                    return run.Errors.Count == 0 ? 0 : 1;
                }
                if (args.Length >= 1 && args[0] == "controles") return Checks.RunAll(new System.Collections.Generic.List<string>(), out_) ? 0 : 1;
                var fixtures = Directory.GetFiles(Path.Combine(here, "fixtures"), "*.json").OrderBy(f => f).ToList();
                return Checks.RunAll(fixtures, out_) ? 0 : 1;
            }
            catch (Exception e)
            {
                Console.WriteLine("ÉCHEC : " + e);
                return 2;
            }
        }
    }
}
