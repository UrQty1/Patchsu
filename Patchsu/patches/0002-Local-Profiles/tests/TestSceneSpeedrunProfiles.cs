//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0002 local test (not part of the patch): Speedrun profiles ("⋮" → New 'Speedrun' profile, goal window, greenish timer).
// Copy into osu.Game.Tests/Visual/Navigation and run `dotnet test --filter TestSceneSpeedrunProfiles`.

using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.LocalProfiles;
using osu.Game.Online.API;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Osu;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Navigation
{
    public partial class TestSceneSpeedrunProfiles : OsuGameTestScene
    {
        private LocalProfileManager manager => Game.Dependencies.Get<LocalProfileManager>();
        private LocalProfileOverlay overlay => Game.ChildrenOfType<LocalProfileOverlay>().Single();

        private SpriteIcon? moreButton() => overlay.ChildrenOfType<SpriteIcon>().FirstOrDefault(i => i.Icon.Equals(FontAwesome.Solid.EllipsisV));

        private OsuSpriteText? text(string value) => Game.ChildrenOfType<OsuSpriteText>().FirstOrDefault(t => t.Text.ToString() == value && t.IsPresent);

        private LocalSpeedrunGoalWindow? window() => overlay.ChildrenOfType<LocalSpeedrunGoalWindow>().SingleOrDefault(w => w.IsPresent);

        private LocalSpeedrunTimeDisplay? rtaTimer() => overlay.ChildrenOfType<LocalSpeedrunTimeDisplay>().FirstOrDefault(t => t.TimerLabel == "RTA" && t.Alpha > 0 && t.Text.Length > 0);

        private LocalSpeedrunTimeDisplay? igtTimer() => overlay.ChildrenOfType<LocalSpeedrunTimeDisplay>().FirstOrDefault(t => t.TimerLabel == "IGT" && t.Alpha > 0 && t.Text.Length > 0);

        private void checkResultSound(string sampleName)
        {
            AddAssert("notification uses the result sound", () => Game.ChildrenOfType<LocalSpeedrunCompletedNotification>().Any(n => n.PopInSampleName == sampleName));
            AddAssert("sample is embedded", () => Audio.Samples.Get(sampleName) != null);
        }

        private void startOnPlainProfile()
        {
            AddStep("create profile", () =>
            {
                var profile = manager.CreateDefaultProfile();
                manager.Switch(profile.Id);
                ((DummyAPIAccess)API).LocalUser.Value = profile.ToUser();
            });
            AddUntilStep("page ready", () => Game.ChildrenOfType<LocalProfileOverlay>().SingleOrDefault()?.IsLoaded == true);
            AddStep("open page", () => overlay.Show());
            AddUntilStep("⋮ shown", () => moreButton()?.IsPresent == true);
            AddWaitStep("let the page slide in", 10);
        }

        private void openGoalWindow()
        {
            AddStep("left-click ⋮", () =>
            {
                InputManager.MoveMouseTo(moreButton()!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("Speedrun row shown", () => text("New 'Speedrun' profile") != null);
            AddStep("click Speedrun", () =>
            {
                InputManager.MoveMouseTo(text("New 'Speedrun' profile")!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("goal window open", () => window() != null);
        }

        private OsuTextBox goalBox() => window()!.ChildrenOfType<OsuTextBox>().Single();

        [TestCase(false, "DONE!")]
        [TestCase(true, "FAILED...")]
        public void TestPlainResults(bool failed, string title)
        {
            LocalSpeedrunCompletedNotification notification = null!;

            AddStep("post plain result", () =>
            {
                var effects = LocalProfileBehaviourSettings.GetCustomSpeedrunResultEffects();
                effects.Value = false;
                notification = failed ? LocalSpeedrunCompletedNotification.Failed(30, null) : new LocalSpeedrunCompletedNotification(30);
                effects.SetDefault();
                Game.ChildrenOfType<NotificationOverlay>().Single().Post(notification);
            });
            AddUntilStep("plain white title", () => notification.ChildrenOfType<OsuSpriteText>()
                                                               .Any(t => t.Text.ToString() == title && t.Colour == osu.Framework.Graphics.Colour4.White));
            AddAssert("generic chime", () => notification.PopInSampleName, () => Is.EqualTo("UI/notification-default"));
        }

        [Test]
        public void TestCreateAndComplete()
        {
            LocalProfile? speedrunProfile = null;
            int profilesBefore = 0;

            startOnPlainProfile();
            AddStep("count profiles", () => profilesBefore = manager.GetProfiles().Count);
            openGoalWindow();

            AddAssert("nothing made yet", () => manager.GetProfiles().Count, () => Is.EqualTo(profilesBefore));
            AddAssert("one goal field", () => window()!.ChildrenOfType<OsuTextBox>().Count(), () => Is.EqualTo(1));

            AddStep("start without a goal", () =>
            {
                InputManager.MoveMouseTo(text("Start the run")!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("error shown", () => text("Type in PP, or a rank after a #.") != null);
            AddAssert("still nothing made", () => manager.GetProfiles().Count, () => Is.EqualTo(profilesBefore));

            AddStep("type #1#0 (a # only at the start)", () => goalBox().Text = "#1#0");
            AddStep("start", () => InputManager.Key(Key.Enter));
            AddUntilStep("rank error", () => text("Type the rank as #10000.") != null);
            AddStep("type 1,2x50 (digits and # only)", () => goalBox().Text = "1,2x50");
            AddAssert("box has 1250", () => goalBox().Text, () => Is.EqualTo("1250"));
            AddStep("press enter in the box", () =>
            {
                InputManager.MoveMouseTo(goalBox());
                InputManager.Click(MouseButton.Left);
                InputManager.Key(Key.Enter);
            });

            AddUntilStep("window closed", () => window() == null);
            AddUntilStep("speedrun profile active", () => (speedrunProfile = manager.ActiveProfile.Value)?.Speedrun != null);
            AddAssert("named SP Profile 1", () => speedrunProfile!.Name, () => Is.EqualTo("SP Profile 1"));
            AddAssert("goal saved", () => (speedrunProfile!.Speedrun!.TargetPP, speedrunProfile.Speedrun.TargetRank, speedrunProfile.Speedrun.Ruleset),
                () => Is.EqualTo(((double?)1250, (int?)null, "osu")));
            AddAssert("timer running", () => manager.IsSpeedrunRunning(speedrunProfile!.Id));

            AddUntilStep("timers on the page", () => rtaTimer() != null && igtTimer() != null);
            AddAssert("RTA timer is greenish white", () => rtaTimer()!.Colour.TopLeft.SRGB.G > 0.95f && rtaTimer()!.Colour.TopLeft.SRGB.R is > 0.8f and < 0.9f && rtaTimer()!.Colour.TopLeft.SRGB.B is > 0.8f and < 0.95f);
            AddUntilStep("goal under it, with its estimated rank", () => text($"#{rankFor(1250):N0} • {1250:N0}pp") != null);
            AddAssert("IGT inherits goal colour", () => igtTimer()!.Colour.TopLeft.SRGB == text($"#{rankFor(1250):N0} • {1250:N0}pp")!.Colour.TopLeft.SRGB);
            AddAssert("IGT above RTA above goal", () =>
            {
                float igtY = igtTimer()!.ScreenSpaceDrawQuad.Centre.Y;
                float rtaY = rtaTimer()!.ScreenSpaceDrawQuad.Centre.Y;
                float goalY = text($"#{rankFor(1250):N0} • {1250:N0}pp")!.ScreenSpaceDrawQuad.Centre.Y;
                return igtY < rtaY && rtaY < goalY;
            });
            string? firstRta = null;
            string? firstIgt = null;
            AddStep("note times", () =>
            {
                firstRta = rtaTimer()!.Text;
                firstIgt = igtTimer()!.Text;
            });
            AddWaitStep("wait", 5);
            AddAssert("RTA counts up", () => rtaTimer()!.Text, () => Is.Not.EqualTo(firstRta));
            AddAssert("IGT counts up", () => igtTimer()!.Text, () => Is.Not.EqualTo(firstIgt));

            AddStep("not enough PP", () => manager.CheckSpeedrunGoal(speedrunProfile!.Id, new OsuRuleset().RulesetInfo, 1200));
            AddWaitStep("wait", 2);
            AddAssert("still running", () => manager.IsSpeedrunRunning(speedrunProfile!.Id));

            AddStep("reach the goal", () => manager.CheckSpeedrunGoal(speedrunProfile!.Id, new OsuRuleset().RulesetInfo, 1300));
            AddUntilStep("timer stopped", () => !manager.IsSpeedrunRunning(speedrunProfile!.Id));
            AddAssert("completed and saved", () => manager.Store.GetSpeedrun(speedrunProfile!.Id) is { Completed: not null, RtaSeconds: not null });
            AddUntilStep("RTA timer turned blue", () => rtaTimer()!.Colour.TopLeft.SRGB.B > 0.9f && rtaTimer()!.Colour.TopLeft.SRGB.R < 0.7f);
            AddUntilStep("IGT timer turned blue", () => igtTimer()!.Colour.TopLeft.SRGB.B > 0.9f && igtTimer()!.Colour.TopLeft.SRGB.R < 0.7f);
            AddUntilStep("notification posted", () => Game.ChildrenOfType<NotificationOverlay>().Single().ChildrenOfType<LocalSpeedrunCompletedNotification>()
                                                          .Any(n => Regex.IsMatch(n.Text.ToString(), @"^You've completed the run in \d+:\d\d\.\d\d!$")));
            AddAssert("notification uses the classic icon", () => Game.ChildrenOfType<NotificationOverlay>().Single().ChildrenOfType<LocalSpeedrunCompletedNotification>()
                                                                      .First().Icon.Equals(osu.Game.Graphics.OsuIcon.ModClassic));
            checkResultSound("UI/notification-speedrun-done");
            string? finalRta = null;
            string? finalIgt = null;
            AddStep("note final times", () =>
            {
                finalRta = rtaTimer()!.Text;
                finalIgt = igtTimer()!.Text;
            });
            AddWaitStep("wait", 5);
            AddAssert("RTA stands still", () => rtaTimer()!.Text, () => Is.EqualTo(finalRta));
            AddAssert("IGT stands still", () => igtTimer()!.Text, () => Is.EqualTo(finalIgt));
            AddAssert("saved RTA matches", () => LocalSpeedrun.FormatTime(manager.Store.GetSpeedrun(speedrunProfile!.Id)!.RtaSeconds!.Value), () => Is.EqualTo(finalRta));
            AddAssert("saved IGT matches", () => LocalSpeedrun.FormatTime(manager.Store.GetSpeedrun(speedrunProfile!.Id)!.Seconds), () => Is.EqualTo(finalIgt));
            AddAssert("notification shows RTA", () => Game.ChildrenOfType<NotificationOverlay>().Single().ChildrenOfType<LocalSpeedrunCompletedNotification>()
                                                          .Any(n => n.Text.ToString() == $"You've completed the run in {finalRta}!"));
        }

        [Test]
        public void TestStopByClickingTimer()
        {
            LocalProfile run = null!;

            AddStep("create speedrun", () =>
            {
                run = manager.CreateSpeedrunProfile(new LocalSpeedrun { TargetPP = 1000 });
                manager.Switch(run.Id);
                ((DummyAPIAccess)API).LocalUser.Value = run.ToUser();
            });
            AddUntilStep("running", () => manager.IsSpeedrunRunning(run.Id));
            AddUntilStep("page ready", () => Game.ChildrenOfType<LocalProfileOverlay>().SingleOrDefault()?.IsLoaded == true);
            AddStep("open page", () => overlay.Show());
            AddUntilStep("timers on the page", () => rtaTimer() != null && igtTimer() != null);
            AddWaitStep("let the page slide in", 10);
            AddStep("click the RTA timer", () =>
            {
                InputManager.MoveMouseTo(rtaTimer()!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("timer stopped", () => !manager.IsSpeedrunRunning(run.Id));
            AddAssert("ended as failed", () => manager.Store.GetSpeedrun(run.Id) is { Completed: not null, Failed: true, RtaSeconds: not null });
            AddUntilStep("RTA timer turned pastel red", () => rtaTimer()!.Colour.TopLeft.SRGB.R > 0.95f && rtaTimer()!.Colour.TopLeft.SRGB.G < 0.7f);
            AddUntilStep("IGT timer turned pastel red", () => igtTimer()!.Colour.TopLeft.SRGB.R > 0.95f && igtTimer()!.Colour.TopLeft.SRGB.G < 0.7f);
            AddUntilStep("notification posted", () => Game.ChildrenOfType<NotificationOverlay>().Single().ChildrenOfType<LocalSpeedrunCompletedNotification>()
                                                          .Any(n => Regex.IsMatch(n.Text.ToString(), $@"^You stopped your run after \d+:\d\d\.\d\d, being {1000:N0}pp short of your goal$")));
            checkResultSound("UI/notification-speedrun-failed");
            AddStep("switch away and back", () =>
            {
                manager.Switch(manager.CreateDefaultProfile().Id);
                manager.Switch(run.Id);
            });
            AddWaitStep("wait", 2);
            AddAssert("doesn't run again", () => manager.IsSpeedrunRunning(run.Id), () => Is.False);
            AddStep("goal reached afterwards does nothing", () => manager.CheckSpeedrunGoal(run.Id, new OsuRuleset().RulesetInfo, 2000));
            AddWaitStep("wait", 2);
            AddAssert("still failed", () => manager.Store.GetSpeedrun(run.Id)!.Failed);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestDeleteRunningSpeedrun(bool deleteScores)
        {
            LocalProfile run = null!;
            LocalProfile paused = null!;
            int notifications = 0;

            AddStep("start another run", () =>
            {
                paused = manager.CreateSpeedrunProfile(new LocalSpeedrun { TargetPP = 1000 });
                manager.Switch(paused.Id);
                manager.PostNotification += n =>
                {
                    if (n is LocalSpeedrunCompletedNotification)
                        notifications++;
                };
            });
            AddUntilStep("first timer running", () => manager.IsSpeedrunRunning(paused.Id));
            AddStep("switch to new run", () =>
            {
                run = manager.CreateSpeedrunProfile(new LocalSpeedrun { TargetPP = 1000 });
                manager.Switch(run.Id);
            });
            AddUntilStep("new timer running", () => manager.IsSpeedrunRunning(run.Id));
            AddStep("delete paused run", () => manager.Delete(paused.Id, deleteScores));
            AddAssert("no notification", () => notifications, () => Is.Zero);
            AddAssert("new timer unaffected", () => manager.IsSpeedrunRunning(run.Id));
            AddStep("delete running profile", () => manager.Delete(run.Id, deleteScores));
            AddAssert("profile removed", () => manager.Store.GetProfile(run.Id) == null);
            AddAssert("timer stopped", () => !manager.IsSpeedrunRunning(run.Id));
            AddUntilStep("failure shows elapsed time", () => Game.ChildrenOfType<LocalSpeedrunCompletedNotification>()
                                                              .Any(n => Regex.IsMatch(n.Text.ToString(), @"^You stopped your run after \d+:\d\d\.\d\d$")));
            checkResultSound("UI/notification-speedrun-failed");
            AddAssert("only one result", () => notifications, () => Is.EqualTo(1));
        }

        [Test]
        public void TestTimeOnlyCountsWhileActive()
        {
            LocalProfile run = null!;
            LocalProfile other = null!;
            double paused = 0;
            double rtaAtSwitch = 0;

            AddStep("create speedrun + other", () =>
            {
                other = manager.CreateDefaultProfile();
                run = manager.CreateSpeedrunProfile(new LocalSpeedrun { TargetPP = 100 });
                manager.Switch(run.Id);
            });
            AddUntilStep("running", () => manager.IsSpeedrunRunning(run.Id));
            AddWaitStep("wait", 10);
            AddStep("switch away", () => manager.Switch(other.Id));
            AddUntilStep("stopped", () => !manager.IsSpeedrunRunning(run.Id));
            AddStep("note saved time", () =>
            {
                var sr = manager.Store.GetSpeedrun(run.Id)!;
                paused = sr.Seconds;
                rtaAtSwitch = sr.GetRtaSeconds(run.Created);
            });
            AddAssert("some time saved", () => paused, () => Is.GreaterThan(0));
            AddWaitStep("wait", 10);
            AddAssert("no IGT added while away", () => manager.Store.GetSpeedrun(run.Id)!.Seconds, () => Is.EqualTo(paused));
            AddAssert("RTA keeps ticking while away", () => manager.Store.GetSpeedrun(run.Id)!.GetRtaSeconds(run.Created), () => Is.GreaterThan(rtaAtSwitch));
            AddStep("goal reached while away does nothing", () => manager.CheckSpeedrunGoal(run.Id, new OsuRuleset().RulesetInfo, 500));
            AddWaitStep("wait", 2);
            AddAssert("not completed", () => manager.Store.GetSpeedrun(run.Id)!.Completed, () => Is.Null);
            AddStep("switch back", () => manager.Switch(run.Id));
            AddUntilStep("running again", () => manager.IsSpeedrunRunning(run.Id));
            AddUntilStep("IGT continues from the saved time", () => manager.RunningSpeedrunSeconds, () => Is.GreaterThan(paused));
            AddAssert("RTA stays ahead of IGT after time away", () => manager.RunningSpeedrunRtaSeconds, () => Is.GreaterThan(manager.RunningSpeedrunSeconds));
            AddStep("mania PP doesn't count", () => manager.CheckSpeedrunGoal(run.Id, new osu.Game.Rulesets.Mania.ManiaRuleset().RulesetInfo, 500));
            AddWaitStep("wait", 2);
            AddAssert("still running", () => manager.IsSpeedrunRunning(run.Id));
            AddAssert("second speedrun numbered 2", () => manager.CreateSpeedrunProfile(new LocalSpeedrun { TargetPP = 1 }).Name, () => Is.EqualTo("SP Profile 2"));
            AddAssert("counted", () => manager.GetSpeedrunProfileCount(), () => Is.EqualTo(2));
            AddStep("delete it", () => manager.Delete(manager.GetProfiles().Single(p => p.Name == "SP Profile 2").Id, deleteScores: true));
            AddAssert("deleted ones still count: SP Profile 3", () => manager.CreateSpeedrunProfile(new LocalSpeedrun { TargetPP = 1 }).Name, () => Is.EqualTo("SP Profile 3"));
            AddStep("reset counts (Settings)", () => manager.ResetDeathProfileCounts());
            AddAssert("SP count zeroed", () => manager.GetSpeedrunProfileCount(), () => Is.EqualTo(0));
            AddAssert("SP Profile 1 still exists, so SP Profile 2", () => manager.CreateSpeedrunProfile(new LocalSpeedrun { TargetPP = 1 }).Name, () => Is.EqualTo("SP Profile 2"));
        }

        [Test]
        public void TestRankGoal()
        {
            startOnPlainProfile();
            openGoalWindow();
            AddStep("type 400", () => goalBox().Text = "400");
            AddUntilStep("estimated rank shown", () => text($"#{rankFor(400):N0} • 400pp") != null);
            AddStep("type #10000", () => goalBox().Text = "#10000");
            AddUntilStep("estimated PP shown", () => text($"#{10000:N0} • {ppFor(10000):N0}pp") != null);
            AddStep("type #", () => goalBox().Text = "#");
            AddUntilStep("NaN placeholder for an unfinished goal", () => text("#NaN • NaNpp") != null);
            AddStep("type #10000", () => goalBox().Text = "#10000");
            AddStep("start", () =>
            {
                InputManager.MoveMouseTo(text("Start the run")!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("rank goal only", () => manager.ActiveProfile.Value?.Speedrun is { TargetPP: null, TargetRank: 10000 });
            AddUntilStep("goal under the timer", () => text($"#{10000:N0} • {ppFor(10000):N0}pp") != null);
        }

        [Test]
        public void TestRunUsesPageRuleset()
        {
            startOnPlainProfile();
            AddAssert("game on osu!", () => Game.Ruleset.Value.ShortName, () => Is.EqualTo("osu"));
            AddStep("show taiko on the page", () =>
                overlay.ChildrenOfType<LocalProfileOverlay.LocalProfileHeader>().Single().Ruleset.Value = Game.Dependencies.Get<RulesetStore>().GetRuleset("taiko")!);
            AddWaitStep("let the page refresh", 5);
            openGoalWindow();
            AddStep("type 500", () => goalBox().Text = "500");
            AddUntilStep("taiko estimate shown", () => text($"#{LocalProfilePolicy.EstimateGlobalRank("taiko", 500):N0} • 500pp") != null);
            AddStep("start", () => InputManager.Key(Key.Enter));
            AddUntilStep("taiko goal", () => manager.ActiveProfile.Value?.Speedrun?.Ruleset, () => Is.EqualTo("taiko"));
            AddAssert("game switched to taiko", () => Game.Ruleset.Value.ShortName, () => Is.EqualTo("taiko"));
        }

        [Test]
        public void TestGoalChecks()
        {
            AddAssert("pp shown rounded", () => new LocalSpeedrun { TargetPP = 1000 }.IsReachedBy(999.6));
            AddAssert("pp below", () => !new LocalSpeedrun { TargetPP = 1000 }.IsReachedBy(999.4));
            AddAssert("rank", () => new LocalSpeedrun { TargetRank = rankFor(5000) }.IsReachedBy(5000));
            AddAssert("rank not yet", () => !new LocalSpeedrun { TargetRank = rankFor(5000) }.IsReachedBy(4000));
            AddAssert("both needed", () => !new LocalSpeedrun { TargetPP = 9000, TargetRank = rankFor(5000) }.IsReachedBy(6000));
            AddAssert("rank in every built-in ruleset", () => new LocalSpeedrun { Ruleset = "mania", TargetRank = 1_000_000 }.IsReachedBy(5000));
            AddAssert("no rank for other rulesets", () => !new LocalSpeedrun { Ruleset = "custom", TargetRank = 1_000_000 }.IsReachedBy(5000));
            AddAssert("no goal never", () => !new LocalSpeedrun().IsReachedBy(5000));

            foreach (string ruleset in new[] { "osu", "taiko", "fruits", "mania" })
            {
                foreach (int rank in new[] { 1, 2, 3, 50, 119, 120, 121, 553, 9999, 10000, 10001, 300000, 304983, 304984, 3192119, 5000000 })
                {
                    AddAssert($"{ruleset}: PP for #{rank} is the least that reaches it", () =>
                    {
                        double pp = LocalProfilePolicy.EstimatePPForRank(ruleset, rank)!.Value;
                        return pp >= 1 && pp % 1 == 0 && LocalProfilePolicy.EstimateGlobalRank(ruleset, pp) <= rank
                               && (pp == 1 || LocalProfilePolicy.EstimateGlobalRank(ruleset, pp - 1) > rank);
                    });
                }

                AddAssert($"{ruleset}: more PP never gives a worse rank", () =>
                {
                    int previous = int.MaxValue;

                    for (double pp = 1; pp < 40000; pp += 7)
                    {
                        int rank = LocalProfilePolicy.EstimateGlobalRank(ruleset, pp)!.Value;
                        if (rank > previous)
                            return false;

                        previous = rank;
                    }

                    return previous == 1;
                });
            }

            AddAssert("ranks near the top are reachable", () => new LocalSpeedrun { TargetRank = 3 }.IsReachedBy(ppFor(3)));
            AddAssert("#3 needs more than #120", () => ppFor(3), () => Is.GreaterThan(ppFor(120) + 1000));
            AddAssert("sample points exact", () => rankFor(9604.45), () => Is.EqualTo(10000));
            AddAssert("more PP than #1 is #1", () => rankFor(50000), () => Is.EqualTo(1));
            AddAssert("other rulesets have no estimate", () => (LocalProfilePolicy.EstimateGlobalRank("custom", 5000), LocalProfilePolicy.EstimatePPForRank("custom", 10)),
                () => Is.EqualTo(((int?)null, (double?)null)));
            AddAssert("pp goal described", () => LocalSpeedrun.DescribeGoal("osu", 400, null), () => Is.EqualTo($"#{rankFor(400):N0} • {400:N0}pp"));
            AddAssert("rank goal described", () => LocalSpeedrun.DescribeGoal("osu", null, 3), () => Is.EqualTo($"#3 • {ppFor(3):N0}pp"));
            AddAssert("mania goal described with its own estimate", () => LocalSpeedrun.DescribeGoal("mania", 400, null),
                () => Is.EqualTo($"#{LocalProfilePolicy.EstimateGlobalRank("mania", 400):N0} • {400:N0}pp"));
            AddAssert("no estimate for other rulesets", () => LocalSpeedrun.DescribeGoal("custom", 400, null), () => Is.EqualTo($"{400:N0}pp"));
            AddAssert("format", () => LocalSpeedrun.FormatTime(3847.329), () => Is.EqualTo("1:04:07.32"));
            AddAssert("format short", () => LocalSpeedrun.FormatTime(247.329), () => Is.EqualTo("4:07.32"));
            var t0 = new System.DateTimeOffset(2026, 12, 19, 12, 0, 0, System.TimeSpan.Zero);
            AddAssert("live RTA uses Started", () => new LocalSpeedrun { Started = t0, Seconds = 5 }.GetRtaSeconds(t0.AddMinutes(-1), t0.AddSeconds(42.5)), () => Is.EqualTo(42.5).Within(0.001));
            AddAssert("live RTA falls back to Created", () => new LocalSpeedrun { Seconds = 5 }.GetRtaSeconds(t0, t0.AddSeconds(18)), () => Is.EqualTo(18).Within(0.001));
            AddAssert("completed RTA uses saved RtaSeconds", () => new LocalSpeedrun { Started = t0, Seconds = 12, RtaSeconds = 25, Completed = t0.AddSeconds(25) }.GetRtaSeconds(t0, t0.AddMinutes(5)), () => Is.EqualTo(25));
            AddAssert("legacy completed RTA falls back to Seconds", () => new LocalSpeedrun { Seconds = 12, Completed = t0.AddSeconds(25) }.GetRtaSeconds(t0, t0.AddMinutes(5)), () => Is.EqualTo(12));
        }

        private static int rankFor(double pp) => LocalProfilePolicy.EstimateGlobalRank("osu", pp)!.Value;

        private static double ppFor(int rank) => LocalProfilePolicy.EstimatePPForRank("osu", rank)!.Value;
    }
}
