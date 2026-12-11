// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Scoring;
using osu.Game.Rulesets.Osu.Utils;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): the difficulty of gimmick sections' objects: the sections' circle size, approach rate, overall difficulty and slider tick rate
    /// replace the beatmap's, then the selected difficulty mods apply, and Hard Rock where sections force it (flipping the objects) or take it off.
    /// Never selectable, never part of a score: see <see cref="OsuGimmickMods"/>.
    /// </summary>
    public class OsuModSectionDifficulty : Mod, IApplicableAfterBeatmapConversion, IApplicableToHitObject, IApplicableToHealthProcessor
    {
        public override string Name => "Section difficulty";
        public override string Acronym => "GSD";
        public override LocalisableString Description => "Difficulty set by the beatmap's gimmick sections.";
        public override ModType Type => ModType.System;
        public override bool UserPlayable => false;
        public override bool ValidForMultiplayer => false;
        public override bool ValidForMultiplayerAsFreeMod => false;

        private readonly BeatmapGimmicks gimmicks;
        private readonly Func<double, bool>? hardRockChangedAt;
        private readonly bool hardRockSelected;
        private readonly Mod[] selectedMods;
        private readonly double mapEnd;

        private IBeatmap beatmap = null!;
        private BeatmapDifficulty unmodifiedDifficulty = null!;

        /// <param name="gimmicks">The beatmap's gimmick sections.</param>
        /// <param name="hardRockChangedAt">Whether a top-level object starting at a time gets Hard Rock's state changed, or null for none.</param>
        /// <param name="hardRockSelected">Whether Hard Rock is selected (and so gets taken off where it's changed).</param>
        /// <param name="selectedMods">The selected mods.</param>
        /// <param name="mapEnd">The time gradual sections without an end end at.</param>
        public OsuModSectionDifficulty(BeatmapGimmicks gimmicks, Func<double, bool>? hardRockChangedAt, bool hardRockSelected, Mod[] selectedMods, double mapEnd)
        {
            this.gimmicks = gimmicks;
            this.hardRockChangedAt = hardRockChangedAt;
            this.hardRockSelected = hardRockSelected;
            this.selectedMods = selectedMods;
            this.mapEnd = mapEnd;
        }

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            this.beatmap = beatmap;

            // before any difficulty mod applies.
            unmodifiedDifficulty = beatmap.Difficulty.Clone();
        }

        public void ApplyToHitObject(HitObject hitObject)
        {
            double time = hitObject.StartTime;
            bool hardRockChanged = hardRockChangedAt?.Invoke(time) == true;

            if (!hardRockChanged && !gimmicks.Sections.Any(s => s.ChangesDifficulty && s.Contains(time)))
                return;

            var osuObject = (OsuHitObject)hitObject;

            // flipping twice takes a selected Hard Rock's flip off again.
            if (hardRockChanged)
                OsuHitObjectGenerationUtils.ReflectVerticallyAlongPlayfield(osuObject);

            var difficulty = unmodifiedDifficulty.Clone();

            // lazer's ranges, extended ones of Difficulty Adjust included.
            difficulty.CircleSize = valueAt(s => s.CircleSize, difficulty.CircleSize, 0, 11);
            difficulty.ApproachRate = valueAt(s => s.ApproachRate, difficulty.ApproachRate, -10, 11);
            difficulty.OverallDifficulty = valueAt(s => s.OverallDifficulty, difficulty.OverallDifficulty, 0, 11);
            difficulty.SliderTickRate = valueAt(s => s.SliderTickRate, (float)difficulty.SliderTickRate, 0.1f, 8);

            applyMods(difficulty, hardRockSelected != hardRockChanged);
            osuObject.ApplyDefaults(beatmap.ControlPointInfo, difficulty);

            float valueAt(Func<GimmickSection, float> value, float baseValue, float min, float max)
                => Math.Clamp(gimmicks.ValueAt(value, time, baseValue, mapEnd), min, max);
        }

        // the selected difficulty mods with Hard Rock only where it applies.
        private void applyMods(BeatmapDifficulty difficulty, bool hardRock)
        {
            var mods = selectedMods.Where(m => m is not OsuModHardRock);
            if (hardRock)
                mods = mods.Append(new OsuModHardRock());

            foreach (var mod in IApplicableToDifficulty.InApplicationOrder(mods))
                mod.ApplyToDifficulty(difficulty);
        }

        public void ApplyToHealthProcessor(HealthProcessor healthProcessor)
        {
            if (hardRockChangedAt == null || healthProcessor is not OsuHealthProcessor osuHealthProcessor)
                return;

            // misses take Hard Rock's HP where it's forced, the unmodified where it's taken off.
            var difficulty = unmodifiedDifficulty.Clone();
            applyMods(difficulty, !hardRockSelected);

            float drainRate = difficulty.DrainRate;
            osuHealthProcessor.DrainRateAt = t => hardRockChangedAt(t) ? drainRate : null;
        }
    }
}
