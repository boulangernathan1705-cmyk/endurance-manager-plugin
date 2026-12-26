// Le mur des stands en fenêtre (22/11/2026) : le plugin sert la page du mur (src/mur/, rangée dans la DLL) sur ce PC et
// sur le wifi, port 8686. « Ouvrir le mur » l'ouvre dans une fenêtre d'Edge sans barre (mode application), à la place
// et à la taille où le pilote l'a laissée ; une tablette ou un téléphone sur le même réseau ouvre la même adresse.
// La page lit /vue quatre fois par seconde : le mur fait par Wall.cs, en JSON. Rien ne part sur Internet.
// Un petit serveur à la main (TcpListener) : HttpListener demanderait les droits d'administrateur pour le wifi.
// Il sert aussi l'écran du plugin (src/ecran/, ScreenApi.cs) : /ecran/, /etat et /action, sur ce PC seulement. Il tourne
// toujours sur ce PC pour l'écran, et s'ouvre au wifi seulement quand le module Mur des stands est allumé.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using Newtonsoft.Json;

namespace EnduranceManager.SimHub
{
    public class WallServer
    {
        public const int FirstPort = 8686;
        readonly Func<object> view;
        readonly Func<object> dash;
        readonly Func<object> dashFast;
        readonly Func<object> traffic;
        readonly Action<int, int, int, int> placed;
        readonly Func<string, object> state;
        readonly Func<string, object> act;
        TcpListener listener;
        public bool Network { get; private set; }
        Thread thread;
        readonly object workerGate = new object();
        readonly Queue<Request> requests = new Queue<Request>();
        int workers, idleWorkers;
        sealed class Request { public TcpClient Client; public bool Local; public string Address; public Timer Deadline; }
        readonly object trafficGate = new object();
        object trafficSource;
        byte[] trafficJson;
        volatile bool running;
        readonly ScreenReadCache<IPAddress> networkAddress = new ScreenReadCache<IPAddress>(TimeSpan.FromSeconds(30));
        bool networkEvents;
        public int Port { get; private set; }
        public string Error { get; private set; }

        // view: what /vue answers (the wall and the active profile); placed: the window's place and size, from this PC.
        // state, act: the plugin's screen (ScreenApi), on this PC only; state gets the query (« bb=1 »: the page of the command engine).
        public WallServer(Func<object> view, Action<int, int, int, int> placed, Func<string, object> state = null, Func<string, object> act = null, Func<object> traffic = null, Func<object> dash = null, Func<object> dashFast = null)
        {
            this.view = view;
            this.dash = dash;
            this.dashFast = dashFast;
            this.traffic = traffic;
            this.placed = placed;
            this.state = state;
            this.act = act;
        }

        public bool Running => running;

        // network: also on the wifi (the tablet), else on this PC alone. The same port as before when free (the screen's
        // page keeps its address), else the next one.
        public void Start(bool network = true)
        {
            if (running && network == Network) return;
            if (running) Stop();
            var ports = new List<int>();
            if (Port != 0) ports.Add(Port);
            for (int port = FirstPort; port < FirstPort + 5; port++) if (!ports.Contains(port)) ports.Add(port);
            foreach (int port in ports)
            {
                foreach (var address in network ? new[] { IPAddress.Any, IPAddress.Loopback } : new[] { IPAddress.Loopback })
                    // Exclusive: Windows otherwise lets 127.0.0.1 take a port another program (SimHub's own plugin, during the
                    // tests) holds on every address; the tablet would then reach that program. Taken: the next port.
                    try { var l = new TcpListener(address, port); if (Environment.OSVersion.Platform == PlatformID.Win32NT) l.ExclusiveAddressUse = true; l.Start(); listener = l; Port = port; Network = address.Equals(IPAddress.Any); break; }
                    catch (Exception e) { Error = e.Message; }
                if (listener != null) break;
            }
            if (listener == null) return;
            Error = null;
            networkAddress.Invalidate();
            // Subscription follows the server lifetime. TTL remains a fallback if notifications are unavailable.
            if (!networkEvents)
            {
                try { NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged; networkEvents = true; } catch { }
            }
            running = true;
            var active = listener;
            thread = new Thread(() => Loop(active)) { IsBackground = true, Name = "EnduranceManager.Mur" };
            thread.Start();
        }

