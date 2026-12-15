//Created for Patchsu. Not affiliated with ppy Pty Ltd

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

#if PATCHSU_EXTENDED_DIFFICULTY
            pastLimits = false;
            pastLimitsSectionDrain = gimmicks.Sections.Any(s => !float.IsNaN(s.DrainRate));
            PatchsuDifficultyLimits.SetObjectsPastLazerLimits(beatmap, false);
#endif
        }

        private static readonly Func<GimmickSection, float> getDrainRate = s => s.DrainRate;

        public void ApplyToHitObject(HitObject hitObject) => ApplyToHitObjectIfModified(hitObject);

        internal bool ApplyToHitObjectIfModified(HitObject hitObject)
        {
            double time = hitObject.StartTime;
            bool hardRockChanged = hardRockChangedAt?.Invoke(time) == true;
            bool oneEyeChanged = oneEyeChangedAt?.Invoke(time) == true;
            bool easy = easyAt?.Invoke(time) == true;
            var objGimmick = hitObject.Gimmick;

            bool modified = hardRockChanged || oneEyeChanged || easy || objGimmick is { ChangesDifficulty: true };
            float cs = objectOrSection(objGimmick?.CircleSize ?? float.NaN, s => s.CircleSize, unmodifiedDifficulty.CircleSize);
            float ar = objectOrSection(objGimmick?.ApproachRate ?? float.NaN, s => s.ApproachRate, unmodifiedDifficulty.ApproachRate);
            float od = objectOrSection(objGimmick?.OverallDifficulty ?? float.NaN, s => s.OverallDifficulty, unmodifiedDifficulty.OverallDifficulty);
            float ticks = objectOrSection(float.NaN, s => s.SliderTickRate, (float)unmodifiedDifficulty.SliderTickRate);

            if (!modified)
            {
#if PATCHSU_EXTENDED_DIFFICULTY
                checkPastLimits(hitObject, beatmap.Difficulty, StateOf(hardRockSelected, oneEyeSelected, false));
#endif
                return false;
            }

            var osuObject = (OsuHitObject)hitObject;

            // flipping twice takes a selected Hard Rock's flip off again.
            if (hardRockChanged)
                OsuHitObjectGenerationUtils.ReflectVerticallyAlongPlayfield(osuObject);

            var difficulty = unmodifiedDifficulty.Clone();

            // lazer's ranges (patch 13's extended ones when built in). Per-object values win over section values.
            difficulty.CircleSize = Math.Clamp(cs, GimmickDifficultyLimits.MIN_CIRCLE_SIZE, GimmickDifficultyLimits.MAX_CIRCLE_SIZE);
            difficulty.ApproachRate = Math.Clamp(ar, GimmickDifficultyLimits.MIN_APPROACH_RATE, GimmickDifficultyLimits.MAX_APPROACH_RATE);
            difficulty.OverallDifficulty = Math.Clamp(od, GimmickDifficultyLimits.MIN_OVERALL_DIFFICULTY, GimmickDifficultyLimits.MAX_OVERALL_DIFFICULTY);
            difficulty.SliderTickRate = Math.Clamp(ticks, 0.1f, 8);

            int state = StateOf(hardRockSelected != hardRockChanged, oneEyeSelected != oneEyeChanged, easy);
            var mods = modsByState[state];
            for (int i = 0; i < mods.Length; i++)
                mods[i].ApplyToDifficulty(difficulty);

#if PATCHSU_EXTENDED_DIFFICULTY
            checkPastLimits(hitObject, difficulty, state);
#endif
            osuObject.ApplyDefaults(beatmap.ControlPointInfo, difficulty);
            return true;

            float objectOrSection(float objValue, Func<GimmickSection, float> sectionValue, float baseValue)
            {
                if (!float.IsNaN(objValue))
                    return objValue;

                float value = gimmicks.DifficultyAt(sectionValue, time, baseValue, mapEnd, out var source);
                modified |= source != null;
                return value;
            }
        }

#if PATCHSU_EXTENDED_DIFFICULTY
        private bool pastLimits;
        private bool pastLimitsSectionDrain;
        private BeatmapDifficulty? pastLimitsScratch;

        /// <summary>
        /// Patchsu (0013): tells the star rating when a real object (not a decoy or fake note) plays past vanilla lazer's limits,
        /// its section's HP included.
        /// </summary>
        private void checkPastLimits(HitObject hitObject, BeatmapDifficulty difficulty, int state)
        {
            if (pastLimits || hitObject.Gimmick is { IsDecoy: true } or { IsFakeNote: true })
                return;

            bool past = PatchsuDifficultyLimits.IsPastLazerLimits(difficulty, 0);

            if (!past && pastLimitsSectionDrain)
            {
                float drainRate = gimmicks.DifficultyAt(getDrainRate, hitObject.StartTime, unmodifiedDifficulty.DrainRate, mapEnd, out var source);

                if (source != null)
                {
                    var scratch = pastLimitsScratch ??= new BeatmapDifficulty();
                    scratch.CopyFrom(unmodifiedDifficulty);
                    scratch.DrainRate = Math.Clamp(drainRate, GimmickDifficultyLimits.MIN_DRAIN_RATE, GimmickDifficultyLimits.MAX_DRAIN_RATE);

                    var mods = modsByState[state];
                    for (int i = 0; i < mods.Length; i++)
                        mods[i].ApplyToDifficulty(scratch);

                    past = PatchsuDifficultyLimits.IsDrainRatePastLazerLimits(scratch.DrainRate);
                }
            }

            if (!past)
                return;

            pastLimits = true;
            PatchsuDifficultyLimits.SetObjectsPastLazerLimits(beatmap, true);
        }
#endif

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
                GimmickSection? source = null;
                float drainRate = hasSectionDrain ? gimmicks.DifficultyAt(getDrainRate, t, unmodifiedDifficulty.DrainRate, mapEnd, out source) : unmodifiedDifficulty.DrainRate;
                bool easy = easyAt?.Invoke(t) == true;

                if (!hardRockChanged && source == null && !easy)
                    return null;

                scratch.CircleSize = unmodifiedDifficulty.CircleSize;
                scratch.ApproachRate = unmodifiedDifficulty.ApproachRate;
                scratch.OverallDifficulty = unmodifiedDifficulty.OverallDifficulty;
                scratch.DrainRate = source != null
                    ? Math.Clamp(drainRate, GimmickDifficultyLimits.MIN_DRAIN_RATE, GimmickDifficultyLimits.MAX_DRAIN_RATE)
                    : unmodifiedDifficulty.DrainRate;

                // a selected One Eye stays (sections changing it don't change HP).
                var mods = modsByState[StateOf(hardRockSelected != hardRockChanged, oneEyeSelected, easy)];
                for (int i = 0; i < mods.Length; i++)
                    mods[i].ApplyToDifficulty(scratch);

                return scratch.DrainRate;
            };
        }
    }
}
