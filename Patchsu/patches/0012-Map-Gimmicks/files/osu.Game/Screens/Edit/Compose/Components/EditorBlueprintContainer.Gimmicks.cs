// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using osu.Game.Rulesets.Edit;

namespace osu.Game.Screens.Edit.Compose.Components
{
    public abstract partial class EditorBlueprintContainer
    {
        private void bindComposerUsageEvents()
        {
            foreach (var obj in Composer.HitObjects)
                AddBlueprintFor(Composer.MapPlayfieldToBeatmapObject(obj.HitObject));

            usageEventBuffer = new HitObjectUsageEventBuffer(Composer.Playfield);
            usageEventBuffer.HitObjectUsageBegan += h => AddBlueprintFor(Composer.MapPlayfieldToBeatmapObject(h));
            usageEventBuffer.HitObjectUsageFinished += h => RemoveBlueprintFor(Composer.MapPlayfieldToBeatmapObject(h));
            usageEventBuffer.HitObjectUsageTransferred += (h, d) => TransferBlueprintFor(Composer.MapPlayfieldToBeatmapObject(h), d);
        }
    }
}
