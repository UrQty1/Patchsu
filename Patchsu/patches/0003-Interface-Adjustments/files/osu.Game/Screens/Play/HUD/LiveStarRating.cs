//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Skinning;
using osu.Game.Utils;

namespace osu.Game.Screens.Play.HUD
{
    /// <summary>
    /// Patchsu: displays the cumulative star rating of the beatmap up to the current point in the play.
    /// </summary>
    public abstract partial class LiveStarRating : RollingCounter<double>, ISerialisableDrawable
    {
        public bool UsesFixedAnchor { get; set; }

        [Resolved]
        private ScoreProcessor scoreProcessor { get; set; } = null!;

        [Resolved]
        private GameplayState gameplayState { get; set; } = null!;

        private List<TimedDifficultyAttributes>? timedAttributes;
        private double? lastJudgementTime;

        [BackgroundDependencyLoader]
        private void load(BeatmapDifficultyCache difficultyCache)
        {
            if (gameplayState.IsNotNull())
            {
                gameplayState.GetTimedDifficultyAttributesAsync(difficultyCache)
                             .ContinueWith(task => Schedule(() =>
                             {
                                 if (IsDisposed)
                                     return;

                                 timedAttributes = task.GetResultSafely();
                                 IsValid = timedAttributes.Count > 0;

                                 if (lastJudgementTime != null)
                                     updateStarRating(lastJudgementTime.Value);
                             }), TaskContinuationOptions.OnlyOnRanToCompletion);
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (scoreProcessor.IsNotNull())
            {
                scoreProcessor.NewJudgement += onNewJudgement;
                scoreProcessor.JudgementReverted += onJudgementReverted;
            }

            if (gameplayState.IsNotNull() && gameplayState.LastJudgementResult.Value != null)
                onNewJudgement(gameplayState.LastJudgementResult.Value);
        }

        public virtual bool IsValid { get; set; }

        private void onNewJudgement(JudgementResult judgement)
        {
            double time = judgement.HitObject.GetEndTime();
            lastJudgementTime = time;
            updateStarRating(time);
        }

        private void onJudgementReverted(JudgementResult judgement)
        {
            if (scoreProcessor.JudgedHits <= 0)
            {
                lastJudgementTime = null;
                Current.Value = 0;
                IsValid = timedAttributes is { Count: > 0 };
                return;
            }

            double time = scoreProcessor.HitEvents.Count > 0
                ? scoreProcessor.HitEvents[^1].HitObject.GetEndTime()
                : judgement.HitObject.GetEndTime();

            lastJudgementTime = time;
            updateStarRating(time);
        }

        private void updateStarRating(double time)
        {
            var attrib = GameplayState.FindTimedDifficultyAttributes(timedAttributes, time);

            if (attrib == null)
            {
                IsValid = false;
                Current.Value = 0;
                return;
            }

            double starRating = attrib.StarRating;
            Current.Value = double.IsFinite(starRating) && starRating > 0 ? starRating : 0;
            IsValid = true;
        }

        protected override LocalisableString FormatCount(double count)
        {
            double clamped = double.IsFinite(count) && count > 0 ? count : 0;
            return clamped.FloorToDecimalDigits(2).ToString(@"0.00", CultureInfo.InvariantCulture);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (scoreProcessor.IsNotNull())
            {
                scoreProcessor.NewJudgement -= onNewJudgement;
                scoreProcessor.JudgementReverted -= onJudgementReverted;
            }
        }
    }
}
