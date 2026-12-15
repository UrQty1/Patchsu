//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0012 local test (not part of the patch).

using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.IO;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Difficulty;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Gimmicks;
using osu.Game.Tests.Beatmaps;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests
{
    [TestFixture]
    public class MapGimmicksTest
    {
        #region Format

        [Test]
        public void TestDecode()
        {
            var sections = decode("[Gimmicks]\n"
                                  + "0,1000,2000,Name=First|HD|NoMiss|Unknown=5|CS=6.5\n"
                                  + "1,2000,-1,HP300=-5|HPStart=50|HR|Max100=40%|MaxMiss=3|HPSliders=100m|Gradual|GradualAt=50\n").Gimmicks!.Sections;

            Assert.That(sections, Has.Count.EqualTo(2));

            var first = sections[0];
            Assert.That(first.Name, Is.EqualTo("First"));
            Assert.That(first.ForceHidden && first.NoMiss, Is.True);
            Assert.That(first.CircleSize, Is.EqualTo(6.5f));
            Assert.That(first.ForceHardRock, Is.False);
            Assert.That(first.EnableHP, Is.False);

            var second = sections[1];
            Assert.That(second.EndTime, Is.EqualTo(-1));
            Assert.That(second.EnableHP && second.ForceHardRock && second.Gradual, Is.True);
            Assert.That(second.GradualAt.Value, Is.EqualTo(50f));
            Assert.That(second.GradualAt.IsDuration, Is.False);
            Assert.That(second.HP300, Is.EqualTo(-5f));
            Assert.That(second.HPStart, Is.EqualTo(50f));
            Assert.That(second.Max100s.Value, Is.EqualTo(40f));
            Assert.That(second.Max100s.IsPercent, Is.True);
            Assert.That(second.MaxMisses.Value, Is.EqualTo(3f));
            Assert.That(second.MaxMisses.IsPercent, Is.False);
            Assert.That(second.Max300s.Value, Is.Null);
            Assert.That(second.HPSliders.Hits, Is.EqualTo(HitResult.Ok));
            Assert.That(second.HPSliders.Misses, Is.True);
        }

        [Test]
        public void TestDeltaLazerSectionsAreImported()
        {
            var sections = decode("[BeatmapSectionGimmicks]\n0,1000,2000,ForceHidden=True\n").Gimmicks?.Sections;

            Assert.That(sections, Is.Not.Null.And.Count.EqualTo(1));
            Assert.That(sections![0].ForceHidden, Is.True);
        }

        [Test]
        public void TestInvalidTimesSkipLine()
        {
            var sections = decode("[Gimmicks]\n0,40640.10526315795,41824.3,HD\n1,4064010526315795,-1,FL\n2,x,-1,FL\n").Gimmicks!.Sections;

            Assert.That(sections, Has.Count.EqualTo(1));
            Assert.That(sections[0].StartTime, Is.EqualTo(40640.10526315795));
            Assert.That(sections[0].EndTime, Is.EqualTo(41824.3));
        }

        [Test]
        public void TestEncodeRoundTrip()
        {
            var section = new GimmickSection
            {
                Id = 3, StartTime = 1000, EndTime = 2500.5, Name = GimmickSection.SanitiseName("a|b // c"),
                ForceHidden = true, HideApproachCircles = true, ForceTraceable = true, ForceHardRock = true, ForceFlashlight = true, ForceSingleTap = true, ForceAlternate = true, ForceOneEye = true, ForceClickControl = true, ForceMetronome = true, ForceHitSounder = true,
                RemoveSelectedMods = true, FlashlightSize = 0.5f, FlashlightFadeIn = true, MetronomeTempoScale = 8, HitSounderBank = "Drum", HitSounderUseNoteSamples = false,
                SpeedMod = GimmickSpeedMod.DoubleTime, SpeedRate = 1.25f, SpeedInitialRate = 0.8f, SpeedFinalRate = 1.6f, SpeedAdjustPitch = true, MultiplySpeed = true,
                CircleSize = 7, ApproachRate = -2, OverallDifficulty = 9.5f, DrainRate = 8.5f, SliderTickRate = 2, Gradual = true, GradualAt = GradualTarget.Percent(50),
                HP300 = 1, HP100 = -2, HP50 = -3, HPMiss = -20, OffBeatHP = -5, OffBeatWindow = 25, HPStart = 50, HPCap = 80, NoDrain = true,
                HPSliders = new SliderRouting { Hits = HitResult.Great },
                NoMiss = true, NoSliderBreak = true, EnableAccuracy = true, SectionAccuracy = 95, PlayAccuracy = 90.5f,
                EnableCountLimits = true, Max300s = new CountLimit(10, true), Max100s = new CountLimit(2, false), Max50s = new CountLimit(0, false), MaxMisses = new CountLimit(5.5f, true),
                CountSliders = new SliderRouting { Misses = true },
            };

            var beatmap = decode(string.Empty);
            beatmap.Gimmicks = gimmicks(section);

            string encoded = encode(beatmap);
            var decoded = decode(encoded[encoded.IndexOf("[Gimmicks]", StringComparison.Ordinal)..]).Gimmicks!.Sections.Single();

            Assert.That(decoded.ToLegacyString(), Is.EqualTo(section.ToLegacyString()));
            Assert.That(decoded.Name, Is.EqualTo("ab / c"));
            Assert.That(decoded.DrainRate, Is.EqualTo(8.5f));
            Assert.That(decoded.GradualAt.Value, Is.EqualTo(50f));
            Assert.That(decoded.GradualAt.IsDuration, Is.False);
            Assert.That(decoded.EnableHP, Is.True);
            Assert.That(decoded.Max50s.Value, Is.EqualTo(0f), "a limit of 0 is kept");

            // a default section writes no keys, this one all of them.
            var empty = new GimmickSection();
            Assert.That(empty.ToLegacyString(), Is.EqualTo("0,0,-1,"));
            Assert.That(empty.EnableHP, Is.False);
            Assert.That(empty.HasHealthRules, Is.False);
            Assert.That(section.ToLegacyString().Split('|'), Has.Length.EqualTo(52));
            Assert.That(section.ToLegacyString(), Does.Contain("HPDrain=8.5"));
            Assert.That(section.ToLegacyString(), Does.Contain("GradualAt=50%"));

            // duration GradualAt round-trips cleanly in s and ms.
            var durationSec = new GimmickSection { Gradual = true, GradualAt = GradualTarget.Parse("20s") };
            Assert.That(durationSec.ToLegacyString(), Does.Contain("GradualAt=20s"));
            var decodedDur = GimmickSection.Parse(durationSec.ToLegacyString())!;
            Assert.That(decodedDur.GradualAt.IsDuration, Is.True);
            Assert.That(decodedDur.GradualAt.Value, Is.EqualTo(20000f));

            var durationMs = new GimmickSection { Gradual = true, GradualAt = GradualTarget.Parse("500ms") };
            Assert.That(durationMs.ToLegacyString(), Does.Contain("GradualAt=500ms"));
            var decodedMs = GimmickSection.Parse(durationMs.ToLegacyString())!;
            Assert.That(decodedMs.GradualAt.IsDuration, Is.True);
            Assert.That(decodedMs.GradualAt.Value, Is.EqualTo(500f));
        }

        [Test]
        public void TestNoGimmicksWritesNothing()
        {
            var beatmap = decode(string.Empty);

            Assert.That(beatmap.Gimmicks, Is.Null);
            Assert.That(encode(beatmap), Does.Not.Contain("Gimmicks]"));
        }

        [Test]
        public void TestPeriods()
        {
            var g = gimmicks(
                new GimmickSection { Id = 1, StartTime = 3000, EndTime = 4000 },
                new GimmickSection { Id = 0, StartTime = 0, EndTime = 10000, ForceFlashlight = true },
                new GimmickSection { Id = 2, StartTime = 12000, EndTime = -1, ForceFlashlight = true });

            Assert.That(g.Sections.Select(s => s.Id), Is.EqualTo(new[] { 0, 1, 2 }));

            // overlapping sections stack: the outer one still applies inside the inner one.
            var periods = g.GetPeriods(t => g.Sections.Any(s => s.Contains(t) && s.ForceFlashlight));
            Assert.That(periods.Select(p => (p.Start, p.End)), Is.EqualTo(new[] { (0d, 10000d), (12000d, double.MaxValue) }));
        }

        [Test]
        public void TestValueAt()
        {
            var g = gimmicks(
                new GimmickSection { StartTime = 1000, EndTime = 2000, CircleSize = 6 },
                new GimmickSection { StartTime = 2000, EndTime = 4000, CircleSize = 8, Gradual = true },
                new GimmickSection { StartTime = 2500, EndTime = 2600, ApproachRate = 9 });

            Assert.That(g.ValueAt(s => s.CircleSize, 500, 4, 10000), Is.EqualTo(4));
            Assert.That(g.ValueAt(s => s.CircleSize, 1500, 4, 10000), Is.EqualTo(6));
            // from the value before the section (the previous one ends where it starts) to its own.
            Assert.That(g.ValueAt(s => s.CircleSize, 3000, 4, 10000), Is.EqualTo(7));
            Assert.That(g.ValueAt(s => s.CircleSize, 2550, 4, 10000), Is.EqualTo(6.55f).Within(0.001), "a section without the value doesn't interrupt");
            Assert.That(g.ValueAt(s => s.CircleSize, 4500, 4, 10000), Is.EqualTo(4));
        }

        [Test]
        public void TestValueAtGradualAt()
        {
            var g = gimmicks(
                new GimmickSection { StartTime = 1000, EndTime = 2000, CircleSize = 6 },
                new GimmickSection { StartTime = 2000, EndTime = 4000, CircleSize = 8, Gradual = true, GradualAt = GradualTarget.Percent(50) });

            Assert.That(g.ValueAt(s => s.CircleSize, 2000, 4, 10000), Is.EqualTo(6));
            Assert.That(g.ValueAt(s => s.CircleSize, 2500, 4, 10000), Is.EqualTo(7));
            Assert.That(g.ValueAt(s => s.CircleSize, 3000, 4, 10000), Is.EqualTo(8), "reaches full value halfway");
            Assert.That(g.ValueAt(s => s.CircleSize, 3500, 4, 10000), Is.EqualTo(8), "holds after ramp end");
            Assert.That(g.ValueAt(s => s.CircleSize, 4000, 4, 10000), Is.EqualTo(8));
            Assert.That(g.ValueAt(s => s.CircleSize, 4500, 4, 10000), Is.EqualTo(4));

            // open-ended section uses map end for the ramp duration.
            var open = gimmicks(new GimmickSection { StartTime = 1000, EndTime = -1, CircleSize = 8, Gradual = true, GradualAt = GradualTarget.Percent(50) });
            Assert.That(open.ValueAt(s => s.CircleSize, 1500, 4, 3000), Is.EqualTo(6));
            Assert.That(open.ValueAt(s => s.CircleSize, 2000, 4, 3000), Is.EqualTo(8));
            Assert.That(open.ValueAt(s => s.CircleSize, 2500, 4, 3000), Is.EqualTo(8));

            // duration from section start (s and ms), clamped to section end.
            var dur = gimmicks(new GimmickSection { StartTime = 2000, EndTime = 6000, CircleSize = 8, Gradual = true, GradualAt = GradualTarget.Parse("1s") });
            Assert.That(dur.ValueAt(s => s.CircleSize, 2500, 4, 10000), Is.EqualTo(6));
            Assert.That(dur.ValueAt(s => s.CircleSize, 3000, 4, 10000), Is.EqualTo(8));
            Assert.That(dur.ValueAt(s => s.CircleSize, 5000, 4, 10000), Is.EqualTo(8));

            var clamped = gimmicks(new GimmickSection { StartTime = 2000, EndTime = 4000, CircleSize = 8, Gradual = true, GradualAt = GradualTarget.Parse("20s") });
            Assert.That(clamped.ValueAt(s => s.CircleSize, 3000, 4, 10000), Is.EqualTo(6), "duration past section end clamps to section end");
            Assert.That(clamped.ValueAt(s => s.CircleSize, 4000, 4, 10000), Is.EqualTo(8));
        }

        #endregion

        #region Mods

        [Test]
        public void TestModsWithoutGimmicksUnchanged()
        {
            var mods = new Mod[] { new OsuModHidden() };
            Assert.That(OsuGimmickMods.Apply(createWorking(null).Beatmap, mods), Is.SameAs(mods));
            Assert.That(OsuGimmickMods.Apply(beatmapWith(new GimmickSection { HP300 = 5 }), mods), Is.SameAs(mods));
        }

        [Test]
        public void TestForcedAndRemovedMods()
        {
            var forcing = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = 2000, ForceHidden = true, ForceFlashlight = true, ForceHardRock = true });

            var added = OsuGimmickMods.Apply(forcing, new Mod[] { new OsuModDoubleTime() });
            Assert.That(added.OfType<OsuModHidden>().Single().ActiveAt!(1500), Is.True);
            Assert.That(added.OfType<OsuModHidden>().Single().ActiveAt!(500), Is.False);
            Assert.That(periodsOf(added.OfType<OsuModFlashlight>().Single()), Is.EqualTo(new[] { (1000d, 2000d) }));
            Assert.That(added.OfType<OsuModFlashlight>().Single().ComboBasedSize.Value, Is.False);
            Assert.That(added.OfType<OsuModSectionDifficulty>().Count(), Is.EqualTo(1));

            // already selected and not removed: nothing new.
            var selected = new Mod[] { new OsuModHidden(), new OsuModFlashlight(), new OsuModHardRock() };
            Assert.That(OsuGimmickMods.Apply(forcing, selected), Is.EqualTo(selected));
            Assert.That(((OsuModHidden)selected[0]).ActiveAt!(1500), Is.True);
            Assert.That(((OsuModHidden)selected[0]).ActiveAt!(500), Is.True);

            forcing.Gimmicks!.Sections[0].RemoveSelectedMods = true;
            var removed = OsuGimmickMods.Apply(forcing, selected);
            Assert.That(removed.OfType<OsuModHidden>().Single(), Is.SameAs(selected[0]));
            Assert.That(((OsuModHidden)selected[0]).ActiveAt!(1500), Is.False);
            Assert.That(((OsuModHidden)selected[0]).ActiveAt!(2500), Is.True);
            Assert.That(periodsOf((OsuModFlashlight)selected[1]), Is.EqualTo(new[] { (double.MinValue, 1000d), (2000d, double.MaxValue) }));
            Assert.That(removed.OfType<OsuModSectionDifficulty>().Count(), Is.EqualTo(1));
        }

        [Test]
        public void TestHiddenLevelsAndTraceable()
        {
            var beatmap = beatmapWith(
                new GimmickSection { StartTime = 1000, EndTime = 2000, HideApproachCircles = true, RemoveClashingMods = true },
                new GimmickSection { StartTime = 3000, EndTime = 4000, ForceTraceable = true, RemoveClashingMods = true },
                new GimmickSection { StartTime = 5000, EndTime = 6000, ForceHidden = true, RemoveClashingMods = true });

            // nothing selected: one Hidden per level and Traceable.
            var mods = OsuGimmickMods.Apply(beatmap, Array.Empty<Mod>());
            var approachOnly = mods.OfType<OsuModHidden>().Single(h => h.OnlyFadeApproachCircles.Value);
            var full = mods.OfType<OsuModHidden>().Single(h => !h.OnlyFadeApproachCircles.Value);
            var traceable = mods.OfType<OsuModTraceable>().Single();

            Assert.That(new[] { 1500, 3500, 5500 }.Select(t => (approachOnly.ActiveAt!(t), full.ActiveAt!(t), traceable.ActiveAt!(t))),
                Is.EqualTo(new[] { (true, false, false), (false, false, true), (false, true, false) }));

            // full Hidden selected: it stays over the approach circle section, forced Traceable replaces it.
            var hidden = new OsuModHidden();
            mods = OsuGimmickMods.Apply(beatmap, new Mod[] { hidden });
            Assert.That(mods.OfType<OsuModHidden>().Single(), Is.SameAs(hidden));
            Assert.That(new[] { 500, 1500, 3500, 5500 }.Select(t => hidden.ActiveAt!(t)), Is.EqualTo(new[] { true, true, false, true }));
            Assert.That(mods.OfType<OsuModTraceable>().Single().ActiveAt!(3500), Is.True);

            // Traceable selected: forced Hidden replaces it.
            var selectedTraceable = new OsuModTraceable();
            OsuGimmickMods.Apply(beatmap, new Mod[] { selectedTraceable });
            Assert.That(new[] { 500, 1500, 3500, 5500 }.Select(t => selectedTraceable.ActiveAt!(t)), Is.EqualTo(new[] { true, false, true, false }));

            // without removing clashing mods, the selected one stays and the forced one is skipped.
            foreach (var section in beatmap.Gimmicks!.Sections)
                section.RemoveClashingMods = false;

            hidden = new OsuModHidden();
            mods = OsuGimmickMods.Apply(beatmap, new Mod[] { hidden });
            Assert.That(new[] { 500, 1500, 3500, 5500 }.Select(t => hidden.ActiveAt!(t)), Is.EqualTo(new[] { true, true, true, true }));
            Assert.That(mods.OfType<OsuModTraceable>(), Is.Empty);

            selectedTraceable = new OsuModTraceable();
            mods = OsuGimmickMods.Apply(beatmap, new Mod[] { selectedTraceable });
            Assert.That(new[] { 500, 1500, 3500, 5500 }.Select(t => selectedTraceable.ActiveAt!(t)), Is.EqualTo(new[] { true, true, true, true }));
            Assert.That(mods.OfType<OsuModHidden>(), Is.Empty);

            // and Reading counts full Hidden only.
            var hiddenAt = OsuGimmickMods.HiddenAt(beatmap, Array.Empty<Mod>())!;
            Assert.That(new[] { 1500, 3500, 5500 }.Select(t => hiddenAt(t)), Is.EqualTo(new[] { false, false, true }));
        }

        [Test]
        public void TestIncompatibleSelectedModsBlockForcing()
        {
            var beatmap = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = 2000, ForceHardRock = true, ForceSingleTap = true });

            Assert.That(OsuGimmickMods.Apply(beatmap, new Mod[] { new OsuModEasy() }).OfType<OsuModSectionDifficulty>(), Is.Empty);
            Assert.That(OsuGimmickMods.Apply(beatmap, new Mod[] { new OsuModAutoplay() }).OfType<InputBlockingMod>(), Is.Empty);
            Assert.That(OsuGimmickMods.Apply(beatmap, new Mod[] { new OsuModRelax() }).OfType<InputBlockingMod>(), Is.Empty);
            Assert.That(OsuGimmickMods.Apply(beatmap, Array.Empty<Mod>()).OfType<OsuModSingleTap>().Count(), Is.EqualTo(1));
        }

        [Test]
        public void TestForcedInputModReplacesSelected()
        {
            var beatmap = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = 2000, ForceSingleTap = true, RemoveClashingMods = true });

            var alternate = new OsuModAlternate();
            var mods = OsuGimmickMods.Apply(beatmap, new Mod[] { alternate });

            Assert.That(alternate.ActivePeriods!.Select(p => (p.Start, p.End)), Is.EqualTo(new[] { (double.MinValue, 1000d), (2000d, double.MaxValue) }));
            Assert.That(mods.OfType<OsuModSingleTap>().Single().ActivePeriods!.Select(p => (p.Start, p.End)), Is.EqualTo(new[] { (1000d, 2000d) }));

            // the same mod selected: nothing changes.
            var singleTap = new OsuModSingleTap();
            Assert.That(OsuGimmickMods.Apply(beatmap, new Mod[] { singleTap }), Has.Length.EqualTo(1));
            Assert.That(singleTap.ActivePeriods, Is.Null);
        }

        [Test]
        public void TestFlashlightSizeAndFadeIn()
        {
            var beatmap = beatmapWith(
                new GimmickSection { StartTime = 1000, EndTime = 2000, ForceFlashlight = true, FlashlightSize = 0.5f, Gradual = true, FlashlightFadeIn = true },
                new GimmickSection { StartTime = 2000, EndTime = 3000, ForceFlashlight = true, FlashlightSize = 2 });

            var flashlight = OsuGimmickMods.Apply(beatmap, Array.Empty<Mod>()).OfType<OsuModFlashlight>().Single();

            Assert.That(flashlight.ActivePeriods!.Select(p => (p.Period.Start, p.Period.End, p.FadeIn)), Is.EqualTo(new[] { (1000d, 3000d, 1000d) }));
            Assert.That(flashlight.SizeChanges, Is.EqualTo(new[] { (1000d, 0.5f, 1000d), (2000d, 2f, 200d), (3000d, 1f, 200d) }));

            // the selected flashlight keeps its size.
            var selected = new OsuModFlashlight();
            OsuGimmickMods.Apply(beatmap, new Mod[] { selected });
            Assert.That(selected.SizeChanges, Is.Null);
        }

        [Test]
        public void TestFlashlightSizeRamps()
        {
            // an open gradual section ramps until the last object (3500).
            var open = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = -1, ForceFlashlight = true, FlashlightSize = 0.5f, Gradual = true });
            Assert.That(OsuGimmickMods.Apply(open, Array.Empty<Mod>()).OfType<OsuModFlashlight>().Single().SizeChanges, Is.EqualTo(new[] { (1000d, 0.5f, 2500d) }));

            // a ramp continuing after a step inside it starts from the ramp's own value again.
            var stepInRamp = beatmapWith(
                new GimmickSection { StartTime = 1000, EndTime = 3000, ForceFlashlight = true, FlashlightSize = 2, Gradual = true },
                new GimmickSection { StartTime = 1500, EndTime = 2000, ForceFlashlight = true, FlashlightSize = 0.3f });

            Assert.That(OsuGimmickMods.Apply(stepInRamp, Array.Empty<Mod>()).OfType<OsuModFlashlight>().Single().SizeChanges, Is.EqualTo(new[]
            {
                (1000d, 1.25f, 500d), (1500d, 0.3f, 200d), (2000d, 1.5f, 0d), (2000d, 2f, 1000d), (3000d, 1f, 200d)
            }));

            // a 50% gradual section ramps over the first half, holds the second half, then resets at section end.
            var halfRamp = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = 2000, ForceFlashlight = true, FlashlightSize = 0.5f, Gradual = true, GradualAt = GradualTarget.Percent(50) });
            Assert.That(OsuGimmickMods.Apply(halfRamp, Array.Empty<Mod>()).OfType<OsuModFlashlight>().Single().SizeChanges, Is.EqualTo(new[]
            {
                (1000d, 0.5f, 500d), (2000d, 1f, 200d)
            }));

            // open-ended 50% gradual section ramps over half the remaining map (1000..3500 -> 1250 ms) and holds.
            var openHalfRamp = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = -1, ForceFlashlight = true, FlashlightSize = 0.5f, Gradual = true, GradualAt = GradualTarget.Percent(50) });
            Assert.That(OsuGimmickMods.Apply(openHalfRamp, Array.Empty<Mod>()).OfType<OsuModFlashlight>().Single().SizeChanges, Is.EqualTo(new[]
            {
                (1000d, 0.5f, 1250d)
            }));
        }

        [Test]
        public void TestRemovingOtherInputModForcesIt()
        {
            // the player has Single tap, the section removes Alternate: Alternate is forced, as the player doesn't have it.
            var beatmap = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = 2000, ForceAlternate = true, RemoveSelectedMods = true, RemoveClashingMods = true });

            var singleTap = new OsuModSingleTap();
            var mods = OsuGimmickMods.Apply(beatmap, new Mod[] { singleTap });

            Assert.That(singleTap.ActivePeriods!.Select(p => (p.Start, p.End)), Is.EqualTo(new[] { (double.MinValue, 1000d), (2000d, double.MaxValue) }));
            Assert.That(mods.OfType<OsuModAlternate>().Single().ActivePeriods!.Select(p => (p.Start, p.End)), Is.EqualTo(new[] { (1000d, 2000d) }));
        }

        [Test]
        public void TestIncompatibilityOfSelectedModCounts()
        {
            // Approach Different lists Hidden as incompatible, Hidden doesn't list it.
            var beatmap = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = 2000, ForceHidden = true });
            Assert.That(OsuGimmickMods.Apply(beatmap, new Mod[] { new OsuModApproachDifferent() }).OfType<OsuModHidden>(), Is.Empty);
        }

        [Test]
        public void TestForcedAndRemovedOneEye()
        {
            var ruleset = new OsuRuleset();
            var oneEyeMod = ruleset.CreateModFromAcronym("OE");
            var forcing = gimmicks(new GimmickSection { StartTime = 1000, EndTime = 2000, ForceOneEye = true });

            if (oneEyeMod == null)
            {
                // Without 0500 installed, One Eye defaults to no effect.
                var inputMods = Array.Empty<Mod>();
                Assert.That(OsuGimmickMods.Apply(beatmapWith(forcing.Sections[0]), inputMods), Is.SameAs(inputMods));
                return;
            }

            var plain = build(null);
            var halved = build(null, oneEyeMod);
            var forced = buildWithGimmicks(forcing);

            for (int i = 0; i < plain.Length; i++)
            {
                var expected = plain[i].StartTime >= 1000 && plain[i].StartTime <= 2000 ? halved[i] : plain[i];
                Assert.That(forced[i].TimePreempt, Is.EqualTo(expected.TimePreempt), $"forced OE object {i} preempt");
            }

            // Inverted when player already selected One Eye.
            var removing = gimmicks(new GimmickSection { StartTime = 1000, EndTime = 2000, ForceOneEye = true, RemoveSelectedMods = true });
            var removed = buildWithGimmicks(removing, ruleset.CreateModFromAcronym("OE")!);

            for (int i = 0; i < plain.Length; i++)
            {
                var expected = plain[i].StartTime >= 1000 && plain[i].StartTime <= 2000 ? plain[i] : halved[i];
                Assert.That(removed[i].TimePreempt, Is.EqualTo(expected.TimePreempt), $"removed OE object {i} preempt");
            }

            // Incompatible with Mafham if 0502 is present.
            if (ruleset.CreateModFromAcronym("MH") is Mod mafham)
                Assert.That(OsuGimmickMods.Apply(beatmapWith(forcing.Sections[0]), new[] { mafham }).OfType<OsuModSectionDifficulty>(), Is.Empty);
        }

        [Test]
        public void TestForcedAndRemovedClickControl()
        {
            var ruleset = new OsuRuleset();
            var ccMod = ruleset.CreateModFromAcronym("CC");
            var forcing = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = 2000, ForceClickControl = true });

            if (ccMod == null)
            {
                var inputMods = Array.Empty<Mod>();
                Assert.That(OsuGimmickMods.Apply(forcing, inputMods), Is.SameAs(inputMods));
                return;
            }

            var added = OsuGimmickMods.Apply(forcing, Array.Empty<Mod>());
            var forced = added.Single(m => m.Acronym == "CC");
            Assert.That(activePeriodsOf(forced), Is.EqualTo(new[] { (1000d, 2000d) }));

            // Already selected and not inverted: stays active for the whole map.
            var selected = ruleset.CreateModFromAcronym("CC")!;
            var kept = OsuGimmickMods.Apply(forcing, new[] { selected });
            Assert.That(kept, Has.Length.EqualTo(1));
            Assert.That(activePeriodsOf(selected), Is.Null);

            // Inverted when player already selected Click Control.
            forcing.Gimmicks!.Sections[0].RemoveSelectedMods = true;
            OsuGimmickMods.Apply(forcing, new[] { selected });
            Assert.That(activePeriodsOf(selected), Is.EqualTo(new[] { (double.MinValue, 1000d), (2000d, double.MaxValue) }));

            // Incompatible with Alternate, Single Tap, and Relax.
            forcing.Gimmicks.Sections[0].RemoveSelectedMods = false;
            Assert.That(OsuGimmickMods.Apply(forcing, new Mod[] { new OsuModAlternate() }).Where(m => m.Acronym == "CC"), Is.Empty);
            Assert.That(OsuGimmickMods.Apply(forcing, new Mod[] { new OsuModSingleTap() }).Where(m => m.Acronym == "CC"), Is.Empty);
            Assert.That(OsuGimmickMods.Apply(forcing, new Mod[] { new OsuModRelax() }).Where(m => m.Acronym == "CC"), Is.Empty);
        }

        [Test]
        public void TestForcedAndRemovedMetronome()
        {
            var ruleset = new OsuRuleset();
            var meMod = ruleset.CreateModFromAcronym("ME");
            var beatmap = beatmapWith(
                new GimmickSection { StartTime = 1000, EndTime = 2000, ForceMetronome = true },
                new GimmickSection { StartTime = 3000, EndTime = 4000, ForceMetronome = true, MetronomeTempoScale = 8 });

            if (meMod == null)
            {
                var inputMods = Array.Empty<Mod>();
                Assert.That(OsuGimmickMods.Apply(beatmap, inputMods), Is.SameAs(inputMods));
                return;
            }

            var added = OsuGimmickMods.Apply(beatmap, Array.Empty<Mod>()).Where(m => m.Acronym == "ME").ToArray();
            Assert.That(added, Has.Length.EqualTo(2));

            var defaultMe = added.Single(m => tempoScaleOf(m) == 4);
            var doubleMe = added.Single(m => tempoScaleOf(m) == 8);
            Assert.That(activePeriodsOf(defaultMe), Is.EqualTo(new[] { (1000d, 2000d) }));
            Assert.That(activePeriodsOf(doubleMe), Is.EqualTo(new[] { (3000d, 4000d) }));

            // Selected Metronome (1x) gets overridden during the 2x section.
            var selected = ruleset.CreateModFromAcronym("ME")!;
            var withSelected = OsuGimmickMods.Apply(beatmap, new[] { selected }).Where(m => m.Acronym == "ME").ToArray();
            Assert.That(withSelected, Has.Length.EqualTo(2));
            Assert.That(activePeriodsOf(selected), Is.EqualTo(new[] { (double.MinValue, 3000d), (4000d, double.MaxValue) }));
            Assert.That(activePeriodsOf(withSelected.Single(m => !ReferenceEquals(m, selected))), Is.EqualTo(new[] { (3000d, 4000d) }));

            // Inverted section removes selected Metronome.
            var removing = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = 2000, ForceMetronome = true, RemoveSelectedMods = true });
            var selectedRemove = ruleset.CreateModFromAcronym("ME")!;
            OsuGimmickMods.Apply(removing, new[] { selectedRemove });
            Assert.That(activePeriodsOf(selectedRemove), Is.EqualTo(new[] { (double.MinValue, 1000d), (2000d, double.MaxValue) }));
        }

        private static int tempoScaleOf(Mod mod)
            => ((osu.Framework.Bindables.BindableInt)mod.GetType().GetProperty("TempoScale")!.GetValue(mod)!).Value;

        [Test]
        public void TestForcedAndRemovedHitSounder()
        {
            var ruleset = new OsuRuleset();
            var hsMod = ruleset.CreateModFromAcronym("HS");
            var beatmap = beatmapWith(
                new GimmickSection { StartTime = 1000, EndTime = 2000, ForceHitSounder = true },
                new GimmickSection { StartTime = 3000, EndTime = 4000, ForceHitSounder = true, HitSounderBank = "Drum", HitSounderUseNoteSamples = false });

            if (hsMod == null)
            {
                var inputMods = Array.Empty<Mod>();
                Assert.That(OsuGimmickMods.Apply(beatmap, inputMods), Is.SameAs(inputMods));
                return;
            }

            var added = OsuGimmickMods.Apply(beatmap, Array.Empty<Mod>()).Where(m => m.Acronym == "HS").ToArray();
            Assert.That(added, Has.Length.EqualTo(2));

            var defaultHs = added.Single(m => hitSounderBankOf(m) == "Auto" && hitSounderUseNotesOf(m));
            var drumHs = added.Single(m => hitSounderBankOf(m) == "Drum" && !hitSounderUseNotesOf(m));
            Assert.That(activePeriodsOf(defaultHs), Is.EqualTo(new[] { (1000d, 2000d) }));
            Assert.That(activePeriodsOf(drumHs), Is.EqualTo(new[] { (3000d, 4000d) }));

            // Selected Hit Sounder gets overridden during the custom-bank section.
            var selected = ruleset.CreateModFromAcronym("HS")!;
            var withSelected = OsuGimmickMods.Apply(beatmap, new[] { selected }).Where(m => m.Acronym == "HS").ToArray();
            Assert.That(withSelected, Has.Length.EqualTo(2));
            Assert.That(activePeriodsOf(selected), Is.EqualTo(new[] { (double.MinValue, 3000d), (4000d, double.MaxValue) }));
            Assert.That(activePeriodsOf(withSelected.Single(m => !ReferenceEquals(m, selected))), Is.EqualTo(new[] { (3000d, 4000d) }));

            // Inverted section removes selected Hit Sounder.
            var removing = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = 2000, ForceHitSounder = true, RemoveSelectedMods = true });
            var selectedRemove = ruleset.CreateModFromAcronym("HS")!;
            OsuGimmickMods.Apply(removing, new[] { selectedRemove });
            Assert.That(activePeriodsOf(selectedRemove), Is.EqualTo(new[] { (double.MinValue, 1000d), (2000d, double.MaxValue) }));

            // Incompatible with Autoplay and Relax.
            Assert.That(OsuGimmickMods.Apply(beatmap, new Mod[] { new OsuModAutoplay() }).Where(m => m.Acronym == "HS"), Is.Empty);
            Assert.That(OsuGimmickMods.Apply(beatmap, new Mod[] { new OsuModRelax() }).Where(m => m.Acronym == "HS"), Is.Empty);
        }

        private static string hitSounderBankOf(Mod mod)
        {
            object bindable = mod.GetType().GetProperty("Bank")!.GetValue(mod)!;
            return bindable.GetType().GetProperty("Value")!.GetValue(bindable)!.ToString()!;
        }

        private static bool hitSounderUseNotesOf(Mod mod)
            => ((osu.Framework.Bindables.BindableBool)mod.GetType().GetProperty("UseNoteSamples")!.GetValue(mod)!).Value;

        [Test]
        public void TestSectionSpeedModsAndInvertAndMultiply()
        {
            var beatmap = beatmapWith(
                new GimmickSection { StartTime = 1000, EndTime = 2000, SpeedMod = GimmickSpeedMod.DoubleTime },
                new GimmickSection { StartTime = 2500, EndTime = 3500, SpeedMod = GimmickSpeedMod.HalfTime, SpeedRate = 0.6f, SpeedAdjustPitch = true },
                new GimmickSection { StartTime = 4000, EndTime = 5000, SpeedMod = GimmickSpeedMod.Nightcore, SpeedRate = 1.8f },
                new GimmickSection { StartTime = 5500, EndTime = 6500, SpeedMod = GimmickSpeedMod.WindUp, SpeedInitialRate = 1.0f, SpeedFinalRate = 1.5f });

            var speed = OsuGimmickMods.Apply(beatmap, Array.Empty<Mod>()).OfType<OsuModSectionSpeed>().Single();
            speed.ApplyToBeatmap(beatmap);

            // Outside sections -> 1.0x.
            Assert.That(speed.EvaluateAt(500), Is.EqualTo((1.0, 1.0, false)));
            // DT default -> tempo 1.5, freq 1.0.
            Assert.That(speed.EvaluateAt(1500), Is.EqualTo((1.0, 1.5, false)));
            // HT custom 0.6 with AdjustPitch -> freq 0.6, tempo 1.0.
            var htState = speed.EvaluateAt(3000);
            Assert.That(htState.Frequency, Is.EqualTo(0.6).Within(1e-4));
            Assert.That(htState.Tempo, Is.EqualTo(1.0).Within(1e-4));
            // NC 1.8 -> constant freq 1.5, tempo 1.2, drum beat active.
            var ncState = speed.EvaluateAt(4500);
            Assert.That(ncState.Frequency, Is.EqualTo(1.5).Within(1e-4));
            Assert.That(ncState.Tempo, Is.EqualTo(1.2).Within(1e-4));
            Assert.That(ncState.NightcoreBeatActive, Is.True);
            // WU 1.0 -> 1.5 across 5500..6500: midpoint is 1.25 with pitch adjusted by default.
            var wuMid = speed.EvaluateAt(6000);
            Assert.That(wuMid.Frequency, Is.EqualTo(1.25).Within(1e-3));
            Assert.That(wuMid.Tempo, Is.EqualTo(1.0).Within(1e-3));

            // Override (removing clashing mods) vs Multiply with selected DT 1.5x.
            var dt = new OsuModDoubleTime();
            var overrideMap = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = 2000, SpeedMod = GimmickSpeedMod.HalfTime });
            Assert.That(OsuGimmickMods.Apply(overrideMap, new Mod[] { dt }).OfType<OsuModSectionSpeed>(), Is.Empty);

            overrideMap.Gimmicks!.Sections[0].RemoveClashingMods = true;
            var overrideSpeed = OsuGimmickMods.Apply(overrideMap, new Mod[] { dt }).OfType<OsuModSectionSpeed>().Single();
            Assert.That(overrideSpeed.EffectiveRateAt(500), Is.EqualTo(1.5).Within(1e-4));
            Assert.That(overrideSpeed.EffectiveRateAt(1500), Is.EqualTo(0.75).Within(1e-4));

            overrideMap.Gimmicks.Sections[0].MultiplySpeed = true;
            overrideMap.Gimmicks.Sections[0].RemoveClashingMods = false;
            var mulSpeed = OsuGimmickMods.Apply(overrideMap, new Mod[] { dt }).OfType<OsuModSectionSpeed>().Single();
            Assert.That(mulSpeed.EffectiveRateAt(1500), Is.EqualTo(1.125).Within(1e-4));

            // Invert removes selected DT (and DT+Invert also removes selected NC + mutes NC drums).
            var invertDt = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = 2000, SpeedMod = GimmickSpeedMod.DoubleTime, RemoveSelectedMods = true });
            var invDtSpeed = OsuGimmickMods.Apply(invertDt, new Mod[] { new OsuModDoubleTime() }).OfType<OsuModSectionSpeed>().Single();
            Assert.That(invDtSpeed.EffectiveRateAt(500), Is.EqualTo(1.5).Within(1e-4));
            Assert.That(invDtSpeed.EffectiveRateAt(1500), Is.EqualTo(1.0).Within(1e-4));

            var invNcSpeed = OsuGimmickMods.Apply(invertDt, new Mod[] { new OsuModNightcore() }).OfType<OsuModSectionSpeed>().Single();
            Assert.That(invNcSpeed.EvaluateAt(500), Is.EqualTo((1.5, 1.0, true)));
            Assert.That(invNcSpeed.EvaluateAt(1500), Is.EqualTo((1.0, 1.0, false)));

            // Adaptive Speed blocks forcing speed mods.
            Assert.That(OsuGimmickMods.Apply(beatmap, new Mod[] { new ModAdaptiveSpeed() }).OfType<OsuModSectionSpeed>(), Is.Empty);
        }

        [Test]
        public void TestSectionSpeedGradualDaycoreWindDownAndClamp()
        {
            // Gradual DT reaching 1.5x at 50% of 1000..3000 -> 1.25x at 1500, 1.5x at 2000+.
            var gradualMap = beatmapWith(new GimmickSection
            {
                StartTime = 1000,
                EndTime = 3000,
                SpeedMod = GimmickSpeedMod.DoubleTime,
                Gradual = true,
                GradualAt = GradualTarget.Percent(50),
            });
            var gradualSpeed = OsuGimmickMods.Apply(gradualMap, Array.Empty<Mod>()).OfType<OsuModSectionSpeed>().Single();
            gradualSpeed.ApplyToBeatmap(gradualMap);
            Assert.That(gradualSpeed.EffectiveRateAt(1000), Is.EqualTo(1.0).Within(1e-4));
            Assert.That(gradualSpeed.EffectiveRateAt(1500), Is.EqualTo(1.25).Within(1e-4));
            Assert.That(gradualSpeed.EffectiveRateAt(2000), Is.EqualTo(1.5).Within(1e-4));
            Assert.That(gradualSpeed.EffectiveRateAt(2500), Is.EqualTo(1.5).Within(1e-4));

            // Daycore keeps 0.75 pitch; WindDown ramps 1.2 -> 0.6 over first 1s (GradualAt=1s).
            var dcWdMap = beatmapWith(
                new GimmickSection { StartTime = 0, EndTime = 1000, SpeedMod = GimmickSpeedMod.Daycore, SpeedRate = 0.6f },
                new GimmickSection { StartTime = 2000, EndTime = 6000, SpeedMod = GimmickSpeedMod.WindDown, SpeedInitialRate = 1.2f, SpeedFinalRate = 0.6f, GradualAt = GradualTarget.DurationMs(1000) });
            var dcWd = OsuGimmickMods.Apply(dcWdMap, Array.Empty<Mod>()).OfType<OsuModSectionSpeed>().Single();
            dcWd.ApplyToBeatmap(dcWdMap);
            var dcState = dcWd.EvaluateAt(500);
            Assert.That(dcState.Frequency, Is.EqualTo(0.75).Within(1e-4));
            Assert.That(dcState.Tempo, Is.EqualTo(0.8).Within(1e-4));
            Assert.That(dcState.NightcoreBeatActive, Is.False);
            Assert.That(dcWd.EffectiveRateAt(2500), Is.EqualTo(0.9).Within(1e-3));
            Assert.That(dcWd.EffectiveRateAt(3000), Is.EqualTo(0.6).Within(1e-3));
            Assert.That(dcWd.EffectiveRateAt(5000), Is.EqualTo(0.6).Within(1e-3));

            // Multiply mode clamps at [0.25, 4.0].
            var dt2 = new OsuModDoubleTime { SpeedChange = { Value = 2.0 } };
            var htHalf = new OsuModHalfTime { SpeedChange = { Value = 0.5 } };
            var clampHighMap = beatmapWith(new GimmickSection { StartTime = 0, EndTime = 2000, SpeedMod = GimmickSpeedMod.DoubleTime, SpeedRate = 3.0f, MultiplySpeed = true });
            var clampHigh = OsuGimmickMods.Apply(clampHighMap, new Mod[] { dt2 }).OfType<OsuModSectionSpeed>().Single();
            Assert.That(clampHigh.EffectiveRateAt(1000), Is.EqualTo(OsuModSectionSpeed.MAX_RATE).Within(1e-4));

            var clampLowMap = beatmapWith(new GimmickSection { StartTime = 0, EndTime = 2000, SpeedMod = GimmickSpeedMod.HalfTime, SpeedRate = 0.4f, MultiplySpeed = true });
            var clampLow = OsuGimmickMods.Apply(clampLowMap, new Mod[] { htHalf }).OfType<OsuModSectionSpeed>().Single();
            Assert.That(clampLow.EffectiveRateAt(1000), Is.EqualTo(OsuModSectionSpeed.MIN_RATE).Within(1e-4));

            // Supported overlay acronyms include Wave 1 + Wave 2 mods.
            var ruleset = new OsuRuleset();
            foreach (string acronym in new[] { "HD", "TC", "HR", "FL", "SG", "AL", "DT", "NC", "HT", "DC", "WU", "WD" })
                Assert.That(GimmickModSelectOverlay.IsSupportedMod(ruleset.CreateModFromAcronym(acronym)!), Is.True, acronym);
        }

        private static (double, double)[]? activePeriodsOf(Mod mod)
            => (mod.GetType().GetProperty("ActivePeriods")?.GetValue(mod) as System.Collections.Generic.IReadOnlyList<Period>)?.Select(p => (p.Start, p.End)).ToArray();

        #endregion

        #region Playable beatmap and star rating

        [Test]
        public void TestForcedHardRockAndHidden()
        {
            var forcing = gimmicks(new GimmickSection { StartTime = 1000, EndTime = 2000, ForceHardRock = true, ForceHidden = true });

            var plain = build(null);
            var gimmick = buildWithGimmicks(forcing);

            for (int i = 0; i < plain.Length; i++)
            {
                bool inSection = plain[i].StartTime >= 1000 && plain[i].StartTime <= 2000;

                Assert.That(gimmick[i].Y, Is.EqualTo(inSection ? 384 - plain[i].Y : plain[i].Y), $"object {i} position");
                Assert.That(gimmick[i].Scale, inSection ? Is.LessThan(plain[i].Scale) : Is.EqualTo(plain[i].Scale), $"object {i} scale");
                Assert.That(gimmick[i].TimePreempt, inSection ? Is.LessThan(plain[i].TimePreempt) : Is.EqualTo(plain[i].TimePreempt), $"object {i} preempt");
                Assert.That(gimmick[i].TimeFadeIn, inSection ? Is.EqualTo(gimmick[i].TimePreempt * OsuModHidden.FADE_IN_DURATION_MULTIPLIER) : Is.EqualTo(plain[i].TimeFadeIn),
                    $"object {i} fade in");
            }
        }

        [Test]
        public void TestRemovedHardRock()
        {
            var removing = gimmicks(new GimmickSection { StartTime = 1000, EndTime = 2000, ForceHardRock = true, RemoveSelectedMods = true });

            var plain = build(null);
            var hardRock = build(null, new OsuModHardRock());
            var gimmick = buildWithGimmicks(removing, new OsuModHardRock());

            for (int i = 0; i < plain.Length; i++)
            {
                var expected = plain[i].StartTime >= 1000 && plain[i].StartTime <= 2000 ? plain[i] : hardRock[i];
                Assert.That(gimmick[i].Position, Is.EqualTo(expected.Position), $"object {i} position");
                Assert.That(gimmick[i].Scale, Is.EqualTo(expected.Scale), $"object {i} scale");
            }
        }

        [Test]
        public void TestSectionDifficulty()
        {
            // the beatmap is CS / AR / OD 5.
            var section = gimmicks(new GimmickSection { StartTime = 1000, EndTime = 2000, CircleSize = 7, ApproachRate = 9, OverallDifficulty = 8 });

            var plain = build(null);
            var gimmick = buildWithGimmicks(section);
            var adjusted = build(null, new OsuModDifficultyAdjust { CircleSize = { Value = 7 }, ApproachRate = { Value = 9 }, OverallDifficulty = { Value = 8 } });

            for (int i = 0; i < plain.Length; i++)
            {
                var expected = plain[i].StartTime >= 1000 && plain[i].StartTime <= 2000 ? adjusted[i] : plain[i];
                Assert.That((gimmick[i].Scale, gimmick[i].TimePreempt, gimmick[i].Great), Is.EqualTo((expected.Scale, expected.TimePreempt, expected.Great)), $"object {i}");
            }

            // selected difficulty mods apply on top: Easy halves the section's circle size.
            var easy = buildWithGimmicks(section, new OsuModEasy());
            var halved = build(null, new OsuModDifficultyAdjust { CircleSize = { Value = 3.5f } });
            Assert.That(easy[2].Scale, Is.EqualTo(halved[2].Scale));

            // gradual: the circles get smaller one by one.
            var gradual = buildWithGimmicks(gimmicks(new GimmickSection { StartTime = 0, EndTime = 3500, CircleSize = 10, Gradual = true }));
            for (int i = 1; i < gradual.Length; i++)
                Assert.That(gradual[i].Scale, Is.LessThan(gradual[i - 1].Scale), $"object {i}");
        }

        [Test]
        public void TestSectionTickRate()
        {
            var plain = createSliderWorking(null).GetPlayableBeatmap(new OsuRuleset().RulesetInfo);
            var faster = createSliderWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, SliderTickRate = 4 }));
            var gimmick = faster.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, OsuGimmickMods.Apply(faster.Beatmap, Array.Empty<Mod>()));

            Assert.That(ticks(gimmick), Is.GreaterThan(ticks(plain)));

            static int ticks(IBeatmap b) => b.HitObjects.SelectMany(h => h.NestedHitObjects).OfType<SliderTick>().Count();
        }

        [Test]
        public void TestForcedHiddenRaisesStarRating()
        {
            var ruleset = new OsuRuleset();
            var plain = createWorking(null);
            var forced = createWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, ForceHidden = true }));

            double plainStars = ruleset.CreateDifficultyCalculator(plain).Calculate().StarRating;
            double forcedStars = ruleset.CreateDifficultyCalculator(forced).Calculate().StarRating;
            double hiddenStars = ruleset.CreateDifficultyCalculator(plain).Calculate(new Mod[] { new OsuModHidden() }).StarRating;

            Assert.That(forcedStars, Is.GreaterThan(plainStars));
            Assert.That(forcedStars, Is.EqualTo(hiddenStars).Within(0.0001));
        }

        [Test]
        public void TestSectionDifficultyRaisesStarRating()
        {
            var ruleset = new OsuRuleset();
            var section = createWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, CircleSize = 9, ApproachRate = 10 }));

            double plainStars = ruleset.CreateDifficultyCalculator(createWorking(null)).Calculate().StarRating;
            double sectionStars = ruleset.CreateDifficultyCalculator(section).Calculate().StarRating;

            Assert.That(sectionStars, Is.GreaterThan(plainStars));
        }

        [Test]
        public void TestForcedSpeedAffectsStarRating()
        {
            var ruleset = new OsuRuleset();
            var plain = createWorking(null);
            var forcedDt = createWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, SpeedMod = GimmickSpeedMod.DoubleTime }));
            var forcedHt = createWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, SpeedMod = GimmickSpeedMod.HalfTime }));
            var partialDt = createWorking(gimmicks(new GimmickSection { StartTime = 1500, EndTime = 3500, SpeedMod = GimmickSpeedMod.DoubleTime }));

            double plainStars = ruleset.CreateDifficultyCalculator(plain).Calculate().StarRating;
            double dtStars = ruleset.CreateDifficultyCalculator(plain).Calculate(new Mod[] { new OsuModDoubleTime() }).StarRating;
            double htStars = ruleset.CreateDifficultyCalculator(plain).Calculate(new Mod[] { new OsuModHalfTime() }).StarRating;
            double forcedDtStars = ruleset.CreateDifficultyCalculator(forcedDt).Calculate().StarRating;
            double forcedHtStars = ruleset.CreateDifficultyCalculator(forcedHt).Calculate().StarRating;
            double partialDtStars = ruleset.CreateDifficultyCalculator(partialDt).Calculate().StarRating;

            Assert.That(forcedDtStars, Is.EqualTo(dtStars).Within(0.0001));
            Assert.That(forcedHtStars, Is.EqualTo(htStars).Within(0.0001));
            Assert.That(partialDtStars, Is.GreaterThan(plainStars));
            Assert.That(partialDtStars, Is.LessThanOrEqualTo(dtStars + 0.0001));
        }

        [Test]
        public void TestForcedFlashlightCountsInPerformance()
        {
            var ruleset = new OsuRuleset();
            var forced = createWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, ForceFlashlight = true }));
            var plain = createWorking(null);
            var flashlight = new Mod[] { new OsuModFlashlight() };

            var forcedAttributes = (OsuDifficultyAttributes)ruleset.CreateDifficultyCalculator(forced).Calculate();
            var selectedAttributes = (OsuDifficultyAttributes)ruleset.CreateDifficultyCalculator(plain).Calculate(flashlight);

            Assert.That(forcedAttributes.FlashlightDifficulty, Is.EqualTo(selectedAttributes.FlashlightDifficulty).Within(0.0001));
            Assert.That(perfectPerformance(forced, forcedAttributes, Array.Empty<Mod>()),
                Is.EqualTo(perfectPerformance(plain, selectedAttributes, flashlight)).Within(0.01));
        }

        [Test]
        public void TestForcedSpeedCountsInPerformance()
        {
            var ruleset = new OsuRuleset();
            var forced = createWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, SpeedMod = GimmickSpeedMod.DoubleTime }));
            var plain = createWorking(null);
            var doubleTime = new Mod[] { new OsuModDoubleTime() };

            var forcedAttributes = ruleset.CreateDifficultyCalculator(forced).Calculate();
            var selectedAttributes = ruleset.CreateDifficultyCalculator(plain).Calculate(doubleTime);

            Assert.That(perfectPerformance(forced, forcedAttributes, Array.Empty<Mod>()),
                Is.EqualTo(perfectPerformance(plain, selectedAttributes, doubleTime)).Within(0.05));
        }

        [Test]
        public void TestPerformanceWithoutGimmicksUnchanged()
        {
            var plain = createWorking(null);
            var attributes = new OsuRuleset().CreateDifficultyCalculator(plain).Calculate();

            Assert.That(OsuGimmickDifficultyCalculator.TryGetTiming(attributes, out _), Is.False);
        }

        private static double perfectPerformance(TestWorkingBeatmap working, DifficultyAttributes attributes, Mod[] mods)
        {
            var ruleset = new OsuRuleset();
            var playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, OsuGimmickMods.Apply(working.Beatmap, mods));
            var processor = ruleset.CreateScoreProcessor();
            processor.Mods.Value = mods;
            processor.ApplyBeatmap(playable);

            var score = new ScoreInfo(working.BeatmapInfo, ruleset.RulesetInfo)
            {
                Accuracy = 1,
                MaxCombo = processor.MaximumCombo,
                Mods = mods,
                Statistics = processor.MaximumStatistics.ToDictionary(),
            };

            return ruleset.CreatePerformanceCalculator()!.Calculate(score, attributes).Total;
        }

