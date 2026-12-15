//Created for Patchsu. Not affiliated with ppy Pty Ltd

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
