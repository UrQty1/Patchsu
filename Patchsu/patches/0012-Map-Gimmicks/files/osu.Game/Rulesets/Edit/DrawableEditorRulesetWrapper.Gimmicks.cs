// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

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
