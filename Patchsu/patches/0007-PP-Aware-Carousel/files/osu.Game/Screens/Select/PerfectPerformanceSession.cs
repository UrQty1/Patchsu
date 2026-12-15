//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu: ported from Ritsu's PerfectPerformanceSession (Ritsu contributors, MIT).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Logging;
using osu.Game.Beatmaps;

namespace osu.Game.Screens.Select
{
    internal enum PerfectPerformanceState
    {
        /// <summary>
        /// Queued for calculation.
        /// </summary>
        Pending,

        Available,

        /// <summary>
        /// The calculation failed, or calculations are turned off and nothing was cached.
        /// </summary>
        Unavailable,
    }

    internal readonly record struct PerfectPerformanceResult(PerfectPerformanceState State, PerfectPerformanceValue Value = default)
    {
        public static readonly PerfectPerformanceResult UNAVAILABLE = new PerfectPerformanceResult(PerfectPerformanceState.Unavailable);
    }

    /// <summary>
    /// Perfect-play PP for one filter setup (ruleset + mods). Values come from the cache straight away;
    /// missing ones are calculated one by one in the background and reported through the <c>changed</c> callback.
    /// </summary>
    internal sealed class PerfectPerformanceSession : IDisposable
    {
        /// <summary>
        /// While calculating, progress is reported at most this often.
        /// </summary>
        private const int report_interval = 250;

        private readonly object sync = new object();
        private readonly Dictionary<Guid, PerfectPerformanceResult> results = new Dictionary<Guid, PerfectPerformanceResult>();

        /// <summary>
        /// The beatmap file each result is for: the session lives across filter changes, so an edited beatmap is looked up again.
        /// </summary>
        private readonly Dictionary<Guid, string> resultHashes = new Dictionary<Guid, string>();
        private readonly Queue<BeatmapInfo> queue = new Queue<BeatmapInfo>();
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();

        private readonly Func<BeatmapInfo, PerfectPerformanceValue?> tryCached;
        private readonly Func<BeatmapInfo, CancellationToken, PerfectPerformanceValue?> calculate;
        private readonly Action flush;
        private readonly Action<PerfectPerformanceSession> changed;
        private readonly bool allowCalculations;

        private bool running;
        private int completed;
        private int failures;

        public PerfectPerformanceSession(PerfectPerformanceCache.Lookup lookup, Action flush, Action<PerfectPerformanceSession> changed, bool allowCalculations)
            : this(b => lookup.TryGet(b, out var value) ? value : null, lookup.Calculate, flush, changed, allowCalculations)
        {
        }

        public PerfectPerformanceSession(Func<BeatmapInfo, PerfectPerformanceValue?> tryCached, Func<BeatmapInfo, CancellationToken, PerfectPerformanceValue?> calculate,
                                         Action flush, Action<PerfectPerformanceSession> changed, bool allowCalculations)
        {
            this.tryCached = tryCached;
            this.calculate = calculate;
            this.flush = flush;
            this.changed = changed;
            this.allowCalculations = allowCalculations;
        }

        /// <summary>
        /// Whether beatmaps are being calculated right now.
        /// </summary>
        public bool IsCalculating
        {
            get
            {
                lock (sync)
                    return running;
            }
        }

        /// <summary>
        /// How many of the beatmaps asked for so far have a final result (available or not).
        /// </summary>
        public (int completed, int total) Progress
        {
            get
            {
                lock (sync)
                    return (completed, results.Count);
            }
        }

        public PerfectPerformanceResult Get(BeatmapInfo beatmap)
        {
            lock (sync)
            {
                if (results.TryGetValue(beatmap.ID, out var existing))
                {
                    if (existing.State == PerfectPerformanceState.Pending || resultHashes.GetValueOrDefault(beatmap.ID) == beatmap.Hash)
                        return existing;

                    // The beatmap changed since (edited and saved): look it up again.
                    results.Remove(beatmap.ID);
                    completed--;
                }

                resultHashes[beatmap.ID] = beatmap.Hash;

                if (cancellation.IsCancellationRequested)
                    return PerfectPerformanceResult.UNAVAILABLE;

                PerfectPerformanceValue? cached;

                try
                {
                    cached = tryCached(beatmap);
                }
                catch (Exception e)
                {
                    if (failures++ < 5)
                        Logger.Error(e, $"Perfect-play PP cache lookup failed for beatmap {beatmap.ID}");

                    cached = null;
                }

                if (cached != null)
                {
                    completed++;
                    return results[beatmap.ID] = new PerfectPerformanceResult(PerfectPerformanceState.Available, cached.Value);
                }

                if (!allowCalculations)
                {
                    completed++;
                    return results[beatmap.ID] = PerfectPerformanceResult.UNAVAILABLE;
                }

                var pending = new PerfectPerformanceResult(PerfectPerformanceState.Pending);
                results[beatmap.ID] = pending;
                queue.Enqueue(beatmap);

                if (!running)
                {
                    running = true;
                    changed(this);
                    Task.Run(run);
                }

                return pending;
            }
        }

        private void run()
        {
            var sinceLastReport = Stopwatch.StartNew();

            try
            {
                while (true)
                {
                    BeatmapInfo beatmap;

                    lock (sync)
                    {
                        cancellation.Token.ThrowIfCancellationRequested();

                        if (queue.Count == 0)
                        {
                            running = false;
                            break;
                        }

                        beatmap = queue.Dequeue();
                    }

                    PerfectPerformanceValue? value;

                    try
                    {
                        value = calculate(beatmap, cancellation.Token);
                    }
                    catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception e)
                    {
                        if (failures < 5 && e is not OperationCanceledException)
                            Logger.Error(e, $"Perfect-play PP calculation failed for beatmap {beatmap.ID}");

                        value = null;
                    }

                    lock (sync)
                    {
                        results[beatmap.ID] = value != null
                            ? new PerfectPerformanceResult(PerfectPerformanceState.Available, value.Value)
                            : PerfectPerformanceResult.UNAVAILABLE;

                        completed++;
                        if (value == null)
                            failures++;
                    }

                    if (sinceLastReport.ElapsedMilliseconds >= report_interval)
                    {
                        sinceLastReport.Restart();
                        changed(this);
                    }
                }

                changed(this);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                Logger.Error(e, "Perfect-play PP calculation stopped");

                lock (sync)
                {
                    running = false;

                    foreach (var id in new List<Guid>(results.Keys))
                    {
                        if (results[id].State != PerfectPerformanceState.Pending)
                            continue;

                        results[id] = PerfectPerformanceResult.UNAVAILABLE;
                        completed++;
                    }

                    queue.Clear();
                }

                changed(this);
            }
            finally
            {
                flush();
            }
        }

        public void Dispose()
        {
            cancellation.Cancel();
            Task.Run(flush);
        }
    }
}