        public void Stop()
        {
            running = false;
            if (networkEvents)
            {
                try { NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged; } catch { }
                networkEvents = false;
            }
            networkAddress.Invalidate();
            try { listener?.Stop(); } catch { }
            listener = null;
        }

        // Limits (0.3.0, docs/securite-0.3.0.md): at most 24 requests served at once, 16 from the network, 6 from one
        // address; a request must arrive whole within 3 s and be answered within 5 s; a body over 64 Ko is refused.
        // A slow or flooding device on the wifi can no longer hold the plugin's threads.
        public const int MaxConnections = 24, MaxNetwork = 16, MaxPerAddress = 6, MaxBody = 65536;
        const int HeadMs = 3000, TotalMs = 5000;
        int open, openNetwork;
        readonly Dictionary<string, int> perAddress = new Dictionary<string, int>();
        // The key the tablet needs (QR code and address of the plugin's screen), kept in the plugin's settings.
        public string Key { get; set; }
        // The dash's routes (DEV edition only); the tests switch them on to check the stream itself.
        internal bool DashRoutes = BuildEdition.Developer;

        void Loop(TcpListener active)
        {
            while (running && ReferenceEquals(listener, active))
            {
                TcpClient client;
                try { client = active.AcceptTcpClient(); } catch { if (!running || !ReferenceEquals(listener,active)) return; Thread.Sleep(200); continue; }
                if (!running || !ReferenceEquals(listener,active)) {client.Dispose();return;}
                var remote = (client.Client.RemoteEndPoint as IPEndPoint)?.Address;
                bool local = remote != null && IPAddress.IsLoopback(remote);
                string address = remote?.ToString() ?? "?";
                if (!Admit(local, address)) { try { client.Client.Close(0); } catch { } client.Dispose(); continue; }
                var request = new Request {Client=client,Local=local,Address=address};
                try
                {
                    request.Deadline = new Timer(_ => { try { client.Client.Close(0); } catch { } }, null, TotalMs, Timeout.Infinite);
                    Enqueue(request);
                }
                catch { request.Deadline?.Dispose(); Leave(local,address); client.Dispose(); }
            }
        }

        // Dedicated elastic workers, not SimHub's pool. Admission still caps clients, reserving slots for local requests.
        // Idle workers retire; deadlines start at acceptance, including any time queued.
        void Enqueue(Request request)
        {
            lock(workerGate)
            {
                if(requests.Count>=idleWorkers && workers<MaxConnections)
                {
                    var t=new Thread(WorkRequests,256*1024){IsBackground=true,Name="EnduranceManager.Mur.Requete"};
                    workers++;
                    try {t.Start();Perf.Count("Mur · threads serveur créés");}
                    catch {workers--;if(workers==0)throw;}
                }
                if(workers==0)throw new InvalidOperationException("Serveur sans worker");
                requests.Enqueue(request);Monitor.Pulse(workerGate);
            }
        }
        void WorkRequests()
        {
            while(true)
            {
                Request request;
                lock(workerGate)
                {
                    while(requests.Count==0)
                    {
                        idleWorkers++;
                        bool signaled;
                        try {signaled=Monitor.Wait(workerGate,15000);} finally {idleWorkers--;}
                        if(!signaled && requests.Count==0){workers--;return;}
                    }
                    request=requests.Dequeue();
                }
                try {Serve(request.Client,request.Local,request.Deadline);}
                catch (Exception failure) { Report.Error("WallServer.Serve", failure); }
                finally {request.Deadline?.Dispose();request.Client.Dispose();Leave(request.Local,request.Address);}
            }
        }

