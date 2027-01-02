// Endurance Manager · plugin SimHub.
//
// Pendant que le pilote roule dans Le Mans Ultimate, il lit ce que le jeu publie dans sa mémoire partagée (pneus,
// énergie, carburant, vitesse, pluie, secteurs, arrêts aux stands) et l'API locale du jeu (temps de service de la
// voiture, nom du réglage chargé),
// puis envoie chaque séance à la fiche mémo de son équipe (Télémétrie Mémo) avec sa clé de pilote. Il se met à jour depuis le même site.
// Organisé en modules que chaque pilote active ou non, un onglet chacun sur l'écran du plugin. Seul le module Profils
// change quelque chose dans le jeu, quand le pilote appuie sur un de ses boutons.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;
using GameReaderCommon;
using SimHub.Plugins;

namespace EnduranceManager.SimHub
{
    public class Settings
    {
        public RotaryConfig[] Rotaries { get; set; } = new RotaryConfig[0];
        public DisplayAssignment[] Displays { get; set; } = new DisplayAssignment[0];
        public bool AdaptiveBrightness { get; set; }
        public int FixedBrightness { get; set; } = 100;
        public int MinimumBrightness { get; set; } = 45;
        // Mes affichages: where the pilot put each screen on the plan, as on his desk (monitor id -> x, y in Windows
        // pixels). Empty: as Windows places them.
        public string DisplayLayout { get; set; } = "";
        // The link code (the pilot's permanent key to the site). In memory only: written to SimHub's settings encrypted
        // for this Windows account (DPAPI, « CodeProtege »), never in clear any more (0.3.0, docs/securite-0.3.0.md).
        [Newtonsoft.Json.JsonIgnore]
        public string Code { get; set; } = "";
        // Settings of 0.2.x and before: the code in clear, read once then written encrypted (the clear one goes).
        [Newtonsoft.Json.JsonProperty("Code", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        string LegacyCode { get => null; set { if (!string.IsNullOrEmpty(value) && string.IsNullOrEmpty(Code)) Code = value; } }
        [Newtonsoft.Json.JsonProperty("CodeProtege", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        string ProtectedCode
        {
            get => LocalSecret.Protect(Code);
            set { var clear = LocalSecret.Unprotect(value); if (clear != null) Code = clear; else if (!string.IsNullOrEmpty(value)) CodeUnreadable = true; }
        }
        // The encrypted code could not be read (settings copied from another PC or Windows account): paste it again.
        [Newtonsoft.Json.JsonIgnore]
        public bool CodeUnreadable { get; set; }
        // DEV only (27/12/2026): the administrator's code of the production site, used for one thing, sending the
        // circuits validated in Collecte to the production catalogue. Never used for sessions, sharing or updates.
        // Encrypted like Code (DPAPI); unreadable on another Windows account = paste it again.
        [Newtonsoft.Json.JsonIgnore]
        public string ProductionCode { get; set; } = "";
        [Newtonsoft.Json.JsonProperty("CodeProductionProtege", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        string ProtectedProductionCode
        {
            get => LocalSecret.Protect(ProductionCode);
            set { var clear = LocalSecret.Unprotect(value); if (clear != null) ProductionCode = clear; }
        }
        // Was the Site module's switch: kept so old settings still read, no longer used (the team modules use the site, Plugin.TeamOn).
        public bool Site { get; set; } = true;
        // Off: nothing is read from the game and nothing is sent; the sessions waiting stay on the disk.
        public bool Enabled { get; set; } = true;
        // Mur des stands: the car shared live with the team while driving (LiveShare.cs). On unless the pilot turns it off.
        public bool Share { get; set; } = true;
        // The overlays' stint length in laps (Practice.cs): it sets the energy per lap aimed at.
        public int StintLaps { get; set; } = 12;
        // The other modules: the overlay relais (Practice.cs) and the setting profiles (Profiles.cs, off until the pilot turns it on: it presses buttons in the game).
        public bool Overlays { get; set; } = true;
        // Was the « Chiffres de course » switch: kept so old settings still read, no longer used (Plugin.CourseOn).
        public bool Course { get; set; } = true;
        public bool Profiles { get; set; } = false;
        // Where the profiles' popup shows (ProfilePopup.cs), chosen with « Placer le popup ». Empty: top centre of the main screen.
        public double? PopupLeft { get; set; }
        public double? PopupTop { get; set; }
        // The mur's window (WallServer.cs): where and how big it was left, in the browser's pixels. Empty: the browser chooses.
        public int? MurX { get; set; }
        public int? MurY { get; set; }
        public int? MurW { get; set; }
        public int? MurH { get; set; }
        // Mur des stands (Wall.cs): our car on the mur page (WallServer.cs), from this PC alone. Off by default.
        public bool Wall { get; set; } = false;
        public bool PitCollect { get; set; } = true;
        // Black box sur boutons: the command engine run by this plugin (CommandEngine.cs). Not chosen yet: on when its DLL
        // is already in our folder (the module ran before); off for a new pilot, who turns it on. Takes effect at SimHub's next start.
        public bool? Commands { get; set; }

        // « Aide au développement » (Report.cs): a journal of what the plugin does, for the development. Off by default.
        public bool Report { get; set; } = false;
        // The guided path (Guide.cs) was gone through or skipped: the plugin's screen opens on its modules.
        public bool GuideDone { get; set; } = false;
        // The version the pilot was told about (Update.cs): after an update, the window « Tu as la version… » shows once.
        public string SeenVersion { get; set; }
        // The key a tablet needs to open the mur (in its address and QR code). Made at first start; « Nouvelle clé » on the
        // mur's page makes another one (the tablets must scan again).
        public string WallKey { get; set; }
        // The pilot's confirmations of what the plugin cannot check by itself (Setup.cs): key → "date|context".
        public Dictionary<string, string> Setup { get; set; } = new Dictionary<string, string>();
        // DEV Collecte: manual link between an observed LMU layout (track|length or fingerprint) and a PitReferenceCatalog id.
        public Dictionary<string, string> PitAliases { get; set; } = new Dictionary<string, string>();
        [Newtonsoft.Json.JsonIgnore] public bool CommandsOn => Commands ?? (System.IO.File.Exists(CommandEngine.Kept) || System.IO.File.Exists(CommandEngine.Spare));
    }

    [PluginDescription("Tours par relais, réglages voiture en course, black box sur boutons et mur des stands pour Le Mans Ultimate. Le partage avec l'équipe passe par le site, en option.")]
    [PluginAuthor("Endurance Manager")]
    [PluginName("Endurance Manager")]
    public class EnduranceManagerPlugin : IPlugin, IDataPlugin, IWPFSettingsV2
    {
        public Settings Settings;
        public RotaryInputs Rotary { get; } = new RotaryInputs();
        public DisplayManager Displays { get; private set; }
        public JoystickCapture RotaryCapture { get; } = new JoystickCapture();
        System.Reflection.EventInfo rotaryPressEvent;
        Delegate rotaryPressHandler;
        public bool RotaryCaptureAvailable => rotaryPressHandler != null;
        public PluginManager PluginManager { get; set; }
        public ImageSource PictureIcon => Icon;

        // The menu icon: a stopwatch, drawn rather than shipped as a file.
        static readonly ImageSource Icon = MakeIcon();
        static ImageSource MakeIcon()
        {
            var pen = new Pen(Brushes.White, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(null, pen, new EllipseGeometry(new System.Windows.Point(12, 13.5), 8, 8)));
            group.Children.Add(new GeometryDrawing(null, pen, Geometry.Parse("M12,13.5 L15.5,10 M10,3 L14,3 M12,3 L12,5.5")));
            var image = new DrawingImage(group);
            image.Freeze();
            return image;
        }
        public string LeftMenuTitle => "Endurance Manager";

        Uploader uploader;
        Updater updater;
        LiveShare live;
        readonly LmuApi api = new LmuApi();
        Thread reader, sender;
        volatile bool running;
        int laps;

        public Uploader Uploader => uploader;
        public Updater Updater => updater;
        public LmuApi Api => api;
        public LiveShare Live => live;
        public Wall Wall => wall;
        Wall wall;
        WallServer wallServer;
        public WallServer WallServer => wallServer;
        // « Ouvrir le mur » / « Plein écran » on the mur's tab.
        public void OpenWall(bool fullScreen)
        {
            try
            {
                // With a native assignment, both launch buttons use the same managed window.
                if (Displays != null && Settings.Displays?.Any(a => a.Tool == "wall" && !string.IsNullOrEmpty(a.Monitor)) == true)
                    Displays.Launch("wall");
                else OpenWallBrowser(fullScreen);
            }
            catch (Exception e) { EnduranceManager.SimHub.Report.Error("Mur", e); }
        }
        public void OpenWallBrowser(bool fullScreen) => wallServer?.Open(home, Settings.MurX, Settings.MurY, Settings.MurW, Settings.MurH, fullScreen);
        public Practice Practice { get; } = new Practice();
        // The race figures a dashboard reads (Course.cs), and the game's pit menu they come with.
        public Course Course { get; } = new Course();
        public PitMenu Menu { get; } = new PitMenu();
        // The game's pit menu for the wheel's screen (BlackBoxDash.cs), while Black box sur boutons is on.
        public BlackBox BlackBox { get; private set; } = new BlackBox();
        // Its seven pages, as the game's black box (BlackBoxPages.cs).
        public BlackBoxPages BlackBoxPages { get; private set; }
        BlackBoxRoles blackBoxRoles, profileRoles, wallRoles, dashRoles;
        public GameApi Game { get; } = new GameApi();
        // The pilot's setting profiles, car by car, and the wheel buttons that apply or memorise them (Profiles.cs).
        public Profiles Profiles { get; private set; }
        // The command engine, its DLL run from here when its module is on (CommandEngine.cs).
        public CommandEngine Commands { get; } = new CommandEngine();
        // Its page in the plugin's screen (CommandsPage.cs), talking to the engine that runs.
        CommandsPage commandsPage;
        public CommandsPage CommandsPage => commandsPage ?? (commandsPage = new CommandsPage(Commands, () => latest is Sample s ? (Sample?)s : null));
        // Our own calculations after LMU Drive's ideas (Computed.cs): pit timing and out-laps per car, optimal and predicted lap.
        public Computed Computed { get; } = new Computed();
        readonly SessionReview review = new SessionReview();
        // The game's live standings (penalties by kind, finish status).
        Standings standings;
        volatile object wallTraffic;
        volatile object dashFastFrame;
        // SimHub's car/gear-specific settings are advisory, not a native LMU limiter.
        sealed class DashShiftReading
        {
            internal DateTime At;
            internal string Car, Track;
            internal int Session, Id, Gear, MaxGear;
            internal double Threshold, Rpm, Zone1, Zone2;
        }
        volatile DashShiftReading dashShiftReading;
        DateTime dashShiftProbeAt;
        void ReadDashShift(Func<string, object> get, Sample car, DateTime now)
        {
            const string prefix = "DataCorePlugin.GameData.";
            try
            {
                double? Read(string key) => SimHubDiagnostics.Numeric(get(prefix + key));
                var gear = Read("Gear");
                var maxGear = Read("CarSettings_MaxGears");
                var threshold = Read("CarSettings_CurrentGearRedLineRPM");
                var rpm = Read("Rpms");
                var maxRpm = Read("MaxRpm");
                var z1 = Read("CarSettings_RPMShiftLight1");
                var z2 = Read("CarSettings_RPMShiftLight2");
                // Do not accept unknown gear count, wrong gear, incompatible RPM or impossible thresholds.
                if (car.Gear < 1 || gear != car.Gear || !maxGear.HasValue || maxGear < gear || maxGear > 12 ||
                    maxGear.Value != Math.Truncate(maxGear.Value) || !threshold.HasValue || threshold < 1000 ||
                    threshold > car.EngineRpmMax * 1.05 || !rpm.HasValue || Math.Abs(rpm.Value - car.EngineRpm) > 800 ||
                    !maxRpm.HasValue || maxRpm < 1000 || Math.Abs(maxRpm.Value - car.EngineRpmMax) > car.EngineRpmMax * .15)
                { dashShiftReading = null; return; }
                dashShiftReading = new DashShiftReading { At = now, Car = car.Car, Track = car.Track, Session = car.Session, Id = car.Id,
                    Gear = car.Gear, MaxGear = (int)maxGear.Value, Threshold = threshold.Value, Rpm = rpm.Value,
                    Zone1 = z1.HasValue && z1 >= 0 && z1 <= 1 ? z1.Value : 0,
                    Zone2 = z2.HasValue && z2 >= 0 && z2 <= 1 ? z2.Value : 0 };
            }
            catch { dashShiftReading = null; }
        }
        object DashShiftFor(Sample s)
        {
            var reading = dashShiftReading;
            if (reading == null || reading.Car != s.Car || reading.Track != s.Track || reading.Session != s.Session ||
                reading.Id != s.Id || reading.Gear != s.Gear || (DateTime.UtcNow - reading.At).TotalMilliseconds > 350 ||
                Math.Abs(reading.Rpm - s.EngineRpm) > 800) return null;
            return new { source = "simhub", threshold = reading.Threshold, maxGear = reading.MaxGear,
                zone1 = reading.Zone1, zone2 = reading.Zone2 };
        }
        // The game's telemetry clock of the last fast frame: a reading LMU has not rewritten yet is not sent again.
        double dashFastEt = double.NaN;
        void DashPublish(Sample s, byte[] memory)
        {
            if (dashFastFrame != null && s.ET == dashFastEt) { Perf.Count("Dash · lecture identique ignorée"); return; }
            dashFastEt = s.ET;
            dashFastFrame = LiveShare.DashFast(s, memory, Course.View, DashShiftFor(s));
            Perf.Count("Dash · échantillons rapides acceptés");
            wallServer?.DashPulse();
        }
        // Windows sleeps by steps of 15.6 ms unless a program asks for 1 ms: without it the fast dash slots (16.7 ms) fall to
        // about 30 a second. Asked only while the dash reads fast frames on track, given back right after.
        [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
        [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);
        bool fineTimer;
        void FineTimer(bool on)
        {
            if (on == fineTimer) return;
            fineTimer = on;
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try { if (on) timeBeginPeriod(1); else timeEndPeriod(1); }
            catch (Exception failure) { EnduranceManager.SimHub.Report.Error("Plugin.FineTimer", failure); }
        }
        volatile LiveShare.DashTrafficTracker.Frame dashTrafficFrame;
        readonly LiveShare.DashTrafficTracker dashTrafficTracker = new LiveShare.DashTrafficTracker();
        readonly Watched dashFastSeen = new Watched();
        readonly LiveShare.TrafficFieldCache trafficField = new LiveShare.TrafficFieldCache();
#if EM_DEV
        internal string CurrentPitFingerprint => trafficField.Spatial?.CurrentFingerprint;
#endif
        readonly PenaltyTracker penalties = new PenaltyTracker();
        string home;
        // What the game is doing, for the settings screen: closed, in the menus, on track, or « unreadable » (running, its memory not usable).
        public volatile string GameState = "closed";
        // Whether what LMU gives can be used (LmuGuard.cs), read by the screen and the diagnostic.
        public LmuGuard Lmu { get; } = new LmuGuard();
        // The last session recorded, for the settings screen.
        public volatile string LastSession;
        // The last reading while driving (boxed: the dashboards read it on SimHub's thread), null otherwise.
        volatile object latest;
        readonly HybridTelemetry hybridTelemetry = new HybridTelemetry();
        volatile SimHubBatteryReading simHubBattery;
        DateTime batteryProbeAt;
        // Local read-only diagnostic: same sample and garage value as the Stream Deck, no extra game API.
        internal object DeckDiagnostic()
        {
            deckRegenSeen.Seen();
            Sample? sample = latest is Sample s ? s : (Sample?)null;
            int? level = sample.HasValue && sample.Value.MotorState > 0 ? Game.DeckRegenLevel(GameApi.RegenKey(sample.Value)) : null;
            double? raw = sample.HasValue && !double.IsNaN(sample.Value.Regen) && !double.IsInfinity(sample.Value.Regen) ? (double?)sample.Value.Regen : null;
            var reading = Game.DeckRegen;
            string source = reading == null || !level.HasValue ? null : "estimé depuis la lecture aux stands à " + reading.At.ToString("HH:mm:ss");
            int pitRaw = deckPitScoring;
            return new { pitRaw, pitRequest = Telemetry.PitRequestStateFromScoring(pitRaw), wiper = sample?.Wipers, garageLevel = level, garageText = GameApi.RegenText(level, sample?.MotorMapMax ?? 0), regenSource = source, regenNote = "Valeur initiale LMU aux stands, puis commandes EM observées. Les commandes natives de navigation du MFD LMU ne révèlent pas la ligne modifiée ; seuls les rôles de recharge EM sont suivis jusqu’au retour garage.", rawRegen = raw, motorState = sample?.MotorState };
        }
        // Separate display-only snapshot: a valid scoring sample can precede the driving state.
        volatile int deckPitScoring = -1;
        readonly DeckStop deckStop = new DeckStop();
        public string Status => !Settings.Enabled ? "En pause" : uploader?.Status ?? "";
        // The game is read while one module at least needs it.
        bool Reading => (BuildEdition.Developer && (dashSeen.Now || Settings.PitCollect)) || Settings.Enabled || Settings.Share || Settings.Overlays || Settings.Wall || Settings.Profiles || Settings.CommandsOn || Settings.Displays?.Any(a => a.AutoTrack && !string.IsNullOrEmpty(a.Monitor)) == true;
        public bool CockpitOnTrack => GameState == "track" && latest is Sample s && !s.Garage;
        // The race figures for the dashs (Course.cs): no switch of their own, they run for the overlay and the mur des stands.
        public bool CourseOn => Settings.Overlays || Settings.Wall;
        // The screens open now (Watched.cs): what nobody shows is not worked out. The race figures, the wheel's black
        // box, the mur des stands on this PC.
        readonly Watched courseSeen = new Watched(), blackBoxSeen = new Watched(), wallSeen = new Watched(), deckRegenSeen = new Watched(), dashSeen = new Watched();
        // The race figures are wanted now (a dash reads them, or the black box's pages): set by the reading thread.
        volatile bool courseWanted;
        Actions actions;
        readonly RegenSchedule regenSchedule = new RegenSchedule();

        // Même type et même délégué pour les deux noms. Le nom historique est toujours publié.
        void AttachNamedProperty<T>(string name, Func<T> get)
        {
            this.AttachDelegate(name, get);
            if (PluginPropertyNames.All.TryGetValue(name, out string canonical))
                this.AttachDelegate(canonical, get);
        }

        public void Init(PluginManager pluginManager)
        {
            ErrorJournal.Started(Updater.Build);
            Settings = this.ReadCommonSettings("GeneralSettings", () => new Settings { Enabled = false, Share = false });
            // Written back at once: a code read in clear from an older version goes encrypted (Settings.Code, DPAPI).
            this.SaveCommonSettings("GeneralSettings", Settings);
            AttachNamedProperty("Affichage.Luminosite", () => Brightness);
            AttachNamedProperty("Affichage.Voile", () => DisplayBrightness.Shade(Brightness));
            PitCatalog.Load();
            PitCatalogSync.Start(()=>{
                if(GameState!="closed")return false;
                try { using(var game=MemoryMappedFile.OpenExisting(LmuMemory.Name,MemoryMappedFileRights.Read))return false; }
                catch(FileNotFoundException){return true;} catch{return false;}
            });
            ListenRotaryInput(pluginManager);
            try { Rotary.Configure(Settings.Rotaries); }
            catch (Exception e) { Settings.Rotaries = new RotaryConfig[0]; EnduranceManager.SimHub.Report.Error("Rotary configuration", e); }
            for (int i = 1; i <= RotaryDefinition.MaxRotaries; i++)
            {
                int slot = i;
                string key = "Rotary." + slot + ".";
                AttachNamedProperty(key + "Name", () => Rotary.View(slot, DateTimeOffset.UtcNow)?.Name);
                AttachNamedProperty(key + "Label", () => Rotary.View(slot, DateTimeOffset.UtcNow)?.Label);
                AttachNamedProperty(key + "Position", () => Rotary.View(slot, DateTimeOffset.UtcNow)?.Position);
                AttachNamedProperty(key + "Widget", () => Rotary.View(slot, DateTimeOffset.UtcNow)?.WidgetId);
                AttachNamedProperty(key + "Known", () => Rotary.View(slot, DateTimeOffset.UtcNow)?.Known == true);
                AttachNamedProperty(key + "Visible", () => Rotary.View(slot, DateTimeOffset.UtcNow)?.WindowVisible == true);
            }
            AttachNamedProperty("BlackBox.RotaryCount", () => Rotary.BlackBoxCount);
            for (int i = 0; i < 2; i++)
            {
                int index = i;
                string key = "BlackBox.Rotary." + (index + 1) + ".";
                AttachNamedProperty(key + "Label", () => Rotary.BlackBoxLabel(index, DateTimeOffset.UtcNow));
                AttachNamedProperty(key + "Highlight", () => Rotary.BlackBoxView(index, DateTimeOffset.UtcNow)?.RecentlyChanged == true);
            }
            // Each action belongs to a module: listed in SimHub only while its module is on (Actions.cs, SimHub 9.13.6+).
            actions = new Actions(this);
            EnduranceManager.SimHub.Report.Version = Updater.Current.ToString(3);
            EnduranceManager.SimHub.Report.On = Settings.Report;
            LinkCheck?.Tick(Link);
            EnduranceManager.SimHub.Report.State("modules", Newtonsoft.Json.JsonConvert.SerializeObject(Modules()));
            home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EnduranceManager", "Combos");
            Directory.CreateDirectory(home);
            uploader = new Uploader(home);
            updater = new Updater(home);
            // The queues, read every 30 s while the Mesure avancée runs (Perf.cs).
            Perf.Watch("séances en attente d'envoi", () => uploader?.Waiting(Link) ?? 0);
            Perf.Watch("rapports en attente d'envoi", () => EnduranceManager.SimHub.Report.WaitingCount);
            Perf.Watch("écran et mur : connexions ouvertes", () => wallServer?.Serving ?? 0);
            // The time spent in each state, read every second while it runs.
            Perf.Track("jeu", () => GameState == "track" ? "en piste" : GameState == "menu" ? "menus ou garage" : GameState == "paused" ? "lecture coupée (aucun module)" : GameState == "unreadable" ? "LMU illisible" : "LMU fermé");
            Perf.Track("fenêtre SimHub", () => { WatchWindow(); return windowState; });
            Perf.Track("écran du plugin", () => screenState);
            Perf.Track("partage", () => !Settings.Share ? "coupé" : live?.Connected != true ? "pas connecté" : live.Watching ? "connecté, regardé" : "connecté, personne ne regarde");
            Perf.Context(() =>
            {
                var at = latest is Sample now ? now : (Sample?)null;
                return new Dictionary<string, string>
                {
                    ["version"] = Updater.Build,
                    ["voiture"] = at?.Car,
                    ["circuit"] = at?.Track,
                    ["séance"] = at.HasValue ? SessionName(at.Value.Session) : null,
                    ["modules"] = Newtonsoft.Json.JsonConvert.SerializeObject(Modules()),
                };
            });
            Wire();
            wall = new Wall();
            // The mur's page and the plugin's screen: always on this PC (the screen), on the network too while the mur
            // module is on (WallServer.cs, ScreenApi.cs).
            if (string.IsNullOrEmpty(Settings.WallKey)) { Settings.WallKey = WallServer.NewKey(); this.SaveCommonSettings("GeneralSettings", Settings); }
            MakeServer();
            wallServer.Start(Settings.Wall);
            var displayDispatcher = System.Windows.Application.Current?.Dispatcher;
            try {
                Settings.Displays = DisplayPlan.Restore(Settings.Displays);
                if (displayDispatcher != null) Displays = new DisplayManager(this, displayDispatcher);
            } catch (Exception e) { Settings.Displays = new DisplayAssignment[0]; EnduranceManager.SimHub.Report.Error("Configuration écrans", e); }
            // The copies of Lovely Sim Racing's sheets kept by 0.4.x (no longer used): removed, nothing else touched.
            ThreadPool.QueueUserWorkItem(_ => LovelyCacheCleanup.Remove(home));
            // The game's live standings are for the race figures only: listened to while they are wanted.
            standings = new Standings(() => Reading && (courseWanted || Settings.CommandsOn || (Settings.Wall && wallSeen.Now)) && GameState == "track", Path.Combine(home, "api", "ws-LiveStandings.json"));
            standings.Start();
            Profiles = new Profiles(Path.GetDirectoryName(home), () => latest is Sample s ? s : (Sample?)null, () => PluginManager ?? pluginManager, () => Settings.Profiles);
            // One action per profile place, to map to a wheel button in SimHub (Contrôles et événements): a short press
            // applies the profile, a press held 2 s memorises the car's state in it.
            for (int k = 0; k < Profiles.Slots; k++)
            {
                int slot = k;
                // The extension already checked against SimHub (reference/simhub-api.txt): same action, same name.
                actions.Add("Profil" + (slot + 1), () => Settings.Profiles, (manager, button) => Profiles.Press(slot), (manager, button) => Profiles.Release(slot));
                AttachNamedProperty("Profils." + (slot + 1) + ".Nom", () => Profiles.NameAt(slot));
                // For the Stream Deck profile (streamdeck/): the key lit when this profile is the car's, and its title with
                // « conseillé » when the track's wetness asks for it.
                AttachNamedProperty("Profils." + (slot + 1) + ".Actif", () => Settings.Profiles && Profiles.NameAt(slot) != "" && Profiles.NameAt(slot) == Profiles.Active);
                AttachNamedProperty("Profils." + (slot + 1) + ".Conseille", () => Settings.Profiles && Profiles.NameAt(slot) != "" && Profiles.NameAt(slot) == Profiles.ForWeather);
                AttachNamedProperty("Profils." + (slot + 1) + ".DeckNom", () => {
                    string name = Profiles.NameAt(slot) ?? "";
                    return name.Length > 8 ? name.Substring(0, 7) + "…" : name.Length == 0 ? "—" : name;
                });
                AttachNamedProperty("Profils." + (slot + 1) + ".Titre", () =>
                {
                    string name = Profiles.NameAt(slot);
                    bool advised = Settings.Profiles && name != "" && name == Profiles.ForWeather && name != Profiles.Active;
                    return advised ? name + "\nconseillé" : name;
                });
            }
            // The wheel's black box (BlackBoxDash.cs, BlackBoxPages.cs): six actions, the six MFD commands of LMU (page,
            // line, value), each doing what the game's black box does on the page shown. A change of the pit menu is read
            // back at once from the game; on Électronique − + are the command engine's commands.
            BlackBox = new BlackBox(() => Menu.Raw, () => { Menu.Read(); BlackBox.Update(Menu.Items); },
                () => latest is Sample s ? (Sample?)s : null,
                () => { var values = Game.FreshSuspension(); return values == null ? (bool?)null : values.Any(x => (double?)x > 0); });
            BlackBoxPages = new BlackBoxPages(BlackBox, id => CommandsPage.Send(id));
            // The profiles too, when a Control Mapper role moves nothing (Profiles.Reach).
            Profiles.SendCommand = id => ProfileCommand.Send(CommandsPage == null ? null : new Func<string, string>(CommandsPage.SendProfile), id);
            Profiles.CommandsRunning = () => Commands.Running;
            // Black box sur boutons changes at SimHub's next launch (the engine starts with SimHub): so do its actions.
            bool blackBoxAtStart = Settings.CommandsOn;
            Func<bool> blackBoxOn = () => blackBoxAtStart;
            actions.Add("BlackBoxPageSuivante", blackBoxOn, (manager, button) => BlackBoxPages.Turn(1));
            actions.Add("BlackBoxPagePrecedente", blackBoxOn, (manager, button) => BlackBoxPages.Turn(-1));
            actions.Add("BlackBoxMonter", blackBoxOn, (manager, button) => BlackBoxPages.Move(-1));
            actions.Add("BlackBoxDescendre", blackBoxOn, (manager, button) => BlackBoxPages.Move(1));
            actions.Add("BlackBoxPlus", blackBoxOn, (manager, button) => BlackBoxPages.Change(1));
            actions.Add("BlackBoxMoins", blackBoxOn, (manager, button) => BlackBoxPages.Change(-1));
            // A touch on the dash (its transparent buttons, BlackBoxDash.cs): a line, or the left / right half of a line
            // that − + adjust.
            for (int k = 0; k < BlackBox.Rows; k++)
            {
                int row = k;
                actions.Add("BlackBoxLigne" + (row + 1), blackBoxOn, (manager, button) => BlackBoxPages.Select(row));
                actions.Add("BlackBoxToucheMoins" + (row + 1), blackBoxOn, (manager, button) => BlackBoxPages.Touch(row, -1));
                actions.Add("BlackBoxTouchePlus" + (row + 1), blackBoxOn, (manager, button) => BlackBoxPages.Touch(row, 1));
            }
            // The same six as Control Mapper roles (BlackBoxRoles.cs), created while Black box sur boutons is on.
            blackBoxRoles = new BlackBoxRoles(() => PluginManager ?? pluginManager, new Dictionary<string, Action>
            {
                ["EM - Black box - Monter"] = () => BlackBoxPages.Move(-1),
                ["EM - Black box - Descendre"] = () => BlackBoxPages.Move(1),
                ["EM - Black box - Page suivante"] = () => BlackBoxPages.Turn(1),
                ["EM - Black box - Page precedente"] = () => BlackBoxPages.Turn(-1),
                ["EM - Black box - Plus"] = () => BlackBoxPages.Change(1),
                ["EM - Black box - Moins"] = () => BlackBoxPages.Change(-1)
            });
            if (Settings.CommandsOn) blackBoxRoles.Start();
            // The profile buttons as Control Mapper roles too (« EM - Profil 1 »…, Nathan 23/11: his wheel goes through the
            // Control Mapper), created while Réglages voiture en course is on. Without SimHub's release event, a press is a
            // short press (never the 2 s hold that memorises).
            var profilePress = new Dictionary<string, Action>();
            var profileRelease = new Dictionary<string, Action>();
            for (int k = 0; k < 3; k++)
            {
                int slot = k;
                profilePress["EM - Profil " + (slot + 1)] = () => { Profiles.Press(slot); if (!profileRoles.Releases) Profiles.Release(slot); };
                profileRelease["EM - Profil " + (slot + 1)] = () => Profiles.Release(slot);
            }
            profileRoles = new BlackBoxRoles(() => PluginManager ?? pluginManager, profilePress, profileRelease, "EM - Profil");
            if (Settings.Profiles) profileRoles.Start();
            // The wall has its own role, independent of the Black Box and profile modules.
            wallRoles = new BlackBoxRoles(() => PluginManager ?? pluginManager, new Dictionary<string, Action>
            {
                ["EM - Mur pilote - Ouvrir/Fermer"] = () => Displays?.ToggleWallFromButton()
            }, label: "EM - Mur pilote");
            wallRoles.Start();
            if (BuildEdition.Developer)
            {
                dashRoles = new BlackBoxRoles(() => PluginManager ?? pluginManager, new Dictionary<string, Action>
                {
                    ["EM - Dash pilote - Ouvrir/Fermer"] = () => Displays?.ToggleDashFromButton()
                }, label: "EM - Dash pilote");
                dashRoles.Start();
            }
            // Where the roles stand (created, Control Mapper missing…), readable in SimHub's property list.
            AttachNamedProperty("BlackBox.Roles", () => blackBoxRoles.Status);
            AttachNamedProperty("Profils.Actif", () => Settings.Profiles ? Profiles.Active ?? "" : "");
            AttachNamedProperty("Profils.Applique", () => Settings.Profiles ? Profiles.Applied ?? "" : "");
            AttachNamedProperty("Profils.NonActif", () => Settings.Profiles && Profiles.NotActive);
            AttachNamedProperty("Profils.Meteo", () => Settings.Profiles ? Profiles.ForWeather ?? "" : "");
            AttachNamedProperty("Profils.AChanger", () => Settings.Profiles && Profiles.ToChange);
            AttachNamedProperty("Profils.Humidite", () => Profiles.Wetness);
            AttachNamedProperty("Profils.Message", () => Settings.Profiles ? Profiles.Message : "");
            // The popup of a first press (what the profile changes, waiting for the second), also for the dashes.
            AttachNamedProperty("Profils.Popup", () => PopupNow != null);
            AttachNamedProperty("Profils.Popup.Titre", () => PopupNow?.Title ?? "");
            AttachNamedProperty("Profils.Popup.Lignes", () => PopupNow is Profiles.PopupView v ? string.Join("\n", v.Drive.Concat(v.Pit).Select(x => x.Label + " " + x.Now + " → " + x.Next)) : "");
            AttachNamedProperty("Profils.Popup.Aide", () => PopupNow?.Help ?? "");
            AttachNamedProperty("Profils.Popup.Confirmer", () => PopupNow?.Confirm ?? false);
            try { popup = ProfilePopup.Start(this); } catch (Exception e) { EnduranceManager.SimHub.Report.Log("popup", e.Message); }
            AttachNamedProperty("Status", () => Status);
            AttachNamedProperty("LapsRecorded", () => laps);
            AttachNamedProperty("Enabled", () => Settings.Enabled);
            // The overlays' figures (Practice.cs), for the Dash Studio overlays (Dashes.cs) and any dashboard.
            AttachNamedProperty("Essais.EnPiste", () => Practice.OnTrack);
            AttachNamedProperty("Essais.EnEssais", () => Practice.InPractice);
            AttachNamedProperty("Essais.EnCourse", () => Practice.InRace);
            AttachNamedProperty("Essais.NonCompte", () => Practice.View.NotCounted);
            AttachNamedProperty("Essais.Couleur", () => Practice.View.Color);
            // The stint length changes while driving (a new strategy): two actions to map to wheel buttons in SimHub
            // (Contrôles et événements), shown in the overlays as « vs 8,33 % (12 t.) ».
            AttachNamedProperty("Essais.ToursParRelais", () => Settings.StintLaps);
            actions.Add("ToursParRelaisPlus", () => Settings.Overlays, (manager, button) => SetStintLaps(Settings.StintLaps + 1));
            actions.Add("ToursParRelaisMoins", () => Settings.Overlays, (manager, button) => SetStintLaps(Settings.StintLaps - 1));
            actions.Add("CockpitLancer", () => Settings.Displays?.Any(a => !string.IsNullOrEmpty(a.Monitor)) == true, (manager, button) => CockpitAction(true));
            actions.Add("CockpitFermer", () => Settings.Displays?.Any(a => !string.IsNullOrEmpty(a.Monitor)) == true, (manager, button) => CockpitAction(false));
            // Independent wall actions, available even before assignment so the pilot can bind them.
            actions.Add("MurLancer", () => true, (manager, button) => Displays?.FromButton(true, "wall"));
            actions.Add("MurFermer", () => true, (manager, button) => Displays?.FromButton(false, "wall"));
            actions.Add("MurBasculer", () => true, (manager, button) => Displays?.ToggleWallFromButton());
            if (BuildEdition.Developer)
            {
                actions.Add("DashLancer", () => true, (manager, button) => Displays?.FromButton(true, "dash"));
                actions.Add("DashFermer", () => true, (manager, button) => Displays?.FromButton(false, "dash"));
                actions.Add("DashBasculer", () => true, (manager, button) => Displays?.ToggleDashFromButton());
            }
            actions.Sync();
            // The dashes' own buttons A and B, that pilots already have on their wheel, do the same while the overlays show
            // (practice or race, car on track): A one lap more, B one lap less.
            pluginManager.InputToActionTriggered += DashButton;
            foreach (var (name, block) in new (string, Func<PracticeView, PracticeView.Block>)[] { ("Tour", view => view.Lap), ("Energie", view => view.Energy), ("Usure", view => view.Wear) })
            {
                string at = "Essais." + name + ".";
                AttachNamedProperty(at + "Titre", () => block(Practice.View).Title);
                AttachNamedProperty(at + "Valeur", () => block(Practice.View).Value);
                AttachNamedProperty(at + "Ecart", () => block(Practice.View).Delta);
                AttachNamedProperty(at + "EcartCouleur", () => block(Practice.View).DeltaColor);
                AttachNamedProperty(at + "Vise", () => block(Practice.View).Target);
                AttachNamedProperty(at + "Moi", () => block(Practice.View).Me);
                AttachNamedProperty(at + "MoiCouleur", () => block(Practice.View).MeColor);
                AttachNamedProperty(at + "Equipe", () => block(Practice.View).Team);
                AttachNamedProperty(at + "Meilleur", () => block(Practice.View).Best);
                AttachNamedProperty(at + "MeilleurCouleur", () => Practice.Violet);
                AttachNamedProperty(at + "Nombre", () => block(Practice.View).Number);
                AttachNamedProperty(at + "ViseNombre", () => block(Practice.View).TargetNumber);
            }
            // The race figures (EnduranceManagerPlugin.Course.…), for any dashboard.
            foreach (var (name, get) in Course.Properties) this.AttachDelegate(name, () => { courseSeen.Seen(); return get(Course.View); });
            foreach (var (name, get) in BlackBoxPages.Properties()) this.AttachDelegate(name, blackBoxSeen.Wrap(get));
            // Which screens read the plugin now, to check in SimHub's property list that a closed one costs nothing.
            AttachNamedProperty("Ecrans", () => string.Join(", ", new[] { courseSeen.Now ? "chiffres" : null, blackBoxSeen.Now ? "black box" : null, wallSeen.Now ? "mur" : null }.Where(x => x != null)));
            // What LMU Drive reads of the car and the session (Telemetry.cs, plugin 2.5), from the last reading.
            foreach (var (name, get) in Telemetry.Properties) this.AttachDelegate(name, () => latest is Sample s ? get(s) : null);
            foreach (var (name, get) in SessionReview.Properties) this.AttachDelegate(name, () => latest is Sample ? get(review.View) : null);
            AttachNamedProperty("StreamDeck.PitRequestState", () => Telemetry.PitRequestStateFromScoring(deckPitScoring));
            AttachNamedProperty("StreamDeck.PitScoringRaw", () => deckPitScoring);
            // The PIT key's look and its time (DeckStop.cs, Nathan 27/12/2026).
            AttachNamedProperty("StreamDeck.PitKeyState", () => { courseSeen.Seen(); return deckPitScoring < 0 ? DeckStop.Unknown : deckStop.State; });
            AttachNamedProperty("StreamDeck.PitKeyTime", () => { courseSeen.Seen(); return deckPitScoring < 0 ? null : deckStop.Time; });
            AttachNamedProperty("StreamDeck.WiperState", () => latest is Sample s && s.Wipers >= 0 && s.Wipers <= 3 ? s.Wipers : -1);
            AttachNamedProperty("StreamDeck.RegenLevelText", () =>
            {
                deckRegenSeen.Seen();
                return latest is Sample s && s.MotorState > 0 ? GameApi.RegenText(Game.DeckRegenLevel(GameApi.RegenKey(s)), s.MotorMapMax) : "—";
            });
            AttachNamedProperty("StreamDeck.RegenLevel", () => latest is Sample s && s.MotorState > 0 ? Game.DeckRegenLevel(GameApi.RegenKey(s)) : null);
            // Baseline read from LMU, then estimated from the observed EM command stream.
            AttachNamedProperty("StreamDeck.RegenSource", () => latest is Sample s && s.MotorState > 0 && Game.DeckRegen is GameApi.RegenReading r && r.Key == GameApi.RegenKey(s)
                ? "estimé · lecture stands " + r.At.ToString("HH:mm") : "");
            AttachNamedProperty("StreamDeck.Penalty.Type", () => Settings.CommandsOn && GameState == "track" ? penalties.View.Type : "—");
            AttachNamedProperty("StreamDeck.Penalty.Text", () => Settings.CommandsOn && GameState == "track" ? penalties.View.Text : "—");
            AttachNamedProperty("StreamDeck.Penalty.Pending", () => Settings.CommandsOn && GameState == "track" && penalties.View.Pending);
            AttachNamedProperty("StreamDeck.Penalty.EstimatedLaps", () => Settings.CommandsOn && GameState == "track" ? penalties.View.EstimatedLaps ?? -1 : -1);
            // Stream Deck « Pneus neufs » key (Nathan, 26/12/2026): the sets left as the black box shows them, red under 4.
            AttachNamedProperty("StreamDeck.PneusNeufs", () => { courseSeen.Seen(); return BlackBoxPages.LimitedNewSets(Course.View, latest is Sample s ? s.Session : 0) is int k ? k.ToString(System.Globalization.CultureInfo.InvariantCulture) : "∞"; });
            AttachNamedProperty("StreamDeck.PneusNeufsBas", () => { courseSeen.Seen(); return BlackBoxPages.LimitedNewSets(Course.View, latest is Sample s ? s.Session : 0) is int k && k < 4; });
            // « GARDER M »: the compound on the car, shown on a wheel the menu keeps (Nathan, 27/12/2026).
            string[] deckCorners = { "AVG", "AVD", "ARG", "ARD" };
            for (int corner = 0; corner < 4; corner++)
            {
                int wheel = corner;
                AttachNamedProperty("StreamDeck.Pneus." + deckCorners[wheel] + ".GommeMontee", () => BlackBoxPages.MountedLetter(latest, wheel));
            }
            // « SUR 11 » under each on-track setting of the Stream Deck: the car's maximum, -1 when unknown (Nathan, 27/12/2026).
            AttachNamedProperty("StreamDeck.Max.TC", () => latest is Sample s ? s.TCMax : -1);
            AttachNamedProperty("StreamDeck.Max.TCCut", () => latest is Sample s ? s.TCCutMax : -1);
            AttachNamedProperty("StreamDeck.Max.TCSlip", () => latest is Sample s ? s.TCSlipMax : -1);
            AttachNamedProperty("StreamDeck.Max.ABS", () => latest is Sample s ? s.ABSMax : -1);
            AttachNamedProperty("StreamDeck.Max.Migration", () => latest is Sample s ? s.MigrationMax : -1);
            AttachNamedProperty("StreamDeck.Max.ArbAV", () => latest is Sample s ? s.AntiSwayFrontMax : -1);
            AttachNamedProperty("StreamDeck.Max.ArbAR", () => latest is Sample s ? s.AntiSwayRearMax : -1);
            AttachNamedProperty("Voiture.TourOptimal", () => Computed.Optimal);
            AttachNamedProperty("Voiture.TourPrevu", () => Computed.Predicted);
            AttachNamedProperty("Voiture.ChocsRelais", () => Computed.Impacts);
            AttachNamedProperty("Voiture.BlocagesDernierTour", () => Computed.LockupsLastLap);
            AttachNamedProperty("Voiture.PlacePrevue", () => Computed.PredictedPlace);
            AttachNamedProperty("Voiture.Sortie.TempsPerdu", () => Computed.RejoinLoss);
            AttachNamedProperty("Voiture.Sortie.Place", () => Computed.RejoinPlace);
            AttachNamedProperty("Voiture.Sortie.EcartDevant", () => Computed.RejoinAhead);
            AttachNamedProperty("Voiture.Sortie.VoitureDevant", () => Computed.RejoinAheadCar);
            AttachNamedProperty("Voiture.Sortie.EcartDerriere", () => Computed.RejoinBehind);
            AttachNamedProperty("Voiture.Sortie.VoitureDerriere", () => Computed.RejoinBehindCar);
            AttachNamedProperty("Voiture.MicroSecteurs.Optimal", () => Computed.MicroOptimal);
            for (int k = 0; k < Computed.Micro; k++) { int part = k; AttachNamedProperty("Voiture.MicroSecteurs.Ecart" + (part + 1), () => Computed.MicroDelta[part]); }
            running = true;
            // Below the game and SimHub: when the PC is busy, these threads wait, never the game.
            reader = new Thread(ReadGame) { IsBackground = true, Name = "EnduranceManager.Read", Priority = ThreadPriority.BelowNormal };
            sender = new Thread(SendLoop) { IsBackground = true, Name = "EnduranceManager.Send", Priority = ThreadPriority.Lowest };
            reader.Start();
            sender.Start();
            // The overlays « Endurance Manager · Bandeau » and « · Colonne » in Dash Studio's templates.
            ThreadPool.QueueUserWorkItem(_ => Dashes.Install(home));
            // The engine knows from us whether LMU runs (our reading of its memory) and gets each pit menu we read.
            // Also for Réglages voiture en course alone: its clicks go through the engine (Profiles.Reach).
            Commands.RegenStep = direction => { if (CockpitOnTrack && latest is Sample s) Game.StepRegen(GameApi.RegenKey(s), direction); };
            if (Settings.CommandsOn || Settings.Profiles) Commands.Start(pluginManager, GetType().Assembly.GetName().Version.ToString(3), () => GameState != "closed");
            Menu.Shared = Commands.Offer;
            EnduranceManager.SimHub.Report.State("commandes", Commands.Status);
            // Updates: checked in the background; announced only inside the plugin screen.
            Updater.Tidy(home);
            updateTimer = new Timer(_ => UpdateTick(), null, 8000, 30000);
            Displays?.AutoStart();
            // Once, a minute after start (the Control Mapper is loaded by then): does this SimHub still have what the
            // maintenance tools write (MapperShape.cs)? Only noted; each tool checks again before changing anything.
            if (Settings.CommandsOn || Settings.Profiles)
                mapperCheck = new Timer(_ =>
                {
                    try { System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try { string shape = MapperShape.Check(Repartir.Mapper(this)); if (shape != null) ErrorJournal.Note("control mapper", shape); }
                        catch (Exception e) { EnduranceManager.SimHub.Report.Error("Vérification Control Mapper", e); }
                    })); }
                    catch (Exception e) { EnduranceManager.SimHub.Report.Error("Vérification Control Mapper", e); }
                }, null, 60000, Timeout.Infinite);
        }
        Timer mapperCheck;

        Timer updateTimer;
        // Notifications belong to the embedded plugin page, never a separate Windows window.
        public volatile string DismissedUpdate;
        void UpdateTick()
        {
            try { updater.Check(Link); }
            catch (Exception e) { EnduranceManager.SimHub.Report.Error("Mise à jour", e); }
        }

        // « Voir » in the update window: the plugin's screen opens that page (index.html reads Go), SimHub comes to the front.
        public int GoCount;
        public string GoPage;
        public void See(string page)
        {
            GoPage = page;
            GoCount++;
            UpdateWindow.Close();
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                var main = System.Windows.Application.Current.MainWindow;
                if (main == null) return;
                if (main.WindowState == System.Windows.WindowState.Minimized) main.WindowState = System.Windows.WindowState.Normal;
                main.Activate();
            }));
        }

        // The plugin's screen without SimHub (tests/Preview, the pictures of the screen made on GitHub): what Init makes,
        // without SimHub's settings, properties or game reading.
        public void Preview(Settings settings)
        {
            Settings = settings;
            try { Rotary.Configure(Settings.Rotaries); } catch (Exception failure) { Report.Error("Plugin.Rotaries", failure); }
            home = Path.Combine(Path.GetTempPath(), "EnduranceManagerPreview");
            Directory.CreateDirectory(home);
            uploader = new Uploader(home);
            updater = new Updater(home);
            Wire();
            wall = new Wall();
            Profiles = new Profiles(home, () => null, () => PluginManager, () => Settings.Profiles);
            MakeServer();
        }

        // The site's real answers (LinkCheck.cs): the link's state, the reports' and sessions' destination, and the live
        // sharing given a code only while the site has not refused it.
        public LinkCheck LinkCheck { get; private set; }
        void Wire()
        {
            LinkCheck = new LinkCheck();
            uploader.Heard = LinkCheck.Heard;
            EnduranceManager.SimHub.Report.Heard = LinkCheck.Heard;
            EnduranceManager.SimHub.Report.Destination = () => Link;
            EnduranceManager.SimHub.Report.Migrate();
            live = new LiveShare(() =>
            {
                var link = Link;
                string state = LinkCheck.For(link).State;
                return state == LinkCheck.Refused || state == LinkCheck.Forbidden ? null : link;
            });
        }

        ScreenApi screenApi;
        public ScreenApi ScreenApi => screenApi;
        readonly DisplayBrightness brightness = new DisplayBrightness();
        public int Brightness => brightness.Read(Settings.AdaptiveBrightness, Settings.FixedBrightness, Settings.MinimumBrightness,
            GameState == "track" ? api.CurrentLight() : null);
        public void SaveDisplayLayout(Newtonsoft.Json.Linq.JObject layout)
        {
            var clean = new Newtonsoft.Json.Linq.JObject();
            if (layout != null)
            {
                if (layout.Count > 16) throw new ArgumentException("Trop d'écrans.");
                foreach (var p in layout.Properties())
                {
                    var o = p.Value as Newtonsoft.Json.Linq.JObject;
                    if (p.Name.Length == 0 || p.Name.Length > 128 || o?["x"]?.Type != Newtonsoft.Json.Linq.JTokenType.Integer || o["y"]?.Type != Newtonsoft.Json.Linq.JTokenType.Integer) throw new ArgumentException("Plan des écrans invalide.");
                    long x = (long)o["x"], y = (long)o["y"];
                    if (Math.Abs(x) > 100000 || Math.Abs(y) > 100000) throw new ArgumentException("Plan des écrans invalide.");
                    clean[p.Name] = new Newtonsoft.Json.Linq.JObject { ["x"] = x, ["y"] = y };
                }
            }
            var old = Settings.DisplayLayout;
            Settings.DisplayLayout = clean.Count == 0 ? "" : clean.ToString(Newtonsoft.Json.Formatting.None);
            try { this.SaveCommonSettings("GeneralSettings", Settings); }
            catch { Settings.DisplayLayout = old; throw; }
        }

        public void SaveBrightness(bool adaptive, int fixedLevel, int minimum)
        {
            if (fixedLevel < 20 || fixedLevel > 100 || minimum < 40 || minimum > 100) throw new ArgumentException("Luminosité hors limites.");
            var old = (Settings.AdaptiveBrightness, Settings.FixedBrightness, Settings.MinimumBrightness);
            Settings.AdaptiveBrightness = adaptive; Settings.FixedBrightness = fixedLevel; Settings.MinimumBrightness = minimum;
            try { this.SaveCommonSettings("GeneralSettings", Settings); }
            catch { Settings.AdaptiveBrightness = old.Item1; Settings.FixedBrightness = old.Item2; Settings.MinimumBrightness = old.Item3; throw; }
        }

        void MakeServer()
        {
            screenApi = new ScreenApi(this);
            wallServer = new WallServer(() => { wallSeen.Seen(); return new { vue = wall.View, setup = api?.Setup, profil = Settings.Profiles ? Profiles?.Active : null, brightness = Brightness }; }, (x, y, w, h) =>
            {
                if (Settings.MurX == x && Settings.MurY == y && Settings.MurW == w && Settings.MurH == h) return;
                Settings.MurX = x; Settings.MurY = y; Settings.MurW = w; Settings.MurH = h;
                this.SaveCommonSettings("GeneralSettings", Settings);
            }, query => screenApi.State(query), body => screenApi.Act(body), () => { wallSeen.Seen(); return wallTraffic; }, () => { dashSeen.Seen(); return new { vue = wall.LastError == null ? wall.View : null, traffic = dashTrafficFrame, compatibility = Lmu.State.ToString() }; }, () => { dashSeen.Seen(); dashFastSeen.Seen(); return dashFastFrame; }) { Key = Settings.WallKey };
        }

        // The profiles' popup on screen now, or null.
        Profiles.PopupView PopupNow => Settings.Profiles && Profiles?.Popup is Profiles.PopupView v && DateTime.UtcNow < v.Until ? v : null;
        ProfilePopup popup;
        // « Placer le popup » on the profiles' tab.
        public void PlacePopup() => popup?.Place();

        public void End(PluginManager pluginManager)
        {
            FineTimer(false);
#if EM_DEV
            GuidedBenchmark.Shared.Shutdown();
#endif
            try { Displays?.Stop(); } catch (Exception e) { EnduranceManager.SimHub.Report.Error("Fermeture affichages", e); }
            RotaryCapture.Cancel();
            try { if (rotaryPressHandler != null) rotaryPressEvent?.RemoveEventHandler(pluginManager, rotaryPressHandler); } catch { }
            rotaryPressHandler = null;
            running = false;
            updateTimer?.Dispose();
            mapperCheck?.Dispose();
            try { popup?.Stop(); } catch { }
            try { wallServer?.Stop(); } catch { }
            live?.Stop();
            standings?.Stop();
            pluginManager.InputToActionTriggered -= DashButton;
            blackBoxRoles?.Stop();
            profileRoles?.Stop();
            wallRoles?.Stop();
            dashRoles?.Stop();
            Commands.End(pluginManager);

            EnduranceManager.SimHub.Report.Close("SimHub fermé", Modules());
            this.SaveCommonSettings("GeneralSettings", Settings);
            Tape.Stop();
            // Let the reader finish before draining the dedicated capture worker.
            reader?.Join(3000);
#if EM_DEV
            PitSpatialRoute.FlushProgress();
#endif
        }

        // SimHub calls this sixty times a second; the plugin reads the game on its own thread, ten times a second (our car
        // thirty times while a teammate watches the wall).
        public void DataUpdate(PluginManager pluginManager, ref GameData data)
        {
            long commandsPerf=Perf.Begin();
            Commands.DataUpdate(pluginManager, ref data);
            Perf.End("SimHub · DataUpdate commandes",commandsPerf);
            if (!BuildEdition.Developer || !dashFastSeen.Now || data == null || !data.GameRunning || data.GameInMenu ||
                data.GamePaused || !string.Equals(data.GameName, "LMU", StringComparison.OrdinalIgnoreCase) ||
                !(latest is Sample shiftCar) || shiftCar.Garage || shiftCar.InPits || shiftCar.PitLimiter)
                dashShiftReading = null;
            else
            {
                var shiftNow = DateTime.UtcNow;
                if ((shiftNow - dashShiftProbeAt).TotalMilliseconds >= 50)
                {
                    dashShiftProbeAt = shiftNow;
                    ReadDashShift(pluginManager.GetPropertyValue, shiftCar, shiftNow);
                }
            }
            // Sample SimHub only during a live LMU hybrid session; at most four times a second.
            if (data == null || !data.GameRunning || data.GameInMenu || data.GamePaused ||
                !string.Equals(data.GameName, "LMU", StringComparison.OrdinalIgnoreCase) ||
                !(latest is Sample batteryCar) || batteryCar.MotorState < 1 || batteryCar.MotorState > 3)
                simHubBattery = null;
            else
            {
                var now = DateTime.UtcNow;
                if ((now - batteryProbeAt).TotalMilliseconds >= 250)
                {
                    batteryProbeAt = now;
                    long batteryPerf=Perf.Begin();
                    simHubBattery = HybridTelemetry.Read(pluginManager.GetPropertyValue, now);
                    Perf.End("SimHub · secours batterie",batteryPerf);
                }
            }
            if (RotaryCapture.Pending) RotaryCapture.Tick(pluginManager.GetPropertyValue, DateTimeOffset.UtcNow);
            if (Settings.Rotaries?.Length > 0)
            {
                long started = Perf.Begin();
                try { Rotary.Tick(pluginManager.GetPropertyValue, DateTimeOffset.UtcNow, System.Diagnostics.Stopwatch.GetTimestamp()); }
                finally { Perf.End("Rotary · lecture des entrées SimHub", started); }
            }
        }

        // Reuse the existing SimHub InputPressed event signature (BlackBoxRoles.cs).
        // Do not consume an input or subscribe to Control Mapper output roles.
        void ListenRotaryInput(PluginManager manager)
        {
            try
            {
                rotaryPressEvent = manager.GetType().GetEvent("InputPressed");
                if (rotaryPressEvent == null) return;
                var method = GetType().GetMethod(nameof(OnRotaryPress), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var handler = Delegate.CreateDelegate(rotaryPressEvent.EventHandlerType, this, method);
                rotaryPressEvent.AddEventHandler(manager, handler);
                rotaryPressHandler = handler;
            }
            catch (Exception e) { EnduranceManager.SimHub.Report.Error("Rotary input", e); }
        }

        bool OnRotaryPress(string input)
        {
            if (RotaryCapture.Pending) RotaryCapture.Press(input, DateTimeOffset.UtcNow);
            return false;
        }

        void CockpitAction(bool launch)
        {
            Displays?.FromButton(launch);
        }

        public void SaveDisplays(DisplayAssignment[] requested)
        {
            var previous = Settings.Displays;
            Settings.Displays = DisplayManager.Validate(requested);
            try { this.SaveCommonSettings("GeneralSettings", Settings); }
            catch { Settings.Displays = previous; throw; }
            actions?.Sync();
        }

        public void SaveRotaries(RotaryConfig[] requested)
        {
            var next = RotaryInputs.Copy(requested);
            var previous = Settings.Rotaries;
            Settings.Rotaries = next;
            try { this.SaveCommonSettings("GeneralSettings", Settings); }
            catch { Settings.Rotaries = previous; throw; }
            Rotary.Configure(next);
            RotaryCapture.Cancel();
        }

        // The screen SimHub shows (Guide.cs): the page src/ecran/ when WebView2 is there, else the WPF screen.
        public Shell Shell;
        public System.Windows.Controls.Control GetWPFSettingsControl(PluginManager pluginManager) => Shell = new Shell(this);

        // A module « Avec mon équipe » is on: the site is used (no switch of its own any more).
        public bool TeamOn => Settings.Enabled || Settings.Share || Settings.Report;
        // The team's site, when a team module is on and a code is saved: everything that talks to the site goes through it.
        public LinkCode Link => TeamOn ? LinkCode.ParseCached(Settings.Code) : null;

        // The production site's code for publishing circuits (DEV, Collecte): only a code of the production site itself.
        public LinkCode ProductionLink
        {
            get { var code = LinkCode.Parse(Settings.ProductionCode); return code != null && code.Origin == UpdateTrust.StableSite ? code : null; }
        }
        public void SaveProductionCode(string code)
        {
            Settings.ProductionCode = code?.Trim() ?? "";
            this.SaveCommonSettings("GeneralSettings", Settings);
        }

        public void SaveCode(string code)
        {
            Settings.Code = code?.Trim() ?? "";
            this.SaveCommonSettings("GeneralSettings", Settings);
            uploader.Reset();
            // A new code: the old connection closes at once, and the new code is checked with the site, aside.
            live?.LinkChanged();
            LinkCheck?.Changed(Link);
        }

        // A module's switch on its tab.
        public void SetModule(Action<Settings> change)
        {
            change(Settings);
            this.SaveCommonSettings("GeneralSettings", Settings);
            actions?.Sync();
            EnduranceManager.SimHub.Report.On = Settings.Report;
            EnduranceManager.SimHub.Report.State("modules", Newtonsoft.Json.JsonConvert.SerializeObject(Modules()));
        }

        // Which modules are on, for the test reports.
        // LMU's session number as a name, for the Mesure avancée only.
        static string SessionName(int n) => n == 0 ? "journée de test" : n <= 4 ? "essais " + n : n <= 8 ? "qualifications " + (n - 4) : n == 9 ? "warm-up" : n <= 13 ? "course " + (n - 9) : "séance " + n;

        // SimHub's window and the plugin's screen, read on SimHub's thread (BeginInvoke: the measure never waits for it)
        // every second while the Mesure avancée runs; the value read the previous second is the one counted.
        volatile string windowState = "?", screenState = "?";
        int windowAsked;
        void WatchWindow()
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null || Interlocked.Exchange(ref windowAsked, 1) == 1) return;
            dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    var main = System.Windows.Application.Current?.MainWindow;
                    windowState = main == null ? "?" : main.WindowState == System.Windows.WindowState.Minimized ? "réduite" : main.IsActive ? "au premier plan" : "ouverte, pas au premier plan";
                    var page = Shell?.Page;
                    screenState = Shell == null || !Shell.IsVisible ? "pas affiché (autre page de SimHub)" : page is System.Windows.FrameworkElement shown && shown.GetType().Name.Contains("WebView") ? "page web affichée" : "écran WPF affiché";
                }
                catch { }
                finally { windowAsked = 0; }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        public object Modules() => new
        {
            equipe = TeamOn, lie = Link != null, fiches = Settings.Enabled, partage = Settings.Share, mur = Settings.Wall, overlays = Settings.Overlays,
            course = CourseOn, profils = Settings.Profiles, commandes = Settings.CommandsOn, retours = Settings.Report,
        };

