//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Adapted from Modosu (Azuuryy), GPL-3.0. See LICENCE-Modosu-RandomV2.txt.

using System;
using System.Globalization;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Cursor;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays.Mods;
using osu.Game.Overlays.Settings;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Mods
{
    public partial class OsuModRandomV2
    {
        private const float preview_jump_distance = 200;
        private const float preview_stream_distance = 60;
        private const float preview_circle_size = 20f;

        private static readonly Color4 jump_colour = Color4Extensions.FromHex(@"66ccff");
        private static readonly Color4 stream_colour = Color4Extensions.FromHex(@"ff66aa");
        private static readonly Color4 burst_colour = Color4Extensions.FromHex(@"ffcc22");

        // Typical osu!pixel spacing for slow subdivisions; faster ones taper smoothly past 1/4 so circles stay legible.
        private static readonly float[] base_row_spacings = { 130, 90, 60, 40 };

        private static float getPreviewBaseSpacing(int divisor) => divisor <= base_row_spacings.Length
            ? base_row_spacings[divisor - 1]
            : 18f + 88f / divisor;

        public enum SpacingPreviewKind
        {
            Threshold,
            Jumps,
            Streams,
            Bursts,
        }

        internal ModPreviewContent CreateSpacingPreview(string title, string? value, string description, SpacingPreviewKind kind)
            => kind == SpacingPreviewKind.Threshold
                ? createThresholdPreview(title, value, description)
                : createTypePreview(title, value, description, kind);

        /// <summary>
        /// One row per rhythm around the stream threshold, spaced the way the current settings space it. Pink rows count as streams, blue rows as jumps.
        /// </summary>
        private ModPreviewContent createThresholdPreview(string title, string? value, string description)
        {
            const int max_rows = 4;
            const int circles_per_row = 4;
            const float label_width = 92f;
            const float row_height = 29f;
            const float max_row_width = ModPreviewContent.STANDARD_CONTENT_WIDTH - label_width - preview_circle_size;

            int firstDivisor = Math.Max(1, Divisor.Value - 1);
            int rowCount = Math.Clamp(Divisor.MaxValue - firstDivisor + 1, 1, max_rows);
            Span<float> gaps = stackalloc float[rowCount];
            Span<bool> streams = stackalloc bool[rowCount];
            float longest = 1;

            // Rows of the same type stand in for the map's average, for equalize.
            float jumpAverage = 0, streamAverage = 0;
            int jumpRows = 0, streamRows = 0;

            for (int r = 0; r < rowCount; r++)
            {
                int divisor = firstDivisor + r;
                if (divisor > Divisor.Value)
                {
                    streamAverage += getPreviewBaseSpacing(divisor);
                    streamRows++;
                }
                else
                {
                    jumpAverage += getPreviewBaseSpacing(divisor);
                    jumpRows++;
                }
            }

            jumpAverage /= Math.Max(1, jumpRows);
            streamAverage /= Math.Max(1, streamRows);

            for (int r = 0; r < rowCount; r++)
            {
                int divisor = firstDivisor + r;

                // Same check as isStream (ignoring its 1ms leniency): 1/divisor < 1/Divisor iff divisor > Divisor.
                bool stream = divisor > Divisor.Value;
                float distance = getPreviewBaseSpacing(divisor);

                gaps[r] = stream ? streamSpacingDistance(distance, streamAverage) : jumpSpacingDistance(distance, jumpAverage);
                streams[r] = stream;
                longest = Math.Max(longest, gaps[r] * (circles_per_row - 1));
            }

            float scale = Math.Min(0.45f, max_row_width / longest);
            var circles = new PreviewCircleSpec[rowCount * circles_per_row];
            var labels = new PreviewLabelSpec[rowCount];

            for (int r = 0; r < rowCount; r++)
            {
                float y = r * row_height + row_height / 2;
                int divisor = firstDivisor + r;
                labels[r] = new PreviewLabelSpec(new Vector2(0, y), $"1/{divisor} {(streams[r] ? "stream" : "jump")}", Emphasised: streams[r]);

                Color4 rowColour = streams[r] ? stream_colour : jump_colour;
                for (int i = 0; i < circles_per_row; i++)
                {
                    circles[r * circles_per_row + i] = new PreviewCircleSpec(
                        new Vector2(label_width + preview_circle_size / 2 + i * gaps[r] * scale, y),
                        PreviewCircleSpec.NumberText(i + 1),
                        PreviewTone.Accent,
                        preview_circle_size,
                        CustomColour: rowColour);
                }
            }

            return new ModPreviewContent(
                title,
                value,
                description,
                rowCount * row_height,
                contentWidth: ModPreviewContent.STANDARD_CONTENT_WIDTH,
                circles: circles,
                labels: labels,
                animateTransitions: true);
        }

        /// <summary>
        /// One note type, a close and a far example: the map's spacing in grey above the spacing these settings give, in colour.
        /// Every type has its own scale, so huge jumps don't squeeze streams and bursts.
        /// </summary>
        private ModPreviewContent createTypePreview(string title, string? value, string description, SpacingPreviewKind kind)
        {
            const float label_width = 92f;
            const float row_height = 25f;
            const float pair_gap = 8f;
            const float max_row_width = ModPreviewContent.STANDARD_CONTENT_WIDTH - label_width - preview_circle_size;

            // Close and far examples in osu! pixels. Bursts in ranked maps are usually under one circle radius apart.
            (string close, string far, float closeDistance, float farDistance, Color4 colour) = kind switch
            {
                SpacingPreviewKind.Jumps => ("Short jump", "Long jump", 100f, 220f, jump_colour),
                SpacingPreviewKind.Streams => ("Tight stream", "Wide stream", 30f, 70f, stream_colour),
                _ => ("Tight burst", "Wide burst", 20f, 45f, burst_colour),
            };

            int perRow = kind == SpacingPreviewKind.Jumps ? 3 : 4;
            Span<float> map = stackalloc float[] { closeDistance, farDistance };
            Span<float> now = stackalloc float[2];
            float longest = 1;

            // Equalize pulls towards the map's average, here the middle of the two examples.
            float average = (closeDistance + farDistance) / 2;

            for (int p = 0; p < 2; p++)
            {
                now[p] = kind switch
                {
                    SpacingPreviewKind.Jumps => jumpSpacingDistance(map[p], average),
                    SpacingPreviewKind.Streams => streamSpacingDistance(map[p], average),
                    _ => spacesBurstsSeparately ? burstSpacingDistance(map[p], average) : streamSpacingDistance(map[p], average),
                };
                longest = Math.Max(longest, Math.Max(map[p], now[p]) * (perRow - 1));
            }

            float scale = Math.Min(0.45f, max_row_width / longest);
            var circles = new PreviewCircleSpec[4 * perRow];
            var labels = new PreviewLabelSpec[4];

            for (int p = 0; p < 2; p++)
            {
                float y = p * (2 * row_height + pair_gap) + row_height / 2;
                labels[p * 2] = new PreviewLabelSpec(new Vector2(0, y), p == 0 ? close : far, Emphasised: false);
                labels[p * 2 + 1] = new PreviewLabelSpec(new Vector2(0, y + row_height), FormattableString.Invariant($"After {now[p] / map[p]:0.0}×"), Emphasised: true);

                for (int i = 0; i < perRow; i++)
                {
                    float x = label_width + preview_circle_size / 2;
                    circles[p * 2 * perRow + i] = new PreviewCircleSpec(
                        new Vector2(x + i * map[p] * scale, y),
                        string.Empty,
                        PreviewTone.Muted,
                        preview_circle_size,
                        PreviewCircleStyle.Muted);
                    circles[(p * 2 + 1) * perRow + i] = new PreviewCircleSpec(
                        new Vector2(x + i * now[p] * scale, y + row_height),
                        PreviewCircleSpec.NumberText(i + 1),
                        PreviewTone.Accent,
                        preview_circle_size,
                        CustomColour: colour);
                }
            }

            return new ModPreviewContent(
                title,
                value,
                description,
                4 * row_height + pair_gap,
                contentWidth: ModPreviewContent.STANDARD_CONTENT_WIDTH,
                circles: circles,
                labels: labels,
                animateTransitions: true);
        }

        /// <summary>
        /// A short run of notes that keeps turning by <paramref name="relativeAngle"/>, like one flow section of the mod.
        /// </summary>
        internal static ModPreviewContent CreateTurnPreview(string title, string? value, string description, float relativeAngle)
        {
            Span<Vector2> points = stackalloc Vector2[6];
            float direction = 0;
            int count = 1;

            // Stop before a note would land on an earlier one (a square closes after 4 notes).
            for (; count < points.Length; count++)
            {
                Vector2 next = points[count - 1] + new Vector2(MathF.Cos(direction), MathF.Sin(direction));
                if (landsOnEarlier(points, count - 1, next))
                    break;

                points[count] = next;
                direction += relativeAngle;
            }

            return fitPoints(title, value, description, points[..count], ReadOnlySpan<Color4>.Empty, jump_colour, new Vector2(200, 110), count, animateTransitions: true);
        }

        private static bool landsOnEarlier(ReadOnlySpan<Vector2> points, int count, Vector2 next)
        {
            for (int i = 0; i < count; i++)
            {
                if (Vector2.Distance(points[i], next) < 0.35f)
                    return true;
            }

            return false;
        }

        private static ModPreviewContent createPatternPreview(Pattern pattern)
        {
            int len = pattern.Steps.Length;
            Span<Vector2> points = len <= 32 ? stackalloc Vector2[len] : new Vector2[len];
            points[0] = Vector2.Zero;
            for (int i = 1; i < len; i++)
                points[i] = points[i - 1] + pattern.Steps[i - 1];

            return fitPoints(pattern.Name, null, string.Empty, points, ReadOnlySpan<Color4>.Empty, jump_colour, new Vector2(180, 110), len, animateTransitions: false, contentWidth: 200f);
        }

        private static ModPreviewContent? mirroredPreview;

        private static ModPreviewContent createMirroredPreview(string title, string description)
        {
            var arc = patterns[8];
            int count = arc.Steps.Length;
            var points = new Vector2[count * 2];
            var colours = new Color4[count * 2];

            for (int i = 1; i < count; i++)
                points[i] = points[i - 1] + arc.Steps[i - 1];

            // The response flips the pattern to the other side of its direction of travel.
            Vector2 offset = new Vector2(points[count - 1].X + 1.5f, 0);
            for (int i = 0; i < count; i++)
            {
                points[count + i] = new Vector2(points[i].X, -points[i].Y) + offset;
                colours[i] = jump_colour;
                colours[count + i] = stream_colour;
            }

            return fitPoints(title, null, description, points, colours, default, new Vector2(300, 90), count, animateTransitions: false);
        }

        private static ModPreviewContent? removeStacksPreview;

        private static ModPreviewContent createRemoveStacksPreview(string title, string description)
        {
            const float label_width = 56f;
            const float row_height = 34f;

            return new ModPreviewContent(
                title,
                null,
                description,
                row_height * 2,
                contentWidth: ModPreviewContent.STANDARD_CONTENT_WIDTH,
                circles: new[]
                {
                    new PreviewCircleSpec(new Vector2(label_width + 24, row_height / 2), "1", PreviewTone.Accent, preview_circle_size, CustomColour: jump_colour),
                    new PreviewCircleSpec(new Vector2(label_width + 18, row_height / 2 - 6), "2", PreviewTone.Accent, preview_circle_size, CustomColour: jump_colour),
                    new PreviewCircleSpec(new Vector2(label_width + 124, row_height / 2), "3", PreviewTone.Accent, preview_circle_size, CustomColour: jump_colour),
                    new PreviewCircleSpec(new Vector2(label_width + 24, row_height * 1.5f), "1", PreviewTone.Accent, preview_circle_size, CustomColour: jump_colour),
                    new PreviewCircleSpec(new Vector2(label_width + 72, row_height * 1.5f), "2", PreviewTone.Accent, preview_circle_size, CustomColour: jump_colour),
                    new PreviewCircleSpec(new Vector2(label_width + 168, row_height * 1.5f), "3", PreviewTone.Accent, preview_circle_size, CustomColour: jump_colour),
                },
                labels: new[]
                {
                    new PreviewLabelSpec(new Vector2(0, row_height / 2), "Off", Emphasised: false),
                    new PreviewLabelSpec(new Vector2(0, row_height * 1.5f), "On", Emphasised: true),
                });
        }

        private static ModPreviewContent fitPoints(
            string title,
            string? value,
            string description,
            ReadOnlySpan<Vector2> points,
            ReadOnlySpan<Color4> colours,
            Color4 uniformColour,
            Vector2 maxSize,
            int groupSize,
            bool animateTransitions,
            float contentWidth = ModPreviewContent.STANDARD_CONTENT_WIDTH)
        {
            Vector2 min = points[0], max = points[0];

            for (int i = 1; i < points.Length; i++)
            {
                min = Vector2.ComponentMin(min, points[i]);
                max = Vector2.ComponentMax(max, points[i]);
            }

            Vector2 extent = Vector2.ComponentMax(max - min, new Vector2(0.001f));
            float scale = Math.Min(70, Math.Min((maxSize.X - preview_circle_size) / extent.X, (maxSize.Y - preview_circle_size) / extent.Y));
            Vector2 stageSize = (max - min) * scale + new Vector2(preview_circle_size);
            var circles = new PreviewCircleSpec[points.Length];
            bool hasPerPointColours = !colours.IsEmpty;

            for (int i = 0; i < points.Length; i++)
            {
                circles[i] = new PreviewCircleSpec(
                    (points[i] - min) * scale + new Vector2(preview_circle_size / 2),
                    PreviewCircleSpec.NumberText(i % groupSize + 1),
                    PreviewTone.Accent,
                    preview_circle_size,
                    ConnectToPrevious: i % groupSize != 0,
                    CustomColour: hasPerPointColours ? colours[i] : uniformColour);
            }

            return new ModPreviewContent(
                title,
                value,
                description,
                stageSize.Y,
                contentWidth: Math.Max(contentWidth, stageSize.X),
                circles: circles,
                animateTransitions: animateTransitions,
                centerStage: true,
                stageWidth: stageSize.X);
        }

        /// <summary>
        /// Watches every setting the spacing preview depends on and rebuilds it on the next hover after one changes.
        /// </summary>
        private sealed class SpacingPreviewSource : IDisposable
        {
            private readonly OsuModRandomV2 mod;
            private readonly Func<string> title;
            private readonly Func<string?> value;
            private readonly Func<string> description;
            private readonly SpacingPreviewKind kind;
            private readonly IUnbindable[] watched;
            private ModPreviewContent? content;

            public SpacingPreviewSource(OsuModRandomV2 mod, Func<string> title, Func<string?> value, Func<string> description, SpacingPreviewKind kind)
            {
                this.mod = mod;
                this.title = title;
                this.value = value;
                this.description = description;
                this.kind = kind;

                // Bursts follow stream spacing at burst spacing 1x, and the threshold rows use jump and stream spacing.
                watched = kind switch
                {
                    SpacingPreviewKind.Jumps => new[] { watch(mod.AimDistanceMultiplier), watch(mod.ExpoJumps) },
                    SpacingPreviewKind.Streams => new[] { watch(mod.StreamDistanceMultiplier), watch(mod.ExpoStreams) },
                    SpacingPreviewKind.Bursts => new[]
                    {
                        watch(mod.StreamDistanceMultiplier), watch(mod.ExpoStreams), watch(mod.BurstDistanceMultiplier), watch(mod.ExpoBursts),
                    },
                    _ => new[]
                    {
                        watch(mod.AimDistanceMultiplier), watch(mod.StreamDistanceMultiplier), watch(mod.ExpoJumps), watch(mod.ExpoStreams), watch(mod.Divisor),
                    },
                };
            }

            private IUnbindable watch<T>(IBindable<T> source)
            {
                var copy = source.GetBoundCopy();
                copy.BindValueChanged(_ => content = null);
                return copy;
            }

            public ModPreviewContent Content => content ??= mod.CreateSpacingPreview(title(), value(), description(), kind);

            public void Dispose()
            {
                foreach (var b in watched)
                    b.UnbindAll();
            }
        }

        public partial class ExpoJumpsSetting : SettingsCheckbox
        {
            private SpacingPreviewSource? preview;

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (SettingSourceObject is OsuModRandomV2 mod)
                    preview = new SpacingPreviewSource(mod, () => LabelText.ToString(), () => Current.Value ? "On" : "Off", () => TooltipText.ToString(), Kind);
            }

            protected virtual SpacingPreviewKind Kind => SpacingPreviewKind.Jumps;

            public override ITooltip GetCustomTooltip() => new ModPreviewTooltip(ColourProvider);

            public override object? TooltipContent => preview?.Content;

            protected override void Dispose(bool isDisposing)
            {
                preview?.Dispose();
                base.Dispose(isDisposing);
            }
        }

        public partial class ExpoStreamsSetting : ExpoJumpsSetting
        {
            protected override SpacingPreviewKind Kind => SpacingPreviewKind.Streams;
        }

        public partial class ExpoBurstsSetting : ExpoJumpsSetting
        {
            protected override SpacingPreviewKind Kind => SpacingPreviewKind.Bursts;
        }

        public partial class JumpSpacingSetting : SpacingSliderSetting<float>
        {
            private Bindable<bool>? expo;

            protected override string? HeaderValue => FormattableString.Invariant($"{Current.Value:0.0}×");

            protected override string Description => FormattableString.Invariant($"Now {Current.Value:0.0}× (grey patterns are for scale).");

            protected override SpacingPreviewKind Kind => SpacingPreviewKind.Jumps;

            protected virtual BindableBool GetExpo(OsuModRandomV2 mod) => mod.ExpoJumps;

            protected virtual bool StartsSection => true;

            [BackgroundDependencyLoader]
            private void load()
            {
                if (StartsSection)
                    SettingsSectionHeader.Attach(this, AddInternal, "Randomize", SettingsSectionHeader.FIRST_HEIGHT);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (SettingSourceObject is OsuModRandomV2 mod)
                {
                    expo = GetExpo(mod).GetBoundCopy();
                    expo.BindValueChanged(e =>
                    {
                        float limit = e.NewValue ? 5f : 2f;
                        if (Current is BindableNumber<float> bn)
                        {
                            bn.MaxValue = limit;
                            if (bn.Value > limit)
                                bn.Value = limit;
                        }
                    }, true);
                }
            }

            protected override void Dispose(bool isDisposing)
            {
                expo?.UnbindAll();
                base.Dispose(isDisposing);
            }
        }

        public partial class StreamSpacingSetting : JumpSpacingSetting
        {
            protected override BindableBool GetExpo(OsuModRandomV2 mod) => mod.ExpoStreams;

            protected override SpacingPreviewKind Kind => SpacingPreviewKind.Streams;

            protected override bool StartsSection => false;
        }

        public partial class BurstSpacingSetting : SpacingSliderSetting<float>
        {
            protected override string? HeaderValue => FormattableString.Invariant($"{Current.Value:0.0}×");

            protected override string Description => Current.Value > 1 || SettingSourceObject is OsuModRandomV2 { ExpoBursts.Value: true }
                ? FormattableString.Invariant($"Now {Current.Value:0.0}× (grey patterns are for scale).")
                : "Now same as streams (grey patterns are for scale).";

            protected override SpacingPreviewKind Kind => SpacingPreviewKind.Bursts;
        }

        public partial class StreamThresholdSetting : SpacingSliderSetting<int>
        {
            protected override SpacingPreviewKind Kind => SpacingPreviewKind.Threshold;

            protected override string? HeaderValue => FormattableString.Invariant($"1/{Current.Value}");

            protected override string Description => FormattableString.Invariant($"Notes closer than 1/{Current.Value} of a beat count as streams (pink). Everything else counts as jumps (blue).");
        }

        /// <summary>
        /// A slider whose tooltip is the spacing preview, updated while dragging.
        /// </summary>
        public abstract partial class SpacingSliderSetting<T> : SettingsSlider<T, PreviewSliderBar<T>>
            where T : struct, System.Numerics.INumber<T>, System.Numerics.IMinMaxValue<T>
        {
            private SpacingPreviewSource? preview;

            protected virtual string? HeaderValue => null;

            protected abstract string Description { get; }

            protected abstract SpacingPreviewKind Kind { get; }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (SettingSourceObject is OsuModRandomV2 mod)
                    preview = new SpacingPreviewSource(mod, () => LabelText.ToString(), () => HeaderValue, () => Description, Kind);
            }

            public override ITooltip GetCustomTooltip() => new ModPreviewTooltip(ColourProvider);

            public override object? TooltipContent => preview?.Content;

            protected override void Dispose(bool isDisposing)
            {
                preview?.Dispose();
                base.Dispose(isDisposing);
            }
        }

        public partial class RemoveStacksSetting : SettingsCheckbox
        {
            public override ITooltip GetCustomTooltip() => new ModPreviewTooltip(ColourProvider);

            public override object TooltipContent => removeStacksPreview ??= createRemoveStacksPreview(LabelText.ToString(), TooltipText.ToString());
        }

        public partial class MirroredResponsesSetting : AdvancedPatternToggle
        {
            public override ITooltip GetCustomTooltip() => new ModPreviewTooltip(ColourProvider);

            public override object TooltipContent => mirroredPreview ??= createMirroredPreview(LabelText.ToString(), TooltipText.ToString());
        }
    }

    /// <summary>
    /// Slider bar used by Random V2 settings. Inherits custom tooltip forwarding from <see cref="OsuSliderBar{T}"/>.
    /// </summary>
    public partial class PreviewSliderBar<T> : RoundedSliderBar<T>
        where T : struct, System.Numerics.INumber<T>, System.Numerics.IMinMaxValue<T>
    {
    }
}
