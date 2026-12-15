//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Osu.Scoring
{
    /// <summary>
    /// Patchsu (0012): applies the HP and fail rules of a beatmap's gimmick sections (DeltaLazer's semantics).
    /// A judgement belongs to every section containing its object's start time: each section's fail rules count its own judgements,
    /// HP values come from the latest started one with HP rules. Without such rules this is a plain <see cref="OsuHealthProcessor"/>.
    /// </summary>
    public partial class OsuGimmickHealthProcessor : OsuHealthProcessor
    {
        // empty unless a section has HP or fail rules. Ordered by start time.
        private IReadOnlyList<GimmickSection> sections = Array.Empty<GimmickSection>();
        private SectionProgress[] progress = Array.Empty<SectionProgress>();

        // the whole play's accuracy, for sections requiring it.
        private double baseScore;
        private double maximumBaseScore;

        public Func<double, double?>? DrainRateAt { get; set; }

        public OsuGimmickHealthProcessor(double drainStartTime)
            : base(drainStartTime)
        {
        }

        protected override double? GetDifficultyDrainRateAt(double time) => DrainRateAt?.Invoke(time);

        public override void ApplyBeatmap(IBeatmap beatmap)
        {
            if (beatmap.Gimmicks is BeatmapGimmicks gimmicks && gimmicks.Sections.Any(s => s.HasHealthRules))
            {
                sections = gimmicks.Sections;
                progress = new SectionProgress[sections.Count];
                countJudgements(beatmap.HitObjects, true);

                // accuracy rules of a section without notes (a checkpoint) are checked on the first note after it.
                for (int i = 0; i < sections.Count; i++)
                {
                    if (progress[i].Total == 0 && sections[i] is { EnableAccuracy: true, EndTime: >= 0 })
                        progress[i].CheckOn = beatmap.HitObjects.FirstOrDefault(h => !h.IsFakeNote && h.StartTime > sections[i].EndTime);
                }
            }

            base.ApplyBeatmap(beatmap);
        }

        // every hit object, nested ones included, gets one judgement. Top level ones are the notes count limit percents are of.
        private void countJudgements(IReadOnlyList<HitObject> hitObjects, bool topLevel)
        {
            foreach (var hitObject in hitObjects)
            {
                if (hitObject.IsFakeNote)
                    continue;

                for (int i = 0; i < sections.Count && sections[i].StartTime <= hitObject.StartTime; i++)
                {
                    if (!sections[i].Contains(hitObject.StartTime))
                        continue;

                    progress[i].Total++;
                    if (topLevel)
                        progress[i].Notes++;
                }

                countJudgements(hitObject.NestedHitObjects, false);
            }
        }

        protected override IEnumerable<Period> GetNoDrainPeriods(IBeatmap beatmap)
        {
            if (sections.Count == 0)
                return Enumerable.Empty<Period>();

            return beatmap.Gimmicks!.GetPeriods(t => hpSectionAt(t) is int i && i >= 0 && sections[i].NoDrain);
        }

        protected override void ApplyResultInternal(JudgementResult result)
        {
            if (result.HitObject.IsFakeNote)
                return;

            // recorded before the base applies health and checks fail conditions, which use this result's counts.
            if (sections.Count > 0 && !IsSimulating)
                record(result, 1);

            base.ApplyResultInternal(result);
        }

        protected override void RevertResultInternal(JudgementResult result)
        {
            if (result.HitObject.IsFakeNote)
                return;

            base.RevertResultInternal(result);

            if (sections.Count > 0 && !IsSimulating)
                record(result, -1);
        }

        protected override void Reset(bool storeResults)
        {
            base.Reset(storeResults);

            baseScore = maximumBaseScore = 0;

            for (int i = 0; i < progress.Length; i++)
                progress[i] = new SectionProgress { Total = progress[i].Total, Notes = progress[i].Notes, CheckOn = progress[i].CheckOn };
        }

        protected override double GetHealthIncreaseFor(JudgementResult result)
        {
            // always called, as it keeps track of the combo bonus.
            double increase = base.GetHealthIncreaseFor(result);

            if (DrainRateAt?.Invoke(result.HitObject.StartTime) is double sectionDrain)
            {
                switch (result.Type)
                {
                    case HitResult.SmallTickMiss:
                    case HitResult.LargeTickMiss:
                        increase = IBeatmapDifficultyInfo.DifficultyRange(sectionDrain, -0.02, -0.075, -0.14);
                        break;

                    case HitResult.Miss:
                        increase = IBeatmapDifficultyInfo.DifficultyRange(sectionDrain, -0.03, -0.125, -0.2);
                        break;
                }
            }

            if (IsSimulating)
                return increase;

            double? objectLoss = null;

            if (result.HitObject.Gimmick is { } objGimmick && !float.IsNaN(objGimmick.HPLoss))
            {
                bool hit = objGimmick.IsDecoy ? result.Type == HitResult.Miss : result.IsHit;
                if (hit)
                    objectLoss = -Math.Clamp(objGimmick.HPLoss, -100, 100) / 100.0;
            }

            // the drain rate is worked out from the beatmap's own HP values.
            if (sections.Count == 0)
                return objectLoss ?? increase;

            int index = hpSectionAt(result.HitObject.StartTime);
            if (index < 0)
                return objectLoss ?? increase;

            var section = sections[index];

            // the section's starting HP and cap are part of the increase, so rewinding before the section restores the health it started with.
            double health = Health.Value;
            double cap = float.IsNaN(section.HPCap) ? 1 : Math.Clamp(section.HPCap / 100, 0, 1);

            if (progress[index].Judged == 1 && !float.IsNaN(section.HPStart))
                health = Math.Clamp(section.HPStart / 100, 0, 1);

            health = Math.Min(health, cap);

            if (objectLoss is double loss)
            {
                increase = loss;
            }
            else
            {
                float value = route(result, section.HPSliders) switch
                {
                    HitResult.Great => section.HP300,
                    HitResult.Ok => section.HP100,
                    HitResult.Meh => section.HP50,
                    HitResult.Miss => section.HPMiss,
                    _ => float.NaN
                };

                if (!float.IsNaN(value))
                    increase = value / 100;
            }

            // hits off by more than the window, on top of the hit's own change.
            if (!float.IsNaN(section.OffBeatHP) && section.OffBeatWindow >= 0 && result.Type is HitResult.Great or HitResult.Ok or HitResult.Meh
                && Math.Abs(result.TimeOffset) > section.OffBeatWindow)
                increase += section.OffBeatHP / 100;

            double newHealth = health + increase;

            if (increase > 0)
                newHealth = Math.Min(newHealth, cap);

            return newHealth - Health.Value;
        }

        // the latest started section with HP rules containing the time, or -1.
        private int hpSectionAt(double time)
        {
            int index = -1;

            for (int i = 0; i < sections.Count && sections[i].StartTime <= time; i++)
            {
                if (sections[i].EnableHP && sections[i].Contains(time))
                    index = i;
            }

            return index;
        }

        // checked for every judgement, bonus ones included (the last judgement of a section can be one).
        /// <summary>
        /// Where forced No Fail (<c>GimmickNoFail</c>) keeps judgements from failing, or null.
        /// </summary>
        public Func<double, bool>? NoFailAt { get; set; }

        protected override bool CheckDefaultFailCondition(JudgementResult result)
            => NoFailAt?.Invoke(result.HitObject.StartTime) != true
               && (base.CheckDefaultFailCondition(result) || (sections.Count > 0 && !IsSimulating && meetsSectionFailCondition(result)));

        private bool meetsSectionFailCondition(JudgementResult result)
        {
            double time = result.HitObject.StartTime;

            for (int i = 0; i < sections.Count && sections[i].StartTime <= time; i++)
            {
                if (sections[i].Contains(time) ? fails(sections[i], ref progress[i], result) : progress[i].CheckOn == result.HitObject && failsAccuracy(sections[i], ref progress[i]))
                    return true;
            }

            return false;
        }

        private bool fails(GimmickSection section, ref SectionProgress p, JudgementResult result)
        {
            if (section.NoMiss && result.Type == HitResult.Miss)
                return true;

            if (section.NoSliderBreak && !result.IsHit && result.HitObject is SliderTick or SliderEndCircle)
                return true;

            if (section.EnableCountLimits)
            {
                bool exceeded = route(result, section.CountSliders) switch
                {
                    HitResult.Great => section.Max300s.IsExceededBy(p.Count300, p.Notes),
                    HitResult.Ok => section.Max100s.IsExceededBy(p.Count100, p.Notes),
                    HitResult.Meh => section.Max50s.IsExceededBy(p.Count50, p.Notes),
                    HitResult.Miss => section.MaxMisses.IsExceededBy(p.CountMiss, p.Notes),
                    _ => false
                };

                if (exceeded)
                    return true;
            }

            // checked once the section's last judgement is in.
            return p.Judged == p.Total && failsAccuracy(section, ref p);
        }

        private bool failsAccuracy(GimmickSection section, ref SectionProgress p)
            => section.EnableAccuracy
               && (isBelow(p.BaseScore, p.MaximumBaseScore, section.SectionAccuracy) || isBelow(baseScore, maximumBaseScore, section.PlayAccuracy));

        private static bool isBelow(double baseScore, double maximumBaseScore, float requiredAccuracy)
        {
            if (float.IsNaN(requiredAccuracy))
                return false;

            double accuracy = maximumBaseScore > 0 ? baseScore / maximumBaseScore : 1;
            return Math.Round(accuracy * 100, 2) < Math.Round(Math.Clamp(requiredAccuracy, 0, 100), 2);
        }

        private void record(JudgementResult result, int change)
        {
            double resultBaseScore = result.Type.AffectsAccuracy() ? change * baseScoreFor(result.Type) : 0;
            double resultMaximumBaseScore = result.Judgement.MaxResult.AffectsAccuracy() ? change * baseScoreFor(result.Judgement.MaxResult) : 0;

            baseScore += resultBaseScore;
            maximumBaseScore += resultMaximumBaseScore;

            double time = result.HitObject.StartTime;

            for (int i = 0; i < sections.Count && sections[i].StartTime <= time; i++)
            {
                var section = sections[i];
                if (!section.Contains(time))
                    continue;

                ref var p = ref progress[i];

                p.Judged += change;
                p.BaseScore += resultBaseScore;
                p.MaximumBaseScore += resultMaximumBaseScore;

                switch (route(result, section.CountSliders))
                {
                    case HitResult.Great: p.Count300 += change; break;
                    case HitResult.Ok: p.Count100 += change; break;
                    case HitResult.Meh: p.Count50 += change; break;
                    case HitResult.Miss: p.CountMiss += change; break;
                }
            }
        }

        /// <summary>
        /// Which of 300 / 100 / 50 / miss a judgement counts as for a section's HP values or count limits, or <see cref="HitResult.None"/>.
        /// </summary>
        private static HitResult route(JudgementResult result, SliderRouting routing)
        {
            switch (result.Type)
            {
                case HitResult.Great:
                case HitResult.Ok:
                case HitResult.Meh:
                case HitResult.Miss:
                    return result.Type;

                case HitResult.LargeTickHit:
                case HitResult.SmallTickHit:
                case HitResult.SliderTailHit:
                    return routing.Hits;

                case HitResult.LargeTickMiss:
                case HitResult.SmallTickMiss:
                    return routing.Misses ? HitResult.Miss : HitResult.None;

                // missed slider ends and repeats.
                case HitResult.IgnoreMiss:
                    return routing.Misses && result.HitObject is SliderEndCircle ? HitResult.Miss : HitResult.None;

                default:
                    return HitResult.None;
            }
        }

        // the same as ScoreProcessor.GetBaseScoreForResult for the results accuracy uses.
        private static int baseScoreFor(HitResult result) => result switch
        {
            HitResult.SmallTickHit => 10,
            HitResult.LargeTickHit => 30,
            HitResult.SliderTailHit => 150,
            HitResult.Meh => 50,
            HitResult.Ok => 100,
            HitResult.Good => 200,
            HitResult.Great or HitResult.Perfect => 300,
            _ => 0
        };

        private struct SectionProgress
        {
            public int Total;
            public int Notes;
            public HitObject? CheckOn;
            public int Judged;
            public int Count300;
            public int Count100;
            public int Count50;
            public int CountMiss;
            public double BaseScore;
            public double MaximumBaseScore;
        }
    }
}
