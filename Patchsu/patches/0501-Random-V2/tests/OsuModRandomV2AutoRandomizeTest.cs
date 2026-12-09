// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online.API;
using osu.Game.Overlays;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Scoring;
using osu.Game.Tests.Visual;
using osuTK;
using osuTK.Input;
using Vector2 = osuTK.Vector2;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    [TestFixture]
    public class OsuModRandomV2AutoRandomizeTest
    {
        [Test]
        public void TestRemoveStacksOrderInRandomizeSection()
        {
            var mod = new OsuModRandomV2();
            var visibleLabels = mod.GetOrderedSettingsSourceProperties()
                .Where(p => !p.Item1.HideInSettings)
                .Select(p => p.Item1.Label.ToString())
                .ToList();

            int applyIdx = visibleLabels.IndexOf("Apply to patterns");
            int removeIdx = visibleLabels.IndexOf("Remove stacks");
            int angleIdx = visibleLabels.IndexOf("Angle style");
            int modeIdx = visibleLabels.IndexOf("Pattern mode");

            Assert.That(applyIdx, Is.GreaterThanOrEqualTo(0));
            Assert.That(removeIdx, Is.EqualTo(applyIdx + 1), "Remove stacks should be directly under Apply to patterns.");
            Assert.That(removeIdx, Is.LessThan(angleIdx), "Remove stacks should be above Angle style.");
            Assert.That(removeIdx, Is.LessThan(modeIdx), "Remove stacks should be in the Randomize section before Patternize.");
        }

        [Test]
        public void TestAutoRandomizeControlOrderUnderEveryCategory()
        {
            var mod = new OsuModRandomV2();
            var visibleProps = mod.GetOrderedSettingsSourceProperties()
                .Where(p => !p.Item1.HideInSettings)
                .Select(p => p.Item2.Name)
                .ToList();

            assertConsecutive(visibleProps, nameof(OsuModRandomV2.PatternMask), nameof(OsuModRandomV2.AutoRandomizePatterns), nameof(OsuModRandomV2.AutoRandomizePatternsRange));
            assertConsecutive(visibleProps, nameof(OsuModRandomV2.JumpPatterns), nameof(OsuModRandomV2.AutoRandomizeJumps), nameof(OsuModRandomV2.AutoRandomizeJumpsRange));
            assertConsecutive(visibleProps, nameof(OsuModRandomV2.StreamPatterns), nameof(OsuModRandomV2.AutoRandomizeStreams), nameof(OsuModRandomV2.AutoRandomizeStreamsRange));
            assertConsecutive(visibleProps, nameof(OsuModRandomV2.BurstPatterns), nameof(OsuModRandomV2.AutoRandomizeBursts), nameof(OsuModRandomV2.AutoRandomizeBurstsRange));

            static void assertConsecutive(List<string> props, string first, string second, string third)
            {
                int idx = props.IndexOf(first);
                Assert.That(idx, Is.GreaterThanOrEqualTo(0), $"{first} missing");
                Assert.That(props[idx + 1], Is.EqualTo(second), $"{second} should be right under {first}");
                Assert.That(props[idx + 2], Is.EqualTo(third), $"{third} should be right under {second}");
            }
        }

        [Test]
        public void TestZeroToSixteenTrueRandomCanRollZeroAndSixteen()
        {
            var counts = new HashSet<int>();
            for (int seed = 1; seed <= 500; seed++)
            {
                int mask = OsuModRandomV2.RollPatternMask(new Random(seed), "0-16");
                int pop = BitOperations.PopCount((uint)mask);
                Assert.That(pop, Is.InRange(0, 16));
                counts.Add(pop);
            }

            Assert.That(counts.Contains(0), Is.True, "0-16 should be able to roll 0 patterns (true random).");
            Assert.That(counts.Contains(16), Is.True, "0-16 should be able to roll all 16 patterns.");
            Assert.That(counts.Count, Is.EqualTo(17), "All counts 0..16 should be reachable.");
        }

        [Test]
        public void TestZeroToZeroActsAsTrueRandom()
        {
            var counts = new HashSet<int>();
            for (int seed = 1; seed <= 500; seed++)
            {
                int mask = OsuModRandomV2.RollPatternMask(new Random(seed), "0-0");
                counts.Add(BitOperations.PopCount((uint)mask));
            }

            Assert.That(counts.Contains(0), Is.True);
            Assert.That(counts.Contains(16), Is.True);
            Assert.That(counts.Count, Is.EqualTo(17));
        }

        [TestCase("2-5", 2, 5)]
        [TestCase("4-4", 4, 4)]
        [TestCase("0-3", 0, 3)]
        [TestCase("14-16", 14, 16)]
        public void TestRangeBoundsRespected(string range, int expectedMin, int expectedMax)
        {
            var counts = new HashSet<int>();
            for (int seed = 1; seed <= 300; seed++)
            {
                int mask = OsuModRandomV2.RollPatternMask(new Random(seed), range);
                int pop = BitOperations.PopCount((uint)mask);
                Assert.That(pop, Is.InRange(expectedMin, expectedMax));
                counts.Add(pop);
            }

            Assert.That(counts.Min(), Is.EqualTo(expectedMin));
            Assert.That(counts.Max(), Is.EqualTo(expectedMax));
        }

        [Test]
        public void TestAutoRandomizeIsIndependentOfSeed()
        {
            var template = new OsuModRandomV2
            {
                Seed = { Value = 12345 },
                SeparatePatterns = { Value = true },
                AutoRandomizeJumps = { Value = true },
                AutoRandomizeJumpsRange = { Value = "2-6" },
            };

            // Multiple fresh plays/retries with the exact same fixed Seed should roll distinct pattern combinations.
            var rolledMasks = new HashSet<int>();
            for (int i = 0; i < 20; i++)
            {
                var clone = (OsuModRandomV2)template.DeepClone();
                clone.CommitAutoRandomizedPatterns();
                Assert.That(clone.AutoRandomizeJumps.Value, Is.False);
                rolledMasks.Add(clone.JumpPatterns.Value);
            }

            Assert.That(rolledMasks.Count, Is.GreaterThan(5), "Fresh clones with identical Seed should independently roll different pattern combinations.");

            // Conversely, with the same explicit pattern seed, changing Seed must not change the rolled pattern masks.
            var modA = (OsuModRandomV2)template.DeepClone();
            modA.Seed.Value = 111;
            modA.CommitAutoRandomizedPatterns(77777);

            var modB = (OsuModRandomV2)template.DeepClone();
            modB.Seed.Value = 999999;
            modB.CommitAutoRandomizedPatterns(77777);

            Assert.That(modA.JumpPatterns.Value, Is.EqualTo(modB.JumpPatterns.Value));
        }

        [Test]
        public void TestAllZeroSeparateRollClearsSharedFallbackAndMatchesNoPatterns()
        {
            // Find a pattern seed where all three per-type rolls produce 0 patterns.
            int zeroSeed = -1;
            for (int s = 1; s <= 100000; s++)
            {
                var rng = new Random(s);
                if (OsuModRandomV2.RollPatternMask(rng, "0-16") == 0
                    && OsuModRandomV2.RollPatternMask(rng, "0-16") == 0
                    && OsuModRandomV2.RollPatternMask(rng, "0-16") == 0)
                {
                    zeroSeed = s;
                    break;
                }
            }

            Assert.That(zeroSeed, Is.GreaterThan(0), "Expected to find a seed rolling 0 for all three categories.");

            var mod = new OsuModRandomV2
            {
                Seed = { Value = 42 },
                CustomAngle = { Value = true },
                Angle = { Value = OsuModRandomV2.AngleEnum.Custom },
                SeparatePatterns = { Value = true },
                PatternMask = { Value = 1 << 11 }, // stale shared list that must NOT be used when per-type rolls 0
                AutoRandomizeJumps = { Value = true },
                AutoRandomizeStreams = { Value = true },
                AutoRandomizeBursts = { Value = true },
            };

            mod.CommitAutoRandomizedPatterns(zeroSeed);

            Assert.That(mod.JumpPatterns.Value, Is.EqualTo(0));
            Assert.That(mod.StreamPatterns.Value, Is.EqualTo(0));
            Assert.That(mod.BurstPatterns.Value, Is.EqualTo(0));
            Assert.That(mod.PatternMask.Value, Is.EqualTo(0), "Stale shared PatternMask must be cleared when all per-type lists roll 0.");
            Assert.That(mod.AutoRandomizeJumps.Value, Is.False);
            Assert.That(mod.AutoRandomizeStreams.Value, Is.False);
            Assert.That(mod.AutoRandomizeBursts.Value, Is.False);

            var rolledBeatmap = createJumpBeatmap();
            mod.ApplyToBeatmap(rolledBeatmap);

            var plainMod = new OsuModRandomV2
            {
                Seed = { Value = 42 },
                CustomAngle = { Value = true },
                Angle = { Value = OsuModRandomV2.AngleEnum.Custom },
            };
            var plainBeatmap = createJumpBeatmap();
            plainMod.ApplyToBeatmap(plainBeatmap);

            for (int i = 0; i < rolledBeatmap.HitObjects.Count; i++)
                Assert.That(rolledBeatmap.HitObjects[i].Position, Is.EqualTo(plainBeatmap.HitObjects[i].Position));
        }

        [Test]
        public void TestApplyToBeatmapCommitsConcretePatternsForScoreReplayAndUseTheseMods()
        {
            var ruleset = new OsuRuleset();
            var liveMod = new OsuModRandomV2
            {
                Seed = { Value = 42 },
                SeparatePatterns = { Value = true },
                AutoRandomizeJumps = { Value = true },
                AutoRandomizeJumpsRange = { Value = "2-4" },
            };

            var liveBeatmap = createJumpBeatmap();
            liveMod.ApplyToBeatmap(liveBeatmap);

            Assert.That(liveMod.AutoRandomizeJumps.Value, Is.False, "Gameplay clone should turn AutoRandomize off after rolling.");
            Assert.That(BitOperations.PopCount((uint)liveMod.JumpPatterns.Value), Is.InRange(2, 4));
            Assert.That(liveMod.CustomAngle.Value, Is.True, "Non-zero rolled patterns must enable CustomAngle so replays match.");

            // Round-trip through APIMod (same path as score/replay saving and "Use these mods").
            var apiMod = new APIMod(liveMod);
            var replayMod = (OsuModRandomV2)apiMod.ToMod(ruleset);

            Assert.That(replayMod.AutoRandomizeJumps.Value, Is.False);
            Assert.That(replayMod.JumpPatterns.Value, Is.EqualTo(liveMod.JumpPatterns.Value));

            var desc = replayMod.SettingDescription.ToDictionary(x => x.setting.ToString(), x => x.value.ToString());
            Assert.That(desc["Jump patterns"], Does.Not.StartWith("Auto"));

            var replayBeatmap = createJumpBeatmap();
            replayMod.ApplyToBeatmap(replayBeatmap);

            for (int i = 0; i < liveBeatmap.HitObjects.Count; i++)
                Assert.That(replayBeatmap.HitObjects[i].Position, Is.EqualTo(liveBeatmap.HitObjects[i].Position));
        }

        [Test]
        public void TestSettingDescriptionFormatsAutoRandomize()
        {
            var mod = new OsuModRandomV2
            {
                SeparatePatterns = { Value = true },
                AutoRandomizeJumps = { Value = true },
                AutoRandomizeJumpsRange = { Value = "2-5" },
                AutoRandomizeBursts = { Value = true },
                AutoRandomizeBurstsRange = { Value = "4-4" },
            };

            var beforePlay = mod.SettingDescription.ToDictionary(x => x.setting.ToString(), x => x.value.ToString());
            Assert.That(beforePlay["Jump patterns"], Is.EqualTo("Auto (2–5)"));
            Assert.That(beforePlay["Burst patterns"], Is.EqualTo("Auto (4)"));
            Assert.That(beforePlay.ContainsKey("Auto-randomize"), Is.False);
            Assert.That(beforePlay.ContainsKey("Pattern count"), Is.False);

            mod.ApplyToBeatmap(createJumpBeatmap());
            var afterPlay = mod.SettingDescription.ToDictionary(x => x.setting.ToString(), x => x.value.ToString());
            Assert.That(afterPlay["Jump patterns"], Does.Not.StartWith("Auto"));
            Assert.That(afterPlay["Burst patterns"], Does.Not.StartWith("Auto"));
        }

        [Test]
        public void TestDifficultyPreviewIsDeterministicAndNonZero()
        {
            var modA = new OsuModRandomV2
            {
                SeparatePatterns = { Value = true },
                AutoRandomizeStreams = { Value = true },
                AutoRandomizeStreamsRange = { Value = "0-16" },
                LiteralStreamPatterns = { Value = true },
            };
            var modB = (OsuModRandomV2)modA.DeepClone();

            modA.PrepareForDifficultyPreview();
            modB.PrepareForDifficultyPreview();

            Assert.That(modA.StreamPatterns.Value, Is.Not.EqualTo(0), "Difficulty preview should never get stuck on 0 patterns.");
            Assert.That(modA.StreamPatterns.Value, Is.EqualTo(modB.StreamPatterns.Value), "Difficulty preview should be deterministic.");
            Assert.That(modA.AutoRandomizeStreams.Value, Is.False);
            Assert.That(modA.CustomAngle.Value, Is.True);

            // Also check allowZero: false across many seeds never returns 0 for 0-16 or 0-0.
            for (int seed = 0; seed < 200; seed++)
            {
                Assert.That(OsuModRandomV2.RollPatternMask(new Random(seed), "0-16", allowZero: false), Is.Not.EqualTo(0));
                Assert.That(OsuModRandomV2.RollPatternMask(new Random(seed), "0-0", allowZero: false), Is.Not.EqualTo(0));
            }
        }

        private static OsuBeatmap createJumpBeatmap()
        {
            var beatmap = new OsuBeatmap
            {
                BeatmapInfo = { Difficulty = new BeatmapDifficulty { CircleSize = 4f } },
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 400 });

            for (int i = 0; i < 16; i++)
            {
                beatmap.HitObjects.Add(new HitCircle
                {
                    StartTime = 1000 + i * 200,
                    Position = new Vector2(100 + (i % 4) * 90, 120 + (i / 4) * 50),
                });
            }

            return beatmap;
        }
    }

    [HeadlessTest]
    public partial class OsuModRandomV2AutoRandomizeTestScene : OsuManualInputManagerTestScene
    {
        [Cached]
        private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Green);

        private OsuModRandomV2 mod = null!;
        private OsuScrollContainer scroll = null!;
        private FillFlowContainer flow = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("create settings controls", () =>
            {
                mod = new OsuModRandomV2();
                Child = scroll = new OsuScrollContainer
                {
                    Width = 420,
                    Height = 650,
                    Child = flow = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 8),
                        ChildrenEnumerable = mod.CreateSettingsControls(),
                    }
                };
            });
            AddWaitStep("layout", 2);
        }

        [Test]
        public void TestAutoRandomizeGraysOutCheckboxesAndRevealsRangeSlider()
        {
            OsuModRandomV2.JumpPatternSetting jumpSetting = null!;
            OsuModRandomV2.StreamPatternSetting streamSetting = null!;
            OsuModRandomV2.JumpPatternCountRangeSetting jumpRange = null!;
            OsuModRandomV2.LiteralStreamsToggle literalToggle = null!;
            OsuModRandomV2.MirroredResponsesSetting mirroredToggle = null!;

            AddStep("find controls", () =>
            {
                jumpSetting = flow.ChildrenOfType<OsuModRandomV2.JumpPatternSetting>().Single();
                streamSetting = flow.ChildrenOfType<OsuModRandomV2.StreamPatternSetting>().Single();
                jumpRange = flow.ChildrenOfType<OsuModRandomV2.JumpPatternCountRangeSetting>().Single();
                literalToggle = flow.ChildrenOfType<OsuModRandomV2.LiteralStreamsToggle>().Single();
                mirroredToggle = flow.ChildrenOfType<OsuModRandomV2.MirroredResponsesSetting>().Single();
            });

            AddAssert("jump checkboxes enabled and visible initially", () =>
                jumpSetting.IsPresent && jumpSetting.ChildrenOfType<OsuCheckbox>().All(c => !c.Current.Disabled));
            AddAssert("jump range slider hidden initially", () => !jumpRange.IsPresent);
            AddAssert("mirrored toggle hidden initially", () => !mirroredToggle.IsPresent);
            AddAssert("literal streams hidden initially", () => !literalToggle.IsPresent);

            AddStep("enable jump auto-randomize", () => mod.AutoRandomizeJumps.Value = true);
            AddWaitStep("layout", 2);

            AddAssert("jump checkboxes still visible but grayed out", () =>
                jumpSetting.IsPresent && jumpSetting.ChildrenOfType<OsuCheckbox>().All(c => c.Current.Disabled));
            AddAssert("stream checkboxes stay enabled", () =>
                streamSetting.ChildrenOfType<OsuCheckbox>().All(c => !c.Current.Disabled));
            AddAssert("jump range slider visible", () => jumpRange.IsPresent);
            AddAssert("custom angle and mirrored responses activated", () => mod.CustomAngle.Value && mirroredToggle.IsPresent);
            AddAssert("literal streams still hidden until stream patterns active", () => !literalToggle.IsPresent);

            AddStep("enable stream auto-randomize", () => mod.AutoRandomizeStreams.Value = true);
            AddWaitStep("layout", 2);

            AddAssert("literal streams shown when stream auto-randomize is on", () => literalToggle.IsPresent);

            AddStep("disable jump auto-randomize", () => mod.AutoRandomizeJumps.Value = false);
            AddWaitStep("layout", 2);

            AddAssert("jump checkboxes re-enabled and range hidden", () =>
                jumpSetting.ChildrenOfType<OsuCheckbox>().All(c => !c.Current.Disabled) && !jumpRange.IsPresent);
        }

        [Test]
        public void TestSameForAllNotesModeAutoRandomizeAndRangeDrag()
        {
            OsuModRandomV2.PatternSetting sharedSetting = null!;
            OsuModRandomV2.SharedAutoRandomizeToggle sharedAutoToggle = null!;
            OsuModRandomV2.SharedPatternCountRangeSetting sharedRange = null!;
            OsuModRandomV2.PatternCountRangeSlider slider = null!;

            AddStep("switch to Same for all notes", () => mod.SeparatePatterns.Value = false);
            AddWaitStep("layout", 2);

            AddStep("find shared controls", () =>
            {
                sharedSetting = flow.ChildrenOfType<OsuModRandomV2.PatternSetting>().First(s => s.GetType() == typeof(OsuModRandomV2.PatternSetting));
                sharedAutoToggle = flow.ChildrenOfType<OsuModRandomV2.SharedAutoRandomizeToggle>().First(s => s.GetType() == typeof(OsuModRandomV2.SharedAutoRandomizeToggle));
                sharedRange = flow.ChildrenOfType<OsuModRandomV2.SharedPatternCountRangeSetting>().First(s => s.GetType() == typeof(OsuModRandomV2.SharedPatternCountRangeSetting));
                slider = sharedRange.ChildrenOfType<OsuModRandomV2.PatternCountRangeSlider>().Single();
            });

            AddAssert("shared list and auto toggle visible", () => sharedSetting.IsPresent && sharedAutoToggle.IsPresent);
            AddAssert("shared range hidden initially", () => !sharedRange.IsPresent);

            AddStep("enable shared auto-randomize", () => mod.AutoRandomizePatterns.Value = true);
            AddWaitStep("layout", 2);

            AddAssert("shared checkboxes grayed out and range visible", () =>
                sharedSetting.IsPresent
                && sharedSetting.ChildrenOfType<OsuCheckbox>().All(c => c.Current.Disabled)
                && sharedRange.IsPresent);

            AddStep("set min > max pushes max up and scroll into view", () =>
            {
                slider.UpperValue.Value = 5;
                slider.LowerValue.Value = 8;
                slider.FinishTransforms(true);
                scroll.ScrollIntoView(sharedRange, false);
            });
            AddWaitStep("layout", 2);

            AddAssert("range synced to 8-8", () => mod.AutoRandomizePatternsRange.Value == "8-8" && slider.UpperValue.Value == 8);

            AddStep("click right of overlapped nub pulls max right", () =>
            {
                var quad = slider.ScreenSpaceDrawQuad;
                var target = new Vector2(quad.TopLeft.X + quad.Width * 0.9f, quad.Centre.Y);
                InputManager.MoveMouseTo(target);
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("upper moved above 8 while lower stayed 8", () => slider.LowerValue.Value == 8 && slider.UpperValue.Value > 8);

            AddStep("finish animation and click left of lower nub pulls min left", () =>
            {
                slider.FinishTransforms(true);
                var quad = slider.ScreenSpaceDrawQuad;
                var target = new Vector2(quad.TopLeft.X + quad.Width * 0.15f, quad.Centre.Y);
                InputManager.MoveMouseTo(target);
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("lower moved below 8", () => slider.LowerValue.Value < 8);

            AddStep("reset range to default", () => mod.AutoRandomizePatternsRange.SetDefault());
            AddAssert("both bounds restored to 0-16", () => slider.LowerValue.Value == 0 && slider.UpperValue.Value == 16 && mod.AutoRandomizePatternsRange.Value == "0-16");
        }

        [Test]
        public void TestRangeSliderFollowsPatch3ClickRules()
        {
            OsuModRandomV2.SharedPatternCountRangeSetting sharedRange = null!;
            OsuModRandomV2.PatternCountRangeSlider slider = null!;

            AddStep("enable shared auto-randomize and scroll into view", () =>
            {
                mod.SeparatePatterns.Value = false;
                mod.AutoRandomizePatterns.Value = true;
            });
            AddWaitStep("layout", 2);

            AddStep("find slider and scroll into view", () =>
            {
                sharedRange = flow.ChildrenOfType<OsuModRandomV2.SharedPatternCountRangeSetting>().First(s => s.GetType() == typeof(OsuModRandomV2.SharedPatternCountRangeSetting));
                slider = sharedRange.ChildrenOfType<OsuModRandomV2.PatternCountRangeSlider>().Single();
                scroll.ScrollIntoView(sharedRange, false);
            });
            AddWaitStep("layout", 2);

            AddStep("right-click near right moves lower nub (furthest)", () =>
            {
                var quad = slider.ScreenSpaceDrawQuad;
                InputManager.MoveMouseTo(new Vector2(quad.TopLeft.X + quad.Width * 0.8f, quad.Centre.Y));
                InputManager.Click(MouseButton.Right);
                slider.FinishTransforms(true);
            });
            AddAssert("lower moved above 8, upper stayed 16", () => slider.LowerValue.Value > 8 && slider.UpperValue.Value == 16);

            AddWaitStep("wait out double-click window", 10);

            AddStep("right-click near left moves upper nub (furthest)", () =>
            {
                var quad = slider.ScreenSpaceDrawQuad;
                InputManager.MoveMouseTo(new Vector2(quad.TopLeft.X + quad.Width * 0.25f, quad.Centre.Y));
                InputManager.Click(MouseButton.Right);
                slider.FinishTransforms(true);
            });
            AddAssert("upper moved below 8", () => slider.UpperValue.Value < 8);

            AddStep("middle-click resets both bounds", () =>
            {
                InputManager.Click(MouseButton.Middle);
                slider.FinishTransforms(true);
            });
            AddAssert("both reset to 0-16", () => slider.LowerValue.Value == 0 && slider.UpperValue.Value == 16 && mod.AutoRandomizePatternsRange.Value == "0-16");

            AddStep("set upper to 8 and double right-click upper nub", () =>
            {
                slider.UpperValue.Value = 8;
                slider.FinishTransforms(true);
            });
            AddWaitStep("settle", 4);

            AddStep("single right-click on upper nub does not move anything", () =>
            {
                InputManager.MoveMouseTo(slider.UpperNub.ScreenSpaceDrawQuad.Centre);
                InputManager.Click(MouseButton.Right);
            });
            AddAssert("still 0-8 after single right-click on nub", () => slider.LowerValue.Value == 0 && slider.UpperValue.Value == 8);

            AddWaitStep("wait out double-click window", 10);

            AddStep("double right-click on upper nub resets it", () =>
            {
                InputManager.MoveMouseTo(slider.UpperNub.ScreenSpaceDrawQuad.Centre);
                InputManager.Click(MouseButton.Right);
                InputManager.Click(MouseButton.Right);
            });
            AddAssert("upper reset to 16", () => slider.LowerValue.Value == 0 && slider.UpperValue.Value == 16);
        }
    }
}
