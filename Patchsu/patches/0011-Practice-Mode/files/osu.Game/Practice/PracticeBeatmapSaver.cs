//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using OggVorbisEncoder;
using Encoding = System.Text.Encoding;
using osu.Framework.Extensions;
using osu.Framework.Lists;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Beatmaps.Timing;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Models;
using osu.Game.Patchsu;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Utils;
using Realms;

namespace osu.Game.Practice
{
    /// <summary>
    /// Patchsu: saves the current Practice setup as a plain difficulty in a local "[Practice]" copy of the original beatmap set.
    /// One practice set exists per original set; it is found by a hidden tag in the difficulty metadata.
    /// </summary>
    public sealed class PracticeBeatmapSaver
    {
        public const string SET_TAG_PREFIX = @"patchsu-practice:";
        public const string SETUP_TAG_PREFIX = @"patchsu-practice-setup:";
        internal const string DATA_TAG_PREFIX = @"patchsu-practice-data:";
        public const string SOURCE_TAG_PREFIX = @"patchsu-practice-source:";
        public const string TITLE_SUFFIX = @" [Practice]";
        public const string SYNC_OFFSET_KEY = @"SyncOffsetWithParent";
        public const double INTRO_LEAD_IN_MS = 15_000.0;
        public const double INTRO_FADE_IN_MS = 2_000.0;

        private const int copy_buffer_size = 256 * 1024;
        private const float ogg_quality = 0.5f;
        private const int ogg_encode_frames = 4096;

        private readonly BeatmapManager beatmaps;
        private readonly RealmAccess realm;
        private readonly IBeatmapUpdater? beatmapUpdater;

        public PracticeBeatmapSaver(BeatmapManager beatmaps, RealmAccess realm, IBeatmapUpdater? beatmapUpdater)
        {
            this.beatmaps = beatmaps;
            this.realm = realm;
            this.beatmapUpdater = beatmapUpdater;
        }

        public enum SaveResultKind
        {
            CreatedSet,
            AddedDifficulty,
            Duplicate,
        }

        public readonly record struct SaveResult(SaveResultKind Kind, BeatmapInfo Beatmap);

        /// <summary>
        /// <c>{name} {start}–{end} ×{loops}</c> for one part, <c>{name} {N} parts ×{total loops} ({total length})</c> for several.
        /// </summary>
        public static string GetDefaultDifficultyName(string? originalName, IReadOnlyList<ModPractice.PracticePart> parts, double totalLengthMs)
        {
            string name = originalName?.Trim() ?? string.Empty;
            string suffix;

            if (parts.Count == 1)
                suffix = $@"{ModPractice.FormatTimestamp(parts[0].StartTime)}–{ModPractice.FormatTimestamp(parts[0].EndTime)} ×{Math.Max(1, parts[0].LoopCount)}";
            else
                suffix = $@"{parts.Count} parts ×{parts.Sum(static p => Math.Max(1, p.LoopCount))} ({ModPractice.FormatTimestamp(totalLengthMs)})";

            return name.Length > 0 ? $@"{name} {suffix}" : suffix;
        }

        /// <summary>
        /// The identifier stored in <see cref="SET_TAG_PREFIX"/>: the online ID when the set has one, otherwise its local ID.
        /// </summary>
        public static string GetOriginalSetKey(BeatmapSetInfo set)
            => set.OnlineID > 0 ? set.OnlineID.ToString(CultureInfo.InvariantCulture) : set.ID.ToString(@"N");

        /// <summary>
        /// Digest of the original difficulty and the Practice settings, used to detect duplicate saves.
        /// </summary>
        public static string GetSetupDigest(string originalBeatmapMd5, ModPractice mod)
            => getSetupDigest(originalBeatmapMd5, PracticeScoreHelper.GetSettingsDigest(mod));

