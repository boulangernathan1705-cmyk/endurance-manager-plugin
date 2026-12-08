// DEV Imola: the track map is loaded once, off the scoring thread. Only nearby cars
// are projected; this is a temporary experiment, not a validated catalogue entry.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public sealed class PitEntrySpatial
    {
        public const string Fingerprint="v2:e3ac0ff866b2c33b31dfe4a1522c057ba7b06f61bee4add63953e2dfe9131689";
        public sealed class Point
        {
            public readonly double X,Y,Z;
            public Point(double x,double y,double z){X=x;Y=y;Z=z;}
        }
        sealed class Segment
        {
            public readonly Point A,B;
            public readonly double Start,Length;
            public Segment(Point a,Point b,double start){A=a;B=b;Start=start;Length=Math.Sqrt(Squared(a,b));}
            public double Project(Point p,out double f)
            {
                double dx=B.X-A.X,dy=B.Y-A.Y,dz=B.Z-A.Z;
                f=Length>.001?Clamp(((p.X-A.X)*dx+(p.Y-A.Y)*dy+(p.Z-A.Z)*dz)/(Length*Length)):0;
                double x=p.X-A.X-f*dx,y=p.Y-A.Y-f*dy,z=p.Z-A.Z-f*dz;
                return x*x+y*y+z*z;
            }
        }
        static readonly HttpClient Client=new HttpClient{Timeout=TimeSpan.FromSeconds(4)};
        static readonly object Gate=new object();
        static volatile PitEntrySpatial ready;
        static int attempts;
        static bool loading;
        static DateTime retry;
        public static string Status {get{if(ready!=null)return "active";lock(Gate)return attempts>=3&&!loading?"unavailable":"loading";}}
        public static PitEntrySpatial GetOrLoad()
        {
            if(ready!=null)return ready;
            lock(Gate)
            {
                if(ready!=null||loading||attempts>=3||DateTime.UtcNow<retry)return ready;
                loading=true;attempts++;
                ThreadPool.QueueUserWorkItem(_=>{
                    try
                    {
                        var map=PitCapture.MapPoints(Client.GetStringAsync("http://localhost:6397/rest/watch/trackmap").GetAwaiter().GetResult());
                        if(PitFingerprint.Create(map,PitPreview.Length)==Fingerprint)
                            ready=Build(map);
                    }
                    catch (Exception failure) { Report.Error("PitEntrySpatial.Map", failure); }
                    finally{lock(Gate){loading=false;retry=DateTime.UtcNow.AddSeconds(5);}}
                });
                return null;
            }
        }
        readonly Segment[] main,pit;
        readonly double start,end,loX,hiX,loZ,hiZ;
        PitEntrySpatial(Segment[] main,Segment[] pit,double start,double end)
        {
            this.main=main;this.pit=pit;this.start=start;this.end=end;
            loX=pit.Min(s=>Math.Min(s.A.X,s.B.X))-7;hiX=pit.Max(s=>Math.Max(s.A.X,s.B.X))+7;
            loZ=pit.Min(s=>Math.Min(s.A.Z,s.B.Z))-7;hiZ=pit.Max(s=>Math.Max(s.A.Z,s.B.Z))+7;
        }
        static bool Finite(double x)=>!double.IsNaN(x)&&!double.IsInfinity(x);
        static double Clamp(double x)=>Math.Max(0,Math.Min(1,x));
        static double Smooth(double x){x=Clamp(x);return x*x*(3-2*x);}
        static double Squared(Point a,Point b){double x=a.X-b.X,y=a.Y-b.Y,z=a.Z-b.Z;return x*x+y*y+z*z;}
        static Segment[] Segments(Point[] points,bool closed)
        {
            var output=new List<Segment>();double d=0;
            for(int i=0;i<points.Length-(closed?0:1);i++){var s=new Segment(points[i],points[(i+1)%points.Length],d);if(s.Length>.001){output.Add(s);d+=s.Length;}}
            return output.ToArray();
        }
        static double Anchor(Segment[] segments,double x,double z,out double error)
        {
            error=double.PositiveInfinity;double along=0;
            foreach(var s in segments)
            {
                double dx=s.B.X-s.A.X,dz=s.B.Z-s.A.Z,den=dx*dx+dz*dz;
                double t=den>.001?Clamp(((x-s.A.X)*dx+(z-s.A.Z)*dz)/den):0;
                double ex=x-s.A.X-t*dx,ez=z-s.A.Z-t*dz,e=ex*ex+ez*ez;
                if(e<error){error=e;along=s.Start+t*s.Length;}
            }
            return along;
        }
        static PitEntrySpatial Build(JArray map)
        {
            var lines=PitFingerprint.Circulation(map);if(lines==null)return null;
            Point[] Read(int type)=>lines.Where(p=>(int)p["type"]==type).Select(p=>new Point((double)p["x"],(double)p["y"],(double)p["z"])).ToArray();
            return Prepare(Read(0),Read(1),397.79646597700253,68.649261741722185,325.8575,40.892);
        }
        // Select only the segments at the measured entry. The main-line comparison includes
        // all nearby segments, not the whole track at every scoring update.
        public static PitEntrySpatial Prepare(Point[] road,Point[] branch,double sx,double sz,double ex,double ez)
        {
            if(road==null||branch==null||road.Length<2||branch.Length<2)return null;
            var all=Segments(branch,false);
            double a=Anchor(all,sx,sz,out double ae),b=Anchor(all,ex,ez,out double be);
            if(ae>36||be>36||b-a<20||b-a>200)return null;
            var local=all.Where(s=>s.Start+s.Length>=a&&s.Start<=b+15).ToArray();
            if(local.Length==0||local.Any(s=>s.Length>20))return null;
            double lx=local.Min(s=>Math.Min(s.A.X,s.B.X))-25,hx=local.Max(s=>Math.Max(s.A.X,s.B.X))+25;
            double lz=local.Min(s=>Math.Min(s.A.Z,s.B.Z))-25,hz=local.Max(s=>Math.Max(s.A.Z,s.B.Z))+25;
            var nearby=Segments(road,true).Where(s=>Math.Max(s.A.X,s.B.X)>=lx&&Math.Min(s.A.X,s.B.X)<=hx&&Math.Max(s.A.Z,s.B.Z)>=lz&&Math.Min(s.A.Z,s.B.Z)<=hz).ToArray();
            return nearby.Length==0?null:new PitEntrySpatial(nearby,local,a,b);
        }
        public bool TryProject(double x,double y,double z,double raw,out double corrected)
        {
            corrected=raw;
            if(!Finite(x)||!Finite(y)||!Finite(z)||!Finite(raw)||x<loX||x>hiX||z<loZ||z>hiZ)return false;
            var p=new Point(x,y,z);double best=double.PositiveInfinity,along=0;
            foreach(var s in pit){double e=s.Project(p,out double f);if(e<best){best=e;along=s.Start+f*s.Length;}}
            if(best>25||along<start||along>end+15)return false;
            double road=double.PositiveInfinity;
            foreach(var s in main)road=Math.Min(road,s.Project(p,out _));
            // Require unambiguous proximity to the pit centreline, not simply being near
            // the gate. Normal track traffic and ambiguous positions retain the old path.
            if(road<49||Math.Sqrt(road)-Math.Sqrt(best)<3)return false;
            double target=PitPreview.Separation+(along-start)/(end-start)*(PitPreview.Entry-PitPreview.Separation);
            if(Math.Abs(raw-target)>100)return false;
            // Blend correction in/out across the entry only. No correction at the exit.
            double weight=Smooth((along-start)/12)*Smooth((end+15-along)/15);
            corrected=raw+(target-raw)*weight;
            return true;
        }
    }

    // DEV only: one spatial method for both slips, independent of circuit names.
    // The map defines the corridor, real scoring passages define its four lap-distance anchors.
    // No disk or catalogue writes. Until two coherent complete passages, keep the old rendering.
    public sealed class PitSpatialRoute
    {
        public sealed class Geometry
        {
            public double entry, span, slipIn, slipOut;
            public bool spatial = true, preview = true, validated = false;
        }
        sealed class Segment
        {
            public PitEntrySpatial.Point A,B;
            public double Start,Length;
            public double Project(PitEntrySpatial.Point p,out double at)
            {
                double x=B.X-A.X,y=B.Y-A.Y,z=B.Z-A.Z;
                double t=Math.Max(0,Math.Min(1,((p.X-A.X)*x+(p.Y-A.Y)*y+(p.Z-A.Z)*z)/(Length*Length)));
                at=Start+t*Length;
                x=p.X-A.X-t*x;y=p.Y-A.Y-t*y;z=p.Z-A.Z-t*z;
                return x*x+y*y+z*z;
            }
        }
        sealed class Reading
        {
            public double Et,D,Along;
            public bool Pits;
            public PitEntrySpatial.Point Point;
        }
        sealed class Passage
        {
            public Reading Last;
            public double[] D=new double[4], A=new double[4];
            public int Next;
        }
        sealed class Evidence
        {
            public double[] D,A;
        }
        static readonly HttpClient Client=new HttpClient{Timeout=TimeSpan.FromSeconds(4)};
        readonly object loadGate=new object();
        readonly string track;
        readonly double length;
        readonly int session;
        public bool Matches(string name,double metres,int code)=>track==name&&length==metres&&session==code;
        volatile PitSpatialRoute prepared;
        int attempts;
        bool loading;
        DateTime retry;
        public PitSpatialRoute(string track,double length,int session){this.track=track;this.length=length;this.session=session;}
        public PitSpatialRoute GetOrLoad()
        {
            if(prepared!=null)return prepared;
            lock(loadGate)
            {
                if(prepared!=null||loading||attempts>=3||DateTime.UtcNow<retry)return prepared;
                loading=true;attempts++;
                ThreadPool.QueueUserWorkItem(_=>{
                    try
                    {
                        var map=PitCapture.MapPoints(Client.GetStringAsync("http://localhost:6397/rest/watch/trackmap").GetAwaiter().GetResult());
                        prepared=Prepare(map,length);
                    }
                    catch(Exception failure){Report.Error("PitSpatialRoute.Map",failure);}
                    finally{lock(loadGate){loading=false;retry=DateTime.UtcNow.AddSeconds(5);}}
                });
                return null;
            }
        }
        public string Status
        {
            get { var p=prepared; if(p!=null)return p.Result!=null?"active":"learning"; lock(loadGate)return attempts>=3&&!loading?"unavailable":"loading"; }
        }
        Segment[] road,pit;
        double start,end,minX,maxX,minZ,maxZ;
        readonly Dictionary<int,Passage> passages=new Dictionary<int,Passage>();
        Evidence pending,confirmed;
        public Geometry Result {get;private set;}
        static bool Finite(double d)=>!double.IsNaN(d)&&!double.IsInfinity(d);
        static double Mod(double d,double l)=>(d%l+l)%l;
        static double Delta(double a,double b,double l)=>Mod(b-a+l/2,l)-l/2;
        static double Dist(PitEntrySpatial.Point a,PitEntrySpatial.Point b)
        {double x=a.X-b.X,y=a.Y-b.Y,z=a.Z-b.Z;return Math.Sqrt(x*x+y*y+z*z);}
        static Segment[] Segments(PitEntrySpatial.Point[] pts,bool loop)
        {
            var list=new List<Segment>();double d=0;
            for(int i=0;i<pts.Length-(loop?0:1);i++)
            {
                var a=pts[i];var b=pts[(i+1)%pts.Length];double n=Dist(a,b);
                if(n>.001){list.Add(new Segment{A=a,B=b,Start=d,Length=n});d+=n;}
            }
            return list.ToArray();
        }
        static double Nearest(Segment[] line,PitEntrySpatial.Point p,out double along)
        {
            double best=double.PositiveInfinity;along=0;
            foreach(var s in line){double d=s.Project(p,out double a);if(d<best){best=d;along=a;}}
            return best;
        }
        public static PitSpatialRoute Prepare(JArray map,double length)
        {
            if(!Finite(length)||length<=100)return null;
            var gates=PitCalibration.MapGates(map);
            var lines=PitFingerprint.Circulation(map);
            if(gates==null||lines==null)return null;
            PitEntrySpatial.Point[] Read(int type)=>lines.Where(p=>(int)p["type"]==type)
                .Select(p=>new PitEntrySpatial.Point((double)p["x"],(double)p["y"],(double)p["z"])).ToArray();
            var main=Segments(Read(0),true);var branch=Segments(Read(1),false);
            if(main.Length==0||branch.Length==0)return null;
            var a=gates[0].center;var b=gates[1].center;
            if(Nearest(branch,new PitEntrySpatial.Point(a.x,a.y,a.z),out double start)>1||
               Nearest(branch,new PitEntrySpatial.Point(b.x,b.y,b.z),out double end)>1||end-start<30||end-start>length/2)return null;
            var local=branch.Where(s=>s.Start+s.Length>=start-20&&s.Start<=end+20).ToArray();
            double minX=local.Min(s=>Math.Min(s.A.X,s.B.X))-8,maxX=local.Max(s=>Math.Max(s.A.X,s.B.X))+8;
            double minZ=local.Min(s=>Math.Min(s.A.Z,s.B.Z))-8,maxZ=local.Max(s=>Math.Max(s.A.Z,s.B.Z))+8;
            var nearby=main.Where(s=>Math.Max(s.A.X,s.B.X)>=minX-15&&Math.Min(s.A.X,s.B.X)<=maxX+15&&Math.Max(s.A.Z,s.B.Z)>=minZ-15&&Math.Min(s.A.Z,s.B.Z)<=maxZ+15).ToArray();
            if(nearby.Length==0)return null;
            return new PitSpatialRoute(null,length,0){road=nearby,pit=local,start=start,end=end,minX=minX,maxX=maxX,minZ=minZ,maxZ=maxZ};
        }
        bool Locate(PitEntrySpatial.Point p,out double along,out double distance)
        {
            along=0;distance=double.PositiveInfinity;
            if(!Finite(p.X)||!Finite(p.Y)||!Finite(p.Z)||p.X<minX||p.X>maxX||p.Z<minZ||p.Z>maxZ)return false;
            distance=Nearest(pit,p,out along);
            return distance<=36&&along>=start-15&&along<=end+15;
        }
        bool Separate(PitEntrySpatial.Point p,double distance)
        {
            double roadDistance=Nearest(road,p,out _);
            return roadDistance>=49&&Math.Sqrt(roadDistance)-Math.Sqrt(distance)>=3;
        }
        // Only actual complete forward passages count. A discontinuity, garage or missing car
        // cannot create an anchor. A limiter transition alone is never a junction.
        public void Observe(int id,double et,double d,double x,double y,double z,bool inPits)
        {
            if(Result!=null)return;
            var point=new PitEntrySpatial.Point(x,y,z);
            if(!Finite(et)||!Finite(d)||d<0||d>length||!Locate(point,out double along,out double distance))
            {passages.Remove(id);return;}
            var next=new Reading{Et=et,D=Mod(d,length),Along=along,Pits=inPits,Point=point};
            if(!passages.TryGetValue(id,out var pass)){pass=new Passage();passages[id]=pass;}
            var prev=pass.Last;pass.Last=next;
            if(prev==null)return;
            double dt=et-prev.Et,dd=Delta(prev.D,next.D,length),da=along-prev.Along;
            if(!(dt>0&&dt<=.5&&dd>=-2&&dd<=140*dt+8&&da>=-2&&da<=140*dt+8&&Dist(prev.Point,point)<=140*dt+8))
            {pass.Next=0;return;}
            bool Cross(double gate)=>prev.Along<=gate&&along>gate;
            void Mark(int i,double at)
            {
                double f=da>.001?Math.Max(0,Math.Min(1,(at-prev.Along)/da)):.5;
                pass.A[i]=at;pass.D[i]=Mod(prev.D+f*dd,length);pass.Next=i+1;
            }
            if(!prev.Pits&&!inPits&&Cross(start)&&Separate(point,distance)){Mark(0,start);return;}
            if(pass.Next==1&&!prev.Pits&&inPits&&along>start&&along<end&&Separate(point,distance)){Mark(1,(prev.Along+along)/2);return;}
            if(pass.Next==2&&prev.Pits&&!inPits&&along>pass.A[1]&&along<end&&Separate(point,distance)){Mark(2,(prev.Along+along)/2);return;}
            if(pass.Next==3&&!prev.Pits&&!inPits&&Cross(end)){Mark(3,end);Accept(pass);pass.Next=0;}
            else if((pass.Next==1&&inPits)||(pass.Next==2&&!inPits)||(pass.Next==3&&inPits)||along>end+2)pass.Next=0;
        }
        public void ResetPassages(){prepared?.passages.Clear();passages.Clear();}
        public void Retain(HashSet<int> seen)
        {
            if(passages.Count==0)return;
            foreach(var id in passages.Keys.Where(id=>!seen.Contains(id)).ToArray())passages.Remove(id);
        }
        void Accept(Passage p)
        {
            double a=Mod(p.D[1]-p.D[0],length),b=Mod(p.D[2]-p.D[1],length),c=Mod(p.D[3]-p.D[2],length);
            if(!(a>2&&b>5&&c>2&&a+b+c<length/2&&a+b+c<3*(end-start)&&p.A[1]-start>2&&p.A[2]-p.A[1]>5&&end-p.A[2]>2))return;
            var candidate=new Evidence{D=(double[])p.D.Clone(),A=(double[])p.A.Clone()};
            if(pending==null||Enumerable.Range(0,4).Any(i=>Math.Abs(Delta(pending.D[i],candidate.D[i],length))>8||Math.Abs(pending.A[i]-candidate.A[i])>8))
            {pending=candidate;return;}
            confirmed=candidate;pending=null;
            Result=new Geometry{entry=p.D[1],span=b,slipIn=a,slipOut=c};
            passages.Clear();
        }
        public bool TryProject(double x,double y,double z,double raw,out double corrected)
        {
            corrected=raw;
            if(confirmed==null||!Finite(raw))return false;
            var point=new PitEntrySpatial.Point(x,y,z);
            if(!Locate(point,out double along,out double distance)||along<start||along>end||!Separate(point,distance))return false;
            int i=along<=confirmed.A[1]?0:along<=confirmed.A[2]?1:2;
            double t=(along-confirmed.A[i])/(confirmed.A[i+1]-confirmed.A[i]);
            double target=Mod(confirmed.D[i]+t*Mod(confirmed.D[i+1]-confirmed.D[i],length),length);
            double change=Delta(raw,target,length);
            if(Math.Abs(change)>100)return false;
            // Blend into the native longitudinal distance at both ends, symmetrically.
            double w=Math.Max(0,Math.Min(1,Math.Min(along-start,end-along)/12));w=w*w*(3-2*w);
            corrected=Mod(raw+change*w,length);
            return true;
        }
    }
}
