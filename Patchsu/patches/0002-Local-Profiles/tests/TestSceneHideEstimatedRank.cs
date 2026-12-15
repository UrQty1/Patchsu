//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0002 local test (not part of the patch): "Hide estimated global rank" puts PP in the estimated rank's place on the profile page.
// Copy into osu.Game.Tests/Visual/Navigation and run `dotnet test --filter TestSceneHideEstimatedRank`.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Testing;
using osu.Game.Graphics.Sprites;
using osu.Game.LocalProfiles;

namespace osu.Game.Tests.Visual.Navigation
{
    public partial class TestSceneHideEstimatedRank : OsuGameTestScene
    {
        private LocalProfileManager manager => Game.Dependencies.Get<LocalProfileManager>();
        private LocalProfileOverlay overlay => Game.ChildrenOfType<LocalProfileOverlay>().Single();

        private bool shown(string text) => overlay.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == text && t.IsPresent);

        private bool hasHideItem() => overlay.ChildrenOfType<IHasContextMenu>()
                                             .Any(c => c.ContextMenuItems?.Any(i => i.Text.Value.ToString() == @"Hide estimated global rank") == true);

        [Test]
        public void TestHideEstimatedRank()
        {
            AddStep("create profile", () => manager.Switch(manager.CreateDefaultProfile().Id));
            AddStep("show estimated rank", () => manager.HideEstimatedRank.Value = false);
            AddUntilStep("page ready", () => Game.ChildrenOfType<LocalProfileOverlay>().SingleOrDefault()?.IsLoaded == true);
            AddStep("open page", () => overlay.Show());

            AddUntilStep("estimated rank shown", () => shown(@"Estimated Global Ranking"));
            AddAssert("small pp shown", () => shown(@"pp"));
            AddAssert("no big PP", () => !shown(@"Performance"));
            AddAssert("right click hides it", hasHideItem);

            AddStep("hide estimated rank", () => manager.HideEstimatedRank.Value = true);
            AddUntilStep("PP in its place", () => shown(@"Performance"));
            AddAssert("estimated rank gone", () => !shown(@"Estimated Global Ranking"));
            AddAssert("small pp gone", () => !shown(@"pp"));
            AddAssert("play time still shown", () => shown(@"Total Play Time"));
            AddAssert("right click shows it again", hasHideItem);

            AddStep("show estimated rank", () => manager.HideEstimatedRank.Value = false);
            AddUntilStep("estimated rank back", () => shown(@"Estimated Global Ranking"));
        }
    }
}
