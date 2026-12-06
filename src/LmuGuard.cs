// Garde de la lecture LMU : dit si la copie de la mémoire du jeu peut être exploitée, avant tout module.
// Une version du jeu déjà comparée à l'en-tête officiel (Verified) est lue normalement. Une version inconnue doit d'abord
// prouver sa disposition (des champs présents à deux endroits doivent se répondre) : elle sert alors à l'affichage sur ce
// PC, rien ne part au site. Voir docs/compatibilite-lmu.md. Aucune écriture, aucun verrou, aucune requête.
using System;
using System.Collections.Generic;
using System.Text;

namespace EnduranceManager.SimHub
{
    public enum LmuState { Closed, Inaccessible, Unavailable, Incompatible, Unconfirmed, Compatible }

    public sealed class LmuGuard
    {
        // generic.gameVersion, 14200 = LMU 1.4.2.0.
        internal const int VersionAt = 64;
        // The game versions whose layout was checked with tools/lmu/verifier-offsets.py against the header shipped with them.
        static readonly HashSet<int> Verified = new HashSet<int> { 14200 };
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
        // A few bad readings in a row: nothing is fed nor cleared. More: the data is unavailable.
        public bool Passing => bad > 0 && bad <= Brief;
        public bool Failing => bad > Brief;

        public void Closed() { State = LmuState.Closed; good = bad = 0; }
        public void Inaccessible(string why) { State = LmuState.Inaccessible; Reason = why; good = bad = 0; }
        public void TooShort(long size) { State = LmuState.Incompatible; Reason = "mémoire de " + size + " octets, " + LmuMemory.Size + " attendus"; good = bad = 0; }

        // One reading: ok and s come from LmuMemory.Read. False: this reading must not be used.
        public bool Check(byte[] b, bool ok, Sample s)
        {
            int version = b.Length >= VersionAt + 4 ? BitConverter.ToInt32(b, VersionAt) : 0;
            // 0 while the game loads: the version seen before stays.
            if (version != 0 && version != Version) { Version = version; good = bad = 0; }
            bool driving = ok && s.Realtime;
            string wrong = Structure(b) ?? (driving ? Values(b, s) ?? (VersionKnown ? null : Layout(b, s)) : null);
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

        // The player's values, whatever the version. Wide limits: only what no car can do is refused.
        internal static string Values(byte[] b, Sample s)
        {
            int t = LmuMemory.TelemInfo + b[LmuMemory.TelemetryOff + 1] * LmuMemory.TelemSize;
            // LmuMemory.Read takes the scoring line marked « player » or of the same id: both must be the same car.
            if (I32(b, t) != s.Id) return "voiture du joueur différente entre classement et télémétrie";
            if (Out(s.ET, -60, 1e6)) return "horloge impossible";
            if (Out(F64(b, LmuMemory.ScoringInfo + 88), 1, 100000)) return "longueur du circuit impossible";
            if (Out(s.Speed, 0, 700) || Bad(s.LapDist) || Bad(s.X) || Bad(s.Z)) return "position ou vitesse impossible";
            if (Bad(s.Fuel) || Bad(s.FuelCapacity) || Out(s.Energy, -101, 201)) return "carburant ou énergie impossible";
            if (Bad(s.Throttle) || Bad(s.BrakePedal) || Bad(s.Steer) || Bad(s.TrackTemp) || Bad(s.AirTemp) || Bad(s.Rain) || Bad(s.Wet) || Bad(s.Water) || Bad(s.Oil)) return "valeur illisible";
            foreach (var w in s.Wheels)
                // 0 kelvin: not filled in by the game, never a temperature.
                if (!w.Off && (w.Temp < -200 || w.Brake < -200)) return "pneu ou frein pas encore connu";
                else if (Bad(w.Temp) || Bad(w.Pressure) || Bad(w.Brake) || Bad(w.Surface) || Bad(w.Ride) || Bad(w.Spread) || Out(w.Wear, -0.1, 1.1)) return "pneu ou frein impossible";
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
            if (Out(s.FuelCapacity, 1, 1000) || Out(s.Fuel, -1, s.FuelCapacity + 1) || Out(s.Energy, -1, 101)) return "carburant ou énergie impossible";
            foreach (var w in s.Wheels)
                // Wide on purpose: wheels spinning on the spot really gave about 2000 °C and 717 kPa (06/12/2026).
                if (!w.Off && (Out(w.Temp, -60, 10000) || Out(w.Pressure, 0, 5000) || Out(w.Brake, -60, 10000))) return "pneu ou frein impossible";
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
