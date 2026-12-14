// Patchsu 0012 local test (not part of the patch): mods forced through GimmickSection.Mods in gameplay.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.Osu.Tests.Mods;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Scoring;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests
{
    public partial class TestSceneGimmickExtraMods : OsuModTestScene
    {
        protected override bool AllowFail => allowFail;

        private bool allowFail = true;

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
