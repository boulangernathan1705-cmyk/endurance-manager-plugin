using System;
using Newtonsoft.Json.Linq;
using System.Text;
namespace EnduranceManager.SimHub.Replay
{
    static class PitCaptureChecks
    {
        public static bool Run()
        {
            var b=new byte[LmuMemory.Size];
            void I(int p,int v)=>Buffer.BlockCopy(BitConverter.GetBytes(v),0,b,p,4);
            void D(int p,double v)=>Buffer.BlockCopy(BitConverter.GetBytes(v),0,b,p,8);
            I(LmuMemory.ScoringInfo+104,4);
            string[] names={"Hypercar","LMP2 ELMS","LMP3","LMGT3"};
            for(int i=0;i<4;i++)
            {
                int p=LmuMemory.VehScoring+i*LmuMemory.VehSize;
                I(p,42+i); D(p+104,100+i); D(p+264,20+i); D(p+272,4); D(p+280,80+i); D(p+288,10);
                var str=Encoding.UTF8.GetBytes(names[i]); Buffer.BlockCopy(str,0,b,p+200,str.Length);
                b[p+197]=(byte)(i==0?0:1); b[p+198]=(byte)(i==1?1:0); b[p+457]=(byte)i;
                b[p+507]=(byte)(i==3?1:0);
            }
            var cars=PitCapture.Cars(b);
            bool ok=cars.Length==4 && (string)cars[1][1]=="LMP2 ELMS" && (sbyte)cars[1][2]==1 && (bool)cars[1][9] && (byte)cars[1][10]==1
                && (bool)cars[3][11] && (double)cars[0][8]==36 && (double)cars[2][6]==4;
            var points=new JArray();
            for(int i=0;i<120;i++)points.Add(new JObject {["x"]=i,["y"]=3,["z"]=i*2,["type"]=i<100?"main":"unknown"} );
            var map=PitCapture.MapPoints(new JObject {["points"]=points}.ToString());
            ok &= map!=null && map.Count==120 && (string)map[119]["type"]=="unknown";
            I(LmuMemory.ScoringInfo+104,105);ok &= PitCapture.Cars(b).Length==0;
            I(LmuMemory.ScoringInfo+104,4);
            var counter=new PitCapture.PassageCounter();
            counter.Observe(PitCapture.Cars(b),1);
            int player=LmuMemory.VehScoring;
            D(player+264,22); b[player+198]=1;
            counter.Observe(PitCapture.Cars(b),1.2);
            ok &= counter.Entries==1 && counter.Exits==0;
            D(player+264,24); b[player+198]=0;
            counter.Observe(PitCapture.Cars(b),1.4);
            ok &= counter.Entries==1 && counter.Exits==1;
            D(player+264,5000); b[player+198]=1;
            counter.Observe(PitCapture.Cars(b),1.6);
            ok &= counter.Entries==1 && PitCapture.PassageCounter.Family("GTE")==3 && PitCapture.PassageCounter.Family("LMP2 WEC")==1;
            Console.WriteLine((ok?"OK":"ECHEC")+" · collecte stands : 4 catégories, IA, positions, état stands, carte tous types, bornes");
            return ok;
        }
    }
}
