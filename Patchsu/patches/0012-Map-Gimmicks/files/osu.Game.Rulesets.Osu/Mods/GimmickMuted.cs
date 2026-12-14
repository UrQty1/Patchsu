// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Muted during its gimmick sections, fading in and out with them.
    /// Muted's own volume (by combo) goes to <see cref="muted"/>, and is applied as much as the sections show.
    /// </summary>
    public class GimmickMuted : OsuModMuted, IApplicableToTrack, IApplicableToDrawableRuleset<OsuHitObject>, IUpdatableByPlayfield, IGimmickSectionMod
    {
        public required GimmickPeriods Periods { get; init; }

        private readonly AudioAdjustments muted = new AudioAdjustments();

        private readonly BindableNumber<double> mainVolume = new BindableDouble(1);
        private readonly BindableNumber<double> metronomeVolume = new BindableDouble();

        void IApplicableToTrack.ApplyToTrack(IAdjustableAudioComponent track)
        {
            ApplyToTrack(muted);
            track.AddAdjustment(AdjustableProperty.Volume, mainVolume);
        }

        void IApplicableToDrawableRuleset<OsuHitObject>.ApplyToDrawableRuleset(DrawableRuleset<OsuHitObject> drawableRuleset)
        {
            if (EnableMetronome.Value)
            {
                MetronomeBeat metronomeBeat;
                drawableRuleset.FrameStableComponents.Add(metronomeBeat = new MetronomeBeat(drawableRuleset.Beatmap.HitObjects.First().StartTime));
                metronomeBeat.AddAdjustment(AdjustableProperty.Volume, metronomeVolume);
            }

            if (AffectsHitSounds.Value)
                drawableRuleset.Audio.AddAdjustment(AdjustableProperty.Volume, mainVolume);
        }

        public void Update(Playfield playfield)
        {
            // Muted's metronome is as loud as the track is quiet.
            double quiet = Periods.WeightAt(playfield.Clock.CurrentTime) * (1 - muted.AggregateVolume.Value);

            mainVolume.Value = 1 - quiet;
            metronomeVolume.Value = quiet;
        }
    }
}
