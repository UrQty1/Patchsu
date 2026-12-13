// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Primitives;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    public partial class TimelineHitObjectBlueprint
    {
        private bool gimmickMode;
        private GimmickPointPiece? gimmickPointPiece;

        public TimelineHitObjectBlueprint(HitObject item, bool gimmickMode)
            : this(item)
        {
            if (!gimmickMode)
                return;

            this.gimmickMode = true;
            RemoveInternal(samplePointPiece, true);
            RemoveInternal(sampleComponents, true);

            AddInternal(gimmickPointPiece = new GimmickPointPiece(Item)
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.TopCentre,
                RelativePositionAxes = Axes.X,
            });
        }

        private RectangleF unionPointPieceBounds(RectangleF rect)
        {
            if (!gimmickMode)
                return RectangleF.Union(rect, samplePointPiece.ScreenSpaceDrawQuad.AABBFloat);

            if (gimmickPointPiece is { IsPresent: true })
                return RectangleF.Union(rect, gimmickPointPiece.ScreenSpaceDrawQuad.AABBFloat);

            return rect;
        }
    }
}
