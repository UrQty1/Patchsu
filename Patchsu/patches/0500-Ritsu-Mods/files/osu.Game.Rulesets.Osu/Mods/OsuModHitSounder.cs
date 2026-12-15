//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Copyright (c) 2026 Ritsu contributors. Licensed under the MIT Licence.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Rulesets.Mods;
#if PATCHSU_REPLAY_MOD_TOGGLES
using osu.Game.Rulesets.Objects;
#endif
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.UI;
using osu.Game.Skinning;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Ritsu: hitsounds driven by key presses instead of note judgements.
    /// Near a note, borrows its samples; otherwise plays the active section's plain hitnormal.
    /// </summary>
    public partial class OsuModHitSounder : Mod, IApplicableToDrawableRuleset<OsuHitObject>, IApplicableToBeatmap, IAppliesAfterMods
#if PATCHSU_REPLAY_MOD_TOGGLES
        , IToggleableInReplay
#endif
    {
        public override string Name => "Hit Sounder";
        public override string Acronym => "HS";
        public override LocalisableString Description => "Now YOU are the note!";
        public override ModType Type => ModType.Fun;
        public override IconUsage? Icon => OsuIcon.ModHitSounder;

        public override bool Ranked => true;

        // Relax takes the key presses away from the player.
        private static readonly Type[] incompatible_mods = { typeof(ModAutoplay), typeof(OsuModRelax) };

        public override Type[] IncompatibleMods => incompatible_mods;

        /// <summary>
        /// Circle Generation and Target Practice make new circles, so their hitsounds are moved to key presses too, whatever the selection order.
        /// </summary>
        public bool AppliesAfter(Mod other) => other is OsuModCircleGeneration or OsuModTargetPractice;

        [SettingSource("Sample set", "Which bank to mash with when there is no note nearby.")]
        public Bindable<HitSounderBank> Bank { get; } = new Bindable<HitSounderBank>(HitSounderBank.Auto);

        [SettingSource("Keep note hitsounds", "Off makes every press sound the same, ignoring what the mapper hitsounded.")]
        public BindableBool UseNoteSamples { get; } = new BindableBool(true);

        /// <summary>
        /// Patchsu (0012): the gameplay time ranges Hit Sounder applies in (gimmick sections), or null for the whole beatmap.
        /// </summary>
        public IReadOnlyList<Period>? ActivePeriods { get; set; }

        private const double borrow_window_ms = 200;

        private static readonly ISampleInfo[] fallback_normal = { new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_NORMAL) };
        private static readonly ISampleInfo[] fallback_soft = { new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_SOFT) };
        private static readonly ISampleInfo[] fallback_drum = { new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_DRUM) };

        private IBeatmap beatmap = null!;

        private double[] objectTimes = Array.Empty<double>();
        private HitSampleInfo[][] objectSamples = Array.Empty<HitSampleInfo[]>();

#if PATCHSU_REPLAY_MOD_TOGGLES
        private HitObject?[] objectsWithoutSamples = Array.Empty<HitObject?>();

        // Patchsu (replay mod toggles, built when 0005 is applied): false while the mod is switched off in a replay.
        private bool soundsEnabled = true;
#endif

        public void ApplyToBeatmap(IBeatmap b)
        {
            beatmap = b;

            // Only top-level starts are candidates for borrowing; nested samples (slider ticks/tails, spinner bonus) stay on the objects.
            var hitObjects = b.HitObjects;
            int count = hitObjects.Count;

            bool sorted = true;
            for (int i = 1; i < count; i++)
            {
                if (hitObjects[i].StartTime < hitObjects[i - 1].StartTime)
                {
                    sorted = false;
                    break;
                }
            }

            var ordered = sorted ? hitObjects : hitObjects.OrderBy(h => h.StartTime).ToArray();

            objectTimes = new double[count];
            objectSamples = new HitSampleInfo[count][];
#if PATCHSU_REPLAY_MOD_TOGGLES
            objectsWithoutSamples = new HitObject?[count];
#endif
            var activePeriods = ActivePeriods == null ? null : new PeriodTracker(ActivePeriods);

            for (int i = 0; i < count; i++)
            {
                // A slider's head plays its first node's samples; clearing Slider.Samples would only silence ticks and the sliding sound.
                var hitObject = ordered[i] is Slider { HeadCircle: SliderHeadCircle head } ? head : ordered[i];
                objectTimes[i] = ordered[i].StartTime;

                var src = hitObject.Samples;
                if (src.Count == 0)
                {
                    objectSamples[i] = Array.Empty<HitSampleInfo>();
                }
                else
                {
                    var copy = new HitSampleInfo[src.Count];
                    for (int j = 0; j < src.Count; j++)
                        copy[j] = src[j];
                    objectSamples[i] = copy;
                }

                if (activePeriods != null && !activePeriods.IsInAny(ordered[i].StartTime))
                    continue;

                // Clear the clicked object's samples so hit notes do not double-trigger alongside key presses.
                hitObject.Samples = Array.Empty<HitSampleInfo>();
#if PATCHSU_REPLAY_MOD_TOGGLES
                objectsWithoutSamples[i] = hitObject;
#endif
            }
        }
