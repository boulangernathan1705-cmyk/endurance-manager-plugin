// Chiffres de course pour les tableaux de bord : énergie et carburant jusqu'à l'arrivée, à remettre, tours restants,
// positions dans la classe, menu des stands, durée de l'arrêt, pénalités, pneus, état de la voiture, météo. Calculés ici
// depuis la même copie de la mémoire du jeu et le menu des stands de l'API locale, publiés sous les noms Endurance Manager
// (EnduranceManagerPlugin.Course.…). La liste de ces chiffres reprend au départ celle du plugin NeoRed (docs/neored.md) :
// depuis la 0.5, ni ses noms ni son convertisseur ne sont gardés.
// Des chiffres bruts, aucun conseil. Rien ici ne modifie le jeu.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    // One line of the game's pit menu (garage/PitMenu/receivePitMenu): its name, the choice made and its text.
    // Label: the name as the game writes it (case and colon kept), for the wheel's screen (BlackBoxDash.cs).
    public class MenuItem
    {
        public string Name, Label, Text, Type;
        public int Index;
        // Null for a synthetic/legacy row without choice metadata. Not part of the API payload.
        [Newtonsoft.Json.JsonIgnore] public int? DriverChoices;
    }

    // The game's pit menu as the pilot has set it, read aside every few seconds (one read at a time).
    public class PitMenu
    {
        const string Url = "http://localhost:6397/rest/garage/PitMenu/receivePitMenu";
        readonly HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        int busy;

        public volatile List<MenuItem> Items = new List<MenuItem>();
        // The menu as the game sent it, for a change made from the wheel's screen (BlackBox, BlackBoxDash.cs).
        public volatile JArray Raw;
        public bool Busy => busy != 0;
        // The game's answer as it came, handed on (to the command engine, CommandEngine.Offer): one read of the menu for both.
        public Action<string> Shared;

        // Never throws: it runs on a pool thread, where an error would close SimHub.
        public void Read()
        {
            if (System.Threading.Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                string answer = Tape.Get(client, Url);
                var lines = JArray.Parse(answer);
                Items = Parse(lines);
                Raw = lines;
                Shared?.Invoke(answer);
            }
            catch (Exception failure) { Report.Error("Course.Menu", failure); }
            finally { busy = 0; }
        }

        public static string Key(JObject line) => ((string)line["name"] ?? "").Replace(":", "").Trim().ToUpperInvariant();

        public static List<MenuItem> Parse(JArray lines)
        {
            var items = new List<MenuItem>();
            foreach (var line in lines.OfType<JObject>())
            {
                string name = Key(line);
                int index = (int?)line["currentSetting"] ?? 0;
                var settings = line["settings"] as JArray;
                var setting = settings != null && index >= 0 && index < settings.Count ? settings[index] as JObject : null;
                string text = ((string)setting?["text"] ?? "").Trim();
                int? driverChoices = name == "DRIVER" && settings != null
                    ? settings.Select(choice => ((string)(choice is JObject ? choice["text"] : choice) ?? "").Trim())
                        .Where(x => x.Length > 0 && !new[] {"INVALID","N/A","NO CHANGE","NONE","NO","AUCUN CHANGEMENT","NON","—","-"}.Contains(x, StringComparer.OrdinalIgnoreCase))
                        .Distinct(StringComparer.OrdinalIgnoreCase).Count() : (int?)null;
                if (name != "") items.Add(new MenuItem { Name = name, Label = ((string)line["name"] ?? "").Trim(), Index = index, Text = text, Type = (string)setting?["type"], DriverChoices = driverChoices });
            }
            return items;
        }

        // The first number in a menu text (« 55% », « 45.0L », « 1.02 »), null when there is none.
        public static double? Number(string text)
        {
            var m = Regex.Match(text ?? "", @"-?\d+(?:[.,]\d+)?");
            return m.Success && double.TryParse(m.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : (double?)null;
        }
    }

    // What the dashboards read, built once a second on the reading thread and published whole.
    public class CourseView
    {
        // Nothing computed in it: the figures are unknown (LMU gave nothing for a while, Plugin.Stale), never zero.
        public bool Empty { get; internal set; } = true;
        public int SessionCode;
        public double? VeCurrent, VeLastLap, VeAvg5, VeLapsLeft, VeNeeded, VeToRefill, VeToRefillSafe;
        public double? FuelCurrent, FuelMax, FuelLastLap, FuelAvg5, FuelLapsLeft, FuelNeeded, FuelToRefill, FuelToRefillSafe;
        public double? RatioLastLap, RatioAvg5;
        public double? LapsLeft, TimeLeft, LapTimeAvg10, LastLap, BestLap;
        public int? PosOverall, PosInClass, CarsInClass, Stops, Penalties;
        public string PitState, MultiStintState;
        public double? PitEntryDist, LengthTime;
        public bool? RaceFinished, Replay;
        public double? GapToFirstInClassTime, GapAheadInClassTime, GapToLastInClassTime;
        public int? GapToFirstInClassLaps, GapToLastInClassLaps;
        public double? VeRaw, VeMax, BatteryRaw, BatteryMax, FuelFraction, VeLastLapRaw, VeAvg5Clear;
        public double? MenuFuelNumber, MenuVeNumber, MenuRatioNumber;
        public int? MenuRepairIndex, MenuBrakesIndex;
        public string MenuFrontDuct, MenuRearDuct;
        public string[] MenuTyreType = new string[4];
        public double?[] MenuPressureKpa = new double?[4];
        public double? EstimatePenalties;
        public double?[] BrakeCondition = new double?[4], SuspensionDamage = new double?[4];
        public double? AeroDamage, AeroDamageRaw;
        public double?[] BrakeConditionRaw = new double?[4], SuspensionDamageRaw = new double?[4];
        public double? OptimalSoft, OptimalMedium, OptimalHard, OptimalWet;
        public int? MaxTyres, NewTyres;
        public string GrandPrix, Location, OpeningYear, TrackId, Layout, Engine, CarId, Livery, Manufacturer, Number, Team, TeamHeadquarters, TeamFounded;
        public double? TrackLength;
        public double? Humidity, Light, Raining, RainChance;
        public string WetnessText;
        public string FinishStatus, PlayerCar, MenuStopGo;
        public int? PenaltiesDT, PenaltiesSG, PenaltiesTime, MenuStopGoIndex;
        public bool? DNF, DQ;
        public int? BrakePressure, Mixture, RegenLevel;
        // Weather.* (forecast nodes of the session, the current one, time until each) and Session.* (its settings).
        public Dictionary<string, object> Weather = new Dictionary<string, object>(), Session = new Dictionary<string, object>();
        public bool InPits, InGarage;
        // The energy (the fuel without virtual energy) does not hold one more lap after this one (DeckStop.cs).
        public bool MustComeIn;
        public double? LastStop;
        public string MenuFuel, MenuVe, MenuRepair, MenuBrakes, MenuDriver, MenuWing, MenuGrille, MenuAll;
        public string[] MenuTyre = new string[4], MenuPressure = new string[4];
        public double? EstimateTotal, EstimateTyres, EstimateFuel, EstimateVe, EstimateDriver, EstimateBrakes, EstimateDamage;
        public double? NativeEstimateTotal;
        public string[] Compound = new string[4];
        public double?[] Pressure = new double?[4], TyreTemp = new double?[4], TyreLeft = new double?[4], BrakeTemp = new double?[4];
        public double? Damage, Water, Oil;
        public double? AirTemp, TrackTemp, Rain, Wetness;
        public string Car, Class, Track, Driver;
        public int? TC, TCSlip, TCCut, ABS, MotorMap, Migration, AntiSwayFront, AntiSwayRear;
        public string TCText, ABSText, MotorMapText, MigrationText;
        public double? BrakeBiasFront, Battery, Regen, GapAhead, GapBehind, DeltaBest, TrackLimitsPoints, TimeOfDay, CloudCoverage;
    }

    public class Course
    {
        const int ScoringInfo = 1632, VehScoring = 2192, VehSize = 584, MaxVehicles = 104;
        static readonly string[] Corners = { "FL", "FR", "RL", "RR" };

        public volatile CourseView View = new CourseView();

        static double F64(byte[] b, int at) => BitConverter.ToDouble(b, at);
        static int I32(byte[] b, int at) => BitConverter.ToInt32(b, at);
        static short I16(byte[] b, int at) => BitConverter.ToInt16(b, at);
        static string Text(byte[] b, int at, int size)
        {
            int end = Array.IndexOf(b, (byte)0, at, size);
            return Encoding.UTF8.GetString(b, at, (end < 0 ? at + size : end) - at).Trim();
        }
        static double? R(double? value, int digits) => value == null || double.IsNaN(value.Value) || double.IsInfinity(value.Value) ? null : Math.Round(value.Value, digits, MidpointRounding.AwayFromZero);
        static double? Mean(IEnumerable<double> values) { var list = values.ToList(); return list.Count > 0 ? list.Average() : (double?)null; }

        const double KpaToPsi = 0.1450377;
        static readonly string Version = typeof(Course).Assembly.GetName().Version.ToString(3);
        static readonly string[] Nodes = { "START", "NODE_25", "NODE_50", "NODE_75", "FINISH" };
        static readonly string[] Measures = { "WNV_TEMPERATURE", "WNV_RAIN_CHANCE", "WNV_SKY", "WNV_HUMIDITY", "WNV_WINDSPEED", "WNV_WINDDIRECTION" };
        static readonly string[] PitStates = { "NONE", "REQUEST", "ENTERING", "STOPPED", "EXITING" };
        // The session settings (rest/sessions): our key, the game's setting, and its number rather than its text.
        static readonly (string Name, string Setting, bool Number)[] SessionSettings =
        {
            ("TrackSurface.Practice", "SESSSET_pract1_realroad_init", false), ("TrackSurface.Quali", "SESSSET_qual1_realroad_init", false),
            ("TrackSurface.Race", "SESSSET_race_realroad_init", false), ("TrackSurface.Practice.TimeScale", "SESSSET_realroad_timescale_practice", false),
            ("TrackSurface.Quali.TimeScale", "SESSSET_realroad_timescale_qualify", false), ("TrackSurface.Race.TimeScale", "SESSSET_realroad_timescale_race", false),
            ("TimeScale", "SESSSET_race_timescale", false), ("TireWarmers", "SESSSET_tire_warmers", false), ("TireWear", "SESSSET_Tire_Wear", false),
            ("FuelUsage", "SESSSET_Fuel_Usage", false), ("TrackLimits.PointsAllowed", "SESSSET_cuts_allowed", true),
            ("TrackLimits.Rules", "SESSSET_cut_rules", false), ("DamageSimulation", "SESSSET_Damage_Multi", false),
            ("MechanicalFailures", "SESSSET_Mech_Failures", false), ("FlagRules", "SESSSET_flag_rules", false), ("Weather", "SESSSET_weather", false),
            ("Weather.TimeScale", "SESSSET_timescaled_weather", false), ("TiresAvailable", "SESSSET_tires_available_in_garage", true)
        };

        public static readonly (string Name, Func<CourseView, object> Get)[] Properties = BuildProperties();

        static object Forecast(CourseView v, string key) => v.Weather.TryGetValue(key, out var value) ? value : null;
        static object Setting(CourseView v, string key) => v.Session.TryGetValue(key, out var value) ? value : null;

        // Every race figure, its name (Endurance Manager's nomenclature, docs/nomenclature-simhub.md) and how it reads the
        // view. Plugin.cs attaches them all.
        static (string, Func<CourseView, object>)[] BuildProperties()
        {
            var list = new List<(string, Func<CourseView, object>)>
            {
                ("Course.Energie.VE.Restante_Pct", v => v.VeCurrent),
                ("Course.Energie.VE.ConsommationDernierTour_Pct", v => v.VeLastLap),
                ("Course.Energie.VE.ConsommationMoyenne5Tours_Pct", v => v.VeAvg5),
                ("Course.Strategie.VE.AutonomieTours", v => v.VeLapsLeft),
                ("Course.Strategie.VE.NecessaireArrivee_Pct", v => v.VeNeeded),
                ("Course.Strategie.VE.AAjouter_Pct", v => v.VeToRefill),
                ("Course.Strategie.VE.AAjouterAvecMarge_Pct", v => v.VeToRefillSafe),
                ("Course.Energie.Carburant.Restant_L", v => v.FuelCurrent),
                ("Course.Energie.Carburant.Capacite_L", v => v.FuelMax),
                ("Course.Energie.Carburant.ConsommationDernierTour_L", v => v.FuelLastLap),
                ("Course.Energie.Carburant.ConsommationMoyenne5Tours_L", v => v.FuelAvg5),
                ("Course.Strategie.Carburant.AutonomieTours", v => v.FuelLapsLeft),
                ("Course.Strategie.Carburant.NecessaireArrivee_L", v => v.FuelNeeded),
                ("Course.Strategie.Carburant.AAjouter_L", v => v.FuelToRefill),
                ("Course.Strategie.Carburant.AAjouterAvecMarge_L", v => v.FuelToRefillSafe),
                ("Course.Energie.RatioCarburantVE.DernierTour_LParPointPct", v => v.RatioLastLap),
                ("Course.Energie.RatioCarburantVE.Moyenne5Tours_LParPointPct", v => v.RatioAvg5),
                ("Course.Strategie.ToursRestantsEstimes", v => v.LapsLeft),
                ("Course.Seance.TempsRestant_s", v => v.TimeLeft),
                ("Course.Chronometrage.Moyenne10Tours_s", v => v.LapTimeAvg10),
                ("Course.Chronometrage.DernierTour_s", v => v.LastLap),
                ("Course.Chronometrage.MeilleurTour_s", v => v.BestLap),
                ("Course.Classement.PositionGenerale", v => v.PosOverall),
                ("Course.Classement.PositionCategorie", v => v.PosInClass),
                ("Course.Classement.NombreVoituresCategorie", v => v.CarsInClass),
                ("Course.Classement.EcartLeaderCategorie_s", v => v.GapToFirstInClassTime),
                ("Course.Classement.EcartLeaderCategorie_Tours", v => v.GapToFirstInClassLaps),
                ("Course.Classement.EcartPrecedentCategorie_s", v => v.GapAheadInClassTime),
                ("Course.Stands.EtatTexte", v => v.PitState),
                ("Course.Relais.EtatMultipleTexte", v => v.MultiStintState),
                ("Course.Stands.EntreePositionTour_m", v => v.PitEntryDist),
                ("Course.Seance.CourseTerminee", v => v.RaceFinished),
                ("Course.Seance.ReplayActif", v => v.Replay),
                ("Course.Seance.Duree_min", v => v.LengthTime),
                ("Course.Classement.EcartDernierCategorie_Tours", v => v.GapToLastInClassLaps),
                ("Course.Classement.EcartDernierCategorie_s", v => v.GapToLastInClassTime),
                ("Course.Pneus.AllocationMaximum", v => v.MaxTyres),
                ("Course.Pneus.NombreNeufsDisponibles", v => v.NewTyres),
                ("Course.Energie.VE.RestanteUniteJeu", v => v.VeRaw),
                ("Course.Energie.VE.CapaciteUniteJeu", v => v.VeMax),
                ("Course.Energie.VE.ConsommationDernierTourUniteJeu", v => v.VeLastLapRaw),
                ("Course.Energie.VE.ConsommationMoyenne5ToursClairs_Pct", v => v.VeAvg5Clear),
                ("Course.Energie.Batterie.ChargeUniteJeu", v => v.BatteryRaw),
                ("Course.Energie.Batterie.CapaciteUniteJeu", v => v.BatteryMax),
                ("Course.Energie.Carburant.ConsommationMoyenne5ToursPartReservoir_Pct", v => v.FuelFraction),
                ("Course.Stands.Menu.Carburant.ValeurAffichee", v => v.MenuFuelNumber),
                ("Course.Stands.Menu.VE.ValeurAffichee", v => v.MenuVeNumber),
                ("Course.Stands.Menu.Reparation.Index", v => v.MenuRepairIndex),
                ("Course.Stands.Menu.RemplacementFreins.Index", v => v.MenuBrakesIndex),
                ("Course.Stands.Menu.ConduitFreinAvant.Texte", v => v.MenuFrontDuct),
                ("Course.Stands.Menu.ConduitFreinArriere.Texte", v => v.MenuRearDuct),
                ("Course.Stands.Estimation.Penalites_s", v => v.EstimatePenalties),
                ("Course.Degats.Aerodynamique.ValeurHistoriqueX100", v => v.AeroDamage),
                ("Course.Pneus.Gomme.Tendre.TemperatureOptimaleBrute", v => v.OptimalSoft),
                ("Course.Pneus.Gomme.Medium.TemperatureOptimaleBrute", v => v.OptimalMedium),
                ("Course.Pneus.Gomme.Dure.TemperatureOptimaleBrute", v => v.OptimalHard),
                ("Course.Pneus.Gomme.Pluie.TemperatureOptimaleBrute", v => v.OptimalWet),
                ("Course.Piste.NomGrandPrix", v => v.GrandPrix),
                ("Course.Piste.Localisation", v => v.Location),
                ("Course.Piste.AnneeOuvertureTexte", v => v.OpeningYear),
                ("Course.Piste.LongueurValeurAPI", v => v.TrackLength),
                ("Course.Piste.Identifiant", v => v.TrackId),
                ("Course.Piste.Configuration", v => v.Layout),
                ("Course.Voiture.Moteur.Description", v => v.Engine),
                ("Course.Voiture.Identifiant", v => v.CarId),
                ("Course.Voiture.Livree", v => v.Livery),
                ("Course.Voiture.Constructeur", v => v.Manufacturer),
                ("Course.Voiture.Numero", v => v.Number),
                ("Course.Equipe.Nom", v => v.Team),
                ("Course.Equipe.Siege", v => v.TeamHeadquarters),
                ("Course.Equipe.AnneeCreationTexte", v => v.TeamFounded),
                ("Course.Meteo.Actuelle.HumiditeValeurX100", v => v.Humidity),
                ("Course.Meteo.Actuelle.LuminositeValeurX100", v => v.Light),
                ("Course.Meteo.Actuelle.PluieValeurX100", v => v.Raining),
                ("Course.Meteo.Actuelle.ProbabilitePluieBrute", v => v.RainChance),
                ("Course.Piste.HumiditeTexte", v => v.WetnessText),
                ("Course.Diagnostic.VersionPlugin", v => Version),
                ("Course.Seance.StatutArrivee", v => v.FinishStatus),
                ("Course.Penalites.DriveThrough.Nombre", v => v.PenaltiesDT),
                ("Course.Penalites.StopAndGo.Nombre", v => v.PenaltiesSG),
                ("Course.Penalites.Temps.ValeurBrute", v => v.PenaltiesTime),
                ("Course.Voiture.NomClassement", v => v.PlayerCar),
                ("Course.Seance.Abandon", v => v.DNF),
                ("Course.Seance.Disqualification", v => v.DQ),
                ("Course.Stands.Menu.StopAndGo.Texte", v => v.MenuStopGo),
                ("Course.Stands.Menu.StopAndGo.Index", v => v.MenuStopGoIndex),
                ("Course.Electronique.PressionFrein.Niveau", v => v.BrakePressure),
                ("Course.Electronique.MelangeMoteur.Niveau", v => v.Mixture),
                ("Course.Electronique.Hybride.RechargeNiveau", v => v.RegenLevel),
                // Read with the figures above (first written for older dashes): their own names.
                ("Course.Stands.Menu.Ratio.ValeurAffichee", v => v.MenuRatioNumber),
                ("Course.Stands.DansLesStands", v => v.InPits),
                ("Course.Stands.DansLeGarage", v => v.InGarage),
                ("Course.Stands.NombreArrets", v => v.Stops),
                ("Course.Stands.DureeHistoriqueOuEstimee_s", v => v.LastStop),
                ("Course.Penalites.NombreEnCours", v => v.Penalties),
                ("Course.Stands.Menu.Carburant.Texte", v => v.MenuFuel),
                ("Course.Stands.Menu.VE.Texte", v => v.MenuVe),
                ("Course.Stands.Menu.Reparation.Texte", v => v.MenuRepair),
                ("Course.Stands.Menu.RemplacementFreins.Texte", v => v.MenuBrakes),
                ("Course.Stands.Menu.Pilote.Texte", v => v.MenuDriver),
                ("Course.Stands.Menu.Aileron.Texte", v => v.MenuWing),
                ("Course.Stands.Menu.Grille.Texte", v => v.MenuGrille),
                ("Course.Stands.Menu.ResumeTexte", v => v.MenuAll),
                ("Course.Stands.Estimation.Total_s", v => v.EstimateTotal),
                ("Course.Stands.Estimation.Pneus_s", v => v.EstimateTyres),
                ("Course.Stands.Estimation.Carburant_s", v => v.EstimateFuel),
                ("Course.Stands.Estimation.VE_s", v => v.EstimateVe),
                ("Course.Stands.Estimation.ChangementPilote_s", v => v.EstimateDriver),
                ("Course.Stands.Estimation.Freins_s", v => v.EstimateBrakes),
                ("Course.Stands.Estimation.Reparations_s", v => v.EstimateDamage),
                ("Course.Degats.Carrosserie.IndiceGlobalHistorique_Pct", v => v.Damage),
                ("Course.Moteur.TemperatureEau_C", v => v.Water),
                ("Course.Moteur.TemperatureHuile_C", v => v.Oil),
                ("Course.Meteo.TemperatureAir_C", v => v.AirTemp),
                ("Course.Piste.Temperature_C", v => v.TrackTemp),
                ("Course.Meteo.IntensitePluie_Pct", v => v.Rain),
                ("Course.Piste.Humidite_Pct", v => v.Wetness),
                ("Course.Electronique.RepartitionFreinage.Avant_Pct", v => v.BrakeBiasFront),
                ("Course.Electronique.TractionControl.Niveau", v => v.TC),
                ("Course.Electronique.TractionControl.Glissement", v => v.TCSlip),
                ("Course.Electronique.TractionControl.Coupure", v => v.TCCut),
                ("Course.Electronique.ABS.Niveau", v => v.ABS),
                ("Course.Electronique.Cartographie.Niveau", v => v.MotorMap),
                ("Course.Electronique.MigrationFreinage.Niveau", v => v.Migration),
                ("Course.Electronique.Antiroulis.Avant", v => v.AntiSwayFront),
                ("Course.Electronique.Antiroulis.Arriere", v => v.AntiSwayRear),
                ("Course.Electronique.TractionControl.NiveauTexte", v => v.TCText),
                ("Course.Electronique.ABS.NiveauTexte", v => v.ABSText),
                ("Course.Electronique.Cartographie.Texte", v => v.MotorMapText),
                ("Course.Electronique.MigrationFreinage.Texte", v => v.MigrationText),
                ("Course.Energie.Batterie.Charge_Pct", v => v.Battery),
                ("Course.Electronique.Hybride.Recharge_kW", v => v.Regen),
                ("Course.Classement.EcartDevant_s", v => v.GapAhead),
                ("Course.Classement.EcartDerriere_s", v => v.GapBehind),
                ("Course.Chronometrage.DeltaMeilleur_s", v => v.DeltaBest),
                ("Course.Seance.HeureJeu_s", v => v.TimeOfDay),
                ("Course.Penalites.LimitesPiste.Points", v => v.TrackLimitsPoints),
                ("Course.Meteo.Nuages.NiveauBrut", v => v.CloudCoverage),
                ("Course.Voiture.Modele", v => v.Car),
                ("Course.Voiture.Categorie", v => v.Class),
                ("Course.Piste.Nom", v => v.Track),
                ("Course.Voiture.Pilote", v => v.Driver),
                ("Course.Stands.Menu.Pneus.AVG.ChangementTexte", v => v.MenuTyre[0]),
                ("Course.Stands.Menu.Pneus.AVG.PressionTexte", v => v.MenuPressure[0]),
                ("Course.Pneus.AVG.Gomme", v => v.Compound[0]),
                ("Course.Pneus.AVG.Pression_kPa", v => v.Pressure[0]),
                ("Course.Pneus.AVG.Pression_bar", v => R(v.Pressure[0] / 100, 3)),
                ("Course.Pneus.AVG.Pression_psi", v => R(v.Pressure[0] * KpaToPsi, 1)),
                ("Course.Stands.Menu.Pneus.AVG.ChangementType", v => v.MenuTyreType[0]),
                ("Course.Stands.Menu.Pneus.AVG.Pression_kPa", v => v.MenuPressureKpa[0]),
                ("Course.Stands.Menu.Pneus.AVG.Pression_bar", v => R(v.MenuPressureKpa[0] / 100, 3)),
                ("Course.Stands.Menu.Pneus.AVG.Pression_psi", v => R(v.MenuPressureKpa[0] * KpaToPsi, 1)),
                ("Course.Freins.AVG.EtatValeurHistoriqueX100", v => v.BrakeCondition[0]),
                ("Course.Degats.Suspension.AVG.ValeurHistoriqueX100", v => v.SuspensionDamage[0]),
                ("Course.Pneus.AVG.Temperature_C", v => v.TyreTemp[0]),
                ("Course.Pneus.AVG.GommeRestante_Pct", v => v.TyreLeft[0]),
                ("Course.Freins.AVG.Temperature_C", v => v.BrakeTemp[0]),
                ("Course.Stands.Menu.Pneus.AVD.ChangementTexte", v => v.MenuTyre[1]),
                ("Course.Stands.Menu.Pneus.AVD.PressionTexte", v => v.MenuPressure[1]),
                ("Course.Pneus.AVD.Gomme", v => v.Compound[1]),
                ("Course.Pneus.AVD.Pression_kPa", v => v.Pressure[1]),
                ("Course.Pneus.AVD.Pression_bar", v => R(v.Pressure[1] / 100, 3)),
                ("Course.Pneus.AVD.Pression_psi", v => R(v.Pressure[1] * KpaToPsi, 1)),
                ("Course.Stands.Menu.Pneus.AVD.ChangementType", v => v.MenuTyreType[1]),
                ("Course.Stands.Menu.Pneus.AVD.Pression_kPa", v => v.MenuPressureKpa[1]),
                ("Course.Stands.Menu.Pneus.AVD.Pression_bar", v => R(v.MenuPressureKpa[1] / 100, 3)),
                ("Course.Stands.Menu.Pneus.AVD.Pression_psi", v => R(v.MenuPressureKpa[1] * KpaToPsi, 1)),
                ("Course.Freins.AVD.EtatValeurHistoriqueX100", v => v.BrakeCondition[1]),
                ("Course.Degats.Suspension.AVD.ValeurHistoriqueX100", v => v.SuspensionDamage[1]),
                ("Course.Pneus.AVD.Temperature_C", v => v.TyreTemp[1]),
                ("Course.Pneus.AVD.GommeRestante_Pct", v => v.TyreLeft[1]),
                ("Course.Freins.AVD.Temperature_C", v => v.BrakeTemp[1]),
                ("Course.Stands.Menu.Pneus.ARG.ChangementTexte", v => v.MenuTyre[2]),
                ("Course.Stands.Menu.Pneus.ARG.PressionTexte", v => v.MenuPressure[2]),
                ("Course.Pneus.ARG.Gomme", v => v.Compound[2]),
                ("Course.Pneus.ARG.Pression_kPa", v => v.Pressure[2]),
                ("Course.Pneus.ARG.Pression_bar", v => R(v.Pressure[2] / 100, 3)),
                ("Course.Pneus.ARG.Pression_psi", v => R(v.Pressure[2] * KpaToPsi, 1)),
                ("Course.Stands.Menu.Pneus.ARG.ChangementType", v => v.MenuTyreType[2]),
                ("Course.Stands.Menu.Pneus.ARG.Pression_kPa", v => v.MenuPressureKpa[2]),
                ("Course.Stands.Menu.Pneus.ARG.Pression_bar", v => R(v.MenuPressureKpa[2] / 100, 3)),
                ("Course.Stands.Menu.Pneus.ARG.Pression_psi", v => R(v.MenuPressureKpa[2] * KpaToPsi, 1)),
                ("Course.Freins.ARG.EtatValeurHistoriqueX100", v => v.BrakeCondition[2]),
                ("Course.Degats.Suspension.ARG.ValeurHistoriqueX100", v => v.SuspensionDamage[2]),
                ("Course.Pneus.ARG.Temperature_C", v => v.TyreTemp[2]),
                ("Course.Pneus.ARG.GommeRestante_Pct", v => v.TyreLeft[2]),
                ("Course.Freins.ARG.Temperature_C", v => v.BrakeTemp[2]),
                ("Course.Stands.Menu.Pneus.ARD.ChangementTexte", v => v.MenuTyre[3]),
                ("Course.Stands.Menu.Pneus.ARD.PressionTexte", v => v.MenuPressure[3]),
                ("Course.Pneus.ARD.Gomme", v => v.Compound[3]),
                ("Course.Pneus.ARD.Pression_kPa", v => v.Pressure[3]),
                ("Course.Pneus.ARD.Pression_bar", v => R(v.Pressure[3] / 100, 3)),
                ("Course.Pneus.ARD.Pression_psi", v => R(v.Pressure[3] * KpaToPsi, 1)),
                ("Course.Stands.Menu.Pneus.ARD.ChangementType", v => v.MenuTyreType[3]),
                ("Course.Stands.Menu.Pneus.ARD.Pression_kPa", v => v.MenuPressureKpa[3]),
                ("Course.Stands.Menu.Pneus.ARD.Pression_bar", v => R(v.MenuPressureKpa[3] / 100, 3)),
                ("Course.Stands.Menu.Pneus.ARD.Pression_psi", v => R(v.MenuPressureKpa[3] * KpaToPsi, 1)),
                ("Course.Freins.ARD.EtatValeurHistoriqueX100", v => v.BrakeCondition[3]),
                ("Course.Degats.Suspension.ARD.ValeurHistoriqueX100", v => v.SuspensionDamage[3]),
                ("Course.Pneus.ARD.Temperature_C", v => v.TyreTemp[3]),
                ("Course.Pneus.ARD.GommeRestante_Pct", v => v.TyreLeft[3]),
                ("Course.Freins.ARD.Temperature_C", v => v.BrakeTemp[3]),
                ("Course.Meteo.Previsions.Debut.TemperatureCodeBrut", v => Forecast(v, "Weather.START_WNV_TEMPERATURE")),
                ("Course.Meteo.Previsions.Debut.TemperatureTexte", v => Forecast(v, "Weather.START_WNV_TEMPERATUREStr")),
                ("Course.Meteo.Previsions.Debut.ProbabilitePluieCodeBrut", v => Forecast(v, "Weather.START_WNV_RAIN_CHANCE")),
                ("Course.Meteo.Previsions.Debut.ProbabilitePluieTexte", v => Forecast(v, "Weather.START_WNV_RAIN_CHANCEStr")),
                ("Course.Meteo.Previsions.Debut.CielCodeBrut", v => Forecast(v, "Weather.START_WNV_SKY")),
                ("Course.Meteo.Previsions.Debut.CielTexte", v => Forecast(v, "Weather.START_WNV_SKYStr")),
                ("Course.Meteo.Previsions.Debut.HumiditeCodeBrut", v => Forecast(v, "Weather.START_WNV_HUMIDITY")),
                ("Course.Meteo.Previsions.Debut.HumiditeTexte", v => Forecast(v, "Weather.START_WNV_HUMIDITYStr")),
                ("Course.Meteo.Previsions.Debut.VitesseVentCodeBrut", v => Forecast(v, "Weather.START_WNV_WINDSPEED")),
                ("Course.Meteo.Previsions.Debut.VitesseVentTexte", v => Forecast(v, "Weather.START_WNV_WINDSPEEDStr")),
                ("Course.Meteo.Previsions.Debut.DirectionVentCodeBrut", v => Forecast(v, "Weather.START_WNV_WINDDIRECTION")),
                ("Course.Meteo.Previsions.Debut.DirectionVentTexte", v => Forecast(v, "Weather.START_WNV_WINDDIRECTIONStr")),
                ("Course.Meteo.Previsions.Quart1.TemperatureCodeBrut", v => Forecast(v, "Weather.NODE_25_WNV_TEMPERATURE")),
                ("Course.Meteo.Previsions.Quart1.TemperatureTexte", v => Forecast(v, "Weather.NODE_25_WNV_TEMPERATUREStr")),
                ("Course.Meteo.Previsions.Quart1.ProbabilitePluieCodeBrut", v => Forecast(v, "Weather.NODE_25_WNV_RAIN_CHANCE")),
                ("Course.Meteo.Previsions.Quart1.ProbabilitePluieTexte", v => Forecast(v, "Weather.NODE_25_WNV_RAIN_CHANCEStr")),
                ("Course.Meteo.Previsions.Quart1.CielCodeBrut", v => Forecast(v, "Weather.NODE_25_WNV_SKY")),
                ("Course.Meteo.Previsions.Quart1.CielTexte", v => Forecast(v, "Weather.NODE_25_WNV_SKYStr")),
                ("Course.Meteo.Previsions.Quart1.HumiditeCodeBrut", v => Forecast(v, "Weather.NODE_25_WNV_HUMIDITY")),
                ("Course.Meteo.Previsions.Quart1.HumiditeTexte", v => Forecast(v, "Weather.NODE_25_WNV_HUMIDITYStr")),
                ("Course.Meteo.Previsions.Quart1.VitesseVentCodeBrut", v => Forecast(v, "Weather.NODE_25_WNV_WINDSPEED")),
                ("Course.Meteo.Previsions.Quart1.VitesseVentTexte", v => Forecast(v, "Weather.NODE_25_WNV_WINDSPEEDStr")),
                ("Course.Meteo.Previsions.Quart1.DirectionVentCodeBrut", v => Forecast(v, "Weather.NODE_25_WNV_WINDDIRECTION")),
                ("Course.Meteo.Previsions.Quart1.DirectionVentTexte", v => Forecast(v, "Weather.NODE_25_WNV_WINDDIRECTIONStr")),
                ("Course.Meteo.Previsions.MiSeance.TemperatureCodeBrut", v => Forecast(v, "Weather.NODE_50_WNV_TEMPERATURE")),
                ("Course.Meteo.Previsions.MiSeance.TemperatureTexte", v => Forecast(v, "Weather.NODE_50_WNV_TEMPERATUREStr")),
                ("Course.Meteo.Previsions.MiSeance.ProbabilitePluieCodeBrut", v => Forecast(v, "Weather.NODE_50_WNV_RAIN_CHANCE")),
                ("Course.Meteo.Previsions.MiSeance.ProbabilitePluieTexte", v => Forecast(v, "Weather.NODE_50_WNV_RAIN_CHANCEStr")),
                ("Course.Meteo.Previsions.MiSeance.CielCodeBrut", v => Forecast(v, "Weather.NODE_50_WNV_SKY")),
                ("Course.Meteo.Previsions.MiSeance.CielTexte", v => Forecast(v, "Weather.NODE_50_WNV_SKYStr")),
                ("Course.Meteo.Previsions.MiSeance.HumiditeCodeBrut", v => Forecast(v, "Weather.NODE_50_WNV_HUMIDITY")),
                ("Course.Meteo.Previsions.MiSeance.HumiditeTexte", v => Forecast(v, "Weather.NODE_50_WNV_HUMIDITYStr")),
                ("Course.Meteo.Previsions.MiSeance.VitesseVentCodeBrut", v => Forecast(v, "Weather.NODE_50_WNV_WINDSPEED")),
                ("Course.Meteo.Previsions.MiSeance.VitesseVentTexte", v => Forecast(v, "Weather.NODE_50_WNV_WINDSPEEDStr")),
                ("Course.Meteo.Previsions.MiSeance.DirectionVentCodeBrut", v => Forecast(v, "Weather.NODE_50_WNV_WINDDIRECTION")),
                ("Course.Meteo.Previsions.MiSeance.DirectionVentTexte", v => Forecast(v, "Weather.NODE_50_WNV_WINDDIRECTIONStr")),
                ("Course.Meteo.Previsions.Quart3.TemperatureCodeBrut", v => Forecast(v, "Weather.NODE_75_WNV_TEMPERATURE")),
                ("Course.Meteo.Previsions.Quart3.TemperatureTexte", v => Forecast(v, "Weather.NODE_75_WNV_TEMPERATUREStr")),
                ("Course.Meteo.Previsions.Quart3.ProbabilitePluieCodeBrut", v => Forecast(v, "Weather.NODE_75_WNV_RAIN_CHANCE")),
                ("Course.Meteo.Previsions.Quart3.ProbabilitePluieTexte", v => Forecast(v, "Weather.NODE_75_WNV_RAIN_CHANCEStr")),
                ("Course.Meteo.Previsions.Quart3.CielCodeBrut", v => Forecast(v, "Weather.NODE_75_WNV_SKY")),
                ("Course.Meteo.Previsions.Quart3.CielTexte", v => Forecast(v, "Weather.NODE_75_WNV_SKYStr")),
                ("Course.Meteo.Previsions.Quart3.HumiditeCodeBrut", v => Forecast(v, "Weather.NODE_75_WNV_HUMIDITY")),
                ("Course.Meteo.Previsions.Quart3.HumiditeTexte", v => Forecast(v, "Weather.NODE_75_WNV_HUMIDITYStr")),
                ("Course.Meteo.Previsions.Quart3.VitesseVentCodeBrut", v => Forecast(v, "Weather.NODE_75_WNV_WINDSPEED")),
                ("Course.Meteo.Previsions.Quart3.VitesseVentTexte", v => Forecast(v, "Weather.NODE_75_WNV_WINDSPEEDStr")),
                ("Course.Meteo.Previsions.Quart3.DirectionVentCodeBrut", v => Forecast(v, "Weather.NODE_75_WNV_WINDDIRECTION")),
                ("Course.Meteo.Previsions.Quart3.DirectionVentTexte", v => Forecast(v, "Weather.NODE_75_WNV_WINDDIRECTIONStr")),
                ("Course.Meteo.Previsions.Fin.TemperatureCodeBrut", v => Forecast(v, "Weather.FINISH_WNV_TEMPERATURE")),
                ("Course.Meteo.Previsions.Fin.TemperatureTexte", v => Forecast(v, "Weather.FINISH_WNV_TEMPERATUREStr")),
                ("Course.Meteo.Previsions.Fin.ProbabilitePluieCodeBrut", v => Forecast(v, "Weather.FINISH_WNV_RAIN_CHANCE")),
                ("Course.Meteo.Previsions.Fin.ProbabilitePluieTexte", v => Forecast(v, "Weather.FINISH_WNV_RAIN_CHANCEStr")),
                ("Course.Meteo.Previsions.Fin.CielCodeBrut", v => Forecast(v, "Weather.FINISH_WNV_SKY")),
                ("Course.Meteo.Previsions.Fin.CielTexte", v => Forecast(v, "Weather.FINISH_WNV_SKYStr")),
                ("Course.Meteo.Previsions.Fin.HumiditeCodeBrut", v => Forecast(v, "Weather.FINISH_WNV_HUMIDITY")),
                ("Course.Meteo.Previsions.Fin.HumiditeTexte", v => Forecast(v, "Weather.FINISH_WNV_HUMIDITYStr")),
                ("Course.Meteo.Previsions.Fin.VitesseVentCodeBrut", v => Forecast(v, "Weather.FINISH_WNV_WINDSPEED")),
                ("Course.Meteo.Previsions.Fin.VitesseVentTexte", v => Forecast(v, "Weather.FINISH_WNV_WINDSPEEDStr")),
                ("Course.Meteo.Previsions.Fin.DirectionVentCodeBrut", v => Forecast(v, "Weather.FINISH_WNV_WINDDIRECTION")),
                ("Course.Meteo.Previsions.Fin.DirectionVentTexte", v => Forecast(v, "Weather.FINISH_WNV_WINDDIRECTIONStr")),
                ("Course.Meteo.Previsions.Actuel.TemperatureCodeBrut", v => Forecast(v, "Weather.CURRENTNODE_WNV_TEMPERATURE")),
                ("Course.Meteo.Previsions.Actuel.TemperatureTexte", v => Forecast(v, "Weather.CURRENTNODE_WNV_TEMPERATUREStr")),
                ("Course.Meteo.Previsions.Actuel.ProbabilitePluieCodeBrut", v => Forecast(v, "Weather.CURRENTNODE_WNV_RAIN_CHANCE")),
                ("Course.Meteo.Previsions.Actuel.ProbabilitePluieTexte", v => Forecast(v, "Weather.CURRENTNODE_WNV_RAIN_CHANCEStr")),
                ("Course.Meteo.Previsions.Actuel.CielCodeBrut", v => Forecast(v, "Weather.CURRENTNODE_WNV_SKY")),
                ("Course.Meteo.Previsions.Actuel.CielTexte", v => Forecast(v, "Weather.CURRENTNODE_WNV_SKYStr")),
                ("Course.Meteo.Previsions.Actuel.HumiditeCodeBrut", v => Forecast(v, "Weather.CURRENTNODE_WNV_HUMIDITY")),
                ("Course.Meteo.Previsions.Actuel.HumiditeTexte", v => Forecast(v, "Weather.CURRENTNODE_WNV_HUMIDITYStr")),
                ("Course.Meteo.Previsions.Actuel.VitesseVentCodeBrut", v => Forecast(v, "Weather.CURRENTNODE_WNV_WINDSPEED")),
                ("Course.Meteo.Previsions.Actuel.VitesseVentTexte", v => Forecast(v, "Weather.CURRENTNODE_WNV_WINDSPEEDStr")),
                ("Course.Meteo.Previsions.Actuel.DirectionVentCodeBrut", v => Forecast(v, "Weather.CURRENTNODE_WNV_WINDDIRECTION")),
                ("Course.Meteo.Previsions.Actuel.DirectionVentTexte", v => Forecast(v, "Weather.CURRENTNODE_WNV_WINDDIRECTIONStr")),
                ("Course.Meteo.Previsions.DureeSeance_min", v => Forecast(v, "Weather.CurrentSessionLengthMinutes")),
                ("Course.Meteo.Previsions.DureeIntervalle_min", v => Forecast(v, "Weather.CurrentNodeDurationMinutes")),
                ("Course.Meteo.Previsions.NoeudActuelCode", v => Forecast(v, "Weather.CurrentNodeName")),
                ("Course.Meteo.Previsions.Quart1.TempsAvantTexte", v => Forecast(v, "Weather.TimeUntil_NODE_25")),
                ("Course.Meteo.Previsions.MiSeance.TempsAvantTexte", v => Forecast(v, "Weather.TimeUntil_NODE_50")),
                ("Course.Meteo.Previsions.Quart3.TempsAvantTexte", v => Forecast(v, "Weather.TimeUntil_NODE_75")),
                ("Course.Meteo.Previsions.Fin.TempsAvantTexte", v => Forecast(v, "Weather.TimeUntil_FINISH")),
                ("Course.Seance.Parametres.Adherence.EssaisTexte", v => Setting(v, "TrackSurface.Practice")),
                ("Course.Seance.Parametres.Adherence.QualificationsTexte", v => Setting(v, "TrackSurface.Quali")),
                ("Course.Seance.Parametres.Adherence.CourseTexte", v => Setting(v, "TrackSurface.Race")),
                ("Course.Seance.Parametres.EvolutionAdherence.EssaisTexte", v => Setting(v, "TrackSurface.Practice.TimeScale")),
                ("Course.Seance.Parametres.EvolutionAdherence.QualificationsTexte", v => Setting(v, "TrackSurface.Quali.TimeScale")),
                ("Course.Seance.Parametres.EvolutionAdherence.CourseTexte", v => Setting(v, "TrackSurface.Race.TimeScale")),
                ("Course.Seance.Parametres.VitesseTempsTexte", v => Setting(v, "TimeScale")),
                ("Course.Seance.Parametres.CouverturesChauffantesTexte", v => Setting(v, "TireWarmers")),
                ("Course.Seance.Parametres.UsurePneusTexte", v => Setting(v, "TireWear")),
                ("Course.Seance.Parametres.ConsommationCarburantTexte", v => Setting(v, "FuelUsage")),
                ("Course.Seance.Parametres.LimitesPiste.PointsAutorises", v => Setting(v, "TrackLimits.PointsAllowed")),
                ("Course.Seance.Parametres.LimitesPiste.ReglesTexte", v => Setting(v, "TrackLimits.Rules")),
                ("Course.Seance.Parametres.SimulationDegatsTexte", v => Setting(v, "DamageSimulation")),
                ("Course.Seance.Parametres.PannesMecaniquesTexte", v => Setting(v, "MechanicalFailures")),
                ("Course.Seance.Parametres.ReglesDrapeauxTexte", v => Setting(v, "FlagRules")),
                ("Course.Seance.Parametres.Meteo.ModeTexte", v => Setting(v, "Weather")),
                ("Course.Seance.Parametres.Meteo.EvolutionTexte", v => Setting(v, "Weather.TimeScale")),
                ("Course.Seance.Parametres.Pneus.NombreDisponibles", v => Setting(v, "TiresAvailable")),
            };
            // API originale sans conversion d'unité non vérifiée.
            list.Add(("Course.Degats.Aerodynamique.ValeurAPI", v => v.AeroDamageRaw));
            string[] roues = { "AVG", "AVD", "ARG", "ARD" };
            for (int i = 0; i < roues.Length; i++)
            {
                int k = i;
                list.Add(("Course.Degats.Suspension." + roues[k] + ".ValeurAPI", v => v.SuspensionDamageRaw[k]));
                list.Add(("Course.Freins." + roues[k] + ".EtatValeurAPI", v => v.BrakeConditionRaw[k]));
            }
            return list.ToArray();
        }

        // Once a second while driving: everything from the same copy of the game's memory, the session recorded so far
        // (its laps and stops), the game's service times and the pit menu.
        // The overall leader determines the chequered flag in multiclass races. All estimates are in OUR laps.
        internal static double? ProjectRaceLaps(byte[] b, Sample s, double? pace)
        {
            if (s.Session < 10 || s.Session > 13 || b == null || b.Length < ScoringInfo + 108) return null;
            int count = Math.Max(0, Math.Min(I32(b, ScoringInfo + 104), MaxVehicles));
            int own = -1, leader = -1;
            for (int i = 0; i < count; i++)
            {
                int at = VehScoring + i * VehSize;
                if (at + 507 >= b.Length) return null;
                if (I32(b, at) == s.Id) own = at;
                if (b[at + 199] == 1 && ((sbyte)b[at + 103] == 0 || (sbyte)b[at + 103] == 1)) leader = at;
            }
            if (own < 0) return null;
            if ((sbyte)b[own + 103] == 1) return 0;
            if (leader < 0) return null;
            double length = F64(b, ScoringInfo + 88);
            if (!(length > 100 && length < 100000)) return null;
            double ourPos = F64(b, own + 104), leaderPos = F64(b, leader + 104);
            double best = F64(b, own + 144);
            if (!(pace > 0) && best > 0 && best < 3600) pace = best;
            double last = F64(b, leader + 168), leaderBest = F64(b, leader + 144);
            double? leaderPace = own == leader ? pace : last > 0 && last < 3600 && b[leader + 198] == 0 ? (double?)last : leaderBest > 0 && leaderBest < 3600 ? (double?)leaderBest : null;
            double et = F64(b, ScoringInfo + 68), end = F64(b, ScoringInfo + 76);
            double? remaining = end > 0 && end < 1e6 && et >= 0 ? (double?)Math.Max(0,end-et) : null;
            if (remaining.HasValue && s.SessionLeft >= 0 && Math.Abs(remaining.Value - s.SessionLeft) <= 2) remaining = s.SessionLeft;
            return EnergyMath.RaceRange(ourPos/length, (sbyte)b[own+103], pace,
                I16(b,leader+100), leaderPos/length, (sbyte)b[leader+103], leaderPace,
                I32(b,ScoringInfo+84), remaining, own==leader);
        }

        public void Update(byte[] b, Sample s, LiveSession session, ServiceTimes service, PitMenu menu, GameApi game, JObject refuel,
            Standings standings)
        {
            var view = new CourseView
            {
                Car = s.Car, Class = s.Class, Track = s.Track, Driver = s.Driver, SessionCode = s.Session, InPits = s.InPits, InGarage = s.Garage,
                VeCurrent = R(s.Energy, 2), FuelCurrent = R(s.Fuel, 2), FuelMax = R(s.FuelCapacity, 1),
                Damage = R(s.Damage / 16.0 * 100, 0), Water = R(s.Water, 1), Oil = R(s.Oil, 1),
                AirTemp = R(s.AirTemp, 1), TrackTemp = R(s.TrackTemp, 1), Rain = R(s.Rain * 100, 0),
                Wetness = s.Wet >= 0 && s.Wet <= 1 ? R(s.Wet * 100, 0) : null
            };
            for (int i = 0; i < 4; i++)
            {
                var w = s.Wheels[i];
                view.Compound[i] = s.WheelCompounds != null ? s.WheelCompounds[i] : LmuApi.AxleCompound(s, i);
                view.Pressure[i] = R(w.Pressure, 1);
                view.TyreTemp[i] = R(w.Temp, 0);
                view.TyreLeft[i] = R(w.Wear * 100, 1);
                view.BrakeTemp[i] = R(w.Brake, 0);
            }

            // The settings in the car: levels, and « 3/9 » when the car has such a setting (0 steps: none).
            string Level(int level, int max) => max > 0 ? $"{level}/{max}" : null;
            view.TC = s.TC; view.TCSlip = s.TCSlip; view.TCCut = s.TCCut; view.ABS = s.ABS; view.MotorMap = s.MotorMap; view.Migration = s.Migration;
            view.AntiSwayFront = s.AntiSwayFront; view.AntiSwayRear = s.AntiSwayRear;
            view.TCText = Level(s.TC, s.TCMax); view.ABSText = Level(s.ABS, s.ABSMax); view.MotorMapText = Level(s.MotorMap, s.MotorMapMax);
            view.MigrationText = Level(s.Migration, s.MigrationMax);
            view.BrakeBiasFront = s.RearBrakeBias > 0 && s.RearBrakeBias < 1 ? R((1 - s.RearBrakeBias) * 100, 1) : null;
            view.Battery = Telemetry.BatteryPercent(s);
            view.Regen = GameApi.RegenKw(s.RegenSettingLevel, s.MotorMapMax);
            view.GapAhead = s.GapAhead > 0 ? R(s.GapAhead, 2) : null;
            view.GapBehind = s.GapBehind > 0 ? R(s.GapBehind, 2) : null;
            view.DeltaBest = R(s.DeltaBest, 2);
            // LMU's own lines after rF2's in the scoring: the time of day (seconds since midnight), the clouds (0-255?) and
            // how many track limits steps make a point.
            double tod = BitConverter.ToSingle(b, ScoringInfo + 344);
            view.TimeOfDay = tod >= 0 && tod <= 86400 ? R(tod, 0) : null;
            view.CloudCoverage = R(b[ScoringInfo + 350], 0);
            int perPoint = b[ScoringInfo + 352];
            view.TrackLimitsPoints = perPoint > 0 ? R((double)s.TrackLimitsSteps / perPoint, 2) : null;

            // The player in the scoring, and the field of his class.
            int count = Math.Min(I32(b, ScoringInfo + 104), MaxVehicles), me = -1;
            for (int i = 0; i < count; i++) if (I32(b, VehScoring + i * VehSize) == s.Id) { me = VehScoring + i * VehSize; break; }
            double length = F64(b, ScoringInfo + 88), et = F64(b, ScoringInfo + 68), end = F64(b, ScoringInfo + 76);
            int maxLaps = I32(b, ScoringInfo + 84);
            double fraction = length > 100 ? Math.Max(0, Math.Min(1, s.LapDist / length)) : 0;
            if (me >= 0)
            {
                view.PosOverall = b[me + 199];
                view.Stops = I16(b, me + 192);
                view.Penalties = I16(b, me + 194);
                int pit = b[me + 457];
                view.PitState = pit < PitStates.Length ? PitStates[pit] : null;
                double best = F64(b, me + 144);
                view.BestLap = best > 0 ? R(best, 3) : null;
                // The class, best placed first: places, laps and the game's time behind the leader.
                var cls = new List<(int Place, int Laps, double Behind)>();
                for (int i = 0; i < count; i++)
                {
                    int at = VehScoring + i * VehSize;
                    if (Text(b, at + 200, 32) == s.Class) cls.Add((b[at + 199], I16(b, at + 100), F64(b, at + 244)));
                }
                cls.Sort((x, y) => x.Place.CompareTo(y.Place));
                int mine = cls.FindIndex(c => c.Place == view.PosOverall);
                if (mine >= 0)
                {
                    view.PosInClass = mine + 1;
                    view.CarsInClass = cls.Count;
                    view.GapToFirstInClassLaps = cls[0].Laps - cls[mine].Laps;
                    view.GapToFirstInClassTime = R(cls[mine].Behind - cls[0].Behind, 3);
                    if (mine > 0) view.GapAheadInClassTime = R(cls[mine].Behind - cls[mine - 1].Behind, 3);
                    view.GapToLastInClassLaps = cls[mine].Laps - cls[cls.Count - 1].Laps;
                    view.GapToLastInClassTime = R(cls[cls.Count - 1].Behind - cls[mine].Behind, 3);
                }
            }

            // The laps driven in this session: timed, away from the pits, for the pace; with a measure, for the use.
            var laps = session?.Laps ?? new List<LiveLap>();
            var timed = laps.Where(l => l.Time > 0 && !l.Pit && !l.Invalid).ToList();
            var last = laps.LastOrDefault(l => !l.Pit);
            view.LastLap = last != null && last.Time > 0 ? R(last.Time, 3) : null;
            view.LapTimeAvg10 = R(Mean(timed.Skip(Math.Max(0, timed.Count - 10)).Select(l => l.Time)), 3);
            double? pace = Mean(timed.Skip(Math.Max(0, timed.Count - 5)).Select(l => l.Time)) ?? (view.BestLap > 0 ? view.BestLap : null);
#if EM_DEV
            var ve = EnergyMath.Recent(laps, EnergyMath.Ve);
            var fuel = EnergyMath.Recent(laps, EnergyMath.Fuel);
            double? veMean = EnergyMath.Average(ve), fuelMean = EnergyMath.Average(fuel);
            double? vePlan = EnergyMath.Average(EnergyMath.StrategicRecent(laps,EnergyMath.Ve)), fuelPlan = EnergyMath.Average(EnergyMath.StrategicRecent(laps,EnergyMath.Fuel));
            view.VeLastLap = R(EnergyMath.Latest(ve), 2);
            view.VeAvg5 = R(veMean, 2);
            view.FuelLastLap = R(EnergyMath.Latest(fuel), 2);
            view.FuelAvg5 = R(fuelMean, 2);
            view.VeAvg5Clear = R(EnergyMath.Average(EnergyMath.Recent(laps.Where(l => !l.Invalid), EnergyMath.Ve)), 2);
            if (fuelMean > 0 && s.FuelCapacity > 0) view.FuelFraction = R(fuelMean / s.FuelCapacity * 100, 2);
            var lastPair = laps.LastOrDefault(l => EnergyMath.Usable(l) && EnergyMath.Positive(EnergyMath.Fuel(l)) && EnergyMath.Positive(EnergyMath.Ve(l)));
            if (lastPair != null) view.RatioLastLap = R(lastPair.Fuel / lastPair.Energy, 3);
            view.RatioAvg5 = R(EnergyMath.Ratio(laps, out _), 3);

            // What is left to drive, in laps from where the car is: by laps when the race counts them, else by time
            // (the lap running when the clock ends is finished).
            double? left = null;
            if (maxLaps > 0 && maxLaps < 10000) left = Math.Max(0, maxLaps - s.LapsDone - fraction);
            else if (end > 0 && end < 1e6 && pace > 0)
            {
                double time = Math.Max(0, end - et), rest = (1 - fraction) * pace.Value;
                left = time <= rest ? 1 - fraction : 1 - fraction + Math.Ceiling((time - rest) / pace.Value);
                view.TimeLeft = R(time, 0);
            }
            if (s.Session >= 10 && s.Session <= 13)
                left = ProjectRaceLaps(b, s, EnergyMath.Pace(laps, false));
            view.LapsLeft = R(left, 2);

            if (veMean > 0 && s.Energy >= 0 && s.Energy <= 100)
            {
                view.VeLapsLeft = R(EnergyMath.Range(s.Energy, veMean), 2);
                if (left != null && vePlan > 0)
                {
                    double needed = left.Value * vePlan.Value;
                    view.VeNeeded = R(needed, 1);
                    // What to add, no more than the room left (100 %).
                    double room = Math.Max(0, 100 - s.Energy);
                    view.VeToRefill = R(Math.Min(Math.Max(0, needed - s.Energy), room), 1);
                    view.VeToRefillSafe = R(Math.Min(Math.Max(0, needed + vePlan.Value - s.Energy), room), 1);
                }
            }
            if (fuelMean > 0 && s.Fuel >= 0 && s.FuelCapacity > 0 && s.Fuel <= s.FuelCapacity)
            {
                view.FuelLapsLeft = R(EnergyMath.Range(s.Fuel, fuelMean), 2);
                if (left != null && fuelPlan > 0)
                {
                    double needed = left.Value * fuelPlan.Value, room = s.FuelCapacity > 0 ? Math.Max(0, s.FuelCapacity - s.Fuel) : double.MaxValue;
                    view.FuelNeeded = R(needed, 1);
                    view.FuelToRefill = R(Math.Min(Math.Max(0, needed - s.Fuel), room), 1);
                    view.FuelToRefillSafe = R(Math.Min(Math.Max(0, needed + fuelPlan.Value - s.Fuel), room), 1);
                }
            }
#else
            var ve = laps.Where(l => !l.Pit && l.Energy > 0).Select(l => l.Energy).ToList();
            var fuel = laps.Where(l => !l.Pit && l.Fuel > 0).Select(l => l.Fuel).ToList();
            view.VeLastLap = ve.Count > 0 ? R(ve.Last(), 2) : null;
            view.VeAvg5 = R(Mean(ve.Skip(Math.Max(0, ve.Count - 5))), 2);
            view.FuelLastLap = fuel.Count > 0 ? R(fuel.Last(), 2) : null;
            view.FuelAvg5 = R(Mean(fuel.Skip(Math.Max(0, fuel.Count - 5))), 2);
            var veClear = laps.Where(l => !l.Pit && !l.Invalid && l.Energy > 0).Select(l => l.Energy).ToList();
            view.VeAvg5Clear = R(Mean(veClear.Skip(Math.Max(0, veClear.Count - 5))), 2);
            if (view.FuelAvg5 > 0 && s.FuelCapacity > 0) view.FuelFraction = R(view.FuelAvg5 / s.FuelCapacity * 100, 2);
            if (view.VeLastLap > 0 && view.FuelLastLap > 0) view.RatioLastLap = R(view.FuelLastLap / view.VeLastLap, 3);
            if (view.VeAvg5 > 0 && view.FuelAvg5 > 0) view.RatioAvg5 = R(view.FuelAvg5 / view.VeAvg5, 3);

            // What is left to drive, in laps from where the car is: by laps when the race counts them, else by time
            // (the lap running when the clock ends is finished).
            double? left = null;
            if (maxLaps > 0 && maxLaps < 10000) left = Math.Max(0, maxLaps - s.LapsDone - fraction);
            else if (end > 0 && end < 1e6 && pace > 0)
            {
                double time = Math.Max(0, end - et), rest = (1 - fraction) * pace.Value;
                left = time <= rest ? 1 - fraction : 1 - fraction + Math.Ceiling((time - rest) / pace.Value);
                view.TimeLeft = R(time, 0);
            }
            view.LapsLeft = R(left, 2);

            if (view.VeAvg5 > 0)
            {
                view.VeLapsLeft = R(s.Energy / view.VeAvg5, 2);
                if (left != null)
                {
                    double needed = left.Value * view.VeAvg5.Value;
                    view.VeNeeded = R(needed, 1);
                    // What to add, no more than the room left (100 %).
                    double room = Math.Max(0, 100 - s.Energy);
                    view.VeToRefill = R(Math.Min(Math.Max(0, needed - s.Energy), room), 1);
                    view.VeToRefillSafe = R(Math.Min(Math.Max(0, needed + view.VeAvg5.Value - s.Energy), room), 1);
                }
            }
            if (view.FuelAvg5 > 0)
            {
                view.FuelLapsLeft = R(s.Fuel / view.FuelAvg5, 2);
                if (left != null)
                {
                    double needed = left.Value * view.FuelAvg5.Value, room = s.FuelCapacity > 0 ? Math.Max(0, s.FuelCapacity - s.Fuel) : double.MaxValue;
                    view.FuelNeeded = R(needed, 1);
                    view.FuelToRefill = R(Math.Min(Math.Max(0, needed - s.Fuel), room), 1);
                    view.FuelToRefillSafe = R(Math.Min(Math.Max(0, needed + view.FuelAvg5.Value - s.Fuel), room), 1);
                }
            }
#endif
#if EM_DEV
            if (left == 0) { view.FuelNeeded = view.FuelToRefill = view.FuelToRefillSafe = 0; if (CarCapabilities.Classify(s)==CarCapabilities.Family.Hypercar || CarCapabilities.Classify(s)==CarCapabilities.Family.Gt3 || veMean>0) view.VeNeeded=view.VeToRefill=view.VeToRefillSafe=0; }
#endif
            view.MustComeIn = DeckStop.MustComeIn(view.VeLapsLeft ?? view.FuelLapsLeft, fraction, left);
            var stop = session?.Stops?.LastOrDefault();
            view.LastStop = stop != null ? R(stop.Stationary, 1) : null;

            ReadMenu(view, menu, s, service);
            try { ReadApi(view, game, refuel, s); } catch (Exception failure) { Report.Error("Course.ReadApi", failure); }
            try { ReadMore(view, game, refuel, s, standings); } catch (Exception failure) { Report.Error("Course.ReadMore", failure); }
            view.Empty = false;
            View = view;
        }

        static double? N(JToken token) => token != null && (token.Type == JTokenType.Float || token.Type == JTokenType.Integer) ? (double)token : (double?)null;
        static string S(JToken token) { string text = token != null && token.Type != JTokenType.Null ? token.ToString().Trim() : ""; return text == "" ? null : text; }
        static double? Percent(JToken token) => R(N(token) * 100, 1);

        // What the game's API answered last (GameApi.cs, and the pit screen read once a minute): states, the game's
        // estimate of the stop, car condition, forecast, session settings, car, track and team.
        static void ReadApi(CourseView view, GameApi game, JObject refuel, Sample s)
        {
            var state = game?.State;
            if (state != null)
            {
                view.PitState = S(state["PitState"]) ?? view.PitState;
                view.MultiStintState = S(state["MultiStintState"]);
                view.PitEntryDist = R(N(state["PitEntryDist"]), 1);
                view.RaceFinished = (bool?)state["raceFinished"];
                view.Replay = (bool?)state["isReplayActive"];
                view.RainChance = N(state["closeestWeatherNode"]?["RainChance"]);
            }

            // The game's own estimate of the stop as set: ours stays when the game gives none.
            var estimate = game?.Estimate;
            if (estimate != null)
            {
                double? nativeTotal = N(estimate["total"]);
                if (nativeTotal >= 0 && nativeTotal <= 900)
                    view.NativeEstimateTotal = nativeTotal;
                view.EstimateTotal = R(view.NativeEstimateTotal, 1) ?? view.EstimateTotal;
                view.EstimateTyres = R(N(estimate["tires"]), 1);
                view.EstimateFuel = R(N(estimate["fuel"]), 1);
                view.EstimateVe = R(N(estimate["ve"]), 1);
                view.EstimateDriver = R(N(estimate["driverSwap"]), 1);
                view.EstimateBrakes = R(N(estimate["brakes"]), 1);
                view.EstimateDamage = R(N(estimate["damage"]), 1);
                view.EstimatePenalties = R(N(estimate["penalties"]), 1);
            }

            var condition = game?.Condition;
            if (condition != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    view.BrakeConditionRaw[i] = N(condition["brakeCondition"]?[i]);
                    view.SuspensionDamageRaw[i] = N(condition["suspensionDamage"]?[i]);
                    view.BrakeCondition[i] = Percent(condition["brakeCondition"]?[i]);
                    view.SuspensionDamage[i] = Percent(condition["suspensionDamage"]?[i]);
                }
                view.AeroDamageRaw = N(condition["vehicleDamage"]);
                view.AeroDamage = Percent(condition["vehicleDamage"]);
            }

            // The pit screen, read once a minute: energy in the game's units, battery, team, weather now.
            var fuel = refuel?["fuelInfo"];
            if (fuel != null)
            {
                view.VeRaw = N(fuel["currentVirtualEnergy"]);
                view.VeMax = N(fuel["maxVirtualEnergy"]);
                view.BatteryRaw = N(fuel["currentBattery"]);
                view.BatteryMax = N(fuel["maxBattery"]) > 0 ? N(fuel["maxBattery"]) : null;
                if (view.VeMax > 0 && view.VeLastLap > 0) view.VeLastLapRaw = R(view.VeLastLap / 100 * view.VeMax, 2);
            }
            view.Team = S(refuel?["teamInfo"]?["teamName"]);
            var weather = refuel?["currentWeather"];
            view.Humidity = Percent(weather?["humidity"]);
            view.Light = Percent(weather?["lightLevel"]);
            view.Raining = Percent(weather?["raining"]);
            // NeoRed's words for the wetness of the racing line.
            if (view.Wetness is double wet)
                view.WetnessText = wet < 1 ? "Dry" : wet < 10 ? "Damp" : wet < 30 ? "Slightly wet" : wet < 60 ? "Very wet" : "Extremely wet";

            var tyres = game?.Tyres;
            foreach (var compound in (tyres?["optimalCompoundConditions"]?["compounds"] as JArray) ?? new JArray())
            {
                double? ideal = N(compound["optimalTemperature"]);
                switch (((string)compound["type"] ?? "").ToLowerInvariant())
                {
                    case "soft": view.OptimalSoft = ideal; break;
                    case "medium": view.OptimalMedium = ideal; break;
                    case "hard": view.OptimalHard = ideal; break;
                    case "wet": view.OptimalWet = ideal; break;
                }
            }
            view.MaxTyres = (int?)N(tyres?["tireInventory"]?["maxAvailableTires"]);
            view.NewTyres = (int?)N(tyres?["tireInventory"]?["newTires"]);

            var car = game?.Loading?["selectedCar"];
            var track = game?.Loading?["trackInfo"];
            view.Engine = S(car?["engine"]);
            view.CarId = S(car?["id"]);
            view.Livery = S(car?["liveryName"]);
            view.Manufacturer = S(car?["manufacturer"]);
            view.Number = S(car?["number"]);
            view.Team = view.Team ?? S(car?["fullTeam"]);
            view.TeamHeadquarters = S(car?["teamHeadquarters"]);
            view.TeamFounded = S(car?["teamFounded"]);
            view.GrandPrix = S(track?["grandPrixName"]);
            view.Location = S(track?["location"]);
            view.OpeningYear = S(track?["openingYear"]);
            view.TrackLength = PitMenu.Number(S(track?["trackLength"]));
            view.TrackId = S(track?["id"]);
            view.Layout = S(track?["layoutName"]) ?? S(track?["sceneDesc"]);

            foreach (var (name, setting, number) in SessionSettings)
            {
                var value = game?.Settings?[setting];
                if (value != null) view.Session[name] = number ? (object)N(value["currentValue"]) : S(value["stringValue"]);
            }

            // The forecast of the session being driven: five nodes, at its start, 25, 50 and 75 % of it and its end. The
            // current one is the last passed.
            var info = game?.Info;
            string session = ((string)info?["session"] ?? "").ToUpperInvariant();
            string type = session.StartsWith("PRACTICE") ? "PRACTICE" : session.StartsWith("QUALIFY") ? "QUALIFY" : session.StartsWith("RACE") ? "RACE" : null;
            double? length = N(info?["maxTime"]), now = N(info?["currentEventTime"]) - (N(info?["startEventTime"]) ?? 0);
            if (length > 0 && length < 1e6)
            {
                view.LengthTime = R(length / 60, 0);
                view.Weather["Weather.CurrentSessionLengthMinutes"] = R(length / 60, 0);
                view.Weather["Weather.CurrentNodeDurationMinutes"] = R(length / 60 / 4, 0);
            }
            var nodes = type != null ? game?.Weather?[type] : null;
            if (nodes == null) return;
            foreach (string node in Nodes)
                foreach (string measure in Measures)
                {
                    view.Weather[$"Weather.{node}_{measure}"] = N(nodes[node]?[measure]?["currentValue"]);
                    view.Weather[$"Weather.{node}_{measure}Str"] = S(nodes[node]?[measure]?["stringValue"]);
                }
            if (!(length > 0 && length < 1e6 && now >= 0)) return;
            double progress = Math.Min(1, now.Value / length.Value);
            string current = Nodes[Math.Min(4, (int)(progress * 4))];
            view.Weather["Weather.CurrentNodeName"] = current;
            foreach (string measure in Measures)
            {
                view.Weather[$"Weather.CURRENTNODE_{measure}"] = view.Weather[$"Weather.{current}_{measure}"];
                view.Weather[$"Weather.CURRENTNODE_{measure}Str"] = view.Weather[$"Weather.{current}_{measure}Str"];
            }
            for (int i = 1; i < Nodes.Length; i++)
            {
                var left = TimeSpan.FromSeconds(Math.Max(0, length.Value * i / 4 - now.Value));
                view.Weather["Weather.TimeUntilSeconds_" + Nodes[i]] = left.TotalSeconds;
                view.Weather["Weather.TimeUntil_" + Nodes[i]] = $"{(int)left.TotalHours:00}:{left.Minutes:00}";
            }
        }

        // The game's live standings (penalties by kind, finish status), the setup screen
        // and the stop's length as NeoRed gives it (the game's estimate of the stop as set).
        static void ReadMore(CourseView view, GameApi game, JObject refuel, Sample s, Standings standings)
        {
            view.PlayerCar = standings?.Player?.VehicleName ?? s.Car;
            if (standings?.Player is Standings.Line me)
            {
                view.FinishStatus = me.FinishStatus;
                view.PenaltiesDT = me.DT;
                view.PenaltiesSG = me.SG;
                view.PenaltiesTime = me.Time;
                if (view.FinishStatus != null)
                {
                    view.DNF = view.FinishStatus == "FSTAT_DNF";
                    view.DQ = view.FinishStatus == "FSTAT_DQ";
                }
            }
            view.LastStop = view.EstimateTotal ?? R(N(refuel?["pitStopLength"]?["timeInSeconds"]), 1) ?? view.LastStop;

            var values = game?.Setup?["carSetup"]?["garageValues"];
            int? Value(string key) => values?[key] is JObject item && (bool?)item["available"] != false ? (int?)N(item["value"]) : null;
            view.BrakePressure = Value("VM_BRAKE_PRESSURE");
            view.Mixture = Value("VM_ENGINE_MIXTURE");
            view.RegenLevel = s.RegenSettingLevel;

        }

        // The pit menu as set, and how long the stop it asks would last with the game's service times: the jobs done
        // during the refuelling (« …Along » = 1) overlap, the others add up.
        static void ReadMenu(CourseView view, PitMenu menu, Sample s, ServiceTimes service)
        {
            var items = menu?.Items;
            if (items == null || items.Count == 0) return;
            MenuItem Find(Func<string, bool> match) => items.FirstOrDefault(item => match(item.Name));
            var veItem = Find(n => n.Contains("VIRTUAL ENERGY"));
            var ratioItem = Find(n => n.Contains("FUEL RATIO"));
            var fuelItem = Find(n => n == "FUEL" || (n.StartsWith("FUEL") && !n.Contains("RATIO")));
            var repairItem = Find(n => n.Contains("DAMAGE"));
            var brakesItem = Find(n => n.Contains("BRAKES") && !n.Contains("DUCT"));
            var driverItem = Find(n => n.Contains("DRIVER"));
            view.MenuVe = veItem?.Text;
            view.MenuFuel = fuelItem?.Text;
            view.MenuRepair = repairItem?.Text;
            view.MenuBrakes = brakesItem?.Text;
            view.MenuDriver = driverItem?.Text;
            view.MenuWing = Find(n => n.Contains("WING"))?.Text;
            view.MenuGrille = Find(n => n.Contains("GRILLE"))?.Text;
            view.MenuAll = string.Join(" · ", items.Select(item => item.Name + " " + item.Text));
            // The same as numbers (« 75l/36 laps » → 75, « 55% » → 55), and the choice made where it is yes or no.
            view.MenuFuelNumber = PitMenu.Number(fuelItem?.Text);
            view.MenuVeNumber = PitMenu.Number(veItem?.Text);
            view.MenuRatioNumber = PitMenu.Number(ratioItem?.Text);
            view.MenuRepairIndex = repairItem?.Index;
            view.MenuBrakesIndex = brakesItem?.Index;
            view.MenuFrontDuct = Find(n => n.StartsWith("F") && n.Contains("DUCT"))?.Text;
            view.MenuRearDuct = Find(n => n.StartsWith("R") && n.Contains("DUCT"))?.Text;
            var stopGo = Find(n => n.Contains("STOP"));
            view.MenuStopGo = stopGo?.Text;
            view.MenuStopGoIndex = stopGo?.Index;
            int changed = 0;
            for (int i = 0; i < 4; i++)
            {
                string c = Corners[i];
                var tyre = Find(n => n.StartsWith(c + " TIRE") || n.StartsWith(c + " TYRE"));
                view.MenuTyre[i] = tyre?.Text;
                // NeoRed's « NoChange », else the compound the game names (« Medium », « Wet »).
                view.MenuTyreType[i] = tyre == null ? null : tyre.Index == 0 ? "NoChange" : tyre.Type ?? tyre.Text;
                view.MenuPressure[i] = Find(n => n.StartsWith(c) && n.Contains("PRESS"))?.Text;
                view.MenuPressureKpa[i] = PitMenu.Number(view.MenuPressure[i]);
                // To check in game: the first choice of a wheel's line is « no change ».
                if (tyre != null && tyre.Index > 0) changed++;
            }

            if (service == null) return;
            double along = 0, after = 0;
            void Job(double? time, double? flag, Action<double> show)
            {
                if (time == null || time <= 0) return;
                show(Math.Round(time.Value, 1));
                if (flag == 1) along = Math.Max(along, time.Value); else after += time.Value;
            }
            // Energy or fuel to reach the level asked (the menu gives the level for energy, the litres to add for fuel).
            double? veTarget = PitMenu.Number(veItem?.Text);
            if (veTarget != null && service.EnergyRate > 0 && veTarget > s.Energy)
            {
                double time = (veTarget.Value - s.Energy) / service.EnergyRate.Value + (service.Connect ?? 0);
                view.EstimateVe = Math.Round(time, 1);
                along = Math.Max(along, time);
            }
            else if (veTarget == null && service.FuelRate > 0 && PitMenu.Number(fuelItem?.Text) is double litres && litres > 0)
            {
                double time = litres / service.FuelRate.Value + (service.Connect ?? 0);
                view.EstimateFuel = Math.Round(time, 1);
                along = Math.Max(along, time);
            }
            if (changed == 4) Job(service.Tyres4, service.TyresAlong, t => view.EstimateTyres = t);
            else if (changed > 0) Job(service.Tyres2, service.TyresAlong, t => view.EstimateTyres = t);
            if (brakesItem != null && brakesItem.Index > 0) Job(service.Brakes, service.BrakesAlong, t => view.EstimateBrakes = t);
            if (driverItem != null && driverItem.Index > 0) Job(service.Driver, service.DriverAlong, t => view.EstimateDriver = t);
            if (repairItem != null && repairItem.Index > 0 && s.Damage > 0) Job(service.Repair, service.RepairAlong, t => view.EstimateDamage = t);
            view.EstimateTotal = Math.Round(along + after, 1);
        }
    }

    // The game's answers we do not read yet (pit stop estimate, car condition, weather forecast, game state, setup
    // screen), written once per SimHub run on the pilot's PC: sent to us, they show their exact format before we use them.
    public static class ApiSamples
    {
        static readonly string[] Paths =
        {
            "strategy/pitstop-estimate", "strategy/usage", "garage/getVehicleCondition", "sessions/weather", "sessions/GetGameState",
            "garage/PitMenu/receivePitMenu", "garage/UIScreen/CarSetupOverview", "watch/sessionInfo", "watch/standings"
        };
        static readonly HashSet<string> done = new HashSet<string>();
        static int busy;

        // tag: when it was taken (« piste », « stands »), kept in the file name. Never throws.
        public static void Take(string home, string tag)
        {
            if (done.Contains(tag) || System.Threading.Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                done.Add(tag);
                string folder = Path.Combine(home, "api");
                Directory.CreateDirectory(folder);
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
                    foreach (var path in Paths)
                    {
                        try
                        {
                            Perf.Api("http://localhost:6397/rest/" + path);
                            string answer = client.GetStringAsync("http://localhost:6397/rest/" + path).GetAwaiter().GetResult();
                            File.WriteAllText(Path.Combine(folder, tag + "-" + path.Replace('/', '-') + ".json"), answer);
                        }
                        catch { }
                    }
            }
            catch { }
            finally { busy = 0; }
        }
    }
}
