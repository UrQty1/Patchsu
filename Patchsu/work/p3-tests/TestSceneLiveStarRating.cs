// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Difficulty;
using osu.Game.Rulesets.Osu.Judgements;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osu.Game.Skinning;
using osu.Game.Tests.Beatmaps;
using osu.Game.Tests.Gameplay;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Tests.Visual.Gameplay
{
    /// <summary>
    /// Patchsu 0003: tests <see cref="LiveStarRating"/> (<see cref="ArgonLiveStarRating"/> and <see cref="LegacyLiveStarRating"/>)
    /// and the shared timed difficulty attributes task on <see cref="GameplayState"/>.
    /// </summary>
    public partial class TestSceneLiveStarRating : OsuTestScene
    {
        [Test]
        public void TestValueMatchesTimedAttributesAndReverts()
        {
            CountingOsuRuleset ruleset = null!;
            GameplayState gameplayState = null!;
            ScoreProcessor scoreProcessor = null!;
            ArgonLiveStarRating argon = null!;
            LegacyLiveStarRating legacy = null!;
            List<TimedDifficultyAttributes> expectedTimed = null!;
            JudgementResult j0 = null!;
            JudgementResult jMid = null!;
            JudgementResult jLast = null!;

            AddStep("setup gameplay state and counters", () =>
            {
                ruleset = new CountingOsuRuleset();
                gameplayState = TestGameplayState.Create(ruleset);
                scoreProcessor = gameplayState.ScoreProcessor;

                expectedTimed = ruleset.CreateBaseDifficultyCalculator(new TestWorkingBeatmap(gameplayState.Beatmap)).CalculateTimed();
                Assert.That(expectedTimed.Count, Is.GreaterThan(5));

                Child = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (Type, object)[]
                    {
                        (typeof(ScoreProcessor), scoreProcessor),
                        (typeof(GameplayState), gameplayState),
                    },
                    Children = new Drawable[]
                    {
                        argon = new ArgonLiveStarRating
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Position = new Vector2(80, 0),
                        },
                        legacy = new LegacyLiveStarRating
                        {
                            Anchor = Anchor.CentreRight,
                            Origin = Anchor.CentreRight,
                            Position = new Vector2(-80, 0),
                        },
                    },
                };
            });

            AddUntilStep("counters valid", () => argon.IsValid && legacy.IsValid);
            AddAssert("initial value is 0", () => argon.Current.Value == 0 && legacy.Current.Value == 0);
            AddAssert("initial formatted text is 0.00", () =>
                getDisplayedText(argon) == "0.00" && getDisplayedText(legacy) == "0.00");

            AddStep("apply first judgement", () =>
            {
                j0 = applyJudgement(gameplayState, scoreProcessor, gameplayState.Beatmap.HitObjects[0]);
            });

            AddAssert("SR matches first hit object", () =>
            {
                double expected = expectedTimed[0].Attributes.StarRating;
                return Math.Abs(argon.Current.Value - expected) < 1e-6
                    && Math.Abs(legacy.Current.Value - expected) < 1e-6;
            });

            AddStep("apply middle judgement", () =>
            {
                int midIndex = gameplayState.Beatmap.HitObjects.Count / 2;
                jMid = applyJudgement(gameplayState, scoreProcessor, gameplayState.Beatmap.HitObjects[midIndex]);
            });

            AddAssert("SR matches middle hit object", () =>
            {
                int midIndex = gameplayState.Beatmap.HitObjects.Count / 2;
                double expected = expectedTimed[midIndex].Attributes.StarRating;
                return Math.Abs(argon.Current.Value - expected) < 1e-6
                    && Math.Abs(legacy.Current.Value - expected) < 1e-6;
            });

            AddStep("apply last judgement", () =>
            {
                int lastIndex = gameplayState.Beatmap.HitObjects.Count - 1;
                jLast = applyJudgement(gameplayState, scoreProcessor, gameplayState.Beatmap.HitObjects[lastIndex]);
            });

            AddAssert("SR matches last hit object", () =>
            {
                double expected = expectedTimed[^1].Attributes.StarRating;
                return Math.Abs(argon.Current.Value - expected) < 1e-6
                    && Math.Abs(legacy.Current.Value - expected) < 1e-6;
            });

            AddStep("finish rolling and verify 2-decimal formatting", () =>
            {
                argon.StopRolling();
                legacy.StopRolling();
            });

            AddAssert("formatted text shows 2 decimals", () =>
            {
                string expectedText = expectedTimed[^1].Attributes.StarRating.FloorToDecimalDigits(2).ToString(@"0.00", CultureInfo.InvariantCulture);
                return getDisplayedText(argon) == expectedText && getDisplayedText(legacy) == expectedText;
            });

            AddStep("revert last judgement", () => scoreProcessor.RevertResult(jLast));

            AddAssert("SR goes back to middle hit object", () =>
            {
                int midIndex = gameplayState.Beatmap.HitObjects.Count / 2;
                double expected = expectedTimed[midIndex].Attributes.StarRating;
                return Math.Abs(argon.Current.Value - expected) < 1e-6
                    && Math.Abs(legacy.Current.Value - expected) < 1e-6;
            });

            AddStep("revert middle judgement", () => scoreProcessor.RevertResult(jMid));

            AddAssert("SR goes back to first hit object", () =>
            {
                double expected = expectedTimed[0].Attributes.StarRating;
                return Math.Abs(argon.Current.Value - expected) < 1e-6
                    && Math.Abs(legacy.Current.Value - expected) < 1e-6;
            });

            AddStep("revert first judgement", () => scoreProcessor.RevertResult(j0));

            AddAssert("SR returns to 0 after reverting all judgements", () =>
                argon.Current.Value == 0 && legacy.Current.Value == 0 && argon.IsValid && legacy.IsValid);
        }

        [Test]
        public void TestUpdatesWithJudgementsBeforeCreation()
        {
            CountingOsuRuleset ruleset = null!;
            GameplayState gameplayState = null!;
            ScoreProcessor scoreProcessor = null!;
            ArgonLiveStarRating argon = null!;
            LegacyLiveStarRating legacy = null!;
            List<TimedDifficultyAttributes> expectedTimed = null!;

            AddStep("apply judgements before creating counters", () =>
            {
                ruleset = new CountingOsuRuleset();
                gameplayState = TestGameplayState.Create(ruleset);
                scoreProcessor = gameplayState.ScoreProcessor;
                expectedTimed = ruleset.CreateBaseDifficultyCalculator(new TestWorkingBeatmap(gameplayState.Beatmap)).CalculateTimed();

                applyJudgement(gameplayState, scoreProcessor, gameplayState.Beatmap.HitObjects[0]);
                applyJudgement(gameplayState, scoreProcessor, gameplayState.Beatmap.HitObjects[^1]);

                Child = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (Type, object)[]
                    {
                        (typeof(ScoreProcessor), scoreProcessor),
                        (typeof(GameplayState), gameplayState),
                    },
                    Children = new Drawable[]
                    {
                        argon = new ArgonLiveStarRating(),
                        legacy = new LegacyLiveStarRating(),
                    },
                };
            });

            AddUntilStep("counters pick up last judgement SR", () =>
            {
                double expected = expectedTimed[^1].Attributes.StarRating;
                return argon.IsValid
                    && legacy.IsValid
                    && Math.Abs(argon.Current.Value - expected) < 1e-6
                    && Math.Abs(legacy.Current.Value - expected) < 1e-6;
            });
        }

        [Test]
        public void TestSharedTimedCalculationRunsOnce()
        {
            CountingOsuRuleset ruleset = null!;
            GameplayState gameplayState = null!;
            ScoreProcessor scoreProcessor = null!;
            ArgonPerformancePointsCounter ppCounter = null!;
            ArgonLiveStarRating argonSr = null!;
            LegacyLiveStarRating legacySr = null!;

            AddStep("load PP counter and both LiveStarRating counters together", () =>
            {
                ruleset = new CountingOsuRuleset();
                gameplayState = TestGameplayState.Create(ruleset);
                scoreProcessor = gameplayState.ScoreProcessor;

                Child = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (Type, object)[]
                    {
                        (typeof(ScoreProcessor), scoreProcessor),
                        (typeof(GameplayState), gameplayState),
                    },
                    Children = new Drawable[]
                    {
                        ppCounter = new ArgonPerformancePointsCounter(),
                        argonSr = new ArgonLiveStarRating(),
                        legacySr = new LegacyLiveStarRating(),
                    },
                };
            });

            AddUntilStep("all counters valid", () => ppCounter.IsValid && argonSr.IsValid && legacySr.IsValid);

            AddStep("apply judgements", () =>
            {
                for (int i = 0; i < Math.Min(10, gameplayState.Beatmap.HitObjects.Count); i++)
                    applyJudgement(gameplayState, scoreProcessor, gameplayState.Beatmap.HitObjects[i]);
            });

            AddUntilStep("both PP and SR counters non-zero", () =>
                ppCounter.Current.Value > 0 && argonSr.Current.Value > 0 && legacySr.Current.Value > 0);

            AddAssert("CalculateTimed called exactly once", () =>
                ruleset.CreateDifficultyCalculatorCalls == 1 && ruleset.CalculateTimedCalls == 1);
        }

        [Test]
        public void TestDisposingOneConsumerDoesNotCancelSharedTask()
        {
            ManualResetEventSlim gate = null!;
            CountingOsuRuleset ruleset = null!;
            GameplayState gameplayState = null!;
            ScoreProcessor scoreProcessor = null!;
            ArgonPerformancePointsCounter ppCounter = null!;
            ArgonLiveStarRating srCounter = null!;
            DependencyProvidingContainer container = null!;

            AddStep("start gated shared calculation with PP and SR counters", () =>
            {
                gate = new ManualResetEventSlim(false);
                ruleset = new CountingOsuRuleset(gate);
                gameplayState = TestGameplayState.Create(ruleset);
                scoreProcessor = gameplayState.ScoreProcessor;

                Child = container = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (Type, object)[]
                    {
                        (typeof(ScoreProcessor), scoreProcessor),
                        (typeof(GameplayState), gameplayState),
                    },
                    Children = new Drawable[]
                    {
                        ppCounter = new ArgonPerformancePointsCounter(),
                        srCounter = new ArgonLiveStarRating(),
                    },
                };
            });

            AddUntilStep("both counters loaded", () => ppCounter.IsLoaded && srCounter.IsLoaded);

            AddStep("dispose PP counter before calculation finishes, then release gate", () =>
            {
                container.Remove(ppCounter, true);
                gate.Set();
            });

            AddUntilStep("LiveStarRating still finishes and becomes valid", () => srCounter.IsValid);

            AddStep("apply judgement and verify SR updates", () =>
            {
                applyJudgement(gameplayState, scoreProcessor, gameplayState.Beatmap.HitObjects[^1]);
            });

            AddAssert("SR is positive and CalculateTimed ran once", () =>
                srCounter.Current.Value > 0 && ruleset.CalculateTimedCalls == 1);

            AddStep("cleanup gate", () => gate.Dispose());
        }

        [Test]
        public void TestEmptyListFailedTaskAndNonFiniteValues()
        {
            ArgonLiveStarRating emptyCounter = null!;
            ArgonLiveStarRating failedCounter = null!;
            ArgonLiveStarRating nonFiniteCounter = null!;
            ScoreProcessor nonFiniteProcessor = null!;
            GameplayState nonFiniteState = null!;

            AddStep("setup empty, failing, and non-finite cases", () =>
            {
                // 1. Empty beatmap -> empty timed attributes list
                var emptyRuleset = new OsuRuleset();
                var emptyBeatmap = new Beatmap { BeatmapInfo = { Ruleset = emptyRuleset.RulesetInfo } };
                var emptyProcessor = emptyRuleset.CreateScoreProcessor();
                emptyProcessor.ApplyBeatmap(emptyBeatmap);
                var emptyState = new GameplayState(emptyBeatmap, emptyRuleset, scoreProcessor: emptyProcessor, healthProcessor: emptyRuleset.CreateHealthProcessor(0));

                // 2. Failing task -> calculator throws
                var failingRuleset = new FailingOsuRuleset();
                var failingState = TestGameplayState.Create(failingRuleset);

                // 3. Non-finite values -> NaN and +Infinity
                var nonFiniteRuleset = new NonFiniteOsuRuleset();
                nonFiniteState = TestGameplayState.Create(nonFiniteRuleset);
                nonFiniteProcessor = nonFiniteState.ScoreProcessor;

                Child = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        new DependencyProvidingContainer
                        {
                            CachedDependencies = new (Type, object)[]
                            {
                                (typeof(ScoreProcessor), emptyProcessor),
                                (typeof(GameplayState), emptyState),
                            },
                            Child = emptyCounter = new ArgonLiveStarRating(),
                        },
                        new DependencyProvidingContainer
                        {
                            CachedDependencies = new (Type, object)[]
                            {
                                (typeof(ScoreProcessor), failingState.ScoreProcessor),
                                (typeof(GameplayState), failingState),
                            },
                            Child = failedCounter = new ArgonLiveStarRating(),
                        },
                        new DependencyProvidingContainer
                        {
                            CachedDependencies = new (Type, object)[]
                            {
                                (typeof(ScoreProcessor), nonFiniteProcessor),
                                (typeof(GameplayState), nonFiniteState),
                            },
                            Child = nonFiniteCounter = new ArgonLiveStarRating(),
                        },
                    },
                };
            });

            AddUntilStep("non-finite counter loaded and valid", () => nonFiniteCounter.IsValid);
            AddUntilStep("empty and failed counters loaded", () => emptyCounter.IsLoaded && failedCounter.IsLoaded);

            AddStep("apply NaN and Infinity judgements", () =>
            {
                applyJudgement(nonFiniteState, nonFiniteProcessor, nonFiniteState.Beatmap.HitObjects[0]);
            });

            AddAssert("NaN SR clamps to 0", () => nonFiniteCounter.Current.Value == 0 && getDisplayedText(nonFiniteCounter) == "0.00");

            AddStep("apply +Infinity judgement", () =>
            {
                applyJudgement(nonFiniteState, nonFiniteProcessor, nonFiniteState.Beatmap.HitObjects[1]);
            });

            AddAssert("+Infinity SR clamps to 0", () => nonFiniteCounter.Current.Value == 0 && getDisplayedText(nonFiniteCounter) == "0.00");

            AddAssert("empty and failed counters remain invalid at 0.00", () =>
                !emptyCounter.IsValid && emptyCounter.Current.Value == 0 && getDisplayedText(emptyCounter) == "0.00"
                && !failedCounter.IsValid && failedCounter.Current.Value == 0 && getDisplayedText(failedCounter) == "0.00");
        }

        [Test]
        public void TestFindTimedDifficultyAttributesBinarySearch()
        {
            AddStep("verify binary search edge cases", () =>
            {
                Assert.That(GameplayState.FindTimedDifficultyAttributes(null, 100), Is.Null);
                Assert.That(GameplayState.FindTimedDifficultyAttributes(new List<TimedDifficultyAttributes>(), 100), Is.Null);

                var a0 = new DifficultyAttributes { StarRating = 1.0 };
                var a1 = new DifficultyAttributes { StarRating = 2.0 };
                var a1Dup = new DifficultyAttributes { StarRating = 2.5 };
                var a2 = new DifficultyAttributes { StarRating = 3.0 };

                var list = new List<TimedDifficultyAttributes>
                {
                    new TimedDifficultyAttributes(100, a0),
                    new TimedDifficultyAttributes(200, a1),
                    new TimedDifficultyAttributes(200, a1Dup),
                    new TimedDifficultyAttributes(300, a2),
                };

                Assert.That(GameplayState.FindTimedDifficultyAttributes(list, 50), Is.SameAs(a0));
                Assert.That(GameplayState.FindTimedDifficultyAttributes(list, 100), Is.SameAs(a0));
                Assert.That(GameplayState.FindTimedDifficultyAttributes(list, 150), Is.SameAs(a0));
                Assert.That(GameplayState.FindTimedDifficultyAttributes(list, 200), Is.SameAs(a1Dup));
                Assert.That(GameplayState.FindTimedDifficultyAttributes(list, 250), Is.SameAs(a1Dup));
                Assert.That(GameplayState.FindTimedDifficultyAttributes(list, 300), Is.SameAs(a2));
                Assert.That(GameplayState.FindTimedDifficultyAttributes(list, 999), Is.SameAs(a2));
            });
        }

        private static JudgementResult applyJudgement(GameplayState gameplayState, ScoreProcessor scoreProcessor, HitObject hitObject)
        {
            var result = new OsuJudgementResult(hitObject, new OsuJudgement())
            {
                Type = HitResult.Great,
            };

            scoreProcessor.ApplyResult(result);
            gameplayState.ApplyResult(result);
            return result;
        }

        private static string getDisplayedText(LiveStarRating counter)
        {
            if (counter.DrawableCount is ArgonCounterTextComponent argon)
                return argon.Text.ToString();

            if (counter.DrawableCount is LegacySpriteText legacy)
                return legacy.Text.ToString();

            throw new InvalidOperationException($"Unexpected counter text type: {counter.DrawableCount?.GetType()}");
        }

        private sealed class CountingOsuRuleset : OsuRuleset
        {
            private readonly ManualResetEventSlim? gate;

            public int CreateDifficultyCalculatorCalls => createCalls;
            public int CalculateTimedCalls => calcCalls;

            private int createCalls;
            private int calcCalls;

            public CountingOsuRuleset()
                : this(null)
            {
            }

            public CountingOsuRuleset(ManualResetEventSlim? gate)
            {
                this.gate = gate;
            }

            public DifficultyCalculator CreateBaseDifficultyCalculator(IWorkingBeatmap beatmap)
                => base.CreateDifficultyCalculator(beatmap);

            public override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap)
            {
                Interlocked.Increment(ref createCalls);
                return new CountingDifficultyCalculator(RulesetInfo, beatmap, this, gate);
            }

            private sealed class CountingDifficultyCalculator : OsuDifficultyCalculator
            {
                private readonly CountingOsuRuleset owner;
                private readonly ManualResetEventSlim? gate;

                public CountingDifficultyCalculator(IRulesetInfo ruleset, IWorkingBeatmap beatmap, CountingOsuRuleset owner, ManualResetEventSlim? gate)
                    : base(ruleset, beatmap)
                {
                    this.owner = owner;
                    this.gate = gate;
                }

                protected override Skill[] CreateSkills(IBeatmap beatmap, Mod[] mods)
                {
                    gate?.Wait(TimeSpan.FromSeconds(5));
                    Interlocked.Increment(ref owner.calcCalls);
                    return base.CreateSkills(beatmap, mods);
                }
            }
        }

        private sealed class FailingOsuRuleset : OsuRuleset
        {
            public override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap)
                => new FailingDifficultyCalculator(RulesetInfo, beatmap);

            private sealed class FailingDifficultyCalculator : OsuDifficultyCalculator
            {
                public FailingDifficultyCalculator(IRulesetInfo ruleset, IWorkingBeatmap beatmap)
                    : base(ruleset, beatmap)
                {
                }

                protected override Skill[] CreateSkills(IBeatmap beatmap, Mod[] mods)
                    => throw new InvalidOperationException("Simulated difficulty calculation failure");
            }
        }

        private sealed class NonFiniteOsuRuleset : OsuRuleset
        {
            public override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap)
                => new NonFiniteDifficultyCalculator(RulesetInfo, beatmap);

            private sealed class NonFiniteDifficultyCalculator : OsuDifficultyCalculator
            {
                private int index;

                public NonFiniteDifficultyCalculator(IRulesetInfo ruleset, IWorkingBeatmap beatmap)
                    : base(ruleset, beatmap)
                {
                }

                protected override DifficultyAttributes CreateDifficultyAttributes(IBeatmap beatmap, Mod[] mods, Skill[] skills)
                {
                    var attrs = base.CreateDifficultyAttributes(beatmap, mods, skills);
                    attrs.StarRating = (index++ % 2 == 0) ? double.NaN : double.PositiveInfinity;
                    return attrs;
                }
            }
        }
    }
}
