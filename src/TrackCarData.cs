// Fiches circuit et voiture : ce que le plugin en lit, sans dépendre de qui les fournit. Course.cs ne connaît que ces
// types ; une source (aujourd'hui Lovely Sim Racing, LovelyData.cs) les remplit. Pas de fiche (hors ligne, circuit ou
// voiture inconnus) : null, et les valeurs qui en dépendent restent vides.
using System;
using System.Collections.Generic;

namespace EnduranceManager.SimHub
{
    public interface ITrackCarData
    {
        TrackSheet Track { get; }
        CarSheet Car { get; }
        bool Busy { get; }
        // The track and car being driven (SimHub's TrackId and CarId, and the game's track name). Never throws.
        void Load(string trackId, string trackName, string carId);
        // Who provides the sheets and under which licence, for the credits.
        string Credit { get; }
    }

    // A part of the lap, as shares of the lap (0..1); start > end when it crosses the line.
    public sealed class TrackPart
    {
        public string Number, Name;
        public double Start, End;
        public bool Contains(double fraction) => Start <= End ? fraction >= Start && fraction < End : fraction >= Start || fraction < End;
    }

    public sealed class TrackSheet
    {
        public string Name;
        // Every turn the sheet lists, even one without its share of the lap.
        public int Corners;
        public List<TrackPart> Turns = new List<TrackPart>();
        public List<TrackPart> Straights = new List<TrackPart>();
        // Seconds lost per category (« hyper », « lmp2 », « gt3 »…): drive-through, stop-and-go, pit stop.
        public Dictionary<string, (double? DriveThrough, double? StopGo, double? PitStop)> Times = new Dictionary<string, (double?, double?, double?)>(StringComparer.OrdinalIgnoreCase);
        // When the sheet was fetched from its source (the copy on disk may be older than the source's).
        public DateTime Fetched;
    }

    public sealed class CarSheet
    {
        // The shift light's last step per gear (« R », « N », « 1 »…), in rpm.
        public Dictionary<string, double> Redline = new Dictionary<string, double>(StringComparer.Ordinal);
        public DateTime Fetched;
    }
}