#if PATCHSU_REPLAY_MOD_TOGGLES

        /// <summary>
        /// Patchsu: switched off in a replay, key presses stop making sounds and notes get their own hitsounds back.
        /// </summary>
        public void SetReplayEffectsEnabled(bool enabled, ReplayModToggleContext context)
        {
            soundsEnabled = enabled;

            for (int i = 0; i < objectsWithoutSamples.Length; i++)
            {
                if (objectsWithoutSamples[i] is HitObject hitObject)
                    hitObject.Samples = enabled ? Array.Empty<HitSampleInfo>() : objectSamples[i];
            }
        }
#endif

        public void ApplyToDrawableRuleset(DrawableRuleset<OsuHitObject> drawableRuleset)
        {
            var osuRuleset = (DrawableOsuRuleset)drawableRuleset;
            var activePeriods = ActivePeriods == null ? null : new PeriodTracker(ActivePeriods);
            osuRuleset.KeyBindingInputManager.Add(new HitSoundPlayer(this, drawableRuleset.FrameStableClock, drawableRuleset.Playfield, activePeriods));
        }

        private ISampleInfo[] samplesFor(double time)
        {
            if (UseNoteSamples.Value)
            {
                var borrowed = nearestNoteSamples(time);
                if (borrowed != null)
                    return borrowed;
            }

            return fallbackSamples(time);
        }

        private HitSampleInfo[]? nearestNoteSamples(double time)
        {
            int count = objectTimes.Length;
            if (count == 0)
                return null;

            int i = Array.BinarySearch(objectTimes, time);
            if (i < 0)
                i = ~i;

            int best = -1;
            double bestDistance = double.MaxValue;

            if (i > 0)
            {
                best = i - 1;
                bestDistance = Math.Abs(objectTimes[best] - time);
            }

            if (i < count)
            {
                double distance = Math.Abs(objectTimes[i] - time);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            if (best < 0 || bestDistance > borrow_window_ms)
                return null;

            var samples = objectSamples[best];
            return samples.Length > 0 ? samples : null;
        }

        private ISampleInfo[] fallbackSamples(double time)
        {
            string bank = Bank.Value switch
            {
                HitSounderBank.Normal => HitSampleInfo.BANK_NORMAL,
                HitSounderBank.Soft => HitSampleInfo.BANK_SOFT,
                HitSounderBank.Drum => HitSampleInfo.BANK_DRUM,
                _ => ((beatmap.ControlPointInfo as LegacyControlPointInfo)?.SamplePointAt(time)
                      ?? SampleControlPoint.DEFAULT).SampleBank,
            };

            return bank switch
            {
                HitSampleInfo.BANK_NORMAL => fallback_normal,
                HitSampleInfo.BANK_SOFT => fallback_soft,
                HitSampleInfo.BANK_DRUM => fallback_drum,
                _ => new ISampleInfo[] { new HitSampleInfo(HitSampleInfo.HIT_NORMAL, bank) },
            };
        }

        private partial class HitSoundPlayer : CompositeDrawable, IKeyBindingHandler<OsuAction>
        {
            private readonly OsuModHitSounder mod;
            private readonly IFrameStableClock clock;
            private readonly IPooledSampleProvider samplePool;
            private readonly PeriodTracker? activePeriods;

            private const int voices = 8;

            private readonly PausableSkinnableSound[] pool = new PausableSkinnableSound[voices];
            private int nextVoice;

            public HitSoundPlayer(OsuModHitSounder mod, IFrameStableClock clock, IPooledSampleProvider samplePool, PeriodTracker? activePeriods)
            {
                this.mod = mod;
                this.clock = clock;
                this.samplePool = samplePool;
                this.activePeriods = activePeriods;
            }

            // This sits outside the playfield, so hand the sounds the playfield's sample pool like vanilla's GameplaySampleTriggerSource gets.
            // Without it every new sample set builds and disposes a PoolableSkinnableSample on the press itself.
            protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            {
                var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));
                dependencies.CacheAs(samplePool);
                return dependencies;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                for (int i = 0; i < voices; i++)
                    AddInternal(pool[i] = new PausableSkinnableSound { MinimumSampleVolume = DrawableHitObject.MINIMUM_SAMPLE_VOLUME });
            }

            public bool OnPressed(KeyBindingPressEvent<OsuAction> e)
            {
                switch (e.Action)
                {
                    case OsuAction.LeftButton:
                    case OsuAction.RightButton:
                        play();
                        break;
                }

                // never swallow the press.
                return false;
            }

            public void OnReleased(KeyBindingReleaseEvent<OsuAction> e)
            {
            }

            private void play()
            {
                if (clock.IsRewinding)
                    return;

                if (activePeriods != null && !activePeriods.IsInAny(clock.CurrentTime))
                    return;

#if PATCHSU_REPLAY_MOD_TOGGLES
                if (!mod.soundsEnabled)
                    return;
#endif

                var samples = mod.samplesFor(clock.CurrentTime);
                if (samples.Length == 0)
                    return;

                var voice = pool[nextVoice];
                nextVoice = (nextVoice + 1) % voices;

                voice.Samples = samples;
                voice.Play();
            }
        }
    }

    public enum HitSounderBank
    {
        [System.ComponentModel.Description("Follow the map")]
        Auto,

        Normal,
        Soft,
        Drum,
    }
}
