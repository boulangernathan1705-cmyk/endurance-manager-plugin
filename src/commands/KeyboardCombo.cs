using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace EnduranceManager.Commands;

internal sealed class KeyboardCombo
{
	private struct MOUSEINPUT
	{
		public int dx;

		public int dy;

		public uint mouseData;

		public uint dwFlags;

		public uint time;

		public IntPtr dwExtraInfo;
	}

	private struct KEYBDINPUT
	{
		public ushort wVk;

		public ushort wScan;

		public uint dwFlags;

		public uint time;

		public IntPtr dwExtraInfo;
	}

	[StructLayout(LayoutKind.Explicit)]
	private struct InputUnion
	{
		[FieldOffset(0)]
		public MOUSEINPUT mi;

		[FieldOffset(0)]
		public KEYBDINPUT ki;
	}

	private struct INPUT
	{
		public uint type;

		public InputUnion u;
	}

	private const uint ScanCode = 8u;

	private const uint KeyUp = 2u;

	private readonly MapperOutput output;

	private readonly Settings settings;
	private readonly object gate = new object();
	private readonly ComboRules.Queue queue = new ComboRules.Queue();
	private bool worker;
	private volatile bool disposed;
	public volatile string Status = "";

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint SendInput(uint n, INPUT[] inputs, int size);

