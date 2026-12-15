//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Globalization;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Game.Overlays.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Mods
{
    internal static class RitsuModSettingPreviews
    {
        private static string inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

        private const float unified_content_w = ModPreviewContent.STANDARD_CONTENT_WIDTH;
        private const float arrow_size = 8.5f;
        private const float arrow_alpha = 0.55f;

        // Shared horizontal track width across No Sliding Conversion, Beat divisor & Slow down cards
        private const float nosliding_full_track = 196f;

        // Timed threshold slider scale (150 ms = 43 px, 450 ms = 129 px -> exact 1:3, leaving generous gap before the arrow column)
        private const float nosliding_px_per_quarter = 43f;

        private static float diagramStartX(float circleD) => ModPreviewContent.DiagramStartX(circleD);

        // =========================================================================
        // 1. STREAMLINE (OsuModHalfStream)
        // =========================================================================

        private enum StreamlineSlotKind
        {
            Kept,
            Skipped,
            Ellipsis,
        }

        public static ModPreviewContent CreateStreamlinePreview(int burstSize, int beatSkips, bool isBurstSetting, int? autoGroupSize = null)
        {
            const int max_slots = 10;

            bool isAuto = burstSize <= 0;
            int effectiveGroup = isAuto ? (autoGroupSize ?? 3) : burstSize;
            int period = effectiveGroup + beatSkips;
            int minRun = Math.Max(7, period + 1);

            bool isExcerpt = effectiveGroup >= 4 || period > 8;
            float circleD = isExcerpt ? 19f : 19.5f;
            float stepX = isExcerpt ? 21f : 21.5f;
            const float row_h = 30f;

            float startX = diagramStartX(circleD);
            const float contentW = unified_content_w;

            float yMap = 14f;
            float yOut = yMap + row_h;
            float yBracket = yOut + circleD / 2f + 5f;
            float yBurst = yOut + row_h + 20f;
            float stageH = isBurstSetting ? (yBurst + 15f) : (yBracket + 22f);

            var slots = new List<(StreamlineSlotKind kind, int num)>(max_slots);
            int bracketStartSlot;
            int bracketEndSlot;
            bool trailingEllipsis;

            if (isBurstSetting)
            {
                if (effectiveGroup <= 8)
                {
                    int totalNotes = isExcerpt ? max_slots : (((8 - 1) % period < effectiveGroup) ? 8 : 9);
                    int keptNum = 1;
                    for (int i = 0; i < totalNotes; i++)
                    {
                        if ((i % period) < effectiveGroup)
                            slots.Add((StreamlineSlotKind.Kept, keptNum++));
                        else
                            slots.Add((StreamlineSlotKind.Skipped, 0));
                    }

                    bracketStartSlot = 0;
                    bracketEndSlot = effectiveGroup - 1;
                    trailingEllipsis = isExcerpt;
                }
                else
                {
                    for (int i = 1; i <= 6; i++)
                        slots.Add((StreamlineSlotKind.Kept, i));

                    slots.Add((StreamlineSlotKind.Ellipsis, 0));
                    slots.Add((StreamlineSlotKind.Kept, effectiveGroup));

                    int nextNum = effectiveGroup + 1;
                    for (int j = 0; slots.Count < max_slots; j++)
                    {
                        if (j < beatSkips)
                            slots.Add((StreamlineSlotKind.Skipped, 0));
                        else
                            slots.Add((StreamlineSlotKind.Kept, nextNum++));
                    }

                    bracketStartSlot = 0;
                    bracketEndSlot = 7;
                    trailingEllipsis = true;
                }
            }
            else if (effectiveGroup + beatSkips <= 9)
            {
                int totalNotes = isExcerpt ? max_slots : (((8 - 1) % period < effectiveGroup) ? 8 : 9);
                int keptNum = 1;
                for (int i = 0; i < totalNotes; i++)
                {
                    if ((i % period) < effectiveGroup)
                        slots.Add((StreamlineSlotKind.Kept, keptNum++));
                    else
                        slots.Add((StreamlineSlotKind.Skipped, 0));
                }

                bracketStartSlot = effectiveGroup;
                bracketEndSlot = effectiveGroup + beatSkips - 1;
                trailingEllipsis = isExcerpt;
            }
            else
            {
                int shownSkips = Math.Min(beatSkips, max_slots - 2);
                int remaining = max_slots - shownSkips;
                int afterCount = Math.Min(2, Math.Max(1, remaining / 2));
                int beforeCount = remaining - afterCount;

                if (effectiveGroup <= beforeCount)
                {
                    for (int i = 1; i <= effectiveGroup; i++)
                        slots.Add((StreamlineSlotKind.Kept, i));
                }
                else if (beforeCount >= 2)
                {
                    slots.Add((StreamlineSlotKind.Ellipsis, 0));
                    int tailCount = beforeCount - 1;
                    for (int i = effectiveGroup - tailCount + 1; i <= effectiveGroup; i++)
                        slots.Add((StreamlineSlotKind.Kept, i));
                }
                else
                {
                    slots.Add((StreamlineSlotKind.Kept, effectiveGroup));
                }

                bracketStartSlot = slots.Count;
                for (int i = 0; i < shownSkips; i++)
                    slots.Add((StreamlineSlotKind.Skipped, 0));
                bracketEndSlot = slots.Count - 1;

                int nextNum = effectiveGroup + 1;
                for (int j = 0; slots.Count < max_slots; j++)
                {
                    if ((j % period) < effectiveGroup)
                        slots.Add((StreamlineSlotKind.Kept, nextNum++));
                    else
                        slots.Add((StreamlineSlotKind.Skipped, 0));
                }

                trailingEllipsis = true;
            }

            var ticks = new List<PreviewBeatTickSpec>();
            var circles = new List<PreviewCircleSpec>();
            var labels = new List<PreviewLabelSpec>
            {
                new PreviewLabelSpec(new Vector2(0, yMap), "Map", Emphasised: false),
                new PreviewLabelSpec(new Vector2(0, yOut), "After", Emphasised: true),
            };

            float tickTop = yMap + circleD / 2f + 2f;
            float tickBottom = yOut - circleD / 2f - 2f;

            for (int i = 0; i < slots.Count; i++)
            {
                float x = startX + i * stepX;
                var (kind, num) = slots[i];

                if (kind == StreamlineSlotKind.Ellipsis)
                {
                    labels.Add(new PreviewLabelSpec(new Vector2(x, yMap + 2f), "…", Emphasised: false, Origin: Anchor.Centre, FontSize: 15.5f, CenterSymbol: true));
                    labels.Add(new PreviewLabelSpec(new Vector2(x, yOut + 2f), "…", Emphasised: true, Origin: Anchor.Centre, FontSize: 15.5f, CenterSymbol: true));
                    continue;
                }

                circles.Add(new PreviewCircleSpec(
                    new Vector2(x, yMap),
                    string.Empty,
                    PreviewTone.Muted,
                    circleD,
                    PreviewCircleStyle.Muted
                ));

                if (kind == StreamlineSlotKind.Kept)
                {
                    ticks.Add(new PreviewBeatTickSpec(x, tickTop, tickBottom, Alpha: 0.38f, Width: 1.4f));
                    circles.Add(new PreviewCircleSpec(
                        new Vector2(x, yOut),
                        PreviewCircleSpec.NumberText(num),
                        PreviewTone.Accent,
                        circleD,
                        PreviewCircleStyle.Normal
                    ));
                }
                else
                {
                    circles.Add(new PreviewCircleSpec(
                        new Vector2(x, yOut),
                        string.Empty,
                        PreviewTone.Ghost,
                        circleD * 0.90f,
                        PreviewCircleStyle.Ghost
                    ));
                }
            }

            if (trailingEllipsis)
            {
                float ellipsisX = startX + (slots.Count - 1) * stepX + 16f;
                labels.Add(new PreviewLabelSpec(new Vector2(ellipsisX, yMap + 2f), "…", Emphasised: false, FontSize: 15.5f, CenterSymbol: true));
                labels.Add(new PreviewLabelSpec(new Vector2(ellipsisX, yOut + 2f), "…", Emphasised: true, FontSize: 15.5f, CenterSymbol: true));
            }

            var arrows = new List<PreviewArrowSpec>();
            float bx1 = startX + bracketStartSlot * stepX - circleD * 0.35f;
            float bx2 = startX + bracketEndSlot * stepX + circleD * 0.35f;
            PreviewBracketSpec[] brackets;

            if (isBurstSetting)
            {
                brackets = new[] { new PreviewBracketSpec(bx1, bx2, yBracket, $"{effectiveGroup} kept") };

                labels.Add(new PreviewLabelSpec(new Vector2(0, yBurst), "Short burst", Emphasised: false));

                int shortBurstLen = Math.Clamp(minRun - 1, 3, 7);
                for (int i = 0; i < shortBurstLen; i++)
                {
                    circles.Add(new PreviewCircleSpec(
                        new Vector2(startX + i * stepX, yBurst),
                        PreviewCircleSpec.NumberText(i + 1),
                        PreviewTone.Accent,
                        circleD,
                        PreviewCircleStyle.Normal,
                        Opacity: 0.88f
                    ));
                }

                const float burstArrowX = 242f;
                arrows.Add(new PreviewArrowSpec(new Vector2(burstArrowX, yBurst), FontAwesome.Solid.ArrowRight, arrow_size, arrow_alpha));
                labels.Add(new PreviewLabelSpec(
                    new Vector2(burstArrowX + 12f, yBurst),
                    "Kept",
                    Emphasised: false,
                    Origin: Anchor.CentreLeft
                ));
            }
            else
            {
                string bLabel = beatSkips == 1 ? "1 skipped" : $"{beatSkips} skipped";
                brackets = new[] { new PreviewBracketSpec(bx1, bx2, yBracket, bLabel) };
            }

            string title = isBurstSetting ? "Burst size" : "Beat skips";
            string val = isBurstSetting
                ? (isAuto ? $"Auto ({effectiveGroup})" : burstSize.ToString(CultureInfo.InvariantCulture))
                : beatSkips.ToString(CultureInfo.InvariantCulture);

            string desc = isBurstSetting
                ? $"Splits {minRun}+ note streams into {effectiveGroup}-note groups."
                : $"Removes {beatSkips} {(beatSkips == 1 ? "note" : "notes")} between groups in {minRun}+ note streams.";

            return new ModPreviewContent(
                title,
                val,
                desc,
                stageH,
                contentWidth: contentW,
                circles: circles.ToArray(),
                labels: labels.ToArray(),
                beatTicks: ticks.ToArray(),
                brackets: brackets,
                arrows: arrows.ToArray()
            );
        }

        // =========================================================================
        // 2. NO SLIDING (OsuModNoSliding)
        // =========================================================================

        public static ModPreviewContent CreateNoSlidingConversionPreview(OsuModNoSliding.SliderConversion conversion, int beatDivisor)
        {
            const float circle_d = 20f;
            const float sliderLen = nosliding_full_track;
            const float ySlider = 14f;
            const float yResult = 47f;

            float x0 = diagramStartX(circle_d);
            float x1 = x0 + sliderLen;
            const float contentW = unified_content_w;
            float stageH = yResult + 16f;

            var sliders = new[]
            {
                new PreviewSliderSpec(new Vector2(x0, ySlider), new Vector2(x1, ySlider), PreviewTone.Muted, circle_d, "", Repeats: 0, Ticks: 0, Opacity: 1f),
            };

            var circles = new List<PreviewCircleSpec>();
            var ticks = new List<PreviewBeatTickSpec>();

            float tickTop = ySlider + circle_d / 2f + 2f;
            float tickBottom = yResult - circle_d / 2f - 2f;

            switch (conversion)
            {
                case OsuModNoSliding.SliderConversion.Streams:
                {
                    int noteCount = Math.Clamp(beatDivisor + 1, 2, 7);
                    for (int i = 0; i < noteCount; i++)
                    {
                        float frac = noteCount == 1 ? 0f : (float)i / (noteCount - 1);
                        float x = float.Lerp(x0, x1, frac);
                        ticks.Add(new PreviewBeatTickSpec(x, tickTop, tickBottom, Alpha: 0.38f, Width: 1.4f));
                        circles.Add(new PreviewCircleSpec(
                            new Vector2(x, yResult),
                            PreviewCircleSpec.NumberText(i + 1),
                            PreviewTone.Accent,
                            circle_d
                        ));
                    }

                    break;
                }

                case OsuModNoSliding.SliderConversion.HeadAndTail:
                {
                    ticks.Add(new PreviewBeatTickSpec(x0, tickTop, tickBottom, Alpha: 0.38f, Width: 1.4f));
                    ticks.Add(new PreviewBeatTickSpec(x1, tickTop, tickBottom, Alpha: 0.38f, Width: 1.4f));

                    circles.Add(new PreviewCircleSpec(new Vector2(x0, yResult), "1", PreviewTone.Accent, circle_d));
                    circles.Add(new PreviewCircleSpec(new Vector2(x1, yResult), "2", PreviewTone.Accent, circle_d, ConnectToPrevious: true));
                    break;
                }

                case OsuModNoSliding.SliderConversion.HeadOnly:
                {
                    ticks.Add(new PreviewBeatTickSpec(x0, tickTop, tickBottom, Alpha: 0.38f, Width: 1.4f));
                    circles.Add(new PreviewCircleSpec(new Vector2(x0, yResult), "1", PreviewTone.Accent, circle_d));
                    break;
                }
            }

            var labels = new[]
            {
                new PreviewLabelSpec(new Vector2(0, ySlider), "Map", Emphasised: false),
                new PreviewLabelSpec(new Vector2(0, yResult), "After", Emphasised: true),
            };

            string desc = conversion switch
            {
                OsuModNoSliding.SliderConversion.Streams => $"Fills each slider with a 1/{beatDivisor} circle stream.",
                OsuModNoSliding.SliderConversion.HeadAndTail => "Replaces each slider with head and tail circles.",
                _ => "Keeps only the slider head as a single circle.",
            };

            return new ModPreviewContent(
                "Conversion",
                conversion.GetLocalisableDescription().ToString(),
                desc,
                stageH,
                contentWidth: contentW,
                circles: circles.ToArray(),
                sliders: sliders,
                labels: labels,
                beatTicks: ticks.ToArray()
            );
        }

        public static ModPreviewContent CreateNoSlidingTargetPreview(
            OsuModNoSliding.SliderTarget target,
            double shortThresholdMs = 200,
            double stopThresholdMs = OsuModNoSliding.NO_THRESHOLD,
            bool isStopThresholdCard = false,
            bool isShortThresholdCard = false)
        {
            const float circle_d = 18.5f;
            const float outer_d = circle_d * 0.76f;
            const float row_h = 29f;

            const float short_track = nosliding_px_per_quarter - outer_d;
            const float long_track = 3f * nosliding_px_per_quarter - outer_d;

            float leftX = diagramStartX(circle_d);
            float arrowX = 227f;
            float resultLeft = 240f;
            float rightCircle0 = resultLeft + circle_d / 2f;
            const float contentW = unified_content_w;
            float stageH = row_h * 3 + 2f;

            var sliders = new List<PreviewSliderSpec>();
            var circles = new List<PreviewCircleSpec>();
            var arrows = new List<PreviewArrowSpec>();
            var labels = new List<PreviewLabelSpec>();

            (string name, float trackLen, int repeats, int ticks, double durationMs, int notes, float circleStep)[] examples =
            {
                ("150 ms", short_track, 0, 0, 150, 2, 21f),
                ("150 ms ×2", short_track, 1, 0, 300, 3, 21f),
                ("450 ms", long_track, 0, 0, 450, 4, 20f),
            };

            for (int r = 0; r < examples.Length; r++)
            {
                var ex = examples[r];
                float y = 14f + r * row_h;

                bool converts = target switch
                {
                    OsuModNoSliding.SliderTarget.Short => ex.durationMs <= shortThresholdMs,
                    OsuModNoSliding.SliderTarget.Long => ex.durationMs > shortThresholdMs,
                    OsuModNoSliding.SliderTarget.Repeats => ex.repeats > 0,
                    _ => stopThresholdMs >= OsuModNoSliding.NO_THRESHOLD || ex.durationMs <= stopThresholdMs,
                };

                labels.Add(new PreviewLabelSpec(new Vector2(0, y), ex.name, Emphasised: false));

                sliders.Add(new PreviewSliderSpec(
                    new Vector2(leftX, y),
                    new Vector2(leftX + ex.trackLen, y),
                    PreviewTone.Muted,
                    circle_d,
                    "",
                    Repeats: ex.repeats,
                    Ticks: ex.ticks,
                    Opacity: converts ? 1f : 0.72f
                ));

                arrows.Add(new PreviewArrowSpec(new Vector2(arrowX, y), FontAwesome.Solid.ArrowRight, arrow_size, arrow_alpha));

                if (converts)
                {
                    for (int i = 0; i < ex.notes; i++)
                    {
                        float x = rightCircle0 + i * ex.circleStep;
                        circles.Add(new PreviewCircleSpec(
                            new Vector2(x, y),
                            PreviewCircleSpec.NumberText(i + 1),
                            PreviewTone.Accent,
                            circle_d
                        ));
                    }
                }
                else
                {
                    labels.Add(new PreviewLabelSpec(
                        new Vector2(resultLeft, y),
                        "Kept",
                        Emphasised: false,
                        Origin: Anchor.CentreLeft
                    ));
                }
            }

            bool isStopThreshold = isStopThresholdCard || (target == OsuModNoSliding.SliderTarget.All && stopThresholdMs < OsuModNoSliding.NO_THRESHOLD);
            bool stopDisabled = stopThresholdMs >= OsuModNoSliding.NO_THRESHOLD;

            string title = isStopThreshold
                ? "Stop converting past threshold"
                : (isShortThresholdCard ? "Short slider threshold" : "Sliders to convert");

            string valLabel = isStopThreshold
                ? (stopDisabled ? "Off" : inv($"{stopThresholdMs:0} ms"))
                : (isShortThresholdCard ? inv($"{shortThresholdMs:0} ms") : target.GetLocalisableDescription().ToString());

            string desc = isStopThreshold
                ? (stopDisabled ? "No maximum slider duration limit." : inv($"Never converts sliders longer than {stopThresholdMs:0} ms."))
                : target switch
                {
                    OsuModNoSliding.SliderTarget.Short => inv($"Converts only sliders up to {shortThresholdMs:0} ms total."),
                    OsuModNoSliding.SliderTarget.Long => inv($"Converts only sliders longer than {shortThresholdMs:0} ms."),
                    OsuModNoSliding.SliderTarget.Repeats => "Converts only sliders with a repeat arrow.",
                    _ => "Converts every slider in the map into circles.",
                };

            return new ModPreviewContent(
                title,
                valLabel,
                desc,
                stageH,
                contentWidth: contentW,
                circles: circles.ToArray(),
                sliders: sliders.ToArray(),
                labels: labels.ToArray(),
                arrows: arrows.ToArray()
            );
        }

        public static ModPreviewContent CreateNoSlidingBeatDivisorPreview(int beatDivisor)
        {
            const float circle_d = 17.5f;
            const float len = nosliding_full_track;
            const float row_h = 31f;

            float x0 = diagramStartX(circle_d);
            float x1 = x0 + len;
            const float contentW = unified_content_w;
            float ySlider = 14f;
            float yDiv = ySlider + row_h;
            float stageH = yDiv + 15f;

            var sliders = new[]
            {
                new PreviewSliderSpec(new Vector2(x0, ySlider), new Vector2(x1, ySlider), PreviewTone.Muted, circle_d, "", Ticks: 0, Opacity: 1f),
            };

            float tickTop = ySlider + circle_d / 2f + 2f;
            float tickBottom = yDiv - circle_d / 2f - 2f;

            int count = Math.Clamp(beatDivisor + 1, 2, 9);
            var ticks = new List<PreviewBeatTickSpec>();
            var circles = new List<PreviewCircleSpec>();

            for (int i = 0; i < count; i++)
            {
                float frac = count == 1 ? 0 : (float)i / (count - 1);
                float x = float.Lerp(x0, x1, frac);
                ticks.Add(new PreviewBeatTickSpec(x, tickTop, tickBottom, Alpha: 0.38f, Width: 1.3f));
                circles.Add(new PreviewCircleSpec(
                    new Vector2(x, yDiv),
                    PreviewCircleSpec.NumberText(i + 1),
                    PreviewTone.Accent,
                    circle_d
                ));
            }

            var labels = new[]
            {
                new PreviewLabelSpec(new Vector2(0, ySlider), "Map", Emphasised: false),
                new PreviewLabelSpec(new Vector2(0, yDiv), "After", Emphasised: true),
            };

            return new ModPreviewContent(
                "Beat divisor",
                $"1/{beatDivisor}",
                $"Places converted circles every 1/{beatDivisor} beat.",
                stageH,
                contentWidth: contentW,
                circles: circles.ToArray(),
                sliders: sliders,
                labels: labels,
                beatTicks: ticks.ToArray()
            );
        }

        public static ModPreviewContent CreateNoSlidingSlowdownPreview(bool enabled)
        {
            const float circle_d = 19.5f;
            const int note_count = 5;
            const float len = nosliding_full_track;
            const float yMap = 14f;
            const float yRaw = 42f;
            const float yAfter = 71f;

            float x0 = diagramStartX(circle_d);
            float x1 = x0 + len;
            const float contentW = unified_content_w;
            float stageH = yAfter + 15f;

            var sliders = new[]
            {
                new PreviewSliderSpec(new Vector2(x0, yMap), new Vector2(x1, yMap), PreviewTone.Muted, circle_d, "", Ticks: 0, Opacity: 1f),
            };

            var ticks = new List<PreviewBeatTickSpec>();
            var circles = new List<PreviewCircleSpec>();

            float mapTickTop = yMap + circle_d / 2f + 1.5f;
            float mapTickBottom = yRaw - circle_d / 2f - 1.5f;
            float tickTop = yRaw + circle_d / 2f + 2f;
            float tickBottom = yAfter - circle_d / 2f - 2f;

            int keptIdx = 1;
            for (int i = 0; i < note_count; i++)
            {
                float frac = (float)i / (note_count - 1);
                float x = float.Lerp(x0, x1, frac);
                bool kept = !enabled || (i % 2 == 0);

                ticks.Add(new PreviewBeatTickSpec(x, mapTickTop, mapTickBottom, Alpha: 0.24f, Width: 1.2f));

                if (kept)
                    ticks.Add(new PreviewBeatTickSpec(x, tickTop, tickBottom, Alpha: 0.38f, Width: 1.4f));

                circles.Add(new PreviewCircleSpec(
                    new Vector2(x, yRaw),
                    string.Empty,
                    PreviewTone.Muted,
                    circle_d,
                    PreviewCircleStyle.Muted
                ));

                if (kept)
                {
                    circles.Add(new PreviewCircleSpec(
                        new Vector2(x, yAfter),
                        PreviewCircleSpec.NumberText(keptIdx++),
                        PreviewTone.Accent,
                        circle_d
                    ));
                }
                else
                {
                    circles.Add(new PreviewCircleSpec(
                        new Vector2(x, yAfter),
                        string.Empty,
                        PreviewTone.Ghost,
                        circle_d * 0.90f,
                        PreviewCircleStyle.Ghost
                    ));
                }
            }

            float ellipsisX = x1 + 17f;
            var labels = new[]
            {
                new PreviewLabelSpec(new Vector2(0, yMap), "Map", Emphasised: false),
                new PreviewLabelSpec(new Vector2(0, yRaw), "Stream 1/4", Emphasised: false),
                new PreviewLabelSpec(new Vector2(0, yAfter), "After", Emphasised: true),
                new PreviewLabelSpec(new Vector2(ellipsisX, yMap + 2f), "…", Emphasised: false, FontSize: 15.5f, CenterSymbol: true),
                new PreviewLabelSpec(new Vector2(ellipsisX, yRaw + 2f), "…", Emphasised: false, FontSize: 15.5f, CenterSymbol: true),
                new PreviewLabelSpec(new Vector2(ellipsisX, yAfter + 2f), "…", Emphasised: true, FontSize: 15.5f, CenterSymbol: true),
            };

            return new ModPreviewContent(
                "Slow down too long streams",
                enabled ? "On" : "Off",
                enabled
                    ? "Halves stream density on sliders that become 16+ notes."
                    : "Keeps full stream density even on 16+ note sliders.",
                stageH,
                contentWidth: contentW,
                circles: circles.ToArray(),
                sliders: sliders,
                labels: labels,
                beatTicks: ticks.ToArray()
            );
        }

        public static ModPreviewContent CreateNoSlidingFastPartsPreview(bool enabled)
        {
            const float circle_d = 19.5f;
            const float window_w = nosliding_full_track;
            const float norm_step = window_w / 4f;
            const float fast_step = window_w / 6f;
            const float yNormal = 14f;
            const float yFast = 43f;
            const float yAfter = 72f;

            float x0 = diagramStartX(circle_d);
            const float contentW = unified_content_w;
            float stageH = yAfter + 15f;

            var ticks = new List<PreviewBeatTickSpec>();
            var circles = new List<PreviewCircleSpec>();

            float tickTop = yFast + circle_d / 2f + 2f;
            float tickBottom = yAfter - circle_d / 2f - 2f;

            for (int i = 0; i <= 4; i++)
            {
                circles.Add(new PreviewCircleSpec(
                    new Vector2(x0 + i * norm_step, yNormal),
                    string.Empty,
                    PreviewTone.Muted,
                    circle_d,
                    PreviewCircleStyle.Muted
                ));
            }

            int keptIndex = 1;
            for (int i = 0; i <= 6; i++)
            {
                float x = x0 + i * fast_step;
                bool kept = !enabled || (i % 2 == 0);

                if (kept)
                    ticks.Add(new PreviewBeatTickSpec(x, tickTop, tickBottom, Alpha: 0.38f, Width: 1.4f));

                circles.Add(new PreviewCircleSpec(
                    new Vector2(x, yFast),
                    string.Empty,
                    PreviewTone.Muted,
                    circle_d,
                    PreviewCircleStyle.Muted
                ));

                if (kept)
                {
                    circles.Add(new PreviewCircleSpec(
                        new Vector2(x, yAfter),
                        PreviewCircleSpec.NumberText(keptIndex++),
                        PreviewTone.Accent,
                        circle_d
                    ));
                }
                else
                {
                    circles.Add(new PreviewCircleSpec(
                        new Vector2(x, yAfter),
                        string.Empty,
                        PreviewTone.Ghost,
                        circle_d * 0.90f,
                        PreviewCircleStyle.Ghost
                    ));
                }
            }

            var labels = new[]
            {
                new PreviewLabelSpec(new Vector2(0, yNormal), "Normal", Emphasised: false),
                new PreviewLabelSpec(new Vector2(0, yFast), "Fast (1.5×)", Emphasised: false),
                new PreviewLabelSpec(new Vector2(0, yAfter), "After", Emphasised: true),
            };

            return new ModPreviewContent(
                "Slow down too fast parts",
                enabled ? "On" : "Off",
                enabled
                    ? "Halves note density in parts over 1.5× map BPM."
                    : "Keeps full density in fast BPM sections.",
                stageH,
                contentWidth: contentW,
                circles: circles.ToArray(),
                labels: labels,
                beatTicks: ticks.ToArray()
            );
        }

        // =========================================================================
        // 3. DECOY CIRCLES, SPACING ADJUST, SPACING OVERTIME, CIRCLE GENERATION
        // =========================================================================

        public static ModPreviewContent CreateDecoyCirclesPreview(
            DecoyCircleStyle style,
            DecoyCircleMarking marking,
            bool isMarkingSetting,
            int decoyNumber = 1,
            bool matchComboNumber = false)
        {
            const float circle_d = 20f;
            const float yNotes = 13f;
            const float yOpt1 = 42f;
            const float yOpt2 = 69f;
            const float contentW = unified_content_w;
            float stageH = yOpt2 + 14f;

            bool grayscale = style == DecoyCircleStyle.Grayscale;
            bool cross = marking == DecoyCircleMarking.Cross;

            PreviewTone liveTone = grayscale ? PreviewTone.GrayscaleDecoy : PreviewTone.Accent;
            PreviewCircleStyle liveMark = cross ? PreviewCircleStyle.DecoyCross : PreviewCircleStyle.DecoyNumber;
            string comboText = matchComboNumber ? "2" : decoyNumber.ToString(CultureInfo.InvariantCulture);
            string liveMarkText = cross ? "" : comboText;

            float x0 = diagramStartX(circle_d);
            float decoyX = x0 + 90f;

            var decoyTicks = new[]
            {
                new PreviewBeatTickSpec(decoyX, yNotes + circle_d / 2f + 2f, yOpt1 - circle_d / 2f - 2f, Alpha: 0.38f, Width: 1.4f),
            };

            if (!isMarkingSetting)
            {
                var appCircles = new[]
                {
                    new PreviewCircleSpec(new Vector2(x0, yNotes), "1", PreviewTone.Accent, circle_d, ConnectToPrevious: false),
                    new PreviewCircleSpec(new Vector2(decoyX, yNotes), "2", PreviewTone.Accent, circle_d, ConnectToPrevious: true),
                    new PreviewCircleSpec(new Vector2(x0 + 180f, yNotes), "3", PreviewTone.Accent, circle_d, ConnectToPrevious: true),

                    new PreviewCircleSpec(new Vector2(decoyX, yOpt1), liveMarkText, PreviewTone.Accent, circle_d, liveMark),
                    new PreviewCircleSpec(new Vector2(decoyX, yOpt2), liveMarkText, PreviewTone.GrayscaleDecoy, circle_d, liveMark),
                };

                var appLabels = new[]
                {
                    new PreviewLabelSpec(new Vector2(0, yNotes), "Notes", Emphasised: false),
                    new PreviewLabelSpec(new Vector2(0, yOpt1), "Real Fake", Emphasised: !grayscale),
                    new PreviewLabelSpec(new Vector2(0, yOpt2), "Grayscale", Emphasised: grayscale),
                };

                return new ModPreviewContent(
                    "Decoy appearance",
                    style.GetLocalisableDescription().ToString(),
                    grayscale ? "Removes skin colours from decoy circles." : "Draws decoys using the skin's combo colours.",
                    stageH,
                    contentWidth: contentW,
                    circles: appCircles,
                    labels: appLabels,
                    beatTicks: decoyTicks
                );
            }

            var markCircles = new[]
            {
                new PreviewCircleSpec(new Vector2(x0, yNotes), "1", PreviewTone.Accent, circle_d, ConnectToPrevious: false),
                new PreviewCircleSpec(new Vector2(decoyX, yNotes), "2", PreviewTone.Accent, circle_d, ConnectToPrevious: true),
                new PreviewCircleSpec(new Vector2(x0 + 180f, yNotes), "3", PreviewTone.Accent, circle_d, ConnectToPrevious: true),

                new PreviewCircleSpec(new Vector2(decoyX, yOpt1), comboText, liveTone, circle_d, PreviewCircleStyle.DecoyNumber),
                new PreviewCircleSpec(new Vector2(decoyX, yOpt2), "", liveTone, circle_d, PreviewCircleStyle.DecoyCross),
            };

            var markLabels = new[]
            {
                new PreviewLabelSpec(new Vector2(0, yNotes), "Notes", Emphasised: false),
                new PreviewLabelSpec(new Vector2(0, yOpt1), "Combo #", Emphasised: !cross),
                new PreviewLabelSpec(new Vector2(0, yOpt2), "Cross (X)", Emphasised: cross),
            };

            string markDesc = cross
                ? "Marks decoy circles with a cross, not a number."
                : (matchComboNumber
                    ? "Matches the active circle's combo number."
                    : inv($"Marks decoy circles with combo number {decoyNumber}."));

            return new ModPreviewContent(
                "Decoy marking",
                marking.GetLocalisableDescription().ToString(),
                markDesc,
                stageH,
                contentWidth: contentW,
                circles: markCircles,
                labels: markLabels,
                beatTicks: decoyTicks
            );
        }

        public static ModPreviewContent CreateSpacingAdjustPreview(float spacing, float maxJumpCap, bool isObjectSpacingSetting)
        {
            const float circle_d = 21f;
            const float yMap = 14f;
            const float yNow = 47f;

            const float map_osu = 160f;
            float scaledOsu = map_osu * spacing;
            float clampedOsu = maxJumpCap > 0 ? Math.Min(scaledOsu, maxJumpCap) : scaledOsu;
            bool wasClamped = maxJumpCap > 0 && scaledOsu > maxJumpCap + 1f;

            float x0 = diagramStartX(circle_d);
            float maxOsu = Math.Max(map_osu, Math.Max(scaledOsu, clampedOsu));
            float pxScale = Math.Min(0.74f, 196f / Math.Max(160f, maxOsu));
            float mapX2 = x0 + map_osu * pxScale;
            float nowX2 = x0 + clampedOsu * pxScale;
            float ghostX2 = x0 + scaledOsu * pxScale;
            const float contentW = unified_content_w;

            float stageH = yNow + 33f;
            float r = circle_d / 2f + 2f;

            var ticks = new[]
            {
                new PreviewBeatTickSpec(x0, yMap + r, yNow - r, Alpha: 0.38f, Width: 1.4f),
            };

            var circles = new List<PreviewCircleSpec>
            {
                new PreviewCircleSpec(new Vector2(x0, yMap), "", PreviewTone.Muted, circle_d, PreviewCircleStyle.Muted),
                new PreviewCircleSpec(new Vector2(mapX2, yMap), "", PreviewTone.Muted, circle_d, PreviewCircleStyle.Muted, ConnectToPrevious: true),

                new PreviewCircleSpec(new Vector2(x0, yNow), "1", PreviewTone.Accent, circle_d),
                new PreviewCircleSpec(new Vector2(nowX2, yNow), "2", PreviewTone.Accent, circle_d, ConnectToPrevious: true),
            };

            var arrows = new List<PreviewArrowSpec>();
            var labels = new List<PreviewLabelSpec>
            {
                new PreviewLabelSpec(new Vector2(0, yMap), "Map", Emphasised: false),
                new PreviewLabelSpec(new Vector2(0, yNow), "After", Emphasised: true),
            };

            if (wasClamped)
            {
                circles.Add(new PreviewCircleSpec(new Vector2(ghostX2, yNow), "", PreviewTone.Ghost, circle_d, PreviewCircleStyle.OutlineGhost));
                arrows.Add(new PreviewArrowSpec(new Vector2((nowX2 + ghostX2) / 2f, yNow), FontAwesome.Solid.ArrowLeft, arrow_size, arrow_alpha));
                labels.Add(new PreviewLabelSpec(new Vector2(ghostX2, yNow - 15f), inv($"{spacing:0.##}×"), Emphasised: false, Origin: Anchor.BottomCentre, SubtleAnnotation: true));
            }

            var brackets = maxJumpCap > 0
                ? new[] { new PreviewBracketSpec(x0, nowX2, yNow + 15f, inv($"Capped at {maxJumpCap:0} px")) }
                : Array.Empty<PreviewBracketSpec>();

            string title = isObjectSpacingSetting ? "Object spacing" : "Maximum jump distance";
            string val = isObjectSpacingSetting
                ? inv($"{spacing:0.##}×")
                : (maxJumpCap > 0 ? inv($"{maxJumpCap:0} px") : "Off");
            string desc = maxJumpCap > 0
                ? inv($"Clamps jumps to {maxJumpCap:0} px after applying {spacing:0.##}× spacing.")
                : inv($"Scales distance between objects by {spacing:0.##}×.");

            return new ModPreviewContent(
                title,
                val,
                desc,
                stageH,
                contentWidth: contentW,
                circles: circles.ToArray(),
                labels: labels.ToArray(),
                beatTicks: ticks,
                brackets: brackets,
                arrows: arrows.ToArray()
            );
        }

        public static ModPreviewContent CreateSpacingOvertimePreview(float startSpacing, float endSpacing, bool isStartSetting)
        {
            const float circle_d = 18.0f;
            const float row_h = 26f;

            float x0 = diagramStartX(circle_d);
            float baseGap = 35f;
            float maxMult = Math.Max(startSpacing, endSpacing);
            float scale = Math.Min(1f, 200f / Math.Max(1f, baseGap * maxMult * 3f));

            const float contentW = unified_content_w;
            float stageH = row_h * 3 + 3f;

            var circles = new List<PreviewCircleSpec>();
            var labels = new List<PreviewLabelSpec>();

            (string label, float frac, bool emph)[] rows =
            {
                ("Start (0%)", 0f, isStartSetting),
                ("Mid (50%)", 0.5f, false),
                ("End (100%)", 1f, !isStartSetting),
            };

            for (int r = 0; r < rows.Length; r++)
            {
                float y = 14f + r * row_h;
                float mult = float.Lerp(startSpacing, endSpacing, rows[r].frac);
                float gap = baseGap * mult * scale;

                labels.Add(new PreviewLabelSpec(new Vector2(0, y), rows[r].label, Emphasised: rows[r].emph));

                for (int i = 0; i < 4; i++)
                {
                    circles.Add(new PreviewCircleSpec(
                        new Vector2(x0 + i * gap, y),
                        PreviewCircleSpec.NumberText(i + 1),
                        PreviewTone.Accent,
                        circle_d,
                        Opacity: 1f
                    ));
                }
            }

            return new ModPreviewContent(
                isStartSetting ? "Starting spacing" : "Ending spacing",
                inv($"{(isStartSetting ? startSpacing : endSpacing):0.0}×"),
                inv($"Ramps spacing linearly from {startSpacing:0.0}× to {endSpacing:0.0}×."),
                stageH,
                contentWidth: contentW,
                circles: circles.ToArray(),
                labels: labels.ToArray()
            );
        }

        public static ModPreviewContent CreateCircleGenKicksliderPreview(bool kickslider)
        {
            const float circle_d = 20f;
            const float step = 23f;
            const float yGap = 14f;
            const float yKick = 47f;

            float x0 = diagramStartX(circle_d);
            float sliderStart = x0 + 75f;
            float sliderEnd = x0 + 131f;
            float rightBurst0 = x0 + 160f;
            const float contentW = unified_content_w;
            float stageH = yKick + 15f;

            var circles = new List<PreviewCircleSpec>();
            var sliders = new List<PreviewSliderSpec>();
            var ticks = new List<PreviewBeatTickSpec>();

            float tickTop = yGap + circle_d / 2f + 2f;
            float tickBottom = yKick - circle_d / 2f - 2f;

            for (int i = 0; i < 3; i++)
            {
                float x = x0 + i * step;
                circles.Add(new PreviewCircleSpec(new Vector2(x, yGap), string.Empty, PreviewTone.Muted, circle_d, PreviewCircleStyle.Muted));
                ticks.Add(new PreviewBeatTickSpec(x, tickTop, tickBottom, Alpha: 0.38f, Width: 1.4f));
            }

            for (int i = 0; i < 3; i++)
            {
                float x = rightBurst0 + i * step;
                circles.Add(new PreviewCircleSpec(new Vector2(x, yGap), string.Empty, PreviewTone.Muted, circle_d, PreviewCircleStyle.Muted));
                ticks.Add(new PreviewBeatTickSpec(x, tickTop, tickBottom, Alpha: 0.38f, Width: 1.4f));
            }

            for (int i = 0; i < 3; i++)
                circles.Add(new PreviewCircleSpec(new Vector2(x0 + i * step, yKick), PreviewCircleSpec.NumberText(i + 1), PreviewTone.Accent, circle_d));

            if (kickslider)
            {
                sliders.Add(new PreviewSliderSpec(new Vector2(sliderStart, yKick), new Vector2(sliderEnd, yKick), PreviewTone.Accent, circle_d, "4", Repeats: 2, Ticks: 0));
                for (int i = 0; i < 3; i++)
                    circles.Add(new PreviewCircleSpec(new Vector2(rightBurst0 + i * step, yKick), PreviewCircleSpec.NumberText(i + 5), PreviewTone.Accent, circle_d));
            }
            else
            {
                for (int i = 0; i < 3; i++)
                    circles.Add(new PreviewCircleSpec(new Vector2(rightBurst0 + i * step, yKick), PreviewCircleSpec.NumberText(i + 4), PreviewTone.Accent, circle_d));
            }

            var brackets = new[]
            {
                new PreviewBracketSpec(sliderStart - 10f, sliderEnd + 10f, yGap - 3f, "Gap"),
            };

            var labels = new[]
            {
                new PreviewLabelSpec(new Vector2(0, yGap), "Map", Emphasised: false),
                new PreviewLabelSpec(new Vector2(0, yKick), "After", Emphasised: true),
            };

            return new ModPreviewContent(
                "Kickslider",
                kickslider ? "On" : "Off",
                kickslider
                    ? "Fills the gap between bursts with a repeat slider."
                    : "Leaves an empty gap between bursts.",
                stageH,
                contentWidth: contentW,
                circles: circles.ToArray(),
                sliders: sliders.ToArray(),
                labels: labels,
                beatTicks: ticks.ToArray(),
                brackets: brackets
            );
        }
    }
}
