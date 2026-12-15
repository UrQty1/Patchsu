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
    }
}
