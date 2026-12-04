// Local calibration capture, enabled by default but optional. No sharing, no change to wall geometry or the usual recorder.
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
        public const int TargetPassages=20, TargetFamily=5, TargetSessions=2, TargetCars=5, DiagnosticPassages=50;
        public const int TargetHuman=1;
        public const double TargetAgreement=95, TargetTolerance=5;
        public static object Targets => new { passages=TargetPassages, family=TargetFamily, sessions=TargetSessions, cars=TargetCars, human=TargetHuman, agreement=TargetAgreement, tolerance=TargetTolerance, diagnostic=DiagnosticPassages };
        static readonly object Gate = new object();
        static readonly HttpClient MapClient = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        const string MapUrl = "http://localhost:6397/rest/watch/trackmap";
        static StreamWriter writer;
        static FileStream stream;
        static int generation, epoch, frames, mapCount, attempts;
        static bool mapBusy;
        static string trackKey, file, failure;
        static double lastEt = double.NaN;
        static string autoKey, trackName;
        static bool currentValidated;
        static bool hasCurrentLayout;
        static double autoEt = double.NaN;
        static bool autoAttempted;
        static DateTime lastDriving;
        const long FolderBudget = 500L * 1024 * 1024;
        static readonly PassageCounter passages = new PassageCounter();
        // Only the dedicated worker may touch the capture stream, disk or compression.
        const int ScoringEnd = LmuMemory.VehScoring + LmuMemory.MaxVehicles * LmuMemory.VehSize;
        const int QueueLimit = 8;
        sealed class Work { public bool Enabled, Driving, End, Suspend; public byte[] Buffer; public Sample Sample; }
        static readonly object QueueGate = new object();
        static readonly Queue<Work> queue = new Queue<Work>();
        static readonly Stack<byte[]> pool = new Stack<byte[]>();
        static readonly AutoResetEvent ready = new AutoResetEvent(false);
        static Thread worker;
        static bool accepting = true;
        static int queuedFrames, dropped;
        static string offeredTrack;
        static int offeredSession;
        static double offeredLength, offeredEt = double.NaN;
        static bool offeredEnabled, offeredDriving, offeredValidated;
        static DateTime offeredAt, catalogAt;
        static volatile object progress;
        static volatile string status = "Prêt";
        static volatile bool recording;
        static DateTime publishedAt;
        static Dictionary<string, Coverage> coverageByLayout;
        static Coverage coverage;
        static string coverageKey;
        static bool countedSession, coverageDirty, summaryDirty;
        static volatile LayoutSummary[] summaries = new LayoutSummary[0];
        static volatile string activeLayout;
        public sealed class LayoutSummary
        {
            public string key, track;
            public double length;
            public int entries, exits, sessions, cars, humanEntries, humanExits, maps;
            public bool countsReady, validated, fingerprintConflict;
            public string fingerprint;
            public object families;
        }

        // Copy only counters, never capture files. Keys keep separate layouts with the same name.
        public static LayoutSummary[] Summarize(IDictionary<string,Coverage> source, IEnumerable<string> validated)
        {
            var valid = new HashSet<string>(validated ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            return (source?.Keys ?? Enumerable.Empty<string>()).Concat(valid).Distinct(StringComparer.Ordinal).Select(key =>
            {
                int split = key.LastIndexOf('|');
                if (split <= 0 || !double.TryParse(key.Substring(split+1), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double length) || !Finite(length) || length <= 100) return null;
                Coverage c = null;
                source?.TryGetValue(key,out c);
                if(c==null || c.Entries?.Length!=4 || c.Exits?.Length!=4) c=new Coverage();
                return new LayoutSummary { key=key, track=key.Substring(0,split), length=length,
                    entries=c.Entries.Sum(), exits=c.Exits.Sum(), sessions=c.Sessions, cars=c.Cars,
                    humanEntries=c.HumanEntries, humanExits=c.HumanExits, maps=c.Map?1:0,
                    countsReady=c.CountsReady, validated=valid.Contains(key), families=c.Families(),fingerprint=c.Fingerprint,fingerprintConflict=c.FingerprintConflict };
            }).Where(x=>x!=null).OrderBy(x=>x.track,StringComparer.OrdinalIgnoreCase).ThenBy(x=>x.length).ToArray();
        }
        // Immutable copies published by the worker; API never blocks on compression or file reads.
        public static Dictionary<string,string> ResolveAliases(IDictionary<string,string> manual) => PitFingerprint.Resolve(summaries.Select(x=>(x.key,x.fingerprint,x.fingerprintConflict)),manual);
        public static bool KnownLayout(string key) => summaries.Any(x=>x.key==key) || PitCatalog.LayoutKeys().Contains(key,StringComparer.Ordinal);
        public static object LayoutProgress
        {
            get
            {
                var current = summaries;
                var validated = PitCatalog.LayoutKeys();
                var valid = new HashSet<string>(validated, StringComparer.Ordinal);
                var existing = new HashSet<string>(current.Select(x=>x.key), StringComparer.Ordinal);
                var missing = Summarize(null,validated.Where(k=>!existing.Contains(k)));
                var layouts = current.Concat(missing).Select(x=>new {
                    x.key,x.track,x.length,x.entries,x.exits,x.sessions,x.cars,x.humanEntries,x.humanExits,x.maps,
                    x.countsReady,x.families,x.fingerprint,x.fingerprintConflict,validated=valid.Contains(x.key)
                }).OrderBy(x=>x.track,StringComparer.OrdinalIgnoreCase).ThenBy(x=>x.length).ToArray();
                return new { layouts, active=recording?activeLayout:null, catalogueComplete=PitCatalog.Complete, targets=Targets };
            }
        }
        static void LoadCoverage()
        {
            if(coverageByLayout==null)coverageByLayout=SafeFile.Load<Dictionary<string,Coverage>>(CoveragePath,out _)??new Dictionary<string,Coverage>();
        }
        // Rebuild only the fingerprint metadata from the existing closed captures. Never reset
        // passage counts, catalogue or aliases. Old v1 conflicts are cleared only by a complete v2 analysis.
        internal static void RecordAnalyzedFingerprint(string key,string hash,bool conflict,int rejectedFiles)
        {
            if(string.IsNullOrEmpty(key)||rejectedFiles!=0)return;
            lock(Gate)
            {
                if(recording)return;
                LoadCoverage();
                if(!coverageByLayout.TryGetValue(key,out var c)||c==null)return;
                if(conflict){c.FingerprintConflict=true;}
                else
                {
                    if(string.IsNullOrEmpty(hash)||!hash.StartsWith("v2:",StringComparison.Ordinal))return;
                    // Current v2 evidence may come from captures no longer present: retain a real conflict.
                    if(c.Fingerprint?.StartsWith("v2:",StringComparison.Ordinal)==true)
                    {
                        if(c.Fingerprint!=hash)c.FingerprintConflict=true;
                    }
                    else {c.Fingerprint=hash;c.FingerprintConflict=false;}
                }
                coverageDirty=true;summaryDirty=true;SaveCoverage();PublishSummary();
            }
        }
        static void PublishSummary()
        {
            if(!summaryDirty)return;
            summaries=Summarize(coverageByLayout,null);
            summaryDirty=false;
        }
        static readonly HashSet<int> sessionCars = new HashSet<int>();
        static string CoveragePath => Path.Combine(Path.GetDirectoryName(Folder), "Collecte-progression.json");
        public sealed class Coverage
        {
            public int[] Entries = new int[4], Exits = new int[4];
            public int Sessions, Cars, HumanEntries, HumanExits;
            public bool Map;
            public string Fingerprint;
            public bool FingerprintConflict;
            public int MissingEntries => Math.Max(0,TargetPassages-Entries.Sum());
            public int MissingExits => Math.Max(0,TargetPassages-Exits.Sum());
            // AI passages count for collection. Human proof and spatial concordance are checked per candidate by calibration.
            public bool CountsReady => MissingEntries==0 && MissingExits==0 && Entries.All(n=>n>=TargetFamily) && Exits.All(n=>n>=TargetFamily) && Sessions>=TargetSessions && Cars>=TargetCars && Map;
            public object Families() => new[]{"Hypercar","LMP2","LMP3","GT"}.Select((name,i)=>new { name, entries=Entries[i], exits=Exits[i], missingEntries=Math.Max(0,TargetFamily-Entries[i]), missingExits=Math.Max(0,TargetFamily-Exits[i]) }).ToArray();
        }
        static void SelectCoverage(string track,double length)
        {
            string key=PitMemory.Key(track,length);
            if(key==coverageKey && coverage!=null)return;
            LoadCoverage();
            if(!coverageByLayout.TryGetValue(key,out coverage)||coverage==null||coverage.Entries?.Length!=4||coverage.Exits?.Length!=4)
                coverageByLayout[key]=coverage=new Coverage();
            coverageKey=key; activeLayout=key; summaryDirty=true;
        }
        static void SaveCoverage()
        {
            if(!coverageDirty || coverageByLayout==null)return;
            if(SafeFile.Save(CoveragePath,coverageByLayout)==null)coverageDirty=false;
            else failure="Progression non sauvegardée · captures conservées";
        }
        static void CountPassage(int family,bool entry,int id,int control)
        {
            if(coverage==null)return;
            if(entry)coverage.Entries[family]++;else coverage.Exits[family]++;
            if(control==0||control==2){if(entry)coverage.HumanEntries++;else coverage.HumanExits++;}
            if(!countedSession){coverage.Sessions++;countedSession=true;}
            sessionCars.Add(id);coverage.Cars=Math.Max(coverage.Cars,sessionCars.Count);
            coverageDirty=true; summaryDirty=true;
        }
        static void Publish(bool force=false)
        {
            var now=DateTime.UtcNow;
            if(!force && now-publishedAt<TimeSpan.FromSeconds(1))return;
            publishedAt=now; recording=writer!=null; PublishSummary();
            status=(recording?"Capture en cours":file!=null?"Dernière capture":"Prêt")+
                (file==null?"":$" · {frames} images scoring · {mapCount} carte(s) · {Path.GetFileName(file)}")+
                (failure==null?"":" · "+failure);
            var c=coverage??new Coverage();
            progress=new { track=trackName, frames, maps=c.Map?1:0, entries=c.Entries.Sum(), exits=c.Exits.Sum(), families=c.Families(),
                missingEntries=c.MissingEntries, missingExits=c.MissingExits, sessions=c.Sessions, missingSessions=Math.Max(0,TargetSessions-c.Sessions),
                cars=c.Cars, missingCars=Math.Max(0,TargetCars-c.Cars), humanEntries=c.HumanEntries, humanExits=c.HumanExits,
                countsReady=c.CountsReady, dropped=Volatile.Read(ref dropped), complete=hasCurrentLayout?currentValidated:PitCatalog.Complete };
        }
        public static void Initialize()
        {
            lock(Gate){LoadCoverage();summaryDirty=true;PublishSummary();}
            lock(QueueGate){if(worker==null){accepting=true;progress=null;status="Prêt";recording=false;dropped=0;}}
        }
        static void StartWorker()
        {
            if(worker!=null)return;
            worker=new Thread(WorkLoop){IsBackground=true,Name="EnduranceManager.PitCapture",Priority=ThreadPriority.BelowNormal};
            worker.Start();
        }
        // Producer: copy only scoring bytes into a bounded reusable buffer, never wait on disk.
        public static void Offer(bool enabled,bool driving,byte[] b,Sample s)
        {
            lock(QueueGate)
            {
                if(!accepting)return;
                var now=DateTime.UtcNow;
                if(!driving)
                {
                    if(worker==null || (!offeredDriving && offeredEnabled==enabled && now-offeredAt<TimeSpan.FromSeconds(1)))return;
                    offeredDriving=false;offeredEnabled=enabled;offeredAt=now;offeredEt=double.NaN;
                    if(queuedFrames>=QueueLimit)return;
                    queue.Enqueue(new Work{Enabled=enabled});queuedFrames++;ready.Set();return;
                }
                if(b==null||b.Length<ScoringEnd||string.IsNullOrWhiteSpace(s.Track))return;
                double et=D(b,LmuMemory.ScoringInfo+68),length=D(b,LmuMemory.ScoringInfo+88);
                if(!Finite(et)||!Finite(length)||length<=100)return;
                bool context=offeredTrack!=s.Track||offeredLength!=length||offeredSession!=s.Session||et<offeredEt-.1;
                if(context||now>=catalogAt){bool valid=PitCatalog.Get(s.Track,length)!=null;context|=valid!=offeredValidated;offeredValidated=valid;catalogAt=now.AddSeconds(1);}
                bool changed=context||!offeredDriving||enabled!=offeredEnabled;
                if(!changed && (!enabled||offeredValidated||et==offeredEt))return;
                if(queuedFrames>=QueueLimit){Interlocked.Increment(ref dropped);Perf.Count("Collecte stands · trames ignorées (file pleine)");return;}
                StartWorker();
                byte[] copy=pool.Count>0?pool.Pop():new byte[ScoringEnd];
                Buffer.BlockCopy(b,LmuMemory.ScoringInfo,copy,LmuMemory.ScoringInfo,ScoringEnd-LmuMemory.ScoringInfo);
                queue.Enqueue(new Work{Enabled=enabled,Driving=true,Buffer=copy,Sample=s});queuedFrames++;
                offeredTrack=s.Track;offeredLength=length;offeredSession=s.Session;offeredEt=et;offeredDriving=true;offeredEnabled=enabled;offeredAt=now;
                ready.Set();
            }
        }
        static void WorkLoop()
        {
            while(true)
            {
                Work w;
                lock(QueueGate)
                {
                    if(queue.Count==0){if(!accepting)break;w=null;}
                    else {w=queue.Dequeue();if(!w.End&&!w.Suspend)queuedFrames--;}
                }
                if(w==null){ready.WaitOne();continue;}
                try
                {
                    lock(Gate)
                    {
                        if(w.End||w.Suspend)
                        {
                            StopLocked();
                            if(w.End){autoKey=null;autoEt=double.NaN;autoAttempted=false;countedSession=false;sessionCars.Clear();}
                            else autoAttempted=false;
                        }
                        else {long started=Perf.Begin();try{AutoTick(w.Enabled,w.Driving,w.Buffer,w.Sample);}finally{Perf.End("Collecte stands · worker (calculs, gzip, disque)",started);}}
                        Publish(w.End||w.Suspend||recording!=(writer!=null));
                    }
                }
                catch { lock(Gate){failure="Collecte interrompue";StopLocked();Publish(true);} }
                finally {if(w.Buffer!=null)lock(QueueGate){if(pool.Count<QueueLimit)pool.Push(w.Buffer);}}
            }
            lock(Gate){StopLocked();Publish(true);}
            lock(QueueGate){worker=null;}
        }
        static void QueueStop(bool end)
        {
            lock(QueueGate)
            {
                if(worker==null||!accepting)return;
                if(end && offeredTrack==null)return;
                if(end)offeredTrack=null;
                offeredDriving=false;offeredEt=double.NaN;
                queue.Enqueue(new Work{End=end,Suspend=!end});ready.Set();
            }
        }
        public static void Suspend()=>QueueStop(false);
        static DateTime started, nextMap;
        static readonly HashSet<string> maps = new HashSet<string>();
        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Endurance Manager", "Collecte stands");
        public static bool Recording => recording;
        public static string Status => status;
        public static object Progress => progress ?? new { complete=PitCatalog.Complete };
        public static void Start(string track, double length)
        {
            lock (Gate)
            {
                if (writer != null) return;
                Directory.CreateDirectory(Folder);
                if (Directory.EnumerateFiles(Folder, "stands-*.jsonl.gz").Sum(f => new FileInfo(f).Length) >= FolderBudget)
                { failure = "Stockage plein : 500 Mio de captures, à exporter puis retirer"; return; }
                file = Path.Combine(Folder, "stands-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0,8) + ".jsonl.gz");
                stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                try
                {
                    writer = new StreamWriter(new GZipStream(stream, CompressionLevel.Fastest), new UTF8Encoding(false), 65536);
                    generation++; epoch = frames = mapCount = attempts = 0; mapBusy = false; maps.Clear();
                    trackKey = failure = null; trackName = track; passages.Reset(); lastEt = double.NaN; nextMap = DateTime.MinValue; started = DateTime.UtcNow;
                    Write(new { kind = "header", format = 1, singleLayout = true, track, length, capture = Guid.NewGuid().ToString("N"), started = started.ToString("o"),
                        fields = new[] { "slot", "class", "control", "lap", "lapDist", "x", "y", "z", "speedKmh", "inPits", "pitState", "garage", "finish", "sector" } });
                }
                catch { StopLocked(); throw; }
            }
        }
        public static void Stop()
        {
            Thread t;
            lock(QueueGate){accepting=false;t=worker;ready.Set();}
            t?.Join(3000);
        }
        public static void EndSession()=>QueueStop(true);
        // One file per continuous driving period, automatically closed when leaving the session.
        // A size/time limit or disk error must not reopen a file every scoring tick.
        public static void AutoTick(bool enabled, bool driving, byte[] b, Sample s)
        {
            lock(Gate)
            {
                if(!enabled && writer!=null)StopLocked();
                if(!driving) { if(writer!=null && (DateTime.UtcNow-lastDriving).TotalSeconds>=10) { StopLocked(); autoAttempted=false; } return; }
                if(b==null||b.Length<ScoringEnd||string.IsNullOrWhiteSpace(s.Track))return;
                double et=D(b,LmuMemory.ScoringInfo+68), length=D(b,LmuMemory.ScoringInfo+88);
                if(!Finite(et)||!Finite(length)||length<=100)return;
                string key=PitMemory.Key(s.Track,length)+"|"+s.Session;
                if(key!=autoKey || et<autoEt-.1) { if(writer!=null)StopLocked(); autoKey=key; autoAttempted=false; trackName=s.Track; countedSession=false;sessionCars.Clear(); }
                SelectCoverage(s.Track,length);
                autoEt=et; lastDriving=DateTime.UtcNow;
                hasCurrentLayout=true;
                // No capture, coordinate extraction, map request or passage calculation for validated layouts.
                currentValidated=PitCatalog.Get(s.Track,length)!=null;
                if(currentValidated || !enabled) { if(writer!=null)StopLocked(); autoAttempted=false; return; }
                if(!autoAttempted) { autoAttempted=true; try { Start(s.Track,length); } catch { failure="Capture impossible (stockage)"; } }
                if(writer!=null)Observe(b,s);
            }
        }
        static void StopLocked()
        {
            generation++;
            try { writer?.Dispose(); SaveCoverage(); } catch { failure = "Écriture incomplète"; }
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
            if (b == null || b.Length < ScoringEnd) return new object[0][];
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
                    if ((DateTime.UtcNow-started).TotalMinutes>=90 || stream.Length>=100L*1024*1024) { failure="Limite de capture atteinte pour cette séance"; StopLocked(); return; }
                    if (b==null || b.Length<ScoringEnd || string.IsNullOrWhiteSpace(s.Track)) return;
                    double et=D(b,LmuMemory.ScoringInfo+68), length=D(b,LmuMemory.ScoringInfo+88);
                    if (!Finite(et) || !Finite(length) || length<=100) return;
                    string layout=PitMemory.Key(s.Track,length), key=layout+"|"+s.Session;
                    if (trackKey!=key || et<lastEt-.1)
                    {
                        trackKey=key; trackName=s.Track; epoch++; passages.ClearPrevious(); lastEt=double.NaN; attempts=0; nextMap=DateTime.MinValue;
                    }
                    if (Finite(lastEt) && et<=lastEt) return;
                    lastEt=et;
                    var cars=Cars(b);
                    if (cars.Length==0) return;
                    Write(new { kind="frame", track=s.Track, length, session=s.Session, epoch, et, me=s.Id, cars });
                    frames++; passages.Observe(cars,et,CountPassage);
                    if (frames%50==0) {writer.Flush();SaveCoverage();}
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
        // Counts actual limiter transitions only, never claims to validate a bretelle. Category families
        // are used for coverage. Missing frames, garage, finished/replay cars and discontinuities are rejected.
        public sealed class PassageCounter
        {
            static readonly string[] Names={"Hypercar","LMP2","LMP3","GT"};
            readonly int[] entries=new int[4], exits=new int[4];
            readonly Dictionary<int, object[]> previous=new Dictionary<int, object[]>();
            readonly HashSet<int> seen=new HashSet<int>();
            readonly List<int> removed=new List<int>();
            double last=double.NaN;
            public int Entries=>entries.Sum();
            public int Exits=>exits.Sum();
            public object Families()=>Names.Select((name,i)=>new { name, entries=entries[i], exits=exits[i] }).ToArray();
            public void ClearPrevious(){previous.Clear();last=double.NaN;}
            public void Reset(){Array.Clear(entries,0,4);Array.Clear(exits,0,4);ClearPrevious();}
            public static int Family(string raw)
            {
                string n=raw??"";
                if(n.IndexOf("HYPER",StringComparison.OrdinalIgnoreCase)>=0||n.IndexOf("LMH",StringComparison.OrdinalIgnoreCase)>=0||n.IndexOf("LMDH",StringComparison.OrdinalIgnoreCase)>=0)return 0;
                if(n.IndexOf("LMP2",StringComparison.OrdinalIgnoreCase)>=0)return 1;
                if(n.IndexOf("LMP3",StringComparison.OrdinalIgnoreCase)>=0)return 2;
                if(n.IndexOf("GTE",StringComparison.OrdinalIgnoreCase)>=0||n.IndexOf("GT3",StringComparison.OrdinalIgnoreCase)>=0)return 3;
                return -1;
            }
            public void Observe(object[][] cars,double et,Action<int,bool,int,int> transition=null)
            {
                double dt=et-last;
                if(!(dt>0&&dt<=.5))previous.Clear();
                seen.Clear();
                foreach(var c in cars)
                {
                    int id=(int)c[0], family=Family((string)c[1]), control=(sbyte)c[2];
                    if(family<0||control<0||control>2||(bool)c[11]||(sbyte)c[12]!=0){previous.Remove(id);continue;}
                    seen.Add(id);
                    if(previous.TryGetValue(id,out var a) && (bool)a[9]!=(bool)c[9] && Family((string)a[1])==family)
                    {
                        double dx=(double)c[5]-(double)a[5], dz=(double)c[7]-(double)a[7], dy=(double)c[6]-(double)a[6], moved=Math.Sqrt(dx*dx+dy*dy+dz*dz);
                        if(moved>.1&&moved<=140*dt+8){bool entry=(bool)c[9];if(entry)entries[family]++;else exits[family]++;transition?.Invoke(family,entry,id,control);}
                    }
                    previous[id]=c;
                }
                removed.Clear();foreach(int id in previous.Keys)if(!seen.Contains(id))removed.Add(id);
                foreach(int id in removed)previous.Remove(id);
                last=et;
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
            JArray points=null; string fingerprint=null;
            try { points=MapPoints(MapClient.GetStringAsync(MapUrl).GetAwaiter().GetResult()); fingerprint=PitFingerprint.Create(points,length); } catch { }
            lock(Gate)
            {
                if(token!=generation || writer==null) return;
                mapBusy=false;
                // A late answer from the previous circuit must not be assigned to the next layout.
                if(trackKey!=expected || points==null || maps.Contains(layout)) return;
                try
                {
                    Write(new { kind="map", track=name, length, points }); writer.Flush();
                    maps.Add(layout); mapCount++;if(coverage!=null){coverage.Map=true;if(fingerprint!=null){if(coverage.Fingerprint?.StartsWith("v2:",StringComparison.Ordinal)==true){if(coverage.Fingerprint!=fingerprint)coverage.FingerprintConflict=true;}else if(!coverage.FingerprintConflict)coverage.Fingerprint=fingerprint;}coverageDirty=true;summaryDirty=true;SaveCoverage();}Publish(true);
                }
                catch { failure="Capture interrompue (carte)"; StopLocked(); }
            }
        }
    }
}
