// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Edit.Blueprints.Sliders
{
    public partial class SliderSelectionBlueprint
    {
        [Resolved]
        private OsuHitObjectComposer? composer { get; set; }

        private Slider displaySlider => DrawableObject?.HitObject as Slider ?? HitObject;
        private bool isPreviewGimmicks => composer?.PreviewGimmicks == true;
        private bool wasSuppressingHitAnimations;

        private void attachEndDragOrDisable()
        {
            if (isPreviewGimmicks)
            {
                TailOverlay.ShowEndDragMarker = false;
                return;
            }

            TailOverlay.EndDragMarker!.StartDrag += startAdjustingLength;
            TailOverlay.EndDragMarker.Drag += adjustLength;
            TailOverlay.EndDragMarker.EndDrag += endAdjustLength;
        }

        private void updateGimmickHitMarker()
        {
            bool suppressHitAnimations = showHitMarkers.Value && composer?.IsVisibilityModActiveAt(HitObject.StartTime) != true;
            HeadOverlay.ShowOverlapMarker = suppressHitAnimations;

            if (suppressHitAnimations)
            {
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
