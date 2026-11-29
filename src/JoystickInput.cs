// Shared, read-only interpretation of SimHub joystick inputs. No output or mapping operations.
using System;

namespace EnduranceManager.SimHub
{
    public static class JoystickInput
    {
        public const string Prefix = "InputStatus.JoystickPlugin.";
        public static string PropertyOf(string input)
        {
            if (input == null) return null;
            if (input.StartsWith("JoystickPlugin.", StringComparison.Ordinal)) input = "InputStatus." + input;
            return input.StartsWith(Prefix, StringComparison.Ordinal) && input.Length > Prefix.Length && input.Length <= 250
                && !System.Linq.Enumerable.Any(input, char.IsControl) ? input : null;
        }

        public static bool? Read(Func<string, object> read, string property)
        {
            if (read == null || PropertyOf(property) != property || property == null) return null;
            try { return Button(read(property)); } catch { return null; }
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
    }

    // Only learns while explicitly armed. Never consumes an input; the candidate must be
    // a physical joystick property actually observed held, not a Control Mapper output.
    public sealed class JoystickCapture
    {
        readonly object gate = new object();
        DateTimeOffset until;
        string candidate, confirmed;
        int ticket;
        bool armed;
        public bool Pending { get { lock (gate) return armed; } }

        public int Start(DateTimeOffset now)
        {
            lock (gate)
            {
                ticket = ticket == int.MaxValue ? 1 : ticket + 1;
                until = now.AddSeconds(15);
                candidate = confirmed = null;
                armed = true;
                return ticket;
            }
        }
        public void Cancel()
        {
            lock (gate) { armed = false; candidate = confirmed = null; until = default; }
        }
        void Expire(DateTimeOffset now) { if (armed && now >= until) { armed = false; candidate = null; } }

        public void Press(string input, DateTimeOffset now)
        {
            lock (gate)
            {
                Expire(now);
                if (!armed) return;
                var property = JoystickInput.PropertyOf(input);
                if (property != null) candidate = property;
            }
        }

        public void Tick(Func<string, object> read, DateTimeOffset now)
        {
            string property;
            int current;
            lock (gate) { Expire(now); if (!armed || candidate == null) return; property = candidate; current = ticket; }
            bool? state = JoystickInput.Read(read, property);
            lock (gate)
            {
                Expire(now);
                if (!armed || ticket != current || candidate != property || state != true) return;
                confirmed = property;
                candidate = null;
                armed = false;
            }
        }
        public object View(DateTimeOffset now)
        {
            lock (gate)
            {
                Expire(now);
                return new { ticket, armed, property = confirmed };
            }
        }
    }
}
