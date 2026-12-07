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
}
