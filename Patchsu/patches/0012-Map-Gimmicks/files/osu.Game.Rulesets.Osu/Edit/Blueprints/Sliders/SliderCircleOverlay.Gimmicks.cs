// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Edit.Blueprints.Sliders
{
    public partial class SliderCircleOverlay
    {
        public bool ShowOverlapMarker { get; set; } = true;

        public bool ShowEndDragMarker
        {
            get => showEndDragMarker;
            set
            {
                showEndDragMarker = value;
                if (endDragMarkerContainer != null)
                    endDragMarkerContainer.Alpha = value ? 1 : 0;
            }
        }

        private bool showEndDragMarker = true;

        private void updateOverlapMarker(HitCircle circle)
        {
            if (marker == null)
                return;

            marker.Alpha = ShowOverlapMarker ? 1 : 0;
            if (ShowOverlapMarker)
                marker.UpdateFrom(circle);
        }
    }
}
