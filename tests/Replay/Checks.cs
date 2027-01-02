// Les tests : pour chaque séance de fixtures/, la mémoire de LMU refaite (Synth), rejouée dans le plugin (Replayer),
// puis comparée à ce que le plugin avait vraiment envoyé ce jour-là : mêmes tours, mêmes arrêts, mêmes chiffres.
// Ensuite le mur : les messages du plugin passent par le salon (room-bridge.mjs, le code du site) et arrivent au mur
// dans SimHub (Wall), dont on vérifie les cases.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub.Replay
{
    public static class Checks
    {
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        class Report
        {
            public readonly List<string> Failures = new List<string>();
            public int Passed;
            public void Is(bool ok, string what) { if (ok) Passed++; else Failures.Add(what); }
            public void Near(double? expected, double? actual, double tolerance, string what)
            {
                bool ok = expected.HasValue == actual.HasValue && (!expected.HasValue || Math.Abs(expected.Value - actual.Value) <= tolerance);
                Is(ok, $"{what} : attendu {Show(expected)}, obtenu {Show(actual)}");
            }
            static string Show(double? x) => x.HasValue ? x.Value.ToString("0.###", CultureInfo.InvariantCulture) : "rien";
        }

        static bool ScreenCacheRules()
        {
            long now = 0;
            int reads = 0;
            var cache = new ScreenReadCache<string>(TimeSpan.FromSeconds(30), () => now);
            Func<string> resolve = () => { reads++; return reads == 1 ? null : "192.0.2." + reads; };
            bool ok = cache.Read(resolve) == null && cache.Read(resolve) == null && reads == 1;
            now = 29 * System.Diagnostics.Stopwatch.Frequency;
            ok &= cache.Read(resolve) == null && reads == 1;
            now = 30 * System.Diagnostics.Stopwatch.Frequency;
            ok &= cache.Read(resolve) == "192.0.2.2" && cache.Read(resolve) == "192.0.2.2" && reads == 2;
            cache.Invalidate();
            ok &= cache.Read(resolve) == "192.0.2.3" && reads == 3;
            // Many HTTP requests after an invalidation share a single refreshed value.
            cache.Invalidate();
            var results = new string[16];
            System.Threading.Tasks.Parallel.For(0, results.Length, i => results[i] = cache.Read(resolve));
            ok &= reads == 4 && results.All(x => x == "192.0.2.4");
            // Failed reads are not cached as successful snapshots.
            cache.Invalidate();
            try { cache.Read(() => { throw new InvalidOperationException("test"); }); ok = false; }
            catch (InvalidOperationException) { }
            ok &= cache.Read(resolve) == "192.0.2.5" && reads == 5;
            Console.WriteLine("Cache écran (null, expiration, invalidation, concurrence, erreur) : " + (ok ? "OK" : "ECHEC"));
            return ok;
        }

        static bool WallDataSources()
        {
            bool ok = EnduranceManager.SimHub.Wall.OpponentLevel(null, .76, 80, out var rest) == 76 && rest == "watch/standings LMU"
                && EnduranceManager.SimHub.Wall.OpponentLevel(.5, .76, 80, out var live) == 50 && live == "LiveStandings LMU"
                && EnduranceManager.SimHub.Wall.OpponentLevel(0, .76, 80, out _) == 0
                && EnduranceManager.SimHub.Wall.OpponentLevel(null, null, 65, out var scoring) == 65 && scoring.StartsWith("Scoring")
                && EnduranceManager.SimHub.Wall.OpponentLevel(null, null, 0, out _) == null
                // Une source en pourcentages : une voiture à 0,8 % reste à 0,8 %, pas 80 %.
                && EnduranceManager.SimHub.Wall.OpponentLevel(.8, null, null, out _, livePercent: true) == .8
                && EnduranceManager.SimHub.Wall.OpponentLevel(null, .8, null, out _) == 80
                && EnduranceManager.SimHub.Wall.Percentages(new double?[] { .8, 45, null }) && !EnduranceManager.SimHub.Wall.Percentages(new double?[] { .8, .45, 1 })
                && EnduranceManager.SimHub.Wall.SuspensionFraction(.296) == .296 && EnduranceManager.SimHub.Wall.SuspensionFraction(2) == null && EnduranceManager.SimHub.Wall.SuspensionFraction(null) == null
                && EnduranceManager.SimHub.Wall.DentLevel(null) == -1 && EnduranceManager.SimHub.Wall.DentLevel(255) == -1
                && EnduranceManager.SimHub.Wall.DentLevel(1.5) == -1 && EnduranceManager.SimHub.Wall.DentLevel(0) == 0
                && EnduranceManager.SimHub.Wall.DentLevel(1) == 1 && EnduranceManager.SimHub.Wall.DentLevel(2) == 2
                && !GameApi.ConditionRefreshDue(TimeSpan.FromMilliseconds(999), true)
                && GameApi.ConditionRefreshDue(TimeSpan.FromSeconds(1), true)
                && !GameApi.ConditionRefreshDue(TimeSpan.FromSeconds(4), false)
                && GameApi.ConditionRefreshDue(TimeSpan.FromSeconds(5), false);
            // Stands gardés d'une séance à l'autre : relus depuis le fichier, refusés quand ils sortent du tour.
            string pits = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "em-stands-" + Guid.NewGuid().ToString("N") + ".json");
            EnduranceManager.SimHub.PitMemory.FileOverride = pits;
            try
            {
                ok &= EnduranceManager.SimHub.PitMemory.Save("Le Mans", 13626.4, 12900, 640)
                    && !EnduranceManager.SimHub.PitMemory.Save("Le Mans", 13626.4, 14000, 640)
                    && !EnduranceManager.SimHub.PitMemory.Save("Le Mans", 13626.4, 100, 9000)
                    && EnduranceManager.SimHub.PitMemory.Get("Le Mans", 13626)?.Span == 640
                    && EnduranceManager.SimHub.PitMemory.Get("Le Mans", 13700) == null
                    && EnduranceManager.SimHub.PitMemory.SaveLimit("Le Mans", 13626.4, 90, 560)
                    && !EnduranceManager.SimHub.PitMemory.SaveLimit("Le Mans", 13626.4, 90, 700)
                    && EnduranceManager.SimHub.PitMemory.Save("Le Mans", 13626.4, 12902, 642)
                    && EnduranceManager.SimHub.PitMemory.Get("Le Mans", 13626)?.LimitOut == 560
                    && System.IO.File.ReadAllText(pits).Contains("12902");
            }
            finally { EnduranceManager.SimHub.PitMemory.FileOverride = null; try { System.IO.File.Delete(pits); } catch { } }
            Console.WriteLine(ok ? "OK sources mur pilote" : "ÉCHEC sources mur pilote");
            return ok;
        }

        static bool SessionReviewProperties()
        {
            var review = new SessionReview();
            var session = new LiveSession();
            var properties = SessionReview.Properties.ToDictionary(p => p.Name, p => p.Get);
            object V(string name) => properties[name](review.View);
            var s = new Sample { ET = 20, ImpactET = 19, ImpactForce = 50, TC = 1, TCMax = 10, Wipers = 0 };
            review.Update(s, session);
            bool ok = Equals(V("Bilan.Incidents.NombreChocsObserves"), 0)
                && V("Bilan.DernierTour.Temps_s") == null && V("Bilan.Electronique.DernierChangement.Nom") == null;
            session.Laps.Add(new LiveLap { N = 2, Time = 120, Fuel = 3, Energy = 4, Wear = new[] { 1.0, 0, 2, 3 } });
            session.Stops.Add(new LiveStop { Lap = 1, Lane = 55, Stationary = 40 });
            s.ET = 21; s.ImpactET = 21; s.ImpactForce = 120; s.TC = 2; s.LapDist = 300; s.LapsDone = 2;
            review.Update(s, session); review.Update(s, session);
            ok &= Equals(V("Bilan.Incidents.NombreChocsObserves"), 1)
                && Equals(V("Bilan.Incidents.Choc1.IntensiteBrute"), 120.0)
                && Equals(V("Bilan.DernierTour.Temps_s"), 120.0)
                && Equals(V("Bilan.DernierArret.TempsImmobilise_s"), 40.0)
                && Equals(V("Bilan.Electronique.DernierChangement.NouveauNiveau"), 2)
                && V("Bilan.DernierTour.Pneus.AVD.UsureMesuree_Pct") == null;
            for (int i = 0; i < 10; i++) { s.ET += 1; s.ImpactET = s.ET; review.Update(s, session); }
            ok &= Equals(V("Bilan.Incidents.NombreChocsObserves"), 11) && review.View.Impacts.Length == 8;
            review.Update(null, session); s.ET += 2; s.ImpactET = s.ET; review.Update(s, session);
            ok &= Equals(V("Bilan.Incidents.NombreChocsObserves"), 11);
            review.Update(s, new LiveSession());
            ok &= Equals(V("Bilan.Incidents.NombreChocsObserves"), 0) && V("Bilan.DernierTour.Temps_s") == null;
            Console.WriteLine(ok ? "OK bilan local de session" : "ÉCHEC bilan local de session");
            return ok;
        }

        static bool CommandFeedbackChecks()
        {
            var a=new Sample { Realtime=true,Track="Spa",Car="test",Session=10,Id=2,ET=10,TCMax=8,TC=3 };
            var b=a;b.ET=10.2;b.TC=4;
            bool ok=CommandFeedback.Observed("Key.TC.Next",a,b)?.Contains("3 → 4")==true
                && CommandFeedback.Observed("Key.TC.Previous",a,b)?.Contains("opposé")==true
                && CommandFeedback.Value("Key.Regen.Next",a)==null
                && CommandFeedback.Value("Key.ABS.Next",a)==null;
            b.Session=11;ok &= CommandFeedback.Observed("Key.TC.Next",a,b)==null;
            b=a;b.TC=4;ok &= CommandFeedback.Observed("Key.TC.Next",a,b)==null;
            Console.WriteLine((ok?"OK":"ECHEC")+" · observation des commandes : changement, sens, fraîcheur, session et données indisponibles");
            return ok;
        }

        static bool PluginPropertyCatalogue()
        {
            var names = PluginPropertyNames.All;
            var all = Telemetry.Properties.Select(p => p.Name)
                .Concat(Course.Properties.Select(p => p.Name))
                .Concat(new BlackBoxPages(new BlackBox()).Properties().Select(p => p.name))
                .Concat(SessionReview.Properties.Select(p => p.Name)).Concat(names.Keys).Concat(names.Values).ToArray();
            bool ok = names.Count == 165
                && all.Distinct(StringComparer.OrdinalIgnoreCase).Count() == all.Length
                && names["Rotary.4.Position"] == "Commandes.Rotaries.Rotary4.Position"
                && names["Profils.6.Nom"] == "Reglages.Profils.Profil6.Nom"
                && names["Essais.Usure.Nombre"] == "Affichage.Overlays.UsurePneus.ValeurNumerique"
                && names["Voiture.MicroSecteurs.Ecart10"] == "Calculs.Chronometrage.MicroSecteurs.Secteur10.Delta_s";
            Console.WriteLine(ok ? "OK catalogue global des propriétés" : "ÉCHEC catalogue global des propriétés");
            return ok;
        }

        static bool CoursePropertyNames()
        {
            var props = Course.Properties;
            var all = props.ToDictionary(p => p.Name, p => p.Get, StringComparer.OrdinalIgnoreCase);
            var view = new CourseView { AeroDamage = 273.4, AeroDamageRaw = 2.734, FuelAvg5 = 0, VeAvg5 = 4.2 };
            bool ok = all.Count == props.Length
                && props.Length == 308 && props.All(p => p.Name.StartsWith("Course.", StringComparison.Ordinal))
                && Equals(all["Course.Degats.Aerodynamique.ValeurAPI"](view), 2.734)
                && Equals(all["Course.Degats.Aerodynamique.ValeurHistoriqueX100"](view), 273.4)
                && all["Course.Degats.Aerodynamique.ValeurAPI"](new CourseView()) == null
                && Equals(all["Course.Energie.Carburant.ConsommationMoyenne5Tours_L"](view), 0.0)
                && Equals(all["Course.Energie.VE.ConsommationMoyenne5Tours_Pct"](view), 4.2);
            view.SuspensionDamageRaw[1] = 0.222907364;
            ok &= Equals(all["Course.Degats.Suspension.AVD.ValeurAPI"](view), 0.222907364)
                && all["Course.Degats.Suspension.AVG.ValeurAPI"](view) == null;
            Console.WriteLine(ok ? "OK nomenclature course" : "ÉCHEC nomenclature course");
            return ok;
        }

        static bool DisplayPropertyNames()
        {
            var blackBox = new BlackBoxPages(new BlackBox()).Properties().ToArray();
            var legacyBox = blackBox.Where(p => p.name.StartsWith("BlackBox.", StringComparison.Ordinal)).ToArray();
            var aliasesBox = blackBox.Where(p => p.name.StartsWith("Affichage.BlackBox.", StringComparison.Ordinal)).ToArray();
            bool ok = blackBox.Select(p => p.name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == blackBox.Length
                && legacyBox.Length == aliasesBox.Length
                && legacyBox.All(p => aliasesBox.Count(a => ReferenceEquals(a.get, p.get)) == 1);
            Console.WriteLine(ok ? "OK nomenclature affichage" : "ÉCHEC nomenclature affichage");
            return ok;
        }

        static bool TelemetryNames()
        {
            var props = Telemetry.Properties;
            var canonical = props.Where(p => p.Name.StartsWith("Telemetrie.", StringComparison.Ordinal)).ToArray();
            var legacy = props.Where(p => !p.Name.StartsWith("Telemetrie.", StringComparison.Ordinal)).ToArray();
            bool ok = props.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == props.Length
                && legacy.All(p => canonical.Count(a => ReferenceEquals(a.Get, p.Get)) == 1);
            var zones = new[] { "Avant", "AvantGauche", "Gauche", "ArriereGauche", "Arriere", "ArriereDroit", "Droite", "AvantDroit" };
            for (int i = 0; i < zones.Length; i++)
            {
                var get = props.Single(p => p.Name == "Telemetrie.Degats.Carrosserie." + zones[i] + ".Niveau").Get;
                var dents = new int[8]; dents[i] = 2;
                ok &= Equals(get(new Sample { Dents = dents }), 2)
                    && Equals(get(new Sample { Dents = new int[8] }), 0)
                    && get(new Sample()) == null
                    && get(new Sample { Dents = new int[7] }) == null;
                dents[i] = 255;
                ok &= get(new Sample { Dents = dents }) == null;
            }
            var tc = props.Single(p => p.Name == "Telemetrie.Electronique.TractionControl.Niveau").Get;
            ok &= Equals(tc(new Sample { TC = 0, TCMax = 10 }), 0) && tc(new Sample()) == null;
            var slip = props.Single(p => p.Name == "Telemetrie.Pneus.AVG.GlissementLongitudinal_Fraction").Get;
            ok &= slip(new Sample()) == null && Equals(slip(new Sample { Wheels = new[] { new Wheel { Slip = -0.5 }, new Wheel(), new Wheel(), new Wheel() } }), -0.5);
            Console.WriteLine(ok ? "OK nomenclature télémétrie" : "ÉCHEC nomenclature télémétrie");
            return ok;
        }

        static bool MixedTyreCatalogue()
        {
            string[] names = { "Soft", "Medium", "Hard", "Wet" };
            string[] corners = { "FL TIRE:", "FR TIRE:", "RL TIRE:", "RR TIRE:" };
            var menu = new JArray(corners.Select(name => new JObject { ["name"] = name, ["settings"] = new JArray(names.Select(n => new JObject { ["type"] = n, ["isUsed"] = false })) }));
            var options = new JArray(corners.Select(_ => new JArray(Enumerable.Range(0,4).Select(i => new JObject { ["index"] = i, ["compoundIndex"] = 10 + i, ["isUsed"] = false }))));
            var answer = new JObject { ["pitMenu"] = new JObject { ["pitMenu"] = menu.ToString() }, ["tireInvGarageOptions"] = new JObject { ["tireOptions"] = options } };
            var api = new LmuApi();
            var sample = new Sample { Car = "Test", Vehicle = "Test #1", Track = "Test", Session = 10, FrontCompound = "Medium", RearCompound = "Hard", Wheels = Enumerable.Range(0,4).Select(i => new Wheel { CompoundIndex = 10+i }).ToArray() };
            var key = LmuApi.TyreKey(sample);
            bool ok = api.WheelCompounds(sample).All(x => x == null);
            api.RememberTyreCatalogue(key, answer);
            ok &= api.WheelCompounds(sample).SequenceEqual(names);
            sample.Wheels[1].CompoundIndex = 99;
            ok &= api.WheelCompounds(sample)[1] == null;
            sample.Wheels[2].Off = true;
            ok &= api.WheelCompounds(sample)[2] == null;
            sample.Car = "Another car";
            ok &= api.WheelCompounds(sample).All(x => x == null);
            Console.WriteLine(ok ? "OK gommes montées mixtes par indice et voiture" : "ÉCHEC gommes montées mixtes");
            return ok;
        }

        // Fast dash figures: the running lap from the telemetry clock, and the pushed stream (one connection, each new
        // frame sent once as soon as it is published, nothing cut by the 5 s request deadline, null when the data go).
        static bool EnergyModelChecks()
        {
            var laps = new List<LiveLap> {
                new LiveLap { N=1,Fuel=9,Energy=9,EnergyComplete=false },
                new LiveLap { N=2,Fuel=3,Energy=4,Time=120 },
                new LiveLap { N=3,Fuel=3.1,Energy=4.2,Time=121,Invalid=true },
                new LiveLap { N=4,Fuel=30,Energy=30,Pit=true },
                new LiveLap { N=5,Fuel=3.2,Energy=0,Time=122 },
                new LiveLap { N=6,Fuel=0,Energy=4.4,Time=123 }
            };
            var f=EnergyMath.Recent(laps,l=>l.Fuel);var e=EnergyMath.Recent(laps,l=>l.Energy);
            bool ok=f.Length==3 && e.Length==3 && Math.Abs(EnergyMath.Average(f).Value-3.1)<1e-8
                && Math.Abs(EnergyMath.Ratio(laps,out int count).Value-6.1/8.2)<1e-8 && count==2
                && EnergyMath.Pace(laps,true)==(120+122+123)/3.0
                && EnergyMath.Pace(laps,false)==121.5
                && EnergyMath.SafeRange(40,3,true,null,4)==null
                && EnergyMath.SafeRange(40,3,false,null,null)==13
                && EnergyMath.LastEntry(20,700,1000,950,1.4)==21
                && EnergyMath.LastEntry(20,990,1000,950,1.1)==21
                && EnergyMath.LastEntry(20,990,1000,950,.1)==null
                && EnergyMath.LastEntry(20,700,1000,null,1.4)==null
                && EnergyMath.RequiredStops(50,42,75,3,true,60,4)==2
                && EnergyMath.RequiredStops(50,42,75,3,true,null,4)==null
                && EnergyMath.RequiredStops(0,null,null,null,true,null,null)==0
                && EnergyMath.Needed(0,null)==0
                && Math.Abs(EnergyMath.RaceRange(.7,0,120,20,.9,0,100,0,20,false).Value-1.3)<1e-8
                && Math.Abs(EnergyMath.RaceRange(.7,0,120,99,.7,0,120,100,null,true).Value-.3)<1e-8
                && EnergyMath.RaceRange(.7,1,null,99,.7,1,null,100,null,false)==0
                && EnergyMath.RaceRange(.7,2,120,99,.7,0,120,100,null,false)==null
                && EnergyMath.AtLine(new Sample {ET=100,LapStartET=99.9})
                && !EnergyMath.AtLine(new Sample {ET=100,LapStartET=50})
                && LiveShare.DashMotorPower(new Sample {MotorState=4,MotorTorque=100,MotorRpm=3000})==null;
            var car = new Sample {Track="Spa",Car="GR010",Vehicle="Toyota",Class="Hypercar",Session=10,Fuel=30,FuelCapacity=90,Energy=40};
            var api = new LmuApi();
            api.RememberTyreCatalogue(LmuApi.TyreKey(car),JObject.Parse("{\"expectedUsage\":{\"fuelConsumption\":3,\"virtualEnergyFractionPerLap\":0.04}}"));
            var model=LiveShare.MakeEnergyModel(null,car,new LiveSession(),api,true);
            ok &= (double?)model["fuelLaps"]==10 && (double?)model["veLaps"]==10 && (string)model["fuelLapsSource"]=="LMU_EXPECTED_USAGE" && model["safeLaps"].Type==JTokenType.Null;
            car.Track="Fuji";model=LiveShare.MakeEnergyModel(null,car,new LiveSession(),api,true);
            ok &= model["fuelLaps"].Type==JTokenType.Null;
            var sectorRow=new object[19];sectorRow[0]=1;sectorRow[17]=32.5;sectorRow[18]=73.5;
            var snapshot=new LiveShare.Snapshot{Field=new List<object[]>{sectorRow}};
            var history=new LiveSession();history.Laps.Add(new LiveLap {N=1,S1=33,S2=40,S3=47});
            car.Id=1;car.Sector=2;car.LapsDone=1;car.ET=100;car.LapStartET=60;
            var sectors=JArray.FromObject(LiveShare.DashSectors(car,snapshot,history));
            ok &= (double?)sectors[0]["time"]==32.5 && (double?)sectors[0]["reference"]==33 && sectors[1]["time"].Type==JTokenType.Null;
            car.Sector=0;sectors=JArray.FromObject(LiveShare.DashSectors(car,snapshot,history));
            ok &= (double?)sectors[1]["time"]==41;
            var varied = new List<LiveLap> {
                new LiveLap {Fuel=3, Energy=4, Time=120, NonGreen=false, NativeWetMean=.02},
                new LiveLap {Fuel=3.2, Energy=4.2, Time=121, NonGreen=false, NativeWetMean=.03},
                new LiveLap {Fuel=1, Energy=1.5, Time=220, NonGreen=true, NativeWetMean=.03},
                new LiveLap {Fuel=20, FuelMeasured=false, Energy=3, VeMeasured=false, NonGreen=false, NativeWetMean=.5}
            };
            ok &= EnergyMath.Recent(varied, EnergyMath.Fuel).SequenceEqual(new[]{3.0,3.2,1.0})
                && EnergyMath.StrategicRecent(varied, EnergyMath.Fuel).SequenceEqual(new[]{3.0,3.2})
                && EnergyMath.StrategicRecent(varied, EnergyMath.Ve).SequenceEqual(new[]{4.0,4.2})
                && EnergyMath.WeatherCandidate(varied, EnergyMath.Fuel,.6).Length==0
                && EnergyMath.WeatherCandidate(varied, EnergyMath.Fuel,.02).Length==2;
            var profile=Enumerable.Range(0,101).Select(i=>(double)i).ToArray();
            var stops=new[]{new LiveStop{EntryDist=900,ExitDist=100,Lane=50,Stationary=20},
                            new LiveStop{EntryDist=900,ExitDist=100,Lane=90,Stationary=50}};
            ok &= EnduranceManager.SimHub.Computed.PlannedPitLoss(stops,profile,1000,30)==45
                && EnduranceManager.SimHub.Computed.PlannedPitLoss(stops,profile,1000,0)==15
                && EnduranceManager.SimHub.Computed.PlannedPitLoss(stops,profile,1000,null)==null
                && EnduranceManager.SimHub.Computed.PlannedPitLoss(new LiveStop[0],profile,1000,30)==null;
            // Current lap 8, pit entry at the line (here 950 m), five possible stops through T12.
            var options=EnergyMath.PitOptions(8,950,1000,950,19.6,1,4.2,45,75,3,true,24,5);
            ok &= options.Length==5 && options[0].lap==8 && options[4].lap==12
                && options[0].feasible && options[0].veTarget==100
                && options[4].feasible && options[4].veTarget==80 && options[4].veAdd==76;
            var early=EnergyMath.PitOptions(8,950,1000,950,20.6,1,4.2,45,75,3,true,24,5);
            ok &= early.Length==5 && !early[0].feasible && early[0].veTarget==null && early[1].feasible;
            ok &= EnergyMath.PitOptions(8,950,1000,950,3,0,4.2,45,75,3,true,24,5).Length==0;
            ok &= EnergyMath.PitOptions(8,950,1000,950,19.6,1,4.2,45,75,3,true,null,5).Length==0;
            var fuelOnly=EnergyMath.PitOptions(8,950,1000,950,19.6,1,4.2,45,75,3,false,null,null);
            ok &= fuelOnly.Length==5 && fuelOnly[0].fuelTarget==59.8 && fuelOnly[0].veTarget==null;
            Console.WriteLine(ok?"OK moteur énergie : données natives, tours incomplets, limites, drapeau et secteurs":"ÉCHEC moteur énergie");
            return ok;
        }

        static bool EnergyStintChecks()
        {
            var room = new LocalRoom();
            long at = 100000;
            double et = 0;
            int? Step(int laps, int pit, double? ve, double? fuel, int stops = 0, string track = "Spa")
            {
                var row = new JArray(EnduranceManager.SimHub.Wall.Field.Select(_ => (JToken)JValue.CreateNull()));
                void Set(string name, JToken value) { int i = Array.IndexOf(EnduranceManager.SimHub.Wall.Field, name); if (i >= 0) row[i] = value; }
                Set("id", 1); Set("laps", laps); Set("pit", pit); Set("stops", stops); Set("cls", "Hyper"); Set("place", 1);
                var snap = new JObject { ["track"] = track, ["session"] = 10, ["et"] = et += 1, ["end"] = 3600,
                    ["field"] = new JArray { row }, ["me"] = new JObject { ["id"] = 1, ["vehicle"] = "GR010", ["driver"] = "A",
                    ["pit"] = pit, ["ve"] = ve, ["fuel"] = fuel, ["capacity"] = 100 } };
                var result = room.Add(snap, at += 1000);
                return (int?)result["ours"]?["energyStintLaps"];
            }
            bool ok = Step(0,0,100,80) == 0 && Step(5,0,80,65) == 5
                && Step(5,1,79,64) == 5 && Step(6,0,78,63,1) == 6 // drive through
                && Step(6,1,77,62,1) == 6 && Step(6,1,77,62,1) == 6 && Step(7,0,76,61,2) == 7 // stop and go
                && Step(7,1,75,60,2) == 7 && Step(7,1,75,85,2) == 7 && Step(7,0,74,84,3) == 7 // VE car: fuel-only addition
                && Step(7,1,73,83,3) == 7 && Step(7,1,99,83,3) == 7 && Step(8,0,98,82,4) == 0
                && Step(9,0,94,79,4) == 1
                && Step(10,0,null,40,1,"Monza") == null // mid-stint attachment
                && Step(10,1,null,39,1,"Monza") == null && Step(10,1,null,80,1,"Monza") == null
                && Step(11,0,null,79,2,"Monza") == 0 && Step(12,0,null,76,2,"Monza") == 1
                && Step(12,2,null,90,2,"Monza") == null;
            Console.WriteLine("Relais énergétique : " + (ok ? "OK" : "ECHEC"));
            return ok;
        }

        static bool DashFastChecks()
        {
            bool ok = LiveShare.DashLapTime(new Sample { ET = 125.5, LapStartET = 40.25, IntoLap = 80 }) == 85.25
                && LiveShare.DashLapTime(new Sample { ET = 125.5, LapStartET = 0, IntoLap = 80.4 }) == 80.4
                && LiveShare.DashLapTime(new Sample { ET = 10, LapStartET = 20, IntoLap = -1 }) == null;
            object frame = null;
            var server = new WallServer(() => new { }, (x, y, w, h) => { }, dashFast: () => frame) { DashRoutes = true };
            server.Start();
            ok &= server.Running;
            if (server.Running)
                try
                {
                    using (var client = new System.Net.Sockets.TcpClient())
                    {
                        client.Connect("127.0.0.1", server.Port);
                        client.ReceiveTimeout = 8000;
                        var stream = client.GetStream();
                        var ask = System.Text.Encoding.ASCII.GetBytes($"GET /ecran/dash-flux HTTP/1.1\r\nHost: localhost:{server.Port}\r\n\r\n");
                        stream.Write(ask, 0, ask.Length);
                        var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
                        string first = reader.ReadLine();
                        ok &= first == "HTTP/1.1 200 OK";
                        string Next() { string l; while ((l = reader.ReadLine()) != null) if (l.StartsWith("data: ")) return l.Substring(6); return null; }
                        ok &= Next() == "null";
                        frame = new { speed = 187, gear = "3" }; server.DashPulse();
                        ok &= Next() == "{\"speed\":187,\"gear\":\"3\"}";
                        // Past the 5 s request deadline the stream stays open and still delivers.
                        Thread.Sleep(5600);
                        frame = new { speed = 263, gear = "6" }; server.DashPulse();
                        ok &= Next() == "{\"speed\":263,\"gear\":\"6\"}";
                        frame = null; server.DashPulse();
                        ok &= Next() == "null";
                    }
                }
                catch (Exception e) { Console.WriteLine("  flux rapide : " + e.Message); ok = false; }
                finally { server.Stop(); }
            Console.WriteLine(ok ? "OK dash rapide : chrono télémétrie, flux poussé sans délai ni coupure, donnée retirée" : "ÉCHEC dash rapide (chrono ou flux poussé)");
            return ok;
        }

        static bool DashTrafficChecks()
        {
            var a = LiveShare.DashTrafficTracker.Catch(100, 70, 2);
            var b = LiveShare.DashTrafficTracker.Catch(-100, -70, 2);
            bool ok = a == 4.7 && b == 4.7 && LiveShare.DashTrafficTracker.Catch(70, 100, 2) == null
                && LiveShare.DashTrafficTracker.Catch(100, -10, 2) == null
                && LiveShare.DashTrafficTracker.Catch(100, 90, .2) == null
                && LiveShare.DashTrafficTracker.Catch(100, 99, 2) == null
                && LiveShare.DashTrafficTracker.Catch(500, 400, 2) == 8
                && LiveShare.DashTrafficTracker.Catch(700, 650, 2) == null
                && LiveShare.DashTrafficTracker.SignedGap(990, 10, 1000) == 20
                && LiveShare.DashTrafficTracker.SignedGap(10, 990, 1000) == -20;
            // Exercise the real scoring reader, not just the arithmetic helper.
            var raw = new byte[LmuMemory.Size];
            void D(int offset, double value) => BitConverter.GetBytes(value).CopyTo(raw, offset);
            void I(int offset, int value) => BitConverter.GetBytes(value).CopyTo(raw, offset);
            void T(int offset, string value) => System.Text.Encoding.UTF8.GetBytes(value).CopyTo(raw, offset);
            int m = LmuMemory.VehScoring, f = m + LmuMemory.VehSize, r = f + LmuMemory.VehSize, same = r + LmuMemory.VehSize;
            I(LmuMemory.ScoringInfo + 104, 4); D(LmuMemory.ScoringInfo + 88, 1000);
            I(m, 1); I(f, 2); I(r, 3); I(same, 4);
            T(f + 200, "LMGT3"); T(r + 200, "LMP2"); T(same + 200, "Hypercar");
            D(f + 288, 45); D(r + 288, 65); D(same + 288, 45);
            var own = new Sample { Id = 1, Track = "fixture", Session = 10, Class = "Hypercar", Car = "fixture", Speed = 200 };
            var tracker = new LiveShare.DashTrafficTracker();
            LiveShare.DashTrafficTracker.Frame result = null;
            for (int i = 0; i <= 10; i++)
            {
                double position = (950 + i * 10) % 1000;
                D(LmuMemory.ScoringInfo + 68, 10 + i * .2);
                D(m + 104, position);
                D(f + 104, (position + 100 - i * 3) % 1000);
                D(r + 104, (position + 1000 - 100 + i * 3) % 1000);
                D(same + 104, (position + 80 - i * 3) % 1000);
                result = tracker.Update(raw, own);
            }
            ok &= result?.front.Length == 1 && result.front[0].id == 2 && result.rear.Length == 1 && result.rear[0].id == 3;
            raw[f + 198] = 1; D(LmuMemory.ScoringInfo + 68, 12.2);
            result = tracker.Update(raw, own);
            ok &= result?.front.Length == 0;
            own.InPits = true; ok &= tracker.Update(raw, own) == null;
            ok &= EnduranceManager.SimHub.Wall.ConsumptionTarget(42, 75, 1, 25, 1) == 4.6
                && EnduranceManager.SimHub.Wall.ConsumptionTarget(50, 100, 2, 20, 0) == 2.4
                && EnduranceManager.SimHub.Wall.ConsumptionTarget(null, 75, 1, 25, 1) == null
                && EnduranceManager.SimHub.Wall.ConsumptionTarget(42, 75, 1, 0, 1) == null
                && EnduranceManager.SimHub.Wall.SuggestedRatio(3.12 / 4.20) == .75
                && EnduranceManager.SimHub.Wall.SuggestedRatio(.8) == .8
                && EnduranceManager.SimHub.Wall.SuggestedRatio(null) == null;
            ok &= LiveShare.PitBoxLongitudinal(990, 25, 1000, 900) == 35 && LiveShare.PitBoxLongitudinal(30, 25, 1000, 900) == -5 && LiveShare.PitBoxLongitudinal(500, 25, 1000, 900) == null && LiveShare.PitBoxLongitudinal(990, 25, 1000, null) == null;
            var delivery = new Computed.PitDelivery(); var pit = new Sample { Track = "test", Car = "test", Session = 10, InPits = true, PitStateScoring = 3, FuelCapacity = 75, Fuel = 10, Energy = 20 };
            delivery.Update(pit, 1); ok &= delivery.Fuel == null;
            pit.PitStateScoring = 2; delivery.Update(pit, 2); pit.PitStateScoring = 3; pit.Fuel = 30; pit.Energy = 60; delivery.Update(pit, 3); ok &= delivery.Fuel == 20 && delivery.Ve == 40 && delivery.BoxElapsed == 0;
            delivery.Update(pit, 3.5); ok &= delivery.BoxElapsed == .5;
            pit.Garage = true; delivery.Update(pit, 4); ok &= delivery.Fuel == null && delivery.Ve == null;
            pit.Garage = false; pit.PitStateScoring = 2; pit.Wheels = new Wheel[4]; pit.Dents = new[] { 1, 0, 0, 0, 0, 0, 0, 0 };
            for (int i=0;i<4;i++) pit.Wheels[i].Wear = .80;
            delivery.Update(pit, 5); pit.PitStateScoring = 3; pit.Wheels[0].Wear = .99; pit.Wheels[2].CompoundIndex = 1; pit.Dents[0] = 0;
            delivery.Update(pit, 6); ok &= delivery.Tyres[0] == true && delivery.Tyres[1] == null && delivery.Tyres[2] == true && delivery.Tyres[3] == null && delivery.Repair == true;
            pit.InPits = false; delivery.Update(pit, 7); ok &= delivery.Tyres.All(x => x == null) && delivery.Repair == null;
            Console.WriteLine(ok ? "OK estimation trafic : rapprochement, passage ligne, filtrage catégorie/stands, cible consommation" : "ÉCHEC estimation trafic/cible");
            return ok;
        }

        public static bool RunAll(List<string> fixtures, string outDir)
        {
            bool allOk = EnergyModelChecks() & EnergyStintChecks() & DashTrafficChecks() & DashFastChecks() & MixedTyreCatalogue() & CommandFeedbackChecks() & ScreenCacheRules() & WallDataSources() & SessionReviewProperties() & PluginPropertyCatalogue() & CoursePropertyNames() & DisplayPropertyNames() & TelemetryNames() & Recorder() & BlackBoxLines() & BlackBoxReferenceChecks.Run() & ProfileCommands() & SessionQueue() & PenaltyAndCartography() & BatteryAndSimHubDiagnostics() & RacingDeckCommands() & Consolidation.RunAll() & RotaryChecks.Run() & DisplayChecks.Run() & BrightnessChecks.Run() & DashStartupChecks.Run() & PitMapChecks.Run() & GuidedBenchmarkChecks.Run() & MirrorComboChecks.Run() & IdentityChecks.Run() & IndependenceChecks.Run() & LmuGuardChecks.Run() & CategoryChecks.Run();
            foreach (var file in fixtures)
            {
                var f = Fixture.Load(file);
                var report = new Report();
                var watch = Stopwatch.StartNew();
                string tape = Path.Combine(outDir, f.File + ".emrec");
                Synth.Write(f, tape);
                var service = f.Service?.ToObject<ServiceTimes>();
                var run = Replayer.Run(tape, service, outDir, f.File);
                foreach (var e in run.Errors) report.Is(false, "Erreur dans le plugin : " + e);
                report.Is(run.Lmu.Rejected == 0, "lectures refusées par la garde LMU : " + run.Lmu.Rejected + " " + run.Lmu.Reason);
                Session(f, run, report);
                Computed(f, run, report);
                Wall(f, run, outDir, report);
                CourseValues(file, run, report);
                Console.WriteLine($"{(report.Failures.Count == 0 ? "OK   " : "ÉCHEC")} {f.Name} : {report.Passed} vérifications, {report.Failures.Count} écart(s), {run.Frames} lectures, {watch.Elapsed.TotalSeconds:0.0} s");
                foreach (var failure in report.Failures.Take(40)) Console.WriteLine("      " + failure);
                if (report.Failures.Count > 40) Console.WriteLine($"      … et {report.Failures.Count - 40} autres");
                allOk &= report.Failures.Count == 0;
            }
            return allOk;
        }

        // The race figures (Course.*) over the whole replay, compared with the fingerprints recorded before the 0.5 clean-up
        // (NeoRed names removed): same names, same values, once a second. EM_EMPREINTES=1 writes them again (only after
        // a change of values that is wanted and checked).
        // Removed on purpose since (lines taken out of the files by hand, nothing else rewritten): the 8 names fed by Lovely's
        // sheets (IndependenceChecks.RetiredCourseNames, docs/credits.md), 316 → 308.
        static void CourseValues(string fixture, Run run, Report report)
        {
            string name = Path.GetFileNameWithoutExtension(fixture) + ".course.json";
            string file = Path.Combine(AppContext.BaseDirectory, "empreintes", name);
            if (Environment.GetEnvironmentVariable("EM_EMPREINTES") == "1")
            {
                // Written into the sources (tests/Replay/empreintes), to be committed.
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Replay.csproj"))) dir = dir.Parent;
                file = Path.Combine(dir?.FullName ?? AppContext.BaseDirectory, "empreintes", name);
            }
            var now = run.CourseValues.ToDictionary(p => p.Key, p => Convert.ToBase64String(p.Value.GetHashAndReset()), StringComparer.Ordinal);
            if (Environment.GetEnvironmentVariable("EM_EMPREINTES") == "1" || !File.Exists(file))
            {
                File.WriteAllText(file, JsonConvert.SerializeObject(new SortedDictionary<string, string>(now, StringComparer.Ordinal), Formatting.Indented) + "\n");
                report.Is(Environment.GetEnvironmentVariable("EM_EMPREINTES") == "1", "empreintes des chiffres de course absentes : écrites dans " + Path.GetFileName(file));
                return;
            }
            var before = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(file));
            report.Is(now.Count == before.Count && before.Keys.All(now.ContainsKey), "chiffres de course : mêmes noms (" + now.Count + " / " + before.Count + ")");
            // The synthetic fixtures have no initial VM_REGEN_LEVEL or observed commands.
            // The selected setting must therefore be null on EVERY sample, rather than raw motor telemetry.
            // Keep the historical fingerprints unchanged for all other properties.
            string unknownRegen;
            using (var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256))
            {
                var unknown = System.Text.Encoding.UTF8.GetBytes("null\n");
                for (int i = 0; i < run.CourseSamples; i++) hash.AppendData(unknown);
                unknownRegen = Convert.ToBase64String(hash.GetHashAndReset());
            }
            foreach (var p in before)
            {
                bool regen = p.Key == "Course.Electronique.Hybride.Recharge_kW" || p.Key == "Course.Electronique.Hybride.RechargeNiveau";
                report.Is(now.TryGetValue(p.Key, out var h) && (regen ? run.CourseSamples > 0 && h == unknownRegen : h == p.Value),
                    "chiffres de course : " + (regen ? "recharge inconnue sans lecture initiale pour " : "mêmes valeurs pour ") + p.Key);
            }
        }

        sealed class DeckPitTransport : EnduranceManager.Commands.IPitTransport
        {
            public EnduranceManager.Commands.PitMenu Menu;
            public int Writes;
            public Task<EnduranceManager.Commands.PitMenu> Read(CancellationToken ct) => Task.FromResult(Menu.Copy());
            public Task Write(EnduranceManager.Commands.PitMenu menu, CancellationToken ct)
            {
                Menu = menu.Copy();
                Interlocked.Increment(ref Writes);
                return Task.CompletedTask;
            }
            public void Dispose() { }
        }

        // The tyre keys turn through new and used tyres in the menu's order, like the black box (27/12/2026).
        static bool UsedTyres(Dictionary<string, EnduranceManager.Commands.PitCommand> commands)
        {
            JObject Tyre(string type, bool used, string text) => new JObject { ["type"] = type, ["isUsed"] = used, ["text"] = text };
            JArray Choices(string wear, bool second = true) => new JArray(new JObject { ["text"] = "NE PAS CHANGER" }, Tyre("Soft", false, "Soft"), Tyre("Medium", false, "Medium"),
                Tyre("Hard", false, "INVALID"), Tyre("Medium", true, "Medium usé " + wear), second ? Tyre("Medium", true, "Medium usé 2 " + wear) : Tyre("Medium", true, "INVALID"), Tyre("Hard", true, "Hard usé " + wear));
            var names = new[] { "FL TIRE:", "FR TIRE:", "RL TIRE:", "RR TIRE:" };
            int At(EnduranceManager.Commands.PitMenu m, string row) => (int)m.Find(row)["currentSetting"];
            bool ok = true;
            // 0: no line for the four wheels · 1: it offers used tyres · 2: it offers new ones only (the front left leads).
            foreach (int master in new[] { 0, 1, 2 })
            {
                // The used tyres' text differs from one wheel to the next, and the rear right has one used Medium only.
                var rows = new JArray(names.Select((n, i) => new JObject { ["name"] = n, ["currentSetting"] = 0, ["settings"] = Choices(90 - i + " %", i < 3) }));
                if (master > 0) rows.Add(new JObject { ["name"] = "TIRES:", ["currentSetting"] = 0, ["settings"] = master == 1 ? Choices("") : new JArray(Choices("").Take(3)) });
                var menu = new EnduranceManager.Commands.PitMenu(rows.ToString());
                foreach (int expected in new[] { 1, 2, 4, 6, 0, 1 })
                {
                    commands["Tyres.All.Cycle"].Apply(menu);
                    ok &= names.All(n => At(menu, n) == expected) && (master != 1 || At(menu, "TIRES:") == expected);
                }
                foreach (int expected in new[] { 2, 4, 5, 6, 0 })
                {
                    commands["Tyres.FL.Cycle"].Apply(menu);
                    ok &= At(menu, "FL TIRE:") == expected && At(menu, "FR TIRE:") == 1;
                }
            }
            // The menu LMU 1.5 really gives in qualifying, read on Nathan's PC on 29/12/2026.
            JArray Real(string wear, bool all)
            {
                var list = new JArray(new JObject { ["text"] = "Aucun changement" }, Tyre("Medium", false, "Neuf Medium"), Tyre("Hard", false, "Neuf Dur"),
                    Tyre("Wet", false, "Neuf Mouillé"), Tyre("Medium", true, "Usé Medium  " + wear), Tyre("Hard", true, "INVALID"));
                if (all) list.Add(Tyre("Wet", true, "Pneus mixtes"));
                return list;
            }
            var real = new JArray(new JObject { ["name"] = "TIRES:", ["currentSetting"] = 0, ["settings"] = Real("99%", true) });
            for (int i = 0; i < 4; i++) real.Add(new JObject { ["name"] = names[i], ["currentSetting"] = 0, ["settings"] = Real(i % 2 == 0 ? "99%" : "100%", false) });
            var lmu = new EnduranceManager.Commands.PitMenu(real.ToString());
            foreach (int expected in new[] { 1, 2, 3, 4, 0, 1 })
            {
                commands["Tyres.All.Cycle"].Apply(lmu);
                ok &= At(lmu, "TIRES:") == expected && names.All(n => At(lmu, n) == expected);
            }
            string Left(params string[] rows) => EnduranceManager.Commands.PitCommands.UsedPercent(lmu, rows);
            ok &= Left(names) == "" && Left("FL TIRE:") == "";
            for (int i = 0; i < 3; i++) commands["Tyres.All.Cycle"].Apply(lmu);
            ok &= Left("FL TIRE:") == "99 %" && Left("FR TIRE:") == "100 %" && Left(names) == "99 %";
            for (int i = 0; i < 2; i++) commands["Tyres.All.Cycle"].Apply(lmu);
            foreach (int expected in new[] { 2, 3, 4, 0 })
            {
                commands["Tyres.RR.Cycle"].Apply(lmu);
                ok &= At(lmu, "RR TIRE:") == expected && At(lmu, "RL TIRE:") == 1;
            }
            if (!ok) Console.WriteLine("ÉCHEC pneus usés du menu des stands");
            return ok;
        }

        // Énergie + and − (29/12/2026): a short press is one step, a held key goes ten by ten until its release, never beyond.
        static bool EnergyHold(Dictionary<string, EnduranceManager.Commands.PitCommand> commands, EnduranceManager.Commands.PitMenu at100)
        {
            var transport = new DeckPitTransport { Menu = at100.Copy() };
            transport.Menu.Set("VIRTUAL ENERGY:", 37);
            int Level() => (int)transport.Menu.Find("VIRTUAL ENERGY:")["currentSetting"];
            bool Reaches(Func<bool> done)
            {
                for (int i = 0; i < 100 && !done(); i++) Thread.Sleep(50);
                return done();
            }
            EnduranceManager.Commands.PitCommand Ten(int sign) => new EnduranceManager.Commands.PitCommand("Ten", m => m.Step("VIRTUAL ENERGY:", 10 * sign));
            bool ok = true;
            using (var service = new EnduranceManager.Commands.PitService(transport) { GameRunning = () => true })
            {
                service.EnableWrites(true);
                service.Start();
                service.BeginRefuelHold("plus", commands["Refuel.Next"], Ten(1));
                service.EndRefuelHold("plus");
                ok &= Reaches(() => Level() == 38);
                Thread.Sleep(600);
                ok &= Level() == 38 && transport.Writes == 1;
                service.BeginRefuelHold("plus", commands["Refuel.Next"], Ten(1));
                ok &= Reaches(() => Level() >= 68);
                service.EndRefuelHold("plus");
                Thread.Sleep(400);
                int stopped = Level();
                ok &= stopped % 10 == 8 && stopped <= 88;
                Thread.Sleep(600);
                ok &= Level() == stopped;
                service.BeginRefuelHold("minus", commands["Refuel.Previous"], Ten(-1));
                service.EndRefuelHold("minus", step: false);
                Thread.Sleep(600);
                ok &= Level() == stopped;
                service.BeginRefuelHold("minus", commands["Refuel.Previous"], Ten(-1));
                ok &= Reaches(() => Level() == 0);
                service.EndRefuelHold("minus");
            }
            if (!ok) Console.WriteLine("ÉCHEC énergie maintenue de 10 en 10");
            return ok;
        }

        static bool RacingDeckCommands()
        {
            var rows = new JArray(
                new JObject { ["name"] = "DRIVER:", ["currentSetting"] = 0, ["settings"] = new JArray("Pilote solo") },
                new JObject { ["name"] = "VIRTUAL ENERGY:", ["currentSetting"] = 100,
                    ["settings"] = new JArray(Enumerable.Range(0, 101).Select(n => n + "%")) });
            var menu = new EnduranceManager.Commands.PitMenu(rows.ToString());
            var commands = EnduranceManager.Commands.PitCommands.Create().ToDictionary(c => c.Name);
            var before = menu.Copy();
            commands["Driver.Cycle"].Apply(menu);
            bool ok = menu.SameSettings(before);
            ok &= EnergyHold(commands, before);
            var full = before.Copy();
            full.Step("VIRTUAL ENERGY:", -25);
            ok &= full.Value("VIRTUAL ENERGY:") == "75%";
            full.Step("VIRTUAL ENERGY:", 25);
            ok &= full.Value("VIRTUAL ENERGY:") == "100%";
            commands["Refuel.Previous"].Apply(menu);
            ok &= menu.Value("VIRTUAL ENERGY:") == "99%";
            menu.Step("VIRTUAL ENERGY:", -5);
            ok &= menu.Value("VIRTUAL ENERGY:") == "94%";
            menu.Step("VIRTUAL ENERGY:", -200);
            ok &= menu.Value("VIRTUAL ENERGY:") == "0%";
            ok &= UsedTyres(commands);
            // Page Énergie (26/12/2026): one key per level, « Minimum » rounded up, rear wing in a loop.
            var levels = before.Copy();
            commands["Refuel.Set25"].Apply(levels);
            ok &= levels.Value("VIRTUAL ENERGY:") == "25%";
            commands["Refuel.Set50"].Apply(levels);
            ok &= levels.Value("VIRTUAL ENERGY:") == "50%";
            commands["Refuel.Set75"].Apply(levels);
            ok &= levels.Value("VIRTUAL ENERGY:") == "75%";
            commands["Refuel.Set100"].Apply(levels);
            ok &= levels.Value("VIRTUAL ENERGY:") == "100%";
            var oldNeeded = EnduranceManager.Commands.PitCommands.NeededEnergy;
            try
            {
                EnduranceManager.Commands.PitCommands.NeededEnergy = () => 63.2;
                commands["Refuel.Needed"].Apply(levels);
                ok &= levels.Value("VIRTUAL ENERGY:") == "64%";
                // 63.04 % is published as 63.0: the menu still goes to 64 %.
                EnduranceManager.Commands.PitCommands.NeededEnergy = () => 63.0;
                commands["Refuel.Needed"].Apply(levels);
                ok &= levels.Value("VIRTUAL ENERGY:") == "64%";
                EnduranceManager.Commands.PitCommands.NeededEnergy = () => 140;
                commands["Refuel.Needed"].Apply(levels);
                ok &= levels.Value("VIRTUAL ENERGY:") == "100%";
                EnduranceManager.Commands.PitCommands.NeededEnergy = () => null;
                bool refused = false;
                try { commands["Refuel.Needed"].Apply(levels); } catch (InvalidOperationException) { refused = true; }
                ok &= refused && levels.Value("VIRTUAL ENERGY:") == "100%";
            }
            finally { EnduranceManager.Commands.PitCommands.NeededEnergy = oldNeeded; }
            var wing = new EnduranceManager.Commands.PitMenu(new JArray(new JObject { ["name"] = "R WING:", ["currentSetting"] = 2,
                ["settings"] = new JArray("P1", "P2", "P3") }).ToString());
            commands["Wing.Cycle"].Apply(wing);
            ok &= wing.Value("R WING:") == "P1";
            commands["Wing.Cycle"].Apply(wing);
            ok &= wing.Value("R WING:") == "P2";
            var fuelOnly = new EnduranceManager.Commands.PitMenu(new JArray(new JObject { ["name"] = "FUEL:", ["currentSetting"] = 0,
                ["settings"] = new JArray("0 L", "10 L") }).ToString());
            bool noVe = false;
            try { commands["Refuel.Set25"].Apply(fuelOnly); } catch (InvalidOperationException) { noVe = true; }
            ok &= noVe;
            var transport = new DeckPitTransport { Menu = before.Copy() };
            using (var service = new EnduranceManager.Commands.PitService(transport))
            {
                service.EnableWrites(true);
                service.Execute(commands["Driver.Cycle"], CancellationToken.None, 1).GetAwaiter().GetResult();
                ok &= service.State.Connected && service.State.Menu != null && transport.Writes == 0;
                int checks = 0;
                service.Execute(commands["Refuel.Previous"], CancellationToken.None, 1,
                    () => ++checks == 1).GetAwaiter().GetResult();
                ok &= checks == 2 && transport.Writes == 0 && transport.Menu.Value("VIRTUAL ENERGY:") == "100%";
            }
            Console.WriteLine((ok ? "OK    " : "ÉCHEC ") + "Racing : pilote unique sans perte du menu, pas natifs, niveaux d'énergie, aileron en boucle et annulation avant écriture.");
            return ok;
        }

        sealed class SyncTransport : HttpMessageHandler
        {
            public readonly Queue<HttpStatusCode> Answers = new Queue<HttpStatusCode>();
            public readonly List<string> Tokens = new List<string>();
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Tokens.Add(request.Headers.Authorization.Parameter);
                var status = Answers.Dequeue();
                return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(
                    status == HttpStatusCode.OK ? "{\"created\":false}" : "{\"error\":\"test\"}") });
            }
        }

        static bool SessionQueue()
        {
            var home = Path.Combine(Path.GetTempPath(), "em-sync-" + Guid.NewGuid().ToString("N"));
            try
            {
                var a = new LinkCode { Origin = "https://a.example", Token = new string('a', 64) };
                var b = new LinkCode { Origin = "https://b.example", Token = new string('b', 64) };
                var transport = new SyncTransport();
                var uploader = new Uploader(home, transport);
                File.WriteAllText(Path.Combine(uploader.Folder, "legacy.json"), "{}");
                var session = new LiveSession { At = 1790000000000, Track = "Spa", Car = "Ferrari" };
                uploader.Save(session, a);
                uploader.Save(session, null);
                uploader.SendAll(b, () => b);
                bool ok = uploader.Waiting(a) == 1 && uploader.Held(b) == 3 && transport.Tokens.Count == 0;
                uploader.SendAll(a, () => b);
                ok &= transport.Tokens.Count == 0;
                transport.Answers.Enqueue((HttpStatusCode)429);
                transport.Answers.Enqueue(HttpStatusCode.Forbidden);
                transport.Answers.Enqueue(HttpStatusCode.OK);
                uploader.SendAll(a, () => a);
                ok &= uploader.Waiting(a) == 1 && uploader.Reached == false;
                uploader.SendAll(a, () => a);
                ok &= uploader.Waiting(a) == 1 && uploader.Refused != null;
                uploader.SendAll(a, () => a);
                ok &= uploader.Waiting(a) == 0 && uploader.Refused == null && uploader.LastSent.HasValue &&
                    transport.Tokens.SequenceEqual(Enumerable.Repeat(a.Token,3)) && uploader.Held(a) == 2;
                Console.WriteLine((ok ? "OK    " : "ÉCHEC ") + "Synchronisation : file isolée, refus temporaire et accusé de réception.");
                return ok;
            }
            finally { if (Directory.Exists(home)) Directory.Delete(home, true); }
        }

        static bool PenaltyAndCartography()
        {
            var tracker = new PenaltyTracker();
            var s = new Sample { Realtime = true, Control = 0, LapsDone = 12, ET = 100, OutstandingPenalties = 0 };
            var line = new Standings.Line { SG = 1, DT = 0, Time = 0 };
            tracker.Observe(s, null);
            s.ET++; s.OutstandingPenalties = 1; tracker.Observe(s, line);
            bool ok = tracker.View.EstimatedLaps == 3 && tracker.View.Type == "SG";
            s.ET++; s.LapsDone++; tracker.Observe(s, line);
            ok &= tracker.View.EstimatedLaps == 2;
            s.ET++; s.LapsDone++; tracker.Observe(s, line);
            ok &= tracker.View.EstimatedLaps == 1;
            s.ET++; s.OutstandingPenalties = 0; tracker.Observe(s, null);
            ok &= tracker.View.Type == "RAS" && !tracker.View.Pending;
            tracker.Reset(); s.OutstandingPenalties = 1; tracker.Observe(s, line);
            ok &= tracker.View.EstimatedLaps == null && tracker.View.Pending;
            s.ET++; s.OutstandingPenalties = 2; tracker.Observe(s, new Standings.Line { SG = 1, DT = 1 });
            ok &= tracker.View.EstimatedLaps == null;
            var regenSetup = JObject.Parse("{\"carSetup\":{\"garageValues\":{\"VM_REGEN_LEVEL\":{\"available\":true,\"value\":3},\"VM_ENGINE_MIXTURE\":{\"value\":8}}}}");
            ok &= GameApi.ParseRegenLevel(regenSetup) == 3
                && GameApi.RegenText(3) == "60 kW"
                && GameApi.RegenText(0) == "OFF"
                && GameApi.RegenText(10) == "200 kW"
                && GameApi.RegenText(null) == "—"
                && GameApi.RegenText(11) == "—"
                && GameApi.ParseRegenLevel(JObject.Parse("{\"VM_REGEN_LEVEL\":{\"available\":false,\"value\":3}}")) == null
                && GameApi.ParseRegenLevel(JObject.Parse("{\"VM_REGEN_LEVEL\":{\"value\":3.5}}")) == null
                && GameApi.ParseRegenLevel(JObject.Parse("{\"VM_REGEN_LEVEL\":{\"value\":200}}")) == null
                && GameApi.ParseRegenLevel(new JObject()) == null;
            var edges = new EnduranceManager.Commands.RegenInputEdges();
            // Stream Deck/mapper: duplicate notifications for one held role count once; rapid real cycles still count.
            ok &= edges.Press("plus", 0) && !edges.Press("plus", 1) && !edges.Press("plus", 2);
            edges.Release("plus");
            ok &= edges.Press("plus", 3);
            edges.Release("plus");
            ok &= edges.Press("minus", 4);
            edges.Release("minus");
            // Black Box EM: count the successful direct send, ignore its synchronous and delayed role echoes.
            ok &= edges.BeginDirect("plus", 10, 200) && !edges.Press("plus", 11);
            edges.Release("plus"); edges.EndDirect("plus", true);
            ok &= edges.Press("plus", 12);
            edges.Release("plus");
            ok &= edges.BeginDirect("plus", 20, 200);
            edges.EndDirect("plus", true);
            ok &= !edges.Press("plus", 25) && !edges.Press("plus", 26);
            edges.Release("plus");
            ok &= edges.Press("plus", 27);
            edges.Release("plus");
            // No echo: a later real press cannot be suppressed forever. A failed send leaves no pending echo.
            ok &= edges.BeginDirect("plus", 30, 200);
            edges.EndDirect("plus", true);
            ok &= edges.Press("plus", 331);
            edges.Release("plus");
            ok &= edges.BeginDirect("plus", 340, 200);
            edges.EndDirect("plus", false);
            ok &= edges.Press("plus", 341);
            edges.Release("plus");
            var regenGame = new GameApi();
            var hybrid = new Sample { Track = "Spa", Car = "test LMH", Session = 10, Id = 1, MotorState = 2, MotorMapMax = 10, ET = 20 };
            string regenKey = GameApi.RegenKey(hybrid);
            regenGame.ObserveRegen(hybrid);
            ok &= regenGame.TryRegenReadToken(regenKey, out long regenToken) && regenGame.AcceptRegenReading(regenKey, regenToken, 6, false);
            regenGame.StepRegen(regenKey, 1);
            ok &= regenGame.DeckRegenLevel(regenKey) == 7 && !regenGame.AcceptRegenReading(regenKey, regenToken, 6, false);
            for (int i = 0; i < 10; i++) regenGame.StepRegen(regenKey, 1);
            ok &= regenGame.DeckRegenLevel(regenKey) == 10;
            for (int i = 0; i < 12; i++) regenGame.StepRegen(regenKey, -1);
            ok &= regenGame.DeckRegenLevel(regenKey) == 0;
            hybrid.Garage = true; regenGame.ObserveRegen(hybrid);
            ok &= regenGame.DeckRegenLevel(regenKey) == null;
            hybrid.Garage = false; hybrid.MotorMapMax = 5; regenGame.ObserveRegen(hybrid);
            ok &= regenGame.TryRegenReadToken(regenKey, out long newToken) && !regenGame.AcceptRegenReading(regenKey, regenToken, 3, false)
                && !regenGame.AcceptRegenReading(regenKey, newToken, 6, false) && regenGame.AcceptRegenReading(regenKey, newToken, 3, false)
                && GameApi.RegenText(3, 5) == "30 kW";
            hybrid.ET = 1; regenGame.ObserveRegen(hybrid);
            ok &= regenGame.DeckRegenLevel(regenKey) == null;
            ok &= regenGame.TryRegenReadToken(regenKey, out long interruptedToken);
            regenGame.StepRegen(regenKey, 1);
            ok &= !regenGame.AcceptRegenReading(regenKey, interruptedToken, 3, false) && !regenGame.TryRegenReadToken(regenKey, out _);
            ok &= Telemetry.PitRequestState(null) == -1
                && Telemetry.PitRequestState(new Sample { PitStateScoring = 0 }) == 0
                && Telemetry.PitRequestState(new Sample { PitStateScoring = 1 }) == 1
                && Telemetry.PitRequestState(new Sample { PitStateScoring = 2 }) == 0
                && Telemetry.PitRequestState(new Sample { PitStateScoring = 3 }) == 0
                && Telemetry.PitRequestState(new Sample { PitStateScoring = 4 }) == 0
                && Telemetry.PitRequestState(new Sample { PitStateScoring = 255 }) == -1;
            // The PIT key: to ask, asked, the time counting down at the stop from the estimate read before it, back to normal.
            var stop = new DeckStop();
            ok &= stop.State == DeckStop.Unknown && stop.Time == null;
            stop.Observe(0, false, 100, 62.4, false); ok &= stop.State == DeckStop.Idle && stop.Time == "62 s";
            stop.Observe(0, false, 101, 62.4, true); ok &= stop.State == DeckStop.ComeIn;
            stop.Observe(1, false, 102, 62, true); ok &= stop.State == DeckStop.Asked && stop.Time == "62 s";
            stop.Observe(2, false, 120, 62, true); ok &= stop.State == DeckStop.Idle;
            stop.Observe(3, false, 130, 10, false); ok &= stop.State == DeckStop.Stopped && stop.Time == "62 s";
            stop.Observe(-1, false, 131, null, false); ok &= stop.State == DeckStop.Unknown;
            stop.Observe(3, false, 150, null, false); ok &= stop.Time == "42 s";
            stop.Observe(3, false, 200, null, false); ok &= stop.Time == "0 s";
            stop.Observe(4, false, 201, null, false); ok &= stop.State == DeckStop.Idle && stop.Time == null;
            stop.Observe(3, false, 300, null, false); ok &= stop.State == DeckStop.Stopped && stop.Time == null;
            stop.Observe(3, true, 5, 30, true); ok &= stop.State == DeckStop.Idle;
            // « Rentre ce tour »: less than a lap in hand at the line, unless it holds to the flag.
            ok &= DeckStop.MustComeIn(1.9, 0, null) && !DeckStop.MustComeIn(1.9, 0.5, null) && DeckStop.MustComeIn(1.4, 0.5, 20)
                && !DeckStop.MustComeIn(2, 0, null) && !DeckStop.MustComeIn(1.4, 0.5, 0.5) && !DeckStop.MustComeIn(null, 0, null);
            // A valid scoring entry exists before the physics slot and realtime flag are ready.
            var pitMemory = new Memory();
            pitMemory.I32(LmuMemory.ScoringInfo + 104, 2);
            int other = Memory.Vehicle(0), player = Memory.Vehicle(1);
            pitMemory.B[other + 457] = 1;
            pitMemory.B[other + 197] = 2;
            pitMemory.B[player + 196] = 1;
            pitMemory.B[player + 457] = 0;
            ok &= !LmuMemory.Read(pitMemory.B, out _)
                && LmuMemory.DeckPitScoring(pitMemory.B) == 0
                && Telemetry.PitRequestStateFromScoring(LmuMemory.DeckPitScoring(pitMemory.B)) == 0;
            pitMemory.B[player + 457] = 1;
            ok &= Telemetry.PitRequestStateFromScoring(LmuMemory.DeckPitScoring(pitMemory.B)) == 1;
            pitMemory.B[player + 457] = 255;
            ok &= LmuMemory.DeckPitScoring(pitMemory.B) == 255
                && Telemetry.PitRequestStateFromScoring(LmuMemory.DeckPitScoring(pitMemory.B)) == -1;
            pitMemory.B[other + 196] = 1;
            ok &= LmuMemory.DeckPitScoring(pitMemory.B) == -1;
            pitMemory.B[other + 196] = 0; pitMemory.B[player + 196] = 0;
            ok &= LmuMemory.DeckPitScoring(pitMemory.B) == -1;
            pitMemory.B[LmuMemory.TelemetryOff + 2] = 1;
            pitMemory.I32(LmuMemory.TelemInfo, 17);
            pitMemory.I32(player, 17);
            pitMemory.B[player + 457] = 0;
            ok &= LmuMemory.DeckPitScoring(pitMemory.B) == 0;
            pitMemory.B[player + 197] = 2;
            ok &= LmuMemory.DeckPitScoring(pitMemory.B) == -1;
            pitMemory.I32(LmuMemory.ScoringInfo + 104, LmuMemory.MaxVehicles + 1);
            ok &= LmuMemory.DeckPitScoring(pitMemory.B) == -1;
            ok &= Telemetry.Cartography(new Sample { MotorMap = 10, MotorMapMax = 10 }) == "200 kW"
                && Telemetry.Cartography(new Sample { MotorMap = 0, MotorMapMax = 5, MotorState = 1 }) == "0 kW"
                && Telemetry.Cartography(new Sample { MotorMap = 3, MotorMapMax = 5, MotorState = 2 }) == "30 kW"
                && Telemetry.Cartography(new Sample { MotorMap = 5, MotorMapMax = 5, MotorState = 3 }) == "50 kW"
                && Telemetry.Cartography(new Sample { MotorMap = 0, MotorMapMax = 1 }) == "SAFETY CAR"
                && Telemetry.Cartography(new Sample { MotorMap = 1, MotorMapMax = 1 }) == "COURSE";
            ok &= EnduranceManager.Commands.StopGoDisplay.Laps("YES (3)") == 3
                && EnduranceManager.Commands.StopGoDisplay.Laps("NON (1 tour)") == 1
                && EnduranceManager.Commands.StopGoDisplay.Laps("YES (10 seconds)") == -1
                && EnduranceManager.Commands.StopGoDisplay.Laps("NO") == -1;
            Console.WriteLine((ok ? "OK    " : "ÉCHEC ") + "Stream Deck : délai natif, estimation prudente, cartographies");
            return ok;
        }

        static bool BatteryAndSimHubDiagnostics()
        {
            var property = Telemetry.Properties.Single(p => p.Name == "Voiture.Hybride.Charge_%").Get;
            bool ok = true;
            foreach (var test in new (int motor, double fraction, double? expected)[] {
                (2, 0, 0), (2, .5, 50), (2, 1, 100), (2, .1234, 12.3),
                (0, 0, null), (0, .5, null), (2, -.01, null), (2, 1.01, null),
                (2, double.NaN, null), (2, double.PositiveInfinity, null), (2, double.NegativeInfinity, null)
            })
            {
                var sample = new Sample { MotorState = test.motor, Battery = test.fraction, Energy = 75 };
                ok &= Telemetry.BatteryPercent(sample) == test.expected
                    && Equals(property(sample), test.expected) && sample.Energy == 75;
            }
            ok &= Telemetry.BatteryPercent(new Sample { MotorState = 2, Battery = 0 }, 0) == 0;
            var probe = SimHubDiagnostics.Read(name => name == SimHubDiagnostics.Properties[0] ? (object)0d
                : name == SimHubDiagnostics.Properties[1] ? TimeSpan.FromSeconds(2.5)
                : name == SimHubDiagnostics.Properties[2] ? throw new InvalidOperationException() : null);
            ok &= probe.Count == SimHubDiagnostics.Properties.Length
                && probe[SimHubDiagnostics.Properties[0]] == 0 && probe[SimHubDiagnostics.Properties[1]] == 2.5
                && probe[SimHubDiagnostics.Properties[2]] == null && probe[SimHubDiagnostics.Properties[3]] == null
                && SimHubDiagnostics.Numeric(double.NaN) == null && SimHubDiagnostics.Numeric("invalid") == null
                && SimHubDiagnostics.Numeric(false) == null && SimHubDiagnostics.Numeric("0") == 0;
            var hybrid = new HybridTelemetry();
            var now = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
            var live = new Sample { Car = "Toyota", Track = "Spa", Driver = "Pilote", MotorState = 2, Battery = .5, Energy = 75 };
            var read = HybridTelemetry.Read(name => name == HybridTelemetry.BatteryProperty ? (object)50d : null, now);
            hybrid.Apply(ref live, read, now);
            for (int i = 1; i <= 3; i++)
            {
                live.ET++;
                var at = now.AddMilliseconds(i * 250);
                hybrid.Apply(ref live, new SimHubBatteryReading(at, 50), at);
            }
            live.Battery = double.NaN;
            var fresh = now.AddSeconds(1);
            hybrid.Apply(ref live, new SimHubBatteryReading(fresh, 45), fresh);
            ok &= Telemetry.BatteryPercent(live) == 45 && Telemetry.BatterySource(live) == "SimHub.ERSBatteryPercent" && live.Energy == 75;
            live.Battery = 0;
            hybrid.Apply(ref live, new SimHubBatteryReading(fresh, 0), fresh);
            ok &= Telemetry.BatteryPercent(live) == 0 && Telemetry.BatterySource(live) == "LMU_Data";
            live.Battery = double.NaN;
            hybrid.Apply(ref live, new SimHubBatteryReading(fresh, 45), fresh.AddSeconds(1));
            ok &= Telemetry.BatteryPercent(live) == null;
            live.Car = "Other"; hybrid.Apply(ref live, new SimHubBatteryReading(fresh, 45), fresh);
            ok &= Telemetry.BatteryPercent(live) == null;
            ok &= HybridTelemetry.Read(_ => -1, now) == null;
            ok &= HybridTelemetry.Read(name => name == HybridTelemetry.BatteryProperty ? 50 : name.EndsWith("Stored") ? 1 : 100, now) == null;
            var ve = new VirtualEnergyTracker();
            live.Energy = 75; ok &= ve.Observe(live);
            live.Energy = 0; ok &= ve.Observe(live);
            live.Session++; ok &= !ve.Observe(live);
            Console.WriteLine((ok ? "OK    " : "ÉCHEC ") + "Batterie LMU et SimHub : source validée, zéro, fraîcheur et isolation; VE à zéro");
            return ok;
        }

        // The profiles' engine adapter must preserve null as success, not treat it as a missing engine.
        static bool ProfileCommands()
        {
            int tc = 6, calls = 0;
            Func<string, string> send = id =>
            {
                if (id != "TC.Previous") return "unexpected command";
                calls++;
                tc--;
                return null;
            };
            while (tc > 2 && calls < 4)
                if (ProfileCommand.Send(send, "TC.Previous") != null) break;
            bool ok = tc == 2 && calls == 4
                && ProfileCommand.Send(null, "TC.Previous") == "moteur de commandes absent"
                && ProfileCommand.Send(_ => "Control Mapper pas prêt", "TC.Previous") == "Control Mapper pas prêt";
            Console.WriteLine((ok ? "OK    " : "ÉCHEC ") + "Profils : succès du moteur, quatre commandes successives, erreurs conservées");
            return ok;
        }

        // The wheel's black box (BlackBoxDash.cs): the line changed last is the chosen one, the 7-line window follows it,
        // the game's English names and texts are shown as its French screen writes them.
        static bool BlackBoxLines()
        {
            var failures = new List<string>();
            void Is(bool ok, string what) { if (!ok) failures.Add(what); }
            string[] names = { "DAMAGE", "VIRTUAL ENERGY", "FUEL RATIO", "TIRES", "FL TIRE", "FR TIRE", "RL TIRE", "RR TIRE", "R WING", "GRILLE",
                "FL PRESS", "FR PRESS", "RL PRESS", "RR PRESS", "F BRAKE DUCT", "R BRAKE DUCT", "REPLACE BRAKES" };
            List<MenuItem> Menu(params (string name, int index)[] changes) => names.Select(n => new MenuItem
            {
                Name = n, Label = n, Index = changes.Where(c => c.name == n).Select(c => c.index).DefaultIfEmpty(0).First(),
                Text = n == "FL TIRE" ? "No Change" : n == "REPLACE BRAKES" ? "No" : "1"
            }).ToList();
            var box = new BlackBox();
            var props = new BlackBoxPages(box).Properties().ToDictionary(p => p.name, p => p.get);
            object V(string name) => props[name]();
            box.Update(Menu());
            Is(box.Chosen == "DAMAGE" && box.Top == 0, "Premier menu lu : curseur sur la 1re ligne, fenêtre en haut");
            Is((string)V("BlackBox.1.Nom") == "Dommages" && (string)V("BlackBox.2.Nom") == "Énergie Virtuelle", "Noms du jeu en français");
            Is((string)V("BlackBox.4.Nom") == "Pneus", "Libellé Pneus sans deux-points");
            Is((string)V("BlackBox.5.Valeur") == "Aucun changement", "« No Change » écrit « Aucun changement »");
            Is(BlackBox.Text(new MenuItem { Text = "Repair All" }) == "Tout réparer" && BlackBox.Text(new MenuItem { Text = "New" }) == "Neufs", "« Repair All » et « New » traduits en français");
            Is((bool)V("BlackBox.Bas") && !(bool)V("BlackBox.Haut"), "Flèche du bas seulement");
            box.Update(Menu(("VIRTUAL ENERGY", 3)));
            Is(box.Chosen == "VIRTUAL ENERGY" && (bool)V("BlackBox.2.Choisie") && !(bool)V("BlackBox.1.Choisie"), "Énergie changée : 2e ligne en rouge");
            box.Update(Menu(("VIRTUAL ENERGY", 3), ("REPLACE BRAKES", 1)));
            Is(box.Chosen == "REPLACE BRAKES" && box.Top == names.Length - BlackBox.Rows, "Freins changés : la fenêtre descend jusqu'à la dernière ligne");
            Is((bool)V("BlackBox.7.Choisie") && (string)V("BlackBox.7.Nom") == "Remplacer les freins", "Freins en 7e ligne visible");
            Is((bool)V("BlackBox.Haut") && !(bool)V("BlackBox.Bas"), "Flèche du haut seulement");
            box.Update(Menu(("VIRTUAL ENERGY", 3), ("REPLACE BRAKES", 1), ("FL PRESS", 2)));
            Is(box.Chosen == "FL PRESS" && box.Top == names.Length - BlackBox.Rows, "Pression AvG visible : la fenêtre ne bouge pas");
            box.Update(Menu(("VIRTUAL ENERGY", 4), ("REPLACE BRAKES", 1), ("FL PRESS", 2)));
            Is(box.Chosen == "VIRTUAL ENERGY" && box.Top == 1, "Énergie au-dessus : la fenêtre remonte juste assez");
            // ▲ ▼ du volant : le curseur du dash bouge, s'arrête aux bouts, la fenêtre le suit.
            box.Move(-1);
            Is(box.Chosen == "DAMAGE" && box.Top == 0, "Monter : énergie puis dommages, fenêtre tout en haut");
            box.Move(-1);
            Is(box.Chosen == "DAMAGE", "Monter sur la 1re ligne : on y reste");
            for (int k = 0; k < 10; k++) box.Move(1);
            Is(box.Chosen == "FL PRESS" && box.Top == 4, "Descendre 10 fois : Pression AvG, la fenêtre descend juste assez");
            Is((bool)V("BlackBox.7.Choisie"), "Pression AvG en 7e ligne visible");
            for (int k = 0; k < 20; k++) box.Move(1);
            Is(box.Chosen == "REPLACE BRAKES" && box.Top == names.Length - BlackBox.Rows, "Descendre au bout : dernière ligne");
            int before = box.Top;
            box.Select(0);
            Is(box.Chosen == names[before] && box.Top == before - 1, "Toucher la 1re ligne visible la choisit et remonte d'une ligne");
            Is((string)V("BlackBox.Page") == "Arrêt aux stands" && (string)V("BlackBox.Message") == "", "Titre de la page, pas de message");
            // − + comme la black box du jeu : tour complet dans les deux sens, « Pneus » règle les 4 roues.
            JObject Line(string name, int current, params string[] choices) => new JObject
            {
                ["name"] = name, ["currentSetting"] = current, ["settings"] = new JArray(choices.Select(c => new JObject { ["text"] = c }))
            };
            string[] tyres = { "No Change", "Soft", "Medium", "Hard", "Wet", "INVALID" };
            var menu = new JArray(Line("TIRES:", 0, tyres), Line("FL TIRE:", 0, tyres), Line("FR TIRE:", 0, tyres), Line("RL TIRE:", 0, tyres), Line("RR TIRE:", 0, tyres),
                Line("VIRTUAL ENERGY:", 2, "98%", "99%", "100%"), Line("DAMAGE:", 0, "N/A"));
            int At(string name) => (int)menu.OfType<JObject>().First(l => PitMenu.Key(l) == name)["currentSetting"];
            Is(BlackBox.Step(menu, "TIRES", -1) && At("TIRES") == 4, "Pneus : moins depuis « Aucun changement » donne pluie (« INVALID » sauté)");
            Is(At("FL TIRE") == 4 && At("FR TIRE") == 4 && At("RL TIRE") == 4 && At("RR TIRE") == 4, "Pneus : les 4 roues suivent");
            Is(BlackBox.Step(menu, "TIRES", 1) && At("TIRES") == 0 && At("RR TIRE") == 0, "Pneus : plus depuis pluie revient à « Aucun changement »");
            var mixed = new JArray(Line("TIRES:", 0, "No Change", "Mixed", "Soft"));
            Is(BlackBox.Step(mixed, "TIRES", 1) && (int)mixed[0]["currentSetting"] == 2, "Pneus : « Mixte » jamais proposé par − +, comme les touches du jeu");
            Is(BlackBox.Step(menu, "FL TIRE", 1) && At("FL TIRE") == 1 && At("FR TIRE") == 0, "Une roue seule : les autres ne bougent pas");
            Is(BlackBox.Step(menu, "VIRTUAL ENERGY", 1) && At("VIRTUAL ENERGY") == 0, "Énergie : plus après le dernier choix revient au premier");
            Is(!BlackBox.Step(menu, "DAMAGE", 1), "Un seul choix : rien ne bouge");
            // Les 7 pages (BlackBoxPages.cs) : ◂ ▸ font le tour, chaque page ses boutons, comme la black box du jeu.
            var sent = new List<string>();
            var pages = new BlackBoxPages(box, id => { sent.Add(id); return null; });
            var pv = pages.Properties().ToDictionary(p => p.name, p => p.get);
            object PV(string name) => pv[name]();
            Is(pages.Page == BlackBoxPages.Stands, "Première page : Arrêt aux stands");
            pages.Turn(1);
            Is((string)PV("BlackBox.Page") == "Relatif" && (int)PV("BlackBox.PageNo") == 0, "Page suivante après Arrêt aux stands : Relatif (le tour)");
            pages.Turn(-1);
            Is((string)PV("BlackBox.Page") == "Relatif", "Le même appui reçu deux fois de suite (moins de 250 ms) : compté une fois");
            System.Threading.Thread.Sleep(300); pages.Turn(-1); System.Threading.Thread.Sleep(300); pages.Turn(-1);
            Is((string)PV("BlackBox.Page") == "Électronique", "Page précédente deux fois : Électronique");
            Is(pages.Presses.Contains("page précédente"), "Appuis notés");
            var car = new Sample { Fuel = 60, Energy = 80, MotorState = 2, Battery = 0.5, TC = 3, TCMax = 9, RearBrakeBias = 0.477, LapsDone = 3, Wheels = new Wheel[4],
                FrontCompound = "Medium", RearCompound = "Medium" };
            car.Wheels[0] = new Wheel { Wear = 0.99, Pressure = 122.7, Temp = 30, InnerIn = 33, InnerMid = 34, InnerOut = 35, Brake = 85.5 };
            car.Wheels[1] = new Wheel { Wear = 0.5, Off = true };
            var cv = new CourseView { FuelAvg5 = 3, FuelLastLap = 2.5, VeAvg5 = 4, VeLastLap = 5, LapTimeAvg10 = 120, RegenLevel = 2 };
            pages.Update(null, car, cv);
            Is((string)PV("BlackBox.1.Nom") == "Contrôle de traction" && (string)PV("BlackBox.1.Valeur") == "3" && (bool)PV("BlackBox.1.Choisie"), "Électronique : TC en 1re ligne, choisi");
            Is((string)PV("BlackBox.2.Nom") == "Répartition des freins" && (string)PV("BlackBox.2.Valeur") == "52.3:47.7", "Électronique : répartition avant:arrière");
            var peugeot = BlackBoxPages.Settings(new Sample { AntiSwayFront = 4, AntiSwayFrontMax = 15, AntiSwayRear = 0, AntiSwayRearMax = 15, Migration = 1, MigrationMax = 5,
                MotorMap = 10, MotorMapMax = 10, MotorState = 2, Regen = 999, RegenSettingLevel = 3 }, null).ToDictionary(x => x.Key, x => x.Value);
            foreach (var cls in new[] {"LMP2", "LMP2 WEC", "LMP2_ELMS", "ELMS LMP2", "LMP3"})
            {
                var proto = BlackBoxPages.Settings(new Sample { Class = cls, AntiSwayFrontMax = 15, AntiSwayRearMax = 15, TCMax = 8 }, null);
                Is(proto.All(x => x.Key != "FrontARB" && x.Key != "RearARB") && proto.Any(x => x.Key == "TC"), "ARB non réglable : " + cls);
            }
            Is(peugeot["FrontARB"] == "P4" && peugeot["RearARB"] == "Detached" && peugeot["Migration"] == "2.0% F" && peugeot["MotorMap"] == "200kW" && peugeot["Regen"] == "60kW",
                "Électronique : textes du jeu (ARB, migration, carto, recharge)");
            Is((string)PV("BlackBox.3.Nom") == "Niveau de recharge" && (string)PV("BlackBox.4.Nom") == "", "Électronique : seulement les réglages de la voiture");
            pages.Move(1); pages.Change(1); pages.Change(-1);
            System.Threading.Thread.Sleep(300);
            Is(sent.SequenceEqual(new[] { "Bias.Forward", "Bias.Rearward" }), "Électronique : − + passent par le moteur de commandes");
            pages.Turn(-1);
            Is((string)PV("BlackBox.1.Nom") == "◂ ▸  Virtual Energy" && (string)PV("BlackBox.1.Valeur") == "80%", "Carburant : Virtual Energy d'abord");
            Is((string)PV("BlackBox.4.Nom") == "Pousser" && (string)PV("BlackBox.4.C1") == "16.0" && (string)PV("BlackBox.4.C2") == "32 mins" && (string)PV("BlackBox.4.C3") == "5.00%", "Carburant : pousser");
            car.Energy = 0; pages.Update(null, car, cv);
            Is((string)PV("BlackBox.1.Valeur") == "0%" && (string)PV("BlackBox.4.C1") == "0.0", "VE vide : reste VE et autonomie zéro");
            car.Energy = 80; pages.Update(null, car, cv);
            pages.Change(1);
            Is((string)PV("BlackBox.1.Nom") == "◂ ▸  Carburant" && (string)PV("BlackBox.1.Valeur") == "60.00L", "Carburant : − + passent au carburant");
            car.Battery = 0; pages.Update(null, car, cv);
            Is((string)PV("BlackBox.7.Nom") == "Batterie" && (string)PV("BlackBox.7.Valeur") == "0%", "Batterie vide : zéro affiché");
            car.Battery = double.NaN; pages.Update(null, car, cv);
            Is((string)PV("BlackBox.7.Valeur") == "-", "Batterie invalide : tiret");
            car.Battery = 0.5; pages.Update(null, car, cv);
            pages.Move(-1);
            Is((string)PV("BlackBox.2.Valeur") == "+1 Tours  ▴▾" && (string)PV("BlackBox.4.Nom") == "Objectif" && (string)PV("BlackBox.4.C1") == "21.0", "Carburant : ▲ un tour de plus à sauver");
            Is((string)PV("BlackBox.5.Nom") == "Moyenne  ⚠", "Carburant : estimation trop courte signalée");
            pages.Move(1); pages.Move(1);
            Is((string)PV("BlackBox.2.Valeur") == "Aucun  ▴▾", "Carburant : ▼ jusqu'à « Aucun », pas en dessous");
            for (int i = 0; i < 7; i++) pages.Move(-1);
            Is((string)PV("BlackBox.2.Valeur") == "+5 Tours  ▴▾", "Carburant : +5 tours au plus, comme le jeu");
            System.Threading.Thread.Sleep(300);
            pages.Turn(-1);
            // With a lost neighbour and no catalogue, the surviving wheel's compound is not proved.
            Is((string)PV("BlackBox.Pneus.AVG.Gomme") == "" && (string)PV("BlackBox.Pneus.AVG.GommeCouleur") == "#FF9DAEC2",
                "Pneus : gomme inconnue et couleur neutre sans correspondance fiable");
            // Explicit per-wheel identification (catalogue): the surviving wheel still has its own medium compound.
            car.WheelCompounds = new[] { "Medium", null, "Medium", "Medium" };
            pages.Update(null, car, cv);
            Is((string)PV("BlackBox.Pneus.AVG.Usure") == "99%" && (string)PV("BlackBox.Pneus.AVG.Gomme") == "M" && (string)PV("BlackBox.Pneus.AVG.Pression") == "122.7kPa"
                && (string)PV("BlackBox.Pneus.AVG.Temp") == "31.8°C" && (string)PV("BlackBox.Pneus.Jeux") == "∞ Pneus", "Pneus : usure, gomme, pression, température, jeux");
            Is((double)PV("BlackBox.Pneus.AVG.Reste") == 99.0 && (string)PV("BlackBox.Pneus.AVG.GommeCouleur") == "#FFFFD400", "Pneus : anneau qui s'use, medium en jaune");
            Is((string)PV("BlackBox.Pneus.AVD.Etat") == "Perdue" && (string)PV("BlackBox.Pneus.AVD.Couleur") == "#FFE83A4C", "Pneus : roue perdue en rouge");
            System.Threading.Thread.Sleep(300);
            pages.Turn(-1);
            Is((string)PV("BlackBox.1.Nom") == "◂ ▸  Delta" && (string)PV("BlackBox.3.Nom") == "▴ ▾  Timing" && (string)PV("BlackBox.4.Nom") == "Meilleur", "Chrono : Delta et Timing d'abord");
            pages.Change(1); pages.Move(1);
            car.LapsDone = 4; car.LastSector1 = 30; car.LastSector2 = 65; car.LastLap = 100;
            pages.Update(null, car, cv);
            Is((string)PV("BlackBox.1.Nom") == "◂ ▸  Secteur" && (string)PV("BlackBox.4.Nom") == "Dernier" && (string)PV("BlackBox.4.C2") == "1:05.000", "Chrono : Secteur, Relatif, temps à la fin de chaque secteur");
            pages.Change(1);
            Is((string)PV("BlackBox.4.C3") == "0:35.000", "Chrono : Split, temps de chaque secteur");
            Is(BlackBoxPages.Short("Nathan Boulanger") == "N Boulanger" && BlackBoxPages.Badge("Hypercar").badge == "HY", "Relatif : nom court et catégorie");
            Is(BlackBoxPages.Badge("LMP2 ELMS").color != BlackBoxPages.Badge("LMP2").color && BlackBoxPages.Badge("LMGT3").badge == "GT3" && BlackBoxPages.Badge("GTE").badge == "GTE"
                && BlackBoxPages.Badge("LMP3").badge == "P3", "Relatif : toutes les catégories de LMU");
            // Watched.cs : rien n'est calculé pour un écran fermé ; il compte comme ouvert dès qu'il lit une propriété.
            var screen = new Watched(); bool closed = !screen.Now; screen.Wrap(() => 1)();
            Is(closed && screen.Now, "Écran : fermé au départ, ouvert dès qu'il lit");
            foreach (var failure in failures) Console.WriteLine("ÉCHEC Black box : " + failure);
            if (failures.Count == 0) Console.WriteLine("OK    Black box : ligne choisie, défilement et noms");
            return failures.Count == 0;
        }

        // The recorder's format (Tape.cs): each copy rebuilt exactly from the one before and its changes.
        static bool Recorder()
        {
            var random = new Random(7);
            byte[] before = null, now = new byte[4096], copy = new byte[4096];
            for (int round = 0; round < 200; round++)
            {
                now = (byte[])now.Clone();
                for (int k = random.Next(0, 60); k > 0; k--) now[random.Next(now.Length)] = (byte)random.Next(256);
                Tape.Apply(copy, Tape.Delta(before, now));
                if (!copy.SequenceEqual(now)) { Console.WriteLine($"ÉCHEC Enregistreur : copie {round} mal refaite"); return false; }
                before = now;
            }
            Console.WriteLine("OK    Enregistreur : 200 copies refaites à l'identique");
            return true;
        }

        // What the plugin sends to the fiche mémo: the same laps and stops as the day the session was driven.
        static void Session(Fixture f, Run run, Report r)
        {
            r.Is(run.Sessions.Count == 1, $"Une séance attendue, {run.Sessions.Count} obtenue(s)");
            var s = run.Sessions.FirstOrDefault();
            if (s == null) return;
            r.Is(s.Track == f.Track && s.Car == f.Car && s.Class == f.Class, $"Circuit, voiture, catégorie : {s.Track} · {s.Car} · {s.Class}");
            r.Is(s.Laps.Count == f.Laps.Count, $"Tours : attendu {f.Laps.Count}, obtenu {s.Laps.Count}");
            foreach (var (want, got) in f.Laps.Zip(s.Laps, (a, b) => (a, b)))
            {
                string at = $"Tour {want.N}";
                r.Is(got.N == want.N, $"{at} : numéro {got.N}");
                r.Near(want.T ?? 0, got.Time, 0.002, at + " temps");
                r.Near(want.S1, got.S1, 0.002, at + " S1");
                r.Near(want.S2, got.S2, 0.002, at + " S2");
                r.Near(want.S3, got.S3, 0.002, at + " S3");
                r.Is(got.Pit == want.Pit, $"{at} : stands {got.Pit}");
                r.Near(want.Fuel, got.Fuel, 0.01, at + " carburant");
                r.Near(want.Ve, got.Energy, 0.01, at + " énergie");
                // A lap ends between two readings (ten a second): up to a tenth of a second of the lap before or after falls in it.
                int index = f.Laps.IndexOf(want);
                double Neighbour(int i) => Math.Max(want.Wear[i], Math.Max(index > 0 ? f.Laps[index - 1].Wear[i] : 0, index + 1 < f.Laps.Count ? f.Laps[index + 1].Wear[i] : 0));
                for (int i = 0; i < 4; i++) r.Near(want.Wear[i], got.Wear[i], 0.01 + 0.001 * Neighbour(i), at + " usure " + "AVG AVD ARG ARD".Split(' ')[i]);
                if (!want.Pit || got.Temp[0] > 0) r.Near(want.Temp, got.Temp[0], 0.05, at + " température pneu");
                r.Near(want.Kpa, got.Pressure[0], 0.05, at + " pression");
                r.Is(got.Compound == want.Compound, $"{at} : gomme {got.Compound}");
                r.Near(want.TrackTemp, got.TrackTemp, 0.05, at + " piste °C");
                r.Near(want.Rain, got.Rain, 0.005, at + " pluie");
                r.Near(want.Wet, got.Wet, 0.01, at + " humidité");
                r.Near(want.Top, got.Top, 0.15, at + " vitesse max");
            }
            r.Is(s.Stops.Count == f.Stops.Count, $"Arrêts : attendu {f.Stops.Count}, obtenu {s.Stops.Count}");
            foreach (var (want, got) in f.Stops.Zip(s.Stops, (a, b) => (a, b)))
            {
                string at = $"Arrêt du tour {want.Lap}";
                r.Is(got.Lap == want.Lap, $"{at} : noté au tour {got.Lap}");
                r.Near(want.Lane, got.Lane, 0.25, at + " voie");
                r.Near(want.Stopped, got.Stationary, 0.25, at + " arrêté");
                r.Near(want.Fuel, got.Fuel, 0.1, at + " carburant mis");
                r.Near(want.Ve, got.Energy, 0.1, at + " énergie mise");
                r.Is(got.Tyres == want.Tyres, $"{at} : {got.Tyres} pneus changés au lieu de {want.Tyres}");
            }
            r.Is(s.Trace?.N == f.TraceLap, $"Trace du meilleur tour : tour {s.Trace?.N} au lieu de {f.TraceLap}");
            r.Is(s.Expert != null, "Chiffres expert de la séance absents");
        }

        // Our own calculations (Computed.cs): optimal lap, micro-sectors, rejoin after a stop.
        static void Computed(Fixture f, Run run, Report r)
        {
            var clean = f.Laps.Where(l => l.S1 > 0 && l.S2 > 0 && l.S3 > 0 && !l.Invalid).ToList();
            double optimal = Math.Round(clean.Min(l => l.S1.Value) + clean.Min(l => l.S2.Value) + clean.Min(l => l.S3.Value), 3);
            r.Near(optimal, run.Optimal, 0.002, "Tour optimal (meilleurs secteurs)");
            double best = f.Laps.Where(l => l.T > 0 && !l.Pit).Min(l => l.T.Value);
            r.Is(run.MicroOptimal.HasValue && Math.Abs(run.MicroOptimal.Value - best) < 3, $"Micro-secteurs : optimal {run.MicroOptimal} pour un meilleur tour de {best}");
            if (f.Stops.Count > 0)
            {
                var stop = f.Stops[0];
                r.Is(run.RejoinLoss > stop.Stopped && run.RejoinLoss < stop.Lane + stop.Stopped + 10, $"Sortie des stands : temps perdu {run.RejoinLoss} (arrêt {stop.Stopped} s, voie {stop.Lane} s)");
                r.Is(run.RejoinPlace >= 1 && run.RejoinPlace <= 4, $"Sortie des stands : place {run.RejoinPlace} sur 4");
            }
            var c = run.LastCourse;
            r.Is(c != null && c.Track == f.Track && c.Car == f.Car, "Chiffres de course : circuit et voiture");
        }

        // The mur: the plugin's messages through the room (the site's code), then into the dash in SimHub.
        static readonly string[] Inputs = { "Mur.Entrees." };

        static void Wall(Fixture f, Run run, string outDir, Report r)
        {
            r.Is(run.Messages.Count > 0, "Aucun message pour le mur");
            if (run.Messages.Count == 0) return;
            string plugin = Path.Combine(outDir, f.File + ".plugin.jsonl"), room = Path.Combine(outDir, f.File + ".room.jsonl");
            string bridge = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "room-bridge.mjs"));
            if (!File.Exists(bridge)) bridge = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "room-bridge.mjs"));
            var p = Process.Start(new ProcessStartInfo("node", $"\"{bridge}\" \"{plugin}\" \"{room}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false });
            string err = p.StandardError.ReadToEnd();
            p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            r.Is(p.ExitCode == 0, "Salon (room-bridge.mjs) : " + err.Trim());
            if (p.ExitCode != 0) return;

            var wall = new Wall();
            long now = 0;
            Tape.Clock = () => DateTimeOffset.FromUnixTimeMilliseconds(now).LocalDateTime;
            int errors = 0;
            try
            {
                var lines = File.ReadAllLines(room);
                int index = 0;
                foreach (var line in lines)
                {
                    // The wall halfway through the session too, car on track (for the picture, dash-render.mjs).
                    if (index++ == lines.Length / 2)
                        File.WriteAllText(Path.Combine(outDir, f.File + ".mur-milieu.json"), JsonConvert.SerializeObject(WallFields.All.ToDictionary(x => x.Name, x => x.Get(wall.View)), Formatting.Indented));
                    var item = JObject.Parse(line);
                    now = (long)item["at"];
                    bool whole = wall.Hear((string)item["message"]);
                    if (!whole) r.Is(false, $"Mur : changement sans base à {now}");
                    if (wall.LastError != null && errors++ < 5) r.Is(false, "Mur : " + wall.LastError.GetType().Name + " " + wall.LastError.Message + " " + wall.LastError.StackTrace?.Split('\n').FirstOrDefault()?.Trim());
                }
                var v = wall.View;
                File.WriteAllText(Path.Combine(outDir, f.File + ".mur.json"), JsonConvert.SerializeObject(WallFields.All.ToDictionary(x => x.Name, x => x.Get(v)), Formatting.Indented));
                r.Is(v.Live, $"Mur : pas « en direct » ({v.Status})");
                r.Is(v.Track == f.Track, $"Mur : circuit « {v.Track} »");
                r.Is(v.Class != null, "Mur : catégorie vide");
                var last = f.Laps.Last(l => l.T > 0);
                string lap = (int)(last.T.Value / 60) + ":" + (last.T.Value - (int)(last.T.Value / 60) * 60).ToString("00.000", Fr);
                r.Is(v.LastLap == lap, $"Mur : dernier tour « {v.LastLap} » au lieu de « {lap} »");
                r.Is(v.Standing.Count(x => x.Visible) == 4, $"Mur : {v.Standing.Count(x => x.Visible)} lignes au classement de la catégorie au lieu de 4");
                r.Is(v.Standing.Count(x => x.Visible && x.Us) == 1, "Mur : notre voiture absente du classement");
                // The mur des stands on the PC alone (LocalRoom) shows the same as through the site's room, inputs aside
                // (the room passes our car's frames ten times a second, the PC its reading of the moment).
                var viaSite = WallFields.All.ToDictionary(x => x.Name, x => JsonConvert.SerializeObject(x.Get(v)));
                var solo = WallFields.All.ToDictionary(x => x.Name, x => JsonConvert.SerializeObject(x.Get(run.Solo.View)));
                File.WriteAllText(Path.Combine(outDir, f.File + ".mur-solo.json"), JsonConvert.SerializeObject(WallFields.All.ToDictionary(x => x.Name, x => x.Get(run.Solo.View)), Formatting.Indented));
                var differ = viaSite.Keys.Where(k => viaSite[k] != solo[k] && !Inputs.Any(k.Contains)).ToList();
                r.Is(differ.Count == 0, "Mur solo différent du mur par le site : " + string.Join(", ", differ.Take(8).Select(k => $"{k} {solo[k]} au lieu de {viaSite[k]}")));
                // The mur's page (WallServer.cs) answers /vue with this wall, as the window and a tablet read it.
                var local = run.Solo.View;
                r.Is(local.FullStanding.Count(x => x.Us) == 1, "V7 : une seule voiture pilote dans le classement");
                var own = local.FullStanding.FirstOrDefault(x => x.Us);
                if (own != null && local.EnergyLabel != "CARBURANT" && local.EnergyFill.HasValue)
                    r.Is(own.TankValue.HasValue && Math.Abs(own.TankValue.Value-local.EnergyFill.Value*100)<0.02, "V7 : VE pilote identique au bandeau");
                r.Is(local.FullStanding.Where(x => !x.Us).All(x => !x.TankValue.HasValue), "V7 : aucune VE adversaire inventée sans API");
                r.Is(local.FullStanding.All(x => x.Compounds.Length == 4), "V7 : quatre composés par voiture");
                r.Is(Math.Abs(BlackBoxPages.TyreTemperature(55.7,37.3,37.3,37.3)-47.236)<0.01, "V7 : formule pneus Black Box");
                var server = new WallServer(() => new { vue = local, profil = "Sec" }, (x, y, w, h) => { }, traffic: () => new { length = 1000, dist = 950, me = 17, cars = new[] { new[] { 17, 950 }, new[] { 24, 50 } } });
                server.Start();
                r.Is(server.Running, "Page du mur : serveur pas lancé (" + server.Error + ")");
                if (server.Running)
                    try
                    {
                        using (var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(5) })
                        {
                            string json = http.GetStringAsync(server.LocalUrl + "vue").GetAwaiter().GetResult();
                            File.WriteAllText(Path.Combine(outDir, f.File + ".vue.json"), json);
                            var page = JObject.Parse(json);
                            r.Is((string)page["vue"]?["Track"] == f.Track, "Page du mur : circuit « " + (string)page["vue"]?["Track"] + " »");
                            r.Is((string)page["vue"]?["LastLap"] == lap, "Page du mur : dernier tour « " + (string)page["vue"]?["LastLap"] + " »");
                            r.Is((string)page["profil"] == "Sec", "Page du mur : profil absent");
                            var traffic = JObject.Parse(http.GetStringAsync(server.LocalUrl + "traffic").GetAwaiter().GetResult());
                            r.Is((int?)traffic["me"] == 17 && (traffic["cars"] as JArray)?.Count == 2, "V7 : flux trafic séparé");
                        }
                    }
                    catch (Exception e) { r.Is(false, "Page du mur : " + e.Message); }
                    finally { server.Stop(); }
            }
            finally { Tape.Clock = null; }
        }
    }
}
