//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu test (0011): Argon / Legacy Practice loop counters follow the gameplay clock, hide outside Practice and show in the skin editor.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Tests.Visual.Gameplay
{
    public partial class TestScenePracticeLoopCounters : OsuTestScene
    {
        [Resolved]
        private SkinManager skins { get; set; } = null!;

        private ManualGameplayClock clock = null!;
        private ArgonPracticeLoopCounter argon = null!;
        private LegacyPracticeLoopCounter legacy = null!;

        [Test]
        public void TestLoopCounts()
        {
            create(withPractice: true);

            // Part 1: 1000–2000 ×3 (practice 1000–4000), gap (4000–5000), part 2: 3000–3500 ×2 (practice 5000–6000), outro after.
            setMode(PracticeLoopCounterMode.Section);
            check(500, "0 x 3");
            check(1500, "1 x 3");
            check(3500, "3 x 3");
            check(4500, "0 x 2");
            check(5200, "1 x 2");
            check(7000, "2 x 2");

            setMode(PracticeLoopCounterMode.Total);
            check(500, "0 x 5");
            check(2500, "2 x 5");
            check(4500, "3 x 5");
            check(5600, "5 x 5");
            check(7000, "5 x 5");

            setMode(PracticeLoopCounterMode.Both);
            check(500, "0 x 3 0 x 5");
            check(2500, "2 x 3 2 x 5");
            check(4500, "0 x 2 3 x 5");
            check(5200, "1 x 2 4 x 5");
            check(7000, "2 x 2 5 x 5");
            check(1200, "1 x 3 1 x 5");
        }

        [Test]
        public void TestArgonWireframesFollowTotalWidth()
        {
            create(withPractice: true);
            setMode(PracticeLoopCounterMode.Both);
            AddStep("seek to 1500", () => clock.CurrentTime = 1500);
            AddUntilStep("one wireframe per side", () => argon.ChildrenOfType<ArgonCounterTextComponent>().Where(c => c.WireframeTemplate.Length > 0)
                                                               .All(c => c.WireframeTemplate == "#"));
        }

        [Test]
        public void TestHiddenWithoutPractice()
        {
            SkinEditorOverlay overlay = null!;

            create(withPractice: false, overlayFactory: () => overlay = new SkinEditorOverlay(new ScalingContainer(ScalingMode.Everything)));

            AddAssert("argon content hidden", () => contentAlpha(argon), () => Is.EqualTo(0));
            AddAssert("legacy content hidden", () => contentAlpha(legacy), () => Is.EqualTo(0));
            AddAssert("counters themselves stay present", () => argon.IsPresent && legacy.IsPresent);

            AddStep("open skin editor", () => overlay.State.Value = Visibility.Visible);
            AddAssert("argon content shown", () => contentAlpha(argon), () => Is.EqualTo(1));
            AddAssert("legacy content shown", () => contentAlpha(legacy), () => Is.EqualTo(1));
            AddAssert("zeros shown", () => getText(argon), () => Is.EqualTo("0 x 0"));

            AddStep("close skin editor", () => overlay.State.Value = Visibility.Hidden);
            AddAssert("argon content hidden again", () => contentAlpha(argon), () => Is.EqualTo(0));
        }

        [Test]
        public void TestShownOutsideGameplay()
        {
            AddStep("create counters without gameplay", () => Child = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Vertical,
                Children = new Drawable[]
                {
                    argon = new ArgonPracticeLoopCounter(),
                    legacy = new LegacyPracticeLoopCounter(),
                }
            });

            AddAssert("argon content shown", () => contentAlpha(argon), () => Is.EqualTo(1));
            AddAssert("legacy content shown", () => contentAlpha(legacy), () => Is.EqualTo(1));
            AddAssert("argon zeros", () => getText(argon), () => Is.EqualTo("0 x 0"));
            AddAssert("legacy zeros", () => getText(legacy), () => Is.EqualTo("0 x 0"));
        }

        [Test]
        public void TestPracticeGroupAndNotInDefaultLayouts()
        {
            AddAssert("argon in Practice group", () => SkinComponentGroupAttribute.GetGroup(typeof(ArgonPracticeLoopCounter)), () => Is.EqualTo("Practice"));
            AddAssert("legacy in Practice group", () => SkinComponentGroupAttribute.GetGroup(typeof(LegacyPracticeLoopCounter)), () => Is.EqualTo("Practice"));
            AddAssert("both listed as skinnable", () => SerialisedDrawableInfo.GetAllAvailableDrawables().Count(t => typeof(PracticeLoopCounter).IsAssignableFrom(t)), () => Is.EqualTo(2));
        }

        private void create(bool withPractice, Func<SkinEditorOverlay>? overlayFactory = null)
        {
            AddStep("create gameplay", () =>
            {
                var ruleset = new OsuRuleset();
                var beatmap = new Beatmap { BeatmapInfo = { Ruleset = ruleset.RulesetInfo } };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

                for (int i = 0; i < 32; i++)
                    beatmap.HitObjects.Add(new HitCircle { StartTime = i * 250, Position = new Vector2(100 + i % 8 * 40, 200) });

                var mods = new List<Mod>();

                if (withPractice)
                {
                    var practice = new OsuModPractice { TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION } };
                    practice.SetParts(new[]
                    {
                        new ModPractice.PracticePart(1000, 2000, 3),
                        new ModPractice.PracticePart(3000, 3500, 2),
                    });
                    practice.ApplyToBeatmap(beatmap);
                    mods.Add(practice);
                }

                clock = new ManualGameplayClock();

                var dependencies = new List<(Type, object)>
                {
                    (typeof(GameplayState), new GameplayState(beatmap, ruleset, mods)),
                    (typeof(IGameplayClock), clock),
                };

                if (overlayFactory != null)
                    dependencies.Add((typeof(SkinEditorOverlay), overlayFactory()));

                Child = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = dependencies.ToArray(),
                    Child = new FillFlowContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 20),
                        Children = new Drawable[]
                        {
                            argon = new ArgonPracticeLoopCounter(),
                            new SkinProvidingContainer(skins.DefaultClassicSkin)
                            {
                                RelativeSizeAxes = Axes.None,
                                AutoSizeAxes = Axes.Both,
                                Child = legacy = new LegacyPracticeLoopCounter { Anchor = Anchor.TopLeft, Origin = Anchor.TopLeft },
                            },
                        }
                    },
                };
            });
        }

        private void setMode(PracticeLoopCounterMode mode) => AddStep($"mode {mode}", () => argon.Mode.Value = legacy.Mode.Value = mode);

        private void check(double time, string expected)
        {
            AddStep($"seek to {time}", () => clock.CurrentTime = time);
            AddUntilStep($"argon is {expected}", () => getText(argon), () => Is.EqualTo(expected));
            AddUntilStep($"legacy is {expected}", () => getText(legacy), () => Is.EqualTo(expected));
        }

        private static float contentAlpha(PracticeLoopCounter counter) => counter.ChildrenOfType<FillFlowContainer>().First().Alpha;

        // Visible digit and separator texts in order, joined by spaces ("1 x 3 1 x 5" in Both mode).
        private static string getText(PracticeLoopCounter counter)
        {
            IEnumerable<string> texts = counter is ArgonPracticeLoopCounter
                ? counter.ChildrenOfType<ArgonCounterTextComponent>().Where(d => isVisible(d, counter)).Select(c => c.Text.ToString())
                : counter.ChildrenOfType<LegacySpriteText>().Where(d => isVisible(d, counter)).Select(c => c.Text.ToString());

            return string.Join(' ', texts);
        }

        private static bool isVisible(Drawable d, Drawable root)
        {
            for (var current = d; current != root; current = current.Parent!)
            {
                if (current.Alpha == 0)
                    return false;
            }

            return true;
        }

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
