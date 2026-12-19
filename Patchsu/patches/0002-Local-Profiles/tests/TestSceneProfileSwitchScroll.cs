//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0002 local test (not part of the patch): switching profiles must not move the profile page's scroll position.
// Copy into osu.Game.Tests/Visual/Navigation and run `dotnet test --filter TestSceneProfileSwitchScroll`.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.LocalProfiles;
using osu.Game.Overlays;

namespace osu.Game.Tests.Visual.Navigation
{
    public partial class TestSceneProfileSwitchScroll : OsuGameTestScene
    {
        private LocalProfileManager manager => Game.Dependencies.Get<LocalProfileManager>();
        private LocalProfileOverlay overlay => Game.ChildrenOfType<LocalProfileOverlay>().Single();
        private LocalProfileSwitcher switcher => Game.ChildrenOfType<LocalProfileSwitcher>().Single();
        private OverlayScrollContainer scroll => overlay.ChildrenOfType<OverlayScrollContainer>().First();
        private FadingHorizontalScroll? chipRowScroll => overlay.ChildrenOfType<FadingHorizontalScroll>().FirstOrDefault();
        private OsuScrollContainer? chipRowInnerScroll => chipRowScroll?.ChildrenOfType<OsuScrollContainer>().FirstOrDefault();
        private OsuScrollContainer? switcherScroll => switcher.ChildrenOfType<OsuScrollContainer>().FirstOrDefault();

        [TestCase(true)]
        [TestCase(false)]
        public void TestSwitchKeepsScroll(bool atBottom)
        {
            LocalProfile a = null!, b = null!;
            double before = 0, maxDeviation = 0;

            AddStep("create profiles", () =>
            {
                a = manager.CreateDefaultProfile();
                b = manager.CreateDefaultProfile();
                manager.Switch(a.Id);
            });
            AddUntilStep("page ready", () => Game.ChildrenOfType<LocalProfileOverlay>().SingleOrDefault()?.IsLoaded == true);
            AddStep("open page", () => overlay.Show());
            AddUntilStep("loaded", () => scroll.ScrollableExtent > 50);
            AddWaitStep("settle", 20);

            for (int round = 0; round < 4; round++)
            {
                int r = round;
                AddStep($"scroll ({r})", () =>
                {
                    scroll.ScrollTo(atBottom ? scroll.ScrollableExtent : scroll.ScrollableExtent / 2, false);
                });
                AddWaitStep("settle", 5);
                AddStep($"switch ({r})", () =>
                {
                    before = scroll.Current;
                    maxDeviation = 0;
                    manager.Switch(r % 2 == 0 ? b.Id : a.Id);
                });
                for (int i = 0; i < 60; i++)
                    AddStep("measure", () => maxDeviation = Math.Max(maxDeviation, Math.Abs(scroll.Current - before)));
                AddAssert($"scroll unchanged ({r})", () => maxDeviation, () => Is.LessThan(0.5));
            }
        }

        [Test]
        public void TestReopenStartsAtTop()
        {
            AddStep("create profile", () => manager.Switch(manager.CreateDefaultProfile().Id));
            AddUntilStep("page ready", () => Game.ChildrenOfType<LocalProfileOverlay>().SingleOrDefault()?.IsLoaded == true);
            AddStep("open page", () => overlay.Show());
            AddUntilStep("loaded", () => scroll.ScrollableExtent > 50);
            AddStep("scroll down", () => scroll.ScrollTo(scroll.ScrollableExtent, false));
            AddStep("close page", () => overlay.Hide());
            AddUntilStep("hidden", () => !overlay.IsPresent);
            AddStep("reopen page", () => overlay.Show());
            AddAssert("at top", () => scroll.Current, () => Is.LessThan(0.5));
        }

