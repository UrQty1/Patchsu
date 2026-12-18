//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Configuration;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Models;
using osu.Game.Online.Leaderboards;
using osu.Game.Patchsu;
using osu.Game.Practice;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Select;
using osu.Game.Tests.Resources;
using osuTK.Input;

namespace osu.Game.Tests.Visual.SongSelect
{
    public partial class TestSceneSongSelectPractice : SongSelectTestScene
    {
        [Test]
        public void TestReopenPracticeSetup()
        {
            BeatmapInfo source = null!;
            BeatmapInfo saved = null!;
            var mod = new OsuModPractice
            {
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                PlayIntro = { Value = false },
                PlayGaps = { Value = false },
            };
            mod.SetParts(new[]
            {
                new ModPractice.PracticePart(1000.125, 4000, 3, ModPractice.PracticeFadeStyle.Smooth, 1, true, 60, ModPractice.AdjustmentSide.Both, ModPractice.MirrorMode.Auto),
                new ModPractice.PracticePart(5000, 8000.25, 2, ModPractice.PracticeFadeStyle.Cut, Mirror: ModPractice.MirrorMode.Cycle),
            });

            AddStep("save a practice difficulty", () =>
            {
                Beatmaps.Import(TestResources.GetQuickTestBeatmapForImport()).WaitSafely();
                source = Beatmaps.GetAllUsableBeatmapSets().SelectMany(s => s.Beatmaps).First(b => b.Ruleset.OnlineID == 0);
                mod.BeatmapMD5.Value = source.MD5Hash;
                var pcm = new DecodedPcmAudio(new short[80000], 8000, 1);
                saved = new PracticeBeatmapSaver(Beatmaps, Realm, null).Save(Beatmaps.GetWorkingBeatmap(source), mod, @"loops", pcm).Beatmap;
            });
            LoadSongSelect();
            AddStep("select practice difficulty", () => Beatmap.Value = Beatmaps.GetWorkingBeatmap(saved));
            AddAssert("ordinary difficulty has no reopen action", () => !SongSelect.GetForwardActions(source).Any(i => i.Text.Value.ToString() == @"Reopen practice setup"));
            AddStep("reopen saved setup", () => SongSelect.GetForwardActions(saved).Single(i => i.Text.Value.ToString() == @"Reopen practice setup").Action.Value!());
            AddUntilStep("practice setup visible", () => SongSelect.ChildrenOfType<PracticeSetupOverlay>().SingleOrDefault()?.State.Value == Visibility.Visible);
            AddAssert("original difficulty selected", () => Beatmap.Value.BeatmapInfo.ID, () => Is.EqualTo(source.ID));
            AddAssert("sections and toggles restored", () =>
            {
                var overlay = SongSelect.ChildrenOfType<PracticeSetupOverlay>().Single();
                return overlay.Parts.SequenceEqual(mod.GetParts()) && !overlay.PlayIntroValue && !overlay.PlayGapsValue && overlay.ContinueAfterLoopValue;
            });
        }

        [Test]
        public void TestOpeningPracticeKeepsSelectedWorkingBeatmap()
        {
            WorkingBeatmap working = null!;

            AddStep("import beatmap", () => Beatmaps.Import(TestResources.GetQuickTestBeatmapForImport()).WaitSafely());
            LoadSongSelect();

            AddUntilStep("wait for selection", () => !Beatmap.IsDefault);
            AddStep("store working beatmap", () => working = Beatmap.Value);

            AddStep("open practice setup", () => ((SoloSongSelect)SongSelect).Practice(Beatmap.Value.BeatmapInfo));
            AddUntilStep("practice setup visible", () => SongSelect.ChildrenOfType<PracticeSetupOverlay>().SingleOrDefault()?.State.Value == Visibility.Visible);

            AddAssert("working beatmap not refetched", () => Beatmap.Value, () => Is.SameAs(working));
        }

        [Test]
        public void TestOpeningPracticeDoesNotReloadLeaderboardOrStarRating()
        {
            LeaderboardCriteria? criteria = null;
            LeaderboardScores? scores = null;
            int starChanges = 0;
            int criteriaFetches = 0;

            AddStep("import beatmap", () => Beatmaps.Import(TestResources.GetQuickTestBeatmapForImport()).WaitSafely());
            LoadSongSelect();

            AddUntilStep("wait for selection", () => !Beatmap.IsDefault);
            AddUntilStep("wait for leaderboard", () => LeaderboardManager.CurrentCriteria != null && LeaderboardManager.Scores.Value != null);
            AddUntilStep("wait for star rating", () => SongSelect.ChildrenOfType<StarRatingDisplay>().Any(d => d.Current.Value.Stars > 0));
            AddWaitStep("settle", 20);

            AddStep("store state", () =>
            {
                criteria = LeaderboardManager.CurrentCriteria;
                scores = LeaderboardManager.Scores.Value;
                starChanges = 0;
                foreach (var d in SongSelect.ChildrenOfType<StarRatingDisplay>().Where(d => d.FindClosestParent<PracticeSetupOverlay>() == null))
                    d.Current.BindValueChanged(_ => starChanges++);
                criteriaFetches = 0;
                LeaderboardManager.Scores.BindValueChanged(_ => criteriaFetches++);
            });

            AddStep("open practice setup", () => ((SoloSongSelect)SongSelect).Practice(Beatmap.Value.BeatmapInfo));
            AddUntilStep("practice setup visible", () => SongSelect.ChildrenOfType<PracticeSetupOverlay>().SingleOrDefault()?.State.Value == Visibility.Visible);
            AddWaitStep("let popup calculate", 40);

            AddAssert("leaderboard criteria untouched", () => LeaderboardManager.CurrentCriteria, () => Is.SameAs(criteria));
            AddAssert("leaderboard scores untouched", () => LeaderboardManager.Scores.Value, () => Is.SameAs(scores));
            AddAssert("no score changes", () => criteriaFetches, () => Is.Zero);
            AddAssert("song select star rating untouched", () => starChanges, () => Is.Zero);
        }

