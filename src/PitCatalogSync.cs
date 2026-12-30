// Shared PUBLIC/DEV. One startup check; no capture, analysis, telemetry upload or periodic polling.
using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public static class PitCatalogSync
    {
        const string Root=UpdateTrust.StableSite+"/downloads/simhub/pits/v1/";
        const int MaxManifest=8192,MaxBody=1024*1024;
        public sealed class Manifest
        {
            public int format,count,size;
            public long revision;
            public string sha256;
            public bool allKnownValidated;
        }
        public sealed class Cache
        {
            public Manifest manifest;
            public string body;
        }
        public sealed class Outcome
        {
            public Cache cache;
            public PitCatalog.Snapshot snapshot;
            public bool changed;
            public string message;
        }
        static readonly string PathName=Path.Combine(Path.GetDirectoryName(PitCatalog.FilePath),"Catalogue-commun.json");
        static int started;
        static volatile string status="Non vérifié";
        static volatile Cache active;
        static volatile Cache downloaded;
        public static object State
        {
            get
            {
                var a=active;var d=downloaded;
                return new {status,revision=a?.manifest?.revision,count=PitCatalog.LayoutKeys().Length,complete=PitCatalog.Complete,pending=d!=null&&d.manifest.revision!=a?.manifest?.revision};
            }
        }
        // The revision in use since this SimHub start, said to the site with the link check (LinkCheck.cs): the
        // administrator's Collecte page counts the pilots who have each circuit.
        public static long? ActiveRevision=>active?.manifest?.revision;
#if EM_DEV
        // Collecte (DEV): how many pilots' plugins use each revision, read from the production site at most every
        // 5 minutes, in the background, while the page is open. Nothing without a production code.
        static volatile object pilots;
        static DateTime pilotsAt;
        static int pilotsBusy;
        internal static object Pilots(LinkCode link)
        {
            if(link==null)return null;
            if(DateTime.UtcNow>=pilotsAt&&Interlocked.Exchange(ref pilotsBusy,1)==0)
            {
                pilotsAt=DateTime.UtcNow.AddMinutes(5);
                ThreadPool.QueueUserWorkItem(_=>{try{pilots=ReadPilots(link)??pilots;}catch{}finally{pilotsBusy=0;}});
            }
            return pilots;
        }
        static object ReadPilots(LinkCode link)
        {
            using(var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(8)})
            using(var request=new HttpRequestMessage(HttpMethod.Get,link.Origin+"/api/combos/plugin/pit-catalogue/pilots"))
            {
                request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",link.Token);
                using(var response=client.SendAsync(request).GetAwaiter().GetResult())
                {
                    if(!response.IsSuccessStatusCode)return null;
                    var body=response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    if(body.Length>MaxManifest)return null;
                    var j=JObject.Parse(body);
                    if(j["total"]?.Type!=JTokenType.Integer||!(j["revisions"] is JObject r))return null;
                    var revisions=new System.Collections.Generic.Dictionary<string,int>();
                    foreach(var p in r.Properties())if(long.TryParse(p.Name,out _)&&p.Value.Type==JTokenType.Integer)revisions[p.Name]=(int)p.Value;
                    return new{total=(int)j["total"],revisions};
                }
            }
        }
        internal static long Publish(LinkCode link, JObject geometry)
        {
            if(link==null||!LinkCode.TrustedOrigin(link.Origin))throw new InvalidOperationException("Relie le plugin à ton compte administrateur sur le site.");
            using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(8)))
            using(var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(8)})
            using(var request=new HttpRequestMessage(HttpMethod.Post,link.Origin+"/api/combos/plugin/pit-catalogue"))
            {
                request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",link.Token);
                request.Content=new StringContent(geometry.ToString(Formatting.None),Encoding.UTF8,"application/json");
                using(var response=client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token).GetAwaiter().GetResult())
                {
                    if(response.Content.Headers.ContentLength>MaxManifest)throw new IOException("Réponse du site trop volumineuse.");
                    using(var input=response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                    using(var output=new MemoryStream())
                    {
                        byte[] buffer=new byte[2048];int n;
                        while((n=input.ReadAsync(buffer,0,buffer.Length,timeout.Token).GetAwaiter().GetResult())>0)
                        {if(output.Length+n>MaxManifest)throw new IOException("Réponse du site trop volumineuse.");output.Write(buffer,0,n);}
                        JObject answer;
                        try{answer=JObject.Parse(new UTF8Encoding(false,true).GetString(output.ToArray()));}
                        catch{throw new IOException("Le site ne confirme pas la publication.");}
                        if(!response.IsSuccessStatusCode)
                            throw new InvalidOperationException((int)response.StatusCode==403?"Publication réservée aux administrateurs de la plateforme.":(int)response.StatusCode==409?"Configuration déjà publiée avec une autre géométrie.":"Publication refusée par le site (HTTP "+(int)response.StatusCode+").");
                        if(answer["published"]?.Type!=JTokenType.Boolean||!(bool)answer["published"]||answer["revision"]?.Type!=JTokenType.Integer||(long)answer["revision"]<1)
                            throw new IOException("Le site ne confirme pas la publication.");
                        return (long)answer["revision"];
                    }
                }
            }
        }
