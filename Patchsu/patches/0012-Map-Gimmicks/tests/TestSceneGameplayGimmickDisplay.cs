// Patchsu 0012 local test (not part of the patch).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Configuration;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osu.Game.Tests.Gameplay;

namespace osu.Game.Tests.Visual.Gameplay
{
    public partial class TestSceneGameplayGimmickDisplay : OsuTestScene
    {
        private OsuConfigManager localConfig = null!;
        private HUDOverlay hudOverlay = null!;
        private ManualGameplayClock clock = null!;

        [Cached(typeof(ScoreProcessor))]
        private ScoreProcessor scoreProcessor { get; set; }

        [Cached(typeof(HealthProcessor))]
        private HealthProcessor healthProcessor = new DrainingHealthProcessor(0);

        [Cached]
        private GameplayState gameplayState = TestGameplayState.Create(new OsuRuleset());

        [Cached(typeof(IGameplayClock))]
        private IGameplayClock gameplayClock => clock;

        public TestSceneGameplayGimmickDisplay()
        {
            scoreProcessor = gameplayState.ScoreProcessor;
            clock = new ManualGameplayClock();
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Dependencies.Cache(localConfig = new OsuConfigManager(LocalStorage));
        }

        [SetUp]
        public void SetUp() => Schedule(() =>
        {
            localConfig.SetValue(OsuSetting.HUDVisibilityMode, HUDVisibilityMode.Always);
            clock.CurrentTime = 0;
            clock.Rate = 1;
            clock.AdjustmentsFromMods.RemoveAllAdjustments(AdjustableProperty.Tempo);
            clock.AdjustmentsFromMods.RemoveAllAdjustments(AdjustableProperty.Frequency);
        });

        [Test]
        public void TestTopLeftDisplayDifficultyHpFailAndEndsIn()
        {
            var beatmap = createBeatmap(
                new GimmickSection
                {
                    Id = 1,
                    StartTime = 10000,
                    EndTime = 25000,
                    CircleSize = 7,
                    ApproachRate = 9,
                    OverallDifficulty = 9,
                    DrainRate = 9,
                    NoDrain = true,
                    HPMiss = -25,
                    NoMiss = true,
                    EnableAccuracy = true,
                    SectionAccuracy = 98,
                });

            // Per-object gimmick must not affect section difficulty readout.
            beatmap.HitObjects[1].Gimmick = new HitObjectGimmick
            {
                CircleSize = 1,
                ApproachRate = 1,
                OverallDifficulty = 1,
            };

            loadHud(beatmap, Array.Empty<Mod>());

            AddStep("seek before section (5s)", () => clock.CurrentTime = 5000);
            AddUntilStep("panel hidden before section", () => !hudOverlay.GimmickDisplay!.IsPanelVisible);

            AddStep("seek into section (15s)", () => clock.CurrentTime = 15000);
            AddUntilStep("panel visible inside section", () => hudOverlay.GimmickDisplay!.IsPanelVisible);

            AddAssert("difficulty line shows section stats", () => hudOverlay.GimmickDisplay!.GimmickText, () => Is.EqualTo("Gimmick: CS7 AR9 OD9 HP9"));
            AddAssert("HP rules line shown", () => hudOverlay.GimmickDisplay!.HPRulesText, () => Is.EqualTo("HP Rules: No drain, Miss: -25%"));
            AddAssert("Fail rules line shown", () => hudOverlay.GimmickDisplay!.FailRulesText, () => Is.EqualTo("Fail Rules: No miss, Sec acc ≥98%"));
            AddAssert("Ends in shows 10s remaining", () => hudOverlay.GimmickDisplay!.EndsInText, () => Is.EqualTo("Ends in: 0:10"));

            AddStep("seek after section (26s)", () => clock.CurrentTime = 26000);
            AddUntilStep("panel hidden after section", () => !hudOverlay.GimmickDisplay!.IsPanelVisible);
        }