        [Test]
        public void TestPracticeLeaderboardOrderDashRankAndShowToggle()
        {
            Guid normalScoreId = Guid.Empty;
            Guid practiceScoreId = Guid.Empty;

            AddStep("reset show practice scores setting", () =>
                PatchsuSettings.Current.GetBindable(PracticeScoreHelper.SETTINGS_SECTION, PracticeScoreHelper.SHOW_PRACTICE_SCORES_KEY, true).Value = true);

            AddStep("import beatmap", () =>
            {
                Beatmaps.Import(TestResources.GetQuickTestBeatmapForImport()).WaitSafely();
                Config.SetValue(OsuSetting.BeatmapDetailTab, BeatmapDetailTab.Local);
            });

            LoadSongSelect();

            AddUntilStep("wait for selection", () => !Beatmap.IsDefault);

            AddStep("seed normal and practice scores on selected beatmap", () =>
            {
                var selectedId = Beatmap.Value.BeatmapInfo.ID;

                Realm.Write(r =>
                {
                    var beatmap = r.Find<BeatmapInfo>(selectedId)!;
                    var normal = new ScoreInfo(beatmap, beatmap.Ruleset, new RealmUser { Username = @"NormalPlayer" })
                    {
                        TotalScore = 250_000,
                        TotalScoreWithoutMods = 250_000,
                        Accuracy = 0.95,
                        Rank = ScoreRank.S,
                        BeatmapHash = beatmap.Hash,
                    };
                    r.Add(normal);
                    normalScoreId = normal.ID;

                    var practiceMod = new OsuModPractice
                    {
                        StartTime = { Value = 1000 },
                        EndTime = { Value = 5000 },
                        LoopCount = { Value = 2 },
                        TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                    };
                    var practice = new ScoreInfo(beatmap, beatmap.Ruleset, new RealmUser { Username = @"PracticePlayer" })
                    {
                        TotalScore = 999_999,
                        TotalScoreWithoutMods = 999_999,
                        Accuracy = 1.0,
                        Rank = ScoreRank.X,
                        Mods = new Mod[] { practiceMod },
                        BeatmapHash = PracticeScoreHelper.GetVariantBeatmapHash(beatmap.Hash, practiceMod),
                    };
                    r.Add(practice);
                    practiceScoreId = practice.ID;
                });
            });

            AddUntilStep("wait for local leaderboard with both scores", () =>
                SongSelect.ChildrenOfType<BeatmapLeaderboardScore>().Count() == 2);

            AddAssert("normal score first with #1, practice score last with en-dash", () =>
            {
                var rows = SongSelect.ChildrenOfType<BeatmapLeaderboardScore>().OrderBy(r => r.Y).ToArray();
                if (rows.Length != 2)
                    return false;

                bool orderOk = rows[0].Score.ID == normalScoreId && rows[1].Score.ID == practiceScoreId;
                bool normalRankOk = rows[0].Rank == 1 && rows[0].ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == @"#1");
                bool practiceRankOk = rows[1].Rank == null && rows[1].ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == @"–");
                return orderOk && normalRankOk && practiceRankOk;
            });

            AddStep("right-click Selected mods button and toggle off", () =>
            {
                var selectedModsButton = SongSelect.ChildrenOfType<BeatmapDetailsArea.Header>().Single()
                                                   .ChildrenOfType<ShearedToggleButton>().Single();
                Assert.That(selectedModsButton, Is.AssignableTo<IHasContextMenu>());

                var items = ((IHasContextMenu)selectedModsButton).ContextMenuItems;
                Assert.That(items, Is.Not.Null);
                var toggleItem = items!.OfType<ToggleMenuItem>().Single(i => i.Text.Value.ToString() == @"Show practice scores");
                Assert.That(toggleItem.State.Value, Is.True);

                InputManager.MoveMouseTo(selectedModsButton);
                InputManager.Click(MouseButton.Right);
            });

            AddUntilStep("wait for context menu item", () =>
                SongSelect.ChildrenOfType<OsuContextMenu>().Any(m => m.State == osu.Framework.Graphics.UserInterface.MenuState.Open));

            AddStep("click Show practice scores to turn off", () =>
            {
                var menuItem = SongSelect.ChildrenOfType<OsuContextMenu>().First(m => m.State == osu.Framework.Graphics.UserInterface.MenuState.Open)
                                         .ChildrenOfType<OsuSpriteText>().First(t => t.Text.ToString() == @"Show practice scores");
                InputManager.MoveMouseTo(menuItem);
                InputManager.Click(MouseButton.Left);
            });

            AddUntilStep("practice score hidden immediately", () =>
            {
                var rows = SongSelect.ChildrenOfType<BeatmapLeaderboardScore>().Where(r => r.LifetimeEnd == double.MaxValue).ToArray();
                return rows.Length == 1 && rows[0].Score.ID == normalScoreId;
            });

            AddStep("toggle setting back on", () =>
                PatchsuSettings.Current.GetBindable(PracticeScoreHelper.SETTINGS_SECTION, PracticeScoreHelper.SHOW_PRACTICE_SCORES_KEY, true).Value = true);

            AddUntilStep("practice score visible again", () =>
                SongSelect.ChildrenOfType<BeatmapLeaderboardScore>().Where(r => r.LifetimeEnd == double.MaxValue).Count() == 2);
        }
    }
}