        // The plugin publishes immutable traffic snapshots. Serialize one reference once for all viewers.
        byte[] TrafficBytes()
        {
            var frame=traffic();
            lock(trafficGate)
            {
                if(trafficJson!=null && ReferenceEquals(frame,trafficSource))return trafficJson;
                var bytes=Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(frame));
                trafficSource=frame;trafficJson=bytes;return bytes;
            }
        }

        // Fast dash frames: the reading thread calls DashPulse after each new frame; each open stream wakes, sends the
        // frame once (same reference = nothing sent) and sleeps. A comment line each second detects a closed window.
        readonly object dashGate = new object();
        long dashVersion;
        public void DashPulse() { lock (dashGate) { dashVersion++; Monitor.PulseAll(dashGate); } }
        internal const int DashStreamMaxMinutes = 30;
        void DashStream(Stream stream)
        {
            var head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream; charset=utf-8\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\nConnection: keep-alive\r\n\r\nretry: 500\n\n");
            stream.Write(head, 0, head.Length); stream.Flush();
            object sent = new object();
            long seen = -1;
            var until = DateTime.UtcNow.AddMinutes(DashStreamMaxMinutes);
            Perf.Count("Dash · flux poussé ouvert");
            while (running && DateTime.UtcNow < until)
            {
                bool pulsed;
                lock (dashGate) { if (dashVersion == seen) Monitor.Wait(dashGate, 1000); pulsed = dashVersion != seen; seen = dashVersion; }
                var frame = dashFast();
                byte[] message;
                if (ReferenceEquals(frame, sent)) { if (pulsed) continue; message = Comment; }
                else
                {
                    long perf = Perf.Begin();
                    message = Encoding.UTF8.GetBytes("data: " + JsonConvert.SerializeObject(frame) + "\n\n");
                    sent = frame;
                    Perf.End("Dash · flux rapide", perf); Perf.Count("Dash · octets rapides", message.Length);
                }
                // A window closed: the write fails and the stream ends (the worker returns to the pool).
                stream.Write(message, 0, message.Length); stream.Flush();
            }
        }
        static readonly byte[] Comment = Encoding.ASCII.GetBytes(":\n\n");

        bool Admit(bool local, string address)
        {
            lock (perAddress)
            {
                if (open >= MaxConnections) return false;
                if (!local)
                {
                    perAddress.TryGetValue(address, out int mine);
                    if (openNetwork >= MaxNetwork || mine >= MaxPerAddress) return false;
                    perAddress[address] = mine + 1;
                    openNetwork++;
                }
                open++;
                return true;
            }
        }

        void Leave(bool local, string address)
        {
            lock (perAddress)
            {
                open--;
                if (local) return;
                openNetwork--;
                if (perAddress.TryGetValue(address, out int mine) && mine > 1) perAddress[address] = mine - 1; else perAddress.Remove(address);
            }
        }

        // For the diagnostic and the tests: requests being served now.
        public int Serving { get { lock (perAddress) return open; } }

        static bool IsAddressHost(string host)
        {
            // « 192.168.1.20:8686 », « localhost:8686 », « [::1]:8686 »: an address, never a name (no DNS rebinding).
            string name = host.StartsWith("[") ? host.Substring(1, Math.Max(0, host.IndexOf(']') - 1)) : host.Contains(":") ? host.Substring(0, host.LastIndexOf(':')) : host;
            return name == "localhost" || IPAddress.TryParse(name, out _);
        }

        static string Cookie(List<string> head, string name)
        {
            foreach (var part in Header(head, "cookie").Split(';'))
            {
                var kv = part.Trim().Split(new[] { '=' }, 2);
                if (kv.Length == 2 && kv[0] == name) return kv[1];
            }
            return null;
        }

