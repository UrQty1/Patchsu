// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.IO;
using osu.Game.Online.API;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Catch;
using osu.Game.Rulesets.Catch.Mods;
using osu.Game.Rulesets.Catch.Objects;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Mods;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Taiko;
using osu.Game.Rulesets.Taiko.Mods;
using osu.Game.Scoring;
using osu.Game.Tests.Beatmaps;
using osuTK;

namespace osu.Game.Tests.Beatmaps
{
    [TestFixture]
    public class ExtendedDifficultyTest
    {
        [Test]
        public void TestCompileConstantDefined()
        {
#if PATCHSU_EXTENDED_DIFFICULTY
            Assert.Pass();
#else
            Assert.Fail("PATCHSU_EXTENDED_DIFFICULTY should be defined by patch 0013.");
#endif
        }

        [Test]
        public void TestNormalBeatmapEncodingOmitsPatchsuSection()
        {
            var beatmap = createSampleOsuBeatmap(new BeatmapDifficulty
            {
                DrainRate = 6,
                CircleSize = 4,
                OverallDifficulty = 8,
                ApproachRate = 9,
            });

            string encoded = encodeBeatmap(beatmap);

            Assert.That(encoded, Does.Not.Contain("[PatchsuDifficulty]"));
            Assert.That(encoded, Does.Contain("CircleSize: 4"));
            Assert.That(encoded, Does.Contain("ApproachRate: 9"));
        }

        [Test]
        public void TestExtendedBeatmapRoundTrip()
        {
            var beatmap = createSampleOsuBeatmap(new BeatmapDifficulty
            {
                DrainRate = 63.3f,
                CircleSize = 12.0f,
                OverallDifficulty = 13.1f,
                ApproachRate = 12.9f,
            });

            string encoded = encodeBeatmap(beatmap);

            // Standard [Difficulty] stays clamped to 0-10 for vanilla osu!lazer compatibility.
            Assert.That(encoded, Does.Contain("[Difficulty]\nHPDrainRate: 10\nCircleSize: 10\nOverallDifficulty: 10\nApproachRate: 10").Or
                .Contain("[Difficulty]\r\nHPDrainRate: 10\r\nCircleSize: 10\r\nOverallDifficulty: 10\r\nApproachRate: 10"));
            Assert.That(encoded, Does.Contain("[PatchsuDifficulty]"));

            var decoded = decodeBeatmap(encoded);

            Assert.That(decoded.Difficulty.DrainRate, Is.EqualTo(63.3f).Within(0.001f));
            Assert.That(decoded.Difficulty.CircleSize, Is.EqualTo(12.0f).Within(0.001f));
            Assert.That(decoded.Difficulty.OverallDifficulty, Is.EqualTo(13.1f).Within(0.001f));
            Assert.That(decoded.Difficulty.ApproachRate, Is.EqualTo(12.9f).Within(0.001f));
        }

        [Test]
        public void TestLegacyDifficultyWithoutPatchsuSectionStillClampsTo10()
        {
            const string osuContent = """
                                      osu file format v14

                                      [General]
                                      Mode: 0

                                      [Difficulty]
                                      HPDrainRate: 25
                                      CircleSize: 15
                                      OverallDifficulty: 18
                                      ApproachRate: 15
                                      SliderMultiplier: 1.4
                                      SliderTickRate: 1

                                      [HitObjects]
                                      256,192,1000,1,0,0:0:0:0:
                                      """;

            var decoded = decodeBeatmap(osuContent);

            Assert.That(decoded.Difficulty.DrainRate, Is.EqualTo(10f));
            Assert.That(decoded.Difficulty.CircleSize, Is.EqualTo(10f));
            Assert.That(decoded.Difficulty.OverallDifficulty, Is.EqualTo(10f));
            Assert.That(decoded.Difficulty.ApproachRate, Is.EqualTo(10f));
        }