        [Test]
        public void TestPillRowKeepsScrollAndShowsActive()
        {
            var profiles = new List<LocalProfile>();
            double before = 0;

            AddStep("create many profiles and pick last", () =>
            {
                for (int i = 0; i < 20; i++)
                    profiles.Add(manager.CreateDefaultProfile());

                manager.Switch(profiles[^1].Id);
            });
            AddUntilStep("page ready", () => Game.ChildrenOfType<LocalProfileOverlay>().SingleOrDefault()?.IsLoaded == true);
            AddStep("open page", () => overlay.Show());
            AddUntilStep("pill row scrollable", () => chipRowInnerScroll?.ScrollableExtent > 300);
            AddUntilStep("PP loaded on chips", () => chipRowScroll!.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString().Contains("pp")));
            AddWaitStep("settle after PP load", 10);

            AddAssert("scrolled past start to show last profile", () => chipRowInnerScroll!.Current, () => Is.GreaterThan(200));
            AddAssert("last profile chip is in view", () =>
            {
                var sc = chipRowInnerScroll!;
                var chip = chipRowScroll!.ChildrenOfType<IReorderableProfileItem>().Single(c => c.ProfileId == profiles[^1].Id) as Drawable;
                double minPos = sc.GetChildPosInContent(chip!);
                double maxPos = sc.GetChildPosInContent(chip!, chip!.DrawSize);
                return minPos >= sc.Current - 1 && maxPos <= sc.Current + sc.DisplayableContent + 1;
            });

            AddStep("switch to adjacent profile near end", () =>
            {
                before = chipRowInnerScroll!.Current;
                manager.Switch(profiles[^2].Id);
            });
            AddWaitStep("settle after switch", 20);
            AddAssert("pill row kept scroll position", () => Math.Abs(chipRowInnerScroll!.Current - before), () => Is.LessThan(1));

            AddStep("switch back to last profile", () =>
            {
                before = chipRowInnerScroll!.Current;
                manager.Switch(profiles[^1].Id);
            });
            AddWaitStep("settle after second switch", 20);
            AddAssert("pill row still kept scroll position", () => Math.Abs(chipRowInnerScroll!.Current - before), () => Is.LessThan(1));

            AddStep("scroll to start and create new profile", () =>
            {
                chipRowInnerScroll!.ScrollToStart(false);
                var created = manager.CreateDefaultProfile();
                profiles.Add(created);
                manager.Switch(created.Id);
            });
            AddWaitStep("settle after create", 20);
            AddAssert("new profile chip scrolled into view", () => chipRowInnerScroll!.Current, () => Is.GreaterThan(200));
        }

        [Test]
        public void TestSwitcherKeepsScrollAndShowsActive()
        {
            var profiles = new List<LocalProfile>();
            double before = 0;

            AddStep("create many profiles and pick last", () =>
            {
                for (int i = 0; i < 20; i++)
                    profiles.Add(manager.CreateDefaultProfile());

                manager.Switch(profiles[^1].Id);
            });
            AddUntilStep("switcher ready", () => Game.ChildrenOfType<LocalProfileSwitcher>().SingleOrDefault()?.IsLoaded == true);
            AddStep("open switcher", () => switcher.Show());
            AddUntilStep("switcher scrollable", () => switcherScroll?.ScrollableExtent > 200);
            AddWaitStep("settle on open", 15);

            AddAssert("scrolled to show active profile at bottom", () => switcherScroll!.Current, () => Is.GreaterThan(200));

            AddStep("switch to adjacent profile near bottom", () =>
            {
                before = switcherScroll!.Current;
                manager.Switch(profiles[^2].Id);
            });
            AddWaitStep("settle after switch", 15);
            AddAssert("switcher kept scroll position", () => Math.Abs(switcherScroll!.Current - before), () => Is.LessThan(1));

            AddStep("scroll to top, close and reopen switcher", () =>
            {
                switcherScroll!.ScrollToStart(false);
                switcher.Hide();
            });
            AddUntilStep("switcher hidden", () => !switcher.IsPresent);
            AddStep("reopen switcher", () => switcher.Show());
            AddWaitStep("settle on reopen", 15);
            AddAssert("reopen scrolled back to active profile", () => switcherScroll!.Current, () => Is.GreaterThan(200));
        }
    }
}
