using System;
namespace EnduranceManager.SimHub
{
    // Live-adjustability is different from setup availability. Only the reported LMP2/LMP3 restriction
    // is confirmed by the pilot; other vehicles keep the existing telemetry heuristic until audited.
    public static class CarCapabilities
    {
        public static bool LiveArb(Sample s)
        {
            string c = (s.Class ?? "").Replace(" ", "").Replace("-", "").Replace("_", "");
            return c.IndexOf("LMP2", StringComparison.OrdinalIgnoreCase) < 0 && c.IndexOf("LMP3", StringComparison.OrdinalIgnoreCase) < 0;
        }
    }
}