	[DllImport("user32.dll")]
	private static extern IntPtr GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int key);

	public KeyboardCombo(MapperOutput output, Settings settings)
	{
		this.output = output;
		this.settings = settings;
	}

	public static ushort[] Scancodes(string modifiers)
	{
		return (from m in modifiers.Split('+')
			select (ushort)(m.Trim() switch
			{
				"Ctrl" => 29, 
				"Shift" => 42, 
				"Alt" => 56, 
				"CtrlD" => 285, 
				"AltGr" => 312, 
				_ => throw new ArgumentException("Touche inconnue : " + m), 
			})).ToArray();
	}

	public static string Help(CommandFunction f)
	{
		CommandFunction seatFunction = Catalog.Find(f.SeatId);
		return "Secours : tenir " + f.Modifiers.Replace("+", " + ") + " au clavier et appuyer « " + ((seatFunction == null) ? f.SeatId : seatFunction.Label) + " »";
	}

	private static bool LmuInFront()
	{
		GetWindowThreadProcessId(GetForegroundWindow(), out var p);
		try
		{
			using Process process = Process.GetProcessById((int)p);
			return string.Equals(process.ProcessName, "Le Mans Ultimate", StringComparison.OrdinalIgnoreCase);
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static uint Send(ushort scan, bool up)
	{
		INPUT[] array = new INPUT[1];
		array[0].type = 1u;
		array[0].u.ki.wScan = (ushort)(scan & 0xFFu);
		array[0].u.ki.dwFlags = 8u | (up ? 2u : 0u) | (((scan & 0x100u) != 0) ? 1u : 0u);
		return SendInput(1u, array, Marshal.SizeOf(typeof(INPUT)));
	}

	public void Release(string role) { lock(gate)queue.Release(role); }

    public void Stop()
    {
        disposed=true;
        lock(gate)queue.Clear();
        // Never block the SimHub dispatcher while the worker may be waiting for it.
    }

    public bool Run(CommandFunction f,int waitSeconds=0,bool momentary=false)
    {
        if(disposed||Catalog.Find(f.SeatId)==null)return false;
        if(waitSeconds==0&&!LmuInFront()){Status=f.Label+" : LMU doit être au premier plan. Rien envoyé.";return false;}
        lock(gate)
        {
            if(disposed)return false;
            string error=queue.Add(f,waitSeconds,Stopwatch.GetTimestamp(),momentary);
            if(error=="déjà appuyé"){Status=f.Label+" : appui déjà actif ; en attente du relâchement.";return true;}
            if(error!=null){Status=f.Label+" : "+error;return false;}
            Status=f.Label+(waitSeconds>0?" : retourne dans LMU, 10 s maximum.":" : appui reçu.");
            if(!worker){worker=true;Task.Run(Drain);}
            return true;
        }
    }

    void Drain()
    {
        for(;;)
        {
            ComboRules.Press press;
            lock(gate){press=queue.Next();if(press==null||disposed){worker=false;return;}}
            try{Execute(press);}catch(Exception e){Status=press.Function.Label+" : "+e.Message;}
        }
    }

    bool Pending {get{lock(gate)return queue.Pending;}}
    bool CanSend=>!disposed&&LmuInFront();
    bool Wait(int milliseconds)
    {
        var sw=Stopwatch.StartNew();
        while(sw.ElapsedMilliseconds<milliseconds){if(!CanSend)return false;Thread.Sleep(10);}
        return CanSend;
    }

    string Resolve(CommandFunction seat)=>output.Usable?ComboRules.SeatRole(seat,output.ButtonFor,settings.Reused):null;
    bool Pulse(CommandFunction seat,int ms,Action<string> observe)
    {
        if(!CanSend)return false;
        return Application.Current.Dispatcher.Invoke(()=>{
            if(!CanSend)return false;
            string role=Resolve(seat);
            observe(role==null?null:role+" ("+(output.Bridge?"Bridge":"vJoy")+")");
            return role!=null&&output.Trigger(role,ms);
        });
    }

    void Execute(ComboRules.Press press)
    {
        var f=press.Function;
        var seat=Catalog.Find(f.SeatId);
        var injected=new List<ushort>(3);
        int pulses=0;
        string route=null;
        string failure=null;
        var elapsed=Stopwatch.StartNew();
        try
        {
            if(press.Wait==0&&(Stopwatch.GetTimestamp()-press.At)/(double)Stopwatch.Frequency>2)
            {failure="appui trop ancien, non envoyé.";return;}
            if(press.Wait>0)
            {
                var sw=Stopwatch.StartNew();
                while(!CanSend&&!disposed&&sw.Elapsed.TotalSeconds<press.Wait)Thread.Sleep(50);
                if(!Wait(500)){failure="LMU n'est pas resté au premier plan, rien envoyé.";return;}
            }
            if(!CanSend){failure="LMU n'est plus au premier plan, rien envoyé.";return;}
            if(Application.Current.Dispatcher.Invoke(()=>Resolve(seat))==null)
            {failure="liaison « "+seat.Label+" » manquante. Prépare LMU.";return;}
            // Do not steal or release a modifier the pilot is holding. Refuse ambiguous combinations.
            if(new[]{0x10,0x11,0x12}.Any(vk=>(GetAsyncKeyState(vk)&0x8000)!=0))
            {failure="relâche Ctrl, Alt et Shift au clavier puis réessaie.";return;}
            foreach(ushort scan in Scancodes(f.Modifiers))
            {
                if(!CanSend){failure="focus LMU perdu.";return;}
                if(Send(scan,false)!=1){failure="Windows a refusé une touche clavier ; aucune impulsion envoyée.";return;}
                injected.Add(scan);
            }
            // Give LMU a full frame or more to observe modifiers before moving the seat.
            if(!Wait(60)){failure="focus LMU perdu.";return;}
            var swHold=Stopwatch.StartNew();
            if(!Pulse(seat,120,r=>route=r)){failure="sortie manette non confirmée (liaison ou focus).";return;}
            pulses++;
            if(!Wait(140)){failure="focus LMU perdu ; répétition arrêtée.";return;}
            while(press.Held&&!Pending&&swHold.ElapsedMilliseconds<400)
            {if(!Wait(10)){failure="focus LMU perdu ; répétition arrêtée.";return;}}
            while(press.Held&&!Pending&&swHold.ElapsedMilliseconds<8000)
            {
                if(!Pulse(seat,120,r=>route=r)){failure="sortie manette non confirmée ; répétition arrêtée.";return;}
                pulses++;
                if(!Wait(150)){failure="focus LMU perdu ; répétition arrêtée.";return;}
            }
        }
        finally
        {
            bool releaseOk=true;
            foreach(ushort scan in injected.AsEnumerable().Reverse())
            {
                if(Send(scan,true)!=1&&Send(scan,true)!=1)releaseOk=false;
            }
            Status=f.Label+" : "+(failure??(pulses+" impulsion(s) envoyée(s) ; effet à vérifier dans LMU."))+
                (!releaseOk?" Relâche les touches Ctrl/Alt/Shift : Windows n’a pas confirmé le relâchement.":"")+
                " | "+ComboRules.AttemptSummary(f,route,injected.Count,pulses,releaseOk,elapsed.ElapsedMilliseconds);
        }
    }
}
