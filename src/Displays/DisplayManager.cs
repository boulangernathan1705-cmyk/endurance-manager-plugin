// Native cockpit windows; SimHub owns USB devices. This backend only addresses Windows monitors.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;

namespace EnduranceManager.SimHub
{
    public sealed class DisplayAssignment
    {
        public string Tool { get; set; }
        public string Monitor { get; set; }
        public bool Auto { get; set; }
        public string Corner { get; set; } = "topRight";
    }

    public sealed class DisplayManager
    {
        public static readonly string[] Tools = { "wall", "rotary", "rotary1", "rotary2", "rotary3", "rotary4" };
        static readonly string[] Corners = { "topLeft", "topRight", "bottomLeft", "bottomRight" };
        readonly EnduranceManagerPlugin plugin;
        readonly Dispatcher dispatcher;
        readonly DispatcherTimer timer;
        readonly Dictionary<string, NativeWindow> windows = new Dictionary<string, NativeWindow>();
        readonly HashSet<string> wanted = new HashSet<string>();
        readonly Dictionary<string, string> errors = new Dictionary<string, string>();
        readonly List<NativeWindow> identifiers = new List<NativeWindow>();
        DispatcherTimer identifyTimer;
        Screen[] screens = new Screen[0];
        DateTime nextScreens;
        bool stopped;

        public DisplayManager(EnduranceManagerPlugin plugin, Dispatcher dispatcher)
        {
            this.plugin = plugin;
            this.dispatcher = dispatcher;
            timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick += (s,e) => Refresh();
        }

        public static DisplayAssignment[] Validate(DisplayAssignment[] input)
        {
            input = input ?? new DisplayAssignment[0];
            if (input.Length > Tools.Length) throw new ArgumentException("Trop d'affichages.");
            var result = new List<DisplayAssignment>();
            foreach (var a in input)
            {
                if (a == null || !Tools.Contains(a.Tool) || result.Any(x => x.Tool == a.Tool))
                    throw new ArgumentException("Affichage invalide ou en double.");
                if (a.Monitor == null || a.Monitor.Length > 128 || a.Monitor.Any(char.IsControl))
                    throw new ArgumentException("Écran invalide.");
                if (!Corners.Contains(a.Corner)) throw new ArgumentException("Position invalide.");
                result.Add(new DisplayAssignment { Tool=a.Tool, Monitor=a.Monitor, Auto=a.Auto && a.Monitor.Length > 0, Corner=a.Corner });
            }
            if (result.Any(x => x.Tool == "rotary" && x.Monitor.Length > 0) &&
                result.Any(x => x.Tool.StartsWith("rotary") && x.Tool != "rotary" && x.Monitor.Length > 0))
                throw new ArgumentException("Choisis les rotaries regroupés ou séparés, pas les deux.");
            return result.ToArray();
        }

        DisplayAssignment[] Config => plugin.Settings.Displays ?? new DisplayAssignment[0];
        bool Enabled(string tool)
        {
            if (tool == "wall") return plugin.Settings.Wall && plugin.WallServer?.Running == true;
            int n = plugin.Settings.Rotaries?.Length ?? 0;
            return tool == "rotary" ? n > 0 : tool.StartsWith("rotary") && int.TryParse(tool.Substring(6), out int slot) && slot >= 1 && slot <= n;
        }

        void Scan()
        {
            screens = Screen.AllScreens.OrderBy(s => s.DeviceName, StringComparer.OrdinalIgnoreCase).ToArray();
            nextScreens = DateTime.UtcNow.AddSeconds(2);
        }

        public object State()
        {
            return dispatcher.Invoke(() =>
            {
                if (DateTime.UtcNow >= nextScreens) Scan();
                return new {
                    config=Config,
                    monitors=screens.Select((s,i)=>new { id=s.DeviceName, number=i+1, primary=s.Primary, width=s.Bounds.Width,height=s.Bounds.Height,x=s.Bounds.X,y=s.Bounds.Y }).ToArray(),
                    tools=Tools.Select(tool=>new { id=tool, available=Enabled(tool), running=windows.ContainsKey(tool) && windows[tool].IsVisible,
                        wanted=wanted.Contains(tool), error=errors.TryGetValue(tool,out var error)?error:null }).ToArray()
                };
            });
        }