#if PATCHSU_EXTENDED_DIFFICULTY
        [Test]
        public void TestExtendedMapAndSectionRoundTrip()
        {
            var beatmap = decode(string.Empty);
            beatmap.Difficulty.ApproachRate = 12.5f;
            beatmap.Gimmicks = gimmicks(new GimmickSection { StartTime = 500, EndTime = 1500, ApproachRate = -15 });

            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(encode(beatmap)));
            using var reader = new LineBufferedReader(stream);
            var decoded = new LegacyBeatmapDecoder().Decode(reader);

            Assert.That(decoded.Difficulty.ApproachRate, Is.EqualTo(12.5f));
            Assert.That(decoded.Gimmicks!.Sections.Single().ApproachRate, Is.EqualTo(-15));
        }

        [Test]
        public void TestPastLazerLimitsCountsRealObjectsOnly()
        {
            // a section past lazer's limits over real objects.
            Assert.That(past(createWorking(gimmicks(new GimmickSection { StartTime = 900, EndTime = 1100, ApproachRate = 12 }))), Is.True);
            Assert.That(past(createWorking(gimmicks(new GimmickSection { StartTime = 900, EndTime = 1100, ApproachRate = 11 }))), Is.False, "lazer's AR 11");
            Assert.That(past(createWorking(gimmicks(new GimmickSection { StartTime = 900, EndTime = 1100, DrainRate = 13 }))), Is.True, "section HP");

            // the same section over a decoy and a fake note only.
            var decoys = createWorking(gimmicks(new GimmickSection { StartTime = 900, EndTime = 1600, ApproachRate = 12, DrainRate = 13 }));
            decoys.Beatmap.HitObjects[2].Gimmick = new HitObjectGimmick { IsDecoy = true };
            decoys.Beatmap.HitObjects[3].Gimmick = new HitObjectGimmick { IsFakeNote = true };
            Assert.That(past(decoys), Is.False, "decoys and fake notes");

            // per-object values, and a section bringing an extended map back for every real object.
            var perObject = createWorking(null);
            perObject.Beatmap.HitObjects[4].Gimmick = new HitObjectGimmick { CircleSize = 11.5f };
            Assert.That(past(perObject), Is.True, "per-object CS");

            var extendedMap = createWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, ApproachRate = 9 }));
            extendedMap.Beatmap.Difficulty.ApproachRate = 12;
            Assert.That(past(extendedMap), Is.False, "every real object plays the section's AR");

            static bool past(TestWorkingBeatmap working)
                => PatchsuDifficultyLimits.IsPastLazerLimits(working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, OsuGimmickMods.Apply(working.Beatmap, Array.Empty<Mod>())), 0);
        }

        [Test]
        public void TestSectionDifficultyUsesExtendedLimits()
        {
            // patch 13 built in: sections and per-object gimmicks go past lazer's ranges.
            var vanillaMax = buildWithGimmicks(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, CircleSize = 11, ApproachRate = 11, OverallDifficulty = 11 }));
            var extended = buildWithGimmicks(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, CircleSize = 11.5f, ApproachRate = 12.5f, OverallDifficulty = 13 }));

            Assert.That(extended[1].Scale, Is.LessThan(vanillaMax[1].Scale), "CS past 11");
            Assert.That(extended[1].TimePreempt, Is.LessThan(vanillaMax[1].TimePreempt), "AR past 11");
            Assert.That(extended[1].Great, Is.LessThan(vanillaMax[1].Great), "OD past 11");

            var working = createWorking(null);
            working.Beatmap.HitObjects[1].Gimmick = new HitObjectGimmick { ApproachRate = 12.5f };
            var obj = (OsuHitObject)working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, OsuGimmickMods.Apply(working.Beatmap, Array.Empty<Mod>())).HitObjects[1];
            Assert.That(obj.TimePreempt, Is.EqualTo(extended[1].TimePreempt), "per-object AR past 11");

            // star rating follows the section's extended AR.
            var ruleset = new OsuRuleset();
            double arElevenStars = ruleset.CreateDifficultyCalculator(createWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, ApproachRate = 11 }))).Calculate().StarRating;
            double arExtendedStars = ruleset.CreateDifficultyCalculator(createWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, ApproachRate = 12.5f }))).Calculate().StarRating;
            Assert.That(arExtendedStars, Is.GreaterThan(arElevenStars), "SR with AR past 11");

            // passive drain follows HP past 10.
            var (hpTen, _) = createHealthProcessorWithMods(Array.Empty<Mod>(), new GimmickSection { StartTime = 1000, EndTime = 2000, DrainRate = 10 });
            var (hpTwenty, _) = createHealthProcessorWithMods(Array.Empty<Mod>(), new GimmickSection { StartTime = 1000, EndTime = 2000, DrainRate = 20 });
            Assert.That(hpTwenty.GetDrainRateAt(1500), Is.GreaterThan(hpTen.GetDrainRateAt(1500)), "HP drain past 10");

            // and below lazer's 0 (AR below -10).
            var vanillaMin = buildWithGimmicks(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, CircleSize = 0, ApproachRate = -10, OverallDifficulty = 0 }));
            var negative = buildWithGimmicks(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, CircleSize = -5, ApproachRate = -15, OverallDifficulty = -5 }));

            Assert.That(negative[1].Scale, Is.GreaterThan(vanillaMin[1].Scale), "CS below 0");
            Assert.That(negative[1].TimePreempt, Is.GreaterThan(vanillaMin[1].TimePreempt), "AR below -10");
            Assert.That(negative[1].Great, Is.GreaterThan(vanillaMin[1].Great), "OD below 0");

            var (hpZero, _) = createHealthProcessorWithMods(Array.Empty<Mod>(), new GimmickSection { StartTime = 1000, EndTime = 2000, DrainRate = 0 });
            var (hpNegative, _) = createHealthProcessorWithMods(Array.Empty<Mod>(), new GimmickSection { StartTime = 1000, EndTime = 2000, DrainRate = -1 });
            Assert.That(hpNegative.GetDrainRateAt(1500), Is.LessThan(hpZero.GetDrainRateAt(1500)), "HP drain below 0");
        }
