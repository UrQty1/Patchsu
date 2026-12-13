// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using osu.Framework.Graphics;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Input.Events;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    internal partial class TimelineBlueprintContainer
    {
        protected void NotifyHitObjectDrag(DragEvent e) => hitObjectDragged = e != null;
    }

    /// <summary>
    /// Patchsu (0012): timeline blueprint container for the gimmicks screen, creating <see cref="GimmickTimelineHitObjectBlueprint"/>s.
    /// </summary>
    internal partial class GimmickTimelineBlueprintContainer : TimelineBlueprintContainer
    {
        public GimmickTimelineBlueprintContainer(HitObjectComposer composer)
            : base(composer)
        {
        }

        protected override SelectionBlueprint<HitObject> CreateBlueprintFor(HitObject item)
            => new GimmickTimelineHitObjectBlueprint(item)
            {
                OnDragHandled = NotifyHitObjectDrag,
            };
    }

    internal partial class GimmickTimelineHitObjectBlueprint : TimelineHitObjectBlueprint
    {
        private readonly GimmickPointPiece gimmickPointPiece;

        public GimmickTimelineHitObjectBlueprint(HitObject item)
            : base(item)
        {
            EnableGimmickMode();

            AddInternal(gimmickPointPiece = new GimmickPointPiece(Item)
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.TopCentre,
                RelativePositionAxes = Axes.X,
            });
        }

        protected override bool ComputeIsMaskedAway(RectangleF maskingBounds)
            => ComputeGimmickMaskedAway(maskingBounds, gimmickPointPiece);
    }
}
