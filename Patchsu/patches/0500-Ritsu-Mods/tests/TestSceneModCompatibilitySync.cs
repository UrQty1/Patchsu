//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu local test (not part of any patch): tooltip filtering, ModPresetPanel & ModSelectOverlay symmetric incompatibility.
// Copy into osu.Game.Rulesets.Osu.Tests/Mods and run `dotnet test --filter TestSceneModCompatibilitySync`.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Testing;
using osu.Game.Database;
using osu.Game.Overlays;
using osu.Game.Overlays.Mods;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Screens.Play.HUD;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    public partial class TestSceneModCompatibilitySync : OsuTestScene
    {
        [Cached]
        private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Green);

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("reset ruleset and mods", () =>
            {
                Ruleset.Value = new OsuRuleset().RulesetInfo;
                SelectedMods.SetDefault();
            });
        }

        [Test]
        public void TestTooltipShowsOneWayIncompatibilitiesAndHidesUnplayableSystemMods()
        {
            IncompatibilityDisplayingModPanel panel = null!;
            ITooltip<Mod> tooltip = null!;
            ModDisplay modDisplay = null!;

            AddStep("create mod panel in scene", () =>
            {
                Child = panel = new IncompatibilityDisplayingModPanel(new OsuModHidden())
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Width = 0.5f,
                };
            });

            AddStep("create tooltip from loaded panel", () =>
            {
                tooltip = panel.GetCustomTooltip();
                var tooltipDrawable = (Drawable)tooltip;
                Child = tooltipDrawable;
                modDisplay = tooltipDrawable.ChildrenOfType<ModDisplay>().Single();
            });

            AddStep("inspect Hidden tooltip", () => tooltip.SetContent(new OsuModHidden()));
            AddAssert("Hidden tooltip includes Mafham via two-way lookup",
                () => modDisplay.Current.Value.Any(m => m is OsuModMafham));

            AddStep("inspect Sudden Death tooltip", () => tooltip.SetContent(new OsuModSuddenDeath()));
            AddAssert("Sudden Death tooltip includes Miss Challenge",
                () => modDisplay.Current.Value.Any(m => m is OsuModMissChallenge));

            AddStep("inspect Random V2 tooltip", () => tooltip.SetContent(new OsuModRandomV2()));
            AddAssert("Random V2 tooltip shows playable conflicts and hides PMR/ECH/SWG/SV2", () =>
            {
                var mods = modDisplay.Current.Value;
                var acronyms = mods.Select(m => m.Acronym).ToHashSet();

                return acronyms.Contains("TP")
                       && acronyms.Contains("SA")
                       && acronyms.Contains("SP")
                       && !acronyms.Contains("PMR")
                       && !acronyms.Contains("ECH")
                       && !acronyms.Contains("SWG")
                       && !acronyms.Contains("SV2")
                       && mods.All(m => m.HasImplementation && (m.Type != ModType.System || m.UserPlayable));
            });

            AddStep("inspect Touch Device tooltip", () => tooltip.SetContent(new OsuModTouchDevice()));
            AddAssert("Touch Device tooltip includes Bloom via two-way lookup",
                () => modDisplay.Current.Value.Any(m => m is OsuModBloom));

            AddStep("inspect Autopilot tooltip", () => tooltip.SetContent(new OsuModAutopilot()));
            AddAssert("Autopilot tooltip keeps playable Touch Device and Autoplay", () =>
            {
                var acronyms = modDisplay.Current.Value.Select(m => m.Acronym).ToHashSet();
                return acronyms.Contains("TD") && acronyms.Contains("AT");
            });
        }

        [Test]
        public void TestModPresetDropsOneWayConflictingSystemMod()
        {
            ModPresetPanel panel = null!;

            AddStep("create Bloom preset panel", () =>
            {
                Child = panel = new ModPresetPanel(new ModPreset
                {
                    Name = "Bloom preset",
                    Description = "Drops one-way conflicting TD system mod",
                    Mods = new Mod[] { new OsuModBloom() },
                    Ruleset = new OsuRuleset().RulesetInfo,
                }.ToLiveUnmanaged())
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Width = 0.5f,
                };
            });

            AddStep("select Touch Device system mod",
                () => SelectedMods.Value = new Mod[] { new OsuModTouchDevice() });

            AddStep("activate preset", () => panel.TriggerClick());
            AddAssert("one-way conflicting Touch Device is dropped",
                () => SelectedMods.Value.Count == 1 && SelectedMods.Value[0] is OsuModBloom);
        }

        [Test]
        public void TestUserModSelectOverlaySwapsBothWays()
        {
            UserModSelectOverlay overlay = null!;

            AddStep("open user mod select overlay", () =>
            {
                Child = overlay = new UserModSelectOverlay
                {
                    RelativeSizeAxes = Axes.Both,
                    SelectedMods = { BindTarget = SelectedMods },
                };
                overlay.Show();
            });

            AddUntilStep("wait for Mafham and Hidden panels", () =>
                overlay.ChildrenOfType<ModPanel>().Any(p => p.Mod is OsuModHidden)
                && overlay.ChildrenOfType<ModPanel>().Any(p => p.Mod is OsuModMafham));

            AddStep("click Hidden then Mafham", () =>
            {
                overlay.ChildrenOfType<ModPanel>().First(p => p.Mod is OsuModHidden).TriggerClick();
                overlay.ChildrenOfType<ModPanel>().First(p => p.Mod is OsuModMafham).TriggerClick();
            });
            AddAssert("Mafham replaced Hidden",
                () => SelectedMods.Value.Select(m => m.GetType()).ToArray(),
                () => Is.EquivalentTo(new[] { typeof(OsuModMafham) }));

            AddStep("click Hidden while Mafham is active", () =>
                overlay.ChildrenOfType<ModPanel>().First(p => p.Mod is OsuModHidden).TriggerClick());
            AddAssert("Hidden replaced Mafham",
                () => SelectedMods.Value.Select(m => m.GetType()).ToArray(),
                () => Is.EquivalentTo(new[] { typeof(OsuModHidden) }));
        }
    }
}
