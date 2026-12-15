//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Replays;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.Scoring
{
    public partial class ScoreProcessor
    {
        // Patchsu: optional custom total score override (e.g. Practice mode), using judged top-level hit objects, current rank and accuracy.
        private Func<int, ScoreRank, double, long>? customTotalScoreCalculator;
        private HashSet<HitObject>? topLevelHitObjects;
        private int judgedTopLevelHitObjects;

        internal bool HasCustomTotalScore => customTotalScoreCalculator != null;

        internal void SetCustomTotalScoreCalculator(Func<int, ScoreRank, double, long>? calculator)
        {
            customTotalScoreCalculator = calculator;
            rebuildTopLevelHitObjects();
            updateScore();
        }

        private void rebuildTopLevelHitObjects()
        {
            if (customTotalScoreCalculator == null || Beatmap.Value == null)
            {
                topLevelHitObjects = null;
                return;
            }

            topLevelHitObjects = new HashSet<HitObject>(Beatmap.Value.HitObjects, ReferenceEqualityComparer.Instance);
        }

        private void onApplyCustomScoreResult(JudgementResult result)
        {
            if (topLevelHitObjects != null && result.Judgement.GetType().Name != @"ExtraJudgement" && topLevelHitObjects.Contains(result.HitObject))
                judgedTopLevelHitObjects++;
        }

        private void onRevertCustomScoreResult(JudgementResult result)
        {
            if (topLevelHitObjects != null && result.Judgement.GetType().Name != @"ExtraJudgement" && topLevelHitObjects.Contains(result.HitObject))
                judgedTopLevelHitObjects = Math.Max(0, judgedTopLevelHitObjects - 1);
        }

        private bool tryApplyCustomTotalScore()
        {
            if (customTotalScoreCalculator == null)
                return false;

            updateRank();
            long customScore = customTotalScoreCalculator(judgedTopLevelHitObjects, rank.Value, Accuracy.Value);
            TotalScoreWithoutMods.Value = customScore;
            TotalScore.Value = customScore;
            return true;
        }

        private void resetCustomScoreFromReplayFrame(ReplayFrame frame)
        {
            if (customTotalScoreCalculator == null || frame.Header == null)
                return;

            int basicJudgements = 0;

            foreach ((HitResult hitResult, int count) in frame.Header.Statistics)
            {
                if (hitResult.IsBasic())
                    basicJudgements += count;
            }

            judgedTopLevelHitObjects = basicJudgements;
        }
    }
}
