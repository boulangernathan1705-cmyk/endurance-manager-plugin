// La garde de la lecture LMU (src/LmuGuard.cs) : chaque cas d'incompatibilité simulé dans une copie de mémoire, jamais
// dans celle du jeu.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace EnduranceManager.SimHub.Replay
{
    static class LmuGuardChecks
    {
        const int SI = LmuMemory.ScoringInfo, TO = LmuMemory.TelemetryOff, TI = LmuMemory.TelemInfo, TZ = LmuMemory.TelemSize;

        // Three cars, ours in the last telemetry slot (as on Nathan's PC), every field the layout check compares.
        static Memory Game(int version = 14200)
        {
            var m = new Memory();
            m.Session("Imola", 1, 100, 4900, 3, 0, 20, 30, 0);
            m.I32(64, version);
            for (int i = 0; i < 3; i++)
            {
                int t = TI + i * TZ;
                if (i == 2)
                {
                    m.Telemetry0Write(new Memory.Physics { Id = 0, Et = 100, X = 10, Z = 20, Speed = 200, Fuel = 50, Capacity = 90, Energy = 70, Car = "GR010", Compound = "Medium", Wear = new[] { .9, .9, .9, .9 }, Temp = 85, Kpa = 170, BrakeTemp = 400 });
                    Array.Copy(m.B, TI, m.B, t, TZ); Array.Clear(m.B, TI, TZ);
                }
            }
            for (int i = 0; i < 3; i++)
            {
                int id = 2 - i, t = TI + i * TZ;
                m.Scoring(id, new Memory.Car { Id = id, Laps = 2, Place = id + 1, Driver = "P" + id, Vehicle = "Voiture " + id, Class = "Hyper", Dist = 500, X = 10, Z = 20, Speed = 200, Player = id == 0 });
                m.I32(t, id); m.Text(t + 32, 64, "Voiture " + id); m.Text(t + 96, 64, "Imola");
            }
            m.B[TO] = 3; m.B[TO + 1] = 2; m.B[TO + 2] = 1;
            return m;
        }

        static bool Feed(LmuGuard g, Memory m, int times = 1)
        {
            bool last = false;
            for (int i = 0; i < times; i++) { bool ok = LmuMemory.Read(m.B, out var s); last = g.Check(m.B, ok, s); }
            return last;
        }

        sealed class Handler : HttpMessageHandler
        {
            public Func<HttpResponseMessage> Answer;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) => Task.FromResult(Answer());
        }

        public static bool Run()
        {
            var failures = new List<string>();
            int passed = 0;
            void Is(bool ok, string what) { if (ok) passed++; else failures.Add(what); }
            // One bad change: refused, for the expected reason, then back to normal at the next good reading.
            void Refused(string reason, Action<Memory> change)
            {
                var g = new LmuGuard();
                Is(Feed(g, Game()) && g.State == LmuState.Compatible, reason + " : conforme avant");
                var m = Game(); change(m);
                Is(!Feed(g, m) && g.Reason == reason && g.Passing, reason + " : refusé (" + g.Reason + ")");
                Is(!Feed(g, m, LmuGuard.Wrong) && g.Failing && g.State == LmuState.Unavailable, reason + " : version connue, indisponible et non incompatible");
                Is(Feed(g, Game()) && g.State == LmuState.Compatible && !g.Passing && !g.Failing, reason + " : retour à la normale");
            }
            Refused("nombre de voitures impossible", m => m.I32(SI + 104, 105));
            Refused("nombre de voitures impossible", m => m.I32(SI + 104, -1));
            Refused("nombre de télémétries impossible", m => m.B[TO] = 200);
            Refused("position du joueur impossible", m => m.B[TO + 1] = 250);
            Refused("voiture du joueur différente entre classement et télémétrie", m => m.B[TO + 1] = 0);
            Refused("horloge impossible", m => m.F64(TI + 2 * TZ + 12, double.NaN));
            Refused("position ou vitesse impossible", m => m.F64(TI + 2 * TZ + 184, double.PositiveInfinity));
            Refused("position ou vitesse impossible", m => m.F64(TI + 2 * TZ + 184, 5000));
            Refused("carburant ou énergie impossible", m => m.F64(TI + 2 * TZ + 524, double.NaN));
            Refused("carburant ou énergie impossible", m => m.F32(TI + 2 * TZ + 776, float.NaN));
            Refused("pneu ou frein impossible", m => m.F64(TI + 2 * TZ + 848 + 152, 42));
            Refused("pneu ou frein impossible", m => m.F64(TI + 2 * TZ + 848 + 260 + 204, double.NaN));
            Refused("pneu ou frein pas encore connu", m => m.F64(TI + 2 * TZ + 848 + 204, 0));
            Refused("longueur du circuit impossible", m => m.F64(SI + 88, 0));

            var guard = new LmuGuard();
            Is(!guard.Check(new byte[1000], false, default) && guard.Reason == "mémoire incomplète", "mémoire trop courte : refusée");
            guard.TooShort(1000);
            Is(guard.State == LmuState.Incompatible, "mémoire trop courte : incompatible");
            guard.Inaccessible("UnauthorizedAccessException");
            Is(guard.State == LmuState.Inaccessible, "mémoire inaccessible");
            guard.Closed();
            Is(guard.State == LmuState.Closed, "jeu fermé");
            Is(Feed(guard, Game()) && guard.State == LmuState.Compatible, "reconnexion");

            // Out of the car: nothing to use, nothing wrong.
            var garage = Game(); garage.B[SI + 115] = 0;
            Is(Feed(guard, garage) && guard.State == LmuState.Unavailable && !guard.Failing, "hors piste : indisponible sans erreur");
            var empty = new Memory();
            Is(Feed(guard, empty) && guard.Version == 14200, "chargement (mémoire vide) : version gardée, pas d'erreur");
            var next = Game(); next.I32(SI + 64, 10); next.F64(TI + 2 * TZ + 12, 1);
            Is(Feed(guard, next) && guard.State == LmuState.Compatible, "changement de séance");

            // An unknown version with the same layout: proved first, then used here, never sent.
            guard = new LmuGuard();
            Is(!Feed(guard, Game(14300), LmuGuard.Proof) && guard.State == LmuState.Unavailable, "version inconnue : pas utilisée avant la preuve");
            Is(Feed(guard, Game(14300)) && guard.State == LmuState.Unconfirmed && !guard.VersionKnown, "version inconnue : utilisée sur ce PC, non vérifiée");
            Is(guard.VersionText == "1.4.3.0", "version lisible : " + guard.VersionText);
            var burnout = Game(14300); burnout.F64(TI + 2 * TZ + 848 + 520 + 204, 2260); burnout.F64(TI + 2 * TZ + 848 + 520 + 120, 717);
            Is(Feed(guard, burnout) && guard.State == LmuState.Unconfirmed, "patinage sur place (2000 °C réels) : pas une incompatibilité");
            void Moved(string what, Action<Memory> change)
            {
                var g = new LmuGuard(); var m = Game(14300); change(m);
                Is(!Feed(g, m, LmuGuard.Wrong) && g.State == LmuState.Incompatible, "structure incompatible : " + what + " (" + g.State + ")");
                Is(!Feed(g, Game(14300), LmuGuard.Proof) && Feed(g, Game(14300)) && g.State == LmuState.Unconfirmed, "structure incompatible : " + what + ", retour");
            }
            Moved("nom de voiture déplacé", m => m.Text(TI + TZ + 32, 64, "autre"));
            Moved("circuit déplacé", m => m.Text(TI + TZ + 96, 64, "autre"));
            Moved("bloc des voitures décalé de 8 octets", m => Array.Copy(m.B, TI, m.B, TI + 8, 3 * TZ));
            Moved("position déplacée", m => m.F64(LmuMemory.VehScoring + 264, 5000));
            Moved("énergie déplacée", m => m.F32(TI + 2 * TZ + 776, 1.9));
            Moved("modèle déplacé", m => m.Text(TI + 2 * TZ + 796, 30, ""));

            // The sample refused keeps the recorder clean: no lap, no history from it.
            var sessions = new List<LiveSession>();
            var recorder = new Recorder(() => DateTime.Now, sessions.Add);
            var wrong = Game(); wrong.F64(TI + 2 * TZ + 524, double.NaN);
            bool read = LmuMemory.Read(wrong.B, out var bad);
            recorder.Feed(bad, read && new LmuGuard().Check(wrong.B, read, bad));
            Is(recorder.Current == null, "donnée refusée : aucune séance commencée");

            // The local API: an answer missing or cut is unknown, and the route is named in the diagnostic.
            var handler = new Handler();
            using (var client = new HttpClient(handler))
            {
                handler.Answer = () => new HttpResponseMessage(HttpStatusCode.NotFound);
                try { Tape.Get(client, "http://localhost:6397/rest/essai"); Is(false, "API absente : erreur attendue"); } catch (HttpRequestException) { passed++; }
                Is(Tape.ApiState.Contains("rest/essai ×1"), "API absente : route nommée");
                handler.Answer = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
                Tape.Get(client, "http://localhost:6397/rest/essai");
                Is(!Tape.ApiState.Contains("rest/essai"), "API revenue : erreur levée");
            }
            try
            {
                string body = "{\"PitEntryDist\":100}";
                Tape.Answer = url => body;
                var api = new GameApi(); api.Read();
                Is(api.State != null && api.Estimate != null, "API : réponse lue");
                Tape.Answer = url => "{\"PitEntryDist\":";
                var cut = new GameApi(); cut.Read();
                Is(cut.State == null && cut.Estimate == null && cut.Condition == null, "JSON coupé : inconnu, sans erreur");
            }
            finally { Tape.Answer = null; }

            Console.WriteLine($"{(failures.Count == 0 ? "OK   " : "ÉCHEC")} Garde LMU : {passed} vérifications, {failures.Count} écart(s)");
            foreach (var f in failures) Console.WriteLine("      " + f);
            return failures.Count == 0;
        }
    }
}
