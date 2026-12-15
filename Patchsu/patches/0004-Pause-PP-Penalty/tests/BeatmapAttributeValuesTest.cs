//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu test (0004): Patchsu's BeatmapAttribute values don't shift upstream ones (saved skins store the number) and are listed last.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.Skinning.Components;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class BeatmapAttributeValuesTest
    {
        [Test]
        public void TestUpstreamValuesUnchanged()
        {
            Assert.That((int)BeatmapAttribute.CircleSize, Is.EqualTo(0));
            Assert.That((int)BeatmapAttribute.StarRating, Is.EqualTo(4));
            Assert.That((int)BeatmapAttribute.MaxPP, Is.EqualTo(13));
        }

        [Test]
        public void TestPatchsuValuesListedLast()
        {
            var patchsuValues = Enum.GetValues<BeatmapAttribute>().SkipWhile(v => (int)v <= (int)BeatmapAttribute.MaxPP).ToArray();

            Assert.That(patchsuValues, Does.Contain(BeatmapAttribute.PauseCount));
            Assert.That(patchsuValues.All(v => (int)v >= 1000), Is.True);
        }
    }
}