        private static string getSetupDigest(string originalBeatmapMd5, string settingsDigest)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(originalBeatmapMd5, @":", settingsDigest)));
            return Convert.ToHexStringLower(hash.AsSpan(0, 8));
        }

        // The offset tag always points at the root. Setup times refer to the immediate input, even for nested saves.
        internal static string GetDataTag(string md5, ModPractice mod)
        {
            int flags = (mod.PlayIntro.Value ? 1 : 0) | (mod.PlayGaps.Value ? 2 : 0) | (mod.ContinueAfterLoop.Value ? 4 : 0);
            return FormattableString.Invariant($@"{DATA_TAG_PREFIX}{md5}:{mod.TransformationVersion.Value}:{flags}:{ModPractice.SerializeExtraParts(mod.GetParts())}");
        }

        internal static (BeatmapInfo Source, ModPractice Settings)? ResolveSetup(Realm r, string tags, ModPractice template)
        {
            string? setupTag = findTagWithPrefix(tags, SETUP_TAG_PREFIX);
            if (setupTag?.Length != SETUP_TAG_PREFIX.Length + 16)
                return null;

            string digest = setupTag[SETUP_TAG_PREFIX.Length..];
            var mod = (ModPractice)template.DeepClone();
            string? data = findTagWithPrefix(tags, DATA_TAG_PREFIX);

            if (data != null)
            {
                // Imported tags are untrusted. Bound the parser and reject partial or lossy decodes.
                if (data.Length > 1024)
                    return null;

                string[] fields = data[DATA_TAG_PREFIX.Length..].Split(':', 4);
                if (fields.Length != 4 || fields[0].Length != 32
                    || !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out int version) || version > ModPractice.CURRENT_FORMAT_VERSION
                    || !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out int flags) || flags > 7)
                    return null;

                string md5 = fields[0];
                mod.BeatmapMD5.Value = md5;
                mod.TransformationVersion.Value = version;
                mod.PlayIntro.Value = (flags & 1) != 0;
                mod.PlayGaps.Value = (flags & 2) != 0;
                mod.ContinueAfterLoop.Value = (flags & 4) != 0;
                mod.SetParts(ModPractice.ParseExtraParts(fields[3]));

                if (mod.GetParts().Count == 0 || GetDataTag(md5, mod) != data || GetSetupDigest(md5, mod) != digest)
                    return null;

                var source = r.All<BeatmapInfo>().Filter($@"{nameof(BeatmapInfo.MD5Hash)} == $0 AND {nameof(BeatmapInfo.BeatmapSet)}.{nameof(BeatmapSetInfo.DeletePending)} == false", md5)
                              .FirstOrDefault(b => !b.Hidden);
                return source?.BeatmapSet?.Protected == false ? (source.Detach(), mod) : null;
            }

            foreach (var source in legacySources(r, tags))
            {
                if (source.Hidden || source.BeatmapSet == null || source.BeatmapSet.DeletePending || source.BeatmapSet.Protected)
                    continue;

                string md5 = source.MD5Hash;
                if (PracticeSetupOverlay.TryLoadAutosaveSetup(PatchsuSettings.Current, md5, ModPractice.MAX_TIME_MS,
                        out var parts, out _, out bool intro, out bool gaps, out bool outro))
                {
                    mod.BeatmapMD5.Value = md5;
                    mod.SetParts(parts);
                    mod.PlayIntro.Value = intro;
                    mod.PlayGaps.Value = gaps;
                    mod.ContinueAfterLoop.Value = outro;

                    // Autosaves predate version storage. Only accept an exact match to the saved difficulty.
                    for (int version = ModPractice.CURRENT_FORMAT_VERSION; version >= 0; version--)
                    {
                        mod.TransformationVersion.Value = version;
                        if (GetSetupDigest(md5, mod) == digest)
                            return (source.Detach(), mod);
                    }
                }

                // Filter by the variant hash before constructing any score mods.
                string prefix = PracticeScoreHelper.GetVariantHashPrefix(source.Hash);
                foreach (var score in source.Scores.Filter($@"{nameof(ScoreInfo.DeletePending)} == false AND {nameof(ScoreInfo.BeatmapHash)} BEGINSWITH $0", prefix))
                {
                    if (getSetupDigest(md5, score.BeatmapHash[prefix.Length..]) != digest)
                        continue;

                    var practice = score.Mods.OfType<ModPractice>().FirstOrDefault();
                    if (practice != null && GetSetupDigest(md5, practice) == digest)
                        return (source.Detach(), practice);
                }
            }

            return null;
        }

        private static IEnumerable<BeatmapInfo> legacySources(Realm r, string tags)
        {
            string? source = findTagWithPrefix(tags, SOURCE_TAG_PREFIX);
            if (source != null && Guid.TryParseExact(source.AsSpan(SOURCE_TAG_PREFIX.Length), @"N", out var id) && r.Find<BeatmapInfo>(id) is BeatmapInfo original)
            {
                yield return original;
                yield break;
            }

            // Early practice sets only recorded the original set, not the difficulty.
            string? setTag = findTagWithPrefix(tags, SET_TAG_PREFIX);
            if (setTag == null)
                yield break;

            string key = setTag[SET_TAG_PREFIX.Length..];
            var set = Guid.TryParseExact(key, @"N", out var setId) ? r.Find<BeatmapSetInfo>(setId)
                : int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out int onlineId) && onlineId > 0
                    ? r.All<BeatmapSetInfo>().FirstOrDefault(s => s.OnlineID == onlineId && !s.DeletePending)
                    : null;

            if (set != null)
            {
                foreach (var b in set.Beatmaps)
                    yield return b;
            }
        }

        public static bool HasTag(string? tags, string tag)
        {
            if (string.IsNullOrEmpty(tags))
                return false;

            foreach (string t in tags.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (string.Equals(t, tag, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static string? findTagWithPrefix(string? tags, string prefix)
        {
            if (string.IsNullOrEmpty(tags))
                return null;

            foreach (string t in tags.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return t;
            }

            return null;
        }

        /// <summary>
        /// Limits the loop counts like gameplay does with the decoded audio, so the saved beatmap and its WAV match a real run.
        /// </summary>
        public static void ClampToAudio(ModPractice mod, DecodedPcmAudio pcm)
        {
            var parts = mod.GetParts();
            if (parts.Count > 0)
                mod.SetParts(ModPractice.ClampPartsToWavCap(pcm.DurationMs, parts, mod.PlayGaps.Value, mod.ContinueAfterLoop.Value, pcm.ByteRate));
        }

        /// <summary>
        /// The tag that marks the practice set of <paramref name="original"/>. Saving from a practice difficulty keeps using its set.
        /// </summary>
        public static string GetSetTag(WorkingBeatmap original)
            => findTagWithPrefix(original.Metadata.Tags, SET_TAG_PREFIX) ?? string.Concat(SET_TAG_PREFIX, GetOriginalSetKey(original.BeatmapSetInfo));

        public BeatmapSetInfo? FindPracticeSet(string setTag) => realm.Run(r =>
        {
            foreach (var b in r.All<BeatmapInfo>().Filter($@"{nameof(BeatmapInfo.BeatmapSet)}.{nameof(BeatmapSetInfo.DeletePending)} == false && {nameof(BeatmapInfo.Metadata)}.{nameof(BeatmapMetadata.Tags)} CONTAINS[c] $0", setTag))
            {
                if (b.BeatmapSet != null && HasTag(b.Metadata.Tags, setTag))
                    return b.BeatmapSet.Detach();
            }

            return null;
        });

        /// <summary>
        /// The difficulty already saved with the same original difficulty and settings, if any. <paramref name="mod"/> gets clamped to the audio.
        /// </summary>
        public BeatmapInfo? FindDuplicate(WorkingBeatmap original, ModPractice mod, DecodedPcmAudio pcm)
        {
            ClampToAudio(mod, pcm);
            return findDuplicate(FindPracticeSet(GetSetTag(original)), string.Concat(SETUP_TAG_PREFIX, GetSetupDigest(original.BeatmapInfo.MD5Hash, mod)));
        }

        private static BeatmapInfo? findDuplicate(BeatmapSetInfo? practiceSet, string setupTag)
            => practiceSet?.Beatmaps.FirstOrDefault(b => HasTag(b.Metadata.Tags, setupTag));

        /// <summary>
        /// Writes the practice-transformed difficulty with its own looped WAV into the practice set of <paramref name="original"/>, creating the set if needed.
        /// Thread-safe; meant to run off the update thread. The realm changes are one transaction, so a failure leaves nothing behind.
        /// </summary>
        /// <remarks>
        /// Follows <see cref="BeatmapManager.Save"/> for a new difficulty, but with the realm-transaction file APIs:
        /// <see cref="BeatmapManager.Save"/> and the detached <c>AddFile</c> only work on the update thread and recalculate every difficulty of the set there.
        /// </remarks>
        public SaveResult Save(WorkingBeatmap original, ModPractice mod, string difficultyName, DecodedPcmAudio pcm, Action<float>? onProgress = null, CancellationToken cancellationToken = default)
        {
            var originalInfo = original.BeatmapInfo;
            var rulesetInfo = originalInfo.Ruleset;

            ClampToAudio(mod, pcm);

            string setTag = GetSetTag(original);
            string setupDigest = GetSetupDigest(originalInfo.MD5Hash, mod);
            string setupTag = string.Concat(SETUP_TAG_PREFIX, setupDigest);

            var practiceSet = FindPracticeSet(setTag);
            var duplicate = findDuplicate(practiceSet, setupTag);
            if (duplicate != null)
                return new SaveResult(SaveResultKind.Duplicate, duplicate);

            // Same as gameplay with the Practice mod alone.
            var playable = original.GetPlayableBeatmap(rulesetInfo, new Mod[] { mod }, cancellationToken);
            var section = mod.LastAppliedSection ?? throw new InvalidOperationException(@"the practice section has no hit objects");

            onProgress?.Invoke(0.05f);

            VorbisInfo? vorbisInfo = tryInitVorbis(pcm.Channels, pcm.SampleRate);
            string audioName = vorbisInfo != null
                ? $@"practice-{setupDigest[..8]}.ogg"
                : $@"practice-{setupDigest[..8]}.wav";
            string tempPath = Path.GetTempFileName();

            try
            {
                double? maxIntroMs = section.PlayIntro ? null : INTRO_LEAD_IN_MS;
                double trimmedIntroMs;

                using (var wav = new VirtualLoopedWavStream(pcm, section, controlPoints: original.Beatmap.ControlPointInfo, maxIntroMs: maxIntroMs))
                using (var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, copy_buffer_size))
                {
                    trimmedIntroMs = wav.TrimmedIntroMs;

                    if (vorbisInfo != null)
                    {
                        int serialNumber = int.Parse(setupDigest.AsSpan(0, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        encodeOggWithProgress(wav, output, vorbisInfo, serialNumber, p => onProgress?.Invoke(0.05f + p * 0.8f), cancellationToken);
                    }
                    else
                    {
                        copyWithProgress(wav, output, p => onProgress?.Invoke(0.05f + p * 0.8f), cancellationToken);
                    }
                }

                if (trimmedIntroMs > 0)
                    ShiftBeatmapTimestamps(playable, trimmedIntroMs);

                var info = new BeatmapInfo(rulesetInfo, new BeatmapDifficulty(), new BeatmapMetadata())
                {
                    DifficultyName = NamingUtils.GetNextBestName(practiceSet?.Beatmaps.Select(b => b.DifficultyName) ?? Enumerable.Empty<string>(), difficultyName),
                    BeatDivisor = originalInfo.BeatDivisor,
                    Status = BeatmapOnlineStatus.LocallyModified,
                    LastLocalUpdate = DateTimeOffset.Now,
                };

                // Saving from a practice difficulty keeps pointing at its original.
                string sourceTag = findTagWithPrefix(original.Metadata.Tags, SOURCE_TAG_PREFIX) ?? string.Concat(SOURCE_TAG_PREFIX, originalInfo.ID.ToString(@"N"));

                applyMetadata(info.Metadata, original.Metadata, setTag, setupTag, sourceTag, GetDataTag(originalInfo.MD5Hash, mod), audioName,
                    (int)Math.Round(Math.Max(0, ModPractice.MapOriginalTimeToPractice(section.Parts[0].StartTime, section) - trimmedIntroMs)));

                playable.Difficulty.CopyTo(info.Difficulty);
                playable.BeatmapInfo = info;
                // Bookmarks point at original times.
                playable.Bookmarks = Array.Empty<int>();

                using var osuStream = new MemoryStream();
                using (var writer = new StreamWriter(osuStream, Encoding.UTF8, 1024, true))
                    new LegacyBeatmapEncoder(playable, original.Skin, null).Encode(writer);

                osuStream.Seek(0, SeekOrigin.Begin);
                info.MD5Hash = osuStream.ComputeMD5Hash();
                info.Hash = osuStream.ComputeSHA2Hash();

                var m = info.Metadata;
                string osuName = $@"{m.Artist} - {m.Title} ({m.Author.Username}) [{info.DifficultyName}].osu".GetValidFilename();
                string? background = string.IsNullOrEmpty(original.Metadata.BackgroundFile) ? null : original.Metadata.BackgroundFile;
                string? backgroundPath = background == null ? null : original.BeatmapSetInfo.GetPathForFile(background);

                cancellationToken.ThrowIfCancellationRequested();

                bool createdSet = false;

                Guid beatmapId = realm.Write(r =>
                {
                    var set = practiceSet == null ? null : r.Find<BeatmapSetInfo>(practiceSet.ID);

                    if (set == null || set.DeletePending)
                    {
                        set = r.Add(new BeatmapSetInfo
                        {
                            DateAdded = DateTimeOffset.UtcNow,
                            Status = BeatmapOnlineStatus.LocallyModified,
                        });
                        createdSet = true;
                    }

                    if (set.GetFile(osuName) != null)
                        throw new InvalidOperationException($@"the practice set already has a file named ""{osuName}""");

                    using (var audioFile = File.OpenRead(tempPath))
                        beatmaps.AddFile(set, audioFile, audioName, r);

                    // Content-addressed: this only adds a reference to the original's file.
                    if (background != null && backgroundPath != null && set.GetFile(background) == null)
                    {
                        using var backgroundStream = original.GetStream(backgroundPath);
                        if (backgroundStream != null)
                            beatmaps.AddFile(set, backgroundStream, background, r);
                    }

                    beatmaps.AddFile(set, osuStream, osuName, r);

                    info.Ruleset = r.Find<RulesetInfo>(rulesetInfo.ShortName)!;
                    // Read from realm: the offset control writes there and the working beatmap's copy can be stale.
                    info.UserSettings.Offset = r.Find<BeatmapInfo>(originalInfo.ID)?.UserSettings.Offset ?? originalInfo.UserSettings.Offset;
                    info.BeatmapSet = set;
                    set.Beatmaps.Add(info);

                    set.Status = BeatmapOnlineStatus.LocallyModified;
                    set.Hash = computeSetHash(set);
                    return info.ID;
                });

                onProgress?.Invoke(0.9f);

                // Star rating, length, BPM and object counts, like after an import or an editor save.
                if (beatmapUpdater != null)
                {
                    try
                    {
                        realm.Run(r =>
                        {
                            if (r.Find<BeatmapInfo>(beatmapId)?.BeatmapSet is BeatmapSetInfo set)
                                beatmapUpdater.Process(set, MetadataLookupScope.None);
                        });
                    }
                    catch (Exception e)
                    {
                        Logger.Log($@"Practice beatmap saved, but processing it failed: {e.Message}", level: LogLevel.Important);
                    }
                }

                onProgress?.Invoke(1);

                var saved = realm.Run(r => r.Find<BeatmapInfo>(beatmapId)!.Detach());
                return new SaveResult(createdSet ? SaveResultKind.CreatedSet : SaveResultKind.AddedDifficulty, saved);
            }
            finally
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                    // A leftover temp file is harmless.
                }
            }
        }

        /// <summary>
        /// Shifts all timestamps in a saved practice beatmap earlier by <paramref name="deltaMs"/> after clipping leading intro audio.
        /// Preserves the active timing point's beat and measure phase and retains active effect/difficulty/sample states at the new start.
        /// </summary>
        internal static void ShiftBeatmapTimestamps(IBeatmap beatmap, double deltaMs)
        {
            if (!double.IsFinite(deltaMs) || deltaMs <= 0)
                return;

            foreach (var hitObject in beatmap.HitObjects)
                hitObject.StartTime -= deltaMs;

            beatmap.ControlPointInfo = shiftControlPoints(beatmap.ControlPointInfo, deltaMs);

            var shiftedBreaks = new SortedList<BreakPeriod>(Comparer<BreakPeriod>.Default);
            foreach (var br in beatmap.Breaks)
                shiftedBreaks.Add(new BreakPeriod(br.StartTime - deltaMs, br.EndTime - deltaMs));
            beatmap.Breaks = shiftedBreaks;

            beatmap.AudioLeadIn = 0;
        }

        private static ControlPointInfo shiftControlPoints(ControlPointInfo source, double deltaMs)
        {
            bool isLegacy = source is LegacyControlPointInfo;
            ControlPointInfo result = isLegacy ? new LegacyControlPointInfo() : new ControlPointInfo();

            var timingPoints = source.TimingPoints;
            int firstTimingAfter = upperBoundControlPoint(timingPoints, deltaMs);
            double anchorTime = 0;

            if (firstTimingAfter > 0)
            {
                var active = (TimingControlPoint)timingPoints[firstTimingAfter - 1].DeepClone();
                double shifted = active.Time - deltaMs;
                double step = active.BeatLength * Math.Max(1, active.TimeSignature.Numerator);

                if (shifted < 0 && double.IsFinite(step) && step > 0)
                {
                    long measures = (long)Math.Floor(-shifted / step);
                    shifted += measures * step;

                    if (measures > 0)
                        active.OmitFirstBarLine = false;
                }
                else if (shifted < 0)
                {
                    shifted = 0;
                }

                if (Math.Abs(shifted) < 1e-6)
                    shifted = 0;

                anchorTime = shifted;
                result.Add(shifted, active);
            }

            for (int i = firstTimingAfter; i < timingPoints.Count; i++)
            {
                var pt = timingPoints[i];
                result.Add(pt.Time - deltaMs, (ControlPoint)pt.DeepClone());
            }

            void addShifted<T>(IReadOnlyList<T> points)
                where T : ControlPoint
            {
                int startIdx = upperBoundControlPoint(points, deltaMs);

                if (startIdx > 0)
                    result.Add(anchorTime, (ControlPoint)points[startIdx - 1].DeepClone());

                for (int i = startIdx; i < points.Count; i++)
                {
                    var pt = points[i];
                    result.Add(pt.Time - deltaMs, (ControlPoint)pt.DeepClone());
                }
            }

            addShifted(source.EffectPoints);

            if (source is LegacyControlPointInfo legacy)
            {
                addShifted(legacy.DifficultyPoints);
                addShifted(legacy.SamplePoints);
            }

            return result;
        }

        private static int upperBoundControlPoint<T>(IReadOnlyList<T> points, double time)
            where T : ControlPoint
        {
            int lo = 0;
            int hi = points.Count;

            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (points[mid].Time <= time)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            return lo;
        }

        /// <summary>
        /// Changes whenever a difficulty of the set changes, like the importer's hash of the set's beatmap files.
        /// </summary>
        private static string computeSetHash(BeatmapSetInfo set)
        {
            var sb = new StringBuilder();

            foreach (string hash in set.Beatmaps.Select(b => b.Hash).OrderBy(h => h, StringComparer.Ordinal))
                sb.Append(hash);

            return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
        }

        /// <summary>
        /// Copies an audio offset change between practice difficulties and their original difficulty (and the original's same-audio difficulties).
        /// Called from <c>BeatmapOffsetControl</c> inside its realm write. Difficulties saved before the source tag existed are skipped.
        /// With <see cref="SYNC_OFFSET_KEY"/> off, a change made on a practice difficulty stays on it; changes on the original still sync.
        /// </summary>
        public static void SyncOffset(Realm r, BeatmapInfo changed, double offset)
        {
            string? changedSource = findTagWithPrefix(changed.Metadata.Tags, SOURCE_TAG_PREFIX);

            if (changedSource != null && !PatchsuSettings.Current.GetBindable(PracticeScoreHelper.SETTINGS_SECTION, SYNC_OFFSET_KEY, true).Value)
                return;
            var sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            BeatmapInfo? root = changed;

            if (changedSource != null)
            {
                sources.Add(changedSource);
                root = Guid.TryParseExact(changedSource.AsSpan(SOURCE_TAG_PREFIX.Length), @"N", out var rootId) ? r.Find<BeatmapInfo>(rootId) : null;
            }

            if (root != null)
            {
                if (root.BeatmapSet == null)
                    sources.Add(string.Concat(SOURCE_TAG_PREFIX, root.ID.ToString(@"N")));
                else
                {
                    // Same rule as lazer's own sync within a set.
                    foreach (var b in root.BeatmapSet.Beatmaps)
                    {
                        if (!b.AudioEquals(root))
                            continue;

                        if (b.UserSettings.Offset != offset)
                            b.UserSettings.Offset = offset;
                        sources.Add(string.Concat(SOURCE_TAG_PREFIX, b.ID.ToString(@"N")));
                    }
                }
            }

            foreach (var b in r.All<BeatmapInfo>().Filter($@"{nameof(BeatmapInfo.Metadata)}.{nameof(BeatmapMetadata.Tags)} CONTAINS[c] $0", SOURCE_TAG_PREFIX))
            {
                string? source = findTagWithPrefix(b.Metadata.Tags, SOURCE_TAG_PREFIX);

                if (source != null && sources.Contains(source) && b.UserSettings.Offset != offset)
                    b.UserSettings.Offset = offset;
            }
        }

        private static void applyMetadata(BeatmapMetadata target, IBeatmapMetadataInfo source, string setTag, string setupTag, string sourceTag, string dataTag, string audioFile, int previewTime)
        {
            bool alreadyPractice = findTagWithPrefix(source.Tags, SET_TAG_PREFIX) != null;

            target.Title = alreadyPractice ? source.Title : source.Title + TITLE_SUFFIX;
            target.TitleUnicode = alreadyPractice || string.IsNullOrEmpty(source.TitleUnicode) ? source.TitleUnicode : source.TitleUnicode + TITLE_SUFFIX;
            target.Artist = source.Artist;
            target.ArtistUnicode = source.ArtistUnicode;
            target.Author = new RealmUser
            {
                OnlineID = source.Author.OnlineID,
                Username = source.Author.Username,
            };
            target.Source = source.Source;
            target.AudioFile = audioFile;
            target.BackgroundFile = source.BackgroundFile;
            target.PreviewTime = previewTime;

            var tags = new StringBuilder();

            foreach (string t in source.Tags.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (t.StartsWith(SET_TAG_PREFIX, StringComparison.OrdinalIgnoreCase) || t.StartsWith(SETUP_TAG_PREFIX, StringComparison.OrdinalIgnoreCase)
                    || t.StartsWith(SOURCE_TAG_PREFIX, StringComparison.OrdinalIgnoreCase) || t.StartsWith(DATA_TAG_PREFIX, StringComparison.OrdinalIgnoreCase))
                    continue;

                tags.Append(t).Append(' ');
            }

            tags.Append(setTag).Append(' ').Append(setupTag).Append(' ').Append(sourceTag).Append(' ').Append(dataTag);
            target.Tags = tags.ToString();
        }

        private static VorbisInfo? tryInitVorbis(int channels, int sampleRate)
        {
            try
            {
                return VorbisInfo.InitVariableBitRate(channels, sampleRate, ogg_quality);
            }
            catch (Exception e)
            {
                Logger.Log($@"Patchsu Practice: Ogg Vorbis unavailable for {channels}ch @ {sampleRate}Hz ({e.Message}); falling back to WAV.");
                return null;
            }
        }

        private static void encodeOggWithProgress(
            VirtualLoopedWavStream wav,
            Stream destination,
            VorbisInfo vorbisInfo,
            int serialNumber,
            Action<float> onProgress,
            CancellationToken cancellationToken)
        {
            int channels = vorbisInfo.Channels;
            int frameBytes = channels * sizeof(short);
            int readChunkBytes = ogg_encode_frames * frameBytes;

            var oggStream = new OggStream(serialNumber);
            oggStream.PacketIn(HeaderPacketBuilder.BuildInfoPacket(vorbisInfo));
            oggStream.PacketIn(HeaderPacketBuilder.BuildCommentsPacket(new Comments()));
            oggStream.PacketIn(HeaderPacketBuilder.BuildBooksPacket(vorbisInfo));
            flushOggPages(oggStream, destination, force: true);

            var processingState = ProcessingState.Create(vorbisInfo);
            float[][] channelBuffers = new float[channels][];
            for (int c = 0; c < channels; c++)
                channelBuffers[c] = new float[ogg_encode_frames];

            // OggVorbisEncoder starts ProcessingState at pcm_current = 0 instead of libvorbis's BlockSizes[1] / 2,
            // which otherwise eats the first half-long-block and shifts the entire track early (~23.2 ms at 44.1 kHz).
            int prePadFrames = vorbisInfo.CodecSetup.BlockSizes[1] / 2;

            while (prePadFrames > 0)
            {
                int chunk = Math.Min(prePadFrames, ogg_encode_frames);
                processingState.WriteData(channelBuffers, chunk, 0);
                prePadFrames -= chunk;
            }

            byte[] readBuffer = ArrayPool<byte>.Shared.Rent(readChunkBytes);

            try
            {
                wav.Seek(VirtualLoopedWavStream.WAV_HEADER_SIZE, SeekOrigin.Begin);

                long totalFrames = Math.Max(1, wav.TotalFrames);
                long framesEncoded = 0;
                const float scale = 1f / 32768f;

                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    int bytesRead = 0;

                    while (bytesRead < readChunkBytes)
                    {
                        int n = wav.Read(readBuffer, bytesRead, readChunkBytes - bytesRead);
                        if (n <= 0)
                            break;

                        bytesRead += n;
                    }

                    int framesRead = bytesRead / frameBytes;
                    if (framesRead <= 0)
                        break;

                    var samples = MemoryMarshal.Cast<byte, short>(readBuffer.AsSpan(0, framesRead * frameBytes));

                    if (channels == 2)
                    {
                        float[] left = channelBuffers[0];
                        float[] right = channelBuffers[1];

                        for (int i = 0; i < framesRead; i++)
                        {
                            left[i] = samples[i * 2] * scale;
                            right[i] = samples[i * 2 + 1] * scale;
                        }
                    }
                    else if (channels == 1)
                    {
                        float[] mono = channelBuffers[0];

                        for (int i = 0; i < framesRead; i++)
                            mono[i] = samples[i] * scale;
                    }
                    else
                    {
                        for (int i = 0; i < framesRead; i++)
                        {
                            int baseIdx = i * channels;
                            for (int c = 0; c < channels; c++)
                                channelBuffers[c][i] = samples[baseIdx + c] * scale;
                        }
                    }

                    processingState.WriteData(channelBuffers, framesRead, 0);

                    while (!oggStream.Finished && processingState.PacketOut(out OggPacket packet))
                    {
                        oggStream.PacketIn(packet);
                        flushOggPages(oggStream, destination, force: false);
                    }

                    framesEncoded += framesRead;
                    onProgress((float)Math.Min(1.0, (double)framesEncoded / totalFrames));
                }

                cancellationToken.ThrowIfCancellationRequested();
                processingState.WriteEndOfStream();

                while (!oggStream.Finished && processingState.PacketOut(out OggPacket packet))
                {
                    oggStream.PacketIn(packet);
                    flushOggPages(oggStream, destination, force: true);
                }

                flushOggPages(oggStream, destination, force: true);
                onProgress(1f);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(readBuffer);
            }
        }

        private static void flushOggPages(OggStream oggStream, Stream destination, bool force)
        {
            while (oggStream.PageOut(out OggPage page, force))
            {
                destination.Write(page.Header, 0, page.Header.Length);
                destination.Write(page.Body, 0, page.Body.Length);
            }
        }

        private static void copyWithProgress(Stream source, Stream destination, Action<float> onProgress, CancellationToken cancellationToken)
        {
            byte[] buffer = ArrayPool<byte>.Shared.Rent(copy_buffer_size);

            try
            {
                long total = Math.Max(1, source.Length);
                long copied = 0;
                int read;

                while ((read = source.Read(buffer, 0, copy_buffer_size)) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    destination.Write(buffer, 0, read);
                    copied += read;
                    onProgress((float)((double)copied / total));
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }
}
