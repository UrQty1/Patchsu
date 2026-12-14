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
    /// One Eye and Easy (<see cref="GimmickEasy"/>) likewise.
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
        private readonly Func<double, bool>? oneEyeChangedAt;
        private readonly bool oneEyeSelected;
        private readonly double mapEnd;

        private readonly Func<double, bool>? easyAt;

        // the difficulty mods for each combination of Hard Rock, One Eye and Easy (see StateOf).
        private readonly IApplicableToDifficulty[][] modsByState;

        private IBeatmap beatmap = null!;
        private BeatmapDifficulty unmodifiedDifficulty = null!;

        /// <param name="gimmicks">The beatmap's gimmick sections.</param>
        /// <param name="hardRockChangedAt">Whether a top-level object starting at a time gets Hard Rock's state changed, or null for none.</param>
        /// <param name="hardRockSelected">Whether Hard Rock is selected (and so gets taken off where it's changed).</param>
        /// <param name="selectedMods">The selected mods.</param>
        /// <param name="mapEnd">The time gradual sections without an end end at.</param>
        /// <param name="oneEyeChangedAt">Whether a top-level object starting at a time gets One Eye's state changed, or null for none.</param>
        /// <param name="oneEyeSelected">Whether One Eye is selected (and so gets taken off where it's changed).</param>
        /// <param name="oneEyeType">The optional <c>OsuModOneEye</c> type when patch 0500 is installed, or null.</param>
        /// <param name="easyAt">Whether a top-level object starting at a time gets a forced Easy, or null for none.</param>
        public OsuModSectionDifficulty(BeatmapGimmicks gimmicks, Func<double, bool>? hardRockChangedAt, bool hardRockSelected, Mod[] selectedMods, double mapEnd,
                                       Func<double, bool>? oneEyeChangedAt = null, bool oneEyeSelected = false, Type? oneEyeType = null, Func<double, bool>? easyAt = null)
        {
            this.gimmicks = gimmicks;
            this.hardRockChangedAt = hardRockChangedAt;
            this.hardRockSelected = hardRockSelected;
            this.oneEyeChangedAt = oneEyeChangedAt;
            this.oneEyeSelected = oneEyeSelected;
            this.mapEnd = mapEnd;
            this.easyAt = easyAt;

            modsByState = CreateModsByState(selectedMods, oneEyeType);
        }

        /// <summary>
        /// The selected difficulty mods without Hard Rock and One Eye, with them and a forced Easy for each <see cref="StateOf"/>.
        /// </summary>
        internal static IApplicableToDifficulty[][] CreateModsByState(Mod[] selectedMods, Type? oneEyeType)
        {
            var baseMods = selectedMods.Where(m => m is not OsuModHardRock && (oneEyeType == null || !oneEyeType.IsInstanceOfType(m))).ToArray();
            var oe = oneEyeType != null ? (Mod)Activator.CreateInstance(oneEyeType)! : null;
            var modsByState = new IApplicableToDifficulty[8][];

            for (int state = 0; state < 8; state++)
            {
                var mods = baseMods.AsEnumerable();

                if ((state & 1) != 0)
                    mods = mods.Append(new OsuModHardRock());
                if ((state & 2) != 0 && oe != null)
                    mods = mods.Append(oe);
                if ((state & 4) != 0)
                    mods = mods.Append(new OsuModEasy());

                modsByState[state] = IApplicableToDifficulty.InApplicationOrder(mods).ToArray();
            }

            return modsByState;
        }

        internal static int StateOf(bool hardRock, bool oneEye, bool easy) => (hardRock ? 1 : 0) | (oneEye ? 2 : 0) | (easy ? 4 : 0);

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
            bool oneEyeChanged = oneEyeChangedAt?.Invoke(time) == true;
            bool easy = easyAt?.Invoke(time) == true;
            var objGimmick = hitObject.Gimmick;

            if (!hardRockChanged && !oneEyeChanged && !easy && objGimmick is not { ChangesDifficulty: true } && !gimmicks.Sections.Any(s => changesObjectDifficulty(s) && s.Contains(time)))
                return false;

            var osuObject = (OsuHitObject)hitObject;

            // flipping twice takes a selected Hard Rock's flip off again.
            if (hardRockChanged)
                OsuHitObjectGenerationUtils.ReflectVerticallyAlongPlayfield(osuObject);

            var difficulty = unmodifiedDifficulty.Clone();

            // lazer's ranges (patch 13's extended ones when built in). Per-object values win over section values.
            difficulty.CircleSize = objectOrSection(objGimmick?.CircleSize ?? float.NaN, s => s.CircleSize, difficulty.CircleSize, GimmickDifficultyLimits.MIN_CIRCLE_SIZE, GimmickDifficultyLimits.MAX_CIRCLE_SIZE);
            difficulty.ApproachRate = objectOrSection(objGimmick?.ApproachRate ?? float.NaN, s => s.ApproachRate, difficulty.ApproachRate, GimmickDifficultyLimits.MIN_APPROACH_RATE, GimmickDifficultyLimits.MAX_APPROACH_RATE);
            difficulty.OverallDifficulty = objectOrSection(objGimmick?.OverallDifficulty ?? float.NaN, s => s.OverallDifficulty, difficulty.OverallDifficulty, GimmickDifficultyLimits.MIN_OVERALL_DIFFICULTY, GimmickDifficultyLimits.MAX_OVERALL_DIFFICULTY);
            difficulty.SliderTickRate = valueAt(s => s.SliderTickRate, (float)difficulty.SliderTickRate, 0.1f, 8);

            var mods = modsByState[StateOf(hardRockSelected != hardRockChanged, oneEyeSelected != oneEyeChanged, easy)];
            for (int i = 0; i < mods.Length; i++)
                mods[i].ApplyToDifficulty(difficulty);

            osuObject.ApplyDefaults(beatmap.ControlPointInfo, difficulty);
            return true;

            float objectOrSection(float objValue, Func<GimmickSection, float> sectionValue, float baseValue, float min, float max)
                => !float.IsNaN(objValue) ? Math.Clamp(objValue, min, max) : valueAt(sectionValue, baseValue, min, max);

            float valueAt(Func<GimmickSection, float> value, float baseValue, float min, float max)
                => Math.Clamp(gimmicks.ValueAt(value, time, baseValue, mapEnd), min, max);
        }

        public void ApplyToHealthProcessor(HealthProcessor healthProcessor)
        {
            bool hasSectionDrain = gimmicks.Sections.Any(s => !float.IsNaN(s.DrainRate));

            if ((hardRockChangedAt == null && easyAt == null && !hasSectionDrain) || healthProcessor is not OsuGimmickHealthProcessor osuHealthProcessor)
                return;

            // Reuse a scratch difficulty so per-frame DrainRateAt allocates nothing.
            var scratch = new BeatmapDifficulty();

            osuHealthProcessor.DrainRateAt = t =>
            {
                bool hardRockChanged = hardRockChangedAt?.Invoke(t) == true;
                bool sectionSetsDrain = hasSectionDrain && sectionChangesDrainAt(t);
                bool easy = easyAt?.Invoke(t) == true;

                if (!hardRockChanged && !sectionSetsDrain && !easy)
                    return null;

                scratch.CircleSize = unmodifiedDifficulty.CircleSize;
                scratch.ApproachRate = unmodifiedDifficulty.ApproachRate;
                scratch.OverallDifficulty = unmodifiedDifficulty.OverallDifficulty;
                scratch.DrainRate = sectionSetsDrain
                    ? Math.Clamp(gimmicks.ValueAt(getDrainRate, t, unmodifiedDifficulty.DrainRate, mapEnd), GimmickDifficultyLimits.MIN_DRAIN_RATE, GimmickDifficultyLimits.MAX_DRAIN_RATE)
                    : unmodifiedDifficulty.DrainRate;

                // a selected One Eye stays (sections changing it don't change HP).
                var mods = modsByState[StateOf(hardRockSelected != hardRockChanged, oneEyeSelected, easy)];
                for (int i = 0; i < mods.Length; i++)
                    mods[i].ApplyToDifficulty(scratch);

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
