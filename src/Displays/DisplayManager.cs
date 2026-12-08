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
    public sealed class DisplayManager
    {
        public static readonly string[] Tools = DisplayPlan.Tools;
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
        readonly TrackEntry trackEntry = new TrackEntry();

        public DisplayManager(EnduranceManagerPlugin plugin, Dispatcher dispatcher)
        {
            this.plugin = plugin;
            this.dispatcher = dispatcher;
            timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick += (s,e) => { long began=Perf.Begin(); try { Refresh(); } finally { Perf.End("Cockpit · fenêtres natives",began); } };
        }

        public static DisplayAssignment[] Validate(DisplayAssignment[] input) => DisplayPlan.Validate(input);

        DisplayAssignment[] Config => plugin.Settings.Displays ?? Array.Empty<DisplayAssignment>();
        DisplayAssignment[] lastAutoConfig,autoAssignments=Array.Empty<DisplayAssignment>();
        DisplayAssignment[] Automatic(){var config=Config;if(!ReferenceEquals(lastAutoConfig,config)){lastAutoConfig=config;autoAssignments=config.Where(a=>a.AutoTrack&&!string.IsNullOrEmpty(a.Monitor)).ToArray();}return autoAssignments;}
        bool Enabled(string tool)
        {
            if (tool == "wall") return plugin.Settings.Wall && plugin.WallServer?.Running == true;
            if (tool == "dash") return BuildEdition.Developer && plugin.WallServer?.Running == true;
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
                    tools=Tools.Where(tool=>tool!="dash" || BuildEdition.Developer).Select(tool=>new { id=tool, available=Enabled(tool), running=windows.ContainsKey(tool) && windows[tool].IsVisible,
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

        public void FromButton(bool launch, string tool = "all") => dispatcher.BeginInvoke(new Action(() => {
            try { if (launch) Launch(tool); else Close(tool); }
            catch (Exception e) { Report.Error("Commande cockpit", e); }
        }), DispatcherPriority.Background);

        // The requested state includes a window waiting for its monitor. Toggle on the UI thread,
        // never the LMU/input thread; do not toggle the server or other cockpit windows.
        DateTime lastWallToggle = DateTime.MinValue;
        public void ToggleWallFromButton() => dispatcher.BeginInvoke(new Action(() => {
            if (stopped) return;
            var now = DateTime.UtcNow;
            if (now - lastWallToggle < TimeSpan.FromMilliseconds(250)) return;
            lastWallToggle = now;
            try {
                if (wanted.Contains("wall") || windows.ContainsKey("wall")) Close("wall");
                else Launch("wall");
            } catch (Exception e) { Report.Error("Commande mur pilote", e); }
        }), DispatcherPriority.Background);

        DateTime lastDashToggle = DateTime.MinValue;
        public void ToggleDashFromButton() => dispatcher.BeginInvoke(new Action(() => {
            if (stopped || !BuildEdition.Developer) return;
            var now = DateTime.UtcNow;
            if (now - lastDashToggle < TimeSpan.FromMilliseconds(250)) return;
            lastDashToggle = now;
            try {
                if (wanted.Contains("dash") || windows.ContainsKey("dash")) Close("dash");
                else Launch("dash");
            } catch (Exception e) { Report.Error("Commande dash pilote", e); }
        }), DispatcherPriority.Background);

        public void Close(string tool)
        {
            dispatcher.Invoke(() => {
                if(tool!="all" && !Tools.Contains(tool))throw new ArgumentException("Affichage inconnu.");
                if(tool=="all")ClearIds();
                foreach (var key in wanted.Concat(windows.Keys).Distinct().Where(k=>tool=="all" || k==tool).ToArray()) {
                    wanted.Remove(key); CloseWindow(key); errors.Remove(key);
                }
                Refresh();
            });
        }

        // Show a sample label without enabling a rotary or touching live input mappings.
        public void Preview(DisplayAssignment input)
        {
            dispatcher.Invoke(() => {
                if (stopped) return;
                var a=Validate(new[]{input})[0];
                if(a.Tool=="wall" || a.Tool=="dash")throw new ArgumentException("Aperçu réservé aux rotaries.");
                Scan();
                var s=screens.FirstOrDefault(m=>m.DeviceName==a.Monitor);
                if(s==null)throw new InvalidOperationException("Écran absent.");
                ClearIds();
                int rows=a.Tool=="rotary"?Math.Max(1,plugin.Settings.Rotaries?.Count(c=>c.Mode!=RotaryDisplayMode.DashOnly)??0):1;
                var panel=new StackPanel { Width=320 };
                for(int i=0;i<rows;i++) {
                    var row=new StackPanel { Margin=new Thickness(12,7,12,7) };
                    row.Children.Add(new TextBlock { Text="APERÇU · ROTARY "+(i+1),FontSize=11,Foreground=Brushes.LightGray });
                    row.Children.Add(new TextBlock { Text="Fonction sélectionnée",FontSize=22,FontWeight=FontWeights.Bold,Foreground=Brushes.White });
                    panel.Children.Add(new Border { BorderBrush=Theme.Accent,BorderThickness=new Thickness(3,0,0,0),Child=row });
                }
                var w=new NativeWindow("Endurance Manager · Aperçu",panel);
                identifiers.Add(w);
                try { w.ShowAt(s,a.Corner,false,rows,false,a.X,a.Y,a.Scale); }
                catch { ClearIds(); throw; }
                StartIdentifierTimer(5);
            });
        }

        void StartIdentifierTimer(int seconds)
        {
            identifyTimer=new DispatcherTimer(DispatcherPriority.Background,dispatcher) { Interval=TimeSpan.FromSeconds(seconds) };
            identifyTimer.Tick+=(o,e)=>ClearIds(); identifyTimer.Start();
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
                StartIdentifierTimer(3);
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
                var nowUtc = DateTime.UtcNow;
                var automatic = Automatic();
                if (automatic.Length == 0) trackEntry.Reset();
                else if (trackEntry.Update(plugin.CockpitOnTrack, nowUtc))
                    foreach (var a in automatic.Where(a=>Enabled(a.Tool))) { errors.Remove(a.Tool); wanted.Add(a.Tool); }
                if (wanted.Count>0 && nowUtc>=nextScreens) Scan();
                foreach (var key in wanted.ToArray()) {
                    var a=Config.FirstOrDefault(x=>x.Tool==key);
                    if (a==null || !Enabled(key)) { wanted.Remove(key); CloseWindow(key); continue; }
                    var screen=screens.FirstOrDefault(s=>s.DeviceName==a.Monitor);
                    if (screen==null) { CloseWindow(key); errors[key]="Écran absent · en attente"; continue; }
                    errors.Remove(key);
                    try {
                        if (key=="wall" || key=="dash") {
                            if (!windows.TryGetValue(key,out var w)) {
                                NativeWindow created=null;
                                var url=plugin.WallServer.LocalUrl+(key=="dash"?"ecran/dash-lab.html?pilot=1":"");
                                string error=key=="dash"?"WebView2 indisponible · dash non ouvert":"WebView2 indisponible · ouvre le mur dans Affichages > Mur des stands pilote";
                                var view=WebScreen.Make(url, ()=>dispatcher.BeginInvoke(new Action(()=> {
                                    if(created!=null && windows.TryGetValue(key,out var current) && ReferenceEquals(current,created))
                                        Failed(key,error);
                                })));
                                if (view==null) { Failed(key,error); continue; }
                                w=created=new NativeWindow(key=="dash"?"Endurance Manager · Dash":"Endurance Manager · Mur",view);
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
                            w.ShowAt(screen,a.Corner,false,rows.Length,false,a.X,a.Y,a.Scale);
                        }
                    } catch(Exception e) { Report.Error("Affichage "+key,e); Failed(key,e.Message); }
                }
            } catch(Exception e) { Report.Error("Gestionnaire d'écrans",e); }
            var interval=TimeSpan.FromMilliseconds(wanted.Any(k=>k.StartsWith("rotary"))?100:500);
            if(timer.Interval!=interval)timer.Interval=interval;
            bool needed = wanted.Count>0 || Automatic().Length>0;
            if(needed && !timer.IsEnabled)timer.Start();
            else if(!needed)timer.Stop();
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
            string lastRows;
            (int,int,int,int)? lastPlacement;
            public NativeWindow(string title, FrameworkElement content)
            {
                Title=title; element=content; Content=content is StackPanel ? new Viewbox { Stretch=Stretch.Uniform,Child=content } : content;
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
                var panel=(StackPanel)element; panel.Width=320; panel.Children.Clear();
                foreach(var v in rows) {
                    var card=new StackPanel { Margin=new Thickness(12,7,12,7) };
                    card.Children.Add(new TextBlock { Text=v.Name.ToUpperInvariant(),FontSize=11,Foreground=Brushes.LightGray,TextTrimming=TextTrimming.CharacterEllipsis });
                    card.Children.Add(new TextBlock { Text=v.Label,FontSize=22,FontWeight=FontWeights.Bold,Foreground=Brushes.White,TextTrimming=TextTrimming.CharacterEllipsis });
                    panel.Children.Add(new Border { BorderBrush=Theme.Accent,BorderThickness=new Thickness(3,0,0,0),Margin=new Thickness(0,2,0,2),Child=card });
                }
            }
            public void ShowAt(Screen s,string corner,bool full,int rows,bool identify=false,int offsetX=100,int offsetY=0,int scale=100)
            {
                var b=s.Bounds;
                var (x,y,w,h)=DisplayPlan.Place(b.X,b.Y,b.Width,b.Height,corner,full,rows,identify,offsetX,offsetY,scale);
                var place=(x,y,w,h);
                bool wasVisible=IsVisible;
                if(!wasVisible) {
                    var handle=new WindowInteropHelper(this).EnsureHandle();
                    SetWindowPos(handle,new IntPtr(-1),x,y,w,h,0x0010);
                    Show();
                }
                if(!wasVisible || !lastPlacement.HasValue || !lastPlacement.Value.Equals(place)) {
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
