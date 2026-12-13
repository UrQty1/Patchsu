// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Linq;
using System.Threading;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Screens.Play
{
    public abstract partial class Player
    {
        /// <summary>
        /// Patchsu (0012): the selected mods plus the mods the beatmap's gimmick sections force (see <see cref="Rulesets.Ruleset.ApplyGimmickMods"/>).
        /// Only for building the playable beatmap and drawable ruleset; scores keep the selected mods.
        /// </summary>
        private Mod[] gimmickMods;
        private GimmickGameplayTimeline gimmickTimeline;

        private IBeatmap loadPlayableBeatmapWithGimmicks(Mod[] gameplayMods, CancellationToken cancellationToken)
        {
            gimmickMods = ruleset.ApplyGimmickMods(Beatmap.Value.Beatmap, gameplayMods);
            var playable = Beatmap.Value.GetPlayableBeatmap(ruleset.RulesetInfo, gimmickMods, cancellationToken);
            gimmickTimeline = ruleset.CreateGimmickTimeline(Beatmap.Value.Beatmap, playable, gameplayMods);
            return playable;
        }

        // Patchsu (0012): apply gimmick-only track adjustments (e.g. per-section speed mods) without duplicating selected mods.
        private void applyGimmickTrackAdjustments()
        {
            if (gimmickMods == null)
                return;

            foreach (var mod in gimmickMods)
            {
                if (mod is IApplicableToTrack trackMod && !GameplayState.Mods.Contains(mod))
                    trackMod.ApplyToTrack(GameplayClockContainer.AdjustmentsFromMods);
            }
        }
    }
}
