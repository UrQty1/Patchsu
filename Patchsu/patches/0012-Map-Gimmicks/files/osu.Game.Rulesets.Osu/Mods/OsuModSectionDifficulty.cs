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

        private static readonly Func<GimmickSection, float> getDrainRate = s => s.DrainRate;

        private static bool changesObjectDifficulty(GimmickSection s)
            => !float.IsNaN(s.CircleSize) || !float.IsNaN(s.ApproachRate) || !float.IsNaN(s.OverallDifficulty) || !float.IsNaN(s.SliderTickRate);

        public void ApplyToHitObject(HitObject hitObject) => ApplyToHitObjectIfModified(hitObject);

        internal bool ApplyToHitObjectIfModified(HitObject hitObject)
        {
            double time = hitObject.StartTime;
            bool hardRockChanged = hardRockChangedAt?.Invoke(time) == true;
            var objGimmick = hitObject.Gimmick;

            if (!hardRockChanged && objGimmick is not { ChangesDifficulty: true } && !gimmicks.Sections.Any(s => changesObjectDifficulty(s) && s.Contains(time)))
                return false;

            var osuObject = (OsuHitObject)hitObject;

            // flipping twice takes a selected Hard Rock's flip off again.
            if (hardRockChanged)
                OsuHitObjectGenerationUtils.ReflectVerticallyAlongPlayfield(osuObject);

            var difficulty = unmodifiedDifficulty.Clone();

            // lazer's ranges, extended ones of Difficulty Adjust included. Per-object values win over section values.
            difficulty.CircleSize = objectOrSection(objGimmick?.CircleSize ?? float.NaN, s => s.CircleSize, difficulty.CircleSize, 0, 11);
            difficulty.ApproachRate = objectOrSection(objGimmick?.ApproachRate ?? float.NaN, s => s.ApproachRate, difficulty.ApproachRate, -10, 11);
            difficulty.OverallDifficulty = objectOrSection(objGimmick?.OverallDifficulty ?? float.NaN, s => s.OverallDifficulty, difficulty.OverallDifficulty, 0, 11);
            difficulty.SliderTickRate = valueAt(s => s.SliderTickRate, (float)difficulty.SliderTickRate, 0.1f, 8);

            applyMods(difficulty, hardRockSelected != hardRockChanged);
            osuObject.ApplyDefaults(beatmap.ControlPointInfo, difficulty);
            return true;

            float objectOrSection(float objValue, Func<GimmickSection, float> sectionValue, float baseValue, float min, float max)
                => !float.IsNaN(objValue) ? Math.Clamp(objValue, min, max) : valueAt(sectionValue, baseValue, min, max);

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
            bool hasSectionDrain = gimmicks.Sections.Any(s => !float.IsNaN(s.DrainRate));

            if ((hardRockChangedAt == null && !hasSectionDrain) || healthProcessor is not OsuHealthProcessor osuHealthProcessor)
                return;

            // Precompute difficulty-mod lists and reuse a scratch difficulty so per-frame DrainRateAt allocates nothing.
            var modsWithoutHR = IApplicableToDifficulty.InApplicationOrder(selectedMods.Where(m => m is not OsuModHardRock)).ToArray();
            var modsWithHR = IApplicableToDifficulty.InApplicationOrder(selectedMods.Where(m => m is not OsuModHardRock).Append(new OsuModHardRock())).ToArray();
            var scratch = new BeatmapDifficulty();

            osuHealthProcessor.DrainRateAt = t =>
            {
                bool hardRockChanged = hardRockChangedAt?.Invoke(t) == true;
                bool sectionSetsDrain = hasSectionDrain && sectionChangesDrainAt(t);

                if (!hardRockChanged && !sectionSetsDrain)
                    return null;

                scratch.CircleSize = unmodifiedDifficulty.CircleSize;
                scratch.ApproachRate = unmodifiedDifficulty.ApproachRate;
                scratch.OverallDifficulty = unmodifiedDifficulty.OverallDifficulty;
                scratch.DrainRate = sectionSetsDrain
                    ? Math.Clamp(gimmicks.ValueAt(getDrainRate, t, unmodifiedDifficulty.DrainRate, mapEnd), 0, 10)
                    : unmodifiedDifficulty.DrainRate;

                var mods = hardRockSelected != hardRockChanged ? modsWithHR : modsWithoutHR;
                foreach (var mod in mods)
                    mod.ApplyToDifficulty(scratch);

                return scratch.DrainRate;
            };
        }

        private bool sectionChangesDrainAt(double time)
        {
            var sections = gimmicks.Sections;

            for (int i = 0; i < sections.Count && sections[i].StartTime <= time; i++)
            {
                if (!float.IsNaN(sections[i].DrainRate) && sections[i].Contains(time))
                    return true;
            }

            return false;
        }
    }
}
