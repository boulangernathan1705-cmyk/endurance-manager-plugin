// Ce que LMU Drive lit de la voiture et de la séance (plugin 2.5), publié en propriétés SimHub pour les dashs : les
// températures des pneus comme le jeu (bande et couche intérieure, côté intérieur, milieu, extérieur), la température
// idéale de la gomme, la gomme de chaque roue, les aides au travail, le limiteur, les essuie-glaces, le lift and coast,
// l'hybride, les écarts du jeu, les drapeaux par secteur, l'adhérence, l'heure, le vent et les limites de piste.
// Des chiffres bruts lus dans la mémoire du jeu (LmuMemory.Read), aucun calcul ni conseil.
using System;
using System.Collections.Generic;

namespace EnduranceManager.SimHub
{
    public static class Telemetry
    {
        static readonly string[] Corners = { "AVG", "AVD", "ARG", "ARD" };

        // LMU scoring: 0 none, 1 requested, 2 entering, 3 stopped, 4 exiting.
        internal static int PitRequestState(Sample? sample)
        {
            return PitRequestStateFromScoring(sample.HasValue ? sample.Value.PitStateScoring : -1);
        }

        internal static int PitRequestStateFromScoring(int state) =>
            state == 1 ? 1 : state >= 0 && state <= 4 ? 0 : -1;

        static double? R(double value, int digits) => double.IsNaN(value) || double.IsInfinity(value) ? (double?)null : Math.Round(value, digits, MidpointRounding.AwayFromZero);

        // Native LMU battery, not virtual energy. Zero is valid; invalid or absent is null.
        internal static double? NativeBatteryPercent(Sample s, int digits = 1) =>
            s.MotorState < 1 || s.MotorState > 3 || s.Battery < 0 || s.Battery > 1 ? null : R(s.Battery * 100, digits);

        internal static double? BatteryPercent(Sample s, int digits = 1) =>
            NativeBatteryPercent(s, digits) ?? (s.MotorState >= 1 && s.MotorState <= 3 && s.SimHubBattery >= 0 && s.SimHubBattery <= 100 ? R(s.SimHubBattery.Value, digits) : null);

        internal static string BatterySource(Sample s) => NativeBatteryPercent(s).HasValue ? "LMU_Data" : BatteryPercent(s).HasValue ? "SimHub.ERSBatteryPercent" : null;

        // The selected electronics levels (not the intervention flags), for Stream Deck and other displays.
        // A missing setting is not zero; zero is a valid level.
        static string Level(int value, int max) => max > 0 && value >= 0 && value <= max ? value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "—";

        // The hybrid deployment map on LMU uses 0..10 (20 kW per step).
        // The thermal map uses 0=Safety Car and 1=Race (LMU June/September 2024 release notes).
        // Do not assign a label to an unrecognised map range.
        internal static string Cartography(Sample s)
        {
            if (s.MotorMapMax <= 0 || s.MotorMap < 0 || s.MotorMap > s.MotorMapMax) return "—";
            if (s.MotorState > 0 && s.MotorMapMax == 5) return (s.MotorMap * 10).ToString(System.Globalization.CultureInfo.InvariantCulture) + " kW";
            if (s.MotorMapMax >= 10 && s.MotorMap <= 10) return (s.MotorMap * 20).ToString(System.Globalization.CultureInfo.InvariantCulture) + " kW";
            if (s.MotorMapMax <= 2 && s.MotorMap <= 1) return s.MotorMap == 0 ? "SAFETY CAR" : "COURSE";
            return Level(s.MotorMap, s.MotorMapMax);
        }

        static string Arb(int value, int max) => max > 0 && value >= 0 && value <= max ? (value == 0 ? "OFF" : "P" + value.ToString(System.Globalization.CultureInfo.InvariantCulture)) : "—";

        // Every property under « Voiture. » and « Seance. », and how it reads the last sample (null when nobody drives).

        static object NumericLevel(int value, int max) => max > 0 && value >= 0 && value <= max ? (object)value : null;

