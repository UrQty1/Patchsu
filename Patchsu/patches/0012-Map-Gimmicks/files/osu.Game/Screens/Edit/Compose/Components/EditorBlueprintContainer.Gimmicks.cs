//Created for Patchsu. Not affiliated with ppy Pty Ltd

#nullable disable

using osu.Game.Rulesets.Objects;

namespace osu.Game.Screens.Edit.Compose.Components
{
    public abstract partial class EditorBlueprintContainer
    {
        private void setKeepAlive(HitObject item, bool keepAlive)
            => Composer.Playfield.SetKeepAlive(Composer.MapBeatmapToPlayfieldObject(item), keepAlive);

        private void addPlayfieldBlueprint(HitObject item)
            => AddBlueprintFor(Composer.MapPlayfieldToBeatmapObject(item));

        private void bindComposerUsageEvents()
        {
            usageEventBuffer.HitObjectUsageBegan += addPlayfieldBlueprint;
            usageEventBuffer.HitObjectUsageFinished += h => RemoveBlueprintFor(Composer.MapPlayfieldToBeatmapObject(h));
            usageEventBuffer.HitObjectUsageTransferred += (h, d) => TransferBlueprintFor(Composer.MapPlayfieldToBeatmapObject(h), d);
        }
    }
}
