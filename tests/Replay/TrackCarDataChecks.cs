// Fiches circuit et voiture (TrackCarData.cs, LovelyData.cs) : le format de Lovely lu en types neutres, fiches absentes
// ou incomplètes sans erreur.
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
namespace EnduranceManager.SimHub.Replay
{
    static class TrackCarDataChecks
    {
        public static bool Run()
        {
            bool ok = true;
            void Is(bool c, string what) { if (!c) { ok = false; Console.WriteLine("      écart : " + what); } }
            var track = LovelyData.ReadTrack(JObject.Parse(@"{""name"":""Imola"",
                ""turn"":[{""number"":""1"",""name"":""Tamburello"",""start"":0.05,""end"":0.09},{""number"":""2""},{""number"":""19"",""start"":0.98,""end"":0.02}],
                ""straight"":[{""name"":""Rettifilo"",""start"":0.9,""end"":0.98}],
                ""time"":[{""hyper"":[{""name"":""dt"",""time"":21.5},{""name"":""sng10"",""time"":31.5},{""name"":""pit"",""time"":24}],""gt3"":[{""name"":""dt"",""time"":20}]}]}"));
            Is(track.Name == "Imola" && track.Corners == 3 && track.Turns.Count == 2 && track.Straights.Count == 1, "circuit : nom, virages comptés, parties sans position écartées");
            Is(track.Turns[0].Contains(0.07) && !track.Turns[0].Contains(0.1) && track.Turns[1].Contains(0.99) && track.Turns[1].Contains(0.01), "circuit : part du tour, y compris à cheval sur la ligne");
            Is(track.Times["hyper"].DriveThrough == 21.5 && track.Times["hyper"].StopGo == 31.5 && track.Times["hyper"].PitStop == 24 && track.Times["gt3"].StopGo == null, "circuit : temps par catégorie, absent = vide");
            var car = LovelyData.ReadCar(JObject.Parse(@"{""ledRpm"":[{""1"":[7000,7600,8100,0],""N"":[0,0]}]}"));
            Is(car.Redline["1"] == 8100 && !car.Redline.ContainsKey("N"), "voiture : dernier palier du rapport, rapport sans palier ignoré");
            Is(LovelyData.ReadTrack(null) == null && LovelyData.ReadCar(null) == null && LovelyData.ReadTrack(new JObject()).Corners == 0 && LovelyData.ReadCar(new JObject()).Redline.Count == 0, "fiche absente ou vide : pas d'erreur");
            Console.WriteLine((ok ? "OK    " : "ÉCHEC ") + "Fiches circuit et voiture : format Lovely lu en types neutres, absences tolérées");
            return ok;
        }
    }
}