        [Test]
        public void TestPatchsuDifficultyClampsBeatmapOdTo13Point1()
        {
            var hitWindows = new OsuHitWindows();
            hitWindows.SetDifficulty(13.1);
            Assert.That(hitWindows.WindowFor(HitResult.Great), Is.EqualTo(0.5));
            hitWindows.SetDifficulty(13.2);
            Assert.That(hitWindows.WindowFor(HitResult.Great), Is.LessThanOrEqualTo(0));

            const string osuContent = """
                                      osu file format v128

                                      [General]
                                      Mode: 0

                                      [Difficulty]
                                      HPDrainRate: 10
                                      CircleSize: 10
                                      OverallDifficulty: 10
                                      ApproachRate: 10
                                      SliderMultiplier: 1.4
                                      SliderTickRate: 1

                                      [PatchsuDifficulty]
                                      HPDrainRate: 100
                                      CircleSize: 50
                                      OverallDifficulty: 19.9
                                      ApproachRate: 50

                                      [HitObjects]
                                      256,192,1000,1,0,0:0:0:0:
                                      """;

            var decoded = decodeBeatmap(osuContent);

            Assert.That(decoded.Difficulty.DrainRate, Is.EqualTo(PatchsuDifficultyLimits.MAX_DRAIN_RATE));
            Assert.That(decoded.Difficulty.CircleSize, Is.EqualTo(PatchsuDifficultyLimits.MAX_CIRCLE_SIZE));
            Assert.That(decoded.Difficulty.OverallDifficulty, Is.EqualTo(PatchsuDifficultyLimits.MAX_OSU_OVERALL_DIFFICULTY));
            Assert.That(decoded.Difficulty.ApproachRate, Is.EqualTo(PatchsuDifficultyLimits.MAX_APPROACH_RATE));
        }

        [Test]
        public void TestDifficultyAdjustExtremeLimitsAndSerialization()
        {
            var osuDa = new OsuModDifficultyAdjust
            {
                ExtremeLimits = { Value = true },
                CircleSize = { Value = 99f },
                ApproachRate = { Value = 99f },
                OverallDifficulty = { Value = 99f },
                DrainRate = { Value = 99f },
            };

            Assert.That(osuDa.CircleSize.Value, Is.EqualTo(12.0f));
            Assert.That(osuDa.ApproachRate.Value, Is.EqualTo(12.9f));
            Assert.That(osuDa.OverallDifficulty.Value, Is.EqualTo(19.9f));
            Assert.That(osuDa.DrainRate.Value, Is.EqualTo(63.3f));

            // Round-trip via APIMod JSON serialization (both alone and alongside ExtendedLimits).
            var apiMod = new APIMod(osuDa);
            var deserialized = JsonConvert.DeserializeObject<APIMod>(JsonConvert.SerializeObject(apiMod));
            var converted = (OsuModDifficultyAdjust)deserialized!.ToMod(new OsuRuleset());

            Assert.That(converted.ExtremeLimits.Value, Is.True);
            Assert.That(converted.CircleSize.Value, Is.EqualTo(12.0f));
            Assert.That(converted.ApproachRate.Value, Is.EqualTo(12.9f));
            Assert.That(converted.OverallDifficulty.Value, Is.EqualTo(19.9f));
            Assert.That(converted.DrainRate.Value, Is.EqualTo(63.3f));

            // Turning ExtremeLimits off falls back to ExtendedLimits (11) when enabled, then 10 when both off.
            osuDa.ExtendedLimits.Value = true;
            osuDa.ExtremeLimits.Value = false;

            Assert.That(osuDa.CircleSize.CurrentNumber.MaxValue, Is.EqualTo(11f));
            Assert.That(osuDa.OverallDifficulty.CurrentNumber.MaxValue, Is.EqualTo(11f));

            osuDa.ExtendedLimits.Value = false;

            Assert.That(osuDa.CircleSize.CurrentNumber.MaxValue, Is.EqualTo(10f));
            Assert.That(osuDa.OverallDifficulty.CurrentNumber.MaxValue, Is.EqualTo(10f));

            // Other rulesets' extreme DA OD caps.
            var taikoDa = new TaikoModDifficultyAdjust { ExtremeLimits = { Value = true }, OverallDifficulty = { Value = 99f } };
            Assert.That(taikoDa.OverallDifficulty.Value, Is.EqualTo(18.1f));

            var catchDa = new CatchModDifficultyAdjust { ExtremeLimits = { Value = true }, CircleSize = { Value = 99f }, ApproachRate = { Value = 99f } };
            Assert.That(catchDa.CircleSize.Value, Is.EqualTo(12.0f));
            Assert.That(catchDa.ApproachRate.Value, Is.EqualTo(12.9f));

            var maniaDa = new ManiaModDifficultyAdjust { ExtremeLimits = { Value = true }, OverallDifficulty = { Value = 99f } };
            Assert.That(maniaDa.OverallDifficulty.Value, Is.EqualTo(50.3f));

            // Negative extreme DA floors.
            var osuNeg = new OsuModDifficultyAdjust
            {
                ExtremeLimits = { Value = true },
                CircleSize = { Value = -99f },
                ApproachRate = { Value = -99f },
                OverallDifficulty = { Value = -99f },
                DrainRate = { Value = -99f },
            };
            Assert.That(osuNeg.CircleSize.Value, Is.EqualTo(-10f));
            Assert.That(osuNeg.ApproachRate.Value, Is.EqualTo(-20f));
            Assert.That(osuNeg.OverallDifficulty.Value, Is.EqualTo(-20f));
            Assert.That(osuNeg.DrainRate.Value, Is.EqualTo(-1.6f));
        }

