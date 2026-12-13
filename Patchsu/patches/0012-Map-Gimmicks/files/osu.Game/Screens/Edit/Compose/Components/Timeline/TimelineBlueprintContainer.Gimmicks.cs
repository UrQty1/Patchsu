// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using osu.Game.Rulesets.Edit;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    internal partial class TimelineBlueprintContainer
    {
        private readonly bool gimmickMode;

        public TimelineBlueprintContainer(HitObjectComposer composer, bool gimmickMode)
            : this(composer)
        {
            this.gimmickMode = gimmickMode;
        }
    }
}
