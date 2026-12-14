// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Bubbles for objects starting in its gimmick sections, and judgements shown outside them.
    /// The bubbles Bubbles adds for other objects are removed (seeking back over them makes Bubbles remove earlier bubbles early).
    /// </summary>
    public class GimmickBubbles : OsuModBubbles, IApplicableToDrawableRuleset<OsuHitObject>, IApplicableToDrawableHitObject, IUpdatableByPlayfield, IGimmickSectionMod
    {
        public required Func<double, bool> ActiveAt { get; init; }

        private PlayfieldAdjustmentContainer bubbles = null!;

        void IApplicableToDrawableRuleset<OsuHitObject>.ApplyToDrawableRuleset(DrawableRuleset<OsuHitObject> drawableRuleset)
        {
            ApplyToDrawableRuleset(drawableRuleset);
            bubbles = drawableRuleset.Overlays.OfType<PlayfieldAdjustmentContainer>().Last();
        }

        void IApplicableToDrawableHitObject.ApplyToDrawableHitObject(DrawableHitObject drawableObject)
        {
            ApplyToDrawableHitObject(drawableObject);

            drawableObject.OnNewResult += (drawable, _) =>
            {
                if (drawable is not DrawableOsuHitObject || drawable.HitObject is Slider or SpinnerTick || ActiveAt(drawable.HitObject.StartTime))
                    return;

                bubbles.Children[^1].Expire();
            };
        }

        public void Update(Playfield playfield) => playfield.DisplayJudgements.Value = !ActiveAt(playfield.Clock.CurrentTime);
    }
}