        [Test]
        public void TestGradualDifficultyUpdatesLiveAndHidesEmptyRules()
        {
            var beatmap = createBeatmap(
                new GimmickSection
                {
                    Id = 1,
                    StartTime = 10000,
                    EndTime = 20000,
                    CircleSize = 8,
                    ApproachRate = 10,
                    Gradual = true,
                });

            loadHud(beatmap, Array.Empty<Mod>());

            AddStep("seek to start of gradual section (10s)", () => clock.CurrentTime = 10000);
            AddUntilStep("shows base difficulty at start", () => hudOverlay.GimmickDisplay!.GimmickText == "Gimmick: CS4 AR8 OD8 HP5");
            AddAssert("no HP rules line", () => hudOverlay.GimmickDisplay!.HPRulesText, () => Is.Empty);
            AddAssert("no Fail rules line", () => hudOverlay.GimmickDisplay!.FailRulesText, () => Is.Empty);

            AddStep("seek to midpoint (15s)", () => clock.CurrentTime = 15000);
            AddUntilStep("shows midpoint difficulty", () => hudOverlay.GimmickDisplay!.GimmickText == "Gimmick: CS6 AR9 OD8 HP5");

            AddStep("seek to 75% (17.5s)", () => clock.CurrentTime = 17500);
            AddUntilStep("shows 75% gradual difficulty", () => hudOverlay.GimmickDisplay!.GimmickText == "Gimmick: CS7 AR9.5 OD8 HP5");

            AddStep("seek to end (20s)", () => clock.CurrentTime = 20000);
            AddUntilStep("shows target difficulty at end", () => hudOverlay.GimmickDisplay!.GimmickText == "Gimmick: CS8 AR10 OD8 HP5");
        }

        [Test]
        public void TestModDisplayLeadInAndLingerAroundModChanges()
        {
            var selectedMods = new Mod[] { new OsuModNoFail() };
            var beatmap = createBeatmap(
                new GimmickSection
                {
                    Id = 1,
                    StartTime = 10000,
                    EndTime = 20000,
                    ForceHidden = true,
                    ForceFlashlight = true,
                });

            loadHud(beatmap, selectedMods);

            // Wait past the initial 2s ModDisplay intro fade.
            AddStep("seek to 4s", () => clock.CurrentTime = 4000);
            AddUntilStep("ModDisplay faded out after intro", () => !hudOverlay.GimmickDisplay!.IsModDisplayVisible);

            AddStep("seek to 7.4s (just outside 2.5s lead-in)", () => clock.CurrentTime = 7400);
            AddAssert("ModDisplay still hidden", () => !hudOverlay.GimmickDisplay!.IsModDisplayVisible);
            AddAssert("only selected NF in ModDisplay", () => modAcronyms(), () => Is.EqualTo(new[] { "NF" }));

            AddStep("seek to 7.6s (inside 2.5s lead-in)", () => clock.CurrentTime = 7600);
            AddUntilStep("ModDisplay fades in before mod change", () => hudOverlay.GimmickDisplay!.IsModDisplayVisible);
            AddAssert("incoming HD and FL appended to NF", () => modAcronyms(), () => Is.EquivalentTo(new[] { "NF", "HD", "FL" }));

            AddStep("seek to 11s (active, within 2.5s after start)", () => clock.CurrentTime = 11000);
            AddAssert("ModDisplay stays visible", () => hudOverlay.GimmickDisplay!.IsModDisplayVisible);
            AddAssert("active mods include NF, HD, FL", () => modAcronyms(), () => Is.EquivalentTo(new[] { "NF", "HD", "FL" }));

            AddStep("seek to 13s (past 2.5s linger)", () => clock.CurrentTime = 13000);
            AddUntilStep("ModDisplay fades out after 2.5s", () => !hudOverlay.GimmickDisplay!.IsModDisplayVisible);

            AddStep("seek to 18s (2s before section end)", () => clock.CurrentTime = 18000);
            AddUntilStep("ModDisplay reappears before end", () => hudOverlay.GimmickDisplay!.IsModDisplayVisible);
            AddAssert("still showing NF, HD, FL until end", () => modAcronyms(), () => Is.EquivalentTo(new[] { "NF", "HD", "FL" }));

            AddStep("seek to 21s (1s after section end)", () => clock.CurrentTime = 21000);
            AddAssert("ModDisplay lingers after end", () => hudOverlay.GimmickDisplay!.IsModDisplayVisible);
            AddAssert("forced mods removed leaving NF", () => modAcronyms(), () => Is.EqualTo(new[] { "NF" }));

            AddStep("seek to 23s (past 2.5s linger)", () => clock.CurrentTime = 23000);
            AddUntilStep("ModDisplay fades out again", () => !hudOverlay.GimmickDisplay!.IsModDisplayVisible);
        }