        // Correspondance publique et stable : les anciennes propriétés restent disponibles.
        static readonly Dictionary<string, string> CanonicalNames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
                ["Voiture.Reglages.TC"] = "Telemetrie.Electronique.TractionControl.NiveauTexte",
                ["Voiture.Reglages.CoupureTC"] = "Telemetrie.Electronique.TractionControl.CoupureTexte",
                ["Voiture.Reglages.GlisseTC"] = "Telemetrie.Electronique.TractionControl.GlissementTexte",
                ["Voiture.Reglages.ABS"] = "Telemetrie.Electronique.ABS.NiveauTexte",
                ["Voiture.Reglages.Carto"] = "Telemetrie.Electronique.Cartographie.Texte",
                ["Voiture.Reglages.Migration"] = "Telemetrie.Electronique.MigrationFreinage.Texte",
                ["Voiture.Reglages.AntiroulisAV"] = "Telemetrie.Electronique.Antiroulis.AvantTexte",
                ["Voiture.Reglages.AntiroulisAR"] = "Telemetrie.Electronique.Antiroulis.ArriereTexte",
                ["Voiture.Reglages.Repartition"] = "Telemetrie.Electronique.RepartitionFreinage.AvantTexte",
                ["Voiture.Reglages.Regen"] = "Telemetrie.Electronique.Hybride.RechargeTexte",
                ["Voiture.ABSActif"] = "Telemetrie.Electronique.ABS.Intervention",
                ["Voiture.TCActif"] = "Telemetrie.Electronique.TractionControl.Intervention",
                ["Voiture.LimiteurStands"] = "Telemetrie.Stands.LimiteurActif",
                ["Voiture.Limiteur"] = "Telemetrie.Voiture.LimiteurVitesseActif",
                ["Voiture.EssuieGlaces"] = "Telemetrie.Voiture.EssuieGlaces.Niveau",
                ["Voiture.Phares"] = "Telemetrie.Voiture.Phares.EtatBrut",
                ["Voiture.LiftAndCoast"] = "Telemetrie.Electronique.LiftAndCoast.ProgressionBrute",
                ["Voiture.Turbo_kPa"] = "Telemetrie.Moteur.PressionTurbo_kPa",
                ["Voiture.Hybride.Etat"] = "Telemetrie.Energie.Hybride.EtatBrut",
                ["Voiture.Hybride.Charge_%"] = "Telemetrie.Energie.Batterie.Charge_Pct",
                ["Voiture.Hybride.Source"] = "Telemetrie.Energie.Batterie.Source",
                ["Voiture.Hybride.Moteur_C"] = "Telemetrie.Energie.Hybride.TemperatureMoteur_C",
                ["Voiture.Hybride.Eau_C"] = "Telemetrie.Energie.Hybride.TemperatureEau_C",
                ["Voiture.Hybride.Regime"] = "Telemetrie.Energie.Hybride.Regime_tr_min",
                ["Voiture.Hybride.Couple_Nm"] = "Telemetrie.Energie.Hybride.Couple_Nm",
                ["Voiture.Ecart.Devant"] = "Telemetrie.Classement.Ecart.Devant_s",
                ["Voiture.Ecart.Derriere"] = "Telemetrie.Classement.Ecart.Derriere_s",
                ["Voiture.DeltaMeilleur"] = "Telemetrie.Chronometrage.DeltaMeilleur_s",
                ["Voiture.TourInvalide"] = "Telemetrie.Chronometrage.TourInvalide",
                ["Voiture.TourCompte"] = "Telemetrie.Chronometrage.TourCompte.EtatBrut",
                ["Voiture.Drapeau"] = "Telemetrie.Drapeaux.Pilote.CodeBrut",
                ["Voiture.SousJaune"] = "Telemetrie.Drapeaux.Pilote.SousJaune",
                ["Voiture.EtatStands"] = "Telemetrie.Stands.EtatBrut",
                ["StreamDeck.PitRequested"] = "Telemetrie.Commandes.Stands.DemandeActive",
                ["StreamDeck.PitRequestText"] = "Telemetrie.Commandes.Stands.DemandeTexte",
                ["StreamDeck.HeadlightsText"] = "Telemetrie.Commandes.Phares.Texte",
                ["StreamDeck.RegenAvailable"] = "Telemetrie.Commandes.Hybride.RechargeDisponible",
                ["StreamDeck.Driver"] = "Telemetrie.Voiture.Pilote",
                ["Voiture.DernierChoc.Temps"] = "Telemetrie.Degats.DernierChoc.TempsSeance_s",
                ["Voiture.DernierChoc.Force"] = "Telemetrie.Degats.DernierChoc.IntensiteBrute",
                ["Voiture.LimitesPiste.Pas"] = "Telemetrie.Penalites.LimitesPiste.Pas",
                ["Seance.LimitesPiste.PasParPenalite"] = "Telemetrie.Penalites.LimitesPiste.PasParPenalite",
                ["Seance.LimitesPiste.PasParPoint"] = "Telemetrie.Penalites.LimitesPiste.PasParPoint",
                ["Seance.DrapeauSecteur1"] = "Telemetrie.Drapeaux.Secteur1.CodeBrut",
                ["Seance.DrapeauSecteur2"] = "Telemetrie.Drapeaux.Secteur2.CodeBrut",
                ["Seance.DrapeauSecteur3"] = "Telemetrie.Drapeaux.Secteur3.CodeBrut",
                ["Seance.FeuxDepart"] = "Telemetrie.Seance.FeuxDepart.CodeBrut",
                ["Seance.Adherence"] = "Telemetrie.Piste.Adherence.NiveauBrut",
                ["Seance.Nuages"] = "Telemetrie.Meteo.Nuages.NiveauBrut",
                ["Seance.Heure_s"] = "Telemetrie.Seance.HeureJeu_s",
                ["Seance.HumiditeMoyenne"] = "Telemetrie.Piste.HumiditeMoyenne_Pct",
                ["Seance.Vent_ms"] = "Telemetrie.Meteo.Vent_m_s",
                ["Seance.TempsRestant"] = "Telemetrie.Seance.TempsRestant_s",
                ["Voiture.Pneus.AVG.Bande.Interieur"] = "Telemetrie.Pneus.AVG.TemperatureBande.Interieur_C",
                ["Voiture.Pneus.AVG.Bande.Milieu"] = "Telemetrie.Pneus.AVG.TemperatureBande.Milieu_C",
                ["Voiture.Pneus.AVG.Bande.Exterieur"] = "Telemetrie.Pneus.AVG.TemperatureBande.Exterieur_C",
                ["Voiture.Pneus.AVG.Couche.Interieur"] = "Telemetrie.Pneus.AVG.TemperatureCouche.Interieur_C",
                ["Voiture.Pneus.AVG.Couche.Milieu"] = "Telemetrie.Pneus.AVG.TemperatureCouche.Milieu_C",
                ["Voiture.Pneus.AVG.Couche.Exterieur"] = "Telemetrie.Pneus.AVG.TemperatureCouche.Exterieur_C",
                ["Voiture.Pneus.AVG.Carcasse"] = "Telemetrie.Pneus.AVG.TemperatureCarcasse_C",
                ["Voiture.Pneus.AVG.Ideale"] = "Telemetrie.Pneus.AVG.TemperatureIdeale_C",
                ["Voiture.Pneus.AVG.Restant_%"] = "Telemetrie.Pneus.AVG.GommeRestante_Pct",
                ["Voiture.Pneus.AVG.Pression_kPa"] = "Telemetrie.Pneus.AVG.Pression_kPa",
                ["Voiture.Pneus.AVG.Frein"] = "Telemetrie.Freins.AVG.Temperature_C",
                ["Voiture.Pneus.AVG.Gomme"] = "Telemetrie.Pneus.AVG.Gomme.Code",
                ["Voiture.Pneus.AVG.Crevaison"] = "Telemetrie.Pneus.AVG.Crevaison",
                ["Voiture.Pneus.AVG.Perdue"] = "Telemetrie.Pneus.AVG.RouePerdue",
                ["Voiture.Pneus.AVG.Carrossage"] = "Telemetrie.Suspensions.AVG.Carrossage_deg",
                ["Voiture.Pneus.AVG.Charge_N"] = "Telemetrie.Pneus.AVG.Charge_N",
                ["Voiture.Pneus.AVG.Adherence"] = "Telemetrie.Pneus.AVG.Adherence_Fraction",
                ["Voiture.Pneus.AVG.Suspension_mm"] = "Telemetrie.Suspensions.AVG.Compression_mm",
                ["Voiture.Pneus.AVG.Hauteur_mm"] = "Telemetrie.Suspensions.AVG.HauteurCaisse_mm",
                ["Voiture.Pneus.AVD.Bande.Interieur"] = "Telemetrie.Pneus.AVD.TemperatureBande.Interieur_C",
                ["Voiture.Pneus.AVD.Bande.Milieu"] = "Telemetrie.Pneus.AVD.TemperatureBande.Milieu_C",
                ["Voiture.Pneus.AVD.Bande.Exterieur"] = "Telemetrie.Pneus.AVD.TemperatureBande.Exterieur_C",
                ["Voiture.Pneus.AVD.Couche.Interieur"] = "Telemetrie.Pneus.AVD.TemperatureCouche.Interieur_C",
                ["Voiture.Pneus.AVD.Couche.Milieu"] = "Telemetrie.Pneus.AVD.TemperatureCouche.Milieu_C",
                ["Voiture.Pneus.AVD.Couche.Exterieur"] = "Telemetrie.Pneus.AVD.TemperatureCouche.Exterieur_C",
                ["Voiture.Pneus.AVD.Carcasse"] = "Telemetrie.Pneus.AVD.TemperatureCarcasse_C",
                ["Voiture.Pneus.AVD.Ideale"] = "Telemetrie.Pneus.AVD.TemperatureIdeale_C",
                ["Voiture.Pneus.AVD.Restant_%"] = "Telemetrie.Pneus.AVD.GommeRestante_Pct",
                ["Voiture.Pneus.AVD.Pression_kPa"] = "Telemetrie.Pneus.AVD.Pression_kPa",
                ["Voiture.Pneus.AVD.Frein"] = "Telemetrie.Freins.AVD.Temperature_C",
                ["Voiture.Pneus.AVD.Gomme"] = "Telemetrie.Pneus.AVD.Gomme.Code",
                ["Voiture.Pneus.AVD.Crevaison"] = "Telemetrie.Pneus.AVD.Crevaison",
                ["Voiture.Pneus.AVD.Perdue"] = "Telemetrie.Pneus.AVD.RouePerdue",
                ["Voiture.Pneus.AVD.Carrossage"] = "Telemetrie.Suspensions.AVD.Carrossage_deg",
                ["Voiture.Pneus.AVD.Charge_N"] = "Telemetrie.Pneus.AVD.Charge_N",
                ["Voiture.Pneus.AVD.Adherence"] = "Telemetrie.Pneus.AVD.Adherence_Fraction",
                ["Voiture.Pneus.AVD.Suspension_mm"] = "Telemetrie.Suspensions.AVD.Compression_mm",
                ["Voiture.Pneus.AVD.Hauteur_mm"] = "Telemetrie.Suspensions.AVD.HauteurCaisse_mm",
                ["Voiture.Pneus.ARG.Bande.Interieur"] = "Telemetrie.Pneus.ARG.TemperatureBande.Interieur_C",
                ["Voiture.Pneus.ARG.Bande.Milieu"] = "Telemetrie.Pneus.ARG.TemperatureBande.Milieu_C",
                ["Voiture.Pneus.ARG.Bande.Exterieur"] = "Telemetrie.Pneus.ARG.TemperatureBande.Exterieur_C",
                ["Voiture.Pneus.ARG.Couche.Interieur"] = "Telemetrie.Pneus.ARG.TemperatureCouche.Interieur_C",
                ["Voiture.Pneus.ARG.Couche.Milieu"] = "Telemetrie.Pneus.ARG.TemperatureCouche.Milieu_C",
                ["Voiture.Pneus.ARG.Couche.Exterieur"] = "Telemetrie.Pneus.ARG.TemperatureCouche.Exterieur_C",
                ["Voiture.Pneus.ARG.Carcasse"] = "Telemetrie.Pneus.ARG.TemperatureCarcasse_C",
                ["Voiture.Pneus.ARG.Ideale"] = "Telemetrie.Pneus.ARG.TemperatureIdeale_C",
                ["Voiture.Pneus.ARG.Restant_%"] = "Telemetrie.Pneus.ARG.GommeRestante_Pct",
                ["Voiture.Pneus.ARG.Pression_kPa"] = "Telemetrie.Pneus.ARG.Pression_kPa",
                ["Voiture.Pneus.ARG.Frein"] = "Telemetrie.Freins.ARG.Temperature_C",
                ["Voiture.Pneus.ARG.Gomme"] = "Telemetrie.Pneus.ARG.Gomme.Code",
                ["Voiture.Pneus.ARG.Crevaison"] = "Telemetrie.Pneus.ARG.Crevaison",
                ["Voiture.Pneus.ARG.Perdue"] = "Telemetrie.Pneus.ARG.RouePerdue",
                ["Voiture.Pneus.ARG.Carrossage"] = "Telemetrie.Suspensions.ARG.Carrossage_deg",
                ["Voiture.Pneus.ARG.Charge_N"] = "Telemetrie.Pneus.ARG.Charge_N",
                ["Voiture.Pneus.ARG.Adherence"] = "Telemetrie.Pneus.ARG.Adherence_Fraction",
                ["Voiture.Pneus.ARG.Suspension_mm"] = "Telemetrie.Suspensions.ARG.Compression_mm",
                ["Voiture.Pneus.ARG.Hauteur_mm"] = "Telemetrie.Suspensions.ARG.HauteurCaisse_mm",
                ["Voiture.Pneus.ARD.Bande.Interieur"] = "Telemetrie.Pneus.ARD.TemperatureBande.Interieur_C",
                ["Voiture.Pneus.ARD.Bande.Milieu"] = "Telemetrie.Pneus.ARD.TemperatureBande.Milieu_C",
                ["Voiture.Pneus.ARD.Bande.Exterieur"] = "Telemetrie.Pneus.ARD.TemperatureBande.Exterieur_C",
                ["Voiture.Pneus.ARD.Couche.Interieur"] = "Telemetrie.Pneus.ARD.TemperatureCouche.Interieur_C",
                ["Voiture.Pneus.ARD.Couche.Milieu"] = "Telemetrie.Pneus.ARD.TemperatureCouche.Milieu_C",
                ["Voiture.Pneus.ARD.Couche.Exterieur"] = "Telemetrie.Pneus.ARD.TemperatureCouche.Exterieur_C",
                ["Voiture.Pneus.ARD.Carcasse"] = "Telemetrie.Pneus.ARD.TemperatureCarcasse_C",
                ["Voiture.Pneus.ARD.Ideale"] = "Telemetrie.Pneus.ARD.TemperatureIdeale_C",
                ["Voiture.Pneus.ARD.Restant_%"] = "Telemetrie.Pneus.ARD.GommeRestante_Pct",
                ["Voiture.Pneus.ARD.Pression_kPa"] = "Telemetrie.Pneus.ARD.Pression_kPa",
                ["Voiture.Pneus.ARD.Frein"] = "Telemetrie.Freins.ARD.Temperature_C",
                ["Voiture.Pneus.ARD.Gomme"] = "Telemetrie.Pneus.ARD.Gomme.Code",
                ["Voiture.Pneus.ARD.Crevaison"] = "Telemetrie.Pneus.ARD.Crevaison",
                ["Voiture.Pneus.ARD.Perdue"] = "Telemetrie.Pneus.ARD.RouePerdue",
                ["Voiture.Pneus.ARD.Carrossage"] = "Telemetrie.Suspensions.ARD.Carrossage_deg",
                ["Voiture.Pneus.ARD.Charge_N"] = "Telemetrie.Pneus.ARD.Charge_N",
                ["Voiture.Pneus.ARD.Adherence"] = "Telemetrie.Pneus.ARD.Adherence_Fraction",
                ["Voiture.Pneus.ARD.Suspension_mm"] = "Telemetrie.Suspensions.ARD.Compression_mm",
                ["Voiture.Pneus.ARD.Hauteur_mm"] = "Telemetrie.Suspensions.ARD.HauteurCaisse_mm",
        };

