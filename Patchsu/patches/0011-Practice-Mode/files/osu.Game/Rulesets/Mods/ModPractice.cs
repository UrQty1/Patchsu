//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Lists;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Beatmaps.Timing;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Practice;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.Mods
{
    /// <summary>
    /// Patchsu: unranked section-looping Practice mod (UBER-map style) that forward-unrolls one or more beatmap sections
    /// so combo, scoring, mods, seamless looped audio, and replays work natively.
    /// </summary>
    public abstract class ModPractice : Mod, INoPerformanceMod, IApplicableAfterBeatmapConversion, IAppliesBeforeMods, IBeatmapVariant, IApplicableToScoreProcessor
    {
        public const string ACRONYM = @"PR";
        public const double CROSSFADE_DURATION_MS = 160.0;
        public const double SMOOTH_CROSSFADE_DURATION_MS = 300.0;
        public const double TAIL_CROSSFADE_MIN_MS = 80.0;
        public const double TAIL_CROSSFADE_MAX_MS = 200.0;
        public const double TAIL_BASS_FADE_MS = 300.0;
        public const double TAIL_BASS_SWAP_MS = 20.0;
        public const double OUTRO_TAIL_MS = 30_000.0;
        public const double OUTRO_FADE_OUT_MS = 2_000.0;
        public const double BOUNDARY_EPSILON_MS = 1.0;
        public const int CURRENT_FORMAT_VERSION = 6;
        public const int DEFAULT_WAV_CAP_BYTE_RATE = 48000 * 2 * sizeof(short);
        public const int MAX_PARTS = 8;
        public const int MAX_LOOP_COUNT = 2000;
        public const double MAX_TIME_MS = 36_000_000;

        static ModPractice()
        {
            NoPerformanceMods.RegisterAcronym(ACRONYM);
        }

        public override string Name => @"Practice";
        public override string Acronym => ACRONYM;
        public override LocalisableString Description => @"Loop chosen sections of the beatmap with seamless crossfaded audio.";
        public override IconUsage? Icon => OsuIcon.ModPractice;
        public override ModType Type => ModType.System;
        public override bool Ranked => false;
        public override bool UserPlayable => true;

        [SettingSource(@"Start time", @"Start of the looped section in milliseconds.")]
        public BindableDouble StartTime { get; } = new BindableDouble(0)
        {
            MinValue = 0,
            MaxValue = MAX_TIME_MS,
            Precision = 0.001,
        };

        [SettingSource(@"End time", @"End of the looped section in milliseconds.")]
        public BindableDouble EndTime { get; } = new BindableDouble(0)
        {
            MinValue = 0,
            MaxValue = MAX_TIME_MS,
            Precision = 0.001,
        };

        [SettingSource(@"Loop count", @"Total number of times the selected section plays.")]
        public BindableInt LoopCount { get; } = new BindableInt(4)
        {
            MinValue = 1,
            MaxValue = MAX_LOOP_COUNT,
        };

        [SettingSource(@"Play intro", @"Play the beatmap before the first looped section.")]
        public BindableBool PlayIntro { get; } = new BindableBool(true);

        [SettingSource(@"Play gaps between parts", @"Play the beatmap normally between looped parts.")]
        public BindableBool PlayGaps { get; } = new BindableBool(true);

        [SettingSource(@"Continue after loops", @"Continue the rest of the original beatmap after the loops finish.")]
        public BindableBool ContinueAfterLoop { get; } = new BindableBool(true);

        [SettingSource(@"Fade in", @"Crossfade style when playback jumps into the first part.", HideInSettings = true)]
        public Bindable<PracticeFadeStyle> FadeIn { get; } = new Bindable<PracticeFadeStyle>(PracticeFadeStyle.Punchy);

        [SettingSource(@"Extra parts", @"Additional looped sections encoded as start:end:loops:fade;...", HideInSettings = true)]
        public Bindable<string> ExtraParts { get; } = new Bindable<string>(string.Empty);

        [SettingSource(@"End skip", @"Objects removed before every exit of the first part.", HideInSettings = true)]
        public BindableInt EndSkip { get; } = new BindableInt
        {
            MinValue = 0,
        };

        [SettingSource(@"Blend seam", @"Smooth movement between circles and sliders at loop boundaries.", HideInSettings = true)]
        public BindableBool BlendSeam { get; } = new BindableBool();

        [SettingSource(@"Smoothing strength", @"Percentage of the transition correction to apply.", HideInSettings = true)]
        public BindableInt SmoothingStrength { get; } = new BindableInt(100) { MinValue = 0, MaxValue = 100 };

        [SettingSource(@"Adjust objects", @"Which side of the seam to move.", HideInSettings = true)]
        public Bindable<AdjustmentSide> AdjustObjects { get; } = new Bindable<AdjustmentSide>(AdjustmentSide.SectionStart);

        [SettingSource(@"Auto mirror", @"Mirror repeats when this improves the transition.", HideInSettings = true)]
        public BindableBool AutoMirror { get; } = new BindableBool();

        [SettingSource(@"Cycle mirrors", @"Cycle through all four orientations.", HideInSettings = true)]
        public BindableBool CycleMirror { get; } = new BindableBool();

        [SettingSource(@"Beatmap MD5", @"Guards against applying one beatmap's section to another.", HideInSettings = true)]
        public Bindable<string> BeatmapMD5 { get; } = new Bindable<string>(string.Empty);

        [SettingSource(@"Transformation version", @"Internal version stamp for replay determinism.", HideInSettings = true)]
        public BindableInt TransformationVersion { get; } = new BindableInt(0)
        {
            MinValue = 0,
            MaxValue = CURRENT_FORMAT_VERSION,
        };

        public int DefaultTransformationVersion => CURRENT_FORMAT_VERSION;
        public int LatestTransformationVersion => CURRENT_FORMAT_VERSION;

        public override IEnumerable<(LocalisableString setting, LocalisableString value)> SettingDescription
        {
            get
            {
                var parts = GetParts();

                if (parts.Count == 1)
                {
                    var p = parts[0];
                    yield return (@"Section", $@"{FormatTimestamp(p.StartTime)}–{FormatTimestamp(p.EndTime)}");
                    yield return (@"Loops", formatLoops(p));
                }
                else if (parts.Count > 1)
                {
                    for (int i = 0; i < parts.Count; i++)
                    {
                        var p = parts[i];
                        yield return ($@"Part {i + 1}", $@"{FormatTimestamp(p.StartTime)}–{FormatTimestamp(p.EndTime)} ({formatLoops(p)})");
                    }

                    if (!PlayGaps.Value)
                        yield return (@"Play gaps", @"Off");
                }

                if (parts.Count > 0)
                {
                    if (!PlayIntro.Value)
                        yield return (@"Play intro", @"Off");

                    if (!ContinueAfterLoop.Value)
                        yield return (@"Play outro", @"Off");
                }

                static string formatLoops(PracticePart p)
                {
                    string baseText = p.EndSkip > 0 ? $@"{p.LoopCount}×, −{p.EndSkip} per loop" : $@"{p.LoopCount}×";
                    if (p.Mirror != MirrorMode.Off)
                        baseText += p.Mirror == MirrorMode.Cycle ? @", cycle mirrors" : @", auto mirror";

                    return p.BlendSeam ? $@"{baseText}, blend seam" : baseText;
                }
            }
        }

        public enum PracticeFadeStyle
        {
            [Description(@"Punchy")]
            Punchy = 0,

            [Description(@"Crossfade")]
            Smooth = 1,

            [Description(@"Cut")]
            Cut = 2,

            [Description(@"1 Beat")]
            Beat = 3,

            [Description(@"Volume Drop")]
            OutIn = 4,

            [Description(@"Vocal First")]
            Stagger = 5,

            [Description(@"High First")]
            Blend = 6,

            [Description(@"Bass Tail")]
            Tail = 7,

            [Description(@"Bass First")]
            BassFirst = 8,

            [Description(@"Punchy Tail")]
            PunchyTail = 9,

            [Description(@"High Tail")]
            HighTail = 10,

            [Description(@"Vocal Tail")]
            VocalTail = 11,

            [Description(@"Crossfade Tail")]
            CrossfadeTail = 12,

            [Description(@"2 Beat")]
            TwoBeat = 13,

            [Description(@"3 Beat")]
            ThreeBeat = 14,

            [Description(@"4 Beat")]
            FourBeat = 15,

            [Description(@"1 Beat Tail")]
            BeatTail = 16,

            [Description(@"2 Beat Tail")]
            TwoBeatTail = 17,

            [Description(@"3 Beat Tail")]
            ThreeBeatTail = 18,

            [Description(@"4 Beat Tail")]
            FourBeatTail = 19,
        }

        /// <summary>
        /// End skips have no upper limit: anything above a part's object count removes the whole part.
        /// </summary>
        public static int ClampEndSkip(int count) => Math.Max(0, count);

        /// <summary>
        /// Parses an end skip (number of objects removed before every exit of a part). Empty or invalid text means off.
        /// </summary>
        public static bool TryParseEndSkip(string? text, out int count)
        {
            count = 0;

            if (string.IsNullOrWhiteSpace(text)
                || !int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int c)
                || c < 1)
                return false;

            count = c;
            return true;
        }

        public static PracticeFadeStyle NormalizeFadeStyle(PracticeFadeStyle style)
            => style is PracticeFadeStyle.Punchy or PracticeFadeStyle.Smooth or PracticeFadeStyle.Cut or PracticeFadeStyle.Beat or PracticeFadeStyle.OutIn
                        or PracticeFadeStyle.Stagger or PracticeFadeStyle.Blend or PracticeFadeStyle.Tail
                        or PracticeFadeStyle.BassFirst or PracticeFadeStyle.PunchyTail
                        or PracticeFadeStyle.HighTail or PracticeFadeStyle.VocalTail or PracticeFadeStyle.CrossfadeTail or PracticeFadeStyle.TwoBeat or PracticeFadeStyle.ThreeBeat or PracticeFadeStyle.FourBeat
                        or PracticeFadeStyle.BeatTail or PracticeFadeStyle.TwoBeatTail or PracticeFadeStyle.ThreeBeatTail or PracticeFadeStyle.FourBeatTail
                ? style
                : PracticeFadeStyle.Punchy;

        public enum MirrorMode
        {
            Off,
            Auto,
            Cycle,
        }

        public enum AdjustmentSide
        {
            [Description(@"Section start")]
            SectionStart,

            [Description(@"Section end")]
            SectionEnd,

            [Description(@"Both")]
            Both,
        }

        private static AdjustmentSide normalizeSide(AdjustmentSide side)
            => side is AdjustmentSide.SectionEnd or AdjustmentSide.Both ? side : AdjustmentSide.SectionStart;

        public readonly record struct PracticePart(double StartTime, double EndTime, int LoopCount, PracticeFadeStyle FadeIn = PracticeFadeStyle.Punchy, int EndSkip = 0, bool BlendSeam = false, int SmoothingStrength = 100, AdjustmentSide AdjustObjects = AdjustmentSide.SectionStart, MirrorMode Mirror = MirrorMode.Off)
        {
            public double Length => EndTime - StartTime;
        }

        public readonly record struct SeamBoundary(int AfterIndex, int MaxBeforeCount, int MaxAfterCount, int SmoothingStrength = 100, AdjustmentSide AdjustObjects = AdjustmentSide.SectionStart, HitObject? Continuation = null, int MirrorCount = 0, int CyclePass = 0, bool TrimmedSlider = false, bool ReplacedStart = false);

        public enum PracticeSegmentKind
        {
            Intro,
            PartLoop,
            Gap,
            Outro,
        }

        public readonly record struct TimeMapSegment(
            PracticeSegmentKind Kind,
            double SourceStart,
            double SourceEnd,
            double PracticeStart,
            double PracticeEnd,
            int PartIndex,
            int LoopCount)
        {
            public double SourceLength => SourceEnd - SourceStart;
            public double TimeOffset => PracticeStart - SourceStart;
        }

        public readonly struct PracticeSection
        {
            private readonly PracticePart[]? parts;
            private readonly int[]? partObjectCounts;
            private readonly int[]? gapObjectCounts;
            private readonly TimeMapSegment[]? timeMap;

            public double StartTime { get; }
            public double EndTime { get; }
            public int LoopCount { get; }
            public bool PlayIntro { get; }
            public bool PlayGaps { get; }
            public bool ContinueAfterLoop { get; }
            public int IntroObjectCount { get; }
            public int LoopObjectCount { get; }
            public int GapObjectCount { get; }
            public int OutroObjectCount { get; }
            public int ClippedObjectCount { get; }
            public double SectionLength { get; }
            public double ExtraDuration { get; }
            public int TotalObjectCount { get; }

            public IReadOnlyList<PracticePart> Parts => parts ?? Array.Empty<PracticePart>();
            public IReadOnlyList<int> PartObjectCounts => partObjectCounts ?? Array.Empty<int>();
            public IReadOnlyList<int> GapObjectCounts => gapObjectCounts ?? Array.Empty<int>();
            public IReadOnlyList<TimeMapSegment> TimeMap => timeMap ?? Array.Empty<TimeMapSegment>();

            public PracticeSection(
                double startTime,
                double endTime,
                int loopCount,
                bool playIntro,
                bool continueAfterLoop,
                int introObjectCount,
                int loopObjectCount,
                int outroObjectCount,
                int clippedObjectCount,
                PracticeFadeStyle fadeIn = PracticeFadeStyle.Punchy)
                : this(
                    new[] { new PracticePart(startTime, endTime, Math.Max(1, loopCount), fadeIn) },
                    playIntro,
                    playGaps: true,
                    continueAfterLoop,
                    introObjectCount,
                    new[] { loopObjectCount },
                    Array.Empty<int>(),
                    outroObjectCount,
                    clippedObjectCount)
            {
            }

            public PracticeSection(
                IReadOnlyList<PracticePart> parts,
                bool playIntro,
                bool playGaps,
                bool continueAfterLoop,
                int introObjectCount,
                int[] partObjectCounts,
                int[] gapObjectCounts,
                int outroObjectCount,
                int clippedObjectCount)
            {
                int count = parts?.Count ?? 0;

                if (count > 0)
                {
                    var partsCopy = new PracticePart[count];
                    var partObjsCopy = new int[count];
                    int gapCount = Math.Max(0, count - 1);
                    var gapObjsCopy = gapCount > 0 ? new int[gapCount] : Array.Empty<int>();

                    double totalSectionLen = 0;
                    int totalLoopObj = 0;
                    int totalGapObj = 0;
                    int totalRepeatedObj = 0;

                    for (int i = 0; i < count; i++)
                    {
                        var p = parts![i];
                        int loops = Math.Max(1, p.LoopCount);
                        partsCopy[i] = p with { LoopCount = loops, FadeIn = NormalizeFadeStyle(p.FadeIn), EndSkip = ClampEndSkip(p.EndSkip) };
                        int objCount = i < partObjectCounts.Length ? partObjectCounts[i] : 0;
                        partObjsCopy[i] = objCount;
                        totalSectionLen += p.EndTime - p.StartTime;
                        totalLoopObj += objCount;
                        totalRepeatedObj += loops * objCount;
                    }

                    for (int i = 0; i < gapCount; i++)
                    {
                        int gCount = i < gapObjectCounts.Length ? gapObjectCounts[i] : 0;
                        gapObjsCopy[i] = gCount;
                        totalGapObj += gCount;
                    }

                    this.parts = partsCopy;
                    this.partObjectCounts = partObjsCopy;
                    this.gapObjectCounts = gapObjsCopy;
                    timeMap = BuildTimeMap(partsCopy, playGaps);

                    StartTime = partsCopy[0].StartTime;
                    EndTime = partsCopy[^1].EndTime;
                    LoopCount = partsCopy[0].LoopCount;
                    PlayIntro = playIntro;
                    PlayGaps = playGaps;
                    ContinueAfterLoop = continueAfterLoop;
                    IntroObjectCount = introObjectCount;
                    LoopObjectCount = totalLoopObj;
                    GapObjectCount = totalGapObj;
                    OutroObjectCount = outroObjectCount;
                    ClippedObjectCount = clippedObjectCount;
                    SectionLength = totalSectionLen;
                    ExtraDuration = timeMap[^1].TimeOffset;
                    TotalObjectCount = (playIntro ? introObjectCount : 0)
                                       + totalRepeatedObj
                                       + (playGaps ? totalGapObj : 0)
                                       + (continueAfterLoop ? outroObjectCount : 0);
                }
                else
                {
                    this.parts = Array.Empty<PracticePart>();
                    this.partObjectCounts = Array.Empty<int>();
                    this.gapObjectCounts = Array.Empty<int>();
                    timeMap = Array.Empty<TimeMapSegment>();

                    StartTime = 0;
                    EndTime = 0;
                    LoopCount = 1;
                    PlayIntro = playIntro;
                    PlayGaps = playGaps;
                    ContinueAfterLoop = continueAfterLoop;
                    IntroObjectCount = introObjectCount;
                    LoopObjectCount = 0;
                    GapObjectCount = 0;
                    OutroObjectCount = outroObjectCount;
                    ClippedObjectCount = clippedObjectCount;
                    SectionLength = 0;
                    ExtraDuration = 0;
                    TotalObjectCount = (playIntro ? introObjectCount : 0) + (continueAfterLoop ? outroObjectCount : 0);
                }
            }

            public PracticeSection WithParts(IReadOnlyList<PracticePart> updatedParts)
                => new PracticeSection(
                    updatedParts,
                    PlayIntro,
                    PlayGaps,
                    ContinueAfterLoop,
                    IntroObjectCount,
                    partObjectCounts ?? Array.Empty<int>(),
                    gapObjectCounts ?? Array.Empty<int>(),
                    OutroObjectCount,
                    ClippedObjectCount);
        }

        public static bool IsValidPart(double startTime, double endTime, int loopCount)
            => double.IsFinite(startTime)
               && double.IsFinite(endTime)
               && startTime >= 0
               && endTime <= MAX_TIME_MS
               && endTime > startTime + BOUNDARY_EPSILON_MS
               && loopCount >= 1;

        public static bool PartsOverlap(in PracticePart a, in PracticePart b)
            => a.StartTime < b.EndTime && b.StartTime < a.EndTime;

        /// <summary>
        /// Parses and validates all configured parts (part 1 from <see cref="StartTime"/>/<see cref="EndTime"/>/<see cref="LoopCount"/>
        /// plus any valid non-overlapping parts in <see cref="ExtraParts"/>), sorted ascending by start time.
        /// At most <see cref="MAX_PARTS"/> parts are returned; invalid or overlapping extra entries are ignored safely.
        /// </summary>
        public IReadOnlyList<PracticePart> GetParts()
        {
            double start = StartTime.Value;
            double end = EndTime.Value;
            int loops = LoopCount.Value;

            if (!IsValidPart(start, end, loops))
                return Array.Empty<PracticePart>();

            var part1 = new PracticePart(start, end, Math.Clamp(loops, 1, MAX_LOOP_COUNT), NormalizeFadeStyle(FadeIn.Value), ClampEndSkip(EndSkip.Value), BlendSeam.Value, SmoothingStrength.Value, normalizeSide(AdjustObjects.Value),
                CycleMirror.Value ? MirrorMode.Cycle : AutoMirror.Value ? MirrorMode.Auto : MirrorMode.Off);
            string? rawExtra = ExtraParts.Value;

            if (string.IsNullOrWhiteSpace(rawExtra))
                return new[] { part1 };

            var accepted = new List<PracticePart>(MAX_PARTS) { part1 };
            var parsedExtras = ParseExtraParts(rawExtra);

            for (int i = 0; i < parsedExtras.Count && accepted.Count < MAX_PARTS; i++)
            {
                var candidate = parsedExtras[i];
                bool overlaps = false;

                for (int j = 0; j < accepted.Count; j++)
                {
                    if (PartsOverlap(accepted[j], candidate))
                    {
                        overlaps = true;
                        break;
                    }
                }

                if (!overlaps)
                    accepted.Add(candidate);
            }

            if (accepted.Count > 1)
                accepted.Sort(static (a, b) => a.StartTime.CompareTo(b.StartTime));

            return accepted;
        }

        /// <summary>
        /// Writes a validated, sorted list of parts into <see cref="StartTime"/>/<see cref="EndTime"/>/<see cref="LoopCount"/>
        /// (part 1) and <see cref="ExtraParts"/> (parts 2..N).
        /// </summary>
        public void SetParts(IReadOnlyList<PracticePart>? parts)
        {
            var valid = ValidateAndSortParts(parts);

            if (valid.Count == 0)
            {
                StartTime.Value = 0;
                EndTime.Value = 0;
                LoopCount.Value = 1;
                FadeIn.Value = PracticeFadeStyle.Punchy;
                EndSkip.Value = 0;
                BlendSeam.Value = false;
                SmoothingStrength.Value = 100;
                AdjustObjects.Value = AdjustmentSide.SectionStart;
                AutoMirror.Value = false;
                CycleMirror.Value = false;
                ExtraParts.Value = string.Empty;
                return;
            }

            StartTime.Value = valid[0].StartTime;
            EndTime.Value = valid[0].EndTime;
            LoopCount.Value = valid[0].LoopCount;
            FadeIn.Value = NormalizeFadeStyle(valid[0].FadeIn);
            EndSkip.Value = ClampEndSkip(valid[0].EndSkip);
            BlendSeam.Value = valid[0].BlendSeam;
            SmoothingStrength.Value = valid[0].SmoothingStrength;
            AdjustObjects.Value = valid[0].AdjustObjects;
            AutoMirror.Value = valid[0].Mirror == MirrorMode.Auto;
            CycleMirror.Value = valid[0].Mirror == MirrorMode.Cycle;
            ExtraParts.Value = valid.Count > 1 ? SerializeExtraParts(valid, startIndex: 1) : string.Empty;
        }

        public static List<PracticePart> ValidateAndSortParts(IReadOnlyList<PracticePart>? parts)
        {
            var result = new List<PracticePart>();
            if (parts == null || parts.Count == 0)
                return result;

            var candidates = new List<PracticePart>(parts.Count);

            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                if (IsValidPart(p.StartTime, p.EndTime, p.LoopCount))
                    candidates.Add(p with
                    {
                        LoopCount = Math.Clamp(p.LoopCount, 1, MAX_LOOP_COUNT),
                        FadeIn = NormalizeFadeStyle(p.FadeIn),
                        EndSkip = ClampEndSkip(p.EndSkip),
                        SmoothingStrength = Math.Clamp(p.SmoothingStrength, 0, 100),
                        AdjustObjects = normalizeSide(p.AdjustObjects),
                    });
            }

            if (candidates.Count == 0)
                return result;

            candidates.Sort(static (a, b) => a.StartTime.CompareTo(b.StartTime));

            for (int i = 0; i < candidates.Count && result.Count < MAX_PARTS; i++)
            {
                var c = candidates[i];

                if (result.Count == 0 || c.StartTime >= result[^1].EndTime)
                    result.Add(c);
            }

            return result;
        }

        public static List<PracticePart> ParseExtraParts(string? raw)
        {
            var result = new List<PracticePart>();
            if (string.IsNullOrWhiteSpace(raw))
                return result;

            string[] entries = raw.Split(';');

            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i].Trim();
                if (entry.Length == 0)
                    continue;

                string[] fields = entry.Split(':');
                if (fields.Length < 3 || fields.Length > 9)
                    continue;

                if (!double.TryParse(fields[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double s)
                    || !double.TryParse(fields[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double e)
                    || !int.TryParse(fields[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int loops))
                    continue;

                if (!IsValidPart(s, e, loops))
                    continue;

                var fadeIn = PracticeFadeStyle.Punchy;

                if (fields.Length >= 4)
                {
                    string fadeToken = fields[3].Trim();

                    if (int.TryParse(fadeToken, NumberStyles.Integer, CultureInfo.InvariantCulture, out int fadeInt))
                        fadeIn = NormalizeFadeStyle((PracticeFadeStyle)fadeInt);
                    else if (Enum.TryParse<PracticeFadeStyle>(fadeToken, ignoreCase: true, out var parsedFade))
                        fadeIn = NormalizeFadeStyle(parsedFade);
                }

                int endSkip = 0;
                if (fields.Length >= 5 && int.TryParse(fields[4].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSkip))
                    endSkip = ClampEndSkip(parsedSkip);

                bool blendSeam = false;
                if (fields.Length >= 6 && int.TryParse(fields[5].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedBlend))
                    blendSeam = parsedBlend != 0;

                int strength = fields.Length >= 7 && int.TryParse(fields[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedStrength)
                    ? Math.Clamp(parsedStrength, 0, 100) : 100;
                var side = fields.Length >= 8 && int.TryParse(fields[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSide)
                    ? normalizeSide((AdjustmentSide)parsedSide) : AdjustmentSide.SectionStart;

                var mirror = fields.Length == 9 ? fields[8].Trim() switch
                {
                    @"1" => MirrorMode.Auto,
                    @"2" => MirrorMode.Cycle,
                    _ => MirrorMode.Off,
                } : MirrorMode.Off;
                result.Add(new PracticePart(s, e, Math.Clamp(loops, 1, MAX_LOOP_COUNT), fadeIn, endSkip, blendSeam, strength, side, mirror));
            }

            return result;
        }

        public static string SerializeExtraParts(IReadOnlyList<PracticePart> parts, int startIndex = 0)
        {
            if (parts == null || startIndex >= parts.Count)
                return string.Empty;

            var sb = new StringBuilder();

            for (int i = startIndex; i < parts.Count; i++)
            {
                if (sb.Length > 0)
                    sb.Append(';');

                var p = parts[i];
                sb.Append(p.StartTime.ToString(@"R", CultureInfo.InvariantCulture));
                sb.Append(':');
                sb.Append(p.EndTime.ToString(@"R", CultureInfo.InvariantCulture));
                sb.Append(':');
                sb.Append(Math.Clamp(p.LoopCount, 1, MAX_LOOP_COUNT).ToString(CultureInfo.InvariantCulture));
                sb.Append(':');
                sb.Append(((int)NormalizeFadeStyle(p.FadeIn)).ToString(CultureInfo.InvariantCulture));

                // Only written when set, so parts without a skip or seam blend keep the old format.
                int skip = ClampEndSkip(p.EndSkip);

                int strength = Math.Clamp(p.SmoothingStrength, 0, 100);
                var side = normalizeSide(p.AdjustObjects);
                bool custom = strength != 100 || side != AdjustmentSide.SectionStart || p.Mirror != MirrorMode.Off;

                if (skip > 0 || p.BlendSeam || custom)
                {
                    sb.Append(':');
                    sb.Append(skip.ToString(CultureInfo.InvariantCulture));

                    if (p.BlendSeam || custom)
                        sb.Append(p.BlendSeam ? @":1" : @":0");

                    if (custom)
                    {
                        sb.Append(':').Append(strength.ToString(CultureInfo.InvariantCulture));
                        sb.Append(':').Append(((int)side).ToString(CultureInfo.InvariantCulture));
                        if (p.Mirror != MirrorMode.Off)
                            sb.Append(p.Mirror == MirrorMode.Cycle ? @":2" : @":1");
                    }
                }
            }

            return sb.ToString();
        }

        public static TimeMapSegment[] BuildTimeMap(IReadOnlyList<PracticePart> parts, bool playGaps)
        {
            if (parts == null || parts.Count == 0)
                return Array.Empty<TimeMapSegment>();

            var list = new List<TimeMapSegment>(parts.Count * 2 + 1);
            double cursor = 0;

            double firstStart = parts[0].StartTime;
            if (firstStart > 0)
            {
                list.Add(new TimeMapSegment(PracticeSegmentKind.Intro, 0, firstStart, 0, firstStart, -1, 1));
                cursor = firstStart;
            }

            for (int p = 0; p < parts.Count; p++)
            {
                var part = parts[p];
                int loops = Math.Max(1, part.LoopCount);
                double partTotal = loops * part.Length;
                list.Add(new TimeMapSegment(PracticeSegmentKind.PartLoop, part.StartTime, part.EndTime, cursor, cursor + partTotal, p, loops));
                cursor += partTotal;

                if (playGaps && p < parts.Count - 1)
                {
                    double gapStart = part.EndTime;
                    double gapEnd = parts[p + 1].StartTime;
                    double gapLen = gapEnd - gapStart;

                    if (gapLen > 0)
                    {
                        list.Add(new TimeMapSegment(PracticeSegmentKind.Gap, gapStart, gapEnd, cursor, cursor + gapLen, p, 1));
                        cursor += gapLen;
                    }
                }
            }

            double lastEnd = parts[^1].EndTime;
            list.Add(new TimeMapSegment(PracticeSegmentKind.Outro, lastEnd, double.PositiveInfinity, cursor, double.PositiveInfinity, -1, 1));
            return list.ToArray();
        }

        public bool TryResolveSection(IBeatmapInfo? beatmapInfo, IBeatmap beatmap, out PracticeSection section)
        {
            section = default;

            if (!string.IsNullOrEmpty(BeatmapMD5.Value) && beatmapInfo != null
                && !string.Equals(beatmapInfo.MD5Hash, BeatmapMD5.Value, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var parts = GetParts();
            if (parts.Count == 0)
                return false;

            var analysed = analyzeSection(beatmap, parts, PlayIntro.Value, PlayGaps.Value, ContinueAfterLoop.Value, out double lastObjectEnd);

            if (analysed.LoopObjectCount <= 0)
                return false;

            double infoLength = beatmapInfo?.Length ?? 0;
            if (!double.IsFinite(infoLength) || infoLength < 0)
                infoLength = 0;

            double sourceLengthMs = Math.Max(infoLength, lastObjectEnd);
            var clampedParts = ClampPartsToWavCap(sourceLengthMs, parts, PlayGaps.Value, ContinueAfterLoop.Value, DEFAULT_WAV_CAP_BYTE_RATE);

            bool changed = false;
            for (int i = 0; i < parts.Count; i++)
            {
                if (clampedParts[i].LoopCount != parts[i].LoopCount)
                {
                    changed = true;
                    break;
                }
            }

            section = changed ? analysed.WithParts(clampedParts) : analysed;
            return true;
        }

        public static PracticeSection AnalyzeSection(IBeatmap beatmap, double startTime, double endTime, int loopCount, bool playIntro, bool continueAfterLoop)
            => analyzeSection(beatmap, new[] { new PracticePart(startTime, endTime, Math.Max(1, loopCount)) }, playIntro, playGaps: true, continueAfterLoop, out _);

        public static PracticeSection AnalyzeSection(IBeatmap beatmap, IReadOnlyList<PracticePart> parts, bool playIntro, bool playGaps, bool continueAfterLoop)
            => analyzeSection(beatmap, parts, playIntro, playGaps, continueAfterLoop, out _);

        private static PracticeSection analyzeSection(
            IBeatmap beatmap,
            IReadOnlyList<PracticePart> parts,
            bool playIntro,
            bool playGaps,
            bool continueAfterLoop,
            out double lastObjectEnd)
        {
            int partCount = parts.Count;
            int gapCount = Math.Max(0, partCount - 1);
            int[] partObjs = new int[partCount];
            int[] gapObjs = gapCount > 0 ? new int[gapCount] : Array.Empty<int>();

            int intro = 0;
            int outro = 0;
            int clipped = 0;
            lastObjectEnd = 0;

            if (partCount == 0)
                return new PracticeSection(Array.Empty<PracticePart>(), playIntro, playGaps, continueAfterLoop, 0, Array.Empty<int>(), Array.Empty<int>(), 0, 0);

            double firstStart = parts[0].StartTime;
            double lastEnd = parts[^1].EndTime;

            foreach (var obj in beatmap.HitObjects)
            {
                double objStart = obj.StartTime;
                double objEnd = GetObjectEndTimeBeforeDefaults(obj, beatmap);

                if (double.IsFinite(objEnd) && objEnd > lastObjectEnd)
                    lastObjectEnd = objEnd;

                classifyHitObject(objStart, objEnd, parts, firstStart, lastEnd, out PracticeSegmentKind kind, out int index, out bool isClipped);

                if (isClipped)
                {
                    clipped++;
                    continue;
                }

                switch (kind)
                {
                    case PracticeSegmentKind.Intro:
                        intro++;
                        break;

                    case PracticeSegmentKind.PartLoop:
                        partObjs[index]++;
                        break;

                    case PracticeSegmentKind.Gap:
                        gapObjs[index]++;
                        break;

                    case PracticeSegmentKind.Outro:
                        outro++;
                        break;
                }
            }

            return new PracticeSection(parts, playIntro, playGaps, continueAfterLoop, intro, partObjs, gapObjs, outro, clipped);
        }

        private static void classifyHitObject(
            double objStart,
            double objEnd,
            IReadOnlyList<PracticePart> parts,
            double firstStart,
            double lastEnd,
            out PracticeSegmentKind kind,
            out int index,
            out bool clipped)
        {
            clipped = false;
            index = -1;

            if (objStart < firstStart - BOUNDARY_EPSILON_MS)
            {
                kind = PracticeSegmentKind.Intro;
                if (objEnd > firstStart + BOUNDARY_EPSILON_MS)
                    clipped = true;
                return;
            }

            if (objStart >= lastEnd - BOUNDARY_EPSILON_MS)
            {
                kind = PracticeSegmentKind.Outro;
                return;
            }

            for (int p = 0; p < parts.Count; p++)
            {
                double partEnd = parts[p].EndTime;

                if (objStart < partEnd - BOUNDARY_EPSILON_MS)
                {
                    kind = PracticeSegmentKind.PartLoop;
                    index = p;
                    if (objEnd > partEnd + BOUNDARY_EPSILON_MS)
                        clipped = true;
                    return;
                }

                if (p < parts.Count - 1)
                {
                    double nextStart = parts[p + 1].StartTime;

                    if (objStart < nextStart - BOUNDARY_EPSILON_MS)
                    {
                        kind = PracticeSegmentKind.Gap;
                        index = p;
                        if (objEnd > nextStart + BOUNDARY_EPSILON_MS)
                            clipped = true;
                        return;
                    }
                }
            }

            kind = PracticeSegmentKind.Outro;
        }

        /// <summary>
        /// A hit object skipped because it crosses a part boundary.
        /// <see cref="Boundary"/> is <c>2 * p</c> for the start of part <c>p</c> and <c>2 * p + 1</c> for its end.
        /// </summary>
        public readonly record struct ClippedObject(int Boundary, double StartTime);

        /// <summary>
        /// Slow path of the clipped-object listing, classifying every hit object like <see cref="AnalyzeSection(IBeatmap, IReadOnlyList{PracticePart}, bool, bool, bool)"/>.
        /// </summary>
        public static void CollectClippedObjects(IBeatmap beatmap, IReadOnlyList<PracticePart> parts, List<ClippedObject> result)
        {
            result.Clear();

            if (parts.Count == 0)
                return;

            double firstStart = parts[0].StartTime;
            double lastEnd = parts[^1].EndTime;

            foreach (var obj in beatmap.HitObjects)
            {
                classifyHitObject(obj.StartTime, GetObjectEndTimeBeforeDefaults(obj, beatmap), parts, firstStart, lastEnd, out PracticeSegmentKind kind, out int index, out bool isClipped);

                if (!isClipped)
                    continue;

                int boundary = kind == PracticeSegmentKind.Intro ? 0 : kind == PracticeSegmentKind.PartLoop ? 2 * index + 1 : 2 * index + 2;
                result.Add(new ClippedObject(boundary, obj.StartTime));
            }

            result.Sort((a, b) => a.Boundary != b.Boundary ? a.Boundary.CompareTo(b.Boundary) : a.StartTime.CompareTo(b.StartTime));
        }

        /// <summary>
        /// Builds the clipped-object warning, one line per crossed boundary.
        /// <paramref name="clipped"/> must be sorted by boundary.
        /// </summary>
        public static string BuildClippedObjectWarning(IReadOnlyList<ClippedObject> clipped, int partCount)
        {
            var sb = new StringBuilder();
            int i = 0;

            while (i < clipped.Count)
            {
                int boundary = clipped[i].Boundary;
                int j = i;

                while (j < clipped.Count && clipped[j].Boundary == boundary)
                    j++;

                if (sb.Length > 0)
                    sb.Append('\n');

                sb.Append((j - i).ToString(CultureInfo.InvariantCulture)).Append(@" slider/spinner(s) at ");

                for (int k = i; k < j; k++)
                {
                    if (k > i)
                        sb.Append(@", ");
                    sb.Append(FormatTimestamp(clipped[k].StartTime));
                }

                sb.Append(@" cross the ").Append((boundary & 1) == 0 ? @"start" : @"end").Append(@" section boundary");

                if (partCount > 1)
                    sb.Append(@" of ").Append(FormatOrdinal(boundary / 2 + 1));

                sb.Append(@" and will be skipped.");
                i = j;
            }

            return sb.ToString();
        }

        public static string FormatOrdinal(int n)
        {
            int mod100 = n % 100;
            string suffix = mod100 >= 11 && mod100 <= 13 ? @"th"
                : (n % 10) switch
                {
                    1 => @"st",
                    2 => @"nd",
                    3 => @"rd",
                    _ => @"th",
                };

            return n.ToString(CultureInfo.InvariantCulture) + suffix;
        }

        /// <summary>
        /// Computes a hit object's end time safely before <see cref="HitObject.ApplyDefaults"/> has run,
        /// using ruleset-agnostic interfaces so both <see cref="ModPractice"/> and <c>Player.load</c> agree bit-for-bit.
        /// </summary>
        public static double GetObjectEndTimeBeforeDefaults(HitObject obj, IBeatmap beatmap)
        {
            if (obj is IHasPathWithRepeats pathObj && obj is IHasSliderVelocity svObj)
            {
                var tp = beatmap.ControlPointInfo.TimingPointAt(obj.StartTime);
                double sv = double.IsFinite(svObj.SliderVelocityMultiplier) ? Math.Clamp(svObj.SliderVelocityMultiplier, 0.1, 10.0) : 1.0;

                // Matches LegacyRulesetExtensions.GetPrecisionAdjustedBeatLength for osu! sliders with clamped SV.
                double beatLength = tp.BeatLength * (Math.Clamp((float)(100.0 / sv), 10f, 1000f) / 100.0);
                double velocity = 100.0 * beatmap.Difficulty.SliderMultiplier / beatLength;

                if (velocity <= 0 || !double.IsFinite(velocity))
                    return obj.StartTime;

                double distance = pathObj.Path?.Distance ?? 0;
                if (distance <= 0 || !double.IsFinite(distance))
                    return obj.StartTime;

                return obj.StartTime + Math.Max(1, pathObj.SpanCount()) * distance / velocity;
            }

            if (obj is IHasDuration durObj)
                return Math.Max(obj.StartTime, durObj.EndTime);

            return obj.StartTime;
        }

        public const long MAX_WAV_DATA_BYTES = int.MaxValue - 1024 - 44;

        private static double computeFixedAudioDurationMs(
            double sourceTrackMs,
            IReadOnlyList<PracticePart> parts,
            bool playGaps,
            bool continueAfterLoop)
        {
            if (parts.Count == 0)
                return 0;

            double introMs = Math.Max(0, parts[0].StartTime);
            double gapsMs = 0;

            if (playGaps)
            {
                for (int i = 0; i < parts.Count - 1; i++)
                    gapsMs += Math.Max(0, parts[i + 1].StartTime - parts[i].EndTime);
            }

            double lastEnd = parts[^1].EndTime;
            double remainingAfterLast = Math.Max(0, sourceTrackMs - lastEnd);
            double outroMs = continueAfterLoop ? remainingAfterLast : Math.Min(remainingAfterLast, OUTRO_TAIL_MS);

            return introMs + gapsMs + outroMs;
        }

        public static int ComputeMaxLoopsForWavCap(double sourceTrackMs, double startTime, double endTime, bool continueAfterLoop, int byteRate)
        {
            double sectionLength = endTime - startTime;
            if (sectionLength <= 0 || byteRate <= 0)
                return 1;

            double maxTotalMs = (double)MAX_WAV_DATA_BYTES / byteRate * 1000.0;

            double baseDurationMs = continueAfterLoop
                ? Math.Max(sourceTrackMs, endTime)
                : Math.Min(Math.Max(sourceTrackMs, endTime), endTime + OUTRO_TAIL_MS);

            double remainingMs = Math.Max(0, maxTotalMs - baseDurationMs);
            int maxExtraLoops = (int)Math.Floor(remainingMs / sectionLength);
            return Math.Clamp(1 + maxExtraLoops, 1, MAX_LOOP_COUNT);
        }

        /// <summary>
        /// Computes the maximum loop count for <paramref name="targetPartIndex"/> while keeping total WAV audio across
        /// all parts, intro, gaps and outro under the 2 GB RIFF/WAV cap.
        /// </summary>
        public static int ComputeMaxLoopsForWavCap(
            double sourceTrackMs,
            IReadOnlyList<PracticePart> parts,
            int targetPartIndex,
            bool playGaps,
            bool continueAfterLoop,
            int byteRate)
        {
            if (parts == null || targetPartIndex < 0 || targetPartIndex >= parts.Count || byteRate <= 0)
                return 1;

            double targetLength = parts[targetPartIndex].Length;
            if (targetLength <= 0 || !double.IsFinite(targetLength))
                return 1;

            if (parts.Count == 1)
                return ComputeMaxLoopsForWavCap(sourceTrackMs, parts[0].StartTime, parts[0].EndTime, continueAfterLoop, byteRate);

            double maxTotalMs = (double)MAX_WAV_DATA_BYTES / byteRate * 1000.0;
            double fixedMs = computeFixedAudioDurationMs(sourceTrackMs, parts, playGaps, continueAfterLoop);

            for (int i = 0; i < parts.Count; i++)
            {
                if (i == targetPartIndex)
                    fixedMs += targetLength;
                else
                    fixedMs += Math.Max(1, parts[i].LoopCount) * Math.Max(0, parts[i].Length);
            }

            double remainingMs = Math.Max(0, maxTotalMs - fixedMs);
            int maxExtraLoops = (int)Math.Floor(remainingMs / targetLength);
            return Math.Clamp(1 + maxExtraLoops, 1, MAX_LOOP_COUNT);
        }

        /// <summary>
        /// Clamps loop counts across all parts (each staying &gt;= 1) so total audio stays strictly within the 2 GB WAV cap.
        /// Single-part clamping matches <see cref="ComputeMaxLoopsForWavCap(double, double, double, bool, int)"/> exactly.
        /// </summary>
        public static PracticePart[] ClampPartsToWavCap(
            double sourceTrackMs,
            IReadOnlyList<PracticePart> parts,
            bool playGaps,
            bool continueAfterLoop,
            int byteRate)
        {
            if (parts == null || parts.Count == 0)
                return Array.Empty<PracticePart>();

            var result = new PracticePart[parts.Count];

            for (int i = 0; i < parts.Count; i++)
                result[i] = parts[i] with { LoopCount = Math.Clamp(parts[i].LoopCount, 1, MAX_LOOP_COUNT), FadeIn = NormalizeFadeStyle(parts[i].FadeIn), EndSkip = ClampEndSkip(parts[i].EndSkip) };

            if (byteRate <= 0)
                return result;

            if (result.Length == 1)
            {
                int cap = ComputeMaxLoopsForWavCap(sourceTrackMs, result[0].StartTime, result[0].EndTime, continueAfterLoop, byteRate);
                result[0] = result[0] with { LoopCount = Math.Clamp(result[0].LoopCount, 1, cap) };
                return result;
            }

            double maxTotalMs = (double)MAX_WAV_DATA_BYTES / byteRate * 1000.0;
            double fixedMs = computeFixedAudioDurationMs(sourceTrackMs, result, playGaps, continueAfterLoop);

            double minPartsMs = 0;
            double currentExtraMs = 0;

            for (int i = 0; i < result.Length; i++)
            {
                double len = Math.Max(0, result[i].Length);
                minPartsMs += len;
                currentExtraMs += (result[i].LoopCount - 1) * len;
            }

            if (fixedMs + minPartsMs + currentExtraMs <= maxTotalMs)
                return result;

            double extraBudgetMs = Math.Max(0, maxTotalMs - fixedMs - minPartsMs);

            if (extraBudgetMs <= 0 || currentExtraMs <= 0)
            {
                for (int i = 0; i < result.Length; i++)
                    result[i] = result[i] with { LoopCount = 1 };

                return result;
            }

            double scale = extraBudgetMs / currentExtraMs;
            double usedExtraMs = 0;
            double[] remainders = new double[result.Length];

            for (int i = 0; i < result.Length; i++)
            {
                double exactExtra = (result[i].LoopCount - 1) * scale;
                int flooredExtra = (int)Math.Floor(exactExtra);
                remainders[i] = exactExtra - flooredExtra;
                int newLoops = Math.Clamp(1 + flooredExtra, 1, MAX_LOOP_COUNT);
                result[i] = result[i] with { LoopCount = newLoops };
                usedExtraMs += (newLoops - 1) * Math.Max(0, result[i].Length);
            }

            // Greedily allocate any leftover budget to parts with the largest fractional remainder that still fit.
            double leftoverMs = extraBudgetMs - usedExtraMs;

            while (leftoverMs > 0)
            {
                int bestIdx = -1;
                double bestRem = -1;

                for (int i = 0; i < result.Length; i++)
                {
                    double len = result[i].Length;
                    if (len > 0 && len <= leftoverMs && result[i].LoopCount < MAX_LOOP_COUNT && remainders[i] > bestRem)
                    {
                        bestRem = remainders[i];
                        bestIdx = i;
                    }
                }

                if (bestIdx < 0)
                    break;

                result[bestIdx] = result[bestIdx] with { LoopCount = result[bestIdx].LoopCount + 1 };
                leftoverMs -= result[bestIdx].Length;
                remainders[bestIdx] = -1;
            }

            return result;
        }

        public static int ComputeLoopCountForTargetDuration(
            double sourceTrackMs,
            double startTime,
            double endTime,
            bool playIntro,
            bool continueAfterLoop,
            double targetPlayableMs,
            double rate,
            int byteRate)
        {
            double sectionLength = endTime - startTime;
            if (sectionLength <= 0)
                return 1;

            double safeRate = rate > 0.05 ? rate : 1.0;
            double targetUnadjustedMs = targetPlayableMs * safeRate;

            double introMs = playIntro ? startTime : 0;
            double outroMs = continueAfterLoop ? Math.Max(0, sourceTrackMs - endTime) : 0;
            double outsideMs = introMs + outroMs;

            int desired = (int)Math.Round(Math.Max(1.0, (targetUnadjustedMs - outsideMs) / sectionLength));
            int cap = ComputeMaxLoopsForWavCap(sourceTrackMs, startTime, endTime, continueAfterLoop, byteRate);
            return Math.Clamp(desired, 1, cap);
        }

        /// <summary>
        /// Scales every part's loop count proportionally to its current loop count (each &gt;= 1) so the total
        /// playable duration is as close as possible to <paramref name="targetPlayableMs"/> while respecting the 2 GB WAV cap.
        /// </summary>
        public static int[] ComputeLoopCountsForTargetDuration(
            double sourceTrackMs,
            IReadOnlyList<PracticePart> parts,
            bool playIntro,
            bool playGaps,
            bool continueAfterLoop,
            double targetPlayableMs,
            double rate,
            int byteRate)
        {
            if (parts == null || parts.Count == 0)
                return Array.Empty<int>();

            if (parts.Count == 1)
            {
                return new[]
                {
                    ComputeLoopCountForTargetDuration(
                        sourceTrackMs,
                        parts[0].StartTime,
                        parts[0].EndTime,
                        playIntro,
                        continueAfterLoop,
                        targetPlayableMs,
                        rate,
                        byteRate),
                };
            }

            int k = parts.Count;
            double safeRate = double.IsFinite(rate) && rate > 0.05 ? rate : 1.0;
            double targetUnadjustedMs = double.IsFinite(targetPlayableMs) && targetPlayableMs > 0
                ? targetPlayableMs * safeRate
                : 0;

            double introMs = playIntro ? Math.Max(0, parts[0].StartTime) : 0;
            double gapsMs = 0;

            if (playGaps)
            {
                for (int i = 0; i < k - 1; i++)
                    gapsMs += Math.Max(0, parts[i + 1].StartTime - parts[i].EndTime);
            }

            double outroMs = continueAfterLoop ? Math.Max(0, sourceTrackMs - parts[^1].EndTime) : 0;
            double outsideMs = introMs + gapsMs + outroMs;
            double desiredPartsMs = targetUnadjustedMs - outsideMs;

            double minPartsMs = 0;
            for (int i = 0; i < k; i++)
                minPartsMs += Math.Max(0, parts[i].Length);

            int[] counts = new int[k];

            if (desiredPartsMs <= minPartsMs)
            {
                Array.Fill(counts, 1);
                return counts;
            }

            // Iteratively solve proportional scale with a lower bound of 1 loop per part.
            bool[] locked = new bool[k];
            double[] ideal = new double[k];

            for (int iter = 0; iter < k; iter++)
            {
                double lockedMs = 0;
                double freeCurrentMs = 0;

                for (int i = 0; i < k; i++)
                {
                    double len = Math.Max(0, parts[i].Length);
                    if (locked[i])
                        lockedMs += len;
                    else
                        freeCurrentMs += Math.Max(1, parts[i].LoopCount) * len;
                }

                double remainingTarget = desiredPartsMs - lockedMs;

                if (freeCurrentMs <= 0 || remainingTarget <= 0)
                {
                    for (int i = 0; i < k; i++)
                    {
                        if (!locked[i])
                            ideal[i] = 1.0;
                    }

                    break;
                }

                double scale = remainingTarget / freeCurrentMs;
                bool anyNewlyLocked = false;

                for (int i = 0; i < k; i++)
                {
                    if (locked[i])
                        continue;

                    double scaled = Math.Max(1, parts[i].LoopCount) * scale;

                    if (scaled < 1.0)
                    {
                        locked[i] = true;
                        ideal[i] = 1.0;
                        anyNewlyLocked = true;
                    }
                    else
                    {
                        ideal[i] = scaled;
                    }
                }

                if (!anyNewlyLocked)
                    break;
            }

            double totalPartsMs = 0;

            for (int i = 0; i < k; i++)
            {
                double clampedIdeal = double.IsFinite(ideal[i]) ? Math.Clamp(ideal[i], 1.0, MAX_LOOP_COUNT) : 1.0;
                counts[i] = Math.Clamp((int)Math.Round(clampedIdeal, MidpointRounding.AwayFromZero), 1, MAX_LOOP_COUNT);
                totalPartsMs += counts[i] * Math.Max(0, parts[i].Length);
            }

            // Refine integer rounding by +/-1 steps so total duration lands as close as possible to target
            // while keeping relative loop proportions faithful.
            for (int step = 0; step < k; step++)
            {
                double err = totalPartsMs - desiredPartsMs;
                double currentAbsErr = Math.Abs(err);
                double bestAbsErr = currentAbsErr;
                int dir = err > 0 ? -1 : 1;
                int bestIdx = -1;
                double bestDistortion = double.PositiveInfinity;

                for (int i = 0; i < k; i++)
                {
                    int candidate = counts[i] + dir;
                    if (candidate < 1 || candidate > MAX_LOOP_COUNT)
                        continue;

                    double len = Math.Max(0, parts[i].Length);
                    if (len <= 0)
                        continue;

                    double newAbsErr = Math.Abs(err + dir * len);

                    if (newAbsErr < currentAbsErr - 1e-6)
                    {
                        double distortion = Math.Abs(candidate - ideal[i]) / Math.Max(1, parts[i].LoopCount);

                        if (bestIdx < 0 || newAbsErr < bestAbsErr - 1e-6 || (Math.Abs(newAbsErr - bestAbsErr) <= 1e-6 && distortion < bestDistortion))
                        {
                            bestAbsErr = newAbsErr;
                            bestDistortion = distortion;
                            bestIdx = i;
                        }
                    }
                }

                if (bestIdx < 0)
                    break;

                counts[bestIdx] += dir;
                totalPartsMs += dir * Math.Max(0, parts[bestIdx].Length);
            }

            // Enforce the 2 GB WAV cap across all parts.
            var proposed = new PracticePart[k];
            for (int i = 0; i < k; i++)
                proposed[i] = parts[i] with { LoopCount = counts[i] };

            var capped = ClampPartsToWavCap(sourceTrackMs, proposed, playGaps, continueAfterLoop, byteRate);
            for (int i = 0; i < k; i++)
                counts[i] = capped[i].LoopCount;

            return counts;
        }

        public static double ComputePlayableDurationMs(double sourceTrackMs, double startTime, double endTime, int loopCount, bool playIntro, bool continueAfterLoop, double rate = 1.0)
        {
            double sectionLength = Math.Max(0, endTime - startTime);
            double introMs = playIntro ? startTime : 0;
            double outroMs = continueAfterLoop ? Math.Max(0, sourceTrackMs - endTime) : 0;
            double totalUnadjustedMs = introMs + Math.Max(1, loopCount) * sectionLength + outroMs;
            double safeRate = rate > 0.05 ? rate : 1.0;
            return totalUnadjustedMs / safeRate;
        }

        public static double ComputePlayableDurationMs(
            double sourceTrackMs,
            IReadOnlyList<PracticePart> parts,
            bool playIntro,
            bool playGaps,
            bool continueAfterLoop,
            double rate = 1.0)
        {
            if (parts == null || parts.Count == 0)
                return 0;

            double introMs = playIntro ? Math.Max(0, parts[0].StartTime) : 0;
            double partsMs = 0;
            double gapsMs = 0;

            for (int i = 0; i < parts.Count; i++)
            {
                partsMs += Math.Max(1, parts[i].LoopCount) * Math.Max(0, parts[i].Length);

                if (playGaps && i < parts.Count - 1)
                    gapsMs += Math.Max(0, parts[i + 1].StartTime - parts[i].EndTime);
            }

            double outroMs = continueAfterLoop ? Math.Max(0, sourceTrackMs - parts[^1].EndTime) : 0;
            double totalUnadjustedMs = introMs + partsMs + gapsMs + outroMs;
            double safeRate = double.IsFinite(rate) && rate > 0.05 ? rate : 1.0;
            return totalUnadjustedMs / safeRate;
        }

        /// <summary>
        /// Maps a timestamp on the practice-transformed timeline back to the equivalent timestamp on the original beatmap track
        /// using the precomputed segment table and binary search.
        /// Note that <see cref="ApplyToBeatmap"/> keeps part 1 loop 0 in original coordinates regardless of <see cref="PracticeSection.PlayIntro"/>.
        /// </summary>
        public static double MapPracticeTimeToOriginal(double practiceTimeMs, PracticeSection section)
        {
            if (!double.IsFinite(practiceTimeMs) || practiceTimeMs <= 0)
                return 0;

            var timeMap = section.TimeMap;
            if (timeMap.Count == 0)
                return practiceTimeMs;

            int lo = 0;
            int hi = timeMap.Count - 1;

            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (practiceTimeMs >= timeMap[mid].PracticeEnd)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            var seg = timeMap[lo];

            if (seg.Kind == PracticeSegmentKind.PartLoop)
            {
                double len = seg.SourceLength;
                if (!double.IsFinite(len) || len <= 0)
                    return seg.SourceStart;

                double offsetInLoop = (practiceTimeMs - seg.PracticeStart) % len;
                if (offsetInLoop < 0)
                    offsetInLoop += len;

                return seg.SourceStart + offsetInLoop;
            }

            return Math.Max(0, seg.SourceStart + (practiceTimeMs - seg.PracticeStart));
        }

        /// <summary>
        /// Maps an original beatmap timestamp forward to its first occurrence on the practice-transformed timeline
        /// using the precomputed segment table and binary search. Timestamps inside skipped gaps map to the seam entering the next part.
        /// </summary>
        public static double MapOriginalTimeToPractice(double originalTimeMs, PracticeSection section)
        {
            if (!double.IsFinite(originalTimeMs) || originalTimeMs <= 0)
                return 0;

            var timeMap = section.TimeMap;
            if (timeMap.Count == 0)
                return originalTimeMs;

            int lo = 0;
            int hi = timeMap.Count - 1;

            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (originalTimeMs >= timeMap[mid].SourceEnd)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            var seg = timeMap[lo];

            if (originalTimeMs < seg.SourceStart)
                return seg.PracticeStart;

            return seg.PracticeStart + (originalTimeMs - seg.SourceStart);
        }

        internal PracticeSection? LastAppliedSection { get; private set; }

        /// <summary>
        /// Star rating of the practice-transformed beatmap with all active mods, resolved before gameplay starts.
        /// </summary>
        internal double ResolvedStarRating { get; set; }

        public void ApplyToScoreProcessor(ScoreProcessor scoreProcessor)
        {
            if (LastAppliedSection == null || !double.IsFinite(ResolvedStarRating) || ResolvedStarRating <= 0)
                return;

            double stars = ResolvedStarRating;
            scoreProcessor.SetCustomTotalScoreCalculator((notesPlayed, rank, accuracy) =>
                PracticeScoreHelper.ComputePracticeTotalScore(stars, notesPlayed, rank, accuracy));
        }

        public ScoreRank AdjustRank(ScoreRank rank, double accuracy) => rank;

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            LastAppliedSection = null;

            if (!TryResolveSection(beatmap.BeatmapInfo, beatmap, out var section))
                return;

            var parts = section.Parts;
            int partCount = parts.Count;
            if (partCount == 0)
                return;

            int gapCount = Math.Max(0, partCount - 1);
            var introObjects = new List<HitObject>(section.PlayIntro ? section.IntroObjectCount : 0);
            var partObjects = new List<HitObject>[partCount];
            var gapObjects = gapCount > 0 ? new List<HitObject>[gapCount] : Array.Empty<List<HitObject>>();
            var outroObjects = new List<HitObject>(section.ContinueAfterLoop ? section.OutroObjectCount : 0);

            for (int p = 0; p < partCount; p++)
                partObjects[p] = new List<HitObject>(section.PartObjectCounts[p]);

            for (int g = 0; g < gapCount; g++)
                gapObjects[g] = new List<HitObject>(section.PlayGaps ? section.GapObjectCounts[g] : 0);

            double firstStart = parts[0].StartTime;
            double lastEnd = parts[^1].EndTime;

            // Keep the original successor even when the gap or outro is omitted.
            Span<int> afterPart = stackalloc int[partCount];
            var source = beatmap.HitObjects;
            for (int i = 0; i < source.Count; i++)
            {
                var obj = source[i];
                double objStart = obj.StartTime;
                double objEnd = GetObjectEndTimeBeforeDefaults(obj, beatmap);

                classifyHitObject(objStart, objEnd, parts, firstStart, lastEnd, out PracticeSegmentKind kind, out int index, out bool isClipped);
                if (isClipped)
                    continue;

                switch (kind)
                {
                    case PracticeSegmentKind.Intro:
                        if (section.PlayIntro)
                            introObjects.Add(obj);
                        break;

                    case PracticeSegmentKind.PartLoop:
                        partObjects[index].Add(obj);
                        afterPart[index] = i + 1;
                        break;

                    case PracticeSegmentKind.Gap:
                        if (section.PlayGaps)
                            gapObjects[index].Add(obj);
                        break;

                    case PracticeSegmentKind.Outro:
                        if (section.ContinueAfterLoop)
                            outroObjects.Add(obj);
                        break;
                }
            }

            if (section.LoopObjectCount <= 0)
                return;

            // End skip: each pass of a part drops its last N objects (up to the whole part), so every loop restart gets a breather.
            // The last pass keeps them when the run carries on without a cut (outro, played gap or a touching next part).
            bool anyEndSkip = false;
            var keptCounts = new int[partCount];
            var keepsLastPass = new bool[partCount];

            for (int p = 0; p < partCount; p++)
            {
                keptCounts[p] = Math.Max(0, partObjects[p].Count - ClampEndSkip(parts[p].EndSkip));
                keepsLastPass[p] = p + 1 == partCount
                    ? section.ContinueAfterLoop
                    : section.PlayGaps || parts[p + 1].StartTime <= parts[p].EndTime + BOUNDARY_EPSILON_MS;
            }

            int passObjectCount(int partIndex, int loopCount, int pass)
                => pass + 1 == loopCount && keepsLastPass[partIndex] ? partObjects[partIndex].Count : keptCounts[partIndex];

            var unrolled = new List<HitObject>(section.TotalObjectCount);
            var timeMap = section.TimeMap;

            List<SeamBoundary>? seams = null;
            int prevLoopCount = 0;
            bool prevLoopHadStartSeam = false;
            bool prevLoopPartBlends = false;

            if (section.PlayIntro)
            {
                for (int j = 0; j < introObjects.Count; j++)
                {
                    var cloned = CloneForOffset(introObjects[j], 0, forceNewCombo: false);
                    if (cloned != null)
                        unrolled.Add(cloned);
                }
            }

            for (int segIdx = 0; segIdx < timeMap.Count; segIdx++)
            {
                var seg = timeMap[segIdx];

                switch (seg.Kind)
                {
                    case PracticeSegmentKind.Intro:
                        break;

                    case PracticeSegmentKind.PartLoop:
                    {
                        var objs = partObjects[seg.PartIndex];
                        double len = seg.SourceLength;
                        bool partBlends = parts[seg.PartIndex].BlendSeam;
                        bool jumpedFromPrev = seg.PartIndex > 0
                                              && !section.PlayGaps
                                              && parts[seg.PartIndex].StartTime > parts[seg.PartIndex - 1].EndTime + BOUNDARY_EPSILON_MS;
                        bool jumpsToNext = seg.PartIndex + 1 < partCount
                                           && !section.PlayGaps
                                           && parts[seg.PartIndex + 1].StartTime > parts[seg.PartIndex].EndTime + BOUNDARY_EPSILON_MS
                                           && passObjectCount(seg.PartIndex + 1, parts[seg.PartIndex + 1].LoopCount, 0) > 0;
                        bool nextPartBlends = jumpsToNext && parts[seg.PartIndex + 1].BlendSeam;

                        for (int i = 0; i < seg.LoopCount; i++)
                        {
                            double offset = (seg.PracticeStart + i * len) - seg.SourceStart;
                            int passCount = passObjectCount(seg.PartIndex, seg.LoopCount, i);
                            if (passCount < objs.Count)
                                anyEndSkip = true;

                            bool forceStartCombo = i >= 1 || jumpedFromPrev;
                            int from = i == 0 && jumpedFromPrev ? seg.PartIndex - 1 : seg.PartIndex;
                            int first = 0;
                            bool trimmedSlider = false;

                            // At a cut the outgoing slider tail already plays this beat. Compare
                            // source times before moving control points or rounding slider durations.
                            if (forceStartCombo && TransformationVersion.Value >= 3 && prevLoopCount > 0 && passCount > 0)
                            {
                                var last = partObjects[from][keptCounts[from] - 1];
                                if (last is IHasPathWithRepeats)
                                {
                                    double tail = GetObjectEndTimeBeforeDefaults(last, beatmap);
                                    if (Math.Abs((tail - parts[from].EndTime) - (objs[0].StartTime - seg.SourceStart)) <= BOUNDARY_EPSILON_MS)
                                    {
                                        if (objs[0] is not (IHasPath or IHasDuration))
                                            first = 1;
                                        else if (TransformationVersion.Value >= 4 && objs[0] is IHasPath && unrolled[^1] is IHasPath outgoing && tail > last.StartTime)
                                        {
                                            // Both slider heads need a tap. Trim only this copy, leaving at most a beat for travel.
                                            double duration = tail - last.StartTime;
                                            double beat = beatmap.ControlPointInfo.TimingPointAt(last.StartTime).BeatLength;
                                            outgoing.Path.ExpectedDistance.Value = outgoing.Path.Distance * Math.Max(0.5, 1 - beat / duration);
                                            trimmedSlider = TransformationVersion.Value >= 5;
                                        }
                                    }
                                }
                            }

                            int count = passCount - first;
                            bool cycle = parts[seg.PartIndex].Mirror == MirrorMode.Cycle && TransformationVersion.Value >= 4;
                            bool mirror = cycle || (parts[seg.PartIndex].Mirror == MirrorMode.Auto && TransformationVersion.Value >= 3);
                            bool hasLoopSeam = i >= 1 && (partBlends || mirror) && prevLoopCount > 0 && count > 0;
                            bool hasJumpSeam = i == 0 && jumpedFromPrev && (prevLoopPartBlends || partBlends) && prevLoopCount > 0 && count > 0;
                            bool hasStartSeam = hasLoopSeam || hasJumpSeam || trimmedSlider;
                            bool hasEndSeam = (i + 1 < seg.LoopCount && partBlends && passCount > 0)
                                              || (i + 1 == seg.LoopCount && jumpsToNext && (partBlends || nextPartBlends) && passCount > 0);

                            if (hasStartSeam)
                            {
                                int maxBefore = prevLoopHadStartSeam ? prevLoopCount / 2 : prevLoopCount;
                                int maxAfter = hasEndSeam ? count / 2 : count;

                                // The preview may unroll more passes than gameplay. Reserve the same space at
                                // both ends of short loops even on the first and last passes.
                                if (hasLoopSeam)
                                {
                                    int half = (keptCounts[seg.PartIndex] - first) / 2;
                                    maxBefore = Math.Min(maxBefore, half);
                                    maxAfter = Math.Min(maxAfter, half);
                                }

                                if ((maxBefore > 0 && maxAfter > 0) || (hasLoopSeam && cycle) || trimmedSlider)
                                {
                                    // On a direct jump the outgoing part owns the seam if both parts enable smoothing.
                                    var settings = parts[prevLoopPartBlends ? from : seg.PartIndex];
                                    int successor = afterPart[from];
                                    HitObject? continuation = null;

                                    // Only use a note replaced on the same beat. End skip deliberately leaves a gap.
                                    if (first == 0 && TransformationVersion.Value >= 2 && parts[from].EndSkip == 0 && successor < source.Count
                                        && Math.Abs((source[successor].StartTime - parts[from].EndTime) - (objs[0].StartTime - seg.SourceStart)) <= BOUNDARY_EPSILON_MS)
                                        continuation = source[successor];

                                    seams ??= new List<SeamBoundary>();
                                    bool allowSmoothing = (first == 0 || TransformationVersion.Value >= 6) && settings.BlendSeam && maxBefore > 0 && maxAfter > 0;
                                    seams.Add(new SeamBoundary(unrolled.Count, maxBefore, maxAfter, allowSmoothing ? settings.SmoothingStrength : 0,
                                        settings.AdjustObjects, continuation, hasLoopSeam && mirror ? count : 0, cycle ? i : 0, trimmedSlider, first > 0));
                                }
                            }

                            int emitted = 0;

                            for (int j = first; j < passCount; j++)
                            {
                                var cloned = CloneForOffset(objs[j], offset, forceNewCombo: forceStartCombo && j == first);
                                if (cloned != null)
                                {
                                    unrolled.Add(cloned);
                                    emitted++;
                                }
                            }

                            prevLoopCount = emitted;
                            prevLoopHadStartSeam = hasStartSeam;
                            prevLoopPartBlends = partBlends;
                        }

                        break;
                    }

                    case PracticeSegmentKind.Gap:
                        prevLoopCount = 0;
                        prevLoopHadStartSeam = false;
                        prevLoopPartBlends = false;

                        if (section.PlayGaps)
                        {
                            var objs = gapObjects[seg.PartIndex];
                            double offset = seg.TimeOffset;

                            for (int j = 0; j < objs.Count; j++)
                            {
                                var cloned = CloneForOffset(objs[j], offset, forceNewCombo: false);
                                if (cloned != null)
                                    unrolled.Add(cloned);
                            }
                        }

                        break;

                    case PracticeSegmentKind.Outro:
                        prevLoopCount = 0;
                        prevLoopHadStartSeam = false;
                        prevLoopPartBlends = false;

                        if (section.ContinueAfterLoop)
                        {
                            double offset = seg.TimeOffset;

                            for (int j = 0; j < outroObjects.Count; j++)
                            {
                                var cloned = CloneForOffset(outroObjects[j], offset, forceNewCombo: false);
                                if (cloned != null)
                                    unrolled.Add(cloned);
                            }
                        }

                        break;
                }
            }

            if (unrolled.Count == 0)
                return;

            ReplaceHitObjects(beatmap, unrolled);
            beatmap.ControlPointInfo = rebuildControlPoints(beatmap.ControlPointInfo, section);
            beatmap.Breaks = rebuildBreaks(beatmap.Breaks, section);

            if (seams != null && seams.Count > 0)
                BlendSeams(beatmap, seams);

            if (anyEndSkip)
                addEndSkipBreaks(beatmap);

            LastAppliedSection = section;
        }

        protected virtual void BlendSeams(IBeatmap beatmap, IReadOnlyList<SeamBoundary> seams)
        {
        }

        protected abstract HitObject? CloneForOffset(HitObject source, double timeOffset, bool forceNewCombo);

        protected abstract void ReplaceHitObjects(IBeatmap beatmap, List<HitObject> unrolled);

        private static ControlPointInfo rebuildControlPoints(ControlPointInfo source, PracticeSection section)
        {
            bool isLegacy = source is LegacyControlPointInfo;
            ControlPointInfo result = isLegacy ? new LegacyControlPointInfo() : new ControlPointInfo();

            var timeMap = section.TimeMap;
            var parts = section.Parts;
            double firstPartEnd = parts[0].EndTime;

            void addPoints<T>(IReadOnlyList<T> points, Func<double, T> activeAt)
                where T : ControlPoint
            {
                // Keep all points before part 1's end untouched in original time space (exact < firstPartEnd matching activeAt semantics).
                for (int idx = 0; idx < points.Count; idx++)
                {
                    var pt = points[idx];
                    if (pt.Time < firstPartEnd)
                        result.Add(pt.Time, cloneControlPoint(pt));
                    else
                        break;
                }

                // Emit every subsequent segment in order: active snapshot at segment start + interior points strictly inside (SourceStart, SourceEnd).
                for (int segIdx = 0; segIdx < timeMap.Count; segIdx++)
                {
                    var seg = timeMap[segIdx];

                    if (seg.Kind == PracticeSegmentKind.Intro)
                        continue;

                    if (seg.Kind == PracticeSegmentKind.Outro)
                    {
                        if (!section.ContinueAfterLoop)
                            continue;

                        double offset = seg.TimeOffset;
                        result.Add(seg.PracticeStart, cloneControlPoint(activeAt(seg.SourceStart)));

                        int startIdx = upperBoundControlPoint(points, seg.SourceStart);
                        for (int idx = startIdx; idx < points.Count; idx++)
                            result.Add(points[idx].Time + offset, cloneControlPoint(points[idx]));

                        continue;
                    }

                    if (seg.Kind == PracticeSegmentKind.Gap)
                    {
                        double offset = seg.TimeOffset;
                        result.Add(seg.PracticeStart, cloneControlPoint(activeAt(seg.SourceStart)));

                        int startIdx = upperBoundControlPoint(points, seg.SourceStart);
                        for (int idx = startIdx; idx < points.Count && points[idx].Time < seg.SourceEnd; idx++)
                            result.Add(points[idx].Time + offset, cloneControlPoint(points[idx]));

                        continue;
                    }

                    // PartLoop segment: for Part 0, loop 0 was already emitted in original time space above.
                    int firstLoopToEmit = seg.PartIndex == 0 ? 1 : 0;
                    if (firstLoopToEmit >= seg.LoopCount)
                        continue;

                    var activeAtStart = activeAt(seg.SourceStart);
                    int interiorStart = upperBoundControlPoint(points, seg.SourceStart);
                    int interiorEnd = interiorStart;
                    while (interiorEnd < points.Count && points[interiorEnd].Time < seg.SourceEnd)
                        interiorEnd++;

                    double len = seg.SourceLength;

                    for (int i = firstLoopToEmit; i < seg.LoopCount; i++)
                    {
                        double segPracticeStart = seg.PracticeStart + i * len;
                        double offset = segPracticeStart - seg.SourceStart;

                        result.Add(segPracticeStart, cloneControlPoint(activeAtStart));

                        for (int idx = interiorStart; idx < interiorEnd; idx++)
                            result.Add(points[idx].Time + offset, cloneControlPoint(points[idx]));
                    }
                }
            }

            addPoints(source.TimingPoints, source.TimingPointAt);
            addPoints(source.EffectPoints, source.EffectPointAt);

            if (source is LegacyControlPointInfo legacy)
            {
                addPoints(legacy.DifficultyPoints, legacy.DifficultyPointAt);
                addPoints(legacy.SamplePoints, legacy.SamplePointAt);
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

        private static ControlPoint cloneControlPoint(ControlPoint point) => (ControlPoint)point.DeepClone();

        /// <summary>
        /// End-skipped objects leave empty stretches; turn the long ones into breaks (same spacing rules as the editor's automatic breaks)
        /// so they show the break overlay and can be skipped. Existing breaks are kept as they are.
        /// </summary>
        private static void addEndSkipBreaks(IBeatmap beatmap)
        {
            var objects = beatmap.HitObjects;
            var breaks = beatmap.Breaks;
            double currentMaxEndTime = double.MinValue;

            for (int i = 1; i < objects.Count; i++)
            {
                currentMaxEndTime = Math.Max(currentMaxEndTime, GetObjectEndTimeBeforeDefaults(objects[i - 1], beatmap));

                var next = objects[i];
                if (next.StartTime - currentMaxEndTime < BreakPeriod.MIN_GAP_DURATION)
                    continue;

                double breakStart = currentMaxEndTime + BreakPeriod.GAP_BEFORE_BREAK;
                double breakEnd = next.StartTime - Math.Max(BreakPeriod.GAP_AFTER_BREAK, beatmap.ControlPointInfo.TimingPointAt(next.StartTime).BeatLength * 2);

                if (breakEnd - breakStart < BreakPeriod.MIN_BREAK_DURATION)
                    continue;

                bool overlaps = false;

                foreach (var existing in breaks)
                {
                    if (existing.StartTime < breakEnd && breakStart < existing.EndTime)
                    {
                        overlaps = true;
                        break;
                    }
                }

                if (!overlaps)
                    breaks.Add(new BreakPeriod(breakStart, breakEnd));
            }
        }

        private static SortedList<BreakPeriod> rebuildBreaks(SortedList<BreakPeriod> source, PracticeSection section)
        {
            var result = new SortedList<BreakPeriod>(Comparer<BreakPeriod>.Default);
            var timeMap = section.TimeMap;
            double firstStart = section.Parts.Count > 0 ? section.Parts[0].StartTime : 0;

            foreach (var br in source)
            {
                if (br.EndTime <= firstStart + BOUNDARY_EPSILON_MS)
                {
                    if (section.PlayIntro)
                        result.Add(br);
                    continue;
                }

                for (int segIdx = 0; segIdx < timeMap.Count; segIdx++)
                {
                    var seg = timeMap[segIdx];

                    switch (seg.Kind)
                    {
                        case PracticeSegmentKind.Intro:
                            break;

                        case PracticeSegmentKind.PartLoop:
                            if (br.StartTime >= seg.SourceStart - BOUNDARY_EPSILON_MS && br.EndTime <= seg.SourceEnd + BOUNDARY_EPSILON_MS)
                            {
                                double len = seg.SourceLength;
                                for (int i = 0; i < seg.LoopCount; i++)
                                {
                                    double offset = (seg.PracticeStart + i * len) - seg.SourceStart;
                                    result.Add(new BreakPeriod(br.StartTime + offset, br.EndTime + offset));
                                }

                                goto nextBreak;
                            }

                            break;

                        case PracticeSegmentKind.Gap:
                            if (br.StartTime >= seg.SourceStart - BOUNDARY_EPSILON_MS && br.EndTime <= seg.SourceEnd + BOUNDARY_EPSILON_MS)
                            {
                                if (section.PlayGaps)
                                {
                                    double offset = seg.TimeOffset;
                                    result.Add(new BreakPeriod(br.StartTime + offset, br.EndTime + offset));
                                }

                                goto nextBreak;
                            }

                            break;

                        case PracticeSegmentKind.Outro:
                            if (br.StartTime >= seg.SourceStart - BOUNDARY_EPSILON_MS && section.ContinueAfterLoop)
                            {
                                double offset = seg.TimeOffset;
                                result.Add(new BreakPeriod(br.StartTime + offset, br.EndTime + offset));
                                goto nextBreak;
                            }

                            break;
                    }
                }

                nextBreak: ;
            }

            return result;
        }

        public static string FormatTimestamp(double ms)
        {
            if (!double.IsFinite(ms) || ms < 0)
                ms = 0;

            var ts = TimeSpan.FromMilliseconds(ms);
            return ts.TotalHours >= 1
                ? $@"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
                : $@"{ts.Minutes}:{ts.Seconds:D2}";
        }
    }
}
