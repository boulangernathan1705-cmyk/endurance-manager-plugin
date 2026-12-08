using System;
using Newtonsoft.Json.Linq;
namespace EnduranceManager.SimHub.Replay
{
    // The EM dash's feed (DashFeed.cs): the category from the car, nothing invented when LMU gives nothing.
    public static class DashFeedChecks
    {
        public static bool Run()
        {
            int failures = 0;
            void Is(bool ok, string why) { if (!ok) { failures++; Console.WriteLine("ÉCHEC dash : " + why); } }
            Sample Car(string cls, int motor) => new Sample { Class = cls, MotorState = motor, Wheels = new Wheel[4], Dents = new int[8], SectorFlags = new int[3], TCMax = 10, TC = 4, Sector = 2, CurSector1 = 31.5, BestSector1 = 31.2, BestSector2 = 70, BestLap = 100, EngineRpm = 8000, Energy = 55, SessionLeft = -1 };
            Is(DashFeed.Family(Car("Hypercar", 2)) == "hyh", "hypercar hybride");
            Is(DashFeed.Family(Car("Hypercar", 0)) == "hy", "hypercar sans hybride");
            Is(DashFeed.Family(Car("LMP2", 0)) == "lmp2" && DashFeed.Family(Car("LMP3", 0)) == "lmp3", "prototypes");
            Is(DashFeed.Family(Car("GTE", 0)) == "gte" && DashFeed.Family(Car("LMGT3", 0)) == "gt3", "GT");
            Is(DashFeed.Family(Car("", 0)) == null, "catégorie inconnue");
            Is(JObject.FromObject(DashFeed.Build(null, null, null))["live"].Value<bool>() == false, "rien sans lecture");
            var j = JObject.FromObject(DashFeed.Build(Car("LMP2", 0), new CourseView(), null));
            Is(j["fam"].ToString() == "lmp2" && j["live"].Value<bool>(), "voiture lue");
            Is(j["pos"].Type == JTokenType.Null && j["fuelAvg"].Type == JTokenType.Null && j["left"].Type == JTokenType.Null, "inconnu = null, jamais 0");
            Is(j["batt"].Type == JTokenType.Null && j["kw"].Type == JTokenType.Null, "pas de batterie sans hybride");
            Is(Math.Abs(j["sec"][0][0].Value<double>() - 31.5) < 1e-9 && Math.Abs(j["sec"][0][1].Value<double>() - 0.3) < 1e-6 && j["sec"][1][0].Type == JTokenType.Null, "secteurs du tour en cours");
            Is(j["set"]["tc"][0].Value<int>() == 4 && j["set"]["abs"].Type == JTokenType.Null, "réglages présents seulement");
            Is(j["rpm"].Value<double>() == 8000 && j["ve"].Value<double>() == 55, "régime et énergie");
            return failures == 0;
        }
    }
}