#endif
        static bool ValidManifest(Manifest m)=>m!=null&&m.format==1&&m.revision>=1&&m.count>=0&&m.count<=1000&&(!m.allKnownValidated||m.count>0)&&m.size>0&&m.size<=MaxBody&&m.sha256!=null&&Regex.IsMatch(m.sha256,"^[0-9a-f]{64}$");
        static Manifest ParseManifest(byte[] bytes)
        {
            if(bytes==null||bytes.Length>MaxManifest)throw new InvalidDataException("Manifeste trop volumineux.");
            var j=JObject.Parse(new UTF8Encoding(false,true).GetString(bytes));
            foreach(string k in new[]{"format","revision","size","count"})if(j[k]?.Type!=JTokenType.Integer)throw new InvalidDataException("Manifeste incomplet.");
            if(j["allKnownValidated"]?.Type!=JTokenType.Boolean||j["sha256"]?.Type!=JTokenType.String)throw new InvalidDataException("Manifeste incomplet.");
            var m=j.ToObject<Manifest>();if(!ValidManifest(m))throw new InvalidDataException("Manifeste invalide.");
            return m;
        }
        public static PitCatalog.Snapshot Verify(Cache c)
        {
            if(c==null||!ValidManifest(c.manifest)||string.IsNullOrEmpty(c.body)||c.body.Length>MaxBody*2)return null;
            try
            {
                var bytes=Convert.FromBase64String(c.body);var m=c.manifest;
                if(bytes.Length!=m.size||!string.Equals(UpdateTrust.Sha256(bytes),m.sha256,StringComparison.OrdinalIgnoreCase))return null;
                var j=JObject.Parse(new UTF8Encoding(false,true).GetString(bytes));
                if(j["format"]?.Type!=JTokenType.Integer||j["revision"]?.Type!=JTokenType.Integer||j["allKnownValidated"]?.Type!=JTokenType.Boolean||!(j["circuits"] is JArray rows)||rows.Count!=m.count)return null;
                foreach(var row in rows)
                {
                    if(!(row is JObject g)||g["validated"]?.Type!=JTokenType.Boolean||g["track"]?.Type!=JTokenType.String||g["revision"]?.Type!=JTokenType.String)return null;
                    foreach(string k in new[]{"length","entry","span","slipIn","slipOut"})if(g[k]?.Type!=JTokenType.Integer&&g[k]?.Type!=JTokenType.Float)return null;
                }
                var s=j.ToObject<PitCatalog.Snapshot>();
                return s.Revision==m.revision&&s.AllKnownValidated==m.allKnownValidated&&PitCatalog.IsValid(s)?s:null;
            }
            catch{return null;}
        }
        static Cache Read(string path)
        {
            try
            {
                if(!File.Exists(path)||new FileInfo(path).Length>MaxBody*2)return null;
                var c=JsonConvert.DeserializeObject<Cache>(File.ReadAllText(path));
                return Verify(c)!=null?c:null;
            }
            catch{return null;}
        }
        public static Cache ReadCache(string path)=>Read(path)??Read(path+".bak");
        public static Outcome FetchOnce(Cache local,Func<string,int,byte[]> fetch)
        {
            var previous=Verify(local);
            var m=ParseManifest(fetch("revision.json",MaxManifest));
            if(previous!=null)
            {
                if(m.revision<local.manifest.revision)throw new InvalidDataException("Révision serveur plus ancienne, cache conservé.");
                if(m.revision==local.manifest.revision)
                {
                    if(m.sha256!=local.manifest.sha256||m.size!=local.manifest.size||m.count!=local.manifest.count||m.allKnownValidated!=local.manifest.allKnownValidated)
                        throw new InvalidDataException("Révision identique avec contenu différent.");
                    return new Outcome{cache=local,snapshot=previous,message="Catalogue à jour"};
                }
            }
            var body=fetch("catalogue-"+m.sha256+".json",MaxBody);
            if(body==null||body.Length!=m.size)throw new InvalidDataException("Taille du catalogue incorrecte.");
            var c=new Cache{manifest=m,body=Convert.ToBase64String(body)};
            var snapshot=Verify(c);
            if(snapshot==null)throw new InvalidDataException("Empreinte ou géométrie invalide.");
            return new Outcome{cache=c,snapshot=snapshot,changed=true,message="Catalogue actualisé"};
        }
        static byte[] Fetch(HttpClient client,string file,int max,CancellationToken cancel)
        {
            using(var request=new HttpRequestMessage(HttpMethod.Get,Root+file))
            {
                if(file=="revision.json")request.Headers.CacheControl=new System.Net.Http.Headers.CacheControlHeaderValue{NoCache=true};
                using(var response=client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel).GetAwaiter().GetResult())
                {
                    response.EnsureSuccessStatusCode();
                    if(response.Content.Headers.ContentLength>max)throw new InvalidDataException("Réponse trop volumineuse.");
                    using(var input=response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                    using(var output=new MemoryStream())
                    {
                        byte[] buffer=new byte[8192];int n;
                        while((n=input.ReadAsync(buffer,0,buffer.Length,cancel).GetAwaiter().GetResult())>0)
                        {
                            if(output.Length+n>max)throw new InvalidDataException("Réponse trop volumineuse.");
                            output.Write(buffer,0,n);
                        }
                        return output.ToArray();
                    }
                }
            }
        }
        public static void Start(Func<bool> mayApply)
        {
            if(Interlocked.Exchange(ref started,1)!=0)return;
            // Load last verified snapshot before any wall starts. Keep old local file untouched.
            active=ReadCache(PathName);downloaded=active;
            if(active!=null)PitCatalog.Replace(Verify(active));
            else if(File.Exists(PathName)||File.Exists(PathName+".bak"))PitCatalog.Replace(new PitCatalog.Snapshot{Format=1,Circuits=new PitCatalog.Geometry[0]});
            status=active==null?"Vérification du catalogue…":"Cache local · vérification…";
            ThreadPool.QueueUserWorkItem(_=>{
                try
                {
                    using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                    using(var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(10)})
                    {
                        var r=FetchOnce(active,(file,max)=>Fetch(client,file,max,timeout.Token));
                        if(r.changed)
                        {
                            var error=SafeFile.Save(PathName,r.cache);
                            if(error!=null)throw new IOException("Cache non sauvegardé.");
                            downloaded=r.cache;
                            // If LMU is already open, don't change the active geometry in the middle of a session.
                            if(mayApply()&&PitCatalog.Replace(r.snapshot))active=r.cache;
                            else {status="Nouvelle révision en cache · active au prochain démarrage de SimHub";return;}
                        }
                        status=r.message;
                    }
                }
                catch{status=active!=null?"Site indisponible ou catalogue refusé · cache conservé":"Catalogue non vérifié · données locales conservées";}
            });
        }
    }
}
