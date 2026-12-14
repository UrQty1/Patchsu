// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Runtime.CompilerServices;
using System.Text;
using osu.Framework.Allocation;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;

namespace osu.Game.Skinning.Components
{
    /// <summary>
    /// Patchsu (0012): the active map gimmick section's values, the same texts the gimmick panel shows. Empty without gimmicks.
    /// </summary>
    public partial class BeatmapAttributeText
    {
        [Resolved]
        private HUDOverlay? gimmickHud { get; set; }

        [Resolved]
        private IGameplayClock? gimmickGameplayClock { get; set; }

        private bool gimmicksResolved;
        private GimmickGameplayTimeline? gimmickTimeline;
        private GimmickSectionState? gimmickState;
        private StringBuilder? gimmickBuilder;

        private int gimmickContentKey = int.MinValue;
        private int gimmickSeconds = int.MinValue;
        private int gimmickPercent = int.MinValue;
        private bool gimmickActive;
        private string gimmickMods = string.Empty;
        private string gimmickDifficulty = string.Empty;
        private string gimmickHPRules = string.Empty;
        private string gimmickFailRules = string.Empty;
        private string gimmickTimer = string.Empty;
        private string gimmickProgress = string.Empty;
        private string gimmickName = string.Empty;

        private static bool isGimmickAttribute(BeatmapAttribute attribute)
            => attribute >= BeatmapAttribute.GimmickSectionMods && attribute <= BeatmapAttribute.GimmickSectionName;

