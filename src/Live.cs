// Données en direct : pendant que le pilote roule, LMU publie son état dans la mémoire partagée « LMU_Data »
// (offsets repris à l'origine de pyLMUSharedMemory via l'ancien synchroniseur retiré en v1.51, tous vérifiés le 06/12/2026
// contre la référence officielle du jeu, Support\SharedMemoryInterface\SharedMemoryInterface.hpp : tools/lmu/verifier-offsets.py,
// docs/telemetrie-lmu.md) : par tour, l'usure, les températures
// et les pressions des pneus, la gomme, les freins, la vitesse max, le carburant en litres, l'énergie virtuelle,
// la pluie et l'humidité de la piste, les temps des trois secteurs ; chaque arrêt aux stands décomposé ; et la trace du
// meilleur tour propre de la séance (position, vitesse, pédales, pneus, hauteur, dix points par seconde) pour l'analyse du
// tour sur la carte. Le site les lit dans cleanSession (shared/combos.mjs).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace EnduranceManager.SimHub
{
    public struct Wheel
    {
        public double Temp, Wear, Pressure, Brake;
        // The tread's middle temperature (°C, it swings corner by corner) and how much the wheel turns slower (-) or
        // faster (+) than the car moves over the ground: about -1 when it locks under braking.
        public double Surface, Slip;
        // The tread's inner side minus its outer side (°C) and the ride height at that corner (metres).
        public double Spread, Ride;
        // The tread's three temperatures as the game's tyre screen shows them (°C): inner, middle, outer side.
        public double TreadIn, TreadMid, TreadOut;
        // Plugin 2.5, what LMU Drive reads of each wheel (the end of TelemWheelV01 in the game's SharedMemoryInterface: mTireInnerLayerTemperature, mOptimalTemp, mCompoundIndex/Type): the rubber's inner
        // layer under the tread (inner, middle, outer side, °C), the temperature the compound works best at (°C, 0 unknown),
        // the compound on this wheel (the game's index and type: a mixed set shows), a puncture, a lost wheel, the
        // camber (degrees), the load on the tyre (N), its grip used (0 to 1), the brake line pressure (0 to 1) and how
        // far the suspension is pushed in (metres).
        public double InnerIn, InnerMid, InnerOut, Optimal, Camber, Load, Grip, BrakePressure, Suspension;
        public int CompoundIndex, CompoundType;
        public bool Flat, Off;
    }

    public struct Sample
    {
        public double ET;
        public bool Realtime;
        public int Session, GamePhase;
        public string Track, Car, Class, Driver;
        // LMU's own class number (TelemInfoV01 mVehicleClass, IP_VehicleClass): 7 = Innovative since LMU 1.5. Only meaningful
        // when ClassIdRead (a Sample built elsewhere, a test or a replay, leaves both at their default: not read).
        public byte ClassId; public bool ClassIdRead;
        public double TrackTemp, AirTemp, Rain, Wet;
        public short LapsDone;
        public int OutstandingPenalties;
        public double LastLap, LastSector1, LastSector2;
        public bool InPits;
        public byte PitState;
        public double Speed, Fuel, FuelCapacity, Energy;
        public int Damage;
        // The eight dent zones as the game counts them (0 front, then round by the left: 1 front left ... 7 front right), 0 to
        // 2 each, and whether a part came off (in LMU only the rear wing can).
        public int[] Dents;
        public bool Detached;
        public bool Invalid;
        public string FrontCompound, RearCompound;
        public string[] WheelCompounds;
        public Wheel[] Wheels;
        // Where the car is (metres, seen from above: x and z), the pedals and the wheel (0 to 1, -1 to 1), the gear and
        // the ride height front and rear (metres).
        public double X, Z, Throttle, BrakePedal, Steer, RideFront, RideRear;
        public int Gear;
        public double EngineRpm, EngineRpmMax;
        // How far into the lap (metres from the line, mLapDist): lines two laps up point by point.
        public double LapDist;
        public double Water, Oil;
        // For the mur des stands (LiveShare.cs): the car's id and full name in the scoring (number included), who
        // controls it (0 the player, 1 the game's AI, 2 someone else online, 3 a replay), time into the lap, garage.
        public int Id;
        public string Vehicle;
        public int Control;
        public double IntoLap;
        // mLapStartET (telemetry): the lap running now, at the telemetry's own rate (IntoLap comes with the slower scoring).
        public double LapStartET;
        public bool Garage;
        // The settings in the car (levels as the game counts them, with their number of steps), the rear brake share
        // (0 to 1), the hybrid battery (0 to 1) and regeneration (kW), the track limits steps, the gaps to the cars around
        // (seconds) and the delta to the best lap: LMU's own telemetry, after rF2's (TelemInfoV01 of the game's SharedMemoryInterface).
        public int TC, TCMax, TCSlip, TCSlipMax, TCCut, TCCutMax, ABS, ABSMax, MotorMap, MotorMapMax, Migration, MigrationMax;
        public int AntiSwayFront, AntiSwayFrontMax, AntiSwayRear, AntiSwayRearMax, TrackLimitsSteps;
        public double RearBrakeBias, Battery, Regen, GapAhead, GapBehind, DeltaBest;
        // Selected regen setting estimated from the garage baseline and observed EM commands, not raw telemetry.
        public int? RegenSettingLevel;
        // Validated optional SimHub battery in percent (never overwrites raw LMU memory).
        internal double? SimHubBattery;
        // Plugin 2.5, the rest of LMU's telemetry that LMU Drive reads: the aids at work right now, the limiters, the
        // wipers, lift and coast (the game's progress, 0 to 255), the hybrid (state of charge 0 to 1, the motor's and its
        // water's temperature °C, rpm, torque Nm, state 0 unavailable 1 off 2 drawing 3 regenerating), the last impact (game time and strength), the turbo (kPa) and the engine torque.
        public bool AbsOn, TcOn, PitLimiter, SpeedLimiter, LimiterAvailable, AntiStall;
        public int Wipers, LiftCoast, MotorState, Headlights, Flag, UnderYellow, CountLap, PitStateScoring, Sector;
        public double MotorTemp, MotorWater, MotorRpm, MotorTorque, ImpactET, ImpactForce, Boost, EngineTorque;
        // Where the pit lane starts (metres into the lap).
        public double PitLapDist;
        // The session (LMUStaticInfo): the yellow flag of each sector, the start lights, the track's grip level and cloud
        // cover as the game counts them, the time of day (seconds into the day, checked in game), the average wetness of the line, the wind
        // (m/s) and how many track limits steps make a penalty and a point.
        public int[] SectorFlags;
        public int StartLight, RedLights, TrackGrip, Clouds, LimitsPerPenalty, LimitsPerPoint;
        public double TimeOfDay, WetAverage, Wind, SessionLeft;
    }

    public static class LmuMemory
    {
        public const string Name = "LMU_Data";
        public const int Size = 324820;
        // The layout's offsets, also used by the tests to write a synthetic copy (tests/Replay).
        public const int ScoringInfo = 1632, VehScoring = 2192, VehSize = 584, TelemetryOff = 128464, TelemInfo = 128468, TelemSize = 1888, MaxVehicles = 104;

        static double F64(byte[] b, int at) => BitConverter.ToDouble(b, at);
        static double F32(byte[] b, int at) => BitConverter.ToSingle(b, at);
        static int I32(byte[] b, int at) => BitConverter.ToInt32(b, at);
        static short I16(byte[] b, int at) => BitConverter.ToInt16(b, at);

        static string Text(byte[] b, int at, int size)
        {
            int end = Array.IndexOf(b, (byte)0, at, size);
            return Encoding.UTF8.GetString(b, at, (end < 0 ? at + size : end) - at).Trim();
        }

        // A temperature LMU may give in kelvin or in °C: above 200 it is kelvin. 0 when unknown.
        static double Celsius(double value) => double.IsNaN(value) || value <= 0 ? 0 : value > 200 ? value - 273.15 : value;

        // Each wheel's rolling radius (metres) on the car being driven, measured as it goes.
        static double[] radius = new double[4];
        static string radiusCar;

        // Display-only: scoring can already describe the player's car before physics/realtime is available.
        // Never select another driver's car or turn an unknown scoring byte into OFF.
        internal static int DeckPitScoring(byte[] b)
        {
            if (b == null || b.Length < Size) return -1;
            int count = I32(b, ScoringInfo + 104);
            if (count <= 0 || count > MaxVehicles) return -1;
            int player = -1;
            for (int i = 0; i < count; i++)
            {
                int at = VehScoring + i * VehSize;
                if (b[at + 196] != 1) continue;
                if (player >= 0) return -1; // ambiguous scoring
                player = at;
            }
            if (player >= 0) return b[player + 457];
            // If scoring has not marked the player yet, accept only an unambiguous
            // local-player scoring entry matching a valid player telemetry slot.
            if (b[TelemetryOff + 2] == 0 || b[TelemetryOff + 1] >= MaxVehicles) return -1;
            int id = I32(b, TelemInfo + b[TelemetryOff + 1] * TelemSize);
            for (int i = 0; i < count; i++)
            {
                int at = VehScoring + i * VehSize;
                if (I32(b, at) != id || b[at + 197] != 0) continue;
                if (player >= 0) return -1;
                player = at;
            }
            return player >= 0 ? b[player + 457] : -1;
        }

        // The player's car from a copy of the shared memory; false when nobody drives.
        public static bool Read(byte[] b, out Sample s)
        {
            s = default;
            // While the game loads, the player's slot can hold anything: never read outside the copy.
            if (b.Length < Size || b[TelemetryOff + 2] == 0 || b[TelemetryOff + 1] >= MaxVehicles) return false;
            int t = TelemInfo + b[TelemetryOff + 1] * TelemSize;
            int id = I32(b, t);
            int count = I32(b, ScoringInfo + 104);
            int v = -1;
            for (int i = 0; i < count && i < MaxVehicles; i++)
            {
                int at = VehScoring + i * VehSize;
                if (b[at + 196] != 0 || I32(b, at) == id) { v = at; break; }
            }
            if (v < 0) return false;
            double vx = F64(b, t + 184), vy = F64(b, t + 192), vz = F64(b, t + 200);
            s = new Sample
            {
                ET = F64(b, t + 12), LapStartET = F64(b, t + 24), Realtime = b[ScoringInfo + 115] != 0, Session = I32(b, ScoringInfo + 64), GamePhase = b[ScoringInfo + 108],
                Track = Text(b, ScoringInfo, 64), Driver = Text(b, v + 4, 32), Car = Text(b, v + 36, 64), Class = Text(b, v + 200, 32),
                TrackTemp = F64(b, ScoringInfo + 236), AirTemp = F64(b, ScoringInfo + 228), Rain = F64(b, ScoringInfo + 220),
                // How wet the racing line is, between its driest and wettest point (mMinPathWetness, mMaxPathWetness,
                // right after the wind). To check in game: 0 on a dry track, close to 1 after heavy rain.
                Wet = (F64(b, ScoringInfo + 268) + F64(b, ScoringInfo + 276)) / 2,
                LapsDone = I16(b, v + 100), OutstandingPenalties = I16(b, v + 194), LastLap = F64(b, v + 168),
                // Where the last lap's first and second sectors ended (mLastSector1, mLastSector2: from the line, -1 when unknown).
                LastSector1 = F64(b, v + 152), LastSector2 = F64(b, v + 160), InPits = b[v + 198] != 0, PitState = b[v + 457],
                Speed = Math.Sqrt(vx * vx + vy * vy + vz * vz) * 3.6,
                Fuel = F64(b, t + 524), FuelCapacity = F64(b, t + 608), Energy = F32(b, t + 776) * 100,
                Invalid = b[t + 745] != 0, FrontCompound = Text(b, t + 620, 18), RearCompound = Text(b, t + 638, 18),
                Wheels = new Wheel[4],
                // mPos, the driver's unfiltered inputs and mGear (rF2 telemetry layout, as above).
                X = F64(b, t + 160), Z = F64(b, t + 176), Throttle = F64(b, t + 388), BrakePedal = F64(b, t + 396), Steer = F64(b, t + 404),
                Gear = I32(b, t + 352), EngineRpm = F64(b, t + 356), EngineRpmMax = F64(b, t + 532),
                Water = F64(b, t + 364), Oil = F64(b, t + 372), LapDist = F64(b, v + 104),
                Id = I32(b, v), Vehicle = Text(b, v + 36, 64), Control = (sbyte)b[v + 197], IntoLap = F64(b, v + 464), Garage = b[v + 507] != 0
            };
            // Arrays made here: a struct cannot initialise its fields (C# before 10).
            s.Dents = new int[8]; s.SectorFlags = new int[3];
            s.RearBrakeBias = F64(b, t + 664); s.DeltaBest = F64(b, t + 696); s.Battery = F64(b, t + 704);
            s.TC = b[t + 750]; s.TCMax = b[t + 751]; s.TCSlip = b[t + 752]; s.TCSlipMax = b[t + 753]; s.TCCut = b[t + 754]; s.TCCutMax = b[t + 755];
            s.ABS = b[t + 756]; s.ABSMax = b[t + 757]; s.MotorMap = b[t + 758]; s.MotorMapMax = b[t + 759]; s.Migration = b[t + 760]; s.MigrationMax = b[t + 761];
            s.AntiSwayFront = b[t + 762]; s.AntiSwayFrontMax = b[t + 763]; s.AntiSwayRear = b[t + 764]; s.AntiSwayRearMax = b[t + 765];
            s.TrackLimitsSteps = b[t + 767]; s.Regen = F32(b, t + 768); s.GapAhead = F32(b, t + 780); s.GapBehind = F32(b, t + 784);
            // LMUCarTelemetry after the gaps and the settings (TelemInfoV01, pack 4, checked against the game's SharedMemoryInterface on 06/12/2026: docs/telemetrie-lmu.md).
            s.ImpactET = F64(b, t + 552); s.ImpactForce = F64(b, t + 560); s.EngineTorque = F64(b, t + 592);
            s.PitLimiter = b[t + 604] != 0; s.LimiterAvailable = b[t + 656] != 0; s.AntiStall = b[t + 657] != 0; s.Boost = F64(b, t + 672);
            s.MotorTorque = F64(b, t + 712); s.MotorRpm = F64(b, t + 720); s.MotorTemp = F64(b, t + 728); s.MotorWater = F64(b, t + 736); s.MotorState = b[t + 744];
            s.AbsOn = b[t + 746] != 0; s.TcOn = b[t + 747] != 0; s.SpeedLimiter = b[t + 748] != 0; s.Wipers = b[t + 749]; s.LiftCoast = b[t + 766];
            // IP_VehicleClass after the model (InternalsPlugin.hpp of LMU 1.5.0.0, 08/12/2026): only Innovative (7) is used from it.
            s.ClassId = b[t + 826]; s.ClassIdRead = true;
            // Not read: 772 (LMU Drive's « SoC », 457 to 9857 on track, not a percent) and 788/792 (« place gaps », -800 to
            // -1200 on track, not seconds): checked on Nathan's PC, 2026-11-19. The battery stays at 704.
            // LMUVehicleScoringInfo: headlights, pit state, the flag shown to the car, yellow, whether the lap counts,
            // and where the pit lane starts (the game's lap estimate at 472 is not read: stuck on track, 2026-11-19).
            s.Headlights = b[v + 456]; s.PitStateScoring = b[v + 457]; s.Flag = b[v + 504]; s.UnderYellow = b[v + 505]; s.CountLap = b[v + 506];
            for (int k = 0; k < 3; k++) s.SectorFlags[k] = (sbyte)b[ScoringInfo + 110 + k];
            s.StartLight = b[ScoringInfo + 113]; s.RedLights = b[ScoringInfo + 114]; s.TrackGrip = b[ScoringInfo + 349]; s.Clouds = b[ScoringInfo + 350];
            s.LimitsPerPenalty = b[ScoringInfo + 351]; s.LimitsPerPoint = b[ScoringInfo + 352]; s.TimeOfDay = F32(b, ScoringInfo + 344);
            s.WetAverage = F64(b, ScoringInfo + 332); s.SessionLeft = F32(b, ScoringInfo + 340);
            double wx = F64(b, ScoringInfo + 244), wy = F64(b, ScoringInfo + 252), wz = F64(b, ScoringInfo + 260);
            s.Wind = Math.Sqrt(wx * wx + wy * wy + wz * wz);
            s.PitLapDist = F32(b, v + 524); s.Sector = (sbyte)b[v + 102];
            string model = Text(b, t + 796, 30);
            if (model != "") s.Car = model;
            if (s.Car != radiusCar) { radiusCar = s.Car; radius = new double[4]; }
            // Coasting straight (no brake, wheel near centre, above 100 km/h): a free wheel, its rolling radius measured.
            bool free = s.BrakePedal < 0.02 && Math.Abs(s.Steer) < 0.05 && s.Speed > 100;
            for (int i = 0; i < 8; i++) { s.Dents[i] = b[t + 544 + i]; s.Damage += s.Dents[i]; }
            s.Detached = b[t + 542] != 0;
            for (int i = 0; i < 4; i++)
            {
                int w = t + 848 + i * 260;
                // The tyre's carcass temperature, the one the game shows (the surface swings by 20 °C a corner); kelvin, as the brakes.
                // Wheel speed from its rotation (rad/s) and rolling radius, against the ground speed under it. The game gives the
                // radius to the centimetre (36 cm reads as a 2.7 % slide at 250 km/h): it is measured on the straights instead.
                double ground = Math.Abs(F64(b, w + 72)), rotation = Math.Abs(F64(b, w + 40));
                if (free && rotation > 1) radius[i] = radius[i] > 0 ? radius[i] * 0.98 + ground / rotation * 0.02 : ground / rotation;
                double turning = rotation * (radius[i] > 0 ? radius[i] : b[w + 179] / 100.0);
                // mTemperature is left, middle, right of the tread: the inner side is the right one on a left wheel.
                double left = F64(b, w + 128), right = F64(b, w + 144);
                s.Wheels[i] = new Wheel
                {
                    Temp = F64(b, w + 204) - 273.15, Wear = F64(b, w + 152),
                    Pressure = F64(b, w + 120), Brake = F64(b, w + 24) - 273.15,
                    Surface = F64(b, w + 136) - 273.15, Slip = ground > 5 ? Math.Max(-1, Math.Min(1, (turning - ground) / ground)) : 0,
                    Spread = i % 2 == 0 ? right - left : left - right, Ride = F64(b, w + 8),
                    TreadIn = (i % 2 == 0 ? right : left) - 273.15, TreadMid = F64(b, w + 136) - 273.15, TreadOut = (i % 2 == 0 ? left : right) - 273.15,
                    // The inner layer is left, middle, right as the tread (kelvin).
                    InnerIn = F64(b, w + (i % 2 == 0 ? 228 : 212)) - 273.15, InnerMid = F64(b, w + 220) - 273.15, InnerOut = F64(b, w + (i % 2 == 0 ? 212 : 228)) - 273.15,
                    Optimal = Celsius(F32(b, w + 236)), CompoundIndex = b[w + 240], CompoundType = b[w + 241], Flat = b[w + 177] != 0, Off = b[w + 178] != 0,
                    Camber = F64(b, w + 80) * 180 / Math.PI, Load = F64(b, w + 104), Grip = F64(b, w + 112), BrakePressure = F64(b, w + 32), Suspension = F64(b, w + 0)
                };
            }
            // LMU leaves mFrontRideHeight and mRearRideHeight at 0: the axle's height is its two wheels' (checked on track).
            s.RideFront = (s.Wheels[0].Ride + s.Wheels[1].Ride) / 2;
            s.RideRear = (s.Wheels[2].Ride + s.Wheels[3].Ride) / 2;
            return true;
        }
    }

    // What is sent for one lap and one stop (percent of the tyre worn, °C, km/h, litres, seconds): the site's format.
    public class LiveLap
    {
        [JsonProperty("n")] public int N;
        [JsonProperty("t")] public double Time;
        [JsonProperty("s1", NullValueHandling = NullValueHandling.Ignore)] public double? S1;
        [JsonProperty("s2", NullValueHandling = NullValueHandling.Ignore)] public double? S2;
        [JsonProperty("s3", NullValueHandling = NullValueHandling.Ignore)] public double? S3;
        [JsonProperty("top")] public double Top;
        [JsonProperty("fuel")] public double Fuel;
        [JsonProperty("ve")] public double Energy;
        [JsonProperty("wear")] public double[] Wear = new double[4];
        [JsonProperty("temp")] public double[] Temp = new double[4];
        [JsonProperty("brake")] public double[] Brake = new double[4];
        [JsonProperty("kpa")] public double[] Pressure = new double[4];
        [JsonProperty("compound")] public string Compound;
        [JsonProperty("track")] public double TrackTemp;
        [JsonProperty("air")] public double AirTemp;
        [JsonProperty("rain")] public double Rain;
        [JsonProperty("wet")] public double Wet;
        [JsonProperty("invalid")] public bool Invalid;
        [JsonProperty("pit")] public bool Pit;
        // null on legacy recordings; false when attachment, a skipped lap or a telemetry gap made this lap incomplete.
        [JsonProperty("energyComplete", NullValueHandling = NullValueHandling.Ignore)] public bool? EnergyComplete;
        [JsonProperty("fuelMeasured", NullValueHandling = NullValueHandling.Ignore)] public bool? FuelMeasured;
        [JsonProperty("veMeasured", NullValueHandling = NullValueHandling.Ignore)] public bool? VeMeasured;
        // Green phase (5) versus any observed non-green race phase. Null if unavailable/legacy.
        [JsonProperty("nonGreen", NullValueHandling = NullValueHandling.Ignore)] public bool? NonGreen;
        [JsonProperty("nativeWetMean", NullValueHandling = NullValueHandling.Ignore)] public double? NativeWetMean;
        // The setup the game had loaded when the lap ended (LMU's garage), when known.
        [JsonProperty("setup", NullValueHandling = NullValueHandling.Ignore)] public string Setup;
        // Daylight when the lap ended (0 night, 1 full day), when the game told it in the last minutes.
        [JsonProperty("light", NullValueHandling = NullValueHandling.Ignore)] public double? Light;
    }

    // Shared energy math. Legacy recordings are accepted; new records explicitly tag incomplete laps.
    internal static class EnergyMath
    {
        internal static bool AtLine(Sample s)
        {
            double elapsed = s.LapStartET > 0 ? s.ET - s.LapStartET : s.IntoLap;
            return elapsed >= 0 && elapsed <= .5 && !double.IsInfinity(elapsed);
        }
        internal static bool Positive(double value) => value > 0 && !double.IsInfinity(value);
        internal static bool Usable(LiveLap l) => l != null && !l.Pit && l.EnergyComplete != false;
        internal static double Fuel(LiveLap l) => l.FuelMeasured == false ? 0 : l.Fuel;
        internal static double Ve(LiveLap l) => l.VeMeasured == false ? 0 : l.Energy;
        internal static double[] Recent(IEnumerable<LiveLap> laps, Func<LiveLap,double> pick)
        {
            var values = (laps ?? Enumerable.Empty<LiveLap>()).Where(Usable).Select(pick).Where(Positive).ToList();
            return values.Skip(Math.Max(0, values.Count - 5)).ToArray();
        }
        // Keep real consumption history intact. Predict a return to racing speed, never extend a neutralized lap into
        // a full green stint. Unknown/legacy phases remain usable; no assumed FCY/SC distinction.
        internal static double[] StrategicRecent(IEnumerable<LiveLap> laps, Func<LiveLap,double> pick)
            => Recent((laps ?? Enumerable.Empty<LiveLap>()).Where(l=>l.NonGreen != true),pick);
        // Candidate for replay comparison only, not a production weather model.
        internal static double[] WeatherCandidate(IEnumerable<LiveLap> laps, Func<LiveLap,double> pick, double wet)
        {
            if (!(wet >= 0 && wet <= 1)) return new double[0];
            return StrategicRecent((laps ?? Enumerable.Empty<LiveLap>()).Where(l=>l.NativeWetMean.HasValue && Math.Abs(l.NativeWetMean.Value-wet)<=.1),pick);
        }
        internal static double? Average(double[] values) => values.Length == 0 ? (double?)null : values.Average();
        internal static double? Latest(double[] values) => values.Length == 0 ? (double?)null : values.Last();
        internal static double? Ratio(IEnumerable<LiveLap> laps, out int samples)
        {
            var pairs = (laps ?? Enumerable.Empty<LiveLap>()).Where(l => Usable(l) && Positive(Fuel(l)) && Positive(Ve(l))).ToList();
            pairs = pairs.Skip(Math.Max(0,pairs.Count - 5)).ToList(); samples = pairs.Count;
            return samples < 2 ? (double?)null : pairs.Sum(l => l.Fuel) / pairs.Sum(l => l.Energy);
        }
        internal static double? Range(double? quantity, double? usage, double reserve = 0)
            => quantity >= 0 && usage > 0 && !double.IsInfinity(quantity.Value) && !double.IsInfinity(usage.Value) && reserve >= 0
                ? Math.Max(0, quantity.Value - reserve) / usage.Value : (double?)null;
        internal static double? SafeRange(double? fuel, double? fuelUse, bool hasVe, double? ve, double? veUse)
        {
            double? f = Range(fuel, fuelUse, 1), e = Range(ve, veUse, 2);
            return !hasVe ? f : f.HasValue && e.HasValue ? Math.Min(f.Value,e.Value) : (double?)null;
        }
        internal static double? Needed(double? laps, double? usage)
            => laps == 0 ? 0 : laps > 0 && usage > 0 && !double.IsInfinity(laps.Value) && !double.IsInfinity(usage.Value) ? laps * usage : null;
        internal static int? RequiredStops(double? laps, double? fuel, double? capacity, double? fuelUse, bool hasVe, double? ve, double? veUse)
        {
            if (laps == 0) return 0;
            int? Stops(double? quantity, double? cap, double? use, double reserve)
            {
                if (!(laps > 0 && laps < 10000 && quantity >= 0 && quantity <= cap && cap > reserve && use > 0)) return null;
                double n = Math.Max(0, laps.Value * use.Value - Math.Max(0,quantity.Value-reserve)) / (cap.Value-reserve);
                return n >= 0 && n < 10000 ? (int?)Math.Ceiling(n-1e-9) : null;
            }
            int? f = Stops(fuel,capacity,fuelUse,1), e = Stops(ve,100,veUse,2);
            return !hasVe ? f : f.HasValue && e.HasValue ? Math.Max(f.Value,e.Value) : (int?)null;
        }
        internal static double? Pace(IEnumerable<LiveLap> laps, bool validOnly)
            => Average(StrategicRecent((laps ?? Enumerable.Empty<LiveLap>()).Where(l => !validOnly || !l.Invalid), l => l.Time));
        // Estimate the distance our car still drives, not the leader's number of remaining laps.
        // The flag is shown when the overall leader reaches the line after time / distance expires.
        internal static double? RaceRange(double ourFraction, int ourFinish, double? ourPace,
            int leaderLaps, double leaderFraction, int leaderFinish, double? leaderPace, int maxLaps, double? seconds, bool weLead)
        {
            if (ourFinish == 1) return 0;
            if (ourFinish != 0 || !(ourFraction >= 0 && ourFraction < 1) || leaderLaps < 0 ||
                !(leaderFraction >= 0 && leaderFraction < 1) || leaderFinish < 0 || leaderFinish > 1) return null;
            double rest = 1 - ourFraction;
            if (leaderFinish == 1) return rest;
            bool byLaps = maxLaps > 0 && maxLaps < 10000;
            if (byLaps && weLead) return Math.Max(0, maxLaps - leaderLaps - ourFraction);
            if (!(leaderPace > 0 && leaderPace < 3600 && ourPace > 0 && ourPace < 3600)) return null;
            double untilFlag;
            if (byLaps) untilFlag = Math.Max(0, maxLaps - leaderLaps - leaderFraction) * leaderPace.Value;
            else
            {
                if (!(seconds >= 0 && seconds < 1e6)) return null;
                double leaderRest = (1 - leaderFraction) * leaderPace.Value;
                untilFlag = leaderRest + Math.Max(0, Math.Ceiling((seconds.Value - leaderRest) / leaderPace.Value - 1e-9)) * leaderPace.Value;
            }
            return rest + Math.Max(0, Math.Ceiling((untilFlag - rest * ourPace.Value) / ourPace.Value - 1e-9));
        }
        // Pit Window B2: five candidate entry laps ending at the last reachable entry.
        // Each candidate preserves the current minimum stop count, with remaining stints balanced by distance.
        // Targets are levels AFTER service (not additions); reserve stays inside the calculation.
        internal sealed class PitOption
        {
            public int lap;
            public double? veTarget, fuelTarget, veAdd, fuelAdd;
            public bool feasible;
        }
        internal static PitOption[] PitOptions(int lap, double position, double length, double? entry,
            double? remaining, int? stops, double? safeRange, double? fuel, double? capacity,
            double? fuelUse, bool hasVe, double? ve, double? veUse)
        {
            int? end = LastEntry(lap,position,length,entry,safeRange);
            if (!end.HasValue || !(remaining > 0 && remaining < 10000 && stops > 0 && stops < 10000 &&
                fuel >= 0 && capacity > 1 && fuel <= capacity && fuelUse > 0) ||
                hasVe && !(ve >= 0 && ve <= 100 && veUse > 0)) return new PitOption[0];
            int first = lap + (position > entry.Value ? 1 : 0);
            double distance = (entry.Value-position+length)%length/length;
            var options = new List<PitOption>();
            for(int t=Math.Max(first,end.Value-4);t<=end.Value;t++)
            {
                double before = distance + t-first;
                if (before >= remaining.Value) continue; // no stop after the projected finish
                double after = (remaining.Value-before)/stops.Value;
                double fAt = Math.Max(0,fuel.Value-before*fuelUse.Value);
                double fTarget = Math.Max(fAt,after*fuelUse.Value+1);
                double? vAt = hasVe ? (double?)Math.Max(0,ve.Value-before*veUse.Value) : null;
                double? vTarget = hasVe ? (double?)Math.Max(vAt.Value,after*veUse.Value+2) : null;
                bool feasible = fTarget <= capacity.Value+1e-8 && (!hasVe || vTarget <= 100+1e-8);
                // round up to avoid suggesting an insufficient integer target
                double? f = feasible ? (double?)Math.Min(capacity.Value,Math.Ceiling(fTarget*10-1e-8)/10) : null;
                double? v = feasible && hasVe ? (double?)Math.Min(100,Math.Ceiling(vTarget.Value-1e-8)) : null;
                options.Add(new PitOption {lap=t,feasible=feasible,fuelTarget=f,veTarget=v,
                    fuelAdd=f.HasValue?Math.Max(0,f.Value-fAt):(double?)null,
                    veAdd=v.HasValue?Math.Max(0,v.Value-vAt.Value):(double?)null});
            }
            return options.ToArray();
        }

        // Longitudinal estimate only. A future validated pit geometry supplies the actual route to the box.
        internal static int? LastEntry(int lap, double position, double length, double? entry, double? safeRange)
        {
            if (!(lap >= 1 && length > 100 && position >= 0 && position < length && entry >= 0 && entry < length && safeRange >= 0 && safeRange < 10000)) return null;
            double distance = (entry.Value - position + length) % length / length;
            if (safeRange.Value + 1e-9 < distance) return null;
            return lap + (position > entry.Value ? 1 : 0) + (int)Math.Floor(safeRange.Value - distance + 1e-9);
        }
    }

    // The best clean lap of the session, point by point (about ten a second), one list per measure: what the lap analysis
    // on the map draws. Seconds from the line, metres, km/h, 0 to 1, °C.
    public class LapTrace
    {
        [JsonProperty("n")] public int N;
        [JsonProperty("t")] public double Time;
        [JsonProperty("time")] public List<double> Clock = new List<double>();
        [JsonProperty("dist")] public List<double> Dist = new List<double>();
        [JsonProperty("x")] public List<double> X = new List<double>();
        [JsonProperty("z")] public List<double> Z = new List<double>();
        [JsonProperty("speed")] public List<double> Speed = new List<double>();
        [JsonProperty("throttle")] public List<double> Throttle = new List<double>();
        [JsonProperty("brake")] public List<double> Brake = new List<double>();
        [JsonProperty("steer")] public List<double> Steer = new List<double>();
        [JsonProperty("gear")] public List<int> Gear = new List<int>();
        [JsonProperty("rideF")] public List<double> RideFront = new List<double>();
        [JsonProperty("rideR")] public List<double> RideRear = new List<double>();
        [JsonProperty("temp")] public List<double>[] Temp = { new List<double>(), new List<double>(), new List<double>(), new List<double>() };
        [JsonProperty("slip")] public List<double>[] Slip = { new List<double>(), new List<double>(), new List<double>(), new List<double>() };

        static double Round(double value, int digits) => Math.Round(value, digits, MidpointRounding.AwayFromZero);

        public void Add(Sample s, double since)
        {
            Clock.Add(Round(since, 2)); Dist.Add(Round(s.LapDist, 1)); X.Add(Round(s.X, 1)); Z.Add(Round(s.Z, 1)); Speed.Add(Round(s.Speed, 1));
            Throttle.Add(Round(s.Throttle, 2)); Brake.Add(Round(s.BrakePedal, 2)); Steer.Add(Round(s.Steer, 2)); Gear.Add(s.Gear);
            RideFront.Add(Round(s.RideFront * 1000, 0)); RideRear.Add(Round(s.RideRear * 1000, 0));
            for (int i = 0; i < 4; i++) { Temp[i].Add(Round(s.Wheels[i].Surface, 0)); Slip[i].Add(Round(s.Wheels[i].Slip, 2)); }
        }
    }

    // The session in numbers, wheel by wheel (FL, FR, RL, RR), on track above 60 km/h: averages and extremes. An extreme is
    // taken on a one-second average, so a lock, a slide or a kerb does not count. °C, kPa, mm, percent.
    public class Expert
    {
        [JsonProperty("samples")] public int Samples;
        [JsonProperty("tyreTemp")] public double[] TyreTemp = new double[4];
        [JsonProperty("tyreTempMax")] public double[] TyreTempMax = new double[4];
        [JsonProperty("kpa")] public double[] Pressure = new double[4];
        [JsonProperty("kpaMax")] public double[] PressureMax = new double[4];
        [JsonProperty("spread")] public double[] Spread = new double[4];
        [JsonProperty("spreadMin")] public double[] SpreadMin = new double[4];
        [JsonProperty("brake")] public double[] Brake = new double[4];
        [JsonProperty("brakeMax")] public double[] BrakeMax = new double[4];
        [JsonProperty("ride")] public double[] Ride = new double[4];
        [JsonProperty("rideMin")] public double[] RideMin = new double[4];
        [JsonProperty("tyreLeft")] public double[] TyreLeft = new double[4];
        [JsonProperty("oil")] public double Oil;
        [JsonProperty("oilMax")] public double OilMax;
        [JsonProperty("water")] public double Water;
        [JsonProperty("waterMax")] public double WaterMax;
    }

    class ExpertState
    {
        // Per measure: running sum, and the extreme of its one-second average (ten samples).
        class Measure
        {
            double sum, window; readonly Queue<double> last = new Queue<double>();
            public double Extreme = double.NaN;
            public void Add(double value, bool high)
            {
                sum += value; last.Enqueue(value); window += value;
                if (last.Count > 10) window -= last.Dequeue();
                if (last.Count < 10) return;
                double mean = window / 10;
                if (double.IsNaN(Extreme) || (high ? mean > Extreme : mean < Extreme)) Extreme = mean;
            }
            public double Mean(int count) => count > 0 ? sum / count : 0;
        }

        int count;
        readonly Measure[] temp = New(), kpa = New(), spread = New(), brake = New(), ride = New();
        readonly Measure oil = new Measure(), water = new Measure();
        double[] left = new double[4];

        static Measure[] New() => new[] { new Measure(), new Measure(), new Measure(), new Measure() };
        static double Round(double value, int digits) => double.IsNaN(value) ? 0 : Math.Round(value, digits, MidpointRounding.AwayFromZero);

        public void Add(Sample s)
        {
            count++;
            for (int i = 0; i < 4; i++)
            {
                var w = s.Wheels[i];
                temp[i].Add(w.Surface, true); kpa[i].Add(w.Pressure, true); spread[i].Add(w.Spread, false);
                brake[i].Add(w.Brake, true); ride[i].Add(w.Ride * 1000, false);
                left[i] = w.Wear * 100;
            }
            oil.Add(s.Oil, true); water.Add(s.Water, true);
        }

        public Expert Result()
        {
            if (count < 50) return null;
            var e = new Expert { Samples = count, Oil = Round(oil.Mean(count), 1), OilMax = Round(oil.Extreme, 1), Water = Round(water.Mean(count), 1), WaterMax = Round(water.Extreme, 1) };
            for (int i = 0; i < 4; i++)
            {
                e.TyreTemp[i] = Round(temp[i].Mean(count), 1); e.TyreTempMax[i] = Round(temp[i].Extreme, 1);
                e.Pressure[i] = Round(kpa[i].Mean(count), 1); e.PressureMax[i] = Round(kpa[i].Extreme, 1);
                e.Spread[i] = Round(spread[i].Mean(count), 1); e.SpreadMin[i] = Round(spread[i].Extreme, 1);
                e.Brake[i] = Round(brake[i].Mean(count), 0); e.BrakeMax[i] = Round(brake[i].Extreme, 0);
                e.Ride[i] = Round(ride[i].Mean(count), 1); e.RideMin[i] = Round(ride[i].Extreme, 1);
                e.TyreLeft[i] = Round(left[i], 1);
            }
            return e;
        }
    }

    public class LiveStop
    {
        [JsonProperty("lap")] public int Lap;
        [JsonProperty("lane")] public double Lane;
        [JsonProperty("stopped")] public double Stationary;
        [JsonProperty("fuel")] public double Fuel;
        [JsonProperty("ve")] public double Energy;
        [JsonProperty("tyres")] public int Tyres;
        [JsonProperty("repair")] public bool Repair;
        // Where the lane was entered and left (metres into the lap) and who drove: for the mur des stands only.
        [JsonIgnore] public double EntryDist, ExitDist;
        [JsonIgnore] public string Driver;
    }

    public class LiveSession
    {
        [JsonProperty("at")] public long At;
        [JsonProperty("track")] public string Track;
        [JsonProperty("car")] public string Car;
        [JsonProperty("class")] public string Class;
        [JsonProperty("driver")] public string Driver;
        [JsonProperty("session")] public int Session;
        [JsonProperty("capacity")] public double FuelCapacity;
        [JsonProperty("laps")] public List<LiveLap> Laps = new List<LiveLap>();
        [JsonProperty("stops")] public List<LiveStop> Stops = new List<LiveStop>();
        [JsonProperty("service", NullValueHandling = NullValueHandling.Ignore)] public ServiceTimes Service;
        [JsonProperty("game", NullValueHandling = NullValueHandling.Ignore)] public GameForecast Game;
        [JsonProperty("trace", NullValueHandling = NullValueHandling.Ignore)] public LapTrace Trace;
        [JsonProperty("expert", NullValueHandling = NullValueHandling.Ignore)] public Expert Expert;
        // Took at least one reading of a game version not verified (LmuGuard.cs): never sent, never in the mémo, whatever
        // the version is when it ends. Kept on this PC only, not in the file.
        [JsonIgnore] public bool Unverified;
    }

    // Turns the samples (ten a second) into laps and stops; Done is called with each finished session.
    public class Recorder
    {
        class LapState
        {
            public Sample Start;
            public double Top, TrackSum, WetSum;
            public double[] Temps = new double[4], Brakes = new double[4];
            public int Count, TrackCount;
            public bool Pit, EnergyComplete;
            public bool PhaseSeen, NonGreen;
            public int WetCount;
            public double NativeWetSum;
            public LapTrace Trace = new LapTrace();
        }

        class StopState
        {
            public double Enter, StopStart, StopEnd;
            public Sample Before, After;
            public bool Stopped;
        }

        readonly Func<DateTime> now;
        readonly Action<LiveSession> done;
        LiveSession session;
        ExpertState expert;
        Sample last;
        LapState lap;
        StopState stop;
        int idle;
        bool onTrack; // out of the pit lane at least once in this session

        readonly Func<string> setup;
        readonly Func<double?> light;

        public Recorder(Func<DateTime> now, Action<LiveSession> done, Func<string> setup = null, Func<double?> light = null) { this.now = now; this.done = done; this.setup = setup; this.light = light; }

        // The session being driven (its stops and best lap), read by the mur des stands on the same thread.
        public LiveSession Current => session;

        public void Flush()
        {
            if (session != null && session.Laps.Count > 0) { session.Expert = expert?.Result(); done(session); }
            session = null; lap = null; stop = null; onTrack = false; expert = null;
        }

        static double Round(double value, int digits) => Math.Round(value, digits, MidpointRounding.AwayFromZero);

        // One sample (ok=false when the game is closed or nobody drives). verified=false: the reading is of a game version
        // not verified, the session it goes to is marked for good.
        public void Feed(Sample s, bool ok, bool verified = true)
        {
            if (!ok || !s.Realtime)
            {
                // Back to the menus for about 2 minutes: the session is over.
                if (++idle > 1200) { Flush(); idle = 0; }
                return;
            }
            idle = 0;
            if (session != null && (s.Session != last.Session || s.Track != last.Track || s.Car != last.Car || s.ET + 5 < last.ET)) Flush();
            if (session == null)
            {
                session = new LiveSession { At = new DateTimeOffset(now()).ToUnixTimeMilliseconds(), Track = s.Track, Car = s.Car, Class = s.Class, Driver = s.Driver, Session = s.Session };
                lap = new LapState { Start = s, EnergyComplete = EnergyMath.AtLine(s) };
                last = default;
                expert = new ExpertState();
            }
            if (!verified) { session.Unverified = true; lap.EnergyComplete = false; }
            if (last.Realtime && (s.ET - last.ET > 2 || s.LapsDone < last.LapsDone || s.LapsDone > last.LapsDone + 1)) lap.EnergyComplete = false;
            if (s.Session >= 10 && s.Session <= 13 && s.GamePhase >= 1 && s.GamePhase <= 8) { lap.PhaseSeen = true; if(s.GamePhase != 5) lap.NonGreen = true; }
            if (s.WetAverage >= 0 && s.WetAverage <= 1) { lap.WetCount++; lap.NativeWetSum += s.WetAverage; }
            session.FuelCapacity = s.FuelCapacity;
            if (s.Speed > lap.Top && !s.InPits) lap.Top = s.Speed;
            if (s.InPits) lap.Pit = true;
            else if (s.Speed > 60)
            {
                for (int i = 0; i < 4; i++) { lap.Temps[i] += s.Wheels[i].Temp; lap.Brakes[i] += s.Wheels[i].Brake; }
                lap.Count++;
                expert.Add(s);
            }
            lap.TrackSum += s.TrackTemp;
            if (s.Wet >= 0 && s.Wet <= 1) lap.WetSum += s.Wet;
            lap.TrackCount++;
            PitStop(s);
            if (!s.InPits) onTrack = true;
            // The lap point by point, from its start on the line; a lap through the pits is not kept anyway.
            if (!lap.Pit && lap.Trace.Clock.Count < 12000) lap.Trace.Add(s, s.ET - lap.Start.ET);
            if (s.LapsDone > last.LapsDone && last.Realtime) CloseLap(s);
            last = s;
        }

        void CloseLap(Sample s)
        {
            Sample start = lap.Start;
            var output = new LiveLap
            {
                N = s.LapsDone, Time = Round(s.LastLap, 3), Top = Round(lap.Top, 1), Compound = s.FrontCompound, Rain = Round(s.Rain, 2),
                AirTemp = Round(s.AirTemp, 1), Invalid = s.Invalid, Pit = lap.Pit, EnergyComplete = lap.EnergyComplete && s.LapsDone == start.LapsDone + 1, Setup = setup?.Invoke(), Light = light?.Invoke()
            };
            output.NonGreen = lap.PhaseSeen ? (bool?)lap.NonGreen : null;
            output.NativeWetMean = lap.WetCount > 0 ? (double?)Round(lap.NativeWetSum/lap.WetCount,3) : null;
            // The three sectors, only when the game gave all of them for this lap.
            if (s.LastSector1 > 0 && s.LastSector2 > s.LastSector1 && s.LastLap > s.LastSector2)
            {
                output.S1 = Round(s.LastSector1, 3);
                output.S2 = Round(s.LastSector2 - s.LastSector1, 3);
                output.S3 = Round(s.LastLap - s.LastSector2, 3);
            }
            if (!string.IsNullOrEmpty(s.RearCompound) && s.RearCompound != s.FrontCompound) output.Compound += " / " + s.RearCompound;
            if (lap.TrackCount > 0)
            {
                output.TrackTemp = Round(lap.TrackSum / lap.TrackCount, 1);
                output.Wet = Round(lap.WetSum / lap.TrackCount, 2);
            }
            // Used during the lap; nothing when a stop refilled or changed it.
            output.FuelMeasured = start.FuelCapacity > 0 && s.FuelCapacity > 0 && Math.Abs(start.FuelCapacity - s.FuelCapacity) <= .1 && start.Fuel >= 0 && start.Fuel <= start.FuelCapacity + .05 && s.Fuel >= 0 && s.Fuel <= s.FuelCapacity + .05;
            // Keep historical recordings intact; the DEV calculation uses the quality metadata above.
            if (start.Fuel - s.Fuel > 0 && !lap.Pit) output.Fuel = Round(start.Fuel - s.Fuel, 3);
            output.VeMeasured = start.Energy >= 0 && start.Energy <= 100 && s.Energy >= 0 && s.Energy <= 100;
            if (start.Energy - s.Energy > 0 && !lap.Pit) output.Energy = Round(start.Energy - s.Energy, 3);
            for (int i = 0; i < 4; i++)
            {
                double used = start.Wheels[i].Wear - s.Wheels[i].Wear;
                if (used >= 0 && !lap.Pit) output.Wear[i] = Round(used * 100, 3);
                if (lap.Count > 0)
                {
                    output.Temp[i] = Round(lap.Temps[i] / lap.Count, 1);
                    output.Brake[i] = Round(lap.Brakes[i] / lap.Count, 0);
                }
                output.Pressure[i] = Round(s.Wheels[i].Pressure, 1);
            }
            // LMU sometimes counts a lap on track without a time (-1): kept for its fuel and tyres, without the time.
            if (output.Time > 0 || !lap.Pit)
            {
                output.Time = Math.Max(output.Time, 0);
                session.Laps.Add(output);
            }
            // The session's fastest clean lap keeps its trace: a timed, valid lap away from the pits, started on the line.
            if (output.Time > 0 && !output.Invalid && !lap.Pit && start.LapsDone > 0 && lap.Trace.Clock.Count > 50 && (session.Trace == null || output.Time < session.Trace.Time))
            {
                lap.Trace.N = output.N;
                lap.Trace.Time = output.Time;
                session.Trace = lap.Trace;
            }
            lap = new LapState { Start = s, EnergyComplete = s.LapsDone == start.LapsDone + 1 && s.ET - last.ET <= 2 && EnergyMath.AtLine(s) };
        }

        // A stop: from the pit lane entry to its exit, with the time stopped in the box and what changed meanwhile.
        void PitStop(Sample s)
        {
            // Only a lane entered from the track: leaving the garage is not a stop.
            if (s.InPits && stop == null) { if (onTrack) stop = new StopState { Enter = s.ET, Before = s }; }
            else if (s.InPits)
            {
                // Stopped in the box (LMU's pit state is not reliable: 4, not 3, while serviced).
                if (s.Speed < 1)
                {
                    // What changed is counted from the lane entry: the game may serve as soon as the car stops.
                    if (!stop.Stopped) { stop.Stopped = true; stop.StopStart = s.ET; }
                    stop.StopEnd = s.ET; stop.After = s;
                }
            }
            else if (stop != null)
            {
                var finished = stop;
                stop = null;
                if (!finished.Stopped || finished.StopEnd <= finished.StopStart || s.ET - finished.Enter > 600) return;
                var output = new LiveStop
                {
                    Lap = s.LapsDone, Lane = Round(s.ET - finished.Enter, 2), Stationary = Round(finished.StopEnd - finished.StopStart, 2),
                    Fuel = Round(Math.Max(0, finished.After.Fuel - finished.Before.Fuel), 2), Energy = Round(Math.Max(0, finished.After.Energy - finished.Before.Energy), 2),
                    Repair = finished.After.Damage < finished.Before.Damage,
                    EntryDist = finished.Before.LapDist, ExitDist = s.LapDist, Driver = s.Driver,
                    Tyres = Enumerable.Range(0, 4).Count(i => finished.After.Wheels[i].Wear > finished.Before.Wheels[i].Wear + 0.01)
                };
                session.Stops.Add(output);
            }
        }
    }
}