        public static readonly (string Name, Func<Sample, object> Get)[] Properties = Build();

        static (string, Func<Sample, object>)[] Build()
        {
            var list = new List<(string, Func<Sample, object>)>();
            for (int i = 0; i < 4; i++)
            {
                int k = i;
                string at = "Voiture.Pneus." + Corners[i] + ".";
                Func<Sample, Wheel?> w = s => s.Wheels != null ? s.Wheels[k] : (Wheel?)null;
                list.Add((at + "Bande.Interieur", s => w(s) is Wheel x ? R(x.TreadIn, 0) : null));
                list.Add((at + "Bande.Milieu", s => w(s) is Wheel x ? R(x.TreadMid, 0) : null));
                list.Add((at + "Bande.Exterieur", s => w(s) is Wheel x ? R(x.TreadOut, 0) : null));
                list.Add((at + "Couche.Interieur", s => w(s) is Wheel x ? R(x.InnerIn, 0) : null));
                list.Add((at + "Couche.Milieu", s => w(s) is Wheel x ? R(x.InnerMid, 0) : null));
                list.Add((at + "Couche.Exterieur", s => w(s) is Wheel x ? R(x.InnerOut, 0) : null));
                list.Add((at + "Carcasse", s => w(s) is Wheel x ? R(x.Temp, 0) : null));
                list.Add((at + "Ideale", s => w(s) is Wheel x && x.Optimal > 0 ? R(x.Optimal, 0) : null));
                list.Add((at + "Restant_%", s => w(s) is Wheel x ? R(x.Wear * 100, 1) : null));
                list.Add((at + "Pression_kPa", s => w(s) is Wheel x ? R(x.Pressure, 1) : null));
                list.Add((at + "Frein", s => w(s) is Wheel x ? R(x.Brake, 0) : null));
                list.Add((at + "Gomme", s => w(s) is Wheel x ? x.CompoundIndex + "." + x.CompoundType : null));
                list.Add((at + "Crevaison", s => w(s) is Wheel x && x.Flat));
                list.Add((at + "Perdue", s => w(s) is Wheel x && x.Off));
                list.Add((at + "Carrossage", s => w(s) is Wheel x ? R(x.Camber, 2) : null));
                list.Add((at + "Charge_N", s => w(s) is Wheel x ? R(x.Load, 0) : null));
                list.Add((at + "Adherence", s => w(s) is Wheel x ? R(x.Grip, 2) : null));
                list.Add((at + "Suspension_mm", s => w(s) is Wheel x ? R(x.Suspension * 1000, 1) : null));
                list.Add((at + "Hauteur_mm", s => w(s) is Wheel x ? R(x.Ride * 1000, 1) : null));
            }
            list.AddRange(new (string, Func<Sample, object>)[]
            {
                ("Voiture.Reglages.TC", s => Level(s.TC, s.TCMax)),
                ("Voiture.Reglages.CoupureTC", s => Level(s.TCCut, s.TCCutMax)),
                ("Voiture.Reglages.GlisseTC", s => Level(s.TCSlip, s.TCSlipMax)),
                ("Voiture.Reglages.ABS", s => Level(s.ABS, s.ABSMax)),
                ("Voiture.Reglages.Carto", s => Cartography(s)),
                ("Voiture.Reglages.Migration", s => Level(s.Migration, s.MigrationMax)),
                ("Voiture.Reglages.AntiroulisAV", s => Arb(s.AntiSwayFront, s.AntiSwayFrontMax)),
                ("Voiture.Reglages.AntiroulisAR", s => Arb(s.AntiSwayRear, s.AntiSwayRearMax)),
                ("Voiture.Reglages.Repartition", s => s.RearBrakeBias > 0 && s.RearBrakeBias < 1 ? ((1 - s.RearBrakeBias) * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%" : "—"),
                ("Voiture.Reglages.Regen", s => s.MotorState != 0 && s.Regen >= 0 && !double.IsInfinity(s.Regen) ? Math.Round(s.Regen).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " kW" : "—"),
                ("Voiture.ABSActif", s => s.AbsOn),
                ("Voiture.TCActif", s => s.TcOn),
                ("Voiture.LimiteurStands", s => s.PitLimiter),
                ("Voiture.Limiteur", s => s.SpeedLimiter),
                ("Voiture.EssuieGlaces", s => s.Wipers),
                ("Voiture.Phares", s => s.Headlights),
                ("Voiture.LiftAndCoast", s => s.LiftCoast),
                ("Voiture.Turbo_kPa", s => R(s.Boost, 1)),
                ("Voiture.Hybride.Etat", s => s.MotorState),
                ("Voiture.Hybride.Charge_%", s => BatteryPercent(s)),
                ("Voiture.Hybride.Source", s => BatterySource(s)),
                ("Voiture.Hybride.Moteur_C", s => s.MotorState == 0 ? null : R(s.MotorTemp, 1)),
                ("Voiture.Hybride.Eau_C", s => s.MotorState == 0 ? null : R(s.MotorWater, 1)),
                ("Voiture.Hybride.Regime", s => s.MotorState == 0 ? null : R(s.MotorRpm, 0)),
                ("Voiture.Hybride.Couple_Nm", s => s.MotorState == 0 ? null : R(s.MotorTorque, 1)),
                // LMU counts the gap to the car ahead negative (checked on track): shown as seconds behind it.
                ("Voiture.Ecart.Devant", s => R(Math.Abs(s.GapAhead), 3)),
                ("Voiture.Ecart.Derriere", s => R(s.GapBehind, 3)),
                ("Voiture.DeltaMeilleur", s => R(s.DeltaBest, 3)),
                ("Voiture.TourInvalide", s => s.Invalid),
                ("Voiture.TourCompte", s => s.CountLap),
                ("Voiture.Drapeau", s => s.Flag),
                ("Voiture.SousJaune", s => s.UnderYellow != 0),
                ("Voiture.EtatStands", s => s.PitStateScoring),
                ("StreamDeck.PitRequested", s => PitRequestState(s) == 1),
                ("StreamDeck.PitRequestText", s => PitRequestState(s) == 1 ? "ON" : PitRequestState(s) == 0 ? "OFF" : "—"),
                ("StreamDeck.HeadlightsText", s => s.Headlights == 0 ? "OFF/AUTO" : s.Headlights == 1 ? "ON" : "—"),
                ("StreamDeck.RegenAvailable", s => s.MotorState > 0 ? 1 : 0),
                ("StreamDeck.Driver", s => s.Driver),
                ("Voiture.DernierChoc.Temps", s => s.ImpactET > 0 ? R(s.ImpactET, 2) : null),
                ("Voiture.DernierChoc.Force", s => s.ImpactET > 0 ? R(s.ImpactForce, 0) : null),
                ("Voiture.LimitesPiste.Pas", s => s.TrackLimitsSteps),
                ("Seance.LimitesPiste.PasParPenalite", s => s.LimitsPerPenalty),
                ("Seance.LimitesPiste.PasParPoint", s => s.LimitsPerPoint),
                ("Seance.DrapeauSecteur1", s => s.SectorFlags?[0]),
                ("Seance.DrapeauSecteur2", s => s.SectorFlags?[1]),
                ("Seance.DrapeauSecteur3", s => s.SectorFlags?[2]),
                ("Seance.FeuxDepart", s => s.StartLight),
                ("Seance.Adherence", s => s.TrackGrip),
                ("Seance.Nuages", s => s.Clouds),
                ("Seance.Heure_s", s => s.TimeOfDay >= 0 && s.TimeOfDay <= 86400 ? R(s.TimeOfDay, 0) : null),
                ("Seance.HumiditeMoyenne", s => s.WetAverage >= 0 && s.WetAverage <= 1 ? R(s.WetAverage * 100, 0) : null),
                ("Seance.Vent_ms", s => R(s.Wind, 1)),
                ("Seance.TempsRestant", s => R(s.SessionLeft, 0)),
            });
            foreach (var legacy in list.ToArray())
                list.Add((CanonicalNames[legacy.Item1], legacy.Item2));
            // Les propriétés nommées sont issues du même Sample LMU, pas d'un plugin tiers.
            string[] zones = { "Avant", "AvantGauche", "Gauche", "ArriereGauche", "Arriere", "ArriereDroit", "Droite", "AvantDroit" };
            for (int i = 0; i < zones.Length; i++)
            {
                int k = i;
                list.Add(("Telemetrie.Degats.Carrosserie." + zones[k] + ".Niveau", s => s.Dents != null && s.Dents.Length == 8 && s.Dents[k] >= 0 && s.Dents[k] <= 2 ? (object)s.Dents[k] : null));
            }
            list.Add(("Telemetrie.Degats.PieceDetachee", s => s.Detached));
            for (int i = 0; i < Corners.Length; i++)
            {
                int k = i;
                string roue = Corners[k];
                list.Add(("Telemetrie.Pneus." + roue + ".GlissementLongitudinal_Fraction", s => s.Wheels != null && s.Wheels.Length == 4 ? R(s.Wheels[k].Slip, 3) : null));
                list.Add(("Telemetrie.Pneus." + roue + ".EcartTemperatureBande_C", s => s.Wheels != null && s.Wheels.Length == 4 ? R(s.Wheels[k].Spread, 1) : null));
                list.Add(("Telemetrie.Freins." + roue + ".PressionCommande_Fraction", s => s.Wheels != null && s.Wheels.Length == 4 ? R(s.Wheels[k].BrakePressure, 3) : null));
            }
            list.AddRange(new (string, Func<Sample, object>)[]
            {
                ("Telemetrie.Voiture.Modele", s => s.Car),
                ("Telemetrie.Voiture.CategorieBrute", s => s.Class),
                ("Telemetrie.Voiture.Vitesse_km_h", s => R(s.Speed, 1)),
                ("Telemetrie.Voiture.Rapport", s => s.Gear),
                ("Telemetrie.Voiture.PositionTour_m", s => R(s.LapDist, 1)),
                ("Telemetrie.Voiture.Accelerateur_Fraction", s => R(s.Throttle, 3)),
                ("Telemetrie.Voiture.Frein_Fraction", s => R(s.BrakePedal, 3)),
                ("Telemetrie.Voiture.Direction_FractionSignee", s => R(s.Steer, 3)),
                ("Telemetrie.Energie.Carburant.Restant_L", s => s.Fuel >= 0 && s.FuelCapacity > 0 ? R(s.Fuel, 2) : null),
                ("Telemetrie.Energie.Carburant.Capacite_L", s => s.FuelCapacity > 0 ? R(s.FuelCapacity, 2) : null),
                ("Telemetrie.Moteur.TemperatureEau_C", s => R(s.Water, 1)),
                ("Telemetrie.Moteur.TemperatureHuile_C", s => R(s.Oil, 1)),
                ("Telemetrie.Moteur.Couple_Nm", s => R(s.EngineTorque, 1)),
                ("Telemetrie.Stands.DansLesStands", s => s.InPits),
                ("Telemetrie.Stands.DansLeGarage", s => s.Garage),
                ("Telemetrie.Seance.ToursTermines", s => s.LapsDone),
                ("Telemetrie.Seance.TypeCodeBrut", s => s.Session),
                ("Telemetrie.Seance.EnTempsReel", s => s.Realtime),
                ("Telemetrie.Piste.Nom", s => s.Track),
                ("Telemetrie.Piste.Temperature_C", s => R(s.TrackTemp, 1)),
                ("Telemetrie.Meteo.TemperatureAir_C", s => R(s.AirTemp, 1)),
                ("Telemetrie.Penalites.NombreEnCours", s => s.OutstandingPenalties),
                ("Telemetrie.Electronique.TractionControl.Niveau", s => NumericLevel(s.TC, s.TCMax)),
                ("Telemetrie.Electronique.TractionControl.Coupure", s => NumericLevel(s.TCCut, s.TCCutMax)),
                ("Telemetrie.Electronique.TractionControl.Glissement", s => NumericLevel(s.TCSlip, s.TCSlipMax)),
                ("Telemetrie.Electronique.ABS.Niveau", s => NumericLevel(s.ABS, s.ABSMax)),
                ("Telemetrie.Electronique.Cartographie.Niveau", s => NumericLevel(s.MotorMap, s.MotorMapMax)),
                ("Telemetrie.Electronique.MigrationFreinage.Niveau", s => NumericLevel(s.Migration, s.MigrationMax)),
                ("Telemetrie.Electronique.Antiroulis.Avant", s => NumericLevel(s.AntiSwayFront, s.AntiSwayFrontMax)),
                ("Telemetrie.Electronique.Antiroulis.Arriere", s => NumericLevel(s.AntiSwayRear, s.AntiSwayRearMax)),
                ("Telemetrie.Electronique.RepartitionFreinage.Avant_Pct", s => s.RearBrakeBias > 0 && s.RearBrakeBias < 1 ? R((1 - s.RearBrakeBias) * 100, 1) : null),
                ("Telemetrie.Electronique.AntiCalageActif", s => s.AntiStall)
            });
            return list.ToArray();
        }
    }
}
