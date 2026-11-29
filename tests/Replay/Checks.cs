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

        public static bool RunAll(List<string> fixtures, string outDir)
        {
            bool allOk = Recorder() & BlackBoxLines() & ProfileCommands() & SessionQueue() & PenaltyAndCartography() & RacingDeckCommands() & Consolidation.RunAll() & RotaryChecks.Run() & DisplayChecks.Run() & RaceDashTelemetry() & RaceDashConsumption() & RaceDashClock() & RaceDashV48();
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
                Session(f, run, report);
                Computed(f, run, report);
                Wall(f, run, outDir, report);
                Console.WriteLine($"{(report.Failures.Count == 0 ? "OK   " : "ÉCHEC")} {f.Name} : {report.Passed} vérifications, {report.Failures.Count} écart(s), {run.Frames} lectures, {watch.Elapsed.TotalSeconds:0.0} s");
                foreach (var failure in report.Failures.Take(40)) Console.WriteLine("      " + failure);
                if (report.Failures.Count > 40) Console.WriteLine($"      … et {report.Failures.Count - 40} autres");
                allOk &= report.Failures.Count == 0;
            }
            return allOk;
        }

        static bool RaceDashConsumption()
        {
            var laps=new List<LiveLap> {
                new LiveLap{N=1,Time=30,Fuel=1,Energy=1},new LiveLap{N=2,Time=120,Fuel=3,Energy=4},
                new LiveLap{N=3,Time=120,Fuel=3,Energy=4},new LiveLap{N=4,Time=140,Pit=true,Fuel=1,Energy=1},
                new LiveLap{N=5,Time=120,Fuel=5,Energy=6},new LiveLap{N=6,Time=120,Fuel=4,Energy=5} };
            var stops=new List<LiveStop>{new LiveStop{Lap=4}};
            var a=RaceDashFeed.Consumption(laps,stops,0,0,0);
            bool ok=a.FuelN==1&&a.Fuel==4&&a.Ve==5&&a.FuelProvisional;
            laps.Add(new LiveLap{N=7,Time=120,Fuel=6,Energy=7});
            var b=RaceDashFeed.Consumption(laps,stops,0,0,0);
            ok &= b.FuelN==2&&b.Fuel==5&&b.Ve==6&&!b.FuelProvisional;
            var c=RaceDashFeed.Consumption(laps,stops,7,0,0);ok &= c.Fuel==null;
            var d=RaceDashFeed.Consumption(laps,stops,0,.3,.3);ok &= d.Fuel==null;
            Console.WriteLine(ok?"OK Race Dash consommation : relais, météo, changement pilote":"ÉCHEC Race Dash consommation");
            return ok;
        }

        static bool RaceDashClock()
        {
            var c=new RaceDashFeed.DashClock();
            var s=new Sample{LapsDone=1,ET=100,IntoLap=0,Sector=1};
            c.Update(s,null);
            s.ET=130;s.IntoLap=30;s.Sector=2;s.Invalid=true;c.Update(s,null);
            bool ok=c.Invalid&&c.Current[0]==30 && RaceDashFeed.HybridFlow(2)=="deploy" && RaceDashFeed.HybridFlow(3)=="regen" && RaceDashFeed.HybridFlow(1)=="idle" && RaceDashFeed.HybridFlow(0)=="unknown";
            s.ET=165;s.IntoLap=65;s.Sector=0;s.Invalid=false;c.Update(s,null);
            ok &= c.Invalid&&c.Current[1]==35;
            s.ET=199.9;s.IntoLap=99.9;c.Update(s,null);
            s.ET=200.1;s.IntoLap=.1;s.LapsDone=2;s.Sector=1;s.LastLap=-1;c.Update(s,null);
            ok &= c.LastInvalid&&c.LastApprox&&Math.Abs(c.Last.Value-100)<.001&&c.Best==null&&c.Previous[2].HasValue;
            s.ET=300.1;s.IntoLap=.1;s.LapsDone=3;s.LastLap=100;s.LastSector1=30;s.LastSector2=65;c.Update(s,null);
            ok &= !c.LastInvalid&&c.Best==100&&c.Previous[2]==35;
            Console.WriteLine(ok?"OK Race Dash chrono invalide et secteurs":"ÉCHEC Race Dash chrono");return ok;
        }

        // V4.8 : la voiture (catégorie, hybride, électronique) ne dépend plus d'une trame ; kW centralisés ; chrono officiel en retard.
        static bool RaceDashV48()
        {
            int errors = 0;
            void Is(bool ok, string what) { if (!ok) { errors++; Console.WriteLine("ÉCHEC Race Dash V4.8 : " + what); } }
            Wheel[] W() => Enumerable.Range(0,4).Select(i=>new Wheel { Temp=85, InnerIn=85, InnerMid=85, InnerOut=85, Wear=.9, Brake=500, Pressure=165 }).ToArray();
            // Toyota GR010 as read on Nathan's PC (journal 29/11 23:43): class « Hyper », TC 7/11, map 3/10, no ABS, ARB.
            var s = new Sample { Realtime=true, Car="Toyota GR010", Class="Hyper", Track="Paul Ricard", Driver="Nathan", Session=10, Id=7,
                TC=7, TCMax=11, TCSlip=9, TCSlipMax=11, TCCut=6, TCCutMax=11, ABS=0, ABSMax=0, MotorMap=3, MotorMapMax=10,
                Migration=0, MigrationMax=5, AntiSwayFront=1, AntiSwayFrontMax=5, AntiSwayRear=0, AntiSwayRearMax=5, RearBrakeBias=.481,
                Battery=.902, MotorState=2, Energy=97, Fuel=67, FuelCapacity=110, Wheels=W(), Gear=4, EngineRpm=7000, EngineMaxRpm=8000, MaxGears=7, LapsDone=3, ET=500 };
            var dash = new RaceDashFeed();
            JObject Pub(Sample x) { dash.Publish(x,null,null,null,null,null,true); return JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(dash.Read())); }
            var a = Pub(s);
            string Caps(JObject f) => string.Join(",", f["car"]["capabilities"].Select(x=>(string)x));
            Is((string)a["car"]["cls"]=="LMH" && (bool)a["car"]["hybrid"], "Toyota : LMH hybride");
            Is(Caps(a)=="tc,cut,slip,map,arbF,arbR,migration,bb", "Toyota : électronique " + Caps(a));
            Is((string)a["elec"]["mapText"]=="60 kW" && (string)a["hyb"]["mapText"]=="60 kW" && (double?)a["elec"]["arbR"]==0, "Toyota : 3/10 = 60 kW, ARB AR 0 est une valeur");
            Is(Math.Abs((double)a["hyb"]["soc"]-90.2)<.01 && (string)a["hyb"]["flow"]=="deploy", "Toyota : 90 % en décharge");
            // Motor state 0 and ranges at 0 for a moment (telemetry hiccup): same car, same boxes, values « — ».
            var hiccup = s; hiccup.MotorState=0; hiccup.MotorMapMax=0; hiccup.TCMax=0; hiccup.Battery=0; hiccup.ET=500.1;
            var b = Pub(hiccup);
            Is((bool)b["car"]["hybrid"] && Caps(b)==Caps(a) && b["hyb"].Type==JTokenType.Object, "Toyota état moteur 0 : reste hybride, mêmes cases");
            Is(b["elec"]["tc"].Type==JTokenType.Null && b["elec"]["mapText"].Type==JTokenType.Null && b["hyb"]["soc"].Type==JTokenType.Null && (string)b["hyb"]["flow"]=="unknown",
                "Toyota état moteur 0 : valeurs indisponibles, jamais 0 %");
            Is(Telemetry.Cartography(hiccup)=="—" && Telemetry.Cartography(s)=="60 kW", "Stream Deck / Black Box : même conversion");
            var stopped = s; stopped.MotorState=0; stopped.ET=500.2;
            Is(Telemetry.Cartography(stopped)=="60 kW", "Stream Deck : Toyota moteur inactif = toujours 60 kW");
            // Driver change keeps the car; garage then out again keeps the best lap of the session.
            var bmw = new Sample { Realtime=true, Car="BMW M Hybrid V8", Class="Hyper", Track="Spa", Driver="A", Session=10, Id=1, MotorMap=3, MotorMapMax=5, MotorState=0, Wheels=W(), TCMax=11, TC=4, RearBrakeBias=.45, ET=10 };
            Is(Telemetry.Cartography(bmw)=="30 kW" && CarIdentity.Class(bmw)=="LMDH", "BMW LMDh : 3/5 = 30 kW même moteur à 0");
            var d2 = new RaceDashFeed(); d2.Publish(bmw,null,null,null,null,null,true);
            var fb = JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(d2.Read()));
            Is((bool)fb["car"]["hybrid"] && (string)fb["elec"]["mapText"]=="30 kW", "BMW : hybride par son modèle");
            // Thermal LMH, GT3, GTE, LMP2, LMP3.
            var glick = new Sample { Car="Glickenhaus SCG 007", Class="Hyper", MotorMapMax=10, MotorMap=4 };
            Is(CarIdentity.KnownHybrid(glick)==false && CarIdentity.Class(glick)=="LMH" && Telemetry.Cartography(glick)=="4", "LMH thermique : pas de kW");
            var cc = new CarCapabilities();
            cc.Observe(new Sample { Car="Ferrari 296 LMGT3", Class="GT3", TCMax=12, ABSMax=12, MotorMapMax=8, RearBrakeBias=.4 });
            Is(!cc.Hybrid && !cc.Has("map") && cc.Has("abs") && cc.Has("tc"), "GT3 : ABS et TC, pas de case Carto");
            cc.Observe(new Sample { Car="Aston Martin Vantage GTE", Class="GTE", TCMax=11, ABSMax=11, MotorMapMax=2, MotorMap=1 });
            Is(!cc.Has("map") && cc.Cls=="GTE", "GTE : pas de case Carto");
            cc.Observe(new Sample { Car="Oreca 07", Class="LMP2_ELMS", TCMax=11, MotorMapMax=1, MotorMap=1 });
            Is(cc.Has("map") && cc.MapText(new Sample { MotorMap=1, MotorMapMax=1 })=="COURSE" && !cc.Has("abs"), "LMP2 : carto SC/COURSE, pas d'ABS");
            cc.Observe(new Sample { Car="Ligier JS P325", Class="LMP3", TCMax=11, ABSMax=11 });
            Is(cc.Cls=="LMP3" && cc.Has("abs") && !cc.Hybrid, "LMP3 : TC, ABS");
            Is(CarIdentity.Class(new Sample { Car="Peugeot 9x8 2024", Class="Hyper" })=="LMH" && CarIdentity.KnownHybrid(new Sample { Car="Peugeot 9x8 2024" })==true
                && CarIdentity.Class(new Sample { Car="Porsche 963", Class="Hyper" })=="LMDH" && CarIdentity.Class(new Sample { Car="Ferrari 499P Evo", Class="Hyper" })=="LMH", "versions de modèles");
            Is(CarIdentity.MapKw("LMH",10,10)==200 && CarIdentity.MapKw("LMDH",5,5)==50 && CarIdentity.MapKw("LMDH",0,5)==0 && CarIdentity.MapKw("LMH",11,12)==null && CarIdentity.MapKw("GT3",3,8)==null, "kW : bornes");
            // Clock: LMU counts the lap before writing its time. Never the previous lap's time.
            var c = new RaceDashFeed.DashClock();
            var t = new Sample { LapsDone=1, ET=100, IntoLap=0, Sector=1, LastLap=95 };
            c.Update(t,null);
            t.ET=150; t.IntoLap=50; t.Sector=2; c.Update(t,null);
            t.ET=199.95; t.IntoLap=99.95; t.Sector=0; c.Update(t,null);
            t.ET=200.05; t.IntoLap=.05; t.LapsDone=2; t.Sector=1; c.Update(t,null);            // LastLap still 95 (previous lap)
            Is(c.Last.HasValue && Math.Abs(c.Last.Value-100)<.01 && c.LastApprox && c.Best==null, "tour compté avant son temps : mesuré « ≈ 100 », jamais 95");
            t.ET=200.6; t.IntoLap=.6; t.LastLap=100.012; c.Update(t,null);                    // official arrives 0.5 s later
            Is(c.Last==100.012 && !c.LastApprox && c.Best==100.012, "temps officiel reçu en retard : remplace le mesuré, devient le meilleur");
            // invalid lap flag lingering after the line belongs to the old lap
            t.ET=210; t.IntoLap=10; t.Invalid=true; c.Update(t,null);
            t.ET=299.9; t.IntoLap=99.9; t.Invalid=true; c.Update(t,null);
            t.ET=300.0; t.IntoLap=.05; t.LapsDone=3; t.LastLap=99.5; t.Invalid=true; c.Update(t,null);
            Is(c.LastInvalid && c.Best==100.012, "tour invalide : chronométré, jamais meilleur");
            t.ET=300.5; t.IntoLap=.5; t.Invalid=true; c.Update(t,null);
            t.ET=302; t.IntoLap=2; t.Invalid=false; c.Update(t,null);
            Is(!c.Invalid, "drapeau invalide resté après la ligne : le nouveau tour reste valide");
            t.ET=399.9; t.IntoLap=99.9; c.Update(t,null);
            t.ET=400.0; t.IntoLap=.05; t.LapsDone=4; t.LastLap=99.0; c.Update(t,null);
            Is(!c.LastInvalid && c.Best==99.0 && c.BestBefore==100.012, "valide, invalide, valide : le meilleur suit les tours valides");
            // A pit lap is never the best.
            t.ET=405; t.IntoLap=5; t.InPits=true; c.Update(t,null);
            t.ET=480; t.IntoLap=80; t.InPits=false; c.Update(t,null);
            t.ET=480.1; t.IntoLap=.1; t.LapsDone=5; t.LastLap=80; c.Update(t,null);
            Is(c.LastPit && c.Best==99.0, "tour des stands : jamais meilleur");
            // Session restart resets.
            t.ET=10; t.LapsDone=0; t.IntoLap=10; c.Update(t,null);
            Is(c.Best==null && c.Completed==-1, "changement de séance : remise à zéro");
            // Feed: summary measured then official for the same lap; garage keeps the session's best.
            var feed = new RaceDashFeed();
            var p = s; p.LapsDone=1; p.ET=100; p.IntoLap=0; p.Sector=1; p.LastLap=0; p.InPits=false;
            JObject F(Sample x){ feed.Publish(x,null,null,null,null,null,false); return JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(feed.Read())); }
            F(p); p.ET=199.95; p.IntoLap=99.95; p.Sector=0; F(p);
            p.ET=200.05; p.IntoLap=.05; p.LapsDone=2; p.Sector=1; var f1=F(p);
            Is((bool?)f1["lapSummary"]?["approx"]==true && f1["lapSummary"]["d"].Type==JTokenType.Null, "résumé : mesuré sans écart");
            p.ET=200.5; p.IntoLap=.5; p.LastLap=100.1; var f2=F(p);
            Is((bool?)f2["lapSummary"]?["approx"]==false && (double?)f2["lapSummary"]["t"]==100.1 && (int?)f2["lapSummary"]["n"]==2, "résumé : officiel pour le même tour");
            var garage = p; garage.Garage=true; feed.Publish(garage,null,null,null,null,null,false);
            Is(Newtonsoft.Json.JsonConvert.SerializeObject(feed.Read()).Contains("\"nodata\":true"), "garage : pas de trame");
            p.ET=260; p.IntoLap=60; var f3=F(p);
            Is((double?)f3["times"]["best"]==100.1, "retour du garage : meilleur tour de la séance gardé");
            Console.WriteLine(errors==0?"OK    Race Dash V4.8 : Toyota, capacités par catégorie, kW partagés, chrono officiel en retard":"ÉCHEC Race Dash V4.8 : "+errors);
            return errors==0;
        }

        static bool RaceDashTelemetry()
        {
            var dash = new RaceDashFeed();
            var s = new Sample { Realtime=true, Car="BMW M Hybrid V8", Class="Hypercar", Track="Spa", Driver="Test",
                Gear=1, EngineRpm=7000, EngineMaxRpm=8000, MaxGears=7, MotorState=2, MotorMapMax=5, MotorMap=5,
                RearBrakeBias=.46, Energy=60, Fuel=45, FuelCapacity=80, TrackLimitsSteps=3, LimitsPerPoint=2, LimitsPerPenalty=10,
                Wheels=Enumerable.Range(0,4).Select(i=>new Wheel { Pressure=165, Temp=85, InnerIn=85, InnerMid=85, InnerOut=85, Wear=.9, Brake=500 }).ToArray() };
            var profile=JObject.Parse("{\"carId\":\"BMW M Hybrid V8\",\"ledColor\":[\"#FF0000FF\",\"#FF00FF00\",\"#00000000\",\"#FFFF0000\",\"#FFFFFF00\",\"#FF00FF00\"],\"redlineBlinkInterval\":100,\"emRedline2\":{\"1\":7800},\"ledRpm\":[{\"1\":[7635,6600,0,7428,6800,6600],\"2\":[7500,6100,6500,7200]}]}");
            JObject Read(JObject p) { dash.Publish(s,null,null,null,null,null,true,p); return JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(dash.Read())); }
            var a=Read(profile);
            bool ok=(double?)a["fast"]["maxRpm"]==7635 && (double?)a["fast"]["ledRpm"][2]==7428 && (double?)a["fast"]["ledRpm"][1]==0 && (double?)a["fast"]["ledRpm"][4]==6600 && (string)a["fast"]["ledColors"][1]=="transparent" && (string)a["fast"]["redlineColor"]=="#0000FF" && (int?)a["fast"]["blinkMs"]==100 && (double?)a["fast"]["redline2"]==7800 &&
                (double?)a["elec"]["bb"]>53.9 && (double?)a["tyres"]["w"][0]["pressure"]==165 &&
                (double?)a["sess"]["tl"]["steps"]==1.5 && (double?)a["sess"]["tl"]["per"]==5 &&
                (string)a["car"]["rpmSource"]=="Lovely" && (double?)a["car"]["brakeMax"]==850 && RaceDashFeed.BrakeReference("GT3")==750 && RaceDashFeed.BrakeReference("GTE")==750 && RaceDashFeed.BrakeReference("LMP2")==850 && RaceDashFeed.BrakeReference("LMP3")==null;
            s.Gear=2; var b=Read(profile);
            ok &= (double?)b["fast"]["maxRpm"]==7500;
            s.Car="Unknown"; s.Class="LMP3"; s.MotorState=0; s.Energy=0;
            var c=Read(null);
            ok &= (string)c["car"]["rpmSource"]=="LMU max" && (double?)c["fast"]["engineMax"]==8000 &&
                c["fast"]["ledRpm"].Count()==0 && (bool?)c["car"]["ve"]==false;
            Console.WriteLine(ok?"OK Race Dash: seuils miroir, rapport, pression, balance, limites, changement de voiture":"ÉCHEC Race Dash télémétrie");
            return ok;
        }

        sealed class DeckPitTransport : FmtCompanion.IPitTransport
        {
            public FmtCompanion.PitMenu Menu;
            public int Writes;
            public Task<FmtCompanion.PitMenu> Read(CancellationToken ct) => Task.FromResult(Menu.Copy());
            public Task Write(FmtCompanion.PitMenu menu, CancellationToken ct)
            {
                Menu = menu.Copy();
                Interlocked.Increment(ref Writes);
                return Task.CompletedTask;
            }
            public void Dispose() { }
        }

        static bool RacingDeckCommands()
        {
            var rows = new JArray(
                new JObject { ["name"] = "DRIVER:", ["currentSetting"] = 0, ["settings"] = new JArray("Pilote solo") },
                new JObject { ["name"] = "VIRTUAL ENERGY:", ["currentSetting"] = 100,
                    ["settings"] = new JArray(Enumerable.Range(0, 101).Select(n => n + "%")) });
            var menu = new FmtCompanion.PitMenu(rows.ToString());
            var commands = FmtCompanion.Commands.Create().ToDictionary(c => c.Name);
            var before = menu.Copy();
            commands["Driver.Cycle"].Apply(menu);
            bool ok = menu.SameSettings(before);
            ok &= FmtCompanion.PitService.RefuelRepeatSteps(TimeSpan.FromMilliseconds(299)) == 1
                && FmtCompanion.PitService.RefuelRepeatSteps(TimeSpan.FromMilliseconds(300)) == 5
                && FmtCompanion.PitService.RefuelRepeatSteps(TimeSpan.FromSeconds(1)) == 10
                && FmtCompanion.PitService.RefuelRepeatSteps(TimeSpan.FromSeconds(2)) == 25;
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
            var transport = new DeckPitTransport { Menu = before.Copy() };
            using (var service = new FmtCompanion.PitService(transport))
            {
                service.EnableWrites(true);
                service.Execute(commands["Driver.Cycle"], CancellationToken.None, 1).GetAwaiter().GetResult();
                ok &= service.State.Connected && service.State.Menu != null && transport.Writes == 0;
                int checks = 0;
                service.Execute(commands["Refuel.Previous"], CancellationToken.None, 1,
                    () => ++checks == 1).GetAwaiter().GetResult();
                ok &= checks == 2 && transport.Writes == 0 && transport.Menu.Value("VIRTUAL ENERGY:") == "100%";
            }
            Console.WriteLine((ok ? "OK    " : "ÉCHEC ") + "Racing : pilote unique sans perte du menu, pas natifs et annulation avant écriture.");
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
            ok &= Telemetry.PitRequestState(null) == -1
                && Telemetry.PitRequestState(new Sample { PitStateScoring = 0 }) == 0
                && Telemetry.PitRequestState(new Sample { PitStateScoring = 1 }) == 1
                && Telemetry.PitRequestState(new Sample { PitStateScoring = 2 }) == 0
                && Telemetry.PitRequestState(new Sample { PitStateScoring = 3 }) == 0
                && Telemetry.PitRequestState(new Sample { PitStateScoring = 4 }) == 0
                && Telemetry.PitRequestState(new Sample { PitStateScoring = 255 }) == -1;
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
                && Telemetry.Cartography(new Sample { MotorMap = 0, MotorMapMax = 1 }) == "SAFETY CAR"
                && Telemetry.Cartography(new Sample { MotorMap = 1, MotorMapMax = 1 }) == "COURSE";
            ok &= FmtCompanion.StopGoDisplay.Laps("YES (3)") == 3
                && FmtCompanion.StopGoDisplay.Laps("NON (1 tour)") == 1
                && FmtCompanion.StopGoDisplay.Laps("YES (10 seconds)") == -1
                && FmtCompanion.StopGoDisplay.Laps("NO") == -1;
            Console.WriteLine((ok ? "OK    " : "ÉCHEC ") + "Stream Deck : délai natif, estimation prudente, cartographies");
            return ok;
        }

        // The profiles' FMT adapter must preserve null as success, not treat it as a missing companion.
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
                && ProfileCommand.Send(null, "TC.Previous") == "FMT companion absent"
                && ProfileCommand.Send(_ => "Control Mapper pas prêt", "TC.Previous") == "Control Mapper pas prêt";
            Console.WriteLine((ok ? "OK    " : "ÉCHEC ") + "Profils : succès FMT, quatre commandes successives, erreurs conservées");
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
            Is((string)V("BlackBox.1.Nom") == "Dommages" && (string)V("BlackBox.2.Nom") == "Énergie Virtuelle:", "Noms du jeu en français");
            Is((string)V("BlackBox.5.Valeur") == "Aucun changement", "« No Change » écrit « Aucun changement »");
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
                MotorMap = 10, MotorMapMax = 10, MotorState = 2, Regen = 60 }, null).ToDictionary(x => x.Key, x => x.Value);
            Is(peugeot["FrontARB"] == "P4" && peugeot["RearARB"] == "Detached" && peugeot["Migration"] == "2.0% F" && peugeot["MotorMap"] == "200kW" && peugeot["Regen"] == "60kW",
                "Électronique : textes du jeu (ARB, migration, carto, recharge)");
            Is((string)PV("BlackBox.3.Nom") == "Niveau de recharge" && (string)PV("BlackBox.4.Nom") == "", "Électronique : seulement les réglages de la voiture");
            pages.Move(1); pages.Change(1); pages.Change(-1);
            System.Threading.Thread.Sleep(300);
            Is(sent.SequenceEqual(new[] { "Bias.Forward", "Bias.Rearward" }), "Électronique : − + passent par les commandes de FMT companion");
            pages.Turn(-1);
            Is((string)PV("BlackBox.1.Nom") == "◂ ▸  Virtual Energy" && (string)PV("BlackBox.1.Valeur") == "80%", "Carburant : Virtual Energy d'abord");
            Is((string)PV("BlackBox.4.Nom") == "Pousser" && (string)PV("BlackBox.4.C1") == "16.0" && (string)PV("BlackBox.4.C2") == "32 mins" && (string)PV("BlackBox.4.C3") == "5.00%", "Carburant : pousser");
            pages.Change(1);
            Is((string)PV("BlackBox.1.Nom") == "◂ ▸  Carburant" && (string)PV("BlackBox.1.Valeur") == "60.00L", "Carburant : − + passent au carburant");
            pages.Move(-1);
            Is((string)PV("BlackBox.2.Valeur") == "+1 Tours  ▴▾" && (string)PV("BlackBox.4.Nom") == "Objectif" && (string)PV("BlackBox.4.C1") == "21.0", "Carburant : ▲ un tour de plus à sauver");
            Is((string)PV("BlackBox.5.Nom") == "Moyenne  ⚠", "Carburant : estimation trop courte signalée");
            pages.Move(1); pages.Move(1);
            Is((string)PV("BlackBox.2.Valeur") == "Aucun  ▴▾", "Carburant : ▼ jusqu'à « Aucun », pas en dessous");
            for (int i = 0; i < 7; i++) pages.Move(-1);
            Is((string)PV("BlackBox.2.Valeur") == "+5 Tours  ▴▾", "Carburant : +5 tours au plus, comme le jeu");
            System.Threading.Thread.Sleep(300);
            pages.Turn(-1);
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

        // What the plugin sends to the fiches combo: the same laps and stops as the day the session was driven.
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
                        File.WriteAllText(Path.Combine(outDir, f.File + ".mur-milieu.json"), JsonConvert.SerializeObject(WallProperties.All.ToDictionary(x => x.Name, x => x.Get(wall.View)), Formatting.Indented));
                    var item = JObject.Parse(line);
                    now = (long)item["at"];
                    bool whole = wall.Hear((string)item["message"]);
                    if (!whole) r.Is(false, $"Mur : changement sans base à {now}");
                    if (wall.LastError != null && errors++ < 5) r.Is(false, "Mur : " + wall.LastError.GetType().Name + " " + wall.LastError.Message + " " + wall.LastError.StackTrace?.Split('\n').FirstOrDefault()?.Trim());
                }
                var v = wall.View;
                File.WriteAllText(Path.Combine(outDir, f.File + ".mur.json"), JsonConvert.SerializeObject(WallProperties.All.ToDictionary(x => x.Name, x => x.Get(v)), Formatting.Indented));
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
                var viaSite = WallProperties.All.ToDictionary(x => x.Name, x => JsonConvert.SerializeObject(x.Get(v)));
                var solo = WallProperties.All.ToDictionary(x => x.Name, x => JsonConvert.SerializeObject(x.Get(run.Solo.View)));
                File.WriteAllText(Path.Combine(outDir, f.File + ".mur-solo.json"), JsonConvert.SerializeObject(WallProperties.All.ToDictionary(x => x.Name, x => x.Get(run.Solo.View)), Formatting.Indented));
                var differ = viaSite.Keys.Where(k => viaSite[k] != solo[k] && !Inputs.Any(k.Contains)).ToList();
                r.Is(differ.Count == 0, "Mur solo différent du mur par le site : " + string.Join(", ", differ.Take(8).Select(k => $"{k} {solo[k]} au lieu de {viaSite[k]}")));
                // The mur's page (WallServer.cs) answers /vue with this wall, as the window and a tablet read it.
                var server = new WallServer(() => new { vue = run.Solo.View, profil = "Sec" }, (x, y, w, h) => { });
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
                        }
                    }
                    catch (Exception e) { r.Is(false, "Page du mur : " + e.Message); }
                    finally { server.Stop(); }
            }
            finally { Tape.Clock = null; }
        }
    }
}
