using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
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
        public static string Create(JArray points,double length)
        {
            if(double.IsNaN(length)||double.IsInfinity(length)||length<=100)return null;
            var circulation=Circulation(points);
            if(circulation==null)return null;
            var b=new StringBuilder("LMU-CIRCULATION-V2|").Append(Math.Round(length,1).ToString("F1",CultureInfo.InvariantCulture));
            foreach(var p in circulation)
            {
                b.Append('|').Append((int)p["type"]);
                foreach(var k in new[]{"x","y","z"})b.Append(':').Append(Math.Round((double)p[k],2).ToString("F2",CultureInfo.InvariantCulture));
            }
            using(var sha=SHA256.Create())return "v2:"+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(b.ToString()))).Replace("-","").ToLowerInvariant();
        }
        // Never guess a layout from length, names or ambiguous existing aliases.
        public static Dictionary<string,string> Resolve(IEnumerable<(string key,string hash,bool conflict)> observations, IDictionary<string,string> manual)
        {
            var result=new Dictionary<string,string>(manual??new Dictionary<string,string>(),StringComparer.Ordinal);
            foreach(var group in observations.Where(x=>!x.conflict&&!string.IsNullOrEmpty(x.hash)).GroupBy(x=>x.hash))
            {
                var ids=group.Where(x=>result.ContainsKey(x.key)&&!string.IsNullOrEmpty(result[x.key])).Select(x=>result[x.key]).Distinct().ToArray();
                if(ids.Length!=1)continue;
                foreach(var x in group)if(!result.ContainsKey(x.key))result[x.key]=ids[0];
            }
            return result;
        }
    }
}
