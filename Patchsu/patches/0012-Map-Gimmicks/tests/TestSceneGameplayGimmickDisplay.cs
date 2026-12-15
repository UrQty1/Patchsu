//Created for Patchsu. Not affiliated with ppy Pty Ltd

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
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osu.Game.Skinning;
using osu.Game.Skinning.Components;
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
        private IGameplayClock gameplayClock { get; }

        public TestSceneGameplayGimmickDisplay()
        {
            scoreProcessor = gameplayState.ScoreProcessor;
            gameplayClock = clock = new ManualGameplayClock();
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
        public void TestTopLeftDisplayIdleActiveModsDifficultyHpFailAndEndsIn()
        {
            var beatmap = createBeatmap(
                new GimmickSection
                {
                    Id = 1,
                    Name = "Boss",
                    StartTime = 10000,
                    EndTime = 25000,
                    ForceHidden = true,
                    ForceFlashlight = true,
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

            AddAssert("GimmickDisplay is a skinnable component", () => hudOverlay.GimmickDisplay is ISerialisableDrawable);

            AddStep("seek before section (5s)", () => clock.CurrentTime = 5000);
            AddUntilStep("panel stays visible in idle state", () => hudOverlay.GimmickDisplay!.IsPanelVisible && !hudOverlay.GimmickDisplay.IsPanelActive);
            AddAssert("idle panel target alpha is 30%", () => hudOverlay.GimmickDisplay!.PanelTargetAlpha, () => Is.EqualTo(GameplayGimmickDisplay.IDLE_ALPHA).Within(0.01f));
            AddAssert("idle header shows next gimmick name", () => hudOverlay.GimmickDisplay!.SectionNameText, () => Is.EqualTo("Boss"));
            AddAssert("idle timer shows Next in 5s", () => hudOverlay.GimmickDisplay!.EndsInText, () => Is.EqualTo("Next in: 0:05"));
            AddAssert("idle hides Mods line", () => hudOverlay.GimmickDisplay!.ModsText, () => Is.Empty);
            AddAssert("idle hides Difficulty line", () => hudOverlay.GimmickDisplay!.DifficultyText, () => Is.Empty);

            AddStep("seek into section (15s)", () => clock.CurrentTime = 15000);
            AddUntilStep("panel active inside section", () => hudOverlay.GimmickDisplay!.IsPanelActive);
            AddAssert("active panel target alpha is 100%", () => hudOverlay.GimmickDisplay!.PanelTargetAlpha, () => Is.EqualTo(1f).Within(0.01f));
            AddAssert("section header shows Boss", () => hudOverlay.GimmickDisplay!.SectionNameText, () => Is.EqualTo("Boss"));
            AddAssert("Mods line shows HD, FL", () => hudOverlay.GimmickDisplay!.ModsText, () => Is.EqualTo("Mods: HD, FL"));
            AddAssert("difficulty line shows section stats", () => hudOverlay.GimmickDisplay!.DifficultyText, () => Is.EqualTo("Difficulty: CS7 AR9 OD9 HP9"));
            AddAssert("HP rules line shown", () => hudOverlay.GimmickDisplay!.HPRulesText, () => Is.EqualTo("HP Rules: No drain, Miss: -25%"));
            AddAssert("Fail rules line shown", () => hudOverlay.GimmickDisplay!.FailRulesText, () => Is.EqualTo("Fail on: miss, sec acc <98%"));
            AddAssert("Ends in shows 10s remaining", () => hudOverlay.GimmickDisplay!.EndsInText, () => Is.EqualTo("Ends in: 0:10"));
            AddAssert("progress bar at 1/3", () => hudOverlay.GimmickDisplay!.SectionProgress, () => Is.EqualTo(1f / 3f).Within(0.01f));

            AddStep("seek after section (26s)", () => clock.CurrentTime = 26000);
            AddUntilStep("panel returns to idle after section", () => hudOverlay.GimmickDisplay!.IsPanelVisible && !hudOverlay.GimmickDisplay.IsPanelActive);
            AddAssert("idle panel target alpha is 30% after section", () => hudOverlay.GimmickDisplay!.PanelTargetAlpha, () => Is.EqualTo(GameplayGimmickDisplay.IDLE_ALPHA).Within(0.01f));
            AddAssert("no upcoming section shows Gimmick / None", () => hudOverlay.GimmickDisplay!.SectionNameText == "Gimmick" && hudOverlay.GimmickDisplay.EndsInText == "None");
            AddUntilStep("idle progress bar smoothly resets to 0", () => hudOverlay.GimmickDisplay!.SectionProgress <= 0.001f);
        }

        [Test]
        public void TestPanelHoldsThroughSmallGapsBeforeDimming()
        {
            var beatmap = createBeatmap(
                new GimmickSection { Id = 1, Name = "A", StartTime = 10000, EndTime = 12000, ForceHidden = true },
                new GimmickSection { Id = 2, Name = "B", StartTime = 12300, EndTime = 14000, ForceHidden = true });

            loadHud(beatmap, Array.Empty<Mod>());

            AddStep("seek into first section", () => clock.CurrentTime = 11000);
            AddUntilStep("panel active on A", () => hudOverlay.GimmickDisplay!.IsPanelActive && hudOverlay.GimmickDisplay.SectionNameText == "A");

            AddStep("seek into the 300ms gap", () => clock.CurrentTime = 12150);
            AddAssert("panel keeps showing A at full alpha", () => hudOverlay.GimmickDisplay!.IsPanelActive
                                                                    && hudOverlay.GimmickDisplay.SectionNameText == "A"
                                                                    && hudOverlay.GimmickDisplay.PanelTargetAlpha == 1f);

            AddStep("seek into second section", () => clock.CurrentTime = 12500);
            AddUntilStep("panel active on B", () => hudOverlay.GimmickDisplay!.IsPanelActive && hudOverlay.GimmickDisplay.SectionNameText == "B");

            AddStep("seek 0.5s after the last section", () => clock.CurrentTime = 14500);
            AddAssert("panel still held", () => hudOverlay.GimmickDisplay!.IsPanelActive);

            AddStep("seek 1.2s after the last section", () => clock.CurrentTime = 15200);
            AddUntilStep("panel dims to idle", () => !hudOverlay.GimmickDisplay!.IsPanelActive);
            AddAssert("idle alpha", () => hudOverlay.GimmickDisplay!.PanelTargetAlpha, () => Is.EqualTo(GameplayGimmickDisplay.IDLE_ALPHA).Within(0.01f));
        }

        [Test]
        public void TestBeatmapAttributeTextShowsGimmickSectionValues()
        {
            var beatmap = createBeatmap(
                new GimmickSection
                {
                    Id = 1,
                    Name = "Boss",
                    StartTime = 10000,
                    EndTime = 25000,
                    ForceHidden = true,
                    ForceFlashlight = true,
                    CircleSize = 7,
                    ApproachRate = 9,
                    OverallDifficulty = 9,
                    DrainRate = 9,
                    NoDrain = true,
                    HPMiss = -25,
                    NoMiss = true,
                });

            loadHud(beatmap, Array.Empty<Mod>());

            var texts = new Dictionary<BeatmapAttribute, BeatmapAttributeText>();

            AddStep("add gimmick attribute texts", () =>
            {
                foreach (var attribute in new[]
                         {
                             BeatmapAttribute.GimmickSectionMods, BeatmapAttribute.GimmickSectionDifficulty, BeatmapAttribute.GimmickSectionHPRules,
                             BeatmapAttribute.GimmickSectionFailRules, BeatmapAttribute.GimmickSectionTimer, BeatmapAttribute.GimmickSectionProgress,
                             BeatmapAttribute.GimmickSectionName,
                         })
                {
                    var text = new BeatmapAttributeText();
                    text.Attribute.Value = attribute;
                    texts[attribute] = text;
                    hudOverlay.Add(text);
                }
            });

            AddStep("seek before section (5s)", () => clock.CurrentTime = 5000);
            AddUntilStep("timer counts to next section", () => textOf(BeatmapAttribute.GimmickSectionTimer), () => Is.EqualTo("Next gimmick in: 0:05"));
            AddAssert("mods empty before section", () => textOf(BeatmapAttribute.GimmickSectionMods), () => Is.EqualTo("Gimmick mods: "));
            AddAssert("name shows next section", () => textOf(BeatmapAttribute.GimmickSectionName), () => Is.EqualTo("Gimmick: Boss"));

            AddStep("seek into section (15s)", () => clock.CurrentTime = 15000);
            AddUntilStep("mods shown", () => textOf(BeatmapAttribute.GimmickSectionMods), () => Is.EqualTo("Gimmick mods: HD, FL"));
            AddAssert("difficulty shown", () => textOf(BeatmapAttribute.GimmickSectionDifficulty), () => Is.EqualTo("Gimmick difficulty: CS7 AR9 OD9 HP9"));
            AddAssert("HP rules shown", () => textOf(BeatmapAttribute.GimmickSectionHPRules), () => Is.EqualTo("Gimmick HP rules: No drain, Miss: -25%"));
            AddAssert("fail rules shown", () => textOf(BeatmapAttribute.GimmickSectionFailRules), () => Is.EqualTo("Gimmick fail rules: miss"));
            AddAssert("timer counts to section end", () => textOf(BeatmapAttribute.GimmickSectionTimer), () => Is.EqualTo("Gimmick ends in: 0:10"));
            AddAssert("progress shown", () => textOf(BeatmapAttribute.GimmickSectionProgress), () => Is.EqualTo("Gimmick progress: 33%"));
            AddAssert("name shows active section", () => textOf(BeatmapAttribute.GimmickSectionName), () => Is.EqualTo("Gimmick: Boss"));

            AddStep("seek 0.5s after section", () => clock.CurrentTime = 25500);
            AddUntilStep("values held at section end", () => textOf(BeatmapAttribute.GimmickSectionProgress), () => Is.EqualTo("Gimmick progress: 100%"));
            AddAssert("mods still held", () => textOf(BeatmapAttribute.GimmickSectionMods), () => Is.EqualTo("Gimmick mods: HD, FL"));

            AddStep("seek after hold", () => clock.CurrentTime = 27000);
            AddUntilStep("mods cleared", () => textOf(BeatmapAttribute.GimmickSectionMods), () => Is.EqualTo("Gimmick mods: "));
            AddAssert("progress cleared", () => textOf(BeatmapAttribute.GimmickSectionProgress), () => Is.EqualTo("Gimmick progress: "));
            AddAssert("name empty without a next section", () => textOf(BeatmapAttribute.GimmickSectionName), () => Is.EqualTo("Gimmick: "));

            string textOf(BeatmapAttribute attribute) => texts[attribute].ChildrenOfType<OsuSpriteText>().Single().Text.ToString();
        }

        [Test]
        public void TestTimerTicksDoNotResizePanelWidth()
        {
            var beatmap = createBeatmap(
                new GimmickSection
                {
                    Id = 1,
                    StartTime = 10000,
                    EndTime = 20000,
                    ForceHidden = true,
                });

            loadHud(beatmap, Array.Empty<Mod>());

            float widthAt9s = 0;

            AddStep("seek to 9s remaining", () => clock.CurrentTime = 11000);
            AddUntilStep("shows Ends in: 0:09", () => hudOverlay.GimmickDisplay!.EndsInText == "Ends in: 0:09" && hudOverlay.GimmickDisplay.PanelDrawWidth > 0);
            AddStep("capture width at 0:09", () => widthAt9s = hudOverlay.GimmickDisplay!.PanelDrawWidth);

            AddStep("seek to 1s remaining", () => clock.CurrentTime = 19000);
            AddUntilStep("shows Ends in: 0:01", () => hudOverlay.GimmickDisplay!.EndsInText == "Ends in: 0:01");
            AddAssert("panel width unchanged between 0:09 and 0:01", () => hudOverlay.GimmickDisplay!.PanelDrawWidth, () => Is.EqualTo(widthAt9s).Within(0.01f));
        }

        [Test]
        public void TestHiddenOnNonGimmickBeatmap()
        {
            AddStep("load HUDOverlay without gimmick timeline", () =>
            {
                Child = hudOverlay = new HUDOverlay(null, Array.Empty<Mod>(), new PlayerConfiguration(), null);
            });

            AddUntilStep("wait for HUD load", () => hudOverlay.IsLoaded && hudOverlay.GimmickDisplay?.IsLoaded == true);
            AddAssert("panel hidden when beatmap has no gimmicks", () => !hudOverlay.GimmickDisplay!.IsPanelVisible && hudOverlay.GimmickDisplay.PanelTargetAlpha == 0f);
            AddAssert("not active for top-left layout", () => !hudOverlay.GimmickDisplay!.IsActiveForLayout);
            AddAssert("registered in skin editor available drawables", () => SerialisedDrawableInfo.GetAllAvailableDrawables(null).Contains(typeof(GameplayGimmickDisplay)));
            AddAssert("serialisable info roundtrips cleanly", () =>
            {
                var info = hudOverlay.GimmickDisplay!.CreateSerialisedInfo();
                return info.Type == typeof(GameplayGimmickDisplay);
            });
        }

        [Test]
        public void TestModDisplayTransitionFromZeroSelectedMods()
        {
            var beatmap = createBeatmap(
                new GimmickSection
                {
                    Id = 1,
                    StartTime = 10000,
                    EndTime = 20000,
                    ForceHidden = true,
                });

            loadHud(beatmap, Array.Empty<Mod>());

            AddStep("seek to 7.6s (lead-in before 500ms delay)", () => clock.CurrentTime = 7600);
            AddUntilStep("ModDisplay ready in lead-in", () => hudOverlay.GimmickModController!.IsModDisplayVisible);
            AddAssert("still empty before 500ms", () => modAcronyms(), () => Is.Empty);

            AddStep("seek to 8.1s (past 500ms delay)", () => clock.CurrentTime = 8100);
            AddUntilStep("HD slides in and blinks", () => hudOverlay.GimmickModController!.IsModPreviewActive && modAcronyms().SequenceEqual(new[] { "HD" }));
            AddAssert("HD is blinking", () => hudOverlay.GimmickModController!.TransitioningModCount, () => Is.EqualTo(1));

            AddStep("seek to 10.5s (active)", () => clock.CurrentTime = 10500);
            AddUntilStep("HD stops blinking", () => hudOverlay.GimmickModController!.TransitioningModCount == 0);
            AddAssert("HD active in bar", () => modAcronyms(), () => Is.EqualTo(new[] { "HD" }));

            AddStep("seek to 18.1s (preview before end)", () => clock.CurrentTime = 18100);
            AddUntilStep("HD blinks before deactivation", () => hudOverlay.GimmickModController!.TransitioningModCount == 1);

            AddStep("seek to 20.1s (deactivated)", () => clock.CurrentTime = 20100);
            AddUntilStep("HD removed from Current and slides out", () => modAcronyms().Length == 0 && hudOverlay.GimmickModController!.IsModDisplayVisible);
            AddUntilStep("departing HD expires after slide-out", () => hudOverlay.ModDisplay.DepartingIconCount == 0);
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
            AddUntilStep("shows base difficulty at start", () => hudOverlay.GimmickDisplay!.DifficultyText == "Difficulty: CS4 AR8 OD8 HP5");
            AddAssert("progress at 0%", () => hudOverlay.GimmickDisplay!.SectionProgress, () => Is.EqualTo(0f).Within(0.01f));
            AddAssert("no Mods line", () => hudOverlay.GimmickDisplay!.ModsText, () => Is.Empty);
            AddAssert("no HP rules line", () => hudOverlay.GimmickDisplay!.HPRulesText, () => Is.Empty);
            AddAssert("no Fail rules line", () => hudOverlay.GimmickDisplay!.FailRulesText, () => Is.Empty);

            AddStep("seek to midpoint (15s)", () => clock.CurrentTime = 15000);
            AddUntilStep("shows midpoint difficulty", () => hudOverlay.GimmickDisplay!.DifficultyText == "Difficulty: CS6 AR9 OD8 HP5");
            AddAssert("progress at 50%", () => hudOverlay.GimmickDisplay!.SectionProgress, () => Is.EqualTo(0.5f).Within(0.01f));

            AddStep("seek to 75% (17.5s)", () => clock.CurrentTime = 17500);
            AddUntilStep("shows 75% gradual difficulty", () => hudOverlay.GimmickDisplay!.DifficultyText == "Difficulty: CS7 AR9.5 OD8 HP5");
            AddAssert("progress at 75%", () => hudOverlay.GimmickDisplay!.SectionProgress, () => Is.EqualTo(0.75f).Within(0.01f));

            AddStep("seek to end (20s)", () => clock.CurrentTime = 20000);
            AddUntilStep("shows target difficulty at end", () => hudOverlay.GimmickDisplay!.DifficultyText == "Difficulty: CS8 AR10 OD8 HP5");
            AddAssert("progress at 100%", () => hudOverlay.GimmickDisplay!.SectionProgress, () => Is.EqualTo(1f).Within(0.01f));
        }

        [Test]
        public void TestModDisplayDelayedSlideInBlinkAndSlideOut()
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
            AddUntilStep("ModDisplay faded out after intro", () => !hudOverlay.GimmickModController!.IsModDisplayVisible);

            AddStep("seek to 7.4s (outside 2.5s lead-in)", () => clock.CurrentTime = 7400);
            AddAssert("ModDisplay still hidden", () => !hudOverlay.GimmickModController!.IsModDisplayVisible);
            AddAssert("only selected NF in ModDisplay", () => modAcronyms(), () => Is.EqualTo(new[] { "NF" }));

            AddStep("seek to 7.6s (lead-in faded in, before 500ms preview delay)", () => clock.CurrentTime = 7600);
            AddUntilStep("ModDisplay fades in before mod change", () => hudOverlay.GimmickModController!.IsModDisplayVisible);
            AddAssert("not in preview yet", () => !hudOverlay.GimmickModController!.IsModPreviewActive);
            AddAssert("still only NF before 500ms pass", () => modAcronyms(), () => Is.EqualTo(new[] { "NF" }));

            AddStep("seek to 8.1s (past 500ms delay)", () => clock.CurrentTime = 8100);
            AddUntilStep("preview active and incoming HD/FL appended", () => hudOverlay.GimmickModController!.IsModPreviewActive);
            AddAssert("incoming HD and FL appended to NF", () => modAcronyms(), () => Is.EquivalentTo(new[] { "NF", "HD", "FL" }));
            AddAssert("HD and FL are blinking", () => hudOverlay.GimmickModController!.TransitioningModCount, () => Is.EqualTo(2));

            AddStep("seek to 11s (active, within 2.5s after start)", () => clock.CurrentTime = 11000);
            AddUntilStep("blinking stopped after activation", () => hudOverlay.GimmickModController!.TransitioningModCount == 0);
            AddAssert("ModDisplay stays visible", () => hudOverlay.GimmickModController!.IsModDisplayVisible);
            AddAssert("active mods include NF, HD, FL", () => modAcronyms(), () => Is.EquivalentTo(new[] { "NF", "HD", "FL" }));

            AddStep("seek to 13s (past 2.5s linger)", () => clock.CurrentTime = 13000);
            AddUntilStep("ModDisplay fades out after 2.5s", () => !hudOverlay.GimmickModController!.IsModDisplayVisible);

            AddStep("seek to 17.6s (2.4s before end, before 500ms delay)", () => clock.CurrentTime = 17600);
            AddUntilStep("ModDisplay reappears before end", () => hudOverlay.GimmickModController!.IsModDisplayVisible);
            AddAssert("not blinking before 500ms", () => hudOverlay.GimmickModController!.TransitioningModCount, () => Is.EqualTo(0));

            AddStep("seek to 18.1s (past 500ms delay before end)", () => clock.CurrentTime = 18100);
            AddUntilStep("outgoing HD and FL blink before removal", () => hudOverlay.GimmickModController!.TransitioningModCount == 2);
            AddAssert("still showing NF, HD, FL until end", () => modAcronyms(), () => Is.EquivalentTo(new[] { "NF", "HD", "FL" }));

            AddStep("seek to 20.1s (right after section end)", () => clock.CurrentTime = 20100);
            AddUntilStep("forced mods removed leaving NF", () => modAcronyms().SequenceEqual(new[] { "NF" }));
            AddAssert("ModDisplay lingers after end", () => hudOverlay.GimmickModController!.IsModDisplayVisible);
            AddUntilStep("departing icons finish sliding out", () => hudOverlay.ModDisplay.DepartingIconCount == 0);

            AddStep("seek to 23s (past 2.5s linger)", () => clock.CurrentTime = 23000);
            AddUntilStep("ModDisplay fades out again", () => !hudOverlay.GimmickModController!.IsModDisplayVisible);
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

            // At 1.5x, 2.5 real seconds = 3750ms beatmap time -> lead-in starts at 16250ms; +500ms real = 17000ms.
            AddStep("seek to 15s (outside 3.75s beatmap lead-in)", () => clock.CurrentTime = 15000);
            AddUntilStep("ModDisplay hidden after intro", () => !hudOverlay.GimmickModController!.IsModDisplayVisible);

            AddStep("seek to 16.5s (inside lead-in, before 500ms delay)", () => clock.CurrentTime = 16500);
            AddUntilStep("ModDisplay appears 2.5 real seconds early", () => hudOverlay.GimmickModController!.IsModDisplayVisible);
            AddAssert("only DT before 500ms preview delay", () => modAcronyms(), () => Is.EqualTo(new[] { "DT" }));

            AddStep("seek to 17.2s (past 500ms real delay)", () => clock.CurrentTime = 17200);
            AddUntilStep("HR appended to DT in preview", () => modAcronyms().Contains("HR"));

            // At 20s with 15s beatmap duration at 1.5x -> 10 real seconds remaining.
            AddStep("seek to 20s", () => clock.CurrentTime = 20000);
            AddUntilStep("Ends in reflects 10 real seconds", () => hudOverlay.GimmickDisplay!.EndsInText == "Ends in: 0:10");
            AddAssert("Mods line shows HR", () => hudOverlay.GimmickDisplay!.ModsText, () => Is.EqualTo("Mods: HR"));
            AddAssert("Forced HR updates difficulty display", () => hudOverlay.GimmickDisplay!.DifficultyText, () => Is.EqualTo("Difficulty: CS5.2 AR10 OD10 HP7"));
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
            AddUntilStep("ModDisplay hidden after intro", () => !hudOverlay.GimmickModController!.IsModDisplayVisible);
            AddAssert("selected HD and NF present", () => modAcronyms(), () => Is.EquivalentTo(new[] { "HD", "NF" }));

            AddStep("seek to 8.2s (preview before section)", () => clock.CurrentTime = 8200);
            AddUntilStep("ModDisplay appears with DT incoming and HD blinking", () => hudOverlay.GimmickModController!.IsModPreviewActive);
            AddAssert("HD stays until deactivation while DT slides in", () => modAcronyms(), () => Is.EquivalentTo(new[] { "HD", "NF", "DT" }));
            AddAssert("both HD and DT are blinking", () => hudOverlay.GimmickModController!.TransitioningModCount, () => Is.EqualTo(2));

            AddStep("seek to 11s (inside section)", () => clock.CurrentTime = 11000);
            AddUntilStep("HD removed leaving NF and DT", () => modAcronyms().SequenceEqual(new[] { "NF", "DT" }));
            AddAssert("Mods row shows DT and -HD", () => hudOverlay.GimmickDisplay!.ModsText, () => Is.EqualTo("Mods: DT, -HD"));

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
            AddUntilStep("panel active", () => hudOverlay.GimmickDisplay!.IsPanelActive);

            AddAssert("section name shown on top line", () => hudOverlay.GimmickDisplay!.SectionNameText, () => Is.EqualTo("Chorus"));
            AddAssert("difficulty line shown under section name", () => hudOverlay.GimmickDisplay!.DifficultyText, () => Is.EqualTo("Difficulty: CS6 AR8 OD8 HP5"));
            AddAssert("latest HP section wins", () => hudOverlay.GimmickDisplay!.HPRulesText, () => Is.EqualTo("HP Rules: Cap 50%"));
            AddAssert("fail rules union both active sections", () => hudOverlay.GimmickDisplay!.FailRulesText, () => Is.EqualTo("Fail on: miss, SB, >5 100s"));
            AddAssert("ends in tracks earliest ending section (6s)", () => hudOverlay.GimmickDisplay!.EndsInText, () => Is.EqualTo("Ends in: 0:06"));
            AddAssert("progress bar tracks earliest ending section (25%)", () => hudOverlay.GimmickDisplay!.SectionProgress, () => Is.EqualTo(0.25f).Within(0.01f));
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
