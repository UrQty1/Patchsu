// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Collections.Generic;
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

        /// <summary>
        /// Patchsu (0012): mods checked by <see cref="PlayerLoader"/> for <see cref="IPreparesInPlayerLoader"/> preparations,
        /// including forced gimmick mods such as per-section Mafham.
        /// </summary>
        internal IReadOnlyList<Mod> LoaderPreparationMods => gimmickMods ?? GameplayState?.Mods;

        private IBeatmap loadPlayableBeatmapWithGimmicks(Mod[] gameplayMods, CancellationToken cancellationToken)
        {
            gimmickMods = ruleset.ApplyGimmickMods(Beatmap.Value.Beatmap, gameplayMods);

            if (Configuration.PreparedByLoader)
            {
                for (int i = 0; i < gimmickMods.Length; i++)
                {
                    if (gimmickMods[i] is IPreparesInPlayerLoader prep)
                        prep.PreparedByLoader = true;
                }
            }

            var playable = Beatmap.Value.GetPlayableBeatmap(ruleset.RulesetInfo, gimmickMods, cancellationToken);
            gimmickTimeline = ruleset.CreateGimmickTimeline(Beatmap.Value.Beatmap, playable, gameplayMods);
            return playable;
        }

        /// <summary>
        /// Patchsu (0012): whether the beatmap's HP / fail gimmicks need the ruleset's health processor, over a mod's (Classic's classic health).
        /// </summary>
        private static bool gimmicksNeedRulesetHealth(IBeatmap beatmap)
            => beatmap.Gimmicks?.Sections.Any(s => s.HasHealthRules || !float.IsNaN(s.DrainRate) || s.ParsedMods.Any(m => m.Acronym == "NF")) == true;

        // Patchsu (0012): apply gimmick-only track adjustments (e.g. per-section speed mods) without duplicating selected mods,
        // and the player / HUD parts of mods forced by GimmickSection.Mods.
        private void applyGimmickTrackAdjustments()
        {
            if (gimmickMods == null)
                return;

            foreach (var mod in gimmickMods)
            {
                if (GameplayState.Mods.Contains(mod))
                    continue;

                if (mod is IApplicableToTrack trackMod)
                    trackMod.ApplyToTrack(GameplayClockContainer.AdjustmentsFromMods);

                if (mod is not IGimmickSectionMod)
                    continue;

                if (mod is IApplicableToPlayer playerMod)
                    playerMod.ApplyToPlayer(this);

                if (mod is IApplicableToHUD hudMod)
                    hudMod.ApplyToHUD(HUDOverlay);
            }
        }
    }
}
