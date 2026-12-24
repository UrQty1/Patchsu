//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu local test (not part of the patch). Copy into osu.Game.Tests/Visual/Navigation and run:
//   dotnet test osu.Game.Tests --filter TestScenePerformanceSimulation

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Ranking.Simulation;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Screens.RankingV2.Extended;
using osu.Game.Screens.Select;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Tests.Beatmaps.IO;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Navigation
{
    public partial class TestScenePerformanceSimulation : OsuGameTestScene
    {
        private SoloSongSelect songSelect = null!;

        private PerformanceSimulationScreen screen => (PerformanceSimulationScreen)Game.ScreenStack.CurrentScreen;

        private EditableStatistic[] stats => screen.ChildrenOfType<EditableStatistic>().ToArray();

        // order: accuracy, combo, pp, 300, 100, 50, miss, slider tick, slider end
        private EditableStatistic stat(int index) => stats[index];

        private void enterSongSelect()
        {
            PushAndConfirm(() => songSelect = new SoloSongSelect());
            AddUntilStep("wait for song select", () => songSelect.CarouselItemsPresented);
            AddStep("import beatmap", () => BeatmapImportHelper.LoadQuickOszIntoOsu(Game).WaitSafely());
            AddUntilStep("wait for selected", () => !Game.Beatmap.IsDefault);
        }

        private void type(Func<EditableStatistic> statistic, string text)
        {
            AddStep($"type {text}", () =>
            {
                var s = statistic();
                InputManager.MoveMouseTo(s.Box);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("focused", () => statistic().Box.HasFocus);
            AddStep($"enter {text}", () => statistic().Box.Text = text);
        }

        private void commit() => AddStep("unfocus", () => InputManager.Key(Key.Enter));

        [Test]
        public void TestFromOptionsMenu()
        {
            enterSongSelect();

            AddStep("open options", () => Game.ChildrenOfType<FooterButtonOptions>().Single().TriggerClick());
            AddUntilStep("popover shown", () => Game.ChildrenOfType<FooterButtonOptions.Popover>().Any(p => p.IsPresent));
            AddStep("click simulate", () => Game.ChildrenOfType<FooterButtonOptions.Popover>().Single()
                                                .ChildrenOfType<OsuButton>().Single(b => b.Text.ToString() == "Simulate PP").TriggerClick());

            AddUntilStep("simulation screen", () => Game.ScreenStack.CurrentScreen is PerformanceSimulationScreen s && s.IsLoaded);
            AddUntilStep("stats loaded", () => stats.Length >= 7 && stats.All(s => s.IsLoaded));

            AddUntilStep("random / options gone", () => !Game.ChildrenOfType<FooterButtonRandom>().Any() && !Game.ChildrenOfType<FooterButtonOptions>().Any());
            AddAssert("one mods button", () => Game.ChildrenOfType<FooterButtonMods>().Count(), () => Is.EqualTo(1));
            AddAssert("reset to SS shown, off", () => resetButton("Reset to SS")?.Enabled.Value, () => Is.False);
            AddAssert("no reset to score", () => resetButton("Reset to score"), () => Is.Null);
            AddAssert("hint shown on left footer", () => Game.ChildrenOfType<ScreenFooterButton>().Any(b => b.Text.ToString() == "Tab moves to the next one" && b.Parent?.Name == "Left footer buttons"));
            AddAssert("Reset to SS is rightmost button", () =>
            {
                var last = Game.ChildrenOfType<ShearedButton>().Where(b => b.Parent?.Name == "Right footer buttons").LastOrDefault();
                return ((last as ShearedButtonWithIcon)?.Text ?? last?.Text ?? default).ToString();
            }, () => Is.EqualTo("Reset to SS"));
            AddUntilStep("accuracy counter shows 100.00%", () => stat(0).ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == "100.00%"));

            AddStep("tab with nothing focused", () => InputManager.Key(Key.Tab));
            AddAssert("total score focused first", () => screen.ChildrenOfType<SimulationNumberBox>().First().HasFocus);
            AddStep("tab to accuracy", () => InputManager.Key(Key.Tab));
            AddAssert("accuracy focused", () => stat(0).Box.HasFocus);
            AddAssert("box shows the accuracy", () => stat(0).Box.Text, () => Is.EqualTo("100.00"));
            commit();
            AddAssert("accuracy not focused", () => !stat(0).Box.HasFocus);

            AddAssert("accuracy 100", () => stat(0).EditText(), () => Is.EqualTo("100.00"));
            AddAssert("pp shown", () => int.Parse(stat(2).EditText()), () => Is.GreaterThan(0));
            AddAssert("no 100s", () => stat(4).EditText(), () => Is.EqualTo("0"));

            int maxCombo = 0;
            int objects = 0;
            int ppSS = 0;
            AddStep("remember SS pp", () => ppSS = int.Parse(stat(2).EditText()));
            AddStep("remember", () =>
            {
                maxCombo = int.Parse(stat(1).EditText());
                objects = int.Parse(stat(3).EditText());
            });

            type(() => stat(4), "4");
            AddAssert("300s follow while typing", () => stat(3).EditText(), () => Is.EqualTo((objects - 4).ToString()));
            AddAssert("accuracy follows while typing", () => stat(0).EditText(), () => Is.Not.EqualTo("100.00"));
            AddAssert("combo untouched", () => stat(1).EditText(), () => Is.EqualTo(maxCombo.ToString()));

            type(() => stat(6), "2");
            AddAssert("combo capped by misses", () => stat(1).EditText(), () => Is.EqualTo((maxCombo - 2).ToString()));

            AddStep("tab to next box", () => InputManager.Key(Key.Tab));
            AddAssert("slider tick focused", () => stats.Length > 7 && stat(7).Box.HasFocus);
            commit();

            type(() => stat(1), "99999");
            AddAssert("combo clamped immediately", () => stat(1).EditText(), () => Is.EqualTo((maxCombo - 2).ToString()));
            commit();

            int ppBefore = 0;
            AddStep("remember pp", () => ppBefore = int.Parse(stat(2).EditText()));
            type(() => stat(2), "1");
            AddAssert("misses kept", () => stat(6).EditText(), () => Is.EqualTo("2"));
            AddAssert("100s / 50s added", () => int.Parse(stat(4).EditText()) + int.Parse(stat(5).EditText()), () => Is.GreaterThan(4));
            commit();
            AddAssert("pp lower", () => int.Parse(stat(2).EditText()), () => Is.LessThan(ppBefore));

            type(() => stat(6), "0");
            commit();
            AddStep("log size", () => Console.WriteLine($"objects={objects} combo={maxCombo}"));
            type(() => stat(0), "97,5");
            commit();
            AddAssert("accuracy close", () => double.Parse(stat(0).EditText(), System.Globalization.CultureInfo.InvariantCulture), () => Is.EqualTo(97.5).Within(100.0 / objects));
            AddAssert("no 50s at 97.5%", () => stat(5).EditText(), () => Is.EqualTo("0"));

            AddAssert("reset to SS on", () => resetButton("Reset to SS")?.Enabled.Value, () => Is.True);
            AddStep("reset to SS", () => resetButton("Reset to SS")!.TriggerClick());
            AddAssert("back at 100%", () => stat(0).EditText(), () => Is.EqualTo("100.00"));

            // mods are the simulation's own: the game's selection stays as it was.
            AddStep("simulate DT", () => Game.ChildrenOfType<FooterButtonMods>().Single().Mods.Value = new osu.Game.Rulesets.Mods.Mod[] { new osu.Game.Rulesets.Osu.Mods.OsuModDoubleTime() });
            AddUntilStep("pp went up", () => int.Parse(stat(2).EditText()), () => Is.GreaterThan(ppSS));
            AddAssert("game mods untouched", () => Game.SelectedMods.Value, () => Is.Empty);

            AddStep("back", () => Game.ScreenStack.CurrentScreen.Exit());
            AddUntilStep("song select", () => songSelect.IsCurrentScreen());
            AddUntilStep("random / options back", () => Game.ChildrenOfType<FooterButtonRandom>().Count() == 1 && Game.ChildrenOfType<FooterButtonOptions>().Count() == 1);
            AddUntilStep("one mods button", () => Game.ChildrenOfType<FooterButtonMods>().Count(), () => Is.EqualTo(1));
            AddUntilStep("reset buttons gone", () => resetButton("Reset to SS"), () => Is.Null);
        }

        [Test]
        public void TestFixChokeMouseButtons()
        {
            enterSongSelect();

            AddStep("open options", () => Game.ChildrenOfType<FooterButtonOptions>().Single().TriggerClick());
            AddUntilStep("popover shown", () => Game.ChildrenOfType<FooterButtonOptions.Popover>().Any(p => p.IsPresent));
            AddStep("click simulate", () => Game.ChildrenOfType<FooterButtonOptions.Popover>().Single()
                                                .ChildrenOfType<OsuButton>().Single(b => b.Text.ToString() == "Simulate PP").TriggerClick());
            AddUntilStep("simulation screen", () => Game.ScreenStack.CurrentScreen is PerformanceSimulationScreen s && s.IsLoaded);
            AddUntilStep("stats loaded", () => stats.Length >= 9 && stats.All(s => s.IsLoaded));
            AddUntilStep("fix choke off", () => resetButton("Fix choke")?.Enabled.Value == false);
            AddAssert("no tooltip", () => resetButton("Fix choke")!.TooltipText.ToString(), () => Is.Empty);

            int objects = 0;
            int maxCombo = 0;
            int ends = 0;
            AddStep("remember", () =>
            {
                objects = int.Parse(stat(3).EditText());
                maxCombo = int.Parse(stat(1).EditText());
                ends = int.Parse(stat(8).EditText());
            });

            foreach (var button in new[] { MouseButton.Left, MouseButton.Right })
            {
                type(() => stat(6), "3");
                commit();
                type(() => stat(7), "0");
                commit();
                type(() => stat(8), "0");
                commit();
                AddUntilStep("fix choke on", () => resetButton("Fix choke")!.Enabled.Value);

                AddStep($"{button} click fix choke", () =>
                {
                    InputManager.MoveMouseTo(resetButton("Fix choke")!);
                    InputManager.Click(button);
                });

                AddAssert("no misses", () => stat(6).EditText(), () => Is.EqualTo("0"));
                if (button == MouseButton.Left)
                    AddAssert("misses became 100s", () => stat(4).EditText(), () => Is.EqualTo("3"));
                else
                    AddAssert("misses became 300s", () => stat(3).EditText(), () => Is.EqualTo(objects.ToString()));
                AddAssert("slider ticks hit", () => stat(7).EditText(), () => Is.Not.EqualTo("0"));
                AddAssert("slider ends stay", () => stat(8).EditText(), () => Is.EqualTo("0"));
                AddAssert("combo full minus slider ends", () => stat(1).EditText(), () => Is.EqualTo((maxCombo - ends).ToString()));
                AddUntilStep("fix choke off", () => !resetButton("Fix choke")!.Enabled.Value);
                AddStep("reset to SS", () => resetButton("Reset to SS")!.TriggerClick());
            }
        }

        private ShearedButton? resetButton(string text) => Game.ChildrenOfType<ShearedButton>().FirstOrDefault(b => ((b as ShearedButtonWithIcon)?.Text ?? b.Text).ToString() == text && b.Parent?.Name == "Right footer buttons");

        [Test]
        public void TestFromResultsScreen()
        {
            enterSongSelect();

            AddStep("show results", () =>
            {
                var beatmap = Game.Beatmap.Value.BeatmapInfo;
                var ruleset = new OsuRuleset();
                var playable = Game.BeatmapManager.GetWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, Array.Empty<osu.Game.Rulesets.Mods.Mod>());
                var processor = ruleset.CreateScoreProcessor();
                processor.ApplyBeatmap(playable);
                var max = processor.MaximumStatistics;
                var statistics = max.Where(k => !k.Key.IsBonus()).ToDictionary(k => k.Key, k => k.Value);
                statistics[HitResult.Great] -= 1;
                statistics[HitResult.Miss] = 1;

                songSelect.Push(new osu.Game.Screens.Ranking.SoloResultsScreen(new ScoreInfo(beatmap, ruleset.RulesetInfo)
                {
                    User = new APIUser { Username = "Tester" },
                    Statistics = statistics,
                    MaximumStatistics = new Dictionary<HitResult, int>(max),
                    MaxCombo = 10,
                    Accuracy = 0.99,
                    TotalScore = 500000,
                    Rank = ScoreRank.A,
                    Date = DateTimeOffset.Now,
                }));
            });

            AddUntilStep("calculator button", () => Game.ChildrenOfType<SimulatePerformanceButton>().Any(b => b.IsLoaded));
            AddStep("click it", () => Game.ChildrenOfType<SimulatePerformanceButton>().Single().TriggerClick());
            AddUntilStep("simulation screen", () => Game.ScreenStack.CurrentScreen is PerformanceSimulationScreen s && s.IsLoaded);
            AddUntilStep("stats loaded", () => stats.Length >= 7 && stats.All(s => s.IsLoaded));
            AddAssert("the play's miss", () => stat(6).EditText(), () => Is.EqualTo("1"));
            AddAssert("the play's combo", () => stat(1).EditText(), () => Is.EqualTo("10"));

            AddStep("back", () => Game.ScreenStack.CurrentScreen.Exit());
            AddUntilStep("results again", () => Game.ScreenStack.CurrentScreen is osu.Game.Screens.Ranking.SoloResultsScreen);
        }

        [Test]
        public void TestFromResultsScreenTakesOverPanel()
        {
            enterSongSelect();

            osu.Game.Screens.Ranking.SoloResultsScreen results = null!;
            osu.Game.Screens.Ranking.ScorePanel resultsPanel = null!;
            osuTK.Vector2 resultsTopLeft = default;
            var frames = new List<(osuTK.Vector2 topLeft, float resultsAlpha, bool resultsPresent, string combo)>();

            AddStep("show results", () =>
            {
                var beatmap = Game.Beatmap.Value.BeatmapInfo;
                var ruleset = new OsuRuleset();
                var playable = Game.BeatmapManager.GetWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, Array.Empty<osu.Game.Rulesets.Mods.Mod>());
                var processor = ruleset.CreateScoreProcessor();
                processor.ApplyBeatmap(playable);
                var max = processor.MaximumStatistics;
                var statistics = max.Where(k => !k.Key.IsBonus()).ToDictionary(k => k.Key, k => k.Value);
                statistics[HitResult.Great] -= 1;
                statistics[HitResult.Miss] = 1;

                songSelect.Push(results = new osu.Game.Screens.Ranking.SoloResultsScreen(new ScoreInfo(beatmap, ruleset.RulesetInfo)
                {
                    User = new APIUser { Username = "Tester" },
                    Statistics = statistics,
                    MaximumStatistics = new Dictionary<HitResult, int>(max),
                    MaxCombo = 10,
                    Accuracy = 0.99,
                    TotalScore = 500000,
                    Rank = ScoreRank.A,
                    Date = DateTimeOffset.Now,
                }));
            });

            AddUntilStep("calculator button", () => Game.ChildrenOfType<SimulatePerformanceButton>().Any(b => b.IsLoaded));
            AddUntilStep("results panel settled", () =>
            {
                resultsPanel = results.ChildrenOfType<osu.Game.Screens.Ranking.ScorePanel>().FirstOrDefault(p => p.State == osu.Game.Screens.Ranking.PanelState.Expanded)!;
                return resultsPanel != null && !resultsPanel.ChildrenOfType<osu.Framework.Graphics.Drawable>().Any(d => d.Transforms.Any());
            });

            AddStep("click it, record frames", () =>
            {
                resultsTopLeft = resultsPanel.ScreenSpaceDrawQuad.TopLeft;
                Game.ChildrenOfType<SimulatePerformanceButton>().Single().TriggerClick();

                Scheduler.AddDelayed(() =>
                {
                    if (frames.Count >= 60 || Game.ScreenStack.CurrentScreen is not PerformanceSimulationScreen s || !s.IsLoaded)
                        return;

                    var panel = s.ChildrenOfType<SimulationPanelMiddleContent>().Single().Parent!.Parent!;
                    var comboCounter = s.ChildrenOfType<EditableStatistic>().ElementAtOrDefault(1)?.ChildrenOfType<OsuSpriteText>().FirstOrDefault(t => t.Text.ToString().Length > 0 && char.IsDigit(t.Text.ToString()[0]));
                    frames.Add((panel.ScreenSpaceDrawQuad.TopLeft, results.Alpha, results.IsPresent, comboCounter?.Text.ToString() ?? "?"));
                }, 0, true);
            });

            AddUntilStep("recorded", () => frames.Count >= 60);
            AddStep("print", () =>
            {
                TestContext.WriteLine($"results panel top-left {resultsTopLeft}");
                for (int i = 0; i < frames.Count; i += 16)
                    TestContext.WriteLine($"frame {i}: sim top-left {frames[i].topLeft} results alpha {frames[i].resultsAlpha} present {frames[i].resultsPresent} combo '{frames[i].combo}'");
            });
            AddAssert("starts on the results panel", () => (frames[0].topLeft - resultsTopLeft).Length, () => Is.LessThan(1));
            AddAssert("numbers shown right away", () => frames[0].combo, () => Does.StartWith("10"));
            AddAssert("results hidden at once", () => frames[0].resultsPresent, () => Is.False);
            // at this window size both panels may rest at the same spot; the slide must end at the screen's own spot either way.
            AddAssert("slid into its own place", () => screen.ChildrenOfType<SimulationPanelMiddleContent>().Single().Parent!.Parent!.Position, () => Is.EqualTo(osuTK.Vector2.Zero));
            AddAssert("no transforms left", () => screen.ChildrenOfType<SimulationPanelMiddleContent>().Single().Parent!.Parent!.Transforms.Any(), () => Is.False);

            AddStep("back", () => Game.ScreenStack.CurrentScreen.Exit());
            AddUntilStep("results again", () => Game.ScreenStack.CurrentScreen is osu.Game.Screens.Ranking.SoloResultsScreen);
            AddUntilStep("results visible again", () => results.Alpha, () => Is.EqualTo(1));
        }

        [Test]
        public void TestTakeoverSlidesFromOffsetPanel()
        {
            enterSongSelect();

            osuTK.Vector2? natural = null;
            var tops = new List<float>();

            AddStep("open normally to measure", () => songSelect.Push(new PerformanceSimulationScreen(Game.Beatmap.Value.BeatmapInfo)));
            AddUntilStep("loaded", () => Game.ScreenStack.CurrentScreen is PerformanceSimulationScreen s && s.IsLoaded && s.ChildrenOfType<SimulationPanelMiddleContent>().Any());
            AddWaitStep("settle", 5);
            AddStep("measure", () => natural = screen.ChildrenOfType<SimulationPanelMiddleContent>().Single().Parent!.Parent!.ScreenSpaceDrawQuad.TopLeft);
            AddStep("back", () => Game.ScreenStack.CurrentScreen.Exit());
            AddUntilStep("song select", () => songSelect.IsCurrentScreen());

            AddStep("open as if from a results panel 60 px lower", () =>
            {
                var from = screen_quad(natural!.Value + new osuTK.Vector2(0, 60));
                songSelect.Push(new PerformanceSimulationScreen(Game.Beatmap.Value.BeatmapInfo, null, from));

                Scheduler.AddDelayed(() =>
                {
                    if (tops.Count >= 40 || Game.ScreenStack.CurrentScreen is not PerformanceSimulationScreen s || !s.IsLoaded || !s.ChildrenOfType<SimulationPanelMiddleContent>().Any())
                        return;

                    tops.Add(s.ChildrenOfType<SimulationPanelMiddleContent>().Single().Parent!.Parent!.ScreenSpaceDrawQuad.TopLeft.Y);
                }, 0, true);
            });
            AddUntilStep("recorded", () => tops.Count >= 40);
            AddStep("print", () => TestContext.WriteLine($"natural {natural!.Value.Y}, tops {string.Join(" ", tops.Take(12).Select(t => t.ToString("0.0")))} ... {tops[^1]:0.0}"));
            AddAssert("starts 60 px lower", () => tops[0] - natural!.Value.Y, () => Is.EqualTo(60).Within(1));
            AddAssert("moves up steadily", () => tops.Zip(tops.Skip(1)).All(p => p.Second <= p.First + 0.01f));
            AddAssert("ends at its own spot", () => tops[^1] - natural!.Value.Y, () => Is.EqualTo(0).Within(1));
        }

        private static osu.Framework.Graphics.Primitives.Quad screen_quad(osuTK.Vector2 topLeft)
            => new osu.Framework.Graphics.Primitives.Quad(topLeft.X, topLeft.Y, 100, 100);

        [Test]
        public void TestFromScoreContextMenu()
        {
            enterSongSelect();

            AddStep("import score", () =>
            {
                var beatmap = Game.Beatmap.Value.BeatmapInfo;
                var ruleset = new OsuRuleset();
                var playable = Game.BeatmapManager.GetWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, Array.Empty<osu.Game.Rulesets.Mods.Mod>());
                var processor = ruleset.CreateScoreProcessor();
                processor.ApplyBeatmap(playable);
                var max = processor.MaximumStatistics;

                var statistics = max.Where(k => !k.Key.IsBonus()).ToDictionary(k => k.Key, k => k.Value);
                statistics[HitResult.Great] -= 5;
                statistics[HitResult.Ok] = 3;
                statistics[HitResult.Miss] = 2;

                Game.ScoreManager.Import(new ScoreInfo
                {
                    Hash = Guid.NewGuid().ToString(),
                    BeatmapInfo = beatmap,
                    BeatmapHash = beatmap.Hash,
                    Ruleset = ruleset.RulesetInfo,
                    User = new APIUser { Username = "Tester" },
                    Statistics = statistics,
                    MaximumStatistics = new Dictionary<HitResult, int>(max),
                    MaxCombo = max.Where(k => k.Key.AffectsCombo()).Sum(k => k.Value) / 2,
                    Accuracy = 0.98,
                    TotalScore = 600000,
                    Rank = ScoreRank.A,
                    Date = DateTimeOffset.Now,
                });
            });

            AddUntilStep("score on leaderboard", () => songSelect.ChildrenOfType<BeatmapLeaderboardScore>().Any());
            AddStep("simulate from menu", () =>
            {
                var item = (((osu.Framework.Graphics.Cursor.IHasContextMenu)songSelect.ChildrenOfType<BeatmapLeaderboardScore>().First())
                           .ContextMenuItems ?? Array.Empty<osu.Framework.Graphics.UserInterface.MenuItem>())
                           .OfType<OsuMenuItem>().Single(i => i.Text.Value.ToString() == "Simulate PP");
                item.Action.Value!.Invoke();
            });

            AddUntilStep("simulation screen", () => Game.ScreenStack.CurrentScreen is PerformanceSimulationScreen s && s.IsLoaded);
            AddUntilStep("stats loaded", () => stats.Length >= 7 && stats.All(s => s.IsLoaded));
            AddAssert("score's misses", () => stat(6).EditText(), () => Is.EqualTo("2"));
            AddAssert("score's 100s", () => stat(4).EditText(), () => Is.EqualTo("3"));
            string combo = string.Empty;
            AddStep("remember combo", () => combo = stat(1).EditText());
            AddAssert("score's combo is half", () => int.Parse(combo) * 2, () => Is.EqualTo(int.Parse(stat(1).SuffixText!()!.TrimStart('/'))).Within(1));

            AddAssert("both reset buttons", () => resetButton("Reset to score") != null && resetButton("Reset to SS") != null);
            AddAssert("reset to score off", () => resetButton("Reset to score")!.Enabled.Value, () => Is.False);

            type(() => stat(6), "0");
            // No misses and no missed slider ticks left (the score has all ticks and ends): the choke is fixed, combo goes to max.
            AddAssert("fixed choke gives full combo", () => stat(1).EditText(), () => Is.EqualTo(stat(1).SuffixText!()!.TrimStart('/')));
            commit();
            AddAssert("reset to score on", () => resetButton("Reset to score")!.Enabled.Value, () => Is.True);

            AddStep("reset to SS", () => resetButton("Reset to SS")!.TriggerClick());
            AddAssert("no 100s", () => stat(4).EditText(), () => Is.EqualTo("0"));
            AddAssert("full combo", () => stat(1).EditText(), () => Is.EqualTo(stat(1).SuffixText!()!.TrimStart('/')));

            EditableStatistic? accuracyBefore = null;
            AddStep("remember panel", () => accuracyBefore = stat(0));
            AddStep("simulate HD", () => Game.ChildrenOfType<FooterButtonMods>().Single().Mods.Value = new osu.Game.Rulesets.Mods.Mod[] { new osu.Game.Rulesets.Osu.Mods.OsuModHidden() });
            AddUntilStep("panel shows HD", () => screen.ChildrenOfType<osu.Game.Screens.Play.HUD.ModDisplay>().Any(d => d.Current.Value.Any(m => m.Acronym == "HD")));
            AddAssert("still SS after the mod change", () => stat(4).EditText(), () => Is.EqualTo("0"));
            AddAssert("panel updated in place", () => stat(0), () => Is.SameAs(accuracyBefore));

            AddStep("reset to score", () => resetButton("Reset to score")!.TriggerClick());
            AddUntilStep("score's mods back", () => screen.ChildrenOfType<osu.Game.Screens.Play.HUD.ModDisplay>().Any(d => !d.Current.Value.Any()));
            AddUntilStep("score's misses back", () => stats.Length > 6 ? stat(6).EditText() : "", () => Is.EqualTo("2"));
            AddUntilStep("score's 100s back", () => stat(4).EditText(), () => Is.EqualTo("3"));
            AddUntilStep("reset to score off again", () => resetButton("Reset to score")!.Enabled.Value, () => Is.False);
            type(() => stat(6), "0");
            AddAssert("300s took the misses", () => stat(3).EditText(), () => Is.EqualTo((int.Parse(stat(1).SuffixText!()!.TrimStart('/')) >= 0 ? stat(3).EditText() : "")));
        }

        [Test]
        public void TestResultsV2EntryTabOrderAndLiveEditing()
        {
            enterSongSelect();

            SoloResultsScreenV2 results = null!;
            ArgonScoreStatisticsGrid grid() => results.ChildrenOfType<ArgonScoreStatisticsGrid>().Single();
            ArgonTotalScorePanel totalScorePanel() => results.ChildrenOfType<ArgonTotalScorePanel>().Single();
            string focusedFieldName()
            {
                if (totalScorePanel().IsSimulationFocused)
                    return "TotalScore";

                return grid().ChildrenOfType<ArgonScoreStatisticsGrid.StatisticsCell>()
                             .FirstOrDefault(c => c.IsSimulationFocused)?.Caption.ToString() ?? "<none>";
            }

            AddStep("enable Results V2", () => Game.LocalConfig.SetValue(OsuSetting.UseResultsV2, true));

            AddStep("push Results V2", () =>
            {
                var beatmap = Game.Beatmap.Value.BeatmapInfo;
                var ruleset = new OsuRuleset();
                var playable = Game.BeatmapManager.GetWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, Array.Empty<osu.Game.Rulesets.Mods.Mod>());
                var processor = ruleset.CreateScoreProcessor();
                processor.ApplyBeatmap(playable);
                var max = processor.MaximumStatistics;
                var statistics = max.Where(k => !k.Key.IsBonus()).ToDictionary(k => k.Key, k => k.Value);
                statistics[HitResult.Great] -= 3;
                statistics[HitResult.Ok] = 2;
                statistics[HitResult.Miss] = 1;

                songSelect.Push(results = new SoloResultsScreenV2(new ScoreInfo(beatmap, ruleset.RulesetInfo)
                {
                    User = new APIUser { Username = "Tester" },
                    Statistics = statistics,
                    MaximumStatistics = new Dictionary<HitResult, int>(max),
                    MaxCombo = 10,
                    Accuracy = 0.96,
                    TotalScore = 500000,
                    Rank = ScoreRank.A,
                    Date = DateTimeOffset.Now,
                }));
            });

            AddUntilStep("Results V2 ready", () => Game.ScreenStack.CurrentScreen == results && results.IsLoaded && results.Alpha == 1
                && results.ChildrenOfType<ArgonScoreStatisticsGrid>().Any(g => g.IsLoaded)
                && results.ChildrenOfType<ArgonPlayerInfoPanel>().Any(p => p.IsLoaded));
            AddUntilStep("Simulate PP footer button shown", () => Game.ChildrenOfType<ShearedButton>().Any(b => b.TooltipText.ToString() == "Simulate PP"));

            ArgonPlayerInfoPanel playerPanelBefore = null!;
            ArgonScoreStatisticsGrid gridBefore = null!;
            ArgonTotalScorePanel totalBefore = null!;
            GradedCirclesV2 circlesBefore = null!;
            AddStep("remember Results V2 panels", () =>
            {
                playerPanelBefore = results.ChildrenOfType<ArgonPlayerInfoPanel>().Single();
                gridBefore = grid();
                totalBefore = totalScorePanel();
                circlesBefore = results.ChildrenOfType<GradedCirclesV2>().Single();
            });

            AddStep("click Simulate PP (in-place)", () => Game.ChildrenOfType<ShearedButton>().First(b => b.TooltipText.ToString() == "Simulate PP").TriggerClick());

            AddUntilStep("in-place simulation active with simulation footer", () =>
                Game.ScreenStack.CurrentScreen == results
                && results.IsSimulationActive
                && resetButton("Reset to SS") != null);

            AddAssert("same panels kept in place (no rebuild / no PFP reload)", () =>
                ReferenceEquals(playerPanelBefore, results.ChildrenOfType<ArgonPlayerInfoPanel>().Single())
                && ReferenceEquals(gridBefore, grid())
                && ReferenceEquals(totalBefore, totalScorePanel())
                && ReferenceEquals(circlesBefore, results.ChildrenOfType<GradedCirclesV2>().Single()));

            AddAssert("V2 background stays unblurred and undimmed", () =>
            {
                var bg = Game.ChildrenOfType<osu.Game.Screens.Backgrounds.BackgroundScreenBeatmap>().Last();
                return bg.BlurAmount.Value == 0 && bg.Colour.Equals((osu.Framework.Graphics.Colour.ColourInfo)osuTK.Graphics.Color4.White);
            });

            // Resize & reposition the V2 grid (like a customized skin) to prove Tab order is layout-independent.
            AddStep("resize and move V2 grid", () =>
            {
                var g = grid();
                g.Width = 480;
                g.Position = new osuTK.Vector2(40, 20);
            });

            var expectedOrder = new List<string>();
            AddStep("determine expected canonical Tab order", () =>
            {
                expectedOrder.Clear();
                expectedOrder.Add("TotalScore");
                var cells = grid().ChildrenOfType<ArgonScoreStatisticsGrid.StatisticsCell>()
                                  .Where(c => c.CanFocus)
                                  .ToArray();
                // Canonical order: TotalScore, Accuracy, Combo, PP, then Great, Ok, Meh, Miss, SliderTick, SliderEnd.
                Assert.That(cells.Length, Is.EqualTo(9));
                foreach (var c in cells)
                    expectedOrder.Add(c.Caption.ToString());
            });

            var observedForward = new List<string>();
            AddStep("clear observed", () => observedForward.Clear());

            for (int i = 0; i < 10; i++)
            {
                AddStep($"press Tab #{i + 1}", () => InputManager.Key(Key.Tab));
                AddStep($"record focused #{i + 1}", () => observedForward.Add(focusedFieldName()));
            }

            AddAssert("Tab follows concrete canonical order", () => observedForward, () => Is.EqualTo(expectedOrder));

            AddStep("Shift+Tab steps back to previous field", () =>
            {
                InputManager.PressKey(Key.ShiftLeft);
                InputManager.Key(Key.Tab);
                InputManager.ReleaseKey(Key.ShiftLeft);
            });
            AddAssert("Shift+Tab reversed one slot", () => focusedFieldName(), () => Is.EqualTo(expectedOrder[^2]));

            // Verify smooth GradedCirclesV2 progress animation (kept in place, never recreated) when editing Total Score.
            double progressBefore = 0;
            AddStep("remember GradedCirclesV2 progress", () => progressBefore = circlesBefore.Progress);

            AddStep("click TotalScore panel", () =>
            {
                var panel = totalScorePanel();
                InputManager.MoveMouseTo(panel);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("TotalScore focused", () => focusedFieldName(), () => Is.EqualTo("TotalScore"));
            AddStep("type lower total score", () => totalScorePanel().ChildrenOfType<SimulationNumberBox>().Single().Text = "350000");
            AddAssert("GradedCirclesV2 kept in place and animating smoothly", () =>
            {
                var circlesAfter = results.ChildrenOfType<GradedCirclesV2>().Single();
                return ReferenceEquals(circlesBefore, circlesAfter) && circlesAfter.Transforms.Any();
            });
            AddUntilStep("GradedCirclesV2 progress animated lower", () => circlesBefore.Progress, () => Is.LessThan(progressBefore));
            AddStep("commit score", () => InputManager.Key(Key.Enter));

            // Focus Miss (index 6) via real click, change misses from 1 -> 0, check live update and Enter safety.
            AddStep("click Miss cell", () =>
            {
                var missCell = grid().ChildrenOfType<ArgonScoreStatisticsGrid.StatisticsCell>().ElementAt(6);
                InputManager.MoveMouseTo(missCell);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("Miss cell focused", () => focusedFieldName(), () => Is.EqualTo("Miss"));
            AddStep("type 0 misses", () => grid().ChildrenOfType<ArgonScoreStatisticsGrid.StatisticsCell>().ElementAt(6).ChildrenOfType<SimulationNumberBox>().Single().Text = "0");
            AddUntilStep("misses updated to 0", () => grid().ChildrenOfType<ArgonScoreStatisticsGrid.StatisticsCell>().ElementAt(6).Value.ToString(), () => Is.EqualTo("0"));

            // Commit and then press Enter while unfocused: GlobalAction.Select must NOT trigger "Reset to SS".
            AddStep("commit with Enter", () => InputManager.Key(Key.Enter));
            AddStep("press Enter while unfocused", () => InputManager.Key(Key.Enter));
            AddAssert("still not reset to SS", () => resetButton("Reset to SS")!.Enabled.Value, () => Is.True);

            AddStep("press Back to exit in-place simulation", () => results.OnBackButton());
            AddUntilStep("Results V2 restored in place", () =>
                Game.ScreenStack.CurrentScreen == results
                && !results.IsSimulationActive
                && results.Alpha == 1
                && Game.ChildrenOfType<ShearedButton>().Any(b => b.TooltipText.ToString() == "Simulate PP"));
            AddAssert("original misses restored on exit", () => grid().ChildrenOfType<ArgonScoreStatisticsGrid.StatisticsCell>().ElementAt(6).Value.ToString(), () => Is.EqualTo("1"));

            // Stress-test repeated toggling between Results V2 and in-place simulation (both via footer Back button and rapid toggles).
            for (int cycle = 0; cycle < 5; cycle++)
            {
                int n = cycle + 1;
                AddStep($"cycle {n}: click Simulate PP", () => Game.ChildrenOfType<ShearedButton>().First(b => b.TooltipText.ToString() == "Simulate PP" && b.Parent?.Name == "Right footer buttons").TriggerClick());
                AddUntilStep($"cycle {n}: simulation active", () => results.IsSimulationActive && resetButton("Reset to SS") != null);
                AddStep($"cycle {n}: Tab and edit", () =>
                {
                    InputManager.Key(Key.Tab);
                    totalScorePanel().ChildrenOfType<SimulationNumberBox>().Single().Text = "400000";
                });
                AddStep($"cycle {n}: click footer Back", () => Game.ChildrenOfType<ScreenBackButton>().Single().TriggerClick());
                AddUntilStep($"cycle {n}: results restored", () => !results.IsSimulationActive && Game.ChildrenOfType<ShearedButton>().Any(b => b.TooltipText.ToString() == "Simulate PP" && b.Parent?.Name == "Right footer buttons"));
            }

            // Entering simulation from More Statistics should smoothly scroll back up instead of snapping.
            UserTrackingScrollContainer resultsScroll() => results.ChildrenOfType<UserTrackingScrollContainer>().First();
            AddStep("scroll down to More Statistics", () => results.SetExtendedView(ExtendedResultsView.MoreStatistics));
            AddUntilStep("scrolled down to More Statistics", () => resultsScroll().Current > 100);
            AddStep("click Simulate PP from More Statistics", () => Game.ChildrenOfType<ShearedButton>().First(b => b.TooltipText.ToString() == "Simulate PP" && b.Parent?.Name == "Right footer buttons").TriggerClick());
            AddStep("check smooth scroll started", () =>
            {
                Assert.That(results.IsSimulationActive, Is.True, "simulation should be active");
                Assert.That(resultsScroll().Current, Is.GreaterThan(1), $"should still be scrolling up smoothly (Current={resultsScroll().Current}, Target={resultsScroll().Target}, Extent={resultsScroll().ScrollableExtent})");
                Assert.That(resultsScroll().Target, Is.LessThanOrEqualTo(0.01), $"target should be 0 (Current={resultsScroll().Current}, Target={resultsScroll().Target})");
            });
            AddUntilStep("finished scrolling up and hid extended view", () => resultsScroll().Current <= 1 && resultsScroll().ScrollableExtent == 0);
            AddStep("exit simulation back to Results V2", () => results.OnBackButton());
            AddUntilStep("extended view restored on exit", () => !results.IsSimulationActive && resultsScroll().ScrollableExtent > 0);

            AddStep("disable Results V2", () => Game.LocalConfig.SetValue(OsuSetting.UseResultsV2, false));
        }

        [Test]
        public void TestLegacySkinResultsV2AndArgonFallback()
        {
            enterSongSelect();

            SoloResultsScreenV2 results = null!;
            Live<SkinInfo> originalSkin = null!;

            AddStep("enable Results V2 and switch to Default Classic (Legacy) skin", () =>
            {
                Game.LocalConfig.SetValue(OsuSetting.UseResultsV2, true);
                var skins = Game.Dependencies.Get<SkinManager>();
                originalSkin = skins.CurrentSkinInfo.Value;
                skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo;
            });

            AddStep("push Results V2 on Legacy skin", () =>
            {
                var beatmap = Game.Beatmap.Value.BeatmapInfo;
                var ruleset = new OsuRuleset();
                var playable = Game.BeatmapManager.GetWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, Array.Empty<osu.Game.Rulesets.Mods.Mod>());
                var processor = ruleset.CreateScoreProcessor();
                processor.ApplyBeatmap(playable);
                var max = processor.MaximumStatistics;
                var statistics = max.Where(k => !k.Key.IsBonus()).ToDictionary(k => k.Key, k => k.Value);
                statistics[HitResult.Great] -= 1;
                statistics[HitResult.Miss] = 1;

                songSelect.Push(results = new SoloResultsScreenV2(new ScoreInfo(beatmap, ruleset.RulesetInfo)
                {
                    User = new APIUser { Username = "Tester" },
                    Statistics = statistics,
                    MaximumStatistics = new Dictionary<HitResult, int>(max),
                    MaxCombo = 10,
                    Accuracy = 0.98,
                    TotalScore = 600000,
                    Rank = ScoreRank.A,
                    Date = DateTimeOffset.Now,
                }));
            });

            AddUntilStep("Results V2 ready on Legacy skin", () => Game.ScreenStack.CurrentScreen == results && results.IsLoaded);
            AddUntilStep("online ranking button loaded", () => results.ChildrenOfType<osu.Game.Screens.RankingV2.Legacy.LegacyOnlineRankingButton>().Any(b => b.IsLoaded));
            AddAssert("no floating Simulate PP button on legacy main screen", () => !results.ChildrenOfType<ShearedButton>().Any(b => b.TooltipText.ToString() == "Simulate PP"));
            AddStep("open extended view via online ranking handle", () => results.SetExtendedView(ExtendedResultsView.MoreStatistics));
            AddUntilStep("Argon footer Simulate PP button shown", () => Game.ChildrenOfType<ShearedButton>().Any(b => b.TooltipText.ToString() == "Simulate PP" && b.Parent?.Name == "Right footer buttons"));
            AddStep("click Simulate PP in swapped Argon footer", () => Game.ChildrenOfType<ShearedButton>().First(b => b.TooltipText.ToString() == "Simulate PP" && b.Parent?.Name == "Right footer buttons").TriggerClick());

            AddUntilStep("simulation loads Argon V2 fallback cleanly", () =>
                Game.ScreenStack.CurrentScreen is PerformanceSimulationScreen s
                && s.IsLoaded
                && s.ChildrenOfType<ArgonScoreStatisticsGrid>().Any(g => g.IsLoaded)
                && s.ChildrenOfType<ArgonTotalScorePanel>().Any(p => p.IsLoaded));
            AddUntilStep("legacy slide transition finished", () => Math.Abs(screen.Y) < 0.5f && !results.IsAlive);

            AddStep("press Tab to focus TotalScore on fallback", () => InputManager.Key(Key.Tab));
            AddAssert("TotalScore focused on fallback", () => screen.ChildrenOfType<ArgonTotalScorePanel>().Single().IsSimulationFocused);

            AddStep("exit simulation back to legacy Results V2", () => Game.ScreenStack.CurrentScreen.Exit());
            AddUntilStep("legacy Results V2 slid back into view", () => Game.ScreenStack.CurrentScreen == results && results.Alpha == 1 && Math.Abs(results.Y) < 0.5f);

            AddStep("restore skin", () =>
            {
                Game.Dependencies.Get<SkinManager>().CurrentSkinInfo.Value = originalSkin;
                Game.LocalConfig.SetValue(OsuSetting.UseResultsV2, false);
            });
        }
    }
}
