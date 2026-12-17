//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0002 local test (not part of the patch): the RMB profile switcher's "⋮" menu, bottom description, and mutually exclusive instant-delete settings.
// Copy into osu.Game.Tests/Visual/Navigation and run `dotnet test --filter TestSceneProfileSwitcherMenu`.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.LocalProfiles;
using osu.Game.Models;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Scoring;
using osu.Game.Tests.Resources;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Navigation
{
    public partial class TestSceneProfileSwitcherMenu : OsuGameTestScene
    {
        private LocalProfileManager manager => Game.Dependencies.Get<LocalProfileManager>();
        private LocalProfileSwitcher switcher => Game.ChildrenOfType<LocalProfileSwitcher>().Single();
        private DialogOverlay dialogs => Game.ChildrenOfType<DialogOverlay>().Single();

        private SpriteIcon? moreButton() => switcher.ChildrenOfType<SpriteIcon>().FirstOrDefault(i => i.Icon.Equals(FontAwesome.Solid.EllipsisV));

        private SpriteIcon? firstTrashButton() => switcher.ChildrenOfType<SpriteIcon>().FirstOrDefault(i => i.Icon.Equals(FontAwesome.Solid.TrashAlt));

        private OsuSpriteText? visibleText(string value) => Game.ChildrenOfType<OsuSpriteText>().FirstOrDefault(t => t.Text.ToString() == value && t.IsPresent);

        private LocalSpeedrunGoalWindow? goalWindow() => Game.ChildrenOfType<LocalSpeedrunGoalWindow>().SingleOrDefault(w => w.IsPresent);

        [Test]
        public void TestSwitcherMoreMenuAndDescription()
        {
            AddUntilStep("switcher ready", () => Game.ChildrenOfType<LocalProfileSwitcher>().SingleOrDefault()?.IsLoaded == true);
            AddStep("open switcher", () => switcher.Show());
            AddUntilStep("⋮ shown", () => moreButton()?.IsPresent == true);
            AddWaitStep("let switcher fade in", 10);

            AddAssert("bottom description drops ban warning", () =>
            {
                string combined = string.Concat(switcher.ChildrenOfType<OsuSpriteText>().Select(t => t.Text.ToString()));
                return combined.Contains("Scores are never submitted from Patchsu to osu!web regardless of this setting.")
                       && !combined.Contains("Modifying this client")
                       && !combined.Contains("get you banned");
            });

            AddStep("enable mod rules option", () => manager.ProfilesWithModRules.Value = true);
            AddStep("left-click ⋮", () =>
            {
                InputManager.MoveMouseTo(moreButton()!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("mod rules row shown", () => visibleText("New local profile with mod rules") != null);
            AddAssert("SD row shown", () => visibleText("New 'Sudden Death' profile") != null);
            AddAssert("PF row shown", () => visibleText("New 'Perfect Death' profile") != null);
            AddAssert("Speedrun row shown", () => visibleText("New 'Speedrun' profile") != null);

            AddStep("left-click ⋮ again to close", () => InputManager.Click(MouseButton.Left));
            AddUntilStep("popover closed", () => visibleText("New 'Sudden Death' profile") == null);
            AddWaitStep("wait", 5);
            AddAssert("stays closed", () => visibleText("New 'Sudden Death' profile") == null);

            AddStep("disable mod rules option", () => manager.ProfilesWithModRules.Value = false);
            AddAssert("⋮ still visible", () => moreButton()?.IsPresent == true);
            AddStep("left-click ⋮ without mod rules", () =>
            {
                InputManager.MoveMouseTo(moreButton()!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("SD row shown", () => visibleText("New 'Sudden Death' profile") != null);
            AddAssert("mod rules row hidden", () => visibleText("New local profile with mod rules") == null);

            AddStep("click SD", () =>
            {
                InputManager.MoveMouseTo(visibleText("New 'Sudden Death' profile")!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("SD profile active", () => manager.ActiveProfile.Value?.DeathMode, () => Is.EqualTo(LocalDeathMode.SuddenDeath));
            AddUntilStep("popover finished closing", () => visibleText("New 'Speedrun' profile") == null);

            AddStep("open ⋮ for speedrun", () =>
            {
                InputManager.MoveMouseTo(moreButton()!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("Speedrun row shown", () => visibleText("New 'Speedrun' profile") != null);
            AddStep("click Speedrun", () =>
            {
                InputManager.MoveMouseTo(visibleText("New 'Speedrun' profile")!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("switcher hidden", () => switcher.State.Value == Visibility.Hidden);
            AddUntilStep("speedrun goal window open", () => goalWindow() != null);

            AddStep("enter 1000pp and start", () =>
            {
                var box = goalWindow()!.ChildrenOfType<OsuTextBox>().Single();
                box.Text = "1000";
                var startButton = goalWindow()!.ChildrenOfType<OsuSpriteText>().Single(t => t.Text.ToString() == "Start the run");
                InputManager.MoveMouseTo(startButton);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("speedrun profile active", () => manager.ActiveProfile.Value?.Speedrun?.TargetPP, () => Is.EqualTo(1000));
            AddUntilStep("goal window closed", () => goalWindow() == null);
        }

        [Test]
        public void TestSwitcherTrashRespectsMutuallyExclusiveDeleteSettings()
        {
            LocalProfile keepProfile = null!;
            LocalProfile wipeProfile = null!;
            Guid keepScoreId = Guid.Empty;
            Guid wipeScoreId = Guid.Empty;

            AddUntilStep("switcher ready", () => Game.ChildrenOfType<LocalProfileSwitcher>().SingleOrDefault()?.IsLoaded == true);

            AddStep("verify mutual exclusion", () =>
            {
                manager.DeleteKeepingScoresWithoutAsking.Value = true;
                Assert.That(manager.DeleteKeepingScoresWithoutAsking.Value, Is.True);
                Assert.That(manager.DeleteWithScoresWithoutAsking.Value, Is.False);

                manager.DeleteWithScoresWithoutAsking.Value = true;
                Assert.That(manager.DeleteWithScoresWithoutAsking.Value, Is.True);
                Assert.That(manager.DeleteKeepingScoresWithoutAsking.Value, Is.False);

                manager.DeleteKeepingScoresWithoutAsking.Value = true;
                Assert.That(manager.DeleteKeepingScoresWithoutAsking.Value, Is.True);
                Assert.That(manager.DeleteWithScoresWithoutAsking.Value, Is.False);

                manager.DeleteKeepingScoresWithoutAsking.Value = false;
            });

            AddStep("create two profiles with scores", () =>
            {
                keepProfile = manager.CreateDefaultProfile();
                wipeProfile = manager.CreateDefaultProfile();

                Game.Realm.Write(r =>
                {
                    var ruleset = r.Find<RulesetInfo>("osu")!;
                    var set = TestResources.CreateTestBeatmapSetInfo(1, new[] { ruleset });
                    r.Add(set);
                    var beatmap = set.Beatmaps.First();

                    var s1 = new ScoreInfo(beatmap, ruleset, new RealmUser { OnlineID = keepProfile.UserId, Username = keepProfile.Name })
                    {
                        Hash = Guid.NewGuid().ToString(),
                        BeatmapHash = beatmap.Hash,
                        TotalScore = 500_000,
                        Accuracy = 0.98,
                        Rank = ScoreRank.S,
                    };
                    var s2 = new ScoreInfo(beatmap, ruleset, new RealmUser { OnlineID = wipeProfile.UserId, Username = wipeProfile.Name })
                    {
                        Hash = Guid.NewGuid().ToString(),
                        BeatmapHash = beatmap.Hash,
                        TotalScore = 600_000,
                        Accuracy = 0.99,
                        Rank = ScoreRank.S,
                    };

                    r.Add(s1);
                    r.Add(s2);
                    keepScoreId = s1.ID;
                    wipeScoreId = s2.ID;
                });
            });

            AddStep("open switcher", () => switcher.Show());
            AddUntilStep("trash icon shown", () => firstTrashButton()?.IsPresent == true);
            AddWaitStep("let switcher fade in", 10);

            AddStep("click trash with both settings off", () =>
            {
                InputManager.MoveMouseTo(firstTrashButton()!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("choice dialog shown", () => dialogs.CurrentDialog != null);
            AddStep("cancel dialog", () => dialogs.CurrentDialog!.PerformAction<osu.Game.Overlays.Dialog.PopupDialogCancelButton>());
            AddUntilStep("dialog dismissed", () => dialogs.CurrentDialog == null);
            AddAssert("first profile still exists", () => manager.GetProfiles().Any(p => p.Id == keepProfile.Id));

            AddStep("enable instant delete keeping scores and click trash", () =>
            {
                manager.DeleteKeepingScoresWithoutAsking.Value = true;
                switcher.Show();
            });
            AddUntilStep("trash ready", () => firstTrashButton()?.IsPresent == true);
            AddWaitStep("settle", 5);
            AddStep("click trash (keep scores)", () =>
            {
                InputManager.MoveMouseTo(firstTrashButton()!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("first profile deleted immediately", () => manager.GetProfiles().All(p => p.Id != keepProfile.Id));
            AddAssert("no dialog opened", () => dialogs.CurrentDialog == null);
            AddAssert("first profile score kept", () => Game.Realm.Run(r => r.Find<ScoreInfo>(keepScoreId) is { DeletePending: false }));

            AddStep("enable instant delete WITH scores", () => manager.DeleteWithScoresWithoutAsking.Value = true);
            AddAssert("keep-scores setting auto-disabled", () => !manager.DeleteKeepingScoresWithoutAsking.Value);
            AddUntilStep("second trash ready", () => firstTrashButton()?.IsPresent == true);
            AddWaitStep("settle", 5);
            AddStep("click trash (with scores)", () =>
            {
                InputManager.MoveMouseTo(firstTrashButton()!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("second profile deleted immediately", () => manager.GetProfiles().All(p => p.Id != wipeProfile.Id));
            AddAssert("no dialog opened", () => dialogs.CurrentDialog == null);
            AddAssert("second profile score deleted", () => Game.Realm.Run(r => r.Find<ScoreInfo>(wipeScoreId) is null or { DeletePending: true }));
        }
    }
}
