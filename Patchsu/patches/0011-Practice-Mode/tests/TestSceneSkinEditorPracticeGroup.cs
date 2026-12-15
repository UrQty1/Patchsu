// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//Patched for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu test (0011): the Practice loop counters get their own skin editor section.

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
using osu.Game.Screens.Edit;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Play.HUD;
using osu.Game.Skinning;

namespace osu.Game.Tests.Visual.Gameplay
{
    /// <summary>
    /// Patchsu 0011: the Practice loop counters are listed in their own "Practice" section, not under "Components" or in default HUD layouts.
    /// </summary>
    public partial class TestSceneSkinEditorPracticeGroup : PlayerTestScene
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

        // The section header is a text flow (one sprite per word), so compare the joined words of the header only.
        private static bool isPracticeGroup(SkinComponentToolbox t)
            => t.ChildrenOfType<SectionHeader>().Any(h => string.Concat(h.ChildrenOfType<SpriteText>().Select(s => s.Text.ToString())) == @"Practice");

        [Test]
        public void TestPracticeCountersHaveTheirOwnSection()
        {
            AddUntilStep("practice section exists", () => toolboxes.Count(isPracticeGroup), () => Is.EqualTo(1));
            AddUntilStep("argon counter listed in it", () => toolboxes.Single(isPracticeGroup).ChildrenOfType<ArgonPracticeLoopCounter>().Count(), () => Is.EqualTo(1));
            AddUntilStep("legacy counter listed in it", () => toolboxes.Single(isPracticeGroup).ChildrenOfType<LegacyPracticeLoopCounter>().Count(), () => Is.EqualTo(1));
            AddAssert("section is visible", () => toolboxes.Single(isPracticeGroup).IsPresent);
            // The default (argon) skin has no legacy score font, so only the argon preview has a size, like upstream's legacy counters.
            AddUntilStep("argon preview shows content", () => toolboxes.Single(isPracticeGroup).ChildrenOfType<ArgonPracticeLoopCounter>().Single().DrawWidth, () => Is.GreaterThan(0));
            AddAssert("not listed in other sections", () => toolboxes.Where(t => !isPracticeGroup(t)).Sum(t => t.ChildrenOfType<PracticeLoopCounter>().Count()), () => Is.EqualTo(0));
            AddAssert("not in default HUD layout", () => Player.ChildrenOfType<PracticeLoopCounter>().Count(), () => Is.EqualTo(0));
            AddAssert("other components still listed", () => toolboxes.Where(t => !isPracticeGroup(t)).Sum(t => t.ChildrenOfType<SkinComponentToolbox.ToolboxComponentButton>().Count()), () => Is.GreaterThan(5));
        }
    }
}
