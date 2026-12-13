// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Play.HUD;

namespace osu.Game.Screens.Play
{
    public partial class HUDOverlay
    {
        /// <summary>
        /// Patchsu (0012): skinnable gimmick info display placed in <see cref="mainComponents"/>, if present in the active skin.
        /// </summary>
        [CanBeNull]
        public GameplayGimmickDisplay GimmickDisplay => mainComponents?.Components.OfType<GameplayGimmickDisplay>().FirstOrDefault();

        /// <summary>
        /// Patchsu (0012): controller driving <see cref="ModDisplay"/> transitions around gimmick mod changes, or null if none exist.
        /// </summary>
        [CanBeNull]
        internal GimmickModDisplayController GimmickModController { get; private set; }

        [CanBeNull]
        private GimmickGameplayTimeline gimmickTimeline;

        /// <summary>
        /// Patchsu (0012): precomputed gimmick timeline for the active beatmap, or null if the beatmap has no gimmicks.
        /// </summary>
        [CanBeNull]
        internal GimmickGameplayTimeline GimmickTimeline => gimmickTimeline;

        private bool hasGimmickModChanges => gimmickTimeline?.HasModChanges == true;

        public HUDOverlay([CanBeNull] DrawableRuleset drawableRuleset, IReadOnlyList<Mod> mods, PlayerConfiguration configuration, [CanBeNull] GimmickGameplayTimeline gimmickTimeline)
            : this(drawableRuleset, mods, configuration)
        {
            this.gimmickTimeline = gimmickTimeline;

            if (gimmickTimeline?.HasModChanges == true)
            {
                GimmickModController = new GimmickModDisplayController(gimmickTimeline, ModDisplay, replayLoaded);
                Add(GimmickModController);
            }
        }
    }
}
