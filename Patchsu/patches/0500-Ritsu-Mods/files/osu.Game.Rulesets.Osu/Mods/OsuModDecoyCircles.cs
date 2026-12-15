//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Copyright (c) 2026 Ritsu contributors. Licensed under the MIT Licence.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Overlays.Mods;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;
#if PATCHSU_REPLAY_MOD_TOGGLES
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osuTK.Graphics;
#endif

namespace osu.Game.Rulesets.Osu.Mods
{
    public class OsuModDecoyCircles : OsuModBeatmapVariant, IApplicableToBeatmap, IHasModSettingPreview
#if PATCHSU_REPLAY_MOD_TOGGLES
        , IApplicableToDrawableHitObject, IToggleableInReplay
#endif
    {
        public override string Name => "Decoy Circles";
        public override ModType Type => ModType.DifficultyIncrease;
        public override IconUsage? Icon => OsuIcon.ModDecoyCircles;
        public override string Acronym => "DY";
        public override LocalisableString Description => "Fruit ninja bombs all over again...";
        private static Type[]? incompatible_mods;

        // Relax would click the decoys. Traceable hides the cross, leaving two identical approach circles.
        public override Type[] IncompatibleMods => incompatible_mods ??= base.IncompatibleMods
            .Concat(new[] { typeof(OsuModRelax), typeof(OsuModTraceable) })
            .Concat(OptionalTypes(MAFHAM_TYPE_NAME))
            .ToArray();

        private static readonly Type? random_v2_type = System.Type.GetType(RANDOM_V2_TYPE_NAME);

        /// <summary>
        /// Decoys share their real circle's time, so mods that place objects by the gap to the previous one
        /// would move them like normal notes. They are placed once those mods are done, whatever the selection order.
        /// </summary>
        public override bool AppliesAfter(Mod other)
            => base.AppliesAfter(other) || other is OsuModRandom or OsuModSpacingAdjust or OsuModSpacingOvertime || other.GetType() == random_v2_type;

        [SettingSource("Minimum interval (beats)", "Minimum spacing at the last decoy's tempo. A decoy still needs an isolated circle and enough room.")]
        public BindableInt IntervalBeats { get; } = new BindableInt(8)
        {
            MinValue = 2,
            MaxValue = 32,
        };

        [SettingSource("Decoy appearance", "Use the skin's colours or grayscale.")]
        public Bindable<DecoyCircleStyle> Style { get; } = new Bindable<DecoyCircleStyle>(DecoyCircleStyle.RealFake);

        [SettingSource("Decoy marking", "Mark decoys with a cross, or with a combo number like a real circle.")]
        public Bindable<DecoyCircleMarking> Marking { get; } = new Bindable<DecoyCircleMarking>(DecoyCircleMarking.Cross);

        [SettingSource("Decoy number", "The combo number shown on decoys.", SettingControlType = typeof(DecoyNumberSlider))]
        public BindableInt DecoyNumber { get; } = new BindableInt(1)
        {
            MinValue = 0,
            MaxValue = 9,
        };

        [SettingSource("Match active combo number", "Show the number the real circle has at that moment in the current combo, instead of a fixed number.", SettingControlType = typeof(MatchComboNumberCheckbox))]
        public BindableBool MatchComboNumber { get; } = new BindableBool();

        public override IEnumerable<(LocalisableString setting, LocalisableString value)> SettingDescription
        {
            get
            {
                foreach (var description in base.SettingDescription)
                {
                    // The number settings only matter with combo number marking.
                    if (Marking.Value != DecoyCircleMarking.ComboNumber && (description.setting.ToString() == "Decoy number" || description.setting.ToString() == "Match active combo number"))
                        continue;
                    if (MatchComboNumber.Value && description.setting.ToString() == "Decoy number")
                        continue;

                    yield return description;
                }
            }
        }

        protected override void ApplyVariant(OsuBeatmap beatmap)
        {
        }

        public ModPreviewContent? CreateSettingPreview(IBindable setting)
        {
            if (ReferenceEquals(setting, Style))
                return RitsuModSettingPreviews.CreateDecoyCirclesPreview(Style.Value, Marking.Value, isMarkingSetting: false, DecoyNumber.Value, MatchComboNumber.Value);

            if (ReferenceEquals(setting, Marking) || ReferenceEquals(setting, DecoyNumber) || ReferenceEquals(setting, MatchComboNumber))
                return RitsuModSettingPreviews.CreateDecoyCirclesPreview(Style.Value, Marking.Value, isMarkingSetting: true, DecoyNumber.Value, MatchComboNumber.Value);

            return null;
        }

        public IDisposable? SubscribePreviewDependencies(IBindable setting, Action invalidate)
        {
            if (ReferenceEquals(setting, Style))
                return new ModPreviewSubscription().Watch(Marking, invalidate).Watch(DecoyNumber, invalidate).Watch(MatchComboNumber, invalidate);

            if (ReferenceEquals(setting, Marking))
                return new ModPreviewSubscription().Watch(Style, invalidate).Watch(DecoyNumber, invalidate).Watch(MatchComboNumber, invalidate);

            if (ReferenceEquals(setting, DecoyNumber))
                return new ModPreviewSubscription().Watch(Style, invalidate).Watch(Marking, invalidate).Watch(MatchComboNumber, invalidate);

            if (ReferenceEquals(setting, MatchComboNumber))
                return new ModPreviewSubscription().Watch(Style, invalidate).Watch(Marking, invalidate).Watch(DecoyNumber, invalidate);

            return null;
        }

#if PATCHSU_REPLAY_MOD_TOGGLES
        // Patchsu (replay mod toggles, built when 0005 is applied): decoys stay in play (clicking one is still a miss),
        // they are only made invisible.
        private bool replayEffectsEnabled = true;

        public void SetReplayEffectsEnabled(bool enabled, ReplayModToggleContext context) => replayEffectsEnabled = enabled;

        public void ApplyToDrawableHitObject(DrawableHitObject drawable)
        {
            if (drawable is not DrawableDecoyCircle)
                return;

            // Colour (not Alpha, which the state transforms animate) also covers the proxied approach circle.
            drawable.ApplyCustomUpdateState += (d, _) =>
            {
                if (d is DrawableDecoyCircle)
                    d.Colour = replayEffectsEnabled ? Color4.White : Color4.Transparent;
            };
        }
#endif

        void IApplicableToBeatmap.ApplyToBeatmap(IBeatmap beatmap)
        {
            if (beatmap is not OsuBeatmap osuBeatmap)
                return;

            var hitObjects = osuBeatmap.HitObjects;
            var decoys = new List<OsuHitObject>();
            double nextEligibleTime = double.NegativeInfinity;
            var marking = Marking.Value;
            bool matchComboNumber = MatchComboNumber.Value;
            int decoyNumber = DecoyNumber.Value;
            var style = Style.Value;
            int intervalBeats = IntervalBeats.Value;

            for (int i = 0; i < hitObjects.Count; i++)
            {
                var anchor = hitObjects[i];
                if (anchor.StartTime < nextEligibleTime || !IsIsolatedCircle(osuBeatmap, i)
                    || FindAdjacentPosition(osuBeatmap, i) is not Vector2 position)
                    continue;

                int? number = null;
                if (marking == DecoyCircleMarking.ComboNumber)
                    number = matchComboNumber ? anchor.IndexInCurrentCombo + 1 : decoyNumber;

                var decoy = new DecoyCircle
                {
                    StartTime = anchor.StartTime,
                    Position = position,
                    Style = style,
                    DisplayNumber = number,
                    ComboIndex = anchor.ComboIndex,
                    ComboIndexWithOffsets = anchor.ComboIndexWithOffsets,
                };
                if (number != null)
                    decoy.IndexInCurrentCombo = number.Value - 1;
                decoy.ApplyDefaults(osuBeatmap.ControlPointInfo, osuBeatmap.Difficulty);
                decoys.Add(decoy);
                nextEligibleTime = anchor.StartTime + osuBeatmap.ControlPointInfo.TimingPointAt(anchor.StartTime).BeatLength * intervalBeats;
            }

            if (decoys.Count > 0)
                osuBeatmap.HitObjects = MergeByStartTime(hitObjects, decoys);
        }
    }

    /// <summary>Only shown with "Combo number" marking and a fixed number.</summary>
    public partial class DecoyNumberSlider : SettingsSlider<int>
    {
        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (SettingSourceObject is not OsuModDecoyCircles mod)
                return;

            void update() => Alpha = mod.Marking.Value == DecoyCircleMarking.ComboNumber && !mod.MatchComboNumber.Value ? 1 : 0;
            mod.Marking.BindValueChanged(_ => update());
            mod.MatchComboNumber.BindValueChanged(_ => update());
            update();
        }
    }

    /// <summary>Only shown with "Combo number" marking.</summary>
    public partial class MatchComboNumberCheckbox : SettingsCheckbox
    {
        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (SettingSourceObject is OsuModDecoyCircles mod)
                mod.Marking.BindValueChanged(m => Alpha = m.NewValue == DecoyCircleMarking.ComboNumber ? 1 : 0, true);
        }
    }
}
