// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Skinning.Default;

namespace osu.Game.Rulesets.Osu.Mods
{
    // Patchsu (0012): Hidden, Traceable and hidden approach circles.
    public static partial class OsuGimmickMods
    {
        /// <summary>
        /// Whether each object counts as played with Hidden for the reading difficulty, or null to use the selected mods.
        /// </summary>
        public static Func<double, bool>? HiddenAt(IBeatmap beatmap, Mod[] mods)
        {
            if (beatmap.Gimmicks is not BeatmapGimmicks gimmicks)
                return null;

            var mafhamConfigAt = createMafhamConfigAt(gimmicks, mods);
            Func<double, bool>? mafhamAt = mafhamConfigAt != null ? t => mafhamConfigAt(t).HasValue : null;

            if (mafhamAt == null && !gimmicks.Sections.Any(changesVisibility))
                return null;

            var hiddenAt = visibilityAt(gimmicks, mods, mafhamAt).hidden;
            return t => hiddenAt(t) == hidden_full;
        }

        private const int hidden_approach_circles = 1;

        private const int hidden_full = 2;

        private static bool changesVisibility(GimmickSection s) => s.ForceHidden || s.HideApproachCircles || s.ForceTraceable;

        private static void applyVisibility(BeatmapGimmicks gimmicks, Mod[] mods, List<Mod> added, Func<double, bool>? mafhamAt = null)
        {
            if (mafhamAt == null && !gimmicks.Sections.Any(changesVisibility))
                return;

            var (hiddenAt, traceableAt) = visibilityAt(gimmicks, mods, mafhamAt);

            // one Hidden per level, the selected one keeps its own.
            var selectedHidden = mods.OfType<OsuModHidden>().FirstOrDefault();

            foreach (int level in new[] { hidden_approach_circles, hidden_full })
            {
                var hidden = selectedHidden?.OnlyFadeApproachCircles.Value == (level == hidden_approach_circles) ? selectedHidden : null;
                Func<double, bool> activeAt = t => hiddenAt(t) == level;

                if (hidden != null)
                    hidden.ActiveAt = activeAt;
                else if (occurs(gimmicks, activeAt))
                {
                    hidden = new OsuModHidden { ActiveAt = activeAt };
                    hidden.OnlyFadeApproachCircles.Value = level == hidden_approach_circles;
                    added.Add(hidden);
                }
            }

            var traceable = mods.OfType<OsuModTraceable>().FirstOrDefault();

            if (traceable != null)
                traceable.ActiveAt = traceableAt;
            else if (occurs(gimmicks, traceableAt))
                added.Add(new OsuModTraceable { ActiveAt = traceableAt });
        }

        /// <summary>
        /// The Hidden level (0, <see cref="hidden_approach_circles"/>, <see cref="hidden_full"/>) and whether Traceable applies at each time.
        /// The two can't both apply: a forced one wins over a selected one, forced Hidden over forced Traceable.
        /// </summary>
        private static (Func<double, int> hidden, Func<double, bool> traceable) visibilityAt(BeatmapGimmicks gimmicks, Mod[] mods, Func<double, bool>? mafhamAt = null)
        {
            var selectedHidden = mods.OfType<OsuModHidden>().FirstOrDefault();
            int hiddenSelected = selectedHidden == null ? 0 : selectedHidden.OnlyFadeApproachCircles.Value ? hidden_approach_circles : hidden_full;
            bool traceableSelected = mods.Any(m => m is OsuModTraceable);

            bool forcesHidden = selectedHidden != null || canForce(new OsuModHidden(), mods);
            bool forcesTraceable = traceableSelected || canForce(new OsuModTraceable(), mods);

            Func<GimmickSection, int> hiddenLevel = s => !forcesHidden ? 0 : s.ForceHidden ? hidden_full : s.HideApproachCircles ? hidden_approach_circles : 0;
            Func<GimmickSection, int> traceableLevel = s => forcesTraceable && s.ForceTraceable ? 1 : 0;

            return (hidden, traceable);

            int hidden(double t)
            {
                if (mafhamAt?.Invoke(t) == true)
                    return 0;

                int forced = forcedAt(gimmicks, t, hiddenLevel, selectedHidden != null);
                int level = levelWith(forced, hiddenSelected);

                // forced Traceable over selected Hidden.
                return level > 0 && forced <= 0 && forcedAt(gimmicks, t, traceableLevel, traceableSelected) > 0 ? 0 : level;
            }

            bool traceable(double t)
            {
                if (mafhamAt?.Invoke(t) == true)
                    return false;

                if (levelWith(forcedAt(gimmicks, t, traceableLevel, traceableSelected), traceableSelected ? 1 : 0) == 0)
                    return false;

                // forced Hidden over Traceable.
                return forcedAt(gimmicks, t, hiddenLevel, selectedHidden != null) <= 0;
            }
        }

        public static void BindTraceableSliderRestore(DrawableHitObject dho, Func<DrawableHitObject, bool> isActive)
        {
            if (dho is not DrawableSlider slider)
                return;

            slider.ApplyCustomUpdateState += (_, _) =>
            {
                if (!isActive(slider))
                    (slider.Body.Drawable as PlaySliderBody)?.RestoreDefaultColours();
            };
        }
    }
}
