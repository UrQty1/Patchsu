// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

// Patchsu patch 502 test (not part of the patch). Copy into osu.Game.Rulesets.Osu.Tests/Mods/ and run with
// dotnet test osu.Game.Rulesets.Osu.Tests --filter "FullyQualifiedName~TestSceneOsuModMafham"

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Framework.Testing;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Timing;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Screens;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Difficulty;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Skinning.Default;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Skinning;
using osu.Game.Tests.Beatmaps;
using osu.Game.Tests.Visual;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    public partial class TestSceneOsuModMafham : OsuModTestScene
    {
        /// <summary>
        /// AR9: objects normally come alive 600 ms before they're hit.
        /// </summary>
        private const double normal_preempt = 600;

        private const double first_object_time = 1000;

        private OsuModMafham.MafhamLayer layer => Player.DrawableRuleset.ChildrenOfType<OsuModMafham.MafhamLayer>().Single();

        /// <summary>
        /// The playfield's (frame-stable) time, which can lag behind the gameplay clock right after a seek.
        /// </summary>
        private double time => Player.DrawableRuleset.Playfield.Time.Current;

        private bool caughtUp => !Player.DrawableRuleset.FrameStableClock.IsCatchingUp.Value;

        private IEnumerable<OsuHitObject> objects => Player.DrawableRuleset.Objects.Cast<OsuHitObject>();

        [SetUp]
        public void SetUp() => OsuModMafham.ClearPictureCache();

        [Test]
        public void TestModSelectDetails()
        {
            var mafham = new OsuModMafham();

            AddAssert("fun mod", () => mafham.Type, () => Is.EqualTo(ModType.Fun));
            AddAssert("description", () => mafham.Description.ToString(), () => Is.EqualTo("Maybe infinity IS finite after all?"));
            AddAssert("listed with the fun mods", () => new OsuRuleset().GetModsFor(ModType.Fun).Any(m => m is OsuModMafham));
            AddAssert("not with the difficulty reduction mods", () => !new OsuRuleset().GetModsFor(ModType.DifficultyReduction).Any(m => m is OsuModMafham));
        }

        [Test]
        public void TestApproachRateShownAsNegativeInfinity()
        {
            var beatmapInfo = new BeatmapInfo { Difficulty = { ApproachRate = 8, OverallDifficulty = 7 } };
            var ruleset = new OsuRuleset();

            AddAssert("display approach rate is negative infinity", () => ruleset.GetAdjustedDisplayDifficulty(beatmapInfo, new Mod[] { new OsuModMafham() }).ApproachRate,
                () => Is.EqualTo(float.NegativeInfinity));
            AddAssert("also with double time", () => ruleset.GetAdjustedDisplayDifficulty(beatmapInfo, new Mod[] { new OsuModMafham(), new OsuModDoubleTime() }).ApproachRate,
                () => Is.EqualTo(float.NegativeInfinity));
            AddAssert("other values unchanged", () => ruleset.GetAdjustedDisplayDifficulty(beatmapInfo, new Mod[] { new OsuModMafham() }).OverallDifficulty, () => Is.EqualTo(7));
            AddAssert("shown as a reduction, approach time infinite", () =>
            {
                var ar = ruleset.GetBeatmapAttributesForDisplay(beatmapInfo, new Mod[] { new OsuModMafham() }).Single(a => a.Acronym == "AR");
                return ar.AdjustedValue < ar.OriginalValue && ar.AdditionalMetrics.Single().Value.ToString() == "∞ ms";
            });
            AddAssert("gameplay difficulty unchanged", () =>
            {
                var difficulty = new BeatmapDifficulty(beatmapInfo.Difficulty);
                foreach (var m in new Mod[] { new OsuModMafham() }.OfType<IApplicableToDifficulty>())
                    m.ApplyToDifficulty(difficulty);
                return difficulty.ApproachRate == 8;
            });
        }

        [Test]
        public void TestBrightnessShownAsExponent()
        {
            var beatmapInfo = new BeatmapInfo { Difficulty = { ApproachRate = 8 } };
            var ruleset = new OsuRuleset();

            float? exponent(float? brightness)
            {
                var mods = new List<Mod>();

                if (brightness != null)
                {
                    var mafham = new OsuModMafham();
                    mafham.FarObjectBrightness.Value = brightness.Value;
                    mods.Add(mafham);
                }

                return ruleset.GetBeatmapAttributesForDisplay(beatmapInfo, mods).Single(a => a.Acronym == "AR").ValueExponent;
            }

            AddAssert("none without Mafham", () => exponent(null), () => Is.Null);
            AddAssert("none at 100%", () => exponent(1), () => Is.Null);
            AddAssert("0.5 at 50%", () => exponent(0.5f), () => Is.EqualTo(0.5f));
            AddAssert("0.3 at 30%", () => exponent(0.3f), () => Is.EqualTo(0.3f).Within(0.001f));
            AddAssert("0.1 at 10% (the minimum)", () => exponent(0.1f), () => Is.EqualTo(0.1f).Within(0.001f));
            AddAssert("minimum is 10%", () => new OsuModMafham().FarObjectBrightness.MinValue, () => Is.EqualTo(0.1f));
            AddAssert("5% clamps to 10%", () =>
            {
                var mafham = new OsuModMafham();
                mafham.FarObjectBrightness.Value = 0.05f;
                return mafham.FarObjectBrightness.Value;
            }, () => Is.EqualTo(0.1f).Within(0.001f));
            AddAssert("only on AR", () =>
            {
                var mafham = new OsuModMafham();
                mafham.FarObjectBrightness.Value = 0.5f;
                return ruleset.GetBeatmapAttributesForDisplay(beatmapInfo, new Mod[] { mafham }).Count(a => a.ValueExponent != null) == 1;
            });
        }

        [Test]
        public void TestFarObjectBrightness()
        {
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham { FarObjectBrightness = { Value = 0.5f } },
                CreateBeatmap = () => createLongBeatmap(20_000),
                PassCondition = () => true,
            });

            AddAssert("pictures darker", () => layer.PictureColour.AverageColour.SRGB.R, () => Is.EqualTo(0.5f).Within(0.01f));
            AddUntilStep("wait for live circles", () => liveObjects.OfType<DrawableHitCircle>().Count(c => time > c.LifetimeStart + OsuModMafham.BRIGHTEN_DURATION) >= 2);
            AddAssert("live circles brightened", () => liveObjects.OfType<DrawableHitCircle>()
                                                                     .Where(c => !c.Judged && time > c.LifetimeStart + OsuModMafham.BRIGHTEN_DURATION)
                                                                     .All(c => c.Colour.AverageColour.SRGB.R == 1));
            AddAssert("a circle that just came alive starts as dark as the pictures", () =>
            {
                var circle = liveObjects.OfType<DrawableHitCircle>().First(c => !c.Judged);
                var colour = circle.Transforms.FirstOrDefault(t => t.TargetMember == nameof(Colour));
                return colour != null && Math.Abs(colour.StartTime - circle.LifetimeStart) < 1;
            });
        }

        [Test]
        public void TestPictureOpacity()
        {
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                CreateBeatmap = () => createLongBeatmap(20_000),
                PassCondition = () => true,
            });

            AddAssert("fully visible", () => layer.PictureOpacity, () => Is.EqualTo(1));
            AddStep("switch off (replay toggle)", () => layer.SetPictureOpacity(OsuModMafham.REPLAY_OFF_OPACITY));
            AddAssert("pictures faint", () => layer.PictureOpacity, () => Is.EqualTo(OsuModMafham.REPLAY_OFF_OPACITY));
            AddStep("switch on", () => layer.SetPictureOpacity(1));
            AddAssert("fully visible again", () => layer.PictureOpacity, () => Is.EqualTo(1));
        }

        [Test]
        public void TestSwitchedOffInReplay()
        {
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                CreateBeatmap = () => createLongBeatmap(20_000),
                PassCondition = () => true,
            });

            OsuModMafham mafham() => Player.GameplayState.Mods.OfType<OsuModMafham>().Single();

            AddUntilStep("wait for live circles", () => liveObjects.OfType<DrawableHitCircle>().Count() >= 2);
            AddStep("switch off", () => mafham().SetEffectsEnabled(false));
            AddAssert("pictures faint", () => layer.PictureOpacity, () => Is.EqualTo(OsuModMafham.REPLAY_OFF_OPACITY));
            float fadingAlpha = 1;
            AddUntilStep("wait for a circle coming alive", () =>
            {
                var circle = liveObjects.OfType<DrawableHitCircle>().FirstOrDefault(c => time > c.LifetimeStart && time < c.LifetimeStart + OsuModMafham.BRIGHTEN_DURATION / 2);

                if (circle == null)
                    return false;

                fadingAlpha = circle.Colour.AverageColour.Alpha;
                return true;
            });
            AddAssert("it fades in from the pictures' opacity", () => fadingAlpha, () => Is.LessThan(1));
            AddUntilStep("live circles fully visible after the fade", () => liveObjects.OfType<DrawableHitCircle>()
                                                                                  .Where(c => !c.Judged && time > c.LifetimeStart + OsuModMafham.BRIGHTEN_DURATION)
                                                                                  .All(c => c.Colour.AverageColour.Alpha == 1));
            AddStep("switch on", () => mafham().SetEffectsEnabled(true));
            AddAssert("pictures visible", () => layer.PictureOpacity, () => Is.EqualTo(1));
        }

        [Test]
        public void TestRetryUsesKeptPictures()
        {
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                CreateBeatmap = () => createLongBeatmap(20_000),
                PassCondition = () => true,
            });

            AddAssert("first play draws for the full time", () => Player.GameplayClockContainer.GameplayStartTime,
                () => Is.EqualTo(first_object_time - OsuModMafham.VIEW_TIME - OsuModMafham.PREPARE_TIME));
            AddUntilStep("pictures kept", () => OsuModMafham.PictureCache.Current != null);
            AddAssert("one per page", () => OsuModMafham.PictureCache.Current!.Snapshots.Count, () => Is.EqualTo(layer.PageCount));

            // A retry: a new player, the same map and mods.
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                CreateBeatmap = () => createLongBeatmap(20_000),
                PassCondition = () => true,
            });

            AddAssert("retry starts shortly before the map appears", () => Player.GameplayClockContainer.GameplayStartTime,
                () => Is.EqualTo(first_object_time - OsuModMafham.VIEW_TIME - OsuModMafham.RETRY_PREPARE_TIME));
            // (The first pages load copies in the background for when objects are taken out, and switch to them once they're there.)
            AddAssert("pages made from the kept pictures", () => layer.SnapshotPageCount, () => Is.GreaterThanOrEqualTo(layer.PageCount - OsuModMafham.MafhamLayer.WARM_PAGES));
            AddAssert("no copies made for most pages", () => layer.CopyCount, () => Is.LessThanOrEqualTo(OsuModMafham.MafhamLayer.FRONT_PAGE_COST * OsuModMafham.MafhamLayer.WARM_PAGES));
            AddUntilStep("map appears", () => time >= layer.AppearTime + OsuModMafham.FADE_IN_DURATION && layer.Alpha == 1);
            AddAssert("every page shown", () => layer.AllPagesShown);
            checkEveryObjectShownOnce();
            AddUntilStep("objects taken out as usual", () => layer.FrozenCount < objects.Count(h => FrozenObjectCanCopy(h)) - 5);
            checkEveryObjectShownOnce();

            AddStep("retry with other mods", () => { });
            CreateModTest(new ModTestData
            {
                Mods = new Mod[] { new OsuModMafham(), new OsuModHardRock() },
                CreateBeatmap = () => createLongBeatmap(20_000),
                PassCondition = () => true,
            });
            AddAssert("drawn from the start again", () => Player.GameplayClockContainer.GameplayStartTime,
                () => Is.EqualTo(first_object_time - OsuModMafham.VIEW_TIME - OsuModMafham.PREPARE_TIME));
            AddAssert("no kept pictures used", () => layer.SnapshotPageCount, () => Is.Zero);
        }

        private static bool FrozenObjectCanCopy(HitObject h) => OsuModMafham.FrozenObject.CanCopy(h);

        [Test]
        public void TestWholeMapShownAtOnce()
        {
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                CreateBeatmap = () => createLongBeatmap(180_000),
                PassCondition = () => true,
            });

            AddUntilStep("wait for the first object", () => time >= first_object_time - 300);
            AddAssert("map is about three minutes long", () => objects.Last().StartTime, () => Is.GreaterThan(170_000));
            AddAssert("map has more than 900 objects", () => objects.Count(), () => Is.GreaterThan(900));
            checkEveryObjectShownOnce();
            checkFewLiveObjects();
            AddAssert("few pages", () => layer.PageCount, () => Is.LessThanOrEqualTo(30));
            AddAssert("front page is small", () => layer.FrontPageCost, () => Is.LessThanOrEqualTo(OsuModMafham.MafhamLayer.FRONT_PAGE_COST));

            AddStep("seek to the middle", () => Player.Seek(90_000));
            AddUntilStep("wait for seek", () => time >= 90_000 && caughtUp);
            checkEveryObjectShownOnce();
            checkFewLiveObjects();
            AddAssert("front page is small", () => layer.FrontPageCost, () => Is.LessThanOrEqualTo(OsuModMafham.MafhamLayer.FRONT_PAGE_COST));

            AddStep("seek back (replay rewind)", () => Player.Seek(20_000));
            AddUntilStep("wait for seek", () => time < 25_000 && time >= 20_000 && caughtUp);
            checkEveryObjectShownOnce();
            checkFewLiveObjects();
        }

        [Test]
        public void TestObjectsAppearTogether()
        {
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                CreateBeatmap = () => createLongBeatmap(20_000),
                PassCondition = () => true,
            });

            AddAssert("hidden during the lead-in", () => time < layer.AppearTime && layer.Alpha == 0);
            AddUntilStep("wait for the map to appear", () => time >= layer.AppearTime + OsuModMafham.FADE_IN_DURATION);
            AddAssert("pictures are fully shown", () => layer.Alpha, () => Is.EqualTo(1));
            AddAssert("every page shown", () => layer.AllPagesShown);
            AddAssert("last object's picture is shown", () => layer.FrozenHitObjects.Contains(objects.Last(h => h is not Spinner)));
            AddAssert("shown before the first object comes alive", () => time < first_object_time - normal_preempt);
        }

        [Test]
        public void TestLiveObjectsLookLikeMafham()
        {
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                CreateBeatmap = () => createLongBeatmap(20_000),
                PassCondition = () => true,
            });

            AddUntilStep("wait for live circles", () => liveObjects.OfType<DrawableHitCircle>().Count() >= 2);
            AddAssert("no approach circles", () => liveObjects.OfType<DrawableHitCircle>().All(c => c.ApproachCircle.Alpha == 0));
            AddAssert("no dim", () => liveObjects.OfType<DrawableHitCircle>().All(c => c.CirclePiece.Colour.AverageColour.Linear == Color4.White));
            AddAssert("live circles are fully visible (they take over from identical pictures)",
                () => liveObjects.OfType<DrawableHitCircle>().Where(c => !c.Judged).All(c => c.Alpha == 1 && c.CirclePiece.Alpha == 1));
            AddAssert("objects have kiai flashes", () => liveObjects.Sum(c => c.ChildrenOfType<KiaiFlash>().Count()
                                                                       + c.ChildrenOfType<LegacyKiaiFlashingDrawable>().Count()), () => Is.GreaterThan(0));
            AddAssert("kiai flashes switched off", () => liveObjects.All(c =>
                c.ChildrenOfType<KiaiFlash>().All(k => k.Alpha == 0)
                && c.ChildrenOfType<LegacyKiaiFlashingDrawable>().All(l => l.FlashingDrawable.Scale == Vector2.Zero)));
            AddAssert("follow points hidden", () => Player.DrawableRuleset.ChildrenOfType<osu.Game.Rulesets.Osu.UI.OsuPlayfield>().Single().FollowPoints.Alpha == 0);
            AddAssert("drawables come alive at the normal time",
                () => liveObjects.All(d => Math.Abs(d.LifetimeStart - (d.HitObject.StartTime - normal_preempt)) < 1));
        }

        [Test]
        public void TestAutoplayIsPerfect() => CreateModTest(new ModTestData
        {
            Mod = new OsuModMafham(),
            CreateBeatmap = () => createLongBeatmap(12_000),
            PassCondition = () => Player.ScoreProcessor.HasCompleted.Value
                                  && Player.ScoreProcessor.Statistics.GetValueOrDefault(HitResult.Miss) == 0
                                  && Player.ScoreProcessor.Accuracy.Value == 1,
        });

        [Test]
        public void TestLongerLeadIn()
        {
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                CreateBeatmap = () => createLongBeatmap(20_000),
                PassCondition = () => true,
            });

            // McOsu-like: the map appears a few seconds before the first object, and is drawn during a longer lead-in before that.
            AddAssert("map appears a few seconds before the first object",
                () => layer.AppearTime, () => Is.EqualTo(first_object_time - OsuModMafham.VIEW_TIME));
            AddAssert("gameplay starts the drawing time before that",
                () => Player.GameplayClockContainer.GameplayStartTime, () => Is.EqualTo(first_object_time - OsuModMafham.VIEW_TIME - OsuModMafham.PREPARE_TIME));
        }

        [Test]
        public void TestLeadInIsRealTime()
        {
            CreateModTest(new ModTestData
            {
                Mods = new Mod[] { new OsuModMafham(), new OsuModDoubleTime() },
                CreateBeatmap = () => createLongBeatmap(20_000),
                PassCondition = () => true,
            });

            AddAssert("appears three real seconds before the first object",
                () => layer.AppearTime, () => Is.EqualTo(first_object_time - OsuModMafham.VIEW_TIME * 1.5).Within(0.01));
            AddAssert("gameplay starts the drawing time before that",
                () => Player.GameplayClockContainer.GameplayStartTime,
                () => Is.EqualTo(first_object_time - (OsuModMafham.VIEW_TIME + OsuModMafham.PREPARE_TIME) * 1.5).Within(0.01));
        }

        [Test]
        public void TestNoReadingWithMafham()
        {
            OsuDifficultyAttributes without = null!, with = null!;

            AddStep("calculate", () =>
            {
                var calculator = new OsuRuleset().CreateDifficultyCalculator(new TestWorkingBeatmap(createLongBeatmap(30_000)));
                without = (OsuDifficultyAttributes)calculator.Calculate(Array.Empty<Mod>());
                with = (OsuDifficultyAttributes)calculator.Calculate(new Mod[] { new OsuModMafham() });
            });

            AddAssert("map has reading difficulty", () => without.ReadingDifficulty, () => Is.GreaterThan(0));
            AddAssert("none with Mafham", () => with.ReadingDifficulty, () => Is.Zero);
            AddAssert("lower star rating", () => with.StarRating, () => Is.LessThan(without.StarRating));
            AddAssert("aim and speed unchanged", () => with.AimDifficulty == without.AimDifficulty && with.SpeedDifficulty == without.SpeedDifficulty);
            AddAssert("no reading PP", () =>
            {
                var score = new ScoreInfo
                {
                    Ruleset = new OsuRuleset().RulesetInfo,
                    Mods = new Mod[] { new OsuModMafham() },
                    Accuracy = 1,
                    MaxCombo = with.MaxCombo,
                    Statistics = { [HitResult.Great] = with.HitCircleCount + with.SliderCount + with.SpinnerCount },
                };

                var performance = (OsuPerformanceAttributes)new OsuRuleset().CreatePerformanceCalculator()!.Calculate(score, with);
                return performance.Reading == 0 && performance.Total > 0 && double.IsFinite(performance.Total);
            });
        }

        [Test]
        public void TestSpinnersNotFrozen()
        {
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                CreateBeatmap = () => createLongBeatmap(60_000),
                PassCondition = () => true,
            });

            AddUntilStep("wait for the first object", () => time >= first_object_time - 300);
            AddAssert("map has spinners", () => objects.OfType<Spinner>().Count(), () => Is.GreaterThan(0));
            AddAssert("no spinner frozen", () => !layer.FrozenHitObjects.OfType<Spinner>().Any());
            AddAssert("spinner preempt unchanged", () => objects.OfType<Spinner>().All(s => s.TimePreempt <= 1800));
        }

        private IEnumerable<DrawableOsuHitObject> liveObjects => Player.DrawableRuleset.Playfield.HitObjectContainer.AliveObjects.OfType<DrawableOsuHitObject>();

        /// <summary>
        /// Every upcoming object (except spinners) is shown: by its picture until its drawable has come alive, then by its drawable.
        /// </summary>
        private void checkEveryObjectShownOnce()
        {
            AddAssert("every upcoming object shown", () =>
            {
                var frozen = layer.FrozenHitObjects.ToHashSet();
                var live = liveObjects.Select(d => d.HitObject).ToHashSet();

                foreach (var h in objects)
                {
                    if (h is Spinner || h.StartTime < time + 50)
                        continue;

                    bool isFrozen = frozen.Contains(h);
                    bool isLive = live.Contains(h);

                    if (!isFrozen && !isLive)
                        return false;

                    if (isLive != (time >= h.StartTime - normal_preempt))
                        return false;

                    if (isFrozen != (time < layer.GetRemovalTime(h)))
                        return false;
                }

                return true;
            });
        }

        [Test]
        public void TestPictureSwappedForDrawable()
        {
            // AR10: drawables come alive 450 ms before their circle. Circles every 500 ms, far apart.
            const double ar10_preempt = 450;

            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                CreateBeatmap = () => new Beatmap
                {
                    HitObjects = Enumerable.Range(0, 10).Select(i => (HitObject)new HitCircle
                    {
                        StartTime = 2000 + i * 500,
                        Position = new Vector2(60 + i % 5 * 90, 100 + i / 5 * 150),
                    }).ToList(),
                    BeatmapInfo = { Difficulty = { ApproachRate = 10 } },
                },
                PassCondition = () => true,
            });

            AddUntilStep("wait for start", () => time > 1000);

            // circle 4 (4000 ms) comes alive at 3550
            seekTo(3530);
            AddAssert("circle 4 is a picture", () => layer.FrozenHitObjects.Contains(objects.ElementAt(4)));
            AddAssert("its drawable isn't alive", () => liveObjects.All(d => d.HitObject != objects.ElementAt(4)));

            seekTo(3570);
            AddAssert("picture gone once the drawable is alive", () => !layer.FrozenHitObjects.Contains(objects.ElementAt(4)));
            AddAssert("drawable fully shown straight away", () => liveObjects.Single(d => d.HitObject == objects.ElementAt(4)).Alpha, () => Is.EqualTo(1));
            AddAssert("came alive at the normal time", () => liveObjects.Single(d => d.HitObject == objects.ElementAt(4)).LifetimeStart,
                () => Is.EqualTo(objects.ElementAt(4).StartTime - ar10_preempt).Within(1));
            AddAssert("next circle still a picture", () => layer.FrozenHitObjects.Contains(objects.ElementAt(5)));
        }

        [Test]
        public void TestApproachCircleSettingsDefaults()
        {
            var mafham = new OsuModMafham();

            AddAssert("first object toggle defaults to off", () => !mafham.FirstObjectApproachCircle.Value && mafham.FirstObjectApproachCircle.IsDefault);
            AddAssert("after break toggle defaults to off", () => !mafham.AfterBreakApproachCircle.Value && mafham.AfterBreakApproachCircle.IsDefault);
            AddAssert("after pause toggle defaults to off", () => !mafham.AfterPauseApproachCircle.Value && mafham.AfterPauseApproachCircle.IsDefault);
            AddAssert("uses default configuration", () => mafham.UsesDefaultConfiguration);

            AddStep("enable first object toggle", () => mafham.FirstObjectApproachCircle.Value = true);
            AddAssert("no longer default", () => !mafham.UsesDefaultConfiguration);
            AddStep("reset first object toggle", () => mafham.FirstObjectApproachCircle.SetDefault());

            AddStep("enable after break toggle", () => mafham.AfterBreakApproachCircle.Value = true);
            AddAssert("no longer default", () => !mafham.UsesDefaultConfiguration);
            AddStep("reset after break toggle", () => mafham.AfterBreakApproachCircle.SetDefault());

            AddStep("enable after pause toggle", () => mafham.AfterPauseApproachCircle.Value = true);
            AddAssert("no longer default", () => !mafham.UsesDefaultConfiguration);
        }

        [Test]
        public void TestFirstObjectApproachCircleOnly()
        {
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham { FirstObjectApproachCircle = { Value = true } },
                CreateBeatmap = createBreakBeatmap,
                PassCondition = () => true,
            });

            AddUntilStep("wait for start", () => time > 1000);

            // First circle (2000 ms, AR9 preempt 600 ms): halfway at 1700 ms -> alpha 0.45 (0.5 * 0.9), scale 2.5.
            seekTo(1700);
            AddAssert("first circle shows approach circle", () =>
            {
                var circle = liveObjects.OfType<DrawableHitCircle>().Single(c => c.HitObject.StartTime == 2000);
                var ac = circle.ApproachCircle;
                return Math.Abs(ac.Alpha - 0.45f) < 0.05f && Math.Abs(ac.Scale.X - 2.5f) < 0.1f;
            });

            // Second circle (2500 ms): hidden.
            seekTo(2200);
            AddAssert("second circle hides approach circle", () =>
                liveObjects.OfType<DrawableHitCircle>().Single(c => c.HitObject.StartTime == 2500).ApproachCircle.Alpha == 0);

            // First circle after real break (8000 ms): hidden because AfterBreakApproachCircle is off.
            seekTo(7700);
            AddAssert("after-break circle hides approach circle when break toggle is off", () =>
                liveObjects.OfType<DrawableHitCircle>().Single(c => c.HitObject.StartTime == 8000).ApproachCircle.Alpha == 0);
        }

        [Test]
        public void TestAfterBreakApproachCircleOnly()
        {
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham { AfterBreakApproachCircle = { Value = true } },
                CreateBeatmap = createBreakBeatmap,
                PassCondition = () => true,
            });

            AddUntilStep("wait for start", () => time > 1000);

            // Map start (2000 ms): hidden because FirstObjectApproachCircle is off.
            seekTo(1700);
            AddAssert("first circle hides approach circle when first-object toggle is off", () =>
                liveObjects.OfType<DrawableHitCircle>().Single(c => c.HitObject.StartTime == 2000).ApproachCircle.Alpha == 0);

            // After short ineffective break (2600..3000, < 650 ms): hidden.
            seekTo(3200);
            AddAssert("circle after too-short break hides approach circle", () =>
                liveObjects.OfType<DrawableHitCircle>().Single(c => c.HitObject.StartTime == 3500).ApproachCircle.Alpha == 0);

            // First circle after real break 1 (4200..7000 -> circle at 8000): shown.
            seekTo(7700);
            AddAssert("circle after break shows approach circle", () =>
            {
                var circle = liveObjects.OfType<DrawableHitCircle>().Single(c => c.HitObject.StartTime == 8000);
                var ac = circle.ApproachCircle;
                return Math.Abs(ac.Alpha - 0.45f) < 0.05f && Math.Abs(ac.Scale.X - 2.5f) < 0.1f;
            });

            // Second circle after real break 1 (8500): hidden.
            seekTo(8200);
            AddAssert("second circle after break hides approach circle", () =>
                liveObjects.OfType<DrawableHitCircle>().Single(c => c.HitObject.StartTime == 8500).ApproachCircle.Alpha == 0);

            // First non-spinner after real break 2 (9200..12000 -> spinner 12500..13500 -> slider at 14000): slider head shows approach circle.
            seekTo(13700);
            AddAssert("slider head after break (skipping spinner) shows approach circle", () =>
            {
                var slider = liveObjects.OfType<DrawableSlider>().Single(s => s.HitObject.StartTime == 14000);
                var ac = slider.HeadCircle.ApproachCircle;
                return Math.Abs(ac.Alpha - 0.45f) < 0.05f && Math.Abs(ac.Scale.X - 2.5f) < 0.1f;
            });

            // Circle after that slider (15500): hidden.
            seekTo(15200);
            AddAssert("circle after slider hides approach circle", () =>
                liveObjects.OfType<DrawableHitCircle>().Single(c => c.HitObject.StartTime == 15500).ApproachCircle.Alpha == 0);
        }

        [Test]
        public void TestAfterPauseApproachCircle()
        {
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham { AfterPauseApproachCircle = { Value = true } },
                CreateBeatmap = () => new Beatmap
                {
                    HitObjects = new List<HitObject>
                    {
                        new HitCircle { StartTime = 2000, Position = new Vector2(100, 150) },
                        new HitCircle { StartTime = 2600, Position = new Vector2(200, 150) },
                        new HitCircle { StartTime = 4000, Position = new Vector2(300, 150) },
                        new HitCircle { StartTime = 4600, Position = new Vector2(400, 150) },
                        new HitCircle { StartTime = 7000, Position = new Vector2(150, 250) },
                        new HitCircle { StartTime = 7600, Position = new Vector2(350, 250) },
                    },
                    BeatmapInfo = { Difficulty = { ApproachRate = 9, CircleSize = 4, OverallDifficulty = 8 } },
                },
                PassCondition = () => true,
            });

            // Initial map start must NOT trigger after-pause approach circle.
            AddUntilStep("wait for first circle to come alive", () => liveObjects.OfType<DrawableHitCircle>().Any(c => c.HitObject.StartTime == 2000) && time >= 1650 && time < 1950);
            AddAssert("initial start does not trigger after-pause approach circle", () =>
                liveObjects.OfType<DrawableHitCircle>().Single(c => c.HitObject.StartTime == 2000).ApproachCircle.Alpha == 0);

            // Pause before the next circle (4000) is live, then resume.
            AddStep("seek to 3000 while running", () => Player.Seek(3000));
            AddUntilStep("wait for 3000", () => time >= 3000 && time < 3300 && caughtUp);
            AddStep("pause at 3000", () => Player.GameplayClockContainer.Stop());
            AddStep("resume from pause at 3000", () => Player.GameplayClockContainer.Start());
            AddUntilStep("wait for clock running", () => !Player.DrawableRuleset.IsPaused.Value);

            seekTo(3700);
            AddAssert("circle after pause shows approach circle", () =>
            {
                var circle = liveObjects.OfType<DrawableHitCircle>().Single(c => c.HitObject.StartTime == 4000);
                var ac = circle.ApproachCircle;
                return Math.Abs(ac.Alpha - 0.45f) < 0.05f && Math.Abs(ac.Scale.X - 2.5f) < 0.1f;
            });

            seekTo(4300);
            AddAssert("following circle hides approach circle", () =>
                liveObjects.OfType<DrawableHitCircle>().Single(c => c.HitObject.StartTime == 4600).ApproachCircle.Alpha == 0);
        }

        [Test]
        public void TestAfterPauseShowsImmediatelyWhilePaused()
        {
            // Autoplay = false so FrameStabilityContainer skips child updates while paused (real live gameplay path).
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham { AfterPauseApproachCircle = { Value = true } },
                Autoplay = false,
                CreateBeatmap = () => new Beatmap
                {
                    HitObjects = new List<HitObject>
                    {
                        new HitCircle { StartTime = 4000, Position = new Vector2(200, 150) },
                        new HitCircle { StartTime = 4600, Position = new Vector2(320, 150) },
                        new Slider
                        {
                            StartTime = 7000,
                            Position = new Vector2(180, 260),
                            Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(80, 0) }),
                        },
                    },
                    BeatmapInfo = { Difficulty = { ApproachRate = 9, CircleSize = 4, OverallDifficulty = 8 } },
                },
                PassCondition = () => true,
            });

            AddUntilStep("wait for gameplay running", () => !Player.DrawableRuleset.IsPaused.Value && time > 1000);

            // Pause mid-approach on circle 4000 (liveTime = 3400): approach circle must appear immediately while still paused.
            AddStep("seek into circle 4000 approach", () => Player.Seek(3550));
            AddUntilStep("wait for circle 4000 live", () => liveObjects.OfType<DrawableHitCircle>().Any(c => c.HitObject.StartTime == 4000) && time >= 3550 && time < 3850);

            float pausedScale = 0;
            double pausedTime = 0;
            float alphaBeforePause = -1;
            AddStep("pause mid-approach", () =>
            {
                var circle = liveObjects.OfType<DrawableHitCircle>().Single(c => c.HitObject.StartTime == 4000);
                alphaBeforePause = circle.ApproachCircle.Alpha;
                Player.GameplayClockContainer.Stop();
                pausedTime = time;
            });
            AddAssert("circle 4000 initially hid approach circle", () => alphaBeforePause, () => Is.EqualTo(0));

            AddAssert("circle 4000 shows approach circle immediately while still paused", () =>
            {
                if (!Player.DrawableRuleset.IsPaused.Value || pausedTime >= 3980)
                    return false;

                var circle = liveObjects.OfType<DrawableHitCircle>().Single(c => c.HitObject.StartTime == 4000);
                var ac = circle.ApproachCircle;
                double progress = (pausedTime - 3400) / normal_preempt;
                float expectedAlpha = (float)(progress * 0.9);
                float expectedScale = (float)(4 - 3 * progress);
                pausedScale = ac.Scale.X;

                return circle.Alpha == 1
                       && ac.IsPresent
                       && Math.Abs(ac.Alpha - expectedAlpha) < 0.05f
                       && Math.Abs(ac.Scale.X - expectedScale) < 0.1f;
            });

            AddStep("resume and verify approach circle continues shrinking", () => Player.GameplayClockContainer.Start());
            AddUntilStep("approach circle shrinks further after resume", () =>
            {
                var circle = liveObjects.OfType<DrawableHitCircle>().FirstOrDefault(c => c.HitObject.StartTime == 4000);
                return circle != null && time > pausedTime + 30 && circle.ApproachCircle.Scale.X < pausedScale;
            });

            // Pause mid-approach on slider 7000 (liveTime = 6400): slider head approach circle must appear immediately while still paused.
            AddStep("seek into slider 7000 approach", () => Player.Seek(6550));
            AddUntilStep("wait for slider 7000 live", () => liveObjects.OfType<DrawableSlider>().Any(s => s.HitObject.StartTime == 7000) && time >= 6550 && time < 6850);

            AddStep("pause mid-approach on slider", () =>
            {
                var slider = liveObjects.OfType<DrawableSlider>().Single(s => s.HitObject.StartTime == 7000);
                alphaBeforePause = slider.HeadCircle.ApproachCircle.Alpha;
                Player.GameplayClockContainer.Stop();
                pausedTime = time;
            });
            AddAssert("slider 7000 initially hid approach circle", () => alphaBeforePause, () => Is.EqualTo(0));

            AddAssert("slider 7000 head shows approach circle immediately while still paused", () =>
            {
                if (!Player.DrawableRuleset.IsPaused.Value || pausedTime >= 6980)
                    return false;

                var slider = liveObjects.OfType<DrawableSlider>().Single(s => s.HitObject.StartTime == 7000);
                var ac = slider.HeadCircle.ApproachCircle;
                double progress = (pausedTime - 6400) / normal_preempt;
                float expectedAlpha = (float)(progress * 0.9);
                float expectedScale = (float)(4 - 3 * progress);

                return slider.Alpha == 1
                       && ac.IsPresent
                       && Math.Abs(ac.Alpha - expectedAlpha) < 0.05f
                       && Math.Abs(ac.Scale.X - expectedScale) < 0.1f;
            });
        }

        [Test]
        public void TestFrozenCopiesHideApproachCircleAtLowAR()
        {
            // AR -5 has a very long normal preempt (> VIEW_TIME), forcing FrozenObject's stopped clock (max(liveTime, appearTime + 600))
            // inside the normal approach fade-in. Copies must still keep ApproachCircle hidden so cached pages never bake one.
            CreateModTest(new ModTestData
            {
                Mods = new Mod[]
                {
                    new OsuModMafham { FirstObjectApproachCircle = { Value = true } },
                    new OsuModDifficultyAdjust { ApproachRate = { Value = -5 } },
                },
                CreateBeatmap = () => new Beatmap
                {
                    HitObjects = new List<HitObject>
                    {
                        new HitCircle { StartTime = 6000, Position = new Vector2(200, 192) },
                        new Slider
                        {
                            StartTime = 7000,
                            Position = new Vector2(300, 192),
                            Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(60, 0) }),
                        },
                    },
                    BeatmapInfo = { Difficulty = { ApproachRate = 9, CircleSize = 4, OverallDifficulty = 8 } },
                },
                PassCondition = () => true,
            });

            AddUntilStep("wait for warm frozen copies", () => layer.ChildrenOfType<OsuModMafham.FrozenObject>().Any(f => f.IsWarm));
            AddAssert("every frozen copy hides its approach circle", () =>
                layer.ChildrenOfType<OsuModMafham.FrozenObject>()
                     .SelectMany(f => f.ChildrenOfType<DrawableHitCircle>())
                     .All(c => c.ApproachCircle.Alpha == 0));
        }

        private static Beatmap createBreakBeatmap()
        {
            var beatmap = new Beatmap
            {
                HitObjects = new List<HitObject>
                {
                    new HitCircle { StartTime = 2000, Position = new Vector2(100, 150) },
                    new HitCircle { StartTime = 2500, Position = new Vector2(180, 150) },
                    new HitCircle { StartTime = 3500, Position = new Vector2(260, 150) },
                    new HitCircle { StartTime = 8000, Position = new Vector2(340, 150) },
                    new HitCircle { StartTime = 8500, Position = new Vector2(420, 150) },
                    new Spinner { StartTime = 12500, EndTime = 13500, Position = new Vector2(256, 192) },
                    new Slider
                    {
                        StartTime = 14000,
                        Position = new Vector2(160, 260),
                        Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(80, 0) }),
                    },
                    new HitCircle { StartTime = 15500, Position = new Vector2(360, 260) },
                },
                BeatmapInfo = { Difficulty = { ApproachRate = 9, CircleSize = 4, OverallDifficulty = 8 } },
            };

            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 300 });
            beatmap.Breaks.Add(new BreakPeriod(2600, 3000));  // < 650 ms: HasEffect == false
            beatmap.Breaks.Add(new BreakPeriod(4200, 7000));  // real break 1 -> circle at 8000
            beatmap.Breaks.Add(new BreakPeriod(9200, 12000)); // real break 2 -> skips spinner -> slider at 14000
            return beatmap;
        }

        [Test]
        public void TestMarathonScalingAndSeek()
        {
            var beatmap = createLongBeatmap(1_200_000);
            var nonSpinners = beatmap.HitObjects.OfType<OsuHitObject>().Where(h => h is not Spinner).ToList();

            Assert.That(OsuModMafham.GetColdPrepareTime(nonSpinners), Is.GreaterThan(OsuModMafham.PREPARE_TIME));
            Assert.That(OsuModMafham.GetColdPrepareTime(nonSpinners.Take(100).ToList()), Is.EqualTo(OsuModMafham.PREPARE_TIME));

            AddStep("clear cache", OsuModMafham.ClearPictureCache);

            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                Autoplay = true,
                CreateBeatmap = () => beatmap,
                PassCondition = () => true,
            });

            AddAssert("logarithmic page count for 20-min map", () => layer.PageCount, () => Is.InRange(8, 16));
            AddAssert("all non-spinners queued initially", () => layer.FrozenCount, () => Is.EqualTo(nonSpinners.Count));
            AddAssert("lazy copies bounded during prepare", () => layer.CopyCount, () => Is.LessThanOrEqualTo(128));
            AddUntilStep("wait for all marathon pages", () => layer.AllPagesShown);
            AddAssert("copies stay bounded after prepare", () => layer.CopyCount, () => Is.LessThanOrEqualTo(128));

            seekTo(600_000);
            AddUntilStep("wait for pages after 10-min seek", () => layer.AllPagesShown);
            AddAssert("passed objects removed after seek", () => layer.FrozenCount, () => Is.LessThan(nonSpinners.Count / 2 + 200));
            AddAssert("copies bounded after seek", () => layer.CopyCount, () => Is.LessThanOrEqualTo(128));

            seekTo(200_000);
            AddUntilStep("wait for pages after rewind", () => layer.AllPagesShown);
            AddAssert("rewound objects restored", () => layer.FrozenCount, () => Is.GreaterThan(nonSpinners.Count / 2));
            AddAssert("copies bounded after rewind", () => layer.CopyCount, () => Is.LessThanOrEqualTo(128));
        }

        [Test]
        public void TestDiskCacheRoundTripAndEviction()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"patchsu-mafham-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var storage = new NativeStorage(tempDir);
                OsuModMafham.SetDiskCacheStorageForTest(storage);

                var beatmap = createLongBeatmap(30_000);
                var objects = beatmap.HitObjects.OfType<OsuHitObject>().Where(h => h is not Spinner).OrderBy(h => h.StartTime).ToList();
                var mods = new Mod[] { new OsuModMafham() };
                string playKey1 = OsuModMafham.GetPlayKey(beatmap, objects, mods);
                string playKey2 = OsuModMafham.GetPlayKey(beatmap, objects, mods);
                Assert.That(playKey1, Is.EqualTo(playKey2));

                byte[] digestArgon = OsuModMafham.DiskCache.ComputeDigest(playKey1 + "|argon|True|True|0.2|True|1152x864|set|0");
                byte[] digestClassic = OsuModMafham.DiskCache.ComputeDigest(playKey1 + "|classic|True|True|0.2|True|1152x864|set|0");
                byte[] digestOther = OsuModMafham.DiskCache.ComputeDigest(playKey1 + "|other|True|True|0.2|True|1152x864|set|0");
                var pageSizes = new[] { 10, 20 };

                static List<OsuModMafham.DiskCache.PageData> makePages(byte r, byte g, int w, int h)
                {
                    var img1 = new Image<Rgba32>(w, h);
                    img1[0, 0] = new Rgba32(0, 0, 0, 0);
                    img1[1, 1] = new Rgba32(r, g, 42, 200);

                    var img2 = new Image<Rgba32>(w, h);
                    img2[2, 2] = new Rgba32(r, 99, g, 255);

                    return new List<OsuModMafham.DiskCache.PageData>
                    {
                        new OsuModMafham.DiskCache.PageData(10, new RectangleI(10, 20, w, h), img1),
                        new OsuModMafham.DiskCache.PageData(20, new RectangleI(30, 40, w, h), img2),
                    };
                }

                var cacheSub = storage.GetStorageForDirectory(@"patchsu-osu/mafham-cache");
                string cacheDir = cacheSub.GetFullPath(string.Empty);

                // Save Argon at 1152x864: HasCache checks the 28-byte header digest.
                OsuModMafham.DiskCache.SaveSync(cacheSub, playKey1, digestArgon, "1152x864", makePages(111, 222, 16, 12));

                Assert.That(OsuModMafham.DiskCache.HasCache(playKey1, digestArgon, "1152x864"), Is.True);
                Assert.That(OsuModMafham.DiskCache.HasCache(playKey1, digestClassic, "1152x864"), Is.False);
                Assert.That(OsuModMafham.DiskCache.HasCache(playKey1, digestArgon, "1536x1152"), Is.False);

                // Digest mismatch on the same filename must miss cleanly WITHOUT deleting Argon's cache.
                Assert.That(OsuModMafham.DiskCache.TryLoad(playKey1, digestClassic, "1152x864", pageSizes), Is.Null);
                Assert.That(OsuModMafham.DiskCache.HasCache(playKey1, digestArgon, "1152x864"), Is.True);

                // Round-trip exact pixels & rects for Argon.
                var loadedArgon = OsuModMafham.DiskCache.TryLoad(playKey1, digestArgon, "1152x864", pageSizes);

                try
                {
                    Assert.That(loadedArgon, Is.Not.Null);
                    Assert.That(loadedArgon!.Count, Is.EqualTo(2));
                    Assert.That(loadedArgon[0].ScreenRect, Is.EqualTo(new RectangleI(10, 20, 16, 12)));
                    Assert.That(loadedArgon[0].Image[0, 0], Is.EqualTo(new Rgba32(0, 0, 0, 0)));
                    Assert.That(loadedArgon[0].Image[1, 1], Is.EqualTo(new Rgba32(111, 222, 42, 200)));
                }
                finally
                {
                    if (loadedArgon != null)
                        foreach (var p in loadedArgon)
                            p.Image.Dispose();
                }

                // Saving Classic at the same playfield size overwrites in place (still 1 file for this size).
                OsuModMafham.DiskCache.SaveSync(cacheSub, playKey1, digestClassic, "1152x864", makePages(55, 66, 16, 12));
                Assert.That(Directory.GetFiles(cacheDir, $"{OsuModMafham.DiskCache.ShortHash(playKey1)}_*.mhc").Length, Is.EqualTo(1));
                Assert.That(OsuModMafham.DiskCache.HasCache(playKey1, digestClassic, "1152x864"), Is.True);
                Assert.That(OsuModMafham.DiskCache.HasCache(playKey1, digestArgon, "1152x864"), Is.False);

                var loadedClassic = OsuModMafham.DiskCache.TryLoad(playKey1, digestClassic, "1152x864", pageSizes);

                try
                {
                    Assert.That(loadedClassic, Is.Not.Null);
                    Assert.That(loadedClassic![0].Image[1, 1], Is.EqualTo(new Rgba32(55, 66, 42, 200)));
                }
                finally
                {
                    if (loadedClassic != null)
                        foreach (var p in loadedClassic)
                            p.Image.Dispose();
                }

                // Multi-resolution selection: save 1536x1152 alongside 1152x864; both coexist and return their own pixels.
                System.Threading.Thread.Sleep(20);
                OsuModMafham.DiskCache.SaveSync(cacheSub, playKey1, digestClassic, "1536x1152", makePages(77, 88, 24, 18));
                var loaded1080 = OsuModMafham.DiskCache.TryLoad(playKey1, digestClassic, "1152x864", pageSizes);
                var loaded1440 = OsuModMafham.DiskCache.TryLoad(playKey1, digestClassic, "1536x1152", pageSizes);

                try
                {
                    Assert.That(loaded1080, Is.Not.Null);
                    Assert.That(loaded1080![0].Image.Width, Is.EqualTo(16));
                    Assert.That(loaded1080[0].Image[1, 1], Is.EqualTo(new Rgba32(55, 66, 42, 200)));

                    Assert.That(loaded1440, Is.Not.Null);
                    Assert.That(loaded1440![0].Image.Width, Is.EqualTo(24));
                    Assert.That(loaded1440[0].Image[1, 1], Is.EqualTo(new Rgba32(77, 88, 42, 200)));
                }
                finally
                {
                    if (loaded1080 != null)
                        foreach (var p in loaded1080)
                            p.Image.Dispose();

                    if (loaded1440 != null)
                        foreach (var p in loaded1440)
                            p.Image.Dispose();
                }

                // Wrong digest or uncached resolution must miss cleanly without deleting the valid entry.
                Assert.That(OsuModMafham.DiskCache.TryLoad(playKey1, digestOther, "1152x864", pageSizes), Is.Null);
                Assert.That(OsuModMafham.DiskCache.TryLoad(playKey1, digestClassic, "2304x1728", pageSizes), Is.Null);
                Assert.That(OsuModMafham.DiskCache.HasCache(playKey1, digestClassic, "1152x864"), Is.True);

                // Wrong page sizes or page count must miss cleanly and prune stale layout.
                Assert.That(OsuModMafham.DiskCache.TryLoad(playKey1, digestClassic, "1152x864", new[] { 10, 21 }), Is.Null);
                Assert.That(OsuModMafham.DiskCache.HasCache(playKey1, digestClassic, "1152x864"), Is.False);
                Assert.That(OsuModMafham.DiskCache.TryLoad(playKey1, digestClassic, "1536x1152", new[] { 10 }), Is.Null);
                Assert.That(OsuModMafham.DiskCache.HasCache(playKey1, digestClassic, "1536x1152"), Is.False);

                // Re-save, then corrupt/truncate file: must be auto-deleted and return null.
                OsuModMafham.DiskCache.SaveSync(cacheSub, playKey1, digestArgon, "1152x864", makePages(111, 222, 16, 12));
                string argonFile = Directory.GetFiles(cacheDir, $"{OsuModMafham.DiskCache.ShortHash(playKey1)}_1152x864.mhc").Single();
                File.WriteAllBytes(argonFile, new byte[] { 0x4D, 0x48, 0x4D, 0x43, 0x02, 0x00 });
                Assert.That(OsuModMafham.DiskCache.TryLoad(playKey1, digestArgon, "1152x864", pageSizes), Is.Null);
                Assert.That(File.Exists(argonFile), Is.False);

                // Resolution cap (max 2 per map): saving 3 playfield sizes keeps only the 2 newest.
                OsuModMafham.DiskCache.SaveSync(cacheSub, playKey1, digestArgon, "768x576", makePages(1, 2, 16, 12));
                System.Threading.Thread.Sleep(20);
                OsuModMafham.DiskCache.SaveSync(cacheSub, playKey1, digestArgon, "1152x864", makePages(3, 4, 24, 18));
                System.Threading.Thread.Sleep(20);
                OsuModMafham.DiskCache.SaveSync(cacheSub, playKey1, digestArgon, "1536x1152", makePages(5, 6, 32, 24));

                string[] mapFiles = Directory.GetFiles(cacheDir, $"{OsuModMafham.DiskCache.ShortHash(playKey1)}_*.mhc");
                Assert.That(mapFiles.Length, Is.EqualTo(2));
                Assert.That(OsuModMafham.DiskCache.HasCache(playKey1, digestArgon, "768x576"), Is.False);
                Assert.That(OsuModMafham.DiskCache.HasCache(playKey1, digestArgon, "1152x864"), Is.True);
                Assert.That(OsuModMafham.DiskCache.HasCache(playKey1, digestArgon, "1536x1152"), Is.True);
            }
            finally
            {
                OsuModMafham.SetDiskCacheStorageForTest(null);
                try { Directory.Delete(tempDir, recursive: true); }
                catch { }
            }
        }

        [Test]
        public void TestPartialSnapshotMismatchRebuildsAllPages()
        {
            AddStep("clear cache", OsuModMafham.ClearPictureCache);

            // First play captures valid snapshots for all pages into PictureCache.
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                Autoplay = true,
                CreateBeatmap = () => createLongBeatmap(30_000),
                PassCondition = () => true,
            });

            AddUntilStep("wait for initial capture", () => OsuModMafham.PictureCache.Current != null);

            // Replace the cached entry with one whose LAST page has a different size (Width + 10) while earlier pages match.
            AddStep("corrupt last page ScreenRect width by 10 px", () =>
            {
                var orig = OsuModMafham.PictureCache.Current!;
                Assert.That(orig.Snapshots.Count, Is.GreaterThanOrEqualTo(2));

                var mutated = new List<OsuModMafham.Snapshot>(orig.Snapshots.Count);

                for (int i = 0; i < orig.Snapshots.Count; i++)
                {
                    var r = orig.Snapshots[i].ScreenRect;

                    if (i == orig.Snapshots.Count - 1)
                        r = new RectangleI(r.X, r.Y, r.Width + 10, r.Height);

                    mutated.Add(new OsuModMafham.Snapshot(r, null!));
                }

                OsuModMafham.PictureCache.Store(new OsuModMafham.PictureCache(orig.Key, orig.PlayKey, mutated, orig.PageSizes));
            });

            // Second play loads the partially mismatched cache: earlier pages show from snapshot first,
            // then the last page mismatches -> onSnapshotMismatch must invalidate & rebuild ALL pages (none left blank).
            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                Autoplay = true,
                CreateBeatmap = () => createLongBeatmap(30_000),
                PassCondition = () => true,
            });

            AddUntilStep("wait for all pages rebuilt with content", () => layer.AllPagesShown && layer.AllPagesHaveContent);
            AddAssert("all pages dropped stale snapshots", () => layer.SnapshotPageCount, () => Is.EqualTo(0));
            AddAssert("all pages have rendered content", () => layer.AllPagesHaveContent, () => Is.True);
        }

        [Test]
        public void TestSnapshotPositionShiftReusesCache()
        {
            AddStep("clear cache", OsuModMafham.ClearPictureCache);

            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                Autoplay = true,
                CreateBeatmap = () => createLongBeatmap(30_000),
                PassCondition = () => true,
            });

            AddUntilStep("wait for initial capture", () => OsuModMafham.PictureCache.Current != null);

            // Shift every cached snapshot's screen X/Y while preserving Width/Height (simulating ScalingPositionX/Y change).
            AddStep("shift all snapshot positions by (+25, +15)", () =>
            {
                var orig = OsuModMafham.PictureCache.Current!;
                var shifted = new List<OsuModMafham.Snapshot>(orig.Snapshots.Count);

                for (int i = 0; i < orig.Snapshots.Count; i++)
                {
                    var r = orig.Snapshots[i].ScreenRect;
                    shifted.Add(new OsuModMafham.Snapshot(new RectangleI(r.X + 25, r.Y + 15, r.Width, r.Height), null!));
                }

                OsuModMafham.PictureCache.Store(new OsuModMafham.PictureCache(orig.Key, orig.PlayKey, shifted, orig.PageSizes));
            });

            CreateModTest(new ModTestData
            {
                Mod = new OsuModMafham(),
                Autoplay = true,
                CreateBeatmap = () => createLongBeatmap(30_000),
                PassCondition = () => true,
            });

            AddUntilStep("wait for all pages shown from shifted snapshots", () => layer.AllPagesShown);
            AddAssert("all pages reused snapshots", () => layer.SnapshotPageCount, () => Is.EqualTo(layer.PageCount));
            AddAssert("all pages have rendered content", () => layer.AllPagesHaveContent, () => Is.True);
        }

        [Test]
        public void TestPlayerLoaderPrebakeAdoptsCache()
        {
            PlayerLoader? loader = null;
            TestPlayer? loadedPlayer = null;

            AddStep("clear cache and push PlayerLoader with Mafham", () =>
            {
                OsuModMafham.ClearPictureCache();
                Beatmap.Value = CreateWorkingBeatmap(createLongBeatmap(30_000));
                SelectedMods.Value = new Mod[] { new OsuModMafham() };
                LoadScreen(loader = new PlayerLoader(() => loadedPlayer = new TestPlayer(false, false)));
            });

            AddUntilStep("wait for player pushed after loader prebake", () => loadedPlayer?.IsCurrentScreen() == true);

            AddAssert("player marked PreparedByLoader", () => loadedPlayer!.Configuration.PreparedByLoader, () => Is.True);
            AddAssert("PictureCache populated during loader", () => OsuModMafham.PictureCache.Current, () => Is.Not.Null);

            AddUntilStep("wait for all pages shown in player", () =>
            {
                var mafhamLayer = loadedPlayer!.DrawableRuleset.ChildrenOfType<OsuModMafham.MafhamLayer>().Single();
                return mafhamLayer.AllPagesShown;
            });

            AddAssert("player adopted snapshots from loader prebake", () =>
            {
                var mafhamLayer = loadedPlayer!.DrawableRuleset.ChildrenOfType<OsuModMafham.MafhamLayer>().Single();
                return mafhamLayer.SnapshotPageCount == mafhamLayer.PageCount && mafhamLayer.PageCount > 0;
            });

            AddAssert("gameplay start time used short loader lead-in", () =>
            {
                var mafhamLayer = loadedPlayer!.DrawableRuleset.ChildrenOfType<OsuModMafham.MafhamLayer>().Single();
                double expected = mafhamLayer.AppearTime - OsuModMafham.RETRY_PREPARE_TIME;
                return Math.Abs(loadedPlayer.DrawableRuleset.GameplayStartTime - expected) < 1;
            });
        }

        [Test]
        public void TestPlayerLoaderCancelMidPrebakeCleansUp()
        {
            PlayerLoader? loader = null;
            string tempDir = Path.Combine(Path.GetTempPath(), $"patchsu-mafham-cancel-{Guid.NewGuid():N}");

            AddStep("setup isolated storage and launch loader on long map", () =>
            {
                Directory.CreateDirectory(tempDir);
                OsuModMafham.SetDiskCacheStorageForTest(new NativeStorage(tempDir));
                OsuModMafham.ClearPictureCache();

                Beatmap.Value = CreateWorkingBeatmap(createLongBeatmap(300_000));
                SelectedMods.Value = new Mod[] { new OsuModMafham() };
                LoadScreen(loader = new PlayerLoader(() => new TestPlayer(false, false)));
            });

            AddUntilStep("wait for Generating Mafham layer status", () =>
                loader!.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == "Generating Mafham layer"));

            AddStep("exit loader mid-generation", () => loader!.Exit());
            AddUntilStep("wait for loader exited", () => !loader!.IsCurrentScreen());

            AddAssert("PictureCache stayed empty after cancel", () => OsuModMafham.PictureCache.Current, () => Is.Null);
            AddAssert("no .mhc or .tmp files written on cancel", () =>
            {
                string cacheDir = Path.Combine(tempDir, "patchsu-osu", "mafham-cache");
                return !Directory.Exists(cacheDir) || Directory.GetFiles(cacheDir).Length == 0;
            });

            AddStep("cleanup temp storage", () =>
            {
                OsuModMafham.SetDiskCacheStorageForTest(null);
                try { Directory.Delete(tempDir, recursive: true); }
                catch { }
            });
        }

        [Test]
        public void TestPlayerLoaderPrebakeMatchesFullHeightWithToolbarOffset()
        {
            Container? offsetContainer = null;
            OsuScreenStack? customStack = null;
            TestPlayer? loadedPlayer = null;

            AddStep("mount OsuGame-style ScreenOffsetContainer with 40px top toolbar padding", () =>
            {
                OsuModMafham.ClearPictureCache();
                Beatmap.Value = CreateWorkingBeatmap(createLongBeatmap(30_000));
                SelectedMods.Value = new Mod[] { new OsuModMafham() };

                Add(offsetContainer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Top = 40 },
                    Child = new ScalingContainer(ScalingMode.ExcludeOverlays)
                    {
                        RelativeSizeAxes = Axes.Both,
                        Child = customStack = new OsuScreenStack { RelativeSizeAxes = Axes.Both },
                    },
                });

                customStack.ScreenPushed += (_, newScreen) =>
                {
                    if (newScreen is Player)
                        offsetContainer.Padding = new MarginPadding { Top = 0 };
                };

                customStack.Push(new PlayerLoader(() => loadedPlayer = new TestPlayer(false, false)));
            });

            AddUntilStep("wait for player pushed after prebake", () => loadedPlayer?.IsCurrentScreen() == true);

            AddUntilStep("wait for all pages shown in player", () =>
            {
                var mafhamLayer = loadedPlayer!.DrawableRuleset.ChildrenOfType<OsuModMafham.MafhamLayer>().Single();
                return mafhamLayer.AllPagesShown;
            });

            AddAssert("all pages kept prebaked snapshots with 0 mismatch despite 40px toolbar offset", () =>
            {
                var mafhamLayer = loadedPlayer!.DrawableRuleset.ChildrenOfType<OsuModMafham.MafhamLayer>().Single();
                return mafhamLayer.SnapshotPageCount == mafhamLayer.PageCount && mafhamLayer.PageCount > 0;
            });

            AddStep("remove custom stack", () =>
            {
                if (offsetContainer != null)
                    Remove(offsetContainer, true);
            });
        }

        [Test]
        public void TestScopedActivePeriods()
        {
            var mafham = new OsuModMafham();
            mafham.SetSectionConfigs(
                new[] { new Period(9000, 15000) },
                new[] { 0.5f },
                new[] { true },
                new[] { false },
                new[] { false });

            var beatmap = new Beatmap
            {
                BeatmapInfo = { Difficulty = { ApproachRate = 9, CircleSize = 4, OverallDifficulty = 8 } },
                HitObjects = new List<HitObject>
                {
                    new HitCircle { StartTime = 1000, Position = new Vector2(100, 100), NewCombo = true },
                    new HitCircle { StartTime = 2000, Position = new Vector2(200, 100) },
                    new HitCircle { StartTime = 3000, Position = new Vector2(300, 100) },
                    new HitCircle { StartTime = 10000, Position = new Vector2(150, 200), NewCombo = true },
                    new HitCircle { StartTime = 12000, Position = new Vector2(250, 200) },
                    new HitCircle { StartTime = 14000, Position = new Vector2(350, 200) },
                    new HitCircle { StartTime = 20000, Position = new Vector2(200, 300), NewCombo = true },
                    new HitCircle { StartTime = 22000, Position = new Vector2(300, 300) },
                },
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            CreateModTest(new ModTestData
            {
                Mod = mafham,
                CreateBeatmap = () => beatmap,
                Autoplay = true,
                PassCondition = () => true,
            });

            AddUntilStep("wait for scoped layer pages shown", () => layer.AllPagesShown);

            AddAssert("appear time is right at section start", () => layer.AppearTime, () => Is.EqualTo(9000));
            AddAssert("only objects inside the period are frozen", () => layer.FrozenHitObjects.Select(h => h.StartTime).ToArray(),
                () => Is.EqualTo(new[] { 10000d, 12000d, 14000d }));
            AddAssert("gameplay start time was not extended for mid-map section", () => Player.DrawableRuleset.GameplayStartTime, () => Is.EqualTo(-1000));
            AddAssert("follow points container stays visible globally", () => ((osu.Game.Rulesets.Osu.UI.OsuPlayfield)Player.DrawableRuleset.Playfield).FollowPoints.Alpha, () => Is.EqualTo(1));
            AddAssert("follow points disabled only for Mafham period", () =>
            {
                var entries = ((osu.Game.Rulesets.Osu.UI.OsuPlayfield)Player.DrawableRuleset.Playfield).FollowPoints.Entries;
                var outside = entries.Single(e => e.Start.StartTime == 1000 && e.End?.StartTime == 2000);
                var inside = entries.Single(e => e.Start.StartTime == 10000 && e.End?.StartTime == 12000);
                var after = entries.Single(e => e.Start.StartTime == 20000 && e.End?.StartTime == 22000);
                return outside.LifetimeEnd > outside.LifetimeStart
                       && inside.LifetimeEnd == inside.LifetimeStart
                       && after.LifetimeEnd > after.LifetimeStart;
            });

            seekTo(1600);
            AddAssert("layer hidden before section start", () => layer.Alpha, () => Is.EqualTo(0));
            AddAssert("normal object outside section keeps DimUntilHittable and approach circle", () =>
            {
                var circle = Player.DrawableRuleset.Playfield.HitObjectContainer.AliveObjects.OfType<DrawableHitCircle>().Single(d => d.HitObject.StartTime == 2000);
                return circle.DimUntilHittable && circle.ApproachCircle.Alpha > 0;
            });

            seekTo(9500);
            AddAssert("layer fades in at section start", () => layer.Alpha, () => Is.EqualTo(1));
            AddAssert("first object in section has DimUntilHittable off and approach circle shown", () =>
            {
                var circle = Player.DrawableRuleset.Playfield.HitObjectContainer.AliveObjects.OfType<DrawableHitCircle>().Single(d => d.HitObject.StartTime == 10000);
                return !circle.DimUntilHittable && circle.ApproachCircle.Alpha > 0;
            });

            seekTo(11600);
            AddAssert("later object in section has DimUntilHittable off and approach circle hidden", () =>
            {
                var circle = Player.DrawableRuleset.Playfield.HitObjectContainer.AliveObjects.OfType<DrawableHitCircle>().Single(d => d.HitObject.StartTime == 12000);
                return !circle.DimUntilHittable && circle.ApproachCircle.Alpha == 0;
            });

            seekTo(19600);
            AddAssert("object after section restores DimUntilHittable and shrinking approach circle", () =>
            {
                var circle = Player.DrawableRuleset.Playfield.HitObjectContainer.AliveObjects.OfType<DrawableHitCircle>().Single(d => d.HitObject.StartTime == 20000);
                return circle.DimUntilHittable && circle.ApproachCircle.Alpha > 0 && circle.ApproachCircle.Scale.X > 2.0f;
            });
        }

        [Test]
        public void TestMultiplePeriodsPrebakeAndCacheTogether()
        {
            TestPlayer? loadedPlayer = null;

            AddStep("launch PlayerLoader with two disjoint Mafham periods", () =>
            {
                OsuModMafham.ClearPictureCache();

                var mafham = new OsuModMafham();
                mafham.SetSectionConfigs(
                    new[] { new Period(4000, 9000), new Period(14000, 19000) },
                    new[] { 0.5f, 0.8f },
                    new[] { true, false },
                    new[] { false, false },
                    new[] { false, false });

                Beatmap.Value = CreateWorkingBeatmap(createLongBeatmap(22_000));
                SelectedMods.Value = new Mod[] { mafham };
                LoadScreen(new PlayerLoader(() => loadedPlayer = new TestPlayer(false, false)));
            });

            AddUntilStep("wait for player pushed after multi-period prebake", () => loadedPlayer?.IsCurrentScreen() == true);

            AddUntilStep("both period layers shown with prebaked snapshots", () =>
            {
                var allLayers = loadedPlayer!.DrawableRuleset.ChildrenOfType<OsuModMafham.MafhamLayer>().ToList();
                return allLayers.Count == 2 && allLayers.All(l => l.AllPagesShown && l.SnapshotPageCount == l.PageCount && l.PageCount > 0);
            });

            AddAssert("each layer has its own section start appear time and brightness", () =>
            {
                var allLayers = loadedPlayer!.DrawableRuleset.ChildrenOfType<OsuModMafham.MafhamLayer>().OrderBy(l => l.AppearTime).ToList();
                return allLayers[0].AppearTime == 4000
                       && allLayers[1].AppearTime == 14000
                       && Math.Abs(allLayers[0].PictureColour.TopLeft.SRGB.R - 0.5f) < 0.02f
                       && Math.Abs(allLayers[1].PictureColour.TopLeft.SRGB.R - 0.8f) < 0.02f;
            });
        }

        private void seekTo(double target)
        {
            AddStep($"seek to {target}", () =>
            {
                Player.GameplayClockContainer.Stop();
                Player.Seek(target);
            });
            AddUntilStep("wait for seek", () => Math.Abs(time - target) < 1 && caughtUp);
        }

        private void checkFewLiveObjects() =>
            AddAssert("live drawables as without the mod", () => liveObjects.Count(), () => Is.LessThanOrEqualTo(20));

        /// <summary>
        /// A dense map: a circle every 100 ms, a short slider every fourth object (some with a repeat), a spinner now and then.
        /// </summary>
        private static Beatmap createLongBeatmap(double length)
        {
            var random = new Random(1234);
            var hitObjects = new List<HitObject>();

            double t = first_object_time;

            for (int i = 0; t < length; i++)
            {
                var position = new Vector2(random.Next(40, 472), random.Next(40, 344));
                bool newCombo = i % 8 == 0;

                if (i % 150 == 149)
                {
                    hitObjects.Add(new Spinner { StartTime = t, EndTime = t + 1500, Position = new Vector2(256, 192), NewCombo = true });
                    t += 2000;
                    continue;
                }

                if (i % 4 == 3)
                {
                    var end = Vector2.Clamp(position + new Vector2(random.Next(-60, 60), random.Next(-60, 60)), Vector2.Zero, new Vector2(512, 384)) - position;

                    hitObjects.Add(new Slider
                    {
                        StartTime = t,
                        Position = position,
                        NewCombo = newCombo,
                        Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, end }),
                        RepeatCount = i % 8 == 7 ? 1 : 0,
                    });

                    t += 400;
                    continue;
                }

                hitObjects.Add(new HitCircle { StartTime = t, Position = position, NewCombo = newCombo });
                t += 100;
            }

            var beatmap = new Beatmap
            {
                HitObjects = hitObjects,
                BeatmapInfo = { Difficulty = { ApproachRate = 9, CircleSize = 4, OverallDifficulty = 8 } },
            };

            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 300 });
            return beatmap;
        }
    }
}