        [Test]
        public void TestNegativeBeatmapRoundTripAndEditorOdFloor()
        {
            var beatmap = createSampleOsuBeatmap(new BeatmapDifficulty
            {
                DrainRate = -1.6f,
                CircleSize = -10f,
                OverallDifficulty = -20f, // clamped to -7.4 in [PatchsuDifficulty]
                ApproachRate = -20f,
            });

            string encoded = encodeBeatmap(beatmap);

            // Standard [Difficulty] stays clamped to 0 for vanilla compatibility.
            Assert.That(encoded, Does.Contain("HPDrainRate: 0"));
            Assert.That(encoded, Does.Contain("CircleSize: 0"));
            Assert.That(encoded, Does.Contain("[PatchsuDifficulty]"));

            var decoded = decodeBeatmap(encoded);

            Assert.That(decoded.Difficulty.DrainRate, Is.EqualTo(-1.6f).Within(0.001f));
            Assert.That(decoded.Difficulty.CircleSize, Is.EqualTo(-10f).Within(0.001f));
            Assert.That(decoded.Difficulty.OverallDifficulty, Is.EqualTo(-7.4f).Within(0.001f));
            Assert.That(decoded.Difficulty.ApproachRate, Is.EqualTo(-20f).Within(0.001f));
        }

