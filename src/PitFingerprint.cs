using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public static class PitFingerprint
    {
        // LMU Map: type 0 = main circulation, type 1 = pit circulation.
        // Other numeric types describe stall/grid markers, not the circulation geometry.
        // Preserve the order within each line; do not normalize translations or true revisions.
        public static JArray Circulation(JArray points)
        {
            if(points==null||points.Count<100||points.Count>100000)return null;
            var main=new List<JToken>();var pit=new List<JToken>();
            foreach(var p in points)
            {
                if(!(p is JObject)||p["type"]?.Type!=JTokenType.Integer)return null;
                long type=(long)p["type"];
                if(type<0)return null;
                if(type!=0&&type!=1)continue;
                foreach(var k in new[]{"x","y","z"})
                {
                    var v=p[k];if(v==null||(v.Type!=JTokenType.Float&&v.Type!=JTokenType.Integer))return null;
                    double n=(double)v;if(double.IsNaN(n)||double.IsInfinity(n))return null;
                }
                (type==0?main:pit).Add(p);
            }
            if(main.Count<100||pit.Count<8)return null;
            return new JArray(main.Concat(pit).Select(p=>p.DeepClone()));
        }
    }
}
