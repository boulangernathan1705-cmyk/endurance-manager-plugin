using System.Linq;
// Versioned cache of explicitly validated geometries; never promote local limiter estimates.
// The future server supplies this catalogue after administrative validation. Missing/invalid cache = unknown.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public static class PitCatalog
    {
        public sealed class Geometry
        {
            public string Track { get; set; }
            public double Length { get; set; }
            public string Revision { get; set; }
            public double Entry { get; set; } // beginning of limiter, projected on lap distance
            public double Span { get; set; } // end of limiter minus entry, modulo lap length
            public double SlipIn { get; set; } // separation -> beginning of limiter
            public double SlipOut { get; set; } // end of limiter -> merge
            public bool Validated { get; set; }
        }
        public sealed class Snapshot
        {
            public int Format { get; set; }
            public long Revision { get; set; }
            public bool AllKnownValidated { get; set; }
            public Geometry[] Circuits { get; set; }
        }
        static readonly object Gate=new object();
        static Dictionary<string,Geometry> known=new Dictionary<string,Geometry>();
        static bool complete;
        public static string FilePath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Endurance Manager","Circuits-valides.json");
        static bool Finite(double x)=>!double.IsNaN(x)&&!double.IsInfinity(x);
        public static bool Valid(Geometry g)=>g!=null&&g.Validated&&!string.IsNullOrWhiteSpace(g.Track)&&!string.IsNullOrWhiteSpace(g.Revision)
            &&Finite(g.Length)&&g.Length>100&&Finite(g.Entry)&&g.Entry>=0&&g.Entry<g.Length
            &&Finite(g.Span)&&g.Span>5&&g.Span<g.Length/2&&Finite(g.SlipIn)&&g.SlipIn>0&&Finite(g.SlipOut)&&g.SlipOut>0
            &&g.Span+g.SlipIn+g.SlipOut<g.Length/2;
        public static bool Complete { get { lock(Gate)return complete; } }
        public static string[] LayoutKeys() { lock(Gate)return known.Keys.ToArray(); }
        public static Geometry Get(string track,double length) { lock(Gate)return known.TryGetValue(PitMemory.Key(track,length),out var g)?g:null; }
        public static bool IsValid(Snapshot snapshot) => TryBuild(snapshot,out _);
        static bool TryBuild(Snapshot snapshot,out Dictionary<string,Geometry> next)
        {
            next=null;
            if(snapshot==null||snapshot.Format!=1||snapshot.Circuits==null||snapshot.Circuits.Length>1000||snapshot.AllKnownValidated&&snapshot.Circuits.Length==0)return false;
            next=new Dictionary<string,Geometry>();
            foreach(var g in snapshot.Circuits)
            {
                if(!Valid(g))return false;
                string key=PitMemory.Key(g.Track,g.Length);
                if(next.ContainsKey(key))return false;
                next.Add(key,g);
            }
            return true;
        }
        public static bool Replace(Snapshot snapshot)
        {
            if(!TryBuild(snapshot,out var next))return false;
            lock(Gate){known=next;complete=snapshot.AllKnownValidated&&next.Count>0;}
            return true;
        }
        public static void Load()
        {
            try { if(File.Exists(FilePath))Replace(JsonConvert.DeserializeObject<Snapshot>(File.ReadAllText(FilePath))); } catch (Exception failure) { Report.Error("PitCatalog.Load", failure); }
        }
        // Only files created with a single, explicit layout in their header qualify.
        // Old/malformed/mixed captures are deliberately retained for manual audit.
        public static int CleanupValidated(string folder)
        {
            int removed=0;
            if(!Directory.Exists(folder))return 0;
            foreach(string path in Directory.EnumerateFiles(folder,"stands-*.jsonl.gz"))
            {
                try
                {
                    bool discard=false;
                    using(var input=File.OpenRead(path))
                    using(var gzip=new GZipStream(input,CompressionMode.Decompress))
                    using(var reader=new StreamReader(gzip))
                    {
                        string line=reader.ReadLine();
                        if(line==null||line.Length>8192)continue;
                        var h=JObject.Parse(line);
                        string track=(string)h["track"];
                        double? length=(double?)h["length"];
                        discard=(string)h["kind"]=="header"&&(int?)h["format"]==1&&(bool?)h["singleLayout"]==true
                            &&!string.IsNullOrWhiteSpace(track)&&length.HasValue&&Finite(length.Value)&&Get(track,length.Value)!=null;
                    }
                    if(discard){File.Delete(path);removed++;}
                }
                catch { } // active files, malformed files, access denied: retain
            }
            return removed;
        }
    }
}
