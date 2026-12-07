using System;
using System.Threading;

namespace EnduranceManager.SimHub
{
    // The engine returns null when a command succeeds; only a missing sender is an absent engine.
    public static class ProfileCommand
    {
        public static string Send(Func<string, string> sender, string id)
            => sender == null ? "moteur de commandes absent" : sender(id);
    }

    // One car setting brought to its profile value (Profiles.Reach), without SimHub: read the game, send the clicks one
    // by one (6 → 4 = two « − »), each read back before the next (never two commands at once), and stop as soon as the
    // situation is not reliable any more (0.3.0):
    //   - a value the game does not give (null) is NEVER a success: « valeur indisponible » ;
    //   - another car, another session or the game closed (same() false) cancels at once, nothing more is sent ;
    //   - a click that moves nothing twice stops, said with the values.
    // null when reached; otherwise why not.
    public static class ProfileReach
    {
        public static string Run(string label, double target, double tolerance, Func<double?> read, Func<bool, string> send, Func<bool> same, Func<double?, string> format, Action<int> sleep = null)
        {
            sleep = sleep ?? Thread.Sleep;
            // A « + » can lower the game's level on some cars (TC counted the other way): seen once, then swapped.
            bool swapped = false;
            for (int presses = 0, still = 0; presses < 60; presses++)
            {
                if (!same()) return label + " (annulé : voiture, séance ou jeu changé)";
                if (!(read() is double now)) return label + " (valeur indisponible)";
                if (Math.Abs(now - target) < tolerance) return null;
                string why = send((target > now) != swapped);
                if (why != null) return label + " (" + why + ")";
                // Wait for LMU to show the new value before the next command (up to 1.2 s).
                double? after = now;
                for (int wait = 0; wait < 20 && after == now; wait++) { sleep(60); if (!same()) return label + " (annulé : voiture, séance ou jeu changé)"; after = read(); }
                if (!after.HasValue) return label + " (lecture interrompue)";
                still = after == now ? still + 1 : 0;
                if (after is double moved && Math.Abs(moved - target) > Math.Abs(now - target)) swapped = !swapped;
                if (still >= 2) return label + " (reste à " + format(now) + " au lieu de " + format(target) + " : « Préparer LMU » dans Black box sur boutons)";
            }
            return label + " (pas atteint)";
        }
    }
}
