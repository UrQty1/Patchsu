//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu local test (not part of any patch): mods that must follow others (IAppliesAfterMods, 0001a) give the same map in any selection order,
// and selections without such a pair keep their order. Needs 0500 (and 0501 for the Random V2 case).
// Copy into osu.Game.Rulesets.Osu.Tests/Mods and run `dotnet test --filter ModApplicationOrderTest`.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    public class ModApplicationOrderTest : DifficultyCalculatorTest
    {
        protected override string ResourceAssembly => "osu.Game.Rulesets.Osu.Tests";

        protected override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap) => new OsuRuleset().CreateDifficultyCalculator(beatmap);

        protected override Ruleset CreateRuleset() => new OsuRuleset();

        private static IEnumerable<TestCaseData> pairs()
        {
            yield return new TestCaseData((Func<Mod>)(() => new OsuModNoSliding()), (Func<Mod>)(() => new OsuModHalfStream())).SetName("NL_SL");
            yield return new TestCaseData((Func<Mod>)(() => new OsuModNoSliding()), (Func<Mod>)(() => new OsuModReversedSliders())).SetName("NL_RS");
            yield return new TestCaseData((Func<Mod>)(() => new OsuModRandom { Seed = { Value = 5 } }), (Func<Mod>)(() => new OsuModDecoyCircles())).SetName("RD_DY");
            yield return new TestCaseData((Func<Mod>)(() => new OsuModSpacingAdjust { ObjectSpacing = { Value = 0.5f } }), (Func<Mod>)(() => new OsuModDecoyCircles())).SetName("SA_DY");
            yield return new TestCaseData((Func<Mod>)(() => new OsuModSpacingOvertime()), (Func<Mod>)(() => new OsuModDecoyCircles())).SetName("SP_DY");
            yield return new TestCaseData((Func<Mod>)(() => new OsuModRandomV2 { Seed = { Value = 5 } }), (Func<Mod>)(() => new OsuModDecoyCircles())).SetName("V2_DY");
        }

        [TestCaseSource(nameof(pairs))]
        public void TestSameMapInEitherOrder(Func<Mod> first, Func<Mod> second)
        {
            foreach (string map in new[] { "diffcalc-test", "801165", "1124896" })
            {
                string forward = dump(map, first(), second());
                string reverse = dump(map, second(), first());
                Assert.That(reverse, Is.EqualTo(forward), map);
            }
        }

        [Test]
        public void TestDecoysStayNextToTheirCircleAfterRandom()
        {
            var playable = GetBeatmap("diffcalc-test").GetPlayableBeatmap(new OsuRuleset().RulesetInfo, new Mod[] { new OsuModDecoyCircles(), new OsuModRandom { Seed = { Value = 5 } } });
            var objects = playable.HitObjects.OfType<OsuHitObject>().ToList();
            var decoys = objects.OfType<DecoyCircle>().ToList();

            Assert.That(decoys, Is.Not.Empty);

            foreach (var decoy in decoys)
            {
                var anchor = objects.First(o => o is not DecoyCircle && o.StartTime == decoy.StartTime);
                Assert.That((decoy.Position - anchor.StackedPosition).Length, Is.LessThan(OsuHitObject.OBJECT_RADIUS * 3));
            }
        }

        [Test]
        public void TestOrderKeptWithoutConstraints()
        {
            var mods = new Mod[] { new OsuModHidden(), new OsuModRandom(), new OsuModFreezeFrame(), new OsuModDecoyCircles(), new OsuModSynesthesia() };
            Assert.That(IAppliesAfterMods.InApplicationOrder<IApplicableToBeatmap>(mods), Is.EqualTo(mods.OfType<IApplicableToBeatmap>()));

            var plain = new Mod[] { new OsuModFreezeFrame(), new OsuModRandom() };
            Assert.That(IAppliesAfterMods.InApplicationOrder<IApplicableToBeatmap>(plain), Is.EqualTo(plain.OfType<IApplicableToBeatmap>()));
        }

        [Test]
        public void TestOnlyTheConstrainedModMoves()
        {
            var hd = new OsuModHidden();
            var dy = new OsuModDecoyCircles();
            var ff = new OsuModFreezeFrame();
            var rd = new OsuModRandom();
            var sy = new OsuModSynesthesia();

            Assert.That(IAppliesAfterMods.InApplicationOrder<IApplicableToBeatmap>(new Mod[] { hd, dy, ff, rd, sy }), Is.EqualTo(new object[] { hd, ff, rd, dy, sy }));

            var nl = new OsuModNoSliding();
            var sl = new OsuModHalfStream();
            var st = new OsuModStrictTracking();
            Assert.That(IAppliesAfterMods.InApplicationOrder<IApplicableAfterBeatmapConversion>(new Mod[] { sl, st, nl }), Is.EqualTo(new object[] { st, nl, sl }));
        }

        private string dump(string map, params Mod[] mods)
        {
            var playable = GetBeatmap(map).GetPlayableBeatmap(new OsuRuleset().RulesetInfo, mods);
            var output = new StringBuilder();

            foreach (var h in playable.HitObjects.OfType<OsuHitObject>())
                output.AppendLine(FormattableString.Invariant($"{h.GetType().Name} {h.StartTime:R} {h.Position.X:R} {h.Position.Y:R} {h.NewCombo}"));

            return output.ToString();
        }
    }
}