        public void AutoStart() => dispatcher.BeginInvoke(new Action(() => {
            if (stopped) return;
            foreach (var a in Config.Where(a=>a.Auto && !string.IsNullOrEmpty(a.Monitor) && Enabled(a.Tool))) wanted.Add(a.Tool);
            Refresh();
        }), DispatcherPriority.Background);

        public void Configure(DisplayAssignment[] next)
        {
            dispatcher.Invoke(() => {
                plugin.SaveDisplays(Validate(next));
                foreach (var key in wanted.ToArray()) {
                    if (!Config.Any(x=>x.Tool==key && !string.IsNullOrEmpty(x.Monitor))) wanted.Remove(key);
                    CloseWindow(key);
                }
                errors.Clear();
                Refresh();
            });
        }

        public void Launch(string tool)
        {
            dispatcher.Invoke(() => {
                if (stopped) return;
                if (tool != "all" && !Tools.Contains(tool)) throw new ArgumentException("Affichage inconnu.");
                var list=Config.Where(a=>(tool=="all" || a.Tool==tool) && !string.IsNullOrEmpty(a.Monitor) && Enabled(a.Tool)).ToArray();
                if (list.Length==0) throw new InvalidOperationException("Aucun affichage actif avec un écran sélectionné.");
                foreach (var a in list) { errors.Remove(a.Tool); wanted.Add(a.Tool); }
                Refresh();
            });
        }

        public void Close(string tool)
        {
            dispatcher.Invoke(() => {
                foreach (var key in wanted.Concat(windows.Keys).Distinct().Where(k=>tool=="all" || k==tool).ToArray()) {
                    wanted.Remove(key); CloseWindow(key); errors.Remove(key);
                }
                Refresh();
            });
        }

        public void Identify()
        {
            dispatcher.Invoke(() => {
                ClearIds();
                Scan();
                for (int i=0;i<screens.Length;i++) {
                    var s=screens[i];
                    var w=new NativeWindow("Endurance Manager · écran", new TextBlock { Text=(i+1).ToString(), FontSize=64, FontWeight=FontWeights.Bold, Foreground=Brushes.White, HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center });
                    identifiers.Add(w); w.ShowAt(s, "topLeft", false, 1, true);
                }
                identifyTimer=new DispatcherTimer(DispatcherPriority.Background,dispatcher) { Interval=TimeSpan.FromSeconds(3) };
                identifyTimer.Tick+=(o,e)=>ClearIds(); identifyTimer.Start();
            });
        }

        void ClearIds()
        {
            identifyTimer?.Stop(); identifyTimer=null;
            foreach (var w in identifiers) w.Close();
            identifiers.Clear();
        }

        void CloseWindow(string key)
        {
            if (!windows.TryGetValue(key,out var w)) return;
            windows.Remove(key);
            w.Close();
        }

        void Failed(string key, string reason)
        {
            wanted.Remove(key);
            errors[key]=reason;
            CloseWindow(key);
        }

        void Refresh()
        {
            if (stopped) return;
            try {
                if (wanted.Count>0 && DateTime.UtcNow>=nextScreens) Scan();
                foreach (var key in wanted.ToArray()) {
                    var a=Config.FirstOrDefault(x=>x.Tool==key);
                    if (a==null || !Enabled(key)) { wanted.Remove(key); CloseWindow(key); continue; }
                    var screen=screens.FirstOrDefault(s=>s.DeviceName==a.Monitor);
                    if (screen==null) { CloseWindow(key); errors[key]="Écran absent · en attente"; continue; }
                    errors.Remove(key);
                    try {
                        if (key=="wall") {
                            if (!windows.TryGetValue(key,out var w)) {
                                var view=WebScreen.Make(plugin.WallServer.LocalUrl, ()=>dispatcher.BeginInvoke(new Action(()=>Failed(key,"WebView2 indisponible · utilise l’ancien mur"))));
                                if (view==null) { Failed(key,"WebView2 indisponible · utilise l’ancien mur"); continue; }
                                w=new NativeWindow("Endurance Manager · Mur",view);
                                windows[key]=w;
                            }
                            w.ShowAt(screen,a.Corner,true,1);
                        } else {
                            var now=DateTimeOffset.UtcNow;
                            var rows=Enumerable.Range(1,4).Where(i=>key=="rotary" || key=="rotary"+i)
                                .Select(i=>plugin.Rotary.View(i,now)).Where(v=>v?.WindowVisible==true).ToArray();
                            if (rows.Length==0) { if(windows.TryGetValue(key,out var hidden) && hidden.IsVisible) hidden.Hide(); continue; }
                            if (!windows.TryGetValue(key,out var w)) {
                                w=new NativeWindow("Endurance Manager · Rotary",new StackPanel());
                                windows[key]=w;
                            }
                            w.SetRows(rows);
                            w.ShowAt(screen,a.Corner,false,rows.Length);
                        }
                    } catch(Exception e) { Report.Error("Affichage "+key,e); Failed(key,e.Message); }
                }
            } catch(Exception e) { Report.Error("Gestionnaire d'écrans",e); }
            if(wanted.Count>0 && !timer.IsEnabled)timer.Start();
            else if(wanted.Count==0)timer.Stop();
        }