        void Serve(TcpClient client, bool local, Timer deadline = null)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = HeadMs; client.SendTimeout = 3000;
                    var stream = client.GetStream();
                    long perfHead = Perf.Begin();
                    using var input = new BufferedStream(stream,4096);
                    var head = ReadHead(input, HeadMs);
                    if (head == null) return;
                    var parts = head.Count > 0 ? head[0].Split(' ') : new string[0];
                    if (parts.Length < 2 || (parts[0] != "GET" && parts[0] != "POST")) { Send(stream, 405, "text/plain", Encoding.UTF8.GetBytes("GET ou POST")); return; }
                    string target = parts[1], path = target.Split('?')[0].TrimStart('/'), query = target.Contains("?") ? target.Substring(target.IndexOf('?') + 1) : "";
                    string host = Header(head, "host").ToLowerInvariant();
                    // A page of another site (Sec-Fetch-Site sent by Edge, Chrome, WebView2) never reads nor drives the plugin.
                    string site = Header(head, "sec-fetch-site").ToLowerInvariant();
                    bool crossSite = site == "cross-site" || site == "same-site";
                    if (!IsAddressHost(host) || (crossSite && path != "" && path != "index.html")) { Send(stream, 403, "text/plain", Encoding.UTF8.GetBytes("Interdit")); return; }
                    // The screen: this PC only, asked by its own page (a header no other site can send without asking first),
                    // with a Host of this PC (no page of the web renamed to point here).
                    bool screen = local && Header(head, "x-em") == "1" && (host.StartsWith("localhost:") || host.StartsWith("127.0.0.1:"));
                    if (path == "etat" || path == "action")
                    {
                        if (!screen || state == null) { Send(stream, 403, "text/plain", Encoding.UTF8.GetBytes("Interdit")); return; }
                        object answer;
                        // Mesure avancée: the whole request by kind of page, then building, JSON and sending apart.
                        long perfAsk = Perf.Begin();
                        string kind = path == "etat" && perfAsk != 0 ? Perf.ScreenKind(query) : null;
                        if (path == "etat")
                        {
                            if (kind != null) { Perf.End("8r écran · réception de la requête (connexion locale)", perfHead); Perf.Count("Écran · /etat · " + kind); Perf.Ui(query); }
                            answer = state(query);
                            Perf.End("8a écran · construire l'état · " + kind, perfAsk);
                        }
                        else
                        {
                            if (parts[0] != "POST") { Send(stream, 405, "text/plain", Encoding.UTF8.GetBytes("POST")); return; }
                            if (!int.TryParse(Header(head, "content-length"), out int length) || length < 0) { Send(stream, 411, "text/plain", Encoding.UTF8.GetBytes("Longueur requise")); return; }
                            if (length > MaxBody) { Send(stream, 413, "text/plain", Encoding.UTF8.GetBytes("Trop gros")); return; }
                            string body = ReadBody(input, length);
                            if (body == null) return;
                            answer = act(body);
                        }
                        long perfJson = Perf.Begin();
                        var json = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(answer));
                        if (kind != null) { Perf.End("8b écran · JSON · " + kind, perfJson); Perf.Count("Écran · octets de /etat", json.Length); }
                        long perfSend = Perf.Begin();
                        Send(stream, 200, "application/json; charset=utf-8", json);
                        if (kind != null) { Perf.End("8c écran · envoi", perfSend); Perf.End("8 écran · total · " + kind, perfAsk); }
                        return;
                    }
                    if (parts[0] != "GET") { Send(stream, 405, "text/plain", Encoding.UTF8.GetBytes("GET")); return; }
                    if (path == "ecran") path = "ecran/";
                    if (path.StartsWith("ecran/"))
                    {
                        if (!local) { Send(stream, 403, "text/plain", Encoding.UTF8.GetBytes("Interdit")); return; }
                        if (path == "ecran/dash-fast" && DashRoutes && dashFast != null)
                        {
                            long perf = Perf.Begin();
                            var body = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(dashFast()));
                            Send(stream, 200, "application/json; charset=utf-8", body);
                            Perf.End("Dash · flux rapide", perf); Perf.Count("Dash · octets rapides", body.Length);
                            return;
                        }
                        // The dash's fast figures pushed as soon as they are read (Server-Sent Events): no polling, no
                        // connection per frame. One open stream per dash window, this PC only, ended with the server.
                        if (path == "ecran/dash-flux" && DashRoutes && dashFast != null)
                        {
                            deadline?.Change(Timeout.Infinite, Timeout.Infinite);
                            client.NoDelay = true;
                            DashStream(stream);
                            return;
                        }
                        if (path == "ecran/dash-vue" && DashRoutes && dash != null)
                        {
                            long perfDash = Perf.Begin();
                            var body = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(dash()));
                            Send(stream, 200, "application/json; charset=utf-8", body);
                            Perf.End("Dash · vue lente", perfDash); Perf.Count("Dash · octets vue lente", body.Length);
                            return;
                        }
                        if (path == "ecran/") path = "ecran/index.html";
                        if (Files.TryGetValue(path, out var page)) Send(stream, 200, Type(path), page);
                        else Send(stream, 404, "text/plain", Encoding.UTF8.GetBytes("Introuvable"));
                        return;
                    }
                    // The mur: on the wifi only while its module is on (the server stays up on this PC for the screen),
                    // and with the key shown by the plugin (QR code): once given, a cookie keeps it on the tablet.
                    if (!local && !Network) { Send(stream, 403, "text/plain", Encoding.UTF8.GetBytes("Interdit")); return; }
                    string cookie = null;
                    if (!local && !string.IsNullOrEmpty(Key))
                    {
                        string given = Query(query, "k");
                        if (given == Key) cookie = "em_mur=" + Key + "; Path=/; Max-Age=31536000; SameSite=Strict; HttpOnly";
                        else if (Cookie(head, "em_mur") != Key) { Send(stream, 403, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Locked)); return; }
                    }
                    if (path == "vue")
                    {
                        long perfVue = Perf.Begin();
                        var json = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(view()));
                        Send(stream, 200, "application/json; charset=utf-8", json, cookie);
                        if (perfVue != 0) { Perf.End(local ? "10 mur · /vue (ce PC)" : "10 mur · /vue (tablette)", perfVue); Perf.Count("Mur · octets de /vue", json.Length); }
                    }
                    else if (path == "traffic" && traffic != null)
                    {
                        long perfTraffic=Perf.Begin();
                        var json = TrafficBytes();
                        Send(stream, 200, "application/json; charset=utf-8", json, cookie);
                        Perf.End("10 mur · /traffic",perfTraffic);Perf.Count("Mur · requêtes /traffic");
                    }
                    else if (path == "pits")
                    {
                        var json = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(PitMemory.Answer(name => Query(query, name))));
                        Send(stream, 200, "application/json; charset=utf-8", json, cookie);
                    }
                    else if (path == "place")
                    {
                        var q = Query(query);
                        if (local && q.TryGetValue("x", out int x) && q.TryGetValue("y", out int y) && q.TryGetValue("w", out int w) && q.TryGetValue("h", out int h) && w > 200 && h > 150 && w < 20000 && h < 20000)
                            placed(x, y, w, h);
                        Send(stream, 204, "text/plain", new byte[0]);
                    }
                    else if (Files.TryGetValue(path == "" ? "index.html" : path, out var file))
                        Send(stream, 200, Type(path == "" ? "index.html" : path), file, cookie);
                    else Send(stream, 404, "text/plain", Encoding.UTF8.GetBytes("Introuvable"));
                }
                catch (Exception failure) { Report.Error("WallServer.Request", failure); }
            }
        }

        // What a tablet without the key sees: where to find the right address.
        const string Locked = "<!doctype html><meta charset=utf-8><meta name=viewport content=\"width=device-width\"><title>Mur des stands</title>"
            + "<body style=\"font:18px system-ui;background:#0b0f14;color:#e6edf3;padding:24px\"><h1>Mur des stands</h1>"
            + "<p>Ouvre l'adresse affichée dans le plugin (page Mur des stands) ou scanne son QR code : elle contient la clé de ce PC.</p>";

        static string Query(string query, string name)
        {
            foreach (var pair in query.Split('&'))
            {
                var kv = pair.Split(new[] { '=' }, 2);
                if (kv.Length == 2 && kv[0] == name) return Uri.UnescapeDataString(kv[1]);
            }
            return null;
        }

        // The request's lines up to the blank one: the request line, then the headers.
        // null when it did not come whole in time (or was over 16 Ko).
        static List<string> ReadHead(Stream stream, int ms)
        {
            var bytes = new List<byte>();
            var clock = Stopwatch.StartNew();
            int b;
            while (true)
            {
                if (bytes.Count >= 16384 || clock.ElapsedMilliseconds > ms) return null;
                b = stream.ReadByte();
                if (b < 0) return null;
                bytes.Add((byte)b);
                int n = bytes.Count;
                if (n >= 4 && bytes[n - 4] == '\r' && bytes[n - 3] == '\n' && bytes[n - 2] == '\r' && bytes[n - 1] == '\n') break;
            }
            return Encoding.ASCII.GetString(bytes.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        static string Header(List<string> head, string name)
        {
            foreach (var line in head.Skip(1))
            {
                int colon = line.IndexOf(':');
                if (colon > 0 && line.Substring(0, colon).Trim().Equals(name, StringComparison.OrdinalIgnoreCase)) return line.Substring(colon + 1).Trim();
            }
            return "";
        }

        // null when the body announced did not come whole.
        static string ReadBody(Stream stream, int length)
        {
            var body = new byte[length];
            int read = 0;
            while (read < length) { int n = stream.Read(body, read, length - read); if (n <= 0) return null; read += n; }
            return Encoding.UTF8.GetString(body, 0, read);
        }

        static Dictionary<string, int> Query(string query)
        {
            var values = new Dictionary<string, int>();
            foreach (var pair in query.Split('&'))
            {
                var kv = pair.Split('=');
                if (kv.Length == 2 && int.TryParse(kv[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) values[kv[0]] = value;
            }
            return values;
        }

        static void Send(Stream stream, int code, string type, byte[] body, string cookie = null)
        {
            string status = code == 200 ? "OK" : code == 204 ? "No Content" : code == 403 ? "Forbidden" : code == 404 ? "Not Found" : code == 411 ? "Length Required" : code == 413 ? "Payload Too Large" : "Method Not Allowed";
            // No other site may frame or sniff these pages; nothing is cached.
            var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {code} {status}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\n"
                + (cookie != null ? "Set-Cookie: " + cookie + "\r\n" : "") + "Connection: close\r\n\r\n");
            stream.Write(head, 0, head.Length);
            stream.Write(body, 0, body.Length);
        }

        static string Type(string path) =>
            path.EndsWith(".html") ? "text/html; charset=utf-8" : path.EndsWith(".css") ? "text/css; charset=utf-8" : path.EndsWith(".js") ? "text/javascript; charset=utf-8"
            : path.EndsWith(".woff2") ? "font/woff2" : path.EndsWith(".svg") ? "image/svg+xml" : path.EndsWith(".jpg") ? "image/jpeg" : path.EndsWith(".png") ? "image/png" : "application/octet-stream";

        // The pages and their files, kept in the DLL (EmbeddedResource mur/… at the root, ecran/… under /ecran/).
        static readonly Dictionary<string, byte[]> Files = Load();
        static Dictionary<string, byte[]> Load()
        {
            var files = new Dictionary<string, byte[]>();
            var assembly = typeof(WallServer).Assembly;
            foreach (var name in assembly.GetManifestResourceNames())
            {
                string key = name.Replace('\\', '/');
                if (!key.StartsWith("mur/") && !key.StartsWith("ecran/")) continue;
                using (var stream = assembly.GetManifestResourceStream(name))
                using (var memory = new MemoryStream()) { stream.CopyTo(memory); files[key.StartsWith("mur/") ? key.Substring(4) : key] = memory.ToArray(); }
            }
            return files;
        }

        // A new key for the tablets (10 letters and digits, no look-alikes): the old address stops working.
        public static string NewKey()
        {
            const string letters = "abcdefghjkmnpqrstuvwxyz23456789";
            var bytes = new byte[10];
            using (var random = System.Security.Cryptography.RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return new string(bytes.Select(b => letters[b % letters.Length]).ToArray());
        }

        // ── Addresses ───────────────────────────────────────────────────────────────────────────────────────────────
        public string LocalUrl => "http://localhost:" + Port + "/";
        public string ScreenUrl => "http://localhost:" + Port + "/ecran/";

        // The address a tablet on the same network types: this PC's address on its wifi or cable.
        public string NetworkUrl
        {
            get
            {
                try
                {
                    // Cache only the IP, never the port or access key (both can change immediately).
                    var address = networkAddress.Read(() => NetworkInterface.GetAllNetworkInterfaces()
                        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                            && (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 || n.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                            && n.GetIPProperties().GatewayAddresses.Any())
                        .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                        .Select(a => a.Address)
                        .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)));
                    return address == null ? null : "http://" + address + ":" + Port + "/" + (string.IsNullOrEmpty(Key) ? "" : "?k=" + Key);
                }
                catch { return null; }
            }
        }

        void OnNetworkAddressChanged(object sender, EventArgs args) => networkAddress.Invalidate();

        // ── The window ──────────────────────────────────────────────────────────────────────────────────────────────
        // Edge (else Chrome) in application mode: no tabs, no address bar, its own profile so the pilot's browser is not
        // touched. Placed where it was last; full screen on request. Neither found: the default browser.
        public void Open(string profileFolder, int? x, int? y, int? w, int? h, bool fullScreen)
        {
            if (!running) Start(Network);
            if (!running) return;
            string browser = Browser();
            if (browser == null) { Process.Start(new ProcessStartInfo(LocalUrl) { UseShellExecute = true }); return; }
            var args = new StringBuilder();
            args.Append("--app=").Append(LocalUrl);
            args.Append(" --user-data-dir=\"").Append(Path.Combine(profileFolder, "fenetre-mur")).Append('"');
            args.Append(" --no-first-run --no-default-browser-check");
            if (x.HasValue && y.HasValue) args.Append(" --window-position=").Append(x).Append(',').Append(y);
            if (w.HasValue && h.HasValue) args.Append(" --window-size=").Append(w).Append(',').Append(h);
            if (fullScreen) args.Append(" --start-fullscreen");
            Process.Start(new ProcessStartInfo(browser, args.ToString()) { UseShellExecute = false });
        }

        // Edge, else Chrome, else null (also for the pictures of the screen, tests/Preview).
        public static string Browser() => Find("msedge.exe") ?? Find("chrome.exe");

        // A browser's path from Windows' « App Paths », else its usual folders.
        static string Find(string exe)
        {
            foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
                try
                {
                    using (var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exe))
                        if (key?.GetValue("") is string path && File.Exists(path.Trim('"'))) return path.Trim('"');
                }
                catch { }
            string sub = exe == "msedge.exe" ? @"Microsoft\Edge\Application\msedge.exe" : @"Google\Chrome\Application\chrome.exe";
            foreach (var folder in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData })
            {
                string path = Path.Combine(Environment.GetFolderPath(folder), sub);
                if (File.Exists(path)) return path;
            }
            return null;
        }
    }
}
