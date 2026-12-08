// Display-only rotary state. No SimHub roles, virtual buttons or game commands.
// A connected rotary retains its last unambiguous observation across a released pulse; no guessed startup position.
using System;
using System.Collections.Generic;

namespace EnduranceManager.SimHub
{
    public enum RotaryDisplayMode { Permanent, Temporary, DashOnly }

    public sealed class RotaryDefinition
    {
        public const int MaxRotaries = 4;
        public const int MaxPositions = 12;
        readonly string[] names, widgets;
        public int Count => names.Length;
        public string Name { get; }
        public RotaryDisplayMode Mode { get; }
        public TimeSpan Duration { get; }

        public RotaryDefinition(string name, string[] positions, string[] widgetIds = null,
            RotaryDisplayMode mode = RotaryDisplayMode.Permanent, int seconds = 2)
        {
            if (positions == null || positions.Length < 2 || positions.Length > MaxPositions)
                throw new ArgumentException("2 à 12 positions requises", nameof(positions));
            if (widgetIds != null && widgetIds.Length != positions.Length)
                throw new ArgumentException("Une association facultative par position", nameof(widgetIds));
            if (!Enum.IsDefined(typeof(RotaryDisplayMode), mode)) throw new ArgumentOutOfRangeException(nameof(mode));
            if (seconds < 1 || seconds > 10) throw new ArgumentOutOfRangeException(nameof(seconds));
            Name = string.IsNullOrWhiteSpace(name) ? "Rotary" : name.Trim();
            Mode = mode;
            Duration = TimeSpan.FromSeconds(seconds);
            names = new string[positions.Length];
            widgets = new string[positions.Length];
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = string.IsNullOrWhiteSpace(positions[i]) ? "Position " + (i + 1) : positions[i].Trim();
                var widget = widgetIds?[i];
                widgets[i] = string.IsNullOrWhiteSpace(widget) ? null : widget.Trim();
            }
        }

        public string LabelAt(int position) => position >= 1 && position <= Count ? names[position - 1] : null;
        public string WidgetAt(int position) => position >= 1 && position <= Count ? widgets[position - 1] : null;
    }

    public sealed class RotaryView
    {
        public string Name { get; }
        public int? Position { get; }
        public string Label { get; }
        public string WidgetId { get; }
        public bool WindowVisible { get; }
        public bool Known => Position.HasValue;
        public bool RecentlyChanged { get; }

        internal RotaryView(RotaryDefinition definition, int? position, bool windowVisible, bool recentlyChanged)
        {
            Name = definition.Name;
            Position = position;
            Label = position.HasValue ? definition.LabelAt(position.Value) : null;
            WidgetId = position.HasValue ? definition.WidgetAt(position.Value) : null;
            WindowVisible = windowVisible && Known;
            RecentlyChanged = recentlyChanged && Known;
        }
    }

    public sealed class RotaryManager
    {
        sealed class Slot
        {
            public RotaryDefinition Definition;
            public int? Position;
            public DateTimeOffset ChangedAt;
        }

        readonly object gate = new object();
        readonly Slot[] slots = new Slot[RotaryDefinition.MaxRotaries];

        // Reconfiguring a rotary invalidates any previous physical observation.
        // Null removes the slot. Slots are independent; 0 configured is valid.
        public void Configure(int rotary, RotaryDefinition definition)
        {
            int i = Index(rotary);
            lock (gate) slots[i] = definition == null ? null : new Slot { Definition = definition };
        }

        // Positions in the physical snapshot are one-based. A complete all-released snapshot retains
        // the last confirmed position (pulse or break-before-make selector). Missing input,
        // conflicting positions, or out-of-range input invalidate it until a new confirmation.
        // Duplicate notifications of the same valid position do not restart a popup.
        public void Observe(int rotary, bool connected, IEnumerable<int> activePositions, DateTimeOffset now)
        {
            int i = Index(rotary);
            lock (gate)
            {
                var slot = slots[i];
                if (slot == null) return;
                int? next = null;
                if (connected && activePositions != null)
                {
                    bool any = false;
                    foreach (var position in activePositions)
                    {
                        any = true;
                        if (position < 1 || position > slot.Definition.Count ||
                            (next.HasValue && next.Value != position))
                        {
                            next = null;
                            break;
                        }
                        next = position;
                    }
                    if (!any) return; // Released pulse: neither a new position nor a popup restart.
                }
                if (slot.Position == next) return;
                slot.Position = next;
                slot.ChangedAt = now;
            }
        }

        public RotaryView View(int rotary, DateTimeOffset now)
        {
            int i = Index(rotary);
            lock (gate)
            {
                var slot = slots[i];
                if (slot == null) return null;
                var mode = slot.Definition.Mode;
                var elapsed = now - slot.ChangedAt;
                bool visible = mode == RotaryDisplayMode.Permanent ||
                    (mode == RotaryDisplayMode.Temporary && elapsed >= TimeSpan.Zero && elapsed < slot.Definition.Duration);
                return new RotaryView(slot.Definition, slot.Position, visible, elapsed >= TimeSpan.Zero && elapsed < TimeSpan.FromSeconds(2));
            }
        }

        static int Index(int rotary)
        {
            if (rotary < 1 || rotary > RotaryDefinition.MaxRotaries) throw new ArgumentOutOfRangeException(nameof(rotary));
            return rotary - 1;
        }
    }
}
