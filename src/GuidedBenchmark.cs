using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;

namespace EnduranceManager.SimHub
{
    // One guided measure at a time; monotonic timer independent of the browser.
    public sealed class GuidedBenchmark
    {
        public sealed class Scenario
        {
            public string id, name, game, instructions;
            public int seconds;
        }
        public sealed class Result
        {
            public string id, scenario, name, version, commit, date;
            public int seconds, target;
            public bool early;
        }
        public static readonly Scenario[] Scenarios={
            new Scenario{id="A",name="Mes affichages",seconds=120,game="LMU fermé",instructions="Ferme LMU. Après le lancement, ouvre Mes affichages et n’y touche plus."},
            new Scenario{id="B",name="Navigation",seconds=120,game="LMU fermé",instructions="Ferme LMU. Navigue normalement entre Affichages, Commandes, Mon équipe et Paramètres."},
            new Scenario{id="C",name="Télémétrie en piste",seconds=300,game="LMU en piste",instructions="Roule avec SimHub réduit et le mur pilote fermé. Garde les mêmes modules pour C et D."},
            new Scenario{id="D",name="Mur des stands",seconds=300,game="LMU en piste",instructions="Même voiture, circuit, IA et modules que C. Ouvre le mur pilote sur ton écran secondaire, réduis SimHub et roule."},
            new Scenario{id="E",name="Collecte des stands",seconds=300,game="LMU en piste",instructions="Choisis un circuit non validé, active la collecte et roule avec des IA."},
            new Scenario{id="F",name="Cockpit complet",seconds=600,game="LMU en piste",instructions="Roule avec ton cockpit habituel : volant, rotaries, Stream Deck, dashs et affichages."},
            new Scenario{id="G",name="Stabilité endurance",seconds=3600,game="LMU en piste",instructions="Effectue un relais normal avec tes outils habituels."},
            new Scenario{id="H",name="Test libre",seconds=300,game="Libre",instructions="Reproduis le ralentissement ou le problème que tu rencontres."}
        };
        public static readonly GuidedBenchmark Shared=new GuidedBenchmark();
        readonly object gate=new object();
        readonly string folder;
        readonly Func<long> clock;
        readonly long frequency;
        readonly bool automatic;
        readonly ManualResetEventSlim saved=new ManualResetEventSlim(true);
        Timer timer;
        Scenario scenario;
        string phase="idle",error,exportMessage,diagnostic;
        long deadline,started;
        int elapsed;
        bool early,hasResult,loading,loaded,exporting;
        Result latest;
        Result[] history=Array.Empty<Result>();
        public GuidedBenchmark(string folder=null,Func<long> clock=null,long frequency=0,bool automatic=true)
        {
            this.folder=folder??Path.Combine(Perf.Folder,"Tests guidés");
            this.clock=clock??Stopwatch.GetTimestamp;
            this.frequency=frequency>0?frequency:Stopwatch.Frequency;
            this.automatic=automatic;
        }
        public string Folder=>folder;
        bool Busy=>phase=="preparing"||phase=="running"||phase=="saving"||(phase=="error"&&hasResult);
        public bool BlocksManual {get{lock(gate)return Busy;}}
        public object State(bool withHistory=false)
        {
            if(withHistory)RequestHistory();
            lock(gate)
            {
                int remaining=phase=="preparing"||phase=="running"?Math.Max(0,(int)Math.Ceiling((deadline-clock())/(double)frequency)):0;
                return new {phase,scenario=scenario?.id,name=scenario?.name,target=scenario?.seconds??0,remaining,
                    elapsed=phase=="running"?Math.Max(0,scenario.seconds-remaining):elapsed,error,latest,
                    manual=Perf.On&&!Busy,retry=phase=="error"&&hasResult,
                    scenarios=withHistory?Scenarios:null,history=withHistory?history:null,loading=withHistory&&loading,
                    exporting,exportMessage=withHistory?exportMessage:null};
            }
        }
        public bool Start(string id,Func<string> readDiagnostic,out string message)
        {
            lock(gate)
            {
                var next=Scenarios.FirstOrDefault(x=>x.id==id);
                if(next==null){message="Choisis un scénario de test.";return false;}
                if(Busy||Perf.On||exporting){message="Une mesure ou un export est déjà en cours.";return false;}
                try{diagnostic=readDiagnostic==null?null:Report.Clean(readDiagnostic());}catch{diagnostic="Diagnostic indisponible.";}
                scenario=next;phase="preparing";error=null;hasResult=false;early=false;elapsed=0;latest=null;
                deadline=clock()+10*frequency;
                if(automatic)timer=new Timer(_=>Advance(),null,250,250);
                message="Préparation : 10 secondes avant le début du test.";
                return true;
            }
        }
        public void Advance()
        {
            bool finish=false;
            lock(gate)
            {
                if(clock()<deadline)return;
                if(phase=="preparing")
                {
                    try{Perf.Start(scenario.id+"-"+scenario.name);started=clock();deadline=started+scenario.seconds*frequency;phase="running";}
                    catch{try{Perf.Reset();}catch{}phase="error";error="Impossible de lancer la mesure.";CancelTimer();}
                }
                else if(phase=="running"){BeginSave(false);finish=true;}
            }
            if(finish)Save();
        }
        void CancelTimer(){timer?.Dispose();timer=null;}
        void BeginSave(bool stoppedEarly)
        {
            elapsed=Math.Max(0,(int)Math.Round((clock()-started)/(double)frequency));
            early=stoppedEarly&&elapsed<scenario.seconds;phase="saving";hasResult=true;CancelTimer();saved.Reset();
        }
        public bool Finish(out string message)
        {
            lock(gate)
            {
                if(phase=="preparing"){CancelTimer();phase="idle";message="Préparation annulée.";return true;}
                if(phase!="running"){message="Aucun test en cours.";return false;}
                BeginSave(true);
            }
            ThreadPool.QueueUserWorkItem(_=>Save());
            message="Test terminé, sauvegarde automatique en cours.";return true;
        }
        public bool Retry(out string message)
        {
            lock(gate)
            {
                if(phase!="error"||!hasResult){message="Aucune sauvegarde à reprendre.";return false;}
                phase="saving";error=null;saved.Reset();
            }
            ThreadPool.QueueUserWorkItem(_=>Save());message="Nouvelle tentative de sauvegarde.";return true;
        }
        // The Perf engine's state may only be changed through this gate while guided.
        public bool Manual(Action action)
        {
            lock(gate){if(Busy)return false;action();return true;}
        }
        void Save()
        {
            string temp=null,partial=null;
            try
            {
                Perf.Stop();Directory.CreateDirectory(folder);
                var result=new Result{id="test-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+scenario.id+"-"+Guid.NewGuid().ToString("N").Substring(0,8),
                    scenario=scenario.id,name=scenario.name,version=Updater.Build,commit=Updater.Commit,date=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    seconds=elapsed,target=scenario.seconds,early=early};
                temp=Path.Combine(folder,".tmp-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);Perf.Export(temp);
                string dest=Path.Combine(folder,result.id+".zip");partial=dest+".tmp";
                using(var fs=File.Create(partial))using(var zip=new ZipArchive(fs,ZipArchiveMode.Create))
                {
                    foreach(var path in Directory.GetFiles(temp))using(var input=File.OpenRead(path))using(var entry=zip.CreateEntry(Path.GetFileName(path),CompressionLevel.Fastest).Open())input.CopyTo(entry);
                    Write(zip,"test.json",JsonConvert.SerializeObject(result,Formatting.Indented));
                    Write(zip,"diagnostic.txt",(diagnostic??"Diagnostic non disponible.")+Environment.NewLine+Environment.NewLine+Perf.SummaryText());
                }
                File.Move(partial,dest);
                lock(gate){latest=result;history=new[]{result}.Concat(history).OrderByDescending(x=>x.date).ToArray();phase="done";hasResult=false;error=null;}
            }
            catch(Exception e){lock(gate){phase="error";error="Sauvegarde impossible. Réessaie sans lancer un nouveau test.";}try{Report.Error("Export benchmark guidé",e);}catch{}}
            finally{try{if(temp!=null&&Directory.Exists(temp))Directory.Delete(temp,true);if(partial!=null&&File.Exists(partial))File.Delete(partial);}catch{}saved.Set();}
        }
        static void Write(ZipArchive zip,string name,string text)
        {using(var output=new StreamWriter(zip.CreateEntry(name,CompressionLevel.Fastest).Open()))output.Write(text??"");}
        void RequestHistory()
        {
            lock(gate){if(loaded||loading)return;loading=true;}
            ThreadPool.QueueUserWorkItem(_=>{
                var found=new List<Result>();
                try
                {
                    if(Directory.Exists(folder))foreach(var path in Directory.EnumerateFiles(folder,"test-*.zip"))
                    {
                        try{using(var input=File.OpenRead(path))using(var zip=new ZipArchive(input,ZipArchiveMode.Read))
                        using(var reader=new StreamReader(zip.GetEntry("test.json").Open()))
                        {var r=JsonConvert.DeserializeObject<Result>(reader.ReadToEnd());if(r!=null&&r.id==Path.GetFileNameWithoutExtension(path))found.Add(r);}}catch{}
                    }
                }catch{}
                lock(gate){history=history.Concat(found).GroupBy(x=>x.id).Select(g=>g.First()).OrderByDescending(x=>x.date).ToArray();loaded=true;loading=false;}
            });
        }
        public string FileFor(string id)
        {
            lock(gate)
            {
                if(string.IsNullOrEmpty(id)||Path.GetFileName(id)!=id||!history.Any(x=>x.id==id))return null;
                string path=Path.Combine(folder,id+".zip");return File.Exists(path)?path:null;
            }
        }
        public bool ExportAll(Action<string> open,out string message)
        {
            lock(gate){if(Busy||exporting){message="Un test ou un export est en cours.";return false;}exporting=true;exportMessage=null;}
            ThreadPool.QueueUserWorkItem(_=>{
                string partial=null;
                try
                {
                    Directory.CreateDirectory(folder);var paths=Directory.GetFiles(folder,"test-*.zip");
                    if(paths.Length==0){lock(gate)exportMessage="Aucun test sauvegardé.";return;}
                    string dest=Path.Combine(folder,"Tous-les-tests-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".zip");partial=dest+".tmp";
                    using(var fs=File.Create(partial))using(var zip=new ZipArchive(fs,ZipArchiveMode.Create))
                    foreach(var path in paths)using(var input=File.OpenRead(path))using(var entry=zip.CreateEntry(Path.GetFileName(path),CompressionLevel.NoCompression).Open())input.CopyTo(entry);
                    File.Move(partial,dest);lock(gate)exportMessage="Archive de "+paths.Length+" test(s) prête.";
                    try{open?.Invoke(dest);}catch{lock(gate)exportMessage+=" Ouvre le dossier des résultats.";}
                }catch{lock(gate)exportMessage="Impossible de créer l’archive. Les tests individuels sont conservés.";}
                finally{try{if(partial!=null&&File.Exists(partial))File.Delete(partial);}catch{}lock(gate)exporting=false;}
            });
            message="Préparation du ZIP des tests.";return true;
        }
        public void Shutdown()
        {
            bool finish=false;
            lock(gate)
            {
                if(phase=="preparing"){CancelTimer();phase="idle";}
                else if(phase=="running"){BeginSave(true);finish=true;}
                else if(phase=="error"&&hasResult){phase="saving";saved.Reset();finish=true;}
            }
            if(finish)Save();else saved.Wait(3000);
        }
    }
}
