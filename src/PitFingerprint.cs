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
        public static string Create(JArray points,double length)
        {
            if(points==null||points.Count<100||double.IsNaN(length)||double.IsInfinity(length)||length<=100)return null;
            var kinds=new HashSet<string>(StringComparer.Ordinal);
            var b=new StringBuilder("LMU-MAP-V1|").Append(Math.Round(length,1).ToString("F1",CultureInfo.InvariantCulture));
            foreach(var p in points)
            {
                if(!(p is JObject)||p["type"]==null||p["type"].Type==JTokenType.Null)return null;
                string type=p["type"].ToString(Formatting.None);
                kinds.Add(type);b.Append('|').Append(type.Length).Append(':').Append(type);
                foreach(var k in new[]{"x","y","z"})
                {
                    var v=p[k];if(v==null||(v.Type!=JTokenType.Float&&v.Type!=JTokenType.Integer))return null;
                    double n=(double)v;if(double.IsNaN(n)||double.IsInfinity(n))return null;
                    b.Append(':').Append(Math.Round(n,2).ToString("F2",CultureInfo.InvariantCulture));
                }
            }
            // A single untyped racing-line family cannot establish the pit-lane identity.
            if(kinds.Count<2)return null;
            using(var sha=SHA256.Create())return "v1:"+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(b.ToString()))).Replace("-","").ToLowerInvariant();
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
