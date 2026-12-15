//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0001a local test (not part of the patch): seeded mod star rating consistency across BeatmapDifficultyCache,
// BeatmapMetadataDisplay (PlayerLoader) and BeatmapAttributeText (in-game HUD).
// Copy into osu.Game.Tests/Visual/Gameplay and run `dotnet test --filter TestSceneSeededStarRatingSync`.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Extensions;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Play;
using osu.Game.Skinning.Components;
using osu.Game.Tests.Beatmaps.IO;
using osu.Game.Utils;

namespace osu.Game.Tests.Visual.Gameplay
{
    [HeadlessTest]
    public partial class TestSceneSeededStarRatingSync : OsuTestScene
    {
        private BeatmapSetInfo importedSet = null!;

        [Resolved]
        private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load(OsuGameBase osu)
        {
            importedSet = BeatmapImportHelper.LoadQuickOszIntoOsu(osu).GetResultSafely();
        }

        [Test]
        public void TestUnseededDifficultyCacheIsDeterministicAndDoesNotMutateKey()
        {
            BeatmapInfo beatmapInfo = null!;
            var osuRuleset = new OsuRuleset().RulesetInfo;
            double firstStars = 0;
            double secondStars = 0;
            double thirdStars = 0;
            OsuModRandom modA = null!;
            OsuModRandom modB = null!;

            AddStep("compute unseeded random difficulty three times", () =>
            {
                beatmapInfo = importedSet.Beatmaps.First();
                modA = new OsuModRandom();
                modB = new OsuModRandom();

                firstStars = difficultyCache.GetDifficultyAsync(beatmapInfo, osuRuleset, new Mod[] { modA }).GetResultSafely()!.Value.Stars;
                secondStars = difficultyCache.GetDifficultyAsync(beatmapInfo, osuRuleset, new Mod[] { modB }).GetResultSafely()!.Value.Stars;
                thirdStars = difficultyCache.GetDifficultyAsync(beatmapInfo, osuRuleset, new Mod[] { new OsuModRandom() }).GetResultSafely()!.Value.Stars;
            });

            AddAssert("all unseeded lookups return identical star rating", () => firstStars == secondStars && secondStars == thirdStars);
            AddAssert("passed unseeded mods remain unseeded", () => modA.Seed.Value == null && modB.Seed.Value == null);
            AddAssert("unseeded preview matches seed 0", () =>
            {
                double seedZeroStars = difficultyCache.GetDifficultyAsync(beatmapInfo, osuRuleset, new Mod[] { new OsuModRandom { Seed = { Value = 0 } } }).GetResultSafely()!.Value.Stars;
                return Math.Abs(firstStars - seedZeroStars) < 1e-6;
            });
        }

        [Test]
        public void TestMetadataDisplayAndHudAttributeTextUseGameplaySeed()
        {
            BeatmapInfo beatmapInfo = null!;
            var osuRuleset = new OsuRuleset();
            double previewStars = 0;
            double seededStars = 0;
            Mod[] gameplayMods = null!;
            BeatmapMetadataDisplay metadataDisplay = null!;
            BeatmapAttributeText hudStarRating = null!;

            AddStep("pick a seed whose star rating differs from preview", () =>
            {
                beatmapInfo = importedSet.Beatmaps.First();
                Ruleset.Value = osuRuleset.RulesetInfo;
                Beatmap.Value = beatmapManager.GetWorkingBeatmap(beatmapInfo);
                SelectedMods.Value = new Mod[] { new OsuModRandom() };

                previewStars = difficultyCache.GetDifficultyAsync(beatmapInfo, osuRuleset.RulesetInfo, SelectedMods.Value).GetResultSafely()!.Value.Stars;

                for (int candidateSeed = 1; candidateSeed <= 50; candidateSeed++)
                {
                    var candidateMods = new Mod[] { new OsuModRandom { Seed = { Value = candidateSeed } } };
                    double candidateStars = difficultyCache.GetDifficultyAsync(beatmapInfo, osuRuleset.RulesetInfo, candidateMods).GetResultSafely()!.Value.Stars;

                    if (candidateStars.FormatStarRating().ToString() != previewStars.FormatStarRating().ToString())
                    {
                        gameplayMods = candidateMods;
                        seededStars = candidateStars;
                        break;
                    }
                }

                Assert.That(gameplayMods, Is.Not.Null, "expected at least one seed to differ from seed 0");
            });

            AddStep("create metadata display and update with gameplay mods", () =>
            {
                var logo = new OsuLogo { Scale = new osuTK.Vector2(0.1f) };
                metadataDisplay = new BeatmapMetadataDisplay(Beatmap.Value, SelectedMods, logo);
                Child = metadataDisplay;
            });

            AddUntilStep("metadata display loads", () => metadataDisplay.IsLoaded);

            AddStep("push seeded gameplay mods into metadata display", () =>
            {
                metadataDisplay.UpdateStarDifficulty(osuRuleset.RulesetInfo, gameplayMods);
            });

            AddUntilStep("metadata display shows exact seeded star rating", () =>
            {
                var display = metadataDisplay.ChildrenOfType<StarRatingDisplay>().Single();
                return Math.Abs(display.Current.Value.Stars - seededStars) < 1e-6;
            });

            AddStep("mount BeatmapAttributeText inside GameplayState with seeded mods", () =>
            {
                var playable = Beatmap.Value.GetPlayableBeatmap(osuRuleset.RulesetInfo, gameplayMods);
                var scoreProcessor = osuRuleset.CreateScoreProcessor();
                var healthProcessor = osuRuleset.CreateHealthProcessor(playable.HitObjects[0].StartTime);
                var gameplayState = new GameplayState(playable, osuRuleset, gameplayMods, new Score(), scoreProcessor, healthProcessor, Beatmap.Value.Storyboard, new Bindable<LocalUserPlayingState>());

                hudStarRating = new BeatmapAttributeText
                {
                    Attribute = { Value = BeatmapAttribute.StarRating },
                    Template = { Value = "{Value}" },
                };

                Child = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (Type, object)[] { (typeof(GameplayState), gameplayState) },
                    Child = hudStarRating,
                };
            });

            AddUntilStep("HUD star rating matches seeded star rating", () =>
            {
                string displayed = hudStarRating.ChildrenOfType<OsuSpriteText>().Single().Text.ToString();
                return displayed == seededStars.FormatStarRating().ToString();
            });
        }
    }
}
