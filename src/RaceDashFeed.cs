// Race Dash V4.6.1 beta: local-only, read-only snapshot. No synthetic driving values.
using System;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;

namespace EnduranceManager.SimHub
{
    public sealed class RaceDashFeed
    {
        readonly Watched seen = new Watched();
        sealed class Frame { public DateTime At; public object Data; }
        volatile Frame frame;
        string key;
        bool hasVe;
        CourseView cv;
        PracticeView pv;
        object lapSummary;
        double? veAvg, fuelAvg;
        int veN, fuelN;
        int? completed;
        double? best, last;
        bool lastInvalid;
        public bool Wanted => seen.Now;
        public object Read()
        {
            seen.Seen();
            var f = frame;
            return f != null && (DateTime.UtcNow - f.At).TotalMilliseconds < 1000 ? f.Data : new { nodata = true };
        }
        public void Clear() { frame = null; key = null; }
        static double? Num(double n) => double.IsNaN(n) || double.IsInfinity(n) ? (double?)null : n;
        static double? Range(double n, double min, double max) => n >= min && n <= max ? Num(n) : null;
        static double? Positive(double n) => n > 0 ? Num(n) : null;
        static double? Level(int n, int max) => max > 0 && n >= 0 && n <= max ? (double?)n : null;
        internal static string Class(Sample s)
        {
            string c = (s.Class ?? "").ToUpperInvariant(), name = (s.Car ?? "").ToUpperInvariant();
            if (c.Contains("GT3")) return "GT3";
            if (c.Contains("GTE")) return "GTE";
            if (c.Contains("LMP2")) return "LMP2";
            if (c.Contains("LMP3")) return "LMP3";
            if (c.Contains("LMDH")) return "LMDH";
            if (c.Contains("LMH")) return "LMH";
            if (name.Contains("963") || name.Contains("HYBRID V8") || name.Contains("V-SERIES") || name.Contains("A424") || name.Contains("ARX-06") || name.Contains("GMR-001") || name.Contains("SC63")) return "LMDH";
            if (name.Contains("GR010") || name.Contains("499P") || name.Contains("9X8") || name.Contains("007") || name.Contains("VALKYRIE") || name.Contains("VANDERVELL")) return "LMH";
            if (s.MotorState > 0 && s.MotorMapMax == 10) return "LMH";
            if (s.MotorState > 0 && s.MotorMapMax == 5) return "LMDH";
            return c;
        }
        public static string MapText(Sample s)
        {
            if (s.MotorState <= 0 || !Level(s.MotorMap, s.MotorMapMax).HasValue) return "—";
            string cls = Class(s);
            int step = cls == "LMH" ? 20 : cls == "LMDH" ? 10 : 0;
            int max = cls == "LMH" ? 10 : cls == "LMDH" ? 5 : -1;
            return step > 0 && s.MotorMap <= max ? (s.MotorMap * step).ToString(CultureInfo.InvariantCulture) + " kW" : "—";
        }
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
                default: return null;
            }
        }
        public void Publish(Sample s, LiveSession session, CourseView course, PracticeView practice, RotaryInputs rotary, RotaryConfig[] config, bool slow)
        {
            if (s.Garage || !s.Realtime || s.Wheels == null || s.Wheels.Length != 4) { Clear(); return; }
            string cls = Class(s);
            string next = (session?.At ?? 0) + "|" + s.Track + "|" + s.Car + "|" + s.Session + "|" + s.Driver + "|" + s.Id;
            if (key != next)
            {
                key = next; hasVe = false; cv = null; pv = null; lapSummary = null; completed = null;
                veAvg = fuelAvg = best = last = null; veN = fuelN = 0; lastInvalid = false;
            }
            hasVe |= s.Energy > 0 && s.Energy <= 100;
            if (slow)
            {
                cv = course; pv = practice;
                var laps = session?.Laps ?? new List<LiveLap>();
                var clean = laps.Where(l => !l.Invalid && !l.Pit && l.Time > 0).ToArray();
                var ve = clean.Where(l => l.Energy > 0 && l.Energy <= 100).Select(l => l.Energy).Reverse().Take(5).ToArray();
                var fu = clean.Where(l => l.Fuel > 0).Select(l => l.Fuel).Reverse().Take(5).ToArray();
                veN = ve.Length; fuelN = fu.Length;
                veAvg = veN >= 2 ? Num(ve.Average()) : null; fuelAvg = fuelN >= 2 ? Num(fu.Average()) : null;
                best = cv?.BestLap ?? (clean.Length > 0 ? Positive(clean.Min(l => l.Time)) : null);
                var lap = laps.LastOrDefault();
                last = Positive(s.LastLap); lastInvalid = lap != null && lap.N == s.LapsDone && lap.Invalid;
                if (lap != null && lap.N == s.LapsDone && lap.Time > 0 && completed != lap.N)
                {
                    completed = lap.N;
                    var prior = clean.Where(l => l.N < lap.N).Select(l => l.Time).ToArray();
                    double? wear = lap.Wear != null && lap.Wear.Length == 4 && lap.Wear.All(v => v >= 0 && v <= 100) ? Num(lap.Wear.Average()) : null;
                    bool targetVe = pv?.Energy.Title == "ÉNERGIE DU TOUR";
                    lapSummary = new { n = lap.N, t = lap.Time, inv = lap.Invalid,
                        d = prior.Length > 0 ? Num(lap.Time - prior.Min()) : null, ve = hasVe ? Positive(lap.Energy) : null, fu = Positive(lap.Fuel), wr = wear,
                        veT = hasVe && targetVe ? pv?.Energy.TargetNumber : null, fuT = !hasVe && !targetVe ? pv?.Energy.TargetNumber : null, wrT = pv?.Wear.TargetNumber, fuelOnly = !hasVe };
                }
            }
            bool hybrid = s.MotorState > 0;
            var max = new Dictionary<string, int> { ["tc"]=s.TCMax, ["cut"]=s.TCCutMax, ["slip"]=s.TCSlipMax, ["abs"]=s.ABSMax,
                ["map"]=s.MotorMapMax, ["arbF"]=s.AntiSwayFrontMax, ["arbR"]=s.AntiSwayRearMax };
            if (!hybrid && (cls == "GT3" || cls == "GTE" || s.MotorMapMax > 2)) max["map"]=0;
            var caps = max.Where(kv => kv.Value > 0).Select(kv => kv.Key).ToArray();
            var elec = new { tc=Level(s.TC,s.TCMax),cut=Level(s.TCCut,s.TCCutMax),slip=Level(s.TCSlip,s.TCSlipMax),abs=Level(s.ABS,s.ABSMax),
                map=Level(s.MotorMap,max["map"]),arbF=Level(s.AntiSwayFront,s.AntiSwayFrontMax),arbR=Level(s.AntiSwayRear,s.AntiSwayRearMax) };
            config = config ?? new RotaryConfig[0];
            var now = DateTimeOffset.UtcNow;
            var rots = config.Select((r,i) => { var v = rotary.View(i+1,now); return new { name=r.Name ?? "", pos=v?.Position, n=r.Positions?.Length ?? 0, label=v?.Label ?? "", widget=Widget(v?.WidgetId) }; }).ToArray();
            var wheels = s.Wheels.Select(w => {
                double? temp = w.Off ? null : Num(0.54*w.Temp+0.46*(w.InnerIn+w.InnerMid+w.InnerOut)/3);
                return new { t=new[] {temp,temp,temp}, opt=Range(w.Optimal,40,150), wear=w.Off?null:Range(w.Wear*100,0,100), b=w.Off?null:Range(w.Brake,0,3000), flat=w.Flat,off=w.Off };
            }).ToArray();
            double? delta = best.HasValue ? Num(s.DeltaBest) : null;
            double? est = best.HasValue && delta.HasValue ? Positive(best.Value+delta.Value) : null;
            double? rpm=Range(s.EngineRpm,0,25000), redline=cv?.Redline;
            double? targetEnergy = pv?.Energy.TargetNumber;
            bool targetsVe = pv?.Energy.Title == "ÉNERGIE DU TOUR";
            if (targetsVe != hasVe) targetEnergy = null;
            object stint = pv == null || pv.NotCounted || (pv.Lap.Number == null && pv.Energy.Number == null && pv.Wear.Number == null) ? null : new {
                laps=0,counted=1,time=0,pace=pv.Lap.Number,paceT=pv.Lap.TargetNumber,
                ve=hasVe&&targetsVe?pv.Energy.Number:null,veT=hasVe?targetEnergy:null,
                fuel=!hasVe&&!targetsVe?pv.Energy.Number:null,fuelT=!hasVe?targetEnergy:null,
                wear=pv.Wear.Number,wearT=pv.Wear.TargetNumber,tol=new {pace=0.15,cons=0.05,wear=0.03}
            };
            // No invented setup name, sector delta, reference brake temperature or FCY/SC distinction.
            double? tod=Range(s.TimeOfDay,0,86400);
            string clock=tod.HasValue ? TimeSpan.FromSeconds(tod.Value%86400).ToString(@"hh\:mm") : "";
            string type=s.Session>=10?"COURSE":s.Session>=5&&s.Session<=8?"QUALIF":s.Session==9?"WARM-UP":"ESSAIS";
            string wet=s.Rain>=0.5?"PLUIE":s.Wet>=0.1||s.Rain>=0.1?"HUMIDE":"SEC";
            double? kw=s.MotorState==1?0.0:Num(s.MotorTorque*s.MotorRpm*Math.PI/30000);
            object hyb=hybrid?new {soc=Range(s.Battery*100,0,100),kw}:null;
            object pit=s.InPits&&s.PitLimiter?new {limiter=true}:null;
            frame=new Frame { At=DateTime.UtcNow,Data=new {
                nodata=false,sessionKey=key,car=new {id=s.Car??"",cls,hybrid,ve=hasVe,max,capabilities=caps,brakeMax=(double?)null},
                sess=new {type,lap=(int)s.LapsDone+1,left=Range(s.SessionLeft,0,864000),clock,track=Num(s.TrackTemp),air=Num(s.AirTemp),wet,
                    tl=new {steps=(int?)null,per=(int?)null},night=false,driver=s.Driver??"",setup=(string)null},
                rots,rotHl=(int?)null,hyb,elec,tyres=new {cmp=new[]{s.FrontCompound??"",s.RearCompound??""},opt=(double?)null,sets=cv?.NewTyres,w=wheels},
                times=new {best,last,abs=(double?)null,cur_s=(int?)null,secs=new[]{new {d=(double?)null},new {d=(double?)null},new {d=(double?)null}},lastInv=lastInvalid,inv=s.Invalid},
                stint,energy=new {ve=hasVe?Range(s.Energy,0,100):null,veAvg,veN,fuel=Range(s.Fuel,0,1000),fuelMax=Positive(s.FuelCapacity),fuelAvg,fuelN},
                flags=new {blue=s.Flag==6,yellow=s.UnderYellow!=0,pen=s.OutstandingPenalties>0?"PÉNALITÉ":null,pitReq=Telemetry.PitRequestStateFromScoring(s.PitStateScoring)==1},
                pit,fast=new {spd=Range(s.Speed,0,500),gear=s.Gear,rpm,maxRpm=redline,delta,cur=Positive(s.IntoLap),est,tcOn=s.TcOn,absOn=s.AbsOn},lapSummary
            }};
        }
    }
}
