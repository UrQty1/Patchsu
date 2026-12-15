//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0012 local test (not part of the patch): mods forced through GimmickSection.Mods in gameplay.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Replays;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.Osu.Tests.Mods;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.Osu.UI.Cursor;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Screens.Edit;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests
{
    public partial class TestSceneGimmickExtraMods : OsuModTestScene
    {
        protected override bool AllowFail => allowFail;

        private bool allowFail;
        private bool legacyReplay;

        [SetUp]
        public void ResetFlags()
        {
            allowFail = true;
            legacyReplay = false;
        }

        /// <summary>
        /// Circles every 500 ms from 1000 to 6000, with a section from <paramref name="start"/> to <paramref name="end"/> forcing <paramref name="forced"/>.
        /// </summary>
        private static Beatmap circles(double start, double end, params Mod[] forced)
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
                Gimmicks = GimmickExtraModsTest.Gimmicks(GimmickExtraModsTest.Section(start, end, forced)),
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            for (double t = 1000; t <= 6000; t += 500)
                beatmap.HitObjects.Add(new HitCircle { StartTime = t, Position = new Vector2(256, 192) });

            return beatmap;
        }

        [Test]
        public void TestSpunOutOnlyInSection()
        {
            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = false,
                CreateBeatmap = () =>
                {
                    var beatmap = new Beatmap
                    {
                        BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
                        Gimmicks = GimmickExtraModsTest.Gimmicks(GimmickExtraModsTest.Section(500, 3500, new OsuModSpunOut())),
                        HitObjects =
                        {
                            new Spinner { StartTime = 1000, Duration = 2000, Position = new Vector2(256, 192) },
                            new Spinner { StartTime = 4000, Duration = 2000, Position = new Vector2(256, 192) },
                        },
                    };
                    beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
                    return beatmap;
                },
                PassCondition = () => Player.ScoreProcessor.HasCompleted.Value
                                      && Player.ScoreProcessor.Statistics.GetValueOrDefault(HitResult.Great) == 1
                                      && Player.ScoreProcessor.Statistics.GetValueOrDefault(HitResult.Miss) == 1,
            });
        }

        [Test]
        public void TestRelaxGivesClicksBackAfterSection()
        {
            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = false,
                CreateBeatmap = () => circles(500, 3500, new OsuModRelax()),
                PassCondition = () => true,
            });

            AddUntilStep("clicks blocked in section", () => Player.GameplayClockContainer.CurrentTime is > 1000 and < 3000 && input()?.AllowGameplayInputs == false);
            AddUntilStep("clicks allowed after", () => Player.GameplayClockContainer.CurrentTime > 4000 && input()?.AllowGameplayInputs == true);
        }

        [Test]
        public void TestRelaxHitsOnlyInSection()
        {
            legacyReplay = true;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = false,
                CreateBeatmap = () => new Beatmap
                {
                    BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
                    Gimmicks = GimmickExtraModsTest.Gimmicks(GimmickExtraModsTest.Section(500, 1500, new OsuModRelax())),
                    HitObjects =
                    {
                        new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) },
                        new HitCircle { StartTime = 2000, Position = new Vector2(300, 100) },
                    },
                },
                // an osu!stable replay without presses: Relax clicks the first circle only.
                ReplayFrames = new List<ReplayFrame>
                {
                    new OsuReplayFrame(0, new Vector2(100, 100)),
                    new OsuReplayFrame(1200, new Vector2(100, 100)),
                    new OsuReplayFrame(1500, new Vector2(300, 100)),
                    new OsuReplayFrame(2500, new Vector2(300, 100)),
                },
                PassCondition = () => Player.ScoreProcessor.HasCompleted.Value
                                      && Player.ScoreProcessor.Statistics.GetValueOrDefault(HitResult.Great) == 1
                                      && Player.ScoreProcessor.Statistics.GetValueOrDefault(HitResult.Miss) == 1,
            });
        }

        [Test]
        public void TestAutopilotOnlyInSection()
        {
            allowFail = false;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = false,
                CreateBeatmap = () =>
                {
                    var beatmap = circles(500, 3500, new OsuModAutopilot());
                    for (int i = 0; i < beatmap.HitObjects.Count; i++)
                        ((HitCircle)beatmap.HitObjects[i]).Position = i % 2 == 0 ? new Vector2(100, 100) : new Vector2(400, 300);
                    return beatmap;
                },
                PassCondition = () => true,
            });

            bool followed = false, offPath = false;

            // gameplay time jumps a lot between test frames, so check the cursor is on Autopilot's way between the circles rather than on them.
            AddUntilStep("watch cursor", () =>
            {
                double time = Player.GameplayClockContainer.CurrentTime;

                if (time is > 1000 and < 3400 && input() is OsuInputManager manager)
                {
                    var position = Player.DrawableRuleset.Playfield.ToLocalSpace(manager.CurrentState.Mouse.Position);
                    bool onPath = distanceToSegment(position, new Vector2(100, 100), new Vector2(400, 300)) < 5;

                    followed |= onPath && !manager.AllowUserCursorMovement;
                    offPath |= !onPath;
                }

                return time > 3600;
            });
            AddAssert("cursor followed the circles in section", () => followed && !offPath);
            AddUntilStep("cursor given back after", () => Player.GameplayClockContainer.CurrentTime > 4000 && input()?.AllowUserCursorMovement == true);
        }

        [Test]
        public void TestBlindsOnlyInSection()
        {
            allowFail = false;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = true,
                CreateBeatmap = () => circles(500, 3500, new OsuModBlinds()),
                PassCondition = () => true,
            });

            AddUntilStep("blinds shown in section", () => Player.GameplayClockContainer.CurrentTime is > 1000 and < 3000 && blinds()?.Alpha == 1);
            AddUntilStep("blinds gone after", () => Player.GameplayClockContainer.CurrentTime > 3800 && blinds()?.Alpha == 0);

            OsuModBlinds.DrawableOsuBlinds? blinds() => Player.DrawableRuleset.Overlays.OfType<OsuModBlinds.DrawableOsuBlinds>().SingleOrDefault();
        }

        [Test]
        public void TestBarrelRollOnlyInSection()
        {
            allowFail = false;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = true,
                CreateBeatmap = () => circles(500, 3500, new OsuModBarrelRoll { SpinSpeed = { Value = 12 } }),
                PassCondition = () => true,
            });

            AddUntilStep("rolling in section", () => Player.GameplayClockContainer.CurrentTime is > 1000 and < 3000 && System.Math.Abs(container().Rotation) > 10 && container().Scale.X < 1);
            AddUntilStep("upright after", () => Player.GameplayClockContainer.CurrentTime > 3800 && container().Rotation == 0 && container().Scale.X == 1);

            Drawable container() => Player.DrawableRuleset.PlayfieldAdjustmentContainer;
        }

        [Test]
        public void TestNoScopeOnlyInSection()
        {
            allowFail = false;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = true,
                CreateBeatmap = () => circles(500, 3500, new OsuModNoScope { HiddenComboCount = { Value = 0 } }),
                PassCondition = () => true,
            });

            AddUntilStep("cursor hidden in section", () => Player.GameplayClockContainer.CurrentTime is > 1000 and < 3000 && cursor().Alpha < 0.01f);
            AddUntilStep("cursor back after", () => Player.GameplayClockContainer.CurrentTime > 3800 && cursor().Alpha == 1);

            Drawable cursor() => ((OsuPlayfield)Player.DrawableRuleset.Playfield).Cursor!;
        }

        [Test]
        public void TestBloomOnlyInSection()
        {
            allowFail = false;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = true,
                CreateBeatmap = () => circles(500, 3500, new OsuModBloom { MaxSizeComboCount = { Value = 5 } }),
                PassCondition = () => true,
            });

            AddUntilStep("cursor bloomed in section", () => Player.GameplayClockContainer.CurrentTime is > 1500 and < 3000 && scale() > 1.5f);
            AddUntilStep("cursor normal size after", () => Player.GameplayClockContainer.CurrentTime > 3800 && scale() == 1);

            float scale() => ((OsuCursor)((OsuPlayfield)Player.DrawableRuleset.Playfield).Cursor!.ActiveCursor).ModScaleAdjust.Value;
        }

        [Test]
        public void TestMovingModOnlyInSection([Values("MG", "RP", "DP")] string acronym)
        {
            bool movedInside = false, movedOutside = false;
            allowFail = false;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = false,
                // the cursor away from the circles, which Magnetised and Repel move them by.
                ReplayFrames = new List<ReplayFrame> { new OsuReplayFrame(0, new Vector2(50, 50)) },
                CreateBeatmap = () => circles(0, 3000, new OsuRuleset().CreateModFromAcronym(acronym)!),
                PassCondition = () => true,
            });

            var seen = new HashSet<HitObject>();

            AddUntilStep("watch circles", () =>
            {
                foreach (var d in Player.DrawableRuleset.Playfield.HitObjectContainer.AliveObjects.OfType<DrawableHitCircle>())
                {
                    // a pooled circle keeps the mod's change of its previous object until the next frame, like with the mod selected.
                    if (seen.Add(d.HitObject))
                        continue;

                    bool moved = Vector2.Distance(d.Position, d.HitObject.StackedPosition) > 1 || Vector2.Distance(d.Scale, Vector2.One) > 0.01f;

                    if (d.HitObject.StartTime <= 3000)
                        movedInside |= moved;
                    else
                        movedOutside |= moved;
                }

                return Player.ScoreProcessor.HasCompleted.Value;
            });

            AddAssert("moved inside", () => movedInside);
            AddAssert("not moved outside", () => !movedOutside);
            AddAssert("follow points back", () => ((OsuPlayfield)Player.DrawableRuleset.Playfield).FollowPoints.Alpha == 1);
        }

        [Test]
        public void TestApproachDifferentOnlyInSection()
        {
            float insideScale = 0, outsideScale = 0;
            allowFail = false;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = true,
                CreateBeatmap = () => circles(0, 3000, new OsuModApproachDifferent { Scale = { Value = 10 }, Style = { Value = OsuModApproachDifferent.AnimationStyle.Linear } }),
                PassCondition = () => true,
            });

            AddUntilStep("watch approach circles", () =>
            {
                foreach (var d in Player.DrawableRuleset.Playfield.HitObjectContainer.AliveObjects.OfType<DrawableHitCircle>())
                {
                    if (d.HitObject.StartTime <= 3000)
                        insideScale = System.Math.Max(insideScale, d.ApproachCircle.Scale.X);
                    else
                        outsideScale = System.Math.Max(outsideScale, d.ApproachCircle.Scale.X);
                }

                return Player.ScoreProcessor.HasCompleted.Value;
            });

            // the largest seen: Approach Different's starts at 10, lazer's at 4.
            AddAssert("bigger inside", () => insideScale > 6);
            AddAssert("lazer's outside", () => outsideScale is > 1 and <= 4.001f);
        }

        [Test]
        public void TestSynesthesiaOnlyInSection()
        {
            bool colouredInside = true, colouredOutside = false;
            allowFail = false;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = true,
                CreateBeatmap = () => circles(0, 3000, new OsuModSynesthesia()),
                PassCondition = () => true,
            });

            AddUntilStep("watch colours", () =>
            {
                var timingColour = BindableBeatDivisor.GetColourFor(1, new OsuColour());

                foreach (var d in Player.DrawableRuleset.Playfield.HitObjectContainer.AliveObjects.OfType<DrawableHitCircle>())
                {
                    bool coloured = d.AccentColour.Value == timingColour;

                    if (d.HitObject.StartTime <= 3000)
                        colouredInside &= coloured;
                    else
                        colouredOutside |= coloured;
                }

                return Player.ScoreProcessor.HasCompleted.Value;
            });

            AddAssert("timing colours inside", () => colouredInside);
            AddAssert("combo colours outside", () => !colouredOutside);
        }

        [Test]
        public void TestMutedOnlyInSection()
        {
            double insideVolume = 1, outsideVolume = 0;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = true,
                CreateBeatmap = () => circles(0, 3000, new OsuModMuted { MuteComboCount = { Value = 0 } }),
                PassCondition = () => true,
            });

            AddUntilStep("watch volume", () =>
            {
                double time = Player.GameplayClockContainer.CurrentTime;
                double volume = Player.GameplayClockContainer.AdjustmentsFromMods.AggregateVolume.Value;

                if (time > 1000 && time < 2800)
                    insideVolume = System.Math.Min(insideVolume, volume);
                else if (time > 3200)
                    outsideVolume = System.Math.Max(outsideVolume, volume);

                return Player.ScoreProcessor.HasCompleted.Value;
            });

            AddAssert("track muted inside", () => insideVolume < 0.1);
            AddAssert("track back outside", () => outsideVolume == 1);
            AddAssert("metronome added", () => Player.DrawableRuleset.FrameStableComponents.OfType<MetronomeBeat>().Count() == 1);
        }

        [Test]
        public void TestBubblesOnlyInSection()
        {
            bool judgementsInside = true, judgementsOutside = false;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = true,
                CreateBeatmap = () => circles(0, 3000, new OsuModBubbles()),
                PassCondition = () => true,
            });

            AddUntilStep("watch judgements", () =>
            {
                double time = Player.GameplayClockContainer.CurrentTime;
                bool display = Player.DrawableRuleset.Playfield.DisplayJudgements.Value;

                if (time > 1000 && time < 2900)
                    judgementsInside &= display;
                else if (time > 3100)
                    judgementsOutside |= display;

                return Player.ScoreProcessor.HasCompleted.Value;
            });

            AddAssert("no judgements inside", () => !judgementsInside);
            AddAssert("judgements outside", () => judgementsOutside);
            AddAssert("bubbles only for objects inside", () => Player.DrawableRuleset.Overlays.OfType<PlayfieldAdjustmentContainer>().Last().Children.Count == 5);
        }

        [Test]
        public void TestAdaptiveSpeedOnlyInSection()
        {
            double insideRate = 0, outsideRate = 0;
            allowFail = false;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = false,
                ReplayFrames = new List<ReplayFrame> { new OsuReplayFrame(0, new Vector2(256, 192)) },
                CreateBeatmap = () => circles(0, 3000, new ModAdaptiveSpeed { InitialRate = { Value = 1.5 } }),
                PassCondition = () => true,
            });

            AddUntilStep("watch rate", () =>
            {
                double time = Player.GameplayClockContainer.CurrentTime;
                var adjustments = Player.GameplayClockContainer.AdjustmentsFromMods;
                double rate = adjustments.AggregateFrequency.Value * adjustments.AggregateTempo.Value;

                if (time > 500 && time < 1000)
                    insideRate = System.Math.Max(insideRate, rate);
                else if (time > 3500)
                    outsideRate = System.Math.Max(outsideRate, rate);

                return Player.ScoreProcessor.HasCompleted.Value;
            });

            AddAssert("faster inside", () => insideRate > 1.4);
            AddAssert("own speed outside", () => outsideRate, () => Is.EqualTo(1).Within(0.01));
        }

        [Test]
        public void TestNoFailOnlyInSection()
        {
            double failTime = -1;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = false,
                CreateBeatmap = () =>
                {
                    var beatmap = new Beatmap
                    {
                        BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
                        Gimmicks = GimmickExtraModsTest.Gimmicks(GimmickExtraModsTest.Section(0, 3500, new OsuModNoFail())),
                        Difficulty = { DrainRate = 10 },
                    };

                    for (double t = 500; t <= 6000; t += 250)
                        beatmap.HitObjects.Add(new HitCircle { StartTime = t, Position = new Vector2(256, 192) });

                    return beatmap;
                },
                PassCondition = () => true,
            });

            AddUntilStep("wait for fail", () =>
            {
                if (failTime < 0 && Player.HealthProcessor.HasFailed)
                    failTime = Player.GameplayClockContainer.CurrentTime;
                return failTime > 0;
            });
            AddAssert("failed after the section", () => failTime > 3500);
        }

        [Test]
        public void TestNoMissFailsWith([Values] bool classic)
        {
            CreateModTest(new ModTestData
            {
                // Classic's classic health brings its own health processor, which doesn't know the map's rules.
                Mods = classic ? new List<Mod> { new OsuModClassic() } : new List<Mod>(),
                Autoplay = false,
                CreateBeatmap = () =>
                {
                    var beatmap = circles(500, 3500);
                    beatmap.Gimmicks!.Sections[0].NoMiss = true;
                    return beatmap;
                },
                PassCondition = () => Player.HealthProcessor.HasFailed && Player.GameplayClockContainer.CurrentTime < 3500,
            });
        }

        private static float distanceToSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            float t = System.Math.Clamp(Vector2.Dot(point - a, b - a) / (b - a).LengthSquared, 0, 1);
            return Vector2.Distance(point, a + t * (b - a));
        }

        private OsuInputManager? input() => (Player.DrawableRuleset as DrawableOsuRuleset)?.KeyBindingInputManager;

        protected override TestPlayer CreateModPlayer(Ruleset ruleset)
            => legacyReplay ? new LegacyReplayPlayer(CurrentTestData, AllowFail) : base.CreateModPlayer(ruleset);

        private partial class LegacyReplayPlayer : ModTestPlayer
        {
            private readonly ModTestData data;

            public LegacyReplayPlayer(ModTestData data, bool allowFail)
                : base(data, allowFail)
            {
                this.data = data;
            }

            protected override void PrepareReplay()
            {
                DrawableRuleset?.SetReplayScore(new Score
                {
                    Replay = new Replay { Frames = data.ReplayFrames! },
                    ScoreInfo = new ScoreInfo { User = new APIUser { Username = @"Test" }, IsLegacyScore = true },
                });

                DrawableRuleset?.SetRecordTarget(Score);
            }
        }

        [Test]
        public void TestVisibilityModOnlyInSection([Values("TR", "WG", "SI", "GR", "DF")] string acronym)
        {
            bool changedInside = false, changedOutside = false;
            allowFail = false;

            CreateModTest(new ModTestData
            {
                Mods = new List<Mod>(),
                Autoplay = false,
                // a replay rather than Autoplay (which Wiggle can't be forced with), so the test doesn't run in real time.
                ReplayFrames = new List<ReplayFrame> { new OsuReplayFrame(0, new Vector2(256, 192)) },
                CreateBeatmap = () => circles(0, 3000, new OsuRuleset().CreateModFromAcronym(acronym)!),
                PassCondition = () => true,
            });

            AddUntilStep("watch circles", () =>
            {
                foreach (var d in Player.DrawableRuleset.Playfield.HitObjectContainer.AliveObjects.OfType<DrawableHitCircle>())
                {
                    // compare while approaching, before the hit animation.
                    if (d.HitObject.StartTime - Player.GameplayClockContainer.CurrentTime < 100)
                        continue;

                    bool changed = Vector2.Distance(d.Position, d.HitObject.StackedPosition) > 1
                                   || Vector2.Distance(d.Scale, Vector2.One) > 0.01f
                                   || Vector2.Distance(d.CirclePiece.Scale, Vector2.One) > 0.01f
                                   || System.Math.Abs(d.Rotation) > 1 || System.Math.Abs(d.CirclePiece.Rotation) > 1;

                    if (d.HitObject.StartTime <= 3000)
                        changedInside |= changed;
                    else
                        changedOutside |= changed;
                }

                return Player.ScoreProcessor.HasCompleted.Value;
            });

            AddAssert("changed inside", () => changedInside);
            AddAssert("unchanged outside", () => !changedOutside);
        }
    }
}
