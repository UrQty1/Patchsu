//Created for Patchsu. Not affiliated with ppy Pty Ltd

namespace osu.Game.Rulesets.Edit
{
    internal partial class DrawableEditorRulesetWrapper<TObject>
    {
        internal void RegenerateAutoplay() => Scheduler.AddOnce(regenerateAutoplay);

        private void bindBeatmapHitObjects()
        {
            if (!ReferenceEquals(drawableRuleset.Beatmap, beatmap.PlayableBeatmap))
                return;

            beatmap.HitObjectAdded += hitObjectAdded;
            beatmap.HitObjectRemoved += hitObjectRemoved;
        }
    }
}
