using System;
using System.Collections.Generic;

namespace EnduranceManager.Commands
{
    // One observed press/release cycle per regen role. SimHub can notify the same press more than once.
    // EM's explicit TriggerRole call is counted by its successful return, not by its role echo.
    // The short outstanding-echo lifetime is only for explicit sends that did not emit a release;
    // ordinary presses are never rate-limited (a new release/press counts even one millisecond later).
    internal sealed class RegenInputEdges
    {
        sealed class State
        {
            public bool Held, Direct, Echo;
            public long Until;
        }
        readonly object gate = new object();
        readonly Dictionary<string, State> roles = new Dictionary<string, State>(StringComparer.Ordinal);
        State For(string role)
        {
            if (!roles.TryGetValue(role, out var s)) roles[role] = s = new State();
            return s;
        }

        public bool Press(string role, long now)
        {
            lock (gate)
            {
                var s = For(role);
                if (s.Held) return false;
                s.Held = true;
                if (s.Direct || now < s.Until)
                {
                    s.Echo = true;
                    return false;
                }
                s.Until = 0;
                return true;
            }
        }

        public void Release(string role)
        {
            lock (gate)
            {
                if (!roles.TryGetValue(role, out var s)) return;
                s.Held = false;
                if (s.Echo) { s.Echo = false; s.Until = 0; }
            }
        }

        public bool BeginDirect(string role, long now, int milliseconds)
        {
            lock (gate)
            {
                var s = For(role);
                if (s.Direct) return false;
                s.Direct = true;
                s.Echo = false;
                s.Until = now + Math.Max(0, milliseconds) + 100;
                return true;
            }
        }

        public void EndDirect(string role, bool sent)
        {
            lock (gate)
            {
                var s = For(role);
                s.Direct = false;
                if (!sent) { s.Until = 0; s.Echo = false; }
            }
        }
    }
}