        [Test]
        public void TestHardRockPreservesExtendedWithoutBreakingVanilla()
        {
            var hr = new OsuModHardRock();

            // Normal beatmap stays identical to vanilla osu!.
            var normal = new BeatmapDifficulty { CircleSize = 4, ApproachRate = 8, OverallDifficulty = 7, DrainRate = 6 };
            hr.ApplyToDifficulty(normal);

            Assert.That(normal.CircleSize, Is.EqualTo(5.2f).Within(0.001f));
            Assert.That(normal.ApproachRate, Is.EqualTo(10f));
            Assert.That(normal.OverallDifficulty, Is.EqualTo(9.8f).Within(0.001f));
            Assert.That(normal.DrainRate, Is.EqualTo(8.4f).Within(0.001f));

            // Extended beatmap is preserved instead of dropped to 10 or multiplied past linear ceilings.
            var extended = new BeatmapDifficulty { CircleSize = 12.0f, ApproachRate = 12.9f, OverallDifficulty = 13.1f, DrainRate = 63.3f };
            hr.ApplyToDifficulty(extended);

            Assert.That(extended.CircleSize, Is.EqualTo(12.0f));
            Assert.That(extended.ApproachRate, Is.EqualTo(12.9f));
            Assert.That(extended.OverallDifficulty, Is.EqualTo(13.1f));
            Assert.That(extended.DrainRate, Is.EqualTo(63.3f));

            // Out-of-bounds values are clamped down to safe mod limits.
            var overLimit = new BeatmapDifficulty { CircleSize = 50f, ApproachRate = 50f, OverallDifficulty = 50f, DrainRate = 100f };
            hr.ApplyToDifficulty(overLimit);

            Assert.That(overLimit.CircleSize, Is.EqualTo(12.0f));
            Assert.That(overLimit.ApproachRate, Is.EqualTo(12.9f));
            Assert.That(overLimit.OverallDifficulty, Is.EqualTo(13.1f));
            Assert.That(overLimit.DrainRate, Is.EqualTo(63.3f));

            // Negative AR is not made slower by HR.
            var negativeAr = new BeatmapDifficulty { ApproachRate = -5f };
            hr.ApplyToDifficulty(negativeAr);
            Assert.That(negativeAr.ApproachRate, Is.EqualTo(-5f));
        }

        [Test]
        public void TestHitObjectsAndCalculatorsStayFiniteAtExtremeLimits()
        {
            // OsuHitObject and CatchHitObject never produce <= 0 scale or preempt even on bogus inputs.
            var circle = new HitCircle();
            circle.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty { CircleSize = 50f, ApproachRate = 50f });
            Assert.That(circle.Scale, Is.GreaterThan(0f));
            Assert.That(circle.Radius, Is.GreaterThan(0));
            Assert.That(circle.TimePreempt, Is.GreaterThan(0));

            var fruit = new Fruit();
            fruit.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty { CircleSize = 50f, ApproachRate = 50f });
            Assert.That(fruit.Scale, Is.GreaterThan(0f));
            Assert.That(fruit.TimePreempt, Is.GreaterThan(0));

            // osu!std SR + PP at Extreme DA (CS 12.0, AR 12.9, OD 19.9, HP 63.3) + Blinds + DT.
            var osuBeatmap = createSampleOsuBeatmap(new BeatmapDifficulty());
            var osuWorking = new TestWorkingBeatmap(osuBeatmap);
            var osuRuleset = new OsuRuleset();
            var osuMods = new Mod[]
            {
                new OsuModDifficultyAdjust
                {
                    ExtremeLimits = { Value = true },
                    CircleSize = { Value = 12.0f },
                    ApproachRate = { Value = 12.9f },
                    OverallDifficulty = { Value = 19.9f },
                    DrainRate = { Value = 63.3f },
                },
                new OsuModDoubleTime(),
                new OsuModBlinds(),
            };

            var osuDiff = osuRuleset.CreateDifficultyCalculator(osuWorking).Calculate(osuMods);
            Assert.That(double.IsFinite(osuDiff.StarRating) && osuDiff.StarRating >= 0, Is.True);

            var osuScore = new ScoreInfo(osuBeatmap.BeatmapInfo, osuRuleset.RulesetInfo)
            {
                Mods = osuMods,
                Accuracy = 0.5,
                MaxCombo = osuDiff.MaxCombo,
                Statistics = new Dictionary<HitResult, int>
                {
                    { HitResult.Great, 0 },
                    { HitResult.Ok, 0 },
                    { HitResult.Meh, osuBeatmap.HitObjects.Count },
                    { HitResult.Miss, 0 },
                }
            };
            var osuPerf = osuRuleset.CreatePerformanceCalculator()!.Calculate(osuScore, osuDiff);
            Assert.That(double.IsFinite(osuPerf.Total) && osuPerf.Total >= 0, Is.True);

