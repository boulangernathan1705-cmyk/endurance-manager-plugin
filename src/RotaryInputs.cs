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
        public const string Prefix = JoystickInput.Prefix;
        readonly object gate = new object();
        readonly RotaryManager manager = new RotaryManager();
        RotaryConfig[] config = new RotaryConfig[0];
        long last;
        bool sampled;
        DateTimeOffset lastObservation;
        // Per rotary and position: SimHub already answered « false » for this input (the device reports idle states).
        bool[][] idleSeen = new bool[0][];
        DateTimeOffset?[] lostSince = new DateTimeOffset?[0];
        // A device whose idle inputs all vanish for this long is treated as disconnected (never a guessed position).
        public static readonly TimeSpan DisconnectAfter = TimeSpan.FromSeconds(1);
        // SimHub no longer calls DataUpdate for this long: the positions are no longer trusted.
        public static readonly TimeSpan SilentAfter = TimeSpan.FromSeconds(5);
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
                idleSeen = copy.Select(c => new bool[c.Positions.Length]).ToArray();
                lostSince = new DateTimeOffset?[copy.Length];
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

        // Reads only the mapped inputs. A position without an input simply cannot be detected; it no longer makes
        // the whole rotary unknown. Missing properties (null) count as « not pressed » unless the same input already
        // reported « false » before: then all of them vanishing means the device went away.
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
                    var positions = config[i].Positions;
                    int mapped = 0, missing = 0;
                    bool vanished = false;
                    for (int p = 0; read != null && p < positions.Length; p++)
                    {
                        if (string.IsNullOrEmpty(positions[p].Input)) continue;
                        mapped++;
                        bool? state;
                        try { state = JoystickInput.Read(read, positions[p].Input); }
                        catch { state = null; }
                        if (!state.HasValue) { missing++; if (idleSeen[i][p]) vanished = true; continue; }
                        if (state.Value) active.Add(p + 1); else idleSeen[i][p] = true;
                    }
                    bool lost = mapped == 0 || (missing == mapped && vanished);
                    if (lost) { if (!lostSince[i].HasValue) lostSince[i] = now; }
                    else lostSince[i] = null;
                    bool connected = !(lost && (mapped == 0 || now - lostSince[i].Value >= DisconnectAfter));
                    manager.Observe(i + 1, connected, lost ? null : active, now);
                }
            }
        }

        public RotaryView View(int slot, DateTimeOffset now)
        {
            lock (gate)
            {
                // SimHub stopped calling DataUpdate for several seconds: do not keep showing an old position as live.
                if (sampled && now - lastObservation > SilentAfter)
                    manager.Observe(slot, false, null, now);
                return manager.View(slot, now);
            }
        }
    }
}
