// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Osu;
using osu.Game.Tests.Beatmaps.IO;
using osu.Game.Tests.Visual;

namespace osu.Game.Tests.Beatmaps
{
    /// <summary>
    /// Patchsu (0012): song select's star rating (through <see cref="BeatmapDifficultyCache"/>) includes the map's gimmick sections.
    /// </summary>
    [HeadlessTest]
    public partial class TestSceneGimmickDifficultyCache : OsuTestScene
    {
        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        [Resolved]
        private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

        private BeatmapSetInfo importedSet = null!;

        [BackgroundDependencyLoader]
        private void load(OsuGameBase osu)
        {
            importedSet = BeatmapImportHelper.LoadQuickOszIntoOsu(osu).GetResultSafely();
        }

        [Test]
        public void TestCachedStarsIncludeSectionDifficulty()
        {
            BeatmapInfo beatmapInfo = null!;
            double plainStars = 0;
            double calculatedStars = 0;

            AddStep("add a CS 9 section", () =>
            {
                var working = beatmapManager.GetWorkingBeatmap(importedSet.Beatmaps.First(b => b.Ruleset.OnlineID == 0));
                plainStars = new OsuRuleset().CreateDifficultyCalculator(working).Calculate().StarRating;

                var gimmicks = new BeatmapGimmicks();
                gimmicks.Add(new GimmickSection { StartTime = 0, EndTime = -1, CircleSize = 9 });
                working.Beatmap.Gimmicks = gimmicks;

                beatmapManager.Save(working.BeatmapInfo, working.Beatmap);
                beatmapInfo = working.BeatmapInfo;

                calculatedStars = new OsuRuleset().CreateDifficultyCalculator(beatmapManager.GetWorkingBeatmap(beatmapInfo)).Calculate().StarRating;
            });

            AddAssert("section raises stars", () => calculatedStars, () => Is.GreaterThan(plainStars + 0.1));
            AddAssert("cache matches calculator", () => difficultyCache.GetDifficultyAsync(beatmapInfo).GetResultSafely()!.Value.Stars,
                () => Is.EqualTo(calculatedStars).Within(0.0001));
        }
    }
}
