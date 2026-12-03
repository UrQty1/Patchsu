// Scratch test (not part of any patch): picking patterns must not move the settings the player is looking at.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osu.Game.Overlays;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    public partial class RandomV2SettingsScrollTestScene : OsuTestScene
    {
        [Cached]
        private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Green);

        private OsuModRandomV2 mod = null!;
        private OsuScrollContainer scroll = null!;
        private float before;

        private Drawable lastList => scroll.ChildrenOfType<OsuModRandomV2.CategoryPatternSetting>().Last();

        private float screenY(Drawable d) => d.ScreenSpaceDrawQuad.TopLeft.Y;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("create settings", () =>
            {
                mod = new OsuModRandomV2();
                Child = scroll = new OsuScrollContainer
                {
                    Width = 400,
                    Height = 600,
                    Child = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new osuTK.Vector2(0, 8),
                        ChildrenEnumerable = mod.CreateSettingsControls(),
                    }
                };
            });
            AddWaitStep("layout", 2);
            AddStep("scroll to burst list", () => scroll.ScrollIntoView(lastList, false));
            AddWaitStep("layout", 2);
            AddStep("remember position", () => before = screenY(lastList));
        }

        [Test]
        public void TestPickingBurstPatternKeepsView()
        {
            AddStep("pick a burst pattern", () => mod.BurstPatterns.Value = 1 << 10);
            AddWaitStep("layout", 2);
            AddAssert("burst list did not move", () => screenY(lastList), () => Is.EqualTo(before).Within(0.5f));
        }

        [Test]
        public void TestPickingJumpPatternKeepsView()
        {
            AddStep("pick a jump pattern", () => mod.JumpPatterns.Value = 1 << 10);
            AddWaitStep("layout", 2);
            AddAssert("burst list did not move", () => screenY(lastList), () => Is.EqualTo(before).Within(0.5f));
        }
    }
}
