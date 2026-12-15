// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//Patched for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Objects.Drawables;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Skinning.Argon
{
    public partial class ArgonMainCirclePiece
    {
        private ArgonSplitCircle? splitCircle;
        private bool splitVisualsActive;

        private bool applyRequiredKeyStateTransforms(ArmedState state)
        {
            var key = RequiredKeyVisuals.GetRequiredKey(drawableObject);

            if (key == HitObjectRequiredKey.None)
            {
                if (splitVisualsActive)
                {
                    splitVisualsActive = false;

                    if (splitCircle != null)
                        splitCircle.Alpha = 0;

                    outerFill.Alpha = withOuterFill ? 1 : 0;
                    outerGradient.Alpha = 1;
                    innerGradient.Alpha = 1;
                    innerFill.Alpha = 1;
                    kiaiContainer.Alpha = 1;
                    flash.Colour = accentColour.Value;
                }

                return false;
            }

            splitVisualsActive = true;

            if (splitCircle == null)
            {
                splitCircle = new ArgonSplitCircle(withOuterFill)
                {
                    Depth = 1,
                };
                AddInternal(splitCircle);
            }

            outerFill.Alpha = 0;
            outerGradient.Alpha = 0;
            innerGradient.Alpha = 0;
            innerFill.Alpha = 0;
            kiaiContainer.Alpha = 0;

            (Color4 left, Color4 right) = RequiredKeyVisuals.GetHalfColours(key);
            splitCircle.Alpha = 1;
            splitCircle.ResetAndApplyColours(left, right);
            flash.Colour = RequiredKeyVisuals.AllowedGreen;

            using (BeginAbsoluteSequence(drawableObject.HitStateUpdateTime))
            {
                switch (state)
                {
                    case ArmedState.Hit:
                        const double fade_out_time = 800;
                        const double flash_in_duration = 150;
                        const double resize_duration = 400;
                        const float shrink_size = 0.8f;

                        number.FadeOut(flash_in_duration / 2);

                        splitCircle.ApplyHitTransforms(drawableObject.HitStateUpdateTime, flash_in_duration, resize_duration, shrink_size);

                        border.TransformTo(nameof(BorderColour), ColourInfo.GradientVertical(
                            RequiredKeyVisuals.AllowedGreen.Opacity(0.5f),
                            RequiredKeyVisuals.AllowedGreen.Opacity(0)), fade_out_time);

                        border.ResizeTo(Size * shrink_size + new Vector2(border.BorderThickness), resize_duration, Easing.OutElasticHalf);

                        if (configHitLighting.Value)
                        {
                            flash.HitLighting = true;
                            flash.FadeTo(1, flash_in_duration, Easing.OutQuint);

                            this.FadeOut(fade_out_time, Easing.OutQuad);
                        }
                        else
                        {
                            flash.HitLighting = false;
                            flash.FadeTo(1, flash_in_duration, Easing.OutQuint)
                                 .Then()
                                 .FadeOut(flash_in_duration, Easing.OutQuint);

                            this.FadeOut(fade_out_time * 0.8f, Easing.OutQuad);
                        }

                        break;
                }
            }

            return true;
        }

        private partial class ArgonSplitCircle : CompositeDrawable
        {
            private readonly ArgonHalf leftHalf;
            private readonly ArgonHalf rightHalf;

            public ArgonSplitCircle(bool withOuterFill)
            {
                Size = circle_size;
                Anchor = Anchor.Centre;
                Origin = Anchor.Centre;

                InternalChildren = new Drawable[]
                {
                    new Container
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Size = new Vector2(circle_size.X / 2, circle_size.Y),
                        Masking = true,
                        Child = leftHalf = new ArgonHalf(withOuterFill, Anchor.CentreRight),
                    },
                    new Container
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        Size = new Vector2(circle_size.X / 2, circle_size.Y),
                        Masking = true,
                        Child = rightHalf = new ArgonHalf(withOuterFill, Anchor.CentreLeft),
                    },
                };
            }

            public void ResetAndApplyColours(Color4 left, Color4 right)
            {
                leftHalf.ResetAndApplyColour(left);
                rightHalf.ResetAndApplyColour(right);
            }

            public void ApplyHitTransforms(double hitStateUpdateTime, double flashInDuration, double resizeDuration, float shrinkSize)
            {
                leftHalf.ApplyHitTransforms(hitStateUpdateTime, flashInDuration, resizeDuration, shrinkSize);
                rightHalf.ApplyHitTransforms(hitStateUpdateTime, flashInDuration, resizeDuration, shrinkSize);
            }

            private partial class ArgonHalf : CompositeDrawable
            {
                private readonly bool withOuterFill;
                private readonly Circle outerFill;
                private readonly Circle outerGradient;
                private readonly Circle innerGradient;
                private readonly Circle innerFill;

                public ArgonHalf(bool withOuterFill, Anchor anchor)
                {
                    this.withOuterFill = withOuterFill;

                    Size = circle_size;
                    Anchor = anchor;
                    Origin = Anchor.Centre;

                    InternalChildren = new Drawable[]
                    {
                        outerFill = new Circle
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Size = circle_size - new Vector2(1),
                            Alpha = withOuterFill ? 1 : 0,
                        },
                        outerGradient = new Circle
                        {
                            Size = new Vector2(OUTER_GRADIENT_SIZE),
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                        },
                        innerGradient = new Circle
                        {
                            Size = new Vector2(INNER_GRADIENT_SIZE),
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                        },
                        innerFill = new Circle
                        {
                            Size = new Vector2(INNER_FILL_SIZE),
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                        },
                    };
                }

                public void ResetAndApplyColour(Color4 colour)
                {
                    outerFill.ClearTransforms();
                    outerGradient.ClearTransforms();
                    innerGradient.ClearTransforms();
                    innerFill.ClearTransforms();

                    outerFill.Alpha = withOuterFill ? 1 : 0;
                    outerGradient.Alpha = 1;
                    outerGradient.Size = new Vector2(OUTER_GRADIENT_SIZE);
                    innerGradient.Alpha = 1;
                    innerFill.Alpha = 1;

                    outerFill.Colour = innerFill.Colour = colour.Darken(4);
                    outerGradient.Colour = ColourInfo.GradientVertical(colour, colour.Darken(0.1f));
                    innerGradient.Colour = ColourInfo.GradientVertical(colour.Darken(0.5f), colour.Darken(0.6f));
                }

                public void ApplyHitTransforms(double hitStateUpdateTime, double flashInDuration, double resizeDuration, float shrinkSize)
                {
                    using (BeginAbsoluteSequence(hitStateUpdateTime))
                    {
                        outerFill.FadeOut(flashInDuration, Easing.OutQuint);
                        innerFill.FadeOut(flashInDuration, Easing.OutQuint);
                        innerGradient.FadeOut(flashInDuration, Easing.OutQuint);

                        using (BeginDelayedSequence(flashInDuration / 12))
                        {
                            outerGradient.ResizeTo(OUTER_GRADIENT_SIZE * shrinkSize, resizeDuration, Easing.OutElasticHalf);

                            outerGradient
                                .FadeColour(Color4.White, 80)
                                .Then()
                                .FadeOut(flashInDuration);
                        }
                    }
                }
            }
        }
    }
}
