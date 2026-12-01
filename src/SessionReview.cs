// Bilan local des tours, arrêts et événements observés. Pas de nouvelle lecture du jeu,
// pas de changement du format LiveSession envoyé au site. Un seul écrivain (lecture LMU),
// publication d'une vue complète uniquement lors d'un changement.
using System;
using System.Collections.Generic;

namespace EnduranceManager.SimHub
{
    internal sealed class SessionReview
    {
        internal const int ImpactSlots = 8;
        internal sealed class Impact
        {
            public double Time, Force, ObservedDistance;
            public int Lap;
        }
        internal sealed class Change
        {
            public string Name;
            public int Before, After;
            public double Time;
        }
        internal sealed class Snapshot
        {
            public LiveLap Lap;
            public LiveStop Stop;
            public Impact[] Impacts = new Impact[0];
            public int ImpactCount;
            public Change Setting;
        }
        internal volatile Snapshot View = new Snapshot();
        LiveSession session;
        bool observing;
        double lastET, impactET;
        readonly int?[] levels = new int?[9];
        static readonly string[] SettingNames = { "TC", "TCCut", "TCSlip", "ABS", "Cartographie", "MigrationFreinage", "AntiroulisAvant", "AntiroulisArriere", "EssuieGlaces" };
        static int? Level(int n, int max) => max > 0 && n >= 0 && n <= max ? (int?)n : null;
        static int? SettingLevel(Sample s, int i)
        {
            switch (i)
            {
                case 0: return Level(s.TC, s.TCMax);
                case 1: return Level(s.TCCut, s.TCCutMax);
                case 2: return Level(s.TCSlip, s.TCSlipMax);
                case 3: return Level(s.ABS, s.ABSMax);
                case 4: return Level(s.MotorMap, s.MotorMapMax);
                case 5: return Level(s.Migration, s.MigrationMax);
                case 6: return Level(s.AntiSwayFront, s.AntiSwayFrontMax);
                case 7: return Level(s.AntiSwayRear, s.AntiSwayRearMax);
                case 8: return Level(s.Wipers, 3);
                default: return null;
            }
        }
        static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        static double? Positive(double x) => Finite(x) && x > 0 ? (double?)x : null;
        internal void Update(Sample? value, LiveSession current)
        {
            bool reset = !ReferenceEquals(session, current) || (value.HasValue && observing && value.Value.ET + 5 < lastET);
            if (reset) { session = current; View = new Snapshot(); observing = false; }
            if (!value.HasValue || current == null) { observing = false; return; }
            var s = value.Value;
            if (!Finite(s.ET)) { observing = false; return; }
            var old = View;
            var lap = current.Laps.Count > 0 ? current.Laps[current.Laps.Count - 1] : null;
            var stop = current.Stops.Count > 0 ? current.Stops[current.Stops.Count - 1] : null;
            var impacts = old.Impacts; int count = old.ImpactCount;
            var change = old.Setting;
            if (!observing) { impactET = Finite(s.ImpactET) ? s.ImpactET : 0; Array.Clear(levels, 0, levels.Length); }
            // An impact already present at start/resume is not a new event. Distances are observations, not exact collision coordinates.
            if (observing && Finite(s.ImpactET) && s.ImpactET > impactET + .5 && s.ImpactET <= s.ET + .5 && Positive(s.ImpactForce).HasValue && !s.Garage)
            {
                var history = new Impact[Math.Min(ImpactSlots, impacts.Length + 1)];
                history[0] = new Impact { Time = s.ImpactET, Force = s.ImpactForce, Lap = s.LapsDone + 1, ObservedDistance = s.LapDist };
                Array.Copy(impacts, 0, history, 1, history.Length - 1);
                impacts = history; count++;
            }
            if (Finite(s.ImpactET)) impactET = Math.Max(impactET, s.ImpactET);
            for (int i = 0; i < levels.Length; i++)
            {
                int? next = SettingLevel(s, i), previous = levels[i];
                if (observing && next.HasValue && previous.HasValue && next.Value != previous.Value)
                    change = new Change { Name = SettingNames[i], Before = previous.Value, After = next.Value, Time = s.ET };
                levels[i] = next;
            }
            observing = true; lastET = s.ET;
            if (!ReferenceEquals(lap, old.Lap) || !ReferenceEquals(stop, old.Stop) || !ReferenceEquals(impacts, old.Impacts) || !ReferenceEquals(change, old.Setting))
                View = new Snapshot { Lap = lap, Stop = stop, Impacts = impacts, ImpactCount = count, Setting = change };
        }

