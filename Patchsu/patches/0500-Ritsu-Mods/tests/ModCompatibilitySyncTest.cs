//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu local test (not part of any patch): symmetric mod compatibility across 0001a, 0008, 0500, 0501, 0502.
// Copy into osu.Game.Rulesets.Osu.Tests/Mods and run `dotnet test --filter ModCompatibilitySyncTest`.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    [TestFixture]
    [NonParallelizable]
    public class ModCompatibilitySyncTest
    {
        [TearDown]
        public void TearDown() => ModCompatibilityOverrides.HardRockMirror.Enabled = false;

        [TestCaseSource(nameof(incompatiblePairs))]
        public void TestPairIsIncompatibleInBothDirections(Mod first, Mod second)
        {
            Assert.That(ModUtils.AreIncompatible(first, second), Is.True, $"{first.Acronym} -> {second.Acronym}");
            Assert.That(ModUtils.AreIncompatible(second, first), Is.True, $"{second.Acronym} -> {first.Acronym}");

            Assert.That(ModUtils.CheckCompatibleSet(new[] { first, second }, out var invalidForward), Is.False);
            Assert.That(invalidForward, Is.Not.Null);
            Assert.That(invalidForward!.Count, Is.EqualTo(2));
            Assert.That(invalidForward, Is.EquivalentTo(new[] { first, second }));

            Assert.That(ModUtils.CheckCompatibleSet(new[] { second, first }, out var invalidReverse), Is.False);
            Assert.That(invalidReverse, Is.Not.Null);
            Assert.That(invalidReverse!.Count, Is.EqualTo(2));
            Assert.That(invalidReverse, Is.EquivalentTo(new[] { second, first }));
        }

        [TestCaseSource(nameof(compatiblePairs))]
        public void TestPairRemainsCompatible(Mod first, Mod second)
        {
            Assert.That(ModUtils.AreIncompatible(first, second), Is.False, $"{first.Acronym} -> {second.Acronym}");
            Assert.That(ModUtils.AreIncompatible(second, first), Is.False, $"{second.Acronym} -> {first.Acronym}");

            Assert.That(ModUtils.CheckCompatibleSet(new[] { first, second }, out var invalidForward), Is.True);
            Assert.That(invalidForward, Is.Null);

            Assert.That(ModUtils.CheckCompatibleSet(new[] { second, first }, out var invalidReverse), Is.True);
            Assert.That(invalidReverse, Is.Null);
        }

        [Test]
        public void TestOneWayDifficultyCalculatorCombinationsExcludedInBothOrders()
        {
            var forward = new TestDifficultyCalculator(new BaseMod(), new OneWayIncompatibleMod())
                .CreateDifficultyAdjustmentModCombinations()
                .Select(m => ModUtils.FlattenMod(m).Select(n => n.GetType()).ToArray())
                .ToArray();

            var reverse = new TestDifficultyCalculator(new OneWayIncompatibleMod(), new BaseMod())
                .CreateDifficultyAdjustmentModCombinations()
                .Select(m => ModUtils.FlattenMod(m).Select(n => n.GetType()).ToArray())
                .ToArray();

            Assert.That(forward.Any(c => c.Length == 2), Is.False);
            Assert.That(reverse.Any(c => c.Length == 2), Is.False);
            Assert.That(forward.Length, Is.EqualTo(3)); // NM, BaseMod, OneWayIncompatibleMod
            Assert.That(reverse.Length, Is.EqualTo(3));
        }

        [Test]
        public void TestHardRockMirrorOverrideWithAreIncompatible()
        {
            var hr = new OsuModHardRock();
            var mr = new OsuModMirror();

            ModCompatibilityOverrides.HardRockMirror.Enabled = false;
            Assert.That(ModUtils.AreIncompatible(hr, mr), Is.True);
            Assert.That(ModUtils.AreIncompatible(mr, hr), Is.True);

            ModCompatibilityOverrides.HardRockMirror.Enabled = true;
            Assert.That(ModUtils.AreIncompatible(hr, mr), Is.False);
            Assert.That(ModUtils.AreIncompatible(mr, hr), Is.False);
            Assert.That(ModUtils.CheckCompatibleSet(new Mod[] { hr, mr }), Is.True);
        }

        private static IEnumerable<TestCaseData> incompatiblePairs()
        {
            // One-way from 0502/0501/0500 to vanilla mods
            yield return new TestCaseData(new OsuModHidden(), new OsuModMafham()).SetName("HD_MH");
            yield return new TestCaseData(new OsuModTraceable(), new OsuModMafham()).SetName("TC_MH");
            yield return new TestCaseData(new OsuModSuddenDeath(), new OsuModMissChallenge()).SetName("SD_MC");

            // Approved new pairs
            yield return new TestCaseData(new OsuModDecoyCircles(), new OsuModMafham()).SetName("DY_MH");
            yield return new TestCaseData(new OsuModOneEye(), new OsuModMafham()).SetName("OE_MH");

            // Synced variant / 0500 / 0501 incompatibilities
            yield return new TestCaseData(new OsuModRandomV2(), new OsuModSpacingAdjust()).SetName("V2_SA");
            yield return new TestCaseData(new OsuModRandomV2(), new OsuModSpacingOvertime()).SetName("V2_SP");
            yield return new TestCaseData(new OsuModCircleGeneration(), new OsuModEcho()).SetName("CG_ECH");
            yield return new TestCaseData(new OsuModCircleGeneration(), new OsuModHalfStream()).SetName("CG_SL");
            yield return new TestCaseData(new OsuModTargetPractice(), new OsuModDecoyCircles()).SetName("TP_DY");
            yield return new TestCaseData(new OsuModTargetPractice(), new OsuModNoSliding()).SetName("TP_NL");

            // Mod fixing pass (2026-12-04)
            yield return new TestCaseData(new OsuModCircleGeneration(), new OsuModStrictTracking()).SetName("CG_ST");
            yield return new TestCaseData(new OsuModMafham(), new OsuModStrictTracking()).SetName("MH_ST");
            yield return new TestCaseData(new OsuModDecoyCircles(), new OsuModRelax()).SetName("DY_RX");
            yield return new TestCaseData(new OsuModDecoyCircles(), new OsuModTraceable()).SetName("DY_TC");
            yield return new TestCaseData(new OsuModMissChallenge(), new OsuModTargetPractice()).SetName("MC_TP");
            yield return new TestCaseData(new OsuModHitSounder(), new OsuModRelax()).SetName("HS_RX");
            yield return new TestCaseData(new OsuModHitSounder(), new OsuModCinema()).SetName("HS_CN");
            yield return new TestCaseData(new OsuModHitSounder(), new OsuModAutoplay()).SetName("HS_AT");
        }

        private static IEnumerable<TestCaseData> compatiblePairs()
        {
            // Explicitly kept compatible per maintainer decisions
            yield return new TestCaseData(new OsuModMafham(), new OsuModTargetPractice()).SetName("MH_TP_compatible");
            yield return new TestCaseData(new OsuModRandomV2(), new OsuModRandom()).SetName("V2_RD_compatible");
            yield return new TestCaseData(new OsuModCircleGeneration(), new OsuModTargetPractice()).SetName("CG_TP_compatible");
            yield return new TestCaseData(new OsuModCircleGeneration(), new OsuModRandom()).SetName("CG_RD_compatible");
            yield return new TestCaseData(new OsuModCircleGeneration(), new OsuModRandomV2()).SetName("CG_V2_compatible");
            yield return new TestCaseData(new OsuModCircleGeneration(), new OsuModNoSliding()).SetName("CG_NL_compatible");
            yield return new TestCaseData(new OsuModCircleGeneration(), new OsuModMirror()).SetName("CG_MR_compatible");
            yield return new TestCaseData(new OsuModCircleGeneration(), new OsuModSpacingAdjust()).SetName("CG_SA_compatible");
            yield return new TestCaseData(new OsuModCircleGeneration(), new OsuModSpacingOvertime()).SetName("CG_SP_compatible");
            yield return new TestCaseData(new OsuModCircleGeneration(), new OsuModHitSounder()).SetName("CG_HS_compatible");
            yield return new TestCaseData(new OsuModSpacingAdjust(), new OsuModRandom()).SetName("SA_RD_compatible");
            yield return new TestCaseData(new OsuModSpacingAdjust(), new OsuModTargetPractice()).SetName("SA_TP_compatible");
            yield return new TestCaseData(new OsuModSpacingOvertime(), new OsuModRandom()).SetName("SP_RD_compatible");
            yield return new TestCaseData(new OsuModSpacingOvertime(), new OsuModTargetPractice()).SetName("SP_TP_compatible");

            // Mod fixing pass (2026-12-04): no real conflict, or a fixed application order
            yield return new TestCaseData(new OsuModHalfStream(), new OsuModNoSliding()).SetName("SL_NL_compatible");
            yield return new TestCaseData(new OsuModHalfStream(), new OsuModMirror()).SetName("SL_MR_compatible");
            yield return new TestCaseData(new OsuModHalfStream(), new OsuModRandom()).SetName("SL_RD_compatible");
            yield return new TestCaseData(new OsuModHalfStream(), new OsuModRandomV2()).SetName("SL_V2_compatible");
            yield return new TestCaseData(new OsuModReversedSliders(), new OsuModSpacingAdjust()).SetName("RS_SA_compatible");
            yield return new TestCaseData(new OsuModReversedSliders(), new OsuModNoSliding()).SetName("RS_NL_compatible");
            yield return new TestCaseData(new OsuModDecoyCircles(), new OsuModClassic()).SetName("DY_CL_compatible");
            yield return new TestCaseData(new OsuModDecoyCircles(), new OsuModMirror()).SetName("DY_MR_compatible");
            yield return new TestCaseData(new OsuModDecoyCircles(), new OsuModNoSliding()).SetName("DY_NL_compatible");
            yield return new TestCaseData(new OsuModDecoyCircles(), new OsuModRandom()).SetName("DY_RD_compatible");
            yield return new TestCaseData(new OsuModDecoyCircles(), new OsuModRandomV2()).SetName("DY_V2_compatible");
            yield return new TestCaseData(new OsuModDecoyCircles(), new OsuModSpacingOvertime()).SetName("DY_SP_compatible");
            yield return new TestCaseData(new OsuModNoSliding(), new OsuModRandomV2()).SetName("NL_V2_compatible");
            yield return new TestCaseData(new OsuModNoSliding(), new OsuModStrictTracking()).SetName("NL_ST_compatible");
            yield return new TestCaseData(new OsuModCircleGeneration(), new OsuModHardRock()).SetName("CG_HR_compatible");
            yield return new TestCaseData(new ModPitchAdjust(), new ModAdaptiveSpeed()).SetName("PA_AS_compatible");
        }

        private class BaseMod : Mod
        {
            public override string Name => nameof(BaseMod);
            public override string Acronym => "BM";
            public override LocalisableString Description => string.Empty;
        }

        private class OneWayIncompatibleMod : Mod
        {
            public override string Name => nameof(OneWayIncompatibleMod);
            public override string Acronym => "OW";
            public override LocalisableString Description => string.Empty;
            public override Type[] IncompatibleMods => new[] { typeof(BaseMod) };
        }

        private class TestDifficultyCalculator : DifficultyCalculator
        {
            public TestDifficultyCalculator(params Mod[] mods)
                : base(null!, null!)
            {
                DifficultyAdjustmentMods = mods;
            }

            protected override Mod[] DifficultyAdjustmentMods { get; }

            protected override DifficultyAttributes CreateDifficultyAttributes(IBeatmap beatmap, Mod[] mods, Skill[] skills)
                => throw new NotImplementedException();

            protected override IEnumerable<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, Mod[] mods)
                => throw new NotImplementedException();

            protected override Skill[] CreateSkills(IBeatmap beatmap, Mod[] mods)
                => throw new NotImplementedException();
        }
    }
}
