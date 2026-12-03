// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    [TestFixture]
    public class OsuModStreamlineGroupsTest
    {
        // beat 500 ms, 1/4 = 125 ms
        private static OsuBeatmap map(params int[] runs)
        {
            var beatmap = new OsuBeatmap();
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            var objects = new List<OsuHitObject>();
            double time = 0;
            foreach (int run in runs)
            {
                for (int i = 0; i < run; i++)
                    objects.Add(new HitCircle { StartTime = time + i * 125, NewCombo = i == 0 });
                time += run * 125 + 1000;
            }

            beatmap.HitObjects = objects;
            return beatmap;
        }

        private static string pattern(OsuBeatmap before, OsuModHalfStream mod)
        {
            var times = before.HitObjects.Select(h => h.StartTime).ToList();
            mod.ApplyToBeatmap(before);
            var kept = before.HitObjects.Select(h => h.StartTime).ToHashSet();
            return string.Concat(times.Select(t => kept.Contains(t) ? 'x' : '_'));
        }

        [Test]
        public void TestTriplesWithSingleRest()
        {
            var mod = new OsuModHalfStream { BurstSize = { Value = 3 } };
            Assert.That(pattern(map(16), mod), Is.EqualTo("xxx_xxx_xxx_xxx_"));
        }

        [Test]
        public void TestBeatSkips()
        {
            var mod = new OsuModHalfStream { BurstSize = { Value = 2 }, BeatSkips = { Value = 2 } };
            Assert.That(pattern(map(12), mod), Is.EqualTo("xx__xx__xx__"));
        }

        [Test]
        public void TestShortRunsUntouched()
        {
            var mod = new OsuModHalfStream { BurstSize = { Value = 3 } };
            Assert.That(pattern(map(6), mod), Is.EqualTo("xxxxxx"));
        }

        [Test]
        public void TestAutoUsesMostCommonBurst()
        {
            var mod = new OsuModHalfStream();
            Assert.That(pattern(map(5, 5, 3, 12), mod), Is.EqualTo("xxxxx" + "xxxxx" + "xxx" + "xxxxx_xxxxx_"));
        }

        [Test]
        public void TestAutoFallsBackToTriples()
        {
            var mod = new OsuModHalfStream();
            Assert.That(pattern(map(8), mod), Is.EqualTo("xxx_xxx_"));
        }

        [Test]
        public void TestNewComboMovesToNextKeptNote()
        {
            var beatmap = map(8, 1);
            beatmap.HitObjects[3].NewCombo = true;
            beatmap.HitObjects[7].NewCombo = true;
            var mod = new OsuModHalfStream { BurstSize = { Value = 3 } };
            mod.ApplyToBeatmap(beatmap);

            Assert.That(beatmap.HitObjects.Select(h => h.NewCombo), Is.EqualTo(new[] { true, false, false, true, false, false, true }));
        }
        [Test]
        public void TestAutoTiePicksShorterBurst()
        {
            var mod = new OsuModHalfStream();
            Assert.That(pattern(map(5, 4, 10), mod), Is.EqualTo("xxxxx" + "xxxx" + "xxxx_xxxx_"));
        }

        [Test]
        public void TestLongCycleNeedsLongerRun()
        {
            var mod = new OsuModHalfStream { BurstSize = { Value = 6 } };
            Assert.That(pattern(map(7, 8), mod), Is.EqualTo("xxxxxxx" + "xxxxxx_x"));
        }

        [Test]
        public void TestDeathstreamBursts()
        {
            var mod = new OsuModHalfStream { BurstSize = { Value = 16 }, BeatSkips = { Value = 8 } };
            Assert.That(pattern(map(40), mod), Is.EqualTo(new string('x', 16) + new string('_', 8) + new string('x', 16)));
        }
    }
}
