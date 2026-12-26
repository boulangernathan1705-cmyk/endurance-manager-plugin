// Garde de la lecture LMU : dit si la copie de la mémoire du jeu peut être exploitée, avant tout module.
// Une version du jeu déjà comparée à l'en-tête officiel (Verified) est lue normalement. Une version inconnue doit d'abord
// prouver sa disposition (des champs présents à deux endroits doivent se répondre) : elle sert alors à l'affichage sur ce
// PC, rien ne part au site. Voir docs/compatibilite-lmu.md. Aucune écriture, aucun verrou, aucune requête.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace EnduranceManager.SimHub
{
    public enum LmuState { Closed, Inaccessible, Unavailable, Incompatible, Unconfirmed, Compatible }

    // Whether the car is driven now, and when the last image must stop showing as current (Plugin.Stale): the game's clock
    // stopped 5 s (paused, crashed, closed while another program keeps its memory open) is not driving; 3 s more without
    // driving, once, the image goes. A shorter gap keeps it, without blinking. Ten readings a second.
    public sealed class LmuClock
    {
        public const int Frozen = 50, Away = 30;
        double lastEt = -1;
        int frozen, away;

        // ok: a reading the guard let through.
        public bool Driving(bool ok, Sample s, out bool stale)
        {
            frozen = ok && s.Realtime && s.ET == lastEt ? frozen + 1 : 0;
            lastEt = s.ET;
            bool driving = ok && s.Realtime && frozen < Frozen;
            away = driving ? 0 : away + 1;
            stale = away == Away;
            return driving;
        }
    }

    public sealed class LmuGuard
    {
        // generic.gameVersion, 14200 = LMU 1.4.2.0, 15000 = LMU 1.5.0.0 (read on Nathan's PC, 08/12/2026).
        internal const int VersionAt = 64;
        // The game versions whose layout was checked with tools/lmu/verifier-offsets.py against the header shipped with them.
        // 15000: header of 08/12/2026, same layout as 1.4.2 (only IP_VehicleClass gained Innovative = 7), 317 reads OK.
        static readonly HashSet<int> Verified = new HashSet<int> { 14200, 15000 };
        // Readings (ten a second): skipped quietly, before an unknown version is trusted, before it is declared incompatible.
        internal const int Brief = 10, Proof = 20, Wrong = 50;

        int good, bad;
        public volatile LmuState State = LmuState.Closed;
        // Why the data is not used (or the last reason it was not), null when nothing was ever wrong.
        public volatile string Reason;
        public int Version { get; private set; }
        public long Rejected { get; private set; }
        public long Retried, Torn;
        public DateTime? LastValid { get; private set; }
        public bool VersionKnown => Verified.Contains(Version);
        // The last reading used was driving data of a verified version: what may go to the site (share, mémo, collection).
        public bool Trusted => State == LmuState.Compatible;
        // A few bad readings in a row: nothing is fed nor cleared. More: the data is unavailable.
        public bool Passing => bad > 0 && bad <= Brief;
        public bool Failing => bad > Brief;

        // A new connection proves nothing from the last one: the version is read again from the game.
        public void Closed() { State = LmuState.Closed; good = bad = 0; Version = 0; }
        public void Inaccessible(string why) { State = LmuState.Inaccessible; Reason = why; good = bad = 0; Version = 0; }
        public void TooShort(long size) { State = LmuState.Incompatible; Reason = "mémoire de " + size + " octets, " + LmuMemory.Size + " attendus"; good = bad = 0; Version = 0; }
        public void Connected() { good = bad = 0; Version = 0; }

        // A copy the game kept writing into (Copy, three passes): this reading is not used, like a refused one. Nothing is
        // cleared for it; only many in a row make the data unavailable.
        public void Unstable()
        {
            Torn++; good = 0; bad++;
            Reason = "copie instable";
            if (State != LmuState.Incompatible) State = bad > Brief ? LmuState.Unavailable : State;
        }

        // One reading: ok and s come from LmuMemory.Read. False: this reading must not be used.
        public bool Check(byte[] b, bool ok, Sample s)
        {
            int version = b.Length >= VersionAt + 4 ? BitConverter.ToInt32(b, VersionAt) : 0;
            // Always the version of this reading. 0 while the game starts (06/12/2026): unknown, never the one seen before
            // (LMU restarted, its memory kept open by another program, would otherwise inherit it).
            if (version != Version) { Version = version; good = bad = 0; }
            bool driving = ok && s.Realtime;
            string wrong = Structure(b) ?? (driving ? (version == 0 ? "version du jeu pas encore écrite" : null) ?? Values(b, s) ?? (VersionKnown ? null : Layout(b, s)) : null);
            if (wrong != null)
            {
                good = 0; bad++; Rejected++;
                Reason = wrong;
                State = !VersionKnown && bad >= Wrong ? LmuState.Incompatible : LmuState.Unavailable;
                return false;
            }
            bad = 0;
            if (!driving) { if (State != LmuState.Incompatible) State = LmuState.Unavailable; return true; }
            if (!VersionKnown && good < Proof) { good++; State = LmuState.Unavailable; return false; }
            State = VersionKnown ? LmuState.Compatible : LmuState.Unconfirmed;
            LastValid = DateTime.Now;
            return true;
        }

        // One copy of the game's memory without its lock (docs/compatibilite-lmu.md): the game's two clocks (session and
        // player) read before and after; one that moved means the game wrote meanwhile, copied again, three passes at most,
        // without waiting. False: still moving, this copy must not be used (Unstable), the next reading comes as usual.
        internal static Action<IntPtr, int> AfterCopy; // the tests write into their « game » there; null in the plugin
        public bool CopyFrom(IntPtr at, byte[] buffer)
        {
            for (int pass = 0; ; pass++)
            {
                int slot = Marshal.ReadByte(at, LmuMemory.TelemetryOff + 1);
                int player = LmuMemory.TelemInfo + (slot < LmuMemory.MaxVehicles ? slot : 0) * LmuMemory.TelemSize + 12;
                long scoring = Marshal.ReadInt64(at, LmuMemory.ScoringInfo + 68), telemetry = Marshal.ReadInt64(at, player);
                Marshal.Copy(at, buffer, 0, buffer.Length);
                AfterCopy?.Invoke(at, pass);
                if (Marshal.ReadInt64(at, LmuMemory.ScoringInfo + 68) == scoring && Marshal.ReadInt64(at, player) == telemetry) return true;
                if (pass == 2) return false;
                Retried++;
            }
        }

        // One of the quick readings between two (30 a second for the team's curves): never counted, never a state; used
        // only when it is of the same verified version as the reading it follows and passes the same technical checks.
        public bool Quick(byte[] b, Sample s)
            => Trusted && s.Realtime && b.Length >= VersionAt + 4 && BitConverter.ToInt32(b, VersionAt) == Version && Structure(b) == null && Values(b, s) == null;

        // Local display may use a proven but not yet officially verified game version, exactly as the slow reader does.
        // Quick remains strictly verified for the network/team stream; never relax that path.
        internal bool QuickLocal(byte[] b, Sample s)
            => (State == LmuState.Compatible || State == LmuState.Unconfirmed) && s.Realtime &&
                b.Length >= VersionAt + 4 && BitConverter.ToInt32(b, VersionAt) == Version && Structure(b) == null &&
                Values(b, s) == null && (VersionKnown || Layout(b, s) == null);

        static double F64(byte[] b, int at) => BitConverter.ToDouble(b, at);
        static int I32(byte[] b, int at) => BitConverter.ToInt32(b, at);
        static bool Bad(double v) => double.IsNaN(v) || double.IsInfinity(v);
        static bool Out(double v, double min, double max) => Bad(v) || v < min || v > max;

        // What every reader relies on not to leave the copy: counts and slots.
        internal static string Structure(byte[] b)
        {
            if (b.Length < LmuMemory.Size) return "mémoire incomplète";
            int count = I32(b, LmuMemory.ScoringInfo + 104);
            if (count < 0 || count > LmuMemory.MaxVehicles) return "nombre de voitures impossible";
            if (b[LmuMemory.TelemetryOff] > LmuMemory.MaxVehicles) return "nombre de télémétries impossible";
            if (b[LmuMemory.TelemetryOff + 2] != 0 && b[LmuMemory.TelemetryOff + 1] >= LmuMemory.MaxVehicles) return "position du joueur impossible";
            return null;
        }

        // The player's values, whatever the version. LMU is the reference: no physical limit (2000 °C tyres were real, an
        // overheat on purpose, 06/12/2026). Refused only: a number that is not one (NaN, infinite), the two blocks naming
        // two cars, and what the game has not filled in yet (track length 0, 0 kelvin).
        internal static string Values(byte[] b, Sample s)
        {
            int t = LmuMemory.TelemInfo + b[LmuMemory.TelemetryOff + 1] * LmuMemory.TelemSize;
            // LmuMemory.Read takes the scoring line marked « player » or of the same id: both must be the same car.
            if (I32(b, t) != s.Id) return "voiture du joueur différente entre classement et télémétrie";
            if (Bad(s.ET)) return "horloge illisible";
            // Every distance into the lap is divided by it.
            double length = F64(b, LmuMemory.ScoringInfo + 88);
            if (Bad(length) || length <= 0) return "longueur du circuit pas encore connue";
            if (Bad(s.Speed) || Bad(s.LapDist) || Bad(s.X) || Bad(s.Z)) return "position ou vitesse illisible";
            if (Bad(s.Fuel) || Bad(s.FuelCapacity) || Bad(s.Energy)) return "carburant ou énergie illisible";
            if (Bad(s.Throttle) || Bad(s.BrakePedal) || Bad(s.Steer) || Bad(s.TrackTemp) || Bad(s.AirTemp) || Bad(s.Rain) || Bad(s.Wet) || Bad(s.Water) || Bad(s.Oil)) return "valeur illisible";
            foreach (var w in s.Wheels)
                // 0 kelvin (-273 °C): not filled in by the game, seen for one reading when leaving the track (06/12/2026).
                if (!w.Off && (w.Temp < -200 || w.Brake < -200)) return "pneu ou frein pas encore connu";
                else if (Bad(w.Temp) || Bad(w.Pressure) || Bad(w.Brake) || Bad(w.Surface) || Bad(w.Ride) || Bad(w.Spread) || Bad(w.Wear)) return "pneu ou frein illisible";
            return null;
        }

        // An unknown version: fields the game writes at two places must agree, over every car (so the size of each block is
        // proved too), and the end of the player's block must hold what we read there.
        internal static string Layout(byte[] b, Sample s)
        {
            int count = I32(b, LmuMemory.ScoringInfo + 104), active = b[LmuMemory.TelemetryOff], matched = 0;
            var scoring = new Dictionary<int, int>();
            for (int i = 0; i < count; i++) { int at = LmuMemory.VehScoring + i * LmuMemory.VehSize; scoring[I32(b, at)] = at; }
            string track = Text(b, LmuMemory.ScoringInfo, 64);
            if (track == "") return "circuit illisible";
            for (int k = 0; k < active; k++)
            {
                int t = LmuMemory.TelemInfo + k * LmuMemory.TelemSize;
                // A car can be in one block and not yet in the other.
                if (!scoring.TryGetValue(I32(b, t), out int v)) continue;
                if (Text(b, t + 32, 64) != Text(b, v + 36, 64) || Text(b, t + 96, 64) != track) return "noms différents entre classement et télémétrie";
                matched++;
            }
            if (matched == 0 || matched * 10 < Math.Min(count, active) * 8) return "voitures différentes entre classement et télémétrie";
            int me = scoring.TryGetValue(s.Id, out int mine) ? mine : -1;
            // The scoring block is up to 0.2 s older than the telemetry.
            if (me < 0 || Out(F64(b, me + 264) - s.X, -100, 100) || Out(F64(b, me + 280) - s.Z, -100, 100)) return "positions différentes entre classement et télémétrie";
            if (Text(b, LmuMemory.TelemInfo + b[LmuMemory.TelemetryOff + 1] * LmuMemory.TelemSize + 796, 30) == "") return "modèle de voiture illisible";
            // What the fields mean, not what a car can do: a tank holds something, the fuel fits in it, the energy is a percentage.
            // A field moved to another place breaks these; tyres and brakes are never judged (2000 °C real, 06/12/2026).
            if (Bad(s.FuelCapacity) || s.FuelCapacity <= 0 || Out(s.Fuel, -1, s.FuelCapacity + 1) || Out(s.Energy, -1, 101)) return "carburant ou énergie hors de leur sens";
            return null;
        }

        static string Text(byte[] b, int at, int size)
        {
            int end = Array.IndexOf(b, (byte)0, at, size);
            return Encoding.UTF8.GetString(b, at, (end < 0 ? at + size : end) - at).Trim();
        }

        public string VersionText => Version <= 0 ? "?" : Version / 10000 + "." + Version / 1000 % 10 + "." + Version / 100 % 10 + "." + Version % 100;

        // The line of « Copier mon diagnostic » and of the development reports.
        public string Summary
        {
            get
            {
                string state = State == LmuState.Closed ? "jeu fermé" : State == LmuState.Inaccessible ? "mémoire inaccessible" : State == LmuState.Incompatible ? "incompatible, lecture suspendue"
                    : State == LmuState.Unconfirmed ? "version non vérifiée, rien n'est envoyé au site" : State == LmuState.Compatible ? "compatible" : "pas de donnée de conduite";
                return "version " + VersionText + (Version == 0 || VersionKnown ? "" : " (non vérifiée)") + " · " + state + (Reason != null && State != LmuState.Closed ? " · dernier motif : " + Reason : "");
            }
        }
        public string Detail => Summary + " · dernière lecture valide " + (LastValid?.ToString("HH:mm:ss") ?? "aucune") + " · " + Rejected + " refusée(s), " + Retried + " reprise(s), " + Torn + " instable(s)";
    }
}
