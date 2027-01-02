// La page « Black box sur boutons » de l'écran du plugin (maquette validée par Nathan le 23/11/2026,
// maquettes/black-box-boutons/) : tout l'écran du moteur de commandes, refait dans la page web. Le moteur tourne tel
// quel (sa DLL, compilée depuis src/commands/, CommandEngine.cs) ; il reste un assemblage à part, donc cette page lui parle par réflexion, avec exactement les
// appels que fait son propre écran (CommandsControl, src/commands/) : cocher une commande (SetCommandVisible),
// Tester (Mapper.Test), Préparer LMU (Preparer.Prepare des commandes LMU cochées), Annuler (Preparer.Undo), ouvrir le
// Control Mapper, exporter le profil Stream Deck, sauvegarder le mapping, valider une nouvelle version de LMU. Rien de ce
// que fait le moteur n'est réécrit. Si une version du moteur n'a plus ces noms, la page le dit et propose son
// ancien écran.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace EnduranceManager.SimHub
{
    public class CommandsPage
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        // The engine's kinds of command (its FunctionKind): the pit menu and LMU's API act at once; an LMU control
        // needs « Préparer LMU »; a keyboard combo is sent to LMU when it is in front.
        const int Pit = 0, LmuKey = 1, Api = 2, Combo = 3;

        readonly CommandEngine engine;
        readonly object gate = new object();
        // LMU's controls (Preparer.Controls → LmuControlsModel.DirectInput), read again every few seconds, as its screen does.
        object directInput;
        string lmuError;
        DateTime readAt = DateTime.MinValue;
        DateTime controlsAt = DateTime.MinValue;
        // A failed/unavailable read must never become evidence of missing bindings.
        object FreshControls() { lock(gate) return DateTime.UtcNow-controlsAt <= TimeSpan.FromSeconds(10) ? directInput : null; }
        int reading;
        // « Préparer LMU » / « Annuler »: its lines, shown under the button while it runs and after.
        readonly List<string> log = new List<string>();
        string summary;
        bool busy;
        volatile string lastTest;
        readonly Func<Sample?> sample;
        int testGeneration;

        public CommandsPage(CommandEngine engine, Func<Sample?> sample = null) { this.engine = engine; this.sample = sample; }

        // « Préparer LMU » seen from elsewhere (Repartir.cs, menu « Mes boutons ») : running, and its last line.
        public bool Preparing { get { lock (gate) return busy; } }
        public string PrepareSummary { get { lock (gate) return summary; } }

        object P => engine.Instance;

        // ── Reflection, kept to the names the engine uses ────────────────────────────────────────────────────────────
        static readonly ConcurrentDictionary<(Type,string),MemberInfo> members=new ConcurrentDictionary<(Type,string),MemberInfo>();
        static readonly ConcurrentDictionary<(Type,string,int),MethodInfo> methods=new ConcurrentDictionary<(Type,string,int),MethodInfo>();
        static object Get(object o, string name)
        {
            if (o == null) return null;
            var type = o as Type ?? o.GetType();
            var target = o is Type ? null : o;
            var member=members.GetOrAdd((type,name),k=>(MemberInfo)k.Item1.GetField(k.Item2,Any)??k.Item1.GetProperty(k.Item2,Any));
            if(member is FieldInfo field)return field.GetValue(target);
            return (member as PropertyInfo)?.GetValue(target,null);
        }

        static object Call(object o, string name, params object[] args)
        {
            var type = o as Type ?? o.GetType();
            var method = methods.GetOrAdd((type,name,args.Length),k=>k.Item1.GetMethods(Any).FirstOrDefault(m=>m.Name==k.Item2&&m.GetParameters().Length==k.Item3)
                ?? throw new MissingMethodException(k.Item1.Name,k.Item2));
            return method.Invoke(o is Type ? null : o, args);
        }

        Type Kind(string name) => P.GetType().Assembly.GetType("EnduranceManager.Commands." + name, true);

        static string Text(object o) => o?.ToString() ?? "";

        IEnumerable<object> Functions() => ((IEnumerable)Get(Kind("Catalog"), "All")).Cast<object>();

        // Its keys of LMU are listed as « Key.TC.Next »: found with or without « Key. ».
        object Function(string id) => Functions().FirstOrDefault(f => Text(Get(f, "Id")) == id) ?? Functions().FirstOrDefault(f => Text(Get(f, "Id")) == "Key." + id)
            ?? throw new ArgumentException("Commande inconnue : " + id);

        // ── What the page shows ─────────────────────────────────────────────────────────────────────────────────────
        // rows = false: the list of commands is taken from the last full reading (the Diagnostic and Stream Deck pages
        // do not show it). Building it reads every command of the engine on SimHub's thread: measured at ~50 ms on
        // Nathan's PC (Mesure avancée, 29/11/2026), every 1.5 s while one of these pages was open.
        public object State(bool rows = true)
        {
            if (P == null) return null;
            // The page shows the pit menu the engine read: kept fresh while it is open.
            engine.Touch();
            try
            {
                Read();
                object state = null;
                bool full = rows || Volatile.Read(ref lastRows) == null;
                // StreamDeckRoles only reads profile manifests on disk (the engine's 15 s cache).
                // This request runs on the HTTP worker, not SimHub's dispatcher.
                HashSet<string> deck = null;
                if (full)
                {
                    long scan = Perf.Begin();
                    try { deck = new HashSet<string>(((IEnumerable)SafeCall(P, "StreamDeckRoles") ?? new string[0]).Cast<object>().Select(Text)); }
                    finally { Perf.End("9f commandes EM · profils Stream Deck (hors fil SimHub)", scan); }
                }
                // Mesure avancée: the wait for SimHub's thread, then the reading of the engine on it.
                long queued = Perf.Begin();
                OnScreen(() =>
                {
                    Perf.End("9a commandes EM · attente du fil de SimHub", queued);
                    long run = Perf.Begin();
                    state = Build(full, deck);
                    Perf.End(full ? "9b commandes EM · lecture avec la liste (fil de SimHub)" : "9c commandes EM · lecture sans la liste (fil de SimHub)", run);
                });
                return state;
            }
            catch (Exception e)
            {
                return new { error = "La page ne sait pas lire cette version du moteur de commandes : " + ((e as TargetInvocationException)?.InnerException ?? e).Message };
            }
        }

        // The last list built (Build), for the readings that do not need it fresh. Dropped after each action of the page.
        List<object> lastRows;

        object Build(bool full, HashSet<string> deck)
        {
            var p = P;
            var settings = Get(p, "Settings");
            var visible = new HashSet<string>(((IEnumerable)Get(settings, "VisibleCommands") ?? new string[0]).Cast<object>().Select(Text));
            var output = Get(p, "Output");
            var mapper = Get(p, "Mapper");
            var service = Get(p, "Service");
            var preparer = Get(p, "Preparer");
            bool bridge = output != null && (bool)Get(output, "Bridge");
            object controls; string error;
            controls = FreshControls();
            lock (gate) { error = lmuError; }
            bool mapperReady = mapper != null && (bool)Get(mapper, "Ready");
            bool outputUsable = output != null && (bool)Get(output, "Usable");
            var stateMethod = Kind("Preparer").GetMethod("State", Any);
            var roleCache=new Dictionary<int,string>();
            Func<int,string> roleOf=i=>{if(!roleCache.TryGetValue(i,out string role))roleCache[i]=role=Text(Call(output,"OutputRole",i));return role;};
            var inputCache=new Dictionary<string,string>(StringComparer.Ordinal);

            var reused = Get(settings,"Reused") as IDictionary;
            var legacy = new HashSet<string>(((IEnumerable)Get(Kind("Catalog"),"LegacyCommands") ?? new string[0]).Cast<object>().Select(Text));
            long perfRows = Perf.Begin();
            var rows = full ? new List<object>() : Volatile.Read(ref lastRows);
            var functions=full?Functions().ToDictionary(f=>Text(Get(f,"Id")),StringComparer.Ordinal):null;
            if (full)
            foreach (var f in functions.Values)
            {
                string id = Text(Get(f, "Id")), role = Text(Get(f, "Role"));
                int kind = Convert.ToInt32(Get(f, "Kind"));
                bool? ready = null;
                string lmu = null;
                string dependency=kind==Combo?Text(Get(f,"SeatId")):null;
                object bindingFunction=kind==LmuKey?f:kind==Combo&&functions.TryGetValue(dependency,out var seat)?seat:null;
                string bindingRole=Text(Get(bindingFunction,"Role"));
                string remembered=bindingFunction!=null?Text(reused?[bindingRole]):"";
                int virtualButton=bindingFunction!=null&&output!=null?Convert.ToInt32(Call(output,"ButtonFor",bindingRole)):0;
                string candidate = "";
                bool reusePending = false, secondaryOccupied = false, routeConflict = false;
                if (bindingFunction!=null && controls != null && mapperReady && outputUsable)
                {
                    var args = new object[] { controls, bindingFunction, roleOf, bridge, false };
                    lmu = Text(stateMethod.Invoke(null, args));
                    ready = (bool)args[4];
                    candidate = Text(Call(Kind("Preparer"),"ReuseRole",controls,bindingFunction,roleOf,bridge));
                    reusePending = ready==true && virtualButton==0 && candidate!="" && candidate!=remembered;
                    // State also accepts a different output role; TestCore prefers our own output when it exists.
                    routeConflict=virtualButton>0 && (ready==false || (ready==true&&lmu.StartsWith("Prêt — ton bouton",StringComparison.Ordinal)));
                    if (reusePending||routeConflict) ready=false;
                    secondaryOccupied = ready==false && !reusePending && Call(Kind("LmuControlsModel"),"Binding",controls,"Alternative Input",Text(Get(bindingFunction,"LmuControl")))!=null;
                    if(kind==Combo)lmu=Text(Get(bindingFunction,"Label"))+" · "+lmu;
                }
                // Read-only: reuse the existing full input description (one-based number, device, axis/POV).
                // Include historical roles and the actual remembered route, without creating or changing any mapping.
                var roles = new HashSet<string>(StringComparer.Ordinal) { role };
                if (kind==LmuKey && virtualButton==0 && remembered!="") roles.Add(remembered);
                if (kind==LmuKey && virtualButton==0 && candidate!="") roles.Add(candidate);
                if (legacy.Contains(id)) roles.Add(Text(Call(Kind("Catalog"),"LegacyRole",id)));
                var buttons = new List<string>();
                bool physicalAssociated=false;
                foreach(string source in roles)
                {
                    if(output!=null)
                    {
                        if(!inputCache.TryGetValue(source,out string inputs))inputCache[source]=inputs=Text(Call(output,"AssignedInputs",source));
                        if(inputs!="") { buttons.Add(inputs);physicalAssociated=true; }
                    }
                    if(deck.Contains(source))buttons.Add("Stream Deck (profil détecté)");
                }
                buttons=buttons.Distinct().ToList();
                rows.Add(new
                {
                    id,
                    family = Text(Get(f, "Family")),
                    group = Text(Get(f, "Group")),
                    label = Text(Get(f, "Label")),
                    kind,
                    role,
                    on = visible.Contains(id),
                    buttons,
                    ready,
                    lmu,
                    virtualButton = virtualButton>0 ? (int?)virtualButton : null,
                    reusedRole = remembered!="" ? remembered : null,
                    candidateRole = candidate!="" ? candidate : null,
                    reusePending,
                    secondaryOccupied,
                    routeConflict,
                    physicalAssociated,
                    dependency,
                    seatLabel=kind==Combo?Text(Get(bindingFunction,"Label")):null,
                    prepareAssociated=physicalAssociated||(kind==Combo&&deck.Contains(role)),
                });
            }

            if (full) { Volatile.Write(ref lastRows, rows); Perf.End("9d commandes EM · liste : commandes et boutons du Control Mapper", perfRows); }
            long perfRest = Perf.Begin();
            var serviceState = Get(service, "State");
            bool connected = serviceState != null && (bool)Get(serviceState, "Connected");
            bool menu = serviceState != null && Get(serviceState, "Menu") != null;
            string readOnly = Text(Get(service, "ReadOnlyReason"));
            string notice = Text(Get(p, "UpdateNotice"));
            var checks = ((IEnumerable)SafeCall(p, "SelfCheck") ?? new object[0]).Cast<object>().Select(c => new { ok = (bool)Get(c, "Ok"), text = Text(Get(c, "Text")) }).ToList();
            List<string> lines;
            lock (gate) lines = log.ToList();
            var built = new
            {
                lmu = new
                {
                    connected,
                    menu,
                    readOnly = string.IsNullOrEmpty(readOnly) ? null : readOnly,
                    notice = string.IsNullOrEmpty(notice) ? null : notice,
                    version = Text(Get(p, "LmuVersion")),
                    controls = controls != null,
                    error,
                },
                writes = service != null && (bool)Get(service, "WritesEnabled"),
                mapper = new { ready = mapperReady, roles = mapper == null ? 0 : Convert.ToInt32(Get(mapper, "RoleCount")), status = Text(mapper == null ? null : Get(mapper, "Status")) },
                output = new { usable = outputUsable, bridge, name = output == null ? "" : Text(Call(output, "Describe")) },
                checks,
                rows,
                prepare = new { busy = busy || (preparer != null && (bool)Get(preparer, "Running")), summary, log = lines },
                test = lastTest,
                comboStatus=Text(Get(Get(p,"Combo"),"Status")),
                pitStatus = Text(Get(serviceState,"Status")),
                version = Text(Get(p, "Version")),
            };
            Perf.End("9e commandes EM · état LMU, Control Mapper et vérifications", perfRest);
            return built;
        }

        static object SafeCall(object o, string name) { try { return Call(o, name); } catch { return null; } }

        // LMU's controls, read off the screen's thread (LMU's REST API can be slow or closed).
        void Read()
        {
            if (DateTime.UtcNow - readAt < TimeSpan.FromSeconds(4) || Interlocked.Exchange(ref reading, 1) == 1) return;
            readAt = DateTime.UtcNow;
            var preparer = Get(P, "Preparer");
            var model = Kind("LmuControlsModel");
            Task.Run(async () =>
            {
                try
                {
                    var task = (Task)Call(preparer, "Controls", CancellationToken.None);
                    await task.ConfigureAwait(false);
                    var all = task.GetType().GetProperty("Result").GetValue(task, null);
                    var di = Call(model, "DirectInput", all);
                    lock (gate) { directInput = di; controlsAt = DateTime.UtcNow; lmuError = null; }
                }
                catch (Exception e)
                {
                    lock (gate) { directInput = null; controlsAt = DateTime.MinValue; lmuError = ((e as TargetInvocationException)?.InnerException ?? e).Message; }
                }
                finally { Volatile.Write(ref reading, 0); }
            });
        }

        // ── What the page asks ──────────────────────────────────────────────────────────────────────────────────────
        // The answer { ok, message } as the rest of the screen.
        public object Act(string what, string id, bool on, string menu = null, string pack = null)
        {
            if (P == null) return new { ok = false, message = engine.Status };
            Volatile.Write(ref lastRows, null);
            object answer = null;
            switch (what)
            {
                case "bbCheck":
                    OnScreen(() => Call(P, "SetCommandVisible", Text(Get(Function(id),"Id")), on));
                    return new { ok = true, message = (string)null };
                case "bbTest": OnScreen(() => answer = Test(Function(id))); return answer;
                case "bbPrepare": return Prepare(false, id == "associated");
                case "bbUndo": return Prepare(true);
                case "bbMapper":
                    OnScreen(() => { var mapper = Get(P, "Mapper"); if (mapper != null) Call(mapper, "OpenMapper"); });
                    return new { ok = true, message = (string)null };
                case "bbDeck":
                    var deckSize = DeckSize.Find(id);
                    string deckFile = deckSize.FileFor(pack ?? "essentiel");
                    OnScreen(() => { Call(P, "ExportStreamDeckProfile", deckFile, true, null); answer = new { ok = true, message = "Accepte le profil dans Stream Deck." }; });
                    return answer;
                case "bbDeckKeys":
                    OnScreen(() =>
                    {
                        string outDir = Text(Call(P, "ExportStreamDeckKeys", DeckSize.Keys15.EssentialFile, true, null));
                        int count = System.IO.Directory.Exists(outDir) ? System.IO.Directory.GetFiles(outDir, "*.shsdb").Length : 0;
                        answer = new { ok = true, message = count + " touches .shsdb exportées dans Documents\\Endurance Manager\\Touches Stream Deck." };
                    });
                    return answer;
                case "bbDeckUpdate":
                    // The commands on the screen's thread; closing Stream Deck and its files outside it (a few seconds).
                    var size = DeckSize.Find(id);
                    string chosenPack = string.IsNullOrEmpty(pack)
                        ? DeckInstall.InstalledPack(DeckInstall.Ours(size).FirstOrDefault())
                        : DeckSize.NormalizePack(pack);
                    string targetFile = size.FileFor(chosenPack);
                    string file = null;
                    OnScreen(() => file = Text(Call(P, "ExportStreamDeckProfile", targetFile, false, System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Endurance Manager"))));
                    var updated = DeckInstall.Update(size, file, on, menu, chosenPack);
                    // In Documents only once it is on the Stream Deck: until then « Nouveau profil » must stay.
                    if (updated.Ok) OnScreen(() => Call(P, "ExportStreamDeckProfile", targetFile, false, null));
                    return new { ok = updated.Ok, message = updated.Message };
                case "bbBackup":
                    OnScreen(() => { Call(P, "BackupMapping"); answer = new { ok = true, message = "Mapping sauvegardé dans " + Text(Get(P.GetType(), "BackupRoot")) + "." }; });
                    return answer;
                case "bbGarage":
                    OnScreen(() => Call(P, "AcknowledgeLmuVersion"));
                    return new { ok = true, message = "Commandes du stand réactivées pour cette version de LMU." };
                case "bbWrites":
                    OnScreen(() => Call(Get(P, "Service"), "EnableWrites", on));
                    return new { ok = true, message = on ? "Commandes du stand actives." : "Commandes du stand suspendues." };
                default: return new { ok = false, message = "Inconnu : " + what };
            }
        }

        // Its « Tester » beside each command: what it says, word for word.
        object Test(object f)
        {
            var mapper = Get(P, "Mapper");
            string label = Text(Get(f, "Label"));
            if (mapper == null) return Said("Control Mapper pas encore prêt.", false);
            int token=Interlocked.Increment(ref testGeneration);
            string id=Text(Get(f,"Id"));
            Sample? before=sample?.Invoke();
            bool sent = (bool)Call(mapper, "Test", f);
            int kind = Convert.ToInt32(Get(f, "Kind"));
            if (kind == Combo)
                return Said(sent ? "Test « " + label + " » : retourne dans LMU en vue cockpit (10 s max)." : Text(Get(Get(P,"Combo"),"Status")),sent);
            string end = !sent ? (kind == Pit || kind == Api ? "commande indisponible." : "rien envoyé, préparer LMU d'abord ou vérifier la sortie.")
                : kind == Pit ? "demande transmise à la file du stand ; résultat dans l’état du menu." : kind==Api ? "demande API lancée ; effet non confirmé." : "impulsion envoyée ; effet non confirmé.";
            var result=Said("Test « " + label + " » : " + end, sent);
            if(sent && kind==LmuKey && before.HasValue && CommandFeedback.Value(id,before.Value).HasValue)
                Task.Run(async()=>{
                    var first=before.Value;
                    for(int i=0;i<15;i++) {
                        await Task.Delay(100).ConfigureAwait(false);
                        if(token!=Volatile.Read(ref testGeneration))return;
                        var after=sample?.Invoke();
                        if(!after.HasValue||!CommandFeedback.SameContext(first,after.Value))return;
                        string observed=CommandFeedback.Observed(id,first,after.Value);
                        if(observed!=null) { lastTest="Test « "+label+" » : "+observed;return; }
                    }
                    if(token==Volatile.Read(ref testGeneration))lastTest="Test « "+label+" » : impulsion envoyée, aucun changement mesurable (limite ou commande non reçue).";
                });
            return result;
        }

        // One of the engine's commands by its id (« TC.Next »…), as its Tester does, for the wheel's black box
        // (BlackBoxPages.cs, page Électronique): null when sent, otherwise a short reason for the dash's title bar.
        public string Send(string id) => SendCore(id, "Test");

        // Automatic profiles use shorter impulses; the manual tester and black box stay unchanged.
        public string SendProfile(string id) => SendCore(id, "TestProfile");

        string SendCore(string id, string method)
        {
            if (P == null) return "moteur de commandes absent";
            string why = null;
            try
            {
                OnScreen(() =>
                {
                    var mapper = Get(P, "Mapper");
                    if (mapper == null) { why = "Control Mapper pas prêt"; return; }
                    if (!(bool)Call(mapper, method, Function(id))) why = "Préparer LMU dans Black box sur boutons";
                });
            }
            catch (Exception e) { why = Message(e); }
            return why;
        }

        object Said(string text, bool ok) { lastTest = text; return new { ok, message = text }; }

        // « Préparer LMU »: the LMU controls ticked (as its screen picks them); « Annuler »: what the engine added, only that.
        // Reset already fetched and verified a fresh directInput after the explicit destructive operation.
        // Never use the page's pre-reset cache for this path.
        internal object PrepareAfterReset(object controls) => Prepare(false,false,controls);
        internal object PrepareKeeping(bool associatedOnly,Action backup)=>Prepare(false,associatedOnly,null,backup);

        // Called only by the explicit maintenance action on the HTTP worker. Do not unlink Control Mapper until
        // the existing engine undo has finished and its formerly owned bindings have actually disappeared from LMU.
        internal bool UndoForCleanup(out string message)
        {
            var dispatcher=Application.Current?.Dispatcher;
            if(dispatcher!=null&&dispatcher.CheckAccess()){message="Maintenance à lancer depuis l’écran web.";return false;}
            var prepared=new List<(string Control,string Device,int Id)>();
            OnScreen(()=>{
                var items=Get(Get(P,"Settings"),"Prepared") as IEnumerable;
                if(items!=null)foreach(var entry in items)prepared.Add((Text(Get(entry,"Control")),Text(Get(entry,"Device")),Convert.ToInt32(Get(entry,"LmuId"))));
            });
            var result=Newtonsoft.Json.Linq.JObject.FromObject(Prepare(true));
            if((bool?)result["ok"]!=true){message=(string)result["message"];return false;}
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(Preparing&&timer.Elapsed.TotalSeconds<45)Thread.Sleep(100);
            if(Preparing){message="Retrait LMU encore en cours ; aucune liaison Control Mapper effacée.";return false;}
            if(!(PrepareSummary??"").StartsWith("Annulé :",StringComparison.Ordinal)){message=PrepareSummary??"Retrait LMU non confirmé.";return false;}
            try {
                var task=(Task)Call(Get(P,"Preparer"),"Controls",CancellationToken.None);
                task.GetAwaiter().GetResult();
                var di=Call(Kind("LmuControlsModel"),"DirectInput",task.GetType().GetProperty("Result").GetValue(task,null));
                foreach(var e in prepared){var current=Call(Kind("LmuControlsModel"),"Binding",di,"Alternative Input",e.Control);if(current!=null&&Text(Get(current,"Device"))==e.Device&&Convert.ToInt32(Get(current,"Id"))==e.Id){message="LMU a conservé "+e.Control+" ; nettoyage Control Mapper annulé.";return false;}}
                message=null;return true;
            }catch(Exception e){message="Retrait LMU non vérifiable : "+Message(e);return false;}
        }
        object Prepare(bool undo, bool associatedOnly=false, object resetControls=null,Action backup=null)
        {
            object controls = resetControls ?? FreshControls();
            if (controls == null) { Read(); return new { ok=false,message="Commandes LMU non vérifiables. Lance LMU et attends leur lecture." }; }
            lock(gate)
            {
                if(busy)return new {ok=false,message="Une opération de préparation est déjà en cours."};
                busy=true;
            }
            Task work=null;
            string blocked=null;
            try
            {
                var deckRoles=!undo&&associatedOnly?new HashSet<string>(((IEnumerable)SafeCall(P,"StreamDeckRoles")??new string[0]).Cast<object>().Select(Text)):new HashSet<string>();
                OnScreen(()=>
                {
                    var p=P;var preparer=Get(p,"Preparer");var output=Get(p,"Output");var mapper=Get(p,"Mapper");
                    if(preparer==null||(bool)Get(preparer,"Running")){blocked="Préparation LMU indisponible ou déjà en cours.";return;}
                    if(!undo && (output==null || !(bool)Get(output,"Usable") || mapper==null || !(bool)Get(mapper,"Ready"))){blocked="Control Mapper ou sortie manette indisponible.";return;}
                    Action<string> line=t=>{lock(gate){log.Add(t);summary=t;}};
                    if(!undo)
                    {
                        var settings=Get(p,"Settings");
                        var visible=new HashSet<string>(((IEnumerable)Get(settings,"VisibleCommands")??new string[0]).Cast<object>().Select(Text));
                        var reused=Get(settings,"Reused") as IDictionary;
                        var state=Kind("Preparer").GetMethod("State",Any);
                        bool bridge=(bool)Get(output,"Bridge");Func<int,string> roleOf=i=>Text(Call(output,"OutputRole",i));
                        var list=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(Kind("CommandFunction")));
                        var functions=Functions().ToList();
                        var dependencies=new HashSet<string>(functions.Where(f=>Convert.ToInt32(Get(f,"Kind"))==Combo&&visible.Contains(Text(Get(f,"Id")))&&(!associatedOnly||Text(Call(output,"AssignedInputs",Text(Get(f,"Role"))))!=""||deckRoles.Contains(Text(Get(f,"Role"))))).Select(f=>Text(Get(f,"SeatId"))),StringComparer.Ordinal);
                        foreach(var f in functions.Where(f=>Convert.ToInt32(Get(f,"Kind"))==LmuKey&&(visible.Contains(Text(Get(f,"Id")))||dependencies.Contains(Text(Get(f,"Id"))))))
                        {
                            string role=Text(Get(f,"Role"));
                            string candidate=Text(Call(Kind("Preparer"),"ReuseRole",controls,f,roleOf,bridge));
                            int own=Convert.ToInt32(Call(output,"ButtonFor",role));
                            string remembered=Text(reused?[role]);
                            // A detected reusable binding is not ready for the plugin until its reuse is saved.
                            var args=new object[]{controls,f,roleOf,bridge,false};string description=Text(state.Invoke(null,args));
                            bool ready=(bool)args[4];
                            bool reuseNeeded=ready&&own==0&&candidate!=""&&candidate!=remembered;
                            bool occupied=!ready&&Call(Kind("LmuControlsModel"),"Binding",controls,"Alternative Input",Text(Get(f,"LmuControl")))!=null;
                            bool associated=Text(Call(output,"AssignedInputs",role))!=""||(remembered!=""&&Text(Call(output,"AssignedInputs",remembered))!="")||(candidate!=""&&Text(Call(output,"AssignedInputs",candidate))!="");
                            if(associatedOnly&&!associated&&!dependencies.Contains(Text(Get(f,"Id"))))continue;
                            bool conflict=own>0&&(!ready||description.StartsWith("Prêt — ton bouton",StringComparison.Ordinal));
                            if(conflict&&resetControls==null)continue; // never release a conflicting output automatically
                            if(resetControls!=null||reuseNeeded||(!ready&&!occupied))list.Add(f);
                        }
                        if(list.Count==0){blocked="Aucune nouvelle liaison à préparer dans cette sélection. Les liaisons existantes restent intactes.";return;}
                        Call(mapper,"RefreshRoles");
                        lock(gate){log.Clear();summary="Préparation de "+list.Count+" commande(s) explicitement choisies…";}
                        work=Task.Run(async()=>{if(backup!=null){line("Sauvegarde des commandes existantes…");backup();line("Sauvegarde terminée. Préparation des liaisons manquantes…");}await (Task)Call(preparer,backup!=null?"PrepareKeeping":"Prepare",list,line,CancellationToken.None);});
                    }
                    else
                    {
                        lock(gate){log.Clear();summary="Annulation…";}
                        work=Task.Run(()=>(Task)Call(preparer,"Undo",line,CancellationToken.None));
                    }
                });
            }
            catch(Exception e){blocked=Message(e);}
            if(work==null){lock(gate){busy=false;}return new {ok=false,message=blocked??"Préparation indisponible."};}
            work.ContinueWith(t=>
            {
                lock(gate)
                {
                    busy=false;directInput=null;controlsAt=DateTime.MinValue;
                    if(t.IsFaulted)summary=(undo?"Annulation interrompue : ":"Préparation interrompue : ")+Message(t.Exception);
                }
                Volatile.Write(ref lastRows,null);readAt=DateTime.MinValue;
            });
            return new {ok=true,message=(string)null};
        }

        static string Message(Exception e)
        {
            while (e is AggregateException || e is TargetInvocationException) { if (e.InnerException == null) break; e = e.InnerException; }
            return e.Message;
        }

        static void OnScreen(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess()) action();
            else dispatcher.Invoke(action);
        }
    }
}