            // Also verify Taiko, Catch, and Mania SR + PP stay finite at their extreme DA ceilings.
            assertRulesetFinite(new TaikoRuleset(), new Mod[]
            {
                new TaikoModDifficultyAdjust { ExtremeLimits = { Value = true }, OverallDifficulty = { Value = 18.1f }, DrainRate = { Value = 63.3f } }
            });
            assertRulesetFinite(new CatchRuleset(), new Mod[]
            {
                new CatchModDifficultyAdjust { ExtremeLimits = { Value = true }, CircleSize = { Value = 12.0f }, ApproachRate = { Value = 12.9f }, DrainRate = { Value = 63.3f } }
            });
            assertRulesetFinite(new ManiaRuleset(), new Mod[]
            {
                new ManiaModDifficultyAdjust { ExtremeLimits = { Value = true }, OverallDifficulty = { Value = 50.3f }, DrainRate = { Value = 63.3f } }
            });
        }

        [Test]
        public void TestAttributeTooltipsNeverShowNegativeHitWindows()
        {
            var beatmap = createSampleOsuBeatmap(new BeatmapDifficulty());
            var ruleset = new OsuRuleset();
            var mods = new Mod[]
            {
                new OsuModDifficultyAdjust
                {
                    ExtremeLimits = { Value = true },
                    OverallDifficulty = { Value = 19.9f },
                }
            };

            var odAttribute = ruleset.GetBeatmapAttributesForDisplay(beatmap.BeatmapInfo, mods).Single(a => a.Acronym == "OD");
            string[] values = odAttribute.AdditionalMetrics.Select(m => m.Value.ToString()).ToArray();

            Assert.That(values, Has.None.Contains("±-"));
            Assert.That(values, Does.Contain("Impossible"));
        }

        private static void assertRulesetFinite(Ruleset ruleset, Mod[] mods)
        {
            var beatmap = createSampleOsuBeatmap(new BeatmapDifficulty());
            var working = new TestWorkingBeatmap(beatmap);
            var diff = ruleset.CreateDifficultyCalculator(working).Calculate(mods);

            Assert.That(double.IsFinite(diff.StarRating) && diff.StarRating >= 0, Is.True, $"StarRating invalid for {ruleset.ShortName}: {diff.StarRating}");

            var score = new ScoreInfo(beatmap.BeatmapInfo, ruleset.RulesetInfo)
            {
                Mods = mods,
                Accuracy = 0.9,
                MaxCombo = diff.MaxCombo,
                Statistics = new Dictionary<HitResult, int>
                {
                    { HitResult.Great, beatmap.HitObjects.Count },
                }
            };
            var perf = ruleset.CreatePerformanceCalculator()!.Calculate(score, diff);
            Assert.That(double.IsFinite(perf.Total) && perf.Total >= 0, Is.True, $"PP invalid for {ruleset.ShortName}: {perf.Total}");
        }

        [Test]
        public void TestPastLazerLimitsByRuleset()
        {
            // lazer's own Difficulty Adjust "Extended Limits" are the edge.
            Assert.That(past(new BeatmapDifficulty { CircleSize = 11, ApproachRate = -10, OverallDifficulty = 11, DrainRate = 11 }, 0), Is.False);
            Assert.That(past(new BeatmapDifficulty { CircleSize = 5, ApproachRate = 11.1f, OverallDifficulty = 5, DrainRate = 5 }, 0), Is.True);
            Assert.That(past(new BeatmapDifficulty { CircleSize = -0.5f, ApproachRate = 5, OverallDifficulty = 5, DrainRate = 5 }, 0), Is.True);
            Assert.That(past(new BeatmapDifficulty { CircleSize = 5, ApproachRate = 5, OverallDifficulty = 5, DrainRate = 12 }, 0), Is.True);

            // catch AR stops at 0, taiko ignores CS / AR, mania's CS is its key count and its OD goes to +-15.
            Assert.That(past(new BeatmapDifficulty { CircleSize = 5, ApproachRate = -1, OverallDifficulty = 5, DrainRate = 5 }, 2), Is.True);
            Assert.That(past(new BeatmapDifficulty { CircleSize = 12, ApproachRate = 12, OverallDifficulty = 5, DrainRate = 5 }, 1), Is.False);
            Assert.That(past(new BeatmapDifficulty { CircleSize = 18, ApproachRate = 5, OverallDifficulty = -15, DrainRate = 5 }, 3), Is.False);
            Assert.That(past(new BeatmapDifficulty { CircleSize = 7, ApproachRate = 5, OverallDifficulty = 15.5f, DrainRate = 5 }, 3), Is.True);

            static bool past(BeatmapDifficulty difficulty, int rulesetOnlineId) => PatchsuDifficultyLimits.IsPastLazerLimits(difficulty, rulesetOnlineId);
        }

        [Test]
        public void TestPastLazerLimitsFollowsMapAndMods()
        {
            var normal = new TestWorkingBeatmap(createSampleOsuBeatmap(new BeatmapDifficulty { DrainRate = 6, CircleSize = 4, OverallDifficulty = 8, ApproachRate = 10 }));
            var extended = new TestWorkingBeatmap(createSampleOsuBeatmap(new BeatmapDifficulty { DrainRate = 6, CircleSize = 4, OverallDifficulty = 8, ApproachRate = 12 }));

            Assert.That(past(normal), Is.False);
            Assert.That(past(normal, new OsuModDoubleTime()), Is.False, "speed doesn't count");
            Assert.That(past(normal, new OsuModDifficultyAdjust { ExtendedLimits = { Value = true }, ApproachRate = { Value = 11 } }), Is.False, "lazer's extended limits");
            Assert.That(past(normal, new OsuModDifficultyAdjust { ExtremeLimits = { Value = true }, ApproachRate = { Value = 12 } }), Is.True, "Patchsu's extreme limits");
            Assert.That(past(extended), Is.True, "extended map");
            Assert.That(past(extended, new OsuModDifficultyAdjust { ApproachRate = { Value = 9 } }), Is.False, "Difficulty Adjust brings it back");

            static bool past(TestWorkingBeatmap working, params Mod[] mods)
                => PatchsuDifficultyLimits.IsPastLazerLimits(working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, mods), 0);
        }

        [Test]
        public void TestStarDifficultyCarriesPastLimits()
        {
            var starDifficulty = new StarDifficulty(5, 100) { PastLimits = true };
            Assert.That(starDifficulty.PastLimits, Is.True);
            Assert.That(starDifficulty, Is.Not.EqualTo(new StarDifficulty(5, 100)));
        }

        private static Beatmap createSampleOsuBeatmap(BeatmapDifficulty difficulty)
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    Ruleset = new OsuRuleset().RulesetInfo,
                },
                Difficulty = difficulty,
                HitObjects = new List<HitObject>(),
            };

            for (int i = 0; i < 12; i++)
            {
                beatmap.HitObjects.Add(new HitCircle
                {
                    StartTime = 1000 + i * 200,
                    Position = new Vector2(100 + (i % 4) * 90, 120 + (i / 4) * 80),
                });
            }

            return beatmap;
        }

        private static string encodeBeatmap(IBeatmap beatmap)
        {
            using var writer = new StringWriter();
            new LegacyBeatmapEncoder(beatmap, null, null).Encode(writer);
            return writer.ToString();
        }

        private static Beatmap decodeBeatmap(string content)
        {
            using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content));
            using var reader = new LineBufferedReader(stream);
            return new LegacyBeatmapDecoder().Decode(reader);
        }
    }
}