        // « Signaler un problème » on the Aide au développement tab.
        public void Signal(string note) => EnduranceManager.SimHub.Report.Signal(note, Modules());

        // The recorder's switch (Tape.cs): never saved, a new SimHub run starts without recording.
        public void SetRecording(bool on)
        {
            if (on && BuildEdition.Developer) Tape.Start(GetType().Assembly.GetName().Version.ToString(3));
            else Tape.Stop();
        }

        // The mur des stands switch (solo, Wall.cs): off, the dash is emptied.
        public void SetWall(bool on)
        {
            Settings.Wall = on;
            // Off: the page leaves the network but stays on this PC for the plugin's screen.
            if (!on) { Displays?.Close("wall"); wall.Clear(); }
            wallServer?.Start(on);
            this.SaveCommonSettings("GeneralSettings", Settings);
        }

        // The live sharing switch (mur des stands): off, nothing more leaves for the team's pit wall.
        public void SetShare(bool share)
        {
            Settings.Share = share;
            this.SaveCommonSettings("GeneralSettings", Settings);
            LinkCheck?.Tick(Link);
        }

        void DashButton(string input, string action)
        {
            if (!Practice.InPractice && !Practice.InRace) return;
            if (action == "GraphicalDashPlugin.ActionA") SetStintLaps(Settings.StintLaps + 1);
            else if (action == "GraphicalDashPlugin.ActionB") SetStintLaps(Settings.StintLaps - 1);
        }

