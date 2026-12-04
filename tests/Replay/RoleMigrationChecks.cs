using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using FmtCompanion;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub.Replay
{
    static class RoleMigrationChecks
    {
        public static bool Run()
        {
            int failures=0;
            void Is(bool ok,string why){if(!ok){failures++;Console.WriteLine("ÉCHEC migration rôles : "+why);}}
            var known=RoleNames.All.ToArray();
            string old=known[0].Key,modern=known[0].Value,deck=known[1].Key,deckModern=known[1].Value,collision=known[2].Key,collisionModern=known[2].Value;
            var values=new[]{old,old,old,deck,collision,collisionModern,"EM - Mur pilote - Ouvrir/Fermer","FMT - Personnel","Pilote",null};
            var before=values.ToArray();
            var protect=new HashSet<string>{deck};
            var plan=RoleNames.Plan(values,protect,null,true);
            Is(plan[old]==modern&&plan[deck]==deck&&plan[collision]==collision,"préférence EM, protection Stream Deck et collision");
            Is(RoleNames.Internal(modern,plan)==old&&RoleNames.Internal(collisionModern,plan)==collisionModern,"identité interne et rôle EM personnel non capturé");
            var slots=Enumerable.Range(0,values.Length).Select(i=>new RoleNames.Slot{Read=()=>values[i],Write=x=>values[i]=x}).ToArray();
            bool backed=false,saved=false;
            Is(RoleNames.Apply(slots,plan,()=>backed=true,()=>{Is(backed,"sauvegarde préalable");saved=true;},()=>true)==3&&saved,"renommer les trois liaisons existantes");
            Is(values.Take(3).All(x=>x==modern)&&values.Skip(3).SequenceEqual(before.Skip(3)),"indices, liaisons protégées et personnelles inchangés");
            Is(RoleNames.Plan(values,protect,plan,true)[old]==modern,"second démarrage idempotent");
            Is(RoleNames.Plan(before,protect,null,false)[old]==old,"scan incomplet = FMT conservé");
            Is(RoleNames.Plan(new[]{modern},protect,null,true)[old]==old,"rôle EM préexistant sans provenance non adopté");
            Array.Copy(before,values,values.Length);
            bool failed=false;int saves=0;
            try{RoleNames.Apply(slots,plan,()=>{},()=>{if(++saves==1)throw new IOException("test");},()=>true);}
            catch(IOException){failed=true;}
            Is(failed&&values.SequenceEqual(before)&&saves==2,"restauration exacte après échec de sauvegarde");
            failed=false;
            try{RoleNames.Apply(slots,plan,()=>throw new IOException("test sauvegarde"),()=>{},()=>true);}
            catch(IOException){failed=true;}
            Is(failed&&values.SequenceEqual(before),"aucune mutation sans sauvegarde");
            var refs=RoleNames.References(JToken.FromObject(new { OnPress=new { ControlMapperRoleName=deck }, input="ControlMapperPlugin."+old, own="EM - Mur pilote - Ouvrir/Fermer"})).ToArray();
            Is(refs.Contains(deck)&&refs.Contains(old)&&refs.Length==2,"références exactes seulement");
            using(var input=new MemoryStream())
            using(var output=new MemoryStream())
            {
                using(var zip=new ZipArchive(input,ZipArchiveMode.Create,true))
                using(var w=new StreamWriter(zip.CreateEntry("p/manifest.json").Open()))
                    w.Write(JToken.FromObject(new{a=new{ControlMapperRoleName=old},b=new{rolename=deck},c=new{rolename="Pilote"}}).ToString());
                input.Position=0;RoleNames.RewriteProfile(input,output,x=>RoleNames.External(x,plan));output.Position=0;
                using(var zip=new ZipArchive(output,ZipArchiveMode.Read,true))
                using(var reader=new StreamReader(zip.GetEntry("p/manifest.json").Open()))
                {
                    var json=JToken.Parse(reader.ReadToEnd());
                    Is((string)json["a"]["ControlMapperRoleName"]==modern&&(string)json["b"]["rolename"]==deck&&(string)json["c"]["rolename"]=="Pilote","export adapté aux noms réellement conservés");
                }
            }
            Console.WriteLine(failures==0?"OK    Migration des rôles Control Mapper":"ÉCHEC Migration des rôles : "+failures);
            return failures==0;
        }
    }
}
