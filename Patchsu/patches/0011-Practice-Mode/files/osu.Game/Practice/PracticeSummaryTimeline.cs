// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Rendering.Vertices;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Textures;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps.Timing;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Practice
{
    /// <summary>
    /// Editor-style summary timeline for <see cref="PracticeSetupOverlay"/> with a height-encoded
    /// difficulty strain bar graph, kiai/bookmark/timing marks, unplayed-region dimming, and draggable section handles.
    /// </summary>
    internal sealed partial class PracticeSummaryTimeline : CompositeDrawable, IHasContextMenu
    {
        private const float playhead_grab_px = 4f;
        private const float edge_grab_px = 8f;
        private const float playhead_cap_band_px = 7f;
        private const float playhead_cap_half_width_px = 7f;
        private const float input_overflow_x = 8f;
        private const float input_overflow_y = 4f;
        private const float playhead_default_width = 10f;
        private const float playhead_hover_width = 14f;
        private const double min_section_ms = PracticeSetupOverlay.MIN_SECTION_MS;
        private const float unplayed_dim_opacity = 0.6f;
        private const float inactive_part_opacity = 0.4f;

        internal const float DIFFICULTY_BAR_GAP_PX = 1f;

        /// <summary>Each difficulty point covers this long after its time (the strain section length).</summary>
        internal const double DIFFICULTY_POINT_SPAN_MS = 400;

        /// <summary>The shortest visible range when zoomed in.</summary>
        internal const double MIN_VISIBLE_MS = 2000;

        private const double wheel_zoom_step = 1.25;
        private const double wheel_pan_fraction = 0.1;
        private const double follow_lead_fraction = 0.1;

        internal enum RangeChangeKind
        {
            ResizeStart,
            ResizeEnd,
            MoveSelection,
            NewSelection,
        }

        public Action<double, double, RangeChangeKind>? OnRangeChanged;
        public Action<double, double, RangeChangeKind>? OnRangeCommitted;
        public Action<double, double>? OnKiaiSelected;
        public Action<double, double>? OnPartCreated;
        public Action<int, double>? OnPartActivated;
        public Action<int>? OnPartRemoved;
        public Action<int, bool>? OnPartBlendSeamChanged;
        public Action<double>? OnSeekRequested;
        public Action? OnScrubStarted;
        public Action<double>? OnScrubbed;
        public Action<double>? OnScrubEnded;

        public double TotalLengthMs => totalLengthMs;
        public double ViewStartMs => viewStartMs;
        public double ViewEndMs => viewEndMs;
        public bool IsZoomed => viewEndMs - viewStartMs < totalLengthMs - 0.5;
        internal IReadOnlyList<float>? DifficultyBins => difficultyBins;
        internal long DifficultyGraphVersion => difficultyGraph.ValuesVersion;
        public double PlayheadMs => playheadMs;
        public bool IsPlayheadHovered => playheadHovered;
        public int DifficultyBarCount => difficultyGraph.BarCount > 0 ? difficultyGraph.BarCount : PracticeSetupOverlay.DIFFICULTY_GRAPH_BINS;

        internal static void ComputeBarPixelMetrics(int screenLeft, int screenRight, int barCount, out int gapPx, out int baseBarPx, out int remainder)
        {
            int totalPx = Math.Max(0, screenRight - screenLeft);

            if (barCount <= 0 || totalPx <= 0)
            {
                gapPx = 0;
                baseBarPx = 0;
                remainder = 0;
                return;
            }

            gapPx = barCount > 1 && totalPx >= barCount * 2 - 1 ? (int)DIFFICULTY_BAR_GAP_PX : 0;
            int barsTotalPx = totalPx - (barCount - 1) * gapPx;
            baseBarPx = barsTotalPx / barCount;
            remainder = barsTotalPx % barCount;
        }

        internal static void ComputeBarScreenBounds(int screenLeft, int barCount, int gapPx, int baseBarPx, int remainder, int index, out int x0, out int x1)
        {
            int extraBefore = index * remainder / barCount;
            int extraAfter = (index + 1) * remainder / barCount;
            x0 = screenLeft + index * (baseBarPx + gapPx) + extraBefore;
            x1 = x0 + baseBarPx + (extraAfter - extraBefore);
        }

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        private double totalLengthMs = 1000;
        private double viewStartMs;
        private double viewEndMs = 1000;

        // Per-object strain points (sorted by time), re-binned into the visible range only when the points or view change.
        private double[]? difficultyTimes;
        private float[]? difficultyValues;
        private float difficultyMax;
        private readonly float[] difficultyBinsBuffer = new float[PracticeSetupOverlay.DIFFICULTY_GRAPH_BINS];
        private float[]? difficultyBins;
        private long difficultyPointsVersion;
        private long lastRebinPointsVersion = -1;
        private double lastRebinViewStartMs = double.NaN;
        private double lastRebinViewEndMs = double.NaN;
        private double startMs;
        private double endMs = 1000;
        private double playheadMs;
        private readonly List<ModPractice.PracticePart> parts = new List<ModPractice.PracticePart>(ModPractice.MAX_PARTS);
        private readonly float[] partNormStarts = new float[ModPractice.MAX_PARTS];
        private readonly float[] partNormEnds = new float[ModPractice.MAX_PARTS];
        private int activePartIndex;
        private readonly List<(double Start, double End)> kiaiList = new List<(double, double)>();

        private double activeMinBoundMs => activePartIndex > 0 && activePartIndex < parts.Count ? parts[activePartIndex - 1].EndTime : 0;
        private double activeMaxBoundMs => activePartIndex >= 0 && activePartIndex < parts.Count - 1 ? parts[activePartIndex + 1].StartTime : totalLengthMs;

        private enum DragMode
        {
            None,
            ScrubPlayhead,
            ResizeStart,
            ResizeEnd,
            MoveSelection,
            NewSelection,
            CreatePart,
        }

        private DragMode pendingDragMode;
        private DragMode activeDragMode;
        private bool didDrag;
        private bool pendingCtrlCreate;
        private int pendingKiaiIndex = -1;
        private int pendingInactivePartIndex = -1;
        private double moveOffsetMs;
        private double moveSpanMs;
        private double newSelectionAnchorMs;
        private double newSelectionMinBoundMs;
        private double newSelectionMaxBoundMs;
        private bool createPartPreviewActive;
        private double createPartPreviewStartMs;
        private double createPartPreviewEndMs;
        private bool createPartPreviewValid;
        private int hoveredEdge; // 0 = none, 1 = start, 2 = end
        private bool playheadHovered;
        private float lastLayoutWidth = -1;
        private float lastLayoutScreenX = float.NaN;
        private float lastFrameScreenX = float.NaN;
        private float leftPx;
        private float rightPx;
        private float firstLeftPx;
        private float lastRightPx;
        private bool dimStateInitialized;
        private bool introDimmed;
        private bool outroDimmed;
        private bool gapsDimmed;

        private Box selectionBand = null!;
        private Box[] inactiveBands = null!;
        private Box createPreviewBand = null!;
        private PracticeStaticMarkers staticMarkers = null!;
        private Container zoomedKiai = null!;
        private PracticeDifficultyGraph difficultyGraph = null!;
        private Container kiaiContainer = null!;
        private Box dimLeft = null!;
        private Box dimRight = null!;
        private Container gapDimsContainer = null!;
        private Box[] gapDims = null!;
        private InactivePartOverlay[] inactiveOverlays = null!;
        private Box createPreviewStartEdge = null!;
        private Box createPreviewEndEdge = null!;
        private Box startEdge = null!;
        private Box endEdge = null!;
        private CentreMarker playheadMarker = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            Masking = true;
            CornerRadius = 4;

            inactiveBands = new Box[ModPractice.MAX_PARTS];
            inactiveOverlays = new InactivePartOverlay[ModPractice.MAX_PARTS];
            gapDims = new Box[ModPractice.MAX_PARTS - 1];

            Color4 inactiveBandColour = colourProvider.Highlight1.Opacity(0.08f * inactive_part_opacity);
            Color4 inactiveEdgeColour = colourProvider.Highlight1.Opacity(0.85f * inactive_part_opacity);
            Color4 inactiveLabelColour = colourProvider.Highlight1.Opacity(0.8f);
            Color4 dimColour = Color4.Black.Opacity(unplayed_dim_opacity);

            for (int i = 0; i < ModPractice.MAX_PARTS; i++)
            {
                inactiveBands[i] = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    RelativeSizeAxes = Axes.Y,
                    Colour = inactiveBandColour,
                    Alpha = 0,
                };

                inactiveOverlays[i] = new InactivePartOverlay(inactiveEdgeColour, inactiveLabelColour);
            }

            for (int i = 0; i < gapDims.Length; i++)
            {
                gapDims[i] = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    RelativeSizeAxes = Axes.Y,
                    Colour = dimColour,
                    Alpha = 0,
                };
            }

            InternalChildren = new Drawable[]
            {
                selectionBand = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    RelativeSizeAxes = Axes.Y,
                    Colour = colourProvider.Highlight1.Opacity(0.08f),
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = inactiveBands,
                },
                createPreviewBand = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    RelativeSizeAxes = Axes.Y,
                    Colour = colourProvider.Highlight1.Opacity(0.14f),
                    Alpha = 0,
                },
                difficultyGraph = new PracticeDifficultyGraph(
                    Color4.White.Opacity(0.18f),
                    colourProvider.Highlight1.Opacity(0.55f),
                    colourProvider.Highlight1.Opacity(0.55f * inactive_part_opacity))
                {
                    RelativeSizeAxes = Axes.Both,
                    Alpha = 0,
                },
                staticMarkers = new PracticeStaticMarkers(
                    colourProvider.Background2,
                    colours.Gray5.Opacity(0.4f),
                    colours.Red.Opacity(0.5f),
                    colours.Blue,
                    colours.Green1.Opacity(0.8f))
                {
                    RelativeSizeAxes = Axes.Both,
                },
                dimLeft = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    RelativeSizeAxes = Axes.Y,
                    Colour = Color4.Black.Opacity(unplayed_dim_opacity),
                    Alpha = 0,
                },
                dimRight = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    RelativeSizeAxes = Axes.Y,
                    Colour = dimColour,
                    Alpha = 0,
                },
                gapDimsContainer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Alpha = 0,
                    Children = gapDims,
                },
                zoomedKiai = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    RelativePositionAxes = Axes.X,
                    Child = kiaiContainer = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = inactiveOverlays,
                },
                createPreviewStartEdge = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    RelativeSizeAxes = Axes.Y,
                    Width = 2,
                    Colour = colourProvider.Highlight1.Opacity(0.65f),
                    Alpha = 0,
                },
                createPreviewEndEdge = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopRight,
                    RelativeSizeAxes = Axes.Y,
                    Width = 2,
                    Colour = colourProvider.Highlight1.Opacity(0.65f),
                    Alpha = 0,
                },
                startEdge = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    RelativeSizeAxes = Axes.Y,
                    Width = 2,
                    Colour = colourProvider.Highlight1.Opacity(0.85f),
                },
                endEdge = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopRight,
                    RelativeSizeAxes = Axes.Y,
                    Width = 2,
                    Colour = colourProvider.Highlight1.Opacity(0.85f),
                },
                // Last child and never masked, so it always draws fully over the edges, bands and dims.
                playheadMarker = new CentreMarker
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.Centre,
                    Width = playhead_default_width,
                    TriangleHeightRatio = 0.5f,
                },
            };
        }

        public void LoadBeatmap(
            double lengthMs,
            IReadOnlyList<double>? timingPointTimes,
            IReadOnlyList<(double Start, double End)>? kiai,
            IReadOnlyList<double>? bookmarkTimes,
            IReadOnlyList<BreakPeriod>? breaks,
            int previewTime)
        {
            CancelDrag();

            totalLengthMs = double.IsFinite(lengthMs) ? Math.Max(min_section_ms, lengthMs) : 1000;
            viewStartMs = 0;
            viewEndMs = totalLengthMs;
            difficultyTimes = null;
            difficultyValues = null;
            difficultyMax = 0;
            difficultyBins = null;
            lastRebinPointsVersion = -1;
            lastRebinViewStartMs = double.NaN;
            lastRebinViewEndMs = double.NaN;
            dimStateInitialized = false;
            parts.Clear();
            activePartIndex = 0;
            kiaiList.Clear();

            clearInactivePartVisuals();
            kiaiContainer.Clear(disposeChildren: true);

            staticMarkers.SetMarkers(totalLengthMs, breaks, timingPointTimes, bookmarkTimes, previewTime);

            if (kiai != null)
            {
                for (int i = 0; i < kiai.Count; i++)
                {
                    var (kStart, kEnd) = kiai[i];
                    if (!double.IsFinite(kStart) || !double.IsFinite(kEnd) || kEnd <= kStart)
                        continue;

                    kiaiList.Add((kStart, kEnd));

                    float x0 = (float)Math.Clamp(kStart / totalLengthMs, 0, 1);
                    float w = (float)Math.Max(200.0 / totalLengthMs, Math.Clamp((kEnd - kStart) / totalLengthMs, 0, 1 - x0));

                    kiaiContainer.Add(new KiaiPillDrawable(kStart, kEnd, colours.Purple1)
                    {
                        X = x0,
                        Width = w,
                    });
                }
            }

            updateZoomLayout();
        }

        public void ClearBeatmap()
        {
            CancelDrag();

            difficultyTimes = null;
            difficultyValues = null;
            difficultyMax = 0;
            difficultyBins = null;
            difficultyPointsVersion++;
            lastRebinPointsVersion = -1;
            lastRebinViewStartMs = double.NaN;
            lastRebinViewEndMs = double.NaN;
            dimStateInitialized = false;
            parts.Clear();
            activePartIndex = 0;

            clearInactivePartVisuals();
            difficultyGraph.SetValues(null);
            staticMarkers.Clear();
            kiaiList.Clear();
            kiaiContainer.Clear(disposeChildren: true);
        }

        public void CancelDrag()
        {
            activeDragMode = DragMode.None;
            pendingDragMode = DragMode.None;
            didDrag = false;
            pendingCtrlCreate = false;
            pendingKiaiIndex = -1;
            pendingInactivePartIndex = -1;
            clearCreatePartPreview();

            if (IsLoaded)
            {
                setHoveredEdge(0);
                setPlayheadHovered(false);
            }
        }

        private void clearInactivePartVisuals()
        {
            if (inactiveBands == null || inactiveOverlays == null)
                return;

            for (int i = 0; i < ModPractice.MAX_PARTS; i++)
            {
                inactiveBands[i].Alpha = 0;
                inactiveOverlays[i].Alpha = 0;
            }

            if (gapDims != null)
            {
                for (int i = 0; i < gapDims.Length; i++)
                    gapDims[i].Alpha = 0;
            }
        }

        private void clearCreatePartPreview()
        {
            createPartPreviewActive = false;
            createPartPreviewValid = false;

            if (createPreviewBand != null)
            {
                createPreviewBand.Alpha = 0;
                createPreviewStartEdge.Alpha = 0;
                createPreviewEndEdge.Alpha = 0;
            }
        }

        /// <summary>
        /// Sets per-object strain points (times sorted ascending, values normalised 0..1). Each point covers <see cref="DIFFICULTY_POINT_SPAN_MS"/>.
        /// </summary>
        public void SetDifficultyPoints(double[]? times, float[]? values)
        {
            difficultyPointsVersion++;
            difficultyMax = 0;

            if (times != null && values != null && times.Length == values.Length)
            {
                for (int i = 0; i < values.Length; i++)
                {
                    if (values[i] > difficultyMax)
                        difficultyMax = values[i];
                }
            }

            if (difficultyMax <= 0)
            {
                difficultyTimes = null;
                difficultyValues = null;
                difficultyBins = null;
                lastRebinPointsVersion = difficultyPointsVersion;
                lastRebinViewStartMs = viewStartMs;
                lastRebinViewEndMs = viewEndMs;
                difficultyGraph.SetValues(null);
                difficultyGraph.FadeOut(120, Easing.OutQuint);
                return;
            }

            difficultyTimes = times;
            difficultyValues = values;
            rebinDifficulty();
            difficultyGraph.FadeIn(220, Easing.OutQuint);
        }

        /// <summary>
        /// Shows <paramref name="startMs"/>..<paramref name="endMs"/>, clamped to the timeline and at least <see cref="MIN_VISIBLE_MS"/> long.
        /// </summary>
        public void SetView(double startMs, double endMs)
        {
            double minSpan = Math.Min(MIN_VISIBLE_MS, totalLengthMs);
            double span = double.IsFinite(endMs - startMs) ? Math.Clamp(endMs - startMs, minSpan, totalLengthMs) : totalLengthMs;
            double start = double.IsFinite(startMs) ? Math.Clamp(startMs, 0, totalLengthMs - span) : 0;

            if (Math.Abs(start - viewStartMs) < 1e-6 && Math.Abs(start + span - viewEndMs) < 1e-6)
                return;

            viewStartMs = start;
            viewEndMs = start + span;
            updateZoomLayout();
        }

        private void updateZoomLayout()
        {
            double span = Math.Max(1e-6, viewEndMs - viewStartMs);
            float width = (float)(totalLengthMs / span);
            float x = (float)(-viewStartMs / span);

            zoomedKiai.Width = width;
            zoomedKiai.X = x;

            float viewStartNorm = (float)(viewStartMs / Math.Max(1e-6, totalLengthMs));
            float viewEndNorm = (float)(viewEndMs / Math.Max(1e-6, totalLengthMs));
            staticMarkers.SetView(viewStartNorm, viewEndNorm);

            rebinDifficulty();
            updateRangeLayout();
        }

        /// <summary>
        /// Re-bins the strain points into the visible range with a fixed bar count. Runs only when the points or the view change.
        /// </summary>
        private void rebinDifficulty()
        {
            if (difficultyTimes == null || difficultyValues == null || difficultyMax <= 0)
                return;

            if (lastRebinPointsVersion == difficultyPointsVersion
                && Math.Abs(lastRebinViewStartMs - viewStartMs) < 1e-6
                && Math.Abs(lastRebinViewEndMs - viewEndMs) < 1e-6)
                return;

            lastRebinPointsVersion = difficultyPointsVersion;
            lastRebinViewStartMs = viewStartMs;
            lastRebinViewEndMs = viewEndMs;

            float[] bins = difficultyBinsBuffer;
            Array.Clear(bins);

            int count = bins.Length;
            double binMs = Math.Max(1e-6, (viewEndMs - viewStartMs) / count);

            int i = Array.BinarySearch(difficultyTimes, viewStartMs - DIFFICULTY_POINT_SPAN_MS);
            if (i < 0)
                i = ~i;

            for (; i < difficultyTimes.Length; i++)
            {
                double t = difficultyTimes[i];
                if (t >= viewEndMs)
                    break;

                float v = difficultyValues[i] / difficultyMax;
                int b0 = Math.Max(0, (int)Math.Floor((t - viewStartMs) / binMs));
                int b1 = Math.Min(count - 1, (int)Math.Ceiling((t + DIFFICULTY_POINT_SPAN_MS - viewStartMs) / binMs) - 1);

                for (int b = b0; b <= b1; b++)
                {
                    if (v > bins[b])
                        bins[b] = v;
                }
            }

            difficultyBins = bins;
            difficultyGraph.SetValues(bins);
        }

        private float msToLocal(double ms) => (float)((ms - viewStartMs) / Math.Max(1e-6, viewEndMs - viewStartMs) * DrawWidth);

        private double localToMs(float x)
        {
            float w = Math.Max(1, DrawWidth);
            return viewStartMs + Math.Clamp(x / w, 0, 1) * (viewEndMs - viewStartMs);
        }

        public void SetRange(double s, double e, bool introPlayed, bool outroPlayed)
        {
            if (!double.IsFinite(s))
                s = 0;
            if (!double.IsFinite(e))
                e = totalLengthMs;

            double clampedStart = Math.Clamp(s, 0, totalLengthMs);
            double clampedEnd = Math.Clamp(e, clampedStart, totalLengthMs);

            parts.Clear();
            parts.Add(new ModPractice.PracticePart(clampedStart, clampedEnd, 1));
            applyPartsState(0, introPlayed, gapsPlayed: true, outroPlayed);
        }

        public void SetParts(IReadOnlyList<ModPractice.PracticePart> newParts, int activeIndex, bool introPlayed, bool outroPlayed, bool gapsPlayed = true)
        {
            parts.Clear();

            if (newParts != null && newParts.Count > 0)
            {
                int count = Math.Min(newParts.Count, ModPractice.MAX_PARTS);

                for (int i = 0; i < count; i++)
                {
                    var p = newParts[i];
                    double s = double.IsFinite(p.StartTime) ? Math.Clamp(p.StartTime, 0, totalLengthMs) : 0;
                    double e = double.IsFinite(p.EndTime) ? Math.Clamp(p.EndTime, s, totalLengthMs) : totalLengthMs;
                    parts.Add(p with { StartTime = s, EndTime = e, LoopCount = Math.Max(1, p.LoopCount) });
                }
            }

            if (parts.Count == 0)
                parts.Add(new ModPractice.PracticePart(0, totalLengthMs, 1));

            applyPartsState(Math.Clamp(activeIndex, 0, parts.Count - 1), introPlayed, gapsPlayed, outroPlayed);
        }

        private void applyPartsState(int activeIndex, bool introPlayed, bool gapsPlayed, bool outroPlayed)
        {
            activePartIndex = activeIndex;
            startMs = parts[activePartIndex].StartTime;
            endMs = parts[activePartIndex].EndTime;

            bool newIntroDimmed = !introPlayed;
            bool newOutroDimmed = !outroPlayed;
            bool newGapsDimmed = parts.Count >= 2 && !gapsPlayed;
            bool introChanged = !dimStateInitialized || newIntroDimmed != introDimmed;
            bool outroChanged = !dimStateInitialized || newOutroDimmed != outroDimmed;
            bool gapsChanged = !dimStateInitialized || newGapsDimmed != gapsDimmed;
            dimStateInitialized = true;
            introDimmed = newIntroDimmed;
            outroDimmed = newOutroDimmed;
            gapsDimmed = newGapsDimmed;

            updateRangeLayout();

            if (introChanged)
            {
                float targetAlpha = introPlayed ? 0f : 1f;
                if (Math.Abs(dimLeft.Alpha - targetAlpha) > 0.001f)
                    dimLeft.FadeTo(targetAlpha, 140, Easing.OutQuint);
            }

            if (outroChanged)
            {
                float targetAlpha = outroPlayed ? 0f : 1f;
                if (Math.Abs(dimRight.Alpha - targetAlpha) > 0.001f)
                    dimRight.FadeTo(targetAlpha, 140, Easing.OutQuint);
            }

            if (gapsChanged)
            {
                float targetAlpha = newGapsDimmed ? 1f : 0f;
                if (Math.Abs(gapDimsContainer.Alpha - targetAlpha) > 0.001f)
                    gapDimsContainer.FadeTo(targetAlpha, 140, Easing.OutQuint);
            }
        }

        protected override void Update()
        {
            base.Update();

            // Boundaries are snapped in screen space, so follow DrawWidth changes immediately and re-snap once
            // screen position settles after a pop-in/pop-out scale animation or window resize (not every animated frame).
            float drawWidth = DrawWidth;
            float screenX = ScreenSpaceDrawQuad.TopLeft.X;

            bool widthChanged = Math.Abs(drawWidth - lastLayoutWidth) > 0.001f;
            bool screenSettled = !float.IsNaN(lastFrameScreenX)
                                 && Math.Abs(screenX - lastFrameScreenX) <= 0.001f
                                 && Math.Abs(screenX - lastLayoutScreenX) > 0.001f;
            lastFrameScreenX = screenX;

            if (widthChanged || screenSettled)
                updateRangeLayout();
        }

        private void updateRangeLayout()
        {
            float w = DrawWidth;
            if (w <= 0)
                return;

            var screenQuad = ScreenSpaceDrawQuad;
            float screenX = screenQuad.TopLeft.X;
            float scale = screenQuad.Width > 0 ? screenQuad.Width / w : 1;

            lastLayoutWidth = w;
            lastLayoutScreenX = screenX;

            double span = Math.Max(1e-6, viewEndMs - viewStartMs);

            if (parts.Count == 0)
            {
                float x0 = (float)((startMs - viewStartMs) / span);
                float x1 = (float)((endMs - viewStartMs) / span);
                leftPx = Math.Clamp((MathF.Round(screenX + x0 * w * scale) - screenX) / scale, 0, w);
                rightPx = Math.Clamp((MathF.Round(screenX + x1 * w * scale) - screenX) / scale, leftPx, w);
                firstLeftPx = leftPx;
                lastRightPx = rightPx;

                dimLeft.X = 0;
                dimLeft.Width = firstLeftPx;
                dimRight.X = lastRightPx;
                dimRight.Width = Math.Max(0, w - lastRightPx);

                startEdge.X = leftPx;
                endEdge.X = rightPx;
                startEdge.Alpha = startMs >= viewStartMs && startMs <= viewEndMs ? 1 : 0;
                endEdge.Alpha = endMs >= viewStartMs && endMs <= viewEndMs ? 1 : 0;

                bool sectionVisible = endMs >= viewStartMs && startMs <= viewEndMs;
                selectionBand.X = leftPx;
                selectionBand.Width = sectionVisible ? Math.Max(2f, rightPx - leftPx) : 0;

                clearInactivePartVisuals();
                difficultyGraph.SetSelection(leftPx / w, rightPx / w);
                updateCreatePartPreviewLayout(w, screenX, scale, span);
                updatePlayheadLayout();
                return;
            }

            int count = parts.Count;
            int inactiveSlot = 0;

            for (int i = 0; i < count; i++)
            {
                var part = parts[i];
                float x0 = (float)((part.StartTime - viewStartMs) / span);
                float x1 = (float)((part.EndTime - viewStartMs) / span);

                // Snap both boundaries to whole screen pixels (the timeline itself usually sits at a fractional screen position),
                // so the dims end on the exact pixel where the inside-drawn edge lines start and no pixel is shared between them.
                float px0 = Math.Clamp((MathF.Round(screenX + x0 * w * scale) - screenX) / scale, 0, w);
                float px1 = Math.Clamp((MathF.Round(screenX + x1 * w * scale) - screenX) / scale, px0, w);

                partNormStarts[i] = px0 / w;
                partNormEnds[i] = px1 / w;

                if (i == 0)
                    firstLeftPx = px0;
                if (i == count - 1)
                    lastRightPx = px1;

                bool partVisible = part.EndTime >= viewStartMs && part.StartTime <= viewEndMs;
                bool startVisible = part.StartTime >= viewStartMs && part.StartTime <= viewEndMs;
                bool endVisible = part.EndTime >= viewStartMs && part.EndTime <= viewEndMs;

                if (i == activePartIndex)
                {
                    leftPx = px0;
                    rightPx = px1;

                    startEdge.X = leftPx;
                    endEdge.X = rightPx;
                    startEdge.Alpha = startVisible ? 1 : 0;
                    endEdge.Alpha = endVisible ? 1 : 0;

                    selectionBand.X = leftPx;
                    selectionBand.Width = partVisible ? Math.Max(2f, rightPx - leftPx) : 0;
                }
                else if (inactiveSlot < ModPractice.MAX_PARTS)
                {
                    var band = inactiveBands[inactiveSlot];
                    var overlay = inactiveOverlays[inactiveSlot];

                    if (partVisible)
                    {
                        band.X = px0;
                        band.Width = Math.Max(2f, px1 - px0);
                        band.Alpha = 1;
                        overlay.UpdateLayout(px0, px1, startVisible, endVisible, part.LoopCount);
                    }
                    else
                    {
                        band.Alpha = 0;
                        overlay.Alpha = 0;
                    }

                    inactiveSlot++;
                }
            }

            for (int i = inactiveSlot; i < ModPractice.MAX_PARTS; i++)
            {
                inactiveBands[i].Alpha = 0;
                inactiveOverlays[i].Alpha = 0;
            }

            dimLeft.X = 0;
            dimLeft.Width = firstLeftPx;

            dimRight.X = lastRightPx;
            dimRight.Width = Math.Max(0, w - lastRightPx);

            for (int i = 0; i < gapDims.Length; i++)
            {
                if (i < count - 1)
                {
                    float gStart = partNormEnds[i] * w;
                    float gEnd = partNormStarts[i + 1] * w;
                    float gWidth = Math.Max(0, gEnd - gStart);

                    if (gWidth > 0.5f)
                    {
                        gapDims[i].X = gStart;
                        gapDims[i].Width = gWidth;
                        gapDims[i].Alpha = 1;
                    }
                    else
                    {
                        gapDims[i].Alpha = 0;
                    }
                }
                else
                {
                    gapDims[i].Alpha = 0;
                }
            }

            difficultyGraph.SetParts(partNormStarts, partNormEnds, count, activePartIndex);
            updateCreatePartPreviewLayout(w, screenX, scale, span);
            updatePlayheadLayout();
        }

        private void updateCreatePartPreviewLayout(float w, float screenX, float scale, double span)
        {
            if (!createPartPreviewActive || w <= 0)
            {
                createPreviewBand.Alpha = 0;
                createPreviewStartEdge.Alpha = 0;
                createPreviewEndEdge.Alpha = 0;
                return;
            }

            float x0 = (float)((createPartPreviewStartMs - viewStartMs) / span);
            float x1 = (float)((createPartPreviewEndMs - viewStartMs) / span);
            float px0 = Math.Clamp((MathF.Round(screenX + x0 * w * scale) - screenX) / scale, 0, w);
            float px1 = Math.Clamp((MathF.Round(screenX + x1 * w * scale) - screenX) / scale, px0, w);

            bool visible = createPartPreviewEndMs >= viewStartMs && createPartPreviewStartMs <= viewEndMs && px1 > px0;
            if (!visible)
            {
                createPreviewBand.Alpha = 0;
                createPreviewStartEdge.Alpha = 0;
                createPreviewEndEdge.Alpha = 0;
                return;
            }

            Color4 baseColour = createPartPreviewValid ? colourProvider.Highlight1 : colours.Red;
            createPreviewBand.Colour = baseColour.Opacity(createPartPreviewValid ? 0.14f : 0.16f);
            createPreviewStartEdge.Colour = baseColour.Opacity(0.65f);
            createPreviewEndEdge.Colour = baseColour.Opacity(0.65f);

            createPreviewBand.X = px0;
            createPreviewBand.Width = Math.Max(2f, px1 - px0);
            createPreviewBand.Alpha = 1;

            createPreviewStartEdge.X = px0;
            createPreviewStartEdge.Alpha = createPartPreviewStartMs >= viewStartMs && createPartPreviewStartMs <= viewEndMs ? 1 : 0;

            createPreviewEndEdge.X = px1;
            createPreviewEndEdge.Alpha = createPartPreviewEndMs >= viewStartMs && createPartPreviewEndMs <= viewEndMs ? 1 : 0;
        }

        /// <param name="ms">The playhead time.</param>
        /// <param name="follow">While zoomed in, scroll the view when the playhead leaves it (used while the preview plays).</param>
        public void SetPlayhead(double ms, bool follow = false)
        {
            playheadMs = double.IsFinite(ms) ? Math.Clamp(ms, 0, totalLengthMs) : startMs;

            if (follow && IsZoomed && (playheadMs < viewStartMs || playheadMs > viewEndMs))
            {
                double span = viewEndMs - viewStartMs;
                SetView(playheadMs - span * follow_lead_fraction, playheadMs + span * (1 - follow_lead_fraction));
                return;
            }

            updatePlayheadLayout();
        }

        private void updatePlayheadLayout()
        {
            playheadMarker.X = msToLocal(playheadMs);
            playheadMarker.Alpha = playheadMs >= viewStartMs && playheadMs <= viewEndMs ? 1 : 0;
        }

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
        {
            var rect = DrawRectangle.Inflate(new MarginPadding { Horizontal = input_overflow_x, Vertical = input_overflow_y });
            return rect.Contains(ToLocalSpace(screenSpacePos));
        }

        protected override bool OnHover(HoverEvent e)
        {
            updateHover(e.MousePosition);
            return base.OnHover(e);
        }

        protected override bool OnMouseMove(MouseMoveEvent e)
        {
            updateHover(e.MousePosition);
            return base.OnMouseMove(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            base.OnHoverLost(e);

            if (activeDragMode != DragMode.ScrubPlayhead)
                setPlayheadHovered(false);

            if (activeDragMode is not (DragMode.ResizeStart or DragMode.ResizeEnd))
                setHoveredEdge(0);
        }

        private DragMode hitTestHandle(Vector2 localPos)
        {
            float w = Math.Max(1, DrawWidth);
            float clampedX = Math.Clamp(localPos.X, 0, w);

            float playheadPx = msToLocal(playheadMs);
            float startPx = msToLocal(startMs);
            float endPx = msToLocal(endMs);

            float dPlayhead = Math.Abs(clampedX - playheadPx);
            float dStart = Math.Abs(clampedX - startPx);
            float dEnd = Math.Abs(clampedX - endPx);

            bool inPlayheadTriangle = (localPos.Y <= playhead_cap_band_px || localPos.Y >= DrawHeight - playhead_cap_band_px)
                                      && dPlayhead <= playhead_cap_half_width_px;

            if (inPlayheadTriangle)
                return DragMode.ScrubPlayhead;

            if (dStart <= edge_grab_px && dStart <= dEnd)
                return DragMode.ResizeStart;
            if (dEnd <= edge_grab_px)
                return DragMode.ResizeEnd;
            if (dPlayhead <= playhead_grab_px)
                return DragMode.ScrubPlayhead;

            return DragMode.None;
        }

        private void updateHover(Vector2 localPos)
        {
            if (activeDragMode == DragMode.ScrubPlayhead)
            {
                setPlayheadHovered(true);
                setHoveredEdge(0);
                return;
            }

            if (activeDragMode == DragMode.ResizeStart)
            {
                setPlayheadHovered(false);
                setHoveredEdge(1);
                return;
            }

            if (activeDragMode == DragMode.ResizeEnd)
            {
                setPlayheadHovered(false);
                setHoveredEdge(2);
                return;
            }

            switch (hitTestHandle(localPos))
            {
                case DragMode.ScrubPlayhead:
                    setPlayheadHovered(true);
                    setHoveredEdge(0);
                    break;

                case DragMode.ResizeStart:
                    setPlayheadHovered(false);
                    setHoveredEdge(1);
                    break;

                case DragMode.ResizeEnd:
                    setPlayheadHovered(false);
                    setHoveredEdge(2);
                    break;

                default:
                    setPlayheadHovered(false);
                    setHoveredEdge(0);
                    break;
            }
        }

        private void setPlayheadHovered(bool hovered)
        {
            if (playheadHovered == hovered)
                return;

            playheadHovered = hovered;
            playheadMarker.FadeColour(hovered ? colourProvider.Highlight1.Lighten(0.4f) : colourProvider.Highlight1, 100, Easing.OutQuint);
            playheadMarker.ResizeWidthTo(hovered ? playhead_hover_width : playhead_default_width, 100, Easing.OutQuint);
        }

        private void setHoveredEdge(int edge)
        {
            if (hoveredEdge == edge)
                return;

            hoveredEdge = edge;
            startEdge.FadeColour(edge == 1 ? colourProvider.Highlight1 : colourProvider.Highlight1.Opacity(0.75f), 100, Easing.OutQuint);
            startEdge.ResizeWidthTo(edge == 1 ? 3f : 2f, 100, Easing.OutQuint);
            endEdge.FadeColour(edge == 2 ? colourProvider.Highlight1 : colourProvider.Highlight1.Opacity(0.75f), 100, Easing.OutQuint);
            endEdge.ResizeWidthTo(edge == 2 ? 3f : 2f, 100, Easing.OutQuint);
        }

        public MenuItem[]? ContextMenuItems
        {
            get
            {
                if (parts.Count == 0)
                    return null;

                var input = GetContainingInputManager();
                if (input == null)
                    return null;

                Vector2 localPos = ToLocalSpace(input.CurrentState.Mouse.Position);
                float w = Math.Max(1, DrawWidth);
                if (localPos.X < -input_overflow_x || localPos.X > w + input_overflow_x)
                    return null;

                float clampedX = Math.Clamp(localPos.X, 0, w);
                int idx = findPartAt(localToMs(clampedX));
                if (idx < 0 || idx >= parts.Count)
                    return null;

                int targetIndex = idx;
                var blendItem = new ToggleMenuItem(@"Try to blend the seam", MenuItemType.Standard, enabled => OnPartBlendSeamChanged?.Invoke(targetIndex, enabled))
                {
                    State = { Value = parts[targetIndex].BlendSeam },
                };

                if (parts.Count > 1)
                {
                    return new MenuItem[]
                    {
                        blendItem,
                        new OsuMenuItem(@"Remove part", MenuItemType.Destructive, () => OnPartRemoved?.Invoke(targetIndex)),
                    };
                }

                return new MenuItem[]
                {
                    blendItem,
                };
            }
        }

        private int findPartAt(double ms)
        {
            // Prefer the active part when clicking an exact touching boundary between two parts.
            if (activePartIndex >= 0 && activePartIndex < parts.Count)
            {
                var active = parts[activePartIndex];
                if (ms >= active.StartTime && ms <= active.EndTime)
                    return activePartIndex;
            }

            for (int i = 0; i < parts.Count; i++)
            {
                if (ms >= parts[i].StartTime && ms < parts[i].EndTime)
                    return i;
            }

            for (int i = 0; i < parts.Count; i++)
            {
                if (ms >= parts[i].StartTime && ms <= parts[i].EndTime)
                    return i;
            }

            return -1;
        }

        private int findInactivePartAt(double ms)
        {
            for (int i = 0; i < parts.Count; i++)
            {
                if (i == activePartIndex)
                    continue;

                if (ms >= parts[i].StartTime && ms <= parts[i].EndTime)
                    return i;
            }

            return -1;
        }

        private void computeEmptyGapBoundsIgnoringActive(double anchorMs, out double gapMin, out double gapMax)
        {
            gapMin = 0;
            gapMax = totalLengthMs;

            for (int i = 0; i < parts.Count; i++)
            {
                if (i == activePartIndex)
                    continue;

                if (parts[i].EndTime <= anchorMs)
                    gapMin = Math.Max(gapMin, parts[i].EndTime);
                if (parts[i].StartTime >= anchorMs)
                    gapMax = Math.Min(gapMax, parts[i].StartTime);
            }
        }

        /// <summary>
        /// Snapped range of a new part, clamped to the empty gap around the anchor so it stops at neighbouring parts instead of overlapping them.
        /// </summary>
        private void getCreatePartRange(double anchorMs, double currentMs, bool snapToBar, out double s, out double en)
        {
            double gapMin = 0;
            double gapMax = totalLengthMs;

            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i].EndTime <= anchorMs)
                    gapMin = Math.Max(gapMin, parts[i].EndTime);
                if (parts[i].StartTime >= anchorMs)
                    gapMax = Math.Min(gapMax, parts[i].StartTime);
            }

            double a = Math.Clamp(applySnap(anchorMs, snapToBar), gapMin, gapMax);
            double b = Math.Clamp(applySnap(currentMs, snapToBar), gapMin, gapMax);
            s = Math.Min(a, b);
            en = Math.Max(a, b);
        }

        private void updateCreatePartPreview(double anchorMs, double currentMs, bool snapToBar)
        {
            getCreatePartRange(anchorMs, currentMs, snapToBar, out double s, out double en);

            createPartPreviewActive = true;
            createPartPreviewStartMs = s;
            createPartPreviewEndMs = en;
            createPartPreviewValid = en - s >= min_section_ms
                                     && parts.Count < ModPractice.MAX_PARTS;

            float w = DrawWidth;
            if (w > 0)
            {
                var screenQuad = ScreenSpaceDrawQuad;
                float screenX = screenQuad.TopLeft.X;
                float scale = screenQuad.Width > 0 ? screenQuad.Width / w : 1;
                double span = Math.Max(1e-6, viewEndMs - viewStartMs);
                updateCreatePartPreviewLayout(w, screenX, scale, span);
            }
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            if (e.Button != MouseButton.Left)
                return false;

            float w = Math.Max(1, DrawWidth);
            float localX = Math.Clamp(e.MousePosition.X, 0, w);
            double ms = localToMs(localX);

            float startPx = msToLocal(startMs);
            float endPx = msToLocal(endMs);

            didDrag = false;
            pendingCtrlCreate = false;
            pendingKiaiIndex = -1;
            pendingInactivePartIndex = -1;

            if (e.AltPressed)
            {
                pendingDragMode = DragMode.ScrubPlayhead;
                setPlayheadHovered(true);
                setHoveredEdge(0);
                return true;
            }

            if (e.ControlPressed)
            {
                pendingCtrlCreate = true;
                pendingKiaiIndex = findKiaiAt(e.ScreenSpaceMousePosition);

                if (parts.Count < ModPractice.MAX_PARTS && findPartAt(ms) < 0)
                {
                    pendingDragMode = DragMode.CreatePart;
                    newSelectionAnchorMs = ms;
                }
                else
                {
                    pendingDragMode = DragMode.None;
                }

                return true;
            }

            DragMode handleHit = hitTestHandle(e.MousePosition);

            if (handleHit == DragMode.ScrubPlayhead)
            {
                pendingDragMode = DragMode.ScrubPlayhead;
                pendingInactivePartIndex = findInactivePartAt(ms);
                setPlayheadHovered(true);
                setHoveredEdge(0);
            }
            else if (handleHit == DragMode.ResizeStart)
            {
                pendingDragMode = DragMode.ResizeStart;
                setPlayheadHovered(false);
                setHoveredEdge(1);
            }
            else if (handleHit == DragMode.ResizeEnd)
            {
                pendingDragMode = DragMode.ResizeEnd;
                setPlayheadHovered(false);
                setHoveredEdge(2);
            }
            else if (localX > startPx && localX < endPx)
            {
                pendingDragMode = DragMode.MoveSelection;
                moveOffsetMs = ms - startMs;
                moveSpanMs = Math.Max(min_section_ms, endMs - startMs);
                pendingKiaiIndex = findClickableKiaiAt(e.ScreenSpaceMousePosition);
            }
            else
            {
                int inactiveIdx = findInactivePartAt(ms);

                if (inactiveIdx >= 0)
                {
                    pendingDragMode = DragMode.None;
                    pendingInactivePartIndex = inactiveIdx;
                }
                else
                {
                    computeEmptyGapBoundsIgnoringActive(ms, out newSelectionMinBoundMs, out newSelectionMaxBoundMs);
                    pendingDragMode = newSelectionMaxBoundMs - newSelectionMinBoundMs >= min_section_ms
                        ? DragMode.NewSelection
                        : DragMode.None;
                    newSelectionAnchorMs = ms;
                    pendingKiaiIndex = findClickableKiaiAt(e.ScreenSpaceMousePosition);
                }
            }

            return true;
        }

        protected override bool OnDragStart(DragStartEvent e)
        {
            if (e.Button != MouseButton.Left || pendingDragMode == DragMode.None)
                return false;

            activeDragMode = pendingDragMode;
            didDrag = true;

            if (activeDragMode == DragMode.ScrubPlayhead)
            {
                setPlayheadHovered(true);
                setHoveredEdge(0);
                OnScrubStarted?.Invoke();

                OnScrubbed?.Invoke(localToMs(e.MousePosition.X));
            }
            else if (activeDragMode == DragMode.CreatePart)
            {
                updateCreatePartPreview(newSelectionAnchorMs, localToMs(e.MousePosition.X), e.ShiftPressed);
            }

            return true;
        }

        protected override void OnDrag(DragEvent e)
        {
            if (activeDragMode == DragMode.None)
                return;

            double ms = localToMs(e.MousePosition.X);
            bool snapToBar = e.ShiftPressed;

            switch (activeDragMode)
            {
                case DragMode.ScrubPlayhead:
                    OnScrubbed?.Invoke(ms);
                    break;

                case DragMode.ResizeStart:
                {
                    double minBound = activeMinBoundMs;
                    double s = applySnap(ms, snapToBar);
                    s = Math.Clamp(s, minBound, Math.Max(minBound, endMs - min_section_ms));
                    OnRangeChanged?.Invoke(s, endMs, RangeChangeKind.ResizeStart);
                    break;
                }

                case DragMode.ResizeEnd:
                {
                    double maxBound = activeMaxBoundMs;
                    double en = applySnap(ms, snapToBar);
                    en = Math.Clamp(en, Math.Min(maxBound, startMs + min_section_ms), maxBound);
                    OnRangeChanged?.Invoke(startMs, en, RangeChangeKind.ResizeEnd);
                    break;
                }

                case DragMode.MoveSelection:
                {
                    double minBound = activeMinBoundMs;
                    double maxBound = activeMaxBoundMs;
                    double span = Math.Min(moveSpanMs, Math.Max(min_section_ms, maxBound - minBound));
                    double maxStart = Math.Max(minBound, maxBound - span);
                    double rawStart = Math.Clamp(ms - moveOffsetMs, minBound, maxStart);
                    double s = applySnap(rawStart, snapToBar);
                    s = Math.Clamp(s, minBound, maxStart);
                    double en = Math.Clamp(s + span, Math.Min(maxBound, s + min_section_ms), maxBound);
                    OnRangeChanged?.Invoke(s, en, RangeChangeKind.MoveSelection);
                    break;
                }

                case DragMode.NewSelection:
                {
                    double minBound = newSelectionMinBoundMs;
                    double maxBound = newSelectionMaxBoundMs;
                    double a = Math.Clamp(applySnap(newSelectionAnchorMs, snapToBar), minBound, maxBound);
                    double b = Math.Clamp(applySnap(ms, snapToBar), minBound, maxBound);
                    double s = Math.Min(a, b);
                    double en = Math.Max(a, b);

                    if (en - s < min_section_ms)
                    {
                        en = Math.Min(maxBound, s + min_section_ms);
                        if (en - s < min_section_ms)
                            s = Math.Max(minBound, en - min_section_ms);
                    }

                    OnRangeChanged?.Invoke(s, en, RangeChangeKind.NewSelection);
                    break;
                }

                case DragMode.CreatePart:
                    updateCreatePartPreview(newSelectionAnchorMs, ms, snapToBar);
                    break;
            }
        }

        protected override void OnDragEnd(DragEndEvent e)
        {
            if (activeDragMode == DragMode.ScrubPlayhead)
            {
                double ms = localToMs(e.MousePosition.X);
                activeDragMode = DragMode.None;
                pendingDragMode = DragMode.None;
                OnScrubEnded?.Invoke(ms);
                updateHover(e.MousePosition);
            }
            else if (activeDragMode == DragMode.CreatePart)
            {
                getCreatePartRange(newSelectionAnchorMs, localToMs(e.MousePosition.X), e.ShiftPressed, out double s, out double en);
                bool valid = en - s >= min_section_ms
                             && parts.Count < ModPractice.MAX_PARTS;

                clearCreatePartPreview();
                activeDragMode = DragMode.None;
                pendingDragMode = DragMode.None;

                if (valid)
                    OnPartCreated?.Invoke(s, en);

                updateHover(e.MousePosition);
            }
            else if (activeDragMode != DragMode.None)
            {
                RangeChangeKind kind = activeDragMode switch
                {
                    DragMode.ResizeStart => RangeChangeKind.ResizeStart,
                    DragMode.ResizeEnd => RangeChangeKind.ResizeEnd,
                    DragMode.MoveSelection => RangeChangeKind.MoveSelection,
                    _ => RangeChangeKind.NewSelection,
                };
                activeDragMode = DragMode.None;
                pendingDragMode = DragMode.None;
                setHoveredEdge(0);
                OnRangeCommitted?.Invoke(startMs, endMs, kind);
                updateHover(e.MousePosition);
            }
        }

        protected override void OnMouseUp(MouseUpEvent e)
        {
            if (e.Button == MouseButton.Left && !didDrag)
            {
                double clickMs = localToMs(e.MousePosition.X);

                if (pendingCtrlCreate)
                {
                    if (pendingKiaiIndex >= 0 && pendingKiaiIndex < kiaiList.Count)
                    {
                        var (kStart, kEnd) = kiaiList[pendingKiaiIndex];
                        OnPartCreated?.Invoke(kStart, kEnd);
                    }
                }
                else if (pendingInactivePartIndex >= 0 && pendingInactivePartIndex < parts.Count && pendingInactivePartIndex != activePartIndex)
                {
                    OnPartActivated?.Invoke(pendingInactivePartIndex, clickMs);
                }
                else if (pendingKiaiIndex >= 0 && pendingKiaiIndex < kiaiList.Count)
                {
                    var (kStart, kEnd) = kiaiList[pendingKiaiIndex];
                    OnKiaiSelected?.Invoke(kStart, kEnd);
                }
                else
                {
                    OnSeekRequested?.Invoke(clickMs);
                }
            }

            didDrag = false;
            pendingCtrlCreate = false;
            pendingDragMode = DragMode.None;
            pendingKiaiIndex = -1;
            pendingInactivePartIndex = -1;
        }

        protected override bool OnScroll(ScrollEvent e)
        {
            if (activeDragMode != DragMode.None || DrawWidth <= 0)
                return true;

            double span = viewEndMs - viewStartMs;
            bool horizontal = Math.Abs(e.ScrollDelta.X) > Math.Abs(e.ScrollDelta.Y);

            if (e.ShiftPressed || horizontal)
            {
                // Positive deltas scroll towards the start on both axes, like ScrollContainer.
                float delta = horizontal ? e.ScrollDelta.X : e.ScrollDelta.Y;
                double pan = -delta * span * wheel_pan_fraction;
                SetView(viewStartMs + pan, viewEndMs + pan);
            }
            else
            {
                float anchor = Math.Clamp(e.MousePosition.X / DrawWidth, 0, 1);
                double anchorMs = viewStartMs + anchor * span;
                double newSpan = span * Math.Pow(wheel_zoom_step, -e.ScrollDelta.Y);
                newSpan = Math.Clamp(newSpan, Math.Min(MIN_VISIBLE_MS, totalLengthMs), totalLengthMs);
                SetView(anchorMs - anchor * newSpan, anchorMs + (1 - anchor) * newSpan);
            }

            updateHover(e.MousePosition);
            return true;
        }

        private double applySnap(double ms, bool snapToBar)
        {
            if (!snapToBar)
                return Math.Clamp(Math.Round(ms), 0, totalLengthMs);

            int barCount = DifficultyBarCount;
            double step = (viewEndMs - viewStartMs) / barCount;

            if (step <= 0 || !double.IsFinite(step))
                return Math.Clamp(Math.Round(ms), 0, totalLengthMs);

            // Snap to the visible bars, which get finer when zoomed in.
            double snapped = viewStartMs + Math.Round((ms - viewStartMs) / step) * step;
            return Math.Clamp(snapped, 0, totalLengthMs);
        }

        private int findKiaiAt(Vector2 screenSpacePos)
        {
            int count = Math.Min(kiaiList.Count, kiaiContainer.Count);

            for (int i = 0; i < count; i++)
            {
                if (kiaiContainer[i].ReceivePositionalInputAt(screenSpacePos))
                    return i;
            }

            return -1;
        }

        private int findClickableKiaiAt(Vector2 screenSpacePos)
        {
            int count = Math.Min(kiaiList.Count, kiaiContainer.Count);

            for (int i = 0; i < count; i++)
            {
                if (!kiaiContainer[i].ReceivePositionalInputAt(screenSpacePos))
                    continue;

                var (kStart, kEnd) = kiaiList[i];
                if (Math.Abs(kStart - startMs) <= 0.5 && Math.Abs(kEnd - endMs) <= 0.5)
                    continue;

                return i;
            }

            return -1;
        }

        internal sealed partial class KiaiPillDrawable : CompositeDrawable, IHasTooltip
        {
            private readonly FastCircle pill;
            private readonly Color4 baseColour;

            public LocalisableString TooltipText { get; }

            public KiaiPillDrawable(double startMs, double endMs, Color4 colour)
            {
                baseColour = colour;
                TooltipText = $@"{startMs.ToEditorFormattedString()} - {endMs.ToEditorFormattedString()} kiai time (click to select, Ctrl+click to add part)";

                RelativePositionAxes = Axes.X;
                RelativeSizeAxes = Axes.Both;
                Anchor = Anchor.CentreLeft;
                Origin = Anchor.CentreLeft;
                Height = 0.2f;

                InternalChild = pill = new FastCircle
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colour,
                };
            }

            protected override bool OnHover(HoverEvent e)
            {
                pill.FadeColour(baseColour.Lighten(0.2f), 120, Easing.OutQuint);
                return false;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                pill.FadeColour(baseColour, 120, Easing.OutQuint);
                base.OnHoverLost(e);
            }
        }

        internal sealed partial class InactivePartOverlay : CompositeDrawable
        {
            private readonly Box leftEdge;
            private readonly Box rightEdge;
            private readonly OsuSpriteText loopLabel;
            private int cachedLoopCount = -1;
            private float currentSpanWidth;

            public string LoopLabelText => loopLabel.Text.ToString();
            public bool IsLoopLabelVisible => Alpha > 0 && loopLabel.Alpha > 0;

            public InactivePartOverlay(Color4 edgeColour, Color4 labelColour)
            {
                Anchor = Anchor.TopLeft;
                Origin = Anchor.TopLeft;
                RelativeSizeAxes = Axes.Y;
                Alpha = 0;

                InternalChildren = new Drawable[]
                {
                    leftEdge = new Box
                    {
                        Anchor = Anchor.TopLeft,
                        Origin = Anchor.TopLeft,
                        RelativeSizeAxes = Axes.Y,
                        Width = 2,
                        Colour = edgeColour,
                    },
                    rightEdge = new Box
                    {
                        Anchor = Anchor.TopRight,
                        Origin = Anchor.TopRight,
                        RelativeSizeAxes = Axes.Y,
                        Width = 2,
                        Colour = edgeColour,
                    },
                    loopLabel = new OsuSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Y = 2,
                        Font = OsuFont.Torus.With(size: 11, weight: FontWeight.SemiBold),
                        Colour = labelColour,
                    },
                };
            }

            public void UpdateLayout(float x0, float x1, bool startVisible, bool endVisible, int loops)
            {
                currentSpanWidth = Math.Max(0f, x1 - x0);
                X = x0;
                Width = Math.Max(2f, currentSpanWidth);
                leftEdge.Alpha = startVisible ? 1 : 0;
                rightEdge.Alpha = endVisible ? 1 : 0;

                if (loops != cachedLoopCount)
                {
                    cachedLoopCount = loops;
                    loopLabel.Text = $@"×{loops}";
                }

                updateLabelVisibility();
                Alpha = 1;
            }

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                if (Alpha > 0)
                    updateLabelVisibility();
            }

            private void updateLabelVisibility()
            {
                float minWidth = Math.Max(loopLabel.DrawWidth, 14f) + 8f;
                loopLabel.Alpha = currentSpanWidth >= minWidth ? 1 : 0;
            }
        }

        /// <summary>
        /// Single-DrawNode bottom-anchored bar graph encoding normalised strain [0..1] as bar height,
        /// tinted muted outside parts, faded mint inside inactive parts, and full mint inside the active part.
        /// </summary>
        private sealed partial class PracticeDifficultyGraph : Drawable
        {
            private const float min_bar_height_ratio = 0.06f;
            private const float max_bar_height_ratio = 0.94f;

            private readonly Color4 unselectedColour;
            private readonly Color4 selectedColour;
            private readonly Color4 inactiveSelectedColour;

            private float[]? values;
            private long valuesVersion;
            private readonly float[] partStarts = new float[ModPractice.MAX_PARTS];
            private readonly float[] partEnds = new float[ModPractice.MAX_PARTS];
            private int partCount = 1;
            private int activePartIndex;
            private long partsVersion;

            public int BarCount => values?.Length ?? 0;
            internal long ValuesVersion => valuesVersion;

            private Texture texture = null!;
            private IShader shader = null!;

            public PracticeDifficultyGraph(Color4 unselectedColour, Color4 selectedColour, Color4 inactiveSelectedColour)
            {
                this.unselectedColour = unselectedColour;
                this.selectedColour = selectedColour;
                this.inactiveSelectedColour = inactiveSelectedColour;
                partStarts[0] = 0f;
                partEnds[0] = 1f;
            }

            [BackgroundDependencyLoader]
            private void load(IRenderer renderer, ShaderManager shaders)
            {
                texture = renderer.WhitePixel;
                shader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, FragmentShaderDescriptor.TEXTURE);
            }

            public void SetValues(float[]? newValues)
            {
                values = newValues;
                valuesVersion++;
                Invalidate(Invalidation.DrawNode);
            }

            public void SetSelection(float start, float end)
            {
                float clampedStart = Math.Clamp(start, 0f, 1f);
                float clampedEnd = Math.Clamp(end, clampedStart, 1f);

                if (partCount == 1
                    && activePartIndex == 0
                    && Math.Abs(clampedStart - partStarts[0]) <= 1e-5f
                    && Math.Abs(clampedEnd - partEnds[0]) <= 1e-5f)
                    return;

                partCount = 1;
                activePartIndex = 0;
                partStarts[0] = clampedStart;
                partEnds[0] = clampedEnd;
                partsVersion++;
                Invalidate(Invalidation.DrawNode);
            }

            public void SetParts(float[] starts, float[] ends, int count, int activeIndex)
            {
                int clampedCount = Math.Clamp(count, 0, ModPractice.MAX_PARTS);
                int clampedActive = clampedCount > 0 ? Math.Clamp(activeIndex, 0, clampedCount - 1) : 0;

                bool changed = clampedCount != partCount || clampedActive != activePartIndex;

                for (int i = 0; i < clampedCount; i++)
                {
                    float s = Math.Clamp(starts[i], 0f, 1f);
                    float e = Math.Clamp(ends[i], s, 1f);

                    if (!changed && (Math.Abs(s - partStarts[i]) > 1e-5f || Math.Abs(e - partEnds[i]) > 1e-5f))
                        changed = true;

                    partStarts[i] = s;
                    partEnds[i] = e;
                }

                if (!changed)
                    return;

                partCount = clampedCount;
                activePartIndex = clampedActive;
                partsVersion++;
                Invalidate(Invalidation.DrawNode);
            }

            protected override DrawNode CreateDrawNode() => new PracticeDifficultyGraphDrawNode(this);

            private sealed class PracticeDifficultyGraphDrawNode : DrawNode
            {
                public new PracticeDifficultyGraph Source => (PracticeDifficultyGraph)base.Source;

                private Texture texture = null!;
                private IShader shader = null!;
                private Vector2 drawSize;
                private Color4 unselectedColour;
                private Color4 selectedColour;
                private Color4 inactiveSelectedColour;

                private long lastPartsVersion = -1;
                private readonly float[] partStarts = new float[ModPractice.MAX_PARTS];
                private readonly float[] partEnds = new float[ModPractice.MAX_PARTS];
                private int partCount;
                private int activePartIndex;

                private long lastValuesVersion = -1;
                private float[] barValues = Array.Empty<float>();
                private int barCount;

                public PracticeDifficultyGraphDrawNode(PracticeDifficultyGraph source)
                    : base(source)
                {
                }

                public override void ApplyState()
                {
                    base.ApplyState();

                    texture = Source.texture;
                    shader = Source.shader;
                    drawSize = Source.DrawSize;
                    unselectedColour = Source.unselectedColour;
                    selectedColour = Source.selectedColour;
                    inactiveSelectedColour = Source.inactiveSelectedColour;

                    long pVer = Source.partsVersion;

                    if (pVer != lastPartsVersion)
                    {
                        lastPartsVersion = pVer;
                        partCount = Source.partCount;
                        activePartIndex = Source.activePartIndex;

                        for (int i = 0; i < partCount; i++)
                        {
                            partStarts[i] = Source.partStarts[i];
                            partEnds[i] = Source.partEnds[i];
                        }
                    }

                    long ver = Source.valuesVersion;

                    if (ver != lastValuesVersion)
                    {
                        lastValuesVersion = ver;
                        float[]? src = Source.values;

                        if (src == null || src.Length == 0)
                        {
                            barValues = Array.Empty<float>();
                            barCount = 0;
                        }
                        else
                        {
                            if (barValues.Length < src.Length)
                                barValues = new float[src.Length];

                            Array.Copy(src, barValues, src.Length);
                            barCount = src.Length;
                        }
                    }
                }

                protected override void Draw(IRenderer renderer)
                {
                    base.Draw(renderer);

                    if (barCount == 0 || drawSize.X <= 0 || drawSize.Y <= 0 || texture == null || shader == null)
                        return;

                    ColourInfo unselected = DrawColourInfo.Colour;
                    unselected.ApplyChild(unselectedColour);

                    ColourInfo selected = DrawColourInfo.Colour;
                    selected.ApplyChild(selectedColour);

                    ColourInfo inactiveSelected = DrawColourInfo.Colour;
                    inactiveSelected.ApplyChild(inactiveSelectedColour);

                    shader.Bind();

                    float width = drawSize.X;
                    float height = drawSize.Y;

                    Vector2 tl = Vector2Extensions.Transform(Vector2.Zero, DrawInfo.Matrix);
                    Vector2 tr = Vector2Extensions.Transform(new Vector2(width, 0), DrawInfo.Matrix);
                    Vector2 bl = Vector2Extensions.Transform(new Vector2(0, height), DrawInfo.Matrix);

                    bool axisAligned = Math.Abs(tr.Y - tl.Y) < 1e-3f
                                       && Math.Abs(bl.X - tl.X) < 1e-3f
                                       && tr.X > tl.X
                                       && bl.Y > tl.Y;

                    Span<float> pX0 = stackalloc float[ModPractice.MAX_PARTS];
                    Span<float> pX1 = stackalloc float[ModPractice.MAX_PARTS];

                    if (axisAligned)
                    {
                        int screenLeft = (int)MathF.Round(tl.X);
                        int screenRight = (int)MathF.Round(tr.X);
                        float screenTop = tl.Y;
                        float screenBottom = MathF.Round(bl.Y);
                        float screenHeight = Math.Max(0f, screenBottom - screenTop);

                        ComputeBarPixelMetrics(screenLeft, screenRight, barCount, out int gapPx, out int baseBarPx, out int remainder);

                        float screenSpan = tr.X - tl.X;

                        for (int p = 0; p < partCount; p++)
                        {
                            pX0[p] = MathF.Round(tl.X + partStarts[p] * screenSpan);
                            pX1[p] = MathF.Round(tl.X + partEnds[p] * screenSpan);
                        }

                        for (int i = 0; i < barCount; i++)
                        {
                            ComputeBarScreenBounds(screenLeft, barCount, gapPx, baseBarPx, remainder, i, out int ix0, out int ix1);
                            float px0 = ix0;
                            float px1 = ix1;

                            if (px1 <= px0)
                                continue;

                            float raw = barValues[i];
                            float v = float.IsFinite(raw) ? Math.Clamp(raw, 0f, 1f) : 0f;
                            float barHeight = MathF.Round(screenHeight * (min_bar_height_ratio + (max_bar_height_ratio - min_bar_height_ratio) * v));
                            float y0 = screenBottom - Math.Max(1f, barHeight);

                            float cursor = px0;

                            for (int p = 0; p < partCount && cursor < px1; p++)
                            {
                                float sx0 = pX0[p];
                                float sx1 = pX1[p];
                                if (sx1 <= cursor)
                                    continue;
                                if (sx0 >= px1)
                                    break;

                                if (sx0 > cursor)
                                {
                                    drawScreenBar(renderer, cursor, sx0, y0, screenBottom, unselected);
                                    cursor = sx0;
                                }

                                float segEnd = Math.Min(px1, sx1);

                                if (segEnd > cursor)
                                {
                                    drawScreenBar(renderer, cursor, segEnd, y0, screenBottom, p == activePartIndex ? selected : inactiveSelected);
                                    cursor = segEnd;
                                }
                            }

                            if (cursor < px1)
                                drawScreenBar(renderer, cursor, px1, y0, screenBottom, unselected);
                        }
                    }
                    else
                    {
                        float gap = barCount > 1 && width > barCount * 2f ? DIFFICULTY_BAR_GAP_PX : 0f;
                        float barWidth = (width - (barCount - 1) * gap) / barCount;
                        float stride = barWidth + gap;

                        for (int p = 0; p < partCount; p++)
                        {
                            pX0[p] = partStarts[p] * width;
                            pX1[p] = partEnds[p] * width;
                        }

                        for (int i = 0; i < barCount; i++)
                        {
                            float px0 = i * stride;
                            float px1 = px0 + barWidth;
                            float raw = barValues[i];
                            float v = float.IsFinite(raw) ? Math.Clamp(raw, 0f, 1f) : 0f;
                            float barHeight = height * (min_bar_height_ratio + (max_bar_height_ratio - min_bar_height_ratio) * v);
                            float y0 = height - barHeight;

                            float cursor = px0;

                            for (int p = 0; p < partCount && cursor < px1; p++)
                            {
                                float sx0 = pX0[p];
                                float sx1 = pX1[p];
                                if (sx1 <= cursor)
                                    continue;
                                if (sx0 >= px1)
                                    break;

                                if (sx0 > cursor)
                                {
                                    drawBar(renderer, cursor, sx0, y0, height, unselected);
                                    cursor = sx0;
                                }

                                float segEnd = Math.Min(px1, sx1);

                                if (segEnd > cursor)
                                {
                                    drawBar(renderer, cursor, segEnd, y0, height, p == activePartIndex ? selected : inactiveSelected);
                                    cursor = segEnd;
                                }
                            }

                            if (cursor < px1)
                                drawBar(renderer, cursor, px1, y0, height, unselected);
                        }
                    }

                    shader.Unbind();
                }

                private void drawScreenBar(IRenderer renderer, float x0, float x1, float y0, float y1, in ColourInfo colour)
                {
                    if (x1 <= x0 || y1 <= y0)
                        return;

                    renderer.DrawQuad(
                        texture,
                        new Quad(
                            new Vector2(x0, y0),
                            new Vector2(x1, y0),
                            new Vector2(x0, y1),
                            new Vector2(x1, y1)),
                        colour);
                }

                private void drawBar(IRenderer renderer, float x0, float x1, float y0, float y1, in ColourInfo colour)
                {
                    if (x1 <= x0 || y1 <= y0)
                        return;

                    renderer.DrawQuad(
                        texture,
                        new Quad(
                            Vector2Extensions.Transform(new Vector2(x0, y0), DrawInfo.Matrix),
                            Vector2Extensions.Transform(new Vector2(x1, y0), DrawInfo.Matrix),
                            Vector2Extensions.Transform(new Vector2(x0, y1), DrawInfo.Matrix),
                            Vector2Extensions.Transform(new Vector2(x1, y1), DrawInfo.Matrix)),
                        colour);
                }
            }
        }

        /// <summary>
        /// Single-DrawNode batched renderer for static timeline marks: center line with endpoints, breaks, timing points, bookmarks, and preview point.
        /// Replaces per-marker drawables while keeping pixel-snapped positions and FastCircle rounded caps across zoom levels.
        /// </summary>
        private sealed partial class PracticeStaticMarkers : Drawable
        {
            private readonly Color4 lineColour;
            private readonly Color4 breakColour;
            private readonly Color4 timingColour;
            private readonly Color4 bookmarkColour;
            private readonly Color4 previewColour;

            private float[] breakStarts = Array.Empty<float>();
            private float[] breakEnds = Array.Empty<float>();
            private int breakCount;

            private float[] timingNorms = Array.Empty<float>();
            private int timingCount;

            private float[] bookmarkNorms = Array.Empty<float>();
            private int bookmarkCount;

            private float previewNorm = -1f;
            private bool hasBeatmap;

            private float viewStartNorm;
            private float viewEndNorm = 1f;
            private long dataVersion;

            private Texture whitePixel = null!;
            private IShader textureShader = null!;
            private IShader fastCircleShader = null!;

            public PracticeStaticMarkers(Color4 lineColour, Color4 breakColour, Color4 timingColour, Color4 bookmarkColour, Color4 previewColour)
            {
                this.lineColour = lineColour;
                this.breakColour = breakColour;
                this.timingColour = timingColour;
                this.bookmarkColour = bookmarkColour;
                this.previewColour = previewColour;
            }

            [BackgroundDependencyLoader]
            private void load(IRenderer renderer, ShaderManager shaders)
            {
                whitePixel = renderer.WhitePixel;
                textureShader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, FragmentShaderDescriptor.TEXTURE);
                fastCircleShader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, @"FastCircle");
            }

            public void SetMarkers(
                double totalLengthMs,
                IReadOnlyList<BreakPeriod>? breaks,
                IReadOnlyList<double>? timingPointTimes,
                IReadOnlyList<double>? bookmarkTimes,
                int previewTime)
            {
                hasBeatmap = true;
                double invLen = 1.0 / Math.Max(1e-6, totalLengthMs);

                breakCount = 0;

                if (breaks != null && breaks.Count > 0)
                {
                    if (breakStarts.Length < breaks.Count)
                    {
                        breakStarts = new float[breaks.Count];
                        breakEnds = new float[breaks.Count];
                    }

                    for (int i = 0; i < breaks.Count; i++)
                    {
                        var br = breaks[i];
                        if (!double.IsFinite(br.StartTime) || !double.IsFinite(br.EndTime))
                            continue;

                        float x0 = (float)Math.Clamp(br.StartTime * invLen, 0, 1);
                        float x1 = (float)Math.Clamp(br.EndTime * invLen, x0, 1);
                        if (x1 <= x0)
                            continue;

                        breakStarts[breakCount] = x0;
                        breakEnds[breakCount] = x1;
                        breakCount++;
                    }
                }

                timingCount = 0;

                if (timingPointTimes != null && timingPointTimes.Count > 0)
                {
                    if (timingNorms.Length < timingPointTimes.Count)
                        timingNorms = new float[timingPointTimes.Count];

                    for (int i = 0; i < timingPointTimes.Count; i++)
                    {
                        if (!double.IsFinite(timingPointTimes[i]))
                            continue;

                        timingNorms[timingCount++] = (float)Math.Clamp(timingPointTimes[i] * invLen, 0, 1);
                    }
                }

                bookmarkCount = 0;

                if (bookmarkTimes != null && bookmarkTimes.Count > 0)
                {
                    if (bookmarkNorms.Length < bookmarkTimes.Count)
                        bookmarkNorms = new float[bookmarkTimes.Count];

                    for (int i = 0; i < bookmarkTimes.Count; i++)
                    {
                        if (!double.IsFinite(bookmarkTimes[i]))
                            continue;

                        bookmarkNorms[bookmarkCount++] = (float)Math.Clamp(bookmarkTimes[i] * invLen, 0, 1);
                    }
                }

                previewNorm = previewTime >= 0 && previewTime <= totalLengthMs
                    ? (float)(previewTime * invLen)
                    : -1f;

                dataVersion++;
                Invalidate(Invalidation.DrawNode);
            }

            public void SetView(float startNorm, float endNorm)
            {
                if (Math.Abs(startNorm - viewStartNorm) <= 1e-6f && Math.Abs(endNorm - viewEndNorm) <= 1e-6f)
                    return;

                viewStartNorm = startNorm;
                viewEndNorm = endNorm;
                Invalidate(Invalidation.DrawNode);
            }

            public void Clear()
            {
                hasBeatmap = false;
                breakStarts = Array.Empty<float>();
                breakEnds = Array.Empty<float>();
                breakCount = 0;
                timingNorms = Array.Empty<float>();
                timingCount = 0;
                bookmarkNorms = Array.Empty<float>();
                bookmarkCount = 0;
                previewNorm = -1f;
                dataVersion++;
                Invalidate(Invalidation.DrawNode);
            }

            protected override DrawNode CreateDrawNode() => new PracticeStaticMarkersDrawNode(this);

            private sealed class PracticeStaticMarkersDrawNode : DrawNode
            {
                public new PracticeStaticMarkers Source => (PracticeStaticMarkers)base.Source;

                private Texture whitePixel = null!;
                private IShader textureShader = null!;
                private IShader fastCircleShader = null!;
                private IVertexBatch<TexturedVertex2D>? circleBatch;

                private Vector2 drawSize;
                private float viewStartNorm;
                private float viewEndNorm;
                private bool hasBeatmap;

                private Color4 lineColour;
                private Color4 breakColour;
                private Color4 timingColour;
                private Color4 bookmarkColour;
                private Color4 previewColour;

                private long lastDataVersion = -1;
                private float[] breakStarts = Array.Empty<float>();
                private float[] breakEnds = Array.Empty<float>();
                private int breakCount;
                private float[] timingNorms = Array.Empty<float>();
                private int timingCount;
                private float[] bookmarkNorms = Array.Empty<float>();
                private int bookmarkCount;
                private float previewNorm = -1f;

                public PracticeStaticMarkersDrawNode(PracticeStaticMarkers source)
                    : base(source)
                {
                }

                public override void ApplyState()
                {
                    base.ApplyState();

                    whitePixel = Source.whitePixel;
                    textureShader = Source.textureShader;
                    fastCircleShader = Source.fastCircleShader;
                    drawSize = Source.DrawSize;
                    viewStartNorm = Source.viewStartNorm;
                    viewEndNorm = Source.viewEndNorm;
                    hasBeatmap = Source.hasBeatmap;
                    lineColour = Source.lineColour;
                    breakColour = Source.breakColour;
                    timingColour = Source.timingColour;
                    bookmarkColour = Source.bookmarkColour;
                    previewColour = Source.previewColour;

                    long ver = Source.dataVersion;

                    if (ver != lastDataVersion)
                    {
                        lastDataVersion = ver;
                        previewNorm = Source.previewNorm;

                        copyArray(Source.breakStarts, Source.breakCount, ref breakStarts, out breakCount);
                        copyArray(Source.breakEnds, Source.breakCount, ref breakEnds, out _);
                        copyArray(Source.timingNorms, Source.timingCount, ref timingNorms, out timingCount);
                        copyArray(Source.bookmarkNorms, Source.bookmarkCount, ref bookmarkNorms, out bookmarkCount);
                    }
                }

                private static void copyArray(float[] src, int count, ref float[] dst, out int dstCount)
                {
                    dstCount = count;

                    if (count <= 0)
                    {
                        dst = Array.Empty<float>();
                        return;
                    }

                    if (dst.Length < count)
                        dst = new float[count];

                    Array.Copy(src, dst, count);
                }

                protected override void Draw(IRenderer renderer)
                {
                    base.Draw(renderer);

                    if (!hasBeatmap || drawSize.X <= 0 || drawSize.Y <= 0 || whitePixel == null || textureShader == null || fastCircleShader == null)
                        return;

                    float width = drawSize.X;
                    float height = drawSize.Y;
                    float viewSpan = Math.Max(1e-6f, viewEndNorm - viewStartNorm);
                    float invSpan = 1f / viewSpan;

                    Vector2 tl = Vector2Extensions.Transform(Vector2.Zero, DrawInfo.Matrix);
                    Vector2 tr = Vector2Extensions.Transform(new Vector2(width, 0), DrawInfo.Matrix);
                    Vector2 bl = Vector2Extensions.Transform(new Vector2(0, height), DrawInfo.Matrix);

                    bool axisAligned = Math.Abs(tr.Y - tl.Y) < 1e-3f
                                       && Math.Abs(bl.X - tl.X) < 1e-3f
                                       && tr.X > tl.X
                                       && bl.Y > tl.Y;

                    float scaleX = axisAligned ? (tr.X - tl.X) / width : 1f;
                    float scaleY = axisAligned ? (bl.Y - tl.Y) / height : 1f;

                    // Pass 1: Axis-aligned flat quads (center line + breaks) using texture shader.
                    textureShader.Bind();

                    // Center line spanning [0, 1] in map space.
                    {
                        float lx0 = Math.Clamp((0f - viewStartNorm) * invSpan * width, 0f, width);
                        float lx1 = Math.Clamp((1f - viewStartNorm) * invSpan * width, 0f, width);

                        if (lx1 > lx0)
                        {
                            ColourInfo lineCol = DrawColourInfo.Colour;
                            lineCol.ApplyChild(lineColour);

                            float ly0 = height * 0.5f - 0.5f;
                            float ly1 = ly0 + 1f;

                            if (axisAligned)
                            {
                                float sx0 = MathF.Round(tl.X + lx0 * scaleX);
                                float sx1 = MathF.Round(tl.X + lx1 * scaleX);
                                float sy0 = tl.Y + ly0 * scaleY;
                                float sy1 = tl.Y + ly1 * scaleY;
                                drawScreenQuad(renderer, sx0, sx1, sy0, sy1, lineCol);
                            }
                            else
                            {
                                drawLocalQuad(renderer, lx0, lx1, ly0, ly1, lineCol);
                            }
                        }
                    }

                    // Breaks (full height grey translucent bands).
                    if (breakCount > 0)
                    {
                        ColourInfo breakCol = DrawColourInfo.Colour;
                        breakCol.ApplyChild(breakColour);

                        for (int i = 0; i < breakCount; i++)
                        {
                            float lx0 = Math.Clamp((breakStarts[i] - viewStartNorm) * invSpan * width, 0f, width);
                            float lx1 = Math.Clamp((breakEnds[i] - viewStartNorm) * invSpan * width, 0f, width);
                            if (lx1 <= lx0)
                                continue;

                            if (axisAligned)
                            {
                                float sx0 = MathF.Round(tl.X + lx0 * scaleX);
                                float sx1 = MathF.Round(tl.X + lx1 * scaleX);
                                drawScreenQuad(renderer, sx0, sx1, tl.Y, bl.Y, breakCol);
                            }
                            else
                            {
                                drawLocalQuad(renderer, lx0, lx1, 0f, height, breakCol);
                            }
                        }
                    }

                    textureShader.Unbind();

                    // Pass 2: Rounded FastCircle markers (endpoints, bookmarks, preview time dot, additive timing points).
                    circleBatch ??= renderer.CreateQuadBatch<TexturedVertex2D>(128, 16);
                    fastCircleShader.Bind();

                    // Endpoint circles (5x5 at t=0 and t=1, centre Y = 0.5 * H).
                    {
                        ColourInfo col = DrawColourInfo.Colour;
                        col.ApplyChild(lineColour);
                        Color4 srgb = col.TopLeft.SRGB;

                        float epX0 = (0f - viewStartNorm) * invSpan * width;
                        if (epX0 >= -3f && epX0 <= width + 3f)
                            addFastCircle(renderer, epX0, height * 0.5f, 5f, 5f, srgb, axisAligned, tl, scaleX, scaleY);

                        float epX1 = (1f - viewStartNorm) * invSpan * width;
                        if (epX1 >= -3f && epX1 <= width + 3f)
                            addFastCircle(renderer, epX1, height * 0.5f, 5f, 5f, srgb, axisAligned, tl, scaleX, scaleY);
                    }

                    // Bookmarks (width 4, height 0.16 * H, centre Y = 0.7 * H).
                    if (bookmarkCount > 0)
                    {
                        ColourInfo col = DrawColourInfo.Colour;
                        col.ApplyChild(bookmarkColour);
                        Color4 srgb = col.TopLeft.SRGB;

                        float markH = 0.16f * height;
                        float markY = 0.7f * height;

                        for (int i = 0; i < bookmarkCount; i++)
                        {
                            float cx = (bookmarkNorms[i] - viewStartNorm) * invSpan * width;
                            if (cx < -3f || cx > width + 3f)
                                continue;

                            addFastCircle(renderer, cx, markY, 4f, markH, srgb, axisAligned, tl, scaleX, scaleY);
                        }
                    }

                    // Preview time dot (5x5 at previewNorm, centre Y = 0.5 * H).
                    if (previewNorm >= 0f)
                    {
                        float cx = (previewNorm - viewStartNorm) * invSpan * width;

                        if (cx >= -3f && cx <= width + 3f)
                        {
                            ColourInfo col = DrawColourInfo.Colour;
                            col.ApplyChild(previewColour);
                            addFastCircle(renderer, cx, height * 0.5f, 5f, 5f, col.TopLeft.SRGB, axisAligned, tl, scaleX, scaleY);
                        }
                    }

                    circleBatch.Draw();

                    // Timing points (width 3.5, height 0.16 * H, centre Y = 0.14 * H, additive blending).
                    if (timingCount > 0)
                    {
                        renderer.SetBlend(BlendingParameters.Additive);

                        ColourInfo col = DrawColourInfo.Colour;
                        col.ApplyChild(timingColour);
                        Color4 srgb = col.TopLeft.SRGB;

                        float markH = 0.16f * height;
                        float markY = 0.14f * height;

                        for (int i = 0; i < timingCount; i++)
                        {
                            float cx = (timingNorms[i] - viewStartNorm) * invSpan * width;
                            if (cx < -3f || cx > width + 3f)
                                continue;

                            addFastCircle(renderer, cx, markY, 3.5f, markH, srgb, axisAligned, tl, scaleX, scaleY);
                        }

                        circleBatch.Draw();
                        renderer.SetBlend(DrawColourInfo.Blending);
                    }

                    fastCircleShader.Unbind();
                }

                private void addFastCircle(
                    IRenderer renderer,
                    float localCenterX,
                    float localCenterY,
                    float localW,
                    float localH,
                    Color4 srgbColour,
                    bool axisAligned,
                    Vector2 tl,
                    float scaleX,
                    float scaleY)
                {
                    Quad screenQuad;

                    if (axisAligned)
                    {
                        float sw = localW * scaleX;
                        float sh = localH * scaleY;
                        float sx0 = MathF.Round(tl.X + (localCenterX - localW * 0.5f) * scaleX);
                        float sy0 = tl.Y + (localCenterY - localH * 0.5f) * scaleY;
                        screenQuad = new Quad(
                            new Vector2(sx0, sy0),
                            new Vector2(sx0 + sw, sy0),
                            new Vector2(sx0, sy0 + sh),
                            new Vector2(sx0 + sw, sy0 + sh));
                    }
                    else
                    {
                        var rect = new RectangleF(localCenterX - localW * 0.5f, localCenterY - localH * 0.5f, localW, localH);
                        screenQuad = Quad.FromRectangle(rect) * DrawInfo.Matrix;
                    }

                    float minScreen = Math.Min(screenQuad.Width, screenQuad.Height);
                    if (minScreen <= 0f)
                        return;

                    Vector4 textureRect = new Vector4(0, 0, localW, localH);
                    Vector2 blend = new Vector2(Math.Min(localW, localH) / minScreen);

                    circleBatch!.AddAction(new TexturedVertex2D(renderer)
                    {
                        Position = screenQuad.BottomLeft,
                        TexturePosition = new Vector2(0, localH),
                        TextureRect = textureRect,
                        BlendRange = blend,
                        Colour = srgbColour,
                    });
                    circleBatch.AddAction(new TexturedVertex2D(renderer)
                    {
                        Position = screenQuad.BottomRight,
                        TexturePosition = new Vector2(localW, localH),
                        TextureRect = textureRect,
                        BlendRange = blend,
                        Colour = srgbColour,
                    });
                    circleBatch.AddAction(new TexturedVertex2D(renderer)
                    {
                        Position = screenQuad.TopRight,
                        TexturePosition = new Vector2(localW, 0),
                        TextureRect = textureRect,
                        BlendRange = blend,
                        Colour = srgbColour,
                    });
                    circleBatch.AddAction(new TexturedVertex2D(renderer)
                    {
                        Position = screenQuad.TopLeft,
                        TexturePosition = Vector2.Zero,
                        TextureRect = textureRect,
                        BlendRange = blend,
                        Colour = srgbColour,
                    });
                }

                private void drawScreenQuad(IRenderer renderer, float x0, float x1, float y0, float y1, in ColourInfo colour)
                {
                    if (x1 <= x0 || y1 <= y0)
                        return;

                    renderer.DrawQuad(
                        whitePixel,
                        new Quad(
                            new Vector2(x0, y0),
                            new Vector2(x1, y0),
                            new Vector2(x0, y1),
                            new Vector2(x1, y1)),
                        colour);
                }

                private void drawLocalQuad(IRenderer renderer, float x0, float x1, float y0, float y1, in ColourInfo colour)
                {
                    if (x1 <= x0 || y1 <= y0)
                        return;

                    renderer.DrawQuad(
                        whitePixel,
                        new Quad(
                            Vector2Extensions.Transform(new Vector2(x0, y0), DrawInfo.Matrix),
                            Vector2Extensions.Transform(new Vector2(x1, y0), DrawInfo.Matrix),
                            Vector2Extensions.Transform(new Vector2(x0, y1), DrawInfo.Matrix),
                            Vector2Extensions.Transform(new Vector2(x1, y1), DrawInfo.Matrix)),
                        colour);
                }

                protected override void Dispose(bool isDisposing)
                {
                    base.Dispose(isDisposing);
                    circleBatch?.Dispose();
                    circleBatch = null;
                }
            }
        }
    }
}
