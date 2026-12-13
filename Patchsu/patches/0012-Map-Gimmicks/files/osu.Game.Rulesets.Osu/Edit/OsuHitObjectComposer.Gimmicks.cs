// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Collections.Generic;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Rulesets.Osu.Edit
{
    public partial class OsuHitObjectComposer
    {
        private OsuGimmickEditorPreview gimmickPreview;

        protected override IBeatmap CreatePlayfieldBeatmap()
        {
            if (PreviewGimmicks)
            {
                gimmickPreview ??= new OsuGimmickEditorPreview(EditorBeatmap, Ruleset);
                return gimmickPreview.PreviewBeatmap;
            }

            return base.CreatePlayfieldBeatmap();
        }

        protected override IReadOnlyList<Mod> CreatePlayfieldMods()
        {
            if (PreviewGimmicks && gimmickPreview != null)
                return gimmickPreview.PreviewMods;

            return base.CreatePlayfieldMods();
        }

        public override HitObject MapBeatmapToPlayfieldObject(HitObject beatmapObject)
            => gimmickPreview?.MapBeatmapToPlayfieldObject(beatmapObject) ?? beatmapObject;

        public override HitObject MapPlayfieldToBeatmapObject(HitObject playfieldObject)
            => gimmickPreview?.MapPlayfieldToBeatmapObject(playfieldObject) ?? playfieldObject;

        internal bool IsVisibilityModActiveAt(double time)
            => gimmickPreview?.IsVisibilityModActiveAt(time) == true;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            gimmickPreview?.Attach(DrawableRuleset, action => Scheduler.AddOnce(action), RegeneratePlayfieldAutoplay);
        }

        protected override void Dispose(bool isDisposing)
        {
            gimmickPreview?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}
