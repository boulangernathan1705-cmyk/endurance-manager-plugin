// Public Control Mapper names only. The command catalogue, prepared LMU keys and reused routes keep their
// stable internal FMT identities. Never rename an arbitrary role by prefix.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace FmtCompanion;

public static class RoleNames
{
    static readonly Lazy<Dictionary<string,string>> names = new Lazy<Dictionary<string,string>>(() =>
        Catalog.All.Select(f=>f.Role).Concat(Catalog.LegacyCommands.Select(Catalog.LegacyRole))
            .Concat(new[]{"FMT - Commandes - Suspendre","FMT - Commandes - Activer"})
            .Distinct(StringComparer.Ordinal).ToDictionary(x=>x,x=>"EM - "+x.Substring("FMT - ".Length),StringComparer.Ordinal));
    public static IReadOnlyDictionary<string,string> All => names.Value;
    static readonly Lazy<Dictionary<string,string>> reverse = new Lazy<Dictionary<string,string>>(() =>
        All.ToDictionary(x=>x.Value,x=>x.Key,StringComparer.Ordinal));
    public static string KnownInternal(string role)
    {
        if(role==null)return null;
        if(All.ContainsKey(role))return role;
        return reverse.Value.TryGetValue(role,out var old)?old:null;
    }
    public static string External(string role, IReadOnlyDictionary<string,string> selected)
        => role!=null&&selected!=null&&selected.TryGetValue(role,out var actual)?actual:role;
    public static string Internal(string role,IReadOnlyDictionary<string,string> selected)
    {
        if(role==null)return null;
        if(reverse.Value.TryGetValue(role,out var old)&&External(old,selected)==role)return old;
        return role;
    }
    public static Dictionary<string,string> Plan(IEnumerable<string> current, ISet<string> protectedNames,
        IReadOnlyDictionary<string,string> previous, bool complete)
    {
        var have=new HashSet<string>(current.Where(x=>!string.IsNullOrEmpty(x)),StringComparer.Ordinal);
        return All.ToDictionary(p=>p.Key,p=>{
            bool old=have.Contains(p.Key), modern=have.Contains(p.Value);
            // Never merge or take possession of an unrelated identically named EM role.
            if(modern)return !old&&External(p.Key,previous)==p.Value?p.Value:p.Key;
            if(!complete||protectedNames.Contains(p.Key))return p.Key;
            return p.Value;
        },StringComparer.Ordinal);
    }
    public static Dictionary<string,string> Fallback(IEnumerable<string> current,IReadOnlyDictionary<string,string> previous)
        => Plan(current,new HashSet<string>(StringComparer.Ordinal),previous,false);

    // All exact role references, including the conventional event/property names. Never inspect or rewrite
    // partial substrings of personal labels. Counts expose persisted references outside the known live mappings.
    public static IEnumerable<string> References(JToken root)
    {
        string Match(string s)
        {
            if(s==null)return null;
            foreach(string prefix in new[]{"InputStatus.ControlMapperPlugin.","ControlMapperPlugin."})
                if(s.StartsWith(prefix,StringComparison.Ordinal)){s=s.Substring(prefix.Length);break;}
            return KnownInternal(s)!=null?s:null;
        }
        foreach(var token in root is JContainer container?container.DescendantsAndSelf():new[]{root}.AsEnumerable())
        {
            string role=token is JProperty p?Match(p.Name):token.Type==JTokenType.String?Match((string)token):null;
            if(role!=null)yield return role;
        }
    }

    // Only the newly exported copy; installed Stream Deck profiles remain untouched.
    public static void RewriteProfile(Stream input,Stream output,Func<string,string> external)
    {
        using(var source=new ZipArchive(input,ZipArchiveMode.Read,true))
        using(var target=new ZipArchive(output,ZipArchiveMode.Create,true))
        foreach(var entry in source.Entries)
        {
            var next=target.CreateEntry(entry.FullName,CompressionLevel.Optimal);
            next.LastWriteTime=entry.LastWriteTime;
            using(var src=entry.Open())
            using(var dst=next.Open())
            {
                if(!entry.FullName.EndsWith("manifest.json",StringComparison.OrdinalIgnoreCase)){src.CopyTo(dst);continue;}
                string original;
                using(var reader=new StreamReader(src))original=reader.ReadToEnd();
                var json=JToken.Parse(original);
                bool changed=false;
                foreach(var prop in ((JContainer)json).Descendants().OfType<JProperty>())
                {
                    if(prop.Value.Type!=JTokenType.String||
                        !(prop.Name.Equals("rolename",StringComparison.OrdinalIgnoreCase)||prop.Name.Equals("ControlMapperRoleName",StringComparison.OrdinalIgnoreCase)))continue;
                    string value=(string)prop.Value,old=KnownInternal(value);
                    if(old==null)continue;
                    string actual=external(old);
                    if(actual!=value){prop.Value=actual;changed=true;}
                }
                using(var writer=new StreamWriter(dst,new System.Text.UTF8Encoding(false)))writer.Write(changed?json.ToString(Formatting.None):original);
            }
        }
    }

    public sealed class Slot
    {
        public Func<string> Read;
        public Action<string> Write;
    }
    // Snapshot and verify every slot, even unmapped/personal ones. Do not remove/recreate any object.
    // The caller supplies a durable backup and verifies structure/IDs. On an exception restore the original roles.
    public static int Apply(IList<Slot> slots,IReadOnlyDictionary<string,string> selected,Action backup,Action save,Func<bool> structure)
    {
        var before=slots.Select(x=>x.Read()).ToArray();
        var after=before.Select(x=>External(x,selected)).ToArray();
        int count=before.Zip(after,(a,b)=>a!=b).Count(x=>x);
        if(count==0)return 0;
        backup();
        try
        {
            for(int i=0;i<slots.Count;i++)if(before[i]!=after[i])slots[i].Write(after[i]);
            if(!structure()||!slots.Select(x=>x.Read()).SequenceEqual(after))throw new IOException("Les associations ne correspondent plus au plan.");
            save();
            if(!structure()||!slots.Select(x=>x.Read()).SequenceEqual(after))throw new IOException("Contrôle après sauvegarde non conforme.");
            return count;
        }
        catch
        {
            try
            {
                for(int i=0;i<slots.Count;i++)if(slots[i].Read()!=before[i])slots[i].Write(before[i]);
                if(!structure()||!slots.Select(x=>x.Read()).SequenceEqual(before))throw new IOException("Restauration à vérifier.");
                save();
            }
            catch(Exception e){throw new IOException("Migration interrompue ; restaurer la sauvegarde Control Mapper, "+e.Message,e);}
            throw;
        }
    }
}
