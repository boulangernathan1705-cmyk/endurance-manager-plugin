// Read-only manual command observation. No input, API call, retry or automatic preparation.
using System;
using System.Globalization;
namespace EnduranceManager.SimHub
{
    public static class CommandFeedback
    {
        public static double? Value(string id, Sample s)
        {
            if(!s.Realtime||s.Garage)return null;
            string key=(id??"").Replace("Key.","");
            int dot=key.IndexOf('.'); if(dot<0)return null;
            switch(key.Substring(0,dot))
            {
                case "TC":return s.TCMax>0?s.TC:(double?)null;
                case "TC2":return s.TCCutMax>0?s.TCCut:(double?)null;
                case "TCSlip":return s.TCSlipMax>0?s.TCSlip:(double?)null;
                case "ABS":return s.ABSMax>0?s.ABS:(double?)null;
                case "MotorMap":return s.MotorMapMax>0?s.MotorMap:(double?)null;
                case "FrontARB":return s.AntiSwayFrontMax>0?s.AntiSwayFront:(double?)null;
                case "RearARB":return s.AntiSwayRearMax>0?s.AntiSwayRear:(double?)null;
                default:return null; // No stale garage regen, inferred wiper or unverified direction.
            }
        }
        public static bool SameContext(Sample a, Sample b)=>b.Realtime&&!b.Garage&&a.Track==b.Track&&a.Car==b.Car&&a.Id==b.Id&&a.Session==b.Session&&b.ET>=a.ET&&b.ET-a.ET<=3;
        public static string Observed(string id,Sample a,Sample b)
        {
            if(!SameContext(a,b)||b.ET<=a.ET)return null;
            var x=Value(id,a);var y=Value(id,b);
            if(!x.HasValue||!y.HasValue||x.Value==y.Value)return null;
            bool next=id.EndsWith(".Next",StringComparison.Ordinal),prev=id.EndsWith(".Previous",StringComparison.Ordinal);
            if(!next&&!prev)return null;
            string values=x.Value.ToString("0.#",CultureInfo.InvariantCulture)+" → "+y.Value.ToString("0.#",CultureInfo.InvariantCulture);
            return (next&&y>x||prev&&y<x)?"Changement observé dans LMU : "+values:"Changement observé dans le sens opposé : "+values;
        }
    }
}
