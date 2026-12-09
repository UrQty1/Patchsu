// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Models;
using osu.Game.Practice;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Scoring;
using osu.Game.Tests.Database;
using Realms;

namespace osu.Game.Tests.NonVisual
{
    /// <summary>
    /// Practice scores are saved with a variant <see cref="ScoreInfo.BeatmapHash"/> so vanilla lazer, sharing the realm, never lists them.
    /// </summary>
    [TestFixture]
    public partial class PracticeScoreVariantHashTest : RealmTest
    {
        private const string beatmap_hash = "5f1e8b2a7c4d9e0f3a6b8c1d2e4f7a9b0c3d5e8f1a2b4c6d7e9f0a1b3c5d7e9f";

        private static OsuModPractice createPracticeMod(double start = 10_000, double end = 20_000, int loops = 4)
        {
            var mod = new OsuModPractice();
            mod.StartTime.Value = start;
            mod.EndTime.Value = end;
            mod.LoopCount.Value = loops;
            mod.TransformationVersion.Value = ModPractice.CURRENT_FORMAT_VERSION;
            return mod;
        }

        [Test]
        public void TestVariantHashIsDeterministicPrefixedAndPerSettings()
        {
            string hash = PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, createPracticeMod());

            Assert.That(hash, Is.EqualTo(PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, createPracticeMod())));
            Assert.That(hash, Does.StartWith(PracticeScoreHelper.GetVariantHashPrefix(beatmap_hash)));
            Assert.That(hash, Is.Not.EqualTo(beatmap_hash));
            Assert.That(hash, Is.Not.EqualTo(PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, createPracticeMod(loops: 5))));
            Assert.That(hash, Is.Not.EqualTo(PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, createPracticeMod(end: 21_000))));
        }

        [Test]
        public void TestVariantHashCoversAllPartsAndPlayGaps()
        {
            var single = createPracticeMod(10_000, 20_000, 2);
            var singleGapsOff = createPracticeMod(10_000, 20_000, 2);
            singleGapsOff.PlayGaps.Value = false;

            // Single-part hash is unaffected by PlayGaps.
            string singleHash = PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, single);
            Assert.That(PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, singleGapsOff), Is.EqualTo(singleHash));

            var twoParts = createPracticeMod(10_000, 20_000, 2);
            twoParts.ExtraParts.Value = "30000:40000:3";
            string twoPartsHash = PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, twoParts);
            Assert.That(twoPartsHash, Is.Not.EqualTo(singleHash));

            var twoPartsDiffLoops = createPracticeMod(10_000, 20_000, 2);
            twoPartsDiffLoops.ExtraParts.Value = "30000:40000:4";
            Assert.That(PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, twoPartsDiffLoops), Is.Not.EqualTo(twoPartsHash));

            var twoPartsGapsOff = createPracticeMod(10_000, 20_000, 2);
            twoPartsGapsOff.ExtraParts.Value = "30000:40000:3";
            twoPartsGapsOff.PlayGaps.Value = false;
            Assert.That(PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, twoPartsGapsOff), Is.Not.EqualTo(twoPartsHash));

            // Canonical ordering: same parts specified in swapped order produce the same hash.
            var swapped = createPracticeMod(30_000, 40_000, 3);
            swapped.ExtraParts.Value = "10000:20000:2";
            Assert.That(PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, swapped), Is.EqualTo(twoPartsHash));
        }

        [Test]
        public void TestVariantHashIncludesPerPartFadeIn()
        {
            var punchy = createPracticeMod(10_000, 20_000, 2);
            punchy.SetParts(new[]
            {
                new ModPractice.PracticePart(10_000, 20_000, 2, ModPractice.PracticeFadeStyle.Punchy),
                new ModPractice.PracticePart(30_000, 40_000, 3, ModPractice.PracticeFadeStyle.Punchy),
            });

            var part1Smooth = createPracticeMod(10_000, 20_000, 2);
            part1Smooth.SetParts(new[]
            {
                new ModPractice.PracticePart(10_000, 20_000, 2, ModPractice.PracticeFadeStyle.Smooth),
                new ModPractice.PracticePart(30_000, 40_000, 3, ModPractice.PracticeFadeStyle.Punchy),
            });

            var part2Cut = createPracticeMod(10_000, 20_000, 2);
            part2Cut.SetParts(new[]
            {
                new ModPractice.PracticePart(10_000, 20_000, 2, ModPractice.PracticeFadeStyle.Punchy),
                new ModPractice.PracticePart(30_000, 40_000, 3, ModPractice.PracticeFadeStyle.Cut),
            });

            string hPunchy = PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, punchy);
            string hSmooth = PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, part1Smooth);
            string hCut = PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, part2Cut);

            Assert.That(hSmooth, Is.Not.EqualTo(hPunchy));
            Assert.That(hCut, Is.Not.EqualTo(hPunchy));
            Assert.That(hCut, Is.Not.EqualTo(hSmooth));
        }

        [Test]
        public void TestPracticeScoreHiddenFromVanillaQueriesAndFoundByPatchsu()
        {
            RunTestWithRealm((realm, _) =>
            {
                Guid beatmapId = Guid.Empty;
                Guid normalScoreId = Guid.Empty;
                Guid practiceScoreId = Guid.Empty;

                realm.Write(r =>
                {
                    var ruleset = CreateRuleset();
                    var set = CreateBeatmapSet(ruleset);
                    var beatmap = set.Beatmaps[0];
                    beatmap.Hash = beatmap_hash;
                    r.Add(set);
                    beatmapId = beatmap.ID;

                    var normal = new ScoreInfo(beatmap, beatmap.Ruleset, new RealmUser()) { TotalScore = 500_000 };
                    r.Add(normal);
                    normalScoreId = normal.ID;

                    // As saved by Player for a Practice run.
                    var practiceMod = createPracticeMod();
                    var practice = new ScoreInfo(beatmap, beatmap.Ruleset, new RealmUser())
                    {
                        TotalScore = 900_000,
                        Mods = new Mod[] { practiceMod },
                        BeatmapHash = PracticeScoreHelper.GetVariantBeatmapHash(beatmap_hash, practiceMod),
                    };
                    r.Add(practice);
                    practiceScoreId = practice.ID;
                });

                realm.Run(r =>
                {
                    var beatmap = r.Find<BeatmapInfo>(beatmapId)!;

                    // Vanilla local leaderboard (LeaderboardManager before Patchsu).
                    var vanillaLeaderboard = r.All<ScoreInfo>().Filter($"{nameof(ScoreInfo.BeatmapInfo)}.{nameof(BeatmapInfo.ID)} == $0"
                                                                       + $" AND {nameof(ScoreInfo.BeatmapInfo)}.{nameof(BeatmapInfo.Hash)} == {nameof(ScoreInfo.BeatmapHash)}"
                                                                       + $" AND {nameof(ScoreInfo.Ruleset)}.{nameof(RulesetInfo.ShortName)} == $1"
                                                                       + $" AND {nameof(ScoreInfo.DeletePending)} == false", beatmapId, beatmap.Ruleset.ShortName)
                                              .AsEnumerable().Select(s => s.ID).ToArray();
                    Assert.That(vanillaLeaderboard, Is.EquivalentTo(new[] { normalScoreId }), "vanilla leaderboard");

                    // Vanilla song select rank badge (PanelLocalRankDisplay / TopLocalRank).
                    var vanillaRankBadge = r.All<ScoreInfo>().Where(s => s.BeatmapHash == beatmap.Hash && !s.DeletePending).AsEnumerable().Select(s => s.ID).ToArray();
                    Assert.That(vanillaRankBadge, Is.EquivalentTo(new[] { normalScoreId }), "vanilla rank badge");

                    // Vanilla user's local scores (local rank statistics, carousel local score filter).
                    var vanillaUserScores = r.GetAllLocalScoresForUser(null).AsEnumerable().Select(s => s.ID).ToArray();
                    Assert.That(vanillaUserScores, Does.Not.Contain(practiceScoreId), "vanilla user scores");

                    // Patchsu local leaderboard (LeaderboardManager): normal and Practice scores.
                    var patchsuLeaderboard = r.All<ScoreInfo>().Filter($"{nameof(ScoreInfo.BeatmapInfo)}.{nameof(BeatmapInfo.ID)} == $0"
                                                                       + $" AND ({nameof(ScoreInfo.BeatmapInfo)}.{nameof(BeatmapInfo.Hash)} == {nameof(ScoreInfo.BeatmapHash)}"
                                                                       + $" OR {nameof(ScoreInfo.BeatmapHash)} BEGINSWITH $2)"
                                                                       + $" AND {nameof(ScoreInfo.Ruleset)}.{nameof(RulesetInfo.ShortName)} == $1"
                                                                       + $" AND {nameof(ScoreInfo.DeletePending)} == false",
                                                  beatmapId, beatmap.Ruleset.ShortName, PracticeScoreHelper.GetVariantHashPrefix(beatmap.Hash))
                                              .AsEnumerable().ToArray();
                    Assert.That(patchsuLeaderboard.Select(s => s.ID), Is.EquivalentTo(new[] { normalScoreId, practiceScoreId }), "Patchsu leaderboard");

                    // The Practice score keeps its beatmap link and PR settings, which replays re-apply.
                    var practice = patchsuLeaderboard.Single(s => s.ID == practiceScoreId);
                    Assert.That(practice.BeatmapInfo?.ID, Is.EqualTo(beatmapId));
                    Assert.That(PracticeScoreHelper.IsPracticeScore(practice), Is.True);
                });

                // Saving the beatmap (editor) re-links scores by hash: the Practice variant must stay linked.
                realm.Write(r => r.Find<BeatmapInfo>(beatmapId)!.UpdateLocalScores(r));

                realm.Run(r =>
                {
                    Assert.That(r.Find<ScoreInfo>(practiceScoreId)!.BeatmapInfo?.ID, Is.EqualTo(beatmapId), "Practice score re-linked after UpdateLocalScores");
                    Assert.That(r.Find<ScoreInfo>(normalScoreId)!.BeatmapInfo?.ID, Is.EqualTo(beatmapId), "normal score re-linked after UpdateLocalScores");
                });
            });
        }
    }
}
