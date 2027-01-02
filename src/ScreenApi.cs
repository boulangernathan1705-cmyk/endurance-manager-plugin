// L'écran du plugin en page web (22/11/2026, maquette validée par Nathan) : src/ecran/index.html, servi par WallServer
// sur ce PC seulement et affiché par SimHub (WebView2, Shell dans Guide.cs). La page lit /etat (tout ce qu'elle montre,
// en JSON) et envoie ses clics à /action. Ce fichier fait les deux, avec les mêmes méthodes du plugin que l'ancien écran.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public class ScreenApi
    {
        readonly EnduranceManagerPlugin plugin;
        readonly ScreenReadCache<(string Version, List<Updater.Change> Changes)?> installedNotes = new ScreenReadCache<(string Version, List<Updater.Change> Changes)?>(TimeSpan.FromSeconds(30));
        readonly ScreenReadCache<object> backupState = new ScreenReadCache<object>(TimeSpan.FromSeconds(3));
        readonly object queueGate=new object();
        LinkCode queueCode;
        readonly ScreenReadCache<(int Waiting,int Held,int Files,int ReportsHeld,int ReportsRefused)> queueState=new ScreenReadCache<(int,int,int,int,int)>(TimeSpan.FromSeconds(5));
        DateTime pastedAt;
        // « Plus tard » in the guide: not shown again until SimHub starts again (never marked done).
        bool guideLater;

        public ScreenApi(EnduranceManagerPlugin plugin) { this.plugin = plugin; }

        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        // ── What the page shows ─────────────────────────────────────────────────────────────────────────────────────
        // A piece of the state, timed apart in the Mesure avancée (8d to 8n). Off: no clock read.
        static T Timed<T>(string part, Func<T> read)
        {
            long t = Perf.Begin();
            try { return read(); } finally { Perf.End(part, t); }
        }

        public object State(string query = null)
        {
            query = query ?? "";
            long perfLink = Perf.Begin();
            var s = plugin.Settings;
            var code = plugin.Link;
            var saved = LinkCode.ParseCached(s.Code);
            // Not linked yet: the code copied on the site is taken from the clipboard by itself, as on the old screen.
            if (saved == null && plugin.TeamOn && DateTime.Now - pastedAt > TimeSpan.FromSeconds(2)) { pastedAt = DateTime.Now; OnScreen(() => Paste(true), wait: false); }
            plugin.Updater.Check(code);
            var uploader = plugin.Uploader;
            string host = code == null ? "" : new Uri(code.Origin).Host;
            Perf.End("8d · liaison (code, mise à jour)", perfLink);
            // Disk: the queues of sessions and reports, each folder counted once per reading.
            long perfDisk = Perf.Begin();
            (int waiting,int held,int files,int reportsHeld,int reportsRefused) counts;
            lock(queueGate)
            {
                if(!ReferenceEquals(queueCode,code)){queueCode=code;queueState.Invalidate();}
                counts=queueState.Read(()=>(uploader?.Waiting(code)??0,uploader?.Held(code)??0,Report.WaitingCount,Report.HeldCount,Report.RefusedCount));
            }
            var (waiting,held,files,reportsHeld,reportsRefused)=counts;
            Perf.End("8e · disque : files d'envoi et rapports", perfDisk);
            long perfSite = Perf.Begin();
            string kept = waiting > 0 ? $" {waiting} séance{(waiting > 1 ? "s" : "")} en attente, rien n'est perdu." : "";

            // The link's real state (LinkCheck.cs): a saved code is never shown as a confirmed connection.
            var check = plugin.LinkCheck?.For(code) ?? new LinkCheck.Result();
            string confirmed = check.OkAt is DateTime okAt ? $" Dernière confirmation à {okAt:HH:mm}." : "";
            (string state, string title, string detail) site;
            if (!plugin.TeamOn) site = ("off", "Pas utilisé", "Aucun module d'équipe allumé." + kept);
            else if (code == null && LinkCode.Foreign(s.Code)) site = ("bad", "Code refusé", "Ce code vient d'un autre site que endurance-manager.app : il n'est jamais utilisé. Crée ton code sur le site de l'équipe.");
            else if (code == null && s.CodeUnreadable) site = ("bad", "Code à recoller", "Ton code est chiffré pour un autre compte Windows ou un autre PC : recopie-le depuis le site.");
            else if (code == null) site = ("wait", "Pas encore relié", "Crée ton code sur le site (Espace pilote) : le plugin le trouve tout seul.");
            else if (check.State == LinkCheck.Refused) site = ("bad", "Code refusé ou retiré", (check.Message ?? "Crée un nouveau code sur le site.") + kept);
            else if (check.State == LinkCheck.Forbidden) site = ("bad", "Accès refusé", (check.Message ?? "Vérifie ton accès au Plugin SimHub sur le site.") + kept);
            else if (uploader?.Refused is string refused) site = ("bad", "Liaison refusée", refused + kept);
            else if (check.State == LinkCheck.Ok) site = ("ok", "Connecté", string.Join(" · ", new[] { check.Pilot, check.Community, host }.Where(x => !string.IsNullOrEmpty(x))) + (uploader?.LastSent is DateTime last ? $" · dernier envoi à {last:HH:mm}" : ""));
            else if (check.State == LinkCheck.Offline) site = ("wait", "Site injoignable pour l'instant", (check.Message ?? "") + ". Nouvel essai automatique." + confirmed + kept);
            else site = ("wait", "Vérification en cours", host + " · code enregistré, vérification auprès du site.");

            (string state, string title, string detail) game;
            switch (plugin.GameState)
            {
                case "track" when plugin.Lmu.State == LmuState.Unconfirmed: game = ("wait", "En piste", "LMU " + plugin.Lmu.VersionText + " pas encore vérifiée : partage et mémo suspendus"); break;
                case "track": game = ("ok", "En piste", plugin.Profiles?.Car ?? ""); break;
                case "unreadable": game = ("bad", "Télémétrie indisponible", "Les commandes restent utilisables"); break;
                case "menu": game = ("idle", "Ouvert", "Au menu ou au garage"); break;
                case "paused": game = ("idle", "Pas lu", "Tous les modules sont coupés"); break;
                default: game = ("idle", "Fermé", "Lance le jeu et roule"); break;
            }

            var server = plugin.WallServer;
            string memo = !s.Enabled ? "Module coupé : aucune séance enregistrée." : plugin.LastSession is string recorded ? "Dernière séance : " + recorded : "Aucune séance depuis le lancement de SimHub.";
            if (held > 0) memo += $" {held} séance(s) conservées sur ce PC, sans envoi avec ce code.";
            if (waiting > 0) memo += kept;
            if (uploader?.LastRefusal is string refusal) memo += " Une séance a été refusée par le site " + refusal + ".";
            Perf.End("8f · états du site, du jeu et des modules", perfSite);
            var installed = Timed("8g · disque : notes de la version installée", () => installedNotes.Read(plugin.Updater.Installed));
            var setup = Timed("8h · suivi de configuration", () => SetupMarks.State(s.Setup, deckFingerprint ?? (deckFingerprint = DeckCheck.ProfileFingerprint())));
            var deck = query.Contains("deck=1") ? Timed("8i · Stream Deck : détection (deck=1)", () => DeckCheck.State(AppDomain.CurrentDomain.BaseDirectory)) : null;
            bool guidedPage=BuildEdition.Developer && query.Contains("guided=1");
            var perf=BuildEdition.Developer && query.Contains("perf=1")?Timed("8j · mesure avancée",()=>Perf.State()):guidedPage?Perf.LightState():Perf.On?new {on=true}:null;
            var dashboards = query.Contains("dash=1") ? Timed("8k · dashs (dash=1)", () => Dashes.Catalog()) : null;
            var deckDiagnostic = query.Contains("deckdiag=1") ? Timed("8l · valeurs Stream Deck (deckdiag=1)", () => plugin.DeckDiagnostic()) : null;
            var bbPage = plugin.Commands.Running && query.Contains("bb=1") ? Timed("8m · commandes EM (bb=1)", () => plugin.CommandsPage.State(query.Contains("rows=1"))) : null;
            var buttons = (query.Contains("bb=1") || Repartir.Busy) ? Timed("8n · disque : sauvegardes des commandes", () => Repartir.Busy?Repartir.State(plugin):backupState.Read(()=>Repartir.State(plugin))) : null;
            var profiles = !query.Contains("lite=1") || query.Contains("profiles=1") ? Timed("8o · profils", () => Profiles()) : null;
            // The wall's address on the network: asked of Windows (every network card) once per reading.
            bool wallUp = s.Wall && server?.Running == true;
            string networkUrl = wallUp ? Timed("8p · adresse réseau du mur (cartes réseau de Windows)", () => server.NetworkUrl) : null;
            long perfAnswer = Perf.Begin();
            var answer = new
            {
                version = Updater.Current.ToString(3),
                build = Updater.Build,
                developerBuild = BuildEdition.Developer,
                edition = BuildEdition.Name,
                pitCatalogue = PitCatalogSync.State,
                update = plugin.Updater.Available?.ToString(3),
                upd = new { changes = Lines(plugin.Updater.Changes), phase = plugin.Updater.Phase, error = plugin.Updater.Error, checkedOk = plugin.Updater.CheckSucceeded, checkError = plugin.Updater.CheckError, manual = plugin.Updater.ManualOnly, rollback = plugin.Updater.CanRollBack, last = Updater.LastInstall, dismissed = plugin.DismissedUpdate },
                installed = installed != null ? Lines(installed.Value.Changes) : null,
                go = new { n = plugin.GoCount, page = plugin.GoPage },
                guideDone = s.GuideDone || guideLater,
                guideFinished = s.GuideDone,
                commit = Updater.Commit,
                setup,
                deckNew = deckNew ?? (deckNew = DeckCheck.AnyNew()).Value,
                commandMethod=SetupMarks.CommandMethod(s.Setup),
                deck,
                sync = new
                {
                    waiting, held,
                    lastSent = uploader?.LastSent?.ToString("dd/MM HH:mm"),
                    lastRefusal = uploader?.LastRefusal,
                    reports = new { on = s.Report, waiting = files, held = reportsHeld, refused = reportsRefused, lastRefusal = Report.LastRefusal, lastSent = Report.LastSent },
                },
                perf,
#if EM_DEV
                benchmark=guidedPage?GuidedBenchmark.Shared.State(true):null,
#endif
                site = new { site.state, site.title, site.detail, linked = saved != null, verified = check.State == LinkCheck.Ok, status = plugin.TeamOn && code != null ? check.State : code == null ? "none" : "off", checkedAt = check.CheckedAt?.ToString("HH:mm"), origin = code?.Origin },
                game = new { game.state, game.title, game.detail },
                driving = query.Contains("team=1") ? teamDriving.For(plugin.Link) : null,
                modules = new { relais = s.Overlays, profils = s.Profiles, bb = s.CommandsOn, mur = s.Wall, memo = s.Enabled, equipe = s.Share, dev = s.Report },
                laps = s.StintLaps,
                dashboards,
                brightness = new { adaptive = s.AdaptiveBrightness, fixedLevel = s.FixedBrightness, minimum = s.MinimumBrightness, current = plugin.Brightness },
                displays = query.Contains("displays=1") ? plugin.Displays?.State() : null,
                displayLayout = query.Contains("displays=1") ? s.DisplayLayout : null,
                rotary = (query ?? "").Contains("rotary=1") ? new { config = s.Rotaries ?? new RotaryConfig[0], captureAvailable = plugin.RotaryCaptureAvailable, capture = plugin.RotaryCapture.View(DateTimeOffset.UtcNow), states = Enumerable.Range(1, RotaryDefinition.MaxRotaries).Select(i => plugin.Rotary.View(i, DateTimeOffset.UtcNow)).ToArray() } : null,
                deckDiagnostic,
                bb = new { running = plugin.Commands.Running, pending = s.CommandsOn != plugin.Commands.StartAttempted, status = plugin.Commands.Status, page = bbPage, buttons },
                mur = new
                {
                    running = server?.Running == true && s.Wall,
                    address = wallUp ? (networkUrl ?? server.LocalUrl) : null,
                    local = wallUp ? server.LocalUrl : null,
                    network = networkUrl,
                    serving = server?.Serving ?? 0,
                    status = !s.Wall ? "Module coupé." : plugin.Wall.Status + (server?.Error is string error && server.Running != true ? " · Page du mur impossible à lancer : " + error : ""),
                },
                memo,
                equipe = !s.Share ? "Module coupé : ta voiture n'est pas partagée." : code == null ? "Pas encore relié au site." : plugin.Live.Status + (plugin.Live.SentAt is DateTime sent ? $" · dernier envoi à {sent:HH:mm:ss}" : ""),
                dev = !s.Report ? "Module coupé : rien n'est noté." : "Journal en cours, écrit à la fin de chaque séance." + (files > 0 ? $" {files} fichier{(files > 1 ? "s" : "")} en attente." : "") + (Report.LastSent is string at ? $" Dernier envoi à {at}." : ""),
                recording = Tape.Recording,
                record = Tape.Status,
#if EM_DEV
                pitEnabled = s.PitCollect,
                pitProgress = query.Contains("pit=1") ? PitSpatialRoute.Progress : null,
                pitReferences = query.Contains("pit=1") ? PitReferenceCatalog.All : null,
                pitAliases = query.Contains("pit=1") ? (s.PitAliases ?? new System.Collections.Generic.Dictionary<string, string>()) : null,
                pitProduction = new { origin = UpdateTrust.StableSite, linked = plugin.ProductionLink != null },
                pitTodo = PitSpatialRoute.Todo(UpdateTrust.StableSite),
                pitPilots = query.Contains("pit=1") ? PitCatalogSync.Pilots(plugin.ProductionLink) : null,
#endif
                profiles,
            };
            Perf.End("8q · assemblage de la réponse (états des modules, mise à jour, mur)", perfAnswer);
            return answer;
        }

        readonly TeamDriving teamDriving = new TeamDriving();

        // The track picked in the « Circuit » list to look at another combo of the car (null = the one in LMU).
        string viewTrack;

        // The combo shown: the car with the track in LMU, or the one picked in the list (only to look and rename).
        (string Car, string Track, bool Other) Shown()
        {
            var (car, track) = plugin.Profiles.Shown;
            if (viewTrack != null && viewTrack != track && plugin.Profiles.TracksOf(car).Contains(viewTrack)) return (car, viewTrack, true);
            return (car, track, false);
        }

        List<Profile> ShownList()
        {
            var (car, track, _) = Shown();
            return car == null ? null : plugin.Profiles.For(car, track);
        }

        object Profiles()
        {
            var p = plugin.Profiles;
            if (p == null) return null;
            var (car, track, other) = Shown();
            var list = car == null ? new List<Profile>() : p.For(car, track);
            string from = car == null ? null : p.FromOf(car, track);
            string active = p.Car != null && !other ? p.Active : null;
            var lines = new List<string>();
            if (plugin.Settings.Profiles)
            {
                if (p.ToChange) lines.Add("La piste correspond au profil « " + p.ForWeather + " ».");
                if (!p.AnyRole) lines.Add("Moteur de commandes pas lancé : redémarre SimHub.");
                if (!string.IsNullOrEmpty(p.Message)) lines.Add(p.Message);
            }
            if (!string.IsNullOrEmpty(track) && from != null && !other)
                lines.Insert(0, "Premier passage sur ce circuit avec cette voiture : profils repris " + (from == "" ? "de tes profils de la voiture" : "de « " + from + " »") + ". Mémorise pour les garder ici.");
            return new
            {
                car,
                track,
                tracks = car == null ? new List<string>() : p.TracksOf(car),
                here = p.Shown.Track,
                other,
                driving = p.Car != null,
                active,
                wet = p.Wetness,
                notes = lines,
                applying = p.Applying,
                result = p.LastResult,
                resultMs = p.LastApplyMs,
                savedAt = p.SavedAt?.ToString("HH:mm:ss"),
                saveError = p.SaveError,
                loadNote = p.LoadNote,
                slots = list.Select((profile, i) => new
                {
                    i,
                    name = profile.Name,
                    active = profile.Name == active,
                    drive = Setting.All.Where(x => profile.Drive.ContainsKey(x.Key)).Select(x => new { k = x.Label, v = x.Key == "Bias" ? profile.Drive[x.Key].ToString("0.0", Fr) : profile.Drive[x.Key].ToString("0") }),
                    pit = profile.Pit.Select(line => new { key = line.Key, k = EnduranceManager.SimHub.Profiles.Pretty(line.Key), v = line.Value, on = profile.PitApplied.Contains(line.Key) }),
                }),
            };
        }

        // ── What the page asks ──────────────────────────────────────────────────────────────────────────────────────
        // One JSON object { do: "…", … }; the answer { ok, message }.
        public object Act(string body)
        {
            JObject a;
            try { a = SafeFile.ParseObject(body); } catch { return new { ok = false, message = "Demande illisible." }; }
            string what = (string)a["do"] ?? "";
            if(!BuildEdition.Developer && (what.StartsWith("pit",StringComparison.Ordinal) && what!="pit" || what.StartsWith("perf",StringComparison.Ordinal) || what=="record"))
                return new {ok=false,message="Disponible dans l’édition DEV uniquement."};
            backupState.Invalidate();
            queueState.Invalidate();
            bool on = (bool?)a["on"] ?? false;
            int i = (int?)a["i"] ?? -1;
            try
            {
                if(new[]{"zero","restore","cleanup","bbPrepare","bbUndo","bbCheck"}.Contains(what)&&(Nettoyage.Busy||Repartir.Busy))return new {ok=false,message="Maintenance des commandes en cours."};
                if(new[]{"zero","restore","cleanup","bbPrepare","bbUndo"}.Contains(what)&&plugin.GameState=="track")return new {ok=false,message="Sors de piste avant de modifier les liaisons."};
                switch (what)
                {
                    case "module": return Module((string)a["key"], on);
                    case "rotaryLearn":
                        if (!plugin.RotaryCaptureAvailable) return new { ok = false, message = "Capture SimHub indisponible. Utilise la saisie manuelle." };
                        return new { ok = true, ticket = plugin.RotaryCapture.Start(DateTimeOffset.UtcNow) };
                    case "rotaryCancel":
                        plugin.RotaryCapture.Cancel(); return Ok();
                    case "rotarySave":
                        if (!(a["config"] is JArray list) || list.Count > RotaryDefinition.MaxRotaries) return new { ok = false, message = "Configuration rotary invalide." };
                        var rotary = list.ToObject<RotaryConfig[]>();
                        rotary = RotaryInputs.Copy(rotary);
                        plugin.SaveRotaries(rotary);
                        return Ok("Configuration rotary enregistrée.");
                    case "laps": plugin.SetStintLaps((int?)a["value"] ?? plugin.Settings.StintLaps); return Ok();
                    case "paste": { string said = null; OnScreen(() => said = Paste(false)); return new { ok = said == null, message = said ?? "Code enregistré. Vérification auprès du site en cours…" }; }
                    case "linkCheck": plugin.LinkCheck?.Changed(plugin.Link); return Ok("Vérification relancée.");
                    case "site": return OpenSite((string)a["path"] ?? "/");
                    case "update": return Update();
                    case "rollback":
                        if (plugin.GameState == "track") return new { ok = false, message = "Termine d'abord ta séance : SimHub va redémarrer." };
                        plugin.Updater.RollBack(() => OnScreen(() => Application.Current?.Shutdown(), wait: false));
                        return Ok();
                    case "later":
                        plugin.DismissedUpdate = plugin.Updater.Available?.ToString(3);
                        UpdateWindow.Close(); return Ok();
                    case "see": plugin.See((string)a["page"] ?? "displays"); return Ok();
                    case "brightnessSave":
                        plugin.SaveBrightness((bool?)a["adaptive"] ?? false, (int?)a["fixedLevel"] ?? 100, (int?)a["minimum"] ?? 45);
                        return Ok("Luminosité enregistrée.");
                    case "displayLayout":
                        plugin.SaveDisplayLayout(a["layout"] as JObject);
                        return Ok();
                    case "displaySave":
                        if (plugin.Displays == null) return new { ok = false, message = "Gestionnaire Windows indisponible." };
                        if (!(a["config"] is JArray displayList) || displayList.Count > DisplayManager.Tools.Length) return new { ok = false, message = "Affectations invalides." };
                        plugin.Displays.Configure(displayList.ToObject<DisplayAssignment[]>());
                        return Ok("Affichages enregistrés.");
                    case "displayLaunch":
                        if (plugin.Displays == null) return new { ok = false, message = "Gestionnaire Windows indisponible." };
                        plugin.Displays.Launch((string)a["tool"]); return Ok();
                    case "displayClose":
                        if (plugin.Displays == null) return new { ok = false, message = "Gestionnaire Windows indisponible." };
                        plugin.Displays.Close((string)a["tool"]); return Ok();
                    case "usbDisplayProbe":
                        if (plugin.GameState == "track") return new { ok = false, message = "Diagnostic USB : attends d’être hors piste." };
                        var usbReport = UsbDisplayProbe.Collect();
                        OnScreen(() => Clipboard.SetText(usbReport));
                        return Ok("Inventaire USB copié. Tu peux le transmettre pour vérifier les interfaces SimHub.");
                    case "displayPreview":
                        if (plugin.Displays == null) return new { ok = false, message = "Gestionnaire Windows indisponible." };
                        if (plugin.GameState == "track") return new { ok = false, message = "Place les fenêtres hors piste." };
                        if (!(a["assignment"] is JObject placement)) return new { ok = false, message = "Placement invalide." };
                        plugin.Displays.Preview(placement.ToObject<DisplayAssignment>()); return Ok("Aperçu pendant 5 secondes.");
                    case "displayIdentify":
                        if (plugin.Displays == null) return new { ok = false, message = "Gestionnaire Windows indisponible." };
                        plugin.Displays.Identify(); return Ok();
                    case "wall": plugin.OpenWall(on); return Ok();
                    case "wallBrowser": plugin.OpenWallBrowser(on); return Ok();
                    case "wallClose": plugin.Displays?.Close("wall"); return Ok();
                    case "wallKey":
                        plugin.SetModule(x => x.WallKey = WallServer.NewKey());
                        if (plugin.WallServer != null) plugin.WallServer.Key = plugin.Settings.WallKey;
                        return Ok("Nouvelle clé : les tablettes doivent rescanner le QR code.");
                    case "copyWall": { var url = plugin.WallServer?.NetworkUrl; if (url == null) return new { ok = false, message = "Adresse réseau indisponible." }; OnScreen(() => Clipboard.SetText(url)); return Ok("Adresse copiée."); }
                    case "dashStudio": return OpenDashStudio();
                    case "dashFolder":
                        if (!System.IO.Directory.Exists(Dashes.Templates)) return new { ok = false, message = "Dossier Dash Studio introuvable." };
                        Process.Start(new ProcessStartInfo(Dashes.Templates) { UseShellExecute = true }); return Ok();
                    case "dashInstall":
                        if (plugin.GameState == "track") return new { ok = false, message = "Attends d’être hors piste." };
                        Dashes.Install(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EnduranceManager", "Combos"));
                        return Dashes.Catalog().All(d => d.present) ? Ok("Dashs disponibles sur le disque. Rouvre Dash Studio si nécessaire.") : new { ok = false, message = "Certains dashs sont absents. Vérifie le dossier et les droits SimHub." };
                    case "popup": plugin.PlacePopup(); return Ok();
                    case "rename": return Rename(i, (string)a["name"]);
                    case "cleanup": {var result=Nettoyage.Run(plugin);if((bool?)JObject.FromObject(result)["ok"]==true)Forget("bb");return result;}
                    case "zero": {
                        if((bool?)a["confirm"]!=true)return new {ok=false,message="Confirme explicitement la remise à zéro."};
                        if(plugin.GameState!="menu")return new {ok=false,message="Ouvre LMU au menu principal avant de repartir de zéro."};
                        var result=Repartir.Zero(plugin);if((bool?)JObject.FromObject(result)["ok"]==true){plugin.SetModule(x=>{x.Setup=x.Setup??new Dictionary<string,string>();x.Setup.Remove("bb");x.Setup["bbMethod"]=SetupMarks.Mark("existing");});}return result;}
                    case "commandMethod": {
                        string method=(string)a["method"];
                        if(!SetupMarks.ValidCommandMethod(method))return new {ok=false,message="Méthode inconnue."};
                        plugin.SetModule(x=>{x.Setup=x.Setup??new Dictionary<string,string>();x.Setup["bbMethod"]=SetupMarks.Mark(method);});
                        return Ok();}
                    case "restore": {var result=Repartir.Restore(plugin);if((bool?)JObject.FromObject(result)["ok"]==true)Forget("bb");return result;}
                    case "track": { string t = (string)a["track"]; viewTrack = string.IsNullOrEmpty(t) ? null : t; return Ok(); }
                    case "memorise": System.Threading.ThreadPool.QueueUserWorkItem(_ => plugin.Profiles.Memorise(i)); return Ok();
                    case "apply": plugin.Profiles.Apply(i); return Ok();
                    case "pit": return Pit(i, (string)a["key"], on);
                    case "signal":
                        {
                            string note = ((string)a["note"] ?? "").Trim();
                            if (note == "") return new { ok = false, message = "Écris d'abord en une phrase ce qui ne va pas." };
                            plugin.Signal(note);
                            return new { ok = true, message = plugin.Link != null ? "Merci, c'est noté : il part sur le site dès que tu n'es plus en piste." : "Merci, c'est noté dans le dossier des retours." };
                        }
                    case "folder": System.IO.Directory.CreateDirectory(Report.Folder); Process.Start(new ProcessStartInfo(Report.Folder) { UseShellExecute = true }); return Ok();
                    case "record": plugin.SetRecording(on); return Ok();
#if EM_DEV
                    case "pitrecord": plugin.SetModule(x => x.PitCollect = on); return Ok(on ? "Collecte automatique activée." : "Collecte désactivée.");
                    case "pitReviewTest":
                        if (plugin.GameState != "track" || !plugin.Settings.PitCollect ||
                            string.IsNullOrEmpty((string)a["key"]) || plugin.CurrentPitFingerprint != (string)a["key"])
                            return new {ok=false,message="Entre en piste sur cette configuration, avec la collecte activée, puis ouvre le mur."};
                        if (!plugin.Settings.Wall) plugin.SetWall(true);
                        plugin.OpenWall(false); return Ok("Mur ouvert : contrôle les deux bretelles. Bornes limiteur conservées.");
                    case "pitReviewAdjust":
                    {
                        if (a["entry"]?.Type != JTokenType.Integer || a["exit"]?.Type != JTokenType.Integer ||
                            !int.TryParse(a["entry"].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int entryOffset) ||
                            !int.TryParse(a["exit"].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int exitOffset))
                            return new {ok=false,message="Saisis des corrections en mètres entiers."};
                        bool ok = PitSpatialRoute.AdjustSlips((string)a["key"], (string)a["at"], entryOffset, exitOffset, out string message, out string revision);
                        return new {ok,message,at=revision,entryAdjustment=entryOffset,exitAdjustment=exitOffset};
                    }
                    case "pitReviewApprove":
                    {
                        if (!(a["checks"] is JArray checks) || checks.Count != 2 ||
                            checks.Any(v => v.Type != JTokenType.Boolean || !(bool)v))
                            return new {ok=false,message="Confirme les deux bretelles avant de valider."};
                        if (plugin.GameState == "track") return new {ok=false,message="Reviens au garage avant de valider."};
                        var destination = (string)a["origin"];
                        if (plugin.Link == null || destination != plugin.Link.Origin)
                            return new {ok=false,message="Relie le plugin au site administrateur choisi avant de publier."};
                        bool ok = PitSpatialRoute.Approve((string)a["key"], (string)a["at"], out string message);
                        if (!ok) return new {ok,message};
                        return PublishPitReview((string)a["key"],destination);
                    }
                    case "pitReviewPublish":
                        if (plugin.GameState == "track") return new {ok=false,message="Reviens au garage avant de publier."};
                        return PublishPitReview((string)a["key"],(string)a["origin"]);
                    case "pitProdPaste":
                    {
                        string text = "";
                        OnScreen(() => { try { text = Clipboard.GetText(); } catch { } });
                        var code = LinkCode.Parse(text);
                        string prodHost = new Uri(UpdateTrust.StableSite).Host;
                        // Say what the clipboard holds (29/12/2026: Nathan's paste failed with no clue why).
                        // A code made on a community's address (tdz.endurance-manager.app…) is a production code too: same site,
                        // same key (the site finds the key, not the address). It is kept with the main address, where the
                        // catalogue lives. Only the test sites (dev, dev2…) are refused (Nathan 29/12/2026: "il ne veut pas le coller").
                        if (code != null && code.Origin != UpdateTrust.StableSite)
                        {
                            string host = new Uri(code.Origin).Host, label = host.EndsWith("." + prodHost, StringComparison.Ordinal) ? host.Substring(0, host.Length - prodHost.Length - 1) : null;
                            if (label == null || label.Contains(".") || System.Text.RegularExpressions.Regex.IsMatch(label, "^dev[0-9]*$"))
                                return new {ok=false,message="Ce code vient du site de test (" + host + "). Il faut celui de " + prodHost + " : crée-le là-bas (Espace pilote, « Crée ton code »)."};
                            code = new LinkCode { Origin = UpdateTrust.StableSite, Token = code.Token };
                        }
                        if (code == null)
                            return new {ok=false,message=string.IsNullOrWhiteSpace(text)
                                ? "Le presse-papiers est vide. Sur " + prodHost + ", Espace pilote : « Crée ton code », puis « Copier », puis reclique ici."
                                : "Le presse-papiers ne contient pas de code Endurance Manager. Sur " + prodHost + ", Espace pilote : « Copier » à côté du code, puis reclique ici."};
                        plugin.SaveProductionCode(code.ToString());
                        return Ok("Code de production enregistré. Il sert seulement à envoyer les circuits.");
                    }
                    case "pitPublishAll":
                        if (plugin.GameState == "track") return new {ok=false,message="Reviens au garage avant d’envoyer."};
                        return PublishAllToProduction();
                    case "pitReviewReject":
                    {
                        if ((bool?)a["confirm"] != true || plugin.GameState != "closed")
                            return new {ok=false,message="Ferme LMU et confirme la reprise de cette configuration."};
                        bool ok = PitSpatialRoute.Reject((string)a["key"], (string)a["at"], out string message);
                        return new {ok,message};
                    }
                    case "pitReviewExport":
                    {
                        var rows = PitSpatialRoute.ReviewedGeometries((string)a["key"]);
                        if (rows.Count == 0) return new {ok=false,message="Aucune validation locale à exporter."};
                        string json = rows.ToString(Newtonsoft.Json.Formatting.Indented);
                        OnScreen(() => Clipboard.SetText(json));
                        return Ok(rows.Count + " géométrie(s) copiée(s) pour publication administrative. Rien n'a été publié.");
                    }
                    case "pitfolder":
                        var pitFolder = System.IO.Path.GetDirectoryName(PitSpatialRoute.FilePath);
                        System.IO.Directory.CreateDirectory(pitFolder);
                        Process.Start(new ProcessStartInfo(pitFolder) { UseShellExecute = true }); return Ok();
                    case "pitAlias":
                    {
                        string key = ((string)a["key"] ?? "").Trim();
                        string refId = ((string)a["refId"] ?? "").Trim();
                        if (string.IsNullOrEmpty(key) || key.Length > 512) return new { ok = false, message = "Tracé inconnu." };
                        if (!string.IsNullOrEmpty(refId) && !PitReferenceCatalog.Contains(refId)) return new { ok = false, message = "Référence inconnue." };
                        plugin.SetModule(x => {
                            if (x.PitAliases == null) x.PitAliases = new System.Collections.Generic.Dictionary<string, string>();
                            if (string.IsNullOrEmpty(refId)) x.PitAliases.Remove(key);
                            else x.PitAliases[key] = refId;
                        });
                        return Ok(string.IsNullOrEmpty(refId) ? "Association retirée." : "Tracé associé au référentiel.");
                    }
#endif
                    case "guideDone": plugin.SetModule(x => x.GuideDone = true); return Ok();
                    case "guideLater": guideLater = true; return Ok();
                    case "setup": return Mark((string)a["key"], on);
                    case "diagCopy": { string text = Diagnostic(); OnScreen(() => Clipboard.SetText(text)); return Ok("Diagnostic copié, sans ton code ni ton nom. Colle-le dans ton message."); }
#if EM_DEV
                    case "perfGuideStart":
                        {bool ok=GuidedBenchmark.Shared.Start((string)a["scenario"],()=>Diagnostic(false),out string message);return new {ok,message};}
                    case "perfGuideStop":
                        {bool ok=GuidedBenchmark.Shared.Finish(out string message);return new {ok,message};}
                    case "perfGuideRetry":
                        {bool ok=GuidedBenchmark.Shared.Retry(out string message);return new {ok,message};}
                    case "perfGuideOpen":
                        {string path=GuidedBenchmark.Shared.FileFor((string)a["id"]);if(path==null)return new {ok=false,message="Résultat introuvable."};RevealBenchmark(path);return Ok();}
                    case "perfGuideFolder":
                        System.IO.Directory.CreateDirectory(GuidedBenchmark.Shared.Folder);Process.Start(new ProcessStartInfo(GuidedBenchmark.Shared.Folder){UseShellExecute=true});return Ok();
                    case "perfGuideAll":
                        {bool ok=GuidedBenchmark.Shared.ExportAll(RevealBenchmark,out string message);return new {ok,message};}
                    case "perf":
                        if(!GuidedBenchmark.Shared.Manual(()=>{if(on)Perf.Start((string)a["scenario"]);else Perf.Stop();}))return new {ok=false,message="Termine le test guidé avant une mesure manuelle."};
                        return Ok(on ? "Mesure lancée. Roule normalement, puis arrête et exporte." : "Mesure arrêtée : les chiffres sont figés.");
                    case "perfReset": if(!GuidedBenchmark.Shared.Manual(Perf.Reset))return new {ok=false,message="Un test guidé est en cours."};return Ok("Mesure effacée.");
#endif
                    case "perfExport":
                        {
                            if (Perf.StartedAt == null) return new { ok = false, message = "Aucune mesure à exporter." };
                            string format = (string)a["format"];
                            string file = Perf.Export(null, format == "json" || format == "csv" ? format : null);
                            return Ok("Mesure exportée : " + System.IO.Path.GetFileName(file) + (format == null ? " (+ .csv)" : ""));
                        }
                    case "perfCopy": { string text = Perf.SummaryText(); OnScreen(() => Clipboard.SetText(text)); return Ok("Résumé copié."); }
                    case "perfFolder": System.IO.Directory.CreateDirectory(Perf.Folder); Process.Start(new ProcessStartInfo(Perf.Folder) { UseShellExecute = true }); return Ok();
                    case "reportsDelete": Report.DeleteAll(); return Ok("Rapports en attente supprimés.");
                    case "engineScreen": return EngineScreen();
                    case "bbDeckFolder":
                        string deckFolder = DeckCheck.ExportFolder;
                        System.IO.Directory.CreateDirectory(deckFolder);
                        Process.Start(new ProcessStartInfo(deckFolder) { UseShellExecute = true });
                        return Ok("Dossier des profils ouvert.");
                    case "bbCheck": case "bbTest": case "bbPrepare": case "bbUndo": case "bbMapper": case "bbDeck": case "bbDeckKeys": case "bbDeckUpdate": case "bbBackup": case "bbGarage": case "bbWrites":
                        if(what=="bbPrepare") {
                            if(plugin.GameState!="menu")return new {ok=false,message="Ouvre LMU au menu ou au garage avant la préparation."};
                            var result=plugin.CommandsPage.PrepareKeeping((string)a["id"]=="associated",()=>{if(plugin.GameState!="menu")throw new InvalidOperationException("LMU n’est plus au menu ou au garage.");Repartir.BackupForMaintenance(plugin);});
                            if((bool?)JObject.FromObject(result)["ok"]==true)Forget("bb");return result;
                        }
                        // Stream Deck closes for a few seconds: not while driving.
                        if (what == "bbDeckUpdate" && plugin.GameState == "track") return new { ok = false, message = "Rentre au garage avant de mettre à jour le profil." };
                        var acted = plugin.CommandsPage.Act(what, (string)a["id"], on, (string)a["menu"], (string)a["pack"]);
                        // Read again once the file is written: the home page's « Nouveau profil » goes away with it.
                        if (what == "bbDeck" || what == "bbDeckUpdate") { deckFingerprint = null; deckNew = null; }
                        if (what == "bbDeckUpdate" && (bool?)JObject.FromObject(acted)["ok"] == true) { Mark("deck", true); Mark("deckImported", true); }
                        return acted;
                    case "oldScreen": OnScreen(() => plugin.Shell?.ShowModules()); return Ok();
                    default: return new { ok = false, message = "Inconnu : " + what };
                }
            }
            catch (Exception e)
            {
                Report.Error("Écran", e);
                return new { ok = false, message = (e as System.Reflection.TargetInvocationException)?.InnerException?.Message ?? e.Message };
            }
        }

        // Navigation native seulement : aucune ouverture de dash ou modification de layout via API privée.
        object OpenDashStudio()
        {
            bool opened = false;
            try
            {
                OnScreen(() =>
                {
                    var manager = plugin.PluginManager;
                    if (manager == null) return;
                    var type = AppDomain.CurrentDomain.GetAssemblies()
                        .Select(a => a.GetType("SimHub.Plugins.OutputPlugins.GraphicalDash.GraphicalDashPlugin", false))
                        .FirstOrDefault(t => t != null);
                    var method = manager.GetType().GetMethods().FirstOrDefault(m => m.Name == "ShowPluginUI" && m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 1 && m.GetParameters().Length == 0);
                    if (type == null || method == null) return;
                    method.MakeGenericMethod(type).Invoke(manager, null);
                    opened = true;
                });
            }
            catch (Exception e) { Report.Error("Ouverture Dash Studio", e); }
            return opened ? Ok() : new { ok = false, message = "Ouvre Dash Studio dans le menu de SimHub. Raccourci indisponible sur cette version." };
        }

#if EM_DEV
        // « Tout envoyer en production » (Nathan, 27/12/2026): every circuit validated here and not yet received by the
        // production site, one after the other, with the production code only. A failure stops nothing else: each
        // circuit says its own result, and pressing again sends only what is still missing (the site ignores a resend).
        const int PublishAllBatch=6;
        static int publishingAll;
        static readonly HashSet<string> publishRefused=new HashSet<string>();
        object PublishAllToProduction()
        {
            var link=plugin.ProductionLink;
            if(link==null)return new {ok=false,message="Colle d’abord ton code du site de production."};
            // One press stays under the screen's 60 s wait (8 s per circuit at worst) and never runs twice at once.
            if(System.Threading.Interlocked.Exchange(ref publishingAll,1)==1)return new {ok=false,message="Envoi déjà en cours."};
            try
            {
                var rows=PitSpatialRoute.ReviewedGeometries().OfType<JObject>()
                    .Where(g=>!PitSpatialRoute.Published((string)g["revision"],link.Origin))
                    // A circuit the site refused goes after the others, so it never blocks the next press (Codex, #85).
                    .OrderBy(g=>publishRefused.Contains((string)g["revision"])).ToList();
                if(rows.Count==0)return Ok("Rien à envoyer : tout ce qui est validé est déjà en production.");
                int left=Math.Max(0,rows.Count-PublishAllBatch);
                var sent=new List<string>();var failed=new List<string>();
                foreach(var geometry in rows.Take(PublishAllBatch))
                {
                    string name=(string)geometry["track"]??"Circuit", key=(string)geometry["revision"];
                    try
                    {
                        long revision=PitCatalogSync.Publish(link,geometry);
                        PitSpatialRoute.RecordPublication(key,geometry,link.Origin,revision,out _);
                        publishRefused.Remove(key);
                        sent.Add(name);
                    }
                    catch(Exception e)
                    {
                        // No token, response body or transport exception is ever exposed.
                        publishRefused.Add(key);
                        failed.Add(name+" ("+(e is InvalidOperationException?e.Message:"le site n’a pas répondu")+")");
                    }
                }
                string message=(sent.Count>0?"En production : "+string.Join(", ",sent)+". Les pilotes les reçoivent au prochain démarrage de SimHub.":"")
                    +(failed.Count>0?(sent.Count>0?" ":"")+"Pas envoyé : "+string.Join(" ; ",failed)+".":"")
                    +(left>0?" Encore "+left+" à envoyer : reclique.":"");
                return new {ok=failed.Count==0,message};
            }
            finally{System.Threading.Interlocked.Exchange(ref publishingAll,0);}
        }

        object PublishPitReview(string fingerprint,string origin)
        {
            var link=plugin.Link;
            if(string.IsNullOrEmpty(fingerprint)||link==null||link.Origin!=origin)
                return new {ok=false,message="Validation locale conservée. Relie le plugin au site administrateur choisi."};
            var rows=PitSpatialRoute.ReviewedGeometries(fingerprint);
            if(rows.Count!=1||!(rows[0] is JObject geometry))
                return new {ok=false,message="Aucune géométrie locale validée à publier."};
            try
            {
                long revision=PitCatalogSync.Publish(link,geometry);
                bool saved=PitSpatialRoute.RecordPublication(fingerprint,geometry,origin,revision,out _);
                return new {ok=true,published=true,revision,origin,message="Publié sur "+new Uri(origin).Host+" · révision "+revision+". "+(saved?"":"Confirmation locale non enregistrée. ")+"Catalogue actif au prochain démarrage de SimHub (production)."};
            }
            catch(Exception e)
            {
                // No token, response body or transport exception is ever exposed.
                string detail=e is InvalidOperationException?e.Message:"Le site n’a pas confirmé la publication. Tu peux réessayer sans doublon.";
                return new {ok=false,message="Validation locale conservée. "+detail};
            }
        }
#endif
        static object Ok(string message = null) => new { ok = true, message };

        // The Stream Deck profile's fingerprint, read again only after an export (a file hash, not at each reading).
        string deckFingerprint;
        bool? deckNew;

        object Mark(string key, bool on)
        {
            if (!SetupMarks.Keys.Contains(key)) return new { ok = false, message = "Étape inconnue." };
            if(key=="bb"&&on&&(Repartir.Busy||Nettoyage.Busy||plugin.CommandsPage.Preparing||SetupMarks.CommandMethod(plugin.Settings.Setup)=="reset"))return new {ok=false,message="Termine la préparation avant de confirmer l’essai des boutons."};
            string context = null;
            if (key == "deckImported" || key == "deckTested") context = deckFingerprint = DeckCheck.ProfileFingerprint();
            plugin.SetModule(x =>
            {
                x.Setup = x.Setup ?? new Dictionary<string, string>();
                if (on) x.Setup[key] = SetupMarks.Mark(context); else x.Setup.Remove(key);
                // No Stream Deck: its steps go too.
                if (key == "deck" && !on) { x.Setup.Remove("deckImported"); x.Setup.Remove("deckTested"); }
            });
            return Ok();
        }

        void Forget(string key) { if (SetupMarks.Has(plugin.Settings.Setup, key)) plugin.SetModule(x => x.Setup.Remove(key)); }

        // « Copier mon diagnostic »: what helps to find a problem, without the code, the names or the folders (Report.Clean).
        static void RevealBenchmark(string path)=>Process.Start(new ProcessStartInfo("explorer.exe","/select,\""+path+"\""){UseShellExecute=true});
        string Diagnostic(bool includePerf=true)
        {
            var s = plugin.Settings;
            var code = plugin.Link;
            var check = plugin.LinkCheck?.For(code) ?? new LinkCheck.Result();
            var p = plugin.Profiles;
            var lines = new List<string>
            {
                "Endurance Manager " + Updater.Build + (Updater.Commit is string c && c != "" ? " (" + c + ")" : ""),
                "Windows " + Environment.OSVersion.Version + " · " + Environment.ProcessorCount + " cœurs · SimHub " + (System.Diagnostics.FileVersionInfo.GetVersionInfo(Process.GetCurrentProcess().MainModule.FileName).ProductVersion ?? "?"),
                "Modules : " + string.Join(", ", new[] { ("relais", s.Overlays), ("profils", s.Profiles), ("commandes", s.CommandsOn), ("mur", s.Wall), ("mémo", s.Enabled), ("partage", s.Share), ("dév", s.Report) }.Where(x => x.Item2).Select(x => x.Item1)),
                "LMU : " + plugin.GameState + " · " + (BuildEdition.Developer ? plugin.Lmu.Detail + " · API locale : " + Tape.ApiState : plugin.Lmu.Summary),
                "Site : " + (code == null ? (LinkCode.Foreign(s.Code) ? "code d'un autre site (refusé)" : s.CodeUnreadable ? "code illisible (autre compte Windows)" : "pas relié") : check.State + " · " + new Uri(code.Origin).Host + (check.CheckedAt is DateTime at ? " · vérifié à " + at.ToString("HH:mm") : "") + (check.Message != null ? " · " + check.Message : "")),
                "Séances : " + (plugin.Uploader?.Waiting(code) ?? 0) + " en attente, " + (plugin.Uploader?.Held(code) ?? 0) + " gardées · " + (plugin.Uploader?.Status ?? ""),
                "Rapports : " + Report.WaitingCount + " en attente, " + Report.HeldCount + " gardés, " + Report.RefusedCount + " refusés",
                "Partage direct : " + (s.Share ? plugin.Live?.Status : "coupé"),
                "Mur local : " + (plugin.WallServer?.Running == true ? "démarré, " + plugin.WallServer.Serving + " connexion(s)" : "arrêté" + (plugin.WallServer?.Error is string e ? " · " + e : "")),
                "Commandes : " + (plugin.Commands.Running ? "démarré" : "arrêté") + " · " + plugin.Commands.Status,
                "Profils : " + (p == null ? "—" : (p.LastResult ?? "aucune application") + (p.SaveError != null ? " · sauvegarde : " + p.SaveError : "") + (p.LoadNote != null ? " · " + p.LoadNote : "")),
                "Recharge : " + (plugin.Game.DeckRegen is GameApi.RegenReading r ? "niveau " + r.Level + (r.AtPitExit ? " lu en sortie des stands à " : " lu au stand à ") + r.At.ToString("HH:mm:ss") : "pas encore lue"),
                "Mise à jour : " + (plugin.Updater.Available?.ToString(3) ?? "aucune") + (plugin.Updater.CheckError != null ? " · " + plugin.Updater.CheckError : "") + (plugin.Updater.ManualOnly ? " · installation manuelle" : ""),
            };
            try { var compatibility = plugin.CompatibilityDiagnostic(); if (compatibility != null) lines.Add("Comparaison SimHub : " + Newtonsoft.Json.JsonConvert.SerializeObject(compatibility)); }
            catch { lines.Add("Comparaison SimHub : indisponible"); }
            if (includePerf && Perf.StartedAt != null) lines.Add("Mesure avancée : " + Newtonsoft.Json.JsonConvert.SerializeObject(Perf.State()));
            var errors = ErrorJournal.Last(15);
            lines.Add("Dernières erreurs notées sur ce PC : " + (errors.Count == 0 ? "aucune" : ""));
            lines.AddRange(errors.Select(x => "  " + x));
            return Report.Clean(string.Join("\r\n", lines));
        }

        object Module(string key, bool on)
        {
            switch (key)
            {
                case "relais": plugin.SetModule(x => x.Overlays = on); break;
                case "profils": plugin.SetModule(x => x.Profiles = on); break;
                case "bb": plugin.SetModule(x => x.Commands = on); return Ok("Pris en compte au prochain lancement de SimHub.");
                case "mur": plugin.SetWall(on); break;
                case "memo": plugin.SetEnabled(on); break;
                case "equipe": plugin.SetShare(on); break;
                case "dev": plugin.SetModule(x => x.Report = on); break;
                default: return new { ok = false, message = "Module inconnu." };
            }
            return Ok();
        }

        object OpenSite(string path)
        {
            var code = plugin.Link ?? LinkCode.Parse(plugin.Settings.Code);
            string origin = code?.Origin ?? Updater.PublicSite;
            if (!path.StartsWith("/")) path = "/";
            Process.Start(new ProcessStartInfo(origin + path) { UseShellExecute = true });
            return Ok();
        }

        // Never while driving: the installer closes SimHub.
        object Update()
        {
            if (plugin.GameState == "track") return new { ok = false, message = "Termine d'abord ta séance : la mise à jour redémarre SimHub." };
            if (plugin.Updater.ManualOnly) return new { ok = false, message = plugin.Updater.CheckError ?? "Cette version s'installe à la main." };
            plugin.Updater.Install(plugin.Link, () => OnScreen(() => Application.Current?.Shutdown(), wait: false));
            return Ok();
        }

        static object Lines(List<Updater.Change> changes) => (changes ?? new List<Updater.Change>()).Select(c => new { type = c.Type, text = c.Text, page = c.Page }).ToList();

        object Rename(int i, string name)
        {
            var p = plugin.Profiles;
            var list = ShownList();
            if (list == null) return new { ok = false, message = "Pas de voiture." };
            if (i < 0 || i >= list.Count) return new { ok = false, message = "Pas de profil." };
            name = (name ?? "").Trim();
            list[i].Name = name == "" ? "Profil " + (i + 1) : name.Length > 24 ? name.Substring(0, 24) : name;
            p.Save();
            return Ok();
        }

        object Pit(int i, string key, bool on)
        {
            var p = plugin.Profiles;
            var list = ShownList();
            if (list == null || i < 0 || i >= list.Count || key == null) return new { ok = false, message = "Pas de profil." };
            var profile = list[i];
            if (on && !profile.PitApplied.Contains(key)) profile.PitApplied.Add(key);
            if (!on) profile.PitApplied.Remove(key);
            p.Save();
            return Ok();
        }

        // The engine's own screen, in a window of its own (« Ancien écran » on its page, if ever needed).
        object EngineScreen()
        {
            if (!plugin.Commands.Running) return new { ok = false, message = plugin.Commands.Status };
            OnScreen(() =>
            {
                var screen = plugin.Commands.Screen(plugin.PluginManager);
                if (screen == null) return;
                var window = new Window { Title = "Black box sur boutons · Commandes EM", Width = 1100, Height = 760, Content = new System.Windows.Controls.ScrollViewer { Content = screen }, Owner = Application.Current?.MainWindow };
                Theme.Apply(window);
                window.Show();
            });
            return Ok();
        }

        // The code copied on the site, from the clipboard (SimHub's window thread). null when saved, else why not.
        string Paste(bool automatic)
        {
            string text = "";
            try { text = Clipboard.GetText(); } catch { }
            var code = LinkCode.Parse(text);
            if (code == null && LinkCode.Foreign(text)) return automatic ? "" : "Ce code vient d'un autre site que endurance-manager.app : refusé, ta clé n'est envoyée nulle part.";
            if (code == null) return automatic ? "" : "Aucun code dans le presse-papiers. Sur le site : Espace pilote, « Crée ton code », puis reclique ici.";
            plugin.SaveCode(code.ToString());
            return null;
        }

        static void OnScreen(Action action, bool wait = true)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null) return;
            if (wait) dispatcher.Invoke(action); else dispatcher.BeginInvoke(action);
        }
    }
}