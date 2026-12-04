// Temporary 0.4.10 tool, not loaded by SimHub. Exact catalogue, no modification of LMU controls,
// DLLs, internal companion settings, backups, or arbitrary roles. No live edits.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using FmtCompanion;

internal static class Program
{
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    static readonly string[] Prefixes = { "InputStatus.ControlMapperPlugin.", "ControlMapperPlugin." };
    const string MapperName = "ControlMapperPlugin.GeneralSettingsV2.json";
    const string Journal = "migration.json";
    static readonly Dictionary<string,string> Refs = RoleNames.All.SelectMany(p =>
        new[]{new KeyValuePair<string,string>(p.Key,p.Value)}.Concat(Prefixes.Select(x=>new KeyValuePair<string,string>(x+p.Key,x+p.Value))))
        .ToDictionary(x=>x.Key,x=>x.Value,StringComparer.Ordinal);
    static readonly string[] Qualified = Refs.Keys.Where(x=>Prefixes.Any(p=>x.StartsWith(p,StringComparison.Ordinal)))
        .OrderByDescending(x=>x.Length).ToArray();

    sealed class Change
    {
        public string Path, Backup, Before, After;
        [JsonIgnore] public byte[] Original, Result;
    }
    sealed class RecoveryFailure : Exception
    {
        public RecoveryFailure(string message,Exception inner):base(message,inner){}
    }
    static string Hash(byte[] bytes)
    {
        using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(bytes));
    }
    static string FileHash(string path)=>Hash(File.ReadAllBytes(path));
    static void Closed()
    {
        foreach(string name in new[]{"SimHubWPF","StreamDeck"})
        {
            var processes=Process.GetProcessesByName(name);
            try{if(processes.Length!=0)throw new IOException(name+" est encore ouvert.");}
            finally{foreach(var p in processes)p.Dispose();}
        }
    }
    static JToken Parse(byte[] bytes)
    {
        using(var input=new MemoryStream(bytes))
        using(var reader=new StreamReader(input,Utf8,true))
        using(var json=new JsonTextReader(reader){DateParseHandling=DateParseHandling.None,FloatParseHandling=FloatParseHandling.Decimal})
        {
            var token=JToken.Load(json,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
            if(json.Read())throw new InvalidDataException("Contenu JSON supplémentaire.");
            return token;
        }
    }
    static byte[] Serialize(JToken token)=>Utf8.GetBytes(token.ToString(Formatting.Indented));
    static string Rename(string input)
    {
        if(input==null)return null;
        if(Refs.TryGetValue(input,out var exact))return exact;
        // Only explicit quoted/bracketed SimHub property references inside expressions.
        foreach(string old in Qualified)
        {
            if(input.IndexOf(old,StringComparison.Ordinal)<0)continue;
            foreach(var pair in new[]{new[]{"[","]"},new[]{"'","'"},new[]{"\"","\""}})
                input=input.Replace(pair[0]+old+pair[1],pair[0]+Refs[old]+pair[1]);
        }
        // Do not guess the meaning of an unrecognized reference embedded in a formula.
        if(Qualified.Any(old=>input.IndexOf(old,StringComparison.Ordinal)>=0))
            throw new InvalidDataException("Référence Control Mapper intégrée à une expression non reconnue.");
        return input;
    }
    static JToken Rewrite(JToken token)
    {
        if(token is JObject obj)
        {
            var result=new JObject();
            foreach(var p in obj.Properties())
            {
                string name=Rename(p.Name);
                if(result.Property(name,StringComparison.Ordinal)!=null)
                    throw new InvalidDataException("Collision de noms dans un objet JSON : "+name);
                result.Add(name,Rewrite(p.Value));
            }
            return result;
        }
        if(token is JArray array)return new JArray(array.Select(Rewrite));
        if(token.Type==JTokenType.String)return new JValue(Rename((string)token));
        return token.DeepClone();
    }
    static string[] TargetRoles(JToken token)
    {
        if(!(token is JContainer container))throw new InvalidDataException("Format Control Mapper non reconnu.");
        return container.Descendants().OfType<JProperty>()
            .Where(x=>x.Name.Equals("TargetRole",StringComparison.OrdinalIgnoreCase)&&x.Value.Type==JTokenType.String)
            .Select(x=>(string)x.Value).ToArray();
    }
    static void VerifyMapper(JToken before,JToken after)
    {
        var old=TargetRoles(before);
        var have=new HashSet<string>(old,StringComparer.Ordinal);
        foreach(var p in RoleNames.All)
            if(have.Contains(p.Key)&&have.Contains(p.Value))
                throw new InvalidDataException("Collision de rôles Control Mapper : "+p.Key+" / "+p.Value+". Aucun rôle ne sera fusionné.");
        var expected=old.Select(Rename).ToArray();
        var actual=TargetRoles(after);
        if(!expected.SequenceEqual(actual)||actual.Any(x=>RoleNames.All.ContainsKey(x)))
            throw new InvalidDataException("Associations Control Mapper non conformes après migration.");
    }
    static IEnumerable<string> Walk(string root,bool deck)
    {
        if(!Directory.Exists(root))yield break;
        var pending=new Stack<string>();pending.Push(root);
        int dirs=0,files=0;
        while(pending.Count>0)
        {
            string dir=pending.Pop();
            if(++dirs>10000||(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Dossier non vérifiable : "+dir);
            foreach(string child in Directory.GetDirectories(dir))
            {
                string n=Path.GetFileName(child);
                if(n.IndexOf("backup",StringComparison.OrdinalIgnoreCase)>=0||n.IndexOf("sauvegarde",StringComparison.OrdinalIgnoreCase)>=0||
                    n.Equals("logs",StringComparison.OrdinalIgnoreCase)||n.Equals("EnduranceManager",StringComparison.OrdinalIgnoreCase))continue;
                pending.Push(child);
            }
            foreach(string file in Directory.GetFiles(dir,deck?"manifest.json":"*.json"))
            {
                if(++files>15000)throw new IOException("Trop de fichiers de configuration.");
                if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException("Lien non vérifiable : "+file);
                // The companion's Prepared/Reused/ExternalRoles have stable internal FMT keys.
                if(!deck&&Path.GetFileName(file).StartsWith("FMTCompanion",StringComparison.OrdinalIgnoreCase))continue;
                yield return file;
            }
        }
    }
    static List<Change> Prepare(string simhub,string deck)
    {
        string data=Path.Combine(simhub,"PluginsData");
        if(!Directory.Exists(data))throw new IOException("Dossier PluginsData introuvable : "+data);
        var simFiles=Walk(data,false).ToArray();
        var mappers=simFiles.Where(p=>Path.GetFileName(p).Equals(MapperName,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(mappers.Length!=1)throw new IOException("Un seul fichier Control Mapper actif attendu, trouvé : "+mappers.Length+".");
        var paths=simFiles.Concat(Walk(Path.Combine(deck,"ProfilesV3"),true)).Concat(Walk(Path.Combine(deck,"ProfilesV2"),true))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var changes=new List<Change>();
        long total=0;
        foreach(string path in paths)
        {
            bool mapper=string.Equals(path,mappers[0],StringComparison.OrdinalIgnoreCase);
            var info=new FileInfo(path);
            // Do not silently skip an oversized configuration. Refuse before touching any file.
            if(info.Length>64L*1024*1024||(total+=info.Length)>512L*1024*1024)throw new IOException("Configurations trop volumineuses : "+path);
            byte[] original=File.ReadAllBytes(path);
            // Avoid parsing unrelated malformed JSON (logs, other plugins); UTF-16 BOM also supported.
            string raw;
            using(var sr=new StreamReader(new MemoryStream(original),Utf8,true))raw=sr.ReadToEnd();
            if(!mapper&&raw.IndexOf("FMT",StringComparison.Ordinal)<0&&raw.IndexOf("\\u",StringComparison.OrdinalIgnoreCase)<0)continue;
            try
            {
                var old=Parse(original);
                var next=Rewrite(old);
                if(mapper)VerifyMapper(old,next);
                if(JToken.DeepEquals(old,next))continue;
                byte[] result=Serialize(next);
                if(!JToken.DeepEquals(next,Parse(result)))throw new InvalidDataException("JSON après sérialisation différent.");
                changes.Add(new Change{Path=path,Original=original,Result=result,Before=Hash(original),After=Hash(result)});
            }
            catch(Exception e){throw new InvalidDataException("Configuration non migrable : "+path+" ("+e.Message+")",e);}
        }
        return changes;
    }
    static void AtomicWrite(string path,byte[] content)
    {
        string temp=path+".EM-"+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {stream.Write(content,0,content.Length);stream.Flush(true);}
            File.Replace(temp,path,null);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static void Restore(string backup,Action guard)
    {
        var changes=JsonConvert.DeserializeObject<List<Change>>(File.ReadAllText(Path.Combine(backup,Journal),Utf8));
        // Validate the entire recovery plan before writing any file; never overwrite a later edit.
        foreach(var c in changes)
        {
            guard();
            if(FileHash(Path.Combine(backup,c.Backup))!=c.Before)throw new IOException("Sauvegarde invalide : "+c.Backup);
            string now=FileHash(c.Path);
            if(now!=c.Before&&now!=c.After)throw new IOException("Configuration modifiée depuis la migration : "+c.Path);
        }
        foreach(var c in changes.AsEnumerable().Reverse())
        {
            guard();
            if(FileHash(c.Path)==c.Before)continue;
            if(FileHash(c.Path)!=c.After)throw new IOException("Configuration modifiée : "+c.Path);
            AtomicWrite(c.Path,File.ReadAllBytes(Path.Combine(backup,c.Backup)));
            if(FileHash(c.Path)!=c.Before)throw new IOException("Restauration non conforme : "+c.Path);
        }
    }
    static int Apply(string simhub,string deck,string backup,Action guard)
    {
        guard();
        var changes=Prepare(simhub,deck);
        if(Directory.Exists(backup))throw new IOException("Le dossier de sauvegarde existe déjà.");
        Directory.CreateDirectory(backup);
        for(int i=0;i<changes.Count;i++)
        {
            var c=changes[i];c.Backup=i.ToString("D5")+".json";
            using(var f=new FileStream(Path.Combine(backup,c.Backup),FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {f.Write(c.Original,0,c.Original.Length);f.Flush(true);}
            if(FileHash(Path.Combine(backup,c.Backup))!=c.Before)throw new IOException("Sauvegarde non conforme.");
        }
        byte[] manifest=Utf8.GetBytes(JsonConvert.SerializeObject(changes,Formatting.Indented));
        using(var f=new FileStream(Path.Combine(backup,Journal),FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {f.Write(manifest,0,manifest.Length);f.Flush(true);}
        // Before the first write, make sure no process restarted and none of the originals has changed.
        foreach(var c in changes){guard();if(FileHash(c.Path)!=c.Before)throw new IOException("Fichier modifié pendant la préparation : "+c.Path);}
        try
        {
            foreach(var c in changes)
            {
                guard();if(FileHash(c.Path)!=c.Before)throw new IOException("Fichier modifié pendant la migration : "+c.Path);
                AtomicWrite(c.Path,c.Result);
                if(FileHash(c.Path)!=c.After)throw new IOException("Écriture non conforme : "+c.Path);
            }
            guard();
            foreach(var c in changes)if(FileHash(c.Path)!=c.After)throw new IOException("Vérification finale non conforme : "+c.Path);
            Console.WriteLine(changes.Count+" fichier(s) migré(s). Sauvegarde : "+backup);
            return changes.Count;
        }
        catch(Exception e)
        {
            try{Restore(backup,guard);}
            catch(Exception recovery){throw new RecoveryFailure("Restauration incomplète. Ne pas redémarrer SimHub/Stream Deck. Sauvegarde : "+backup,recovery);}
            throw new IOException("Migration annulée, fichiers originaux restaurés.",e);
        }
    }
    static void Check(bool ok,string why){if(!ok)throw new Exception("Test migration : "+why);}
    static void SelfTest()
    {
        string root=Path.Combine(Path.GetTempPath(),"em-role-test-"+Guid.NewGuid().ToString("N"));
        try
        {
            string data=Path.Combine(root,"SimHub","PluginsData","Common");
            string deck=Path.Combine(root,"Deck","ProfilesV3","one");
            Directory.CreateDirectory(data);Directory.CreateDirectory(deck);
            string old=RoleNames.All.Keys.First(),modern=RoleNames.All[old];
            string other=RoleNames.All.Keys.Skip(1).First(),modernOther=RoleNames.All[other];
            string mapper=Path.Combine(data,MapperName),manifest=Path.Combine(deck,"manifest.json"),otherFile=Path.Combine(data,"OtherPlugin.json"),internalFile=Path.Combine(data,"FMTCompanionPlugin.Settings.json");
            var source=new JObject{
                ["ControllerMappings"]=new JArray(new JObject{["Buttons"]=new JArray(new JObject{["ButtonId"]=7,["TargetRole"]=old},new JObject{["ButtonId"]=8,["TargetRole"]=modernOther},new JObject{["ButtonId"]=9,["TargetRole"]="FMT - Personnel"})}),
                ["OutputMapping"]=new JObject{["Buttons"]=new JArray(new JObject{["ButtonId"]=42,["TargetRole"]=old})},
                ["OutputMode"]="Bridge",["OtherNumber"]=18.25m};
            var profile=new JObject{["rolename"]=old,["label"]="Mon bouton FMT - Personnel",["index"]=8};
            var external=new JObject{["event"]="ControlMapperPlugin."+old,["formula"]="return [InputStatus.ControlMapperPlugin."+old+"];",["ControlMapperPlugin."+old]=true};
            byte[] m=Serialize(source),d=Serialize(profile),o=Serialize(external);
            File.WriteAllBytes(mapper,m);File.WriteAllBytes(manifest,d);File.WriteAllBytes(otherFile,o);File.WriteAllBytes(internalFile,m);
            string backup=Path.Combine(root,"backup"),simhub=Path.Combine(root,"SimHub"),deckRoot=Path.Combine(root,"Deck");
            Check(Apply(simhub,deckRoot,backup,()=>{})==3,"three files changed");
            var migrated=Parse(File.ReadAllBytes(mapper));
            Check(TargetRoles(migrated).SequenceEqual(new[]{modern,modernOther,"FMT - Personnel",modern}),"same mapping slots");
            Check((int)migrated["ControllerMappings"][0]["Buttons"][0]["ButtonId"]==7&&(int)migrated["OutputMapping"]["Buttons"][0]["ButtonId"]==42&&(string)migrated["OutputMode"]=="Bridge","physical/output IDs and mode");
            Check((string)Parse(File.ReadAllBytes(manifest))["rolename"]==modern,"Stream Deck");
            Check((string)Parse(File.ReadAllBytes(otherFile))["formula"]=="return [InputStatus.ControlMapperPlugin."+modern+"];"&&Parse(File.ReadAllBytes(otherFile))["ControlMapperPlugin."+modern]!=null,"qualified references");
            Check(File.ReadAllBytes(internalFile).SequenceEqual(m),"internal settings untouched");
            Check(Apply(simhub,deckRoot,Path.Combine(root,"repeat"),()=>{})==0,"idempotence");
            Restore(backup,()=>{});
            Check(File.ReadAllBytes(mapper).SequenceEqual(m)&&File.ReadAllBytes(manifest).SequenceEqual(d)&&File.ReadAllBytes(otherFile).SequenceEqual(o),"byte-exact rollback");
            var conflict=(JObject)source.DeepClone();((JArray)conflict["OutputMapping"]["Buttons"]).Add(new JObject{["TargetRole"]=modern,["ButtonId"]=43});
            File.WriteAllBytes(mapper,Serialize(conflict));
            bool failed=false;try{Apply(simhub,deckRoot,Path.Combine(root,"collision"),()=>{});}catch(InvalidDataException){failed=true;}
            Check(failed&&File.ReadAllBytes(manifest).SequenceEqual(d),"collision no writes");
            File.WriteAllBytes(mapper,m);
            File.WriteAllText(otherFile,"{\"event\":\"ControlMapperPlugin."+old+"\",",Utf8);
            failed=false;try{Apply(simhub,deckRoot,Path.Combine(root,"invalid"),()=>{});}catch(InvalidDataException){failed=true;}
            Check(failed&&File.ReadAllBytes(mapper).SequenceEqual(m),"invalid JSON no writes");
            File.WriteAllBytes(otherFile,o);
            int guards=0;bool injected=false;
            failed=false;try{Apply(simhub,deckRoot,Path.Combine(root,"injected"),()=>{if(++guards==6&&!injected){injected=true;throw new IOException("Injected write failure");}});}catch(IOException){failed=true;}
            Check(failed&&injected&&File.ReadAllBytes(mapper).SequenceEqual(m)&&File.ReadAllBytes(manifest).SequenceEqual(d)&&File.ReadAllBytes(otherFile).SequenceEqual(o),"rollback after partial write");
            Console.WriteLine("OK migration hors ligne : associations, Stream Deck, expressions, collision, idempotence, rollback.");
        }
        finally{Directory.Delete(root,true);}
    }
    static int Main(string[] args)
    {
        Console.OutputEncoding=Encoding.UTF8;
        try
        {
            if(args.Length==1&&args[0]=="self-test"){SelfTest();return 0;}
            if(args.Length==4&&args[0]=="apply"){Apply(args[1],args[2],args[3],Closed);return 0;}
            if(args.Length==2&&args[0]=="rollback"){Restore(args[1],Closed);return 0;}
            throw new ArgumentException("apply <SimHub> <StreamDeck> <backup> | rollback <backup> | self-test");
        }
        catch(RecoveryFailure e){Console.Error.WriteLine(e);return 3;}
        catch(Exception e){Console.Error.WriteLine(e);return 2;}
    }
}
