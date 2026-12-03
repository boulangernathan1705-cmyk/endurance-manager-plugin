using System;
using System.Diagnostics;
using System.Globalization;
namespace EnduranceManager.SimHub
{
    // One shared brightness value; no extra LMU request. Fixed is instant; automatic ramps at 20 points/s.
    public sealed class DisplayBrightness
    {
        readonly object gate = new object();
        readonly Func<long> clock;
        long last;
        double level = 100;
        bool started;
        public DisplayBrightness(Func<long> clock = null) { this.clock = clock ?? Stopwatch.GetTimestamp; }
        public static int Target(bool adaptive, int fixedLevel, int minimum, double? light)
        {
            fixedLevel = Math.Max(20, Math.Min(100, fixedLevel));
            minimum = Math.Max(40, Math.Min(100, minimum));
            if (!adaptive) return fixedLevel;
            if (!light.HasValue || double.IsNaN(light.Value) || light.Value < 0 || light.Value > 1) return 100;
            return (int)Math.Round(minimum + (100 - minimum) * light.Value);
        }
        public int Read(bool adaptive, int fixedLevel, int minimum, double? light)
        {
            lock(gate)
            {
                long now = clock();
                int target = Target(adaptive, fixedLevel, minimum, light);
                if (!started || !adaptive) { level = target; started = true; }
                else { double step = Math.Max(0, (now - last) / (double)Stopwatch.Frequency) * 20; level += Math.Max(-step, Math.Min(step, target - level)); }
                last = now;
                return (int)Math.Round(level);
            }
        }
        public static string Shade(int level) => "#" + ((int)Math.Round(255 * (100 - Math.Max(20, Math.Min(100, level))) / 100.0)).ToString("X2", CultureInfo.InvariantCulture) + "000000";
    }
}
