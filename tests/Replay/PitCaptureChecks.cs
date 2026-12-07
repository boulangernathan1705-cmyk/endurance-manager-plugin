using System.Linq;
using System;
using Newtonsoft.Json.Linq;
using System.Text;
namespace EnduranceManager.SimHub.Replay
{
    static class PitCaptureChecks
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
            var cars=PitCapture.Cars(b);
            bool ok=cars.Length==4 && (string)cars[1][1]=="LMP2 ELMS" && (sbyte)cars[1][2]==1 && (bool)cars[1][9] && (byte)cars[1][10]==1
                && (bool)cars[3][11] && (double)cars[0][8]==36 && (double)cars[2][6]==4;
            var points=new JArray();
            for(int i=0;i<120;i++)points.Add(new JObject {["x"]=i,["y"]=3,["z"]=i*2,["type"]=i<100?"main":"unknown"} );
            var map=PitCapture.MapPoints(new JObject {["points"]=points}.ToString());
            ok &= map!=null && map.Count==120 && (string)map[119]["type"]=="unknown";
            I(LmuMemory.ScoringInfo+104,105);ok &= PitCapture.Cars(b).Length==0;
            I(LmuMemory.ScoringInfo+104,4);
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
            var coverage=new PitCapture.Coverage();
            ok &= coverage.MissingEntries==20 && !coverage.CountsReady;
            coverage.Entries=new[]{5,5,5,5};coverage.Exits=new[]{5,5,5,5};
            coverage.Cars=2;coverage.Sessions=2;coverage.Map=true;
            ok &= coverage.CountsReady && coverage.MissingEntries==0 && coverage.MissingExits==0 && coverage.HumanEntries==0;
            coverage.Exits=new[]{6,4,5,5};ok &= !coverage.CountsReady;
            var summary=PitCapture.Summarize(new System.Collections.Generic.Dictionary<string,PitCapture.Coverage>{
                ["Le Mans|13626"]=coverage,["Le Mans|4000"]=new PitCapture.Coverage(),["invalide"]=coverage
            },new[]{"Spa|7004"});
            ok &= summary.Length==3 && summary.Count(x=>x.track=="Le Mans")==2 && summary.Single(x=>x.track=="Spa").validated;
            ok &= summary.Single(x=>x.key=="Le Mans|13626").entries==20 && !summary.Single(x=>x.key=="Le Mans|13626").countsReady;
            coverage.Entries[0]=0;ok &= summary.Single(x=>x.key=="Le Mans|13626").entries==20;
            var typedMap=new Newtonsoft.Json.Linq.JArray(Enumerable.Range(0,120).Select(i=>new Newtonsoft.Json.Linq.JObject{
                ["x"]=i*2.0,["y"]=0.0,["z"]=i*3.0,["type"]=i<100?0:1}));
            string fingerprint=PitFingerprint.Create(typedMap,7004);
            var modified=(Newtonsoft.Json.Linq.JArray)typedMap.DeepClone();modified[115]["x"]=9000.0;
            ok &= fingerprint!=null && fingerprint==PitFingerprint.Create((Newtonsoft.Json.Linq.JArray)typedMap.DeepClone(),7004)
                && fingerprint!=PitFingerprint.Create(modified,7004);
            var parking=(Newtonsoft.Json.Linq.JArray)typedMap.DeepClone();
            parking.Add(new Newtonsoft.Json.Linq.JObject{["x"]=123.0,["y"]=0.0,["z"]=45.0,["type"]=106});
            ok &= fingerprint.StartsWith("v2:")&&fingerprint==PitFingerprint.Create(parking,7004);
            parking[120]["x"]=456.0;
            ok &= fingerprint==PitFingerprint.Create(parking,7004);
            var noPit=new Newtonsoft.Json.Linq.JArray(typedMap.Take(100).Select(p=>p.DeepClone()));
            ok &= PitFingerprint.Create(noPit,7004)==null;
            var gate=new PitCalibration.MapGate{center=new PitCalibration.Point{x=0,y=0,z=0},direction=new PitCalibration.Point{x=1}};
            var beforeGate=new PitCalibration.Point{x=-2,z=1,d=6998,t=1,family=0,control=0};
            var afterGate=new PitCalibration.Point{x=2,z=1,d=2,t=1.2,family=0,control=0};
            var cross=PitCalibration.CrossGate(gate,new[]{beforeGate,afterGate},7000);
            ok &= cross!=null&&(cross.d<.01||cross.d>6999.99)&&Math.Abs(cross.x)<.01;
            beforeGate.z=afterGate.z=25;
            ok &= PitCalibration.CrossGate(gate,new[]{beforeGate,afterGate},7000)==null;
            var aliases=PitFingerprint.Resolve(new[]{("Old|7004",fingerprint,false),("New|7004",fingerprint,false),("Other|7004",PitFingerprint.Create(modified,7004),false)},new System.Collections.Generic.Dictionary<string,string>{{"Old|7004","spa.elms"}});
            ok &= aliases.TryGetValue("New|7004",out string resolved)&&resolved=="spa.elms"&&!aliases.ContainsKey("Other|7004");
            ok &= PitReferenceCatalog.All.Length==38 && PitReferenceCatalog.All.Select(x=>x.circuit).Distinct().Count()==18
                && PitReferenceCatalog.All.Select(x=>x.id).Distinct().Count()==38;
            ok &= PitReferenceCatalog.CanAssociate("Renamed|7004","spa.elms",key=>key=="Renamed|7004")
                && !PitReferenceCatalog.CanAssociate("Unknown|7004","spa.elms",key=>false)
                && !PitReferenceCatalog.CanAssociate("Renamed|7004","invalid",key=>true)
                && PitReferenceCatalog.CanAssociate("Renamed|7004","",key=>true);
            // Circular boundary, rejection of insufficient coverage, distinct families and sessions.
            var observations=Enumerable.Range(0,60).Select(i=>(new PitCalibration.Point{d=(i%2==0?6999:1),slot=i%5,control=i%10==0?0:1,family=i%4},"session-"+(i%3))).ToArray();
            var estimate=PitCalibration.Measure("test",observations,7000);
            ok &= estimate.enough && estimate.within5==100 && (estimate.distance<2||estimate.distance>6998);
            var minimum=Enumerable.Range(0,20).Select(i=>(new PitCalibration.Point{d=(i%2==0?6999:1),slot=(i%4)/2,control=i==0?0:1,family=i%4},"session-"+(i%2))).ToArray();
            var minimumEstimate=PitCalibration.Measure("minimum",minimum,7000);
            ok &= minimumEstimate.enough && minimumEstimate.cars==2;
            ok &= !PitCalibration.Measure("une séance",minimum.Select(x=>(x.Item1,"unique")),7000).enough;
            ok &= !PitCalibration.Measure("famille manquante",minimum.Select(x=>(new PitCalibration.Point{d=x.Item1.d,slot=x.Item1.slot,control=x.Item1.control,family=x.Item1.family==3?2:x.Item1.family},x.Item2)),7000).enough;
            ok &= !PitCalibration.Measure("19",minimum.Take(19),7000).enough;
            var aiOnly=minimum.Select(x=>(new PitCalibration.Point{d=x.Item1.d,slot=x.Item1.slot,control=1,family=x.Item1.family},x.Item2));
            var ai=PitCalibration.Measure("IA seules",aiOnly,7000);ok &= !ai.enough&&ai.inliers==20&&ai.missing.Length==1;
            var insufficient=PitCalibration.Measure("test",observations.Take(12),7000);
            ok &= !insufficient.enough;
            var split=PitCalibration.Measure("test",observations.Select((x,i)=>(new PitCalibration.Point{d=i%2==0?100:3500,family=x.Item1.family},x.Item2)),7000);
            ok &= !split.enough;
            var counter=new PitCapture.PassageCounter();
            counter.Observe(PitCapture.Cars(b),1);
            int player=LmuMemory.VehScoring;
            D(player+264,22); b[player+198]=1;
            counter.Observe(PitCapture.Cars(b),1.2);
            ok &= counter.Entries==1 && counter.Exits==0;
            D(player+264,24); b[player+198]=0;
            counter.Observe(PitCapture.Cars(b),1.4);
            ok &= counter.Entries==1 && counter.Exits==1;
            D(player+264,5000); b[player+198]=1;
            counter.Observe(PitCapture.Cars(b),1.6);
            ok &= counter.Entries==1 && PitCapture.PassageCounter.Family("GTE")==3 && PitCapture.PassageCounter.Family("LMP2 WEC")==1;
            var preview=JObject.FromObject(PitPreview.Answer(PitPreview.Track,PitPreview.Length));
            ok &= (bool)preview["preview"] && !(bool)preview["validated"] && Math.Abs((double)preview["span"]-550.55431640625)<.001;
            ok &= Math.Abs((double)preview["slipIn"]-77.80)<.001 && Math.Abs((double)preview["slipOut"]-106.42)<.001;
            ok &= PitPreview.Answer("Other",PitPreview.Length)==null && PitPreview.Answer(PitPreview.Track,4902)==null;
            ok &= PitCatalog.Get(PitPreview.Track,PitPreview.Length)==null;
            var road=Enumerable.Range(0,13).Select(i=>new PitEntrySpatial.Point(i*10,0,0)).ToArray();
            var branch=Enumerable.Range(0,12).Select(i=>new PitEntrySpatial.Point(i*10,0,10)).ToArray();
            var spatial=PitEntrySpatial.Prepare(road,branch,10,10,90,10);
            ok &= spatial!=null;
            if(spatial!=null){
                ok &= spatial.TryProject(50,0,10,4480,out double projected) && Math.Abs(projected-4531.94)<.01;
                ok &= !spatial.TryProject(50,0,0,4480,out _) && !spatial.TryProject(50,0,5,4480,out _);
                ok &= !spatial.TryProject(110,0,10,4600,out _) && !spatial.TryProject(50,0,10,220,out _);
                ok &= spatial.TryProject(10,0,10,4493.04,out double entryStart) && Math.Abs(entryStart-4493.04)<.01;
            }
            // Universal DEV candidate: both ends of a native type-1 branch, a limiter in
            // the middle, and a lap-distance origin that wraps inside the entrance.
            var universalMap=new JArray();
            void MapPoint(int type,double x,double z)=>universalMap.Add(new JObject{["type"]=type,["x"]=x,["y"]=0,["z"]=z});
            for(int x=0;x<300;x+=5)MapPoint(0,x,0);
            for(int z=0;z>-200;z-=5)MapPoint(0,300,z);
            for(int x=300;x>0;x-=5)MapPoint(0,x,-200);
            for(int z=-200;z<0;z+=5)MapPoint(0,0,z);
            double BranchZ(int x)=>Math.Max(0,Math.Min(20,Math.Min((x-30)*2.0/3,(230-x)*2.0/3)));
            for(int x=20;x<=240;x+=5)MapPoint(1,x,BranchZ(x));
            var universal=PitSpatialRoute.Prepare(universalMap,1000);
            ok &= universal!=null;
            if(universal!=null)
            {
                double LapD(int x)=>(950+x)%1000;
                void Pass(int id,double t,bool usePit,bool skipExit=false)
                {
                    for(int x=20;x<=240;x+=5)
                    {
                        if(skipExit&&x>=185)break;
                        universal.Observe(id,t+(x-20)/25.0,LapD(x),x,0,usePit?BranchZ(x):0,usePit&&x>=75&&x<185);
                    }
                }
                Pass(1,0,false);ok &= universal.Result==null;
                Pass(2,20,true,true);universal.Retain(new System.Collections.Generic.HashSet<int>());ok &= universal.Result==null;
                Pass(3,40,true);ok &= universal.Result==null;
                Pass(4,60,true);var learned=universal.Result;
                ok &= learned!=null&&learned.preview&&!learned.validated&&learned.spatial;
                if(learned!=null)
                {
                    ok &= learned.entry>15&&learned.entry<30&&learned.span>100&&learned.span<120;
                    ok &= learned.slipIn>20&&learned.slipIn<45&&learned.slipOut>20&&learned.slipOut<45;
                    // Independent longitudinal correction on both sides; no main-road capture.
                    ok &= universal.TryProject(65,0,BranchZ(65),LapD(65)+10,out double entryDisplay)&&Math.Abs(entryDisplay-LapD(65))<8;
                    ok &= universal.TryProject(205,0,BranchZ(205),LapD(205)+10,out double exitDisplay)&&Math.Abs(exitDisplay-LapD(205))<8;
                    ok &= !universal.TryProject(100,0,0,LapD(100),out _);
                    ok &= !universal.TryProject(100,0,20,LapD(100)+300,out _);
                }
            }
            ok &= PitSpatialRoute.Prepare(new JArray(),1000)==null;
            ok &= PitCatalogSyncChecks.Run();
            var valid=new PitCatalog.Geometry { Track="Test LMU",Length=7000,Revision="test-1",Entry=6900,Span=300,SlipIn=230,SlipOut=90,Validated=true };
            try {
                ok &= PitCatalog.Replace(new PitCatalog.Snapshot { Format=1,AllKnownValidated=true,Circuits=new[]{valid} });
                ok &= PitCatalog.Complete && PitCatalog.Get("Test LMU",7000)!=null && PitCatalog.Get("Nouveau DLC",7000)==null && PitCatalog.Get("Test LMU",7001)==null;
                ok &= !PitCatalog.Replace(new PitCatalog.Snapshot { Format=1,Circuits=new[]{new PitCatalog.Geometry { Track="invalide" }} });
                ok &= !PitMemory.Save("Test LMU",7000,100,200);
                var answer=JObject.FromObject(PitMemory.Answer(k=>k=="track"?"Test LMU":k=="length"?"7000":null));
                ok &= (bool)answer["validated"] && (double)answer["slipIn"]==230 && (double)answer["slipOut"]==90;
                string temp=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"em-pit-clean-"+Guid.NewGuid().ToString("N"));
                System.IO.Directory.CreateDirectory(temp);
                try {
                    void Capture(string name,string header){using(var f=System.IO.File.Create(System.IO.Path.Combine(temp,name)))using(var gz=new System.IO.Compression.GZipStream(f,System.IO.Compression.CompressionMode.Compress))using(var w=new System.IO.StreamWriter(gz))w.WriteLine(header);}
                    Capture("stands-valid.jsonl.gz","{\"kind\":\"header\",\"format\":1,\"singleLayout\":true,\"track\":\"Test LMU\",\"length\":7000}");
                    Capture("stands-dlc.jsonl.gz","{\"kind\":\"header\",\"format\":1,\"singleLayout\":true,\"track\":\"Nouveau DLC\",\"length\":7000}");
                    Capture("stands-legacy.jsonl.gz","{\"kind\":\"header\",\"format\":1}");
                    ok &= PitCatalog.CleanupValidated(temp)==1 && System.IO.Directory.GetFiles(temp).Length==2;
                } finally {System.IO.Directory.Delete(temp,true);}
            } finally { PitCatalog.Replace(new PitCatalog.Snapshot {Format=1,Circuits=new PitCatalog.Geometry[0]}); }
            Console.WriteLine((ok?"OK":"ECHEC")+" · collecte stands : 4 catégories, IA, positions, état stands, carte tous types, bornes");
            return ok;
        }
    }
}
