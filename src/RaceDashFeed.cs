// Race Dash V4.8: local-only, read-only snapshot. No synthetic driving values.
// The car's traits and electronics (CarCapabilities) are learnt and kept; a value missing for a moment shows « — ».
using System;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public sealed class RaceDashFeed
    {
        readonly Watched seen = new Watched();
        // The JSON of a frame is written once, by the first request that reads it (WallServer serialises a JRaw as is).
        sealed class Frame
        {
            public DateTime At; public object Data; JRaw json;
            public JRaw Json => json ?? (json = new JRaw(Newtonsoft.Json.JsonConvert.SerializeObject(Data)));
        }
        readonly CarCapabilities caps = new CarCapabilities();
        LiveLap[] cleanLaps = new LiveLap[0];
        int summaryN = -1; bool summaryApprox, summaryEnriched;
        volatile Frame frame, motion;
        string key, driverContext;
        long driverSession;
        int driverFromLap;
        bool night, veProvisional, fuelProvisional;
        double? lastLight;
        bool hasVe;
        DashClock chrono=new DashClock();
        double?[] sectorReference = new double?[3], lastSectorDelta = new double?[3];
        CourseView cv;
        PracticeView pv;
        object lapSummary;
        double? veAvg, fuelAvg, classBest;
        int veN, fuelN;
        int? completed, detailed;
        double? best, last;
        bool lastInvalid;
        public bool Wanted => seen.Now;
        public object Read()
        {
            seen.Seen();
            var f = frame;
            return f != null && (DateTime.UtcNow - f.At).TotalMilliseconds < 1000 ? (object)f.Json : NoData;
        }
        static readonly JRaw NoData = new JRaw("{\"nodata\":true}");
        public object ReadMotion() { var f=motion; return f!=null && (DateTime.UtcNow-f.At).TotalMilliseconds<300 ? (object)f.Json : NoData; }
        // Garage, menu or game closed: no frame is served, but the session's state (best lap, car traits) is kept, so a
        // return from the garage in the same session does not lose the references. A new session resets it (key).
        public void Clear() { frame = null; motion = null; }
        internal object Snapshot() { var f = frame; return f?.Data; }
        static double? Num(double n) => double.IsNaN(n) || double.IsInfinity(n) ? (double?)null : n;
        static double? Range(double n, double min, double max) => n >= min && n <= max ? Num(n) : null;
        static double? Positive(double n) => n > 0 ? Num(n) : null;
        static double? Level(int n, int max) => max > 0 && n >= 0 && n <= max ? (double?)n : null;
        internal static string Class(Sample s) => CarIdentity.Class(s);
        // Display references published by NeoSuperDash, not per-car physics limits.
        // https://www.overtake.gg/downloads/lmu-neosuperdash.77210/
        internal static double? BrakeReference(string cls)
        {
            if (cls == "LMH" || cls == "LMDH" || cls == "HYP" || cls.Contains("HYPER") || cls == "LMP2") return 850;
            if (cls == "GT3" || cls == "GTE") return 750;
            return null;
        }
        // Lovely v2: index 0 = redline; subsequent values are physical LED positions.
        // Zero denotes a disabled LED. Colours are ARGB (or CSS names/RGB).
        internal static string LedColour(JToken token)
        {
            string c = token?.Type == JTokenType.String ? ((string)token).Trim() : "";
            if (c.StartsWith("#") && c.Length == 9 && uint.TryParse(c.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint argb))
                return (argb >> 24) == 0 ? "transparent" : "#" + c.Substring(3);
            if (c.StartsWith("#") && c.Length == 7 && uint.TryParse(c.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)) return c;
            if (c.Length > 0 && c.Length <= 24 && c.All(char.IsLetter)) return c;
            return null;
        }
        static double? RpmValue(JToken x) => x != null && double.TryParse(x.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? Range(v,0,25000) : null;
        static string Widget(string id)
        {
            switch ((id ?? "").ToLowerInvariant())
            {
                case "tc": case "voiture.reglages.tc": return "tc";
                case "cut": case "tc2": case "tccut": case "voiture.reglages.coupuretc": return "cut";
                case "slip": case "tcslip": case "voiture.reglages.glissetc": return "slip";
                case "abs": case "voiture.reglages.abs": return "abs";
                case "map": case "carto": case "motormap": case "voiture.reglages.carto": return "map";
                case "arbf": case "frontarb": case "voiture.reglages.antiroulisav": return "arbF";
                case "arbr": case "reararb": case "voiture.reglages.antiroulisar": return "arbR";
                case "bb": case "bias": case "voiture.reglages.repartition": return "bb";
                case "migration": case "voiture.reglages.migration": return "migration";
                default: return null;
            }
        }
        sealed class RpmProfile
        {
            public double? redline,redline2,engineMax;
            public double?[] ledRpm;
            public string[] ledColors;
            public string redlineColor,redline2Color;
            public int blinkMs,blink2Ms,topGear;
        }
        static RpmProfile RpmFor(Sample s,JObject profile)
        {
            var gears = (profile?["ledRpm"] as JArray)?.FirstOrDefault() as JObject;
            string gearKey = s.Gear < 0 ? "R" : s.Gear == 0 ? "N" : s.Gear.ToString(CultureInfo.InvariantCulture);
            var thresholds = (gears?[gearKey] as JArray)?.Select(RpmValue).ToArray();
            double? redline = thresholds != null && thresholds.Length > 1 && thresholds[0]>=500 ? thresholds[0] : null;
            var ledRpm = redline.HasValue ? thresholds.Skip(1).ToArray() : new double?[0];
            int? declared = (int?)profile?["ledNumber"];
            if (ledRpm.Length < 2 || ledRpm.Length > 128 || (declared.HasValue && declared != ledRpm.Length) ||
                ledRpm.Any(x=>!x.HasValue || (x.Value!=0 && (x.Value<500 || x.Value>redline.Value))) || !ledRpm.Any(x=>x>0))
            { redline=null; ledRpm=new double?[0]; }
            var palette = profile?["ledColor"] as JArray;
            var ledColors = Enumerable.Range(0,ledRpm.Length).Select(i=>palette!=null&&i+1<palette.Count?LedColour(palette[i+1]):null).ToArray();
            string redlineColor = palette!=null&&palette.Count>0?LedColour(palette[0]):null;
            int blinkMs = (int?)profile?["redlineBlinkInterval"] ?? 0;
            if (blinkMs<0 || blinkMs>2000) blinkMs=0;
            // Optional second stage explicitly calibrated in a local EM override, never inferred from the rev limiter.
            double? redline2 = RpmValue(profile?["emRedline2"]?[gearKey]);
            if (!redline.HasValue || !redline2.HasValue || redline2<=redline) redline2=null;
            string redline2Color=LedColour(profile?["emRedline2Color"]) ?? redlineColor;
            int blink2Ms=(int?)profile?["emRedline2BlinkMs"] ?? blinkMs;
            if (blink2Ms<0 || blink2Ms>2000) blink2Ms=blinkMs;
            double? engineMax=Range(s.EngineMaxRpm,1000,25000);
            int topGear = s.MaxGears>0 && s.MaxGears<=12 ? s.MaxGears : gears == null ? 0 : gears.Properties().Select(x=>int.TryParse(x.Name,out int g)?g:0).DefaultIfEmpty(0).Max();
            return new RpmProfile { redline=redline,ledRpm=ledRpm,ledColors=ledColors,redlineColor=redlineColor,blinkMs=blinkMs,redline2=redline2,redline2Color=redline2Color,blink2Ms=blink2Ms,engineMax=engineMax,topGear=topGear };
        }
        static object MotionData(Sample s,RpmProfile r) => new { et=s.ET,spd=Range(s.Speed,0,500),gear=s.Gear,rpm=Range(s.EngineRpm,0,25000),
            maxRpm=r.redline,r.engineMax,r.ledRpm,r.ledColors,r.redlineColor,r.blinkMs,r.redline2,r.redline2Color,r.blink2Ms,r.topGear,
            tcOn=s.TcOn,absOn=s.AbsOn };
        public void PublishMotion(Sample s,JObject profile)
        {
            if (frame==null || key==null) return;
            motion=new Frame { At=DateTime.UtcNow,Data=new { sessionKey=key,fast=MotionData(s,RpmFor(s,profile)) } };
        }
        internal sealed class UseAverage
        {
            public double? Ve,Fuel;
            public int VeN,FuelN;
            public bool VeProvisional,FuelProvisional;
        }
        internal static UseAverage Consumption(List<LiveLap> laps,List<LiveStop> stops,int driverFrom,double wet,double rain)
        {
            var result=new UseAverage();
            // First recorded lap may be partial; never use it as a consumption reference.
            var source=laps.Skip(1).Where(l=>!l.Invalid&&!l.Pit&&l.Time>0&&l.N>driverFrom).ToArray();
            bool Wet(double w,double r)=>w>=.1||r>=.1;
            bool condition=Wet(wet,rain);
            var matching=source.Where(l=>Wet(l.Wet,l.Rain)==condition).ToArray();
            int stopLap=stops==null||stops.Count==0?0:stops.Max(s=>s.Lap);
            var current=matching.Where(l=>l.N>stopLap+ (stopLap>0?1:0)).ToArray();
            void Average(Func<LiveLap,double> pick,out double? avg,out int n,out bool provisional)
            {
                var values=current.Select(pick).Where(v=>v>0&&!double.IsNaN(v)&&!double.IsInfinity(v)).Reverse().Take(5).ToArray();
                n=values.Length; provisional=n<2;
                if(n==0) values=matching.Select(pick).Where(v=>v>0&&!double.IsNaN(v)&&!double.IsInfinity(v)).Reverse().Take(5).ToArray();
                avg=values.Length>0?Num(values.Average()):null;
            }
            Average(l=>l.Energy<=100?l.Energy:0,out result.Ve,out result.VeN,out result.VeProvisional);
            Average(l=>l.Fuel,out result.Fuel,out result.FuelN,out result.FuelProvisional);
            return result;
        }
        // Independent display clock. Every lap is timed, invalid ones too; only an official (LMU), valid lap outside the
        // pits becomes the best. LMU may count the lap before it writes mLastLapTime: then the lap is shown measured
        // (« ≈ », LastApprox) and replaced by the official time as soon as it arrives (up to 10 s later). The previous
        // lap's time is never taken for the new one.
        internal sealed class DashClock
        {
            public const double OfficialWaitSeconds = 10;
            int lap=-1,sector=-1,pendingLap=-1;
            double elapsed,et,rawLast,pendingSince;
            bool startSeen,pit,staleInvalid;
            public bool Invalid,LastInvalid,LastApprox,LastPit;
            public int Completed=-1;
            public double? Last,Best,BestBefore;
            public double?[] Current=new double?[3],Previous=new double?[3];
            public bool[] Approx=new bool[3],PreviousApprox=new bool[3];
            public double? Elapsed=>Range(elapsed,0,3600);
            public bool Pending=>pendingLap>=0&&pendingLap==Completed;
            public static double? Duration(double t)=>Range(t,.001,3600);
            static bool Changed(double a,double b)=>Math.Abs(a-b)>.00001;
            void OfficialSectors(Sample s,double official)
            {
                if(s.LastSector1>0&&s.LastSector2>s.LastSector1&&official>s.LastSector2)
                {Previous=new double?[]{s.LastSector1,s.LastSector2-s.LastSector1,official-s.LastSector2};PreviousApprox=new bool[3];}
                else if(Previous[0].HasValue&&Previous[1].HasValue)
                {Previous[2]=Duration(official-Previous[0].Value-Previous[1].Value);PreviousApprox[2]=true;}
            }
            void Promote(double official)
            {
                if(!LastInvalid&&!LastPit&&(!Best.HasValue||official<Best.Value))Best=official;
            }
            public void Update(Sample s,byte[] buffer)
            {
                int sec=s.Sector==0?3:s.Sector;
                var cur=Range(s.IntoLap,0,3600);
                if(lap<0||s.LapsDone<lap||s.ET+1<et)
                {
                    lap=s.LapsDone;sector=sec;elapsed=cur??0;et=s.ET;rawLast=s.LastLap;pendingLap=-1;
                    Invalid=s.Invalid;staleInvalid=false;pit=s.InPits;startSeen=cur.HasValue&&cur.Value<=1;
                    Last=Duration(s.LastLap);Best=BestBefore=null;Completed=-1;LastInvalid=LastApprox=LastPit=false;
                    Current=new double?[3];Previous=new double?[3];Approx=new bool[3];PreviousApprox=new bool[3];
                }
                else if(s.LapsDone>lap)
                {
                    bool next=s.LapsDone==lap+1;
                    var measured=next&&startSeen&&cur.HasValue&&s.ET>=et&&s.ET-et<=1?Duration(elapsed+s.ET-et-cur.Value):null;
                    // Official only when LMU actually wrote a new last lap time (an unchanged value is the previous lap's).
                    var official=Changed(s.LastLap,rawLast)?Duration(s.LastLap):null;
                    Last=official??measured;LastApprox=!official.HasValue&&measured.HasValue;LastInvalid=Invalid;LastPit=pit;Completed=s.LapsDone;
                    BestBefore=Best;
                    Previous=next?(double?[])Current.Clone():new double?[3];PreviousApprox=next?(bool[])Approx.Clone():new bool[3];
                    if(official.HasValue)OfficialSectors(s,official.Value);
                    else if(Last.HasValue&&Previous[0].HasValue&&Previous[1].HasValue)
                    {Previous[2]=Duration(Last.Value-Previous[0].Value-Previous[1].Value);PreviousApprox[2]=true;}
                    if(official.HasValue)Promote(official.Value);
                    pendingLap=official.HasValue?-1:s.LapsDone;pendingSince=s.ET;
                    lap=s.LapsDone;sector=sec;elapsed=cur??0;rawLast=s.LastLap;pit=s.InPits;
                    // The invalid flag of the lap just ended can linger a moment after the line: not the new lap's.
                    Invalid=false;staleInvalid=LastInvalid;
                    startSeen=next&&cur.HasValue&&cur.Value<=2;Current=new double?[3];Approx=new bool[3];
                }
                else
                {
                    if(sec>sector&&sector>=1&&sector<=2&&cur.HasValue&&cur.Value>=elapsed)
                    {
                        double before=sector==1?0:Current[0]??double.NaN;
                        if(!Current[sector-1].HasValue){Current[sector-1]=Duration(cur.Value-before);Approx[sector-1]=Current[sector-1].HasValue;}
                    }
                    sector=sec;elapsed=cur??elapsed;pit|=s.InPits;
                    if(staleInvalid&&cur.HasValue&&cur.Value>=1.5)staleInvalid=false;
                    if(!staleInvalid)Invalid|=s.Invalid;
                    // The official time of the lap just completed, received late.
                    if(pendingLap>=0)
                    {
                        if(s.LapsDone!=pendingLap||s.ET-pendingSince>OfficialWaitSeconds)pendingLap=-1;
                        else if(Changed(s.LastLap,rawLast)&&Duration(s.LastLap) is double late)
                        {
                            Last=late;LastApprox=false;rawLast=s.LastLap;pendingLap=-1;
                            OfficialSectors(s,late);Promote(late);
                        }
                    }
                }
                et=s.ET;
                if(buffer==null||buffer.Length<LmuMemory.Size)return;
                int n=Math.Min(LmuMemory.MaxVehicles,Math.Max(0,BitConverter.ToInt32(buffer,LmuMemory.ScoringInfo+104)));
                for(int i=0;i<n;i++)
                {
                    int at=LmuMemory.VehScoring+i*LmuMemory.VehSize;
                    if(BitConverter.ToInt32(buffer,at)!=s.Id)continue;
                    double c1=BitConverter.ToDouble(buffer,at+176),c2=BitConverter.ToDouble(buffer,at+184);
                    if(sec>=2&&Duration(c1).HasValue&&(!cur.HasValue||c1<=cur.Value+1)){Current[0]=c1;Approx[0]=false;}
                    if(sec==3&&Duration(c1).HasValue&&Duration(c2-c1).HasValue&&(!cur.HasValue||c2<=cur.Value+1)){Current[1]=c2-c1;Approx[1]=false;}
                    break;
                }
            }
        }
        // LMU's raw electric motor state: 1 idle/off, 2 drawing, 3 regenerating. Unknown is not idle.
        internal static string HybridFlow(int motorState)=>motorState==2?"deploy":motorState==3?"regen":motorState==1?"idle":"unknown";
        // A level read now, against the largest range seen for this car: a range at 0 for one frame = « — », never a lost box.
        static double? LevelNow(int value, int maxNow, int maxSeen) => maxNow > 0 && maxSeen > 0 && value >= 0 && value <= maxSeen ? (double?)value : null;
        object lapExtra; int lapExtraN = -1;
        public void Publish(Sample s, LiveSession session, CourseView course, PracticeView practice, RotaryInputs rotary, RotaryConfig[] config, bool slow, JObject profile = null, byte[] buffer = null, double? predicted = null, string setup = null, GameApi.RegenReading regen = null, double? light = null)
        {
            if (s.Garage || !s.Realtime || s.Wheels == null || s.Wheels.Length != 4) { Clear(); return; }
            caps.Observe(s);
            string cls = caps.Cls;
            string next = (session?.At ?? 0) + "|" + s.Track + "|" + s.Car + "|" + s.Session + "|" + s.Driver + "|" + s.Id;
            long sessionAt=session?.At ?? 0;
            if (driverSession!=sessionAt) { driverSession=sessionAt; driverContext=s.Driver; driverFromLap=0; }
            else if (driverContext!=s.Driver) { driverContext=s.Driver; driverFromLap=s.LapsDone+1; }
            if (key != next)
            {
                key = next; hasVe = false; cv = null; pv = null; lapSummary = null; completed = detailed = null;
                chrono=new DashClock(); sectorReference = new double?[3]; lastSectorDelta = new double?[3];
                veAvg = fuelAvg = best = last = classBest = null; veN = fuelN = 0; lastInvalid = false;
                night=false; lastLight=null; motion=null; veProvisional=fuelProvisional=false;
                cleanLaps = new LiveLap[0]; summaryN = -1; summaryApprox = summaryEnriched = false; lapExtra = null; lapExtraN = -1;
            }
            hasVe |= s.Energy > 0 && s.Energy <= 100;
            if (light.HasValue && light.Value>=0 && light.Value<=1) { lastLight=light; if (light.Value<.25) night=true; else if (light.Value>.40) night=false; }
            else { lastLight=null; night=false; }
            bool expectsVe = cls == "LMH" || cls == "LMDH" || cls == "GT3" || cls == "HYP" || cls.Contains("HYPER");
            bool showVe = hasVe || expectsVe;
            chrono.Update(s,buffer); last=chrono.Last;lastInvalid=chrono.LastInvalid;
            if (slow)
            {
                cv = course; pv = practice;
                var laps = session?.Laps ?? new List<LiveLap>();
                var clean = laps.Where(l => !l.Invalid && !l.Pit && l.Time > 0).ToArray();
                cleanLaps = clean;
                var use=Consumption(laps,session?.Stops,driverFromLap,s.Wet,s.Rain);
                veN=use.VeN; fuelN=use.FuelN; veAvg=use.Ve; fuelAvg=use.Fuel;
                veProvisional=use.VeProvisional; fuelProvisional=use.FuelProvisional;
                best = clean.Length>0?Positive(clean.Min(l=>l.Time)):null;
                var reference = clean.Where(l => l.S1 > 0 && l.S2 > 0 && l.S3 > 0).OrderBy(l => l.Time).FirstOrDefault();
                sectorReference = reference == null ? new double?[3] : new[] { reference.S1, reference.S2, reference.S3 };
                var lap = laps.LastOrDefault();
                if(chrono.Completed<0&&lap!=null&&lap.N==s.LapsDone&&lap.Invalid)lastInvalid=true;
                // The recorder's lap (consumption, wear) completes the clock's summary, even for an invalid lap.
                if (lap != null && lap.N == s.LapsDone && lap.Time > 0 && detailed != lap.N)
                {
                    detailed = lap.N;
                    bool inv = lap.Invalid || (chrono.Completed == lap.N && chrono.LastInvalid);
                    var priorRef = clean.Where(l => l.N < lap.N && l.S1 > 0 && l.S2 > 0 && l.S3 > 0).OrderBy(l => l.Time).FirstOrDefault();
                    lastSectorDelta = priorRef == null || inv || lap.Pit ? new double?[3] : new[] { lap.S1-priorRef.S1, lap.S2-priorRef.S2, lap.S3-priorRef.S3 };
                    double? wear = !lap.Pit && lap.Wear != null && lap.Wear.Length == 4 && lap.Wear.All(v => v >= 0 && v <= 100) ? Num(lap.Wear.Average()) : null;
                    bool targetVe = pv?.Energy.Title == "ÉNERGIE DU TOUR";
                    lapExtra = new { ve = hasVe && !lap.Pit ? Positive(lap.Energy) : null, fu = !lap.Pit ? Positive(lap.Fuel) : null, wr = wear,
                        veT = hasVe && targetVe ? pv?.Energy.TargetNumber : null, fuT = !hasVe && !targetVe ? pv?.Energy.TargetNumber : null, wrT = pv?.Wear.TargetNumber, fuelOnly = !hasVe };
                    lapExtraN = lap.N;
                }
            }
            if(chrono.Best.HasValue&&(!best.HasValue||chrono.Best.Value<best.Value))best=chrono.Best;
            // One end-of-lap summary: the clock's time (official, or measured « ≈ » until LMU confirms it), delta only for
            // an official valid lap against the best before it, then the recorder's consumption when it arrives.
            if (chrono.Completed>=0 && chrono.Last.HasValue)
            {
                int n = chrono.Completed;
                bool enriched = lapExtra != null && lapExtraN == n;
                if (n != summaryN || chrono.LastApprox != summaryApprox || enriched != summaryEnriched)
                {
                    double? prior = chrono.BestBefore;
                    foreach (var l in cleanLaps) if (l.N < n && l.Time > 0 && (!prior.HasValue || l.Time < prior.Value)) prior = l.Time;
                    bool official = !chrono.LastApprox, inv = chrono.LastInvalid, inPit = chrono.LastPit;
                    double? d = official && !inv && !inPit && prior.HasValue ? Num(chrono.Last.Value - prior.Value) : null;
                    var x = enriched ? JObject.FromObject(lapExtra) : new JObject();
                    x["n"] = n; x["t"] = chrono.Last.Value; x["inv"] = inv; x["pit"] = inPit; x["approx"] = !official; x["d"] = d.HasValue ? (JToken)d.Value : JValue.CreateNull();
                    if (!enriched) x["fuelOnly"] = !hasVe;
                    lapSummary = x; completed = n;
                    summaryN = n; summaryApprox = chrono.LastApprox; summaryEnriched = enriched;
                }
            }
            bool hybrid = caps.Hybrid;
            var max = new Dictionary<string, int>();
            foreach (var k in CarCapabilities.Keys) max[k] = caps.Has(k) ? caps.Max[k] : 0;
            var capList = caps.Capabilities;
            var elec = new { tc=LevelNow(s.TC,s.TCMax,max["tc"]),cut=LevelNow(s.TCCut,s.TCCutMax,max["cut"]),slip=LevelNow(s.TCSlip,s.TCSlipMax,max["slip"]),abs=LevelNow(s.ABS,s.ABSMax,max["abs"]),
                map=LevelNow(s.MotorMap,s.MotorMapMax,max["map"]),mapText=caps.MapText(s),arbF=LevelNow(s.AntiSwayFront,s.AntiSwayFrontMax,max["arbF"]),arbR=LevelNow(s.AntiSwayRear,s.AntiSwayRearMax,max["arbR"]),
                migration=LevelNow(s.Migration,s.MigrationMax,max["migration"]),bb=max["bb"]>0&&s.RearBrakeBias>0&&s.RearBrakeBias<1?Num((1-s.RearBrakeBias)*100):null };
            config = config ?? new RotaryConfig[0];
            var now = DateTimeOffset.UtcNow;
            var rots = config.Select((r,i) => { var v = rotary?.View(i+1,now); return new { name=r.Name ?? "", pos=v?.Position, n=r.Positions?.Length ?? 0, label=v?.Label ?? "", widget=Widget(v?.WidgetId) }; }).ToArray();
            var wheels = s.Wheels.Select(w => {
                double? temp = w.Off ? null : Num(0.54*w.Temp+0.46*(w.InnerIn+w.InnerMid+w.InnerOut)/3);
                return new { t=new[] {temp,temp,temp}, opt=Range(w.Optimal,40,150), wear=w.Off?null:Range(w.Wear*100,0,100), b=w.Off?null:Range(w.Brake,0,3000), pressure=w.Off?null:Range(w.Pressure,1,500), flat=w.Flat,off=w.Off };
            }).ToArray();
            double? delta = best.HasValue && !s.InPits ? Range(s.DeltaBest,-60,60) : null;
            double? est = predicted.HasValue && predicted.Value > 0 ? predicted : null;
            double? rpm = Range(s.EngineRpm,0,25000);
            var rp=RpmFor(s,profile);
            int? sector = s.Sector == 1 ? 1 : s.Sector == 2 ? 2 : s.Sector == 0 ? 3 : (int?)null;
            var sectorDeltas = Enumerable.Range(0,3).Select(i=>{
                bool previous=sector==1&&chrono.Previous.Any(x=>x.HasValue);
                double? t=previous?chrono.Previous[i]:chrono.Current[i];
                bool inv=previous?chrono.LastInvalid:chrono.Invalid;
                // A sector delta needs a valid reference and a timed sector; never against nothing.
                double? d=inv?null:previous?lastSectorDelta[i]:t-sectorReference[i];
                return new {t,d,inv,previous,approx=previous?chrono.PreviousApprox[i]:chrono.Approx[i],st=!inv&&d.HasValue&&d.Value<-.0005?"pb":!inv&&d.HasValue&&d.Value>.0005?"sl":null};
            }).ToArray();
            if (slow && buffer != null && buffer.Length >= LmuMemory.Size)
            {
                classBest = null;
                int n = Math.Min(LmuMemory.MaxVehicles, Math.Max(0, BitConverter.ToInt32(buffer,LmuMemory.ScoringInfo+104)));
                for (int i=0;i<n;i++)
                {
                    int at=LmuMemory.VehScoring+i*LmuMemory.VehSize;
                    string c=System.Text.Encoding.UTF8.GetString(buffer,at+200,32).Split('\0')[0].Trim();
                    if (c != s.Class) continue;
                    double t=BitConverter.ToDouble(buffer,at+144);
                    if (t>0 && t<3600 && (!classBest.HasValue || t<classBest.Value)) classBest=t;
                }
            }
            double? targetEnergy = pv?.Energy.TargetNumber;
            bool targetsVe = pv?.Energy.Title == "ÉNERGIE DU TOUR";
            if (targetsVe != hasVe) targetEnergy = null;
            object stint = pv == null || pv.NotCounted || (pv.Lap.Number == null && pv.Energy.Number == null && pv.Wear.Number == null) ? null : new {
                laps=0,counted=1,time=0,pace=pv.Lap.Number,paceT=pv.Lap.TargetNumber,
                ve=hasVe&&targetsVe?pv.Energy.Number:null,veT=hasVe?targetEnergy:null,
                fuel=!hasVe&&!targetsVe?pv.Energy.Number:null,fuelT=!hasVe?targetEnergy:null,
                wear=pv.Wear.Number,wearT=pv.Wear.TargetNumber,tol=new {pace=0.15,cons=0.05,wear=0.03}
            };
            // Thermal brake limits and FCY/SC remain unknown until a reliable source is available.
            double? tod=Range(s.TimeOfDay,0,86400);
            string clock=tod.HasValue ? TimeSpan.FromSeconds(tod.Value%86400).ToString(@"hh\:mm") : "";
            string type=s.Session>=10?"COURSE":s.Session>=5&&s.Session<=8?"QUALIF":s.Session==9?"WARM-UP":"ESSAIS";
            string wet=s.Rain>=0.5?"PLUIE":s.Wet>=0.1||s.Rain>=0.1?"HUMIDE":"SEC";
            // Keep raw sources distinct: MotorMap is the selected setting; garage regen is last-known, not a live command.
            // MotorState: 0 unavailable, 1 idle, 2 propulsion (deploy, battery discharging), 3 regeneration (charging).
            bool validRegen = regen != null && regen.Key == GameApi.RegenKey(s);
            bool motorKnown = s.MotorState >= 1 && s.MotorState <= 3;
            object hyb=hybrid?new {soc=motorKnown||s.Battery>0?Range(s.Battery*100,0,100):null,flow=HybridFlow(s.MotorState),mapText=elec.mapText,mapSource="MotorMap",regenRaw=Num(s.Regen),
                regenGarage=validRegen?(int?)regen.Level:null,regenAt=validRegen?regen.At.ToString("o"):null}:null;
            object pit=s.PitLimiter || (s.InPits && s.LimiterAvailable && s.Speed>5) ? new {limiter=s.PitLimiter}:null;
            double? tlPoints=s.LimitsPerPoint>0?Num((double)s.TrackLimitsSteps/s.LimitsPerPoint):null;
            double? tlPenalty=s.LimitsPerPenalty>0 && s.LimitsPerPoint>0 ? Num((double)s.LimitsPerPenalty/s.LimitsPerPoint):null;
            frame=new Frame { At=DateTime.UtcNow,Data=new {
                nodata=false,sessionKey=key,car=new {id=s.Car??"",cls,hybrid,ve=showVe,max,capabilities=capList,brakeMax=BrakeReference(cls),brakeSource=BrakeReference(cls).HasValue?"NeoSuperDash class reference":"unavailable",profile=(string)profile?["carId"],rpmSource=rp.redline.HasValue?((bool?)profile?["emLocalOverride"]==true?"Local":"Lovely"):rp.engineMax.HasValue?"LMU max":"unavailable"},
                sess=new {type,lap=(int)s.LapsDone+1,left=Range(s.SessionLeft,0,864000),clock,track=Num(s.TrackTemp),air=Num(s.AirTemp),wet,
                    tl=new {steps=tlPoints,per=tlPenalty},night,light=lastLight,driver=s.Driver??"",setup,position=cv?.PosOverall,classPosition=cv?.PosInClass},
                rots,rotHl=(int?)null,hyb,elec,tyres=new {cmp=new[]{s.FrontCompound??"",string.IsNullOrEmpty(s.RearCompound)?s.FrontCompound??"":s.RearCompound},opt=(double?)null,sets=cv?.NewTyres,w=wheels},
                times=new {best,last,abs=classBest,cur_s=sector,secs=sectorDeltas,lastInv=lastInvalid,lastApprox=chrono.LastApprox,inv=chrono.Invalid},
                stint,energy=new {ve=hasVe?Range(s.Energy,0,100):null,veAvg,veN,veProvisional,fuel=Range(s.Fuel,0,1000),fuelMax=Positive(s.FuelCapacity),fuelAvg,fuelN,fuelProvisional},
                flags=new {blue=s.Flag==6,yellow=s.UnderYellow!=0,globalYellow=s.GamePhase==6,stopped=s.GamePhase==7,pen=s.OutstandingPenalties>0?"PÉNALITÉ":null,pitReq=Telemetry.PitRequestStateFromScoring(s.PitStateScoring)==1},
                pit,fast=new {et=s.ET,spd=Range(s.Speed,0,500),gear=s.Gear,rpm,maxRpm=rp.redline,rp.engineMax,rp.ledRpm,rp.ledColors,rp.redlineColor,rp.blinkMs,rp.redline2,rp.redline2Color,rp.blink2Ms,rp.topGear,delta,cur=chrono.Elapsed,est,tcOn=s.TcOn,absOn=s.AbsOn},lapSummary
            }};
            motion=new Frame { At=DateTime.UtcNow,Data=new { sessionKey=key,fast=MotionData(s,rp) } };
        }
    }
}
