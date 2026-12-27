// La touche PIT du Stream Deck (Nathan, 27/12/2026) : une seule touche dit s'il faut demander l'arrêt, s'il est demandé,
// combien de temps il reste à l'arrêt, et « rentre ce tour » quand l'énergie ne tient pas un tour de plus.
using System;
using System.Globalization;

namespace EnduranceManager.SimHub
{
    public sealed class DeckStop
    {
        // What the key shows: unknown, to ask, asked, stopped at the pit, come in this lap.
        public const int Unknown = -1, Idle = 0, Asked = 1, Stopped = 2, ComeIn = 3;

        sealed class Look { public int State = Unknown; public string Time; }
        volatile Look look = new Look();
        double since = double.NaN;
        double? planned;

        public int State => look.State;
        // Seconds of the coming stop; at the stop, what is left of it. Null when LMU gives no estimate.
        public string Time => look.Time;

        // pit: LMU's scoring (0 none, 1 requested, 2 entering, 3 stopped, 4 exiting), -1 unknown.
        public void Observe(int pit, bool garage, double et, double? estimate, bool comeIn)
        {
            // An unreadable moment says nothing about the stop: its start is kept.
            if (pit < 0 || pit > 4) { look = new Look(); return; }
            if (pit == 3 && !garage)
            {
                // The estimate is the one read before the stop: LMU changes it while the crew works.
                if (double.IsNaN(since) || et < since) { since = et; planned = planned ?? estimate; }
                look = new Look { State = Stopped, Time = Seconds(planned is double total ? Math.Max(0, total - (et - since)) : (double?)null) };
                return;
            }
            since = double.NaN;
            planned = estimate;
            look = new Look { State = pit == 1 ? Asked : pit == 0 && comeIn && !garage ? ComeIn : Idle, Time = Seconds(estimate) };
        }

        static string Seconds(double? value) => value is double s && s >= 0 && s < 10000 ? Math.Round(s).ToString("0", CultureInfo.InvariantCulture) + " s" : null;

        // The car reaches the line with less than a full lap in hand: this lap is the last one to come in. Never when it
        // holds to the end of the race. fraction: how far into the lap (0 to 1); raceLeft: laps to the flag, null if unknown.
        public static bool MustComeIn(double? lapsLeft, double fraction, double? raceLeft) =>
            lapsLeft is double laps && laps - (1 - fraction) < 1 && !(raceLeft is double race && laps >= race);
    }
}
