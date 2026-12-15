//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using osu.Game.Beatmaps;
using osu.Game.Scoring;
using osu.Game.Screens.Play;

namespace osu.Game.LocalProfiles
{
    /// <summary>
    /// Patchsu: optional pause penalty (Settings → Patchsu → "Patch 4. Pause PP penalty"), taken from the Ritsu client.
    /// Every pause during a play multiplies its PP by <see cref="MULTIPLIER_PER_PAUSE"/> (7% per pause, compounding).
    /// Unlike Ritsu (where the server only penalises ranked plays) it applies to every beatmap, ranked or not.
    /// Pauses before the first hit object, during a break or after the last hit object are free.
    /// Pauses are recorded on <see cref="ScoreInfo.Pauses"/> by <c>SubmittingPlayer.Pause()</c>.
    /// </summary>
    public static class LocalPausePenalty
    {
        /// <summary>
        /// Multiplier applied to PP once per pause (the same value Ritsu uses).
        /// </summary>
        public const double MULTIPLIER_PER_PAUSE = 0.93;

        /// <summary>
        /// Whether the penalty is turned on (set from the Patchsu settings).
        /// </summary>
        public static bool Enabled { get; internal set; }

        /// <summary>
        /// Loads the beatmap a score was set on, to tell which of its pauses are free (set by <see cref="LocalProfileManager"/>).
        /// Without it every pause costs PP.
        /// </summary>
        internal static Func<BeatmapInfo, IBeatmap?>? GetBeatmap;

        /// <summary>
        /// Penalised pauses per score, so each beatmap is only read once per session (only scores with pauses are in it).
        /// </summary>
        private static readonly ConcurrentDictionary<Guid, (string Hash, int Pauses, int Penalised)> penalised_cache = new ConcurrentDictionary<Guid, (string, int, int)>();

        /// <summary>
        /// Overrides the saved setting for the profile statistics calculated in the current async flow (null: use the setting),
        /// to compare the PP before and after the setting changes.
        /// </summary>
        internal static readonly AsyncLocal<bool?> Override = new AsyncLocal<bool?>();

        /// <summary>
        /// Whether profile statistics apply the penalty, given the saved setting (<see cref="Override"/> wins when set).
        /// </summary>
        public static bool AppliesToStatistics(bool savedSetting) => Override.Value ?? savedSetting;

        /// <summary>
        /// The number of pauses that cost PP on this score (0 while the penalty is off).
        /// </summary>
        public static int GetPenalisedPauses(ScoreInfo score) => Enabled ? CountPenalisedPauses(score) : 0;

        /// <summary>
        /// The number of the score's pauses that cost PP while the penalty is on.
        /// </summary>
        public static int CountPenalisedPauses(ScoreInfo score)
        {
            int pauses = score.Pauses?.Count ?? 0;

            if (pauses == 0)
                return 0;

            string hash = score.BeatmapHash;

            if (penalised_cache.TryGetValue(score.ID, out var cached) && cached.Hash == hash && cached.Pauses == pauses)
                return cached.Penalised;

            IBeatmap? beatmap = null;

            try
            {
                if (score.BeatmapInfo != null && score.BeatmapInfo.Hash == hash)
                    beatmap = GetBeatmap?.Invoke(score.BeatmapInfo);
            }
            catch (Exception)
            {
                // A missing or broken beatmap: every pause counts.
            }

            if (beatmap == null || beatmap.HitObjects.Count == 0)
                return pauses;

            int result = CountPenalisedPauses(score.Pauses!, beatmap);
            penalised_cache[score.ID] = (hash, pauses, result);
            return result;
        }

        /// <summary>
        /// The number of <paramref name="pauses"/> (gameplay times) on <paramref name="beatmap"/> that cost PP while the penalty is on.
        /// </summary>
        public static int CountPenalisedPauses(IList<int> pauses, IBeatmap beatmap)
        {
            if (beatmap.HitObjects.Count == 0)
                return pauses.Count;

            var (first, last) = beatmap.CalculatePlayableBounds();
            int count = 0;

            foreach (int time in pauses)
            {
                if (time >= first && time < last && !isInBreak(time, beatmap))
                    count++;
            }

            return count;
        }

        /// <summary>
        /// Whether <paramref name="time"/> is inside a break that gameplay shows (the same check as <see cref="BreakTracker"/>).
        /// </summary>
        private static bool isInBreak(double time, IBeatmap beatmap)
        {
            foreach (var b in beatmap.Breaks)
            {
                if (b.HasEffect && b.Contains(time))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Applies the penalty for <paramref name="pauseCount"/> pauses to an unpenalised PP value.
        /// </summary>
        public static double Apply(double pp, int pauseCount)
            => pauseCount <= 0 ? pp : pp * Math.Pow(MULTIPLIER_PER_PAUSE, pauseCount);

        /// <summary>
        /// Applies the penalty for the score's pauses (if turned on) to its unpenalised PP value.
        /// </summary>
        public static double Apply(double pp, ScoreInfo score) => Apply(pp, GetPenalisedPauses(score));

        /// <summary>
        /// The total percentage lost to pauses (7 for one pause, 13.5 for two, ...).
        /// </summary>
        public static double TotalPercentLost(int pauseCount)
            => (1 - Math.Pow(MULTIPLIER_PER_PAUSE, pauseCount)) * 100;
    }
}
