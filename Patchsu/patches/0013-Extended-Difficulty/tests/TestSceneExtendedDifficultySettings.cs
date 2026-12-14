// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Edit.Setup;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Screens.Edit;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Tests.Visual.UserInterface
{
    public partial class TestSceneExtendedDifficultySettings : OsuTestScene
    {
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Aquamarine);

        [Test]
        public void TestDifficultyAdjustExtremeLimitsUI()
        {
            OsuModDifficultyAdjust mod = null;

            AddStep("create DA controls", () =>
            {
                mod = new OsuModDifficultyAdjust();

                Child = new Container
                {
                    Size = new Vector2(320, 420),
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            Colour = Color4.Black,
                            RelativeSizeAxes = Axes.Both,
                        },
                        new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            ChildrenEnumerable = mod.CreateSettingsControls(),
                        },
                    }
                };
            });

            AddStep("enable Extreme Limits", () => mod.ExtremeLimits.Value = true);
            AddStep("set sliders to max", () =>
            {
                foreach (var slider in this.ChildrenOfType<RoundedSliderBar<float>>())
                    slider.Current.Value = 99f;
            });

            AddAssert("CS at 12.0", () => mod.CircleSize.Value == 12.0f);
            AddAssert("AR at 12.9", () => mod.ApproachRate.Value == 12.9f);
            AddAssert("OD at 19.9", () => mod.OverallDifficulty.Value == 19.9f);
            AddAssert("HP at 63.3", () => mod.DrainRate.Value == 63.3f);
            AddAssert("AR tooltip shows 15 ms", () =>
                this.ChildrenOfType<RoundedSliderBar<float>>()
                    .Any(s => s.TooltipText.ToString().Contains("15 ms")));

            AddStep("enable Extended Limits then disable Extreme Limits", () =>
            {
                mod.ExtendedLimits.Value = true;
                mod.ExtremeLimits.Value = false;
            });
            AddAssert("values clamped back to 11", () =>
                mod.CircleSize.Value == 11f && mod.ApproachRate.Value == 11f && mod.OverallDifficulty.Value == 11f && mod.DrainRate.Value == 11f);

            AddStep("disable Extended Limits", () => mod.ExtendedLimits.Value = false);
            AddAssert("values clamped back to 10", () =>
                mod.CircleSize.Value == 10f && mod.ApproachRate.Value == 10f && mod.OverallDifficulty.Value == 10f && mod.DrainRate.Value == 10f);
        }

        [Test]
        public void TestEditorDifficultySectionExtendedLimitsUI()
        {
            EditorBeatmap editorBeatmap = null;
            OsuDifficultySection section = null;

            AddStep("create editor section for extended beatmap", () =>
            {
                var beatmap = new Beatmap
                {
                    BeatmapInfo =
                    {
                        Ruleset = new OsuRuleset().RulesetInfo,
                    },
                    Difficulty = new BeatmapDifficulty
                    {
                        CircleSize = 12.0f,
                        DrainRate = 25.0f,
                        ApproachRate = 12.9f,
                        OverallDifficulty = 13.1f,
                    },
                };

                editorBeatmap = new EditorBeatmap(beatmap);

                Child = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (System.Type, object)[] { (typeof(EditorBeatmap), editorBeatmap) },
                    Child = new Container
                    {
                        Width = 500,
                        AutoSizeAxes = Axes.Y,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Child = section = new OsuDifficultySection(),
                    }
                };
            });

            AddAssert("extended checkbox auto-enabled", () => section.ChildrenOfType<FormCheckBox>().Single().Current.Value);
            AddAssert("extended difficulty values preserved", () =>
                editorBeatmap.Difficulty.CircleSize == 12.0f
                && editorBeatmap.Difficulty.DrainRate == 25.0f
                && editorBeatmap.Difficulty.ApproachRate == 12.9f
                && editorBeatmap.Difficulty.OverallDifficulty == 13.1f);

            AddStep("uncheck extended limits", () => section.ChildrenOfType<FormCheckBox>().Single().Current.Value = false);
            AddAssert("difficulty clamped back to 10", () =>
                editorBeatmap.Difficulty.CircleSize == 10f
                && editorBeatmap.Difficulty.DrainRate == 10f
                && editorBeatmap.Difficulty.ApproachRate == 10f
                && editorBeatmap.Difficulty.OverallDifficulty == 10f);
            AddAssert("default ticks follow the 0-10 range", () => defaultTicksMatchRange(section));

            AddStep("check extended limits", () => section.ChildrenOfType<FormCheckBox>().Single().Current.Value = true);
            AddAssert("default ticks follow the extended range", () => defaultTicksMatchRange(section));
        }

        // FormSliderBar's default tick has to move when "Extended limits" changes the range.
        private static bool defaultTicksMatchRange(Drawable root) => root.ChildrenOfType<FormSliderBar<float>>().All(slider =>
        {
            var number = (BindableNumber<float>)slider.Current;
            var inner = slider.ChildrenOfType<FormSliderBar<float>.InnerSlider>().Single();
            var defaultLine = (Drawable)typeof(FormSliderBar<float>.InnerSlider).GetField("defaultLine", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(inner)!;

            return Precision.AlmostEquals(defaultLine.X, (number.Default - number.MinValue) / (number.MaxValue - number.MinValue));
        });
    }
}
