using System;
using System.Collections.Generic;
using System.Linq;
using EnduranceManager.Commands;
namespace EnduranceManager.SimHub.Replay
{
    static class MirrorComboChecks
    {
        public static bool Run()
        {
            var mirrors=Catalog.All.Where(f=>f.Kind==FunctionKind.Combo).ToArray();
            var left=Catalog.Find("Mirror.Left.Up");var right=Catalog.Find("Mirror.Right.Up");
            var seat=Catalog.Find(left.SeatId);
            var routes=new Dictionary<string,int>{{"pilot",8}};
            var reused=new Dictionary<string,string>{{seat.Role,"pilot"}};
            int Button(string role)=>routes.TryGetValue(role,out int n)?n:0;
            bool ok=mirrors.Length==24&&mirrors.All(m=>Catalog.Find(m.SeatId)?.Kind==FunctionKind.LmuKey)
              &&ComboRules.WithSeats(new[]{left,right}).Count()==3&&ComboRules.WithSeats(mirrors).Count()==28
              &&ComboRules.SeatRole(seat,Button,reused)=="pilot";
            routes[seat.Role]=7;ok &= ComboRules.SeatRole(seat,Button,reused)==seat.Role;
            routes.Clear();ok &= ComboRules.SeatRole(seat,Button,reused)==null;
            // The catalogue is a description of the current routing, not a proof of mirror movement.
            string trace=ComboRules.AttemptSummary(left,"EM - Poste - Siège haut (Bridge)",1,2,true,420);
            ok &= trace.Contains("Ctrl + Siège haut")&&trace.Contains("(Bridge)")&&trace.Contains("impulsions 2")
                &&trace.Contains("accepté par Windows")&&trace.Contains("420 ms");
            string missing=ComboRules.AttemptSummary(right,null,0,0,true,0);
            ok &= missing.Contains("Alt + Siège haut")&&missing.Contains("sortie non atteinte")&&missing.Contains("sans objet");
            ok &= ComboRules.AttemptSummary(left,"pilot",1,1,false,120).Contains("non confirmé");
            var q=new ComboRules.Queue();
            ok &= q.Add(left,0,0)==null&&q.Add(left,0,0)=="déjà appuyé";
            var a=q.Next();ok &= a.Held&&q.Add(right,0,0)==null;
            q.Release(right.Role);ok &= a.Held;
            q.Release(left.Role);ok &= !a.Held;
            ok &= q.Next().Function==right&&!q.Active.Held;
            ok &= q.Add(left,10,0)!=null;
            q.Next();ok &= q.Add(left,10,0)==null;
            ok &= !q.Next().Held;
            q.Clear();q.Next();
            ok &= q.Add(left,0,0,true)==null&&q.Add(left,0,1,true)==null;
            ok &= !q.Next().Held&&!q.Next().Held;
            q.Clear();
            Console.WriteLine((ok?"OK":"ECHEC")+" rétros : 24 commandes, dépendances, réutilisation, appuis et relâchements");
            return ok;
        }
    }
}
