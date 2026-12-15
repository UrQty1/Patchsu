// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//Patched for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Graphics.Primitives;
using osu.Framework.Utils;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    public partial class TimelineHitObjectBlueprint
    {
        private bool gimmickMode;

        protected void EnableGimmickMode()
        {
            gimmickMode = true;
            RemoveInternal(samplePointPiece, true);
            RemoveInternal(sampleComponents, true);
        }

        protected bool ComputeGimmickMaskedAway(RectangleF maskingBounds, GimmickPointPiece gimmickPointPiece)
        {
            if (!base.ComputeIsMaskedAway(maskingBounds))
                return false;

            var rect = RectangleF.Union(ScreenSpaceDrawQuad.AABBFloat, circle.ScreenSpaceDrawQuad.AABBFloat);

            if (gimmickPointPiece.IsPresent)
                rect = RectangleF.Union(rect, gimmickPointPiece.ScreenSpaceDrawQuad.AABBFloat);

            if (difficultyPointPiece != null)
                rect = RectangleF.Union(rect, difficultyPointPiece.ScreenSpaceDrawQuad.AABBFloat);

            return !Precision.AlmostIntersects(maskingBounds, rect);
        }
    }
}
