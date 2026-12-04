// DEV only: offline candidate measurement. Never writes the live catalogue or deletes captures.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public static class PitCalibration
    {
        const double Window=30, Bin=10, Tolerance=5;
        const int EventLimit=2000;
        static readonly string[] Fields={"slot","class","control","lap","lapDist","x","y","z","speedKmh","inPits","pitState","garage","finish","sector"};
        public sealed class Point
        {
            public double d,x,y,z,t;
            public int lap,slot,control,family;
            public bool pits;
        }
        public sealed class Estimate
        {
            public string label;
            public double? distance,x,z,within5,p95;
            public int count, human, sessions, cars;
            public int[] families=new int[4];
            public bool enough;
        }
        public sealed class Result
        {
            public string key,track,phase="done",message,at,fingerprint;
            public double length;
            public int files, rejectedFiles, rejectedEvents, normalLaps;
            public bool conflict, ready, retained;
            public Estimate[] points;
            public double[][][] traces;
            public string reportPath;
        }
        sealed class Observation
        {
            public Point p;
            public string session;
        }
        sealed class Event
        {
            public Point a,b;
            public string session;
            public List<Point> samples=new List<Point>();
            public bool entry;
        }
        sealed class Car
        {
            public Point last;
            public List<Point> lap=new List<Point>();
            public Queue<Point> history=new Queue<Point>();
            public List<Event> pending=new List<Event>();
            public bool clean;
        }
        sealed class Reference
        {
            public int count;
            public double x,y,z,sq;
            public void Add(Point p){count++;x+=p.x;y+=p.y;z+=p.z;sq+=p.x*p.x+p.y*p.y+p.z*p.z;}
            public void Merge(Reference r){count+=r.count;x+=r.x;y+=r.y;z+=r.z;sq+=r.sq;}
            public Point Center(double d)
            {
                if(count<3)return null;
                double a=x/count,b=y/count,c=z/count;
                if(Math.Sqrt(Math.Max(0,sq/count-a*a-b*b-c*c))>4)return null;
                return new Point{d=d,x=a,y=b,z=c};
            }
        }
        sealed class Data
        {
            public string capture,hash,track;
            public bool conflict,overflow;
            public double length;
            public int laps,rejected;
            public Dictionary<int,Reference> line=new Dictionary<int,Reference>();
            public List<Event> events=new List<Event>();
        }
        static readonly object Gate=new object();
        static volatile Result current;
        static bool busy;
        public static Result State=>current;
        public static string Folder=>Path.Combine(Path.GetDirectoryName(PitCapture.Folder),"Analyses stands");
        static bool Finite(double d)=>!double.IsNaN(d)&&!double.IsInfinity(d);
        static double Mod(double d,double l)=>(d%l+l)%l;
        static double Delta(double a,double b,double l)=>Mod(b-a+l/2,l)-l/2;
        static double Dist(Point a,Point b)=>Math.Sqrt(Math.Pow(a.x-b.x,2)+Math.Pow(a.y-b.y,2)+Math.Pow(a.z-b.z,2));
        static Point Mid(Point a,Point b,double l)=>new Point{d=Mod(a.d+Delta(a.d,b.d,l)/2,l),x=(a.x+b.x)/2,y=(a.y+b.y)/2,z=(a.z+b.z)/2,slot=b.slot,control=b.control,family=b.family};
        static bool Continuous(Point a,Point b,double l)
        {
            if(a==null||b==null||a.family!=b.family||a.control!=b.control)return false;
            double dt=b.t-a.t, dd=Delta(a.d,b.d,l);
            return dt>0&&dt<=.5&&Dist(a,b)<=140*dt+8&&dd>=-5&&dd<=140*dt+8;
        }
        static Point Parse(JArray a,double t,double l)
        {
            if(a==null||a.Count!=14)return null;
            int family=PitCapture.PassageCounter.Family((string)a[1]),control=(int)a[2];
            if(family<0||control<0||control>2||(bool)a[11]||(int)a[12]!=0)return null;
            if(new[]{4,5,6,7,8}.Any(i=>a[i].Type!=JTokenType.Integer&&a[i].Type!=JTokenType.Float))return null;
            double d=(double)a[4],x=(double)a[5],y=(double)a[6],z=(double)a[7];
            if(!Finite(d)||!Finite(x)||!Finite(y)||!Finite(z)||d<0||d>l)return null;
            return new Point{d=Mod(d,l),x=x,y=y,z=z,t=t,slot=(int)a[0],lap=(int)a[3],control=control,family=family,pits=(bool)a[9]};
        }
        static void CompleteLap(Data data,Car car)
        {
            if(!car.clean||car.lap.Count<20||car.lap[0].d>50||car.lap.Last().d<data.length-50)return;
            // Each clean completed lap contributes at most one observation per distance bin.
            foreach(var g in car.lap.GroupBy(p=>(int)(p.d/Bin)))
            {
                if(!data.line.TryGetValue(g.Key,out var r))data.line[g.Key]=r=new Reference();
                r.Add(g.OrderBy(p=>Math.Abs(p.d-(g.Key+.5)*Bin)).First());
            }
            data.laps++;
        }
        static void Finish(Data data,Event e)
        {
            if(e.samples.Count<4||e.samples[0].t>e.b.t-Window+.5||e.samples.Last().t<e.b.t+Window-.5){data.rejected++;return;}
            if(data.events.Count>=EventLimit){data.overflow=true;return;}
            data.events.Add(e);
        }
        static Data Read(string file,string key,Func<bool> cancel)
        {
            var data=new Data();
            var cars=new Dictionary<int,Car>();
            string session=null; double last=double.NaN;
            using(var input=File.OpenRead(file))
            using(var zip=new GZipStream(input,CompressionMode.Decompress))
            using(var reader=new StreamReader(zip))
            {
                string first=reader.ReadLine(); if(first==null)return null;
                var h=JObject.Parse(first);
                if((string)h["kind"]!="header"||(int?)h["format"]!=1||(bool?)h["singleLayout"]!=true||!(h["fields"] is JArray fields)||!fields.Select(x=>(string)x).SequenceEqual(Fields))return null;
                data.track=(string)h["track"];data.length=(double?)h["length"]??0;data.capture=(string)h["capture"];
                if(!Finite(data.length)||data.length<=100||data.length>50000||PitMemory.Key(data.track,data.length)!=key||string.IsNullOrEmpty(data.capture))return null;
                string row;int rows=0;
                while((row=reader.ReadLine())!=null)
                {
                    if(++rows%128==0&&cancel())throw new OperationCanceledException();
                    var j=JObject.Parse(row);string kind=(string)j["kind"];
                    if(kind!="frame"&&kind!="map")continue;
                    if((string)j["track"]!=data.track||(double?)j["length"]!=data.length)throw new InvalidDataException("Contexte de capture modifié.");
                    if(kind=="map")
                    {
                        string hash=PitFingerprint.Create(j["points"] as JArray,data.length);
                        if(hash==null)continue;
                        if(data.hash!=null&&data.hash!=hash)data.conflict=true;
                        data.hash=hash;continue;
                    }
                    double t=(double?)j["et"]??double.NaN;
                    if(!Finite(t))throw new InvalidDataException("Horloge absente.");
                    string context=data.capture+"|"+(string)j["session"]+"|"+(string)j["epoch"];
                    if(context!=session||!(t>last&&t-last<=.5)){data.rejected+=cars.Values.Sum(c=>c.pending.Count);cars.Clear();}
                    session=context;last=t;
                    var seen=new HashSet<int>();
                    foreach(var raw in j["cars"] as JArray??new JArray())
                    {
                        var p=Parse(raw as JArray,t,data.length);
                        if(p==null||!seen.Add(p.slot))continue;
                        if(!cars.TryGetValue(p.slot,out var c))cars[p.slot]=c=new Car();
                        if(!Continuous(c.last,p,data.length))
                        {data.rejected+=c.pending.Count;c.pending.Clear();c.history.Clear();c.lap.Clear();c.clean=false;c.last=null;}
                        if(c.last==null||p.lap!=c.last.lap)
                        {
                            if(c.last!=null&&p.lap==c.last.lap+1&&p.d<50&&!p.pits)CompleteLap(data,c);
                            c.lap.Clear();c.clean=p.d<50&&!p.pits;
                        }
                        if(p.pits)c.clean=false;
                        if(c.clean&&c.lap.Count<20000)c.lap.Add(p);else if(c.lap.Count>=20000)c.clean=false;
                        foreach(var e in c.pending.ToArray())
                        {
                            e.samples.Add(p);
                            if(t>=e.b.t+Window-.001){Finish(data,e);c.pending.Remove(e);}
                        }
                        if(c.last!=null&&c.last.pits!=p.pits&&Dist(c.last,p)>.1)
                        {
                            if(c.pending.Count<4&&c.history.Count>0&&c.history.Peek().t<=t-Window+.5)
                                c.pending.Add(new Event{a=c.last,b=p,entry=p.pits,session=session,samples=c.history.Concat(new[]{p}).ToList()});
                            else data.rejected++;
                        }
                        c.history.Enqueue(p);while(c.history.Count>0&&t-c.history.Peek().t>Window+.5)c.history.Dequeue();
                        c.last=p;
                    }
                    foreach(int slot in cars.Keys.Where(k=>!seen.Contains(k)).ToArray()){data.rejected+=cars[slot].pending.Count;cars.Remove(slot);}
                }
            }
            data.rejected+=cars.Values.Sum(c=>c.pending.Count);
            return data;
        }
        static double Segment(Point p,Point a,Point b)
        {
            double x=b.x-a.x,y=b.y-a.y,z=b.z-a.z,den=x*x+y*y+z*z;
            if(den<.01)return Dist(p,a);
            double t=Math.Max(0,Math.Min(1,((p.x-a.x)*x+(p.y-a.y)*y+(p.z-a.z)*z)/den));
            return Dist(p,new Point{x=a.x+x*t,y=a.y+y*t,z=a.z+z*t});
        }
        static double? Offset(Point p,Dictionary<int,Point> line,double length)
        {
            int bin=(int)(p.d/Bin),count=(int)Math.Ceiling(length/Bin);double best=double.PositiveInfinity;
            for(int i=-3;i<=3;i++)
            {
                int k=(bin+i+count)%count;
                if(!line.TryGetValue(k,out var a))continue;
                for(int gap=1;gap<=2;gap++)
                    if(line.TryGetValue((k+gap)%count,out var b)&&Dist(a,b)<=40)best=Math.Min(best,Segment(p,a,b));
            }
            return Finite(best)?(double?)best:null;
        }
        // Provisional crossing of an 8 m corridor around clean normal laps, NOT a proven physical junction.
        // Require near and far sustained evidence and a narrow observation bracket. No extrapolation.
        static Point Branch(Event e,Dictionary<int,Point> line,double length)
        {
            var p=e.samples.Where(x=>e.entry?x.t<e.b.t:x.t>=e.b.t).ToArray();
            if(p.Length<6)return null;
            var offsets=p.Select(x=>Offset(x,line,length)).ToArray();
            if(offsets.Any(x=>!x.HasValue))return null;
            var candidates=new List<Point>();
            for(int i=2;i<p.Length-3;i++)
            {
                bool nearBefore=offsets[i-2]<=8&&offsets[i-1]<=8&&offsets[i]<=8;
                bool farBefore=offsets[i-2]>8&&offsets[i-1]>8&&offsets[i]>8;
                bool nearAfter=offsets[i+1]<=8&&offsets[i+2]<=8&&offsets[i+3]<=8;
                bool farAfter=offsets[i+1]>8&&offsets[i+2]>8&&offsets[i+3]>8;
                if((e.entry?nearBefore&&farAfter:farBefore&&nearAfter)&&Dist(p[i],p[i+1])<=10&&Math.Abs(Delta(p[i].d,p[i+1].d,length))<=10)
                    candidates.Add(Mid(p[i],p[i+1],length));
            }
            return candidates.Count==1?candidates[0]:null;
        }
        public static Estimate Measure(string label,IEnumerable<(Point point,string session)> values,double length)
        {
            var a=values.Where(x=>x.point!=null).ToArray();var r=new Estimate{label=label,count=a.Length};
            if(a.Length==0)return r;
            // Circular median around a circular-mean anchor; reject opposing clusters.
            double sin=a.Average(x=>Math.Sin(x.point.d*2*Math.PI/length)),cos=a.Average(x=>Math.Cos(x.point.d*2*Math.PI/length));
            if(Math.Sqrt(sin*sin+cos*cos)<.5)return r;
            double anchor=Mod(Math.Atan2(sin,cos)*length/(2*Math.PI),length);
            var ds=a.Select(x=>Delta(anchor,x.point.d,length)).OrderBy(x=>x).ToArray();
            double median=Mod(anchor+(ds[(ds.Length-1)/2]+ds[ds.Length/2])/2,length);
            var nearest=a.OrderBy(x=>Math.Abs(Delta(median,x.point.d,length))).First().point;
            var errors=a.Select(x=>Math.Abs(Delta(median,x.point.d,length))).OrderBy(x=>x).ToArray();
            var inliers=a.Where(x=>Math.Abs(Delta(median,x.point.d,length))<=Tolerance).ToArray();
            r.distance=Math.Round(median,2);r.x=nearest.x;r.z=nearest.z;r.within5=Math.Round(100.0*inliers.Length/a.Length,1);
            r.p95=Math.Round(errors[Math.Max(0,(int)Math.Ceiling(.95*errors.Length)-1)],2);
            r.human=inliers.Count(x=>x.point.control==0||x.point.control==2);
            r.sessions=inliers.Select(x=>x.session).Distinct().Count();
            r.cars=inliers.GroupBy(x=>x.session).Select(g=>g.Select(x=>x.point.slot).Distinct().Count()).DefaultIfEmpty(0).Max();
            for(int i=0;i<4;i++)r.families[i]=inliers.Count(x=>x.point.family==i);
            r.enough=inliers.Length>=50&&r.within5>=95&&r.families.All(n=>n>=10)&&r.sessions>=3&&r.cars>=5&&r.human>=1;
            return r;
        }
        public static Result Analyze(string folder,string key,Func<bool> cancel)
        {
            var result=new Result{key=key,at=DateTime.UtcNow.ToString("o")};
            var reference=new Dictionary<int,Reference>();var events=new List<Event>();var captures=new HashSet<string>();
            foreach(string path in Directory.Exists(folder)?Directory.EnumerateFiles(folder,"stands-*.jsonl.gz").OrderBy(x=>x,StringComparer.Ordinal):Enumerable.Empty<string>())
            {
                if(cancel())throw new OperationCanceledException();
                Data data;
                try{data=Read(path,key,cancel);}
                catch(OperationCanceledException){throw;}
                catch{result.rejectedFiles++;continue;}
                if(data==null)continue;
                if(data.conflict){result.conflict=true;continue;}
                if(data.hash==null){result.rejectedFiles++;continue;}
                if(!captures.Add(data.capture)){result.rejectedFiles++;continue;}
                if(result.fingerprint!=null&&result.fingerprint!=data.hash){result.conflict=true;continue;}
                if(data.overflow||events.Count+data.events.Count>EventLimit){result.message="Limite d'analyse atteinte : sélectionner des captures moins nombreuses.";return result;}
                result.track=data.track;result.length=data.length;result.fingerprint=data.hash;result.files++;result.normalLaps+=data.laps;result.rejectedEvents+=data.rejected;
                events.AddRange(data.events);
                foreach(var kv in data.line){if(!reference.TryGetValue(kv.Key,out var r))reference[kv.Key]=r=new Reference();r.Merge(kv.Value);}
            }
            if(result.files==0||result.conflict){result.message=result.conflict?"Cartes différentes : séparer les révisions avant analyse.":"Aucune capture fermée avec empreinte complète.";return result;}
            var line=reference.ToDictionary(k=>k.Key,k=>k.Value.Center((k.Key+.5)*Bin)).Where(k=>k.Value!=null).ToDictionary(k=>k.Key,k=>k.Value);
            var entry=events.Where(e=>e.entry).ToArray();var exit=events.Where(e=>!e.entry).ToArray();
            bool narrow(Event e)=>Dist(e.a,e.b)<=10&&Math.Abs(Delta(e.a.d,e.b.d,result.length))<=10;
            var e1=entry.Where(narrow).Select(e=>(Mid(e.a,e.b,result.length),e.session));
            var e2=exit.Where(narrow).Select(e=>(Mid(e.a,e.b,result.length),e.session));
            var separation=entry.Select(e=>(Branch(e,line,result.length),e.session));
            var junction=exit.Select(e=>(Branch(e,line,result.length),e.session));
            result.points=new[]{Measure("Séparation candidate",separation,result.length),Measure("Transition inPits entrée",e1,result.length),Measure("Transition inPits sortie",e2,result.length),Measure("Jonction candidate",junction,result.length)};
            var p=result.points;
            if(p.All(x=>x.distance.HasValue))
            {
                double a=Mod(p[1].distance.Value-p[0].distance.Value,result.length),b=Mod(p[2].distance.Value-p[1].distance.Value,result.length),c=Mod(p[3].distance.Value-p[2].distance.Value,result.length);
                result.ready=p.All(x=>x.enough)&&a>0&&b>5&&c>0&&a+b+c<result.length/2;
            }
            result.traces=new[]{line.OrderBy(x=>x.Key).Select(x=>new[]{x.Value.x,x.Value.z}).ToArray()}
                .Concat(entry.Take(6).Concat(exit.Take(6)).Select(e=>e.samples.Select(s=>new[]{s.x,s.z}).ToArray())).ToArray();
            result.message=result.ready?"Seuils locaux atteints : vérifier les quatre points dans LMU avant validation.":"À compléter : preuves insuffisantes ou points non concordants.";
            return result;
        }
        public static bool Start(string key,Func<bool> cancel,out string message)
        {
            lock(Gate)
            {
                if(busy||cancel()||!PitCapture.KnownLayout(key)){message="Analyse indisponible : quitter la piste et attendre la fin de la collecte.";return false;}
                busy=true;current=new Result{key=key,phase="running",message="Lecture des captures fermées…"};
                var thread=new Thread(()=>{
                    Result r;
                    try
                    {
                        r=Analyze(PitCapture.Folder,key,cancel);
                        if(cancel())throw new OperationCanceledException();
                        string name="analyse-"+Guid.NewGuid().ToString("N")+".json";
                        r.reportPath=Path.Combine(Folder,name);
                        string error=SafeFile.Save(r.reportPath,r);if(error!=null){r.reportPath=null;r.message+=" Rapport non sauvegardé : "+error;}
                    }
                    catch(OperationCanceledException){r=new Result{key=key,phase="cancelled",message="Analyse interrompue : retour en piste."};}
                    catch(Exception ex){r=new Result{key=key,phase="error",message="Analyse impossible : "+ex.Message};}
                    lock(Gate){current=r;busy=false;}
                }){IsBackground=true,Priority=ThreadPriority.BelowNormal,Name="EnduranceManager.PitCalibration"};
                thread.Start();message="Analyse lancée hors piste.";return true;
            }
        }
        public static bool Retain(string key,out string message)
        {
            lock(Gate)
            {
                var r=current;
                if(busy||r==null||r.key!=key||!r.ready||r.reportPath==null){message="Proposition non éligible.";return false;}
                // Explicit review export, deliberately NOT a PitCatalog snapshot.
                string path=Path.Combine(Folder,"proposition-"+Guid.NewGuid().ToString("N")+".json");
                string error=SafeFile.Save(path,new {format=1,validated=false,reviewed=true,report=r.reportPath,r.key,r.track,r.length,r.fingerprint,r.points});
                if(error!=null){message=error;return false;}
                r.retained=true;message="Proposition retenue pour contrôle LMU, catalogue inchangé.";return true;
            }
        }
    }
}
