//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0001a local test (not part of the patch): OsuIcon.FromTexture and IPatchsuOsuModProvider ordering/insertion.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Patchsu;

namespace osu.Game.Rulesets.Osu.Tests.NonVisual
{
    [TestFixture]
    public class PatchsuHooksTest
    {
        [Test]
        public void TestFromTextureEqualityAndFontName()
        {
            var a1 = OsuIcon.FromTexture(@"Mods/example-a");
            var a2 = OsuIcon.FromTexture(@"Mods/example-a");
            var b = OsuIcon.FromTexture(@"Mods/example-b");

            Assert.That(a1.Equals(a2), Is.True);
            Assert.That(a1.Equals(b), Is.False);
            Assert.That(a1.Equals(default(IconUsage)), Is.False);
            Assert.That(a1.Equals(OsuIcon.ModEasy), Is.False);
            Assert.That(a1.FontName, Is.EqualTo(@"Icons/Mods/example-a"));

            // Normalization: optional prefixes, backslashes and .png suffix map to the same IconUsage.
            Assert.That(OsuIcon.FromTexture(@"Icons/Mods/example-a.png"), Is.EqualTo(a1));
            Assert.That(OsuIcon.FromTexture(@"Textures\Icons\Mods\example-a.png"), Is.EqualTo(a1));
        }

        [Test]
        public void TestModProvidersEmptyReturnsBaseDirectly()
        {
            Mod[] baseMods = [new OsuModRandom(), new OsuModMirror()];
            var result = PatchsuOsuModProviders.Combine(ModType.Conversion, baseMods, Array.Empty<IPatchsuOsuModProvider>());

            Assert.That(result, Is.SameAs(baseMods));
        }

        [Test]
        public void TestModProvidersNoMatchingTypeReturnsBaseDirectly()
        {
            Mod[] baseMods = [new OsuModRelax()];
            var providers = new IPatchsuOsuModProvider[]
            {
                new StubProvider(500, conversionAppended: () => [new OsuModClassic()])
            };

            var result = PatchsuOsuModProviders.Combine(ModType.Automation, baseMods, providers);
            Assert.That(result, Is.SameAs(baseMods));
        }

        [Test]
        public void TestModProvidersInsertAfterAndAppendOrder()
        {
            Mod[] baseMods = [new OsuModDifficultyAdjust(), new OsuModRandom(), new OsuModMirror()];

            var providers = new IPatchsuOsuModProvider[]
            {
                new StubProvider(500, conversionAppended: () => [new OsuModClassic()]),
                new StubProvider(501, conversionInsertAfter: () => [(typeof(OsuModRandom), new OsuModTargetPractice())]),
            };

            var combined = PatchsuOsuModProviders.Combine(ModType.Conversion, baseMods, providers);
            var firstPass = combined.ToArray();
            var secondPass = combined.ToArray();

            Assert.That(firstPass.Select(m => m.GetType()).ToArray(), Is.EqualTo(new[]
            {
                typeof(OsuModDifficultyAdjust),
                typeof(OsuModRandom),
                typeof(OsuModTargetPractice),
                typeof(OsuModMirror),
                typeof(OsuModClassic),
            }));

            // Re-enumerating the returned sequence must return the same instances (matching Mod[] semantics).
            Assert.That(secondPass[2], Is.SameAs(firstPass[2]));
            Assert.That(secondPass[4], Is.SameAs(firstPass[4]));

            // Calling Combine again produces fresh mod instances.
            var nextCall = PatchsuOsuModProviders.Combine(ModType.Conversion, baseMods, providers).ToArray();
            Assert.That(nextCall[2], Is.Not.SameAs(firstPass[2]));
            Assert.That(nextCall[4], Is.Not.SameAs(firstPass[4]));
        }

        [Test]
        public void TestModProvidersMissingAnchorAppendsInsteadOfDropping()
        {
            Mod[] baseMods = [new OsuModMirror()];
            var providers = new IPatchsuOsuModProvider[]
            {
                new StubProvider(501, conversionInsertAfter: () => [(typeof(OsuModRandom), new OsuModTargetPractice())]),
            };

            var combined = PatchsuOsuModProviders.Combine(ModType.Conversion, baseMods, providers).ToArray();
            Assert.That(combined.Select(m => m.GetType()).ToArray(), Is.EqualTo(new[]
            {
                typeof(OsuModMirror),
                typeof(OsuModTargetPractice),
            }));
        }

        [Test]
        public void TestModProvidersInsertAfterMultiModInnerType()
        {
            Mod[] baseMods =
            [
                new OsuModHardRock(),
                new MultiMod(new OsuModDoubleTime(), new OsuModNightcore()),
                new OsuModStrictTracking(),
            ];
            var providers = new IPatchsuOsuModProvider[]
            {
                new StubProvider(501, conversionInsertAfter: () => [(typeof(OsuModDoubleTime), new OsuModTargetPractice())]),
            };

            var combined = PatchsuOsuModProviders.Combine(ModType.Conversion, baseMods, providers).ToArray();
            Assert.That(combined.Select(m => m.GetType()).ToArray(), Is.EqualTo(new[]
            {
                typeof(OsuModHardRock),
                typeof(MultiMod),
                typeof(OsuModTargetPractice),
                typeof(OsuModStrictTracking),
            }));
        }

        private sealed class StubProvider : IPatchsuOsuModProvider
        {
            private readonly Func<IEnumerable<Mod>>? conversionAppended;
            private readonly Func<IEnumerable<(Type, Mod)>>? conversionInsertAfter;

            public int Order { get; }

            public StubProvider(int order, Func<IEnumerable<Mod>>? conversionAppended = null, Func<IEnumerable<(Type, Mod)>>? conversionInsertAfter = null)
            {
                Order = order;
                this.conversionAppended = conversionAppended;
                this.conversionInsertAfter = conversionInsertAfter;
            }

            public IEnumerable<Mod> GetModsFor(ModType type) => type == ModType.Conversion && conversionAppended != null
                ? conversionAppended()
                : Array.Empty<Mod>();

            public IEnumerable<(Type AfterModType, Mod Mod)> GetModsInsertedAfter(ModType type) => type == ModType.Conversion && conversionInsertAfter != null
                ? conversionInsertAfter()
                : Array.Empty<(Type, Mod)>();
        }
    }
}