        // The overlays' stint length, from the plugin's screen.
        public void SetStintLaps(int laps)
        {
            Settings.StintLaps = Math.Max(1, Math.Min(60, laps));
            this.SaveCommonSettings("GeneralSettings", Settings);
        }

        // The switch on the plugin's screen. Turned off while driving, the laps already done are kept.
        public void SetEnabled(bool enabled)
        {
            Settings.Enabled = enabled;
            this.SaveCommonSettings("GeneralSettings", Settings);
            LinkCheck?.Tick(Link);
        }

        void ReadGame()
        {
            LinkCode sessionDestination = null;
            var recorder = new Recorder(() => DateTime.Now, session =>
            {
                laps += session.Laps.Count;
                LastSession = $"{DateTime.Now:dd/MM HH:mm} · {session.Track} · {session.Laps.Count} tours · {session.Stops.Count} arrêt{(session.Stops.Count > 1 ? "s" : "")}";
                // The game's service times and forecast for this car, read while the pilot drove.
                session.Service = api.Service;
                session.Game = api.Game;
                // Télémétrie Mémo off: the session is not kept (the other modules still read the game).
                // A session that took one reading of a game version not verified: nothing of it reaches the site (LmuGuard.cs),
                // whatever the version is when it ends.
                if (Settings.Enabled && !session.Unverified) try { uploader.Save(session, sessionDestination); }
                catch (Exception e) { EnduranceManager.SimHub.Report.Error("Synchronisation mémo", e); }
            }, () => api.Setup, api.CurrentLight);
            var buffer = new byte[LmuMemory.Size];
            // Three failures in a row (3 s): the race figures are emptied rather than left as they were.
            int courseErrors = 0;
            while (running)
            {
                if (!Reading)
                {
                    deckPitScoring = -1;
                    Game.ClearDeckRegen();
                    regenSchedule.Reset();
                    GameState = "paused";
                    Stale();
                    penalties.Reset();
                    recorder.Flush();
                    Thread.Sleep(1000);
                    continue;
                }
                MemoryMappedFile memory = null;
                bool refused = false;
                try { memory = MemoryMappedFile.OpenExisting(LmuMemory.Name, MemoryMappedFileRights.Read); }
                catch (FileNotFoundException) { Lmu.Closed(); }
                catch (Exception e) { refused = true; Lmu.Inaccessible(e.GetType().Name); EnduranceManager.SimHub.Report.Error("Mémoire LMU", e); }
                if (memory == null)
                {
                    // The game is closed: the session is over, send it now.
                    deckPitScoring = -1;
                    Game.ClearDeckRegen();
                    regenSchedule.Reset();
                    Stale();
                    GameState = refused ? "unreadable" : "closed";
                    penalties.Reset();
                    Practice.Hide();
                    recorder.Flush();
                    Thread.Sleep(5000);
                    continue;
                }
                try
                {
                    using (memory)
                    using (var view = memory.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                    {
                        // Shorter than what we read: another layout. Never read, looked at again 5 s later.
                        if (view.Capacity < LmuMemory.Size)
                        {
                            Lmu.TooShort(view.Capacity);
                            Stale(); GameState = "unreadable";
                            recorder.Flush();
                            Thread.Sleep(5000);
                            continue;
                        }
                        Lmu.Connected();
                        hybridTelemetry.Reset(); simHubBattery = null;
                        var clock = new LmuClock();
                        bool linked = false;
                        for (int misses = 0, tick = 0; running && Reading && misses < 600; tick++)
                        {
                            // What is wanted now: the modules on, and among them the screens open (Watched.cs). A module
                            // off or a screen closed costs nothing. The team's code is looked at once a second.
                            bool blackBox = Settings.CommandsOn && blackBoxSeen.Now;
                            bool standsShown = blackBox && BlackBoxPages.Page == BlackBoxPages.Stands;
                            bool murLocal = (Settings.Wall && wallSeen.Now) || (BuildEdition.Developer && dashSeen.Now);
                            // The Stream Deck alone (Black box sur boutons on, overlays and wall off) reads the race figures too:
                            // its energy key (laps) and « Minimum » need them (PR #81).
                            bool deck = Settings.CommandsOn && courseSeen.Now;
                            bool course = (CourseOn && courseSeen.Now) || deck || blackBox || murLocal;
                            bool dashFast = BuildEdition.Developer && dashFastSeen.Now;
                            courseWanted = course;
                            if (tick % 10 == 0) linked = Settings.Share && Link != null;
                            long dashCycleStart = dashFast ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                            long perfTick = Perf.Begin(), perfPart = perfTick;
                            if (perfTick != 0) Perf.NameThread("lecture du jeu");
                            // A copy the game kept writing into is never read: skipped like a refused reading.
                            bool stable = Copy(view, buffer);
                            // The session recorder for the tests (Tape.cs), while its switch is on.
                            if (stable) Tape.Frame(buffer);
                            Sample sample = default;
                            bool ok = stable && LmuMemory.Read(buffer, out sample);
                            bool usable;
                            if (stable) usable = Lmu.Check(buffer, ok, sample);
                            else { Lmu.Unstable(); usable = false; }
                            Perf.End("1 mémoire LMU", perfPart);
                            // A bad reading or a few (up to 1 s): nothing is fed, nothing is cleared, the last image stays,
                            // the next one decides.
                            if (Lmu.Passing) { Thread.Sleep(100); continue; }
                            if (!usable) ok = false;
                            // Decided on the reading just checked: driving data of a verified version, in a session that
                            // never took an unverified one.
                            bool share = Settings.Share && linked && Lmu.Trusted && recorder.Current?.Unverified != true;
                            // The game's clock stopped (paused, crashed or closed while on track): not driving. After a
                            // minute the memory is let go and the session written, so nothing is lost on a crash.
                            bool driving = clock.Driving(ok, sample, out bool stale);
                            if (ok)
                            {
                                Game.ObserveRegen(sample);
                                if (sample.Garage) regenSchedule.Reset();
                                sample.RegenSettingLevel = Game.DeckRegenLevel(GameApi.RegenKey(sample));
                            }
                            FineTimer(dashFast && driving);
                            if (dashFast && driving && !sample.Garage) DashPublish(sample, buffer);
                            else if (dashFastFrame != null) { dashFastFrame = null; dashFastEt = double.NaN; wallServer?.DashPulse(); }
                            if (driving) { hybridTelemetry.Apply(ref sample, simHubBattery, DateTime.UtcNow); if (course) sample.WheelCompounds = api.WheelCompounds(sample); }
                            else { hybridTelemetry.Reset(); simHubBattery = null; }
                            var previousSession = recorder.Current;
                            recorder.Feed(sample, driving, Lmu.Trusted);
                            if (!ReferenceEquals(previousSession, recorder.Current))
                            {
                                sessionDestination = Link;
                                // Another session: the game's answers of the one before are not its answers.
                                if (previousSession != null) Game.Forget();
                                if (recorder.Current?.Unverified == true) share = false;
                            }
                            review.Update(driving ? (Sample?)sample : null, recorder.Current);
                            if (driving && course && latest is Sample damageBefore &&
                                damageBefore.Id == sample.Id && damageBefore.Car == sample.Car && damageBefore.Track == sample.Track &&
                                damageBefore.Session == sample.Session && sample.ET >= damageBefore.ET)
                            {
                                bool impact = sample.ImpactET > damageBefore.ImpactET && sample.ImpactForce > 0;
                                bool repair = damageBefore.Detached && !sample.Detached ||
                                    (damageBefore.Dents?.Length == 8 && sample.Dents?.Length == 8 &&
                                    Enumerable.Range(0, 8).Any(i => damageBefore.Dents[i] >= 0 && damageBefore.Dents[i] <= 2 &&
                                        sample.Dents[i] >= 0 && sample.Dents[i] < damageBefore.Dents[i]));
                                bool serviceExit = damageBefore.InPits && !damageBefore.Garage && damageBefore.PitStateScoring == 3 && sample.PitStateScoring != 3;
                                if (impact || repair || serviceExit) Game.RequestConditionRefresh();
                            }
                            latest = driving ? (object)sample : null;
                            int pitScoring = usable ? LmuMemory.DeckPitScoring(buffer) : -1;
                            deckStop.Observe(pitScoring, sample.Garage, sample.ET, Course.View.EstimateTotal, Course.View.MustComeIn);
                            deckPitScoring = pitScoring;
                            if (ok && Settings.Profiles) Profiles.Seen(sample);
                            // Each car's pit lane and our optimal and predicted lap (Computed.cs), ten times a second, while
                            // the race figures' modules are on or the car is shared with the team (they keep a history:
                            // not stopped with a screen).
                            perfPart = Perf.Begin();
                            if (driving && (CourseOn || share || murLocal)) try { Computed.Update(buffer, sample, recorder.Current); } catch (Exception e) { EnduranceManager.SimHub.Report.Error("Computed", e); }
                            Perf.End("2 calculs (Computed)", perfPart);
                            // The wheel's black box pages (BlackBoxPages.cs), ten times a second while its dash is shown.
                            perfPart = Perf.Begin();
                            if (driving && (blackBox || murLocal)) try { BlackBoxPages.Update(buffer, sample, Course.View, api.Game, murLocal); } catch (Exception e) { EnduranceManager.SimHub.Report.Error("BlackBox", e); }
                            if (driving && (blackBox || murLocal)) Perf.End("3 black box", perfPart);
                            GameState = driving ? "track" : Lmu.Failing ? "unreadable" : "menu";
                            // Not driving for 3 s (left the track, game paused 5 s or stopped, data refused): what showed the
                            // car now stops showing it as current. Once; the next good reading brings it all back.
                            if (stale) Stale();
                            // One successful baseline per garage departure, retry only in the pit/exit window.
                            if (driving && !sample.Garage && regenSchedule.Due(sample.MotorState > 0, sample.InPits, sample.ET, out bool atPitExit) && !Game.RegenBusy)
                            {
                                string regenKey = GameApi.RegenKey(sample);
                                if (Game.TryRegenReadToken(regenKey, out long regenToken))
                                    ThreadPool.QueueUserWorkItem(_ => Game.ReadDeckRegen(regenKey, atPitExit, regenToken));
                            }
                            if (driving && Settings.CommandsOn)
                            {
                                var penaltyLine = standings?.Player;
                                if (penaltyLine != null && DateTime.UtcNow - penaltyLine.ReceivedUtc > TimeSpan.FromSeconds(5)) penaltyLine = null;
                                penalties.Observe(sample, penaltyLine);
                            }
                            else penalties.Reset();
                            // Once a second, the car and the field for the team's mur des stands (with a team code only).
                            perfPart = Perf.Begin();
                            LiveShare.Snapshot sharedFrame=null;
                            if (driving && share) live.Frame(sample);
                            if (driving && share && tick % 10 == 0) sharedFrame=live.OfferShared(buffer, sample, recorder, api, Computed);
                            // Between two, nine quick messages a second: our car's frames and the cars on the map.
                            else if (driving && share) live.Fast(buffer);
                            else if (driving && Settings.Share && !linked && tick % 10 == 0) live.Unlinked();
                            if (driving && share) Perf.End(tick % 10 == 0 ? "4 partage équipe (complet)" : "4 partage équipe (rapide)", perfPart);
                            perfPart = Perf.Begin();
                            // Once a second, the race figures for the dashboards; the pit menu every 2 s, read aside.
                            // Once a second, the mur des stands on this PC (solo, Wall.cs), while it is shown: our own
                            // snapshot, nothing sent.
                            if (BuildEdition.Developer && driving && dashSeen.Now) dashTrafficFrame = dashTrafficTracker.Update(buffer, sample);
                            else if (dashTrafficFrame != null) { dashTrafficFrame = null; dashTrafficTracker.Clear(); }
                            bool pitTrusted = Lmu.Trusted && recorder.Current?.Unverified != true;
                            bool pitCollect = BuildEdition.Developer && Settings.PitCollect && driving && pitTrusted && LiveShare.NeedsPitCollection(buffer, sample, trafficField);
                            if (driving && (murLocal || pitCollect))
                            {
                                var traffic = LiveShare.LocalTraffic(buffer, sample, Course.View?.PitEntryDist, murLocal ? BlackBoxPages.WallRelativeFast : null, trafficField, pitTrusted && Settings.PitCollect);
                                wallTraffic = murLocal ? traffic : null;
                            }
                            else if (wallTraffic != null || trafficField.Cars != null) {wallTraffic = null;trafficField.Clear();}
                            if (driving && murLocal && tick % 10 == 0)
                                try { var snap = live.LocalShared(buffer, sample, recorder, api, Computed,true,sharedFrame,Course.View); if (snap != null) { var field = standings?.FreshWallField(); if (field != null) snap["wallLiveLevels"] = field; var suspension = Game.FreshSuspension(); if (suspension != null) snap["wallSuspension"] = suspension; snap["wallRelative"] = Newtonsoft.Json.Linq.JArray.FromObject(BlackBoxPages.WallRelative()); snap["wallSettings"] = Newtonsoft.Json.Linq.JArray.FromObject(BlackBoxPages.Settings(sample, Course.View)); snap["wallMenu"] = Newtonsoft.Json.Linq.JArray.FromObject(Menu.Items); snap["wallPitEstimate"] = Course.View.EstimateTotal.HasValue ? new Newtonsoft.Json.Linq.JValue(Course.View.EstimateTotal.Value) : Newtonsoft.Json.Linq.JValue.CreateNull(); snap["wallLimitThreshold"] = sample.LimitsPerPoint > 0 && sample.LimitsPerPenalty > 0 ? new Newtonsoft.Json.Linq.JValue((double)sample.LimitsPerPenalty / sample.LimitsPerPoint) : Newtonsoft.Json.Linq.JValue.CreateNull(); var pitLaps = new Newtonsoft.Json.Linq.JObject(); var pitElapsed = new Newtonsoft.Json.Linq.JObject(); foreach (var car in (Newtonsoft.Json.Linq.JArray)snap["field"]) { int id = (int)car[0]; var pit = Computed.Pit(id); if (pit != null && pit.LastEntryLap >= 0) pitLaps[id.ToString()] = pit.LastEntryLap; if (pit != null && pit.InLane && pit.EnterET >= 0 && sample.ET >= pit.EnterET) pitElapsed[id.ToString()] = Math.Round(sample.ET - pit.EnterET,1); } snap["wallPitLaps"] = pitLaps; snap["wallPitElapsed"] = pitElapsed; wall.Local(snap, new object[] { Math.Round(sample.LapDist), Math.Round(sample.Speed, 1), Math.Round(sample.Throttle * 100), Math.Round(sample.BrakePedal * 100), Math.Round(sample.Steer * 100), sample.Gear }); } }
                                catch (Exception e) { EnduranceManager.SimHub.Report.Error("Mur", e); }
                            else if (!driving && (Settings.Wall || (BuildEdition.Developer && dashSeen.Now)) && tick % 10 == 0) wall.Pause();
                            // The mur's inputs at each reading (10 a second), between the full updates.
                            if (driving && murLocal && tick % 10 != 0) wall.Inputs(sample.Speed, sample.Throttle * 100, sample.BrakePedal * 100, sample.Steer * 100, sample.Gear, sample.EngineRpmMax >= 1000 && sample.EngineRpmMax <= 30000 && sample.EngineRpm >= 0 && sample.EngineRpm <= sample.EngineRpmMax * 1.2 ? (double?)sample.EngineRpm : null, !sample.InPits && !double.IsNaN(sample.DeltaBest) && !double.IsInfinity(sample.DeltaBest) ? (double?)sample.DeltaBest : null);
                            if (driving && murLocal) Perf.End(tick % 10 == 0 ? "5 mur local (complet)" : "5 mur local (entrées)", perfPart);
                            perfPart = Perf.Begin();
                            // The race figures while a dash reads them (with their module on) or the black box shows.
                            if (driving && course && tick % 10 == 0) try { Course.Update(buffer, sample, recorder.Current, api.Service, Menu, Game, api.Refuel, standings); courseErrors = 0; } catch (Exception e) { EnduranceManager.SimHub.Report.Error("Course", e); if (++courseErrors == 3) Course.View = new CourseView(); }
                            if (driving && course && tick % 10 == 0) Perf.End("6 chiffres de course", perfPart);
                            // Every half second while the wheel's screen shows « Arrêt aux stands », every 2 s for the
                            // figures. A change from the wheel is read back at once anyway (BlackBox, BlackBoxDash.cs).
                            if (driving && (standsShown ? tick % 5 == 0 : course && tick % 20 == 5) && !Menu.Busy)
                                ThreadPool.QueueUserWorkItem(_ => { Menu.Read(); BlackBox.Update(Menu.Items); });
                            // The game's state, its estimate of the stop and the car's condition, what is due each second
                            // (for the race figures only).
                            if (driving && course && tick % 10 == 7 && !Game.Busy)
                            {
                                bool standing = sample.InPits && sample.Speed < 1;
                                string carKey = LmuApi.TyreKey(sample);
                                ThreadPool.QueueUserWorkItem(_ => { Game.Read(standing, carKey); api.RememberTyreCatalogue(carKey, Game.TyresFor(carKey)); });
                            }
                            // The game's answers not used yet, kept once per SimHub run on track and stopped in the pits.
                            if (driving && tick % 600 == 300) ThreadPool.QueueUserWorkItem(_ => ApiSamples.Take(home, "piste"));
                            if (driving && sample.InPits && sample.Speed < 1 && tick % 50 == 25) ThreadPool.QueueUserWorkItem(_ => ApiSamples.Take(home, "stands"));
                            // Once a second, the overlays' figures, in every session; and the states for the test reports.
                            if (tick % 10 == 0)
                            {
                                if (EnduranceManager.SimHub.Report.On) Watch(driving, tick);
                                perfPart = Perf.Begin();
                                if (driving && Settings.Overlays) try { Practice.Update(sample, recorder.Current, Link, Settings.StintLaps); } catch (Exception e) { EnduranceManager.SimHub.Report.Error("Overlays", e); Practice.Hide(); }
                                else Practice.Hide();
                                if (driving && Settings.Overlays) Perf.End("7 overlay relais", perfPart);
                            }
                            misses = driving ? 0 : misses + 1;
                            // The game's API when the car stands in the pits, at most every 30 s, or in the garage and
                            // menus, every 5 s for the setup being loaded; on track only the daylight, once a minute. Read
                            // aside, so a slow answer never holds up the samples.
                            if (driving && sample.InPits && sample.Speed < 1 && tick % 300 == 0 && !api.Busy)
                            {
                                string compound = sample.FrontCompound;
                                ThreadPool.QueueUserWorkItem(_ => api.Read(compound));
                            }
                            else if (driving && tick % 600 == 0 && !api.Busy) ThreadPool.QueueUserWorkItem(_ => api.ReadLight());
                            // The pit screens answer in the garage too: read there while the service times are still
                            // missing (a short stop or a drive straight back to the garage can fall between two reads).
                            else if (!driving && tick % 50 == 0 && !api.Busy)
                            {
                                string compound = ok ? sample.FrontCompound : null;
                                bool setupOnly = api.Service != null;
                                ThreadPool.QueueUserWorkItem(_ => api.Read(compound, setupOnly));
                            }
                            Perf.Loop(driving, perfTick, driving && Settings.Share && live.Watching);
                            // In between, while a page watches the car: two more readings of it for the wall's curves
                            // (thirty a second), nothing else.
                            // Only the active DEV dash requests the finer local samples. Keep the existing
                            // shared-wall stream cadence and expensive main-loop calculations unchanged.
                            int extras = dashFast && driving ? 5 : 2;
                            // Aim at a 100 ms main-loop period, including the work already done. Never run catch-up bursts.
                            long extraStart = extras == 5 ? dashCycleStart : System.Diagnostics.Stopwatch.GetTimestamp();
                            double extraMs = 100.0 / (extras + 1);
                            for (int extra = 0; extra < extras; extra++)
                            {
                                double elapsed = (System.Diagnostics.Stopwatch.GetTimestamp() - extraStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                                double wait = (extra + 1) * extraMs - elapsed;
                                if (extras == 5 && wait < 0) continue; // a missed slot is discarded, never replayed in a burst
                                Thread.Sleep(extras == 5 ? Math.Max(1, (int)Math.Ceiling(wait)) : 33);
                                bool shareFrame = driving && share && live.Watching && (extras == 2 || extra == 1 || extra == 3);
                                bool dashFrame = driving && dashFast && dashFastSeen.Now;
                                if (!shareFrame && !dashFrame) continue;
                                if (Copy(view, buffer) && LmuMemory.Read(buffer, out var between))
                                {
                                    bool sharedOk = shareFrame && Lmu.Quick(buffer, between);
                                    if (sharedOk) live.Frame(between);
                                    if (dashFrame && !between.Garage && (sharedOk || Lmu.QuickLocal(buffer, between))) DashPublish(between, buffer);
                                }
                                Perf.Extra();
                            }
                            double rest = 100 - (System.Diagnostics.Stopwatch.GetTimestamp() - extraStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                            Thread.Sleep(extras == 5 ? Math.Max(1, (int)Math.Ceiling(rest)) : 34);
                        }
                    }
                }
                // An error here must never close SimHub: the reading starts again a few seconds later.
                catch (Exception e) { Stale(); GameState = "unreadable"; EnduranceManager.SimHub.Report.Error("Lecture du jeu", e); Thread.Sleep(5000); }
                // A minute without driving: the session is over, and the memory is let go so the game can close cleanly.
                deckPitScoring = -1;
                recorder.Flush();
                EnduranceManager.SimHub.Report.Close("fin de séance", Modules());
            }
        }

        // LMU gives nothing usable any more (closed, unreadable, off the track for a while): what showed the car and the
        // session now (Telemetry.*, Stream Deck, Course.*, black box pages, murs, overlays) stops presenting it as current.
        // Unknown, never zero. The histories (laps, consumption, stints, stops, chronos) are kept; the next good reading
        // fills everything again.
        void Stale()
        {
            dashFastFrame = null; dashFastEt = double.NaN; wallServer?.DashPulse(); FineTimer(false);
            dashTrafficFrame = null; dashTrafficTracker.Clear();
            latest = null;
            dashShiftReading = null;
            deckPitScoring = -1;
            Game.ClearDeckRegen();
            regenSchedule.Reset();
            Practice.Hide();
            if (!Course.View.Empty) Course.View = new CourseView();
            BlackBoxPages?.Stale();
            if (wallTraffic != null || trafficField.Cars != null) { wallTraffic = null; trafficField.Clear(); }
            if (Settings.Wall) wall?.Pause();
            Game.Forget();
        }

        // What the test reports note each second when it changes, and the dash's figures every 5 minutes on track.
        void Watch(bool driving, int tick)
        {
            EnduranceManager.SimHub.Report.State("jeu", GameState);
            EnduranceManager.SimHub.Report.State("lecture LMU", Lmu.Summary);
            EnduranceManager.SimHub.Report.State("profils", Settings.Profiles ? $"{Profiles.Car} · actif {Profiles.Active ?? "aucun"} · {Profiles.Message}" : "coupé");
            if (Settings.Share) EnduranceManager.SimHub.Report.State("partage", live.Status);
            if (Settings.Wall) EnduranceManager.SimHub.Report.State("mur", wall.Status);
            EnduranceManager.SimHub.Report.State("commandes", Commands.Status);
            if (driving && tick % 100 == 0)
                try { var data = CompatibilityDiagnostic(); if (data != null) EnduranceManager.SimHub.Report.Log("comparaison SimHub", Newtonsoft.Json.JsonConvert.SerializeObject(data)); }
                catch (Exception e) { EnduranceManager.SimHub.Report.Error("Diagnostic SimHub", e); }
            if (driving && tick % 3000 == 0)
                try
                {
                    var values = new List<KeyValuePair<string, object>>();
                    if (CourseOn) foreach (var (name, get) in Course.Properties) values.Add(new KeyValuePair<string, object>(name, get(Course.View)));
                    EnduranceManager.SimHub.Report.Figures(values);
                }
                catch (Exception e) { EnduranceManager.SimHub.Report.Error("Chiffres", e); }
        }

        // On demand (copy diagnostic) or in the existing opt-in development report only.
        // The relative rows belong to the local wall when it is shown, not to the team's site feed.
        internal object CompatibilityDiagnostic()
        {
            if (!(latest is Sample s) || GameState != "track") return null;
            var view = wall.View;
            return new {
                elapsed = SimHubDiagnostics.Numeric(s.ET), lap = s.LapsDone,
                battery = Telemetry.BatteryPercent(s), nativeBattery = Telemetry.NativeBatteryPercent(s),
                batterySource = Telemetry.BatterySource(s), ve = SimHubDiagnostics.Numeric(s.Energy),
                motor = s.MotorState, nativeAhead = SimHubDiagnostics.Numeric(s.GapAhead),
                nativeBehind = SimHubDiagnostics.Numeric(s.GapBehind),
                simhub = SimHubDiagnostics.Read(name => PluginManager?.GetPropertyValue(name)),
                localRelative = Settings.Wall && wallSeen.Now && view.Live && wall.LastError == null
                    ? view.Relative.Where(r => r.Visible).Select(r => new { r.Num, r.Pos, r.Gap, r.Pit, r.Up, r.Down }).ToArray() : null
            };
        }

        // A SimHub property as text, null when it has none.
        string Text(string name)
        {
            try { string text = PluginManager?.GetPropertyValue(name)?.ToString(); return string.IsNullOrWhiteSpace(text) ? null : text; }
            catch { return null; }
        }

        // One copy of the game's memory: a single block copy (ReadArray copies byte by byte on .NET Framework).
        // LMU's own lock is not taken: a thread stopped while holding it would hold up the game (docs/compatibilite-lmu.md).
        // Instead, the game's two clocks are read before and after: one that moved means it wrote meanwhile, copied again.
        // False: the game was still writing after three passes (LmuGuard.CopyFrom), the copy must not be used.
        bool Copy(MemoryMappedViewAccessor view, byte[] buffer)
        {
            var handle = view.SafeMemoryMappedViewHandle;
            bool added = false;
            try
            {
                handle.DangerousAddRef(ref added);
                return Lmu.CopyFrom(IntPtr.Add(handle.DangerousGetHandle(), (int)view.PointerOffset), buffer);
            }
            finally { if (added) handle.DangerousRelease(); }
        }

        // Sessions leave when the pilot is not on track (menus, garage screen, game closed): nothing goes out while he drives.
        void SendLoop()
        {
            Thread.Sleep(10000);
            while (running)
            {
                // The link's real state, checked when due (30 min when good, sooner when the site did not answer).
                if (GameState != "track" || Settings.Share) try { LinkCheck.Tick(Link); } catch (Exception failure) { Report.Error("Plugin.LinkCheck", failure); }
                if (Settings.Enabled && GameState != "track") try { uploader.SendAll(Link, () => Link); } catch (Exception failure) { Report.Error("Plugin.Upload", failure); }
                if (GameState != "track") try { EnduranceManager.SimHub.Report.SendAll(Link); } catch { }
                // A newer version on the site, looked for once an hour: offered on the plugin's screen.
                updater.Check(Link);
                for (int i = 0; running && i < 60; i++) Thread.Sleep(1000);
            }
        }
    }
}