// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//Patched for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Utils;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Configuration;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Skinning;
using osu.Game.Rulesets.Osu.Skinning.Default;
using osu.Game.Screens.Edit;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.Blueprints.HitCircles.Components
{
    /// <summary>
    /// Patchsu (0012): <see cref="HitCircleOverlapMarker"/> for the Gimmicks tab. The ring left on a passed note is split green/red for
    /// a required-key note (like its circle and approach circle), instead of taking the combo colour.
    /// </summary>
    public partial class GimmickHitCircleOverlapMarker : BlueprintPiece<HitCircle>
    {
        private const float ring_thickness = 4;

        private readonly RingPiece ring;
        private readonly Container splitRing;
        private readonly RingPiece leftRing;
        private readonly RingPiece rightRing;
        private readonly Container content;

        [Resolved]
        private EditorClock editorClock { get; set; } = null!;

        [Resolved]
        private ISkinSource skin { get; set; } = null!;

        private Bindable<bool> showHitMarkers = null!;

        /// <summary>
        /// The key the note must be hit with, set by the blueprint before <see cref="UpdateFrom"/>.
        /// </summary>
        public HitObjectRequiredKey RequiredKey { get; set; }

        /// <summary>
        /// Whether the split green/red ring is currently shown.
        /// </summary>
        public bool ShowsSplitRing => content.Alpha > 0 && splitRing.Alpha > 0;

        public GimmickHitCircleOverlapMarker()
        {
            Origin = Anchor.Centre;
            Size = OsuHitObject.OBJECT_DIMENSIONS;

            InternalChild = content = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    ring = new RingPiece(ring_thickness),
                    // Larger than the marker so the halves don't clip the ring as it grows.
                    splitRing = new Container
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        RelativeSizeAxes = Axes.Both,
                        Size = new Vector2(1.25f),
                        Alpha = 0,
                        Children = new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Width = 0.5f,
                                Masking = true,
                                Child = leftRing = new RingPiece(ring_thickness) { Anchor = Anchor.CentreRight },
                            },
                            new Container
                            {
                                Anchor = Anchor.TopRight,
                                Origin = Anchor.TopRight,
                                RelativeSizeAxes = Axes.Both,
                                Width = 0.5f,
                                Masking = true,
                                Child = rightRing = new RingPiece(ring_thickness) { Anchor = Anchor.CentreLeft },
                            },
                        },
                    },
                }
            };
        }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            showHitMarkers = config.GetBindable<bool>(OsuSetting.EditorShowHitMarkers);
        }

        public override void UpdateFrom(HitCircle hitObject)
        {
            base.UpdateFrom(hitObject);

            Scale = new Vector2(hitObject.Scale);

            double editorTime = editorClock.CurrentTime;
            double hitObjectTime = hitObject.StartTime;
            bool hasReachedObject = editorTime >= hitObjectTime;

            if (hasReachedObject && showHitMarkers.Value)
            {
                float alpha = Interpolation.ValueAt(editorTime, 0, 1f, hitObjectTime, hitObjectTime + HitCircleOverlapMarker.FADE_OUT_EXTENSION, Easing.In);
                float ringScale = Math.Clamp(Interpolation.ValueAt(editorTime, 0, 1f, hitObjectTime, hitObjectTime + HitCircleOverlapMarker.FADE_OUT_EXTENSION / 2, Easing.OutQuint), 0, 1);

                var scale = new Vector2(1 + 0.1f * ringScale);
                content.Alpha = 0.9f * (1 - alpha);

                if (RequiredKey != HitObjectRequiredKey.None)
                {
                    ring.Alpha = 0;
                    splitRing.Alpha = 1;
                    leftRing.Scale = rightRing.Scale = scale;

                    var (left, right) = RequiredKeyVisuals.GetHalfColours(RequiredKey);
                    leftRing.BorderColour = left;
                    rightRing.BorderColour = right;
                }
                else
                {
                    ring.Alpha = 1;
                    splitRing.Alpha = 0;
                    ring.Scale = scale;

                    if (hitObject is IHasComboInformation combo && content.Alpha > 0)
                        ring.BorderColour = combo.GetComboColour(skin);
                }
            }
            else
                content.Alpha = 0;
        }

        public override void Show()
        {
            // intentional no op so SelectionBlueprint Selection/Deselection logic doesn't touch us.
        }

        public override void Hide()
        {
            // intentional no op so SelectionBlueprint Selection/Deselection logic doesn't touch us.
        }
    }
}
