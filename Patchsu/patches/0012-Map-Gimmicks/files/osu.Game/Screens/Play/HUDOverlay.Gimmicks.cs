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

        private void updateGimmickDisplayPosition()
        {
            if (GimmickDisplay == null)
                return;

            float? lowest = null;
            scanTopLeft(mainComponents, ref lowest);
            if (rulesetComponents != null)
                scanTopLeft(rulesetComponents, ref lowest);

            if (lowest.HasValue && DrawHeight - GimmickDisplay.DrawHeight > 0)
                GimmickDisplay.Y = Math.Clamp(ToLocalSpace(new Vector2(0, lowest.Value)).Y, 0, DrawHeight - GimmickDisplay.DrawHeight);
            else
                GimmickDisplay.Y = 0;

            static void scanTopLeft(SkinnableContainer components, ref float? lowestTopLeft)
            {
                for (int i = 0; i < components.Components.Count; i++)
                {
                    var element = components.Components[i];
                    if (element is LegacyHealthDisplay || element is DrawableGameplayLeaderboard)
                        continue;

                    var drawable = (Drawable)element;
                    if (!drawable.Anchor.HasFlag(Anchor.y0))
                        continue;

                    if (!drawable.Anchor.HasFlag(Anchor.TopLeft) && drawable.RelativeSizeAxes != Axes.X)
                        continue;

                    float bottom = drawable.ScreenSpaceDrawQuad.AABBFloat.BottomRight.Y;
                    if (lowestTopLeft == null || bottom > lowestTopLeft.Value)
                        lowestTopLeft = bottom;
                }
            }
        }
    }
}