#endif

        #endregion

        #region Health and fail rules

        [Test]
        public void TestNoMissFails()
        {
            var (processor, objects) = createHealthProcessor(new GimmickSection { StartTime = 1000, EndTime = 2000, NoMiss = true });

            apply(processor, objects[0], HitResult.Miss);
            Assert.That(processor.HasFailed, Is.False, "miss outside the section");

            apply(processor, objects.First(h => h.StartTime >= 1000), HitResult.Miss);
            Assert.That(processor.HasFailed, Is.True);
        }

        [Test]
        public void TestNoSliderBreak()
        {
            var playable = createSliderWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, NoSliderBreak = true })).GetPlayableBeatmap(new OsuRuleset().RulesetInfo);
            var processor = new OsuGimmickHealthProcessor(0);
            processor.ApplyBeatmap(playable);

            var slider = (Slider)playable.HitObjects[0];

            apply(processor, slider.HeadCircle, HitResult.Great);
            apply(processor, slider.NestedHitObjects.OfType<SliderTick>().First(), HitResult.LargeTickHit);
            Assert.That(processor.HasFailed, Is.False);

            apply(processor, slider.TailCircle, HitResult.IgnoreMiss);
            Assert.That(processor.HasFailed, Is.True, "a missed slider end fails");
        }

        [Test]
        public void TestCountLimitAndRevert()
        {
            var (processor, objects) = createHealthProcessor(new GimmickSection { StartTime = 0, EndTime = -1, EnableCountLimits = true, Max100s = new CountLimit(1, false) });

            apply(processor, objects[0], HitResult.Ok);
            var second = apply(processor, objects[1], HitResult.Ok);
            Assert.That(processor.HasFailed, Is.True);

            processor.RevertResult(second);
            Assert.That(processor.HasFailed, Is.False);

            apply(processor, objects[1], HitResult.Great);
            Assert.That(processor.HasFailed, Is.False, "reverted 100 isn't counted any more");
        }

        [Test]
        public void TestPercentCountLimit()
        {
            // 8 notes, at most 25% misses: the third one fails.
            var (processor, objects) = createHealthProcessor(new GimmickSection { StartTime = 0, EndTime = -1, EnableCountLimits = true, MaxMisses = CountLimit.Parse("25%") });

            apply(processor, objects[0], HitResult.Miss);
            apply(processor, objects[1], HitResult.Miss);
            Assert.That(processor.HasFailed, Is.False);

            apply(processor, objects[2], HitResult.Miss);
            Assert.That(processor.HasFailed, Is.True);
        }

        [Test]
        public void TestAccuracyRequirementAtSectionEnd()
        {
            var (processor, objects) = createHealthProcessor(new GimmickSection { StartTime = 0, EndTime = 1999, EnableAccuracy = true, SectionAccuracy = 90 });
            var inSection = objects.Where(h => h.StartTime <= 1999).ToArray();

            apply(processor, inSection[0], HitResult.Meh);
            Assert.That(processor.HasFailed, Is.False, "not checked before the section ends");

            for (int i = 1; i < inSection.Length; i++)
                apply(processor, inSection[i], HitResult.Great);

            // 1 × 50 + 3 × 300 = 950 / 1200 < 90%.
            Assert.That(processor.HasFailed, Is.True);
        }

        [TestCase(90f, float.NaN, false)]
        [TestCase(float.NaN, 90f, true)]
        [TestCase(90f, 50f, false)]
        public void TestSectionAndPlayAccuracy(float sectionAccuracy, float playAccuracy, bool fails)
        {
            var (processor, objects) = createHealthProcessor(new GimmickSection
                { StartTime = 1000, EndTime = 1999, EnableAccuracy = true, SectionAccuracy = sectionAccuracy, PlayAccuracy = playAccuracy });

            // two 50s before the section, two 300s in it: the section has 100%, the play (100 + 600) / 1200.
            apply(processor, objects[0], HitResult.Meh);
            apply(processor, objects[1], HitResult.Meh);
            apply(processor, objects[2], HitResult.Great);
            apply(processor, objects[3], HitResult.Great);

            Assert.That(processor.HasFailed, Is.EqualTo(fails));
        }

        [Test]
        public void TestPlayAccuracyCheckpointWithoutNotes()
        {
            // objects are 500 ms apart: the section holds none, so it is checked on the first note after it.
            var (processor, objects) = createHealthProcessor(new GimmickSection { StartTime = 1100, EndTime = 1200, EnableAccuracy = true, PlayAccuracy = 90 });

            apply(processor, objects[0], HitResult.Meh);
            apply(processor, objects[1], HitResult.Meh);
            apply(processor, objects[2], HitResult.Great);
            Assert.That(processor.HasFailed, Is.False, "not checked before the section");

            apply(processor, objects[3], HitResult.Great);
            Assert.That(processor.HasFailed, Is.True);
        }

        [Test]
        public void TestEmptySectionOnlyChecksAccuracyAfterIt()
        {
            var (processor, objects) = createHealthProcessor(new GimmickSection { StartTime = 1100, EndTime = 1200, NoMiss = true, EnableAccuracy = true, SectionAccuracy = 90 });

            apply(processor, objects[0], HitResult.Great);
            apply(processor, objects[1], HitResult.Great);
            apply(processor, objects[2], HitResult.Great);
            apply(processor, objects[3], HitResult.Miss);
            Assert.That(processor.HasFailed, Is.False, "the note after the section isn't part of it");
        }

        [Test]
        public void TestOverlappingSectionsStack()
        {
            // the outer section's no miss applies inside a section with only HP rules.
            var (processor, objects) = createHealthProcessor(
                new GimmickSection { StartTime = 0, EndTime = -1, NoMiss = true },
                new GimmickSection { StartTime = 1000, EndTime = 2000, HP300 = 10 });

            apply(processor, objects.First(h => h.StartTime >= 1000), HitResult.Miss);
            Assert.That(processor.HasFailed, Is.True);
        }

        [Test]
        public void TestHealthValues()
        {
            var (processor, objects) = createHealthProcessor(new GimmickSection { StartTime = 1000, EndTime = -1, HP300 = -10, HPStart = 50 });

            var result = apply(processor, objects.First(h => h.StartTime >= 1000), HitResult.Great);
            // starts at 50%, a 300 takes 10% away.
            Assert.That(processor.Health.Value, Is.EqualTo(0.4).Within(0.0001));

            processor.RevertResult(result);
            Assert.That(processor.Health.Value, Is.EqualTo(1).Within(0.0001), "rewinding restores the health before the section");
        }

        [Test]
        public void TestEmptyHPSectionDoesNotOverrideEarlierHP()
        {
            var (processor, objects) = createHealthProcessor(
                new GimmickSection { StartTime = 0, EndTime = -1, HPStart = 50, HP300 = -10 },
                new GimmickSection { StartTime = 1000, EndTime = 2000, ForceHidden = true });

            apply(processor, objects[0], HitResult.Great);
            Assert.That(processor.Health.Value, Is.EqualTo(0.4).Within(0.0001));

            // inside the second section (which sets no HP values), the earlier HP section still applies.
            apply(processor, objects.First(h => h.StartTime >= 1000), HitResult.Great);
            Assert.That(processor.Health.Value, Is.EqualTo(0.3).Within(0.0001));
        }

        [Test]
        public void TestOffBeatHP()
        {
            var (processor, objects) = createHealthProcessor(new GimmickSection { StartTime = 0, EndTime = -1, HPStart = 50, HP300 = 0, OffBeatWindow = 20, OffBeatHP = -10 });

            apply(processor, objects[0], HitResult.Great, 10);
            Assert.That(processor.Health.Value, Is.EqualTo(0.5).Within(0.0001), "on beat");

            apply(processor, objects[1], HitResult.Great, -30);
            Assert.That(processor.Health.Value, Is.EqualTo(0.4).Within(0.0001), "off beat");
        }

        [Test]
        public void TestSectionHPDrain()
        {
            // Beatmap default DrainRate is 5 (miss = -0.125); section sets HP drain 10 (miss = -0.2).
            var (processor, objects) = createHealthProcessorWithMods(
                Array.Empty<Mod>(),
                new GimmickSection { StartTime = 1000, EndTime = 2000, DrainRate = 10 });

            // Miss outside section uses map HP 5 (-0.125).
            double beforeOutside = processor.Health.Value;
            apply(processor, objects[0], HitResult.Miss);
            Assert.That(processor.Health.Value - beforeOutside, Is.EqualTo(-0.125).Within(0.0001), "miss before section uses map HP");

            // Miss inside section uses section HP 10 (-0.2).
            double beforeInside = processor.Health.Value;
            apply(processor, objects.First(h => h.StartTime == 1500), HitResult.Miss);
            Assert.That(processor.Health.Value - beforeInside, Is.EqualTo(-0.2).Within(0.0001), "miss inside section uses section HP");

            // Miss after section returns to map HP 5 (-0.125).
            double beforeAfter = processor.Health.Value;
            apply(processor, objects.First(h => h.StartTime == 2500), HitResult.Miss);
            Assert.That(processor.Health.Value - beforeAfter, Is.EqualTo(-0.125).Within(0.0001), "miss after section uses map HP");

            // Passive drain rate is higher inside the HP 10 section and matches the map's outside.
            Assert.That(processor.GetDrainRateAt(500), Is.EqualTo(processor.DrainRate), "passive drain before section");
            Assert.That(processor.GetDrainRateAt(2500), Is.EqualTo(processor.DrainRate), "passive drain after section");
            Assert.That(processor.GetDrainRateAt(1500), Is.GreaterThan(processor.DrainRate), "passive drain inside HP 10 section is higher");

            // HR selected on top multiplies section HP drain (section HP 5 * 1.4 = 7 -> miss = -0.155).
            var (hrProcessor, hrObjects) = createHealthProcessorWithMods(
                new Mod[] { new OsuModHardRock() },
                new GimmickSection { StartTime = 1000, EndTime = 2000, DrainRate = 5 });

            double beforeHr = hrProcessor.Health.Value;
            apply(hrProcessor, hrObjects.First(h => h.StartTime == 1500), HitResult.Miss);
            double expectedHrMiss = IBeatmapDifficultyInfo.DifficultyRange(7, -0.03, -0.125, -0.2);
            Assert.That(hrProcessor.Health.Value - beforeHr, Is.EqualTo(expectedHrMiss).Within(0.0001), "HR multiplies section HP drain");

            // Gradual HP drain ramps passive drain and miss penalty across the section (5 -> 10, halfway = 7.5).
            var (gradualProcessor, gradualObjects) = createHealthProcessorWithMods(
                Array.Empty<Mod>(),
                new GimmickSection { StartTime = 1000, EndTime = 2000, DrainRate = 10, Gradual = true });

            double beforeMid = gradualProcessor.Health.Value;
            apply(gradualProcessor, gradualObjects.First(h => h.StartTime == 1500), HitResult.Miss);
            double expectedMidMiss = IBeatmapDifficultyInfo.DifficultyRange(7.5, -0.03, -0.125, -0.2);
            Assert.That(gradualProcessor.Health.Value - beforeMid, Is.EqualTo(expectedMidMiss).Within(0.0001), "gradual HP drain mid-section");
            Assert.That(gradualProcessor.GetDrainRateAt(1500), Is.GreaterThan(gradualProcessor.GetDrainRateAt(1000)));
            Assert.That(gradualProcessor.GetDrainRateAt(2000), Is.GreaterThan(gradualProcessor.GetDrainRateAt(1500)));

            // Star rating is unaffected by section HPDrain.
            var ruleset = new OsuRuleset();
            double plainStars = ruleset.CreateDifficultyCalculator(createWorking(null)).Calculate().StarRating;
            double hpStars = ruleset.CreateDifficultyCalculator(createWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, DrainRate = 10 }))).Calculate().StarRating;
            Assert.That(hpStars, Is.EqualTo(plainStars).Within(0.0001));
        }

        [Test]
        public void TestExplicitHPMissOverridesSectionHPDrain()
        {
            var (processor, objects) = createHealthProcessorWithMods(
                Array.Empty<Mod>(),
                new GimmickSection { StartTime = 1000, EndTime = 2000, DrainRate = 10, HPMiss = -5 });

            double before = processor.Health.Value;
            apply(processor, objects.First(h => h.StartTime == 1500), HitResult.Miss);
            Assert.That(processor.Health.Value - before, Is.EqualTo(-0.05).Within(0.0001), "explicit HPMiss wins over section HPDrain");
            Assert.That(processor.GetDrainRateAt(1500), Is.GreaterThan(processor.DrainRate), "section HPDrain still drives passive drain");
        }

        #endregion

        [Test]
        public void TestUndoRestoresSections()
        {
            var editorBeatmap = new EditorBeatmap(new OsuBeatmap { BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo } });
            var patcher = new LegacyEditorBeatmapPatcher(editorBeatmap);
            int notified = 0;
            editorBeatmap.GimmicksChanged += () => notified++;

            byte[] withoutSections = Encoding.UTF8.GetBytes(encode(editorBeatmap));
            ((IBeatmap)editorBeatmap).Gimmicks = gimmicks(new GimmickSection { Name = "a", StartTime = 1000, ForceHidden = true });
            byte[] withSections = Encoding.UTF8.GetBytes(encode(editorBeatmap));

            // undo.
            patcher.Patch(withSections, withoutSections);
            Assert.That(((IBeatmap)editorBeatmap).Gimmicks, Is.Null);
            Assert.That(notified, Is.EqualTo(1));

            // redo.
            patcher.Patch(withoutSections, withSections);
            Assert.That(((IBeatmap)editorBeatmap).Gimmicks?.Sections.Single().Name, Is.EqualTo("a"));
            Assert.That(notified, Is.EqualTo(2));

            // other changes don't touch the sections.
            var sections = ((IBeatmap)editorBeatmap).Gimmicks;
            editorBeatmap.Add(new HitCircle { StartTime = 500 });
            patcher.Patch(withSections, Encoding.UTF8.GetBytes(encode(editorBeatmap)));
            Assert.That(((IBeatmap)editorBeatmap).Gimmicks, Is.SameAs(sections));
            Assert.That(notified, Is.EqualTo(2));
        }

        private record struct ObjectState(double StartTime, float Y, Vector2 Position, float Scale, double TimePreempt, double TimeFadeIn, double Great);

        // test beatmaps share their objects between builds, so each build gets a new beatmap.
        private static ObjectState[] build(BeatmapGimmicks? beatmapGimmicks, params Mod[] mods)
            => createWorking(beatmapGimmicks).GetPlayableBeatmap(new OsuRuleset().RulesetInfo, mods).HitObjects.Cast<OsuHitObject>()
                                             .Select(h => new ObjectState(h.StartTime, h.Y, h.Position, h.Scale, h.TimePreempt, h.TimeFadeIn, h.HitWindows.WindowFor(HitResult.Great)))
                                             .ToArray();

        // like gameplay: the mods the sections force are added.
        private static ObjectState[] buildWithGimmicks(BeatmapGimmicks beatmapGimmicks, params Mod[] mods)
            => build(beatmapGimmicks, OsuGimmickMods.Apply(createWorking(beatmapGimmicks).Beatmap, mods));

        private static (double, double)[] periodsOf(OsuModFlashlight flashlight) => flashlight.ActivePeriods!.Select(p => (p.Period.Start, p.Period.End)).ToArray();

        [Test]
        public void TestModDisplaySmoothsShortSectionsAndGaps()
        {
            string[] displayAt(GimmickGameplayTimeline t, double time) => t.DisplayModIntervals[t.GetDisplayModIntervalIndexAt(time)].Mods.Select(m => m.Acronym).ToArray();
            string[] rawAt(GimmickGameplayTimeline t, double time) => t.ModIntervals[t.GetModIntervalIndexAt(time)].Mods.Select(m => m.Acronym).ToArray();

            // Sections bound to notes leave small gaps: the display keeps HD on through them.
            var gapMap = beatmapWith(
                new GimmickSection { StartTime = 500, EndTime = 1500, ForceHidden = true },
                new GimmickSection { StartTime = 1800, EndTime = 3000, ForceHidden = true });
            var gap = OsuGimmickMods.CreateTimeline(gapMap, gapMap, Array.Empty<Mod>())!;

            Assert.That(rawAt(gap, 1650), Is.Empty);
            Assert.That(displayAt(gap, 1650), Is.EqualTo(new[] { "HD" }));
            Assert.That(gap.DisplayModChangeTimes, Is.EqualTo(new[] { 500d, 3000d }));

            // A very short section still shows its mod, for at least a second.
            var blipMap = beatmapWith(new GimmickSection { StartTime = 1000, EndTime = 1200, ForceFlashlight = true });
            var blip = OsuGimmickMods.CreateTimeline(blipMap, blipMap, Array.Empty<Mod>())!;

            Assert.That(rawAt(blip, 1500), Is.Empty);
            Assert.That(displayAt(blip, 1500), Is.EqualTo(new[] { "FL" }));
            Assert.That(displayAt(blip, 2100), Is.Empty);

            // One mod right after another shows as one change.
            var chainMap = beatmapWith(
                new GimmickSection { StartTime = 1000, EndTime = 1300, ForceHidden = true },
                new GimmickSection { StartTime = 1300, EndTime = 3000, ForceFlashlight = true });
            var chain = OsuGimmickMods.CreateTimeline(chainMap, chainMap, Array.Empty<Mod>())!;

            Assert.That(displayAt(chain, 1100), Is.EquivalentTo(new[] { "HD", "FL" }));
            Assert.That(displayAt(chain, 2500), Is.EqualTo(new[] { "FL" }));
            Assert.That(chain.DisplayModChangeTimes, Is.EqualTo(new[] { 1000d, 2000d, 3000d }));

            // Variants of the same mod never show together.
            var variantMap = beatmapWith(
                new GimmickSection { StartTime = 1000, EndTime = 1200, ForceHidden = true },
                new GimmickSection { StartTime = 1200, EndTime = 3000, HideApproachCircles = true });
            var variant = OsuGimmickMods.CreateTimeline(variantMap, variantMap, Array.Empty<Mod>())!;

            for (double t = 900; t < 3100; t += 50)
                Assert.That(displayAt(variant, t).Count(a => a == "HD"), Is.LessThanOrEqualTo(1), $"at {t}");
        }

        private static BeatmapGimmicks gimmicks(params GimmickSection[] sections)
        {
            var g = new BeatmapGimmicks();
            foreach (var s in sections)
                g.Add(s);
            return g;
        }

        private static IBeatmap beatmapWith(params GimmickSection[] sections) => createWorking(gimmicks(sections)).Beatmap;

        // 8 circles, 500 ms apart, alternating between two spots. CS / AR / OD 5.
        private static TestWorkingBeatmap createWorking(BeatmapGimmicks? beatmapGimmicks)
        {
            var beatmap = new Beatmap<OsuHitObject>
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
                Difficulty = { CircleSize = 5, ApproachRate = 5, OverallDifficulty = 5 },
                Gimmicks = beatmapGimmicks,
            };

            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            for (int i = 0; i < 8; i++)
                beatmap.HitObjects.Add(new HitCircle { StartTime = i * 500, Position = new Vector2(100 + i % 2 * 300, 100 + i % 2 * 150) });

            return new TestWorkingBeatmap(beatmap);
        }

        // one 200 px slider: one tick at tick rate 1.
        #region Per-object gimmicks

        [Test]
        public void TestHitObjectGimmickRoundTrip()
        {
            var beatmap = decode(string.Empty);
            beatmap.HitObjects[0].Gimmick = new HitObjectGimmick
            {
                HideApproachCircle = true,
                IsDecoy = true,
                CircleSize = 7,
                ApproachRate = 9.5f,
                OverallDifficulty = 8,
                HPLoss = 25,
            };

            string encoded = encode(beatmap);
            Assert.That(encoded, Does.Contain("[Gimmicks]"));
            Assert.That(encoded, Does.Contain("O,0,NoApproach|Decoy|CS=7|AR=9.5|OD=8|HPLoss=25"));

            var decoded = decode(encoded[encoded.IndexOf("[Gimmicks]", StringComparison.Ordinal)..]);
            var g = decoded.HitObjects[0].Gimmick;

            Assert.That(g, Is.Not.Null);
            Assert.That(g!.HideApproachCircle, Is.True);
            Assert.That(g.IsDecoy, Is.True);
            Assert.That(g.CircleSize, Is.EqualTo(7f));
            Assert.That(g.ApproachRate, Is.EqualTo(9.5f));
            Assert.That(g.OverallDifficulty, Is.EqualTo(8f));
            Assert.That(g.HPLoss, Is.EqualTo(25f));
        }

        [Test]
        public void TestHitObjectDifficultyOverridesSection()
        {
            var working = createWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = 3000, CircleSize = 6 }));
            working.Beatmap.HitObjects[1].Gimmick = new HitObjectGimmick { CircleSize = 9, ApproachRate = 10, OverallDifficulty = 8 };

            var mods = OsuGimmickMods.Apply(working.Beatmap, Array.Empty<Mod>());
            var playable = working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, mods);

            var sectionObj = (OsuHitObject)playable.HitObjects[0];
            var overriddenObj = (OsuHitObject)playable.HitObjects[1];

            var expectedSection = build(null, new OsuModDifficultyAdjust { CircleSize = { Value = 6 } })[0];
            var expectedObj = build(null, new OsuModDifficultyAdjust { CircleSize = { Value = 9 }, ApproachRate = { Value = 10 }, OverallDifficulty = { Value = 8 } })[1];

            Assert.That(sectionObj.Scale, Is.EqualTo(expectedSection.Scale).Within(0.001));
            Assert.That(overriddenObj.Scale, Is.EqualTo(expectedObj.Scale).Within(0.001));
            Assert.That(overriddenObj.TimePreempt, Is.EqualTo(expectedObj.TimePreempt).Within(0.1));
            Assert.That(overriddenObj.HitWindows.WindowFor(HitResult.Great), Is.EqualTo(expectedObj.Great).Within(0.1));
        }

        [Test]
        public void TestHitObjectDecoyJudgement()
        {
            var circle = new HitCircle { StartTime = 1000, Gimmick = new HitObjectGimmick { IsDecoy = true } };

            Assert.That(circle.IsDecoy, Is.True);
            var judgement = circle.CreateJudgement();
            Assert.That(judgement.MaxResult, Is.EqualTo(HitResult.IgnoreHit));
            Assert.That(judgement.MinResult, Is.EqualTo(HitResult.IgnoreMiss));
            Assert.That(judgement.IsValidResult(HitResult.Miss), Is.True);
        }

        [Test]
        public void TestHitObjectHPLossOnHit()
        {
            var working = createWorking(null);
            working.Beatmap.HitObjects[0].Gimmick = new HitObjectGimmick { HPLoss = 25 };
            working.Beatmap.HitObjects[1].Gimmick = new HitObjectGimmick { IsDecoy = true, HPLoss = 40 };
            working.Beatmap.HitObjects[2].Gimmick = new HitObjectGimmick { HPLoss = -30 };

            var playable = working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo);
            var processor = new OsuGimmickHealthProcessor(0);
            processor.ApplyBeatmap(playable);
            processor.Health.Value = 1;

            // Normal note hit takes away 25% HP.
            apply(processor, playable.HitObjects[0], HitResult.Great);
            Assert.That(processor.Health.Value, Is.EqualTo(0.75).Within(0.001));

            // Decoy clicked (Miss) takes away 40% HP.
            apply(processor, playable.HitObjects[1], HitResult.Miss);
            Assert.That(processor.Health.Value, Is.EqualTo(0.35).Within(0.001));

            // Negative HP loss heals 30% HP on hit.
            apply(processor, playable.HitObjects[2], HitResult.Great);
            Assert.That(processor.Health.Value, Is.EqualTo(0.65).Within(0.001));
        }

        [Test]
        public void TestHitObjectRequiredKeyRoundTripAndDecoyExclusion()
        {
            var beatmap = decode(string.Empty);
            beatmap.HitObjects[0].Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Left };

            string encodedLeft = encode(beatmap);
            Assert.That(encodedLeft, Does.Contain("O,0,Key=Left"));

            var decodedLeft = decode(encodedLeft[encodedLeft.IndexOf("[Gimmicks]", StringComparison.Ordinal)..]);
            Assert.That(decodedLeft.HitObjects[0].Gimmick?.RequiredKey, Is.EqualTo(HitObjectRequiredKey.Left));

            beatmap.HitObjects[0].Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Right };
            string encodedRight = encode(beatmap);
            Assert.That(encodedRight, Does.Contain("O,0,Key=Right"));

            var decodedRight = decode(encodedRight[encodedRight.IndexOf("[Gimmicks]", StringComparison.Ordinal)..]);
            Assert.That(decodedRight.HitObjects[0].Gimmick?.RequiredKey, Is.EqualTo(HitObjectRequiredKey.Right));

            // Decoy and RequiredKey are mutually exclusive: Decoy wins on parse and encode.
            var decodedConflict = decode("[Gimmicks]\nO,0,Decoy|Key=Left\n");
            Assert.That(decodedConflict.HitObjects[0].Gimmick?.IsDecoy, Is.True);
            Assert.That(decodedConflict.HitObjects[0].Gimmick?.RequiredKey, Is.EqualTo(HitObjectRequiredKey.None));

            beatmap.HitObjects[0].Gimmick = new HitObjectGimmick { IsDecoy = true, RequiredKey = HitObjectRequiredKey.Right };
            string encodedConflict = encode(beatmap);
            Assert.That(encodedConflict, Does.Contain("O,0,Decoy"));
            Assert.That(encodedConflict, Does.Not.Contain("Key=Right"));
        }

        [Test]
        public void TestAutoplayGeneratesRequiredKeyFrames()
        {
            var beatmap = new OsuBeatmap
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
                Difficulty = { CircleSize = 5, ApproachRate = 5, OverallDifficulty = 5 },
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            beatmap.HitObjects.Add(new HitCircle { StartTime = 1000, Position = new Vector2(100, 100), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Right } });
            beatmap.HitObjects.Add(new HitCircle { StartTime = 1040, Position = new Vector2(150, 100), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Right } });
            beatmap.HitObjects.Add(new HitCircle { StartTime = 1080, Position = new Vector2(200, 100), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Left } });
            beatmap.HitObjects.Add(new Slider
            {
                StartTime = 1300,
                Position = new Vector2(250, 100),
                Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(100, 0) }),
                Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Right },
            });

            foreach (var obj in beatmap.HitObjects)
                obj.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);

            var replay = new osu.Game.Rulesets.Osu.Replays.OsuAutoGenerator(beatmap, Array.Empty<Mod>()).Generate();
            var frames = replay.Frames.Cast<osu.Game.Rulesets.Osu.Replays.OsuReplayFrame>().ToList();

            var at1000 = frames.First(f => Math.Abs(f.Time - 1000) < 0.01);
            var at1040 = frames.First(f => Math.Abs(f.Time - 1040) < 0.01);
            var at1080 = frames.First(f => Math.Abs(f.Time - 1080) < 0.01);
            var at1300 = frames.First(f => Math.Abs(f.Time - 1300) < 0.01);

            Assert.That(at1000.Actions, Is.EqualTo(new[] { OsuAction.RightButton }));
            Assert.That(at1040.Actions, Is.EqualTo(new[] { OsuAction.RightButton }));
            Assert.That(at1080.Actions, Is.EqualTo(new[] { OsuAction.LeftButton }));
            Assert.That(at1300.Actions, Is.EqualTo(new[] { OsuAction.RightButton }));

            // Rapid consecutive Right -> Right inserts a key-up frame between 1000 and 1040 so the second note gets a fresh press.
            Assert.That(frames.Any(f => f.Time > 1000 && f.Time < 1040 && f.Actions.Count == 0), Is.True);
        }

        [Test]
        public void TestHitObjectNegativeHPLossRoundTripAndSectionCap()
        {
            var beatmap = decode(string.Empty);
            beatmap.HitObjects[0].Gimmick = new HitObjectGimmick { HPLoss = -35 };

            string encoded = encode(beatmap);
            Assert.That(encoded, Does.Contain("O,0,HPLoss=-35"));

            var decoded = decode(encoded[encoded.IndexOf("[Gimmicks]", StringComparison.Ordinal)..]);
            Assert.That(decoded.HitObjects[0].Gimmick?.HPLoss, Is.EqualTo(-35f));

            // Respects section HPCap when healing inside an HP section.
            var working = createWorking(gimmicks(new GimmickSection { StartTime = 0, EndTime = 3000, HPCap = 80 }));
            working.Beatmap.HitObjects[0].Gimmick = new HitObjectGimmick { HPLoss = -50 };

            var playable = working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo);
            var processor = new OsuGimmickHealthProcessor(0);
            processor.ApplyBeatmap(playable);
            processor.Health.Value = 0.5;

            apply(processor, playable.HitObjects[0], HitResult.Great);
            Assert.That(processor.Health.Value, Is.EqualTo(0.8).Within(0.001));
        }

        [Test]
        public void TestMafhamSectionSerializationRoundTrip()
        {
            var section = new GimmickSection
            {
                Id = 7,
                StartTime = 5000,
                EndTime = 15000,
                ForceMafham = true,
                MafhamFarBrightness = 0.5f,
                MafhamFirstApproach = true,
                MafhamAfterBreakApproach = true,
                MafhamAfterPauseApproach = true,
            };

            Assert.That(section.ForcesMods, Is.True);
            Assert.That(section.ForcesInvertibleMods, Is.False);

            var beatmap = decode(string.Empty);
            beatmap.Gimmicks = gimmicks(section);

            string encoded = encode(beatmap);
            Assert.That(encoded, Does.Contain("MH|MHBrightness=0.5|MHFirstApproach|MHBreakApproach|MHPauseApproach"));

            var decoded = decode(encoded[encoded.IndexOf("[Gimmicks]", StringComparison.Ordinal)..]).Gimmicks!.Sections.Single();
            Assert.That(decoded.ForceMafham, Is.True);
            Assert.That(decoded.MafhamFarBrightness, Is.EqualTo(0.5f));
            Assert.That(decoded.MafhamFirstApproach, Is.True);
            Assert.That(decoded.MafhamAfterBreakApproach, Is.True);
            Assert.That(decoded.MafhamAfterPauseApproach, Is.True);
        }

        [Test]
        public void TestForcedMafhamSectionsAndPrecedence()
        {
            var ruleset = new OsuRuleset();
            var mhMod = ruleset.CreateModFromAcronym("MH");

            var mhSection = new GimmickSection
            {
                StartTime = 2000,
                EndTime = 4000,
                ForceMafham = true,
                MafhamFarBrightness = 0.45f,
                MafhamFirstApproach = true,
                RemoveClashingMods = true,
            };
            var hdSection = new GimmickSection
            {
                StartTime = 1000,
                EndTime = 3000,
                ForceHidden = true,
            };

            var map = beatmapWith(hdSection, mhSection);

            if (mhMod == null)
            {
                // Without 0502 installed, Mafham is ignored and Hidden still applies everywhere in its section.
                var modsWithout502 = OsuGimmickMods.Apply(map, Array.Empty<Mod>());
                Assert.That(modsWithout502.Any(m => m.Acronym == "MH"), Is.False);
                Assert.That(OsuGimmickMods.MafhamAt(map, Array.Empty<Mod>()), Is.Null);
                return;
            }

            Assert.That(GimmickModSelectOverlay.IsSupportedMod(mhMod), Is.True);

            var applied = OsuGimmickMods.Apply(map, Array.Empty<Mod>());
            var forcedMh = applied.Single(m => m.Acronym == "MH");
            Assert.That(activePeriodsOf(forcedMh), Is.EqualTo(new[] { (2000d, 4000d) }));

            // Mafham suppresses forced Hidden during the [2000, 3000] overlap, while Hidden stays active in [1000, 2000].
            var hiddenAt = OsuGimmickMods.HiddenAt(map, Array.Empty<Mod>())!;
            Assert.That(hiddenAt(1500), Is.True);
            Assert.That(hiddenAt(2500), Is.False);

            var mafhamAt = OsuGimmickMods.MafhamAt(map, Array.Empty<Mod>())!;
            Assert.That(mafhamAt(1500), Is.False);
            Assert.That(mafhamAt(2500), Is.True);
            Assert.That(mafhamAt(3500), Is.True);

            // Player-selected Hidden is overridden (removed) during the Mafham section and stays active outside it.
            var selectedHd = new OsuModHidden();
            var mhOnlyMap = beatmapWith(mhSection);
            var withSelectedHd = OsuGimmickMods.Apply(mhOnlyMap, new Mod[] { selectedHd });
            Assert.That(withSelectedHd.Any(m => m.Acronym == "MH"), Is.True);
            Assert.That(selectedHd.ActiveAt, Is.Not.Null);
            Assert.That(selectedHd.ActiveAt!(1500), Is.True);
            Assert.That(selectedHd.ActiveAt!(2500), Is.False);
            Assert.That(selectedHd.ActiveAt!(4500), Is.True);

            var hdOverrideHiddenAt = OsuGimmickMods.HiddenAt(mhOnlyMap, new Mod[] { new OsuModHidden() })!;
            Assert.That(hdOverrideHiddenAt(1500), Is.True);
            Assert.That(hdOverrideHiddenAt(2500), Is.False);
            Assert.That(hdOverrideHiddenAt(4500), Is.True);

            var hdOverrideTimeline = OsuGimmickMods.CreateTimeline(mhOnlyMap, mhOnlyMap, new Mod[] { new OsuModHidden() })!;
            Assert.That(hdOverrideTimeline.ModIntervals[hdOverrideTimeline.GetModIntervalIndexAt(1500)].Mods.Select(m => m.Acronym), Is.EqualTo(new[] { "HD" }));
            Assert.That(hdOverrideTimeline.ModIntervals[hdOverrideTimeline.GetModIntervalIndexAt(2500)].Mods.Select(m => m.Acronym), Is.EqualTo(new[] { "MH" }));
            Assert.That(hdOverrideTimeline.ModIntervals[hdOverrideTimeline.GetModIntervalIndexAt(4500)].Mods.Select(m => m.Acronym), Is.EqualTo(new[] { "HD" }));

            // Player-selected Traceable is also overridden during the Mafham section.
            var selectedTc = new OsuModTraceable();
            var withSelectedTc = OsuGimmickMods.Apply(mhOnlyMap, new Mod[] { selectedTc });
            Assert.That(withSelectedTc.Any(m => m.Acronym == "MH"), Is.True);
            Assert.That(selectedTc.ActiveAt!(1500), Is.True);
            Assert.That(selectedTc.ActiveAt!(2500), Is.False);

            // Without removing clashing mods, selected Hidden blocks forcing Mafham.
            mhSection.RemoveClashingMods = false;
            Assert.That(OsuGimmickMods.Apply(mhOnlyMap, new Mod[] { new OsuModHidden() }).Any(m => m.Acronym == "MH"), Is.False);
            mhSection.RemoveClashingMods = true;

            // Selected mods that can't be removed for a part of the beatmap (e.g. Strict Tracking) still block forcing Mafham.
            var withStrictTracking = OsuGimmickMods.Apply(mhOnlyMap, new Mod[] { new OsuModStrictTracking() });
            Assert.That(withStrictTracking.Any(m => m.Acronym == "MH"), Is.False);

            // Player-selected Mafham is left untouched (no Invert support).
            var invertMh = new GimmickSection { StartTime = 2000, EndTime = 4000, ForceMafham = true, RemoveSelectedMods = true };
            var selectedMh = ruleset.CreateModFromAcronym("MH")!;
            var withSelectedMh = OsuGimmickMods.Apply(beatmapWith(invertMh), new[] { selectedMh });
            Assert.That(withSelectedMh, Has.Length.EqualTo(1));
            Assert.That(withSelectedMh[0], Is.SameAs(selectedMh));
            Assert.That(activePeriodsOf(selectedMh), Is.Null);

            // Gameplay timeline exposes MH during [2000, 4000] and suppresses forced HD during [2000, 3000].
            var timeline = OsuGimmickMods.CreateTimeline(map, map, Array.Empty<Mod>())!;
            var modsAt1500 = timeline.ModIntervals[timeline.GetModIntervalIndexAt(1500)].Mods;
            var modsAt2500 = timeline.ModIntervals[timeline.GetModIntervalIndexAt(2500)].Mods;
            Assert.That(modsAt1500.Any(m => m.Acronym == "HD"), Is.True);
            Assert.That(modsAt1500.Any(m => m.Acronym == "MH"), Is.False);
            Assert.That(modsAt2500.Any(m => m.Acronym == "HD"), Is.False);
            Assert.That(modsAt2500.Any(m => m.Acronym == "MH"), Is.True);
        }

        [Test]
        public void TestMafhamSectionZerosReadingDifficulty()
        {
            var ruleset = new OsuRuleset();
            if (ruleset.CreateModFromAcronym("MH") == null)
                return;

            Beatmap<OsuHitObject> buildMap(BeatmapGimmicks? bg)
            {
                var bm = new Beatmap<OsuHitObject>
                {
                    BeatmapInfo = { Ruleset = ruleset.RulesetInfo, Difficulty = { ApproachRate = 7, CircleSize = 4, OverallDifficulty = 8 } },
                    Gimmicks = bg,
                };
                bm.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 300 });

                for (int i = 0; i < 40; i++)
                    bm.HitObjects.Add(new HitCircle { StartTime = 1000 + i * 150, Position = new Vector2(100 + (i % 5) * 70, 120 + (i / 5 % 3) * 60) });

                return bm;
            }

            double readingOf(BeatmapGimmicks? bg)
            {
                var calc = new OsuGimmickDifficultyCalculator(ruleset.RulesetInfo, new TestWorkingBeatmap(buildMap(bg)));
                return ((OsuDifficultyAttributes)calc.Calculate()).ReadingDifficulty;
            }

            double normalReading = readingOf(null);
            double fullSectionReading = readingOf(gimmicks(new GimmickSection { StartTime = 0, EndTime = -1, ForceMafham = true }));
            double partialSectionReading = readingOf(gimmicks(new GimmickSection { StartTime = 1000, EndTime = 4000, ForceMafham = true }));

            Assert.That(normalReading, Is.GreaterThan(0));
            Assert.That(fullSectionReading, Is.EqualTo(0));
            Assert.That(partialSectionReading, Is.LessThan(normalReading));
        }

        [Test]
        public void TestSidebarTimecodeFormat()
        {
            Assert.That(GimmickSectionToolboxGroup.FormatTimecode(0), Is.EqualTo("00:00:000"));
            Assert.That(GimmickSectionToolboxGroup.FormatTimecode(70348), Is.EqualTo("01:10:348"));
            Assert.That(GimmickSectionToolboxGroup.FormatTimecode(70348.4), Is.EqualTo("01:10:348"));
            Assert.That(GimmickSectionToolboxGroup.FormatTimecode(-500), Is.EqualTo("-00:00:500"));
            Assert.That(GimmickSectionToolboxGroup.FormatTimecode(-70348), Is.EqualTo("-01:10:348"));
            Assert.That(GimmickSectionToolboxGroup.FormatTimecode(-1, isEnd: true), Is.EqualTo(string.Empty));
            Assert.That(GimmickSectionToolboxGroup.FormatTimecode(70348, isEnd: true), Is.EqualTo("01:10:348"));
        }

        [TestCase("01:10:348", false, true, 70348)]
        [TestCase(" 01:10:348 (1,2,3) - ", false, true, 70348)]
        [TestCase("01:10:348 - ", false, true, 70348)]
        [TestCase("1:10.348", false, true, 70348)]
        [TestCase("1:10", false, true, 70000)]
        [TestCase("70348", false, true, 70348)]
        [TestCase("-00:00:500", false, true, -500)]
        [TestCase("-01:10:348", false, true, -70348)]
        [TestCase("-500", false, true, -500)]
        [TestCase("", true, true, -1)]
        [TestCase("99:99:999", true, true, -1)]
        [TestCase("end", true, true, -1)]
        [TestCase("map end", true, true, -1)]
        [TestCase("-1", true, true, -1)]
        [TestCase("-00:00:500", true, true, -1)]
        [TestCase("01:10:348", true, true, 70348)]
        [TestCase("", false, false, 0)]
        [TestCase("99:99:999", false, false, 0)]
        [TestCase("01:92:000", false, false, 0)]
        [TestCase("--00:01:000", false, false, 0)]
        [TestCase("not a time", false, false, 0)]
        [TestCase("not a time", true, false, 0)]
        [TestCase("01:92:000", true, false, 0)]
        public void TestSidebarTimecodeParse(string input, bool allowMapEnd, bool expectedOk, double expectedMs)
        {
            bool ok = GimmickSectionToolboxGroup.TryParseTimecode(input, allowMapEnd, out double ms);

            Assert.That(ok, Is.EqualTo(expectedOk));
            if (expectedOk)
                Assert.That(ms, Is.EqualTo(expectedMs));
        }

        #endregion

        private static TestWorkingBeatmap createSliderWorking(BeatmapGimmicks? beatmapGimmicks)
        {
            var beatmap = new Beatmap<OsuHitObject>
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
                Gimmicks = beatmapGimmicks,
            };

            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            beatmap.HitObjects.Add(new Slider
            {
                StartTime = 1000,
                Position = new Vector2(100),
                Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(200, 0) }),
            });

            return new TestWorkingBeatmap(beatmap);
        }

        private static (OsuGimmickHealthProcessor, HitObject[]) createHealthProcessor(params GimmickSection[] sections)
        {
            var playable = createWorking(gimmicks(sections)).GetPlayableBeatmap(new OsuRuleset().RulesetInfo);
            var processor = new OsuGimmickHealthProcessor(0);
            processor.ApplyBeatmap(playable);
            return (processor, playable.HitObjects.ToArray());
        }

        private static (OsuGimmickHealthProcessor, HitObject[]) createHealthProcessorWithMods(Mod[] selectedMods, params GimmickSection[] sections)
        {
            var working = createWorking(gimmicks(sections));
            var allMods = OsuGimmickMods.Apply(working.Beatmap, selectedMods);
            var playable = working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, allMods);
            var processor = new OsuGimmickHealthProcessor(0);
            processor.ApplyBeatmap(playable);

            foreach (var mod in allMods.OfType<IApplicableToHealthProcessor>())
                mod.ApplyToHealthProcessor(processor);

            return (processor, playable.HitObjects.ToArray());
        }

        private static JudgementResult apply(HealthProcessor processor, HitObject hitObject, HitResult type, double? timeOffset = null)
        {
            var result = new JudgementResult(hitObject, hitObject.Judgement) { Type = type };

            // the setter is internal to osu.Game.
            if (timeOffset != null)
                typeof(JudgementResult).GetProperty(nameof(JudgementResult.TimeOffset))!.SetValue(result, timeOffset.Value);

            processor.ApplyResult(result);
            return result;
        }

        private static Beatmap decode(string gimmickSections)
        {
            string text = "osu file format v14\n\n[General]\nMode: 0\n\n[TimingPoints]\n0,500,4,2,0,100,1,0\n\n[HitObjects]\n256,192,1000,1,0,0:0:0:0:\n\n" + gimmickSections;

            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
            using var reader = new LineBufferedReader(stream);
            return new LegacyBeatmapDecoder().Decode(reader);
        }

        private static string encode(IBeatmap beatmap)
        {
            using var writer = new StringWriter();
            new LegacyBeatmapEncoder(beatmap, null, null).Encode(writer);
            return writer.ToString();
        }
    }
}
