// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Edit.Blueprints.HitCircles
{
    public partial class HitCircleSelectionBlueprint
    {
        private bool wasSuppressingHitAnimations;

        [Resolved]
        private OsuHitObjectComposer? composer { get; set; }

        private void updateGimmickHitMarker(HitCircle displayObject)
        {
            bool suppressHitAnimations = showHitMarkers.Value && composer?.IsVisibilityModActiveAt(HitObject.StartTime) != true;
            marker.Alpha = suppressHitAnimations ? 1 : 0;

            if (suppressHitAnimations)
            {
                marker.UpdateFrom(displayObject);
                DrawableObject?.SuppressHitAnimations();
            }
            else if (wasSuppressingHitAnimations && DrawableObject != null)
            {
                if (DrawableObject.Result?.IsHit == true)
                    DrawableObject.RestoreHitAnimations();
                else
                    DrawableObject.RefreshStateTransforms();
            }

            wasSuppressingHitAnimations = suppressHitAnimations;
        }
    }
}
