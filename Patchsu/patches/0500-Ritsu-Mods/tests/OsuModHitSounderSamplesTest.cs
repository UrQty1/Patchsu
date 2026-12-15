//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu local test (not part of any patch): Hit Sounder takes the clicked hitsound off circles and slider heads only,
// so hits don't play it on top of the key press, while slider ticks and the sliding sound stay. Needs 0500.
// Copy into osu.Game.Rulesets.Osu.Tests/Mods and run `dotnet test --filter OsuModHitSounderSamplesTest`.

using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Tests.Beatmaps;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    public class OsuModHitSounderSamplesTest : DifficultyCalculatorTest
    {
        protected override string ResourceAssembly => "osu.Game.Rulesets.Osu.Tests";

        protected override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap) => new OsuRuleset().CreateDifficultyCalculator(beatmap);

        protected override Ruleset CreateRuleset() => new OsuRuleset();

        [Test]
        public void TestOnlyClickedSamplesAreRemoved()
        {
            var playable = GetBeatmap("diffcalc-test").GetPlayableBeatmap(new OsuRuleset().RulesetInfo, new Mod[] { new OsuModHitSounder() });

            var circles = playable.HitObjects.OfType<HitCircle>().ToList();
            var sliders = playable.HitObjects.OfType<Slider>().ToList();

            Assert.That(circles, Is.Not.Empty);
            Assert.That(sliders, Is.Not.Empty);
            Assert.That(circles.All(c => c.Samples.Count == 0), "circles still have hitsounds");
            Assert.That(sliders.All(s => s.HeadCircle.Samples.Count == 0), "slider heads still have hitsounds");
            Assert.That(sliders.All(s => s.Samples.Count > 0), "slider body samples (ticks, sliding sound) were removed");
            Assert.That(sliders.SelectMany(s => s.NestedHitObjects.OfType<SliderTick>()).All(t => t.Samples.Count > 0), "slider ticks lost their sound");
        }

        [Test]
        public void TestActivePeriodsOnlyClearSamplesInPeriod()
        {
            var plain = GetBeatmap("diffcalc-test").GetPlayableBeatmap(new OsuRuleset().RulesetInfo);
            double midTime = plain.HitObjects[plain.HitObjects.Count / 2].StartTime;

            var mod = new OsuModHitSounder
            {
                ActivePeriods = new[] { new Period(midTime, double.MaxValue) },
            };

            var playable = GetBeatmap("diffcalc-test").GetPlayableBeatmap(new OsuRuleset().RulesetInfo, new Mod[] { mod });

            var before = playable.HitObjects.Where(h => h.StartTime < midTime).ToList();
            var inside = playable.HitObjects.Where(h => h.StartTime >= midTime).ToList();

            Assert.That(before, Is.Not.Empty);
            Assert.That(inside, Is.Not.Empty);

            Assert.That(before.OfType<HitCircle>().All(c => c.Samples.Count > 0), "circles outside active period lost their hitsounds");
            Assert.That(before.OfType<Slider>().All(s => s.HeadCircle.Samples.Count > 0), "slider heads outside active period lost their hitsounds");
            Assert.That(inside.OfType<HitCircle>().All(c => c.Samples.Count == 0), "circles inside active period still have hitsounds");
            Assert.That(inside.OfType<Slider>().All(s => s.HeadCircle.Samples.Count == 0), "slider heads inside active period still have hitsounds");
        }
    }
}