        static readonly string[] Wheels = { "AVG", "AVD", "ARG", "ARD" };
        internal static readonly (string Name, Func<Snapshot, object> Get)[] Properties = Build();
        static (string, Func<Snapshot, object>)[] Build()
        {
            var list = new List<(string, Func<Snapshot, object>)>
            {
                ("Bilan.DernierTour.Numero", v => v.Lap?.N),
                ("Bilan.DernierTour.Temps_s", v => v.Lap == null ? null : Positive(v.Lap.Time)),
                ("Bilan.DernierTour.Secteur1_s", v => v.Lap?.S1),
                ("Bilan.DernierTour.Secteur2_s", v => v.Lap?.S2),
                ("Bilan.DernierTour.Secteur3_s", v => v.Lap?.S3),
                ("Bilan.DernierTour.Invalide", v => v.Lap?.Invalid),
                ("Bilan.DernierTour.PassageStands", v => v.Lap?.Pit),
                ("Bilan.DernierTour.VitesseMax_km_h", v => v.Lap == null ? null : Positive(v.Lap.Top)),
                ("Bilan.DernierTour.CarburantConsomme_L", v => v.Lap == null || v.Lap.Pit ? null : Positive(v.Lap.Fuel)),
                ("Bilan.DernierTour.VEConsommee_Pct", v => v.Lap == null || v.Lap.Pit ? null : Positive(v.Lap.Energy)),
                ("Bilan.DernierTour.Gomme", v => v.Lap?.Compound),
                ("Bilan.DernierTour.Setup", v => v.Lap?.Setup),
                ("Bilan.DernierArret.Tour", v => v.Stop?.Lap),
                ("Bilan.DernierArret.TempsVoie_s", v => v.Stop?.Lane),
                ("Bilan.DernierArret.TempsImmobilise_s", v => v.Stop?.Stationary),
                ("Bilan.DernierArret.PneusChanges", v => v.Stop?.Tyres),
                ("Bilan.DernierArret.Reparation", v => v.Stop?.Repair),
                ("Bilan.Incidents.NombreChocsObserves", v => v.ImpactCount),
                ("Bilan.Electronique.DernierChangement.Nom", v => v.Setting?.Name),
                ("Bilan.Electronique.DernierChangement.AncienNiveau", v => v.Setting?.Before),
                ("Bilan.Electronique.DernierChangement.NouveauNiveau", v => v.Setting?.After),
                ("Bilan.Electronique.DernierChangement.TempsSeance_s", v => v.Setting?.Time)
            };
            for (int i = 0; i < Wheels.Length; i++)
            {
                int k = i;
                list.Add(("Bilan.DernierTour.Pneus." + Wheels[k] + ".UsureMesuree_Pct", v =>
                    v.Lap == null || v.Lap.Pit || v.Lap.Wear == null || k >= v.Lap.Wear.Length ? null : Positive(v.Lap.Wear[k])));
            }
            for (int i = 0; i < ImpactSlots; i++)
            {
                int k = i; string root = "Bilan.Incidents.Choc" + (i + 1) + ".";
                list.Add((root + "TempsSeance_s", v => k < v.Impacts.Length ? (double?)v.Impacts[k].Time : null));
                list.Add((root + "IntensiteBrute", v => k < v.Impacts.Length ? (double?)v.Impacts[k].Force : null));
                list.Add((root + "TourObserve", v => k < v.Impacts.Length ? (int?)v.Impacts[k].Lap : null));
                list.Add((root + "PositionTourObservee_m", v => k < v.Impacts.Length && Finite(v.Impacts[k].ObservedDistance) && v.Impacts[k].ObservedDistance >= 0 ? (double?)v.Impacts[k].ObservedDistance : null));
            }
            return list.ToArray();
        }
    }
}
