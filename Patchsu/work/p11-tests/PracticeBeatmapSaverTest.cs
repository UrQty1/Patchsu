// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Practice;
using osu.Game.Rulesets.Mods;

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
    }
}
