// Patchsu 0012 local test (not part of the patch): mods forced through GimmickSection.Mods.

using System;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Online.API;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Tests.Beatmaps;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests
{
    [TestFixture]
    public class GimmickExtraModsTest
    {
        [Test]
        public void TestModsRoundTrip()
        {
            var section = new GimmickSection { StartTime = 1000, EndTime = 3000, Mods = @"[{""acronym"":""XX"",""settings"":{""text"":""a|b,c=d""}}]" };
            string line = section.ToLegacyString();

            Assert.That(line.Count(c => c == '|'), Is.Zero, "'|' separates keys");

            var decoded = GimmickSection.Parse(line)!;
            Assert.That(decoded.ParsedMods.Single().Acronym, Is.EqualTo("XX"));
            Assert.That(decoded.ParsedMods.Single().Settings["text"].ToString(), Is.EqualTo("a|b,c=d"));
            Assert.That(decoded.ForcesMods, Is.True);
            Assert.That(decoded.ToLegacyString(), Is.EqualTo(line));
        }

        [Test]
        public void TestBrokenModsIgnored()
        {
            Assert.That(GimmickSection.Parse("0,1000,2000,Mods=[{")!.ParsedMods, Is.Empty);
            Assert.That(GimmickSection.Parse("0,1000,2000,Mods=[{\"acronym\":\"\"}]")!.ParsedMods, Is.Empty);
        }

        [Test]
        public void TestUnknownModsNotForced()
        {
            var working = Stream();
            working.Beatmap.Gimmicks = Gimmicks(new GimmickSection { StartTime = 1000, EndTime = 3000, Mods = @"[{""acronym"":""XX""}]" });

            var mods = new Mod[] { new OsuModHidden() };
            Assert.That(OsuGimmickMods.Apply(working.Beatmap, mods), Is.SameAs(mods));
        }

        public static GimmickSection Section(double start, double end, params Mod[] mods)
            => new GimmickSection { StartTime = start, EndTime = end, Mods = JsonConvert.SerializeObject(mods.Select(m => new APIMod(m))) };

        public static BeatmapGimmicks Gimmicks(params GimmickSection[] sections)
        {
            var gimmicks = new BeatmapGimmicks();
            foreach (var s in sections)
                gimmicks.Add(s);
            return gimmicks;
        }

        /// <summary>
        /// Circles every <paramref name="step"/> ms from 0 to <paramref name="end"/>.
        /// </summary>
        public static TestWorkingBeatmap Stream(double step = 125, double end = 4000)
        {
            var beatmap = new Beatmap<OsuHitObject>
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
                Difficulty = { CircleSize = 5, ApproachRate = 5, OverallDifficulty = 5 },
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            int i = 0;
            for (double t = 0; t <= end; t += step, i++)
                beatmap.HitObjects.Add(new HitCircle { StartTime = t, Position = new Vector2(60 + i * 37 % 400, 60 + i * 23 % 260) });

            return new TestWorkingBeatmap(beatmap);
        }

        /// <summary>
        /// The playable objects with <paramref name="sections"/> and the selected <paramref name="mods"/>.
        /// </summary>
        public static OsuHitObject[] Build(TestWorkingBeatmap working, GimmickSection[] sections, params Mod[] mods)
        {
            working.Beatmap.Gimmicks = sections.Length > 0 ? Gimmicks(sections) : null;
            return working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, OsuGimmickMods.Apply(working.Beatmap, mods)).HitObjects.Cast<OsuHitObject>().ToArray();
        }

        public static bool Inside(double time) => time >= 1000 && time <= 3000;

        /// <summary>
        /// A mod of a patch that may not be built in (e.g. 0500's), or null.
        /// </summary>
        public static Mod? OptionalMod(string acronym) => new OsuRuleset().CreateModFromAcronym(acronym);

        public static Mod[] None => Array.Empty<Mod>();
    }
}
