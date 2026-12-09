// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Play.HUD;
using osu.Game.Skinning;

namespace osu.Game.Tests.Visual.Gameplay
{
    /// <summary>
    /// Patchsu 0003: verifies that <see cref="ArgonLiveStarRating"/> and <see cref="LegacyLiveStarRating"/>
    /// appear in their own "Interface Improvements" skin editor section (not in "Components" or default layouts),
    /// and that 0004's "Pause reduction patch" section still works alongside it when 0004 is applied.
    /// </summary>
    public partial class TestSceneSkinEditorInterfaceImprovementsGroup : PlayerTestScene
    {
        private SkinEditor skinEditor = null!;

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Cached]
        public readonly EditorClipboard Clipboard = new EditorClipboard();

        protected override bool Autoplay => true;

        protected override Ruleset CreatePlayerRuleset() => new OsuRuleset();

        [Resolved]
        private SkinManager skins { get; set; } = null!;

        [SetUpSteps]
        public override void SetUpSteps()
        {
            base.SetUpSteps();

            AddStep("reset skin", () => skins.CurrentSkinInfo.SetDefault());
            AddUntilStep("wait for hud load", () => Player.ChildrenOfType<SkinnableContainer>().All(c => c.ComponentsLoaded));

            AddStep("load skin editor", () =>
            {
                if (skinEditor.IsNotNull())
                    skinEditor.Expire();

                Player.ScaleTo(0.4f);
                LoadComponentAsync(skinEditor = new SkinEditor(Player), Add);
            });
            AddUntilStep("wait for loaded", () => skinEditor.IsLoaded);
        }

        private SkinComponentToolbox[] toolboxes => skinEditor.ChildrenOfType<SkinComponentToolbox>().ToArray();

        private static string getHeaderKey(SkinComponentToolbox toolbox)
            => string.Concat(toolbox.ChildrenOfType<SectionHeader>()
                                    .SelectMany(h => h.ChildrenOfType<SpriteText>())
                                    .Select(s => s.Text.ToString()))
                     .Replace(@" ", string.Empty);

        private static bool isInterfaceGroup(SkinComponentToolbox t) => getHeaderKey(t) == @"InterfaceImprovements";
        private static bool isPauseGroup(SkinComponentToolbox t) => getHeaderKey(t) == @"Pausereductionpatch";

        [Test]
        public void TestInterfaceImprovementsSectionContainsLiveStarRating()
        {
            AddUntilStep("interface improvements section exists", () => toolboxes.Count(isInterfaceGroup), () => Is.EqualTo(1));
            AddUntilStep("argon live SR listed in it", () => toolboxes.Single(isInterfaceGroup).ChildrenOfType<ArgonLiveStarRating>().Count(), () => Is.EqualTo(1));
            AddUntilStep("legacy live SR listed in it", () => toolboxes.Single(isInterfaceGroup).ChildrenOfType<LegacyLiveStarRating>().Count(), () => Is.EqualTo(1));
            AddAssert("section is visible", () => toolboxes.Single(isInterfaceGroup).IsPresent);
            AddAssert("not listed in other sections", () => toolboxes.Where(t => !isInterfaceGroup(t)).Sum(t => t.ChildrenOfType<LiveStarRating>().Count()), () => Is.EqualTo(0));
            AddAssert("not in default HUD layout", () => Player.ChildrenOfType<LiveStarRating>().Count(), () => Is.EqualTo(0));
            AddAssert("regular components still listed", () => toolboxes.Where(t => !isInterfaceGroup(t) && !isPauseGroup(t)).Sum(t => t.ChildrenOfType<SkinComponentToolbox.ToolboxComponentButton>().Count()), () => Is.GreaterThan(5));

            Type? pauseCounterType = typeof(SkinEditor).Assembly.GetType(@"osu.Game.Skinning.Components.PauseCountCounter");

            if (pauseCounterType != null)
            {
                AddUntilStep("0004 pause section still exists", () => toolboxes.Count(isPauseGroup), () => Is.EqualTo(1));
                AddAssert("0004 pause section is visible", () => toolboxes.Single(isPauseGroup).IsPresent);
                AddUntilStep("pause counter listed in 0004 section", () =>
                    toolboxes.Single(isPauseGroup).ChildrenOfType<Drawable>().Count(d => d.GetType() == pauseCounterType), () => Is.EqualTo(1));
                AddAssert("pause counter not in interface improvements section", () =>
                    toolboxes.Single(isInterfaceGroup).ChildrenOfType<Drawable>().Count(d => d.GetType() == pauseCounterType), () => Is.EqualTo(0));
            }
        }
    }
}
