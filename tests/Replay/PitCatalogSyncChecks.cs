using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
namespace EnduranceManager.SimHub.Replay
{
    static class PitCatalogSyncChecks
    {
        static PitCatalogSync.Cache Make(long revision,bool complete=false)
        {
            var j=new JObject{["format"]=1,["revision"]=revision,["allKnownValidated"]=complete,["circuits"]=new JArray(new JObject{
                ["track"]="Test",["length"]=7000,["revision"]="test",["entry"]=6900,["span"]=300,["slipIn"]=100,["slipOut"]=100,["validated"]=true})};
            var b=Encoding.UTF8.GetBytes(j.ToString(Newtonsoft.Json.Formatting.None));
            return new PitCatalogSync.Cache{manifest=new PitCatalogSync.Manifest{format=1,revision=revision,count=1,size=b.Length,sha256=UpdateTrust.Sha256(b).ToLowerInvariant(),allKnownValidated=complete},body=Convert.ToBase64String(b)};
        }
        static byte[] Header(PitCatalogSync.Cache c)=>Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(c.manifest));
        static bool Reject(Action a){try{a();return false;}catch{return true;}}
        public static bool Run()
        {
            var first=Make(1);var next=Make(2,true);
            int calls=0;
            var same=PitCatalogSync.FetchOnce(first,(file,max)=>{calls++;if(file!="revision.json")throw new Exception();return Header(first);});
            bool ok=!same.changed&&calls==1;
            calls=0;
            var newVersion=PitCatalogSync.FetchOnce(first,(file,max)=>{calls++;return file=="revision.json"?Header(next):Convert.FromBase64String(next.body);});
            ok &= newVersion.changed&&calls==2&&newVersion.snapshot.AllKnownValidated;
            ok &= Reject(()=>PitCatalogSync.FetchOnce(next,(file,max)=>Header(first)));
            ok &= Reject(()=>PitCatalogSync.FetchOnce(first,(file,max)=>file=="revision.json"?Header(next):new byte[next.manifest.size]));
            ok &= Reject(()=>PitCatalogSync.FetchOnce(first,(file,max)=>throw new IOException("offline")));
            var temp=Path.Combine(Path.GetTempPath(),"em-catalogue-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);string path=Path.Combine(temp,"cache.json");
            try
            {
                ok &= SafeFile.Save(path,first)==null&&SafeFile.Save(path,next)==null;
                File.WriteAllText(path,"{}");
                ok &= PitCatalogSync.ReadCache(path)?.manifest.revision==1;
            }
            finally{Directory.Delete(temp,true);}
            Console.WriteLine("Catalogue commun (révision, intégrité, hors ligne, secours) : "+(ok?"OK":"ECHEC"));
            return ok;
        }
    }
}
