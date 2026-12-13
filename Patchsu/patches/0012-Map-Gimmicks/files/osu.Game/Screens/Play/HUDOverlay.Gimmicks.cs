// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using JetBrains.Annotations;
using osu.Framework.Graphics;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Play.HUD;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Screens.Play
{
    public partial class HUDOverlay
    {
        /// <summary>
        /// Patchsu (0012): top-left active gimmick indicator and mod-change display driver, or null if the beatmap has no gimmicks.
        /// </summary>
        [CanBeNull]
        public GameplayGimmickDisplay GimmickDisplay { get; private set; }

        [CanBeNull]
        private GimmickGameplayTimeline gimmickTimeline;

        private bool hasGimmickModChanges => gimmickTimeline?.HasModChanges == true;

        public HUDOverlay([CanBeNull] DrawableRuleset drawableRuleset, IReadOnlyList<Mod> mods, PlayerConfiguration configuration, [CanBeNull] GimmickGameplayTimeline gimmickTimeline)
            : this(drawableRuleset, mods, configuration)
        {
            this.gimmickTimeline = gimmickTimeline;

            if (gimmickTimeline != null)
            {
                GimmickDisplay = new GameplayGimmickDisplay(gimmickTimeline, ModDisplay, replayLoaded)
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    Margin = new MarginPadding { Left = 14, Top = 10 },
                };

                Add(GimmickDisplay);
                hideTargets.Add(GimmickDisplay);
            }
        }

        private float? lowestTopScreenSpaceLeftNoLeaderboard;

        private void updateGimmickDisplayPosition()
        {
            float? lowest = lowestTopScreenSpaceLeftNoLeaderboard;
            lowestTopScreenSpaceLeftNoLeaderboard = null;

            if (GimmickDisplay == null)
                return;

            if (lowest.HasValue && DrawHeight - GimmickDisplay.DrawHeight > 0)
                GimmickDisplay.Y = Math.Clamp(ToLocalSpace(new Vector2(0, lowest.Value)).Y, 0, DrawHeight - GimmickDisplay.DrawHeight);
            else
                GimmickDisplay.Y = 0;
        }

        private void trackLowestTopLeftForGimmicks(ISerialisableDrawable element, float bottom)
        {
            if (element is not DrawableGameplayLeaderboard
                && (lowestTopScreenSpaceLeftNoLeaderboard == null || bottom > lowestTopScreenSpaceLeftNoLeaderboard.Value))
                lowestTopScreenSpaceLeftNoLeaderboard = bottom;
        }
    }
}
