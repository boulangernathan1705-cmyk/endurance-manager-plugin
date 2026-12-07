using System;
using System.Collections.Generic;
using System.Linq;

namespace EnduranceManager.Commands;

// Pure command rules, shared with the replay tests. No keyboard, SimHub or LMU calls here.
public static class ComboRules
{
    public static string SeatRole(CommandFunction seat, Func<string,int> buttonFor, IDictionary<string,string> reused)
    {
        if(seat==null)return null;
        if(buttonFor(seat.Role)>0)return seat.Role;
        if(reused!=null&&reused.TryGetValue(seat.Role,out string own)&&!string.IsNullOrEmpty(own)&&buttonFor(own)>0)return own;
        return null;
    }
    // Diagnostic only: a successful SendInput/TriggerRole is not proof of movement in LMU.
    public static string AttemptSummary(CommandFunction f,string route,int injected,int pulses,bool releaseOk,long elapsedMs)
    {
        return "Combinaison "+f.Modifiers+" + "+(Catalog.Find(f.SeatId)?.Label??f.SeatId)
            +" ; sortie "+(route??"non atteinte")
            +" ; modificateurs envoyés "+injected+" ; impulsions "+pulses
            +" ; relâchement "+(injected==0?"sans objet":releaseOk?"accepté par Windows":"non confirmé")
            +" ; "+elapsedMs+" ms";
    }
    public static IEnumerable<CommandFunction> WithSeats(IEnumerable<CommandFunction> selected)
    {
        var list=selected.ToList();
        return list.Concat(list.Where(f=>f.Kind==FunctionKind.Combo).Select(f=>Catalog.Find(f.SeatId)).Where(f=>f!=null)).GroupBy(f=>f.Id,StringComparer.Ordinal).Select(g=>g.First());
    }
    public sealed class Press
    {
        public readonly CommandFunction Function;
        public readonly int Wait;
        public readonly long At;
        public volatile bool Held;
        public Press(CommandFunction f,int wait,long at,bool momentary=false){Function=f;Wait=wait;At=at;Held=wait==0&&!momentary;}
    }
    // Access only under the worker's gate. Release is associated with its own role, not the current shortcut.
    public sealed class Queue
    {
        readonly System.Collections.Generic.Queue<Press> pending=new System.Collections.Generic.Queue<Press>();
        readonly HashSet<string> down=new HashSet<string>(StringComparer.Ordinal);
        public Press Active {get;private set;}
        public bool Pending=>pending.Count!=0;
        public string Add(CommandFunction f,int wait,long at,bool momentary=false)
        {
            if(wait>0&&(Active!=null||Pending))return "Un raccourci est déjà en cours.";
            if(wait==0&&!momentary&&down.Contains(f.Role))return "déjà appuyé";
            if(pending.Count>=8)return "File de raccourcis pleine, appui non envoyé.";
            if(wait==0&&!momentary)down.Add(f.Role);
            pending.Enqueue(new Press(f,wait,at,momentary));return null;
        }
        public Press Next(){Active=pending.Count>0?pending.Dequeue():null;return Active;}
        public void Release(string role)
        {
            down.Remove(role);
            if(Active?.Function.Role==role)Active.Held=false;
            foreach(var p in pending)if(p.Function.Role==role)p.Held=false;
        }
        public void Clear(){if(Active!=null)Active.Held=false;foreach(var p in pending)p.Held=false;pending.Clear();down.Clear();}
    }
}
