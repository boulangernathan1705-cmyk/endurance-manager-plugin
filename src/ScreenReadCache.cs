using System;
using System.Diagnostics;

namespace EnduranceManager.SimHub
{
    // Small, thread-safe, demand-driven cache for screen metadata only. Null is a valid snapshot.
    internal sealed class ScreenReadCache<T>
    {
        readonly object gate = new object();
        readonly long ttl;
        readonly Func<long> clock;
        bool valid;
        long readAt;
        T value;

        internal ScreenReadCache(TimeSpan lifetime, Func<long> clock = null)
        {
            ttl = (long)(lifetime.TotalSeconds * Stopwatch.Frequency);
            this.clock = clock ?? new Func<long>(Stopwatch.GetTimestamp);
        }

        internal T Read(Func<T> read)
        {
            lock (gate)
            {
                if (valid && clock() - readAt < ttl) return value;
                value = read();
                readAt = clock();
                valid = true;
                return value;
            }
        }

        internal void Invalidate()
        {
            lock (gate) valid = false;
        }
    }
}
