//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0002 local test (not part of the patch): each profile's own page colour (cover popover), not on SD / PF profiles.
// Copy into osu.Game.Tests/Visual/Navigation and run `dotnet test --filter TestSceneProfileColours`.

using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.LocalProfiles;
using osu.Game.Overlays;
using osu.Game.Users;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Navigation
{
    public partial class TestSceneProfileColours : OsuGameTestScene
    {
        private LocalProfileManager manager => Game.Dependencies.Get<LocalProfileManager>();
        private LocalProfileOverlay overlay => Game.ChildrenOfType<LocalProfileOverlay>().Single();
        private OverlayColourProvider pageColours => (OverlayColourProvider)typeof(FullscreenOverlay<LocalProfileOverlay.LocalProfileHeader>)
                                                                              .GetField(@"ColourProvider", BindingFlags.Instance | BindingFlags.NonPublic)!
                                                                              .GetValue(overlay)!;

        private SpriteIcon? pen() => overlay.ChildrenOfType<SpriteIcon>().FirstOrDefault(i => i.Icon.Equals(FontAwesome.Solid.Pen) && i.IsPresent);

        private HSVColourPicker.HueSelector? picker() => Game.ChildrenOfType<HSVColourPicker.HueSelector>().FirstOrDefault();

        private void clickPen()
        {
            AddUntilStep("pen shown", () => pen() != null);
            AddWaitStep("let the page settle", 10);
            AddStep("click pen", () =>
            {
                InputManager.MoveMouseTo(pen()!);
                InputManager.Click(MouseButton.Left);
            });
        }

        [Test]
        public void TestProfileColours()
        {
            LocalProfile first = null!;
            LocalProfile second = null!;

            AddStep("create profiles", () =>
            {
                first = manager.CreateDefaultProfile();
                second = manager.CreateDefaultProfile();
                manager.Switch(first.Id);
            });
            AddUntilStep("page ready", () => Game.ChildrenOfType<LocalProfileOverlay>().SingleOrDefault()?.IsLoaded == true);
            AddStep("open page", () => overlay.Show());
            AddUntilStep("pink by default", () => pageColours.Hue == 333 && pageColours.Saturation == 1);

            AddStep("colour first profile green", () => manager.SetProfileColour(first.Id, Colour4.FromHex(@"00FF00")));
            AddUntilStep("green page", () => pageColours.Hue == 120 && pageColours.Saturation == 1);

            AddStep("pick a half-saturated blue", () => manager.SetProfileColour(first.Id, Colour4.FromHSV(240 / 360f, 0.5f, 0.3f)));
            AddUntilStep("blue, half strength (brightness ignored)", () => pageColours.Hue == 240 && precision(pageColours.Saturation, 0.5f));
            AddAssert("saved on the profile", () => manager.Store.GetProfile(first.Id)!.Colour == Colour4.FromHSV(240 / 360f, 0.5f, 0.3f).ToHex());

            AddStep("switch to second profile", () => manager.Switch(second.Id));
            AddUntilStep("its own pink", () => pageColours.Hue == 333 && pageColours.Saturation == 1);

            AddStep("switch to Sudden Death profile", () =>
            {
                var sd = manager.CreateDefaultProfile(LocalDeathMode.SuddenDeath);
                manager.SetProfileColour(sd.Id, Colour4.FromHex(@"00FF00"));
                manager.Switch(sd.Id);
            });
            AddUntilStep("red whatever its colour", () => pageColours.Hue == 0 && pageColours.Saturation == 1);
            clickPen();
            AddUntilStep("popover open", () => Game.ChildrenOfType<osu.Game.Graphics.Sprites.OsuSpriteText>().Any(t => t.Text.ToString() == @"Upload image"));
            AddAssert("no colour slider", () => picker() == null);
            AddStep("close popover", () => InputManager.Key(Key.Escape));

            AddStep("switch to Perfect Death profile", () => manager.Switch(manager.CreateDefaultProfile(LocalDeathMode.PerfectDeath).Id));
            AddUntilStep("amber", () => pageColours.Hue == 30 && pageColours.Saturation == 1);

            AddStep("switch to first profile", () => manager.Switch(first.Id));
            AddUntilStep("blue again", () => pageColours.Hue == 240);

            // The popover's picker: applied once the popover closes.
            clickPen();
            AddUntilStep("colour slider shown", () => picker() != null);
            AddStep("slide to red", () => picker()!.Hue.Value = 0);
            AddUntilStep("red page while sliding", () => pageColours.Hue == 0 && pageColours.Saturation == 1);
            AddAssert("popover still open", () => picker()?.IsPresent == true);
            AddStep("slide to green", () => picker()!.Hue.Value = 1 / 3f);
            AddUntilStep("green page", () => pageColours.Hue == 120);
            AddAssert("popover still open", () => picker()?.IsPresent == true);
            AddAssert("one cover on the page", () => overlay.ChildrenOfType<CoverBackground>().Count() == 1);
            AddStep("close popover", () => InputManager.Key(Key.Escape));
            AddUntilStep("popover closed", () => picker() == null);

            clickPen();
            AddUntilStep("colour slider shown", () => picker() != null);
            AddAssert("slider keeps picked colour", () => precision(picker()!.Hue.Value, 1 / 3f));
            AddStep("reset colour", () => Game.ChildrenOfType<osu.Game.Graphics.UserInterfaceV2.RoundedButton>().Single(b => b.Text.ToString() == @"Reset colour").TriggerClick());
            AddStep("close popover", () => InputManager.Key(Key.Escape));
            AddUntilStep("pink again", () => pageColours.Hue == 333);
            AddAssert("no colour saved", () => manager.Store.GetProfile(first.Id)!.Colour == null);

            AddStep("close page, open settings", () =>
            {
                overlay.Hide();
                Game.Settings.Show();
            });
            AddUntilStep("Patch 2 shown", () => Game.Settings.ChildrenOfType<LocalProfileBehaviourSettings>().SingleOrDefault()?.IsLoaded == true);
            AddAssert("no colour settings in Patch 2", () =>
            {
                var patch2 = Game.Settings.ChildrenOfType<LocalProfileBehaviourSettings>().Single();
                var groups = patch2.ChildrenOfType<LocalSettingsGroup>().ToList();
                return patch2.PatchNumber == 2 && groups.Count == 1 && groups[0] is LocalOnlineLookupSettings;
            });
        }

        private static bool precision(float a, float b) => System.Math.Abs(a - b) < 0.01f;
    }
}
