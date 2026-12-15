//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Replays
{
    /// <summary>
    /// Patchsu (0012): autoplay presses a note's required key (<see cref="HitObjectGimmick.RequiredKey"/>) instead of alternating.
    /// </summary>
    public partial class OsuAutoGenerator
    {
        private double? requiredKeyReleaseTime;

        private bool tryAddInitialFrame()
        {
            var first = Beatmap.HitObjects.Find(h => !h.IsFakeNote);
            if (first == null)
                return false;

            AddFrameToReplay(new OsuReplayFrame(first.StartTime - 1500, new Vector2(256, 500)));
            return true;
        }

        private static HitObjectRequiredKey requiredKeyOf(OsuHitObject h)
            => h.Gimmick is { IsDecoy: false } g ? g.RequiredKey : HitObjectRequiredKey.None;

        /// <summary>
        /// The button to click <paramref name="h"/> with: its required key, or the alternating <paramref name="action"/>.
        /// </summary>
        private OsuAction applyRequiredKey(OsuHitObject h, OsuAction action)
        {
            requiredKeyReleaseTime = null;

            switch (requiredKeyOf(h))
            {
                case HitObjectRequiredKey.Left:
                    buttonIndex = 0;
                    return OsuAction.LeftButton;

                case HitObjectRequiredKey.Right:
                    buttonIndex = 1;
                    return OsuAction.RightButton;

                default:
                    return action;
            }
        }

        /// <summary>
        /// When the required key is still held from the previous frame, release it just before <paramref name="h"/> instead of switching buttons.
        /// </summary>
        /// <returns>Whether <paramref name="h"/> has a required key (so the button must not be switched).</returns>
        private bool releaseForRequiredKey(OsuHitObject h, OsuReplayFrame previousFrame, OsuAction action)
        {
            if (requiredKeyOf(h) == HitObjectRequiredKey.None)
                return false;

            double releaseTime = Math.Max(previousFrame.Time + (h.StartTime - previousFrame.Time) * 0.5, h.StartTime - 1);

            if (releaseTime < h.StartTime)
                requiredKeyReleaseTime = releaseTime;
            else
                previousFrame.Actions.Remove(action);

            return true;
        }

        private void addRequiredKeyRelease(Vector2 position)
        {
            if (requiredKeyReleaseTime != null)
                AddFrameToReplay(new OsuKeyUpReplayFrame(requiredKeyReleaseTime.Value, new Vector2(position.X, position.Y)));
        }
    }
}
