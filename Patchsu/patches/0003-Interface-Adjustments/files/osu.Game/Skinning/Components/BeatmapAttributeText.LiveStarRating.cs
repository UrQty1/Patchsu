//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Play;

namespace osu.Game.Skinning.Components
{
    /// <summary>
    /// Patchsu: <see cref="BeatmapAttribute.LiveStarRating"/>, the star rating of the beatmap up to the current point in the play
    /// (same source as <see cref="Screens.Play.HUD.LiveStarRating"/>). Outside gameplay it shows the full star rating.
    /// Only starts listening to judgements once the attribute is actually displayed.
    /// </summary>
    public partial class BeatmapAttributeText
    {
        [Resolved]
        private ScoreProcessor? scoreProcessor { get; set; }

        private bool liveStarRatingStarted;
        private List<TimedDifficultyAttributes>? timedAttributes;
        private double? lastJudgementTime;
        private double liveStarRating;

        private double getLiveStarRating()
        {
            if (gameplayState == null)
                return starDifficulty?.Stars ?? 0;

            if (!liveStarRatingStarted)
                startLiveStarRating();

            return liveStarRating;
        }

        private void startLiveStarRating()
        {
            liveStarRatingStarted = true;

            gameplayState!.GetTimedDifficultyAttributesAsync(difficultyCache)
                          .ContinueWith(task => Schedule(() =>
                          {
                              if (IsDisposed)
                                  return;

                              timedAttributes = task.GetResultSafely();

                              if (lastJudgementTime != null)
                                  updateLiveStarRating(lastJudgementTime.Value);
                          }), TaskContinuationOptions.OnlyOnRanToCompletion);

            if (scoreProcessor != null)
            {
                scoreProcessor.NewJudgement += onLiveStarRatingJudgement;
                scoreProcessor.JudgementReverted += onLiveStarRatingJudgementReverted;
            }

            if (gameplayState.LastJudgementResult.Value is JudgementResult last)
                lastJudgementTime = last.HitObject.GetEndTime();
        }

        private void onLiveStarRatingJudgement(JudgementResult judgement)
        {
            lastJudgementTime = judgement.HitObject.GetEndTime();
            updateLiveStarRating(lastJudgementTime.Value);
        }

        private void onLiveStarRatingJudgementReverted(JudgementResult judgement)
        {
            if (scoreProcessor!.JudgedHits <= 0)
            {
                lastJudgementTime = null;
                setLiveStarRating(0);
                return;
            }

            lastJudgementTime = scoreProcessor.HitEvents.Count > 0
                ? scoreProcessor.HitEvents[^1].HitObject.GetEndTime()
                : judgement.HitObject.GetEndTime();

            updateLiveStarRating(lastJudgementTime.Value);
        }

        private void updateLiveStarRating(double time)
        {
            double starRating = GameplayState.FindTimedDifficultyAttributes(timedAttributes, time)?.StarRating ?? 0;
            setLiveStarRating(double.IsFinite(starRating) && starRating > 0 ? starRating : 0);
        }

        private void setLiveStarRating(double value)
        {
            // Only rebuild the text when the displayed (2 decimal) value changes.
            bool changed = Math.Floor(value * 100) != Math.Floor(liveStarRating * 100);
            liveStarRating = value;

            if (changed)
                updateText();
        }

        private void stopLiveStarRating()
        {
            if (liveStarRatingStarted && scoreProcessor != null)
            {
                scoreProcessor.NewJudgement -= onLiveStarRatingJudgement;
                scoreProcessor.JudgementReverted -= onLiveStarRatingJudgementReverted;
            }
        }
    }
}
