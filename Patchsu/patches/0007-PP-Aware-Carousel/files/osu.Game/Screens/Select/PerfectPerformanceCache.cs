//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu: perfect-play PP for song select (sorting by PP / farmability, PP groups, PP range filter).
// Ported from Ritsu's perfect-play PP sorting (Ritsu contributors, MIT).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Online.API;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// The PP of a perfect play (SS, full combo) on a beatmap with a given set of mods, and the star rating with those mods.
    /// </summary>
    internal readonly record struct PerfectPerformanceValue(double Performance, double StarRating);

    /// <summary>
    /// Keeps calculated <see cref="PerfectPerformanceValue"/>s on disk, so they only have to be calculated once per beatmap, ruleset and mods.
    /// </summary>
    /// <remarks>
    /// Values are grouped by setup (format, ruleset, difficulty calculator version, mods) and then keyed by beatmap hash, so the
    /// setup isn't repeated for every beatmap. They are kept rounded (PP to 0.01, star rating to 0.001): nothing shows or sorts finer.
    /// </remarks>
    internal sealed class PerfectPerformanceCache
    {
        private const string directory = Patchsu.PatchsuSettings.DIRECTORY;
        private const string filename = "perfect-pp-cache-v2.json";

        /// <summary>
        /// The first version's file (one entry per beatmap and setup, full precision): converted once, then deleted.
        /// </summary>
        private const string old_filename = "perfect-pp-cache.json";

        /// <summary>
        /// Bump to drop every stored value (e.g. when the way values are calculated changes).
        /// </summary>
        private const int format_version = 1;

        private const int save_delay = 5000;

        private static readonly object instance_lock = new object();
        private static PerfectPerformanceCache? instance;

        /// <summary>
        /// The cache stored in <paramref name="storage"/>. All song selects share it (loaded from disk once).
        /// </summary>
        public static PerfectPerformanceCache For(Storage storage)
        {
            lock (instance_lock)
            {
                if (instance == null || instance.gameStorage != storage)
                    instance = new PerfectPerformanceCache(storage);

                return instance;
            }
        }

        private static readonly Dictionary<string, int> difficulty_versions = new Dictionary<string, int>();

        /// <summary>
        /// The ruleset's difficulty calculator version (values from older calculators are never used).
        /// </summary>
        private static int getDifficultyVersion(RulesetInfo rulesetInfo)
        {
            lock (difficulty_versions)
            {
                if (!difficulty_versions.TryGetValue(rulesetInfo.ShortName, out int version))
                {
                    try
                    {
                        version = rulesetInfo.CreateInstance().CreateDifficultyCalculator(new FlatWorkingBeatmap(new Beatmap())).Version;
                    }
                    catch
                    {
                        version = 0;
                    }

                    difficulty_versions[rulesetInfo.ShortName] = version;
                }

                return version;
            }
        }

        /// <summary>
        /// The part of the setup that comes from the mods. Every mod counts here (not only difficulty-changing ones):
        /// e.g. Hidden and No Fail change the PP of a perfect play.
        /// </summary>
        public static string GetModsKey(IEnumerable<Mod>? mods)
            => JsonConvert.SerializeObject((mods ?? Array.Empty<Mod>()).Where(changesPerfectPlay).Select(m => new APIMod(m)).OrderBy(m => m.Acronym, StringComparer.Ordinal));

        /// <summary>
        /// Sudden Death and Perfect only fail plays that a perfect play never fails (neither star rating nor PP uses them),
        /// so they share values with the same mods without them instead of calculating every beatmap again.
        /// </summary>
        private static bool changesPerfectPlay(Mod mod) => mod is not (INoPerformanceMod or ModSuddenDeath or ModPerfect);

        private readonly Storage gameStorage;
        private readonly Storage storage;
        private readonly object sync = new object();
        private readonly object writeLock = new object();
        /// <summary>
        /// Read from disk on first use (from a filter or calculation thread), not when song select asks for the cache on the update thread.
        /// </summary>
        private readonly Lazy<Dictionary<string, Dictionary<string, PerfectPerformanceValue>>> loadedSetups;

        private Dictionary<string, Dictionary<string, PerfectPerformanceValue>> setups => loadedSetups.Value;
        private readonly Timer saveTimer;
        private bool dirty;
        private bool deleteOldFile;

        internal PerfectPerformanceCache(Storage storage)
        {
            gameStorage = storage;
            this.storage = storage.GetStorageForDirectory(directory);
            saveTimer = new Timer(_ => Save(), null, Timeout.Infinite, Timeout.Infinite);
            loadedSetups = new Lazy<Dictionary<string, Dictionary<string, PerfectPerformanceValue>>>(() =>
            {
                var result = load();

                // Converted from the old file: write the new one soon (the old one is deleted once that worked).
                if (deleteOldFile)
                    saveTimer.Change(save_delay, Timeout.Infinite);

                return result;
            });
        }

        private Dictionary<string, Dictionary<string, PerfectPerformanceValue>> load()
        {
            var result = new Dictionary<string, Dictionary<string, PerfectPerformanceValue>>();

            try
            {
                if (storage.Exists(filename))
                {
                    var stored = read<Dictionary<string, Dictionary<string, double[]>>>(filename);

                    foreach (var (setup, values) in stored ?? new Dictionary<string, Dictionary<string, double[]>>())
                    {
                        var target = result[setup] = new Dictionary<string, PerfectPerformanceValue>(values.Count);

                        foreach (var (hash, value) in values)
                        {
                            if (tryCreate(value, out var parsed))
                                target[hash] = parsed;
                        }
                    }
                }
                else if (storage.Exists(old_filename))
                {
                    // "<format>|<ruleset>|<difficulty version>|<beatmap hash>|<mods>" → setup "<format>|<ruleset>|<difficulty version>|<mods>", then hash.
                    var stored = read<Dictionary<string, double[]>>(old_filename);

                    foreach (var (key, value) in stored ?? new Dictionary<string, double[]>())
                    {
                        string[] parts = key.Split('|', 5);

                        if (parts.Length != 5 || !tryCreate(value, out var parsed))
                            continue;

                        string setup = $"{parts[0]}|{parts[1]}|{parts[2]}|{parts[4]}";

                        if (!result.TryGetValue(setup, out var target))
                            result[setup] = target = new Dictionary<string, PerfectPerformanceValue>();

                        target[parts[3]] = parsed;
                    }

                    dirty = deleteOldFile = true;
                    Logger.Log($"Perfect-play PP cache converted to the new format: {result.Sum(s => s.Value.Count)} entries");
                }

                Logger.Log($"Perfect-play PP cache loaded: {result.Sum(s => s.Value.Count)} entries");
                return result;
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to load the perfect-play PP cache, starting from scratch");
                return new Dictionary<string, Dictionary<string, PerfectPerformanceValue>>();
            }
        }

        private T? read<T>(string file)
            where T : class
        {
            using var stream = storage.GetStream(file, FileAccess.Read, FileMode.Open);
            using var reader = new StreamReader(stream);
            using var json = new JsonTextReader(reader);

            return JsonSerializer.CreateDefault().Deserialize<T>(json);
        }

        private static bool tryCreate(double[]? stored, out PerfectPerformanceValue value)
        {
            if (stored != null && stored.Length == 2 && isValid(stored[0]) && isValid(stored[1]))
            {
                value = round(new PerfectPerformanceValue(stored[0], stored[1]));
                return true;
            }

            value = default;
            return false;
        }

        private static PerfectPerformanceValue round(PerfectPerformanceValue value)
            => new PerfectPerformanceValue(Math.Round(value.Performance, 2), Math.Round(value.StarRating, 3));

        /// <summary>
        /// The values of one setup (created empty when there are none yet). Only use it while holding <see cref="sync"/>.
        /// </summary>
        private Dictionary<string, PerfectPerformanceValue> getSetup(string setup)
        {
            lock (sync)
            {
                if (!setups.TryGetValue(setup, out var values))
                    setups[setup] = values = new Dictionary<string, PerfectPerformanceValue>();

                return values;
            }
        }

        private bool tryGet(Dictionary<string, PerfectPerformanceValue> values, string hash, out PerfectPerformanceValue value)
        {
            lock (sync)
                return values.TryGetValue(hash, out value);
        }

        private void set(Dictionary<string, PerfectPerformanceValue> values, string hash, PerfectPerformanceValue value)
        {
            if (!isValid(value.Performance) || !isValid(value.StarRating))
                return;

            lock (sync)
            {
                values[hash] = round(value);

                if (!dirty)
                {
                    dirty = true;
                    saveTimer.Change(save_delay, Timeout.Infinite);
                }
            }
        }

        /// <summary>
        /// Writes pending changes to disk.
        /// </summary>
        public void Save()
        {
            lock (writeLock)
            {
                List<(string Setup, KeyValuePair<string, PerfectPerformanceValue>[] Values)> snapshot;

                lock (sync)
                {
                    if (!dirty)
                        return;

                    dirty = false;
                    saveTimer.Change(Timeout.Infinite, Timeout.Infinite);
                    snapshot = setups.Where(s => s.Value.Count > 0).Select(s => (s.Key, s.Value.ToArray())).ToList();
                }

                try
                {
                    using (var stream = storage.CreateFileSafely(filename))
                    using (var writer = new StreamWriter(stream))
                        write(writer, snapshot);

                    if (deleteOldFile)
                    {
                        deleteOldFile = false;
                        storage.Delete(old_filename);
                    }
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Failed to save the perfect-play PP cache");
                }
            }
        }

        /// <summary>
        /// Readable but compact: one line per beatmap.
        /// </summary>
        private static void write(TextWriter writer, List<(string Setup, KeyValuePair<string, PerfectPerformanceValue>[] Values)> snapshot)
        {
            writer.Write('{');

            for (int i = 0; i < snapshot.Count; i++)
            {
                writer.Write(i == 0 ? "\n  " : ",\n  ");
                writer.Write(JsonConvert.ToString(snapshot[i].Setup));
                writer.Write(": {");

                var values = snapshot[i].Values;

                for (int j = 0; j < values.Length; j++)
                {
                    writer.Write(j == 0 ? "\n    " : ",\n    ");
                    writer.Write(JsonConvert.ToString(values[j].Key));
                    writer.Write(": [");
                    writer.Write(values[j].Value.Performance.ToString("R", CultureInfo.InvariantCulture));
                    writer.Write(", ");
                    writer.Write(values[j].Value.StarRating.ToString("R", CultureInfo.InvariantCulture));
                    writer.Write(']');
                }

                writer.Write("\n  }");
            }

            writer.Write("\n}\n");
        }

        private static bool isValid(double value) => double.IsFinite(value) && value >= 0;

        public Lookup CreateLookup(BeatmapManager beatmapManager, RulesetInfo? ruleset, IReadOnlyList<Mod>? mods) => new Lookup(this, beatmapManager, ruleset, mods);

        /// <summary>
        /// Looks up (or calculates) values for one ruleset and set of mods.
        /// </summary>
        internal sealed class Lookup
        {
            private readonly PerfectPerformanceCache cache;
            private readonly BeatmapManager beatmapManager;
            private readonly RulesetInfo? ruleset;
            private readonly Mod[] mods;
            private readonly string modsKey;

            /// <summary>
            /// The setup's values per ruleset (only one, unless no ruleset was given and each beatmap uses its own).
            /// </summary>
            private readonly Dictionary<string, Dictionary<string, PerfectPerformanceValue>> setupValues = new Dictionary<string, Dictionary<string, PerfectPerformanceValue>>();

            /// <summary>
            /// Ruleset instances by short name. Only used by <see cref="Calculate"/>, which runs on one thread at a time.
            /// </summary>
            private readonly Dictionary<string, Ruleset> rulesetInstances = new Dictionary<string, Ruleset>();

            public Lookup(PerfectPerformanceCache cache, BeatmapManager beatmapManager, RulesetInfo? ruleset, IReadOnlyList<Mod>? mods)
            {
                this.cache = cache;
                this.beatmapManager = beatmapManager;
                this.ruleset = ruleset;

                // ordered like BeatmapDifficultyCache orders them, so values are the same as it would give.
                this.mods = (mods ?? Array.Empty<Mod>()).Where(changesPerfectPlay).OrderBy(m => m.Acronym).Select(m => m.DeepClone()).ToArray();
                modsKey = GetModsKey(this.mods);
            }

            private Dictionary<string, PerfectPerformanceValue>? getValues(BeatmapInfo beatmap)
            {
                if (string.IsNullOrEmpty(beatmap.Hash))
                    return null;

                RulesetInfo rulesetInfo = ruleset ?? beatmap.Ruleset;

                lock (setupValues)
                {
                    if (!setupValues.TryGetValue(rulesetInfo.ShortName, out var values))
                    {
                        values = cache.getSetup($"{format_version}|{rulesetInfo.ShortName}|{getDifficultyVersion(rulesetInfo)}|{modsKey}");
                        setupValues[rulesetInfo.ShortName] = values;
                    }

                    return values;
                }
            }

            public bool TryGet(BeatmapInfo beatmap, out PerfectPerformanceValue value)
            {
                var values = getValues(beatmap);

                if (values != null)
                    return cache.tryGet(values, beatmap.Hash, out value);

                value = default;
                return false;
            }

            public PerfectPerformanceValue? Calculate(BeatmapInfo beatmap, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (TryGet(beatmap, out var cached))
                    return cached;

                var value = calculatePerfectPlay(beatmap, cancellationToken);

                if (value == null)
                    return null;

                var values = getValues(beatmap);
                if (values != null)
                    cache.set(values, beatmap.Hash, value.Value);

                return value;
            }

            /// <summary>
            /// The same steps as <see cref="BeatmapDifficultyCache"/> uses for a perfect play's PP, run here instead of through it: on this lookup's
            /// own thread (the cache has one thread, which song select's star ratings use), without keeping every result in its memory.
            /// </summary>
            private PerfectPerformanceValue? calculatePerfectPlay(BeatmapInfo beatmap, CancellationToken cancellationToken)
            {
                RulesetInfo rulesetInfo = ruleset ?? beatmap.Ruleset;

                if (!rulesetInstances.TryGetValue(rulesetInfo.ShortName, out var rulesetInstance))
                    rulesetInstances[rulesetInfo.ShortName] = rulesetInstance = rulesetInfo.CreateInstance();

                var performanceCalculator = rulesetInstance.CreatePerformanceCalculator();

                if (performanceCalculator == null)
                    return null;

                try
                {
                    var working = new BeatmapDifficultyCache.PlayableCachedWorkingBeatmap(beatmapManager.GetWorkingBeatmap(beatmap));
                    var playable = working.GetPlayableBeatmap(rulesetInstance.RulesetInfo, mods, cancellationToken);

                    var difficulty = rulesetInstance.CreateDifficultyCalculator(working).Calculate(mods, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();

                    var scoreProcessor = rulesetInstance.CreateScoreProcessor();
                    scoreProcessor.Mods.Value = mods;
                    scoreProcessor.ApplyBeatmap(playable);
                    cancellationToken.ThrowIfCancellationRequested();

                    var perfectScore = new ScoreInfo(beatmap, rulesetInstance.RulesetInfo)
                    {
                        Passed = true,
                        Accuracy = 1,
                        Mods = mods,
                        MaxCombo = scoreProcessor.MaximumCombo,
                        Combo = scoreProcessor.MaximumCombo,
                        TotalScore = scoreProcessor.MaximumTotalScore,
                        Statistics = scoreProcessor.MaximumStatistics,
                        MaximumStatistics = scoreProcessor.MaximumStatistics
                    };

                    double pp = performanceCalculator.Calculate(perfectScore, difficulty).Total;

                    if (!isValid(pp) || !isValid(difficulty.StarRating))
                        return null;

                    return round(new PerfectPerformanceValue(pp, difficulty.StarRating));
                }
                catch (Rulesets.UI.BeatmapInvalidForRulesetException)
                {
                    // not convertible to the selected ruleset: no value, like BeatmapDifficultyCache.
                    return null;
                }
            }
        }
    }
}
