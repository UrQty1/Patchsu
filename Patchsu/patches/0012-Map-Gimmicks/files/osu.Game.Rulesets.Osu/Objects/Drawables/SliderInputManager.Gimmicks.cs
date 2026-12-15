//Created for Patchsu. Not affiliated with ppy Pty Ltd

namespace osu.Game.Rulesets.Osu.Objects.Drawables
{
    public partial class SliderInputManager
    {
        private bool tryJudgeFakeNote(DrawableOsuHitObject nestedObject, double timeOffset)
        {
            if (!slider.HitObject.IsFakeNote)
                return false;

            if (timeOffset >= 0)
                nestedObject.HitForcefully();

            return true;
        }
    }
}
