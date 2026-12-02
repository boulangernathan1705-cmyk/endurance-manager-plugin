// Opt-in local calibration capture. No sharing, no change to wall geometry or the usual recorder.
// One scoring frame per game timestamp; map requested independently of site/live sharing.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public static class PitCapture
    {
        static readonly object Gate = new object();
        static readonly HttpClient MapClient = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        const string MapUrl = "http://localhost:6397/rest/watch/trackmap";
        static StreamWriter writer;
        static FileStream stream;
        static int generation, epoch, frames, mapCount, attempts;
        static bool mapBusy;
        static string trackKey, file, failure;
        static double lastEt = double.NaN;
        static DateTime started, nextMap;
        static readonly HashSet<string> maps = new HashSet<string>();
        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Endurance Manager", "Collecte stands");
        public static bool Recording { get { lock (Gate) return writer != null; } }
        public static string Status
        {
            get { lock (Gate) return (writer != null ? "Capture en cours" : file != null ? "Dernière capture" : "Prêt") +
                (file == null ? "" : $" · {frames} images scoring · {mapCount} carte(s) · {Path.GetFileName(file)}") +
                (failure == null ? "" : " · " + failure); }
        }
        public static void Start()
        {
            lock (Gate)
            {
                if (writer != null) return;
                Directory.CreateDirectory(Folder);
                file = Path.Combine(Folder, "stands-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0,8) + ".jsonl.gz");
                stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                try
                {
                    writer = new StreamWriter(new GZipStream(stream, CompressionLevel.Fastest), new UTF8Encoding(false), 65536);
                    generation++; epoch = frames = mapCount = attempts = 0; mapBusy = false; maps.Clear();
                    trackKey = failure = null; lastEt = double.NaN; nextMap = DateTime.MinValue; started = DateTime.UtcNow;
                    Write(new { kind = "header", format = 1, capture = Guid.NewGuid().ToString("N"), started = started.ToString("o"),
                        fields = new[] { "slot", "class", "control", "lap", "lapDist", "x", "y", "z", "speedKmh", "inPits", "pitState", "garage", "finish", "sector" } });
                }
                catch { StopLocked(); throw; }
            }
        }
        public static void Stop() { lock (Gate) StopLocked(); }
        static void StopLocked()
        {
            generation++;
            try { writer?.Dispose(); } catch { failure = "Écriture incomplète"; }
            try { stream?.Dispose(); } catch { }
            writer = null; stream = null; mapBusy = false;
        }
        static void Write(object value) => writer.WriteLine(JsonConvert.SerializeObject(value, Formatting.None));
        static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        static double D(byte[] b, int p) => BitConverter.ToDouble(b, p);
        static int I(byte[] b, int p) => BitConverter.ToInt32(b, p);
        static string Text(byte[] b, int p, int n) { int end = Array.IndexOf(b, (byte)0, p, n); return Encoding.UTF8.GetString(b, p, end < 0 ? n : end-p).Trim(); }
        static double? R(double n) => Finite(n) ? (double?)Math.Round(n, 3) : null;
        // The same scoring offsets already used by LmuMemory and LiveShare, no names/telemetry/setup.
        // Keep garage/finish/control flags even when not moving, so offline validation can reject jumps.
        public static object[][] Cars(byte[] b)
        {
            if (b == null || b.Length < LmuMemory.Size) return new object[0][];
            int count = I(b, LmuMemory.ScoringInfo + 104);
            if (count < 0 || count > LmuMemory.MaxVehicles) return new object[0][];
            var cars = new List<object[]>(count);
            for (int i = 0; i < count; i++)
            {
                int p = LmuMemory.VehScoring + i * LmuMemory.VehSize;
                double d = D(b,p+104), x=D(b,p+264), y=D(b,p+272), z=D(b,p+280);
                if (!Finite(d) || !Finite(x) || !Finite(y) || !Finite(z)) continue;
                double vx=D(b,p+288),vy=D(b,p+296),vz=D(b,p+304);
                cars.Add(new object[] { I(b,p), Text(b,p+200,32), (sbyte)b[p+197], BitConverter.ToInt16(b,p+100),
                    R(d), R(x), R(y), R(z), R(Math.Sqrt(vx*vx+vy*vy+vz*vz)*3.6), b[p+198]!=0, b[p+457], b[p+507]!=0, (sbyte)b[p+103], (sbyte)b[p+102] });
            }
            return cars.ToArray();
        }
        public static void Observe(byte[] b, Sample s)
        {
            lock (Gate)
            {
                if (writer == null) return;
                try
                {
                    if ((DateTime.UtcNow-started).TotalMinutes>=90 || stream.Length>=100L*1024*1024) { StopLocked(); return; }
                    if (b==null || b.Length<LmuMemory.Size || string.IsNullOrWhiteSpace(s.Track)) return;
                    double et=D(b,LmuMemory.ScoringInfo+68), length=D(b,LmuMemory.ScoringInfo+88);
                    if (!Finite(et) || !Finite(length) || length<=100) return;
                    string layout=PitMemory.Key(s.Track,length), key=layout+"|"+s.Session;
                    if (trackKey!=key || et<lastEt-.1)
                    {
                        trackKey=key; epoch++; lastEt=double.NaN; attempts=0; nextMap=DateTime.MinValue;
                    }
                    if (Finite(lastEt) && et<=lastEt) return;
                    lastEt=et;
                    var cars=Cars(b);
                    if (cars.Length==0) return;
                    Write(new { kind="frame", track=s.Track, length, session=s.Session, epoch, et, me=s.Id, cars });
                    frames++;
                    if (frames%50==0) writer.Flush();
                    if (!maps.Contains(layout) && !mapBusy && attempts<3 && DateTime.UtcNow>=nextMap)
                    {
                        mapBusy=true; attempts++; nextMap=DateTime.UtcNow.AddSeconds(25);
                        int token=generation; string expected=trackKey, name=s.Track;
                        ThreadPool.QueueUserWorkItem(_=>ReadMap(token,expected,layout,name,length));
                    }
                }
                catch { failure="Capture interrompue (écriture)"; StopLocked(); }
            }
        }
        // Keep all point types and original order; no inference that a type is the pit lane.
        public static JArray MapPoints(string raw)
        {
            var answer=JToken.Parse(raw);
            var points=answer as JArray ?? answer.Children<JProperty>().Select(p=>p.Value).OfType<JArray>().FirstOrDefault();
            if(points==null) return null;
            var clean=new JArray();
            foreach(var p in points)
            {
                if(!(p is JObject) || !Number(p["x"]) || !Number(p["z"])) continue;
                clean.Add(new JObject { ["x"]=p["x"].DeepClone(), ["y"]=Number(p["y"])?p["y"].DeepClone():JValue.CreateNull(),
                    ["z"]=p["z"].DeepClone(), ["type"]=p["type"]?.DeepClone()??JValue.CreateNull() });
            }
            return clean.Count>=100?clean:null;
        }
        static bool Number(JToken t) => t!=null && (t.Type==JTokenType.Integer || t.Type==JTokenType.Float) && Finite((double)t);
        static void ReadMap(int token,string expected,string layout,string name,double length)
        {
            JArray points=null;
            try { points=MapPoints(MapClient.GetStringAsync(MapUrl).GetAwaiter().GetResult()); } catch { }
            lock(Gate)
            {
                if(token!=generation || writer==null) return;
                mapBusy=false;
                // A late answer from the previous circuit must not be assigned to the next layout.
                if(trackKey!=expected || points==null || maps.Contains(layout)) return;
                try
                {
                    Write(new { kind="map", track=name, length, points }); writer.Flush();
                    maps.Add(layout); mapCount++;
                }
                catch { failure="Capture interrompue (carte)"; StopLocked(); }
            }
        }
    }
}
