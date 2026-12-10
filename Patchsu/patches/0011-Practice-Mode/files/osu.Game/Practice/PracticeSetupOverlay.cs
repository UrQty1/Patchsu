// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Configuration;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Patchsu;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Practice
{
    /// <summary>
    /// Overlay for configuring a looped Practice Mode beatmap section with a live playfield preview
    /// and a strain-based summary timeline.
    /// </summary>
    public partial class PracticeSetupOverlay : OsuFocusedOverlayContainer
    {
        internal const double MIN_SECTION_MS = 100;
        internal const int DIFFICULTY_GRAPH_BINS = 150;

        private const double preview_target_forward_duration_ms = 180_000.0;
        private const int preview_min_loops = 2;
        private const int preview_max_loops = 50;

        private const float panel_width = 910;
        private const float section_gap = 10;
        private const float star_rating_pill_x = 34;
        private const float initial_preview_height = 240;
        private const float max_preview_width = 436;
        private const float preview_aspect_ratio = 16f / 9f;
        private const double enter_duration = 500;
        private const double exit_duration = 200;
        private const double star_rating_debounce_ms = 200;
        private const double mod_change_debounce_ms = 120;
        private const double seek_suppress_ms = 100;
        private const double clock_update_interval_ms = 1000.0 / 30.0;
        private const int max_selection_history = 10;

        private static readonly string[] percent_strings = Enumerable.Range(0, 101).Select(static i => $@"{i}%").ToArray();

        protected override string PopInSampleName => @"UI/overlay-big-pop-in";
        protected override string PopOutSampleName => @"UI/overlay-big-pop-out";

        // SoloSongSelect adds this overlay inside ScreenContainer, so dimming via IOverlayManager would dim this overlay too.
        protected override bool DimMainContent => false;

        public Action<ModPractice>? StartPracticeRequested;

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Aquamarine);

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> selectedMods { get; set; } = null!;

        [Resolved]
        private MusicController? musicController { get; set; }

        [Resolved(canBeNull: true)]
        private AudioManager? audioManager { get; set; }

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        private WorkingBeatmap? workingBeatmap;
        private IBeatmap? sourceBeatmap;
        private Ruleset? cachedRuleset;
        private ModPractice? practiceModTemplate;
        private ModPractice? pendingInitialSettings;
        private bool overlayOpened;
        // Timeline length: ends at the last hit object's end, like the real practice run.
        private double mapLengthMs;
        // Full audio length, only used for the WAV loop cap (PracticeAudioCache caps loops by the real audio length).
        private double trackLengthMs;
        private double entireMapStartMs;
        private double entireMapEndMs;
        private double cachedActiveRate = 1.0;

        private readonly List<(double Start, double End)> kiaiRanges = new List<(double, double)>();
        private readonly List<KiaiOption> kiaiOptions = new List<KiaiOption>();
        private readonly List<double> bookmarks = new List<double>();
        private readonly List<double> timingPoints = new List<double>();
        private readonly List<double> hitObjectStartTimes = new List<double>();
        private readonly List<double> hitObjectEndTimes = new List<double>();
        private (double Start, double End)[]? cachedObjectSpans;
        private double cachedMaxObjectDuration;
        private bool cachedHasNonFiniteObject;

        private readonly List<ModPractice.PracticePart> parts = new List<ModPractice.PracticePart>(ModPractice.MAX_PARTS);
        private int activePartIndex;

        private double startTimeMs => parts.Count > 0 ? parts[activePartIndex].StartTime : 0;
        private double endTimeMs => parts.Count > 0 ? parts[activePartIndex].EndTime : 0;
        private int loopCount => parts.Count > 0 ? parts[activePartIndex].LoopCount : 1;
        private int activeEndSkip => parts.Count > 0 ? parts[activePartIndex].EndSkip : 0;
        private ModPractice.PracticeFadeStyle activeFadeIn => parts.Count > 0 ? parts[activePartIndex].FadeIn : ModPractice.PracticeFadeStyle.Punchy;

        private readonly List<ModPractice.PracticePart> previewPartsBuffer = new List<ModPractice.PracticePart>(ModPractice.MAX_PARTS);
        private ModPractice.PracticeSection currentPreviewSection;
        private bool currentPreviewSectionIsRepeat = true;
        private bool currentPreviewUsesOriginalSlot;
        private bool hasCurrentPreviewSection;
        private bool isPreviewingGap;
        private double activeGapEndMs;
        private ModPractice.PracticeSection builtPreviewSection;
        private bool hasBuiltPreviewSection;
        private int previewLoopCount = preview_min_loops;
        private bool updatingInputs;

        private readonly BindableBool playIntro = new BindableBool(true);
        private readonly BindableBool playGaps = new BindableBool(true);
        private readonly BindableBool playGapsToggle = new BindableBool(true);
        private readonly BindableBool continueAfterLoop = new BindableBool(true);
        private readonly Bindable<string> endSkip = new Bindable<string>(string.Empty);
        private readonly BindableBool previewRepeat = new BindableBool(true);
        private Bindable<bool> beatmapSkinsSetting = null!;
        private Bindable<bool> beatmapColoursSetting = null!;
        private Bindable<bool> beatmapHitsoundsSetting = null!;

        private readonly record struct PartsSnapshot(ModPractice.PracticePart[] Parts, int ActiveIndex, bool PlayGaps);

        private readonly List<PartsSnapshot> undoHistory = new List<PartsSnapshot>();
        private readonly List<PartsSnapshot> redoHistory = new List<PartsSnapshot>();
        private PartsSnapshot? dragStartSnapshot;

        private double previewTimeMs;
        private bool previewPlaying;
        private bool isScrubbing;

        /// <summary>
        /// An arrow key is held: the playfield jumps straight to each step (like timeline scrubbing) instead of re-running the
        /// seek preroll on every key repeat, while playback and audio keep running.
        /// </summary>
        private bool isKeyScrubbing;

        private const double playhead_nudge_chain_ms = 500;
        private double lastPlayheadNudgeTargetMs;
        private double lastPlayheadNudgeClockTime = double.NegativeInfinity;
        private bool musicStateCaptured;
        private bool musicWasPlaying;
        private bool musicTouched;

        // Only a popup that played its own preview hands the song select music over at the playhead when it closes.
        private bool previewStartedInPopup;

        private Track? previewTrack;
        private ITrackStore? previewTrackStore;
        private bool previewTrackRangeValid;
        private CancellationTokenSource? previewTrackCts;
        private int previewTrackGeneration;
        private double lastAudioSeekClockTime = double.NegativeInfinity;

        private Track? originalPreviewTrack;
        private ITrackStore? originalPreviewTrackStore;
        private bool originalPreviewTrackValid;
        private CancellationTokenSource? originalTrackCts;
        private int originalTrackGeneration;
        private double lastOriginalAudioSeekClockTime = double.NegativeInfinity;

        private CancellationTokenSource? previewBuildCts;
        private int previewBuildGeneration;
        private bool previewBuildPending;
        private bool pendingBuildIncludesTrack;

        // Mods (and whether it only swaps mods) of the build in flight, so a mod toggled back before it lands cancels it.
        private Mod[]? pendingPreviewMods;
        private bool pendingPreviewModOnly;

        private CancellationTokenSource? originalBuildCts;
        private int originalBuildGeneration;
        private bool originalBuildPending;
        private bool pendingOriginalBuildIncludesTrack;
        private Mod[]? pendingOriginalMods;
        private bool pendingOriginalModOnly;

        // Last completed preview builds, reused by mod changes and slot switches that don't need a full rebuild.
        private IBeatmap? builtPreviewBeatmap;
        private Score? builtAutoplayScore;
        private Mod[]? builtPreviewMods;

        private bool hasBuiltOriginalPreview;
        private IBeatmap? builtOriginalBeatmap;
        private Score? builtOriginalAutoplayScore;
        private Mod[]? builtOriginalMods;

        private readonly record struct PreviewBuildCacheKey(int StartMs, int EndMs, int Loops, int EndSkip, bool BlendSeam, int ModRevision);
        private readonly BoundedLruCache<PreviewBuildCacheKey, (IBeatmap Beatmap, Score? Score)> previewBuildCache = new BoundedLruCache<PreviewBuildCacheKey, (IBeatmap, Score?)>(ModPractice.MAX_PARTS);
        private int previewModRevision;

        // Mod track adjustments are bound to the preview track (like MusicController), so rate mods never rebuild it.
        private AudioAdjustments previewModAdjustments = new AudioAdjustments();
        private ModSettingChangeTracker? modSettingChangeTracker;
        private ScheduledDelegate? modChangeDebounce;
        private bool modsDirtyWhileHidden;
        private Mod[]? lastObservedMods;
        private readonly Dictionary<string, int> modSignatureIds = new Dictionary<string, int>();
        private readonly StringBuilder modSignatureBuilder = new StringBuilder();
        private int starRatingModRevision;
        private bool pendingStrainRecalc;

        private int lastClockMs = int.MinValue;
        private double lastClockTextUpdateTime = double.NegativeInfinity;
        private int lastClockPercent = int.MinValue;
        private double lastPlayheadMs = double.NaN;
        private float lastSyncedFormHeight = -1;

        private CancellationTokenSource? difficultyCts;
        private int difficultyGeneration;
        private bool difficultyGraphReady;
        private StarDifficulty? cachedFullMapStarDifficulty;
        private int cachedFullMapStarDifficultyModRevision = -1;

        private ScheduledDelegate? starRatingDebounce;
        private CancellationTokenSource? starRatingCts;
        private int starRatingGeneration;
        private bool practiceStarRatingReady;
        private bool hasStarRatingInputKey;
        private double lastSrStartMs;
        private double lastSrEndMs;
        private int lastSrLoopCount;
        private string lastSrExtraParts = string.Empty;
        private bool lastSrPlayIntro;
        private bool lastSrPlayGaps = true;
        private bool lastSrContinueAfterLoop;
        private int lastSrModRevision = -1;

        private int lastBoxStartMs = int.MinValue;
        private int lastBoxEndMs = int.MinValue;
        private int lastBoxLoopCount = int.MinValue;
        private int lastBoxTargetSec = int.MinValue;
        private double lastDragBoxUpdateTime = double.NegativeInfinity;
        private int lastWarningState = int.MinValue;
        private int lastWarningClipped = int.MinValue;
        private readonly List<double> lastWarningPartEdges = new List<double>();
        private List<ModPractice.ClippedObject> clippedWarningObjects = new List<ModPractice.ClippedObject>();
        private List<ModPractice.ClippedObject> clippedWarningScratch = new List<ModPractice.ClippedObject>();
        private bool hasFooterSummaryState;
        private int lastFooterPartCount;
        private bool lastFooterPlayGaps;
        private bool lastFooterShowIntro;
        private int lastFooterIntroSec;
        private readonly int[] lastFooterPartSecs = new int[ModPractice.MAX_PARTS];
        private readonly int[] lastFooterPartLoops = new int[ModPractice.MAX_PARTS];
        private readonly int[] lastFooterGapSecs = new int[ModPractice.MAX_PARTS];
        private bool lastFooterShowOutro;
        private int lastFooterOutroSec;
        private int lastFooterBaseSec;
        private int lastFooterEffSec;
        private bool lastFooterShowRate;
        private int lastFooterRateHundredths;
        private readonly StringBuilder summaryFormulaBuilder = new StringBuilder(128);
        private string lastFooterFormulaStr = string.Empty;
        private string lastFooterTotalStr = string.Empty;
        private string lastFooterRateStr = string.Empty;

        private Container cardContainer = null!;
        private PracticePreviewPlayfield previewPlayfield = null!;
        private Container formColumnWrapper = null!;
        private FillFlowContainer formColumn = null!;
        private Container kiaiDropdownSlot = null!;
        private FormDropdown<KiaiOption> kiaiDropdown = null!;
        private SectionTimeFormTextBox startTimeBox = null!;
        private SectionTimeFormTextBox endTimeBox = null!;
        private FormNumberBox loopCountBox = null!;
        private FormTextBox targetLengthBox = null!;
        private FormCheckBox playGapsCheckBox = null!;
        private Container fadeInDropdownSlot = null!;
        private FormDropdown<ModPractice.PracticeFadeStyle> fadeInDropdown = null!;
        private ClockDisplayControl clockControl = null!;
        private OsuSpriteText percentText = null!;
        private StarRatingDisplay starRatingDisplay = null!;
        private PracticeSummaryTimeline timeline = null!;
        private IconButton playPauseButton = null!;
        private IconButton repeatButton = null!;
        private FooterSummaryRow footerSummaryRow = null!;
        private OsuTextFlowContainer warningText = null!;
        private RoundedButton startButton = null!;
        private SaveAsBeatmapButton saveAsBeatmapButton = null!;

        private static readonly IconUsage play_icon = FontAwesome.Regular.PlayCircle;
        private static readonly IconUsage pause_icon = FontAwesome.Regular.PauseCircle;
        private const int entire_map_option_index = -2;
        private const int custom_option_index = -1;
        private static readonly KiaiOption entire_map_option = new KiaiOption(entire_map_option_index, @"Entire map");
        private static readonly KiaiOption custom_kiai_option = new KiaiOption(custom_option_index, @"Custom");

        internal double StartTimeMs => startTimeMs;
        internal double EndTimeMs => endTimeMs;
        internal int LoopCount => loopCount;
        internal IReadOnlyList<ModPractice.PracticePart> Parts => parts;
        internal int ActivePartIndex => activePartIndex;
        internal bool PlayIntroValue => playIntro.Value;
        internal bool PlayGapsValue => playGaps.Value;
        internal bool IsPlayGapsCheckBoxVisible => playGapsCheckBox.IsPresent;
        internal bool IsPlayGapsCheckBoxEnabled => !playGapsCheckBox.IsDisabled;
        internal bool ContinueAfterLoopValue => continueAfterLoop.Value;
        internal ModPractice.PracticeFadeStyle ActiveFadeIn => activeFadeIn;
        internal bool PreviewRepeatValue => previewRepeat.Value;
        internal IconButton RepeatButton => repeatButton;
        internal int UndoHistoryCount => undoHistory.Count;
        internal int RedoHistoryCount => redoHistory.Count;
        internal double PreviewTimeMs => previewTimeMs;
        internal double PreviewTransformedEndMs => getPreviewTransformedEndMs();
        internal bool IsPreviewPlaying => previewPlaying;
        internal bool IsPreviewingGap => isPreviewingGap;
        internal bool IsUsingOriginalPreview => previewPlayfield.ActiveSlot == PracticePreviewPlayfield.PreviewSlot.Original;
        internal IBeatmap? ActivePreviewBeatmap => previewPlayfield.ActiveSlot == PracticePreviewPlayfield.PreviewSlot.Original ? builtOriginalBeatmap : builtPreviewBeatmap;
        internal bool IsScrubbing => isScrubbing;
        internal double PreviewPlayfieldTimeMs => previewPlayfield.DisplayedTimeMs;
        internal bool IsSamplePlaybackDisabled => previewPlayfield.SamplePlaybackDisabled.Value;
        internal bool IsActivePreviewHostAttached => previewPlayfield.IsActiveHostAttached;
        internal bool IsActivePreviewHostStopMuted => previewPlayfield.IsActiveHostStopMuted;
        internal bool IsPreviewTrackRunning => getActivePreviewTrack()?.IsRunning == true;
        internal double PreviewTrackRate => getActivePreviewTrack() is { } activeTrack
            ? activeTrack.Rate
            : previewModAdjustments.AggregateTempo.Value * previewModAdjustments.AggregateFrequency.Value;
        internal int PreviewRebuildCount { get; private set; }
        internal bool HasActivePreview => previewPlayfield.HasActiveRuleset;
        internal bool IsPreviewCaughtUp => !(isUsingOriginalPreviewSlot() ? originalBuildPending : previewBuildPending)
                                           && modChangeDebounce == null
                                           && previewPlayfield.IsCaughtUp;
        internal bool IsDifficultyGraphReady => difficultyGraphReady;
        internal bool IsPracticeStarRatingReady => practiceStarRatingReady;
        internal StarDifficulty CurrentStarDifficulty => starRatingDisplay.Current.Value;
        internal bool IsEditingClock => clockControl.IsEditing;
        internal string SummaryText { get; private set; } = string.Empty;
        internal bool IsFooterTruncated => footerSummaryRow.IsFormulaTruncated;
        internal string FooterTooltipText => footerSummaryRow.TooltipText.ToString();
        internal string SelectedKiaiLabel => kiaiDropdown.Current.Value.Label;
        internal int PreviewLoopCount => previewLoopCount;

        [BackgroundDependencyLoader]
        private void load(OsuColour colours)
        {
            RelativeSizeAxes = Axes.Both;

            PatchsuSettings.Current.BindWith(@"Practice", @"PlayIntro", true, playIntro);
            PatchsuSettings.Current.BindWith(@"Practice", @"PlayGaps", true, playGaps);
            PatchsuSettings.Current.BindWith(@"Practice", @"ContinueAfterLoop", true, continueAfterLoop);
            PatchsuSettings.Current.BindWith(@"Practice", @"PreviewRepeat", true, previewRepeat);
            playGapsToggle.Value = playGaps.Value;
            beatmapSkinsSetting = config.GetBindable<bool>(OsuSetting.BeatmapSkins);
            beatmapColoursSetting = config.GetBindable<bool>(OsuSetting.BeatmapColours);
            beatmapHitsoundsSetting = config.GetBindable<bool>(OsuSetting.BeatmapHitsounds);

            float initialPreviewWidth = MathF.Round(initial_preview_height * preview_aspect_ratio);

            Child = new PopoverContainer
            {
                RelativeSizeAxes = Axes.Both,
                Child = new OsuContextMenuContainer
                {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4.Black.Opacity(0.5f),
                        },
                        cardContainer = new Container
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Width = panel_width,
                            AutoSizeAxes = Axes.Y,
                            Masking = true,
                            CornerRadius = 10,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = colours.GreySeaFoamDarker,
                                },
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Children = new Drawable[]
                                    {
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Children = new Drawable[]
                                            {
                                                new Box
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    Colour = colours.GreySeaFoamDark,
                                                },
                                                new OsuSpriteText
                                                {
                                                    Anchor = Anchor.Centre,
                                                    Origin = Anchor.Centre,
                                                    Text = @"Practice setup",
                                                    Font = OsuFont.GetFont(size: 30),
                                                    Padding = new MarginPadding { Vertical = 10 },
                                                },
                                                new IconButton
                                                {
                                                    Anchor = Anchor.CentreRight,
                                                    Origin = Anchor.CentreRight,
                                                    Icon = FontAwesome.Solid.Times,
                                                    Colour = colours.GreySeaFoamDarker,
                                                    Scale = new Vector2(0.8f),
                                                    X = -10,
                                                    Action = Hide,
                                                },
                                            },
                                        },
                                        new FillFlowContainer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Direction = FillDirection.Vertical,
                                            Padding = new MarginPadding(section_gap),
                                            Spacing = new Vector2(0, section_gap),
                                            Children = new Drawable[]
                                            {
                                                new Container
                                                {
                                                    RelativeSizeAxes = Axes.X,
                                                    AutoSizeAxes = Axes.Y,
                                                    Depth = -1,
                                                    Children = new Drawable[]
                                                    {
                                                        previewPlayfield = new PracticePreviewPlayfield
                                                        {
                                                            Anchor = Anchor.TopLeft,
                                                            Origin = Anchor.TopLeft,
                                                            Size = new Vector2(initialPreviewWidth, initial_preview_height),
                                                        },
                                                        formColumnWrapper = new Container
                                                        {
                                                            Anchor = Anchor.TopLeft,
                                                            Origin = Anchor.TopLeft,
                                                            RelativeSizeAxes = Axes.X,
                                                            AutoSizeAxes = Axes.Y,
                                                            Depth = -1,
                                                            Padding = new MarginPadding { Left = initialPreviewWidth + section_gap },
                                                            Child = formColumn = new FillFlowContainer
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                AutoSizeAxes = Axes.Y,
                                                                Direction = FillDirection.Vertical,
                                                                Spacing = new Vector2(0, 5),
                                                                Children = new Drawable[]
                                                                {
                                                                    new GridContainer
                                                                    {
                                                                        RelativeSizeAxes = Axes.X,
                                                                        AutoSizeAxes = Axes.Y,
                                                                        Depth = -2,
                                                                        RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                                                        ColumnDimensions = new[]
                                                                        {
                                                                            new Dimension(),
                                                                            new Dimension(GridSizeMode.Absolute, 5),
                                                                            new Dimension(),
                                                                        },
                                                                        Content = new[]
                                                                        {
                                                                            new Drawable[]
                                                                            {
                                                                                kiaiDropdownSlot = new Container
                                                                                {
                                                                                    RelativeSizeAxes = Axes.X,
                                                                                    Height = 51,
                                                                                    Child = kiaiDropdown = new FormDropdown<KiaiOption>
                                                                                    {
                                                                                        Caption = @"Beatmap parts",
                                                                                        HintText = @"Jump to the entire map or a kiai section, or adjust the range manually for Custom.",
                                                                                        MaxHeight = 180,
                                                                                        Items = new[] { entire_map_option, custom_kiai_option },
                                                                                    },
                                                                                },
                                                                                Empty(),
                                                                                fadeInDropdownSlot = new Container
                                                                                {
                                                                                    RelativeSizeAxes = Axes.X,
                                                                                    Height = 51,
                                                                                    Child = fadeInDropdown = new FormDropdown<ModPractice.PracticeFadeStyle>
                                                                                    {
                                                                                        Caption = @"Fade in",
                                                                                        HintText = @"How the audio should blend into START of THIS section.",
                                                                                        Items = new[]
                                                                                        {
                                                                                            ModPractice.PracticeFadeStyle.Beat,
                                                                                            ModPractice.PracticeFadeStyle.BeatTail,
                                                                                            ModPractice.PracticeFadeStyle.TwoBeat,
                                                                                            ModPractice.PracticeFadeStyle.TwoBeatTail,
                                                                                            ModPractice.PracticeFadeStyle.ThreeBeat,
                                                                                            ModPractice.PracticeFadeStyle.ThreeBeatTail,
                                                                                            ModPractice.PracticeFadeStyle.FourBeat,
                                                                                            ModPractice.PracticeFadeStyle.FourBeatTail,
                                                                                            ModPractice.PracticeFadeStyle.BassFirst,
                                                                                            ModPractice.PracticeFadeStyle.Tail,
                                                                                            ModPractice.PracticeFadeStyle.Smooth,
                                                                                            ModPractice.PracticeFadeStyle.CrossfadeTail,
                                                                                            ModPractice.PracticeFadeStyle.Cut,
                                                                                            ModPractice.PracticeFadeStyle.Blend,
                                                                                            ModPractice.PracticeFadeStyle.HighTail,
                                                                                            ModPractice.PracticeFadeStyle.Punchy,
                                                                                            ModPractice.PracticeFadeStyle.PunchyTail,
                                                                                            ModPractice.PracticeFadeStyle.Stagger,
                                                                                            ModPractice.PracticeFadeStyle.VocalTail,
                                                                                            ModPractice.PracticeFadeStyle.OutIn,
                                                                                        },
                                                                                    },
                                                                                },
                                                                            },
                                                                        },
                                                                    },
                                                                    new GridContainer
                                                                    {
                                                                        RelativeSizeAxes = Axes.X,
                                                                        AutoSizeAxes = Axes.Y,
                                                                        RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                                                        ColumnDimensions = new[]
                                                                        {
                                                                            new Dimension(),
                                                                            new Dimension(GridSizeMode.Absolute, 5),
                                                                            new Dimension(),
                                                                        },
                                                                        Content = new[]
                                                                        {
                                                                            new Drawable[]
                                                                            {
                                                                                startTimeBox = new SectionTimeFormTextBox
                                                                                {
                                                                                    Caption = @"Section start",
                                                                                    HintText = @"Drag the left edge on the timeline (Shift-drag snaps to difficulty bars), use Ctrl+Left/Right here to step by hit object, or paste an editor timestamp like 00:51:168 (1,2,3) -.",
                                                                                    SelectAllOnFocus = true,
                                                                                    OnNudgeRequested = nudgeStartTime,
                                                                            OnResetRequested = () => setStartTime(entireMapStartMs),
                                                                            OnBringToPlayheadRequested = bringStartToPlayhead,
                                                                            OnMoveToSectionRequested = () => onTimelineSeekRequested(startTimeMs),
                                                                                },
                                                                                Empty(),
                                                                                endTimeBox = new SectionTimeFormTextBox
                                                                                {
                                                                                    Caption = @"Section end",
                                                                                    HintText = @"Drag the right edge on the timeline (Shift-drag snaps to difficulty bars), use Ctrl+Left/Right here to step by hit object, or type mm:ss:fff.",
                                                                                    SelectAllOnFocus = true,
                                                                                    OnNudgeRequested = nudgeEndTime,
                                                                            OnResetRequested = () => setEndTime(entireMapEndMs),
                                                                            OnBringToPlayheadRequested = bringEndToPlayhead,
                                                                            OnMoveToSectionRequested = () => onTimelineSeekRequested(endTimeMs),
                                                                                },
                                                                            },
                                                                        },
                                                                    },
                                                                    new GridContainer
                                                                    {
                                                                        RelativeSizeAxes = Axes.X,
                                                                        AutoSizeAxes = Axes.Y,
                                                                        RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                                                        ColumnDimensions = new[]
                                                                        {
                                                                            new Dimension(),
                                                                            new Dimension(GridSizeMode.Absolute, 5),
                                                                            new Dimension(),
                                                                        },
                                                                        Content = new[]
                                                                        {
                                                                            new Drawable[]
                                                                            {
                                                                                loopCountBox = new FormNumberBox
                                                                                {
                                                                                    Caption = @"Loops",
                                                                                    HintText = @"Number of times the selected section repeats back-to-back.",
                                                                                },
                                                                                Empty(),
                                                                                targetLengthBox = new FormTextBox
                                                                                {
                                                                                    Caption = @"Target length",
                                                                                    HintText = @"Enter a target total length (e.g. 10:00 or 1:00:00) to pick the closest loop count.",
                                                                                    PlaceholderText = @"e.g. 10:00",
                                                                                    SelectAllOnFocus = true,
                                                                                },
                                                                            },
                                                                        },
                                                                    },
                                                                    new GridContainer
                                                                    {
                                                                        RelativeSizeAxes = Axes.X,
                                                                        AutoSizeAxes = Axes.Y,
                                                                        RowDimensions = new[]
                                                                        {
                                                                            new Dimension(GridSizeMode.AutoSize),
                                                                            new Dimension(GridSizeMode.Absolute, 5),
                                                                            new Dimension(GridSizeMode.AutoSize),
                                                                        },
                                                                        ColumnDimensions = new[]
                                                                        {
                                                                            new Dimension(),
                                                                            new Dimension(GridSizeMode.Absolute, 5),
                                                                            new Dimension(),
                                                                        },
                                                                        Content = new[]
                                                                        {
                                                                            new Drawable[]
                                                                            {
                                                                                new FormCheckBox
                                                                                {
                                                                                    Caption = @"Play intro",
                                                                                    HintText = @"Play the beatmap before the selected section.",
                                                                                    Current = playIntro,
                                                                                },
                                                                                Empty(),
                                                                                playGapsCheckBox = new FormCheckBox
                                                                                {
                                                                                    Caption = @"Play gaps",
                                                                                    HintText = @"Play the beatmap normally between looped parts.",
                                                                                    Current = playGapsToggle,
                                                                                },
                                                                            },
                                                                            new Drawable[] { Empty(), Empty(), Empty() },
                                                                            new Drawable[]
                                                                            {
                                                                                new FormCheckBox
                                                                                {
                                                                                    Caption = @"Play outro",
                                                                                    HintText = @"Plays the rest of the map after the last part",
                                                                                    Current = continueAfterLoop,
                                                                                },
                                                                                Empty(),
                                                                                new EndSkipTextBox
                                                                                {
                                                                                    PlaceholderText = @"Skip last N objects of each loop",
                                                                                    SelectAllOnFocus = true,
                                                                                    Current = endSkip,
                                                                                },
                                                                            },
                                                                        },
                                                                    },
                                                                },
                                                            },
                                                        },
                                                    },
                                                },
                                                new Container
                                                {
                                                    RelativeSizeAxes = Axes.X,
                                                    Height = 56,
                                                    Masking = true,
                                                    CornerRadius = 6,
                                                    Children = new Drawable[]
                                                    {
                                                        new Box
                                                        {
                                                            RelativeSizeAxes = Axes.Both,
                                                            Colour = colourProvider.Background6,
                                                        },
                                                        new GridContainer
                                                        {
                                                            RelativeSizeAxes = Axes.Both,
                                                            Padding = new MarginPadding { Horizontal = section_gap, Vertical = 5 },
                                                            ColumnDimensions = new[]
                                                            {
                                                                new Dimension(GridSizeMode.Absolute, 112),
                                                                new Dimension(GridSizeMode.Absolute, section_gap),
                                                                new Dimension(),
                                                                new Dimension(GridSizeMode.Absolute, section_gap),
                                                                new Dimension(GridSizeMode.AutoSize),
                                                            },
                                                            Content = new[]
                                                            {
                                                                new Drawable[]
                                                                {
                                                                    new FillFlowContainer
                                                                    {
                                                                        Anchor = Anchor.CentreLeft,
                                                                        Origin = Anchor.CentreLeft,
                                                                        // The clock's fixed-height box has more empty space above the digits than below the pill; nudge so the visible block centres on the timeline.
                                                                        Y = -3,
                                                                        RelativeSizeAxes = Axes.X,
                                                                        AutoSizeAxes = Axes.Y,
                                                                        Direction = FillDirection.Vertical,
                                                                        Spacing = new Vector2(0, 2),
                                                                        Children = new Drawable[]
                                                                        {
                                                                            clockControl = new ClockDisplayControl
                                                                            {
                                                                                GetInitialEditText = () => getCurrentMapTimeMs().ToEditorFormattedString(),
                                                                                OnTimeCommitted = onClockTimeCommitted,
                                                                            },
                                                                            new Container
                                                                            {
                                                                                RelativeSizeAxes = Axes.X,
                                                                                AutoSizeAxes = Axes.Y,
                                                                                Children = new Drawable[]
                                                                                {
                                                                                    percentText = new OsuSpriteText
                                                                                    {
                                                                                        Anchor = Anchor.CentreLeft,
                                                                                        Origin = Anchor.CentreLeft,
                                                                                        // The smaller semibold digits sit slightly left of the light clock digits; nudge so the first digits line up.
                                                                                        X = 1.5f,
                                                                                        Font = OsuFont.Torus.With(size: 12, fixedWidth: true, weight: FontWeight.SemiBold),
                                                                                        Spacing = new Vector2(-0.5f, 0),
                                                                                        Colour = colours.Purple1,
                                                                                        Text = @"0%",
                                                                                    },
                                                                                    starRatingDisplay = new StarRatingDisplay(new StarDifficulty(-1, 0), StarRatingDisplaySize.Small, animated: true)
                                                                                    {
                                                                                        Anchor = Anchor.CentreLeft,
                                                                                        Origin = Anchor.CentreLeft,
                                                                                        X = star_rating_pill_x,
                                                                                        Alpha = 0,
                                                                                    },
                                                                                },
                                                                            },
                                                                        },
                                                                    },
                                                                    Empty(),
                                                                    timeline = new PracticeSummaryTimeline
                                                                    {
                                                                        RelativeSizeAxes = Axes.Both,
                                                                        OnRangeChanged = onTimelineRangeDragging,
                                                                        OnRangeCommitted = onTimelineRangeCommitted,
                                                                        OnKiaiSelected = onTimelineKiaiSelected,
                                                                        OnPartCreated = onTimelinePartCreated,
                                                                        OnPartActivated = onTimelinePartActivated,
                                                                        OnPartRemoved = onTimelinePartRemoved,
                                                                        OnPartBlendSeamChanged = onTimelinePartBlendSeamChanged,
                                                                        OnSeekRequested = onTimelineSeekRequested,
                                                                        OnScrubStarted = onTimelineScrubStarted,
                                                                        OnScrubbed = onTimelineScrubbed,
                                                                        OnScrubEnded = onTimelineScrubEnded,
                                                                    },
                                                                    Empty(),
                                                                    new FillFlowContainer
                                                                    {
                                                                        Anchor = Anchor.Centre,
                                                                        Origin = Anchor.Centre,
                                                                        AutoSizeAxes = Axes.Both,
                                                                        Direction = FillDirection.Horizontal,
                                                                        Spacing = new Vector2(4, 0),
                                                                        Children = new Drawable[]
                                                                        {
                                                                            playPauseButton = new IconButton
                                                                            {
                                                                                Anchor = Anchor.Centre,
                                                                                Origin = Anchor.Centre,
                                                                                Icon = play_icon,
                                                                                Scale = new Vector2(1.1f),
                                                                                IconScale = new Vector2(1.2f),
                                                                                TooltipText = @"Play / pause section preview (Space)",
                                                                                Action = togglePreviewPlayback,
                                                                            },
                                                                            repeatButton = new IconButton
                                                                            {
                                                                                Anchor = Anchor.Centre,
                                                                                Origin = Anchor.Centre,
                                                                                Icon = FontAwesome.Solid.Retweet,
                                                                                Scale = new Vector2(0.95f),
                                                                                IconScale = new Vector2(1.05f),
                                                                                TooltipText = @"Loop preview",
                                                                                Action = () => previewRepeat.Value = !previewRepeat.Value,
                                                                            },
                                                                        },
                                                                    },
                                                                },
                                                            },
                                                        },
                                                    },
                                                },
                                                new GridContainer
                                                {
                                                    RelativeSizeAxes = Axes.X,
                                                    AutoSizeAxes = Axes.Y,
                                                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                                    ColumnDimensions = new[]
                                                    {
                                                        new Dimension(),
                                                        new Dimension(GridSizeMode.Absolute, section_gap),
                                                        new Dimension(GridSizeMode.AutoSize),
                                                    },
                                                    Content = new[]
                                                    {
                                                        new Drawable[]
                                                        {
                                                            new FillFlowContainer
                                                            {
                                                                Anchor = Anchor.CentreLeft,
                                                                Origin = Anchor.CentreLeft,
                                                                RelativeSizeAxes = Axes.X,
                                                                AutoSizeAxes = Axes.Y,
                                                                Direction = FillDirection.Vertical,
                                                                Spacing = new Vector2(0, 3),
                                                                // Line the footer text up with the clock above it (the clock sits inside the timeline box's horizontal padding).
                                                                Padding = new MarginPadding { Left = section_gap },
                                                                Children = new Drawable[]
                                                                {
                                                                    footerSummaryRow = new FooterSummaryRow(colourProvider),
                                                                    warningText = new OsuTextFlowContainer(s => s.Font = OsuFont.Style.Caption1)
                                                                    {
                                                                        RelativeSizeAxes = Axes.X,
                                                                        AutoSizeAxes = Axes.Y,
                                                                        Colour = colours.YellowLight,
                                                                        Alpha = 0,
                                                                        BypassAutoSizeAxes = Axes.Y,
                                                                    },
                                                                },
                                                            },
                                                            Empty(),
                                                            new FillFlowContainer
                                                            {
                                                                Anchor = Anchor.CentreRight,
                                                                Origin = Anchor.CentreRight,
                                                                AutoSizeAxes = Axes.Both,
                                                                Direction = FillDirection.Horizontal,
                                                                Spacing = new Vector2(section_gap, 0),
                                                                Children = new Drawable[]
                                                                {
                                                                    saveAsBeatmapButton = new SaveAsBeatmapButton
                                                                    {
                                                                        Width = 152,
                                                                        Height = 38,
                                                                        Text = @"Save as beatmap",
                                                                        BackgroundColour = colourProvider.Background3,
                                                                        DefaultName = getDefaultDifficultyName,
                                                                        Confirmed = saveAsBeatmap,
                                                                    },
                                                                    startButton = new RoundedButton
                                                                    {
                                                                        Width = 152,
                                                                        Height = 38,
                                                                        Text = @"Start practice",
                                                                        Action = commitAndStart,
                                                                    },
                                                                },
                                                            },
                                                        },
                                                    },
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                        },
                },
                },
            };

            startTimeBox.TabbableContentContainer = formColumn;
            endTimeBox.TabbableContentContainer = formColumn;
            loopCountBox.TabbableContentContainer = formColumn;
            targetLengthBox.TabbableContentContainer = formColumn;

            startTimeBox.OnCommit += (_, _) => parseStartBox();
            endTimeBox.OnCommit += (_, _) => parseEndBox();
            loopCountBox.OnCommit += (_, _) => parseLoopBox();
            targetLengthBox.OnCommit += (_, _) => parseTargetLengthBox();

            kiaiDropdown.Current.BindValueChanged(onKiaiDropdownChanged);
            playIntro.BindValueChanged(_ =>
            {
                if (!updatingInputs)
                    refreshSummary(rebuildPreview: false);
            });
            playGapsToggle.BindValueChanged(e =>
            {
                if (!updatingInputs)
                    playGaps.Value = e.NewValue;
            });
            playGaps.BindValueChanged(e =>
            {
                syncToggleValue(playGapsToggle, e.NewValue);
                onPlayGapsChanged(e);
            });
            continueAfterLoop.BindValueChanged(_ =>
            {
                if (!updatingInputs)
                    refreshSummary(rebuildPreview: false);
            });
            endSkip.BindValueChanged(onEndSkipChanged);
            fadeInDropdown.Current.BindValueChanged(onFadeInChanged);
            previewRepeat.BindValueChanged(onPreviewRepeatChanged, true);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            selectedMods.BindValueChanged(onSelectedModsChanged, true);

            if (workingBeatmap != null && sourceBeatmap != null && State.Value == Visibility.Visible)
                applyLoadedBeatmap();
        }

        public void ShowForBeatmap(WorkingBeatmap? working, ModPractice? modTemplate, ModPractice? initialSettings = null)
        {
            if (working == null || modTemplate == null)
                return;

            IBeatmap? beatmap = working.Beatmap;
            if (beatmap == null || beatmap.HitObjects.Count == 0 || working.BeatmapInfo?.Ruleset == null)
                return;

            workingBeatmap = working;
            sourceBeatmap = beatmap;
            practiceModTemplate = modTemplate;
            pendingInitialSettings = initialSettings;

            Show();

            if (IsLoaded)
                applyLoadedBeatmap();
        }

        private void applyLoadedBeatmap()
        {
            if (workingBeatmap == null || sourceBeatmap == null || sourceBeatmap.HitObjects.Count == 0)
                return;

            cancelPreviewBuild();
            cancelOriginalPreviewBuild();
            cancelPreviewTrackBuild();
            cancelOriginalPreviewTrackBuild();
            cancelPracticeStarRating();
            starRatingResults.Clear();
            difficultyResults.Clear();
            modSignatureIds.Clear();
            previewBuildCache.Clear();
            modChangeDebounce?.Cancel();
            modChangeDebounce = null;
            modsDirtyWhileHidden = false;
            pendingStrainRecalc = false;
            clockControl.CancelEdit();
            hasStarRatingInputKey = false;
            practiceStarRatingReady = false;
            cachedFullMapStarDifficulty = null;
            cachedFullMapStarDifficultyModRevision = -1;
            starRatingDisplay.FadeOut();
            overlayOpened = true;
            previewStartedInPopup = false;
            isScrubbing = false;
            isPreviewingGap = false;
            activeGapEndMs = 0;
            currentPreviewUsesOriginalSlot = false;
            dragStartSnapshot = null;
            undoHistory.Clear();
            redoHistory.Clear();
            parts.Clear();
            activePartIndex = 0;
            timeline.CancelDrag();
            stopPreviewPlayback();
            clearPreview();
            captureInitialMusicState();

            rebindModSettingChangeTracker(selectedMods?.Value);
            lastObservedMods = snapshotNonPracticeModRefs(selectedMods?.Value);
            starRatingModRevision = getModSignatureId(selectedMods?.Value, affectsStarRating);
            previewModRevision = getModSignatureId(selectedMods?.Value, affectsPreviewBeatmap);
            cachedRuleset = workingBeatmap.BeatmapInfo?.Ruleset?.CreateInstance();
            cachedActiveRate = getActiveRate();
            applyPreviewTrackAdjustments();

            hitObjectStartTimes.Clear();
            hitObjectEndTimes.Clear();

            int objCount = sourceBeatmap.HitObjects.Count;
            var spans = new (double Start, double End)[objCount];
            double maxObjDuration = 0;
            bool hasNonFinite = false;
            bool spansSorted = true;
            double prevStart = double.NegativeInfinity;
            double lastObjEnd = 0;

            for (int i = 0; i < objCount; i++)
            {
                var obj = sourceBeatmap.HitObjects[i];
                double start = obj.StartTime;
                double end = ModPractice.GetObjectEndTimeBeforeDefaults(obj, sourceBeatmap);

                spans[i] = (start, end);

                if (double.IsFinite(start) && double.IsFinite(end))
                {
                    if (start < prevStart)
                        spansSorted = false;
                    prevStart = start;

                    double dur = end - start;
                    if (dur > maxObjDuration)
                        maxObjDuration = dur;
                }
                else
                {
                    hasNonFinite = true;
                }

                if (double.IsFinite(start))
                    hitObjectStartTimes.Add(start);
                if (double.IsFinite(end))
                    hitObjectEndTimes.Add(end);

                if (double.IsFinite(end) && end > lastObjEnd)
                    lastObjEnd = end;
            }

            if (!spansSorted && !hasNonFinite)
                Array.Sort(spans, static (a, b) => a.Start.CompareTo(b.Start));

            cachedObjectSpans = spans;
            cachedMaxObjectDuration = maxObjDuration;
            cachedHasNonFiniteObject = hasNonFinite;

            deduplicateSorted(hitObjectStartTimes);
            deduplicateSorted(hitObjectEndTimes);

            lastBoxStartMs = int.MinValue;
            lastBoxEndMs = int.MinValue;
            lastBoxLoopCount = int.MinValue;
            lastBoxTargetSec = int.MinValue;
            lastDragBoxUpdateTime = double.NegativeInfinity;
            lastWarningState = int.MinValue;
            lastWarningClipped = int.MinValue;
            hasFooterSummaryState = false;

            double trackLen = workingBeatmap.TrackLoaded && workingBeatmap.Track != null
                ? workingBeatmap.Track.Length
                : workingBeatmap.BeatmapInfo?.Length ?? 0;
            if (!double.IsFinite(trackLen) || trackLen < 0)
                trackLen = 0;

            mapLengthMs = Math.Max(MIN_SECTION_MS, lastObjEnd);
            trackLengthMs = Math.Max(mapLengthMs, trackLen);

            double firstObj = hitObjectStartTimes.Count > 0 ? hitObjectStartTimes[0] : 0;
            if (!double.IsFinite(firstObj) || firstObj < 0)
                firstObj = 0;

            entireMapStartMs = Math.Clamp(firstObj, 0, Math.Max(0, mapLengthMs - MIN_SECTION_MS));
            entireMapEndMs = Math.Clamp(lastObjEnd, Math.Min(mapLengthMs, entireMapStartMs + MIN_SECTION_MS), mapLengthMs);

            detectTimelineMetadata(sourceBeatmap);
            populateKiaiDropdown();

            var initial = pendingInitialSettings;
            pendingInitialSettings = null;

            parts.Clear();
            activePartIndex = 0;

            if (initial != null)
            {
                updatingInputs = true;
                playIntro.Value = initial.PlayIntro.Value;
                playGaps.Value = initial.PlayGaps.Value;
                continueAfterLoop.Value = initial.ContinueAfterLoop.Value;
                updatingInputs = false;

                var initParts = initial.GetParts();

                for (int i = 0; i < initParts.Count && parts.Count < ModPractice.MAX_PARTS; i++)
                {
                    var p = initParts[i];
                    if (!double.IsFinite(p.StartTime) || !double.IsFinite(p.EndTime) || p.EndTime <= p.StartTime + ModPractice.BOUNDARY_EPSILON_MS)
                        continue;

                    double clampedStart = Math.Clamp(p.StartTime, 0, Math.Max(0, mapLengthMs - MIN_SECTION_MS));
                    double clampedEnd = Math.Clamp(p.EndTime, Math.Min(mapLengthMs, clampedStart + MIN_SECTION_MS), mapLengthMs);
                    if (parts.Count > 0 && clampedStart < parts[^1].EndTime)
                        continue;

                    parts.Add(p with { StartTime = clampedStart, EndTime = clampedEnd, LoopCount = Math.Clamp(p.LoopCount, 1, ModPractice.MAX_LOOP_COUNT), FadeIn = ModPractice.NormalizeFadeStyle(p.FadeIn) });
                }
            }
            else if (workingBeatmap.BeatmapInfo?.MD5Hash is string beatmapMd5
                     && TryLoadAutosaveSetup(PatchsuSettings.Current, beatmapMd5, mapLengthMs,
                         out var restoredParts, out int restoredActiveIndex, out bool restoredIntro, out bool restoredGaps, out bool restoredOutro))
            {
                updatingInputs = true;
                playIntro.Value = restoredIntro;
                playGaps.Value = restoredGaps;
                continueAfterLoop.Value = restoredOutro;
                updatingInputs = false;

                parts.AddRange(restoredParts);
                activePartIndex = restoredActiveIndex;
            }

            if (parts.Count == 0)
                parts.Add(new ModPractice.PracticePart(entireMapStartMs, entireMapEndMs, 1));

            clampAllPartsToWavCap();
            updatePreviewState();

            previewPlayfield.SetBackground(workingBeatmap);

            int previewPoint = workingBeatmap.BeatmapInfo?.Metadata?.PreviewTime ?? -1;
            timeline.LoadBeatmap(mapLengthMs, timingPoints, kiaiRanges, bookmarks, sourceBeatmap.Breaks, previewPoint);

            resetPreviewToStart();

            // When opening on the full unlooped beatmap (the default), CalculateSkillStrains computes both the timeline
            // strain graph and the DifficultyAttributes for the star rating pill in one pass (avoiding a 2nd conversion & calc).
            var initialSection = analyzePartsFast(parts, playIntro.Value, playGaps.Value, continueAfterLoop.Value);
            bool singlePassSr = isFullUnloopedMapSection(initialSection);

            if (singlePassSr)
            {
                hasStarRatingInputKey = true;
                lastSrStartMs = parts[0].StartTime;
                lastSrEndMs = parts[0].EndTime;
                lastSrLoopCount = parts[0].LoopCount;
                lastSrExtraParts = string.Empty;
                lastSrPlayIntro = playIntro.Value;
                lastSrPlayGaps = true;
                lastSrContinueAfterLoop = continueAfterLoop.Value;
                lastSrModRevision = starRatingModRevision;
                practiceStarRatingReady = false;

                refreshSummary(rebuildPreview: true, updateStarRating: false);
                startDifficultyCalculation(clearExisting: true, applyResultToStarRating: true);
            }
            else
            {
                refreshSummary(rebuildPreview: true, immediateStarRating: true, updateStarRating: true);
                startDifficultyCalculation(clearExisting: true, applyResultToStarRating: false);
            }
        }

        protected override void PopIn()
        {
            this.FadeIn(enter_duration, Easing.OutQuint);
            cardContainer.ScaleTo(0.9f).Then().ScaleTo(1f, enter_duration, Easing.OutQuint);

            if (modsDirtyWhileHidden && sourceBeatmap != null)
            {
                modsDirtyWhileHidden = false;
                rebindModSettingChangeTracker(selectedMods?.Value);
                onModsOrSettingsChanged();
            }
        }

        protected override void PopOut()
        {
            base.PopOut();

            saveAsBeatmapButton.ClosePopover();

            bool wasOpened = overlayOpened;
            overlayOpened = false;

            modChangeDebounce?.Cancel();
            modChangeDebounce = null;
            pendingStrainRecalc = false;
            cancelDifficultyCalculation();
            cancelPracticeStarRating();
            cancelPreviewBuild();
            cancelOriginalPreviewBuild();
            cancelPreviewTrackBuild();
            cancelOriginalPreviewTrackBuild();
            clockControl.CancelEdit();
            isScrubbing = false;
            isKeyScrubbing = false;
            isPreviewingGap = false;
            activeGapEndMs = 0;
            currentPreviewUsesOriginalSlot = false;
            dragStartSnapshot = null;
            undoHistory.Clear();
            redoHistory.Clear();
            timeline.CancelDrag();
            stopPreviewPlayback();

            if (wasOpened && previewStartedInPopup)
                resumeSongSelectMusicAtPlayhead();
            else
            {
                // Never played here: leave the song select music exactly as it was.
                musicStateCaptured = false;
                musicTouched = false;
            }

            previewStartedInPopup = false;

            if (wasOpened && parts.Count > 0 && workingBeatmap?.BeatmapInfo?.MD5Hash is string closeMd5 && !string.IsNullOrEmpty(closeMd5))
                SaveAutosaveSetup(PatchsuSettings.Current, closeMd5, parts, activePartIndex, playIntro.Value, playGaps.Value, continueAfterLoop.Value);

            // Free all per-beatmap state on close so SoloSongSelect's persistent overlay instance holds no beatmap memory.
            parts.Clear();
            activePartIndex = 0;
            hasCurrentPreviewSection = false;
            clearPreview();
            starRatingResults.Clear();
            difficultyResults.Clear();
            previewPlayfield.SetBackground(null);
            timeline.ClearBeatmap();

            modSettingChangeTracker?.Dispose();
            modSettingChangeTracker = null;
            lastObservedMods = null;
            workingBeatmap = null;
            sourceBeatmap = null;
            cachedRuleset = null;
            practiceModTemplate = null;
            pendingInitialSettings = null;
            cachedObjectSpans = null;
            cachedMaxObjectDuration = 0;
            cachedHasNonFiniteObject = false;
            hitObjectStartTimes.Clear();
            hitObjectStartTimes.TrimExcess();
            hitObjectEndTimes.Clear();
            hitObjectEndTimes.TrimExcess();
            kiaiRanges.Clear();
            kiaiOptions.Clear();
            bookmarks.Clear();
            timingPoints.Clear();
            hasStarRatingInputKey = false;
            cachedFullMapStarDifficulty = null;
            cachedFullMapStarDifficultyModRevision = -1;
            difficultyGraphReady = false;
            practiceStarRatingReady = false;

            this.FadeOut(exit_duration, Easing.OutQuint);
            cardContainer.ScaleTo(0.9f, exit_duration);

            GetContainingFocusManager()?.TriggerFocusContention(this);
        }

        protected override void Dispose(bool isDisposing)
        {
            modChangeDebounce?.Cancel();
            modChangeDebounce = null;
            modSettingChangeTracker?.Dispose();
            modSettingChangeTracker = null;
            cancelDifficultyCalculation(dispose: true);
            cancelPracticeStarRating();
            cancelPreviewBuild();
            cancelOriginalPreviewBuild();
            cancelPreviewTrackBuild();
            cancelOriginalPreviewTrackBuild();
            disposePreviewTrack();
            disposeOriginalPreviewTrack();
            isScrubbing = false;

            if (musicTouched)
                restoreMusicState();

            base.Dispose(isDisposing);
        }

        protected override bool OnMouseDown(MouseDownEvent e) => true;

        protected override bool OnClick(ClickEvent e)
        {
            if (State.Value == Visibility.Visible
                && !cardContainer.ReceivePositionalInputAt(e.ScreenSpaceMouseDownPosition)
                && !cardContainer.ReceivePositionalInputAt(e.ScreenSpaceMousePosition))
            {
                Hide();
                return true;
            }

            return base.OnClick(e);
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Key == Key.Escape)
            {
                if (saveAsBeatmapButton.IsPopoverOpen)
                {
                    saveAsBeatmapButton.ClosePopover();
                    return true;
                }

                Hide();
                return true;
            }

            if (e.Key == Key.Space && !e.Repeat && GetContainingInputManager()?.FocusedDrawable is not TextBox)
            {
                togglePreviewPlayback();
                return true;
            }

            if (e.Key is Key.Left or Key.Right && !e.AltPressed && GetContainingInputManager()?.FocusedDrawable is not TextBox)
            {
                int direction = e.Key == Key.Right ? 1 : -1;

                if (e.Repeat)
                    isKeyScrubbing = true;

                if (e.ControlPressed)
                    nudgePlayheadByHitObject(direction);
                else if (e.ShiftPressed)
                    nudgePlayheadByDifficultyBar(direction);
                else
                    nudgePlayheadByBeat(direction);

                return true;
            }

            if (e.ControlPressed && !e.AltPressed && GetContainingInputManager()?.FocusedDrawable is not TextBox)
            {
                if (e.Key == Key.Z)
                {
                    if (e.ShiftPressed)
                        redoSelection();
                    else
                        undoSelection();

                    return true;
                }

                if (e.Key == Key.Y && !e.ShiftPressed)
                {
                    redoSelection();
                    return true;
                }
            }

            return base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyUpEvent e)
        {
            if (isKeyScrubbing && e.Key is Key.Left or Key.Right)
            {
                isKeyScrubbing = false;
                syncPlayfieldToCurrentTime(isSeek: true);
            }

            base.OnKeyUp(e);
        }

        protected override void Update()
        {
            base.Update();

            if (State.Value != Visibility.Visible || sourceBeatmap == null)
                return;

            if (previewPlaying && !isScrubbing)
            {
                double elapsed = Clock.ElapsedFrameTime;
                if (!double.IsFinite(elapsed) || elapsed < 0)
                    elapsed = 0;

                double rate = double.IsFinite(cachedActiveRate) && cachedActiveRate > 0.05 ? cachedActiveRate : 1.0;

                if (previewRepeat.Value)
                {
                    double len = Math.Max(MIN_SECTION_MS, endTimeMs - startTimeMs);
                    int loops = Math.Max(1, previewLoopCount);
                    double extraDuration = (loops - 1) * len;
                    double outroStart = endTimeMs + extraDuration;
                    double transformedEnd = mapLengthMs + extraDuration;
                    bool wasInOutro = loops <= 1 || previewTimeMs >= outroStart;
                    previewTimeMs += elapsed * rate;

                    if (!double.IsFinite(previewTimeMs) || previewTimeMs < 0)
                        previewTimeMs = 0;

                    if (wasInOutro)
                    {
                        if (previewTimeMs >= transformedEnd)
                        {
                            previewTimeMs = transformedEnd;
                            stopPreviewPlayback();
                            updateClockAndPlayheadDisplay();
                            return;
                        }
                    }
                    else
                    {
                        // Forward-only looping across all unrolled preview copies so no backward seek or rewind jitter
                        // occurs for ~10 minutes; only wrap back to loop 0 once past the final loop's seam.
                        double wrapOffset = Math.Min(len * 0.5, 500.0);
                        double wrapPoint = endTimeMs + (loops - 2) * len + wrapOffset;

                        if (previewTimeMs >= wrapPoint)
                        {
                            previewTimeMs -= extraDuration;
                            seekPreviewAudio(previewTimeMs);
                        }
                    }
                }
                else if (isPreviewingGap)
                {
                    previewTimeMs += elapsed * rate;

                    if (!double.IsFinite(previewTimeMs) || previewTimeMs < 0)
                        previewTimeMs = 0;

                    if (previewTimeMs >= activeGapEndMs)
                    {
                        double overshoot = Math.Max(0, previewTimeMs - activeGapEndMs);
                        double handoverRunStart = MapToPreviewTime(activeGapEndMs);
                        double transformedEnd = getPreviewTransformedEndMs();

                        isPreviewingGap = false;
                        activeGapEndMs = 0;
                        previewTimeMs = Math.Clamp(handoverRunStart + overshoot, 0, transformedEnd);

                        originalPreviewTrack?.Stop();
                        activateDesiredPreviewSlot(isSeek: true);

                        if (previewTimeMs >= transformedEnd)
                        {
                            previewTimeMs = transformedEnd;
                            stopPreviewPlayback();
                            updateClockAndPlayheadDisplay();
                            return;
                        }

                        startOrSeekActiveAudioTrack();
                        updateClockAndPlayheadDisplay();
                        return;
                    }
                }
                else
                {
                    double transformedEnd = getPreviewTransformedEndMs();
                    previewTimeMs += elapsed * rate;

                    if (!double.IsFinite(previewTimeMs) || previewTimeMs < 0)
                        previewTimeMs = 0;

                    if (previewTimeMs >= transformedEnd)
                    {
                        previewTimeMs = transformedEnd;
                        stopPreviewPlayback();
                        updateClockAndPlayheadDisplay();
                        return;
                    }
                }

                // Keep real BASS preview track locked if audio/update clocks drift, suppressing re-seeks while an async seek settles.
                Track? activeTrack = getActivePreviewTrack();
                ITrackStore? activeTrackStore = getActivePreviewTrackStore();
                double lastSeekTime = isUsingOriginalPreviewSlot() ? lastOriginalAudioSeekClockTime : lastAudioSeekClockTime;

                if (activeTrack != null && activeTrackStore != null && activeTrack.IsRunning
                    && Time.Current - lastSeekTime >= seek_suppress_ms
                    && Math.Abs(activeTrack.CurrentTime - previewTimeMs) > 120)
                {
                    seekActivePreviewAudio(previewTimeMs);
                }

                syncPlayfieldToCurrentTime(isSeek: false);
            }

            updateClockAndPlayheadDisplay();
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            float dropdownHeaderHeight = kiaiDropdown.MainDrawHeight;
            if (dropdownHeaderHeight > 1 && Math.Abs(kiaiDropdownSlot.Height - dropdownHeaderHeight) > 0.25f)
                kiaiDropdownSlot.Height = dropdownHeaderHeight;

            float fadeDropdownHeaderHeight = fadeInDropdown.MainDrawHeight;
            if (fadeDropdownHeaderHeight > 1 && Math.Abs(fadeInDropdownSlot.Height - fadeDropdownHeaderHeight) > 0.25f)
                fadeInDropdownSlot.Height = fadeDropdownHeaderHeight;

            float formHeight = formColumn.DrawHeight;

            if (formHeight > 1 && Math.Abs(formHeight - lastSyncedFormHeight) > 0.25f)
            {
                lastSyncedFormHeight = formHeight;
                float previewWidth = MathF.Min(MathF.Round(formHeight * preview_aspect_ratio), max_preview_width);
                previewPlayfield.Size = new Vector2(previewWidth, formHeight);
                formColumnWrapper.Padding = new MarginPadding { Left = previewWidth + section_gap };
            }
        }

        private void updateClockAndPlayheadDisplay(bool forceClockUpdate = false)
        {
            double mapTime = getCurrentMapTimeMs();
            int msDisplayed = Math.Max(0, (int)Math.Floor(mapTime + 1e-6));

            if (msDisplayed != lastClockMs
                && (forceClockUpdate || (!previewPlaying && !isScrubbing) || Time.Current - lastClockTextUpdateTime >= clock_update_interval_ms))
            {
                lastClockMs = msDisplayed;
                lastClockTextUpdateTime = Time.Current;
                clockControl.Text = formatClockMs(msDisplayed);
            }

            int pct = mapLengthMs > 0 ? (int)Math.Clamp(mapTime / mapLengthMs * 100.0, 0, 100) : 0;

            if (pct != lastClockPercent)
            {
                lastClockPercent = pct;
                percentText.Text = percent_strings[pct];
            }

            if (double.IsNaN(lastPlayheadMs) || Math.Abs(mapTime - lastPlayheadMs) > 0.05)
            {
                lastPlayheadMs = mapTime;
                timeline.SetPlayhead(mapTime, follow: previewPlaying && !isScrubbing);
            }
        }

        private static string formatClockMs(int totalMs)
        {
            if (totalMs < 0)
                return ((double)totalMs).ToEditorFormattedString();

            int minutes = totalMs / 60_000;
            if (minutes >= 100)
                return ((double)totalMs).ToEditorFormattedString();

            int rem = totalMs - minutes * 60_000;
            int seconds = rem / 1_000;
            int millis = rem - seconds * 1_000;

            return string.Create(9, (minutes, seconds, millis), static (span, s) =>
            {
                span[0] = (char)('0' + s.minutes / 10);
                span[1] = (char)('0' + s.minutes % 10);
                span[2] = ':';
                span[3] = (char)('0' + s.seconds / 10);
                span[4] = (char)('0' + s.seconds % 10);
                span[5] = ':';
                span[6] = (char)('0' + s.millis / 100);
                span[7] = (char)('0' + (s.millis / 10) % 10);
                span[8] = (char)('0' + s.millis % 10);
            });
        }

        private void populateKiaiDropdown()
        {
            updatingInputs = true;

            kiaiOptions.Clear();
            kiaiOptions.Add(entire_map_option);

            for (int i = 0; i < kiaiRanges.Count; i++)
            {
                var (kStart, kEnd) = kiaiRanges[i];
                kiaiOptions.Add(new KiaiOption(i, $@"Kiai {i + 1} · {ModPractice.FormatTimestamp(kStart)}–{ModPractice.FormatTimestamp(kEnd)}"));
            }

            kiaiOptions.Add(custom_kiai_option);

            kiaiDropdown.Items = kiaiOptions.ToArray();
            kiaiDropdown.Current.Value = entire_map_option;
            kiaiDropdown.HintText = @"Jump to the entire map or a kiai section, or adjust the range manually for Custom.";

            updatingInputs = false;
        }

        private void syncKiaiDropdownSelection()
        {
            if (kiaiOptions.Count == 0)
                return;

            KiaiOption target = custom_kiai_option;

            if (Math.Abs(startTimeMs - entireMapStartMs) <= 0.5 && Math.Abs(endTimeMs - entireMapEndMs) <= 0.5)
            {
                target = entire_map_option;
            }
            else
            {
                for (int i = 0; i < kiaiRanges.Count; i++)
                {
                    if (Math.Abs(startTimeMs - kiaiRanges[i].Start) <= 0.5 && Math.Abs(endTimeMs - kiaiRanges[i].End) <= 0.5)
                    {
                        target = kiaiOptions[i + 1];
                        break;
                    }
                }
            }

            if (!kiaiDropdown.Current.Value.Equals(target))
                kiaiDropdown.Current.Value = target;
        }

        private void onKiaiDropdownChanged(ValueChangedEvent<KiaiOption> e)
        {
            if (updatingInputs || sourceBeatmap == null)
                return;

            int idx = e.NewValue.Index;
            if (idx == entire_map_option_index)
                onTimelineKiaiSelected(entireMapStartMs, entireMapEndMs);
            else if (idx >= 0 && idx < kiaiRanges.Count)
                onTimelineKiaiSelected(kiaiRanges[idx].Start, kiaiRanges[idx].End);
        }

        private void getActiveBounds(out double minBound, out double maxBound)
        {
            minBound = activePartIndex > 0 && activePartIndex < parts.Count ? parts[activePartIndex - 1].EndTime : 0;
            maxBound = activePartIndex >= 0 && activePartIndex < parts.Count - 1 ? parts[activePartIndex + 1].StartTime : mapLengthMs;
        }

        private bool overlapsOtherPart(int ignoreIndex, double s, double e)
        {
            for (int i = 0; i < parts.Count; i++)
            {
                if (i == ignoreIndex)
                    continue;

                if (s < parts[i].EndTime && parts[i].StartTime < e)
                    return true;
            }

            return false;
        }

        private void setActivePartRange(double newStart, double newEnd)
        {
            if (parts.Count == 0)
                return;

            parts[activePartIndex] = parts[activePartIndex] with { StartTime = newStart, EndTime = newEnd };
        }

        private void setActivePartRangeAndSort(double newStart, double newEnd)
        {
            if (parts.Count == 0)
                return;

            var updated = parts[activePartIndex] with { StartTime = newStart, EndTime = newEnd };
            parts.RemoveAt(activePartIndex);

            int insertIdx = 0;
            while (insertIdx < parts.Count && parts[insertIdx].StartTime <= updated.StartTime)
                insertIdx++;

            parts.Insert(insertIdx, updated);
            activePartIndex = insertIdx;
        }

        private void setActivePartLoopCount(int loops)
        {
            if (parts.Count == 0)
                return;

            parts[activePartIndex] = parts[activePartIndex] with { LoopCount = loops };
        }

        private void applyActiveDragRange(double newStart, double newEnd, PracticeSummaryTimeline.RangeChangeKind kind)
        {
            if (parts.Count == 0)
                return;

            if (kind == PracticeSummaryTimeline.RangeChangeKind.NewSelection && parts.Count > 1)
            {
                double freeStart = Math.Clamp(newStart, 0, Math.Max(0, mapLengthMs - MIN_SECTION_MS));
                double freeEnd = Math.Clamp(newEnd, Math.Min(mapLengthMs, freeStart + MIN_SECTION_MS), mapLengthMs);

                if (!overlapsOtherPart(activePartIndex, freeStart, freeEnd))
                {
                    setActivePartRangeAndSort(freeStart, freeEnd);
                    return;
                }
            }

            getActiveBounds(out double minBound, out double maxBound);
            double available = Math.Max(0, maxBound - minBound);
            double effectiveMin = Math.Min(MIN_SECTION_MS, available);
            double s = Math.Clamp(newStart, minBound, Math.Max(minBound, maxBound - effectiveMin));
            double e = Math.Clamp(newEnd, Math.Min(maxBound, s + effectiveMin), maxBound);
            setActivePartRange(s, e);
        }

        private void nudgeStartTime(int direction)
        {
            if (sourceBeatmap == null || hitObjectStartTimes.Count == 0 || parts.Count == 0)
                return;

            getActiveBounds(out double minBound, out double maxBound);
            double current = getNudgeOrigin(startTimeBox, startTimeMs);
            double maxAllowed = Math.Max(minBound, maxBound - MIN_SECTION_MS);
            if (!tryFindAdjacentTime(hitObjectStartTimes, current, direction, minBound, maxAllowed, out double target))
                return;

            if (Math.Abs(target - startTimeMs) <= 0.5)
                return;

            setStartTime(target);
        }

        private void nudgeEndTime(int direction)
        {
            if (sourceBeatmap == null || hitObjectEndTimes.Count == 0 || parts.Count == 0)
                return;

            getActiveBounds(out double minBound, out double maxBound);
            double current = getNudgeOrigin(endTimeBox, endTimeMs);
            double minAllowed = Math.Min(maxBound, minBound + MIN_SECTION_MS);
            if (!tryFindAdjacentTime(hitObjectEndTimes, current, direction, minAllowed, maxBound, out double target))
                return;

            if (Math.Abs(target - endTimeMs) <= 0.5)
                return;

            setEndTime(target);
        }

        /// <summary>
        /// The box shows whole milliseconds, so parsing it back would land just below a fractional slider end and the nudge would find
        /// the current object again. Use the exact value unless the user typed a different one.
        /// </summary>
        private static double getNudgeOrigin(SectionTimeFormTextBox box, double exactMs)
        {
            string text = box.Current.Value;

            if (text == exactMs.ToEditorFormattedString() || !TryParseTimeMs(text, out double typed))
                return exactMs;

            return typed;
        }

        private static bool tryFindAdjacentTime(List<double> sortedTimes, double currentMs, int direction, double minAllowed, double maxAllowed, out double result)
        {
            const double eps = 0.5;
            result = currentMs;

            if (sortedTimes.Count == 0)
                return false;

            if (direction > 0)
            {
                double threshold = currentMs + eps;
                int lo = 0;
                int hi = sortedTimes.Count;

                while (lo < hi)
                {
                    int mid = lo + ((hi - lo) >> 1);
                    if (sortedTimes[mid] <= threshold)
                        lo = mid + 1;
                    else
                        hi = mid;
                }

                if (lo < sortedTimes.Count)
                {
                    double t = sortedTimes[lo];
                    if (t > maxAllowed + eps)
                        return false;

                    result = Math.Clamp(t, minAllowed, maxAllowed);
                    return true;
                }
            }
            else if (direction < 0)
            {
                double threshold = currentMs - eps;
                int lo = 0;
                int hi = sortedTimes.Count;

                while (lo < hi)
                {
                    int mid = lo + ((hi - lo) >> 1);
                    if (sortedTimes[mid] < threshold)
                        lo = mid + 1;
                    else
                        hi = mid;
                }

                int idx = lo - 1;

                if (idx >= 0)
                {
                    double t = sortedTimes[idx];
                    if (t < minAllowed - eps)
                        return false;

                    result = Math.Clamp(t, minAllowed, maxAllowed);
                    return true;
                }
            }

            return false;
        }

        private void onTimelineRangeDragging(double newStart, double newEnd, PracticeSummaryTimeline.RangeChangeKind kind)
        {
            if (sourceBeatmap == null || parts.Count == 0 || !double.IsFinite(newStart) || !double.IsFinite(newEnd))
                return;

            dragStartSnapshot ??= capturePartsSnapshot();

            double oldMapTime = getCurrentMapTimeMs();

            applyActiveDragRange(newStart, newEnd, kind);
            updatePreviewState();

            setPlayheadToMapTime(oldMapTime, atSeam: false, syncPlayfield: false, isSeek: false);
            updateClockAndPlayheadDisplay(forceClockUpdate: false);
            refreshSummary(rebuildPreview: false, updateStarRating: false, isDraggingRange: true);
        }

        private void onTimelineRangeCommitted(double newStart, double newEnd, PracticeSummaryTimeline.RangeChangeKind kind)
        {
            if (sourceBeatmap == null || parts.Count == 0 || !double.IsFinite(newStart) || !double.IsFinite(newEnd))
                return;

            var undoSnapshot = dragStartSnapshot ?? capturePartsSnapshot();
            dragStartSnapshot = null;

            double oldMapTime = getCurrentMapTimeMs();

            applyActiveDragRange(newStart, newEnd, kind);
            recordPartsUndo(undoSnapshot);
            updatePreviewState();

            setPlayheadToMapTime(oldMapTime, atSeam: false, syncPlayfield: false, isSeek: true);
            updateClockAndPlayheadDisplay(forceClockUpdate: true);
            refreshSummary(rebuildPreview: true);
        }

        private void onTimelinePartCreated(double newStart, double newEnd)
        {
            if (sourceBeatmap == null || parts.Count >= ModPractice.MAX_PARTS || !double.IsFinite(newStart) || !double.IsFinite(newEnd))
                return;

            double s = Math.Clamp(Math.Min(newStart, newEnd), 0, mapLengthMs);
            double e = Math.Clamp(Math.Max(newStart, newEnd), 0, mapLengthMs);

            if (e - s < MIN_SECTION_MS)
                return;

            var candidate = new ModPractice.PracticePart(s, e, 1);

            for (int i = 0; i < parts.Count; i++)
            {
                if (ModPractice.PartsOverlap(parts[i], candidate))
                    return;
            }

            var undoSnapshot = capturePartsSnapshot();

            int insertIdx = 0;
            while (insertIdx < parts.Count && parts[insertIdx].StartTime <= candidate.StartTime)
                insertIdx++;

            parts.Insert(insertIdx, candidate);
            activePartIndex = insertIdx;

            recordPartsUndo(undoSnapshot);
            updatePreviewState();
            movePlayheadToEdge(startTimeMs, atSeam: false, syncPlayfield: false);
            refreshSummary(rebuildPreview: true);
        }

        private void onTimelinePartActivated(int index, double targetMapTimeMs)
        {
            if (sourceBeatmap == null || index < 0 || index >= parts.Count || index == activePartIndex)
                return;

            double targetTime = double.IsFinite(targetMapTimeMs)
                ? Math.Clamp(targetMapTimeMs, 0, mapLengthMs)
                : getCurrentMapTimeMs();

            activePartIndex = index;
            updatePreviewState();
            setPlayheadToMapTime(targetTime, atSeam: false, syncPlayfield: true, isSeek: true, seekAudioIfPlaying: !previewRepeat.Value);
            updateClockAndPlayheadDisplay(forceClockUpdate: true);

            refreshSummary(rebuildPreview: previewRepeat.Value);
        }

        private void onTimelinePartRemoved(int removeIndex)
        {
            if (sourceBeatmap == null || parts.Count <= 1 || removeIndex < 0 || removeIndex >= parts.Count)
                return;

            var undoSnapshot = capturePartsSnapshot();
            double currentMapTime = getCurrentMapTimeMs();
            bool removingActive = removeIndex == activePartIndex;

            int newActiveIndex;

            if (!removingActive)
            {
                newActiveIndex = removeIndex < activePartIndex ? activePartIndex - 1 : activePartIndex;
            }
            else if (removeIndex == 0)
            {
                newActiveIndex = 0;
            }
            else if (removeIndex == parts.Count - 1)
            {
                newActiveIndex = parts.Count - 2;
            }
            else
            {
                var removed = parts[removeIndex];
                double leftDist = removed.StartTime - parts[removeIndex - 1].EndTime;
                double rightDist = parts[removeIndex + 1].StartTime - removed.EndTime;
                newActiveIndex = leftDist <= rightDist ? removeIndex - 1 : removeIndex;
            }

            parts.RemoveAt(removeIndex);
            activePartIndex = Math.Clamp(newActiveIndex, 0, parts.Count - 1);

            recordPartsUndo(undoSnapshot);
            updatePreviewState();
            setPlayheadToMapTime(currentMapTime, atSeam: false, syncPlayfield: false, isSeek: true);
            updateClockAndPlayheadDisplay(forceClockUpdate: true);
            bool needsRebuild = previewRepeat.Value ? removingActive : !playGaps.Value;
            refreshSummary(rebuildPreview: needsRebuild);
        }

        private void onTimelinePartBlendSeamChanged(int partIndex, bool enabled)
        {
            if (sourceBeatmap == null || partIndex < 0 || partIndex >= parts.Count)
                return;

            if (parts[partIndex].BlendSeam == enabled)
                return;

            var undoSnapshot = capturePartsSnapshot();
            parts[partIndex] = parts[partIndex] with { BlendSeam = enabled };
            recordPartsUndo(undoSnapshot);

            updatePreviewState();
            bool needsRebuild = previewRepeat.Value
                ? partIndex == activePartIndex
                : !playGaps.Value && parts.Count >= 2;
            refreshSummary(rebuildPreview: needsRebuild);
        }

        private void onTimelineKiaiSelected(double kStart, double kEnd)
        {
            if (sourceBeatmap == null || parts.Count == 0 || !double.IsFinite(kStart) || !double.IsFinite(kEnd))
                return;

            var undoSnapshot = capturePartsSnapshot();

            double clampedStart = Math.Clamp(kStart, 0, Math.Max(0, mapLengthMs - MIN_SECTION_MS));
            double clampedEnd = Math.Clamp(kEnd, Math.Min(mapLengthMs, clampedStart + MIN_SECTION_MS), mapLengthMs);

            if (!overlapsOtherPart(activePartIndex, clampedStart, clampedEnd))
            {
                setActivePartRangeAndSort(clampedStart, clampedEnd);
            }
            else
            {
                getActiveBounds(out double minBound, out double maxBound);
                double available = Math.Max(0, maxBound - minBound);
                double effectiveMin = Math.Min(MIN_SECTION_MS, available);
                double s = Math.Clamp(kStart, minBound, Math.Max(minBound, maxBound - effectiveMin));
                double e = Math.Clamp(kEnd, Math.Min(maxBound, s + effectiveMin), maxBound);
                setActivePartRange(s, e);
            }

            recordPartsUndo(undoSnapshot);
            updatePreviewState();

            movePlayheadToEdge(startTimeMs, atSeam: false, syncPlayfield: false);
            refreshSummary(rebuildPreview: true);
        }

        private void onClockTimeCommitted(string raw)
        {
            if (sourceBeatmap == null)
                return;

            if (TryParseTimeMs(raw, out double parsedMs))
                onTimelineSeekRequested(parsedMs);
        }

        internal void SeekToMapTime(double mapTimeMs) => onTimelineSeekRequested(mapTimeMs);

        private void onTimelineSeekRequested(double targetMs)
        {
            if (sourceBeatmap == null || !double.IsFinite(targetMs))
                return;

            setPlayheadToMapTime(targetMs, atSeam: false, syncPlayfield: true, isSeek: true, seekAudioIfPlaying: true);
            updateClockAndPlayheadDisplay(forceClockUpdate: true);
        }

        private void onTimelineScrubStarted()
        {
            if (sourceBeatmap == null)
                return;

            isScrubbing = true;
            previewTrack?.Stop();
            originalPreviewTrack?.Stop();
            syncPlayfieldToCurrentTime(isSeek: false);
        }

        private void onTimelineScrubbed(double targetMs)
        {
            if (sourceBeatmap == null || !double.IsFinite(targetMs))
                return;

            setPlayheadToMapTime(targetMs, atSeam: false, syncPlayfield: true, isSeek: false);
            updateClockAndPlayheadDisplay(forceClockUpdate: true);
        }

        private void onTimelineScrubEnded(double targetMs)
        {
            isScrubbing = false;

            if (sourceBeatmap == null)
                return;

            double clamped = double.IsFinite(targetMs)
                ? Math.Clamp(targetMs, 0, mapLengthMs)
                : getCurrentMapTimeMs();

            setPlayheadToMapTime(clamped, atSeam: false, syncPlayfield: true, isSeek: true, seekAudioIfPlaying: true);
            updateClockAndPlayheadDisplay(forceClockUpdate: true);
        }

        private void parseStartBox()
        {
            if (updatingInputs || sourceBeatmap == null)
                return;

            lastBoxStartMs = int.MinValue;

            if (TryParseTimeMs(startTimeBox.Current.Value, out double parsed))
                setStartTime(parsed);
            else
                refreshSummary(rebuildPreview: false);
        }

        private void parseEndBox()
        {
            if (updatingInputs || sourceBeatmap == null)
                return;

            lastBoxEndMs = int.MinValue;

            if (TryParseTimeMs(endTimeBox.Current.Value, out double parsed))
                setEndTime(parsed);
            else
                refreshSummary(rebuildPreview: false);
        }

        internal static (double Start, double End) AdjustRangeForStartChange(
            double oldStart,
            double oldEnd,
            double targetStart,
            double mapLengthMs,
            double minSectionMs = MIN_SECTION_MS)
            => AdjustRangeForStartChangeWithinBounds(oldStart, oldEnd, targetStart, 0, mapLengthMs, minSectionMs);

        internal static (double Start, double End) AdjustRangeForStartChangeWithinBounds(
            double oldStart,
            double oldEnd,
            double targetStart,
            double minBound,
            double maxBound,
            double minSectionMs = MIN_SECTION_MS)
        {
            double available = Math.Max(0, maxBound - minBound);
            double effectiveMin = Math.Min(minSectionMs, available);
            double maxStart = Math.Max(minBound, maxBound - effectiveMin);

            if (targetStart >= oldEnd)
            {
                double length = Math.Max(effectiveMin, oldEnd - oldStart);
                double newStart = Math.Clamp(targetStart, minBound, maxStart);
                double newEnd = Math.Clamp(newStart + length, Math.Min(maxBound, newStart + effectiveMin), maxBound);
                return (newStart, newEnd);
            }

            double clampedStart = Math.Clamp(targetStart, minBound, Math.Max(minBound, oldEnd - effectiveMin));
            return (clampedStart, oldEnd);
        }

        internal static (double Start, double End) AdjustRangeForEndChange(
            double oldStart,
            double oldEnd,
            double targetEnd,
            double mapLengthMs,
            double minSectionMs = MIN_SECTION_MS)
            => AdjustRangeForEndChangeWithinBounds(oldStart, oldEnd, targetEnd, 0, mapLengthMs, minSectionMs);

        internal static (double Start, double End) AdjustRangeForEndChangeWithinBounds(
            double oldStart,
            double oldEnd,
            double targetEnd,
            double minBound,
            double maxBound,
            double minSectionMs = MIN_SECTION_MS)
        {
            double available = Math.Max(0, maxBound - minBound);
            double effectiveMin = Math.Min(minSectionMs, available);
            double minEnd = Math.Min(maxBound, minBound + effectiveMin);

            if (targetEnd <= oldStart)
            {
                double length = Math.Max(effectiveMin, oldEnd - oldStart);
                double newEnd = Math.Clamp(targetEnd, minEnd, maxBound);
                double newStart = Math.Clamp(newEnd - length, minBound, Math.Max(minBound, newEnd - effectiveMin));
                return (newStart, newEnd);
            }

            double clampedEnd = Math.Clamp(targetEnd, Math.Min(maxBound, oldStart + effectiveMin), maxBound);
            return (oldStart, clampedEnd);
        }

        private void setStartTime(double ms)
        {
            if (sourceBeatmap == null || parts.Count == 0 || !double.IsFinite(ms))
                return;

            var undoSnapshot = capturePartsSnapshot();
            getActiveBounds(out double minBound, out double maxBound);
            double oldStart = startTimeMs;
            double oldEnd = endTimeMs;
            double oldMapTime = getCurrentMapTimeMs();
            var (newStart, newEnd) = AdjustRangeForStartChangeWithinBounds(oldStart, oldEnd, ms, minBound, maxBound);
            bool changed = Math.Abs(newStart - oldStart) > 0.5 || Math.Abs(newEnd - oldEnd) > 0.5;
            setActivePartRange(newStart, newEnd);

            if (changed)
            {
                recordPartsUndo(undoSnapshot);
                updatePreviewState();
                setPlayheadToMapTime(oldMapTime, atSeam: false, syncPlayfield: false, isSeek: true);
                updateClockAndPlayheadDisplay(forceClockUpdate: true);
            }

            refreshSummary(rebuildPreview: changed);
        }

        private void setEndTime(double ms)
        {
            if (sourceBeatmap == null || parts.Count == 0 || !double.IsFinite(ms))
                return;

            var undoSnapshot = capturePartsSnapshot();
            getActiveBounds(out double minBound, out double maxBound);
            double oldStart = startTimeMs;
            double oldEnd = endTimeMs;
            double oldMapTime = getCurrentMapTimeMs();
            var (newStart, newEnd) = AdjustRangeForEndChangeWithinBounds(oldStart, oldEnd, ms, minBound, maxBound);
            bool changed = Math.Abs(newStart - oldStart) > 0.5 || Math.Abs(newEnd - oldEnd) > 0.5;
            setActivePartRange(newStart, newEnd);

            if (changed)
            {
                recordPartsUndo(undoSnapshot);
                updatePreviewState();
                setPlayheadToMapTime(oldMapTime, atSeam: false, syncPlayfield: false, isSeek: true);
                updateClockAndPlayheadDisplay(forceClockUpdate: true);
            }

            refreshSummary(rebuildPreview: changed);
        }

        internal static double SnapToNearestTime(IReadOnlyList<double> sortedTimes, double targetMs)
        {
            if (sortedTimes.Count == 0 || !double.IsFinite(targetMs))
                return targetMs;

            int lo = 0;
            int hi = sortedTimes.Count;

            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (sortedTimes[mid] < targetMs)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            if (lo == 0)
                return sortedTimes[0];

            if (lo >= sortedTimes.Count)
                return sortedTimes[^1];

            double prev = sortedTimes[lo - 1];
            double next = sortedTimes[lo];
            return Math.Abs(targetMs - prev) <= Math.Abs(next - targetMs) ? prev : next;
        }

        internal void BringStartToPlayhead() => bringStartToPlayhead();
        internal void BringEndToPlayhead() => bringEndToPlayhead();

        private void bringStartToPlayhead()
        {
            if (sourceBeatmap == null)
                return;

            double playhead = getCurrentMapTimeMs();
            setStartTime(SnapToNearestTime(hitObjectStartTimes, playhead));
        }

        private void bringEndToPlayhead()
        {
            if (sourceBeatmap == null)
                return;

            double playhead = getCurrentMapTimeMs();
            setEndTime(SnapToNearestTime(hitObjectEndTimes, playhead));
        }

        private PartsSnapshot capturePartsSnapshot() => new PartsSnapshot(parts.ToArray(), activePartIndex, playGaps.Value);

        private static bool snapshotsEqual(in PartsSnapshot a, IReadOnlyList<ModPractice.PracticePart> bParts, int bActive, bool bPlayGaps)
        {
            if (a.ActiveIndex != bActive || a.PlayGaps != bPlayGaps || a.Parts.Length != bParts.Count)
                return false;

            for (int i = 0; i < bParts.Count; i++)
            {
                if (Math.Abs(a.Parts[i].StartTime - bParts[i].StartTime) > 0.5
                    || Math.Abs(a.Parts[i].EndTime - bParts[i].EndTime) > 0.5
                    || a.Parts[i].LoopCount != bParts[i].LoopCount
                    || a.Parts[i].FadeIn != bParts[i].FadeIn
                    || a.Parts[i].EndSkip != bParts[i].EndSkip
                    || a.Parts[i].BlendSeam != bParts[i].BlendSeam)
                    return false;
            }

            return true;
        }

        private void recordPartsUndo(PartsSnapshot previous)
        {
            if (snapshotsEqual(previous, parts, activePartIndex, playGaps.Value))
                return;

            undoHistory.Add(previous);
            if (undoHistory.Count > max_selection_history)
                undoHistory.RemoveAt(0);

            redoHistory.Clear();
        }

        internal bool UndoSelection() => undoSelection();
        internal bool RedoSelection() => redoSelection();

        private bool undoSelection()
        {
            if (sourceBeatmap == null || undoHistory.Count == 0)
                return false;

            dragStartSnapshot = null;
            var target = undoHistory[^1];
            undoHistory.RemoveAt(undoHistory.Count - 1);

            redoHistory.Add(capturePartsSnapshot());
            if (redoHistory.Count > max_selection_history)
                redoHistory.RemoveAt(0);

            applyHistorySnapshot(target);
            return true;
        }

        private bool redoSelection()
        {
            if (sourceBeatmap == null || redoHistory.Count == 0)
                return false;

            dragStartSnapshot = null;
            var target = redoHistory[^1];
            redoHistory.RemoveAt(redoHistory.Count - 1);

            undoHistory.Add(capturePartsSnapshot());
            if (undoHistory.Count > max_selection_history)
                undoHistory.RemoveAt(0);

            applyHistorySnapshot(target);
            return true;
        }

        private void applyHistorySnapshot(PartsSnapshot target)
        {
            int oldCount = parts.Count;
            int oldActive = activePartIndex;
            bool oldPlayGaps = playGaps.Value;
            double currentMapTime = getCurrentMapTimeMs();

            bool anyPartRangeChanged = target.Parts.Length != oldCount || target.ActiveIndex != oldActive;

            bool anyPartFadeChanged = false;

            if (!anyPartRangeChanged)
            {
                for (int i = 0; i < oldCount; i++)
                {
                    if (Math.Abs(parts[i].StartTime - target.Parts[i].StartTime) > 0.5
                        || Math.Abs(parts[i].EndTime - target.Parts[i].EndTime) > 0.5)
                    {
                        anyPartRangeChanged = true;
                        break;
                    }

                    if (parts[i].FadeIn != target.Parts[i].FadeIn || parts[i].EndSkip != target.Parts[i].EndSkip || parts[i].BlendSeam != target.Parts[i].BlendSeam)
                        anyPartFadeChanged = true;
                }
            }

            parts.Clear();

            for (int i = 0; i < target.Parts.Length && parts.Count < ModPractice.MAX_PARTS; i++)
            {
                var p = target.Parts[i];
                double s = Math.Clamp(p.StartTime, 0, Math.Max(0, mapLengthMs - MIN_SECTION_MS));
                double e = Math.Clamp(p.EndTime, Math.Min(mapLengthMs, s + MIN_SECTION_MS), mapLengthMs);
                parts.Add(p with { StartTime = s, EndTime = e, LoopCount = Math.Clamp(p.LoopCount, 1, ModPractice.MAX_LOOP_COUNT), FadeIn = ModPractice.NormalizeFadeStyle(p.FadeIn) });
            }

            if (parts.Count == 0)
                parts.Add(new ModPractice.PracticePart(entireMapStartMs, entireMapEndMs, 1));

            activePartIndex = Math.Clamp(target.ActiveIndex, 0, parts.Count - 1);

            updatingInputs = true;
            playGaps.Value = target.PlayGaps;
            updatingInputs = false;

            clampAllPartsToWavCap();
            updatePreviewState();

            setPlayheadToMapTime(currentMapTime, atSeam: false, syncPlayfield: false, isSeek: true);
            updateClockAndPlayheadDisplay(forceClockUpdate: true);
            bool playGapsChanged = oldPlayGaps != playGaps.Value;
            bool needsRebuild = previewRepeat.Value
                ? anyPartRangeChanged || anyPartFadeChanged
                : playGapsChanged || ((anyPartRangeChanged || anyPartFadeChanged) && (!oldPlayGaps || !playGaps.Value));
            refreshSummary(rebuildPreview: needsRebuild);
        }

        private void onPlayGapsChanged(ValueChangedEvent<bool> e)
        {
            if (updatingInputs || sourceBeatmap == null)
                return;

            double currentMapTime = getCurrentMapTimeMs();
            var undoSnapshot = new PartsSnapshot(parts.ToArray(), activePartIndex, e.OldValue);
            recordPartsUndo(undoSnapshot);

            bool affectsPreview = !previewRepeat.Value && parts.Count >= 2;

            if (affectsPreview)
            {
                updatePreviewState();
                setPlayheadToMapTime(currentMapTime, atSeam: false, syncPlayfield: false, isSeek: true);
                updateClockAndPlayheadDisplay(forceClockUpdate: true);
            }

            refreshSummary(rebuildPreview: affectsPreview);
        }

        private void onEndSkipChanged(ValueChangedEvent<string> e)
        {
            // Invalid text counts as off; only rebuild when the parsed skip actually changes.
            if (updatingInputs || sourceBeatmap == null || parts.Count == 0)
                return;

            ModPractice.TryParseEndSkip(e.NewValue, out int newCount);

            // Anything above the part's object count is trimmed to it (the whole part is skipped).
            if (newCount > 0)
            {
                var counts = analyzePartsFast(parts, playIntro.Value, playGaps.Value, continueAfterLoop.Value).PartObjectCounts;
                if (activePartIndex < counts.Count)
                    newCount = Math.Min(newCount, counts[activePartIndex]);
            }

            if (parts[activePartIndex].EndSkip == newCount)
            {
                // Still show the trimmed value when the typed one was larger.
                if (newCount > 0 && e.NewValue != newCount.ToString(CultureInfo.InvariantCulture))
                    Schedule(() => endSkip.Value = newCount.ToString(CultureInfo.InvariantCulture));
                return;
            }

            var undoSnapshot = capturePartsSnapshot();
            parts[activePartIndex] = parts[activePartIndex] with { EndSkip = newCount };
            recordPartsUndo(undoSnapshot);

            previewBuildCache.Clear();
            refreshSummary(rebuildPreview: true);
        }

        private void onFadeInChanged(ValueChangedEvent<ModPractice.PracticeFadeStyle> e)
        {
            if (updatingInputs || sourceBeatmap == null || parts.Count == 0)
                return;

            var normalized = ModPractice.NormalizeFadeStyle(e.NewValue);
            if (parts[activePartIndex].FadeIn == normalized)
                return;

            var undoSnapshot = capturePartsSnapshot();
            parts[activePartIndex] = parts[activePartIndex] with { FadeIn = normalized };
            recordPartsUndo(undoSnapshot);

            updatePreviewState();
            refreshSummary(rebuildPreview: !currentPreviewUsesOriginalSlot, updateStarRating: false);
        }

        private void onPreviewRepeatChanged(ValueChangedEvent<bool> e)
        {
            repeatButton.IconColour = e.NewValue ? colourProvider.Highlight1 : colourProvider.Content2.Opacity(0.45f);

            if (sourceBeatmap == null || State.Value != Visibility.Visible)
                return;

            double mapTime = getCurrentMapTimeMs();
            updatePreviewState();
            setPlayheadToMapTime(mapTime, atSeam: false, syncPlayfield: false, isSeek: true);
            updateClockAndPlayheadDisplay(forceClockUpdate: true);
            rebuildPreviewRuleset();
        }

        private void parseLoopBox()
        {
            if (updatingInputs || sourceBeatmap == null)
                return;

            lastBoxLoopCount = int.MinValue;

            if (int.TryParse(loopCountBox.Current.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                setLoopCount(parsed);
            else
                refreshSummary(rebuildPreview: false);
        }

        private void parseTargetLengthBox()
        {
            if (updatingInputs || sourceBeatmap == null)
                return;

            lastBoxTargetSec = int.MinValue;

            if (TryParseTimeMs(targetLengthBox.Current.Value, out double targetMs, allowHours: true, bareNumberIsSeconds: true) && targetMs > 0)
                setTargetDurationMs(targetMs);
            else
                refreshSummary(rebuildPreview: false);
        }

        private void setLoopCount(int count)
        {
            if (parts.Count == 0)
                return;

            var undoSnapshot = capturePartsSnapshot();
            int cap = getLoopCap();
            setActivePartLoopCount(Math.Clamp(count, 1, cap));
            recordPartsUndo(undoSnapshot);
            refreshSummary(rebuildPreview: false);
        }

        private void setTargetDurationMs(double targetPlayableMs)
        {
            if (parts.Count == 0)
                return;

            var undoSnapshot = capturePartsSnapshot();
            var cachedPcm = PracticeAudioCache.TryGetCached(workingBeatmap);
            int byteRate = cachedPcm != null ? Math.Max(cachedPcm.ByteRate, ModPractice.DEFAULT_WAV_CAP_BYTE_RATE) : ModPractice.DEFAULT_WAV_CAP_BYTE_RATE;

            if (parts.Count == 1)
            {
                int count = Math.Min(getLoopCap(), ModPractice.ComputeLoopCountForTargetDuration(
                    mapLengthMs, startTimeMs, endTimeMs, playIntro.Value, continueAfterLoop.Value, targetPlayableMs, cachedActiveRate, byteRate));
                setActivePartLoopCount(count);
            }
            else
            {
                int[] counts = ModPractice.ComputeLoopCountsForTargetDuration(
                    mapLengthMs, parts, playIntro.Value, playGaps.Value, continueAfterLoop.Value, targetPlayableMs, cachedActiveRate, byteRate);

                for (int i = 0; i < parts.Count && i < counts.Length; i++)
                    parts[i] = parts[i] with { LoopCount = counts[i] };

                clampAllPartsToWavCap();
            }

            recordPartsUndo(undoSnapshot);
            refreshSummary(rebuildPreview: false);
        }

        private void refreshSummary(bool rebuildPreview, bool immediateStarRating = false, bool updateStarRating = true, bool isDraggingRange = false)
        {
            if (sourceBeatmap == null || parts.Count == 0)
                return;

            updatePreviewState();
            int cap = getLoopCap();
            setActivePartLoopCount(Math.Clamp(loopCount, 1, cap));

            var section = analyzePartsFast(parts, playIntro.Value, playGaps.Value, continueAfterLoop.Value);
            double rate = cachedActiveRate;
            double baseDurationMs = ModPractice.ComputePlayableDurationMs(mapLengthMs, parts, playIntro.Value, playGaps.Value, continueAfterLoop.Value, 1.0);
            double effectiveDurationMs = ModPractice.ComputePlayableDurationMs(mapLengthMs, parts, playIntro.Value, playGaps.Value, continueAfterLoop.Value, rate);

            int startBoxMs = Math.Max(0, (int)Math.Floor(startTimeMs + 1e-6));
            int endBoxMs = Math.Max(0, (int)Math.Floor(endTimeMs + 1e-6));
            int targetBoxSec = double.IsFinite(effectiveDurationMs) && effectiveDurationMs >= 0 ? (int)(effectiveDurationMs / 1000.0) : 0;

            bool updateTimeBoxes = !isDraggingRange || Time.Current - lastDragBoxUpdateTime >= clock_update_interval_ms;

            updatingInputs = true;

            if (updateTimeBoxes)
            {
                bool boxUpdated = false;

                if (startBoxMs != lastBoxStartMs)
                {
                    lastBoxStartMs = startBoxMs;
                    startTimeBox.Current.Value = formatClockMs(startBoxMs);
                    boxUpdated = true;
                }

                if (endBoxMs != lastBoxEndMs)
                {
                    lastBoxEndMs = endBoxMs;
                    endTimeBox.Current.Value = formatClockMs(endBoxMs);
                    boxUpdated = true;
                }

                if (boxUpdated && isDraggingRange)
                    lastDragBoxUpdateTime = Time.Current;
            }

            if (loopCount != lastBoxLoopCount)
            {
                lastBoxLoopCount = loopCount;
                loopCountBox.Current.Value = loopCount.ToString(CultureInfo.InvariantCulture);
            }

            if (targetBoxSec != lastBoxTargetSec)
            {
                lastBoxTargetSec = targetBoxSec;
                targetLengthBox.Current.Value = ModPractice.FormatTimestamp(effectiveDurationMs);
            }

            fadeInDropdown.Current.Value = activeFadeIn;
            if (!ModPractice.TryParseEndSkip(endSkip.Value, out int shownSkip) || shownSkip != activeEndSkip)
                endSkip.Value = activeEndSkip > 0 ? activeEndSkip.ToString(CultureInfo.InvariantCulture) : string.Empty;
            syncKiaiDropdownSelection();
            updatingInputs = false;

            updateCheckBoxStates();
            timeline.SetParts(parts, activePartIndex, playIntro.Value, continueAfterLoop.Value, playGaps.Value);

            updateFooterSummary(baseDurationMs, effectiveDurationMs, rate);

            int warningState = section.LoopObjectCount <= 0 ? 1 : section.ClippedObjectCount > 0 ? 2 : 0;

            bool clippedObjectsChanged = false;

            // Only re-list the clipped objects when the count or a part edge moved, and only rebuild the text when that list changed.
            bool partEdgesChanged = warningState == 2 && updateWarningPartEdges();

            if (warningState == 2 && (partEdgesChanged || warningState != lastWarningState || section.ClippedObjectCount != lastWarningClipped))
            {
                lastWarningClipped = section.ClippedObjectCount;
                collectClippedObjects(parts, clippedWarningScratch);

                if (!sameClippedObjects(clippedWarningScratch, clippedWarningObjects))
                {
                    (clippedWarningObjects, clippedWarningScratch) = (clippedWarningScratch, clippedWarningObjects);
                    clippedObjectsChanged = true;
                }
            }

            if (warningState != lastWarningState || clippedObjectsChanged)
            {
                lastWarningState = warningState;

                if (warningState == 1)
                {
                    warningText.Text = @"Selected section contains no complete hit objects.";
                    warningText.Alpha = 1;
                    warningText.BypassAutoSizeAxes = Axes.None;
                    startButton.Enabled.Value = false;
                }
                else if (warningState == 2)
                {
                    warningText.Text = clippedWarningObjects.Count > 0
                        ? ModPractice.BuildClippedObjectWarning(clippedWarningObjects, parts.Count)
                        : $@"{section.ClippedObjectCount} slider/spinner(s) cross the section boundary and will be skipped.";
                    warningText.Alpha = 1;
                    warningText.BypassAutoSizeAxes = Axes.None;
                    startButton.Enabled.Value = true;
                }
                else
                {
                    warningText.Alpha = 0;
                    warningText.BypassAutoSizeAxes = Axes.Y;
                    startButton.Enabled.Value = true;
                }
            }

            if (updateStarRating)
                schedulePracticeStarRating(section, immediate: immediateStarRating);

            if (rebuildPreview)
                rebuildPreviewRuleset();
        }

        /// <summary>
        /// Stores the current part edges and returns whether any of them moved since the last call.
        /// </summary>
        private bool updateWarningPartEdges()
        {
            bool changed = lastWarningPartEdges.Count != parts.Count * 2;

            if (changed)
            {
                lastWarningPartEdges.Clear();
                for (int i = 0; i < parts.Count * 2; i++)
                    lastWarningPartEdges.Add(0);
            }

            for (int i = 0; i < parts.Count; i++)
            {
                double start = parts[i].StartTime;
                double end = parts[i].EndTime;

                if (lastWarningPartEdges[2 * i] != start || lastWarningPartEdges[2 * i + 1] != end)
                {
                    lastWarningPartEdges[2 * i] = start;
                    lastWarningPartEdges[2 * i + 1] = end;
                    changed = true;
                }
            }

            return changed;
        }

        private static bool sameClippedObjects(List<ModPractice.ClippedObject> a, List<ModPractice.ClippedObject> b)
        {
            if (a.Count != b.Count)
                return false;

            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] != b[i])
                    return false;
            }

            return true;
        }

        private void syncToggleValue(BindableBool toggle, bool value)
        {
            if (toggle.Value == value)
                return;

            bool prevUpdating = updatingInputs;
            updatingInputs = true;
            bool wasDisabled = toggle.Disabled;
            if (wasDisabled)
                toggle.Disabled = false;
            toggle.Value = value;
            if (wasDisabled)
                toggle.Disabled = true;
            updatingInputs = prevUpdating;
        }

        private void updateCheckBoxStates()
        {
            playGapsToggle.Disabled = parts.Count < 2;
        }

        private void updateFooterSummary(double baseDurationMs, double effectiveDurationMs, double rate)
        {
            int count = parts.Count;
            if (count == 0)
                return;

            double introMs = parts[0].StartTime;
            double lastEnd = parts[^1].EndTime;
            double outroMs = Math.Max(0, mapLengthMs - lastEnd);
            bool showIntro = playIntro.Value && introMs >= 1000;
            bool showOutro = continueAfterLoop.Value && outroMs >= 1000;
            bool showRate = Math.Abs(rate - 1.0) > 0.005;
            bool includeGaps = count > 1 && playGaps.Value;

            int introSec = showIntro ? (int)(introMs / 1000.0) : -1;
            int outroSec = showOutro ? (int)(outroMs / 1000.0) : -1;
            int baseSec = double.IsFinite(baseDurationMs) && baseDurationMs >= 0 ? (int)(baseDurationMs / 1000.0) : 0;
            int effSec = showRate && double.IsFinite(effectiveDurationMs) && effectiveDurationMs >= 0 ? (int)(effectiveDurationMs / 1000.0) : -1;
            int rateHundredths = showRate ? (int)Math.Round(rate * 100.0) : 100;

            bool formulaChanged = !hasFooterSummaryState
                                  || count != lastFooterPartCount
                                  || includeGaps != lastFooterPlayGaps
                                  || showIntro != lastFooterShowIntro
                                  || introSec != lastFooterIntroSec
                                  || showOutro != lastFooterShowOutro
                                  || outroSec != lastFooterOutroSec;

            if (!formulaChanged)
            {
                for (int i = 0; i < count; i++)
                {
                    double len = parts[i].Length;
                    int pSec = double.IsFinite(len) && len >= 0 ? (int)(len / 1000.0) : 0;
                    int pLoops = parts[i].LoopCount;

                    if (pSec != lastFooterPartSecs[i] || pLoops != lastFooterPartLoops[i])
                    {
                        formulaChanged = true;
                        break;
                    }

                    if (includeGaps && i < count - 1)
                    {
                        double gapMs = Math.Max(0, parts[i + 1].StartTime - parts[i].EndTime);
                        int gSec = gapMs >= 1000 ? (int)(gapMs / 1000.0) : -1;

                        if (gSec != lastFooterGapSecs[i])
                        {
                            formulaChanged = true;
                            break;
                        }
                    }
                }
            }

            bool totalChanged = !hasFooterSummaryState || baseSec != lastFooterBaseSec;
            bool rateChanged = !hasFooterSummaryState || showRate != lastFooterShowRate || effSec != lastFooterEffSec || rateHundredths != lastFooterRateHundredths;

            if (!formulaChanged && !totalChanged && !rateChanged)
                return;

            if (formulaChanged)
            {
                summaryFormulaBuilder.Clear();

                if (count == 1)
                {
                    if (showIntro)
                    {
                        summaryFormulaBuilder.Append(ModPractice.FormatTimestamp(introMs));
                        summaryFormulaBuilder.Append(@" intro + ");
                    }

                    double len = parts[0].Length;
                    int loops = parts[0].LoopCount;

                    if (loops == 1)
                    {
                        summaryFormulaBuilder.Append(ModPractice.FormatTimestamp(len));
                    }
                    else
                    {
                        summaryFormulaBuilder.Append('(');
                        summaryFormulaBuilder.Append(ModPractice.FormatTimestamp(len));
                        summaryFormulaBuilder.Append(@" × ");
                        summaryFormulaBuilder.Append(loops.ToString(CultureInfo.InvariantCulture));
                        summaryFormulaBuilder.Append(')');
                    }

                    if (showOutro)
                    {
                        summaryFormulaBuilder.Append(@" + ");
                        summaryFormulaBuilder.Append(ModPractice.FormatTimestamp(outroMs));
                        summaryFormulaBuilder.Append(@" outro");
                    }
                }
                else
                {
                    if (showIntro)
                        summaryFormulaBuilder.Append(ModPractice.FormatTimestamp(introMs));

                    for (int i = 0; i < count; i++)
                    {
                        if (summaryFormulaBuilder.Length > 0)
                            summaryFormulaBuilder.Append(@" + ");

                        summaryFormulaBuilder.Append('(');
                        summaryFormulaBuilder.Append(ModPractice.FormatTimestamp(parts[i].Length));
                        summaryFormulaBuilder.Append(@" × ");
                        summaryFormulaBuilder.Append(parts[i].LoopCount.ToString(CultureInfo.InvariantCulture));
                        summaryFormulaBuilder.Append(')');

                        if (includeGaps && i < count - 1)
                        {
                            double gapMs = Math.Max(0, parts[i + 1].StartTime - parts[i].EndTime);

                            if (gapMs >= 1000)
                            {
                                summaryFormulaBuilder.Append(@" + ");
                                summaryFormulaBuilder.Append(ModPractice.FormatTimestamp(gapMs));
                            }
                        }
                    }

                    if (showOutro)
                    {
                        if (summaryFormulaBuilder.Length > 0)
                            summaryFormulaBuilder.Append(@" + ");

                        summaryFormulaBuilder.Append(ModPractice.FormatTimestamp(outroMs));
                    }
                }

                lastFooterFormulaStr = summaryFormulaBuilder.ToString();
                footerSummaryRow.FormulaText.Text = lastFooterFormulaStr;
            }

            if (totalChanged)
            {
                lastFooterTotalStr = ModPractice.FormatTimestamp(baseDurationMs);
                footerSummaryRow.TotalText.Text = lastFooterTotalStr;
            }

            if (rateChanged)
            {
                lastFooterRateStr = showRate
                    ? $@" ({ModPractice.FormatTimestamp(effectiveDurationMs)} at {rate.ToString(@"0.##", CultureInfo.InvariantCulture)}×)"
                    : string.Empty;
                footerSummaryRow.RateText.Text = lastFooterRateStr;
                footerSummaryRow.RateText.Alpha = showRate ? 1 : 0;
            }

            hasFooterSummaryState = true;
            lastFooterPartCount = count;
            lastFooterPlayGaps = includeGaps;
            lastFooterShowIntro = showIntro;
            lastFooterIntroSec = introSec;

            for (int i = 0; i < count; i++)
            {
                double len = parts[i].Length;
                lastFooterPartSecs[i] = double.IsFinite(len) && len >= 0 ? (int)(len / 1000.0) : 0;
                lastFooterPartLoops[i] = parts[i].LoopCount;

                if (includeGaps && i < count - 1)
                {
                    double gapMs = Math.Max(0, parts[i + 1].StartTime - parts[i].EndTime);
                    lastFooterGapSecs[i] = gapMs >= 1000 ? (int)(gapMs / 1000.0) : -1;
                }
                else
                {
                    lastFooterGapSecs[i] = -1;
                }
            }

            lastFooterShowOutro = showOutro;
            lastFooterOutroSec = outroSec;
            lastFooterBaseSec = baseSec;
            lastFooterEffSec = effSec;
            lastFooterShowRate = showRate;
            lastFooterRateHundredths = rateHundredths;

            SummaryText = string.Concat(lastFooterFormulaStr, @" = ", lastFooterTotalStr, lastFooterRateStr);
            footerSummaryRow.FullSummaryText = SummaryText;
        }

        private void commitAndStart()
        {
            var mod = createPracticeMod();
            if (mod == null)
                return;

            if (State.Value == Visibility.Visible)
                Hide();

            StartPracticeRequested?.Invoke(mod);
        }

        /// <summary>
        /// The Practice mod for the current setup, as used by "Start practice" and "Save as beatmap".
        /// </summary>
        private ModPractice? createPracticeMod()
        {
            if (workingBeatmap == null || sourceBeatmap == null || practiceModTemplate == null || parts.Count == 0)
                return null;

            cachedActiveRate = getActiveRate();
            clampAllPartsToWavCap();

            var section = analyzePartsFast(parts, playIntro.Value, playGaps.Value, continueAfterLoop.Value);
            if (section.LoopObjectCount <= 0)
                return null;

            var mod = (ModPractice)practiceModTemplate.DeepClone();
            mod.SetParts(parts);
            mod.PlayIntro.Value = playIntro.Value;
            mod.PlayGaps.Value = playGaps.Value;
            mod.ContinueAfterLoop.Value = continueAfterLoop.Value;
            mod.BeatmapMD5.Value = workingBeatmap.BeatmapInfo.MD5Hash ?? string.Empty;
            mod.TransformationVersion.Value = ModPractice.CURRENT_FORMAT_VERSION;
            return mod;
        }

        internal const string AUTOSAVE_SETTINGS_SECTION = @"Practice";
        internal const string AUTOSAVE_SETTINGS_KEY = @"SavedSetups";
        internal const int MAX_AUTOSAVE_ENTRIES = 20;

        internal sealed class SavedPracticePart
        {
            public double Start { get; set; }
            public double End { get; set; }
            public int Loops { get; set; } = 1;
            public ModPractice.PracticeFadeStyle FadeIn { get; set; } = ModPractice.PracticeFadeStyle.Punchy;
            public int EndSkip { get; set; }
            public bool BlendSeam { get; set; }
        }

        internal sealed class SavedPracticeSetup
        {
            public SavedPracticePart[]? Parts { get; set; }
            public bool PlayIntro { get; set; } = true;
            public bool PlayGaps { get; set; } = true;
            public bool PlayOutro { get; set; } = true;
            public int ActiveIndex { get; set; }
        }

        internal static void SaveAutosaveSetup(
            PatchsuSettings settings,
            string beatmapMd5,
            IReadOnlyList<ModPractice.PracticePart> partsToSave,
            int activeIndex,
            bool intro,
            bool gaps,
            bool outro)
        {
            if (string.IsNullOrEmpty(beatmapMd5) || partsToSave.Count == 0)
                return;

            var existing = settings.Get<Dictionary<string, SavedPracticeSetup>>(AUTOSAVE_SETTINGS_SECTION, AUTOSAVE_SETTINGS_KEY);
            var ordered = new List<KeyValuePair<string, SavedPracticeSetup>>(MAX_AUTOSAVE_ENTRIES);

            if (existing != null)
            {
                foreach (var kv in existing)
                {
                    if (!string.IsNullOrEmpty(kv.Key) && !string.Equals(kv.Key, beatmapMd5, StringComparison.Ordinal) && kv.Value != null)
                        ordered.Add(kv);
                }
            }

            int skip = Math.Max(0, ordered.Count - (MAX_AUTOSAVE_ENTRIES - 1));
            var updated = new Dictionary<string, SavedPracticeSetup>(Math.Min(MAX_AUTOSAVE_ENTRIES, ordered.Count - skip + 1));

            for (int i = skip; i < ordered.Count; i++)
                updated[ordered[i].Key] = ordered[i].Value;

            var savedParts = new SavedPracticePart[partsToSave.Count];

            for (int i = 0; i < partsToSave.Count; i++)
            {
                var p = partsToSave[i];
                savedParts[i] = new SavedPracticePart
                {
                    Start = p.StartTime,
                    End = p.EndTime,
                    Loops = Math.Clamp(p.LoopCount, 1, ModPractice.MAX_LOOP_COUNT),
                    FadeIn = ModPractice.NormalizeFadeStyle(p.FadeIn),
                    EndSkip = ModPractice.ClampEndSkip(p.EndSkip),
                    BlendSeam = p.BlendSeam,
                };
            }

            updated[beatmapMd5] = new SavedPracticeSetup
            {
                Parts = savedParts,
                PlayIntro = intro,
                PlayGaps = gaps,
                PlayOutro = outro,
                ActiveIndex = Math.Clamp(activeIndex, 0, savedParts.Length - 1),
            };

            settings.Set(AUTOSAVE_SETTINGS_SECTION, AUTOSAVE_SETTINGS_KEY, updated);
        }

        internal static bool TryLoadAutosaveSetup(
            PatchsuSettings settings,
            string beatmapMd5,
            double mapLengthMs,
            out List<ModPractice.PracticePart> restoredParts,
            out int activeIndex,
            out bool intro,
            out bool gaps,
            out bool outro)
        {
            restoredParts = new List<ModPractice.PracticePart>();
            activeIndex = 0;
            intro = true;
            gaps = true;
            outro = true;

            if (string.IsNullOrEmpty(beatmapMd5) || !double.IsFinite(mapLengthMs) || mapLengthMs <= MIN_SECTION_MS)
                return false;

            var existing = settings.Get<Dictionary<string, SavedPracticeSetup>>(AUTOSAVE_SETTINGS_SECTION, AUTOSAVE_SETTINGS_KEY);
            if (existing == null || !existing.TryGetValue(beatmapMd5, out var saved) || saved?.Parts == null)
                return false;

            if (saved.Parts.Length == 0 || saved.Parts.Length > ModPractice.MAX_PARTS)
                return false;

            if (saved.ActiveIndex < 0 || saved.ActiveIndex >= saved.Parts.Length)
                return false;

            double prevEnd = 0;

            for (int i = 0; i < saved.Parts.Length; i++)
            {
                var sp = saved.Parts[i];
                if (sp == null
                    || !double.IsFinite(sp.Start)
                    || !double.IsFinite(sp.End)
                    || sp.Start < 0
                    || sp.End > mapLengthMs + ModPractice.BOUNDARY_EPSILON_MS
                    || sp.End <= sp.Start + ModPractice.BOUNDARY_EPSILON_MS
                    || sp.Loops < 1
                    || sp.Loops > ModPractice.MAX_LOOP_COUNT
                    || !Enum.IsDefined(typeof(ModPractice.PracticeFadeStyle), sp.FadeIn))
                {
                    restoredParts.Clear();
                    return false;
                }

                double s = Math.Clamp(sp.Start, 0, mapLengthMs);
                double e = Math.Clamp(sp.End, 0, mapLengthMs);

                if (e <= s + ModPractice.BOUNDARY_EPSILON_MS || (i > 0 && s < prevEnd - ModPractice.BOUNDARY_EPSILON_MS))
                {
                    restoredParts.Clear();
                    return false;
                }

                if (i > 0 && s < prevEnd)
                    s = prevEnd;

                restoredParts.Add(new ModPractice.PracticePart(s, e, sp.Loops, sp.FadeIn, ModPractice.ClampEndSkip(sp.EndSkip), sp.BlendSeam));
                prevEnd = e;
            }

            activeIndex = saved.ActiveIndex;
            intro = saved.PlayIntro;
            gaps = saved.PlayGaps;
            outro = saved.PlayOutro;
            return true;
        }
    }
}
