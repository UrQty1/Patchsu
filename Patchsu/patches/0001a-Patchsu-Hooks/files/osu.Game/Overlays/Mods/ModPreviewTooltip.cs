//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.Mods
{
    /// <summary>
    /// Implemented by a <see cref="Rulesets.Mods.Mod"/> that provides custom visual setting tooltips in <see cref="ModCustomisationPanel"/>.
    /// </summary>
    public interface IHasModSettingPreview
    {
        /// <summary>
        /// Builds the visual tooltip content for <paramref name="setting"/>, or returns <c>null</c> to use the default text tooltip.
        /// </summary>
        ModPreviewContent? CreateSettingPreview(IBindable setting);

        /// <summary>
        /// Builds the visual tooltip content for <paramref name="setting"/> with optional access to the currently selected beatmap.
        /// </summary>
        ModPreviewContent? CreateSettingPreview(IBindable setting, WorkingBeatmap? beatmap) => CreateSettingPreview(setting);

        /// <summary>
        /// Optionally subscribes <paramref name="invalidate"/> to other bindables that affect <paramref name="setting"/>'s preview.
        /// </summary>
        IDisposable? SubscribePreviewDependencies(IBindable setting, Action invalidate) => null;
    }

    /// <summary>
    /// Helper for tracking additional bindables that invalidate a mod setting's preview tooltip.
    /// </summary>
    public sealed class ModPreviewSubscription : IDisposable
    {
        private readonly List<IUnbindable> copies = new List<IUnbindable>();

        public ModPreviewSubscription Watch<T>(IBindable<T> source, Action onChange)
        {
            var copy = source.GetBoundCopy();
            copy.BindValueChanged(_ => onChange());
            copies.Add(copy);
            return this;
        }

        public void Dispose()
        {
            foreach (var copy in copies)
                copy.UnbindAll();

            copies.Clear();
        }
    }

    internal interface IModPreviewSettingsTarget
    {
        void AttachModPreviewSource(object source, IBindable bindable);
    }

    internal interface IModPreviewSliderOwnerTarget
    {
        IHasCustomTooltip? CustomTooltipOwner { get; set; }
    }

    public static class ModPreviewColours
    {
        // Fallback accent only when no OverlayColourProvider is available; active objects resolve colourProvider.Colour2.
        public static readonly Color4 FallbackAccent = Color4Extensions.FromHex(@"47eb55");
        public static readonly Color4 Muted = new Color4(0.52f, 0.56f, 0.53f, 1f);
        public static readonly Color4 GrayscaleDecoy = new Color4(0.56f, 0.58f, 0.57f, 1f);
        public static readonly Color4 Ghost = new Color4(0.78f, 0.82f, 0.80f, 1f);
        public static readonly Color4 Tick = Color4.White;
    }

    public enum PreviewTone
    {
        Accent,
        Muted,
        GrayscaleDecoy,
        Ghost,
    }

    public enum PreviewCircleStyle
    {
        Normal,
        Muted,
        Ghost,
        OutlineGhost,
        DecoyCross,
        DecoyNumber,
    }

    public readonly record struct PreviewCircleSpec(
        Vector2 Position,
        string Text,
        PreviewTone Tone,
        float Size = 20f,
        PreviewCircleStyle Style = PreviewCircleStyle.Normal,
        float Opacity = 1f,
        float Brightness = 1f,
        float ApproachRingScale = 0f,
        bool ConnectToPrevious = false,
        Color4? CustomColour = null
    )
    {
        private static readonly string[] number_texts =
        {
            "1", "2", "3", "4", "5", "6", "7", "8",
            "9", "10", "11", "12", "13", "14", "15", "16",
        };

        public static string NumberText(int oneBased) => (uint)(oneBased - 1) < (uint)number_texts.Length
            ? number_texts[oneBased - 1]
            : oneBased.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public readonly record struct PreviewSliderSpec(
        Vector2 Start,
        Vector2 End,
        PreviewTone Tone,
        float Diameter = 20f,
        string HeadText = "",
        int Repeats = 0,
        int Ticks = 0,
        float Opacity = 1f
    );

    public readonly record struct PreviewLabelSpec(
        Vector2 Position,
        string Text,
        bool Emphasised = false,
        Color4? Colour = null,
        Anchor Origin = Anchor.CentreLeft,
        float FontSize = 14f,
        bool SubtleAnnotation = false,
        bool CenterSymbol = false
    );

    public readonly record struct PreviewBeatTickSpec(
        float X,
        float TopY,
        float BottomY,
        float Alpha = 0.35f,
        float Width = 1.4f
    );

    public readonly record struct PreviewConnectorSpec(
        Vector2 From,
        Vector2 To,
        float Alpha = 0.24f,
        float Width = 1.3f
    );

    public readonly record struct PreviewBracketSpec(
        float X1,
        float X2,
        float Y,
        string Label,
        Color4? Colour = null
    );

    public readonly record struct PreviewArrowSpec(
        Vector2 Position,
        IconUsage Icon,
        float Size = 8.5f,
        float Alpha = 0.55f
    );

    public sealed class ModPreviewContent
    {
        // Single flat native ModTooltip surface (10px H / 9px V padding, 340px outer width across standard cards).
        public const float STANDARD_CONTENT_WIDTH = 320f;
        public const float OUTER_PADDING_H = 10f;
        public const float OUTER_PADDING_V = 9f;
        public const float STANDARD_STAGE_WIDTH = STANDARD_CONTENT_WIDTH;
        public const float STAGE_LABEL_WIDTH = 78f;

        public static float DiagramStartX(float circleDiameter) => STAGE_LABEL_WIDTH + 2f + circleDiameter / 2f;

        public readonly float ContentWidth;
        public readonly float StageWidth;
        public readonly string HeaderTitle;
        public readonly string? HeaderValue;
        public readonly string Description;
        public readonly float StageHeight;
        public readonly PreviewCircleSpec[] Circles;
        public readonly PreviewSliderSpec[] Sliders;
        public readonly PreviewLabelSpec[] Labels;
        public readonly PreviewBeatTickSpec[] BeatTicks;
        public readonly PreviewConnectorSpec[] Connectors;
        public readonly PreviewBracketSpec[] Brackets;
        public readonly PreviewArrowSpec[] Arrows;
        public readonly bool AnimateTransitions;
        public readonly bool CenterStage;

        public ModPreviewContent(
            string headerTitle,
            string? headerValue,
            string description,
            float stageHeight,
            float contentWidth = STANDARD_CONTENT_WIDTH,
            PreviewCircleSpec[]? circles = null,
            PreviewSliderSpec[]? sliders = null,
            PreviewLabelSpec[]? labels = null,
            PreviewBeatTickSpec[]? beatTicks = null,
            PreviewConnectorSpec[]? connectors = null,
            PreviewBracketSpec[]? brackets = null,
            PreviewArrowSpec[]? arrows = null,
            bool animateTransitions = false,
            bool centerStage = false,
            float? stageWidth = null)
        {
            ContentWidth = contentWidth;
            StageWidth = stageWidth ?? contentWidth;
            HeaderTitle = headerTitle;
            HeaderValue = headerValue;
            Description = description;
            StageHeight = stageHeight;
            Circles = circles ?? Array.Empty<PreviewCircleSpec>();
            Sliders = sliders ?? Array.Empty<PreviewSliderSpec>();
            Labels = labels ?? Array.Empty<PreviewLabelSpec>();
            BeatTicks = beatTicks ?? Array.Empty<PreviewBeatTickSpec>();
            Connectors = connectors ?? Array.Empty<PreviewConnectorSpec>();
            Brackets = brackets ?? Array.Empty<PreviewBracketSpec>();
            Arrows = arrows ?? Array.Empty<PreviewArrowSpec>();
            AnimateTransitions = animateTransitions;
            CenterStage = centerStage;
        }
    }

    /// <summary>
    /// Shared osu!lazer-styled visual tooltip for mod settings.
    /// Matches <see cref="Graphics.Cursor.OsuTooltipContainer.OsuTooltip"/> surface, corner radius, shadow, and typography
    /// (keeping an opaque background so rich diagrams stay legible over mod settings),
    /// supporting both static structured diagrams and smoothly animated circle transitions.
    /// </summary>
    public partial class ModPreviewTooltip : VisibilityContainer, ITooltip<ModPreviewContent>
    {
        private const double transition_duration = 200;
        private const float animated_line_alpha = 0.35f;
        private const float header_height = 18f;

        private readonly OverlayColourProvider? explicitColourProvider;

        [Resolved(canBeNull: true)]
        private OverlayColourProvider? resolvedColourProvider { get; set; }

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        private OverlayColourProvider? effectiveColourProvider => explicitColourProvider ?? resolvedColourProvider;

        private Container headerContainer = null!;
        private OsuSpriteText headerTitle = null!;
        private OsuSpriteText headerValue = null!;
        private OsuTextFlowContainer description = null!;
        private Container stage = null!;

        private Container<AnimatedPreviewLine>? animatedLinesLayer;
        private Container<OsuSpriteText>? animatedLabelsLayer;
        private Container<ArgonPreviewCirclePiece>? animatedCirclesLayer;

        private readonly List<ArgonPreviewCirclePiece> activeCircles = new List<ArgonPreviewCirclePiece>();
        private readonly List<AnimatedPreviewLine> activeLines = new List<AnimatedPreviewLine>();
        private readonly List<OsuSpriteText> activeLabels = new List<OsuSpriteText>();

        private ModPreviewContent? current;

        public ModPreviewTooltip(OverlayColourProvider? colourProvider = null)
        {
            explicitColourProvider = colourProvider;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            AutoSizeAxes = Axes.Both;
            AutoSizeEasing = Easing.OutPow10;
            Masking = true;
            CornerRadius = 5;

            EdgeEffect = new EdgeEffectParameters
            {
                Type = EdgeEffectType.Shadow,
                Colour = Color4.Black.Opacity(0.15f),
                Radius = 5f,
                Roundness = 5f,
            };

            Color4 cardBg = colours.Gray2;
            Color4 content1 = effectiveColourProvider?.Content1 ?? Color4.White;
            Color4 content2 = effectiveColourProvider?.Content2 ?? colours.GrayD;

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = cardBg,
                },
                new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Padding = new MarginPadding { Horizontal = ModPreviewContent.OUTER_PADDING_H, Vertical = ModPreviewContent.OUTER_PADDING_V },
                    Spacing = new Vector2(0, 5),
                    Children = new Drawable[]
                    {
                        headerContainer = new Container
                        {
                            Width = ModPreviewContent.STANDARD_CONTENT_WIDTH,
                            Height = header_height,
                            Children = new Drawable[]
                            {
                                headerTitle = new OsuSpriteText
                                {
                                    Anchor = Anchor.BottomLeft,
                                    Origin = Anchor.BottomLeft,
                                    Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                                    Colour = content1,
                                    UseFullGlyphHeight = true,
                                },
                                headerValue = new OsuSpriteText
                                {
                                    Anchor = Anchor.BottomRight,
                                    Origin = Anchor.BottomRight,
                                    Y = -0.5f,
                                    Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                                    Colour = content2,
                                    UseFullGlyphHeight = true,
                                }
                            }
                        },
                        description = new OsuTextFlowContainer(f =>
                        {
                            f.Font = OsuFont.Style.Caption1;
                            f.Colour = content2;
                        })
                        {
                            Width = ModPreviewContent.STANDARD_CONTENT_WIDTH,
                            ParagraphSpacing = -0.1f,
                            AutoSizeAxes = Axes.Y,
                        },
                        stage = new Container
                        {
                            Width = ModPreviewContent.STANDARD_STAGE_WIDTH,
                            Margin = new MarginPadding { Top = 5 },
                        }
                    }
                }
            };
        }

        public void SetContent(ModPreviewContent content)
        {
            if (ReferenceEquals(content, current))
                return;

            bool hasHeader = !string.IsNullOrEmpty(content.HeaderTitle) || !string.IsNullOrEmpty(content.HeaderValue);
            headerContainer.Alpha = hasHeader ? 1 : 0;
            headerContainer.Height = hasHeader ? header_height : 0f;
            headerContainer.BypassAutoSizeAxes = hasHeader ? Axes.None : Axes.Y;

            headerTitle.Text = content.HeaderTitle;
            headerValue.Text = content.HeaderValue ?? string.Empty;
            headerValue.Alpha = string.IsNullOrEmpty(content.HeaderValue) ? 0 : 1;

            bool hasDesc = !string.IsNullOrEmpty(content.Description);
            if (current?.Description != content.Description)
                description.Text = content.Description;
            description.Alpha = hasDesc ? 1 : 0;
            description.BypassAutoSizeAxes = hasDesc ? Axes.None : Axes.Y;

            stage.Anchor = content.CenterStage ? Anchor.TopCentre : Anchor.TopLeft;
            stage.Origin = content.CenterStage ? Anchor.TopCentre : Anchor.TopLeft;

            Color4 content1 = effectiveColourProvider?.Content1 ?? Color4.White;
            Color4 content2 = effectiveColourProvider?.Content2 ?? colours.GrayD;
            Color4 secondary = effectiveColourProvider?.Foreground1 ?? colours.Gray9;
            Color4 schemeAccent = effectiveColourProvider?.Colour2 ?? ModPreviewColours.FallbackAccent;

            Color4 resolveTone(PreviewTone tone, Color4? customColour = null) => customColour ?? tone switch
            {
                PreviewTone.Accent => schemeAccent,
                PreviewTone.GrayscaleDecoy => ModPreviewColours.GrayscaleDecoy,
                PreviewTone.Ghost => ModPreviewColours.Ghost,
                _ => ModPreviewColours.Muted,
            };

            if (content.AnimateTransitions)
            {
                double duration = current is { AnimateTransitions: true } && IsPresent ? transition_duration : 0;

                headerContainer.ResizeWidthTo(content.ContentWidth, duration, Easing.OutQuint);
                description.ResizeWidthTo(content.ContentWidth, duration, Easing.OutQuint);
                stage.ResizeTo(new Vector2(content.StageWidth, content.StageHeight), duration, Easing.OutQuint);

                if (duration == 0 || animatedCirclesLayer == null || animatedLinesLayer == null || animatedLabelsLayer == null)
                {
                    clearAnimatedState();
                    stage.Clear();
                    stage.Children = new Drawable[]
                    {
                        animatedLinesLayer = new Container<AnimatedPreviewLine> { RelativeSizeAxes = Axes.Both },
                        animatedLabelsLayer = new Container<OsuSpriteText> { RelativeSizeAxes = Axes.Both },
                        animatedCirclesLayer = new Container<ArgonPreviewCirclePiece> { RelativeSizeAxes = Axes.Both },
                    };
                }

                updateAnimatedCircles(content.Circles, resolveTone, content2, duration);
                updateAnimatedLabels(content.Labels, content1, secondary, duration);

                current = content;
                return;
            }

            current = content;
            clearAnimatedState();

            headerContainer.FinishTransforms();
            description.FinishTransforms();
            stage.FinishTransforms();

            headerContainer.Width = content.ContentWidth;
            description.Width = content.ContentWidth;
            stage.Size = new Vector2(content.StageWidth, content.StageHeight);
            stage.Clear();

            // 1. Neutral alignment ticks
            foreach (var tick in content.BeatTicks)
            {
                stage.Add(new Box
                {
                    Position = new Vector2(tick.X - tick.Width / 2f, tick.TopY),
                    Size = new Vector2(tick.Width, Math.Max(1f, tick.BottomY - tick.TopY)),
                    Colour = ModPreviewColours.Tick,
                    Alpha = tick.Alpha,
                });
            }

            // 2. Shift connector lines
            foreach (var conn in content.Connectors)
            {
                Vector2 diff = conn.To - conn.From;
                stage.Add(new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.CentreLeft,
                    Position = conn.From,
                    Width = diff.Length,
                    Height = conn.Width,
                    Rotation = MathHelper.RadiansToDegrees(MathF.Atan2(diff.Y, diff.X)),
                    Colour = Color4.White,
                    Alpha = conn.Alpha,
                    EdgeSmoothness = new Vector2(1),
                });
            }

            // 3. Neutral measurement brackets
            foreach (var bracket in content.Brackets)
                stage.Add(new PreviewBracketPiece(bracket, secondary));

            // 4. Arrows
            foreach (var arrow in content.Arrows)
            {
                stage.Add(new SpriteIcon
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.Centre,
                    Position = arrow.Position,
                    Size = new Vector2(arrow.Size),
                    Icon = arrow.Icon,
                    Colour = content2,
                    Alpha = arrow.Alpha,
                });
            }

            // 5. Sliders
            foreach (var slider in content.Sliders)
                stage.Add(new ArgonPreviewSliderPiece(slider, resolveTone(slider.Tone)));

            // 6. Dotted follow points between consecutive hit circles
            for (int i = 1; i < content.Circles.Length; i++)
            {
                if (!content.Circles[i].ConnectToPrevious)
                    continue;

                Vector2 from = content.Circles[i - 1].Position;
                Vector2 to = content.Circles[i].Position;
                Vector2 diff = to - from;
                float dist = diff.Length;
                float margin = Math.Max(content.Circles[i - 1].Size, content.Circles[i].Size) * 0.5f + 7f;
                float usable = dist - margin * 2f;
                if (usable < 4f)
                    continue;

                Vector2 dir = diff / dist;
                int dotCount = Math.Clamp((int)MathF.Round(usable / 11f) + 1, 2, 10);
                for (int d = 0; d < dotCount; d++)
                {
                    float frac = dotCount == 1 ? 0.5f : (float)d / (dotCount - 1);
                    Vector2 pos = from + dir * (margin + frac * usable);
                    stage.Add(new FastCircle
                    {
                        Anchor = Anchor.TopLeft,
                        Origin = Anchor.Centre,
                        Position = pos,
                        Size = new Vector2(3.2f),
                        Colour = content2,
                        Alpha = 0.48f,
                    });
                }
            }

            // 7. Circles (earlier combo number renders on top)
            for (int i = content.Circles.Length - 1; i >= 0; i--)
                stage.Add(new ArgonPreviewCirclePiece(content.Circles[i], resolveTone(content.Circles[i].Tone, content.Circles[i].CustomColour)));

            // 8. Labels
            foreach (var label in content.Labels)
            {
                float size = label.SubtleAnnotation ? 13.5f : Math.Max(14f, label.FontSize);
                stage.Add(new OsuSpriteText
                {
                    Anchor = Anchor.TopLeft,
                    Origin = label.Origin,
                    Position = label.Position,
                    Text = label.Text,
                    Font = OsuFont.Torus.With(size: size, weight: FontWeight.SemiBold),
                    Colour = label.Colour ?? (label.Emphasised ? content1 : secondary),
                    UseFullGlyphHeight = !label.CenterSymbol,
                });
            }
        }

        private void clearAnimatedState()
        {
            activeCircles.Clear();
            activeLines.Clear();
            activeLabels.Clear();
            animatedLinesLayer = null;
            animatedLabelsLayer = null;
            animatedCirclesLayer = null;
        }

        private void updateAnimatedCircles(PreviewCircleSpec[] targets, Func<PreviewTone, Color4?, Color4> resolveTone, Color4 lineColour, double duration)
        {
            Vector2 spawn = activeCircles.Count > 0 ? activeCircles[^1].Position : Vector2.Zero;

            for (int i = 0; i < targets.Length; i++)
            {
                var target = targets[i];
                Color4 colour = resolveTone(target.Tone, target.CustomColour);
                ArgonPreviewCirclePiece piece;

                if (i < activeCircles.Count)
                {
                    piece = activeCircles[i];
                    piece.UpdateDynamicVisual(target.Text, colour, target.Style);
                    piece.MoveTo(target.Position, duration, Easing.OutQuint);
                }
                else
                {
                    bool grow = duration > 0;
                    piece = new ArgonPreviewCirclePiece(target, colour)
                    {
                        Position = grow ? spawn : target.Position,
                        Scale = new Vector2(grow ? 0.5f : 1f),
                        Alpha = grow ? 0f : target.Opacity,
                    };

                    animatedCirclesLayer!.Add(piece);
                    activeCircles.Add(piece);

                    piece.MoveTo(target.Position, duration, Easing.OutQuint);
                    piece.ScaleTo(1f, duration, Easing.OutQuint);
                    piece.FadeTo(target.Opacity, duration, Easing.OutQuint);
                }

                if (i == 0)
                    continue;

                if (i > activeLines.Count)
                {
                    var line = new AnimatedPreviewLine(activeCircles[i - 1], piece, lineColour) { Alpha = 0 };
                    animatedLinesLayer!.Add(line);
                    activeLines.Add(line);
                }

                activeLines[i - 1].FadeTo(target.ConnectToPrevious ? animated_line_alpha : 0f, duration, Easing.OutQuint);
            }

            Vector2 sink = targets.Length > 0 ? targets[^1].Position : Vector2.Zero;

            for (int i = activeCircles.Count - 1; i >= targets.Length; i--)
            {
                var piece = activeCircles[i];
                piece.MoveTo(sink, duration, Easing.OutQuint);
                piece.ScaleTo(0.5f, duration, Easing.OutQuint);
                piece.FadeOut(duration, Easing.OutQuint).Expire();
                activeCircles.RemoveAt(i);

                if (i > 0)
                {
                    activeLines[i - 1].FadeOut(duration, Easing.OutQuint).Expire();
                    activeLines.RemoveAt(i - 1);
                }
            }
        }

        private void updateAnimatedLabels(PreviewLabelSpec[] targets, Color4 content1, Color4 secondary, double duration)
        {
            for (int i = 0; i < targets.Length; i++)
            {
                var target = targets[i];
                Color4 col = target.Colour ?? (target.Emphasised ? content1 : secondary);

                if (i < activeLabels.Count)
                {
                    var existing = activeLabels[i];
                    existing.Text = target.Text;
                    existing.Colour = col;
                    existing.MoveTo(target.Position, duration, Easing.OutQuint);
                    continue;
                }

                float size = target.SubtleAnnotation ? 13.5f : Math.Max(14f, target.FontSize);
                var label = new OsuSpriteText
                {
                    Anchor = Anchor.TopLeft,
                    Origin = target.Origin,
                    Position = target.Position,
                    Text = target.Text,
                    Font = OsuFont.Torus.With(size: size, weight: FontWeight.SemiBold),
                    Colour = col,
                    UseFullGlyphHeight = !target.CenterSymbol,
                    Alpha = duration > 0 ? 0f : 1f,
                };

                animatedLabelsLayer!.Add(label);
                label.FadeIn(duration, Easing.OutQuint);
                activeLabels.Add(label);
            }

            for (int i = activeLabels.Count - 1; i >= targets.Length; i--)
            {
                activeLabels[i].FadeOut(duration, Easing.OutQuint).Expire();
                activeLabels.RemoveAt(i);
            }
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            if (animatedLinesLayer == null || animatedLinesLayer.Count == 0)
                return;

            var children = animatedLinesLayer.Children;
            for (int i = 0; i < children.Count; i++)
                children[i].UpdateGeometry();
        }

        protected override void PopIn() => this.FadeIn(200, Easing.OutQuint);
        protected override void PopOut() => this.FadeOut(200, Easing.OutQuint);
        public void Move(Vector2 pos) => Position = pos;
    }

    internal partial class AnimatedPreviewLine : Box
    {
        public readonly ArgonPreviewCirclePiece From;
        public readonly ArgonPreviewCirclePiece To;

        private Vector2 lastFrom = new Vector2(float.NaN);
        private Vector2 lastTo = new Vector2(float.NaN);

        public AnimatedPreviewLine(ArgonPreviewCirclePiece from, ArgonPreviewCirclePiece to, Color4 colour)
        {
            From = from;
            To = to;
            Anchor = Anchor.TopLeft;
            Origin = Anchor.CentreLeft;
            Height = 2f;
            Colour = colour;
            EdgeSmoothness = new Vector2(1);
        }

        public void UpdateGeometry()
        {
            Vector2 from = From.Position;
            Vector2 to = To.Position;
            if (from == lastFrom && to == lastTo)
                return;

            lastFrom = from;
            lastTo = to;

            Vector2 diff = to - from;
            Position = from;
            Width = diff.Length;
            Rotation = MathHelper.RadiansToDegrees(MathF.Atan2(diff.Y, diff.X));
        }
    }

    public partial class ArgonPreviewCirclePiece : Container
    {
        private PreviewCircleSpec spec;
        private Color4 resolvedColour;

        private FastCircle? border;
        private FastCircle? edge;
        private FastCircle? ring;
        private FastCircle? inner;
        private OsuSpriteText? digitText;

        public ArgonPreviewCirclePiece(PreviewCircleSpec spec, Color4 resolvedColour)
        {
            this.spec = spec;
            this.resolvedColour = resolvedColour;
            Anchor = Anchor.TopLeft;
            Origin = Anchor.Centre;
            Position = spec.Position;
            Size = new Vector2(spec.Size);
            Alpha = spec.Opacity;

            if (spec.Brightness < 0.999f)
                Colour = new Color4(spec.Brightness, spec.Brightness, spec.Brightness, 1f);
        }

        public void UpdateDynamicVisual(string text, Color4 colour, PreviewCircleStyle style)
        {
            bool textChanged = spec.Text != text;
            bool colourChanged = resolvedColour != colour || spec.Style != style;

            if (!textChanged && !colourChanged)
                return;

            spec = spec with { Text = text, Style = style };
            resolvedColour = colour;

            if (!IsLoaded)
                return;

            if (digitText != null && textChanged)
                digitText.Text = text;

            if (colourChanged && border != null && edge != null && ring != null && inner != null)
                applyRingColours();
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            var children = new List<Drawable>();

            if (spec.ApproachRingScale > 1.01f)
            {
                float ringDiameter = spec.Size * spec.ApproachRingScale;
                children.Add(new CircularContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(ringDiameter),
                    Masking = true,
                    BorderThickness = 1.4f,
                    BorderColour = resolvedColour.Opacity(0.88f),
                    Child = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Alpha = 0,
                        AlwaysPresent = true,
                    }
                });
            }

            if (spec.Style == PreviewCircleStyle.Ghost)
            {
                children.Add(new SpriteIcon
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(spec.Size * 0.56f),
                    Icon = FontAwesome.Solid.Times,
                    Colour = resolvedColour.Opacity(0.58f),
                });

                InternalChildren = children;
                return;
            }

            if (spec.Style == PreviewCircleStyle.OutlineGhost)
            {
                children.Add(new CircularContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Size = new Vector2(0.96f),
                    Masking = true,
                    BorderThickness = 2.0f,
                    BorderColour = resolvedColour.Opacity(0.82f),
                    Child = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = resolvedColour.Opacity(0.16f),
                    }
                });

                InternalChildren = children;
                return;
            }

            // FastCircle layers avoid per-circle masking so tooltips batch into minimal draw calls.
            children.Add(border = new FastCircle
            {
                RelativeSizeAxes = Axes.Both,
            });
            children.Add(edge = new FastCircle
            {
                RelativeSizeAxes = Axes.Both,
                Size = new Vector2(0.88f),
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            children.Add(ring = new FastCircle
            {
                RelativeSizeAxes = Axes.Both,
                Size = new Vector2(0.82f),
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            children.Add(inner = new FastCircle
            {
                RelativeSizeAxes = Axes.Both,
                Size = new Vector2(0.56f),
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });

            applyRingColours();

            if (spec.Style == PreviewCircleStyle.DecoyCross)
            {
                children.Add(new SpriteIcon
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(spec.Size * 0.46f),
                    Icon = FontAwesome.Solid.Times,
                    Colour = Color4.White,
                });
            }
            else if (spec.Style != PreviewCircleStyle.Muted || !string.IsNullOrEmpty(spec.Text))
            {
                float fontScale = spec.Text.Length >= 2 ? 0.62f : 0.78f;
                children.Add(digitText = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Text = spec.Text,
                    Font = OsuFont.Torus.With(size: Math.Max(14f, spec.Size * fontScale), weight: FontWeight.Bold),
                    Colour = Color4.White,
                    UseFullGlyphHeight = false,
                });
            }

            InternalChildren = children;
        }

        private void applyRingColours()
        {
            if (spec.Style == PreviewCircleStyle.Muted)
            {
                // Pre-dimmed opaque Argon rings prevent multiplicative alpha bleed-through.
                border!.Colour = new Color4(0.47f, 0.51f, 0.48f, 1f);
                edge!.Colour = new Color4(0.11f, 0.14f, 0.12f, 1f);
                ring!.Colour = new Color4(0.32f, 0.36f, 0.33f, 1f);
                inner!.Colour = new Color4(0.16f, 0.19f, 0.17f, 1f);
                return;
            }

            Color4 accent = resolvedColour;
            border!.Colour = new Color4(1f, 1f, 1f, accent.A);
            edge!.Colour = accent.Darken(3.2f);
            ring!.Colour = ColourInfo.GradientVertical(accent, accent.Darken(0.18f));
            inner!.Colour = ColourInfo.GradientVertical(accent.Darken(0.95f), accent.Darken(1.25f));
        }
    }

    public partial class ArgonPreviewSliderPiece : Container
    {
        private readonly PreviewSliderSpec spec;
        private readonly Color4 resolvedColour;

        public ArgonPreviewSliderPiece(PreviewSliderSpec spec, Color4 resolvedColour)
        {
            this.spec = spec;
            this.resolvedColour = resolvedColour;
            Anchor = Anchor.TopLeft;
            Origin = Anchor.TopLeft;
            Alpha = spec.Opacity;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Vector2 start = spec.Start;
            Vector2 end = spec.End;
            Vector2 diff = end - start;
            float len = diff.Length;
            float angleRad = MathF.Atan2(diff.Y, diff.X);
            float angleDeg = MathHelper.RadiansToDegrees(angleRad);
            float outerD = spec.Diameter * 0.76f;
            float borderThickness = Math.Max(1.7f, spec.Diameter * 0.105f);

            bool isMuted = spec.Tone == PreviewTone.Muted;
            Color4 trackBorder = new Color4(0.45f, 0.49f, 0.46f, 1f);
            Color4 trackFill = new Color4(0.14f, 0.17f, 0.15f, 1f);

            AddInternal(new Container
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.CentreLeft,
                Position = new Vector2(
                    start.X - MathF.Cos(angleRad) * (outerD / 2f),
                    start.Y - MathF.Sin(angleRad) * (outerD / 2f)),
                Rotation = angleDeg,
                Size = new Vector2(len + outerD, outerD),
                Masking = true,
                CornerRadius = outerD / 2f,
                BorderThickness = borderThickness,
                BorderColour = trackBorder,
                Child = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = trackFill,
                }
            });

            if (spec.Ticks > 0)
            {
                bool isShort = len < spec.Diameter * 1.6f;
                Vector2 tickStart = isShort
                    ? start + new Vector2(MathF.Cos(angleRad), MathF.Sin(angleRad)) * (spec.Diameter * 0.45f)
                    : start;
                Vector2 tickEnd = end;

                for (int t = 1; t <= spec.Ticks; t++)
                {
                    float frac = (float)t / (spec.Ticks + 1);
                    Vector2 pos = Vector2.Lerp(tickStart, tickEnd, frac);
                    AddInternal(new FastCircle
                    {
                        Anchor = Anchor.TopLeft,
                        Origin = Anchor.Centre,
                        Position = pos,
                        Size = new Vector2(2.6f),
                        Colour = Color4.White.Opacity(isMuted ? 0.42f : 0.50f),
                    });
                }
            }

            if (spec.Repeats > 0)
            {
                float armLen = spec.Diameter * 0.27f;
                float armThick = Math.Max(1.6f, spec.Diameter * 0.095f);
                Vector2 chevronPos = end + new Vector2(MathF.Cos(angleRad), MathF.Sin(angleRad)) * 0.6f;

                AddInternal(new Container
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.Centre,
                    Position = chevronPos,
                    Rotation = angleDeg,
                    Size = new Vector2(spec.Diameter),
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.CentreLeft,
                            Position = new Vector2(-armLen * 0.44f, 0),
                            Size = new Vector2(armLen, armThick),
                            Rotation = -42f,
                            Colour = Color4.White.Opacity(isMuted ? 0.58f : 0.66f),
                            EdgeSmoothness = new Vector2(1),
                        },
                        new Box
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.CentreLeft,
                            Position = new Vector2(-armLen * 0.44f, 0),
                            Size = new Vector2(armLen, armThick),
                            Rotation = 42f,
                            Colour = Color4.White.Opacity(isMuted ? 0.58f : 0.66f),
                            EdgeSmoothness = new Vector2(1),
                        },
                    }
                });
            }
            else
            {
                AddInternal(new CircularContainer
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.Centre,
                    Position = end,
                    Size = new Vector2(outerD * 0.60f),
                    Masking = true,
                    BorderThickness = 1.0f,
                    BorderColour = Color4.White.Opacity(isMuted ? 0.24f : 0.42f),
                    Child = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Alpha = 0,
                        AlwaysPresent = true,
                    }
                });
            }

            AddInternal(new ArgonPreviewCirclePiece(new PreviewCircleSpec(
                start,
                spec.HeadText,
                spec.Tone,
                spec.Diameter,
                isMuted ? PreviewCircleStyle.Muted : PreviewCircleStyle.Normal
            ), resolvedColour));
        }
    }

    public partial class PreviewBracketPiece : Container
    {
        private readonly PreviewBracketSpec spec;
        private readonly Color4 fallbackColour;

        public PreviewBracketPiece(PreviewBracketSpec spec, Color4 fallbackColour)
        {
            this.spec = spec;
            this.fallbackColour = fallbackColour;
            Anchor = Anchor.TopLeft;
            Origin = Anchor.TopLeft;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            float left = Math.Min(spec.X1, spec.X2);
            float width = Math.Max(2f, Math.Abs(spec.X2 - spec.X1));
            const float tick_h = 5.5f;
            Color4 col = spec.Colour ?? fallbackColour;

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    Position = new Vector2(left, spec.Y),
                    Size = new Vector2(width, 1.5f),
                    Colour = col,
                    Alpha = 0.75f,
                },
                new Box
                {
                    Position = new Vector2(left, spec.Y - tick_h / 2f),
                    Size = new Vector2(1.5f, tick_h),
                    Colour = col,
                    Alpha = 0.88f,
                },
                new Box
                {
                    Position = new Vector2(left + width - 1.5f, spec.Y - tick_h / 2f),
                    Size = new Vector2(1.5f, tick_h),
                    Colour = col,
                    Alpha = 0.88f,
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(left + width / 2f, spec.Y + 4f),
                    Text = spec.Label,
                    Font = OsuFont.Torus.With(size: 13.5f, weight: FontWeight.SemiBold),
                    Colour = col,
                    UseFullGlyphHeight = true,
                }
            };
        }
    }
}
