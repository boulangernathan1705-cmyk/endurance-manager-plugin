// La garde de la lecture LMU (src/LmuGuard.cs) : chaque cas d'incompatibilité simulé dans une copie de mémoire, jamais
// dans celle du jeu.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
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
            Refused("horloge illisible", m => m.F64(TI + 2 * TZ + 12, double.NaN));
            Refused("position ou vitesse illisible", m => m.F64(TI + 2 * TZ + 184, double.PositiveInfinity));
            Refused("carburant ou énergie illisible", m => m.F64(TI + 2 * TZ + 524, double.NaN));
            Refused("carburant ou énergie illisible", m => m.F32(TI + 2 * TZ + 776, float.NaN));
            Refused("pneu ou frein illisible", m => m.F64(TI + 2 * TZ + 848 + 260 + 204, double.NaN));
            Refused("pneu ou frein illisible", m => m.F64(TI + 2 * TZ + 848 + 152, double.NaN));
            Refused("pneu ou frein pas encore connu", m => m.F64(TI + 2 * TZ + 848 + 204, 0));
            Refused("longueur du circuit pas encore connue", m => m.F64(SI + 88, 0));

            // LMU is the reference: extreme but real values are used as they are, never refused nor changed (06/12/2026:
            // tyres overheated on purpose above 2000 °C).
            {
                const int W = TI + 2 * TZ + 848, WZ = 260;
                var g = new LmuGuard(); var m = Game();
                for (int i = 0; i < 4; i++) { m.F64(W + i * WZ + 204, 2273.15 + 100 * i); m.F64(W + i * WZ + 120, 802); m.F64(W + i * WZ + 24, 1773.15); }
                m.F64(W + 152, 4.2); m.F64(TI + 2 * TZ + 184, 5000); m.F32(TI + 2 * TZ + 776, 1.5); m.F64(TI + 2 * TZ + 524, 120);
                bool ok = LmuMemory.Read(m.B, out var hot);
                Is(g.Check(m.B, ok, hot) && g.State == LmuState.Compatible, "surchauffe volontaire (2000 à 2300 °C, 802 kPa, freins 1500 °C) : acceptée (" + g.Reason + ")");
                Is(Math.Abs(hot.Wheels[0].Temp - 2000) < 0.01 && Math.Abs(hot.Wheels[3].Temp - 2300) < 0.01 && hot.Wheels[1].Pressure == 802 && Math.Abs(hot.Wheels[2].Brake - 1500) < 0.01, "valeurs extrêmes gardées telles quelles");
                Is(hot.Speed > 4000 && Math.Abs(hot.Energy - 150) < 0.01 && hot.Fuel == 120 && Math.Abs(hot.Wheels[0].Wear - 4.2) < 1e-9, "vitesse, énergie, carburant et usure hors norme : acceptés tels quels");
            }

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
            Is(Feed(guard, empty) && guard.Version == 0 && !guard.VersionKnown && !guard.Trusted, "chargement (version 0) : version oubliée, pas d'erreur");
            var next = Game(); next.I32(SI + 64, 10); next.F64(TI + 2 * TZ + 12, 1);
            Is(Feed(guard, next) && guard.State == LmuState.Compatible, "changement de séance");

            // Version changes and restarts: an old verified version never vouches for a new connection.
            {
                var g = new LmuGuard();
                Is(Feed(g, Game()) && g.Trusted, "1.4.2 vérifiée");
                Is(!Feed(g, Game(14300)) && !g.Trusted && g.State == LmuState.Unavailable && !g.VersionKnown, "passage à une version inconnue : plus rien au site à la lecture même");
                Is(Feed(g, Game()) && g.Trusted, "retour à la 1.4.2 : vérifiée aussitôt");
                Is(!Feed(g, Game(0)) && g.Version == 0 && !g.Trusted && g.Reason == "version du jeu pas encore écrite", "redémarrage de LMU, version 0 en piste : lecture refusée");
                Is(!Feed(g, Game(14300)) && !g.Trusted, "redémarré en version inconnue : l'ancienne version vérifiée ne vaut rien");
                Feed(g, Game()); g.Closed();
                Is(g.Version == 0 && !g.VersionKnown, "jeu fermé : version oubliée");
                g.Connected();
                Is(!Feed(g, Game(14300)) && !g.Trusted, "nouvelle connexion en version inconnue : à prouver");
            }

            // Copy without the lock (LmuGuard.CopyFrom) on a « game » in memory the test writes into between two passes.
            {
                var g = new LmuGuard(); var m = Game(); var copy = new byte[LmuMemory.Size];
                IntPtr at = Marshal.AllocHGlobal(LmuMemory.Size);
                try
                {
                    Marshal.Copy(m.B, 0, at, m.B.Length);
                    Is(g.CopyFrom(at, copy) && g.Retried == 0, "copie stable du premier coup");
                    LmuGuard.AfterCopy = (p, pass) => { if (pass == 0) Marshal.WriteInt64(p, SI + 68, Marshal.ReadInt64(p, SI + 68) + 1); };
                    Is(g.CopyFrom(at, copy) && g.Retried == 1, "le jeu écrit pendant la copie : refaite, puis stable");
                    LmuGuard.AfterCopy = (p, pass) => Marshal.WriteInt64(p, SI + 68, Marshal.ReadInt64(p, SI + 68) + 1);
                    Is(!g.CopyFrom(at, copy) && g.Retried == 3, "toujours instable après 3 copies : refusée");
                    int slot = TI + 2 * TZ + 12;
                    LmuGuard.AfterCopy = (p, pass) => Marshal.WriteInt64(p, slot, Marshal.ReadInt64(p, slot) + 1);
                    Is(!g.CopyFrom(at, copy), "horloge de la voiture qui bouge à chaque copie : refusée");
                }
                finally { LmuGuard.AfterCopy = null; Marshal.FreeHGlobal(at); }
                // The loop's side: an unstable copy is a skipped reading, nothing cleared, the next one decides.
                Is(Feed(g, Game()) && g.Trusted, "instable : conforme avant");
                var seen = g.LastValid; int version = g.Version;
                g.Unstable();
                Is(g.Passing && !g.Failing && g.State == LmuState.Compatible && g.Version == version && g.LastValid == seen && g.Torn == 1, "copie instable : lecture sautée, rien d'effacé");
                Is(Feed(g, Game()) && g.Trusted && !g.Passing, "copie suivante stable : normal");
                for (int i = 0; i <= LmuGuard.Brief; i++) g.Unstable();
                Is(g.Failing && g.State == LmuState.Unavailable && !g.Trusted, "instable plus d'une seconde : indisponible");
                Is(Feed(g, Game()) && g.Trusted, "instable : retour automatique");
            }

            // The quick readings (30 a second): the same checks, the same verified version, never on their own.
            {
                var g = new LmuGuard(); var m = Game();
                LmuMemory.Read(m.B, out var s0);
                Is(!g.Quick(m.B, s0), "lecture rapide avant toute lecture vérifiée : refusée");
                Feed(g, m);
                Is(g.Quick(m.B, s0), "lecture rapide conforme");
                var other = Game(14300); LmuMemory.Read(other.B, out var s1);
                Is(!g.Quick(other.B, s1) && g.Trusted, "lecture rapide d'une autre version : refusée, sans changer l'état");
                var nan = Game(); nan.F64(TI + 2 * TZ + 524, double.NaN); LmuMemory.Read(nan.B, out var s2);
                Is(!g.Quick(nan.B, s2), "lecture rapide illisible : refusée");
                var broken = Game(); broken.I32(SI + 104, 300); LmuMemory.Read(broken.B, out var s3);
                Is(!g.Quick(broken.B, s3), "lecture rapide de structure fausse : refusée");
                var u = new LmuGuard(); Feed(u, Game(14300), LmuGuard.Proof + 1); var mu = Game(14300); LmuMemory.Read(mu.B, out var s4);
                Is(u.State == LmuState.Unconfirmed && !u.Quick(mu.B, s4), "lecture rapide d'une version non vérifiée : jamais au site");
                Is(u.QuickLocal(mu.B, s4), "lecture locale rapide de version non vérifiée après preuve : autorisée");
                Is(!u.QuickLocal(m.B, s0), "lecture locale rapide d'une autre version : refusée");
            }

            // Frozen data and short gaps (LmuClock): the last image stays through a gap under 3 s, goes once after, and
            // driving comes back by itself.
            {
                var c = new LmuClock(); var m = Game(); LmuMemory.Read(m.B, out var s);
                bool stale = false; int stales = 0;
                for (int i = 0; i < 20; i++) { s.ET += 0.1; c.Driving(true, s, out stale); }
                Is(c.Driving(true, s, out stale) == true && !stale, "en piste");
                for (int i = 0; i < 20; i++) { c.Driving(false, s, out stale); if (stale) stales++; }
                Is(stales == 0, "perte de 2 s : dernière image gardée");
                s.ET += 0.1;
                Is(c.Driving(true, s, out stale) && !stale, "retour après une courte perte");
                int at = 0; stales = 0; bool drivingFrozen = true;
                for (int i = 1; i <= 100; i++) { drivingFrozen = c.Driving(true, s, out stale); if (stale) { stales++; at = i; } }
                Is(!drivingFrozen && stales == 1 && at == LmuClock.Frozen + LmuClock.Away - 1, "données figées : plus en piste après 5 s, image retirée une fois 3 s après (" + at + ")");
                s.ET += 0.1;
                Is(c.Driving(true, s, out stale) && !stale, "données qui repartent : retour automatique");
            }

            // LMU 1.5.0.0 (08/12/2026): layout checked against its header, trusted at once like 1.4.2.0.
            guard = new LmuGuard();
            Is(Feed(guard, Game(15000)) && guard.State == LmuState.Compatible && guard.Trusted && guard.VersionKnown && guard.VersionText == "1.5.0.0", "LMU 1.5.0.0 vérifiée : " + guard.State);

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

            // A session's own trust: one reading of an unverified version marks it for good; the sessions before keep theirs.
            {
                var done = new List<LiveSession>();
                var rec = new Recorder(() => DateTime.Now, done.Add);
                Sample Car(int session, short laps, double et) => new Sample { Realtime = true, Session = session, Track = "Imola", Car = "GR010", LapsDone = laps, ET = et, LastLap = 90, Speed = 70, Wheels = new Wheel[4] };
                void Drive(int session, bool verified, int from) { for (short l = 0; l < 3; l++) for (int k = 0; k < 10; k++) rec.Feed(Car(session, l, from + l * 90 + k), true, verified || l == 0); }
                Drive(1, true, 0);
                Drive(2, false, 1000);
                rec.Feed(Car(2, 3, 1400), true, true);
                Drive(3, true, 2000);
                rec.Flush();
                Is(done.Count == 3 && !done[0].Unverified && done[1].Unverified && !done[2].Unverified, "séance avec des données non vérifiées : marquée jusqu'au bout, les autres intactes");
                Is(!Newtonsoft.Json.JsonConvert.SerializeObject(done[1]).Contains("nverified"), "marque jamais écrite dans le fichier");
            }

            // The game's answers of a session are forgotten at the next one (estimate of the stop included).
            try
            {
                Tape.Answer = url => "{\"session\":\"PRACTICE1\",\"trackName\":\"Imola\"}";
                var api = new GameApi(); api.Read();
                Is(api.State != null && api.Estimate != null && api.Condition != null && api.Info != null, "réponses lues");
                api.Forget();
                Is(api.State == null && api.Estimate == null && api.Condition == null && api.Info == null && api.FreshSuspension() == null, "autre séance : estimation et état de l'ancienne oubliés");
            }
            finally { Tape.Answer = null; }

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
