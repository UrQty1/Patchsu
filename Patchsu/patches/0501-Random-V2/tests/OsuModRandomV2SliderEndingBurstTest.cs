// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    [TestFixture]
    public class OsuModRandomV2SliderEndingBurstTest
    {
        private const double beat_length = 400; // 150 BPM -> 1/2 jump = 200ms, 1/4 rapid = 100ms

        [TestCase(0, 1.0f, Description = "Jump patterns only, no burst patterns")]
        [TestCase(1 << 10, 1.0f, Description = "Jump + Triangle burst patterns")]
        [TestCase(1 << 7, 1.4f, Description = "Jump + Zigzag burst patterns with 1.4x burst spacing")]
        public void TestTripleEndingInSliderStaysTogether(int burstPatterns, float burstSpacing)
        {
            var pathPts = new List<Vector2>();

            for (int seed = 1; seed <= 12; seed++)
            {
                var beatmap = createJumpThenTripleEndingInSlider();
                var mod = new OsuModRandomV2
                {
                    Seed = { Value = seed },
                    CustomAngle = { Value = true },
                    Angle = { Value = OsuModRandomV2.AngleEnum.Custom },
                    JumpPatterns = { Value = 1 << 11 }, // Square
                    BurstPatterns = { Value = burstPatterns },
                    BurstDistanceMultiplier = { Value = burstSpacing },
                };

                mod.ApplyToBeatmap(beatmap);

                // Indices: 0..3 = 4-note jump run; 4 = burst circle 1; 5 = burst circle 2; 6 = burst ending slider
                var c1 = beatmap.HitObjects[4];
                var c2 = beatmap.HitObjects[5];
                var slider = (Slider)beatmap.HitObjects[6];

                float step1 = Vector2.Distance(c1.Position, c2.Position);
                float step2 = Vector2.Distance(c2.Position, slider.Position);

                // Original burst spacing is 30px; even with 1.4x burst spacing and pattern scaling, it must stay a burst step, not a jump.
                float maxExpected = 30f * burstSpacing * 2.2f + 15f;
                Assert.That(step1, Is.LessThan(maxExpected), $"seed {seed}: c1->c2 stretched to {step1:F1}");
                Assert.That(step2, Is.LessThan(maxExpected), $"seed {seed}: c2->slider stretched to {step2:F1} (slider separated from triple)");

                assertSliderInBounds(slider, pathPts, $"seed {seed}");
            }
        }

        [Test]
        public void TestDoubleEndingInSliderCarriedWithJumpExit()
        {
            var pathPts = new List<Vector2>();

            for (int seed = 1; seed <= 12; seed++)
            {
                var beatmap = createJumpThenDoubleEndingInSlider();
                var mod = new OsuModRandomV2
                {
                    Seed = { Value = seed },
                    CustomAngle = { Value = true },
                    Angle = { Value = OsuModRandomV2.AngleEnum.Custom },
                    JumpPatterns = { Value = 1 << 11 }, // Square
                };

                mod.ApplyToBeatmap(beatmap);

                // Indices: 0..3 = 4-note jump run (exit at 3); 4 = 1/4 trailing slider right after 3
                var exitCircle = beatmap.HitObjects[3];
                var slider = (Slider)beatmap.HitObjects[4];

                float gap = Vector2.Distance(exitCircle.Position, slider.Position);
                Assert.That(gap, Is.LessThan(85f), $"seed {seed}: trailing 1/4 slider separated from jump exit ({gap:F1}px)");
                assertSliderInBounds(slider, pathPts, $"seed {seed}");
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestStreamEndingInSliderStaysTogether(bool literalStreams)
        {
            var pathPts = new List<Vector2>();

            for (int seed = 1; seed <= 10; seed++)
            {
                var beatmap = createStreamEndingInSlider();
                var mod = new OsuModRandomV2
                {
                    Seed = { Value = seed },
                    CustomAngle = { Value = true },
                    Angle = { Value = OsuModRandomV2.AngleEnum.Custom },
                    StreamPatterns = { Value = 1 << 8 }, // Arc
                    LiteralStreamPatterns = { Value = literalStreams },
                };

                mod.ApplyToBeatmap(beatmap);

                // Indices: 0..5 = 6 circles, 6 = ending slider (7-note stream)
                var lastCircle = beatmap.HitObjects[5];
                var slider = (Slider)beatmap.HitObjects[6];

                float gap = Vector2.Distance(lastCircle.Position, slider.Position);
                float maxExpected = literalStreams ? 120f : 65f;
                Assert.That(gap, Is.LessThan(maxExpected), $"seed {seed} (literal={literalStreams}): stream ending slider separated ({gap:F1}px)");
                assertSliderInBounds(slider, pathPts, $"seed {seed}");
            }
        }

        private static OsuBeatmap createJumpThenTripleEndingInSlider()
        {
            var beatmap = createBaseBeatmap();
            double t = 1000;

            // 4-note jump run at 1/2 beat (200ms) spacing, 160px jumps
            beatmap.HitObjects.Add(circle(t, new Vector2(100, 100)));
            beatmap.HitObjects.Add(circle(t += 200, new Vector2(260, 100)));
            beatmap.HitObjects.Add(circle(t += 200, new Vector2(260, 260)));
            beatmap.HitObjects.Add(circle(t += 200, new Vector2(100, 260)));

            // 1/2 beat jump into a 1/4 triple ending with a slider: [circle, circle, slider]
            beatmap.HitObjects.Add(circle(t += 200, new Vector2(260, 200)));
            beatmap.HitObjects.Add(circle(t += 100, new Vector2(290, 200)));
            beatmap.HitObjects.Add(linearSlider(t += 100, new Vector2(320, 200), new Vector2(60, 0)));

            // Follow-up jump run
            beatmap.HitObjects.Add(circle(t += 400, new Vector2(150, 150)));
            beatmap.HitObjects.Add(circle(t += 200, new Vector2(350, 150)));
            beatmap.HitObjects.Add(circle(t += 200, new Vector2(350, 300)));
            beatmap.HitObjects.Add(circle(t += 200, new Vector2(150, 300)));

            applyDefaults(beatmap);
            return beatmap;
        }

        private static OsuBeatmap createJumpThenDoubleEndingInSlider()
        {
            var beatmap = createBaseBeatmap();
            double t = 1000;

            // 4-note jump run ending on circle 3, followed 1/4 beat later by a slider
            beatmap.HitObjects.Add(circle(t, new Vector2(100, 100)));
            beatmap.HitObjects.Add(circle(t += 200, new Vector2(260, 100)));
            beatmap.HitObjects.Add(circle(t += 200, new Vector2(260, 260)));
            beatmap.HitObjects.Add(circle(t += 200, new Vector2(100, 260)));
            beatmap.HitObjects.Add(linearSlider(t += 100, new Vector2(130, 260), new Vector2(60, 0)));

            beatmap.HitObjects.Add(circle(t += 400, new Vector2(300, 180)));

            applyDefaults(beatmap);
            return beatmap;
        }

        private static OsuBeatmap createStreamEndingInSlider()
        {
            var beatmap = createBaseBeatmap();
            double t = 1000;

            for (int i = 0; i < 6; i++)
                beatmap.HitObjects.Add(circle(t + i * 100, new Vector2(120 + i * 30, 192)));

            beatmap.HitObjects.Add(linearSlider(t + 6 * 100, new Vector2(300, 192), new Vector2(55, 0)));
            beatmap.HitObjects.Add(circle(t + 1000, new Vector2(200, 120)));

            applyDefaults(beatmap);
            return beatmap;
        }

        private static OsuBeatmap createBaseBeatmap()
        {
            var beatmap = new OsuBeatmap
            {
                Difficulty = new BeatmapDifficulty
                {
                    CircleSize = 4,
                    SliderMultiplier = 1.4,
                    SliderTickRate = 1,
                }
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = beat_length });
            return beatmap;
        }

        private static HitCircle circle(double time, Vector2 pos) => new HitCircle { StartTime = time, Position = pos };

        private static Slider linearSlider(double time, Vector2 pos, Vector2 delta)
        {
            return new Slider
            {
                StartTime = time,
                Position = pos,
                Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, delta }, delta.Length)
            };
        }

        private static void applyDefaults(OsuBeatmap beatmap)
        {
            foreach (var obj in beatmap.HitObjects)
                obj.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);
        }

        private static void assertSliderInBounds(Slider slider, List<Vector2> pathPts, string label)
        {
            slider.Path.GetPathToProgress(pathPts, 0, 1);
            foreach (var pt in pathPts)
            {
                Vector2 w = slider.Position + pt;
                Assert.That(w.X, Is.InRange(-0.5f, 512.5f), $"{label}: slider body X out of bounds ({w.X:F1})");
                Assert.That(w.Y, Is.InRange(-0.5f, 384.5f), $"{label}: slider body Y out of bounds ({w.Y:F1})");
            }
        }
    }
}
