//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Collections.Generic;
using NUnit.Framework;
using osu.Framework.Lists;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Beatmaps.Timing;
using osu.Game.Practice;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class PracticeBeatmapSaverTest
    {
        [Test]
        public void TestDefaultNameOnePart()
        {
            var parts = new[] { new ModPractice.PracticePart(38_000, 53_400, 4) };
            Assert.That(PracticeBeatmapSaver.GetDefaultDifficultyName(@"Kizuna", parts, 100_000), Is.EqualTo(@"Kizuna 0:38–0:53 ×4"));
        }

        [Test]
        public void TestDefaultNameThreeParts()
        {
            var parts = new[]
            {
                new ModPractice.PracticePart(10_000, 20_000, 2),
                new ModPractice.PracticePart(30_000, 40_000, 3),
                new ModPractice.PracticePart(50_000, 60_000, 4),
            };

            Assert.That(PracticeBeatmapSaver.GetDefaultDifficultyName(@"Kizuna", parts, 174_000), Is.EqualTo(@"Kizuna 3 parts ×9 (2:54)"));
        }

        [Test]
        public void TestDefaultNameWithoutOriginalName()
        {
            var parts = new[] { new ModPractice.PracticePart(0, 15_000, 2) };
            Assert.That(PracticeBeatmapSaver.GetDefaultDifficultyName(string.Empty, parts, 30_000), Is.EqualTo(@"0:00–0:15 ×2"));
        }

        [Test]
        public void TestTagMatchIsExact()
        {
            Assert.That(PracticeBeatmapSaver.HasTag(@"jumps patchsu-practice:1234", @"patchsu-practice:1234"), Is.True);
            Assert.That(PracticeBeatmapSaver.HasTag(@"jumps patchsu-practice:12345", @"patchsu-practice:1234"), Is.False);
        }

        [Test]
        public void TestShiftBeatmapTimestampsPreservesBeatPhaseAndControlPoints()
        {
            var cpi = new LegacyControlPointInfo();
            cpi.Add(500, new TimingControlPoint { BeatLength = 400, TimeSignature = TimeSignature.SimpleQuadruple, OmitFirstBarLine = true });
            cpi.Add(120_000, new TimingControlPoint { BeatLength = 300 });
            cpi.Add(50_000, new EffectControlPoint { KiaiMode = true });
            cpi.Add(120_000, new EffectControlPoint { KiaiMode = false });
            cpi.Add(60_000, new DifficultyControlPoint { SliderVelocity = 1.5 });
            cpi.Add(65_000, new SampleControlPoint { SampleBank = @"soft", SampleVolume = 70 });

            var circle = new HitCircle { StartTime = 120_000, Position = new Vector2(100, 100) };
            var slider = new Slider
            {
                StartTime = 121_000,
                Position = new Vector2(150, 150),
                Path = new SliderPath(new[]
                {
                    new PathControlPoint(Vector2.Zero),
                    new PathControlPoint(new Vector2(200, 0)),
                }),
            };
            var spinner = new Spinner { StartTime = 125_000, Duration = 2_000 };

            var beatmap = new OsuBeatmap
            {
                ControlPointInfo = cpi,
                AudioLeadIn = 2_500,
                Breaks = new SortedList<BreakPeriod>(Comparer<BreakPeriod>.Default)
                {
                    new BreakPeriod(122_000, 124_000),
                },
                HitObjects = new List<OsuHitObject> { circle, slider, spinner },
            };

            foreach (var obj in beatmap.HitObjects)
                obj.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);

            double origSliderEnd = slider.EndTime;
            double origHeadStart = slider.HeadCircle.StartTime;
            double origTailStart = slider.TailCircle.StartTime;

            PracticeBeatmapSaver.ShiftBeatmapTimestamps(beatmap, 105_000);

            // 500 + 65 * 1600 (measure length) - 105_000 = -500 (exact beat and measure phase).
            Assert.That(beatmap.ControlPointInfo.TimingPoints.Count, Is.EqualTo(2));
            Assert.That(beatmap.ControlPointInfo.TimingPoints[0].Time, Is.EqualTo(-500).Within(0.001));
            Assert.That(beatmap.ControlPointInfo.TimingPoints[0].BeatLength, Is.EqualTo(400).Within(0.001));
            Assert.That(beatmap.ControlPointInfo.TimingPoints[0].OmitFirstBarLine, Is.False);
            Assert.That(beatmap.ControlPointInfo.TimingPoints[1].Time, Is.EqualTo(15_000).Within(0.001));
            Assert.That(beatmap.ControlPointInfo.TimingPoints[1].BeatLength, Is.EqualTo(300).Within(0.001));

            // Active effect, difficulty, and sample points at 105_000 remain active from t = 0 until 15_000.
            Assert.That(beatmap.ControlPointInfo.EffectPointAt(0).KiaiMode, Is.True);
            Assert.That(beatmap.ControlPointInfo.EffectPointAt(15_000).KiaiMode, Is.False);

            var legacy = (LegacyControlPointInfo)beatmap.ControlPointInfo;
            Assert.That(legacy.DifficultyPointAt(0).SliderVelocity, Is.EqualTo(1.5).Within(0.001));
            Assert.That(legacy.SamplePointAt(0).SampleBank, Is.EqualTo(@"soft"));
            Assert.That(legacy.SamplePointAt(0).SampleVolume, Is.EqualTo(70));

            // Hit objects, nested hit objects, spinner duration, breaks, and AudioLeadIn.
            Assert.That(circle.StartTime, Is.EqualTo(15_000).Within(0.001));
            Assert.That(slider.StartTime, Is.EqualTo(16_000).Within(0.001));
            Assert.That(slider.EndTime, Is.EqualTo(origSliderEnd - 105_000).Within(0.001));
            Assert.That(slider.HeadCircle.StartTime, Is.EqualTo(origHeadStart - 105_000).Within(0.001));
            Assert.That(slider.TailCircle.StartTime, Is.EqualTo(origTailStart - 105_000).Within(0.001));
            Assert.That(spinner.StartTime, Is.EqualTo(20_000).Within(0.001));
            Assert.That(spinner.EndTime, Is.EqualTo(22_000).Within(0.001));
            Assert.That(beatmap.Breaks[0].StartTime, Is.EqualTo(17_000).Within(0.001));
            Assert.That(beatmap.Breaks[0].EndTime, Is.EqualTo(19_000).Within(0.001));
            Assert.That(beatmap.AudioLeadIn, Is.EqualTo(0));
        }
    }
}
