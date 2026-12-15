//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu local test (not part of any patch): Shared ModPreviewTooltip hook across 0001a, 0500, 0501, and 0502.
// Copy into osu.Game.Rulesets.Osu.Tests/Mods and run `dotnet test --filter TestSceneModSettingPreviews`.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osu.Game.Overlays.Mods;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Tests.Visual;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    public partial class TestSceneModSettingPreviews : OsuManualInputManagerTestScene
    {
        [Cached]
        private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Green);

        private void showModSettings(Mod mod)
        {
            Child = new FillFlowContainer
            {
                Width = 360,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                ChildrenEnumerable = mod.CreateSettingsControls(),
            };
        }

        [Test]
        public void TestStreamlineSliderHoverAndHighValueCap()
        {
            OsuModHalfStream mod = null!;

            AddStep("create Streamline settings", () => showModSettings(mod = new OsuModHalfStream()));
            AddStep("hover Burst size slider bar", () =>
            {
                var bar = this.ChildrenOfType<OsuSliderBar<int>>().First();
                InputManager.MoveMouseTo(bar);
            });
            AddUntilStep("ModPreviewTooltip visible", () => this.ChildrenOfType<ModPreviewTooltip>().Any(t => t.State.Value == Visibility.Visible));
            AddStep("drag to extreme values (16 / 8)", () =>
            {
                mod.BurstSize.Value = 16;
                mod.BeatSkips.Value = 8;
            });
            AddUntilStep("tooltip shows 16 kept", () => this.ChildrenOfType<ModPreviewTooltip>()
                                                            .Where(t => t.State.Value == Visibility.Visible)
                                                            .SelectMany(t => t.ChildrenOfType<SpriteText>())
                                                            .Any(s => s.Text.ToString() == "16 kept"));
            AddAssert("all circles stay inside 320px width", () =>
            {
                var content = mod.CreateSettingPreview(mod.BurstSize)!;
                var skipContent = mod.CreateSettingPreview(mod.BeatSkips)!;
                return content.Circles.All(c => c.Position.X + c.Size / 2f <= content.ContentWidth)
                       && content.Brackets.All(b => b.X2 <= content.ContentWidth)
                       && skipContent.Circles.All(c => c.Position.X + c.Size / 2f <= skipContent.ContentWidth)
                       && skipContent.Brackets.All(b => b.X2 <= skipContent.ContentWidth);
            });
        }

        [Test]
        public void TestDecoyCirclesLiveNumberAndMatchSnap()
        {
            OsuModDecoyCircles mod = null!;

            AddStep("create Decoy settings", () =>
            {
                mod = new OsuModDecoyCircles();
                mod.Marking.Value = osu.Game.Rulesets.Osu.Objects.DecoyCircleMarking.ComboNumber;
                mod.DecoyNumber.Value = 4;
                showModSettings(mod);
            });
            AddStep("hover Decoy number slider", () =>
            {
                var bar = this.ChildrenOfType<OsuSliderBar<int>>().Last();
                InputManager.MoveMouseTo(bar);
            });
            AddUntilStep("tooltip shows 4", () => this.ChildrenOfType<ModPreviewTooltip>()
                                                      .Where(t => t.State.Value == Visibility.Visible)
                                                      .SelectMany(t => t.ChildrenOfType<SpriteText>())
                                                      .Any(s => s.Text.ToString() == "4"));
            AddStep("enable MatchComboNumber", () => mod.MatchComboNumber.Value = true);
            AddUntilStep("tooltip snaps to match note 2", () =>
            {
                var content = mod.CreateSettingPreview(mod.Marking)!;
                return content.Circles.Any(c => c.Style == PreviewCircleStyle.DecoyNumber && c.Text == "2")
                       && content.Description.Contains("Matches the active circle's combo number");
            });
        }

        [Test]
        public void TestMafhamNotActiveAndFirstLabel()
        {
            OsuModMafham mod = null!;

            AddStep("create Mafham settings", () =>
            {
                mod = new OsuModMafham();
                mod.FarObjectBrightness.Value = 0.35f;
                showModSettings(mod);
            });
            AddStep("hover Not active brightness slider", () => InputManager.MoveMouseTo(this.ChildrenOfType<OsuSliderBar<float>>().Single()));
            AddUntilStep("tooltip shows Not active and Next", () =>
            {
                var texts = this.ChildrenOfType<ModPreviewTooltip>()
                                .Where(t => t.State.Value == Visibility.Visible)
                                .SelectMany(t => t.ChildrenOfType<SpriteText>())
                                .Select(s => s.Text.ToString())
                                .ToArray();
                return texts.Contains("Not active brightness") && texts.Contains("Not active") && texts.Contains("Next");
            });
            AddStep("enable FirstObjectApproachCircle", () => mod.FirstObjectApproachCircle.Value = true);
            AddUntilStep("label switches to First", () =>
                this.ChildrenOfType<ModPreviewTooltip>()
                    .Where(t => t.State.Value == Visibility.Visible)
                    .SelectMany(t => t.ChildrenOfType<SpriteText>())
                    .Any(s => s.Text.ToString() == "First"));
            AddStep("hover AfterBreakApproachCircle (no custom preview)", () =>
            {
                var cb = this.ChildrenOfType<SettingsCheckbox>().First(c => c.LabelText.ToString() == "Approach circle after breaks");
                InputManager.MoveMouseTo(cb);
            });
            AddAssert("returns null custom tooltip content", () =>
            {
                var cb = this.ChildrenOfType<SettingsCheckbox>().First(c => c.LabelText.ToString() == "Approach circle after breaks");
                return ((IHasCustomTooltip)cb).TooltipContent == null;
            });
        }

        [Test]
        public void TestDisposingModSettingChangeTrackerKeepsBindingsAndLiveTooltips()
        {
            OsuModRandomV2 rdv2 = null!;
            OsuModHalfStream streamline = null!;
            OsuModMafham mafham = null!;
            ModCustomisationPanel panel = null!;

            AddStep("open ModCustomisationPanel with RDV2, Streamline, and Mafham", () =>
            {
                rdv2 = new OsuModRandomV2();
                streamline = new OsuModHalfStream();
                mafham = new OsuModMafham();

                Child = panel = new ModCustomisationPanel
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Width = 360,
                    RelativeSizeAxes = Axes.Y,
                };
                panel.SelectedMods.Value = new Mod[] { rdv2, streamline, mafham };
                panel.Enabled.Value = true;
                panel.Show();
                Schedule(() =>
                {
                    panel.ExpandedState.Value = ModCustomisationPanel.ModCustomisationPanelState.ExpandedByMod;
                    panel.FinishTransforms(true);
                });
            });

            AddUntilStep("wait for jump spacing slider loaded", () =>
            {
                var s = this.ChildrenOfType<OsuModRandomV2.JumpSpacingSetting>().FirstOrDefault(x => x.GetType() == typeof(OsuModRandomV2.JumpSpacingSetting));
                var b = s?.ChildrenOfType<OsuSliderBar<float>>().FirstOrDefault();
                return b != null && b.IsLoaded && b.ScreenSpaceDrawQuad.Height > 5;
            });

            AddStep("create and dispose ModSettingChangeTracker (simulating beatmap/profile/footer refresh)", () =>
            {
                using var tracker = new ModSettingChangeTracker(new Mod[] { rdv2, streamline, mafham });
            });

            AddStep("hover and drag RDV2 Jump spacing to max", () =>
            {
                var setting = this.ChildrenOfType<OsuModRandomV2.JumpSpacingSetting>().First(x => x.GetType() == typeof(OsuModRandomV2.JumpSpacingSetting));
                var bar = setting.ChildrenOfType<OsuSliderBar<float>>().Single();
                var quad = bar.ScreenSpaceDrawQuad;
                InputManager.MoveMouseTo(quad.Centre);
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(new Vector2(quad.TopRight.X - 2, quad.Centre.Y));
            });

            AddUntilStep("RDV2 master bindable and tooltip both reach 2.0x", () =>
            {
                if (rdv2.AimDistanceMultiplier.Value < 1.99f)
                    return false;

                var texts = this.ChildrenOfType<ModPreviewTooltip>()
                    .Where(t => t.State.Value == Visibility.Visible)
                    .SelectMany(t => t.ChildrenOfType<SpriteText>())
                    .Select(s => s.Text.ToString())
                    .ToArray();
                return texts.Contains("2.0×");
            });

            AddStep("release mouse", () => InputManager.ReleaseButton(MouseButton.Left));

            AddStep("verify Angle, Streamline, and Mafham bindings survived tracker disposal", () =>
            {
                var angleSetting = this.ChildrenOfType<OsuModRandomV2.AngleStyleSetting>().Single();
                angleSetting.Current.Value = OsuModRandomV2.AngleEnum.Ninety;
                Assert.That(rdv2.Angle.Value, Is.EqualTo(OsuModRandomV2.AngleEnum.Ninety));

                var burstSetting = this.ChildrenOfType<SettingsItem<int>>().First(s => s.LabelText.ToString() == "Burst size");
                burstSetting.Current.Value = 8;
                Assert.That(streamline.BurstSize.Value, Is.EqualTo(8));
                Assert.That(((ModPreviewContent)((IHasCustomTooltip)burstSetting).TooltipContent!).HeaderValue, Is.EqualTo("8"));

                var brightSetting = this.ChildrenOfType<SettingsItem<float>>().First(s => s.LabelText.ToString() == "Not active brightness");
                brightSetting.Current.Value = 0.2f;
                Assert.That(mafham.FarObjectBrightness.Value, Is.EqualTo(0.2f).Within(0.001f));
                Assert.That(((ModPreviewContent)((IHasCustomTooltip)brightSetting).TooltipContent!).HeaderValue, Is.EqualTo("20%"));
            });
        }

        [Test]
        public void TestStreamlineAutoReflectsSelectedBeatmap()
        {
            OsuModHalfStream mod = null!;

            static OsuBeatmap makeBurstMap(params int[] runs)
            {
                var beatmap = new OsuBeatmap();
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
                var objects = new List<OsuHitObject>();
                double time = 0;
                foreach (int run in runs)
                {
                    for (int i = 0; i < run; i++)
                        objects.Add(new HitCircle { StartTime = time + i * 125 });
                    time += run * 125 + 1000;
                }

                beatmap.HitObjects = objects;
                return beatmap;
            }

            AddStep("select map with 4-note bursts", () => Beatmap.Value = CreateWorkingBeatmap(makeBurstMap(4, 16)));
            AddStep("create Streamline settings on Auto", () => showModSettings(mod = new OsuModHalfStream()));
            AddStep("hover Burst size slider", () => InputManager.MoveMouseTo(this.ChildrenOfType<OsuSliderBar<int>>().First()));
            AddUntilStep("tooltip shows Auto (4)", () => this.ChildrenOfType<ModPreviewTooltip>()
                                                             .Where(t => t.State.Value == Visibility.Visible)
                                                             .SelectMany(t => t.ChildrenOfType<SpriteText>())
                                                             .Select(s => s.Text.ToString())
                                                             .Contains("Auto (4)"));
            AddAssert("diagram shows 4 kept", () =>
            {
                var burstSetting = this.ChildrenOfType<SettingsItem<int>>().First(s => s.LabelText.ToString() == "Burst size");
                var content = (ModPreviewContent)((IHasCustomTooltip)burstSetting).TooltipContent!;
                return content.HeaderValue == "Auto (4)" && content.Brackets.Any(b => b.Label == "4 kept");
            });

            AddStep("switch to map with 5-note bursts", () => Beatmap.Value = CreateWorkingBeatmap(makeBurstMap(5, 5, 16)));
            AddUntilStep("tooltip updates to Auto (5)", () => this.ChildrenOfType<ModPreviewTooltip>()
                                                                  .Where(t => t.State.Value == Visibility.Visible)
                                                                  .SelectMany(t => t.ChildrenOfType<SpriteText>())
                                                                  .Select(s => s.Text.ToString())
                                                                  .Contains("Auto (5)"));

            AddStep("switch to map with no short bursts", () => Beatmap.Value = CreateWorkingBeatmap(makeBurstMap(16)));
            AddUntilStep("tooltip falls back to Auto (3)", () => this.ChildrenOfType<ModPreviewTooltip>()
                                                                     .Where(t => t.State.Value == Visibility.Visible)
                                                                     .SelectMany(t => t.ChildrenOfType<SpriteText>())
                                                                     .Select(s => s.Text.ToString())
                                                                     .Contains("Auto (3)"));
        }
    }
}