        [Test]
        public void TestRateAdjustedModWindowAndEndsIn()
        {
            var selectedMods = new Mod[] { new OsuModDoubleTime() };
            var beatmap = createBeatmap(
                new GimmickSection
                {
                    Id = 1,
                    StartTime = 20000,
                    EndTime = 35000,
                    ForceHardRock = true,
                });

            AddStep("set DT 1.5x tempo", () => clock.AdjustmentsFromMods.AddAdjustment(AdjustableProperty.Tempo, new BindableDouble(1.5)));
            loadHud(beatmap, selectedMods);

            // At 1.5x, 2.5 real seconds = 3750ms beatmap time -> lead-in starts at 16250ms.
            AddStep("seek to 15s (outside 3.75s beatmap lead-in)", () => clock.CurrentTime = 15000);
            AddUntilStep("ModDisplay hidden after intro", () => !hudOverlay.GimmickDisplay!.IsModDisplayVisible);

            AddStep("seek to 16.5s (inside 2.5 real-second lead-in)", () => clock.CurrentTime = 16500);
            AddUntilStep("ModDisplay appears 2.5 real seconds early", () => hudOverlay.GimmickDisplay!.IsModDisplayVisible);
            AddAssert("HR appended to DT", () => modAcronyms(), () => Is.EquivalentTo(new[] { "DT", "HR" }));

            // At 20s with 15s beatmap duration at 1.5x -> 10 real seconds remaining.
            AddStep("seek to 20s", () => clock.CurrentTime = 20000);
            AddUntilStep("Ends in reflects 10 real seconds", () => hudOverlay.GimmickDisplay!.EndsInText == "Ends in: 0:10");
            AddAssert("Forced HR updates difficulty display", () => hudOverlay.GimmickDisplay!.GimmickText, () => Is.EqualTo("Gimmick: CS5.2 AR10 OD10 HP7"));
        }

        [Test]
        public void TestInvertSelectedModAndSpeedModDisplay()
        {
            var selectedMods = new Mod[] { new OsuModHidden(), new OsuModNoFail() };
            var beatmap = createBeatmap(
                new GimmickSection
                {
                    Id = 1,
                    StartTime = 10000,
                    EndTime = 20000,
                    ForceHidden = true,
                    RemoveSelectedMods = true,
                    SpeedMod = GimmickSpeedMod.DoubleTime,
                    SpeedRate = 1.25f,
                });

            loadHud(beatmap, selectedMods);

            AddStep("seek to 4s", () => clock.CurrentTime = 4000);
            AddUntilStep("ModDisplay hidden after intro", () => !hudOverlay.GimmickDisplay!.IsModDisplayVisible);
            AddAssert("selected HD and NF present", () => modAcronyms(), () => Is.EquivalentTo(new[] { "HD", "NF" }));

            AddStep("seek to 8s (2s before section)", () => clock.CurrentTime = 8000);
            AddUntilStep("ModDisplay appears before mod change", () => hudOverlay.GimmickDisplay!.IsModDisplayVisible);
            AddAssert("DT incoming and HD dropped in preview", () => modAcronyms(), () => Is.EquivalentTo(new[] { "NF", "DT" }));

            AddStep("seek to 11s (inside section)", () => clock.CurrentTime = 11000);
            AddAssert("HD removed, NF and DT active", () => modAcronyms(), () => Is.EquivalentTo(new[] { "NF", "DT" }));

            AddStep("seek to 21s (after section)", () => clock.CurrentTime = 21000);
            AddUntilStep("HD restored and DT removed", () => modAcronyms().SequenceEqual(new[] { "HD", "NF" }));
        }

