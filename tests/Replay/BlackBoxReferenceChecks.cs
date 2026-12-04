using System;
using System.Linq;
using Newtonsoft.Json.Linq;
namespace EnduranceManager.SimHub.Replay
{
    static class BlackBoxReferenceChecks
    {
        public static bool Run()
        {
            bool ok=true;
            void Is(bool value,string label){ if(!value){ok=false;Console.WriteLine("ÉCHEC Black Box : "+label);} }
            Sample Car(string cls,int motor) => new Sample { Class=cls, MotorState=motor, TCMax=10,TCCutMax=10,TCSlipMax=10,
                AntiSwayFrontMax=15,AntiSwayRearMax=15,RearBrakeBias=.475,MigrationMax=5,ABSMax=10,MotorMapMax=motor>0?10:1,MotorMap=1 };
            string Keys(string cls,int motor) => string.Join(",",BlackBoxPages.Settings(Car(cls,motor),null).Select(x=>x.Key));
            const string hyper="TC,TC2,TCSlip,FrontARB,RearARB,Bias,Migration,MotorMap";
            Is(Keys("LMH",2)==hyper+",Regen","LMH");
            Is(Keys("LMDh",3)==hyper+",Regen","LMDh");
            Is(Keys("Hypercar",0)==hyper,"HY non hybride");
            Is(Keys("LMP2 WEC",0)=="TC,TC2,Bias,MotorMap","LMP2 WEC");
            Is(Keys("ELMS LMP2",0)=="TC,TC2,Bias,MotorMap","LMP2 ELMS");
            Is(Keys("LMP3",0)=="TC,TC2,Bias","LMP3");
            Is(Keys("GTE",0)=="TC,TC2,TCSlip,Bias,MotorMap","GTE");
            Is(Keys("LMGT3",0)=="TC,TC2,TCSlip,Bias,ABS,MotorMap","GT3");
            JObject Row(string name,params string[] choices)=>new JObject { ["name"]=name,["currentSetting"]=0,
                ["settings"]=new JArray(choices.Select(x=>new JObject { ["text"]=x })) };
            var raw=new JArray(Row("DAMAGE:","No","All"),Row("DRIVER:","Solo","INVALID"),
                Row("VIRTUAL ENERGY:","99%","100%"),Row("STOP/GO:","No","Yes"));
            string initial=raw.ToString();
            var intact=new Sample { Dents=new int[8],OutstandingPenalties=0 };
            var damaged=intact; damaged.Damage=1;
            var penalized=intact; penalized.OutstandingPenalties=1;
            var parsed=PitMenu.Parse(raw);
            string Visible(Sample? car,bool? suspension=null)=>string.Join(",",BlackBox.VisibleMenu(parsed,car,suspension).Select(i=>i.Name));
            Is(Visible(intact)=="VIRTUAL ENERGY","intact solo sans pénalité");
            Is(Visible(damaged)=="DAMAGE,VIRTUAL ENERGY","dommages");
            Is(Visible(intact,true)=="DAMAGE,VIRTUAL ENERGY","suspension");
            Is(Visible(penalized)=="VIRTUAL ENERGY,STOP/GO","pénalité");
            Is(Visible(null).Contains("DAMAGE")&&Visible(null).Contains("STOP/GO"),"données inconnues : prudence");
            var swap=(JArray)raw.DeepClone(); swap[1]["settings"]=new JArray(new JObject { ["text"]="Pilote A" },new JObject { ["text"]="Pilote B" });
            Is(BlackBox.VisibleMenu(PitMenu.Parse(swap),intact,null).Any(i=>i.Name=="DRIVER"),"swap");
            Sample? now=damaged;
            var box=new BlackBox(()=>raw,null,()=>now);
            box.Update(PitMenu.Parse(raw));
            box.Move(1); Is(box.Chosen=="VIRTUAL ENERGY","sélection");
            now=intact;box.Update(PitMenu.Parse(raw));Is(box.Chosen=="VIRTUAL ENERGY"&&box.Top==0,"réparation : choix stable");
            now=penalized;box.Update(PitMenu.Parse(raw));box.Move(1);Is(box.Chosen=="STOP/GO","pénalité sélectionnable");
            now=intact;box.Update(PitMenu.Parse(raw));Is(box.Chosen=="VIRTUAL ENERGY","pénalité purgée : choix valide");
            Is(raw.ToString()==initial&&raw.Count==4,"projection sans modification du payload");
            Is(BlackBox.Step(raw,"VIRTUAL ENERGY",1)&&(int)raw[2]["currentSetting"]==1&&raw.Count==4,"commande conserve toutes les lignes");
            Console.WriteLine(ok?"OK références Black Box et menu conditionnel":"ÉCHEC références Black Box");return ok;
        }
    }
}
