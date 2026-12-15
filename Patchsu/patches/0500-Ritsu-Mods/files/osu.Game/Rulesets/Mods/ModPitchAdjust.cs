//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Copyright (c) 2026 Ritsu contributors. Licensed under the MIT Licence.

using System.Globalization;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Overlays.Settings;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Mods
{
    /// <summary>
    /// Ritsu: shifts the song's pitch without changing playback speed by composing
    /// <see cref="AdjustableProperty.Frequency"/> = N with <see cref="AdjustableProperty.Tempo"/> = 1 / N.
    /// </summary>
    public class ModPitchAdjust : Mod, IApplicableToTrack
#if PATCHSU_REPLAY_MOD_TOGGLES
        , IToggleableInReplay
#endif
    {
        public override string Name => "Pitch Adjust";
        public override string Acronym => "PA";
        public override IconUsage? Icon => OsuIcon.ModPitchAdjust;
        public override ModType Type => ModType.Fun;
        public override LocalisableString Description =>
            "Pitch change without side effects... Kinda";

        public override bool Ranked => true;

        private const double safe_min = 0.5;
        private const double safe_max = 2.0;
        private const double extended_min = 0.1;
        private const double extended_max = 3.0;

        [SettingSource(
            "Pitch shift",
            "Multiplier applied to pitch (1.0 = no change). 0.7 ≈ 5 semitones down, 1.4 ≈ 5 semitones up.",
            SettingControlType = typeof(MultiplierSettingsSlider))]
        public BindableNumber<double> PitchShift { get; } = new BindableDouble(1.0)
        {
            MinValue = safe_min,
            MaxValue = safe_max,
            Precision = 0.01,
        };

        [SettingSource(
            "Extended limits",
            "Allow extreme pitch shifts (0.1× to 3.0× instead of the safe 0.5× to 2.0× range). " +
            "Outside the safe band the BASS time-stretcher produces heavy artifacting — the audio " +
            "stops resembling music and starts to sound like a chipmunk choir or an eldritch warble.")]
        public BindableBool ExtendedLimits { get; } = new BindableBool();

        private readonly BindableDouble freqAdjust = new BindableDouble(1);
        private readonly BindableDouble tempoAdjust = new BindableDouble(1);

        public ModPitchAdjust()
        {
            PitchShift.BindValueChanged(v =>
            {
                freqAdjust.Value = v.NewValue;
                tempoAdjust.Value = 1.0 / v.NewValue;
            }, true);

            // Set MaxValue before MinValue so narrowing/widening never transiently violates MinValue <= MaxValue.
            ExtendedLimits.BindValueChanged(v =>
            {
                if (v.NewValue)
                {
                    PitchShift.MaxValue = extended_max;
                    PitchShift.MinValue = extended_min;
                }
                else
                {
                    PitchShift.MaxValue = safe_max;
                    PitchShift.MinValue = safe_min;
                }
            }, true);
        }

        public void ApplyToTrack(IAdjustableAudioComponent track)
        {
            track.AddAdjustment(AdjustableProperty.Frequency, freqAdjust);
            track.AddAdjustment(AdjustableProperty.Tempo, tempoAdjust);
        }

#if PATCHSU_REPLAY_MOD_TOGGLES
        /// <summary>
        /// Patchsu (replay mod toggles, built when 0005 is applied): while switched off in a replay,
        /// the replay player cancels this mod's frequency / tempo adjustments on the track.
        /// </summary>
        public void SetReplayEffectsEnabled(bool enabled, ReplayModToggleContext context)
        {
        }
#endif

        /// <summary>
        /// Pre-enable <see cref="ExtendedLimits"/> when copying an out-of-safe-range <see cref="PitchShift"/>
        /// so deserialisation in declaration order does not clamp extended values back to [0.5, 2.0].
        /// </summary>
        internal override void CopyAdjustedSetting(IBindable target, object source)
        {
            if (ReferenceEquals(target, PitchShift))
            {
                double? incoming = tryExtractDoubleValue(source);
                if (incoming.HasValue && (incoming.Value > safe_max || incoming.Value < safe_min))
                    ExtendedLimits.Value = true;
            }

            base.CopyAdjustedSetting(target, source);
        }

        private static double? tryExtractDoubleValue(object source)
        {
            if (source is IBindable b)
            {
                object? underlying = BindableValueAccessor.GetValue(b);
                source = underlying ?? source;
            }

            return source switch
            {
                double d => d,
                float f => f,
                int i => i,
                long l => l,
                decimal m => (double)m,
                string s when double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out double parsed) => parsed,
                _ => null,
            };
        }
    }
}