        [Test]
        public void TestOverlappingSectionsUseLatestHpUnionFailAndEarliestEnd()
        {
            var beatmap = createBeatmap(
                new GimmickSection
                {
                    Id = 1,
                    StartTime = 5000,
                    EndTime = 30000,
                    NoDrain = true,
                    NoMiss = true,
                },
                new GimmickSection
                {
                    Id = 2,
                    StartTime = 10000,
                    EndTime = 18000,
                    Name = "Chorus",
                    CircleSize = 6,
                    HPCap = 50,
                    NoSliderBreak = true,
                    EnableCountLimits = true,
                    Max100s = new CountLimit(5, false),
                });

            loadHud(beatmap, Array.Empty<Mod>());

            AddStep("seek to 12s (both sections active)", () => clock.CurrentTime = 12000);
            AddUntilStep("panel visible", () => hudOverlay.GimmickDisplay!.IsPanelVisible);

            AddAssert("named difficulty header shown", () => hudOverlay.GimmickDisplay!.GimmickText, () => Is.EqualTo("Gimmick (Chorus): CS6 AR8 OD8 HP5"));
            AddAssert("latest HP section wins", () => hudOverlay.GimmickDisplay!.HPRulesText, () => Is.EqualTo("HP Rules: Cap 50%"));
            AddAssert("fail rules union both active sections", () => hudOverlay.GimmickDisplay!.FailRulesText, () => Is.EqualTo("Fail Rules: No miss, No slider break, Max 5 100s"));
            AddAssert("ends in tracks earliest ending section (6s)", () => hudOverlay.GimmickDisplay!.EndsInText, () => Is.EqualTo("Ends in: 0:06"));
        }

        private string[] modAcronyms() => hudOverlay.ModDisplay.Current.Value.Select(m => m.Acronym).ToArray();

        private void loadHud(OsuBeatmap beatmap, Mod[] selectedMods)
        {
            AddStep("load HUDOverlay with gimmick timeline", () =>
            {
                var ruleset = new OsuRuleset();
                var timeline = ruleset.CreateGimmickTimeline(beatmap, beatmap, selectedMods);

                Child = hudOverlay = new HUDOverlay(null, selectedMods, new PlayerConfiguration(), timeline);
            });

            AddUntilStep("wait for HUD load", () => hudOverlay.IsLoaded && hudOverlay.GimmickDisplay?.IsLoaded == true);
        }

        private static OsuBeatmap createBeatmap(params GimmickSection[] sections)
        {
            var beatmap = new OsuBeatmap
            {
                Difficulty = new BeatmapDifficulty
                {
                    CircleSize = 4,
                    ApproachRate = 8,
                    OverallDifficulty = 8,
                    DrainRate = 5,
                    SliderTickRate = 1,
                },
                Gimmicks = new BeatmapGimmicks(),
            };

            foreach (var s in sections)
                beatmap.Gimmicks.Add(s);

            for (int i = 0; i < 6; i++)
                beatmap.HitObjects.Add(new HitCircle { StartTime = 10000 + i * 5000 });

            return beatmap;
        }

        private sealed class ManualGameplayClock : IGameplayClock
        {
            public double CurrentTime { get; set; }
            public double Rate { get; set; } = 1;
            public bool IsRunning => true;
            public double ElapsedFrameTime => 16;
            public double FramesPerSecond => 60;
            public double StartTime => 0;
            public double GameplayStartTime => 0;
            public IAdjustableAudioComponent AdjustmentsFromMods { get; } = new AudioAdjustments();
            public IBindable<bool> IsPaused { get; } = new BindableBool();
            public bool IsRewinding => false;
            public void ProcessFrame() { }
        }
    }
}
