//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Difficulty;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.Osu.Scoring;
using osu.Game.Rulesets.Osu.Tests.Mods;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Gimmicks;
using osu.Game.Skinning;
using osu.Game.Tests.Beatmaps;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests
{
    [TestFixture]
    public class GimmickDeltaFeaturesTest
    {
        [Test]
        public void TestKeepIsPerStatAndCannotResurface()
        {
            var g = new BeatmapGimmicks();
            g.Add(new GimmickSection { StartTime = 0, EndTime = 4000, CircleSize = 3 });
            g.Add(new GimmickSection { StartTime = 100, EndTime = 500, KeepDifficulty = true, CircleSize = 6, ApproachRate = 8, ForceFlashlight = true, FlashlightSize = 2 });
            g.Add(new GimmickSection { StartTime = 600, EndTime = 800, OverallDifficulty = 8 });
            g.Add(new GimmickSection { StartTime = 1000, EndTime = 2000, CircleSize = 10, Gradual = true });

            float cs(double t) => g.ValueAt(s => s.CircleSize, t, 5, 5000);

            Assert.That(cs(50), Is.EqualTo(3));
            Assert.That(cs(900), Is.EqualTo(6));
            Assert.That(cs(1500), Is.EqualTo(8));
            Assert.That(cs(2000), Is.EqualTo(10));
            Assert.That(cs(2001), Is.EqualTo(3));
            Assert.That(cs(4500), Is.EqualTo(5));
            Assert.That(g.ValueAt(s => s.ApproachRate, 4500, 5, 5000), Is.EqualTo(8));
            Assert.That(g.FlashlightSizeAt(600, 5000, 600), Is.EqualTo(1));
        }

        [Test]
        public void TestGameplayAndHudKeepOnlyDifficulty()
        {
            var map = new OsuBeatmap { Gimmicks = new BeatmapGimmicks(), Difficulty = { SliderMultiplier = 1 } };
            map.Gimmicks.Add(new GimmickSection
            {
                StartTime = 100, EndTime = 500, KeepDifficulty = true, Gradual = true,
                ApproachRate = 9, OverallDifficulty = 8, CircleSize = 7, DrainRate = 10, SliderTickRate = 2, ForceHidden = true, NoMiss = true,
            });
            map.Gimmicks.Add(new GimmickSection
            {
                StartTime = 2000, EndTime = 3000, ApproachRate = 4, OverallDifficulty = 4, CircleSize = 4, DrainRate = 4, SliderTickRate = 1,
            });
            var slider = CreateSlider();
            slider.Gimmick = null;
            map.HitObjects.Add(slider);
            var mods = OsuGimmickMods.Apply(map, Array.Empty<Mod>());
            var difficulty = mods.OfType<OsuModSectionDifficulty>().Single();
            difficulty.ApplyToBeatmap(map);
            difficulty.ApplyToHitObject(slider);
            Assert.That(slider.TimePreempt, Is.EqualTo(600));
            Assert.That(slider.TickDistance, Is.EqualTo(50).Within(0.01));
            Assert.That(mods.OfType<OsuModHidden>().Single().IsActiveFor(slider), Is.False);

            using var health = new OsuGimmickHealthProcessor(0);
            difficulty.ApplyToHealthProcessor(health);
            Assert.That(health.DrainRateAt!(1000), Is.EqualTo(10));
            Assert.That(health.DrainRateAt!(3001), Is.Null);

            var timeline = OsuGimmickMods.CreateTimeline(map, map, Array.Empty<Mod>())!;
            var kept = timeline.GetDifficultyAt(1000);
            Assert.That(kept.ModifiesDifficulty && kept.ModifiesSliderTickRate, Is.True);
            Assert.That(kept.IsGradual, Is.False);
            Assert.That(kept.CircleSize, Is.EqualTo(7));
            Assert.That(kept.ApproachRate, Is.EqualTo(9));
            Assert.That(kept.OverallDifficulty, Is.EqualTo(8));
            Assert.That(kept.DrainRate, Is.EqualTo(10));
            Assert.That(kept.SliderTickRate, Is.EqualTo(2));
            Assert.That(timeline.ModIntervals[timeline.GetModIntervalIndexAt(1000)].Mods, Is.Empty);
            var after = timeline.GetDifficultyAt(3001);
            Assert.That(after.ModifiesDifficulty || after.ModifiesSliderTickRate, Is.False);
            Assert.That(after.ApproachRate, Is.EqualTo(map.Difficulty.ApproachRate));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestHiddenIsPerObject(bool approachOnly)
        {
            var circle = new HitCircle { StartTime = 1000, Gimmick = new HitObjectGimmick { ForceHidden = true } };
            var slider = CreateSlider();
            var normal = new HitCircle { StartTime = 1000 };
            var map = new OsuBeatmap { HitObjects = { circle, slider, normal } };
            if (approachOnly)
            {
                map.Gimmicks = new BeatmapGimmicks();
                map.Gimmicks.Add(new GimmickSection { HideApproachCircles = true });
            }

            foreach (var h in map.HitObjects)
                h.ApplyDefaults(map.ControlPointInfo, map.Difficulty);

            var hidden = OsuGimmickMods.Apply(map, Array.Empty<Mod>()).OfType<OsuModHidden>().ToArray();
            var full = hidden.Single(m => !m.OnlyFadeApproachCircles.Value);
            full.ApplyToBeatmap(map);
            Assert.That(full.IsActiveFor(circle) && full.IsActiveFor(slider), Is.True);
            Assert.That(full.IsActiveFor(normal), Is.False);
            Assert.That(circle.TimeFadeIn, Is.EqualTo(circle.TimePreempt * OsuModHidden.FADE_IN_DURATION_MULTIPLIER));
            Assert.That(slider.HeadCircle.TimeFadeIn, Is.EqualTo(circle.TimeFadeIn));
            Assert.That(normal.TimeFadeIn, Is.EqualTo(400));
            if (approachOnly)
            {
                var approach = hidden.Single(m => m.OnlyFadeApproachCircles.Value);
                Assert.That(approach.IsActiveFor(normal), Is.True);
                Assert.That(approach.IsActiveFor(slider) || approach.IsActiveFor(circle), Is.False);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestFakeJudgementsAndHealth(bool classic)
        {
            var fake = new HitCircle { StartTime = 500, Gimmick = new HitObjectGimmick { IsFakeNote = true, HPLoss = 100 } };
            var slider = CreateSlider();
            slider.ClassicSliderBehaviour = classic;
            var real = new HitCircle { StartTime = 3500 };
            var map = new OsuBeatmap { Gimmicks = new BeatmapGimmicks(), HitObjects = { fake, slider, real } };
            map.Gimmicks.Add(new GimmickSection { HPStart = 50, HP300 = 0, EnableAccuracy = true, SectionAccuracy = 100 });
            foreach (var h in map.HitObjects)
                h.ApplyDefaults(map.ControlPointInfo, map.Difficulty);

            Assert.That(slider.NestedHitObjects.OfType<SliderTick>(), Is.Not.Empty);
            Assert.That(slider.NestedHitObjects.OfType<SliderRepeat>(), Is.Not.Empty);
            Assert.That(map.GetMaxCombo(), Is.EqualTo(1));
            using var score = new OsuScoreProcessor();
            using var health = new OsuGimmickHealthProcessor(500);
            score.ApplyBeatmap(map);
            health.ApplyBeatmap(map);
            Assert.That(score.MaximumCombo, Is.EqualTo(1));
            Assert.That(health.DrainRate, Is.Zero);
            using var drawable = new DrawableHitCircle(fake);
            using var drawableSlider = new DrawableSlider(slider);
            Assert.That(drawable.DisplayResult || drawableSlider.DisplayResult, Is.False);

            foreach (var h in slider.NestedHitObjects.Prepend(fake).Append(slider))
            {
                Assert.That(h.Judgement, Is.TypeOf<IgnoreJudgement>());
                var result = new JudgementResult(h, h.Judgement) { Type = HitResult.IgnoreHit };
                score.ApplyResult(result);
                health.ApplyResult(result);
                Assert.That(health.Health.Value, Is.EqualTo(1));
                Assert.That(health.HasFailed, Is.False);
                Assert.That(score.Combo.Value, Is.Zero);
                Assert.That(score.Accuracy.Value, Is.EqualTo(1));
                Assert.That(score.TotalScore.Value, Is.Zero);
            }

            health.ApplyResult(new JudgementResult(real, real.Judgement) { Type = HitResult.Ok });
            Assert.That(health.HasFailed, Is.True, "only the real note counts towards the section accuracy");
        }

        [Test]
        public void TestFakeDoesNotEndOrAdvanceACombo()
        {
            var first = new HitCircle { StartTime = 500 };
            var fake = CreateSlider();
            fake.NewCombo = true;
            var second = new HitCircle { StartTime = 1500 };
            var map = new OsuBeatmap { HitObjects = { first, fake, second } };
            new OsuBeatmapProcessor(map).PreProcess();
            Assert.That(first.LastInCombo, Is.False);
            Assert.That(second.ComboIndex, Is.EqualTo(first.ComboIndex));
            Assert.That(second.IndexInCurrentCombo, Is.EqualTo(1));
        }

        [Test]
        public void TestAutoplayAndDifficultySkipFakeNotes()
        {
            var ruleset = new OsuRuleset();
            var map = new OsuBeatmap
            {
                BeatmapInfo = { Ruleset = ruleset.RulesetInfo },
                HitObjects =
                {
                    new HitCircle { StartTime = 500, Gimmick = new HitObjectGimmick { IsFakeNote = true } },
                    CreateSlider(),
                    new HitCircle { StartTime = 2000, Position = new Vector2(150, 200) },
                    new HitCircle { StartTime = 3000, Position = new Vector2(350, 100) },
                }
            };
            var attributes = (OsuDifficultyAttributes)ruleset.CreateDifficultyCalculator(new TestWorkingBeatmap(map)).Calculate();
            Assert.That(attributes.HitCircleCount, Is.EqualTo(2));
            Assert.That(attributes.SliderCount, Is.Zero);
            Assert.That(attributes.MaxCombo, Is.EqualTo(2));
            Assert.That(OsuGimmickMods.CreateDifficultyHitObjects(map, _ => 1.5), Has.Count.EqualTo(1));

            var frames = new OsuAutoGenerator(map, Array.Empty<Mod>()).Generate().Frames.Cast<OsuReplayFrame>();
            Assert.That(frames.Where(f => f.Actions.Count > 0).Select(f => f.Time), Is.EqualTo(new[] { 2000d, 3000d }));
        }

        [Test]
        public void TestFakeHitsoundsFlagAndInheritance()
        {
            Assert.That(HitObjectGimmick.TryParse("O,0,Fake", out _, out var audible), Is.True);
            Assert.That(audible!.PlayFakeHitsounds, Is.True);
            Assert.That(audible.ToLegacyString(0), Is.EqualTo("O,0,Fake"));

            Assert.That(HitObjectGimmick.TryParse("O,0,Fake|FakeHitsounds=0", out _, out var silent), Is.True);
            Assert.That(silent!.IsFakeNote, Is.True);
            Assert.That(silent.PlayFakeHitsounds, Is.False);
            Assert.That(silent.ToLegacyString(0), Is.EqualTo("O,0,Fake|FakeHitsounds=0"));
            Assert.That(silent.Clone().PlayFakeHitsounds, Is.False);

            Assert.That(HitObjectGimmick.TryParse("O,0,FakeHitsounds=0", out _, out _), Is.False);

            var slider = CreateSlider();
            slider.Gimmick!.PlayFakeHitsounds = false;
            slider.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty { SliderMultiplier = 1 });

            Assert.That(slider.IsSilentFakeNote, Is.True);
            Assert.That(slider.NestedHitObjects, Is.Not.Empty);
            Assert.That(slider.NestedHitObjects.All(h => h.IsSilentFakeNote), Is.True);
        }

        internal static Slider CreateSlider() => new Slider
        {
            StartTime = 1000, Position = new Vector2(200, 150), RepeatCount = 1,
            Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(200, 0) }),
            Gimmick = new HitObjectGimmick { IsFakeNote = true, ForceHidden = true, HPLoss = 100 },
        };
    }

    public partial class TestSceneGimmickDeltaFeaturesTestEditor : EditorTestScene
    {
        protected override Ruleset CreateEditorRuleset() => new OsuRuleset();

        protected override IBeatmap CreateBeatmap(RulesetInfo ruleset) => new TestBeatmap(ruleset, false);

        [Test]
        public void TestLiveSliderOverrides()
        {
            AddStep("add slider and enter gimmicks", () =>
            {
                EditorBeatmap.Add(new HitCircle { StartTime = 200 });
                var slider = GimmickDeltaFeaturesTest.CreateSlider();
                slider.Gimmick = null;
                EditorBeatmap.Add(slider);
                EditorBeatmap.UpdateAllHitObjects();
                Editor.Mode.Value = EditorScreenMode.Gimmicks;
            });
            AddUntilStep("wait for gimmicks", () => screen()?.IsLoaded == true);
            AddStep("select slider", () =>
            {
                EditorClock.Seek(950);
                EditorBeatmap.SelectedHitObjects.Clear();
                EditorBeatmap.SelectedHitObjects.Add(EditorBeatmap.HitObjects[1]);
            });
            AddUntilStep("show settings", () => flow()?.IsPresent == true && sliderHead()?.Alpha > 0.5f);
            AddAssert("play hitsounds hidden before fake enabled", () => !checkBox("Play hitsounds").Parent!.IsPresent);
            AddStep("enable fake and hidden", () =>
            {
                toggle("Fake note (auto-hit)");
                toggle("Force Hidden");
            });
            AddUntilStep("head hidden, auto-judged and hitsounds option visible", () =>
                sliderHead() is { Alpha: < 0.05f, Result.Judgement: IgnoreJudgement }
                && checkBox("Play hitsounds") is { Parent.IsPresent: true, Current.Value: true });
            AddStep("mute fake hitsounds", () => toggle("Play hitsounds"));
            AddAssert("fake hitsounds muted", () => EditorBeatmap.SelectedHitObjects.Single().Gimmick is { IsFakeNote: true, PlayFakeHitsounds: false });
            AddStep("disable hidden and require left key", () =>
            {
                toggle("Force Hidden");
                flow()!.ChildrenOfType<FormDropdown<HitObjectRequiredKey?>>().Single().Current.Value = HitObjectRequiredKey.Left;
            });
            AddUntilStep("head visible and playable again", () =>
                sliderHead() is { Alpha: > 0.5f, Result.Judgement: not IgnoreJudgement }
                && !checkBox("Play hitsounds").Parent!.IsPresent
                && EditorBeatmap.SelectedHitObjects.Single().Gimmick is { IsFakeNote: false, PlayFakeHitsounds: true, RequiredKey: HitObjectRequiredKey.Left });

            GimmicksScreen? screen() => Editor.ChildrenOfType<GimmicksScreen>().SingleOrDefault();
            HitObjectGimmickSettingsFlow? flow() => screen()?.ChildrenOfType<HitObjectGimmickSettingsFlow>().SingleOrDefault();
            DrawableSliderHead? sliderHead() => screen()?.ChildrenOfType<DrawableSliderHead>().FirstOrDefault(d => d.HitObject != null);
            FormCheckBox checkBox(string name) => flow()!.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == name);
            void toggle(string name)
            {
                var check = checkBox(name);
                check.Current.Value = !check.Current.Value;
            }
        }
    }

    public partial class TestSceneGimmickDeltaFeaturesTest : OsuModTestScene
    {
        private static readonly PropertyInfo samples_property = typeof(DrawableHitObject).GetProperty("Samples", BindingFlags.Instance | BindingFlags.NonPublic)!;

        private readonly List<JudgementResult> results = new List<JudgementResult>();
        private readonly List<(HitObject HitObject, bool RequestedPlaying)> samplePlayback = new List<(HitObject, bool)>();

        protected override TestPlayer CreateModPlayer(Ruleset ruleset)
        {
            results.Clear();
            samplePlayback.Clear();
            var player = base.CreateModPlayer(ruleset);
            player.OnLoadComplete += _ =>
            {
                player.ScoreProcessor.NewJudgement += results.Add;
                player.DrawableRuleset.Playfield.NewResult += (dho, _) =>
                {
                    if (dho is DrawableSliderTail)
                        return;

                    var samples = (PausableSkinnableSound?)samples_property.GetValue(dho);
                    samplePlayback.Add((dho.HitObject, samples?.RequestedPlaying == true));
                };
            };
            return player;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TestFakeNoteHitsoundPlayback(bool playHitsounds)
        {
            var position = new Vector2(200, 150);
            CreateModTest(new ModTestData
            {
                Autoplay = false,
                CreateBeatmap = () =>
                {
                    var fakeSlider = GimmickDeltaFeaturesTest.CreateSlider();
                    fakeSlider.Gimmick!.PlayFakeHitsounds = playHitsounds;
                    fakeSlider.Samples = new List<HitSampleInfo> { new HitSampleInfo(HitSampleInfo.HIT_NORMAL) };

                    var map = new Beatmap
                    {
                        Difficulty = { SliderMultiplier = 1 },
                        HitObjects =
                        {
                            new HitCircle
                            {
                                StartTime = 800,
                                Position = position,
                                Samples = new List<HitSampleInfo> { new HitSampleInfo(HitSampleInfo.HIT_NORMAL) },
                                Gimmick = new HitObjectGimmick { IsFakeNote = true, PlayFakeHitsounds = playHitsounds },
                            },
                            fakeSlider,
                            new HitCircle
                            {
                                StartTime = 3500,
                                Position = position,
                                Samples = new List<HitSampleInfo> { new HitSampleInfo(HitSampleInfo.HIT_NORMAL) },
                            },
                        }
                    };
                    map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
                    return map;
                },
                ReplayFrames = new List<ReplayFrame>
                {
                    new OsuReplayFrame(3450, position),
                    new OsuReplayFrame(3500, position, OsuAction.LeftButton),
                    new OsuReplayFrame(3550, position),
                },
                PassCondition = () =>
                    results.Count == 8
                    && samplePlayback.Count == 7
                    && samplePlayback.Where(p => p.HitObject.IsFakeNote).All(p => p.RequestedPlaying == playHitsounds)
                    && samplePlayback.Single(p => !p.HitObject.IsFakeNote).RequestedPlaying,
            });
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestOverlappingFakeNotes(bool classic)
        {
            var position = new Vector2(200, 150);
            CreateModTest(new ModTestData
            {
                Autoplay = false,
                Mods = classic ? new Mod[] { new OsuModClassic() } : Array.Empty<Mod>(),
                CreateBeatmap = () =>
                {
                    var map = new Beatmap
                    {
                        Difficulty = { SliderMultiplier = 1 },
                        HitObjects =
                        {
                            new HitCircle { StartTime = 1000, Position = position, Gimmick = new HitObjectGimmick { IsFakeNote = true } },
                            GimmickDeltaFeaturesTest.CreateSlider(),
                            new HitCircle { StartTime = 1000, Position = position },
                        }
                    };
                    map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
                    return map;
                },
                ReplayFrames = new List<ReplayFrame>
                {
                    new OsuReplayFrame(950, position),
                    new OsuReplayFrame(990, position, OsuAction.LeftButton),
                    new OsuReplayFrame(1000, position),
                    new OsuReplayFrame(3050, Vector2.Zero),
                },
                PassCondition = () => results.Count == 8
                                      && results.Count(r => r.Type == HitResult.Great && !r.HitObject.IsFakeNote) == 1
                                      && results.Count(r => r.Type == HitResult.IgnoreHit && r.HitObject.IsFakeNote && r.TimeOffset >= 0 && r.TimeOffset < 30) == 7,
            });
        }
    }
}
