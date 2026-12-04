using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Newtonsoft.Json.Linq;
using EnduranceManager.SimHub;

namespace EnduranceManager.SimHub.Replay
{
    static class GuidedBenchmarkChecks
    {
        public static bool Run()
        {
            string folder=Path.Combine(Path.GetTempPath(),"em-guided-"+Guid.NewGuid().ToString("N"));
            long now=0;
            var g=new GuidedBenchmark(folder,()=>now,1,false);
            bool ok=true;
            try
            {
                ok &= GuidedBenchmark.Scenarios.Length==8 && GuidedBenchmark.Scenarios.First().seconds==120;
                ok &= !g.Start("?",null,out _);
                ok &= g.Start("A",()=>"Diagnostic de test",out _) && !Perf.On;
                ok &= !g.Start("B",null,out _) && !g.Manual(Perf.Reset);
                now=9;g.Advance();ok &= !Perf.On;
                now=10;g.Advance();ok &= Perf.On;
                now=130;g.Advance();ok &= !Perf.On;
                var state=JObject.FromObject(g.State());
                ok &= (string)state["phase"]=="done";
                string id=(string)state["latest"]["id"];
                string path=g.FileFor(id);
                using(var fs=File.OpenRead(path))using(var zip=new ZipArchive(fs,ZipArchiveMode.Read))
                    ok &= zip.Entries.Count==4 && zip.GetEntry("test.json")!=null && zip.GetEntry("diagnostic.txt")!=null && zip.Entries.Any(e=>e.Name.EndsWith(".csv")) && zip.Entries.Any(e=>e.Name.StartsWith("mesure-plugin")&&e.Name.EndsWith(".json"));
                ok &= g.Start("B",null,out _) && g.Finish(out _) && !Perf.On;
                ok &= Directory.GetFiles(folder,"test-*.zip").Length==1;
                Console.WriteLine((ok?"OK":"ECHEC")+" tests guidés : préparation, timer, exclusion, ZIP, annulation");
                return ok;
            }
            catch(Exception e){Console.WriteLine("ECHEC tests guidés : "+e);return false;}
            finally{g.Shutdown();Perf.Reset();try{Directory.Delete(folder,true);}catch{}}
        }
    }
}