        /// <summary>
        /// The label of a gimmick attribute (see <see cref="isGimmickAttribute"/>).
        /// </summary>
        private string getGimmickLabel(BeatmapAttribute attribute)
        {
            switch (attribute)
            {
                case BeatmapAttribute.GimmickSectionMods:
                    return @"Gimmick mods";

                case BeatmapAttribute.GimmickSectionDifficulty:
                    return @"Gimmick difficulty";

                case BeatmapAttribute.GimmickSectionHPRules:
                    return @"Gimmick HP rules";

                case BeatmapAttribute.GimmickSectionFailRules:
                    return @"Gimmick fail rules";

                case BeatmapAttribute.GimmickSectionTimer:
                    resolveGimmicks();
                    return gimmickActive ? @"Gimmick ends in" : @"Next gimmick in";

                case BeatmapAttribute.GimmickSectionProgress:
                    return @"Gimmick progress";

                case BeatmapAttribute.GimmickSectionName:
                    return @"Gimmick";

                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// The value of a gimmick attribute (see <see cref="isGimmickAttribute"/>).
        /// </summary>
        private string getGimmickValue(BeatmapAttribute attribute)
        {
            switch (attribute)
            {
                case BeatmapAttribute.GimmickSectionMods:
                    resolveGimmicks();
                    return gimmickMods;

                case BeatmapAttribute.GimmickSectionDifficulty:
                    resolveGimmicks();
                    return gimmickDifficulty;

                case BeatmapAttribute.GimmickSectionHPRules:
                    resolveGimmicks();
                    return gimmickHPRules;

                case BeatmapAttribute.GimmickSectionFailRules:
                    resolveGimmicks();
                    return gimmickFailRules;

                case BeatmapAttribute.GimmickSectionTimer:
                    resolveGimmicks();
                    return gimmickTimer;

                case BeatmapAttribute.GimmickSectionProgress:
                    resolveGimmicks();
                    return gimmickProgress;

                case BeatmapAttribute.GimmickSectionName:
                    resolveGimmicks();
                    return gimmickName;

                default:
                    return string.Empty;
            }
        }

        private void resolveGimmicks()
        {
            if (gimmicksResolved)
                return;

            gimmicksResolved = true;
            gimmickTimeline = gimmickHud?.GimmickTimeline;

            if (gimmickTimeline == null || gimmickGameplayClock == null)
                return;

            gimmickState = new GimmickSectionState();
            gimmickBuilder = new StringBuilder(64);
            refreshGimmickValues();

            // Sections are time based, so poll the clock each frame and only rebuild the text when a shown value changes.
            OnUpdate += _ =>
            {
                if (refreshGimmickValues())
                    updateText();
            };
        }

        private bool refreshGimmickValues()
        {
            var timeline = gimmickTimeline!;
            var state = gimmickState!;
            double time = gimmickGameplayClock!.CurrentTime;
            double rate = Math.Max(0.1, Math.Abs(gimmickGameplayClock.GetTrueGameplayRate()));

            state.Update(timeline, time);

            // Keep the ended section's values for a moment; the next section may start right after it.
            bool holding = gimmickActive && state.IsHolding(time, rate);
            bool changed = false;

            if (!holding)
            {
                int modIntervalIdx = timeline.GetModIntervalIndexAt(time);
                var diff = timeline.GetDifficultyAt(time);

                var hash = new HashCode();
                hash.Add(state.IsActive);
                hash.Add(modIntervalIdx);
                for (int i = 0; i < state.ActiveSections.Count; i++)
                    hash.Add(RuntimeHelpers.GetHashCode(state.ActiveSections[i]));

                if (!state.IsActive && state.NextSection != null)
                    hash.Add(RuntimeHelpers.GetHashCode(state.NextSection));

                hash.Add(diff.ModifiesDifficulty);
                hash.Add(GimmickSectionState.QuantiseDifficulty(diff.CircleSize, diff.IsGradual));
                hash.Add(GimmickSectionState.QuantiseDifficulty(diff.ApproachRate, diff.IsGradual));
                hash.Add(GimmickSectionState.QuantiseDifficulty(diff.OverallDifficulty, diff.IsGradual));
                hash.Add(GimmickSectionState.QuantiseDifficulty(diff.DrainRate, diff.IsGradual));
                hash.Add(diff.ModifiesSliderTickRate ? GimmickSectionState.QuantiseDifficulty(diff.SliderTickRate, diff.IsGradual) : int.MinValue);

                int contentKey = hash.ToHashCode();

                if (contentKey != gimmickContentKey)
                {
                    gimmickContentKey = contentKey;
                    gimmickActive = state.IsActive;
                    changed = true;

                    // Like the panel's header: the active section's name, or the next one's while none is active (empty if unnamed).
                    string? name = gimmickActive ? state.ActiveName : state.NextSection?.Name;
                    gimmickName = string.IsNullOrWhiteSpace(name) ? string.Empty : name;

                    if (gimmickActive)
                    {
                        var builder = gimmickBuilder!;
                        gimmickMods = GimmickSectionState.FormatMods(builder, timeline, modIntervalIdx, state.ActiveSections) ?? string.Empty;
                        gimmickDifficulty = diff.ModifiesDifficulty ? GimmickSectionState.FormatDifficulty(builder, diff) : string.Empty;
                        gimmickHPRules = state.HPSection != null ? GimmickSectionState.FormatHPRules(builder, state.HPSection) ?? string.Empty : string.Empty;
                        gimmickFailRules = state.ActiveFailSections.Count > 0 ? GimmickSectionState.FormatFailRules(builder, state.ActiveFailSections) ?? string.Empty : string.Empty;
                    }
                    else
                        gimmickMods = gimmickDifficulty = gimmickHPRules = gimmickFailRules = string.Empty;
                }
            }

            // Timer: real seconds until the section ends (or the next one starts), -1 for none. Progress: whole percent, -1 for none.
            int seconds = holding ? 0 : state.IsActive || state.NextSection != null ? state.RemainingSeconds(time, rate) : -1;
            int percent = holding ? 100 : state.IsActive ? (int)(state.Progress(time) * 100) : -1;

            if (seconds != gimmickSeconds)
            {
                gimmickSeconds = seconds;
                gimmickTimer = seconds >= 0 ? GimmickSectionState.FormatTimer(seconds) : string.Empty;
                changed = true;
            }

            if (percent != gimmickPercent)
            {
                gimmickPercent = percent;
                gimmickProgress = percent >= 0 ? $"{percent}%" : string.Empty;
                changed = true;
            }

            return changed;
        }
    }
}
