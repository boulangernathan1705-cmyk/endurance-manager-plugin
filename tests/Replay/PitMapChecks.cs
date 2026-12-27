using System.Linq;
using System;
using Newtonsoft.Json.Linq;
using System.Text;
namespace EnduranceManager.SimHub.Replay
{
    static class PitMapChecks
    {
        public static bool Run()
        {
            var b=new byte[LmuMemory.Size];
            void I(int p,int v)=>Buffer.BlockCopy(BitConverter.GetBytes(v),0,b,p,4);
            void D(int p,double v)=>Buffer.BlockCopy(BitConverter.GetBytes(v),0,b,p,8);
            I(LmuMemory.ScoringInfo+104,4);
            string[] names={"Hypercar","LMP2 ELMS","LMP3","LMGT3"};
            for(int i=0;i<4;i++)
            {
                int p=LmuMemory.VehScoring+i*LmuMemory.VehSize;
                I(p,42+i); D(p+104,100+i); D(p+264,20+i); D(p+272,4); D(p+280,80+i); D(p+288,10);
                var str=Encoding.UTF8.GetBytes(names[i]); Buffer.BlockCopy(str,0,b,p+200,str.Length);
                b[p+197]=(byte)(i==0?0:1); b[p+198]=(byte)(i==1?1:0); b[p+457]=(byte)i;
                b[p+507]=(byte)(i==3?1:0);
            }
            bool ok=true;
            var points=new JArray();
            for(int i=0;i<120;i++)points.Add(new JObject {["x"]=i,["y"]=3,["z"]=i*2,["type"]=i<100?0:1} );
            var parsed=PitSpatialRoute.MapPoints(new JObject {["points"]=points}.ToString());
            ok &= parsed!=null && parsed.Count==120 && (int)parsed[119]["type"]==1;
            D(LmuMemory.ScoringInfo+88,7000);D(LmuMemory.ScoringInfo+68,1);
            var trafficCache=new LiveShare.TrafficFieldCache();
            var sample=new Sample{Track="Test",Session=1,Id=42,LapDist=100,Throttle=.25};
            var first=JObject.FromObject(LiveShare.LocalTraffic(b,sample,null,null,trafficCache));
            D(LmuMemory.VehScoring+104,150);sample.Throttle=.5;
            var repeat=JObject.FromObject(LiveShare.LocalTraffic(b,sample,null,null,trafficCache));
            ok &= (double)repeat["cars"][0][1]==(double)first["cars"][0][1] && (double)repeat["inputs"][0]==50;
            D(LmuMemory.ScoringInfo+68,1.2);
            var next=JObject.FromObject(LiveShare.LocalTraffic(b,sample,null,null,trafficCache));
            ok &= (double)next["cars"][0][1]==150;
            D(LmuMemory.VehScoring+104,100);
            ok &= MapRoute(false) & MapRoute(true);
            ok &= PitSpatialRoute.Prepare(new JArray(),1000)==null;
            // A map whose loop is not the game's lap (another layout of the same circuit) is refused.
            ok &= PitSpatialRoute.Prepare(Map(false),1200)==null;
            ok &= PitCatalogSyncChecks.Run();
            var valid=new PitCatalog.Geometry { Track="Test LMU",Length=7000,Revision="test-1",Entry=6900,Span=300,SlipIn=230,SlipOut=90,Validated=true };
            try {
                ok &= PitCatalog.Replace(new PitCatalog.Snapshot { Format=1,AllKnownValidated=true,Circuits=new[]{valid} });
                ok &= PitCatalog.Complete && PitCatalog.Get("Test LMU",7000)!=null && PitCatalog.Get("Nouveau DLC",7000)==null && PitCatalog.Get("Test LMU",7001)==null;
                ok &= !PitCatalog.Replace(new PitCatalog.Snapshot { Format=1,Circuits=new[]{new PitCatalog.Geometry { Track="invalide" }} });
                ok &= !PitMemory.Save("Test LMU",7000,100,200);
                var answer=JObject.FromObject(PitMemory.Answer(k=>k=="track"?"Test LMU":k=="length"?"7000":null));
                ok &= (bool)answer["validated"] && (double)answer["slipIn"]==230 && (double)answer["slipOut"]==90;
            } finally { PitCatalog.Replace(new PitCatalog.Snapshot {Format=1,Circuits=new PitCatalog.Geometry[0]}); }
            Console.WriteLine((ok?"OK":"ECHEC")+" · stands par la carte LMU : calage sur le tour, carte à l'envers, voitures placées, lignes du limiteur, garage, mémoire");
            return ok;
        }

