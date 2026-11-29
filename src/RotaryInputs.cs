// Reads only existing SimHub joystick properties. No button output, no Control Mapper edits.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;

namespace EnduranceManager.SimHub
{
    public sealed class RotaryPositionConfig
    {
        public string Label { get; set; }
        public string Input { get; set; }
        public string Widget { get; set; }
    }

    public sealed class RotaryConfig
    {
        public string Name { get; set; }
        public RotaryDisplayMode Mode { get; set; }
        public int Seconds { get; set; } = 2;
        public RotaryPositionConfig[] Positions { get; set; }
    }

    public sealed class RotaryInputs
    {
        public const string Prefix = "InputStatus.JoystickPlugin.";
        readonly object gate = new object();
        readonly RotaryManager manager = new RotaryManager();
        RotaryConfig[] config = new RotaryConfig[0];
        long last;
        bool sampled;
        DateTimeOffset lastObservation;
        // Validate the entire configuration before replacing it. Empty = no input reads.
        public void Configure(RotaryConfig[] next)
        {
            var copy = Copy(next);
            var definitions = copy.Select(c => new RotaryDefinition(c.Name, c.Positions.Select(p => p.Label).ToArray(),
                c.Positions.Select(p => p.Widget).ToArray(), c.Mode, c.Seconds)).ToArray();
            lock (gate)
            {
                for (int i = 0; i < RotaryDefinition.MaxRotaries; i++)
                    manager.Configure(i + 1, i < definitions.Length ? definitions[i] : null);
                config = copy;
                sampled = false;
            }
        }

        public static RotaryConfig[] Copy(RotaryConfig[] next)
        {
            next = next ?? new RotaryConfig[0];
            if (next.Length > RotaryDefinition.MaxRotaries) throw new ArgumentException("Quatre rotaries au maximum.");
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var copy = new List<RotaryConfig>();
            foreach (var c in next)
            {
                if (c == null || c.Positions == null || c.Positions.Length < 2 || c.Positions.Length > 12)
                    throw new ArgumentException("Chaque rotary doit avoir 2 à 12 positions.");
                if (!Enum.IsDefined(typeof(RotaryDisplayMode), c.Mode) || c.Seconds < 1 || c.Seconds > 10)
                    throw new ArgumentException("Mode ou durée invalide.");
                var positions = new List<RotaryPositionConfig>();
                foreach (var p in c.Positions)
                {
                    if (p == null) throw new ArgumentException("Position manquante.");
                    var input = Text(p.Input, 250);
                    if (!string.IsNullOrEmpty(input) && (!input.StartsWith(Prefix, StringComparison.Ordinal) || input.Length == Prefix.Length || !used.Add(input)))
                        throw new ArgumentException("Entrée joystick invalide ou déjà associée.");
                    positions.Add(new RotaryPositionConfig { Label = Text(p.Label, 80), Input = input, Widget = Text(p.Widget, 80) });
                }
                copy.Add(new RotaryConfig { Name = Text(c.Name, 80), Mode = c.Mode, Seconds = c.Seconds, Positions = positions.ToArray() });
            }
            return copy.ToArray();
        }

        static string Text(string s, int max)
        {
            s = (s ?? "").Trim();
            if (s.Length > max || s.Any(char.IsControl)) throw new ArgumentException("Texte trop long ou invalide.");
            return s;
        }

        public void Tick(Func<string, object> read, DateTimeOffset now, long stamp)
        {
            lock (gate)
            {
                if (config.Length == 0) return;
                if (sampled && stamp - last < Math.Max(1, Stopwatch.Frequency / 20)) return;
                sampled = true;
                last = stamp;
                lastObservation = now;
                for (int i = 0; i < config.Length; i++)
                {
                    var active = new List<int>(2);
                    bool complete = read != null;
                    var positions = config[i].Positions;
                    for (int p = 0; complete && p < positions.Length; p++)
                    {
                        if (string.IsNullOrEmpty(positions[p].Input)) { complete = false; break; }
                        try
                        {
                            bool? state = Button(read(positions[p].Input));
                            if (!state.HasValue) complete = false;
                            else if (state.Value) active.Add(p + 1);
                        }
                        catch { complete = false; }
                    }
                    manager.Observe(i + 1, complete, active, now);
                }
            }
        }

        static bool? Button(object value)
        {
            if (value is bool b) return b;
            if (value is byte || value is sbyte || value is short || value is ushort ||
                value is int || value is uint || value is long || value is ulong ||
                value is float || value is double || value is decimal)
            {
                double n = Convert.ToDouble(value);
                if (n == 0) return false;
                if (n == 1) return true;
            }
            if (value is string s)
            {
                if (bool.TryParse(s, out bool parsed)) return parsed;
                if (s == "0" || s == "1") return s == "1";
            }
            return null;
        }

        public RotaryView View(int slot, DateTimeOffset now)
        {
            lock (gate)
            {
                // If SimHub stops calling DataUpdate, do not show an old position indefinitely.
                if (sampled && now - lastObservation > TimeSpan.FromMilliseconds(500))
                    manager.Observe(slot, false, null, now);
                return manager.View(slot, now);
            }
        }
    }
}