        public void Stop()
        {
            dispatcher.Invoke(() => {
                stopped=true; timer.Stop(); ClearIds(); wanted.Clear();
                foreach (var key in windows.Keys.ToArray()) CloseWindow(key);
            });
        }

        sealed class NativeWindow : Window
        {
            readonly FrameworkElement element;
            string lastRows, lastPlacement;
            public NativeWindow(string title, FrameworkElement content)
            {
                Title=title; element=content; Content=content;
                WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
                WindowStartupLocation=WindowStartupLocation.Manual;
                ShowInTaskbar=false; ShowActivated=false; Focusable=false;
                Background=new SolidColorBrush(Color.FromRgb(11,17,21)); Topmost=true;
                Width=320; Height=100;
                SourceInitialized+=(s,e)=> {
                    var h=new WindowInteropHelper(this).Handle;
                    SetWindowLong(h,-20,GetWindowLong(h,-20)|0x08000000|0x80|0x20);
                };
                Closed+=(s,e)=> { if(element is IDisposable disposable) disposable.Dispose(); };
            }
            public void SetRows(RotaryView[] rows)
            {
                var signature=string.Join("\n",rows.Select(v=>v.Name+"\t"+v.Label));
                if(signature==lastRows)return;
                lastRows=signature;
                var panel=(StackPanel)element; panel.Children.Clear();
                foreach(var v in rows) {
                    var card=new StackPanel { Margin=new Thickness(12,7,12,7) };
                    card.Children.Add(new TextBlock { Text=v.Name.ToUpperInvariant(),FontSize=11,Foreground=Brushes.LightGray,TextTrimming=TextTrimming.CharacterEllipsis });
                    card.Children.Add(new TextBlock { Text=v.Label,FontSize=22,FontWeight=FontWeights.Bold,Foreground=Brushes.White,TextTrimming=TextTrimming.CharacterEllipsis });
                    panel.Children.Add(new Border { BorderBrush=Theme.Accent,BorderThickness=new Thickness(3,0,0,0),Margin=new Thickness(0,2,0,2),Child=card });
                }
            }
            public void ShowAt(Screen s,string corner,bool full,int rows,bool identify=false)
            {
                var b=s.Bounds;
                int w=full?b.Width:Math.Min(b.Width,identify?120:Math.Max(260,b.Width/4));
                int h=full?b.Height:Math.Min(b.Height,identify?110:Math.Max(82,rows*80));
                int x=full?b.X:corner.EndsWith("Right")?b.Right-w-12:b.X+12;
                int y=full?b.Y:corner.StartsWith("bottom")?b.Bottom-h-12:b.Y+12;
                var place=x+":"+y+":"+w+":"+h;
                bool wasVisible=IsVisible;
                if(!wasVisible)Show();
                if(!wasVisible || place!=lastPlacement) {
                    if(!SetWindowPos(new WindowInteropHelper(this).Handle,new IntPtr(-1),x,y,w,h,0x0010|0x0040))
                        throw new InvalidOperationException("Impossible de placer la fenêtre sur cet écran.");
                    lastPlacement=place;
                }
            }
            [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
            [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int value);
            [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int cx,int cy,uint flags);
        }
    }
}