        // Synthetic LMU map: a 300 × 200 m rectangle (1000 m lap) and a pit line 20 m outside its first straight,
        // from x = 30 to x = 230. The lap starts at x = 50, inside the pit line (the wrap must not break anything).
        static double BranchZ(double x)=>Math.Max(0,Math.Min(20,Math.Min((x-30)*2.0/3,(230-x)*2.0/3)));
        static double LapD(double x)=>(950+x)%1000;
        static JArray Map(bool reversed)
        {
            var road=new System.Collections.Generic.List<JObject>();var pit=new System.Collections.Generic.List<JObject>();
            JObject P(int type,double x,double z)=>new JObject{["type"]=type,["x"]=x,["y"]=0,["z"]=z};
            for(int x=0;x<300;x+=5)road.Add(P(0,x,0));
            for(int z=0;z>-200;z-=5)road.Add(P(0,300,z));
            for(int x=300;x>0;x-=5)road.Add(P(0,x,-200));
            for(int z=-200;z<0;z+=5)road.Add(P(0,0,z));
            for(int x=20;x<=240;x+=5)pit.Add(P(1,x,BranchZ(x)));
            if(reversed){road.Reverse();pit.Reverse();}
            return new JArray(road.Concat(pit));
        }
        static bool MapRoute(bool reversed)
        {
            string temp=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"em-pit-map-"+Guid.NewGuid().ToString("N"));
            string saved=PitSpatialRoute.FilePath;
            PitSpatialRoute.FilePath=System.IO.Path.Combine(temp,"Stands-limiteur.json");
            string savedJournal=PitSpatialRoute.JournalFolder;PitSpatialRoute.JournalFolder=System.IO.Path.Combine(temp,"journal");
            try
            {
                bool ok=true;
                var route=PitSpatialRoute.Prepare(Map(reversed),1000,"Test LMU");
                if(route==null)return false;
                // Nothing drawn before the map is placed on the lap.
                ok &= route.Result==null && !route.TryProject(130,0,20,LapD(130),out _,true);
                // Cars on the track near the slips place the map on the lap (8 cars, one sample each, 5 m apart).
                void Track(PitSpatialRoute r,int first){for(int i=0;i<12;i++){double x=10+i*20;r.Observe(first+i,1,LapD(x),x,0,0,false);}}
                Track(route,100);
                var g=route.Result;
                ok &= g!=null && g.spatial && g.preview && !g.validated && g.limitEstimate;
                if(g==null)return false;
                // Entry and exit slips where the pit line leaves the track's line (2.5 m: x ≈ 33.75 and x ≈ 226.25), not
                // where it is 8 m away: a pit exit running beside the track belongs to the pit line.
                double entrySlip=Mod(g.entry-g.slipIn), exitSlip=Mod(g.entry+g.span+g.slipOut);
                ok &= Math.Abs(Delta(entrySlip,LapD(33.75)))<3 && Math.Abs(Delta(exitSlip,LapD(226.25)))<3;
                // Leaving the pits beside the track (5 m away, flag off): stays on the pit line until the slip.
                ok &= route.Observe(500,30,LapD(200),200,0,BranchZ(200),true,4,out _);
                ok &= route.Observe(500,30.2,LapD(215)+30,215,0,BranchZ(215),false,0,out double leaving) && Math.Abs(Delta(leaving,LapD(215)))<6;
                ok &= route.Observe(500,30.4,LapD(222),222,0,BranchZ(222),false,0,out _);
                ok &= !route.Observe(500,30.6,LapD(240),240,0,0,false,0,out _);
                // A car on the track at the same place, never on the pit line, stays on the track.
                ok &= !route.Observe(501,30.2,LapD(215),215,0,1.5,false,0,out _);
                // A car on the pit line is placed by its real position; a car on the track beside it is not.
                ok &= route.TryProject(130,0,20,LapD(130)+40,out double middle,true) && Math.Abs(Delta(middle,LapD(130)))<6;
                ok &= route.TryProject(70,0,20,LapD(70)+40,out double early,false) && Math.Abs(Delta(early,LapD(70)))<8;
                ok &= !route.TryProject(130,0,0,LapD(130),out _,false) && !route.TryProject(130,0,-200,LapD(130),out _,true);
                // Limiter lines: LMU's in-pits flag switches at x = 72.5 (entry) and x = 187.5 (exit).
                void Pass(PitSpatialRoute r,int id,double t)
                {
                    for(int x=20;x<=240;x+=5)r.Observe(id,t+(x-20)/125.0,LapD(x),x,0,BranchZ(x),x>=75&&x<190);
                }
                // An AI sent back to the garage by LMU flips the flag while jumping: never a limiter line.
                route.Observe(300,10,LapD(130),130,0,20,false);route.Observe(300,10.2,LapD(10),250,0,-200,true);
                route.Observe(301,11,LapD(100),100,0,20,false);route.Observe(301,11.2,LapD(260),260,0,20,true);
                for(int i=0;i<5;i++) Pass(route,1+i,40+i*20);
                ok &= route.Result.limitEstimate && route.Result.entries==5;
                PitSpatialRoute.FlushProgress();
                // A restart preserves partial independent counts, not merely a final two-line estimate.
                route=PitSpatialRoute.Prepare(Map(reversed),1000,"Test LMU");
                ok &= route.Result!=null && route.Result.entries==5 && route.Result.limitEstimate;
                for(int i=5;i<10;i++) Pass(route,1+i,40+i*20);
                g=route.Result;
                ok &= g.entries==10 && g.exits==10 && g.ready && !g.validated;
                PitSpatialRoute.FlushProgress();
                ok &= !g.limitEstimate && Math.Abs(Delta(g.entry,LapD(72.5)))<6 && Math.Abs(g.span-(LapD(187.5)-LapD(72.5)))<8;
                route.FlushJournal();ok &= System.IO.Directory.GetFiles(PitSpatialRoute.JournalFolder).Length>=1;
                // Kept for the next session: a new route from the same map knows the lines once placed on the lap.
                ok &= System.IO.File.Exists(PitSpatialRoute.FilePath);
                var again=PitSpatialRoute.Prepare(Map(reversed),1000,"Test LMU");
                Track(again,200);
                ok &= again.Result!=null && !again.Result.limitEstimate && Math.Abs(again.Result.entry-g.entry)<.5;
                // Another circuit learns its own lines.
                var alias=PitSpatialRoute.Prepare(Map(reversed),1000,"Autre nom");
                ok &= alias.Result!=null && alias.Result.ready;
                var other=PitSpatialRoute.Prepare(Map(reversed),1001,"Autre");
                Track(other,400);
                ok &= other.Result!=null && other.Result.limitEstimate && other.Result.entries==0 && other.Result.exits==0;
                // Exit-only AI departures: no entry quota or full pit passage is required.
                for(int i=0;i<10;i++) for(int x=160;x<=240;x+=5)
                    other.Observe(600+i,300+i*20+(x-160)/125.0,LapD(x),x,0,BranchZ(x),x<190);
                ok &= other.Result.entries==0 && other.Result.exits==10 && other.Result.exitMeasured && !other.Result.ready;
                // Entry-only human/AI arrivals: no exit is required to count them.
                for(int i=0;i<10;i++) for(int x=20;x<=100;x+=5)
                    other.Observe(700+i,600+i*20+(x-20)/125.0,LapD(x),x,0,BranchZ(x),x>=75);
                ok &= other.Result.entries==10 && other.Result.exits==10 && other.Result.ready && !other.Result.validated;
                PitSpatialRoute.FlushProgress();
                // The approval is local, exact, persisted across reloads, and cannot publish to the catalogue.
                var rows=(JArray)JObject.FromObject(PitSpatialRoute.Progress)["layouts"];
                var selected=(JObject)rows.Single(x=>(string)x["track"]=="Autre");
                string fingerprint=(string)selected["fingerprint"], at=(string)selected["at"];
                ok &= !PitSpatialRoute.Approve(fingerprint,"stale",out _);
                var original = other.Result;
                var beforeAdjust=JObject.Parse(System.IO.File.ReadAllText(PitSpatialRoute.FilePath))[fingerprint];
                // The only restriction is valid geometry, not an arbitrary +/-30 m ceiling.
                ok &= !PitSpatialRoute.AdjustSlips(fingerprint,at,int.MaxValue,0,out _);
                // Reproduce the actual browser POST body, including a timestamp string.
                var wire=SafeFile.ParseObject(new JObject {["do"]="pitReviewAdjust",["key"]=fingerprint,["at"]=at,["entry"]=-100,["exit"]=120}.ToString());
                ok &= wire["at"].Type==JTokenType.String && (string)wire["at"]==at;
                if (!PitSpatialRoute.AdjustSlips((string)wire["key"],(string)wire["at"],(int)wire["entry"],(int)wire["exit"],out string adjustError,out string newAt))
                { Console.WriteLine("  Ajustement refusé : " + adjustError); return false; }
                ok &= !string.IsNullOrEmpty(newAt) && newAt!=at;
                var adjusted=other.DisplayResult;
                ok &= adjusted.entry==original.entry && adjusted.span==original.span &&
                    adjusted.slipIn==original.slipIn+100 && adjusted.slipOut==original.slipOut+120;
                var afterAdjust=JObject.Parse(System.IO.File.ReadAllText(PitSpatialRoute.FilePath))[fingerprint];
                ok &= JToken.DeepEquals(beforeAdjust["entries"],afterAdjust["entries"]) &&
                    JToken.DeepEquals(beforeAdjust["exits"],afterAdjust["exits"]) &&
                    JToken.DeepEquals(beforeAdjust["candidate"],afterAdjust["candidate"]);
                // Use the exact API revision token, as the real screen does. JObject.Parse may
                // convert ISO strings to Date tokens and reformat them when cast back to string.
                at=(string)JObject.FromObject(PitSpatialRoute.Progress)["layouts"].Single(x=>(string)x["fingerprint"]==fingerprint)["at"];
                ok &= at==newAt;
                var approveWire=SafeFile.ParseObject(new JObject {["key"]=fingerprint,["at"]=at,["checks"]=new JArray(true,true)}.ToString());
                if (!PitSpatialRoute.Approve((string)approveWire["key"],(string)approveWire["at"],out string approvalError))
                { Console.WriteLine("  Validation refusée : " + approvalError); return false; }
                var exportedRows=PitSpatialRoute.ReviewedGeometries(fingerprint);
                if (exportedRows.Count!=1) { Console.WriteLine("  Export : une géométrie attendue."); return false; }
                var exported=exportedRows[0];
                ok &= (double)exported["entry"]==original.entry && (double)exported["span"]==original.span &&
                    (double)exported["slipIn"]==original.slipIn+100 && (double)exported["slipOut"]==original.slipOut+120;
                ok &= PitSpatialRoute.ReviewedGeometries(fingerprint).Count==1 && PitCatalog.Get("Autre",1001)==null;
                ok &= PitSpatialRoute.RecordPublication(fingerprint,(JObject)exported,"https://dev.endurance-manager.app",2,out _);
                var published=JObject.FromObject(PitSpatialRoute.Progress)["layouts"].Single(x=>(string)x["fingerprint"]==fingerprint);
                ok &= (long)published["publications"]["https://dev.endurance-manager.app"]["revision"]==2;
                ok &= published["publications"]["https://endurance-manager.app"]==null;
                // « Tout envoyer en production »: a test-site receipt does not count as production, a production one does.
                ok &= PitSpatialRoute.Published(fingerprint,"https://dev.endurance-manager.app") && !PitSpatialRoute.Published(fingerprint,"https://endurance-manager.app");
                ok &= !PitSpatialRoute.Published("v2:"+new string('0',64),"https://dev.endurance-manager.app");
                var disk=JObject.Parse(System.IO.File.ReadAllText(PitSpatialRoute.FilePath));
                ok &= (string)disk[fingerprint]["review"]["geometry"]["revision"]==fingerprint;
                ok &= (bool)JObject.FromObject(PitSpatialRoute.Progress)["layouts"].Single(x=>(string)x["fingerprint"]==fingerprint)["reviewed"];
                ok &= PitSpatialRoute.Reject(fingerprint,at,out _);
                var remaining=(JArray)JObject.FromObject(PitSpatialRoute.Progress)["layouts"];
                ok &= !remaining.Any(x=>(string)x["fingerprint"]==fingerprint) && remaining.Count==rows.Count-1;
                ok &= PitSpatialRoute.ReviewedGeometries(fingerprint).Count==0;
                ok &= System.IO.Directory.GetFiles(System.IO.Path.Combine(temp,"Stands-rejets")).Length==1;
                var reset=PitSpatialRoute.Prepare(Map(reversed),1001,"Autre");
                Track(reset,900);
                ok &= reset.Result!=null && !reset.Result.ready && reset.Result.entries==0 && reset.Result.exits==0;
                var few = Enumerable.Repeat(50.0,9).ToList();
                ok &= !PitSpatialRoute.Consensus(few,out int accepted).HasValue && accepted==9;
                few.Add(90); ok &= !PitSpatialRoute.Consensus(few,out accepted).HasValue && accepted==9;
                few.Add(51); ok &= PitSpatialRoute.Consensus(few,out accepted).HasValue && accepted==10;
                if(!ok)Console.WriteLine("  carte "+(reversed?"à l'envers":"dans le sens du tour")+" : entrée "+g.entry+" zone "+g.span+" fin d'estimation "+!g.limitEstimate);
                return ok;
            }
            finally
            {
                // Wait for the collector's pending writes under its own file lock before
                // restoring the production path or removing the isolated test directory.
                PitSpatialRoute.FlushProgress();
                PitSpatialRoute.FilePath=saved;PitSpatialRoute.JournalFolder=savedJournal;
                if(System.IO.Directory.Exists(temp))System.IO.Directory.Delete(temp,true);
            }
        }
        static double Mod(double d)=>(d%1000+1000)%1000;
        static double Delta(double a,double b)=>Mod(b-a+500)-500;
    }
}