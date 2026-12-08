// Ce que l'API locale de LMU (http://localhost:6397, en lecture seule) dit en roulant, pour les chiffres de course
// (Course.cs) : état du jeu et des stands, estimation de l'arrêt par le jeu, état de la voiture, infos de la séance ; et
// une fois par séance la météo prévue, les réglages de la séance, la voiture, le circuit et les pneus. Les réponses
// gardées telles quelles : Course.cs y lit ce qu'il publie. Rien ici ne modifie le jeu.
using System;
using System.Net.Http;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public class GameApi
    {
        const string Root = "http://localhost:6397/";
        readonly HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        int busy, conditionRequested;
        public void RequestConditionRefresh() => System.Threading.Interlocked.Exchange(ref conditionRequested, 1);
        internal static bool ConditionRefreshDue(TimeSpan elapsed, bool requested) => elapsed >= TimeSpan.FromSeconds(5) || (requested && elapsed >= TimeSpan.FromSeconds(1));
        // An answer kept through a failed request, this long at most: older, it is unknown, not « still the same ».
        internal static readonly TimeSpan Keep = TimeSpan.FromSeconds(10);
        DateTime stateOk, estimateOk, conditionOk, infoOk;
        JObject Fresh(JObject read, JObject before, ref DateTime ok, DateTime now)
        {
            if (read != null) { ok = now; return read; }
            return now - ok <= Keep ? before : null;
        }
        DateTime stateAt, conditionAt, infoAt, staticAt;
        string sessionKey;

        // Every 2 s: game state (pit state, closest weather node…) and the game's estimate of the stop as set.
        public volatile JObject State, Estimate;
        // Every 5 s: car condition and session info (clock, wetness, session name).
        public volatile JObject Condition, Info;
        sealed class ConditionReading { public JObject Data; public DateTime At; }
        volatile ConditionReading freshCondition;
        public JArray FreshSuspension()
        {
            var reading = freshCondition;
            if (reading == null || DateTime.UtcNow - reading.At > TimeSpan.FromSeconds(12)) return null;
            var values = reading.Data["suspensionDamage"] as JArray;
            return values?.Count == 4 ? (JArray)values.DeepClone() : null;
        }
        // Once per session: forecast, session settings, car and track, tyres (optimal temperatures, inventory).
        public volatile JObject Weather, Settings, Loading, Tyres;
        volatile Tuple<string, JObject> tyreReading;
        public JObject TyresFor(string key) { var reading = tyreReading; return reading != null && reading.Item1 == key ? reading.Item2 : null; }
        // The setup screen (about 45 KB), once per session with the car standing in the pits or the garage.
        public volatile JObject Setup;
        string setupKey;

        // Hybrid regen level (VM_REGEN_LEVEL of rest/garage/UIScreen/CarSetupOverview), for the Stream Deck.
        // LMU updates this value when the car is in the pits and as it leaves them, NOT while driving (Nathan, 28/11/2026):
        // a change made on track shows only at the next pit exit. So it is read only in the pits and in the 20 s after the
        // pit exit (RegenSchedule), then kept as « last known at pit exit » until the car or the session changes. Never
        // presented as a live value (StreamDeck.RegenSource says where it comes from).
        public sealed class RegenReading
        {
            public string Key;
            public int Level;
            public DateTime At;
            public bool AtPitExit;
        }
        volatile RegenReading deckRegen;
        public RegenReading DeckRegen => deckRegen;
        int regenBusy;
        public bool RegenBusy => regenBusy != 0;

        internal static string RegenKey(Sample s) => s.Track + "|" + s.Car + "|" + s.Session + "|" + s.Id;

        internal static int? ParseRegenLevel(JObject response)
        {
            var values = response?["carSetup"]?["garageValues"] ?? response?["garageValues"] ?? response;
            var item = values?["VM_REGEN_LEVEL"] as JObject;
            if (item == null || (bool?)item["available"] == false) return null;
            var value = item["value"];
            if (value == null || (value.Type != JTokenType.Integer && value.Type != JTokenType.Float && value.Type != JTokenType.String)) return null;
            if (!double.TryParse(value.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double level)
                || double.IsNaN(level) || double.IsInfinity(level) || level < 0 || level > 10 || level != Math.Truncate(level)) return null;
            return (int)level;
        }

        // The 20 kW/step conversion is the requested scale, to be confirmed against the in-game regen MFD.
        internal static string RegenText(int? level) => level.HasValue && level.Value >= 0 && level.Value <= 10
            ? level.Value == 0 ? "OFF" : (level.Value * 20).ToString(System.Globalization.CultureInfo.InvariantCulture) + " kW"
            : "—";

        // The last level read for this car and session (kept after the pits), else null.
        public int? DeckRegenLevel(string key)
        {
            var reading = deckRegen;
            return reading != null && reading.Key == key ? (int?)reading.Level : null;
        }

        public void ClearDeckRegen() => deckRegen = null;

        // One independent read at a time, on the pool, never on the game or SimHub callback thread. A failed read keeps
        // the previous value of the same car and session (it is still the last known one); another key clears it.
        public void ReadDeckRegen(string key, bool atPitExit = false)
        {
            if (System.Threading.Interlocked.Exchange(ref regenBusy, 1) == 1) return;
            try
            {
                var level = ParseRegenLevel(Get("rest/garage/UIScreen/CarSetupOverview"));
                if (level.HasValue) deckRegen = new RegenReading { Key = key, Level = level.Value, At = DateTime.Now, AtPitExit = atPitExit };
                else if (deckRegen?.Key != key) deckRegen = null;
            }
            catch { if (deckRegen?.Key != key) deckRegen = null; }
            finally { System.Threading.Volatile.Write(ref regenBusy, 0); }
        }

        public bool Busy => busy != 0;

        // Another session, or LMU silent for a while (Plugin.Stale): the answers kept are not about what is driven now.
        // Read again at the next calls (2 to 5 s); the session's static answers follow sessionKey as before.
        public void Forget()
        {
            State = Estimate = Condition = Info = null;
            freshCondition = null;
            System.Threading.Interlocked.Exchange(ref conditionRequested, 0);
            tyreReading = null; Weather = Settings = Loading = Tyres = Setup = null;
            sessionKey = setupKey = null; staticAt = stateAt = conditionAt = infoAt = DateTime.MinValue;
            stateOk = estimateOk = conditionOk = infoOk = DateTime.MinValue;
        }

        JObject Get(string path)
        {
            try { return JObject.Parse(Tape.Get(client, Root + path)); }
            catch { return null; }
        }

        // Once a second while driving: what is due, one read after the other. standing: the car stands in the pits, the
        // setup screen can be read. Never throws: it runs on a pool thread.
        public void Read(bool standing = false, string carKey = null)
        {
            if (System.Threading.Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                var now = DateTime.Now;
                // One request at most per second, only on the existing worker. Prioritize a detected impact or repair.
                if (ConditionRefreshDue(now - conditionAt, System.Threading.Volatile.Read(ref conditionRequested) != 0))
                {
                    System.Threading.Interlocked.Exchange(ref conditionRequested, 0);
                    conditionAt = now;
                    var condition = Get("rest/garage/getVehicleCondition");
                    if (condition != null) freshCondition = new ConditionReading { Data = condition, At = DateTime.UtcNow };
                    Condition = Fresh(condition, Condition, ref conditionOk, now);
                }
                if (now - stateAt >= TimeSpan.FromSeconds(2))
                {
                    stateAt = now;
                    State = Fresh(Get("rest/sessions/GetGameState"), State, ref stateOk, now);
                    Estimate = Fresh(Get("rest/strategy/pitstop-estimate"), Estimate, ref estimateOk, now);
                }

                if (now - infoAt >= TimeSpan.FromSeconds(5))
                {
                    infoAt = now;
                    Info = Fresh(Get("rest/watch/sessionInfo"), Info, ref infoOk, now);
                }
                // A new session, or what failed, again 30 s later: the answers that do not change during it.
                string key = Info != null ? (string)Info["session"] + "|" + (string)Info["trackName"] + "|" + carKey : null;
                bool missing = Weather == null || Settings == null || Loading == null || Tyres == null;
                if (key != null && (key != sessionKey || (missing && now - staticAt >= TimeSpan.FromSeconds(30))))
                {
                    if (key != sessionKey) { tyreReading = null; Weather = Settings = Loading = Tyres = null; }
                    sessionKey = key;
                    staticAt = now;
                    Weather = Weather ?? Get("rest/sessions/weather");
                    Settings = Settings ?? Get("rest/sessions");
                    Loading = Loading ?? Get("navigation/GetLoadingScreen");
                    Tyres = Tyres ?? Get("rest/garage/UIScreen/TireManagement");
                    if (Tyres != null && carKey != null) tyreReading = Tuple.Create(carKey, Tyres);
                }
                if (standing && key != null && key != setupKey)
                {
                    var setup = Get("rest/garage/UIScreen/CarSetupOverview");
                    if (setup != null) { Setup = setup; setupKey = key; }
                }
            }
            catch (Exception failure) { Report.Error("GameApi.Read", failure); }
            finally { busy = 0; }
        }
    }

    // When to read the regen level (GameApi.ReadDeckRegen): in the pits every 2 s, and every 2 s during the 20 s after
    // the pit exit (when LMU refreshes it); never on track otherwise (it would only read the same old value again,
    // 3 600 calls an hour before 0.3.0). One per reading loop (10 Hz).
    public sealed class RegenSchedule
    {
        bool wasInPits;
        double exitAt = double.NegativeInfinity, lastAt = double.NegativeInfinity;
        public const double Every = 2, AfterExit = 20;

        // et: the game's clock (s). Returns whether to read now, and whether it is the pit exit window.
        public bool Due(bool hybrid, bool inPits, double et, out bool atPitExit)
        {
            atPitExit = false;
            if (!hybrid) { wasInPits = inPits; return false; }
            if (wasInPits && !inPits) exitAt = et;
            wasInPits = inPits;
            bool window = !inPits && et - exitAt >= 0 && et - exitAt <= AfterExit;
            if (!(inPits || window) || et - lastAt < Every && et >= lastAt) return false;
            lastAt = et;
            atPitExit = window;
            return true;
        }

        public void Reset() { wasInPits = false; exitAt = lastAt = double.NegativeInfinity; }
    }
}
