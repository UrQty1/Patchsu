//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Utils;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Osu.Judgements;
using osu.Game.Rulesets.Scoring;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Objects.Drawables
{
    public partial class DrawableHitCircle
    {
        public partial class HitReceptor
        {
            internal OsuAction? LastPressedAction { get; private set; }
        }

        private static readonly Color4 decoy_red = new Color4(235, 55, 55, 255);

        [Resolved]
        private HitObjectComposer? gimmickComposer { get; set; }

        /// <summary>
        /// Per-object gimmick visuals (decoy colour, required keys, hidden approach circle) show in gameplay and on the editor's Gimmicks tab,
        /// but not on the Compose tab.
        /// </summary>
        private bool showsGimmicks => gimmickComposer?.ShowsHitObjectGimmicks != false;

        public override bool DisplayResult => HitObject.Gimmick?.IsDecoy == true ? Result?.Type == HitResult.Miss : base.DisplayResult;

        internal HitObjectRequiredKey GetRequiredKey()
        {
            if (!showsGimmicks)
                return HitObjectRequiredKey.None;

            if (HitObject?.Gimmick is { } selfGimmick)
            {
                if (selfGimmick.IsDecoy)
                    return HitObjectRequiredKey.None;

                if (selfGimmick.RequiredKey != HitObjectRequiredKey.None)
                    return selfGimmick.RequiredKey;
            }

            if (ParentHitObject?.HitObject.Gimmick is { IsDecoy: false } parentGimmick)
                return parentGimmick.RequiredKey;

            return HitObjectRequiredKey.None;
        }

        private bool applyWrongRequiredKeyMiss()
        {
            var requiredKey = GetRequiredKey();
            if (requiredKey == HitObjectRequiredKey.None)
                return false;

            if (HitArea.LastPressedAction is not OsuAction pressed)
                return false;

            bool matches = (requiredKey == HitObjectRequiredKey.Left && pressed == OsuAction.LeftButton)
                           || (requiredKey == HitObjectRequiredKey.Right && pressed == OsuAction.RightButton);

            if (matches)
                return false;

            ApplyResult((r, position) =>
            {
                var circleResult = (OsuHitCircleJudgementResult)r;
                circleResult.Type = r.Judgement.MinResult;
                circleResult.CursorPositionAtHit = position;
            }, computeHitPosition());
            return true;
        }

        private bool checkDecoyResult(bool userTriggered, double timeOffset)
        {
            if (HitObject.Gimmick?.IsDecoy != true)
                return false;

            if (!userTriggered)
            {
                if (!HitObject.HitWindows.CanBeHit(timeOffset))
                    ApplyMinResult();
                return true;
            }

            if (ResultFor(timeOffset) != HitResult.None)
                ApplyResult(static (judgement, _) => judgement.Type = HitResult.Miss, 0);

            return true;
        }

        private Color4 getDecoyColourAt(double time)
        {
            Color4 comboColour = GetComboColour();
            double fadeStart = HitObject.StartTime - HitObject.TimePreempt * 0.85;
            double fadeEnd = fadeStart + HitObject.TimePreempt * 0.95;

            if (time <= fadeStart)
                return decoy_red;
            if (time >= fadeEnd)
                return comboColour;

            return Interpolation.ValueAt(time, decoy_red, comboColour, fadeStart, fadeEnd, Easing.InOutSine);
        }

        private bool applyGimmickInitialTransforms()
        {
            Color4 comboColour = GetComboColour();

            if (showsGimmicks && HitObject.Gimmick?.IsDecoy == true)
            {
                this.TransformBindableTo(AccentColour, decoy_red)
                    .Then()
                    .TransformBindableTo(AccentColour, decoy_red, HitObject.TimePreempt * 0.15)
                    .Then()
                    .TransformBindableTo(AccentColour, comboColour, HitObject.TimePreempt * 0.95, Easing.InOutSine);
            }
            else if (AccentColour.Value != comboColour)
            {
                AccentColour.Value = comboColour;
            }

            if (showsGimmicks && (HitObject.Gimmick?.HideApproachCircle == true || ParentHitObject?.HitObject.Gimmick?.HideApproachCircle == true))
            {
                ApproachCircle.Hide();
                return true;
            }

            return false;
        }

        private bool tryApplyDecoyHitStateTransforms()
        {
            if (!showsGimmicks || HitObject.Gimmick?.IsDecoy != true || Result?.Type != HitResult.IgnoreMiss)
                return false;

            this.FadeOut(60);
            Expire();
            return true;
        }

        private void updateGimmickComboColour()
        {
            if (showsGimmicks && HitObject.Gimmick?.IsDecoy == true)
                AccentColour.Value = getDecoyColourAt(Time.Current);
            else
                UpdateComboColour();
        }
    }
}
