//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0001a local test (not part of the patch): ModSettingChangeTracker watches bindables directly
// without constructing SettingsItem controls, and ModCustomisationPanel reuses existing sections when other mods toggle.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Overlays;
using osu.Game.Overlays.Mods;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Tests.Visual;

namespace osu.Game.Tests.Visual.UserInterface
{
    [HeadlessTest]
    public partial class TestSceneModPanelSectionReuseAndTracker : OsuTestScene
    {
        [Cached]
        private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Green);

        [Test]
        public void TestModSettingChangeTrackerTracksValuesWithoutBuildingControls()
        {
            var mod = new CountingSettingsMod();
            int changes = 0;

            using (var tracker = new ModSettingChangeTracker(new Mod[] { mod }))
            {
                tracker.SettingChanged += _ => changes++;

                Assert.That(CountingSettingControl.InstancesCreated, Is.EqualTo(0), "ModSettingChangeTracker must not construct UI controls.");

                mod.Flag.Value = true;
                mod.Count.Value = 5;
                mod.Mode.Value = CountingMode.Second;
                Assert.That(changes, Is.EqualTo(3));
            }

            // After disposal, changes must not fire the tracker.
            mod.Flag.Value = false;
            Assert.That(changes, Is.EqualTo(3));
        }

        [Test]
        public void TestModCustomisationPanelReusesUnchangedSectionsAndKeepsOrder()
        {
            ModCustomisationPanel panel = null!;
            var dt = new OsuModDoubleTime();
            var hd = new OsuModHidden();
            var df = new OsuModDeflate();
            ModCustomisationSection hdSectionBefore = null!;
            ModCustomisationSection dfSectionBefore = null!;

            AddStep("create panel with DT, HD, DF", () =>
            {
                Child = panel = new ModCustomisationPanel
                {
                    SelectedMods = { Value = new Mod[] { dt, hd, df } },
                };
            });
            AddWaitStep("load", 2);

            AddStep("remember HD and DF sections", () =>
            {
                var sections = panel.ChildrenOfType<ModCustomisationSection>().ToList();
                Assert.That(sections.Select(s => s.Mod), Is.EqualTo(new Mod[] { dt, hd, df }));
                hdSectionBefore = sections[1];
                dfSectionBefore = sections[2];
            });

            AddStep("replace DT with NC while keeping HD and DF", () =>
            {
                var nc = new OsuModNightcore();
                panel.SelectedMods.Value = new Mod[] { nc, hd, df };
            });
            AddWaitStep("layout", 2);

            AddAssert("HD and DF sections reused in exact order NC, HD, DF", () =>
            {
                var sections = panel.ChildrenOfType<ModCustomisationSection>().ToList();
                return sections.Count == 3
                       && sections[0].Mod is OsuModNightcore
                       && ReferenceEquals(sections[1], hdSectionBefore)
                       && ReferenceEquals(sections[2], dfSectionBefore);
            });
        }

        private enum CountingMode
        {
            First,
            Second,
        }

        private class CountingSettingsMod : Mod
        {
            public override string Name => "Counting";
            public override string Acronym => "CT";
            public override LocalisableString Description => "Test";

            [SettingSource("Flag", SettingControlType = typeof(CountingSettingControl))]
            public BindableBool Flag { get; } = new BindableBool();

            [SettingSource("Count")]
            public BindableInt Count { get; } = new BindableInt();

            [SettingSource("Mode")]
            public Bindable<CountingMode> Mode { get; } = new Bindable<CountingMode>();
        }

        public partial class CountingSettingControl : SettingsCheckbox
        {
            public static int InstancesCreated;

            public CountingSettingControl()
            {
                InstancesCreated++;
            }
        }
    }
}
