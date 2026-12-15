//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Input.Events;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Edit;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit
{
    /// <summary>
    /// Patchsu (0012): maintains a cloned preview <see cref="OsuBeatmap"/> and live gimmick mods for <see cref="OsuHitObjectComposer"/>
    /// on the gimmicks editor tab so section mods, section difficulty and per-object overrides render live without mutating <see cref="EditorBeatmap"/>.
    /// </summary>
    internal sealed partial class OsuGimmickEditorPreview : IDisposable
    {
        private static readonly Func<double, bool> always_true = static _ => true;
        private static readonly Func<double, bool> always_false = static _ => false;

        private readonly EditorBeatmap editorBeatmap;

        private readonly Dictionary<HitObject, OsuHitObject> realToPreview = new Dictionary<HitObject, OsuHitObject>();
        private readonly Dictionary<HitObject, HitObject> previewToReal = new Dictionary<HitObject, HitObject>();

        private readonly OsuModHidden fullHidden;
        private readonly OsuModHidden approachOnlyHidden;
        private readonly OsuModTraceable traceable;
        private readonly PreviewOsuModFlashlight flashlight;
        private readonly PreviewOsuModBlinds blinds = new PreviewOsuModBlinds();

        private Func<double, bool> fullHiddenActiveAt = always_false;
        private Func<double, bool> approachOnlyHiddenActiveAt = always_false;
        private Func<double, bool> traceableActiveAt = always_false;

        private DrawableRuleset<OsuHitObject>? drawableRuleset;
        private Action<Action>? scheduleOnce;
        private Action? regenerateAutoplay;
        private bool disposed;

        public OsuBeatmap PreviewBeatmap { get; }

        public IReadOnlyList<Mod> PreviewMods { get; }

        public OsuGimmickEditorPreview(EditorBeatmap editorBeatmap, Ruleset ruleset)
        {
            this.editorBeatmap = editorBeatmap;

            PreviewBeatmap = new OsuBeatmap
            {
                BeatmapInfo = editorBeatmap.BeatmapInfo,
                Difficulty = editorBeatmap.Difficulty.Clone(),
                ControlPointInfo = editorBeatmap.ControlPointInfo,
                Breaks = editorBeatmap.PlayableBeatmap.Breaks,
                StackLeniency = editorBeatmap.StackLeniency,
                BeatmapVersion = editorBeatmap.BeatmapVersion,
                Gimmicks = ((IBeatmap)editorBeatmap).Gimmicks,
            };

            fullHidden = new OsuModHidden { ActiveAt = t => fullHiddenActiveAt(t) };
            fullHidden.OnlyFadeApproachCircles.Value = false;

            approachOnlyHidden = new OsuModHidden { ActiveAt = t => approachOnlyHiddenActiveAt(t) };
            approachOnlyHidden.OnlyFadeApproachCircles.Value = true;

            traceable = new OsuModTraceable { ActiveAt = t => traceableActiveAt(t) };

            flashlight = new PreviewOsuModFlashlight
            {
                OverlayAlpha = 0.3f,
                EditorPreviewMode = true,
            };
            flashlight.ComboBasedSize.Value = false;

            var mods = new List<Mod>();
            if (ruleset.GetAutoplayMod() is Mod autoplay)
                mods.Add(autoplay);
            mods.Add(fullHidden);
            mods.Add(approachOnlyHidden);
            mods.Add(traceable);
            mods.Add(flashlight);
            mods.Add(blinds);
            PreviewMods = mods;

            foreach (var hitObject in editorBeatmap.HitObjects)
            {
                if (hitObject is OsuHitObject osuObject)
                {
                    var preview = createPreviewClone(osuObject);
                    realToPreview[hitObject] = preview;
                    previewToReal[preview] = hitObject;
                    PreviewBeatmap.HitObjects.Add(preview);
                }
            }

            applyGimmicksToPreviewBeatmap();
        }

        public void Attach(DrawableRuleset<OsuHitObject> drawableRuleset, Action<Action> scheduleOnce, Action regenerateAutoplay)
        {
            this.drawableRuleset = drawableRuleset;
            this.scheduleOnce = scheduleOnce;
            this.regenerateAutoplay = regenerateAutoplay;

            editorBeatmap.GimmicksChanged += requestRefresh;
            editorBeatmap.BeatmapReprocessed += requestRefresh;
            editorBeatmap.HitObjectUpdated += onHitObjectUpdated;
            editorBeatmap.HitObjectAdded += onHitObjectAdded;
            editorBeatmap.HitObjectRemoved += onHitObjectRemoved;

            // Catch up on any beatmap/gimmick changes that happened between async BDL and LoadComplete.
            requestRefresh();
        }

        public HitObject MapBeatmapToPlayfieldObject(HitObject beatmapObject)
            => realToPreview.TryGetValue(beatmapObject, out var preview) ? preview : beatmapObject;

        public HitObject MapPlayfieldToBeatmapObject(HitObject playfieldObject)
            => previewToReal.TryGetValue(playfieldObject, out var real) ? real : playfieldObject;

        public bool IsVisibilityModActiveAt(HitObject hitObject)
            => fullHidden.IsActiveFor(hitObject) || traceable.IsActiveFor(hitObject);

        private void onHitObjectUpdated(HitObject _) => requestRefresh();

        private void onHitObjectAdded(HitObject hitObject)
        {
            if (disposed || hitObject is not OsuHitObject osuObject || realToPreview.ContainsKey(hitObject))
                return;

            var preview = createPreviewClone(osuObject);
            preview.ApplyDefaults(editorBeatmap.ControlPointInfo, editorBeatmap.Difficulty);

            realToPreview[hitObject] = preview;
            previewToReal[preview] = hitObject;

            insertSorted(PreviewBeatmap.HitObjects, preview);
            drawableRuleset?.AddHitObject(preview);
            drawableRuleset?.Playfield.PostProcess();

            requestRefresh();
        }

        private void onHitObjectRemoved(HitObject hitObject)
        {
            if (disposed || !realToPreview.TryGetValue(hitObject, out var preview))
                return;

            PreviewBeatmap.HitObjects.Remove(preview);
            drawableRuleset?.RemoveHitObject(preview);
            drawableRuleset?.Playfield.PostProcess();

            realToPreview.Remove(hitObject);
            previewToReal.Remove(preview);

            requestRefresh();
        }

        private void requestRefresh()
        {
            if (disposed)
                return;

            if (scheduleOnce != null)
                scheduleOnce(refresh);
            else
                refresh();
        }

        private void refresh()
        {
            if (disposed)
                return;

            syncHitObjectList();
            applyGimmicksToPreviewBeatmap();

            if (drawableRuleset != null)
            {
                foreach (var dho in drawableRuleset.Playfield.AllHitObjects)
                    refreshDrawable(dho);
            }

            regenerateAutoplay?.Invoke();
        }

        private void syncHitObjectList()
        {
            PreviewBeatmap.HitObjects.Clear();

            foreach (var hitObject in editorBeatmap.HitObjects)
            {
                if (hitObject is not OsuHitObject osuObject)
                    continue;

                if (!realToPreview.TryGetValue(hitObject, out var preview))
                {
                    preview = createPreviewClone(osuObject);
                    preview.ApplyDefaults(editorBeatmap.ControlPointInfo, editorBeatmap.Difficulty);
                    realToPreview[hitObject] = preview;
                    previewToReal[preview] = hitObject;
                    drawableRuleset?.AddHitObject(preview);
                }

                PreviewBeatmap.HitObjects.Add(preview);
            }

            if (realToPreview.Count > PreviewBeatmap.HitObjects.Count)
            {
                var currentSet = new HashSet<HitObject>(editorBeatmap.HitObjects);
                var stale = realToPreview.Keys.Where(k => !currentSet.Contains(k)).ToArray();

                foreach (var real in stale)
                {
                    var preview = realToPreview[real];
                    drawableRuleset?.RemoveHitObject(preview);
                    realToPreview.Remove(real);
                    previewToReal.Remove(preview);
                }
            }
        }

        private void applyGimmicksToPreviewBeatmap()
        {
            PreviewBeatmap.Difficulty = editorBeatmap.Difficulty.Clone();
            PreviewBeatmap.ControlPointInfo = editorBeatmap.ControlPointInfo;
            PreviewBeatmap.StackLeniency = editorBeatmap.StackLeniency;
            PreviewBeatmap.BeatmapVersion = editorBeatmap.BeatmapVersion;
            PreviewBeatmap.Gimmicks = withoutInvertedMods(((IBeatmap)editorBeatmap).Gimmicks);

            // Sync unflipped properties and per-object gimmicks before OsuGimmickMods inspects HitObjects.
            foreach (var real in editorBeatmap.HitObjects)
            {
                if (real is OsuHitObject realOsu && realToPreview.TryGetValue(real, out var preview))
                    syncFromReal(realOsu, preview);
            }

            Mod[] appliedMods = OsuGimmickMods.Apply(PreviewBeatmap, Array.Empty<Mod>());

            var hdFull = appliedMods.OfType<OsuModHidden>().FirstOrDefault(m => !m.OnlyFadeApproachCircles.Value);
            var hdApproach = appliedMods.OfType<OsuModHidden>().FirstOrDefault(m => m.OnlyFadeApproachCircles.Value);
            var tc = appliedMods.OfType<OsuModTraceable>().FirstOrDefault();
            var fl = appliedMods.OfType<OsuModFlashlight>().FirstOrDefault();
            var sectionDiff = appliedMods.OfType<OsuModSectionDifficulty>().FirstOrDefault();

            fullHiddenActiveAt = hdFull != null ? (hdFull.ActiveAt ?? always_true) : always_false;
            approachOnlyHiddenActiveAt = hdApproach != null ? (hdApproach.ActiveAt ?? always_true) : always_false;
            traceableActiveAt = tc != null ? (tc.ActiveAt ?? always_true) : always_false;

            fullHidden.ActiveFor = hdFull?.ActiveFor;
            approachOnlyHidden.ActiveFor = hdApproach?.ActiveFor;
            traceable.ActiveFor = tc?.ActiveFor;

            sectionDiff?.ApplyToBeatmap(PreviewBeatmap);

            foreach (var preview in PreviewBeatmap.HitObjects)
            {
                if (sectionDiff == null || !sectionDiff.ApplyToHitObjectIfModified(preview))
                    preview.ApplyDefaults(PreviewBeatmap.ControlPointInfo, PreviewBeatmap.Difficulty);
            }

            fullHidden.ApplyToBeatmap(PreviewBeatmap);
            approachOnlyHidden.ApplyToBeatmap(PreviewBeatmap);
            traceable.ApplyToBeatmap(PreviewBeatmap);

            var processor = new OsuBeatmapProcessor(PreviewBeatmap);
            processor.PreProcess();
            processor.PostProcess();

            flashlight.UpdateGimmickSchedule(fl?.ActivePeriods, fl?.SizeChanges);
            blinds.Periods = appliedMods.OfType<GimmickBlinds>().FirstOrDefault()?.Periods;
        }

        /// <summary>
        /// Sections with "Invert if player has it" are previewed without their forced mods.
        /// </summary>
        private static BeatmapGimmicks? withoutInvertedMods(BeatmapGimmicks? gimmicks)
        {
            if (gimmicks == null || !gimmicks.Sections.Any(s => s.RemoveSelectedMods && s.ForcesInvertibleMods))
                return gimmicks;

            var copy = new BeatmapGimmicks();

            foreach (var section in gimmicks.Sections)
                copy.Sections.Add(section.RemoveSelectedMods ? section.WithoutInvertibleMods() : section);

            return copy;
        }

        private static void refreshDrawable(DrawableHitObject dho)
        {
            dho.RefreshStateTransforms();

            foreach (var nested in dho.NestedHitObjects)
                refreshDrawable(nested);
        }

        private static OsuHitObject createPreviewClone(OsuHitObject real)
        {
            OsuHitObject clone = real switch
            {
                HitCircle => new HitCircle(),
                Slider => new Slider(),
                Spinner => new Spinner(),
                _ => throw new NotSupportedException($"Unsupported hit object type {real.GetType().Name} in gimmick preview.")
            };

            syncFromReal(real, clone);
            return clone;
        }

        private static void syncFromReal(OsuHitObject real, OsuHitObject preview)
        {
            preview.StartTime = real.StartTime;
            preview.NewCombo = real.NewCombo;
            preview.ComboOffset = real.ComboOffset;
            preview.Gimmick = real.Gimmick;
            preview.StackHeight = 0;

            if (!samplesMatch(preview.Samples, real.Samples))
                preview.Samples = real.Samples.ToList();

            switch (real)
            {
                case Slider realSlider when preview is Slider previewSlider:
                    previewSlider.RepeatCount = realSlider.RepeatCount;
                    previewSlider.SliderVelocityMultiplier = realSlider.SliderVelocityMultiplier;
                    previewSlider.TickDistanceMultiplier = realSlider.TickDistanceMultiplier;
                    previewSlider.GenerateTicks = realSlider.GenerateTicks;
                    previewSlider.ClassicSliderBehaviour = realSlider.ClassicSliderBehaviour;
                    previewSlider.NodeSamples = realSlider.NodeSamples.Select(n => (IList<Audio.HitSampleInfo>)n.ToList()).ToList();

                    if (!pathsMatch(previewSlider.Path, realSlider.Path))
                        previewSlider.Path = realSlider.Path;

                    previewSlider.Position = realSlider.Position;
                    break;

                case Spinner realSpinner when preview is Spinner previewSpinner:
                    previewSpinner.EndTime = realSpinner.EndTime;
                    previewSpinner.Position = realSpinner.Position;
                    break;

                default:
                    preview.Position = real.Position;
                    break;
            }
        }

        private static bool samplesMatch(IList<Audio.HitSampleInfo> a, IList<Audio.HitSampleInfo> b)
        {
            if (a.Count != b.Count)
                return false;

            for (int i = 0; i < a.Count; i++)
            {
                if (!a[i].Equals(b[i]))
                    return false;
            }

            return true;
        }

        private static bool pathsMatch(SliderPath a, SliderPath b)
        {
            if (a.ExpectedDistance.Value != b.ExpectedDistance.Value)
                return false;

            var pointsA = a.ControlPoints;
            var pointsB = b.ControlPoints;

            if (pointsA.Count != pointsB.Count)
                return false;

            for (int i = 0; i < pointsA.Count; i++)
            {
                if (pointsA[i].Position != pointsB[i].Position || pointsA[i].Type != pointsB[i].Type)
                    return false;
            }

            return true;
        }

        private static void insertSorted(List<OsuHitObject> list, OsuHitObject item)
        {
            int index = list.Count;

            while (index > 0 && list[index - 1].StartTime > item.StartTime)
                index--;

            list.Insert(index, item);
        }

        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;

            editorBeatmap.GimmicksChanged -= requestRefresh;
            editorBeatmap.BeatmapReprocessed -= requestRefresh;
            editorBeatmap.HitObjectUpdated -= onHitObjectUpdated;
            editorBeatmap.HitObjectAdded -= onHitObjectAdded;
            editorBeatmap.HitObjectRemoved -= onHitObjectRemoved;
        }

        /// <summary>
        /// Blinds in its sections, at the preview flashlight's 30% and without health (as at full health).
        /// Added once the preview has objects, which Blinds needs.
        /// </summary>
        private class PreviewOsuModBlinds : OsuModBlinds, IApplicableToDrawableRuleset<OsuHitObject>, IUpdatableByPlayfield
        {
            public GimmickPeriods? Periods;

            private DrawableRuleset<OsuHitObject>? drawableRuleset;
            private DrawableOsuBlinds? drawableBlinds;

            void IApplicableToDrawableRuleset<OsuHitObject>.ApplyToDrawableRuleset(DrawableRuleset<OsuHitObject> drawableRuleset)
                => this.drawableRuleset = drawableRuleset;

            public void Update(Playfield playfield)
            {
                if (drawableBlinds == null)
                {
                    if (Periods == null || drawableRuleset == null || drawableRuleset.Beatmap.HitObjects.Count == 0)
                        return;

                    drawableRuleset.Overlays.Add(drawableBlinds = new DrawableOsuBlinds(drawableRuleset.Playfield, drawableRuleset.Beatmap));
                }

                drawableBlinds.Alpha = Periods == null ? 0 : 0.3f * Periods.WeightAt(playfield.Clock.CurrentTime);
            }
        }

        private partial class PreviewOsuModFlashlight : ModFlashlight<OsuHitObject>, IApplicableToDrawableHitObject
        {
            private const double default_follow_delay = 120;

            public override BindableFloat SizeMultiplier { get; } = new BindableFloat(1) { MinValue = 0.5f, MaxValue = 2f, Precision = 0.1f };
            public override BindableBool ComboBasedSize { get; } = new BindableBool(false);
            public override float DefaultFlashlightSize => 125;

            private PreviewOsuFlashlight? flashlight;

            public override void ApplyToDrawableRuleset(DrawableRuleset<OsuHitObject> drawableRuleset)
            {
                base.ApplyToDrawableRuleset(drawableRuleset);
                if (flashlight != null)
                    flashlight.PreviewDrawableRuleset = drawableRuleset;
            }

            protected override Flashlight CreateFlashlight() => flashlight = new PreviewOsuFlashlight(this);

            public void UpdateGimmickSchedule(IReadOnlyList<(Period Period, double FadeIn)>? activePeriods,
                                              IReadOnlyList<(double Time, float Multiplier, double Duration)>? sizeChanges)
            {
                ActivePeriods = activePeriods;
                SizeChanges = sizeChanges;
                flashlight?.UpdateGimmickSchedule(activePeriods, sizeChanges);
            }

            public void ApplyToDrawableHitObject(DrawableHitObject drawable)
            {
                if (drawable is DrawableSlider s)
                    s.OnUpdate += _ => flashlight?.OnSliderUpdate(s);
            }

            private partial class PreviewOsuFlashlight : Flashlight
            {
                internal DrawableRuleset<OsuHitObject>? PreviewDrawableRuleset;

                private DrawableSlider? activeSlider;
                private bool hasPreviewPosition;

                public PreviewOsuFlashlight(PreviewOsuModFlashlight modFlashlight)
                    : base(modFlashlight)
                {
                    FlashlightSize = new Vector2(0, GetSize());
                    FlashlightSmoothness = 1.4f;
                }

                public void OnSliderUpdate(DrawableSlider e)
                {
                    if (e.Tracking.Value)
                        activeSlider = e;

                    FlashlightDim = activeSlider != null && activeSlider.IsInUse && Time.Current >= activeSlider.HitObject.StartTime && activeSlider.Tracking.Value ? 0.8f : 0.0f;
                }

                protected override void Update()
                {
                    base.Update();

                    if (PreviewDrawableRuleset == null || Alpha <= 0)
                        return;

                    if (activeSlider != null && (!activeSlider.IsInUse || Time.Current < activeSlider.HitObject.StartTime || Time.Current > activeSlider.HitObject.EndTime))
                    {
                        activeSlider = null;
                        FlashlightDim = 0;
                    }

                    Vector2 playfieldPosition = sampleAutoplayCursorPosition(Time.Current);
                    Vector2 destination = ToLocalSpace(PreviewDrawableRuleset.Playfield.GamefieldToScreenSpace(playfieldPosition));

                    double elapsed = Math.Abs(Clock.ElapsedFrameTime);

                    if (!hasPreviewPosition || elapsed == 0 || elapsed > default_follow_delay)
                    {
                        FlashlightPosition = destination;
                        hasPreviewPosition = true;
                    }
                    else
                    {
                        FlashlightPosition = Interpolation.ValueAt(elapsed, FlashlightPosition, destination, 0, default_follow_delay, Easing.Out);
                    }
                }

                private Vector2 sampleAutoplayCursorPosition(double time)
                {
                    var frames = PreviewDrawableRuleset?.ReplayScore?.Replay.Frames;
                    if (frames == null || frames.Count == 0)
                        return OsuPlayfield.BASE_SIZE / 2;

                    if (time <= frames[0].Time)
                        return ((OsuReplayFrame)frames[0]).Position;

                    int last = frames.Count - 1;
                    if (time >= frames[last].Time)
                        return ((OsuReplayFrame)frames[last]).Position;

                    int lo = 0;
                    int hi = last;

                    while (lo + 1 < hi)
                    {
                        int mid = lo + ((hi - lo) >> 1);
                        if (frames[mid].Time <= time)
                            lo = mid;
                        else
                            hi = mid;
                    }

                    var start = (OsuReplayFrame)frames[lo];
                    var end = (OsuReplayFrame)frames[hi];

                    if (end.Time <= start.Time)
                        return end.Position;

                    return Interpolation.ValueAt(time, start.Position, end.Position, start.Time, end.Time);
                }

                protected override bool OnMouseMove(MouseMoveEvent e) => false;

                protected override void UpdateFlashlightSize(float size)
                {
                    FlashlightSize = new Vector2(0, size);
                }

                protected override string FragmentShader => "CircularFlashlight";
            }
        }
    }
}
