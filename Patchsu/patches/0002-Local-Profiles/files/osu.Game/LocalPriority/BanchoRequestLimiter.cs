//Patched for Patchsu
using System;
using System.Threading;
using System.Threading.Tasks;

namespace osu.Game.LocalPriority
{
    /// <summary>
    /// Spaces out every request Patchsu itself sends to osu! (top plays, beatmap and replay downloads, API key tokens), whichever
    /// account or key it goes through: osu!'s API terms ask for no more than 60 requests a minute. One for the whole process.
    /// osu!'s own requests (leaderboards, beatmap lookups…) aren't counted; they're what the official client sends anyway.
    /// </summary>
    public static class BanchoRequestLimiter
    {
        /// <summary>
        /// The shortest time between the starts of two requests.
        /// </summary>
        public const int INTERVAL_MS = 1000;

        private static readonly object sync = new object();

        /// <summary>
        /// When the next request may start (<see cref="Environment.TickCount64"/>).
        /// </summary>
        private static long nextRequestAt;

        /// <summary>
        /// Waits for the caller's turn. Each caller reserves its own slot, so callers waiting together start one by one.
        /// </summary>
        public static Task WaitAsync(CancellationToken token)
        {
            long wait;

            lock (sync)
            {
                long now = Environment.TickCount64;
                long start = Math.Max(now, nextRequestAt);
                nextRequestAt = start + INTERVAL_MS;
                wait = start - now;
            }

            return wait > 0 ? Task.Delay(TimeSpan.FromMilliseconds(wait), token) : Task.CompletedTask;
        }
    }
}
