//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0012 local test (not part of the patch): mods forced through GimmickSection.Mods.

using System;
using System.Linq;
using Newtonsoft.Json;
using osu.Framework.Bindables;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Online.API;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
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

        [Test]
        public void TestMirrorOnlyInSection()
        {
            var mirror = new OsuModMirror { Reflection = { Value = OsuModMirror.MirrorType.Horizontal } };
            var plain = Build(Stream(), Array.Empty<GimmickSection>());
            var mirrored = Build(Stream(), new[] { Section(1000, 3000, mirror) });

            for (int i = 0; i < plain.Length; i++)
            {
                float expected = Inside(plain[i].StartTime) ? OsuPlayfield.BASE_SIZE.X - plain[i].X : plain[i].X;
                Assert.That(mirrored[i].X, Is.EqualTo(expected).Within(0.01f), $"object at {plain[i].StartTime}");
            }

            // Hard Rock can't be played with Mirror.
            var hardRock = Build(Stream(), new[] { Section(1000, 3000, mirror) }, new OsuModHardRock());
            var hardRockPlain = Build(Stream(), Array.Empty<GimmickSection>(), new OsuModHardRock());
            Assert.That(hardRock.Select(h => h.Position), Is.EqualTo(hardRockPlain.Select(h => h.Position)));

            // Invert: a selected Mirror is removed in the section.
            var section = Section(1000, 3000, mirror);
            section.RemoveSelectedMods = true;
            var inverted = Build(Stream(), new[] { section }, mirror.DeepClone());

            for (int i = 0; i < plain.Length; i++)
            {
                float expected = Inside(plain[i].StartTime) ? plain[i].X : OsuPlayfield.BASE_SIZE.X - plain[i].X;
                Assert.That(inverted[i].X, Is.EqualTo(expected).Within(0.01f), $"inverted object at {plain[i].StartTime}");
            }
        }

        [Test]
        public void TestDecoysOnlyInSection()
        {
            var decoy = ritsuMod("DY");
            setting<BindableInt>(decoy, "IntervalBeats").Value = 2;

            var result = Build(Stream(1000, 6000), new[] { Section(1000, 3000, decoy) });
            var decoys = result.Where(isDecoy).ToArray();

            Assert.That(decoys, Is.Not.Empty);
            Assert.That(decoys.All(d => Inside(d.StartTime)));

            var whole = Build(Stream(1000, 6000), Array.Empty<GimmickSection>(), decoy.DeepClone());
            Assert.That(whole.Any(d => isDecoy(d) && !Inside(d.StartTime)), "a whole-map Decoy Circles adds decoys outside too");
        }

        [Test]
        public void TestReversedSlidersOnlyInSection()
        {
            TestWorkingBeatmap sliders()
            {
                var beatmap = new Beatmap<OsuHitObject> { BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo } };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
                foreach (double t in new double[] { 0, 2000, 4000 })
                    beatmap.HitObjects.Add(new Slider { StartTime = t, Position = new Vector2(100, 100), Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(100, 0) }) });
                return new TestWorkingBeatmap(beatmap);
            }

            var working = sliders();
            var sections = new[] { Section(1000, 3000, ritsuMod("RS")) };
            Assert.That(Build(working, sections).Select(h => h.X), Is.EqualTo(new[] { 100f, 200f, 100f }));

            // the working beatmap's sliders aren't changed (the converter copies them for variants).
            Assert.That(working.Beatmap.HitObjects.Cast<OsuHitObject>().Select(h => h.X), Is.EqualTo(new[] { 100f, 100f, 100f }));
            Assert.That(Build(working, sections).Select(h => h.X), Is.EqualTo(new[] { 100f, 200f, 100f }), "second build");
        }

        [Test]
        public void TestStreamlineOnlyInSection()
        {
            var streamline = ritsuMod("SL");
            var plain = Build(Stream(), Array.Empty<GimmickSection>());
            var streamlined = Build(Stream(), new[] { Section(1000, 3000, streamline) });

            Assert.That(streamlined.Count(h => !Inside(h.StartTime)), Is.EqualTo(plain.Count(h => !Inside(h.StartTime))));
            Assert.That(streamlined.Count(h => Inside(h.StartTime)), Is.LessThan(plain.Count(h => Inside(h.StartTime))));

            var whole = Build(Stream(), Array.Empty<GimmickSection>(), streamline.DeepClone());
            Assert.That(whole.Count(h => !Inside(h.StartTime)), Is.LessThan(plain.Count(h => !Inside(h.StartTime))), "a whole-map Streamline thins the outside too");
        }

        [Test]
        public void TestStreamlineSectionLowersStarRating()
        {
            var streamline = ritsuMod("SL");

            double stars(bool withSection)
            {
                var working = Stream(125, 20000);
                if (withSection)
                    working.Beatmap.Gimmicks = Gimmicks(Section(0, 10000, streamline));
                return new OsuRuleset().CreateDifficultyCalculator(working).Calculate().StarRating;
            }

            Assert.That(stars(true), Is.LessThan(stars(false)));
        }

        [Test]
        public void TestSpacingOnlyInSections([Values("SA", "SP")] string acronym)
        {
            var mod = ritsuMod(acronym);
            if (acronym == "SA")
                setting<BindableNumber<float>>(mod, "ObjectSpacing").Value = 2;

            // two sections, so the second must not undo the first.
            var sections = new[] { Section(1000, 1750, mod), Section(2500, 3250, mod) };
            static bool inEither(double t) => t is >= 1000 and <= 1750 or >= 2500 and <= 3250;

            var plain = Build(Stream(250), Array.Empty<GimmickSection>());
            var spaced = Build(Stream(250), sections);
            Assert.That(spaced.Length, Is.EqualTo(plain.Length));

            for (int i = 0; i < plain.Length; i++)
            {
                if (!inEither(plain[i].StartTime))
                    Assert.That(spaced[i].Position, Is.EqualTo(plain[i].Position), $"outside object at {plain[i].StartTime}");
            }

            Assert.That(Enumerable.Range(0, plain.Length).Any(i => plain[i].StartTime is > 1000 and <= 1750 && spaced[i].Position != plain[i].Position), "first section");
            Assert.That(Enumerable.Range(0, plain.Length).Any(i => plain[i].StartTime is > 2500 and <= 3250 && spaced[i].Position != plain[i].Position), "second section");
        }

        [Test]
        public void TestRelaxSectionGivesNoDifficulty()
        {
            double stars(params GimmickSection[] sections)
            {
                var working = Stream(125, 8000);
                working.Beatmap.Gimmicks = sections.Length > 0 ? Gimmicks(sections) : null;
                return new OsuRuleset().CreateDifficultyCalculator(working).Calculate().StarRating;
            }

            double plain = stars();
            double relaxHalf = stars(Section(0, 4000, new OsuModRelax()));

            Assert.That(relaxHalf, Is.LessThan(plain));
            Assert.That(stars(Section(0, 8000, new OsuModRelax())), Is.Zero.Within(0.01), "a section over the whole map leaves nothing");
            Assert.That(relaxHalf, Is.EqualTo(stars(Section(4000, 8000, new OsuModRelax()))).Within(0.05), "half the stream is about the same either way");
            Assert.That(stars(Section(0, 4000, new OsuModAutopilot())), Is.EqualTo(relaxHalf).Within(0.0001), "Autopilot too");
        }

        [Test]
        public void TestEasyOnlyInSection()
        {
            var plain = Build(Stream(), Array.Empty<GimmickSection>());
            var easy = Build(Stream(), new[] { Section(1000, 3000, new OsuModEasy()) });
            var whole = Build(Stream(), Array.Empty<GimmickSection>(), new OsuModEasy());

            for (int i = 0; i < plain.Length; i++)
            {
                var expected = Inside(plain[i].StartTime) ? whole[i] : plain[i];
                Assert.That(easy[i].Scale, Is.EqualTo(expected.Scale).Within(0.0001f), $"scale at {plain[i].StartTime}");
                Assert.That(easy[i].TimePreempt, Is.EqualTo(expected.TimePreempt).Within(0.01), $"preempt at {plain[i].StartTime}");
            }

            Assert.That(whole[0].Scale, Is.GreaterThan(plain[0].Scale));

            // Hard Rock can't be played with Easy.
            var hardRock = Build(Stream(), new[] { Section(1000, 3000, new OsuModEasy()) }, new OsuModHardRock());
            var hardRockPlain = Build(Stream(), Array.Empty<GimmickSection>(), new OsuModHardRock());
            Assert.That(hardRock.Select(h => h.Scale), Is.EqualTo(hardRockPlain.Select(h => h.Scale)));
        }

        [Test]
        public void TestClashingEasyRemovedForHardRock()
        {
            var section = new GimmickSection { StartTime = 1000, EndTime = 3000, ForceHardRock = true };
            var easyPlain = Build(Stream(), Array.Empty<GimmickSection>(), new OsuModEasy());
            var hardRockPlain = Build(Stream(), Array.Empty<GimmickSection>(), new OsuModHardRock());

            // selected Easy blocks forcing Hard Rock.
            Assert.That(Build(Stream(), new[] { section }, new OsuModEasy()).Select(h => h.Scale), Is.EqualTo(easyPlain.Select(h => h.Scale)));

            // removing clashing mods: Hard Rock in the section, Easy around it.
            section.RemoveClashingMods = true;
            var removed = Build(Stream(), new[] { section }, new OsuModEasy());

            for (int i = 0; i < removed.Length; i++)
            {
                var expected = Inside(removed[i].StartTime) ? hardRockPlain[i] : easyPlain[i];
                Assert.That(removed[i].Scale, Is.EqualTo(expected.Scale).Within(0.0001f), $"scale at {removed[i].StartTime}");
            }

            var working = Stream();
            working.Beatmap.Gimmicks = Gimmicks(section);
            var timeline = OsuGimmickMods.CreateTimeline(working.Beatmap, working.Beatmap, new Mod[] { new OsuModEasy() })!;
            Assert.That(timeline.ModIntervals[timeline.GetModIntervalIndexAt(2000)].Mods.Select(m => m.Acronym), Is.EquivalentTo(new[] { "HR" }));
            Assert.That(timeline.ModIntervals[timeline.GetModIntervalIndexAt(3500)].Mods.Select(m => m.Acronym), Is.EquivalentTo(new[] { "EZ" }));
        }

        [Test]
        public void TestRemovingClashingMods()
        {
            var working = Stream();
            working.Beatmap.Gimmicks = Gimmicks(new GimmickSection { StartTime = 1000, EndTime = 3000, ForceSingleTap = true, RemoveClashingMods = true });

            // Relax is removed where Single tap is forced.
            var mods = OsuGimmickMods.Apply(working.Beatmap, new Mod[] { new OsuModRelax() });
            Assert.That(mods.OfType<OsuModSingleTap>().Single().ActivePeriods!.Select(p => (p.Start, p.End)), Is.EqualTo(new[] { (1000d, 3000d) }));
            var relax = mods.OfType<GimmickRelax>().Single();
            Assert.That(new[] { 500, 2000, 3500 }.Select(t => relax.ActiveAt(t)), Is.EqualTo(new[] { true, false, true }));

            // Autoplay can't be removed for a part of the beatmap, Single tap isn't forced.
            Assert.That(OsuGimmickMods.Apply(working.Beatmap, new Mod[] { new OsuModAutoplay() }).OfType<InputBlockingMod>(), Is.Empty);

            // selected Double Time is removed where Adaptive Speed is forced.
            working.Beatmap.Gimmicks = Gimmicks(Section(1000, 3000, new ModAdaptiveSpeed()));
            Assert.That(OsuGimmickMods.Apply(working.Beatmap, new Mod[] { new OsuModDoubleTime() }).Any(m => m is GimmickAdaptiveSpeed), Is.False);

            working.Beatmap.Gimmicks.Sections[0].RemoveClashingMods = true;
            mods = OsuGimmickMods.Apply(working.Beatmap, new Mod[] { new OsuModDoubleTime() });
            Assert.That(mods.OfType<GimmickAdaptiveSpeed>().Count(), Is.EqualTo(1));
            var speed = mods.OfType<OsuModSectionSpeed>().Single();
            speed.ApplyToBeatmap(working.Beatmap);
            Assert.That(speed.EffectiveRateAt(500), Is.EqualTo(1.5).Within(1e-4));
            Assert.That(speed.EffectiveRateAt(2000), Is.EqualTo(1.0).Within(1e-4));

            // the flag round-trips through the .osu line.
            Assert.That(GimmickSection.Parse(GimmickSection.Parse("1,1000,3000,RemoveClashing")!.ToLegacyString())?.RemoveClashingMods, Is.True);
        }

        [Test]
        public void TestTimelineShowsForcedMods()
        {
            var working = Stream();
            working.Beatmap.Gimmicks = Gimmicks(Section(1000, 3000, new OsuModEasy(), new OsuModMirror()));
            var playable = working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, OsuGimmickMods.Apply(working.Beatmap, None));
            var timeline = OsuGimmickMods.CreateTimeline(working.Beatmap, playable, None)!;

            var inside = timeline.ModIntervals[timeline.GetModIntervalIndexAt(2000)];
            Assert.That(inside.ForcedMods.Select(m => m.Acronym), Is.EquivalentTo(new[] { "EZ", "MR" }));
            Assert.That(timeline.ModIntervals[timeline.GetModIntervalIndexAt(3500)].ForcedMods, Is.Empty);

            Assert.That(timeline.GetDifficultyAt(2000).CircleSize, Is.EqualTo(2.5f));
            Assert.That(timeline.GetDifficultyAt(2000).ModifiesDifficulty, Is.True);
            Assert.That(timeline.GetDifficultyAt(3500).CircleSize, Is.EqualTo(5f));

            // a selected Mirror removed by Invert shows as removed.
            working.Beatmap.Gimmicks.Sections[0].RemoveSelectedMods = true;
            var mirror = new OsuModMirror();
            timeline = OsuGimmickMods.CreateTimeline(working.Beatmap, playable, new Mod[] { mirror })!;
            Assert.That(timeline.ModIntervals[timeline.GetModIntervalIndexAt(2000)].Mods, Does.Not.Contain(mirror));
            Assert.That(timeline.ModIntervals[timeline.GetModIntervalIndexAt(3500)].Mods, Does.Contain(mirror));
        }

        [Test]
        public void TestFreezeFrameOnlyInSection()
        {
            var plain = Build(Stream(), Array.Empty<GimmickSection>());
            var frozen = Build(Stream(), new[] { Section(1000, 3000, new OsuModFreezeFrame()) });

            for (int i = 0; i < plain.Length; i++)
            {
                // no new combos: every object shows up with the first one.
                double expected = Inside(plain[i].StartTime) ? plain[i].TimePreempt + plain[i].StartTime : plain[i].TimePreempt;
                Assert.That(frozen[i].TimePreempt, Is.EqualTo(expected).Within(0.01), $"preempt at {plain[i].StartTime}");
            }
        }

        [Test]
        public void TestEasySectionLowersStarRating()
        {
            var working = Stream(125, 8000);
            double plain = new OsuRuleset().CreateDifficultyCalculator(working).Calculate().StarRating;

            working.Beatmap.Gimmicks = Gimmicks(Section(0, 4000, new OsuModEasy()));
            Assert.That(new OsuRuleset().CreateDifficultyCalculator(working).Calculate().StarRating, Is.LessThan(plain));
        }

        private static bool isDecoy(OsuHitObject h) => h.GetType().Name == "DecoyCircle";

        private static Mod ritsuMod(string acronym)
        {
            var mod = OptionalMod(acronym);
            if (mod == null)
                Assert.Ignore($"{acronym} needs 0500 (Ritsu mods).");
            return mod!;
        }

        private static T setting<T>(Mod mod, string property) => (T)mod.GetType().GetProperty(property)!.GetValue(mod)!;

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
