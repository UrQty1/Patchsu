//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu test (0011): live Practice loop counters in BeatmapAttributeText follow the gameplay clock.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Play;
using osu.Game.Skinning.Components;
using osuTK;

namespace osu.Game.Tests.Visual.Gameplay
{
    public partial class TestScenePracticeLoopAttributes : OsuTestScene
    {
        private const string template = "{LoopsSectionDone}/{LoopsSectionAmount} {LoopsDone}/{LoopsTotal}";

        private ManualGameplayClock clock = null!;
        private BeatmapAttributeText text = null!;

        [Test]
        public void TestLoopCounters()
        {
            AddStep("create practice gameplay", () =>
            {
                var ruleset = new OsuRuleset();
                var beatmap = new Beatmap { BeatmapInfo = { Ruleset = ruleset.RulesetInfo } };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

                for (int i = 0; i < 32; i++)
                    beatmap.HitObjects.Add(new HitCircle { StartTime = i * 250, Position = new Vector2(100 + i % 8 * 40, 200) });

                // Part 1: 1000–2000 ×3 (practice 1000–4000), gap 2000–3000 (practice 4000–5000), part 2: 3000–3500 ×2 (practice 5000–6000), outro after.
                var practice = new OsuModPractice { TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION } };
                practice.SetParts(new[]
                {
                    new ModPractice.PracticePart(1000, 2000, 3),
                    new ModPractice.PracticePart(3000, 3500, 2),
                });
                practice.ApplyToBeatmap(beatmap);

                clock = new ManualGameplayClock();

                Child = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (Type, object)[]
                    {
                        (typeof(GameplayState), new GameplayState(beatmap, ruleset, new Mod[] { practice })),
                        (typeof(IGameplayClock), clock),
                    },
                    Child = text = new BeatmapAttributeText { Template = { Value = template } },
                };
            });

            check(500, "0/3 0/5");
            check(1500, "1/3 1/5");
            check(3500, "3/3 3/5");
            check(4500, "0/2 3/5");
            check(5200, "1/2 4/5");
            check(5600, "2/2 5/5");
            check(7000, "2/2 5/5");
            check(1200, "1/3 1/5");
        }

        [Test]
        public void TestZeroWithoutPractice()
        {
            AddStep("create text outside gameplay", () => Child = text = new BeatmapAttributeText { Template = { Value = template } });
            AddAssert("all zero", getText, () => Is.EqualTo("0/0 0/0"));
        }

        private void check(double time, string expected)
        {
            AddStep($"seek to {time}", () => clock.CurrentTime = time);
            AddUntilStep($"text is {expected}", getText, () => Is.EqualTo(expected));
        }

        private string getText() => text.ChildrenOfType<SpriteText>().Single().Text.ToString();

        private class ManualGameplayClock : IGameplayClock
        {
            public double CurrentTime { get; set; }
            public double Rate => 1;
            public bool IsRunning => true;
            public void ProcessFrame() { }
            public double ElapsedFrameTime => 0;
            public double FramesPerSecond => 0;
            public FrameTimeInfo TimeInfo => default;
            public double StartTime => 0;
            public double GameplayStartTime => 0;
            public IAdjustableAudioComponent AdjustmentsFromMods { get; } = new AudioAdjustments();
            public IEnumerable<double> NonGameplayAdjustments => Enumerable.Empty<double>();
            public IBindable<bool> IsPaused { get; } = new Bindable<bool>();
            public bool IsRewinding => false;
        }
    }
}
