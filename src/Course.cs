// Chiffres de course pour les tableaux de bord : ce qu'un dash LMU prend d'habitude au plugin NeoRed (énergie et carburant
// jusqu'à l'arrivée, à remettre, tours restants, positions dans la classe, menu des stands, durée de l'arrêt, pénalités,
// pneus, état de la voiture, météo), calculé ici depuis la même copie de la mémoire du jeu et le menu des stands de l'API
// locale. Publiés en propriétés SimHub sous les mêmes noms que NeoRed (EnduranceManagerPlugin.Energy.VE.Current_%…),
// pour qu'un dash passe de l'un à l'autre en changeant seulement le préfixe (« Convertir un dash NeoRed.ps1 »).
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
            catch { }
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
        public string TrackFileName, SegmentName, SegmentNumber;
        public int? Corners;
        public double? TimeDriveThrough, TimeStopGo, TimePitStop, Redline;
        public int? BrakePressure, Mixture, RegenLevel;
        // Weather.* (forecast nodes of the session, the current one, time until each) and Session.* (its settings).
        public Dictionary<string, object> Weather = new Dictionary<string, object>(), Session = new Dictionary<string, object>();
        public bool InPits, InGarage;
        public double? LastStop;
        public string MenuFuel, MenuVe, MenuRatio, MenuRepair, MenuBrakes, MenuDriver, MenuWing, MenuGrille, MenuAll;
        public string[] MenuTyre = new string[4], MenuPressure = new string[4];
        public double? EstimateTotal, EstimateTyres, EstimateFuel, EstimateVe, EstimateDriver, EstimateBrakes, EstimateDamage;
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
        // NeoRed's names for the session settings (rest/sessions): the game's setting, and its number rather than its text.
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

        // Every property, its name (as NeoRed's) and how it reads the view. Plugin.cs attaches them all.
        static readonly Dictionary<string, string> CanonicalNames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Energy.VE.Current_%"] = "Course.Energie.VE.Restante_Pct",
            ["Energy.VE.PerLastLap_%"] = "Course.Energie.VE.ConsommationDernierTour_Pct",
            ["Energy.VE.PerLast5Lap_%"] = "Course.Energie.VE.ConsommationMoyenne5Tours_Pct",
            ["Energy.VE.FractionPerLap_%"] = "Course.Energie.VE.ConsommationMoyenne5Tours_Pct",
            ["Energy.VE.Computed_RemainLaps"] = "Course.Strategie.VE.AutonomieTours",
            ["Energy.VE.NeededUntilEnd_%"] = "Course.Strategie.VE.NecessaireArrivee_Pct",
            ["Energy.VE.toRefill_%"] = "Course.Strategie.VE.AAjouter_Pct",
            ["Energy.VE.toRefill_safe_%"] = "Course.Strategie.VE.AAjouterAvecMarge_Pct",
            ["Energy.Fuel.Current_L"] = "Course.Energie.Carburant.Restant_L",
            ["Energy.Fuel.Max_L"] = "Course.Energie.Carburant.Capacite_L",
            ["Energy.Fuel.PerLastLap_L"] = "Course.Energie.Carburant.ConsommationDernierTour_L",
            ["Energy.Fuel.LiterPerLap_Average"] = "Course.Energie.Carburant.ConsommationMoyenne5Tours_L",
            ["Energy.Fuel.Computed_RemainLaps"] = "Course.Strategie.Carburant.AutonomieTours",
            ["Energy.Fuel.NeededUntilEnd_L"] = "Course.Strategie.Carburant.NecessaireArrivee_L",
            ["Energy.Fuel.toRefill_L"] = "Course.Strategie.Carburant.AAjouter_L",
            ["Energy.Fuel.toRefill_safe_L"] = "Course.Strategie.Carburant.AAjouterAvecMarge_L",
            ["Energy.ComputedFuelRatio_LastLap"] = "Course.Energie.RatioCarburantVE.DernierTour_LParPointPct",
            ["Energy.ComputedFuelRatio_PerLast5Lap"] = "Course.Energie.RatioCarburantVE.Moyenne5Tours_LParPointPct",
            ["GameInfos.Computed_RemainLaps"] = "Course.Strategie.ToursRestantsEstimes",
            ["GameInfos.TimeLeft_s"] = "Course.Seance.TempsRestant_s",
            ["GameInfos.Average_10LastLapsTime"] = "Course.Chronometrage.Moyenne10Tours_s",
            ["GameInfos.LastLapTime"] = "Course.Chronometrage.DernierTour_s",
            ["GameInfos.BestLapTime"] = "Course.Chronometrage.MeilleurTour_s",
            ["GameInfos.PosOverall"] = "Course.Classement.PositionGenerale",
            ["GameInfos.PosInClass"] = "Course.Classement.PositionCategorie",
            ["GameInfos.CarsInClass"] = "Course.Classement.NombreVoituresCategorie",
            ["GameInfos.GapToFirstInClassTime"] = "Course.Classement.EcartLeaderCategorie_s",
            ["GameInfos.GapToFirstInClassLaps"] = "Course.Classement.EcartLeaderCategorie_Tours",
            ["GameInfos.GapToAheadInClassTime"] = "Course.Classement.EcartPrecedentCategorie_s",
            ["GameInfos.PitState"] = "Course.Stands.EtatTexte",
            ["GameInfos.MultiStintState"] = "Course.Relais.EtatMultipleTexte",
            ["GameInfos.PitEntryDist"] = "Course.Stands.EntreePositionTour_m",
            ["GameInfos.RaceFinished"] = "Course.Seance.CourseTerminee",
            ["GameInfos.isReplayActive"] = "Course.Seance.ReplayActif",
            ["GameInfos.LengthTime"] = "Course.Seance.Duree_min",
            ["GameInfos.GapToLastInClassLaps"] = "Course.Classement.EcartDernierCategorie_Tours",
            ["GameInfos.GapToLastInClassTime"] = "Course.Classement.EcartDernierCategorie_s",
            ["Pit.MaxAvailableTires"] = "Course.Pneus.AllocationMaximum",
            ["Pit.NewTires"] = "Course.Pneus.NombreNeufsDisponibles",
            ["Energy.VE.Current"] = "Course.Energie.VE.RestanteUniteJeu",
            ["Energy.VE.Max"] = "Course.Energie.VE.CapaciteUniteJeu",
            ["Energy.VE.PerLastLap"] = "Course.Energie.VE.ConsommationDernierTourUniteJeu",
            ["Energy.VE.PerLast5ClearLap_%"] = "Course.Energie.VE.ConsommationMoyenne5ToursClairs_Pct",
            ["Energy.Batt.Current"] = "Course.Energie.Batterie.ChargeUniteJeu",
            ["Energy.Batt.Max"] = "Course.Energie.Batterie.CapaciteUniteJeu",
            ["Energy.Fuel.FractionPerLap_%"] = "Course.Energie.Carburant.ConsommationMoyenne5ToursPartReservoir_Pct",
            ["PitMenu.Fuel"] = "Course.Stands.Menu.Carburant.ValeurAffichee",
            ["PitMenu.Virtual_Energy"] = "Course.Stands.Menu.VE.ValeurAffichee",
            ["PitMenu.RepairDamage"] = "Course.Stands.Menu.Reparation.Index",
            ["PitMenu.BrakesReplace"] = "Course.Stands.Menu.RemplacementFreins.Index",
            ["PitMenu.BrakesFrontDuct"] = "Course.Stands.Menu.ConduitFreinAvant.Texte",
            ["PitMenu.BrakesRearDuct"] = "Course.Stands.Menu.ConduitFreinArriere.Texte",
            ["PitStopEstimate.Penalties"] = "Course.Stands.Estimation.Penalites_s",
            ["VehicleCondition.VehicleDamage_(Aero)"] = "Course.Degats.Aerodynamique.ValeurHistoriqueX100",
            ["Tyre.OptimalCompoundTemp_Soft"] = "Course.Pneus.Gomme.Tendre.TemperatureOptimaleBrute",
            ["Tyre.OptimalCompoundTemp_Medium"] = "Course.Pneus.Gomme.Medium.TemperatureOptimaleBrute",
            ["Tyre.OptimalCompoundTemp_Hard"] = "Course.Pneus.Gomme.Dure.TemperatureOptimaleBrute",
            ["Tyre.OptimalCompoundTemp_Wet"] = "Course.Pneus.Gomme.Pluie.TemperatureOptimaleBrute",
            ["TrackInfos.GrandPrixName"] = "Course.Piste.NomGrandPrix",
            ["TrackInfos.Location"] = "Course.Piste.Localisation",
            ["TrackInfos.OpeningYear"] = "Course.Piste.AnneeOuvertureTexte",
            ["TrackInfos.Length"] = "Course.Piste.LongueurValeurAPI",
            ["TrackInfos.Id"] = "Course.Piste.Identifiant",
            ["TrackInfos.Layout"] = "Course.Piste.Configuration",
            ["VehicleInfos.Engine"] = "Course.Voiture.Moteur.Description",
            ["VehicleInfos.Id"] = "Course.Voiture.Identifiant",
            ["VehicleInfos.LiveryName"] = "Course.Voiture.Livree",
            ["VehicleInfos.Manufacturer"] = "Course.Voiture.Constructeur",
            ["VehicleInfos.Number"] = "Course.Voiture.Numero",
            ["TeamInfos.TeamName"] = "Course.Equipe.Nom",
            ["TeamInfos.TeamHeadquarters"] = "Course.Equipe.Siege",
            ["TeamInfos.TeamFounded"] = "Course.Equipe.AnneeCreationTexte",
            ["WeatherInfos.Current.Humidity_%"] = "Course.Meteo.Actuelle.HumiditeValeurX100",
            ["WeatherInfos.Current.LightLevel_%"] = "Course.Meteo.Actuelle.LuminositeValeurX100",
            ["WeatherInfos.Current.Raining_%"] = "Course.Meteo.Actuelle.PluieValeurX100",
            ["WeatherInfos.RainChance_%"] = "Course.Meteo.Actuelle.ProbabilitePluieBrute",
            ["WeatherInfos.Track.Wetness_Text"] = "Course.Piste.HumiditeTexte",
            ["PluginVersion"] = "Course.Diagnostic.VersionPlugin",
            ["Race.Player.FinishStatus"] = "Course.Seance.StatutArrivee",
            ["Race.Player.Penalties.DT"] = "Course.Penalites.DriveThrough.Nombre",
            ["Race.Player.Penalties.SG"] = "Course.Penalites.StopAndGo.Nombre",
            ["Race.Player.Penalties.TIME"] = "Course.Penalites.Temps.ValeurBrute",
            ["Race.Player.vehicleName"] = "Course.Voiture.NomClassement",
            ["GameInfos.isDNF"] = "Course.Seance.Abandon",
            ["GameInfos.isDQ"] = "Course.Seance.Disqualification",
            ["Pit.StopAndGo"] = "Course.Stands.Menu.StopAndGo.Texte",
            ["Pit.StopAndGo_Value"] = "Course.Stands.Menu.StopAndGo.Index",
            ["Track.Name"] = "Course.Piste.NomFichier",
            ["Track.Corners"] = "Course.Piste.NombreVirages",
            ["Track.SegmentName"] = "Course.Piste.Segment.Nom",
            ["Track.SegmentNumber"] = "Course.Piste.Segment.NumeroTexte",
            ["Track.Time.DriveThrough"] = "Course.Stands.TempsReference.DriveThrough",
            ["Track.Time.StopAndGo"] = "Course.Stands.TempsReference.StopAndGo",
            ["Track.Time.PitStop"] = "Course.Stands.TempsReference.Arret",
            ["Redline.PerGear"] = "Course.Moteur.RegimeLimiteRapport_tr_min",
            ["Extended.VM_BRAKE_PRESSURE"] = "Course.Electronique.PressionFrein.Niveau",
            ["Extended.VM_ENGINE_MIXTURE"] = "Course.Electronique.MelangeMoteur.Niveau",
            ["Extended.VM_REGEN_LEVEL"] = "Course.Electronique.Hybride.RechargeNiveau",
            ["FuelRatio"] = "Course.Stands.Menu.Ratio.ValeurAffichee",
            ["Energy.Fuel.LiterPerLap"] = "Course.Energie.Carburant.ConsommationDernierTour_L",
            ["PitMenu.ReplaceBrakes"] = "Course.Stands.Menu.RemplacementFreins.Index",
            ["GameInfos.InPits"] = "Course.Stands.DansLesStands",
            ["GameInfos.InGarage"] = "Course.Stands.DansLeGarage",
            ["Pit.Stops"] = "Course.Stands.NombreArrets",
            ["Pit.StopLength"] = "Course.Stands.DureeHistoriqueOuEstimee_s",
            ["Race.Player.Penalties"] = "Course.Penalites.NombreEnCours",
            ["PitMenu.Fuel_Text"] = "Course.Stands.Menu.Carburant.Texte",
            ["PitMenu.Virtual_Energy_Text"] = "Course.Stands.Menu.VE.Texte",
            ["PitMenu.FuelRatio"] = "Course.Stands.Menu.Ratio.ValeurAffichee",
            ["PitMenu.RepairDamage_Text"] = "Course.Stands.Menu.Reparation.Texte",
            ["PitMenu.BrakesReplace_Text"] = "Course.Stands.Menu.RemplacementFreins.Texte",
            ["PitMenu.Driver_Text"] = "Course.Stands.Menu.Pilote.Texte",
            ["PitMenu.Wing"] = "Course.Stands.Menu.Aileron.Texte",
            ["PitMenu.Grille"] = "Course.Stands.Menu.Grille.Texte",
            ["PitMenu.All_Text"] = "Course.Stands.Menu.ResumeTexte",
            ["PitStopEstimate.Total"] = "Course.Stands.Estimation.Total_s",
            ["PitStopEstimate.Tires"] = "Course.Stands.Estimation.Pneus_s",
            ["PitStopEstimate.Fuel"] = "Course.Stands.Estimation.Carburant_s",
            ["PitStopEstimate.VE"] = "Course.Stands.Estimation.VE_s",
            ["PitStopEstimate.DriverSwap"] = "Course.Stands.Estimation.ChangementPilote_s",
            ["PitStopEstimate.Brakes"] = "Course.Stands.Estimation.Freins_s",
            ["PitStopEstimate.Damage"] = "Course.Stands.Estimation.Reparations_s",
            ["VehicleCondition.Damage_%"] = "Course.Degats.Carrosserie.IndiceGlobalHistorique_Pct",
            ["VehicleCondition.WaterTemp"] = "Course.Moteur.TemperatureEau_C",
            ["VehicleCondition.OilTemp"] = "Course.Moteur.TemperatureHuile_C",
            ["WeatherInfos.Current.AmbientTemp"] = "Course.Meteo.TemperatureAir_C",
            ["WeatherInfos.Track.Temp"] = "Course.Piste.Temperature_C",
            ["WeatherInfos.Current.RainIntensity_%"] = "Course.Meteo.IntensitePluie_Pct",
            ["WeatherInfos.Track.Wetness_%"] = "Course.Piste.Humidite_Pct",
            ["Extended.VM_BRAKE_BALANCE"] = "Course.Electronique.RepartitionFreinage.Avant_Pct",
            ["Extended.VM_TRACTIONCONTROLMAP"] = "Course.Electronique.TractionControl.Niveau",
            ["Extended.VM_TRACTIONCONTROLSLIPANGLEMAP"] = "Course.Electronique.TractionControl.Glissement",
            ["Extended.VM_TRACTIONCONTROLPOWERCUTMAP"] = "Course.Electronique.TractionControl.Coupure",
            ["Extended.VM_ANTILOCKBRAKESYSTEMMAP"] = "Course.Electronique.ABS.Niveau",
            ["Extended.VM_ELECTRIC_MOTOR_MAP"] = "Course.Electronique.Cartographie.Niveau",
            ["Extended.VM_BRAKE_MIGRATION"] = "Course.Electronique.MigrationFreinage.Niveau",
            ["Extended.VM_FRONT_ANTISWAY"] = "Course.Electronique.Antiroulis.Avant",
            ["Extended.VM_REAR_ANTISWAY"] = "Course.Electronique.Antiroulis.Arriere",
            ["Extended.TC_Text"] = "Course.Electronique.TractionControl.NiveauTexte",
            ["Extended.ABS_Text"] = "Course.Electronique.ABS.NiveauTexte",
            ["Extended.MotorMap_Text"] = "Course.Electronique.Cartographie.Texte",
            ["Extended.Migration_Text"] = "Course.Electronique.MigrationFreinage.Texte",
            ["Energy.Batt.Current_%"] = "Course.Energie.Batterie.Charge_Pct",
            ["Energy.Regen_kW"] = "Course.Electronique.Hybride.Recharge_kW",
            ["GameInfos.GapCarAhead"] = "Course.Classement.EcartDevant_s",
            ["GameInfos.GapCarBehind"] = "Course.Classement.EcartDerriere_s",
            ["GameInfos.DeltaBest"] = "Course.Chronometrage.DeltaMeilleur_s",
            ["GameInfos.TimeOfDay"] = "Course.Seance.HeureJeu_s",
            ["Race.Player.TrackLimitsPoints"] = "Course.Penalites.LimitesPiste.Points",
            ["WeatherInfos.Current.CloudCoverage_%"] = "Course.Meteo.Nuages.NiveauBrut",
            ["VehicleInfos.Name"] = "Course.Voiture.Modele",
            ["VehicleInfos.Class"] = "Course.Voiture.Categorie",
            ["TrackInfos.Name"] = "Course.Piste.Nom",
            ["TeamInfos.Driver"] = "Course.Voiture.Pilote",
            ["PitMenu.Tyre.FL_TyreChange_Name"] = "Course.Stands.Menu.Pneus.AVG.ChangementTexte",
            ["PitMenu.Tyre.FL_Tyre_NewPressure_kPa_Text"] = "Course.Stands.Menu.Pneus.AVG.PressionTexte",
            ["Tyre.FL_TyreCompound_Name"] = "Course.Pneus.AVG.Gomme",
            ["Tyre.FL_TyrePressure_kPa"] = "Course.Pneus.AVG.Pression_kPa",
            ["Tyre.FL_TyrePressure_Bar"] = "Course.Pneus.AVG.Pression_bar",
            ["Tyre.FL_TyrePressure_Psi"] = "Course.Pneus.AVG.Pression_psi",
            ["PitMenu.Tyre.FL_TyreChange_Type"] = "Course.Stands.Menu.Pneus.AVG.ChangementType",
            ["PitMenu.Tyre.FL_Tyre_NewPressure_kPa"] = "Course.Stands.Menu.Pneus.AVG.Pression_kPa",
            ["PitMenu.Tyre.FL_Tyre_NewPressure_Bar"] = "Course.Stands.Menu.Pneus.AVG.Pression_bar",
            ["PitMenu.Tyre.FL_Tyre_NewPressure_Psi"] = "Course.Stands.Menu.Pneus.AVG.Pression_psi",
            ["VehicleCondition.FL_BrakeCondition"] = "Course.Freins.AVG.EtatValeurHistoriqueX100",
            ["VehicleCondition.FL_SuspensionDamage"] = "Course.Degats.Suspension.AVG.ValeurHistoriqueX100",
            ["Tyre.FL_TyreTemp_C"] = "Course.Pneus.AVG.Temperature_C",
            ["Tyre.FL_TyreLeft_%"] = "Course.Pneus.AVG.GommeRestante_Pct",
            ["VehicleCondition.FL_BrakeTemp_C"] = "Course.Freins.AVG.Temperature_C",
            ["PitMenu.Tyre.FR_TyreChange_Name"] = "Course.Stands.Menu.Pneus.AVD.ChangementTexte",
            ["PitMenu.Tyre.FR_Tyre_NewPressure_kPa_Text"] = "Course.Stands.Menu.Pneus.AVD.PressionTexte",
            ["Tyre.FR_TyreCompound_Name"] = "Course.Pneus.AVD.Gomme",
            ["Tyre.FR_TyrePressure_kPa"] = "Course.Pneus.AVD.Pression_kPa",
            ["Tyre.FR_TyrePressure_Bar"] = "Course.Pneus.AVD.Pression_bar",
            ["Tyre.FR_TyrePressure_Psi"] = "Course.Pneus.AVD.Pression_psi",
            ["PitMenu.Tyre.FR_TyreChange_Type"] = "Course.Stands.Menu.Pneus.AVD.ChangementType",
            ["PitMenu.Tyre.FR_Tyre_NewPressure_kPa"] = "Course.Stands.Menu.Pneus.AVD.Pression_kPa",
            ["PitMenu.Tyre.FR_Tyre_NewPressure_Bar"] = "Course.Stands.Menu.Pneus.AVD.Pression_bar",
            ["PitMenu.Tyre.FR_Tyre_NewPressure_Psi"] = "Course.Stands.Menu.Pneus.AVD.Pression_psi",
            ["VehicleCondition.FR_BrakeCondition"] = "Course.Freins.AVD.EtatValeurHistoriqueX100",
            ["VehicleCondition.FR_SuspensionDamage"] = "Course.Degats.Suspension.AVD.ValeurHistoriqueX100",
            ["Tyre.FR_TyreTemp_C"] = "Course.Pneus.AVD.Temperature_C",
            ["Tyre.FR_TyreLeft_%"] = "Course.Pneus.AVD.GommeRestante_Pct",
            ["VehicleCondition.FR_BrakeTemp_C"] = "Course.Freins.AVD.Temperature_C",
            ["PitMenu.Tyre.RL_TyreChange_Name"] = "Course.Stands.Menu.Pneus.ARG.ChangementTexte",
            ["PitMenu.Tyre.RL_Tyre_NewPressure_kPa_Text"] = "Course.Stands.Menu.Pneus.ARG.PressionTexte",
            ["Tyre.RL_TyreCompound_Name"] = "Course.Pneus.ARG.Gomme",
            ["Tyre.RL_TyrePressure_kPa"] = "Course.Pneus.ARG.Pression_kPa",
            ["Tyre.RL_TyrePressure_Bar"] = "Course.Pneus.ARG.Pression_bar",
            ["Tyre.RL_TyrePressure_Psi"] = "Course.Pneus.ARG.Pression_psi",
            ["PitMenu.Tyre.RL_TyreChange_Type"] = "Course.Stands.Menu.Pneus.ARG.ChangementType",
            ["PitMenu.Tyre.RL_Tyre_NewPressure_kPa"] = "Course.Stands.Menu.Pneus.ARG.Pression_kPa",
            ["PitMenu.Tyre.RL_Tyre_NewPressure_Bar"] = "Course.Stands.Menu.Pneus.ARG.Pression_bar",
            ["PitMenu.Tyre.RL_Tyre_NewPressure_Psi"] = "Course.Stands.Menu.Pneus.ARG.Pression_psi",
            ["VehicleCondition.RL_BrakeCondition"] = "Course.Freins.ARG.EtatValeurHistoriqueX100",
            ["VehicleCondition.RL_SuspensionDamage"] = "Course.Degats.Suspension.ARG.ValeurHistoriqueX100",
            ["Tyre.RL_TyreTemp_C"] = "Course.Pneus.ARG.Temperature_C",
            ["Tyre.RL_TyreLeft_%"] = "Course.Pneus.ARG.GommeRestante_Pct",
            ["VehicleCondition.RL_BrakeTemp_C"] = "Course.Freins.ARG.Temperature_C",
            ["PitMenu.Tyre.RR_TyreChange_Name"] = "Course.Stands.Menu.Pneus.ARD.ChangementTexte",
            ["PitMenu.Tyre.RR_Tyre_NewPressure_kPa_Text"] = "Course.Stands.Menu.Pneus.ARD.PressionTexte",
            ["Tyre.RR_TyreCompound_Name"] = "Course.Pneus.ARD.Gomme",
            ["Tyre.RR_TyrePressure_kPa"] = "Course.Pneus.ARD.Pression_kPa",
            ["Tyre.RR_TyrePressure_Bar"] = "Course.Pneus.ARD.Pression_bar",
            ["Tyre.RR_TyrePressure_Psi"] = "Course.Pneus.ARD.Pression_psi",
            ["PitMenu.Tyre.RR_TyreChange_Type"] = "Course.Stands.Menu.Pneus.ARD.ChangementType",
            ["PitMenu.Tyre.RR_Tyre_NewPressure_kPa"] = "Course.Stands.Menu.Pneus.ARD.Pression_kPa",
            ["PitMenu.Tyre.RR_Tyre_NewPressure_Bar"] = "Course.Stands.Menu.Pneus.ARD.Pression_bar",
            ["PitMenu.Tyre.RR_Tyre_NewPressure_Psi"] = "Course.Stands.Menu.Pneus.ARD.Pression_psi",
            ["VehicleCondition.RR_BrakeCondition"] = "Course.Freins.ARD.EtatValeurHistoriqueX100",
            ["VehicleCondition.RR_SuspensionDamage"] = "Course.Degats.Suspension.ARD.ValeurHistoriqueX100",
            ["Tyre.RR_TyreTemp_C"] = "Course.Pneus.ARD.Temperature_C",
            ["Tyre.RR_TyreLeft_%"] = "Course.Pneus.ARD.GommeRestante_Pct",
            ["VehicleCondition.RR_BrakeTemp_C"] = "Course.Freins.ARD.Temperature_C",
            ["Weather.START_WNV_TEMPERATURE"] = "Course.Meteo.Previsions.Debut.TemperatureCodeBrut",
            ["Weather.START_WNV_TEMPERATUREStr"] = "Course.Meteo.Previsions.Debut.TemperatureTexte",
            ["Weather.START_WNV_RAIN_CHANCE"] = "Course.Meteo.Previsions.Debut.ProbabilitePluieCodeBrut",
            ["Weather.START_WNV_RAIN_CHANCEStr"] = "Course.Meteo.Previsions.Debut.ProbabilitePluieTexte",
            ["Weather.START_WNV_SKY"] = "Course.Meteo.Previsions.Debut.CielCodeBrut",
            ["Weather.START_WNV_SKYStr"] = "Course.Meteo.Previsions.Debut.CielTexte",
            ["Weather.START_WNV_HUMIDITY"] = "Course.Meteo.Previsions.Debut.HumiditeCodeBrut",
            ["Weather.START_WNV_HUMIDITYStr"] = "Course.Meteo.Previsions.Debut.HumiditeTexte",
            ["Weather.START_WNV_WINDSPEED"] = "Course.Meteo.Previsions.Debut.VitesseVentCodeBrut",
            ["Weather.START_WNV_WINDSPEEDStr"] = "Course.Meteo.Previsions.Debut.VitesseVentTexte",
            ["Weather.START_WNV_WINDDIRECTION"] = "Course.Meteo.Previsions.Debut.DirectionVentCodeBrut",
            ["Weather.START_WNV_WINDDIRECTIONStr"] = "Course.Meteo.Previsions.Debut.DirectionVentTexte",
            ["Weather.NODE_25_WNV_TEMPERATURE"] = "Course.Meteo.Previsions.Quart1.TemperatureCodeBrut",
            ["Weather.NODE_25_WNV_TEMPERATUREStr"] = "Course.Meteo.Previsions.Quart1.TemperatureTexte",
            ["Weather.NODE_25_WNV_RAIN_CHANCE"] = "Course.Meteo.Previsions.Quart1.ProbabilitePluieCodeBrut",
            ["Weather.NODE_25_WNV_RAIN_CHANCEStr"] = "Course.Meteo.Previsions.Quart1.ProbabilitePluieTexte",
            ["Weather.NODE_25_WNV_SKY"] = "Course.Meteo.Previsions.Quart1.CielCodeBrut",
            ["Weather.NODE_25_WNV_SKYStr"] = "Course.Meteo.Previsions.Quart1.CielTexte",
            ["Weather.NODE_25_WNV_HUMIDITY"] = "Course.Meteo.Previsions.Quart1.HumiditeCodeBrut",
            ["Weather.NODE_25_WNV_HUMIDITYStr"] = "Course.Meteo.Previsions.Quart1.HumiditeTexte",
            ["Weather.NODE_25_WNV_WINDSPEED"] = "Course.Meteo.Previsions.Quart1.VitesseVentCodeBrut",
            ["Weather.NODE_25_WNV_WINDSPEEDStr"] = "Course.Meteo.Previsions.Quart1.VitesseVentTexte",
            ["Weather.NODE_25_WNV_WINDDIRECTION"] = "Course.Meteo.Previsions.Quart1.DirectionVentCodeBrut",
            ["Weather.NODE_25_WNV_WINDDIRECTIONStr"] = "Course.Meteo.Previsions.Quart1.DirectionVentTexte",
            ["Weather.NODE_50_WNV_TEMPERATURE"] = "Course.Meteo.Previsions.MiSeance.TemperatureCodeBrut",
            ["Weather.NODE_50_WNV_TEMPERATUREStr"] = "Course.Meteo.Previsions.MiSeance.TemperatureTexte",
            ["Weather.NODE_50_WNV_RAIN_CHANCE"] = "Course.Meteo.Previsions.MiSeance.ProbabilitePluieCodeBrut",
            ["Weather.NODE_50_WNV_RAIN_CHANCEStr"] = "Course.Meteo.Previsions.MiSeance.ProbabilitePluieTexte",
            ["Weather.NODE_50_WNV_SKY"] = "Course.Meteo.Previsions.MiSeance.CielCodeBrut",
            ["Weather.NODE_50_WNV_SKYStr"] = "Course.Meteo.Previsions.MiSeance.CielTexte",
            ["Weather.NODE_50_WNV_HUMIDITY"] = "Course.Meteo.Previsions.MiSeance.HumiditeCodeBrut",
            ["Weather.NODE_50_WNV_HUMIDITYStr"] = "Course.Meteo.Previsions.MiSeance.HumiditeTexte",
            ["Weather.NODE_50_WNV_WINDSPEED"] = "Course.Meteo.Previsions.MiSeance.VitesseVentCodeBrut",
            ["Weather.NODE_50_WNV_WINDSPEEDStr"] = "Course.Meteo.Previsions.MiSeance.VitesseVentTexte",
            ["Weather.NODE_50_WNV_WINDDIRECTION"] = "Course.Meteo.Previsions.MiSeance.DirectionVentCodeBrut",
            ["Weather.NODE_50_WNV_WINDDIRECTIONStr"] = "Course.Meteo.Previsions.MiSeance.DirectionVentTexte",
            ["Weather.NODE_75_WNV_TEMPERATURE"] = "Course.Meteo.Previsions.Quart3.TemperatureCodeBrut",
            ["Weather.NODE_75_WNV_TEMPERATUREStr"] = "Course.Meteo.Previsions.Quart3.TemperatureTexte",
            ["Weather.NODE_75_WNV_RAIN_CHANCE"] = "Course.Meteo.Previsions.Quart3.ProbabilitePluieCodeBrut",
            ["Weather.NODE_75_WNV_RAIN_CHANCEStr"] = "Course.Meteo.Previsions.Quart3.ProbabilitePluieTexte",
            ["Weather.NODE_75_WNV_SKY"] = "Course.Meteo.Previsions.Quart3.CielCodeBrut",
            ["Weather.NODE_75_WNV_SKYStr"] = "Course.Meteo.Previsions.Quart3.CielTexte",
            ["Weather.NODE_75_WNV_HUMIDITY"] = "Course.Meteo.Previsions.Quart3.HumiditeCodeBrut",
            ["Weather.NODE_75_WNV_HUMIDITYStr"] = "Course.Meteo.Previsions.Quart3.HumiditeTexte",
            ["Weather.NODE_75_WNV_WINDSPEED"] = "Course.Meteo.Previsions.Quart3.VitesseVentCodeBrut",
            ["Weather.NODE_75_WNV_WINDSPEEDStr"] = "Course.Meteo.Previsions.Quart3.VitesseVentTexte",
            ["Weather.NODE_75_WNV_WINDDIRECTION"] = "Course.Meteo.Previsions.Quart3.DirectionVentCodeBrut",
            ["Weather.NODE_75_WNV_WINDDIRECTIONStr"] = "Course.Meteo.Previsions.Quart3.DirectionVentTexte",
            ["Weather.FINISH_WNV_TEMPERATURE"] = "Course.Meteo.Previsions.Fin.TemperatureCodeBrut",
            ["Weather.FINISH_WNV_TEMPERATUREStr"] = "Course.Meteo.Previsions.Fin.TemperatureTexte",
            ["Weather.FINISH_WNV_RAIN_CHANCE"] = "Course.Meteo.Previsions.Fin.ProbabilitePluieCodeBrut",
            ["Weather.FINISH_WNV_RAIN_CHANCEStr"] = "Course.Meteo.Previsions.Fin.ProbabilitePluieTexte",
            ["Weather.FINISH_WNV_SKY"] = "Course.Meteo.Previsions.Fin.CielCodeBrut",
            ["Weather.FINISH_WNV_SKYStr"] = "Course.Meteo.Previsions.Fin.CielTexte",
            ["Weather.FINISH_WNV_HUMIDITY"] = "Course.Meteo.Previsions.Fin.HumiditeCodeBrut",
            ["Weather.FINISH_WNV_HUMIDITYStr"] = "Course.Meteo.Previsions.Fin.HumiditeTexte",
            ["Weather.FINISH_WNV_WINDSPEED"] = "Course.Meteo.Previsions.Fin.VitesseVentCodeBrut",
            ["Weather.FINISH_WNV_WINDSPEEDStr"] = "Course.Meteo.Previsions.Fin.VitesseVentTexte",
            ["Weather.FINISH_WNV_WINDDIRECTION"] = "Course.Meteo.Previsions.Fin.DirectionVentCodeBrut",
            ["Weather.FINISH_WNV_WINDDIRECTIONStr"] = "Course.Meteo.Previsions.Fin.DirectionVentTexte",
            ["Weather.CURRENTNODE_WNV_TEMPERATURE"] = "Course.Meteo.Previsions.Actuel.TemperatureCodeBrut",
            ["Weather.CURRENTNODE_WNV_TEMPERATUREStr"] = "Course.Meteo.Previsions.Actuel.TemperatureTexte",
            ["Weather.CURRENTNODE_WNV_RAIN_CHANCE"] = "Course.Meteo.Previsions.Actuel.ProbabilitePluieCodeBrut",
            ["Weather.CURRENTNODE_WNV_RAIN_CHANCEStr"] = "Course.Meteo.Previsions.Actuel.ProbabilitePluieTexte",
            ["Weather.CURRENTNODE_WNV_SKY"] = "Course.Meteo.Previsions.Actuel.CielCodeBrut",
            ["Weather.CURRENTNODE_WNV_SKYStr"] = "Course.Meteo.Previsions.Actuel.CielTexte",
            ["Weather.CURRENTNODE_WNV_HUMIDITY"] = "Course.Meteo.Previsions.Actuel.HumiditeCodeBrut",
            ["Weather.CURRENTNODE_WNV_HUMIDITYStr"] = "Course.Meteo.Previsions.Actuel.HumiditeTexte",
            ["Weather.CURRENTNODE_WNV_WINDSPEED"] = "Course.Meteo.Previsions.Actuel.VitesseVentCodeBrut",
            ["Weather.CURRENTNODE_WNV_WINDSPEEDStr"] = "Course.Meteo.Previsions.Actuel.VitesseVentTexte",
            ["Weather.CURRENTNODE_WNV_WINDDIRECTION"] = "Course.Meteo.Previsions.Actuel.DirectionVentCodeBrut",
            ["Weather.CURRENTNODE_WNV_WINDDIRECTIONStr"] = "Course.Meteo.Previsions.Actuel.DirectionVentTexte",
            ["Weather.CurrentSessionLengthMinutes"] = "Course.Meteo.Previsions.DureeSeance_min",
            ["Weather.CurrentNodeDurationMinutes"] = "Course.Meteo.Previsions.DureeIntervalle_min",
            ["Weather.CurrentNodeName"] = "Course.Meteo.Previsions.NoeudActuelCode",
            ["Weather.TimeUntil_NODE_25"] = "Course.Meteo.Previsions.Quart1.TempsAvantTexte",
            ["Weather.TimeUntil_NODE_50"] = "Course.Meteo.Previsions.MiSeance.TempsAvantTexte",
            ["Weather.TimeUntil_NODE_75"] = "Course.Meteo.Previsions.Quart3.TempsAvantTexte",
            ["Weather.TimeUntil_FINISH"] = "Course.Meteo.Previsions.Fin.TempsAvantTexte",
            ["Session.TrackSurface.Practice"] = "Course.Seance.Parametres.Adherence.EssaisTexte",
            ["Session.TrackSurface.Quali"] = "Course.Seance.Parametres.Adherence.QualificationsTexte",
            ["Session.TrackSurface.Race"] = "Course.Seance.Parametres.Adherence.CourseTexte",
            ["Session.TrackSurface.Practice.TimeScale"] = "Course.Seance.Parametres.EvolutionAdherence.EssaisTexte",
            ["Session.TrackSurface.Quali.TimeScale"] = "Course.Seance.Parametres.EvolutionAdherence.QualificationsTexte",
            ["Session.TrackSurface.Race.TimeScale"] = "Course.Seance.Parametres.EvolutionAdherence.CourseTexte",
            ["Session.TimeScale"] = "Course.Seance.Parametres.VitesseTempsTexte",
            ["Session.TireWarmers"] = "Course.Seance.Parametres.CouverturesChauffantesTexte",
            ["Session.TireWear"] = "Course.Seance.Parametres.UsurePneusTexte",
            ["Session.FuelUsage"] = "Course.Seance.Parametres.ConsommationCarburantTexte",
            ["Session.TrackLimits.PointsAllowed"] = "Course.Seance.Parametres.LimitesPiste.PointsAutorises",
            ["Session.TrackLimits.Rules"] = "Course.Seance.Parametres.LimitesPiste.ReglesTexte",
            ["Session.DamageSimulation"] = "Course.Seance.Parametres.SimulationDegatsTexte",
            ["Session.MechanicalFailures"] = "Course.Seance.Parametres.PannesMecaniquesTexte",
            ["Session.FlagRules"] = "Course.Seance.Parametres.ReglesDrapeauxTexte",
            ["Session.Weather"] = "Course.Seance.Parametres.Meteo.ModeTexte",
            ["Session.Weather.TimeScale"] = "Course.Seance.Parametres.Meteo.EvolutionTexte",
            ["Session.TiresAvailable"] = "Course.Seance.Parametres.Pneus.NombreDisponibles",
        };

        public static readonly (string Name, Func<CourseView, object> Get)[] Properties = BuildProperties();

        static (string, Func<CourseView, object>)[] BuildProperties()
        {
            var list = new List<(string, Func<CourseView, object>)>
            {
                ("Energy.VE.Current_%", v => v.VeCurrent),
                ("Energy.VE.PerLastLap_%", v => v.VeLastLap),
                ("Energy.VE.PerLast5Lap_%", v => v.VeAvg5),
                ("Energy.VE.FractionPerLap_%", v => v.VeAvg5),
                ("Energy.VE.Computed_RemainLaps", v => v.VeLapsLeft),
                ("Energy.VE.NeededUntilEnd_%", v => v.VeNeeded),
                ("Energy.VE.toRefill_%", v => v.VeToRefill),
                ("Energy.VE.toRefill_safe_%", v => v.VeToRefillSafe),
                ("Energy.Fuel.Current_L", v => v.FuelCurrent),
                ("Energy.Fuel.Max_L", v => v.FuelMax),
                ("Energy.Fuel.PerLastLap_L", v => v.FuelLastLap),
                ("Energy.Fuel.LiterPerLap_Average", v => v.FuelAvg5),
                ("Energy.Fuel.Computed_RemainLaps", v => v.FuelLapsLeft),
                ("Energy.Fuel.NeededUntilEnd_L", v => v.FuelNeeded),
                ("Energy.Fuel.toRefill_L", v => v.FuelToRefill),
                ("Energy.Fuel.toRefill_safe_L", v => v.FuelToRefillSafe),
                ("Energy.ComputedFuelRatio_LastLap", v => v.RatioLastLap),
                ("Energy.ComputedFuelRatio_PerLast5Lap", v => v.RatioAvg5),
                ("GameInfos.Computed_RemainLaps", v => v.LapsLeft),
                ("GameInfos.TimeLeft_s", v => v.TimeLeft),
                ("GameInfos.Average_10LastLapsTime", v => v.LapTimeAvg10),
                ("GameInfos.LastLapTime", v => v.LastLap),
                ("GameInfos.BestLapTime", v => v.BestLap),
                ("GameInfos.PosOverall", v => v.PosOverall),
                ("GameInfos.PosInClass", v => v.PosInClass),
                ("GameInfos.CarsInClass", v => v.CarsInClass),
                ("GameInfos.GapToFirstInClassTime", v => v.GapToFirstInClassTime),
                ("GameInfos.GapToFirstInClassLaps", v => v.GapToFirstInClassLaps),
                ("GameInfos.GapToAheadInClassTime", v => v.GapAheadInClassTime),
                ("GameInfos.PitState", v => v.PitState),
                ("GameInfos.MultiStintState", v => v.MultiStintState),
                ("GameInfos.PitEntryDist", v => v.PitEntryDist),
                ("GameInfos.RaceFinished", v => v.RaceFinished),
                ("GameInfos.isReplayActive", v => v.Replay),
                ("GameInfos.LengthTime", v => v.LengthTime),
                ("GameInfos.GapToLastInClassLaps", v => v.GapToLastInClassLaps),
                ("GameInfos.GapToLastInClassTime", v => v.GapToLastInClassTime),
                ("Pit.MaxAvailableTires", v => v.MaxTyres),
                ("Pit.NewTires", v => v.NewTyres),
                ("Energy.VE.Current", v => v.VeRaw),
                ("Energy.VE.Max", v => v.VeMax),
                ("Energy.VE.PerLastLap", v => v.VeLastLapRaw),
                ("Energy.VE.PerLast5ClearLap_%", v => v.VeAvg5Clear),
                ("Energy.Batt.Current", v => v.BatteryRaw),
                ("Energy.Batt.Max", v => v.BatteryMax),
                ("Energy.Fuel.FractionPerLap_%", v => v.FuelFraction),
                ("PitMenu.Fuel", v => v.MenuFuelNumber),
                ("PitMenu.Virtual_Energy", v => v.MenuVeNumber),
                ("PitMenu.RepairDamage", v => v.MenuRepairIndex),
                ("PitMenu.BrakesReplace", v => v.MenuBrakesIndex),
                ("PitMenu.BrakesFrontDuct", v => v.MenuFrontDuct),
                ("PitMenu.BrakesRearDuct", v => v.MenuRearDuct),
                ("PitStopEstimate.Penalties", v => v.EstimatePenalties),
                ("VehicleCondition.VehicleDamage_(Aero)", v => v.AeroDamage),
                ("Tyre.OptimalCompoundTemp_Soft", v => v.OptimalSoft),
                ("Tyre.OptimalCompoundTemp_Medium", v => v.OptimalMedium),
                ("Tyre.OptimalCompoundTemp_Hard", v => v.OptimalHard),
                ("Tyre.OptimalCompoundTemp_Wet", v => v.OptimalWet),
                ("TrackInfos.GrandPrixName", v => v.GrandPrix),
                ("TrackInfos.Location", v => v.Location),
                ("TrackInfos.OpeningYear", v => v.OpeningYear),
                ("TrackInfos.Length", v => v.TrackLength),
                ("TrackInfos.Id", v => v.TrackId),
                ("TrackInfos.Layout", v => v.Layout),
                ("VehicleInfos.Engine", v => v.Engine),
                ("VehicleInfos.Id", v => v.CarId),
                ("VehicleInfos.LiveryName", v => v.Livery),
                ("VehicleInfos.Manufacturer", v => v.Manufacturer),
                ("VehicleInfos.Number", v => v.Number),
                ("TeamInfos.TeamName", v => v.Team),
                ("TeamInfos.TeamHeadquarters", v => v.TeamHeadquarters),
                ("TeamInfos.TeamFounded", v => v.TeamFounded),
                ("WeatherInfos.Current.Humidity_%", v => v.Humidity),
                ("WeatherInfos.Current.LightLevel_%", v => v.Light),
                ("WeatherInfos.Current.Raining_%", v => v.Raining),
                ("WeatherInfos.RainChance_%", v => v.RainChance),
                ("WeatherInfos.Track.Wetness_Text", v => v.WetnessText),
                ("PluginVersion", v => Version),
                ("Race.Player.FinishStatus", v => v.FinishStatus),
                ("Race.Player.Penalties.DT", v => v.PenaltiesDT),
                ("Race.Player.Penalties.SG", v => v.PenaltiesSG),
                ("Race.Player.Penalties.TIME", v => v.PenaltiesTime),
                ("Race.Player.vehicleName", v => v.PlayerCar),
                ("GameInfos.isDNF", v => v.DNF),
                ("GameInfos.isDQ", v => v.DQ),
                ("Pit.StopAndGo", v => v.MenuStopGo),
                ("Pit.StopAndGo_Value", v => v.MenuStopGoIndex),
                ("Track.Name", v => v.TrackFileName),
                ("Track.Corners", v => v.Corners),
                ("Track.SegmentName", v => v.SegmentName),
                ("Track.SegmentNumber", v => v.SegmentNumber),
                ("Track.Time.DriveThrough", v => v.TimeDriveThrough),
                ("Track.Time.StopAndGo", v => v.TimeStopGo),
                ("Track.Time.PitStop", v => v.TimePitStop),
                ("Redline.PerGear", v => v.Redline),
                ("Extended.VM_BRAKE_PRESSURE", v => v.BrakePressure),
                ("Extended.VM_ENGINE_MIXTURE", v => v.Mixture),
                ("Extended.VM_REGEN_LEVEL", v => v.RegenLevel),
                // Names of older NeoRed versions that dashes still read.
                ("FuelRatio", v => v.MenuRatioNumber),
                ("Energy.Fuel.LiterPerLap", v => v.FuelLastLap),
                ("PitMenu.ReplaceBrakes", v => v.MenuBrakesIndex),
                ("GameInfos.InPits", v => v.InPits),
                ("GameInfos.InGarage", v => v.InGarage),
                ("Pit.Stops", v => v.Stops),
                ("Pit.StopLength", v => v.LastStop),
                ("Race.Player.Penalties", v => v.Penalties),
                ("PitMenu.Fuel_Text", v => v.MenuFuel),
                ("PitMenu.Virtual_Energy_Text", v => v.MenuVe),
                ("PitMenu.FuelRatio", v => v.MenuRatioNumber),
                ("PitMenu.RepairDamage_Text", v => v.MenuRepair),
                ("PitMenu.BrakesReplace_Text", v => v.MenuBrakes),
                ("PitMenu.Driver_Text", v => v.MenuDriver),
                ("PitMenu.Wing", v => v.MenuWing),
                ("PitMenu.Grille", v => v.MenuGrille),
                ("PitMenu.All_Text", v => v.MenuAll),
                ("PitStopEstimate.Total", v => v.EstimateTotal),
                ("PitStopEstimate.Tires", v => v.EstimateTyres),
                ("PitStopEstimate.Fuel", v => v.EstimateFuel),
                ("PitStopEstimate.VE", v => v.EstimateVe),
                ("PitStopEstimate.DriverSwap", v => v.EstimateDriver),
                ("PitStopEstimate.Brakes", v => v.EstimateBrakes),
                ("PitStopEstimate.Damage", v => v.EstimateDamage),
                ("VehicleCondition.Damage_%", v => v.Damage),
                ("VehicleCondition.WaterTemp", v => v.Water),
                ("VehicleCondition.OilTemp", v => v.Oil),
                ("WeatherInfos.Current.AmbientTemp", v => v.AirTemp),
                ("WeatherInfos.Track.Temp", v => v.TrackTemp),
                ("WeatherInfos.Current.RainIntensity_%", v => v.Rain),
                ("WeatherInfos.Track.Wetness_%", v => v.Wetness),
                ("Extended.VM_BRAKE_BALANCE", v => v.BrakeBiasFront),
                ("Extended.VM_TRACTIONCONTROLMAP", v => v.TC),
                ("Extended.VM_TRACTIONCONTROLSLIPANGLEMAP", v => v.TCSlip),
                ("Extended.VM_TRACTIONCONTROLPOWERCUTMAP", v => v.TCCut),
                ("Extended.VM_ANTILOCKBRAKESYSTEMMAP", v => v.ABS),
                ("Extended.VM_ELECTRIC_MOTOR_MAP", v => v.MotorMap),
                ("Extended.VM_BRAKE_MIGRATION", v => v.Migration),
                ("Extended.VM_FRONT_ANTISWAY", v => v.AntiSwayFront),
                ("Extended.VM_REAR_ANTISWAY", v => v.AntiSwayRear),
                ("Extended.TC_Text", v => v.TCText),
                ("Extended.ABS_Text", v => v.ABSText),
                ("Extended.MotorMap_Text", v => v.MotorMapText),
                ("Extended.Migration_Text", v => v.MigrationText),
                ("Energy.Batt.Current_%", v => v.Battery),
                ("Energy.Regen_kW", v => v.Regen),
                ("GameInfos.GapCarAhead", v => v.GapAhead),
                ("GameInfos.GapCarBehind", v => v.GapBehind),
                ("GameInfos.DeltaBest", v => v.DeltaBest),
                ("GameInfos.TimeOfDay", v => v.TimeOfDay),
                ("Race.Player.TrackLimitsPoints", v => v.TrackLimitsPoints),
                ("WeatherInfos.Current.CloudCoverage_%", v => v.CloudCoverage),
                ("VehicleInfos.Name", v => v.Car),
                ("VehicleInfos.Class", v => v.Class),
                ("TrackInfos.Name", v => v.Track),
                ("TeamInfos.Driver", v => v.Driver),
            };
            for (int i = 0; i < 4; i++)
            {
                int w = i;
                string c = Corners[i];
                list.Add(($"PitMenu.Tyre.{c}_TyreChange_Name", v => v.MenuTyre[w]));
                list.Add(($"PitMenu.Tyre.{c}_Tyre_NewPressure_kPa_Text", v => v.MenuPressure[w]));
                list.Add(($"Tyre.{c}_TyreCompound_Name", v => v.Compound[w]));
                list.Add(($"Tyre.{c}_TyrePressure_kPa", v => v.Pressure[w]));
                list.Add(($"Tyre.{c}_TyrePressure_Bar", v => R(v.Pressure[w] / 100, 3)));
                list.Add(($"Tyre.{c}_TyrePressure_Psi", v => R(v.Pressure[w] * KpaToPsi, 1)));
                list.Add(($"PitMenu.Tyre.{c}_TyreChange_Type", v => v.MenuTyreType[w]));
                list.Add(($"PitMenu.Tyre.{c}_Tyre_NewPressure_kPa", v => v.MenuPressureKpa[w]));
                list.Add(($"PitMenu.Tyre.{c}_Tyre_NewPressure_Bar", v => R(v.MenuPressureKpa[w] / 100, 3)));
                list.Add(($"PitMenu.Tyre.{c}_Tyre_NewPressure_Psi", v => R(v.MenuPressureKpa[w] * KpaToPsi, 1)));
                list.Add(($"VehicleCondition.{c}_BrakeCondition", v => v.BrakeCondition[w]));
                list.Add(($"VehicleCondition.{c}_SuspensionDamage", v => v.SuspensionDamage[w]));
                list.Add(($"Tyre.{c}_TyreTemp_C", v => v.TyreTemp[w]));
                list.Add(($"Tyre.{c}_TyreLeft_%", v => v.TyreLeft[w]));
                list.Add(($"VehicleCondition.{c}_BrakeTemp_C", v => v.BrakeTemp[w]));
            }
            foreach (string node in Nodes.Concat(new[] { "CURRENTNODE" }))
                foreach (string measure in Measures)
                    foreach (string name in new[] { $"Weather.{node}_{measure}", $"Weather.{node}_{measure}Str" })
                        list.Add((name, v => v.Weather.TryGetValue(name, out var value) ? value : null));
            foreach (string name in new[] { "Weather.CurrentSessionLengthMinutes", "Weather.CurrentNodeDurationMinutes", "Weather.CurrentNodeName" }
                .Concat(Nodes.Skip(1).Select(node => "Weather.TimeUntil_" + node)))
                list.Add((name, v => v.Weather.TryGetValue(name, out var value) ? value : null));
            foreach (var (name, _, _) in SessionSettings)
                list.Add(("Session." + name, v => v.Session.TryGetValue(name, out var value) ? value : null));
            if (list.Count != CanonicalNames.Count) throw new InvalidOperationException("Catalogue Course incomplet");
            var added = new HashSet<string>(StringComparer.Ordinal);
            foreach (var legacy in list.ToArray())
                if (added.Add(CanonicalNames[legacy.Item1])) list.Add((CanonicalNames[legacy.Item1], legacy.Item2));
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
        public void Update(byte[] b, Sample s, LiveSession session, ServiceTimes service, PitMenu menu, GameApi game, JObject refuel,
            Standings standings, Lovely lovely)
        {
            var view = new CourseView
            {
                Car = s.Car, Class = s.Class, Track = s.Track, Driver = s.Driver, InPits = s.InPits, InGarage = s.Garage,
                VeCurrent = R(s.Energy, 2), FuelCurrent = R(s.Fuel, 2), FuelMax = R(s.FuelCapacity, 1),
                Damage = R(s.Damage / 16.0 * 100, 0), Water = R(s.Water, 1), Oil = R(s.Oil, 1),
                AirTemp = R(s.AirTemp, 1), TrackTemp = R(s.TrackTemp, 1), Rain = R(s.Rain * 100, 0),
                Wetness = s.Wet >= 0 && s.Wet <= 1 ? R(s.Wet * 100, 0) : null
            };
            for (int i = 0; i < 4; i++)
            {
                var w = s.Wheels[i];
                view.Compound[i] = i < 2 ? s.FrontCompound : (string.IsNullOrEmpty(s.RearCompound) ? s.FrontCompound : s.RearCompound);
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
            view.Regen = R(s.Regen, 1);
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
            var stop = session?.Stops?.LastOrDefault();
            view.LastStop = stop != null ? R(stop.Stationary, 1) : null;

            ReadMenu(view, menu, s, service);
            try { ReadApi(view, game, refuel, s); } catch { }
            try { ReadMore(view, game, refuel, s, standings, lovely, fraction); } catch { }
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
                view.EstimateTotal = R(N(estimate["total"]), 1) ?? view.EstimateTotal;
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
                view.Weather["Weather.TimeUntil_" + Nodes[i]] = $"{(int)left.TotalHours:00}:{left.Minutes:00}";
            }
        }

        // The game's live standings (penalties by kind, finish status), the setup screen, Lovely's track and car files,
        // and the stop's length as NeoRed gives it (the game's estimate of the stop as set).
        static void ReadMore(CourseView view, GameApi game, JObject refuel, Sample s, Standings standings, Lovely lovely, double fraction)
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
            view.RegenLevel = Value("VM_REGEN_LEVEL");

            // The track: the turn or straight the car is in (by the share of the lap), and the times lost to a penalty
            // or a stop for the car's category (« hyper », « lmp2 », « gt3 »…).
            var track = lovely?.Track;
            if (track != null)
            {
                view.TrackFileName = (string)track["name"];
                var turns = (track["turn"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
                view.Corners = turns.Count;
                bool In(JObject part) => N(part["start"]) is double from && N(part["end"]) is double to
                    && (from <= to ? fraction >= from && fraction < to : fraction >= from || fraction < to);
                var turn = turns.FirstOrDefault(In);
                var straight = (track["straight"] as JArray)?.OfType<JObject>().FirstOrDefault(In);
                view.SegmentNumber = turn != null ? (string)turn["number"] : "Unknown";
                view.SegmentName = (string)turn?["name"] ?? (turn != null ? "Turn " + (string)turn["number"] : (string)straight?["name"] ?? "Unknown");
                string cls = (s.Class ?? "").ToLowerInvariant();
                var times = (track["time"] as JArray)?.OfType<JObject>().FirstOrDefault()?.Properties()
                    .FirstOrDefault(p => cls.StartsWith(p.Name) || cls.Contains(p.Name))?.Value as JArray;
                double? Time(params string[] names) => N(times?.OfType<JObject>().FirstOrDefault(t => names.Contains((string)t["name"]))?["time"]);
                view.TimeDriveThrough = Time("dt");
                view.TimeStopGo = Time("sng10", "sg30", "sng");
                view.TimePitStop = Time("pit");
            }
            // The car: the shift light's last step for the gear engaged (« R », « N », « 1 »…).
            var gears = (lovely?.Car?["ledRpm"] as JArray)?.FirstOrDefault() as JObject;
            string gear = s.Gear < 0 ? "R" : s.Gear == 0 ? "N" : s.Gear.ToString();
            view.Redline = (gears?[gear] as JArray)?.Select(N).LastOrDefault(rpm => rpm > 0);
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
            view.MenuRatio = ratioItem?.Text;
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
