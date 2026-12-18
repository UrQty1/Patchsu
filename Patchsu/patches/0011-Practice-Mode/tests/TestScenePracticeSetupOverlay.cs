//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Framework.Testing;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.LocalProfiles;
using osu.Game.Models;
using osu.Game.Online.API;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Practice;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Judgements;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.Ranking.Expanded.Accuracy;
using osu.Game.Screens.Select;
using osu.Game.Skinning;
using osu.Game.Tests.Beatmaps;
using osu.Game.Tests.Visual;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.SongSelect
{
    public partial class TestScenePracticeSetupOverlay : OsuManualInputManagerTestScene
    {
        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        [Resolved]
        private RulesetStore rulesetStore { get; set; } = null!;

        [Resolved]
        private MusicController musicController { get; set; } = null!;

        private PracticeSetupOverlay overlay = null!;
        private ModPractice? launched;

        private static WorkingBeatmap createTimedBeatmap(bool withKiai = false) => new TestWorkingBeatmap(createTimedBeatmapData(withKiai));

        private static Beatmap createTimedBeatmapData(bool withKiai)
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    Ruleset = new OsuRuleset().RulesetInfo,
                    Length = 60_000,
                },
            };

            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            if (withKiai)
            {
                beatmap.ControlPointInfo.Add(10_000, new EffectControlPoint { KiaiMode = true });
                beatmap.ControlPointInfo.Add(20_000, new EffectControlPoint { KiaiMode = false });
                beatmap.ControlPointInfo.Add(35_000, new EffectControlPoint { KiaiMode = true });
                beatmap.ControlPointInfo.Add(48_000, new EffectControlPoint { KiaiMode = false });
            }

            // Populate hit objects every 500 ms across 60 seconds so any sub-range has complete objects and valid strain peaks.
            for (int t = 1000; t <= 59_000; t += 500)
            {
                beatmap.HitObjects.Add(new HitCircle
                {
                    StartTime = t,
                    Position = new Vector2(128 + (t / 500 % 4) * 80, 120 + (t / 1000 % 3) * 60),
                    Samples = { new HitSampleInfo(HitSampleInfo.HIT_NORMAL) },
                });
            }

            return beatmap;
        }

        private void setupOverlay(bool withKiai = false)
        {
            AddStep("create overlay", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                launched = null;
                Child = overlay = new PracticeSetupOverlay
                {
                    StartPracticeRequested = m => launched = m,
                };
            });

            AddStep("show for beatmap", () =>
            {
                overlay.ShowForBeatmap(createTimedBeatmap(withKiai), new OsuModPractice());
            });

            AddUntilStep("overlay visible", () => overlay.State.Value == Visibility.Visible);
            AddUntilStep("difficulty graph loaded", () => overlay.IsDifficultyGraphReady);
            AddUntilStep("async preview loaded and caught up", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);
        }

        private void selectDropdownOption(string label)
        {
            AddStep($"select dropdown '{label}'", () =>
            {
                var dropdown = overlay.ChildrenOfType<FormDropdown<PracticeSetupOverlay.KiaiOption>>().Single();
                dropdown.Current.Value = dropdown.Items.Single(i => i.Label == label);
            });
            AddUntilStep("preview caught up after part select", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);
        }

        private string visibleOutroToggleCaption() =>
            overlay.ChildrenOfType<FormCheckBox>()
                   .Single(c => !c.IsDisabled && c.Caption.ToString() == "Play outro")
                   .Caption.ToString();

        private bool loopFieldsVisible() => ((Drawable)typeof(PracticeSetupOverlay).GetField("loopFields", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(overlay)!).IsPresent;

        private void openLoops()
        {
            AddStep("open loop settings", () =>
            {
                var button = overlay.ChildrenOfType<OsuButton>().Single(b => b.GetType().Name == "LoopSettingsButton");
                InputManager.MoveMouseTo(button);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("loop fields visible", () => loopFieldsVisible());
            AddWaitStep("finish opening", 5);
        }

        private void closeLoops()
        {
            AddStep("close loop settings", () =>
            {
                GetContainingFocusManager()?.ChangeFocus(null);
                InputManager.Key(Key.Escape);
            });
            AddUntilStep("section fields visible", () => overlay.IsPresent && !loopFieldsVisible());
        }

        [Test]
        public void TestLoopSettingsToggle()
        {
            setupOverlay();
            Vector2 previewSize = default;
            Vector2 chevronPosition = default;
            SpriteIcon chevron() => overlay.ChildrenOfType<OsuButton>().Single(b => b.GetType().Name == "LoopSettingsButton")
                                            .ChildrenOfType<SpriteIcon>().Single(i => i.Anchor == Anchor.CentreRight);
            AddStep("record preview and chevron", () =>
            {
                previewSize = overlay.ChildrenOfType<PracticePreviewPlayfield>().Single().DrawSize;
                chevronPosition = chevron().ScreenSpaceDrawQuad.Centre;
            });
            openLoops();
            AddUntilStep("chevron flipped in place", () => chevron().Scale.X < -0.99f);
            AddAssert("unscaled fields and centred chevron", () =>
            {
                var page = (Drawable)typeof(PracticeSetupOverlay).GetField("loopFields", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(overlay)!;
                return page.Scale == Vector2.One && chevron().Rotation == 0
                       && Vector2.Distance(chevron().ScreenSpaceDrawQuad.Centre, chevronPosition) < 0.5f
                       && overlay.ChildrenOfType<PracticePreviewPlayfield>().Single().DrawSize == previewSize;
            });
            AddStep("click the same button again", () =>
            {
                InputManager.MoveMouseTo(overlay.ChildrenOfType<OsuButton>().Single(b => b.GetType().Name == "LoopSettingsButton"));
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("chevron flipped back", () => chevron().Scale.X > 0.99f);
            AddAssert("settings closed and setup stays open", () => overlay.IsPresent && !loopFieldsVisible());
        }

        [Test]
        public void TestLoopSettingsReopen()
        {
            setupOverlay();
            openLoops();
            FormSliderBar<int> strength() => overlay.ChildrenOfType<FormSliderBar<int>>().Single(b => b.Caption.ToString() == "Smoothing strength");
            FormDropdown<PracticeSetupOverlay.StreamSmoothingMode> smoothing() => overlay.ChildrenOfType<FormDropdown<PracticeSetupOverlay.StreamSmoothingMode>>().Single();
            FormDropdown<ModPractice.MirrorMode> mirror() => overlay.ChildrenOfType<FormDropdown<ModPractice.MirrorMode>>().Single();
            AddAssert("mirror off by default", () => mirror().Current.Value == ModPractice.MirrorMode.Off);
            AddStep("enable auto mirror", () => mirror().Current.Value = ModPractice.MirrorMode.Auto);
            AddAssert("mirror independent of smoothing", () => overlay.Parts[0].Mirror == ModPractice.MirrorMode.Auto && !overlay.Parts[0].BlendSeam);
            AddStep("cycle mirrors", () => mirror().Current.Value = ModPractice.MirrorMode.Cycle);
            AddAssert("wrap on original orientation", () => overlay.PreviewLoopCount % 4 == 1);
            AddAssert("transition smoothing caption", () => smoothing().Caption.ToString() == "Transition smoothing");
            AddAssert("strength visible and disabled while smoothing off", () => strength().IsPresent && smoothing().IsPresent && smoothing().Current.Value == PracticeSetupOverlay.StreamSmoothingMode.Off && strength().IsDisabled);
            AddStep("enable smoothing on section start", () => smoothing().Current.Value = PracticeSetupOverlay.StreamSmoothingMode.SectionStart);
            AddAssert("part smoothing on", () => overlay.Parts[0].BlendSeam && !strength().IsDisabled);
            AddStep("custom smoothing", () =>
            {
                strength().Current.Value = 45;
                smoothing().Current.Value = PracticeSetupOverlay.StreamSmoothingMode.Both;
            });
            AddAssert("part options updated", () => overlay.Parts[0].SmoothingStrength == 45 && overlay.Parts[0].AdjustObjects == ModPractice.AdjustmentSide.Both);
            AddStep("disable smoothing", () => smoothing().Current.Value = PracticeSetupOverlay.StreamSmoothingMode.Off);
            AddAssert("strength disabled without losing value", () => !overlay.Parts[0].BlendSeam && strength().IsDisabled && strength().Current.Value == 45 && overlay.Parts[0].AdjustObjects == ModPractice.AdjustmentSide.Both);
            AddStep("enable smoothing", () => smoothing().Current.Value = PracticeSetupOverlay.StreamSmoothingMode.Both);
            commitFormField("Skip last objects", "2");
            closeLoops();
            openLoops();
            AddAssert("values retained", () => mirror().Current.Value == ModPractice.MirrorMode.Cycle && smoothing().Current.Value == PracticeSetupOverlay.StreamSmoothingMode.Both && strength().Current.Value == 45 && fieldText("Skip last objects") == "2");
            closeLoops();
        }

        private void commitFormField(string caption, string text)
        {
            AddStep($"commit {caption} = {text}", () =>
            {
                var field = overlay.ChildrenOfType<FormTextBox>().Single(f => f.Caption.ToString() == caption);
                var tb = field.ChildrenOfType<TextBox>().Single();
                InputManager.MoveMouseTo(tb);
                InputManager.Click(MouseButton.Left);
                tb.Text = text;
                InputManager.Key(Key.Enter);
            });
        }

        [Test]
        public void TestOpenConfigureTargetLengthAndStartPractice()
        {
            setupOverlay();

            AddAssert("initial selection is entire map (1s..59s)", () =>
                Math.Abs(overlay.StartTimeMs - 1_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 59_000) < 0.5);
            AddAssert("initial loops defaults to 1", () => overlay.LoopCount, () => Is.EqualTo(1));
            AddAssert("outro toggle caption is 'Play outro'", () =>
                visibleOutroToggleCaption() == "Play outro");

            commitFormField("Section start", "00:10:000 (1,2,3) -");
            AddAssert("start parsed from editor timestamp", () => overlay.StartTimeMs, () => Is.EqualTo(10_000).Within(0.5));

            commitFormField("Section end", "00:20:000");
            AddAssert("end parsed", () => overlay.EndTimeMs, () => Is.EqualTo(20_000).Within(0.5));

            openLoops();
            commitFormField("Loop count", "2");
            AddAssert("outro toggle remains 'Play outro' with loops=2", () =>
                visibleOutroToggleCaption() == "Play outro");

            commitFormField("Loop count", "1");
            AddAssert("outro toggle remains 'Play outro' with loops=1", () =>
                visibleOutroToggleCaption() == "Play outro");

            commitFormField("Loop count", "5");
            AddAssert("loops updated", () => overlay.LoopCount, () => Is.EqualTo(5));

            AddStep("disable intro and outro", () =>
            {
                var intro = overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play intro");
                var outro = overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play outro");
                intro.Current.Value = false;
                outro.Current.Value = false;
            });

            // 10s section, no intro/outro: target 01:14 (74s -> 7.4 -> closest is 7), target 01:16 (76s -> 7.6 -> closest is 8).
            commitFormField("Target duration", "01:14");
            AddAssert("target length rounds to closest (7 loops)", () => overlay.LoopCount, () => Is.EqualTo(7));

            commitFormField("Target duration", "01:16");
            AddAssert("target length rounds to closest (8 loops)", () => overlay.LoopCount, () => Is.EqualTo(8));

            closeLoops();
            AddStep("click Start practice", () =>
            {
                var startBtn = overlay.ChildrenOfType<RoundedButton>().Single(b => b.Text.ToString() == "Start practice");
                InputManager.MoveMouseTo(startBtn);
                InputManager.Click(MouseButton.Left);
            });

            AddUntilStep("overlay hidden", () => overlay.State.Value == Visibility.Hidden);
            AddAssert("mod received with configured values", () => launched != null
                && launched.StartTime.Value == 10_000
                && launched.EndTime.Value == 20_000
                && launched.LoopCount.Value == 8
                && !launched.PlayIntro.Value
                && !launched.ContinueAfterLoop.Value);

            AddStep("reopen for beatmap", () => overlay.ShowForBeatmap(createTimedBeatmap(), new OsuModPractice()));
            AddUntilStep("overlay visible again", () => overlay.State.Value == Visibility.Visible);
            AddAssert("loops reset to 1 on reopen", () => overlay.LoopCount, () => Is.EqualTo(1));
            AddAssert("reopen shows 'Play outro'", () => visibleOutroToggleCaption() == "Play outro");
        }

        [Test]
        public void TestClickKiaiPillSelectsKiaiRange()
        {
            setupOverlay(withKiai: true);

            AddAssert("initial selection is entire map", () => overlay.StartTimeMs == 1_000 && overlay.EndTimeMs == 59_000);
            AddAssert("dropdown starts at Entire map", () => overlay.SelectedKiaiLabel, () => Is.EqualTo("Entire map"));

            AddStep("click second kiai pill", () =>
            {
                var pills = overlay.ChildrenOfType<PracticeSummaryTimeline.KiaiPillDrawable>()
                    .OrderBy(p => p.X)
                    .ToList();

                Assert.That(pills.Count, Is.EqualTo(2));

                InputManager.MoveMouseTo(pills[1]);
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("second kiai range selected", () => overlay.StartTimeMs, () => Is.EqualTo(35_000).Within(0.5));
            AddAssert("second kiai end selected", () => overlay.EndTimeMs, () => Is.EqualTo(48_000).Within(0.5));
            AddAssert("playhead moved to second kiai start", () => overlay.PreviewTimeMs, () => Is.EqualTo(35_000).Within(0.5));
        }

        [Test]
        public void TestFreeDragUnsnappedAndShiftDragSnapsToDifficultyBar()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            AddAssert("range is first kiai", () => overlay.StartTimeMs == 10_000 && overlay.EndTimeMs == 20_000);

            AddStep("free drag section end edge to ~30.14s", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float totalMs = (float)timeline.TotalLengthMs;
                float midY = timeline.DrawHeight * 0.5f;

                Vector2 startDragPos = timeline.ToScreenSpace(new Vector2((float)(overlay.EndTimeMs / totalMs) * timeline.DrawWidth, midY));
                Vector2 midDragPos = timeline.ToScreenSpace(new Vector2(25_000f / totalMs * timeline.DrawWidth, midY));
                // Pick a target well away from both 300ms difficulty-bar boundaries and 500ms beat boundaries.
                Vector2 targetDragPos = timeline.ToScreenSpace(new Vector2(30_140f / totalMs * timeline.DrawWidth, midY));

                InputManager.MoveMouseTo(startDragPos);
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(midDragPos);
                InputManager.MoveMouseTo(targetDragPos);
                InputManager.ReleaseButton(MouseButton.Left);
            });

            AddAssert("section start unchanged after free drag", () => overlay.StartTimeMs, () => Is.EqualTo(10_000).Within(0.5));
            AddAssert("free drag end moved near target", () => overlay.EndTimeMs, () => Is.InRange(29_500, 30_800));
            AddAssert("playhead did NOT move after end edge drag", () =>
                overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs, () => Is.EqualTo(10_000).Within(1));
            AddAssert("free drag is NOT snapped to difficulty bar boundary", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                double step = timeline.TotalLengthMs / timeline.DifficultyBarCount;
                double remainder = overlay.EndTimeMs % step;
                return Math.Min(remainder, step - remainder);
            }, () => Is.GreaterThan(15));

            // Move playhead away from the end edge so the second edge grab targets the edge cleanly instead of playhead.
            AddStep("seek playhead inside section before Shift-drag", () => overlay.SeekPreviewTo(15_000));

            AddStep("Shift-drag section end edge to ~35.14s", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float totalMs = (float)timeline.TotalLengthMs;
                float midY = timeline.DrawHeight * 0.5f;

                Vector2 startDragPos = timeline.ToScreenSpace(new Vector2((float)(overlay.EndTimeMs / totalMs) * timeline.DrawWidth, midY));
                Vector2 midDragPos = timeline.ToScreenSpace(new Vector2(33_000f / totalMs * timeline.DrawWidth, midY));
                Vector2 targetDragPos = timeline.ToScreenSpace(new Vector2(35_140f / totalMs * timeline.DrawWidth, midY));

                InputManager.PressKey(Key.LShift);
                InputManager.MoveMouseTo(startDragPos);
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(midDragPos);
                InputManager.MoveMouseTo(targetDragPos);
                InputManager.ReleaseButton(MouseButton.Left);
                InputManager.ReleaseKey(Key.LShift);
            });

            AddAssert("Shift-drag end moved near target", () => overlay.EndTimeMs, () => Is.InRange(34_500, 35_800));
            AddAssert("Shift-drag snapped to difficulty bar boundary", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                double step = timeline.TotalLengthMs / timeline.DifficultyBarCount;
                double remainder = overlay.EndTimeMs % step;
                return Math.Min(remainder, step - remainder);
            }, () => Is.LessThan(0.5));
        }

        [Test]
        public void TestPartsDropdownStartsAtEntireMapAndRevertsToCustom()
        {
            setupOverlay(withKiai: true);

            AddAssert("dropdown caption is 'Beatmap parts' and starts at Entire map", () =>
            {
                var dropdown = overlay.ChildrenOfType<FormDropdown<PracticeSetupOverlay.KiaiOption>>().Single();
                var labels = dropdown.Items.Select(i => i.Label).ToArray();
                return dropdown.Caption.ToString() == "Beatmap parts"
                       && !dropdown.Current.Disabled
                       && overlay.SelectedKiaiLabel == "Entire map"
                       && labels.SequenceEqual(new[] { "Entire map", "Kiai 1 · 0:10–0:20", "Kiai 2 · 0:35–0:48", "Custom" });
            });

            selectDropdownOption("Kiai 2 · 0:35–0:48");

            AddAssert("start updated to second kiai", () => overlay.StartTimeMs, () => Is.EqualTo(35_000).Within(0.5));
            AddAssert("end updated to second kiai", () => overlay.EndTimeMs, () => Is.EqualTo(48_000).Within(0.5));
            AddAssert("playhead moved to second kiai start", () => overlay.PreviewTimeMs, () => Is.EqualTo(35_000).Within(0.5));
            AddAssert("dropdown shows Kiai 2", () => overlay.SelectedKiaiLabel, () => Is.EqualTo("Kiai 2 · 0:35–0:48"));

            commitFormField("Section start", "00:36:000");
            AddAssert("manual edit switches dropdown to Custom", () => overlay.SelectedKiaiLabel, () => Is.EqualTo("Custom"));

            commitFormField("Section start", "00:35:000");
            AddAssert("editing back to exact kiai range re-selects Kiai 2", () => overlay.SelectedKiaiLabel, () => Is.EqualTo("Kiai 2 · 0:35–0:48"));

            selectDropdownOption("Entire map");
            AddAssert("selecting Entire map restores full object range", () =>
                Math.Abs(overlay.StartTimeMs - 1_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 59_000) < 0.5);
        }

        [Test]
        public void TestPartsDropdownEnabledWithEntireMapWhenNoKiai()
        {
            setupOverlay(withKiai: false);

            AddAssert("dropdown stays enabled with Entire map and Custom", () =>
            {
                var dropdown = overlay.ChildrenOfType<FormDropdown<PracticeSetupOverlay.KiaiOption>>().Single();
                var labels = dropdown.Items.Select(i => i.Label).ToArray();
                return !dropdown.Current.Disabled
                       && overlay.SelectedKiaiLabel == "Entire map"
                       && labels.SequenceEqual(new[] { "Entire map", "Custom" });
            });
        }

        [Test]
        public void TestCtrlArrowNudgesHitObjectsAndKeepsFocus()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            AddAssert("start is 10_000", () => overlay.StartTimeMs, () => Is.EqualTo(10_000).Within(0.5));

            TextBox? startTb = null;
            TextBox? endTb = null;

            AddStep("focus Section start textbox", () =>
            {
                var startField = overlay.ChildrenOfType<FormTextBox>().Single(f => f.Caption.ToString() == "Section start");
                startTb = startField.ChildrenOfType<TextBox>().Single();
                InputManager.MoveMouseTo(startTb);
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("Section start textbox has focus", () => InputManager.FocusedDrawable == startTb);

            AddStep("press Ctrl+Right in Section start", () =>
            {
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Right);
                InputManager.ReleaseKey(Key.LControl);
            });

            AddAssert("start nudged by one object to 10_500", () => overlay.StartTimeMs, () => Is.EqualTo(10_500).Within(0.5));
            AddAssert("playhead did not move on start nudge", () => overlay.PreviewTimeMs, () => Is.EqualTo(10_000).Within(0.5));
            AddAssert("Section start textbox kept focus", () => InputManager.FocusedDrawable == startTb);
            AddAssert("dropdown switched to Custom after nudge", () => overlay.SelectedKiaiLabel, () => Is.EqualTo("Custom"));

            AddStep("press plain Left arrow in Section start", () => InputManager.Key(Key.Left));
            AddAssert("plain arrow did not change start time or playhead", () =>
                Math.Abs(overlay.StartTimeMs - 10_500) < 0.5 && Math.Abs(overlay.PreviewTimeMs - 10_000) < 0.5);
            AddAssert("Section start still focused", () => InputManager.FocusedDrawable == startTb);

            AddStep("press Ctrl+Left in Section start", () =>
            {
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Left);
                InputManager.ReleaseKey(Key.LControl);
            });

            AddAssert("start nudged back to 10_000 and playhead stayed put", () =>
                Math.Abs(overlay.StartTimeMs - 10_000) < 0.5 && Math.Abs(overlay.PreviewTimeMs - 10_000) < 0.5);

            AddStep("focus Section end textbox and press Ctrl+Right", () =>
            {
                var endField = overlay.ChildrenOfType<FormTextBox>().Single(f => f.Caption.ToString() == "Section end");
                endTb = endField.ChildrenOfType<TextBox>().Single();
                InputManager.MoveMouseTo(endTb);
                InputManager.Click(MouseButton.Left);

                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Right);
                InputManager.ReleaseKey(Key.LControl);
            });

            AddAssert("end nudged by one object to 20_500", () => overlay.EndTimeMs, () => Is.EqualTo(20_500).Within(0.5));
            AddAssert("playhead did not move on end nudge", () => overlay.PreviewTimeMs, () => Is.EqualTo(10_000).Within(0.5));
            AddAssert("Section end textbox kept focus", () => InputManager.FocusedDrawable == endTb);
        }

        [Test]
        public void TestArrowKeysNudgePlayheadByBeatOnlyWhenUnfocused()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            AddAssert("playhead starts at 10_000", () => overlay.PreviewTimeMs, () => Is.EqualTo(10_000).Within(0.5));

            // Beat length in createTimedBeatmap is 500ms.
            AddStep("press Right arrow unfocused", () => InputManager.Key(Key.Right));
            AddAssert("playhead nudged forward by 1 beat (+500ms)", () => overlay.PreviewTimeMs, () => Is.EqualTo(10_500).Within(0.5));

            AddStep("press Left arrow unfocused", () => InputManager.Key(Key.Left));
            AddAssert("playhead nudged back by 1 beat (-500ms)", () => overlay.PreviewTimeMs, () => Is.EqualTo(10_000).Within(0.5));

            AddStep("press Left arrow again into dimmed intro (9_500)", () => InputManager.Key(Key.Left));
            AddAssert("playhead moved into intro to 9_500", () => overlay.PreviewTimeMs, () => Is.EqualTo(9_500).Within(0.5));

            // Focus a textbox and verify arrow keys do NOT move the playhead.
            AddStep("focus Section start textbox and press Right/Left arrows", () =>
            {
                var startField = overlay.ChildrenOfType<FormTextBox>().Single(f => f.Caption.ToString() == "Section start");
                var startTb = startField.ChildrenOfType<TextBox>().Single();
                InputManager.MoveMouseTo(startTb);
                InputManager.Click(MouseButton.Left);
                InputManager.Key(Key.Right);
                InputManager.Key(Key.Left);
            });

            AddAssert("playhead did not move while textbox focused", () => overlay.PreviewTimeMs, () => Is.EqualTo(9_500).Within(0.5));
        }

        [Test]
        public void TestModifierArrowKeysSnapPlayheadWhenUnfocused()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            // Hit objects are every 500ms, so start between two of them.
            AddStep("seek playhead to 10_200", () => overlay.SeekPreviewTo(10_200));

            AddStep("press Ctrl+Right", () => pressWithModifier(Key.LControl, Key.Right));
            AddAssert("playhead on next hit object (10_500)", () => overlay.PreviewTimeMs, () => Is.EqualTo(10_500).Within(0.5));

            AddStep("press Ctrl+Left", () => pressWithModifier(Key.LControl, Key.Left));
            AddAssert("playhead on previous hit object (10_000)", () => overlay.PreviewTimeMs, () => Is.EqualTo(10_000).Within(0.5));

            double viewStart = 0;
            double step = 0;

            AddStep("seek playhead to 10_200 and read bar grid", () =>
            {
                overlay.SeekPreviewTo(10_200);
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                viewStart = timeline.ViewStartMs;
                step = (timeline.ViewEndMs - viewStart) / timeline.DifficultyBarCount;
            });

            AddStep("press Shift+Right", () => pressWithModifier(Key.LShift, Key.Right));
            AddAssert("playhead on next bar edge", () => overlay.PreviewTimeMs, () => Is.EqualTo(barEdge(viewStart, step, 1)).Within(0.5));

            AddStep("press Shift+Right again", () => pressWithModifier(Key.LShift, Key.Right));
            AddAssert("playhead moved one more bar", () => overlay.PreviewTimeMs, () => Is.EqualTo(barEdge(viewStart, step, 2)).Within(0.5));

            AddStep("press Shift+Left", () => pressWithModifier(Key.LShift, Key.Left));
            AddAssert("playhead back one bar", () => overlay.PreviewTimeMs, () => Is.EqualTo(barEdge(viewStart, step, 1)).Within(0.5));
        }

        [TestCase(null)]
        [TestCase(Key.LControl)]
        [TestCase(Key.LShift)]
        public void TestHeldLeftArrowWhilePlayingMovesPlayfieldBack(Key? modifier)
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            AddStep("seek playhead to 18_000", () => overlay.SeekPreviewTo(18_000));
            AddStep("start playback", () => InputManager.Key(Key.Space));
            AddUntilStep("playing and caught up", () => overlay.IsPreviewPlaying && overlay.IsPreviewCaughtUp);

            double startTime = 0;

            AddStep("hold Left", () =>
            {
                startTime = overlay.PreviewTimeMs;
                if (modifier != null)
                    InputManager.PressKey(modifier.Value);
                InputManager.PressKey(Key.Left);
            });

            // Key repeats start after the repeat delay; several beats back means the hold kept stepping.
            AddUntilStep("playhead moved back several beats", () => overlay.PreviewTimeMs < startTime - 2_000);
            AddAssert("still playing", () => overlay.IsPreviewPlaying);
            AddAssert("playfield follows the playhead while held",
                () => overlay.PreviewPlayfieldTimeMs, () => Is.EqualTo(overlay.PreviewTimeMs).Within(100));

            AddStep("release Left", () =>
            {
                InputManager.ReleaseKey(Key.Left);
                if (modifier != null)
                    InputManager.ReleaseKey(modifier.Value);
            });
            AddUntilStep("playfield caught up after release", () => overlay.IsPreviewCaughtUp);
            AddAssert("playback continues", () => overlay.IsPreviewPlaying);
        }

        private static double barEdge(double viewStart, double step, int barsAhead)
            => viewStart + (Math.Floor((10_200 - viewStart) / step) + barsAhead) * step;

        private void pressWithModifier(Key modifier, Key key)
        {
            InputManager.PressKey(modifier);
            InputManager.Key(key);
            InputManager.ReleaseKey(modifier);
        }

        [Test]
        public void TestSectionFieldContextMenuResetAndBringToPlayhead()
        {
            setupOverlay();

            commitFormField("Section start", "00:20:000");
            commitFormField("Section end", "00:40:000");
            AddAssert("section is 20_000-40_000", () => Math.Abs(overlay.StartTimeMs - 20_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 40_000) < 0.5);

            AddStep("seek playhead to 30_000", () => overlay.SeekPreviewTo(30_000));

            string summaryBefore = string.Empty;
            AddStep("store summary", () => summaryBefore = overlay.SummaryText);

            clickSectionMenuItem("Section start", "Bring to playhead");
            AddAssert("start moved to playhead", () => overlay.StartTimeMs, () => Is.EqualTo(30_000).Within(0.5));
            AddAssert("footer updated", () => overlay.SummaryText, () => Is.Not.EqualTo(summaryBefore));
            AddAssert("start box shows new value", () => fieldText("Section start"), () => Is.EqualTo("00:30:000"));

            clickSectionMenuItem("Section start", "Reset");
            AddAssert("start reset to first object", () => overlay.StartTimeMs, () => Is.EqualTo(1_000).Within(0.5));

            AddStep("seek playhead to 50_000", () => overlay.SeekPreviewTo(overlay.MapToPreviewTime(50_000)));
            clickSectionMenuItem("Section end", "Bring to playhead");
            AddAssert("end moved to playhead", () => overlay.EndTimeMs, () => Is.EqualTo(50_000).Within(0.5));

            clickSectionMenuItem("Section end", "Reset");
            AddAssert("end reset to last object", () => overlay.EndTimeMs, () => Is.EqualTo(59_000).Within(0.5));
            AddAssert("dropdown back on entire map", () => overlay.SelectedKiaiLabel, () => Is.EqualTo("Entire map"));
        }

        [Test]
        public void TestSectionFieldContextMenuMoveToSection()
        {
            setupOverlay();

            commitFormField("Section start", "00:20:000");
            commitFormField("Section end", "00:40:000");
            AddAssert("section is 20_000-40_000", () => Math.Abs(overlay.StartTimeMs - 20_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 40_000) < 0.5);

            AddStep("seek playhead to 30_000", () => overlay.SeekPreviewTo(overlay.MapToPreviewTime(30_000)));

            clickSectionMenuItem("Section start", "Move to section");
            AddAssert("playhead at section start", () => overlay.PreviewTimeMs, () => Is.EqualTo(overlay.MapToPreviewTime(20_000)).Within(0.5));
            AddAssert("section unchanged", () => Math.Abs(overlay.StartTimeMs - 20_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 40_000) < 0.5);

            clickSectionMenuItem("Section end", "Move to section");
            AddAssert("playhead at section end", () => overlay.PreviewTimeMs, () => Is.EqualTo(overlay.MapToPreviewTime(40_000)).Within(0.5));
            AddAssert("section unchanged", () => Math.Abs(overlay.StartTimeMs - 20_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 40_000) < 0.5);
        }

        [Test]
        public void TestEndNudgeStopsBetweenBurstAndSlider()
        {
            AddStep("show four circles and a slider", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                Child = overlay = new PracticeSetupOverlay();
                var map = createTimedBeatmapData(false);
                map.ControlPointInfo.Add(60_000, new TimingControlPoint { BeatLength = 261.11365 });
                foreach (int t in new[] { 104481, 104546, 104611, 104677 })
                    map.HitObjects.Add(new HitCircle { StartTime = t, Position = new Vector2(100, 100) });

                map.HitObjects.Add(new Slider
                {
                    StartTime = 104742,
                    Position = new Vector2(150, 100),
                    Path = new osu.Game.Rulesets.Objects.SliderPath(osu.Game.Rulesets.Objects.Types.PathType.LINEAR,
                        new[] { Vector2.Zero, new Vector2((float)(100 * map.Difficulty.SliderMultiplier), 0) }),
                });
                overlay.ShowForBeatmap(new TestWorkingBeatmap(map), new OsuModPractice());
            });
            AddUntilStep("preview loaded", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);
            commitFormField("Section end", "01:44:677");
            AddAssert("before fourth circle", () => overlay.EndTimeMs, () => Is.EqualTo(104677));
            nudgeField("Section end", Key.Right);
            AddAssert("all four circles only", () => overlay.EndTimeMs, () => Is.EqualTo(104742));
            nudgeField("Section end", Key.Right);
            AddAssert("slider included", () => overlay.EndTimeMs, () => Is.EqualTo(105003.114).Within(0.01));
            nudgeField("Section end", Key.Left);
            AddAssert("back to four circles", () => overlay.EndTimeMs, () => Is.EqualTo(104742));
        }

        [Test]
        public void TestCtrlArrowNudgeReachesFirstAndLastObject()
        {
            AddStep("create overlay", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                Child = overlay = new PracticeSetupOverlay();
            });

            AddStep("show beatmap ending in a spinner with a fractional end", () =>
            {
                var beatmap = createTimedBeatmapData(false);
                beatmap.HitObjects.Add(new Spinner { StartTime = 59_500, EndTime = 61_234.6 });
                overlay.ShowForBeatmap(new TestWorkingBeatmap(beatmap), new OsuModPractice());
            });

            AddUntilStep("preview loaded", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            commitFormField("Section start", "00:10:000");
            commitFormField("Section end", "00:58:000");

            for (int i = 0; i < 25; i++)
                nudgeField("Section start", Key.Left);
            AddAssert("start reached first object", () => overlay.StartTimeMs, () => Is.EqualTo(1_000).Within(0.5));

            for (int i = 0; i < 5; i++)
                nudgeField("Section end", Key.Right);
            AddAssert("end reached last object end", () => overlay.EndTimeMs, () => Is.EqualTo(61_234.6).Within(0.01));
        }

        [Test]
        public void TestTimelineEndsAtLastObject()
        {
            setupOverlay();

            AddAssert("timeline length is last object end", () => overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().TotalLengthMs, () => Is.EqualTo(59_000).Within(0.5));

            commitFormField("Section end", "01:30:000");
            AddAssert("typed end clamped to last object", () => overlay.EndTimeMs, () => Is.EqualTo(59_000).Within(0.5));

            commitFormField("Section start", "00:10:000");
            commitFormField("Section end", "00:20:000");
            AddStep("enable outro", () => overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play outro").Current.Value = true);
            AddAssert("outro counts up to last object", () => overlay.SummaryText, () => Does.Contain("0:39 outro"));
        }

        [Test]
        public void TestTimelineWheelZoomPanFollowAndRebin()
        {
            setupOverlay();

            PracticeSummaryTimeline timeline = null!;
            IReadOnlyList<float>? fullBins = null;
            float[] fullBinsCopy = Array.Empty<float>();

            AddStep("get timeline", () =>
            {
                timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                fullBins = timeline.DifficultyBins;
                fullBinsCopy = fullBins!.ToArray();
            });

            AddAssert("starts fully zoomed out", () => !timeline.IsZoomed && timeline.ViewStartMs == 0 && Math.Abs(timeline.ViewEndMs - timeline.TotalLengthMs) < 0.5);

            double anchorMs = 0;

            AddStep("wheel up over 3/4 of the timeline", () =>
            {
                var quad = timeline.ScreenSpaceDrawQuad;
                InputManager.MoveMouseTo(new Vector2(quad.TopLeft.X + quad.Width * 0.75f, quad.Centre.Y));
                anchorMs = timeline.ViewStartMs + 0.75 * (timeline.ViewEndMs - timeline.ViewStartMs);
                InputManager.ScrollVerticalBy(3);
            });

            AddAssert("zoomed in", () => timeline.IsZoomed);
            AddAssert("time under cursor kept", () => timeline.ViewStartMs + 0.75 * (timeline.ViewEndMs - timeline.ViewStartMs), () => Is.EqualTo(anchorMs).Within(1));
            AddAssert("still 150 bars", () => timeline.DifficultyBins!.Count, () => Is.EqualTo(PracticeSetupOverlay.DIFFICULTY_GRAPH_BINS));
            AddAssert("bars re-binned to the visible range", () => !timeline.DifficultyBins!.SequenceEqual(fullBinsCopy));

            AddStep("wheel up a lot", () => InputManager.ScrollVerticalBy(40));
            AddAssert("max zoom is 2 s", () => timeline.ViewEndMs - timeline.ViewStartMs, () => Is.EqualTo(PracticeSummaryTimeline.MIN_VISIBLE_MS).Within(0.5));

            double startBeforePan = 0;
            AddStep("shift+wheel pans", () =>
            {
                startBeforePan = timeline.ViewStartMs;
                InputManager.PressKey(Key.LShift);
                InputManager.ScrollVerticalBy(-2);
                InputManager.ReleaseKey(Key.LShift);
            });
            AddAssert("view moved later by the same span", () =>
                timeline.ViewStartMs > startBeforePan && Math.Abs(timeline.ViewEndMs - timeline.ViewStartMs - PracticeSummaryTimeline.MIN_VISIBLE_MS) < 0.5);

            AddStep("click timeline centre", () =>
            {
                InputManager.MoveMouseTo(timeline.ScreenSpaceDrawQuad.Centre);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("seeked to the zoomed view centre", () => timeline.PlayheadMs, () => Is.EqualTo((timeline.ViewStartMs + timeline.ViewEndMs) / 2).Within(30));

            double viewStartBeforePlay = 0;
            AddStep("play preview", () =>
            {
                viewStartBeforePlay = timeline.ViewStartMs;
                InputManager.MoveMouseTo(overlay.ScreenSpaceDrawQuad.TopLeft + new Vector2(5));
                InputManager.Key(Key.Space);
            });
            AddUntilStep("view follows the playhead", () => timeline.ViewStartMs > viewStartBeforePlay + 500
                                                             && timeline.PlayheadMs >= timeline.ViewStartMs && timeline.PlayheadMs <= timeline.ViewEndMs);
            AddStep("pause preview", () => InputManager.Key(Key.Space));

            AddStep("wheel down a lot", () =>
            {
                InputManager.MoveMouseTo(timeline.ScreenSpaceDrawQuad.Centre);
                InputManager.ScrollVerticalBy(-60);
            });
            AddAssert("back to the whole timeline", () => !timeline.IsZoomed && timeline.ViewStartMs == 0);
            AddAssert("full-range bars restored", () => timeline.DifficultyBins!.SequenceEqual(fullBinsCopy));
        }

        private string fieldText(string caption) =>
            overlay.ChildrenOfType<FormTextBox>().Single(f => f.Caption.ToString() == caption).ChildrenOfType<TextBox>().Single().Text;

        private void nudgeField(string caption, Key key)
        {
            AddStep($"Ctrl+{key} in {caption}", () =>
            {
                var tb = overlay.ChildrenOfType<FormTextBox>().Single(f => f.Caption.ToString() == caption).ChildrenOfType<TextBox>().Single();

                if (InputManager.FocusedDrawable != tb)
                {
                    InputManager.MoveMouseTo(tb);
                    InputManager.Click(MouseButton.Left);
                }

                InputManager.PressKey(Key.LControl);
                InputManager.Key(key);
                InputManager.ReleaseKey(Key.LControl);
            });
        }

        private void clickSectionMenuItem(string caption, string item)
        {
            AddStep($"right-click {caption}", () =>
            {
                var field = overlay.ChildrenOfType<FormTextBox>().Single(f => f.Caption.ToString() == caption);
                InputManager.MoveMouseTo(field);
                InputManager.Click(MouseButton.Right);
            });

            AddUntilStep("context menu open", () => overlay.ChildrenOfType<OsuContextMenu>().Any(m => m.State == MenuState.Open));

            AddStep($"click '{item}'", () =>
            {
                var menuItem = overlay.ChildrenOfType<DrawableOsuMenuItem>().Single(i => i.Item.Text.Value.ToString() == item);
                InputManager.MoveMouseTo(menuItem);
                InputManager.Click(MouseButton.Left);
            });
        }

        [Test]
        public void TestFooterSummaryFormat()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");
            openLoops();
            commitFormField("Loop count", "4");
            closeLoops();

            AddStep("ensure intro and outro enabled", () =>
            {
                overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play intro").Current.Value = true;
                overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play outro").Current.Value = true;
            });

            // Timeline ends at the last object (59s), 10s..20s section, 4 loops -> 0:10 intro + (0:10 × 4) + 0:39 outro = 1:29
            AddAssert("footer format with intro and outro", () => overlay.SummaryText, () => Is.EqualTo("0:10 intro + (0:10 × 4) + 0:39 outro = 1:29"));

            AddStep("turn off intro", () =>
            {
                overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play intro").Current.Value = false;
            });

            AddAssert("footer omits intro when off", () => overlay.SummaryText, () => Is.EqualTo("(0:10 × 4) + 0:39 outro = 1:19"));

            AddStep("apply DT mod", () =>
            {
                SelectedMods.Value = new Mod[] { new OsuModDoubleTime() };
            });

            AddAssert("footer includes rate suffix with DT", () => overlay.SummaryText, () => Is.EqualTo("(0:10 × 4) + 0:39 outro = 1:19 (0:52 at 1.5×)"));

            // Intro and outro shorter than 1 second must be hidden (never show "0:00 intro" or "0:00 outro"), but still count towards the total.
            AddStep("reset mods and enable intro/outro", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play intro").Current.Value = true;
                overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play outro").Current.Value = true;
            });

            commitFormField("Section start", "00:00:820");
            commitFormField("Section end", "00:59:200");
            openLoops();
            commitFormField("Loop count", "1");
            closeLoops();

            AddAssert("footer hides intro and outro shorter than 1s and omits parentheses/x1 when Loops=1", () =>
                !overlay.SummaryText.Contains("intro", StringComparison.OrdinalIgnoreCase)
                && !overlay.SummaryText.Contains("outro", StringComparison.OrdinalIgnoreCase)
                && !overlay.SummaryText.Contains('(')
                && !overlay.SummaryText.Contains("× 1", StringComparison.Ordinal)
                && overlay.SummaryText == "0:58 = 0:59");

            commitFormField("Section start", "00:01:000");
            AddAssert("footer shows intro once >= 1s without parentheses when Loops=1", () =>
                overlay.SummaryText.StartsWith("0:01 intro + ", StringComparison.Ordinal)
                && !overlay.SummaryText.Contains('(')
                && !overlay.SummaryText.Contains("× 1", StringComparison.Ordinal));

            commitFormField("Section end", "00:45:000");
            AddAssert("footer with Loops=1 shows section + outro without parentheses or x1", () =>
                overlay.SummaryText == "0:01 intro + 0:44 + 0:14 outro = 0:59");
        }

        [Test]
        public void TestNoStartWithModsButtonAndModChangeRebuildsOffThread()
        {
            setupOverlay(withKiai: true);

            AddAssert("no 'Start with mods' button exists", () =>
                !overlay.ChildrenOfType<RoundedButton>().Any(b => b.Text.ToString().Contains("mods", StringComparison.OrdinalIgnoreCase))
                && overlay.ChildrenOfType<RoundedButton>().Any(b => b.Text.ToString() == "Start practice"));

            int rebuildsBefore = 0;

            AddStep("equip HR + DT while overlay visible", () =>
            {
                rebuildsBefore = overlay.PreviewRebuildCount;
                SelectedMods.Value = new Mod[] { new OsuModHardRock(), new OsuModDoubleTime() };
            });

            AddUntilStep("mod change rebuilt preview asynchronously and caught up", () =>
                overlay.PreviewRebuildCount > rebuildsBefore && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);
            AddAssert("footer reflects 1.5x rate", () => overlay.SummaryText.Contains("1.5×", StringComparison.Ordinal));
        }

        [Test]
        public void TestChangingFadeInRebuildsPreviewAudio()
        {
            setupOverlay(withKiai: true);
            AddUntilStep("preview loaded", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            int rebuildsBefore = 0;

            openLoops();
            AddStep("set Fade in to Cut", () =>
            {
                rebuildsBefore = overlay.PreviewRebuildCount;
                overlay.ChildrenOfType<FormDropdown<ModPractice.PracticeFadeStyle>>().Single().Current.Value = ModPractice.PracticeFadeStyle.Cut;
            });

            AddAssert("active part fade is Cut", () => overlay.ActiveFadeIn == ModPractice.PracticeFadeStyle.Cut);
            AddUntilStep("preview rebuild count increased", () => overlay.PreviewRebuildCount > rebuildsBefore);
            AddUntilStep("preview rebuilt with the new fade", () =>
            {
                if (!overlay.HasActivePreview)
                    return false;

                var built = (ModPractice.PracticeSection)typeof(PracticeSetupOverlay)
                    .GetField("builtPreviewSection", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overlay)!;
                return built.Parts.Count > 0 && built.Parts[0].FadeIn == ModPractice.PracticeFadeStyle.Cut;
            });
        }

        [Test]
        public void TestHideStopsPreviewPlaybackAndDisposesPreview()
        {
            setupOverlay();

            AddUntilStep("preview ruleset active with autoplay replay", () =>
            {
                var dr = overlay.ChildrenOfType<DrawableRuleset>().FirstOrDefault();
                return overlay.HasActivePreview && dr != null && dr.HasReplayLoaded.Value;
            });
            AddAssert("preview initially paused", () => !overlay.IsPreviewPlaying);

            AddStep("start preview playback via Space", () => InputManager.Key(Key.Space));
            AddAssert("preview is playing", () => overlay.IsPreviewPlaying);

            AddStep("hide overlay", () => overlay.Hide());
            AddUntilStep("overlay hidden", () => overlay.State.Value == Visibility.Hidden);
            AddAssert("preview playback stopped", () => !overlay.IsPreviewPlaying);
            AddAssert("preview ruleset disposed", () => !overlay.HasActivePreview);

            AddWaitStep("advance frames after hide without exception", 5);
            AddAssert("preview stays stopped and disposed", () => !overlay.IsPreviewPlaying && !overlay.HasActivePreview);
        }

        [Test]
        public void TestScrubPlayheadMovesClockWithoutMovingSectionOrRebuilding()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            // Seek playhead to 15s inside the section so scrubbing starts away from the edge.
            AddStep("seek playhead to 15s", () => overlay.SeekPreviewTo(15_000));
            AddUntilStep("preview caught up", () => overlay.IsPreviewCaughtUp);

            int rebuildsBefore = 0;

            AddStep("hover near playhead marker", () =>
            {
                rebuildsBefore = overlay.PreviewRebuildCount;
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float px = (float)(timeline.PlayheadMs / timeline.TotalLengthMs) * timeline.DrawWidth;
                // Hover near the top of the timeline to verify any height on the timeline works.
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(px + 4, 4)));
            });

            AddAssert("playhead shows hover highlight", () => overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().IsPlayheadHovered);

            AddStep("start dragging playhead toward right past section end into outro (28s)", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float totalMs = (float)timeline.TotalLengthMs;
                float startPx = (float)(timeline.PlayheadMs / totalMs) * timeline.DrawWidth;
                float midPx = 17_500f / totalMs * timeline.DrawWidth;
                float beyondEndPx = 28_000f / totalMs * timeline.DrawWidth;

                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(startPx, 4)));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(midPx, 4)));
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(beyondEndPx, 4)));
            });

            AddAssert("scrubbing active and samples muted", () => overlay.IsScrubbing && overlay.IsSamplePlaybackDisabled);
            AddAssert("scrubbing moves freely into outro without moving section", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                double expectedPreview = overlay.MapToPreviewTime(timeline.PlayheadMs);
                return Math.Abs(overlay.StartTimeMs - 10_000) < 0.5
                       && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5
                       && timeline.PlayheadMs >= 27_000 && timeline.PlayheadMs <= 29_000
                       && overlay.PreviewLoopCount > 2
                       && Math.Abs(overlay.PreviewTimeMs - expectedPreview) < 1.0;
            });

            AddStep("drag playhead back to ~12.5s and release", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float targetPx = 12_500f / (float)timeline.TotalLengthMs * timeline.DrawWidth;
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(targetPx, timeline.DrawHeight * 0.5f)));
                InputManager.ReleaseButton(MouseButton.Left);
            });

            AddAssert("scrubbing ended", () => !overlay.IsScrubbing);
            AddAssert("section unchanged after scrub", () =>
                Math.Abs(overlay.StartTimeMs - 10_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5);
            AddAssert("preview clock moved to ~12.5s", () => overlay.PreviewTimeMs, () => Is.InRange(12_000, 13_000));
            AddAssert("no ruleset rebuild occurred while scrubbing", () => overlay.PreviewRebuildCount, () => Is.EqualTo(rebuildsBefore));

            AddStep("start playback and scrub while playing", () =>
            {
                InputManager.Key(Key.Space);
            });

            AddUntilStep("playing and caught up", () => overlay.IsPreviewPlaying && overlay.IsPreviewCaughtUp);
            AddAssert("samples enabled during real-time playback", () => !overlay.IsSamplePlaybackDisabled);

            AddStep("scrub to ~16s while playing", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float totalMs = (float)timeline.TotalLengthMs;
                float curPx = (float)(timeline.PlayheadMs / totalMs) * timeline.DrawWidth;
                float dstPx = 16_000f / totalMs * timeline.DrawWidth;

                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(curPx, timeline.DrawHeight * 0.5f)));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(dstPx, timeline.DrawHeight * 0.5f)));
            });

            AddAssert("samples muted while scrubbing during playback", () => overlay.IsScrubbing && overlay.IsSamplePlaybackDisabled);

            AddStep("release scrub while playing", () => InputManager.ReleaseButton(MouseButton.Left));
            AddAssert("playback continues after scrub release", () => !overlay.IsScrubbing && overlay.IsPreviewPlaying);
            AddUntilStep("caught up and samples re-enabled after scrub release", () => overlay.IsPreviewCaughtUp && !overlay.IsSamplePlaybackDisabled);
            AddAssert("still no ruleset rebuild", () => overlay.PreviewRebuildCount, () => Is.EqualTo(rebuildsBefore));
        }

        [Test]
        public void TestClickAnywhereSeeksAndMapsIntroAndOutro()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            AddStep("plain click inside active kiai section at 13s", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float px = 13_000f / (float)timeline.TotalLengthMs * timeline.DrawWidth;
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(px, timeline.DrawHeight * 0.5f)));
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("click inside active kiai seeks to ~13s", () => overlay.PreviewTimeMs, () => Is.InRange(12_600, 13_400));

            AddStep("plain click outside section in intro (4s)", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float px = 4_000f / (float)timeline.TotalLengthMs * timeline.DrawWidth;
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(px, timeline.DrawHeight * 0.5f)));
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("click in intro moves playhead there without clamping (t < start -> t)", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                return timeline.PlayheadMs >= 3_600 && timeline.PlayheadMs <= 4_400
                       && Math.Abs(overlay.PreviewTimeMs - timeline.PlayheadMs) < 0.5;
            });

            AddStep("plain click outside section in outro (27s, no kiai pill)", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float px = 27_000f / (float)timeline.TotalLengthMs * timeline.DrawWidth;
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(px, timeline.DrawHeight * 0.5f)));
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("click in outro moves playhead there and maps preview time past unrolled loops", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                double expectedPreview = timeline.PlayheadMs + (overlay.PreviewLoopCount - 1) * 10_000;
                return timeline.PlayheadMs >= 26_600 && timeline.PlayheadMs <= 27_400
                       && Math.Abs(overlay.PreviewTimeMs - expectedPreview) < 0.5;
            });
        }

        [Test]
        public void TestSectionMoveAndResizeNeverMovesPlayhead()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            AddAssert("kiai pick puts playhead at start (10s)", () => overlay.PreviewTimeMs, () => Is.EqualTo(10_000).Within(0.5));

            AddStep("seek playhead to 15s", () => overlay.SeekPreviewTo(overlay.MapToPreviewTime(15_000)));
            AddAssert("playhead at 15s", () =>
                overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs, () => Is.EqualTo(15_000).Within(1));

            commitFormField("Section end", "00:24:000");
            AddAssert("end text commit does not move playhead (stays 15s)", () =>
                Math.Abs(overlay.EndTimeMs - 24_000) < 0.5
                && Math.Abs(overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs - 15_000) < 1);

            commitFormField("Section start", "00:12:000");
            AddAssert("start text commit does not move playhead (stays 15s)", () =>
                Math.Abs(overlay.StartTimeMs - 12_000) < 0.5
                && Math.Abs(overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs - 15_000) < 1);

            AddStep("Ctrl+Right nudge Section start", () =>
            {
                var startField = overlay.ChildrenOfType<FormTextBox>().Single(f => f.Caption.ToString() == "Section start");
                var startTb = startField.ChildrenOfType<TextBox>().Single();
                InputManager.MoveMouseTo(startTb);
                InputManager.Click(MouseButton.Left);
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Right);
                InputManager.ReleaseKey(Key.LControl);
            });

            AddAssert("start nudge does not move playhead (stays 15s)", () =>
                Math.Abs(overlay.StartTimeMs - 12_500) < 0.5
                && Math.Abs(overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs - 15_000) < 1);

            AddStep("drag right edge out to ~28s", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float totalMs = (float)timeline.TotalLengthMs;
                float midY = timeline.DrawHeight * 0.5f;

                Vector2 endPos = timeline.ToScreenSpace(new Vector2(24_000f / totalMs * timeline.DrawWidth, midY));
                Vector2 targetPos = timeline.ToScreenSpace(new Vector2(28_000f / totalMs * timeline.DrawWidth, midY));
                InputManager.MoveMouseTo(endPos);
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(targetPos);
                InputManager.ReleaseButton(MouseButton.Left);
            });

            AddAssert("drag right edge does not move playhead (stays 15s)", () =>
                overlay.EndTimeMs > 26_000
                && Math.Abs(overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs - 15_000) < 1);

            double startBeforeMove = 0;

            AddStep("drag whole section right by ~6s", () =>
            {
                startBeforeMove = overlay.StartTimeMs;
                double end = overlay.EndTimeMs;

                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float totalMs = (float)timeline.TotalLengthMs;
                // Grab well inside the section, away from both edges and away from the playhead.
                double grabMs = startBeforeMove + (end - startBeforeMove) * 0.7;
                double dstMs = grabMs + 6_000;
                float grabY = timeline.DrawHeight * 0.2f; // top band avoids kiai pills

                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2((float)(grabMs / totalMs) * timeline.DrawWidth, grabY)));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2((float)(dstMs / totalMs) * timeline.DrawWidth, grabY)));
                InputManager.ReleaseButton(MouseButton.Left);
            });

            AddAssert("moving whole section moved section without moving playhead (stays 15s)", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                return overlay.StartTimeMs > startBeforeMove + 4_000
                       && Math.Abs(timeline.PlayheadMs - 15_000) < 1;
            });

            selectDropdownOption("Kiai 2 · 0:35–0:48");
            AddAssert("dropdown pick moves playhead to new start (35s)", () => overlay.PreviewTimeMs, () => Is.EqualTo(35_000).Within(0.5));
        }

        [Test]
        public void TestPracticeRankLayoutBuildsWithoutErrors()
        {
            AddStep("create RankText and DrawableRank for all practice ranks", () =>
            {
                var ranks = new[] { ScoreRank.XH, ScoreRank.X, ScoreRank.SH, ScoreRank.S, ScoreRank.A, ScoreRank.B, ScoreRank.C, ScoreRank.D };

                var flow = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Direction = FillDirection.Full,
                    Spacing = new Vector2(12),
                };

                foreach (var rank in ranks)
                {
                    flow.Add(new Container
                    {
                        Size = new Vector2(150),
                        Child = new RankText(rank, isPractice: true),
                    });
                    flow.Add(new Container
                    {
                        Size = new Vector2(64, 32),
                        Child = new DrawableRank(rank, isPractice: true),
                    });
                }

                Child = flow;
            });

            AddUntilStep("all RankText instances loaded", () =>
                this.ChildrenOfType<RankText>().Count() == 8 && this.ChildrenOfType<RankText>().All(r => r.IsLoaded));

            AddStep("appear all RankText instances", () =>
            {
                foreach (var rt in this.ChildrenOfType<RankText>())
                    rt.Appear();
            });

            AddAssert("every practice RankText centres P and sub-rank horizontally (±1px), aligns baseline, uses equal font size for SS and single letters, and colours badges", () =>
            {
                var ranks = new[] { ScoreRank.XH, ScoreRank.X, ScoreRank.SH, ScoreRank.S, ScoreRank.A, ScoreRank.B, ScoreRank.C, ScoreRank.D };
                var rankTexts = this.ChildrenOfType<RankText>().ToList();
                var badges = this.ChildrenOfType<DrawableRank>().ToList();

                if (rankTexts.Count != ranks.Length || badges.Count != ranks.Length)
                    return false;

                float? expectedSubFontSize = null;

                for (int i = 0; i < ranks.Length; i++)
                {
                    var rt = rankTexts[i];
                    var rank = ranks[i];
                    var texts = rt.ChildrenOfType<GlowingSpriteText>().ToList();
                    if (texts.Count != 2)
                        return false;

                    var p = texts[0];
                    var sub = texts[1];

                    if (p.Text.ToString() != "P" || string.IsNullOrEmpty(sub.Text.ToString()))
                        return false;

                    // Sub-rank is horizontally centred on P's rendered centre, below the bowl, bottom-aligned with P's baseline.
                    var pBox = p.ScreenSpaceDrawQuad.AABBFloat;
                    var subBox = sub.ScreenSpaceDrawQuad.AABBFloat;

                    if (subBox.Centre.Y <= pBox.Centre.Y)
                        return false;

                    if (Math.Abs(subBox.Centre.X - pBox.Centre.X) > 1f)
                        return false;

                    if (Math.Abs(subBox.Bottom - pBox.Bottom) > 4f)
                        return false;

                    if (subBox.Height >= pBox.Height * 0.5f)
                        return false;

                    // SS and single-letter sub-ranks must use the exact same font size and zero negative spacing.
                    expectedSubFontSize ??= sub.Font.Size;
                    if (Math.Abs(sub.Font.Size - expectedSubFontSize.Value) > 0.01f)
                        return false;

                    if (sub.Spacing != Vector2.Zero)
                        return false;

                    if (!p.GlowColour.Equals((osu.Framework.Graphics.Colour.ColourInfo)OsuColour.ForRank(rank)))
                        return false;

                    if (!sub.GlowColour.Equals((osu.Framework.Graphics.Colour.ColourInfo)OsuColour.ForRank(rank)))
                        return false;

                    // Badge keeps dark-teal P and rank-coloured sub-rank.
                    var badgeTexts = badges[i].ChildrenOfType<OsuSpriteText>().ToList();
                    if (badgeTexts.Count != 2)
                        return false;

                    if (!badgeTexts[0].Colour.Equals((osu.Framework.Graphics.Colour.ColourInfo)PracticeScoreHelper.PRACTICE_BADGE_TEXT_COLOUR))
                        return false;

                    if (!badgeTexts[1].Colour.Equals((osu.Framework.Graphics.Colour.ColourInfo)PracticeScoreHelper.GetPracticeBadgeSubRankColour(rank)))
                        return false;
                }

                return true;
            });
        }

        [Test]
        public void TestGrabPlayheadAtEdgeWhenSectionAtZeroAndEnd()
        {
            setupOverlay(withKiai: true);

            // Set section to start at 0% (0ms) and place playhead right next to it (~1%).
            commitFormField("Section start", "00:00:000");
            AddStep("seek playhead to 1% near 0% edge", () => overlay.SeekPreviewTo(600));
            AddUntilStep("preview caught up", () => overlay.IsPreviewCaughtUp);

            AddStep("grab playhead top triangle slightly outside left edge and drag right", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float targetPx = 15_000f / (float)timeline.TotalLengthMs * timeline.DrawWidth;

                // Start slightly left of 0px (extended input overflow) in the top cap band.
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(-4f, 3f)));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(targetPx * 0.5f, 3f)));
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(targetPx, 3f)));
            });

            AddAssert("grabbing top triangle at 0% scrubs playhead without moving start edge", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                return overlay.IsScrubbing
                       && Math.Abs(overlay.StartTimeMs) < 0.5
                       && timeline.PlayheadMs > 10_000;
            });

            AddStep("release playhead scrub", () => InputManager.ReleaseButton(MouseButton.Left));
            AddAssert("scrub ended with start edge still at 0", () => !overlay.IsScrubbing && Math.Abs(overlay.StartTimeMs) < 0.5);

            // Now place playhead back at 0% and drag middle height at 0% -> must resize start edge.
            AddStep("seek playhead back to 0%", () => overlay.SeekPreviewTo(0));
            AddStep("drag middle height at 0% edge right to ~10s", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float midY = timeline.DrawHeight * 0.5f;
                float targetPx = 10_000f / (float)timeline.TotalLengthMs * timeline.DrawWidth;

                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(0f, midY)));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(targetPx * 0.5f, midY)));
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(targetPx, midY)));
                InputManager.ReleaseButton(MouseButton.Left);
            });

            AddAssert("dragging middle height at 0% resized start edge", () => overlay.StartTimeMs, () => Is.InRange(8_500, 11_500));
        }

        [Test]
        public void TestDifficultyGraphBarCountAndGap()
        {
            setupOverlay(withKiai: true);

            AddAssert("difficulty graph uses reduced bar count with 1px gap and >= 2.5px bar width", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                int bars = timeline.DifficultyBarCount;
                float gap = PracticeSummaryTimeline.DIFFICULTY_BAR_GAP_PX;
                float barWidth = (timeline.DrawWidth - (bars - 1) * gap) / bars;
                return bars == PracticeSetupOverlay.DIFFICULTY_GRAPH_BINS
                       && gap >= 1f
                       && barWidth >= 2.5f;
            });

            AddAssert("screen-space bar layout has integral edges, consistent 1px gaps, and widths differing by at most 1px", () =>
            {
                int barCount = PracticeSetupOverlay.DIFFICULTY_GRAPH_BINS;

                foreach (int width in new[] { 450, 599, 600, 617, 620, 733, 1200 })
                {
                    const int screen_left = 103;
                    int screenRight = screen_left + width;

                    PracticeSummaryTimeline.ComputeBarPixelMetrics(screen_left, screenRight, barCount, out int gapPx, out int baseBarPx, out int remainder);

                    if (gapPx != 1)
                        return false;

                    int minW = int.MaxValue;
                    int maxW = int.MinValue;
                    int prevRight = screen_left - gapPx;

                    for (int i = 0; i < barCount; i++)
                    {
                        PracticeSummaryTimeline.ComputeBarScreenBounds(screen_left, barCount, gapPx, baseBarPx, remainder, i, out int x0, out int x1);

                        if (x0 - prevRight != gapPx)
                            return false;

                        int w = x1 - x0;
                        if (w <= 0)
                            return false;

                        if (w < minW) minW = w;
                        if (w > maxW) maxW = w;
                        prevRight = x1;
                    }

                    if (prevRight != screenRight || maxW - minW > 1)
                        return false;
                }

                return true;
            });
        }

        [Test]
        public void TestPreviewHitsoundsSurviveModChangeKiaiPillAndSectionCommitWhilePlaying()
        {
            setupOverlay(withKiai: true);

            int playedSamples = 0;
            int disabledHits = 0;
            DrawableRuleset? hookedRuleset = null;

            void hookActiveRuleset()
            {
                var dr = overlay.ChildrenOfType<DrawableRuleset>().Single();
                if (dr == hookedRuleset)
                    return;

                hookedRuleset = dr;
                playedSamples = 0;
                disabledHits = 0;

                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                var samplesProp = typeof(DrawableHitObject).GetProperty(@"Samples", flags)!;
                var disabledField = typeof(PausableSkinnableSound).GetField(@"samplePlaybackDisabled", flags)!;

                dr.Playfield.NewResult += (dho, _) =>
                {
                    if (samplesProp.GetValue(dho) is not PausableSkinnableSound pss)
                        return;

                    var disBind = disabledField.GetValue(pss) as IBindable<bool>;
                    if (disBind?.Value == true)
                        disabledHits++;

                    if (pss.IsPlayed)
                        playedSamples++;
                };
            }

            void assertSamplesHealthyAndPlaying(string phase)
            {
                AddStep($"hook ruleset after {phase}", hookActiveRuleset);
                AddUntilStep($"samples play after {phase}", () =>
                {
                    var dr = overlay.ChildrenOfType<DrawableRuleset>().FirstOrDefault();
                    return overlay.IsPreviewPlaying
                           && overlay.IsPreviewCaughtUp
                           && !overlay.IsSamplePlaybackDisabled
                           && overlay.IsActivePreviewHostAttached
                           && !overlay.IsActivePreviewHostStopMuted
                           && overlay.IsPreviewTrackRunning
                           && dr != null
                           && dr.Audio.AggregateVolume.Value > 0
                           && dr.FrameStableClock != null
                           && !dr.FrameStableClock.IsCatchingUp.Value
                           && playedSamples >= 2
                           && disabledHits == 0;
                });
            }

            AddStep("start preview playback", () => InputManager.Key(Key.Space));
            assertSamplesHealthyAndPlaying("initial play");

            // 1. Kiai pill click while playing.
            int rebuildsBefore = 0;
            AddStep("click first kiai pill while playing", () =>
            {
                rebuildsBefore = overlay.PreviewRebuildCount;
                var pill = overlay.ChildrenOfType<PracticeSummaryTimeline.KiaiPillDrawable>().OrderBy(p => p.X).First();
                InputManager.MoveMouseTo(pill);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("kiai rebuild completed and caught up", () =>
                overlay.PreviewRebuildCount > rebuildsBefore && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);
            assertSamplesHealthyAndPlaying("kiai pill click");

            // 2. Mod change (HR, then DT) while playing -> rebuildForModChange.
            AddStep("apply HR mod while playing", () =>
            {
                rebuildsBefore = overlay.PreviewRebuildCount;
                SelectedMods.Value = new Mod[] { new OsuModHardRock() };
            });
            AddUntilStep("HR mod rebuild completed and caught up", () =>
                overlay.PreviewRebuildCount > rebuildsBefore && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);
            assertSamplesHealthyAndPlaying("HR mod change");

            AddStep("apply DT mod while playing", () =>
            {
                rebuildsBefore = overlay.PreviewRebuildCount;
                SelectedMods.Value = new Mod[] { new OsuModDoubleTime() };
            });
            AddUntilStep("DT mod rebuild completed and caught up", () =>
                overlay.PreviewRebuildCount > rebuildsBefore && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);
            assertSamplesHealthyAndPlaying("DT mod change");

            // 3. Section commit while playing -> parseStartBox -> rebuildPreviewRuleset.
            AddStep("record rebuild count before section commit", () => rebuildsBefore = overlay.PreviewRebuildCount);
            commitFormField("Section start", "00:12:000");
            AddUntilStep("section commit rebuild completed and caught up", () =>
                overlay.PreviewRebuildCount > rebuildsBefore && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);
            assertSamplesHealthyAndPlaying("section commit");

            // The previous host is disposed asynchronously; its disposal must not detach the current ruleset's samples.
            AddWaitStep("let old preview hosts dispose", 20);
            AddAssert("samples still enabled after old hosts disposed", () => disabledHits == 0 && !overlay.IsSamplePlaybackDisabled);
        }

        [Test]
        public void TestPlayerLoaderStarRatingUsesPracticeModWithoutAffectingSongSelect()
        {
            BeatmapMetadataDisplay? practiceDisplay = null;
            BeatmapMetadataDisplay? plainDisplay = null;
            IBindable<StarDifficulty>? songSelectBindable = null;
            double plainSr = 0;
            double practiceSr = 0;

            AddStep("create beatmap with hard middle section and check loader vs song-select star ratings", () =>
            {
                var ruleset = new OsuRuleset();
                var beatmap = new Beatmap
                {
                    BeatmapInfo =
                    {
                        Ruleset = ruleset.RulesetInfo,
                        Length = 40_000,
                        Difficulty = new BeatmapDifficulty
                        {
                            CircleSize = 4,
                            ApproachRate = 9,
                            OverallDifficulty = 8,
                        },
                    },
                };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 300 });

                // Sparse easy intro/outro + dense fast cross-screen jumps in [10s..20s] so Practice on [10s..20s] x4 has higher SR.
                for (int t = 1000; t < 10_000; t += 1500)
                    beatmap.HitObjects.Add(new HitCircle { StartTime = t, Position = new Vector2(256, 192) });

                for (int t = 10_000, i = 0; t < 20_000; t += 120, i++)
                    beatmap.HitObjects.Add(new HitCircle { StartTime = t, Position = new Vector2(i % 2 == 0 ? 64 : 448, i % 4 < 2 ? 64 : 320) });

                for (int t = 22_000; t <= 38_000; t += 1500)
                    beatmap.HitObjects.Add(new HitCircle { StartTime = t, Position = new Vector2(256, 192) });

                var working = new TestWorkingBeatmap(beatmap);

                var practiceMod = new OsuModPractice
                {
                    StartTime = { Value = 10_000 },
                    EndTime = { Value = 20_000 },
                    LoopCount = { Value = 4 },
                    PlayIntro = { Value = false },
                    ContinueAfterLoop = { Value = false },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };

                var calc = ruleset.CreateDifficultyCalculator(working);
                plainSr = calc.Calculate(Array.Empty<Mod>()).StarRating;
                practiceSr = calc.Calculate(new Mod[] { practiceMod }).StarRating;

                Assert.That(Math.Abs(practiceSr - plainSr), Is.GreaterThan(0.1), "Expected practice section SR to differ from original map SR.");

                SelectedMods.Value = new Mod[] { practiceMod };

                var cache = new InMemoryPracticeDifficultyCache(working);
                var scope = new PracticeDifficultyScope(cache);

                practiceDisplay = new BeatmapMetadataDisplay(working, SelectedMods, new OsuLogo { Scale = new Vector2(0.15f) });
                plainDisplay = new BeatmapMetadataDisplay(working, new Bindable<IReadOnlyList<Mod>>(Array.Empty<Mod>()), new OsuLogo { Scale = new Vector2(0.15f) });

                scope.AddRange(new Drawable[] { cache, practiceDisplay, plainDisplay });
                Child = scope;

                songSelectBindable = cache.GetBindableDifficulty(beatmap.BeatmapInfo);
            });

            AddUntilStep("loader shows practice SR while song-select bindable keeps plain SR", () =>
                practiceDisplay != null
                && plainDisplay != null
                && songSelectBindable != null
                && Math.Abs(practiceDisplay.ChildrenOfType<StarRatingDisplay>().Single().Current.Value.Stars - practiceSr) < 0.01
                && Math.Abs(plainDisplay.ChildrenOfType<StarRatingDisplay>().Single().Current.Value.Stars - plainSr) < 0.01
                && Math.Abs(songSelectBindable.Value.Stars - plainSr) < 0.01);
        }

        [Test]
        public void TestLeaderboardScoreContextMenuUseThisPractice()
        {
            WorkingBeatmap working = null!;
            BeatmapLeaderboardScore normalRow = null!;
            BeatmapLeaderboardScore practiceRow = null!;
            OsuModPractice scorePracticeMod = null!;

            AddStep("create leaderboard rows and overlay", () =>
            {
                working = createTimedBeatmap(withKiai: true);
                var ruleset = new OsuRuleset();

                scorePracticeMod = new OsuModPractice
                {
                    StartTime = { Value = 10_000 },
                    EndTime = { Value = 20_000 },
                    LoopCount = { Value = 4 },
                    PlayIntro = { Value = false },
                    ContinueAfterLoop = { Value = false },
                    BeatmapMD5 = { Value = working.BeatmapInfo.MD5Hash },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };

                var normalScore = new ScoreInfo(working.BeatmapInfo, ruleset.RulesetInfo)
                {
                    Passed = true,
                    Rank = ScoreRank.A,
                    Mods = new Mod[] { new OsuModHidden() },
                };

                var practiceScore = new ScoreInfo(working.BeatmapInfo, ruleset.RulesetInfo)
                {
                    Passed = true,
                    Rank = ScoreRank.S,
                    Mods = new Mod[] { new OsuModHidden(), scorePracticeMod },
                };

                // Select DT before clicking "Use this practice" to prove selected mods are NOT altered.
                SelectedMods.Value = new Mod[] { new OsuModDoubleTime() };

                overlay = new PracticeSetupOverlay
                {
                    StartPracticeRequested = m => launched = m,
                };

                normalRow = new BeatmapLeaderboardScore(normalScore, sheared: false)
                {
                    UsePractice = (_, mod) => overlay.ShowForBeatmap(working, new OsuModPractice(), mod),
                };

                practiceRow = new BeatmapLeaderboardScore(practiceScore, sheared: false)
                {
                    UsePractice = (_, mod) => overlay.ShowForBeatmap(working, new OsuModPractice(), mod),
                };

                Child = new PracticeOverlayTestScope
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = new OsuContextMenuContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Children = new Drawable[]
                        {
                            new FillFlowContainer
                            {
                                Width = 600,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 6),
                                Children = new Drawable[] { normalRow, practiceRow },
                            },
                            overlay,
                        },
                    },
                };
            });

            AddAssert("normal score does NOT have 'Use this practice'", () =>
                !((IHasContextMenu)normalRow).ContextMenuItems!.Any(i => i.Text.Value.ToString() == "Use this practice"));

            AddAssert("practice score has 'Use this practice'", () =>
                ((IHasContextMenu)practiceRow).ContextMenuItems!.Any(i => i.Text.Value.ToString() == "Use this practice"));

            AddStep("invoke 'Use this practice' on practice score", () =>
            {
                var item = ((IHasContextMenu)practiceRow).ContextMenuItems!.Single(i => i.Text.Value.ToString() == "Use this practice");
                item.Action.Value?.Invoke();
            });

            AddUntilStep("overlay visible and caught up", () =>
                overlay.State.Value == Visibility.Visible && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddAssert("practice settings applied to overlay, dropdown, footer, and selected mods unchanged", () =>
                Math.Abs(overlay.StartTimeMs - 10_000) < 0.5
                && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5
                && overlay.LoopCount == 4
                && !overlay.PlayIntroValue
                && !overlay.ContinueAfterLoopValue
                && overlay.SelectedKiaiLabel == "Kiai 1 · 0:10–0:20"
                && overlay.SummaryText == "(0:10 × 4) = 0:40 (0:26 at 1.5×)"
                && SelectedMods.Value.Count == 1
                && SelectedMods.Value[0] is OsuModDoubleTime);
        }

        [Test]
        public void TestCloseOverlayResumesSongSelectTrackAtMappedPlayheadTime()
        {
            WorkingBeatmap working = null!;

            AddStep("create overlay with Beatmap bound to MusicController", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                // Audio-backed working beatmap so MusicController can load and seek its (virtual) track.
                working = CreateWorkingBeatmap(createTimedBeatmapData(withKiai: true));
                Beatmap.Value = working;

                Child = overlay = new PracticeSetupOverlay
                {
                    StartPracticeRequested = m => launched = m,
                };

                overlay.ShowForBeatmap(working, new OsuModPractice());
            });

            AddUntilStep("overlay visible and ready", () =>
                overlay.State.Value == Visibility.Visible && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            selectDropdownOption("Kiai 1 · 0:10–0:20");

            // Case 1: Playing in loop 2 (previewTimeMs = 23_500 -> maps to 13_500 on original map), close with Escape.
            AddStep("play and seek into loop 2 (23.5s -> maps to 13.5s) then press Escape", () =>
            {
                InputManager.Key(Key.Space);
                overlay.SeekPreviewTo(23_500);
                InputManager.Key(Key.Escape);
            });

            AddUntilStep("overlay hidden and music resumed at mapped loop time (~13.5s)", () =>
                overlay.State.Value == Visibility.Hidden
                && musicController.IsPlaying
                && Math.Abs(musicController.CurrentTrack.CurrentTime - 13_500) < 1000);

            // Case 2: preview never played in the popup: stopped song select music stays stopped and is not seeked.
            double stoppedAt = 0;

            AddStep("stop music, reopen overlay", () =>
            {
                musicController.Stop();
                stoppedAt = musicController.CurrentTrack.CurrentTime;
                overlay.ShowForBeatmap(working, new OsuModPractice());
            });

            AddUntilStep("overlay visible again", () =>
                overlay.State.Value == Visibility.Visible && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddStep("seek playhead to 27s without playing and close via X button", () =>
            {
                overlay.SeekPreviewTo(overlay.MapToPreviewTime(27_000));
                Assert.That(overlay.IsPreviewPlaying, Is.False);
                var closeBtn = overlay.ChildrenOfType<IconButton>().First(b => b.Icon.Equals(osu.Framework.Graphics.Sprites.FontAwesome.Solid.Times));
                InputManager.MoveMouseTo(closeBtn);
                InputManager.Click(MouseButton.Left);
            });

            AddUntilStep("overlay hidden", () => overlay.State.Value == Visibility.Hidden);
            AddAssert("music still stopped at the same position", () =>
                !musicController.IsPlaying && Math.Abs(musicController.CurrentTrack.CurrentTime - stoppedAt) < 50);

            // Case 3: preview never played, song select music playing: it keeps playing from where it was.
            AddStep("play music from 5s, reopen overlay", () =>
            {
                musicController.SeekTo(5_000);
                musicController.Play();
                overlay.ShowForBeatmap(working, new OsuModPractice());
            });

            AddUntilStep("overlay visible again", () =>
                overlay.State.Value == Visibility.Visible && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddStep("seek playhead to 40s without playing and press Escape", () =>
            {
                overlay.SeekPreviewTo(overlay.MapToPreviewTime(40_000));
                InputManager.Key(Key.Escape);
            });

            AddUntilStep("overlay hidden", () => overlay.State.Value == Visibility.Hidden);
            AddAssert("music still playing and not moved to the playhead", () =>
                musicController.IsPlaying && musicController.CurrentTrack.CurrentTime < 30_000);
        }

        [Test]
        public void TestPausePreviewHandsMusicOverToSongSelectTrack()
        {
            WorkingBeatmap working = null!;

            AddStep("create overlay with Beatmap bound to MusicController", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                working = CreateWorkingBeatmap(createTimedBeatmapData(withKiai: true));
                Beatmap.Value = working;

                Child = overlay = new PracticeSetupOverlay
                {
                    StartPracticeRequested = m => launched = m,
                };

                overlay.ShowForBeatmap(working, new OsuModPractice());
            });

            AddUntilStep("overlay visible and ready", () =>
                overlay.State.Value == Visibility.Visible && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            selectDropdownOption("Kiai 1 · 0:10–0:20");

            AddStep("play and seek into loop 2 (23.5s -> maps to 13.5s)", () =>
            {
                InputManager.Key(Key.Space);
                overlay.SeekPreviewTo(23_500);
            });

            AddUntilStep("preview playing", () => overlay.IsPreviewPlaying);
            AddStep("cover song select", () => overlay.PausePreview());

            AddAssert("popup preview paused", () => !overlay.IsPreviewPlaying);
            AddAssert("popup still open", () =>
                overlay.State.Value == Visibility.Visible);

            AddUntilStep("song select music playing at mapped time (~13.5s)", () =>
                musicController.IsPlaying && Math.Abs(musicController.CurrentTrack.CurrentTime - 13_500) < 1000);

            AddStep("stop music, close popup", () =>
            {
                musicController.Stop();
                InputManager.Key(Key.Escape);
            });

            AddUntilStep("overlay hidden", () => overlay.State.Value == Visibility.Hidden);
            AddAssert("closing does not hand music over again", () => !musicController.IsPlaying);
        }

        private sealed partial class PracticeOverlayTestScope : Container
        {
            [Cached]
            private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Aquamarine);
        }

        private sealed partial class PracticeDifficultyScope : Container
        {
            [Cached(typeof(BeatmapDifficultyCache))]
            private readonly BeatmapDifficultyCache cache;

            public PracticeDifficultyScope(BeatmapDifficultyCache cache)
            {
                this.cache = cache;
                RelativeSizeAxes = Axes.Both;
            }
        }

        private sealed partial class InMemoryPracticeDifficultyCache : BeatmapDifficultyCache
        {
            private readonly WorkingBeatmap working;

            public InMemoryPracticeDifficultyCache(WorkingBeatmap working)
            {
                this.working = working;
            }

            public override Task<StarDifficulty?> GetDifficultyAsync(IBeatmapInfo beatmapInfo, IRulesetInfo? rulesetInfo = null, IEnumerable<Mod>? mods = null,
                                                                   CancellationToken cancellationToken = default, int computationDelay = 0)
            {
                var ruleset = (rulesetInfo ?? beatmapInfo.Ruleset).CreateInstance();
                var modArray = mods?.ToArray() ?? Array.Empty<Mod>();
                var attrs = ruleset.CreateDifficultyCalculator(working).Calculate(modArray, cancellationToken);
                return Task.FromResult<StarDifficulty?>(new StarDifficulty(attrs.StarRating, attrs.MaxCombo));
            }
        }

        [Test]
        public void TestPreviewHitsoundsRecoverAfterDenseDtPlaybackSeekAndRapidRebuilds()
        {
            AddStep("create overlay with dense beatmap and DT", () =>
            {
                SelectedMods.Value = new Mod[] { new OsuModDoubleTime() };
                launched = null;
                Child = overlay = new PracticeSetupOverlay
                {
                    StartPracticeRequested = m => launched = m,
                };

                var beatmap = new Beatmap
                {
                    BeatmapInfo =
                    {
                        Ruleset = new OsuRuleset().RulesetInfo,
                        Length = 30_000,
                    },
                };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 300 });

                // Dense 150ms stream so OsuAutoGenerator's KEY_UP_DELAY produces back-to-back important replay sections.
                for (int t = 1000; t <= 28_000; t += 150)
                {
                    beatmap.HitObjects.Add(new HitCircle
                    {
                        StartTime = t,
                        Position = new Vector2(128 + (t / 150 % 4) * 60, 140 + (t / 300 % 3) * 50),
                    });
                }

                overlay.ShowForBeatmap(new TestWorkingBeatmap(beatmap), new OsuModPractice());
            });

            AddUntilStep("overlay loaded and caught up", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddStep("start playback", () => InputManager.Key(Key.Space));
            AddUntilStep("playing with hitsounds enabled", () =>
                overlay.IsPreviewPlaying && overlay.IsPreviewCaughtUp && !overlay.IsSamplePlaybackDisabled);

            // Force a backward seek into dense hit objects while playing with DT.
            AddStep("seek mid-stream while playing with DT", () => overlay.SeekPreviewTo(12_000));
            AddUntilStep("hitsounds recover after seek while playing with DT", () =>
                overlay.IsPreviewPlaying && overlay.IsPreviewCaughtUp && !overlay.IsSamplePlaybackDisabled);

            // Trigger rapid consecutive mod changes while playing (cancelling in-flight rebuilds).
            AddStep("rapid mod toggles while playing", () =>
            {
                SelectedMods.Value = new Mod[] { new OsuModDoubleTime(), new OsuModHardRock() };
                SelectedMods.Value = new Mod[] { new OsuModDoubleTime() };
            });

            AddUntilStep("hitsounds recover after rapid mod rebuilds while playing", () =>
                overlay.IsPreviewPlaying && overlay.IsPreviewCaughtUp && !overlay.IsSamplePlaybackDisabled);
        }

        [Test]
        public void TestHudPerformancePointsCounterShowsNonZeroForPractice()
        {
            ArgonPerformancePointsCounter? counter = null;
            ScoreProcessor? scoreProcessor = null;
            IBeatmap? playable = null;

            AddStep("create GameplayState + ArgonPerformancePointsCounter for Practice play", () =>
            {
                var ruleset = new OsuRuleset();
                var beatmap = new Beatmap
                {
                    BeatmapInfo =
                    {
                        Ruleset = ruleset.RulesetInfo,
                        Length = 30_000,
                        Status = BeatmapOnlineStatus.Ranked,
                    },
                };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 250 });

                for (int t = 1000; t <= 25_000; t += 250)
                {
                    beatmap.HitObjects.Add(new HitCircle
                    {
                        StartTime = t,
                        Position = new Vector2(100 + (t / 250 % 4) * 90, 100 + (t / 500 % 3) * 80),
                    });
                }

                var working = new TestWorkingBeatmap(beatmap);
                var practiceMod = new OsuModPractice
                {
                    StartTime = { Value = 4000 },
                    EndTime = { Value = 12000 },
                    LoopCount = { Value = 3 },
                    PlayIntro = { Value = true },
                    ContinueAfterLoop = { Value = true },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };

                var mods = new Mod[] { practiceMod };
                playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, mods);

                scoreProcessor = ruleset.CreateScoreProcessor();
                scoreProcessor.Mods.Value = mods;
                scoreProcessor.ApplyBeatmap(playable);

                var score = new Score
                {
                    ScoreInfo = new ScoreInfo(beatmap.BeatmapInfo, ruleset.RulesetInfo) { Mods = mods },
                };

                var gameplayState = new GameplayState(playable, ruleset, mods, score, scoreProcessor);

                var host = new PracticeHudTestHost(gameplayState, scoreProcessor);
                counter = new ArgonPerformancePointsCounter();
                host.Add(counter);
                Child = host;
            });

            AddUntilStep("PP counter loaded and valid for Practice", () => counter != null && counter.IsLoaded && counter.IsValid);

            AddStep("apply judgements across practice beatmap", () =>
            {
                foreach (var obj in playable!.HitObjects)
                {
                    var result = new OsuJudgementResult(obj, new OsuJudgement()) { Type = HitResult.Great };
                    scoreProcessor!.ApplyResult(result);
                }
            });

            AddAssert("HUD PP counter shows non-zero live PP for Practice", () => counter != null && counter.IsValid && counter.Current.Value > 0);
        }

        private sealed partial class PracticeHudTestHost : Container
        {
            private readonly GameplayState gameplayState;
            private readonly ScoreProcessor scoreProcessor;

            public PracticeHudTestHost(GameplayState gameplayState, ScoreProcessor scoreProcessor)
            {
                this.gameplayState = gameplayState;
                this.scoreProcessor = scoreProcessor;
                RelativeSizeAxes = Axes.Both;
            }

            protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            {
                var deps = new DependencyContainer(base.CreateChildDependencies(parent));
                deps.CacheAs(gameplayState);
                deps.CacheAs(scoreProcessor);
                return deps;
            }
        }

        [Test]
        public void TestPracticeScorePPDisplayedButExcludedFromLocalProfileTotals()
        {
            double calculatedInformationalPP = 0;
            LocalProfileStatistics? stats = null;

            AddStep("compute informational PP and local profile totals for a practice score", () =>
            {
                var ruleset = new OsuRuleset();
                var beatmap = new Beatmap
                {
                    BeatmapInfo =
                    {
                        Ruleset = ruleset.RulesetInfo,
                        Length = 30_000,
                        Status = BeatmapOnlineStatus.Ranked,
                    },
                };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 250 });

                for (int t = 1000; t <= 25_000; t += 250)
                {
                    beatmap.HitObjects.Add(new HitCircle
                    {
                        StartTime = t,
                        Position = new Vector2(100 + (t / 250 % 4) * 90, 100 + (t / 500 % 3) * 80),
                    });
                }

                var working = new TestWorkingBeatmap(beatmap);

                var practiceMod = new OsuModPractice
                {
                    StartTime = { Value = 4000 },
                    EndTime = { Value = 12000 },
                    LoopCount = { Value = 3 },
                    PlayIntro = { Value = true },
                    ContinueAfterLoop = { Value = true },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };

                var playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { practiceMod });
                var sp = ruleset.CreateScoreProcessor();
                sp.Mods.Value = new Mod[] { practiceMod };
                sp.ApplyBeatmap(playable);

                const int test_profile_user_id = -99123;

                var practiceScore = new ScoreInfo(beatmap.BeatmapInfo, ruleset.RulesetInfo, new RealmUser { OnlineID = test_profile_user_id, Username = "PracticeTestUser" })
                {
                    Passed = true,
                    Rank = ScoreRank.A,
                    Accuracy = 0.98,
                    MaxCombo = sp.MaximumCombo,
                    TotalScore = 900_000,
                    Mods = new Mod[] { practiceMod },
                    Statistics = new Dictionary<HitResult, int>
                    {
                        [HitResult.Great] = playable.HitObjects.Count - 3,
                        [HitResult.Ok] = 3,
                        [HitResult.Miss] = 0,
                    },
                    MaximumStatistics = sp.MaximumStatistics,
                };

                var diff = ruleset.CreateDifficultyCalculator(working).Calculate(practiceScore.Mods);
                calculatedInformationalPP = ruleset.CreatePerformanceCalculator()!.Calculate(practiceScore, diff).Total;

                // Insert the practice score into test Realm and verify LocalProfileStatistics excludes it completely.
                var realmRuleset = rulesetStore.GetRuleset(ruleset.RulesetInfo.ShortName)!;
                realm.Write(r =>
                {
                    var managedRuleset = r.Find<RulesetInfo>(realmRuleset.ShortName)!;
                    var managedBeatmap = new BeatmapInfo(managedRuleset, new BeatmapDifficulty(), new BeatmapMetadata())
                    {
                        Status = BeatmapOnlineStatus.Ranked,
                        Hash = "practice-test-hash",
                        MD5Hash = "practice-test-md5",
                    };
                    var managedSet = new BeatmapSetInfo(new[] { managedBeatmap });
                    r.Add(managedSet);

                    var managedScore = new ScoreInfo(managedBeatmap, managedRuleset, new RealmUser { OnlineID = test_profile_user_id, Username = "PracticeTestUser" })
                    {
                        ID = practiceScore.ID,
                        Passed = true,
                        Rank = ScoreRank.A,
                        Accuracy = practiceScore.Accuracy,
                        MaxCombo = practiceScore.MaxCombo,
                        TotalScore = practiceScore.TotalScore,
                        APIMods = practiceScore.APIMods,
                        BeatmapHash = managedBeatmap.Hash,
                        Date = DateTimeOffset.UtcNow,
                    };
                    r.Add(managedScore);
                });

                var store = new LocalProfileStore(LocalStorage);
                var profile = new LocalProfile
                {
                    Id = Guid.NewGuid(),
                    UserId = test_profile_user_id,
                    Name = "PracticeTestUser",
                    CountAllAsRanked = true,
                };

                stats = LocalProfileStatistics.CalculateAsync(profile, realmRuleset, realm, beatmapManager, store, CancellationToken.None).GetAwaiter().GetResult();
            });

            AddAssert("informational PP calculated for practice score is non-zero", () => calculatedInformationalPP, () => Is.GreaterThan(0));
            AddAssert("practice score excluded from local profile total PP, best plays, grades, max combo, and global rank while visible in recent plays", () =>
                stats != null
                && stats.PP == 0
                && stats.BestScores.Count == 0
                && stats.MaxCombo == 0
                && stats.CountA == 0
                && stats.EstimatedGlobalRank == null
                && stats.SavedScoreCount == 1
                && stats.RecentScores.Count == 1
                && !stats.RecentScores[0].CountsForPerformance
                && stats.RecentScores[0].NoPerformanceReason == "PP is not awarded for Practice plays.");
        }

        [Test]
        public void TestPreviewSamplesDisabledWhenPausedScrubbingAndHidden()
        {
            setupOverlay(withKiai: true);
            AddUntilStep("preview caught up", () => overlay.IsPreviewCaughtUp);

            AddAssert("sample playback disabled while paused", () => overlay.IsSamplePlaybackDisabled);

            AddStep("verify BeatmapHitsounds setting bound on RulesetSkinProvidingContainer", () =>
            {
                var skinProvider = overlay.ChildrenOfType<RulesetSkinProvidingContainer>().Single();
                bool initial = config.Get<bool>(OsuSetting.BeatmapHitsounds);
                Assert.That(skinProvider.BeatmapHitsounds.Value, Is.EqualTo(initial));

                config.SetValue(OsuSetting.BeatmapHitsounds, !initial);
                Assert.That(skinProvider.BeatmapHitsounds.Value, Is.EqualTo(!initial));

                config.SetValue(OsuSetting.BeatmapHitsounds, initial);
                Assert.That(skinProvider.BeatmapHitsounds.Value, Is.EqualTo(initial));
            });

            AddStep("start preview playback", () => InputManager.Key(Key.Space));
            AddUntilStep("sample playback enabled when playing and caught up", () =>
                overlay.IsPreviewPlaying && overlay.IsPreviewCaughtUp && !overlay.IsSamplePlaybackDisabled);

            AddStep("pause preview playback", () => InputManager.Key(Key.Space));
            AddAssert("sample playback disabled immediately on pause", () => !overlay.IsPreviewPlaying && overlay.IsSamplePlaybackDisabled);

            AddStep("play again then hide overlay", () =>
            {
                InputManager.Key(Key.Space);
                overlay.Hide();
            });

            AddUntilStep("overlay hidden", () => overlay.State.Value == Visibility.Hidden);
            AddAssert("sample playback disabled and ruleset cleared on hide", () =>
                overlay.IsSamplePlaybackDisabled && !overlay.HasActivePreview);
        }

        [Test]
        public void TestStressReopenInteractAndEdgeCasesNoExceptions()
        {
            WorkingBeatmap beatmapA = createTimedBeatmap(withKiai: true);
            WorkingBeatmap beatmapB = createSecondBeatmap();
            WorkingBeatmap emptyBeatmap = createEmptyBeatmap();
            WorkingBeatmap singleObjectBeatmap = createSingleObjectBeatmap();

            AddStep("create overlay", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                launched = null;
                Child = overlay = new PracticeSetupOverlay
                {
                    StartPracticeRequested = m => launched = m,
                };
            });

            AddStep("guard null and empty beatmaps", () =>
            {
                overlay.ShowForBeatmap(null, new OsuModPractice());
                overlay.ShowForBeatmap(beatmapA, null);
                overlay.ShowForBeatmap(emptyBeatmap, new OsuModPractice());
            });

            AddAssert("overlay stayed hidden for invalid beatmaps", () => overlay.State.Value == Visibility.Hidden);

            AddStep("open single-object beatmap and seek out of range", () =>
            {
                overlay.ShowForBeatmap(singleObjectBeatmap, new OsuModPractice());
                overlay.SeekPreviewTo(-5_000);
                overlay.SeekPreviewTo(999_999);
                overlay.SeekPreviewTo(double.NaN);
            });

            AddUntilStep("single-object overlay visible", () => overlay.State.Value == Visibility.Visible);
            AddStep("hide single-object beatmap", () => overlay.Hide());
            AddUntilStep("single-object overlay hidden", () => overlay.State.Value == Visibility.Hidden);

            AddStep("open beatmap with empty section range", () =>
            {
                overlay.ShowForBeatmap(createSparseBeatmap(), new OsuModPractice());
            });
            AddUntilStep("sparse beatmap visible", () => overlay.State.Value == Visibility.Visible);
            commitFormField("Section start", "00:10:000");
            commitFormField("Section end", "00:20:000");
            AddAssert("empty section clears preview without crashing", () => !overlay.HasActivePreview);
            AddStep("hide sparse beatmap", () => overlay.Hide());

            for (int i = 0; i < 12; i++)
            {
                int iteration = i;
                bool useA = iteration % 2 == 0;

                AddStep($"stress #{iteration + 1}: open {(useA ? "mapA" : "mapB")}", () =>
                {
                    overlay.ShowForBeatmap(useA ? beatmapA : beatmapB, new OsuModPractice());
                });

                AddUntilStep($"stress #{iteration + 1}: visible", () => overlay.State.Value == Visibility.Visible);

                AddStep($"stress #{iteration + 1}: play, scrub, resize, kiai, nudge", () =>
                {
                    var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                    float totalMs = (float)timeline.TotalLengthMs;
                    float midY = timeline.DrawHeight * 0.5f;

                    // Toggle play on
                    InputManager.Key(Key.Space);

                    // Scrub playhead
                    float phPx = (float)(timeline.PlayheadMs / totalMs) * timeline.DrawWidth;
                    float targetScrubPx = (float)((overlay.StartTimeMs + (overlay.EndTimeMs - overlay.StartTimeMs) * 0.25) / totalMs) * timeline.DrawWidth;
                    InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(phPx, midY)));
                    InputManager.PressButton(MouseButton.Left);
                    InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(targetScrubPx, midY)));
                    InputManager.ReleaseButton(MouseButton.Left);

                    // Drag right edge
                    float endPx = (float)(overlay.EndTimeMs / totalMs) * timeline.DrawWidth;
                    float newEndPx = Math.Clamp(endPx + 18f, 0, timeline.DrawWidth);
                    InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(endPx, midY)));
                    InputManager.PressButton(MouseButton.Left);
                    InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(newEndPx, midY)));
                    InputManager.ReleaseButton(MouseButton.Left);

                    // Pick kiai if available
                    var dropdown = overlay.ChildrenOfType<FormDropdown<PracticeSetupOverlay.KiaiOption>>().Single();
                    if (!dropdown.Current.Disabled && dropdown.Items.Count() > 2)
                        dropdown.Current.Value = dropdown.Items.ElementAt(2);

                    // Ctrl+arrow nudge start
                    var startField = overlay.ChildrenOfType<FormTextBox>().Single(f => f.Caption.ToString() == "Section start");
                    var startTb = startField.ChildrenOfType<TextBox>().Single();
                    InputManager.MoveMouseTo(startTb);
                    InputManager.Click(MouseButton.Left);
                    InputManager.PressKey(Key.LControl);
                    InputManager.Key(Key.Right);
                    InputManager.ReleaseKey(Key.LControl);
                });

                AddStep($"stress #{iteration + 1}: hide", () => overlay.Hide());
            }

            AddWaitStep("settle background tasks after stress", 5);
            AddAssert("overlay cleanly hidden and stopped after 12 cycles", () =>
                overlay.State.Value == Visibility.Hidden && !overlay.IsPreviewPlaying && !overlay.HasActivePreview);
        }

        [Test]
        public void TestFooterButtonTopStripClickKeepsPopupOpen()
        {
            ScreenFooter footer = null!;
            ScreenFooterButton modsButton = null!;
            int buttonClicks = 0;

            AddStep("create screen container with overlay and ScreenFooter", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                buttonClicks = 0;
                overlay = new PracticeSetupOverlay();

                Child = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Child = overlay,
                        },
                        new PopoverContainer
                        {
                            Depth = -1,
                            RelativeSizeAxes = Axes.Both,
                            Child = footer = new ScreenFooter(),
                        },
                    },
                };

                modsButton = new ScreenFooterButton
                {
                    Text = "Mods",
                    Action = () => buttonClicks++,
                };
                footer.SetButtons(new[] { modsButton }, Array.Empty<ShearedButton>(), Direction.Vertical);
                footer.Show();
                overlay.ShowForBeatmap(createTimedBeatmap(), new OsuModPractice());
            });

            AddUntilStep("overlay and footer visible", () =>
                overlay.State.Value == Visibility.Visible
                && footer.State.Value == Visibility.Visible
                && modsButton.IsLoaded
                && overlay.HasActivePreview);

            AddWaitStep("wait for transitions", 10);

            AddStep("click lower part of footer button", () =>
            {
                var quad = modsButton.ScreenSpaceDrawQuad;
                // Bottom half (inside ScreenFooter's 50px height).
                InputManager.MoveMouseTo(new Vector2(quad.Centre.X, quad.BottomLeft.Y - 25));
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("lower click pressed button and kept popup open", () =>
                buttonClicks == 1 && overlay.State.Value == Visibility.Visible);

            AddStep("click top strip of footer button", () =>
            {
                var quad = modsButton.ScreenSpaceDrawQuad;
                var footerQuad = footer.ScreenSpaceDrawQuad;
                // Top strip above ScreenFooter's top edge (sticks up ~15px).
                float topStripY = (quad.TopLeft.Y + footerQuad.TopLeft.Y) * 0.5f;
                // Account for shear: top edge shifts right by SHEAR.X * height.
                float topStripX = (quad.TopLeft.X + quad.TopRight.X) * 0.5f;
                InputManager.MoveMouseTo(new Vector2(topStripX, topStripY));
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("top strip click pressed button and kept popup open", () =>
                buttonClicks == 2 && overlay.State.Value == Visibility.Visible);

            AddStep("click dimmed backdrop outside card and footer", () =>
            {
                InputManager.MoveMouseTo(overlay.ScreenSpaceDrawQuad.TopLeft + new Vector2(10, 10));
                InputManager.Click(MouseButton.Left);
            });

            AddUntilStep("backdrop click closed popup", () => overlay.State.Value == Visibility.Hidden);
        }

        [Test]
        public void TestDifficultyBarsStayIdenticalAcrossFramesWhilePlaying()
        {
            setupOverlay(withKiai: true);

            PracticeSummaryTimeline timeline = null!;
            float[] expectedBins = Array.Empty<float>();
            long versionBeforePlay = 0;

            // Exercise mod toggles and zoom-in/zoom-out so all 3 triple-buffered draw nodes see multiple rebins.
            AddStep("toggle DT on", () => SelectedMods.Value = new Mod[] { new OsuModDoubleTime() });
            AddUntilStep("DT preview ready", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddStep("toggle DT off", () => SelectedMods.Value = Array.Empty<Mod>());
            AddUntilStep("nomod preview ready", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddStep("zoom in then back out", () =>
            {
                timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                var quad = timeline.ScreenSpaceDrawQuad;
                InputManager.MoveMouseTo(quad.Centre);
                InputManager.ScrollVerticalBy(5);
                InputManager.ScrollVerticalBy(-20);
            });

            AddWaitStep("let all draw nodes sync after rebin", 6);

            AddStep("start preview playback and snapshot bars", () =>
            {
                expectedBins = timeline.DifficultyBins!.ToArray();
                versionBeforePlay = timeline.DifficultyGraphVersion;
                InputManager.MoveMouseTo(overlay.ScreenSpaceDrawQuad.TopLeft + new Vector2(5));
                InputManager.Key(Key.Space);
            });

            AddUntilStep("preview is playing", () => overlay.IsPreviewPlaying);

            for (int i = 0; i < 12; i++)
            {
                int frame = i + 1;
                AddWaitStep($"advance frame {frame}", 1);
                AddAssert($"frame {frame}: bars and all draw nodes unchanged", () =>
                    timeline.DifficultyGraphVersion == versionBeforePlay
                    && timeline.DifficultyBins != null
                    && timeline.DifficultyBins.SequenceEqual(expectedBins)
                    && allDifficultyDrawNodesMatch(timeline, expectedBins));
            }

            AddStep("pause preview", () => InputManager.Key(Key.Space));
        }

        [Test]
        public void TestToggleSpeedModsWithHiddenWhilePlayingKeepsPreviewAndMatchesTrackRate()
        {
            WorkingBeatmap working = null!;

            AddStep("create overlay with audio-backed beatmap", () =>
            {
                SelectedMods.Value = new Mod[] { new OsuModHidden() };
                working = CreateWorkingBeatmap(createTimedBeatmapData(withKiai: true));
                Beatmap.Value = working;

                Child = overlay = new PracticeSetupOverlay
                {
                    StartPracticeRequested = m => launched = m,
                };

                overlay.ShowForBeatmap(working, new OsuModPractice());
            });

            AddUntilStep("initial HD preview loaded", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddStep("start preview playback", () => InputManager.Key(Key.Space));
            AddUntilStep("preview playing with HD", () => overlay.IsPreviewPlaying && Math.Abs(overlay.PreviewTrackRate - 1.0) < 0.01);

            // Speed-only switches keep the built preview (its clock follows the track rate); removing HD rebuilds it.
            (string label, Func<Mod[]> mods, double expectedRate, bool expectRebuild)[] steps =
            {
                ("HD + DT", () => new Mod[] { new OsuModHidden(), new OsuModDoubleTime() }, 1.5, false),
                ("HD + HT", () => new Mod[] { new OsuModHidden(), new OsuModHalfTime() }, 0.75, false),
                ("HD only", () => new Mod[] { new OsuModHidden() }, 1.0, false),
                ("HD + DT again", () => new Mod[] { new OsuModHidden(), new OsuModDoubleTime() }, 1.5, false),
                ("HD + HT again", () => new Mod[] { new OsuModHidden(), new OsuModHalfTime() }, 0.75, false),
                ("nomod", Array.Empty<Mod>, 1.0, true),
            };

            foreach (var step in steps)
            {
                int rebuildsBefore = 0;
                double switchTime = 0;

                AddStep($"switch to {step.label}", () =>
                {
                    rebuildsBefore = overlay.PreviewRebuildCount;
                    switchTime = Time.Current;
                    SelectedMods.Value = step.mods();
                });

                if (step.expectRebuild)
                {
                    AddUntilStep($"{step.label} rebuilt without crashing", () =>
                        overlay.PreviewRebuildCount > rebuildsBefore && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);
                }
                else
                {
                    AddUntilStep($"{step.label} past the mod debounce", () => Time.Current > switchTime + 500);
                    AddAssert($"{step.label} kept the built preview", () =>
                        overlay.PreviewRebuildCount == rebuildsBefore && overlay.HasActivePreview);
                }

                AddUntilStep($"{step.label} keeps playing with rate {step.expectedRate}", () =>
                    overlay.IsPreviewPlaying && Math.Abs(overlay.PreviewTrackRate - step.expectedRate) < 0.01);
            }
        }

        [Test]
        public void TestModsWithoutPreviewEffectKeepPreview()
        {
            setupOverlay();

            (string label, Func<Mod[]> mods, bool expectRebuild)[] steps =
            {
                ("NF", () => new Mod[] { new OsuModNoFail() }, false),
                ("NF + SO", () => new Mod[] { new OsuModNoFail(), new OsuModSpunOut() }, false),
                ("RX", () => new Mod[] { new OsuModRelax() }, false),
                ("PF", () => new Mod[] { new OsuModPerfect() }, false),
                ("HD", () => new Mod[] { new OsuModHidden() }, true),
                ("HD + NF", () => new Mod[] { new OsuModHidden(), new OsuModNoFail() }, false),
                ("nomod", Array.Empty<Mod>, true),
            };

            foreach (var step in steps)
            {
                int rebuildsBefore = 0;
                double switchTime = 0;

                AddStep($"switch to {step.label}", () =>
                {
                    rebuildsBefore = overlay.PreviewRebuildCount;
                    switchTime = Time.Current;
                    SelectedMods.Value = step.mods();
                });

                if (step.expectRebuild)
                {
                    AddUntilStep($"{step.label} rebuilt", () =>
                        overlay.PreviewRebuildCount > rebuildsBefore && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);
                }
                else
                {
                    AddUntilStep($"{step.label} past the mod debounce", () => Time.Current > switchTime + 500);
                    AddAssert($"{step.label} kept the built preview", () => overlay.PreviewRebuildCount == rebuildsBefore && overlay.HasActivePreview);
                }
            }
        }

        [Test]
        public void TestModToggledBackBeforeBuildLandsKeepsDisplayedMods()
        {
            setupOverlay();

            int rebuildsBefore = 0;

            AddStep("enable HD", () =>
            {
                rebuildsBefore = overlay.PreviewRebuildCount;
                SelectedMods.Value = new Mod[] { new OsuModHidden() };
            });

            AddUntilStep("HD build started", () => !overlay.IsPreviewCaughtUp);
            AddStep("disable HD before it lands", () => SelectedMods.Value = Array.Empty<Mod>());

            double toggleTime = 0;
            AddStep("note time", () => toggleTime = Time.Current);
            AddUntilStep("settled", () => Time.Current > toggleTime + 1000 && overlay.IsPreviewCaughtUp);
            AddAssert("displayed preview has no HD", () =>
                overlay.ChildrenOfType<DrawableRuleset>().All(r => !r.Mods.OfType<OsuModHidden>().Any()));
            AddAssert("cancelled build never swapped in", () => overlay.PreviewRebuildCount == rebuildsBefore);
        }

        [Test]
        public void TestPreviewRebuildLoadFailureKeepsOldPreview()
        {
            setupOverlay();

            DrawableRuleset? initialRuleset = null;

            AddStep("capture active ruleset and equip throwing mod", () =>
            {
                initialRuleset = overlay.ChildrenOfType<DrawableRuleset>().Single();
                SelectedMods.Value = new Mod[] { new ThrowingConfigMod() };
            });

            AddUntilStep("failed rebuild settled without crashing", () => overlay.IsPreviewCaughtUp);

            AddAssert("old preview ruleset kept intact", () =>
                overlay.HasActivePreview
                && ReferenceEquals(overlay.ChildrenOfType<DrawableRuleset>().Single(), initialRuleset));
        }

        [Test]
        public void TestEditableClockDisplayFormatsCancelAndShortcutBlocking()
        {
            setupOverlay(withKiai: true);

            PracticeSummaryTimeline timeline = null!;
            PracticeSetupOverlay.ClockDisplayControl clock = null!;

            AddStep("locate timeline and clock control", () =>
            {
                timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                clock = overlay.ChildrenOfType<PracticeSetupOverlay.ClockDisplayControl>().Single();
            });

            AddStep("click clock to enter edit mode", () =>
            {
                InputManager.MoveMouseTo(clock);
                InputManager.Click(MouseButton.Left);
            });

            AddUntilStep("clock textbox focused", () =>
                overlay.IsEditingClock && InputManager.FocusedDrawable == clock.InputTextBox);

            AddStep("press popup shortcuts while typing", () =>
            {
                InputManager.Key(Key.Right);
                InputManager.Key(Key.Left);
                InputManager.Key(Key.Space);
            });

            AddAssert("shortcuts did not move playhead or start playback", () =>
                overlay.IsEditingClock
                && !overlay.IsPreviewPlaying
                && Math.Abs(timeline.PlayheadMs - 1_000) < 0.5);

            void editAndCommit(string input, double expectedMs, string desc)
            {
                AddStep($"commit clock '{input}' ({desc})", () =>
                {
                    if (!overlay.IsEditingClock)
                    {
                        InputManager.MoveMouseTo(clock);
                        InputManager.Click(MouseButton.Left);
                    }
                });
                AddUntilStep($"clock focused for {desc}", () => overlay.IsEditingClock && InputManager.FocusedDrawable == clock.InputTextBox);
                AddStep($"enter '{input}'", () =>
                {
                    clock.InputTextBox.Text = input;
                    InputManager.Key(Key.Enter);
                });
                AddAssert($"playhead moved to {expectedMs} ({desc})", () =>
                    !overlay.IsEditingClock && Math.Abs(timeline.PlayheadMs - expectedMs) < 0.5);
            }

            editAndCommit("00:15:250", 15_250, "mm:ss:fff");
            editAndCommit("00:22.500", 22_500, "mm:ss.fff");
            editAndCommit("0:30", 30_000, "m:ss");
            editAndCommit("12345", 12_345, "plain milliseconds");
            editAndCommit("00:41:168 (1,2,3) - ", 41_168, "editor timestamp with selection");
            editAndCommit("99:00:000", 59_000, "clamped to timeline end");
            editAndCommit("not-a-time", 59_000, "invalid input reverts");

            // Escape cancels edit without closing the popup.
            AddStep("open edit and press Escape", () =>
            {
                InputManager.MoveMouseTo(clock);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("clock focused before Escape", () => overlay.IsEditingClock && InputManager.FocusedDrawable == clock.InputTextBox);
            AddStep("type valid time then press Escape", () =>
            {
                clock.InputTextBox.Text = "00:05:000";
                InputManager.Key(Key.Escape);
            });
            AddAssert("Escape cancelled edit, kept popup open, did not seek", () =>
                !overlay.IsEditingClock
                && overlay.State.Value == Visibility.Visible
                && Math.Abs(timeline.PlayheadMs - 59_000) < 0.5);

            // Clicking away cancels edit without seeking.
            AddStep("open edit then click away inside card", () =>
            {
                InputManager.MoveMouseTo(clock);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("clock focused before click away", () => overlay.IsEditingClock && InputManager.FocusedDrawable == clock.InputTextBox);
            AddStep("type valid time then click title", () =>
            {
                clock.InputTextBox.Text = "00:05:000";
                var title = overlay.ChildrenOfType<OsuSpriteText>().First(t => t.Text.ToString() == "Practice setup");
                InputManager.MoveMouseTo(title);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("click away cancelled edit, kept popup open, did not seek", () =>
                !overlay.IsEditingClock
                && overlay.State.Value == Visibility.Visible
                && Math.Abs(timeline.PlayheadMs - 59_000) < 0.5);
        }

        [Test]
        public void TestPracticeStarRatingPillMatchesLoaderAndUpdates()
        {
            WorkingBeatmap working = null!;

            double expectedPracticeStars(double s, double e, int loops, bool playIntro, bool continueAfter, params Mod[] extraMods)
            {
                var ruleset = new OsuRuleset();
                var pMod = new OsuModPractice
                {
                    StartTime = { Value = s },
                    EndTime = { Value = e },
                    LoopCount = { Value = loops },
                    PlayIntro = { Value = playIntro },
                    ContinueAfterLoop = { Value = continueAfter },
                    BeatmapMD5 = { Value = working.BeatmapInfo.MD5Hash },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };
                var all = extraMods.Append<Mod>(pMod).ToArray();
                return ruleset.CreateDifficultyCalculator(working).Calculate(all).StarRating;
            }

            AddStep("create overlay with varied-difficulty beatmap", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();

                var beatmap = new Beatmap
                {
                    BeatmapInfo =
                    {
                        Ruleset = new OsuRuleset().RulesetInfo,
                        Length = 60_000,
                    },
                };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
                beatmap.ControlPointInfo.Add(20_000, new EffectControlPoint { KiaiMode = true });
                beatmap.ControlPointInfo.Add(35_000, new EffectControlPoint { KiaiMode = false });

                // Sparse easy intro (1s..19s).
                for (int t = 1_000; t <= 19_000; t += 1_000)
                    beatmap.HitObjects.Add(new HitCircle { StartTime = t, Position = new Vector2(200, 192) });

                // Fast jump kiai section (20s..35s).
                for (int t = 20_000; t <= 35_000; t += 150)
                {
                    bool flip = t / 150 % 2 == 0;
                    beatmap.HitObjects.Add(new HitCircle { StartTime = t, Position = new Vector2(flip ? 80 : 430, flip ? 70 : 310) });
                }

                // Sparse easy outro (36s..58s).
                for (int t = 36_000; t <= 58_000; t += 1_000)
                    beatmap.HitObjects.Add(new HitCircle { StartTime = t, Position = new Vector2(260, 192) });

                working = new TestWorkingBeatmap(beatmap);
                Child = overlay = new PracticeSetupOverlay();
                overlay.ShowForBeatmap(working, new OsuModPractice());
            });

            AddUntilStep("initial star rating computed", () => overlay.IsPracticeStarRatingReady && overlay.CurrentStarDifficulty.Stars > 0);
            AddAssert("initial star rating matches practice calculator", () =>
                overlay.CurrentStarDifficulty.Stars, () => Is.EqualTo(expectedPracticeStars(1_000, 58_000, 1, true, true)).Within(0.01));

            double srBeforeChange = 0;

            AddStep("select easy intro section (1s..19s) with intro/outro off", () =>
            {
                srBeforeChange = overlay.CurrentStarDifficulty.Stars;
                overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play intro").Current.Value = false;
                overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play outro").Current.Value = false;
            });

            commitFormField("Section start", "00:01:000");
            commitFormField("Section end", "00:19:000");

            AddAssert("keeps old star rating while debounced calculation is pending", () =>
                !overlay.IsPracticeStarRatingReady && Math.Abs(overlay.CurrentStarDifficulty.Stars - srBeforeChange) < 0.01);

            AddUntilStep("easy section star rating computed", () => overlay.IsPracticeStarRatingReady);
            AddAssert("easy section star rating matches calculator and dropped below full map", () =>
            {
                double expected = expectedPracticeStars(1_000, 19_000, 1, false, false);
                return Math.Abs(overlay.CurrentStarDifficulty.Stars - expected) < 0.01 && expected < srBeforeChange - 0.5;
            });

            // Switch to hard kiai section and increase loops.
            selectDropdownOption("Kiai 1 · 0:20–0:35");
            openLoops();
            commitFormField("Loop count", "3");
            closeLoops();

            AddUntilStep("looped kiai star rating computed", () => overlay.IsPracticeStarRatingReady);
            AddAssert("looped kiai star rating matches calculator", () =>
                overlay.CurrentStarDifficulty.Stars, () => Is.EqualTo(expectedPracticeStars(20_000, 35_000, 3, false, false)).Within(0.01));

            // Toggle Play intro back on -> star rating recomputes.
            AddStep("enable Play intro", () =>
                overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play intro").Current.Value = true);
            AddUntilStep("star rating updated after setting toggle", () => overlay.IsPracticeStarRatingReady);
            AddAssert("setting toggle star rating matches calculator", () =>
                overlay.CurrentStarDifficulty.Stars, () => Is.EqualTo(expectedPracticeStars(20_000, 35_000, 3, true, false)).Within(0.01));

            // Equip DT -> star rating increases and matches calculator.
            double srBeforeDt = 0;
            AddStep("equip DT", () =>
            {
                srBeforeDt = overlay.CurrentStarDifficulty.Stars;
                SelectedMods.Value = new Mod[] { new OsuModDoubleTime() };
            });
            AddUntilStep("DT star rating computed", () => overlay.IsPracticeStarRatingReady);
            AddAssert("DT star rating matches calculator and increased", () =>
            {
                double expected = expectedPracticeStars(20_000, 35_000, 3, true, false, new OsuModDoubleTime());
                return Math.Abs(overlay.CurrentStarDifficulty.Stars - expected) < 0.01 && expected > srBeforeDt + 0.5;
            });
        }

        [Test]
        public void TestStarRatingPillFixedPositionAcrossPercentages()
        {
            setupOverlay(withKiai: true);

            StarRatingDisplay pill = null!;
            OsuSpriteText percent = null!;
            float pillXAt0 = 0;

            AddUntilStep("star rating pill visible", () => overlay.IsPracticeStarRatingReady && overlay.CurrentStarDifficulty.Stars > 0);

            AddStep("seek to 0% and record pill position", () =>
            {
                overlay.SeekPreviewTo(0);
                pill = overlay.ChildrenOfType<StarRatingDisplay>().Single();
                percent = pill.Parent!.ChildrenOfType<OsuSpriteText>().First(t => t.Text.ToString().EndsWith('%'));
            });

            AddAssert("percent shows 0%", () => percent.Text.ToString() == "0%");
            AddStep("record pill X at 0%", () => pillXAt0 = pill.ScreenSpaceDrawQuad.TopLeft.X);

            AddStep("seek to ~41%", () => overlay.SeekPreviewTo(24_200));
            AddAssert("percent shows two digits and pill X unchanged", () =>
                percent.Text.ToString() == "41%"
                && Math.Abs(pill.ScreenSpaceDrawQuad.TopLeft.X - pillXAt0) < 0.01f
                && percent.ScreenSpaceDrawQuad.TopRight.X < pill.ScreenSpaceDrawQuad.TopLeft.X);

            AddStep("seek to 100%", () => overlay.SeekPreviewTo(59_000));
            AddAssert("percent shows 100%, pill X unchanged and no overlap", () =>
                percent.Text.ToString() == "100%"
                && Math.Abs(pill.ScreenSpaceDrawQuad.TopLeft.X - pillXAt0) < 0.01f
                && percent.ScreenSpaceDrawQuad.TopRight.X + 2f < pill.ScreenSpaceDrawQuad.TopLeft.X);
        }

        private sealed class ThrowingConfigMod : Mod, IReadFromConfig
        {
            public override string Name => "Throwing";
            public override string Acronym => "TH";
            public override LocalisableString Description => "Test mod that throws on ruleset load.";
            [Obsolete]
            public override double ScoreMultiplier => 1;
            public override ModType Type => ModType.Fun;

            public void ReadFromConfig(OsuConfigManager config) => throw new InvalidOperationException("Simulated ruleset load failure.");
        }

        private static WorkingBeatmap createSecondBeatmap()
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    Ruleset = new OsuRuleset().RulesetInfo,
                    Length = 45_000,
                },
            };

            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 400 });

            for (int t = 1500; t <= 43_000; t += 400)
            {
                beatmap.HitObjects.Add(new HitCircle
                {
                    StartTime = t,
                    Position = new Vector2(100 + (t / 400 % 5) * 70, 140 + (t / 800 % 3) * 55),
                });
            }

            return new TestWorkingBeatmap(beatmap);
        }

        private static WorkingBeatmap createEmptyBeatmap()
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    Ruleset = new OsuRuleset().RulesetInfo,
                    Length = 10_000,
                },
            };

            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            return new TestWorkingBeatmap(beatmap);
        }

        private static WorkingBeatmap createSingleObjectBeatmap()
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    Ruleset = new OsuRuleset().RulesetInfo,
                    Length = 2_000,
                },
            };

            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            beatmap.HitObjects.Add(new HitCircle { StartTime = 1_000, Position = new Vector2(256, 192) });
            return new TestWorkingBeatmap(beatmap);
        }

        private static WorkingBeatmap createSparseBeatmap()
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    Ruleset = new OsuRuleset().RulesetInfo,
                    Length = 60_000,
                },
            };

            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            beatmap.HitObjects.Add(new HitCircle { StartTime = 1_000, Position = new Vector2(180, 192) });
            beatmap.HitObjects.Add(new HitCircle { StartTime = 50_000, Position = new Vector2(320, 192) });
            return new TestWorkingBeatmap(beatmap);
        }

        [Test]
        public void TestNoRebuildWhileHiddenAndDebounceCollapsesModChanges()
        {
            setupOverlay(withKiai: true);

            int rebuildsBeforeHide = 0;

            AddStep("hide overlay and cycle mods 5 times while hidden", () =>
            {
                rebuildsBeforeHide = overlay.PreviewRebuildCount;
                overlay.Hide();
            });

            AddUntilStep("overlay hidden", () => overlay.State.Value == Visibility.Hidden);

            AddStep("change mods 5 times while hidden", () =>
            {
                SelectedMods.Value = new Mod[] { new OsuModDoubleTime() };
                SelectedMods.Value = new Mod[] { new OsuModHardRock() };
                SelectedMods.Value = new Mod[] { new OsuModHidden() };
                SelectedMods.Value = new Mod[] { new OsuModEasy() };
                SelectedMods.Value = Array.Empty<Mod>();
            });

            AddWaitStep("wait past debounce window", 20);
            AddAssert("no rebuild occurred while hidden", () =>
                overlay.PreviewRebuildCount == rebuildsBeforeHide && !overlay.HasActivePreview);

            int rebuildsAfterReopen = 0;

            AddStep("reopen overlay", () => overlay.ShowForBeatmap(createTimedBeatmap(withKiai: true), new OsuModPractice()));
            AddUntilStep("reopened overlay ready", () =>
                overlay.State.Value == Visibility.Visible && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddStep("fire 5 rapid mod changes while visible", () =>
            {
                rebuildsAfterReopen = overlay.PreviewRebuildCount;
                SelectedMods.Value = new Mod[] { new OsuModDoubleTime() };
                SelectedMods.Value = new Mod[] { new OsuModHardRock() };
                SelectedMods.Value = new Mod[] { new OsuModDoubleTime(), new OsuModHardRock() };
                SelectedMods.Value = new Mod[] { new OsuModHidden(), new OsuModHardRock() };
                SelectedMods.Value = new Mod[] { new OsuModDoubleTime(), new OsuModHardRock(), new OsuModHidden() };
            });

            AddUntilStep("debounced mod rebuild settled", () =>
                overlay.PreviewRebuildCount > rebuildsAfterReopen && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddAssert("5 rapid mod changes collapsed into 1 rebuild", () =>
                overlay.PreviewRebuildCount, () => Is.EqualTo(rebuildsAfterReopen + 1));
        }

        [Test]
        public void TestMemoryReleasedAfterPopOut()
        {
            setupOverlay(withKiai: true);
            AddUntilStep("star rating ready before hide", () => overlay.IsPracticeStarRatingReady);

            AddStep("hide overlay", () => overlay.Hide());
            AddUntilStep("overlay hidden", () => overlay.State.Value == Visibility.Hidden);

            AddAssert("beatmap, preview, background, timeline arrays and cached mods released on PopOut", () =>
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                object? getField(object target, string name) => target.GetType().GetField(name, flags)!.GetValue(target);

                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                var preview = overlay.ChildrenOfType<PracticePreviewPlayfield>().Single();
                var bgContainer = (Container)getField(preview, "backgroundContainer")!;

                return getField(overlay, "workingBeatmap") == null
                       && getField(overlay, "sourceBeatmap") == null
                       && getField(overlay, "cachedRuleset") == null
                       && getField(overlay, "cachedObjectSpans") == null
                       && getField(overlay, "builtPreviewBeatmap") == null
                       && getField(overlay, "builtAutoplayScore") == null
                       && getField(overlay, "builtPreviewMods") == null
                       && getField(overlay, "lastObservedMods") == null
                       && getField(overlay, "previewTrack") == null
                       && getField(overlay, "previewTrackStore") == null
                       && getField(timeline, "difficultyTimes") == null
                       && getField(timeline, "difficultyValues") == null
                       && getField(timeline, "difficultyBins") == null
                       && ((Container)getField(timeline, "kiaiContainer")!).Count == 0
                       && !preview.HasActiveRuleset
                       && bgContainer.Count == 0;
            });

            // Reopening must cleanly recreate everything.
            AddStep("reopen overlay for beatmap", () => overlay.ShowForBeatmap(createTimedBeatmap(withKiai: true), new OsuModPractice()));
            AddUntilStep("reopened overlay fully loaded", () =>
                overlay.State.Value == Visibility.Visible
                && overlay.HasActivePreview
                && overlay.IsPreviewCaughtUp
                && overlay.IsDifficultyGraphReady
                && overlay.IsPracticeStarRatingReady);
        }

        [Test]
        public void TestSelectionUndoRedoHistory()
        {
            setupOverlay(withKiai: true);

            double initialStart = 0;
            double initialEnd = 0;

            AddStep("record initial range", () =>
            {
                initialStart = overlay.StartTimeMs;
                initialEnd = overlay.EndTimeMs;
            });

            selectDropdownOption("Kiai 1 · 0:10–0:20");
            AddAssert("kiai selection recorded 1 undo entry", () =>
                Math.Abs(overlay.StartTimeMs - 10_000) < 0.5
                && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5
                && overlay.UndoHistoryCount == 1);

            commitFormField("Section end", "00:25:000");
            AddAssert("text commit recorded 2nd undo entry", () =>
                Math.Abs(overlay.EndTimeMs - 25_000) < 0.5
                && overlay.UndoHistoryCount == 2);

            AddStep("drag right edge in multiple steps to ~30s", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float totalMs = (float)timeline.TotalLengthMs;
                float midY = timeline.DrawHeight * 0.5f;

                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(25_000f / totalMs * timeline.DrawWidth, midY)));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(27_000f / totalMs * timeline.DrawWidth, midY)));
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(29_000f / totalMs * timeline.DrawWidth, midY)));
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(30_000f / totalMs * timeline.DrawWidth, midY)));
                InputManager.ReleaseButton(MouseButton.Left);
            });

            double draggedEnd = 0;
            AddAssert("multi-tick drag recorded exactly 1 undo entry", () =>
            {
                draggedEnd = overlay.EndTimeMs;
                return draggedEnd > 27_000 && overlay.UndoHistoryCount == 3;
            });

            AddStep("press Ctrl+Z to undo drag", () =>
            {
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Z);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("drag undone back to 25s", () => Math.Abs(overlay.EndTimeMs - 25_000) < 0.5 && overlay.RedoHistoryCount == 1);

            AddStep("press Ctrl+Shift+Z to redo drag", () =>
            {
                InputManager.PressKey(Key.LControl);
                InputManager.PressKey(Key.LShift);
                InputManager.Key(Key.Z);
                InputManager.ReleaseKey(Key.LShift);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("drag redone via Ctrl+Shift+Z", () => Math.Abs(overlay.EndTimeMs - draggedEnd) < 0.5 && overlay.RedoHistoryCount == 0);

            AddStep("press Ctrl+Z twice then Ctrl+Y once", () =>
            {
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Z);
                InputManager.Key(Key.Z);
                InputManager.Key(Key.Y);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("Ctrl+Y redone to 25s", () => Math.Abs(overlay.EndTimeMs - 25_000) < 0.5);

            AddStep("focus Section start textbox and press Ctrl+Z", () =>
            {
                var startField = overlay.ChildrenOfType<FormTextBox>().Single(f => f.Caption.ToString() == "Section start");
                var startTb = startField.ChildrenOfType<TextBox>().Single();
                InputManager.MoveMouseTo(startTb);
                InputManager.Click(MouseButton.Left);
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Z);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("Ctrl+Z did not undo selection while textbox was focused", () =>
                Math.Abs(overlay.StartTimeMs - 10_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 25_000) < 0.5);

            AddStep("clear focus and undo remaining entries", () =>
            {
                GetContainingFocusManager()?.ChangeFocus(null);
                Assert.That(overlay.UndoSelection(), Is.True);
                Assert.That(overlay.UndoSelection(), Is.True);
                Assert.That(overlay.UndoSelection(), Is.False);
            });
            AddAssert("back to initial range", () =>
                Math.Abs(overlay.StartTimeMs - initialStart) < 0.5 && Math.Abs(overlay.EndTimeMs - initialEnd) < 0.5);
        }

        [Test]
        public void TestBringToPlayheadSnapsToNearestHitObject()
        {
            setupOverlay(withKiai: true);

            AddAssert("SnapToNearestTime picks closest element via binary search", () =>
            {
                double[] times = { 1000, 1500, 2000, 3000 };
                return PracticeSetupOverlay.SnapToNearestTime(times, 1200) == 1000
                       && PracticeSetupOverlay.SnapToNearestTime(times, 1300) == 1500
                       && PracticeSetupOverlay.SnapToNearestTime(times, 500) == 1000
                       && PracticeSetupOverlay.SnapToNearestTime(times, 5000) == 3000;
            });

            // Beatmap in createTimedBeatmap has hit circles every 500ms from 1000ms to 58000ms.
            AddStep("seek playhead to 10180ms (between 10000 and 10500) and bring start to playhead", () =>
            {
                overlay.SeekPreviewTo(overlay.MapToPreviewTime(10_180));
                overlay.BringStartToPlayhead();
            });
            AddAssert("Section start snapped to 10000ms", () => overlay.StartTimeMs, () => Is.EqualTo(10_000).Within(0.5));

            AddStep("seek playhead to 20320ms (between 20000 and 20500) and bring end to playhead", () =>
            {
                overlay.SeekPreviewTo(overlay.MapToPreviewTime(20_320));
                overlay.BringEndToPlayhead();
            });
            AddAssert("Section end snapped to 20500ms", () => overlay.EndTimeMs, () => Is.EqualTo(20_500).Within(0.5));
        }

        [Test]
        public void TestMovingSectionEdgePastOtherMovesWholeSection()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            AddAssert("initial section is 10_000-20_000", () =>
                Math.Abs(overlay.StartTimeMs - 10_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5);

            // Bring start to playhead past end (35_000): whole 10s section moves to 35_000-45_000.
            AddStep("seek playhead to 35_000 and bring start to playhead", () =>
            {
                overlay.SeekPreviewTo(overlay.MapToPreviewTime(35_000));
                overlay.BringStartToPlayhead();
            });
            AddAssert("section moved to 35_000-45_000 keeping 10s length", () =>
                Math.Abs(overlay.StartTimeMs - 35_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 45_000) < 0.5);

            // Undo restores both edges back to 10_000-20_000.
            AddStep("undo moves back to 10_000-20_000", () => Assert.That(overlay.UndoSelection(), Is.True));
            AddAssert("restored to 10_000-20_000", () =>
                Math.Abs(overlay.StartTimeMs - 10_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5);

            // Typing start past end near map end (55_000 on 59_000 map): start lands at 55_000, end clamped to 59_000.
            commitFormField("Section start", "00:55:000");
            AddAssert("section moved to 55_000-59_000 (clamped to map end)", () =>
                Math.Abs(overlay.StartTimeMs - 55_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 59_000) < 0.5);

            // Typing end before start (20_000): whole 4s section moves to 16_000-20_000.
            commitFormField("Section end", "00:20:000");
            AddAssert("section moved to 16_000-20_000 keeping 4s length", () =>
                Math.Abs(overlay.StartTimeMs - 16_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5);

            // Nudging start past end shifts the whole section forward.
            commitFormField("Section start", "00:19:500");
            AddAssert("section narrowed to 19_500-20_000 (500ms)", () =>
                Math.Abs(overlay.StartTimeMs - 19_500) < 0.5 && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5);

            nudgeField("Section start", Key.Right);
            AddAssert("nudging start onto end shifted whole section to 20_000-20_500", () =>
                Math.Abs(overlay.StartTimeMs - 20_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 20_500) < 0.5);

            nudgeField("Section end", Key.Left);
            AddAssert("nudging end onto start shifted whole section back to 19_500-20_000", () =>
                Math.Abs(overlay.StartTimeMs - 19_500) < 0.5 && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5);
        }

        [Test]
        public void TestPreviewRepeatToggleOffPlaysToEndAndStops()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            AddAssert("repeat defaults to ON with unrolled preview loops", () =>
                overlay.PreviewRepeatValue && overlay.PreviewLoopCount >= 2);

            AddStep("click repeat toggle button to turn loop OFF", () =>
            {
                InputManager.MoveMouseTo(overlay.RepeatButton);
                InputManager.Click(MouseButton.Left);
            });

            AddUntilStep("repeat OFF rebuilds preview with 1 loop", () =>
                !overlay.PreviewRepeatValue && overlay.PreviewLoopCount == 1 && overlay.IsPreviewCaughtUp);

            AddStep("seek just before selection end (19.9s) and start playback", () =>
            {
                overlay.SeekPreviewTo(19_900);
                InputManager.Key(Key.Space);
            });

            AddUntilStep("playhead continues past selection end (20s) without wrapping", () =>
                overlay.IsPreviewPlaying && overlay.PreviewTimeMs > 20_100);

            AddStep("seek near end of timeline (57.9s)", () => overlay.SeekPreviewTo(57_900));

            AddUntilStep("playback stops at end of timeline", () =>
                !overlay.IsPreviewPlaying && overlay.PreviewTimeMs >= 58_000 - 1);

            AddStep("restore repeat toggle ON", () =>
            {
                InputManager.MoveMouseTo(overlay.RepeatButton);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("repeat restored to ON", () => overlay.PreviewRepeatValue);
        }

        private Vector2 timelineScreenPos(double ms, float yFraction = 0.5f)
        {
            var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
            double span = Math.Max(1e-6, timeline.ViewEndMs - timeline.ViewStartMs);
            float normX = (float)Math.Clamp((ms - timeline.ViewStartMs) / span, 0, 1);
            return timeline.ToScreenSpace(new Vector2(normX * timeline.DrawWidth, timeline.DrawHeight * yFraction));
        }

        private void ctrlDragTimeline(double fromMs, double toMs)
        {
            AddStep($"Ctrl+drag timeline {fromMs:0}..{toMs:0}", () =>
            {
                Vector2 startPos = timelineScreenPos(fromMs);
                Vector2 midPos = timelineScreenPos((fromMs + toMs) * 0.5);
                Vector2 endPos = timelineScreenPos(toMs);

                InputManager.PressKey(Key.LControl);
                InputManager.MoveMouseTo(startPos);
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(midPos);
                InputManager.MoveMouseTo(endPos);
                InputManager.ReleaseButton(MouseButton.Left);
                InputManager.ReleaseKey(Key.LControl);
            });
        }

        private void clickTimelineAt(double ms)
        {
            AddStep($"click timeline at {ms:0}", () =>
            {
                InputManager.MoveMouseTo(timelineScreenPos(ms));
                InputManager.Click(MouseButton.Left);
            });
        }

        private void rightClickRemovePartAt(double ms)
        {
            AddStep($"right-click timeline part at {ms:0}", () =>
            {
                InputManager.MoveMouseTo(timelineScreenPos(ms));
                InputManager.Click(MouseButton.Right);
            });

            AddUntilStep("timeline context menu open", () => overlay.ChildrenOfType<OsuContextMenu>().Any(m => m.State == MenuState.Open));

            AddStep("click 'Remove part'", () =>
            {
                var item = overlay.ChildrenOfType<DrawableOsuMenuItem>().Single(i => i.Item.Text.Value.ToString() == "Remove part");
                InputManager.MoveMouseTo(item);
                InputManager.Click(MouseButton.Left);
            });
        }

        [Test]
        public void TestCtrlDragCreatesPartAndRejectsInvalidCases()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");
            openLoops();
            commitFormField("Loop count", "3");
            closeLoops();

            AddAssert("starts with 1 part", () => overlay.Parts.Count == 1 && overlay.ActivePartIndex == 0);

            // Ctrl+drag on empty space creates a 2nd part with loops = 1 and makes it active.
            ctrlDragTimeline(30_000, 40_000);
            AddAssert("2nd part created with loops=1 and active", () =>
                overlay.Parts.Count == 2
                && overlay.ActivePartIndex == 1
                && overlay.LoopCount == 1
                && overlay.StartTimeMs > 29_000 && overlay.StartTimeMs < 31_000
                && overlay.EndTimeMs > 39_000 && overlay.EndTimeMs < 41_000);

            AddAssert("inactive part displays x3 label", () =>
                overlay.ChildrenOfType<PracticeSummaryTimeline.InactivePartOverlay>()
                       .Any(o => o.IsLoopLabelVisible && o.LoopLabelText == "×3"));

            // Rejected: starting Ctrl+drag on an existing part.
            ctrlDragTimeline(15_000, 25_000);
            AddAssert("Ctrl+drag starting on existing part is ignored", () => overlay.Parts.Count == 2);

            // Starting on empty space and dragging into an existing part clamps to the empty gap boundary instead of overlapping.
            ctrlDragTimeline(25_000, 15_000);
            AddAssert("Ctrl+drag into existing part clamps to empty gap without overlapping", () =>
                overlay.Parts.Count == 3
                && Math.Abs(overlay.StartTimeMs - 20_000) < 1
                && overlay.EndTimeMs > 24_000 && overlay.EndTimeMs < 26_000);

            // Rejected: shorter than minimum section length (zoom in so 40ms is > drag threshold in pixels).
            AddStep("zoom into 44s..48s", () => overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().SetView(44_000, 48_000));
            ctrlDragTimeline(45_000, 45_040);
            AddAssert("Ctrl+drag shorter than MIN_SECTION_MS is ignored", () => overlay.Parts.Count == 3);

            // Zoom back out and fill up to MAX_PARTS (8).
            AddStep("zoom back out", () => overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().SetView(0, 59_000));
            ctrlDragTimeline(1_000, 3_000);   // 4
            ctrlDragTimeline(4_000, 6_000);   // 5
            ctrlDragTimeline(7_000, 9_000);   // 6
            ctrlDragTimeline(26_000, 28_000); // 7
            ctrlDragTimeline(43_000, 46_000); // 8

            AddAssert("reached MAX_PARTS (8)", () => overlay.Parts.Count == ModPractice.MAX_PARTS);

            // Rejected: already at 8 parts.
            ctrlDragTimeline(50_000, 55_000);
            AddAssert("9th Ctrl+drag is ignored at MAX_PARTS", () => overlay.Parts.Count == ModPractice.MAX_PARTS);
        }

        [Test]
        public void TestClickInactivePartActivatesAndMovesPlayhead()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");
            openLoops();
            commitFormField("Loop count", "4");
            closeLoops();

            ctrlDragTimeline(35_000, 45_000);
            commitFormField("Section start", "00:35:000");
            commitFormField("Section end", "00:45:000");
            openLoops();
            commitFormField("Loop count", "2");
            closeLoops();

            AddAssert("part 1 is active", () => overlay.Parts.Count == 2 && overlay.ActivePartIndex == 1 && overlay.LoopCount == 2);

            AddStep("seek playhead to 40_000", () => overlay.SeekPreviewTo(overlay.MapToPreviewTime(40_000)));
            AddAssert("playhead at 40_000", () =>
                overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs, () => Is.EqualTo(40_000).Within(1));

            // Click inactive part 0 (10s..20s) at 15_000: activates part 0, updates form fields, AND moves playhead to ~15_000.
            clickTimelineAt(15_000);
            AddAssert("part 0 became active with its range and loops", () =>
                overlay.ActivePartIndex == 0
                && Math.Abs(overlay.StartTimeMs - 10_000) < 0.5
                && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5
                && overlay.LoopCount == 4
                && fieldText("Section start") == "00:10:000"
                && fieldText("Section end") == "00:20:000"
                && overlay.LoopCount == 4);
            AddAssert("playhead moved to clicked position (~15_000) when activating part 0", () =>
                overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs, () => Is.EqualTo(15_000).Within(250));

            // Click inactive part 1 (35s..45s) at 42_000: activates part 1 AND moves playhead to ~42_000.
            clickTimelineAt(42_000);
            AddAssert("part 1 activated and playhead moved to ~42_000", () =>
                overlay.ActivePartIndex == 1
                && Math.Abs(overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs - 42_000) < 250);

            // Clicking empty space keeps normal seek behaviour.
            clickTimelineAt(27_000);
            AddAssert("clicking empty space seeks playhead without changing active part", () =>
                overlay.ActivePartIndex == 1
                && Math.Abs(overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs - 27_000) < 250);
        }

        [Test]
        public void TestNeighbourClampingOnDragTypeAndEdgeCrossing()
        {
            setupOverlay(withKiai: true);
            commitFormField("Section start", "00:05:000");
            commitFormField("Section end", "00:10:000");

            ctrlDragTimeline(20_000, 30_000);
            commitFormField("Section start", "00:20:000");
            commitFormField("Section end", "00:30:000");

            ctrlDragTimeline(40_000, 50_000);
            commitFormField("Section start", "00:40:000");
            commitFormField("Section end", "00:50:000");

            // Activate middle part [20s..30s].
            clickTimelineAt(25_000);
            AddAssert("middle part active", () =>
                overlay.Parts.Count == 3
                && overlay.ActivePartIndex == 1
                && Math.Abs(overlay.StartTimeMs - 20_000) < 0.5
                && Math.Abs(overlay.EndTimeMs - 30_000) < 0.5);

            // Drag active start edge left past left neighbour's end (10s): stops at 10s (touching allowed).
            AddStep("seek playhead to centre of middle part", () => overlay.SeekPreviewTo(overlay.MapToPreviewTime(25_000)));
            AddStep("drag left edge across left neighbour to 6s", () =>
            {
                Vector2 startPos = timelineScreenPos(20_000);
                Vector2 midPos = timelineScreenPos(12_000);
                Vector2 endPos = timelineScreenPos(6_000);

                InputManager.MoveMouseTo(startPos);
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(midPos);
                InputManager.MoveMouseTo(endPos);
                InputManager.ReleaseButton(MouseButton.Left);
            });
            AddAssert("dragged left edge stopped at left neighbour 10_000", () => overlay.StartTimeMs, () => Is.EqualTo(10_000).Within(0.5));

            // Drag active end edge right past right neighbour's start (40s): stops at 40s (touching allowed).
            AddStep("seek playhead to centre of middle part again", () => overlay.SeekPreviewTo(overlay.MapToPreviewTime(25_000)));
            AddStep("drag right edge across right neighbour to 45s", () =>
            {
                Vector2 startPos = timelineScreenPos(30_000);
                Vector2 midPos = timelineScreenPos(38_000);
                Vector2 endPos = timelineScreenPos(45_000);

                InputManager.MoveMouseTo(startPos);
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(midPos);
                InputManager.MoveMouseTo(endPos);
                InputManager.ReleaseButton(MouseButton.Left);
            });
            AddAssert("dragged right edge stopped at right neighbour 40_000", () => overlay.EndTimeMs, () => Is.EqualTo(40_000).Within(0.5));

            // Reset middle part to [20s..30s] and verify typed values clamp to neighbours.
            commitFormField("Section start", "00:20:000");
            commitFormField("Section end", "00:30:000");

            commitFormField("Section start", "00:05:000");
            AddAssert("typed start clamped to left neighbour 10_000", () => overlay.StartTimeMs, () => Is.EqualTo(10_000).Within(0.5));

            commitFormField("Section end", "00:48:000");
            AddAssert("typed end clamped to right neighbour 40_000", () => overlay.EndTimeMs, () => Is.EqualTo(40_000).Within(0.5));

            // Edge-crossing move clamped to neighbours.
            commitFormField("Section start", "00:20:000");
            commitFormField("Section end", "00:30:000");

            // Typing start = 35s (>= old end 30s, length 10s) moves section to 35s..40s (clamped to right neighbour).
            commitFormField("Section start", "00:35:000");
            AddAssert("forward edge-crossing clamped to right neighbour [35_000..40_000]", () =>
                Math.Abs(overlay.StartTimeMs - 35_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 40_000) < 0.5);

            // Typing end = 15s (<= old start 35s, length 5s) moves section to 10s..15s (clamped to left neighbour).
            commitFormField("Section end", "00:15:000");
            AddAssert("backward edge-crossing clamped to left neighbour [10_000..15_000]", () =>
                Math.Abs(overlay.StartTimeMs - 10_000) < 0.5 && Math.Abs(overlay.EndTimeMs - 15_000) < 0.5);

            // Beatmap parts dropdown replaces active part cleanly (Kiai 1 is 10s..20s, fits between 10s and 40s).
            selectDropdownOption("Kiai 1 · 0:10–0:20");
            AddAssert("dropdown replaced active part with Kiai 1", () =>
                overlay.Parts.Count == 3
                && overlay.ActivePartIndex == 1
                && Math.Abs(overlay.StartTimeMs - 10_000) < 0.5
                && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5);
        }

        [Test]
        public void TestRightClickRemovePartAndNearestActivation()
        {
            setupOverlay(withKiai: true);
            commitFormField("Section start", "00:05:000");
            commitFormField("Section end", "00:10:000");

            // Single remaining part: right-click shows "Transition smoothing" without "Remove part".
            AddStep("right-click sole remaining part", () =>
            {
                InputManager.MoveMouseTo(timelineScreenPos(7_500));
                InputManager.Click(MouseButton.Right);
            });
            AddUntilStep("context menu opens with blend toggle only", () =>
                overlay.ChildrenOfType<OsuContextMenu>().Any(m => m.State == MenuState.Open));
            AddAssert("cannot remove last remaining part (no Remove part item)", () =>
            {
                var texts = overlay.ChildrenOfType<DrawableOsuMenuItem>().Select(i => i.Item.Text.Value.ToString()).ToArray();
                return texts.Contains("Transition smoothing") && !texts.Contains("Remove part") && overlay.Parts.Count == 1;
            });
            AddStep("close context menu", () => InputManager.Key(Key.Escape));
            AddUntilStep("context menu closed", () =>
                !overlay.ChildrenOfType<OsuContextMenu>().Any(m => m.State == MenuState.Open));

            // Add part 2 [13s..18s] (gap 3s from part 0) and part 3 [40s..45s] (gap 22s from part 1).
            ctrlDragTimeline(13_000, 18_000);
            commitFormField("Section start", "00:13:000");
            commitFormField("Section end", "00:18:000");

            ctrlDragTimeline(40_000, 45_000);
            commitFormField("Section start", "00:40:000");
            commitFormField("Section end", "00:45:000");

            // Activate middle part [13s..18s] and remove it -> nearest remaining part is [5s..10s] (index 0).
            clickTimelineAt(15_500);
            AddAssert("middle part active before removal", () => overlay.Parts.Count == 3 && overlay.ActivePartIndex == 1);

            rightClickRemovePartAt(15_500);
            AddAssert("active middle part removed and nearest left part activated", () =>
                overlay.Parts.Count == 2
                && overlay.ActivePartIndex == 0
                && Math.Abs(overlay.StartTimeMs - 5_000) < 0.5
                && Math.Abs(overlay.EndTimeMs - 10_000) < 0.5);

            // Remove inactive part [40s..45s] -> 1 part remains, still active at index 0.
            rightClickRemovePartAt(42_500);
            AddAssert("inactive part removed leaving 1 part", () =>
                overlay.Parts.Count == 1
                && overlay.ActivePartIndex == 0
                && Math.Abs(overlay.StartTimeMs - 5_000) < 0.5
                && Math.Abs(overlay.EndTimeMs - 10_000) < 0.5);

            // Cannot remove the last remaining part again.
            AddStep("right-click last remaining part again", () =>
            {
                InputManager.MoveMouseTo(timelineScreenPos(7_500));
                InputManager.Click(MouseButton.Right);
            });
            AddUntilStep("context menu opens without Remove part", () =>
                overlay.ChildrenOfType<OsuContextMenu>().Any(m => m.State == MenuState.Open));
            AddAssert("still no Remove part for last remaining part", () =>
            {
                var texts = overlay.ChildrenOfType<DrawableOsuMenuItem>().Select(i => i.Item.Text.Value.ToString()).ToArray();
                return texts.Contains("Transition smoothing") && !texts.Contains("Remove part") && overlay.Parts.Count == 1;
            });
            AddStep("close context menu", () => InputManager.Key(Key.Escape));
        }

        [Test]
        public void TestMultiPartUndoRedoAndModSetParts()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");
            openLoops();
            commitFormField("Loop count", "3");
            closeLoops();

            // Add part 2 [30s..38s], set loops = 5.
            ctrlDragTimeline(30_000, 38_000);
            commitFormField("Section start", "00:30:000");
            commitFormField("Section end", "00:38:000");
            openLoops();
            commitFormField("Loop count", "5");
            closeLoops();

            // Add part 3 [45s..52s], set loops = 2.
            ctrlDragTimeline(45_000, 52_000);
            commitFormField("Section start", "00:45:000");
            commitFormField("Section end", "00:52:000");
            openLoops();
            commitFormField("Loop count", "2");
            closeLoops();

            AddAssert("3 parts configured", () =>
                overlay.Parts.Count == 3
                && overlay.ActivePartIndex == 2
                && overlay.Parts[0].LoopCount == 3
                && overlay.Parts[1].LoopCount == 5
                && overlay.Parts[2].LoopCount == 2);

            // Remove inactive middle part [30s..38s].
            rightClickRemovePartAt(34_000);
            AddAssert("middle part removed (2 parts, active shifted to index 1)", () =>
                overlay.Parts.Count == 2 && overlay.ActivePartIndex == 1 && Math.Abs(overlay.StartTimeMs - 45_000) < 0.5);

            // Ctrl+Z undoes removal -> restores all 3 parts including loops=5 and activePartIndex=2.
            AddStep("clear focus and press Ctrl+Z to undo removal", () =>
            {
                GetContainingFocusManager()?.ChangeFocus(null);
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Z);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("removal undone: 3 parts restored with loops and active index", () =>
                overlay.Parts.Count == 3
                && overlay.ActivePartIndex == 2
                && Math.Abs(overlay.Parts[1].StartTime - 30_000) < 0.5
                && Math.Abs(overlay.Parts[1].EndTime - 38_000) < 0.5
                && overlay.Parts[1].LoopCount == 5);

            // Ctrl+Shift+Z redoes removal.
            AddStep("press Ctrl+Shift+Z to redo removal", () =>
            {
                InputManager.PressKey(Key.LControl);
                InputManager.PressKey(Key.LShift);
                InputManager.Key(Key.Z);
                InputManager.ReleaseKey(Key.LShift);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("removal redone via Ctrl+Shift+Z", () => overlay.Parts.Count == 2 && overlay.ActivePartIndex == 1);

            // Undo back to 3 parts, then undo the 3rd part edits + add, then redo back with Ctrl+Y.
            AddStep("Ctrl+Z back to 3 parts", () =>
            {
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Z);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("back to 3 parts", () => overlay.Parts.Count == 3 && overlay.ActivePartIndex == 2);

            // Add a 4th part [2s..6s] and immediately undo/redo its creation.
            ctrlDragTimeline(2_000, 6_000);
            AddAssert("4th part added at index 0 and active", () => overlay.Parts.Count == 4 && overlay.ActivePartIndex == 0);

            AddStep("Ctrl+Z undoes add", () =>
            {
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Z);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("add undone: back to 3 parts with index 2 active", () => overlay.Parts.Count == 3 && overlay.ActivePartIndex == 2);

            AddStep("Ctrl+Y redoes add", () =>
            {
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Y);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("add redone via Ctrl+Y: 4 parts with index 0 active", () => overlay.Parts.Count == 4 && overlay.ActivePartIndex == 0);

            // Undo the 4th part so we start practice with the 3 clean parts.
            AddStep("Ctrl+Z back to 3 parts before starting practice", () =>
            {
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Z);
                InputManager.ReleaseKey(Key.LControl);
            });

            AddStep("click Start practice", () =>
            {
                var startBtn = overlay.ChildrenOfType<RoundedButton>().Single(b => b.Text.ToString() == "Start practice");
                InputManager.MoveMouseTo(startBtn);
                InputManager.Click(MouseButton.Left);
            });

            AddUntilStep("overlay hidden", () => overlay.State.Value == Visibility.Hidden);
            AddAssert("launched ModPractice received all 3 parts via SetParts", () =>
            {
                if (launched == null)
                    return false;

                var modParts = launched.GetParts();
                return modParts.Count == 3
                       && Math.Abs(modParts[0].StartTime - 10_000) < 0.5 && Math.Abs(modParts[0].EndTime - 20_000) < 0.5 && modParts[0].LoopCount == 3
                       && Math.Abs(modParts[1].StartTime - 30_000) < 0.5 && Math.Abs(modParts[1].EndTime - 38_000) < 0.5 && modParts[1].LoopCount == 5
                       && Math.Abs(modParts[2].StartTime - 45_000) < 0.5 && Math.Abs(modParts[2].EndTime - 52_000) < 0.5 && modParts[2].LoopCount == 2
                       && !string.IsNullOrEmpty(launched.ExtraParts.Value);
            });
        }

        [Test]
        public void TestToggleRowDisabledStatesNoResizeAndUndoRedo()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            Vector2 cardSize1Part = Vector2.Zero;
            Vector2 previewSize1Part = Vector2.Zero;

            AddStep("record card and preview sizes with 1 part", () =>
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var card = (Drawable)typeof(PracticeSetupOverlay).GetField("cardContainer", flags)!.GetValue(overlay)!;
                var preview = overlay.ChildrenOfType<PracticePreviewPlayfield>().Single();
                cardSize1Part = card.DrawSize;
                previewSize1Part = preview.DrawSize;
            });

            AddAssert("playback toggles stacked, loop fields initially hidden", () =>
            {
                var boxes = overlay.ChildrenOfType<FormCheckBox>().Where(c => c.Caption.ToString().StartsWith("Play", StringComparison.Ordinal)).OrderBy(b => b.ScreenSpaceDrawQuad.TopLeft.Y).ToList();
                if (boxes.Count != 3 || boxes.Any(b => !b.IsPresent) || loopFieldsVisible())
                    return false;

                if (boxes[0].ScreenSpaceDrawQuad.BottomLeft.Y >= boxes[1].ScreenSpaceDrawQuad.TopLeft.Y
                    || boxes[1].ScreenSpaceDrawQuad.BottomLeft.Y >= boxes[2].ScreenSpaceDrawQuad.TopLeft.Y)
                    return false;

                var playOutro = boxes.Single(b => b.Caption.ToString() == "Play outro");

                return !playOutro.IsDisabled
                       && overlay.IsPlayGapsCheckBoxVisible
                       && !overlay.IsPlayGapsCheckBoxEnabled
                       && overlay.PlayGapsValue
                       && overlay.ActiveFadeIn == ModPractice.PracticeFadeStyle.Punchy;
            });

            ctrlDragTimeline(30_000, 40_000);
            AddAssert("Play gaps enabled with 2 parts and popup/preview sizes unchanged", () =>
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var card = (Drawable)typeof(PracticeSetupOverlay).GetField("cardContainer", flags)!.GetValue(overlay)!;
                var preview = overlay.ChildrenOfType<PracticePreviewPlayfield>().Single();

                return overlay.Parts.Count == 2
                       && overlay.IsPlayGapsCheckBoxEnabled
                       && overlay.PlayGapsValue
                       && Math.Abs(card.DrawSize.X - cardSize1Part.X) < 0.5f
                       && Math.Abs(card.DrawSize.Y - cardSize1Part.Y) < 0.5f
                       && Math.Abs(preview.DrawSize.X - previewSize1Part.X) < 0.5f
                       && Math.Abs(preview.DrawSize.Y - previewSize1Part.Y) < 0.5f;
            });

            // Click Play gaps checkbox to toggle OFF.
            AddStep("toggle Play gaps OFF", () =>
            {
                var cb = overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play gaps");
                InputManager.MoveMouseTo(cb);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("PlayGaps is now false", () => !overlay.PlayGapsValue);

            // Undo PlayGaps toggle -> restored to true; redo -> back to false.
            AddStep("Ctrl+Z undoes PlayGaps toggle", () =>
            {
                GetContainingFocusManager()?.ChangeFocus(null);
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Z);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("PlayGaps restored to true after undo", () => overlay.PlayGapsValue);

            AddStep("Ctrl+Y redoes PlayGaps toggle", () =>
            {
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Y);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("PlayGaps back to false after redo", () => !overlay.PlayGapsValue);

            // Loop count change keeps Play outro enabled without resizing and is covered by undo/redo.
            openLoops();
            commitFormField("Loop count", "5");
            closeLoops();
            AddAssert("active part loops=5 keeps exact size", () =>
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var card = (Drawable)typeof(PracticeSetupOverlay).GetField("cardContainer", flags)!.GetValue(overlay)!;
                return overlay.LoopCount == 5
                       && Math.Abs(card.DrawSize.Y - cardSize1Part.Y) < 0.5f;
            });

            AddStep("Ctrl+Z undoes loop count change", () =>
            {
                GetContainingFocusManager()?.ChangeFocus(null);
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Z);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("active part loops restored to 1 after undo", () => overlay.LoopCount == 1);

            AddStep("Ctrl+Shift+Z redoes loop count change", () =>
            {
                InputManager.PressKey(Key.LControl);
                InputManager.PressKey(Key.LShift);
                InputManager.Key(Key.Z);
                InputManager.ReleaseKey(Key.LShift);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("active part loops restored to 5 after redo", () => overlay.LoopCount == 5);

            // Start practice carries PlayGaps = false.
            AddStep("click Start practice", () =>
            {
                var startBtn = overlay.ChildrenOfType<RoundedButton>().Single(b => b.Text.ToString() == "Start practice");
                InputManager.MoveMouseTo(startBtn);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("overlay hidden", () => overlay.State.Value == Visibility.Hidden);
            AddAssert("launched ModPractice carries PlayGaps = false", () => launched != null && !launched.PlayGaps.Value);

            // Reopen with 2 parts, remove 2nd part -> Play gaps disables again without resizing.
            AddStep("reopen with 2 parts", () =>
            {
                var init = new OsuModPractice { PlayGaps = { Value = true } };
                init.SetParts(new[]
                {
                    new ModPractice.PracticePart(10_000, 20_000, 2),
                    new ModPractice.PracticePart(30_000, 40_000, 2),
                });
                overlay.ShowForBeatmap(createTimedBeatmap(withKiai: true), new OsuModPractice(), init);
            });
            AddUntilStep("reopened with 2 parts", () => overlay.State.Value == Visibility.Visible && overlay.IsPlayGapsCheckBoxEnabled);

            rightClickRemovePartAt(35_000);
            AddAssert("Play gaps disabled again after returning to 1 part with exact same popup size", () =>
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var card = (Drawable)typeof(PracticeSetupOverlay).GetField("cardContainer", flags)!.GetValue(overlay)!;
                return overlay.Parts.Count == 1
                       && overlay.IsPlayGapsCheckBoxVisible
                       && !overlay.IsPlayGapsCheckBoxEnabled
                       && Math.Abs(card.DrawSize.X - cardSize1Part.X) < 0.5f
                       && Math.Abs(card.DrawSize.Y - cardSize1Part.Y) < 0.5f;
            });
        }

        [Test]
        public void TestTargetLengthSpreadsAcrossMultipleParts()
        {
            AddStep("create overlay with 2 parts (10s x2, 10s x4), intro/gaps/outro off", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                launched = null;
                Child = overlay = new PracticeSetupOverlay
                {
                    StartPracticeRequested = m => launched = m,
                };

                var init = new OsuModPractice
                {
                    PlayIntro = { Value = false },
                    PlayGaps = { Value = false },
                    ContinueAfterLoop = { Value = false },
                };
                init.SetParts(new[]
                {
                    new ModPractice.PracticePart(10_000, 20_000, 2),
                    new ModPractice.PracticePart(35_000, 45_000, 4),
                });

                overlay.ShowForBeatmap(createTimedBeatmap(withKiai: true), new OsuModPractice(), init);
            });

            AddUntilStep("overlay ready", () => overlay.State.Value == Visibility.Visible && overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            openLoops();
            // Total = 2*10s + 4*10s = 60s = 1:00. Active part is 0 (loops = 2).
            AddAssert("Target length shows total 1:00 and Loops shows active part only (2)", () =>
                fieldText("Target duration") == "1:00"
                && fieldText("Loop count") == "2"
                && overlay.Parts[0].LoopCount == 2
                && overlay.Parts[1].LoopCount == 4);

            // Typing 2:00 doubles total playable parts -> proportional spread scales 2->4 and 4->8.
            commitFormField("Target duration", "2:00");
            AddAssert("Target length 2:00 spreads proportionally across both parts (4 and 8)", () =>
                overlay.Parts[0].LoopCount == 4
                && overlay.Parts[1].LoopCount == 8
                && fieldText("Loop count") == "4"
                && fieldText("Target duration") == "2:00");

            // Undo restores both parts' loop counts.
            AddStep("Ctrl+Z undoes target length spread", () =>
            {
                GetContainingFocusManager()?.ChangeFocus(null);
                InputManager.PressKey(Key.LControl);
                InputManager.Key(Key.Z);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("both parts restored to (2, 4)", () =>
                overlay.Parts[0].LoopCount == 2 && overlay.Parts[1].LoopCount == 4 && fieldText("Target duration") == "1:00");

            closeLoops();
            // Enable PlayGaps (15s gap between 20s and 35s): total becomes 1:15. Typing 2:15 scales parts to 4 and 8 (15s + 40s + 80s = 2:15).
            AddStep("enable PlayGaps", () =>
            {
                var cb = overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play gaps");
                InputManager.MoveMouseTo(cb);
                InputManager.Click(MouseButton.Left);
            });
            openLoops();
            AddAssert("Target length includes 15s gap (1:15)", () =>
                overlay.PlayGapsValue && fieldText("Target duration") == "1:15");

            commitFormField("Target duration", "2:15");
            AddAssert("Target length 2:15 with 15s gap scales parts to (4, 8)", () =>
                overlay.Parts[0].LoopCount == 4 && overlay.Parts[1].LoopCount == 8 && fieldText("Target duration") == "2:15");

            // Editing Loops edits ONLY active part (part 0 -> 3), leaving part 1 at 8.
            commitFormField("Loop count", "3");
            AddAssert("Loops edits only active part (3, 8) and Target length updates to 2:05", () =>
                overlay.Parts[0].LoopCount == 3 && overlay.Parts[1].LoopCount == 8 && fieldText("Target duration") == "2:05");

            // Restore defaults so PatchsuSettings stays clean.
            AddStep("restore intro/outro/gaps defaults", () =>
            {
                var init = new OsuModPractice { PlayIntro = { Value = true }, PlayGaps = { Value = true }, ContinueAfterLoop = { Value = true } };
                overlay.ShowForBeatmap(createTimedBeatmap(withKiai: true), new OsuModPractice(), init);
            });
        }

        [Test]
        public void TestMultiPartFooterFormulaAndTruncationTooltip()
        {
            WorkingBeatmap working = null!;

            AddStep("create overlay", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                working = createTimedBeatmap(withKiai: true);
                Child = overlay = new PracticeSetupOverlay
                {
                    StartPracticeRequested = m => launched = m,
                };
            });

            // 1 part: identical to stock single-part format (includes "intro"/"outro" words).
            AddStep("open with 1 part [10s..20s] x4", () =>
            {
                var init = new OsuModPractice { PlayIntro = { Value = true }, PlayGaps = { Value = true }, ContinueAfterLoop = { Value = true } };
                init.SetParts(new[] { new ModPractice.PracticePart(10_000, 20_000, 4) });
                overlay.ShowForBeatmap(working, new OsuModPractice(), init);
            });
            AddUntilStep("1-part ready", () => overlay.State.Value == Visibility.Visible && overlay.HasActivePreview);
            AddAssert("1-part footer matches single-part format", () =>
                overlay.SummaryText, () => Is.EqualTo("0:10 intro + (0:10 × 4) + 0:39 outro = 1:29"));

            // 2 parts: [10s..20s] x4, [35s..45s] x3 on 59s map -> intro 0:10, gap 0:15, outro 0:14.
            AddStep("open with 2 parts, gaps ON", () =>
            {
                var init = new OsuModPractice { PlayIntro = { Value = true }, PlayGaps = { Value = true }, ContinueAfterLoop = { Value = true } };
                init.SetParts(new[]
                {
                    new ModPractice.PracticePart(10_000, 20_000, 4),
                    new ModPractice.PracticePart(35_000, 45_000, 3),
                });
                overlay.ShowForBeatmap(working, new OsuModPractice(), init);
            });
            AddAssert("2-part footer with gaps ON", () =>
                overlay.SummaryText, () => Is.EqualTo("0:10 + (0:10 × 4) + 0:15 + (0:10 × 3) + 0:14 = 1:49"));

            AddStep("toggle gaps OFF for 2 parts", () =>
            {
                var cb = overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play gaps");
                InputManager.MoveMouseTo(cb);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("2-part footer with gaps OFF omits 0:15 gap", () =>
                overlay.SummaryText, () => Is.EqualTo("0:10 + (0:10 × 4) + (0:10 × 3) + 0:14 = 1:34"));

            // 3 parts: [5s..15s] x2, [25s..35s] x3, [45s..55s] x4 -> intro 0:05, gaps 0:10 & 0:10, outro 0:04.
            AddStep("open with 3 parts, gaps ON", () =>
            {
                var init = new OsuModPractice { PlayIntro = { Value = true }, PlayGaps = { Value = true }, ContinueAfterLoop = { Value = true } };
                init.SetParts(new[]
                {
                    new ModPractice.PracticePart(5_000, 15_000, 2),
                    new ModPractice.PracticePart(25_000, 35_000, 3),
                    new ModPractice.PracticePart(45_000, 55_000, 4),
                });
                overlay.ShowForBeatmap(working, new OsuModPractice(), init);
            });
            AddAssert("3-part footer with gaps ON", () =>
                overlay.SummaryText, () => Is.EqualTo("0:05 + (0:10 × 2) + 0:10 + (0:10 × 3) + 0:10 + (0:10 × 4) + 0:04 = 1:59"));

            AddStep("toggle gaps OFF for 3 parts", () =>
            {
                var cb = overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play gaps");
                InputManager.MoveMouseTo(cb);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("3-part footer with gaps OFF", () =>
                overlay.SummaryText, () => Is.EqualTo("0:05 + (0:10 × 2) + (0:10 × 3) + (0:10 × 4) + 0:04 = 1:39"));

            // Touching parts with gaps ON omit the 0-length gap.
            AddStep("open with 2 touching parts (zero-length gap) and intro/outro off", () =>
            {
                var init = new OsuModPractice { PlayIntro = { Value = false }, PlayGaps = { Value = true }, ContinueAfterLoop = { Value = false } };
                init.SetParts(new[]
                {
                    new ModPractice.PracticePart(10_000, 20_000, 2),
                    new ModPractice.PracticePart(20_000, 30_000, 3),
                });
                overlay.ShowForBeatmap(working, new OsuModPractice(), init);
            });
            AddAssert("zero-length gap omitted", () =>
                overlay.SummaryText, () => Is.EqualTo("(0:10 × 2) + (0:10 × 3) = 0:50"));

            // 8 parts with gaps + intro + outro + DT rate overflows footer width -> truncates with full tooltip on hover.
            AddStep("open with 8 parts + gaps + DT to trigger truncation", () =>
            {
                SelectedMods.Value = new Mod[] { new OsuModDoubleTime() };
                var init = new OsuModPractice { PlayIntro = { Value = true }, PlayGaps = { Value = true }, ContinueAfterLoop = { Value = true } };
                init.SetParts(new[]
                {
                    new ModPractice.PracticePart(2_000, 5_000, 2),
                    new ModPractice.PracticePart(8_000, 11_000, 3),
                    new ModPractice.PracticePart(14_000, 17_000, 4),
                    new ModPractice.PracticePart(20_000, 23_000, 2),
                    new ModPractice.PracticePart(26_000, 29_000, 3),
                    new ModPractice.PracticePart(32_000, 35_000, 4),
                    new ModPractice.PracticePart(38_000, 41_000, 2),
                    new ModPractice.PracticePart(44_000, 47_000, 5),
                });
                overlay.ShowForBeatmap(working, new OsuModPractice(), init);
            });
            AddUntilStep("long 8-part formula truncates and exposes full formula as tooltip", () =>
                overlay.IsFooterTruncated && overlay.FooterTooltipText == overlay.SummaryText && overlay.SummaryText.Contains("at 1.5×", StringComparison.Ordinal));

            AddStep("clear DT mod", () => SelectedMods.Value = Array.Empty<Mod>());
        }

        [Test]
        public void TestUseThisPracticeRestoresMultiPartAndPlayGaps()
        {
            WorkingBeatmap working = null!;
            BeatmapLeaderboardScore practiceRow = null!;

            AddStep("create multi-part practice leaderboard score and overlay", () =>
            {
                working = createTimedBeatmap(withKiai: true);
                var ruleset = new OsuRuleset();

                var scorePracticeMod = new OsuModPractice
                {
                    PlayIntro = { Value = false },
                    PlayGaps = { Value = false },
                    ContinueAfterLoop = { Value = true },
                    BeatmapMD5 = { Value = working.BeatmapInfo.MD5Hash },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };
                scorePracticeMod.SetParts(new[]
                {
                    new ModPractice.PracticePart(5_000, 15_000, 2),
                    new ModPractice.PracticePart(25_000, 35_000, 4),
                    new ModPractice.PracticePart(42_000, 50_000, 3),
                });

                var practiceScore = new ScoreInfo(working.BeatmapInfo, ruleset.RulesetInfo)
                {
                    Passed = true,
                    Rank = ScoreRank.S,
                    Mods = new Mod[] { new OsuModHidden(), scorePracticeMod },
                };

                SelectedMods.Value = Array.Empty<Mod>();

                overlay = new PracticeSetupOverlay
                {
                    StartPracticeRequested = m => launched = m,
                };

                practiceRow = new BeatmapLeaderboardScore(practiceScore, sheared: false)
                {
                    UsePractice = (_, mod) => overlay.ShowForBeatmap(working, new OsuModPractice(), mod),
                };

                Child = new PracticeOverlayTestScope
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = new OsuContextMenuContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Children = new Drawable[] { practiceRow, overlay },
                    },
                };
            });

            AddStep("invoke 'Use this practice' on multi-part practice score", () =>
            {
                var item = ((IHasContextMenu)practiceRow).ContextMenuItems!.Single(i => i.Text.Value.ToString() == "Use this practice");
                item.Action.Value?.Invoke();
            });

            AddUntilStep("overlay visible, preview caught up and star rating ready", () =>
                overlay.State.Value == Visibility.Visible
                && overlay.HasActivePreview
                && overlay.IsPreviewCaughtUp
                && overlay.IsPracticeStarRatingReady);

            AddAssert("all 3 parts, PlayGaps=false, and activePartIndex=0 restored", () =>
                overlay.Parts.Count == 3
                && overlay.ActivePartIndex == 0
                && Math.Abs(overlay.Parts[0].StartTime - 5_000) < 0.5 && Math.Abs(overlay.Parts[0].EndTime - 15_000) < 0.5 && overlay.Parts[0].LoopCount == 2
                && Math.Abs(overlay.Parts[1].StartTime - 25_000) < 0.5 && Math.Abs(overlay.Parts[1].EndTime - 35_000) < 0.5 && overlay.Parts[1].LoopCount == 4
                && Math.Abs(overlay.Parts[2].StartTime - 42_000) < 0.5 && Math.Abs(overlay.Parts[2].EndTime - 50_000) < 0.5 && overlay.Parts[2].LoopCount == 3
                && !overlay.PlayIntroValue
                && !overlay.PlayGapsValue
                && overlay.ContinueAfterLoopValue
                && overlay.IsPlayGapsCheckBoxEnabled
                && overlay.CurrentStarDifficulty.Stars > 0
                && overlay.SummaryText == "(0:10 × 2) + (0:10 × 4) + (0:08 × 3) + 0:09 = 1:33");

            // Restore defaults so PatchsuSettings stays clean.
            AddStep("restore defaults", () =>
            {
                var init = new OsuModPractice { PlayIntro = { Value = true }, PlayGaps = { Value = true }, ContinueAfterLoop = { Value = true } };
                overlay.ShowForBeatmap(working, new OsuModPractice(), init);
            });
        }

        [Test]
        public void TestMultiPartPreviewRepeatOnAndOff()
        {
            AddStep("create overlay with 2 parts ([10s..20s] x3, [35s..45s] x2), PlayGaps=false", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                launched = null;
                Child = overlay = new PracticeSetupOverlay
                {
                    StartPracticeRequested = m => launched = m,
                };

                var init = new OsuModPractice
                {
                    PlayIntro = { Value = true },
                    PlayGaps = { Value = false },
                    ContinueAfterLoop = { Value = true },
                };
                init.SetParts(new[]
                {
                    new ModPractice.PracticePart(10_000, 20_000, 3),
                    new ModPractice.PracticePart(35_000, 45_000, 2),
                });

                overlay.ShowForBeatmap(createTimedBeatmap(withKiai: true), new OsuModPractice(), init);
            });

            AddUntilStep("overlay ready with repeat ON", () =>
                overlay.State.Value == Visibility.Visible
                && overlay.HasActivePreview
                && overlay.IsPreviewCaughtUp
                && overlay.PreviewRepeatValue);

            // Repeat ON: loops only the active part (Part 0: [10s..20s]).
            AddAssert("repeat ON loops active part 0 (22s practice -> 12s timeline)", () =>
                overlay.PreviewLoopCount >= 2
                && Math.Abs(overlay.GetMappedTimelineTime(22_000) - 12_000) < 0.5);

            // Activating Part 1 [35s..45s] while Repeat ON switches the looped preview to Part 1.
            clickTimelineAt(40_000);
            AddUntilStep("preview rebuilt for active part 1", () =>
                overlay.ActivePartIndex == 1 && overlay.IsPreviewCaughtUp);
            AddAssert("repeat ON now loops active part 1 (47s practice -> 37s timeline)", () =>
                overlay.PreviewLoopCount >= 2
                && Math.Abs(overlay.GetMappedTimelineTime(47_000) - 37_000) < 0.5);

            // Turn Repeat OFF with PlayGaps OFF -> builds the real practice run (1 loop per part, PlayGaps OFF).
            // Gap [20s..35s] is removed in the run (59s - 15s = 44s), while clicking into a disabled gap switches
            // lazily to the cached original-map preview.
            AddStep("turn Repeat OFF", () =>
            {
                InputManager.MoveMouseTo(overlay.RepeatButton);
                InputManager.Click(MouseButton.Left);
            });

            AddUntilStep("repeat OFF run preview caught up", () =>
                !overlay.PreviewRepeatValue
                && overlay.PreviewLoopCount == 1
                && !overlay.IsUsingOriginalPreview
                && !overlay.IsPreviewingGap
                && overlay.IsPreviewCaughtUp);

            AddAssert("repeat OFF with PlayGaps OFF uses transformed practice run timeline (44s)", () =>
                Math.Abs(overlay.PreviewTransformedEndMs - 44_000) < 1
                && Math.Abs(overlay.MapToPreviewTime(15_000) - 15_000) < 0.5
                && Math.Abs(overlay.MapToPreviewTime(37_000) - 22_000) < 0.5
                && Math.Abs(overlay.GetMappedTimelineTime(22_000) - 37_000) < 0.5);

            // Clicking into a disabled gap [20s..35s] places the playhead inside the gap and shows the original map.
            clickTimelineAt(27_000);
            AddUntilStep("clicking inside disabled gap loads original map preview at ~27s", () =>
                overlay.IsPreviewingGap
                && overlay.IsUsingOriginalPreview
                && overlay.IsPreviewCaughtUp
                && Math.Abs(overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs - 27_000) < 250
                && Math.Abs(overlay.PreviewTimeMs - 27_000) < 250);

            // Seeking back into Part 0 (19.9s) swaps back to cached practice run with 0 rebuilds;
            // playing across 20s flows continuously through the seam into Part 1 (>= 35s on timeline).
            int rebuildsBeforeExitGap = 0;
            AddStep("seek to 19.9s and start playback", () =>
            {
                rebuildsBeforeExitGap = overlay.PreviewRebuildCount;
                overlay.SeekPreviewTo(19_900);
                InputManager.Key(Key.Space);
            });

            AddUntilStep("playhead crossed into Part 1 (>= 35s) on transformed practice run without rebuild", () =>
                overlay.IsPreviewPlaying
                && !overlay.IsPreviewingGap
                && !overlay.IsUsingOriginalPreview
                && overlay.PreviewRebuildCount == rebuildsBeforeExitGap
                && overlay.PreviewTimeMs >= 20_000
                && overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs >= 35_000);

            // Add a 3rd part [50s..55s] while Repeat OFF -> run preview rebuilds with both gaps skipped (59s - 20s = 39s).
            AddStep("pause and add 3rd part [50s..55s]", () =>
            {
                InputManager.Key(Key.Space);
            });
            ctrlDragTimeline(50_000, 55_000);
            commitFormField("Section start", "00:50:000");
            commitFormField("Section end", "00:55:000");
            AddUntilStep("3-part run preview caught up (39s)", () =>
                !overlay.IsUsingOriginalPreview
                && overlay.IsPreviewCaughtUp
                && Math.Abs(overlay.PreviewTransformedEndMs - 39_000) < 1);

            // Starting playback from inside disabled gap 0 (34.8s) plays original map to 35s, then hands over to run preview.
            AddStep("seek inside disabled gap 0 (34.8s) and start playback", () =>
            {
                overlay.SeekToMapTime(34_800);
                InputManager.Key(Key.Space);
            });
            AddUntilStep("playback from inside gap 0 hands over into Part 1 on run preview", () =>
                overlay.IsPreviewPlaying
                && !overlay.IsPreviewingGap
                && !overlay.IsUsingOriginalPreview
                && overlay.PreviewTimeMs >= 20_000
                && overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs >= 35_000);

            AddStep("seek near Part 1 end (44.9s original -> 29.9s run) while playing", () =>
                overlay.SeekPreviewTo(overlay.MapToPreviewTime(44_900)));
            AddUntilStep("then flows across seam 1 into Part 2 (>= 50s on timeline)", () =>
                overlay.IsPreviewPlaying
                && !overlay.IsPreviewingGap
                && overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs >= 50_000);

            // Seeking near transformed end (38.9s -> 58.9s original) plays to end (39s / 59s) and stops.
            AddStep("seek near transformed end (38.9s)", () => overlay.SeekPreviewTo(38_900));
            AddUntilStep("stops at transformed end (39s / 59s timeline)", () =>
                !overlay.IsPreviewPlaying
                && Math.Abs(overlay.PreviewTimeMs - 39_000) < 1
                && Math.Abs(overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs - 59_000) < 1);

            // Toggle PlayGaps ON while Repeat OFF -> reuses already-cached original preview with 0 rebuilds.
            int rebuildsBeforeToggle = 0;
            AddStep("toggle PlayGaps ON while Repeat OFF", () =>
            {
                rebuildsBeforeToggle = overlay.PreviewRebuildCount;
                var cb = overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play gaps");
                InputManager.MoveMouseTo(cb);
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("PlayGaps ON reuses cached original preview without rebuilding", () =>
                overlay.PlayGapsValue
                && overlay.IsUsingOriginalPreview
                && !overlay.IsPreviewingGap
                && Math.Abs(overlay.PreviewTransformedEndMs - 59_000) < 1
                && overlay.PreviewRebuildCount == rebuildsBeforeToggle);

            AddStep("seek to 19.9s and play into gap", () =>
            {
                overlay.SeekPreviewTo(19_900);
                InputManager.Key(Key.Space);
            });

            AddUntilStep("playhead enters gap [20s..35s]", () =>
            {
                double ph = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs;
                return overlay.IsPreviewPlaying && ph > 20_050 && ph < 35_000;
            });

            // Toggle PlayGaps OFF again -> reuses cached 3-part run preview with 0 rebuilds.
            AddStep("pause and toggle PlayGaps OFF again", () =>
            {
                InputManager.Key(Key.Space);
                overlay.SeekToMapTime(15_000);
                rebuildsBeforeToggle = overlay.PreviewRebuildCount;
                var cb = overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play gaps");
                InputManager.MoveMouseTo(cb);
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("toggling PlayGaps back OFF reuses cached run preview without rebuilding", () =>
                !overlay.PlayGapsValue
                && !overlay.IsUsingOriginalPreview
                && Math.Abs(overlay.PreviewTransformedEndMs - 39_000) < 1
                && overlay.PreviewRebuildCount == rebuildsBeforeToggle);

            AddStep("restore Repeat ON", () =>
            {
                InputManager.MoveMouseTo(overlay.RepeatButton);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("Repeat restored to ON", () => overlay.PreviewRepeatValue);
        }

        [Test]
        public void TestRepeatOffPlayGapsOffPreviewMatchesGameplayBeatmap()
        {
            WorkingBeatmap working = null!;

            AddStep("create overlay with 2 parts ([10s..20s] x3, [35s..45s] x2), PlayGaps=false", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                working = createTimedBeatmap(withKiai: true);
                Child = overlay = new PracticeSetupOverlay();

                var init = new OsuModPractice
                {
                    PlayIntro = { Value = true },
                    PlayGaps = { Value = false },
                    ContinueAfterLoop = { Value = true },
                };
                init.SetParts(new[]
                {
                    new ModPractice.PracticePart(10_000, 20_000, 3),
                    new ModPractice.PracticePart(35_000, 45_000, 2),
                });

                overlay.ShowForBeatmap(working, new OsuModPractice(), init);
            });

            AddUntilStep("overlay ready", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddStep("turn Repeat OFF", () =>
            {
                InputManager.MoveMouseTo(overlay.RepeatButton);
                InputManager.Click(MouseButton.Left);
            });

            AddUntilStep("repeat OFF run preview ready", () =>
                !overlay.PreviewRepeatValue
                && !overlay.IsUsingOriginalPreview
                && overlay.HasActivePreview
                && overlay.IsPreviewCaughtUp);

            AddAssert("preview beatmap hit object times match gameplay ModPractice (1 loop per part, PlayGaps OFF)", () =>
            {
                var gameplayMod = new OsuModPractice
                {
                    PlayIntro = { Value = true },
                    PlayGaps = { Value = false },
                    ContinueAfterLoop = { Value = true },
                    BeatmapMD5 = { Value = working.BeatmapInfo.MD5Hash ?? string.Empty },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };
                gameplayMod.SetParts(new[]
                {
                    new ModPractice.PracticePart(10_000, 20_000, 1),
                    new ModPractice.PracticePart(35_000, 45_000, 1),
                });

                var expectedBeatmap = working.GetPlayableBeatmap(working.BeatmapInfo.Ruleset, new Mod[] { gameplayMod });
                var actualObjects = overlay.ChildrenOfType<DrawableRuleset>().Single().Objects.ToList();

                if (expectedBeatmap.HitObjects.Count != actualObjects.Count || overlay.ActivePreviewBeatmap?.HitObjects.Count != expectedBeatmap.HitObjects.Count)
                    return false;

                for (int i = 0; i < expectedBeatmap.HitObjects.Count; i++)
                {
                    if (Math.Abs(expectedBeatmap.HitObjects[i].StartTime - actualObjects[i].StartTime) > 0.01)
                        return false;
                }

                // Part 1's first object (35_000 original) is shifted to 20_000 so its approach circle appears before Part 0 ends.
                return actualObjects.Any(o => Math.Abs(o.StartTime - 20_000) < 0.01)
                       && Math.Abs(actualObjects[^1].StartTime - 44_000) < 0.01;
            });

            // Toggling PlayGaps ON when original preview hasn't been built yet builds only the original slot once;
            // subsequent OFF -> ON toggles do 0 rebuilds.
            int rebuildsBeforeFirstOn = 0;
            AddStep("toggle PlayGaps ON (first time -> builds original slot once)", () =>
            {
                rebuildsBeforeFirstOn = overlay.PreviewRebuildCount;
                var cb = overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play gaps");
                InputManager.MoveMouseTo(cb);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("original slot built once and caught up", () =>
                overlay.PlayGapsValue
                && overlay.IsUsingOriginalPreview
                && overlay.IsPreviewCaughtUp
                && overlay.PreviewRebuildCount == rebuildsBeforeFirstOn + 1);

            int rebuildsCached = 0;
            AddStep("toggle PlayGaps OFF then ON again", () =>
            {
                rebuildsCached = overlay.PreviewRebuildCount;
                var cb = overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play gaps");
                InputManager.MoveMouseTo(cb);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("back to run preview with 0 rebuilds", () =>
                !overlay.PlayGapsValue && !overlay.IsUsingOriginalPreview && overlay.PreviewRebuildCount == rebuildsCached);

            AddStep("toggle PlayGaps ON again", () =>
            {
                var cb = overlay.ChildrenOfType<FormCheckBox>().Single(c => c.Caption.ToString() == "Play gaps");
                InputManager.MoveMouseTo(cb);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("back to original preview with 0 rebuilds", () =>
                overlay.PlayGapsValue && overlay.IsUsingOriginalPreview && overlay.PreviewRebuildCount == rebuildsCached);

            AddStep("restore Repeat ON", () =>
            {
                InputManager.MoveMouseTo(overlay.RepeatButton);
                InputManager.Click(MouseButton.Left);
            });
        }

        [Test]
        public void TestScrubIntoDisabledGapShowsOriginalMapAndReusesCache()
        {
            WorkingBeatmap working = null!;

            AddStep("create overlay with 2 parts ([10s..20s], [35s..45s]), PlayGaps=false", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                working = createTimedBeatmap(withKiai: true);
                Child = overlay = new PracticeSetupOverlay();

                var init = new OsuModPractice
                {
                    PlayIntro = { Value = true },
                    PlayGaps = { Value = false },
                    ContinueAfterLoop = { Value = true },
                };
                init.SetParts(new[]
                {
                    new ModPractice.PracticePart(10_000, 20_000, 2),
                    new ModPractice.PracticePart(35_000, 45_000, 2),
                });

                overlay.ShowForBeatmap(working, new OsuModPractice(), init);
            });

            AddUntilStep("overlay ready", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddStep("turn Repeat OFF and seek playhead to 15s", () =>
            {
                InputManager.MoveMouseTo(overlay.RepeatButton);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("run preview ready", () =>
                !overlay.PreviewRepeatValue && !overlay.IsUsingOriginalPreview && overlay.IsPreviewCaughtUp);

            AddStep("seek playhead to 15s inside Part 0", () => overlay.SeekToMapTime(15_000));
            AddUntilStep("caught up at 15s", () => overlay.IsPreviewCaughtUp);

            int originalObjCount = 0;
            int runObjCount = 0;
            int rebuildsBeforeGapScrub = 0;

            AddStep("record object counts and scrub playhead from 15s into disabled gap (27s)", () =>
            {
                originalObjCount = working.Beatmap.HitObjects.Count;
                runObjCount = overlay.ChildrenOfType<DrawableRuleset>().Single().Objects.Count();
                rebuildsBeforeGapScrub = overlay.PreviewRebuildCount;

                InputManager.PressKey(Key.LAlt);
                InputManager.MoveMouseTo(timelineScreenPos(15_000));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(timelineScreenPos(22_000));
                InputManager.MoveMouseTo(timelineScreenPos(27_000));
                InputManager.ReleaseButton(MouseButton.Left);
                InputManager.ReleaseKey(Key.LAlt);
            });

            AddUntilStep("original map preview lazily built once and shown in gap (~27s)", () =>
                overlay.IsPreviewingGap
                && overlay.IsUsingOriginalPreview
                && overlay.IsPreviewCaughtUp
                && overlay.PreviewRebuildCount == rebuildsBeforeGapScrub + 1);

            AddAssert("active preview in gap is the original beatmap with unshifted objects and accurate playhead", () =>
            {
                var actualObjects = overlay.ChildrenOfType<DrawableRuleset>().Single().Objects.ToList();
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                return runObjCount < originalObjCount
                       && actualObjects.Count == originalObjCount
                       && Math.Abs(actualObjects[^1].StartTime - 59_000) < 0.01
                       && Math.Abs(timeline.PlayheadMs - 27_000) < 300;
            });

            // Scrub out of the gap into Part 1 (38s) -> instant switch back to cached practice run (0 rebuilds).
            int rebuildsAfterLazyBuild = 0;
            AddStep("scrub from gap (27s) into Part 1 (38s)", () =>
            {
                rebuildsAfterLazyBuild = overlay.PreviewRebuildCount;
                InputManager.PressKey(Key.LAlt);
                InputManager.MoveMouseTo(timelineScreenPos(27_000));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(timelineScreenPos(38_000));
                InputManager.ReleaseButton(MouseButton.Left);
                InputManager.ReleaseKey(Key.LAlt);
            });

            AddUntilStep("back on transformed run preview in Part 1 with 0 rebuilds", () =>
                !overlay.IsPreviewingGap
                && !overlay.IsUsingOriginalPreview
                && overlay.IsPreviewCaughtUp
                && overlay.PreviewRebuildCount == rebuildsAfterLazyBuild
                && overlay.ChildrenOfType<DrawableRuleset>().Single().Objects.Count() == runObjCount
                && Math.Abs(overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs - 38_000) < 300);

            // Scrub back into the gap (25s) -> reuses cached original preview with 0 rebuilds.
            AddStep("scrub back into gap (25s)", () =>
            {
                InputManager.PressKey(Key.LAlt);
                InputManager.MoveMouseTo(timelineScreenPos(38_000));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(timelineScreenPos(25_000));
                InputManager.ReleaseButton(MouseButton.Left);
                InputManager.ReleaseKey(Key.LAlt);
            });

            AddUntilStep("reuses cached original preview in gap with 0 rebuilds", () =>
                overlay.IsPreviewingGap
                && overlay.IsUsingOriginalPreview
                && overlay.IsPreviewCaughtUp
                && overlay.PreviewRebuildCount == rebuildsAfterLazyBuild
                && overlay.ChildrenOfType<DrawableRuleset>().Single().Objects.Count() == originalObjCount
                && Math.Abs(overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs - 25_000) < 300);

            AddStep("restore Repeat ON", () =>
            {
                InputManager.MoveMouseTo(overlay.RepeatButton);
                InputManager.Click(MouseButton.Left);
            });
        }

        [Test]
        public void TestPlaybackFromDisabledGapHandsOverToPracticeRunAtNextPart()
        {
            WorkingBeatmap working = null!;

            AddStep("create overlay with 3 parts ([10s..20s], [35s..45s], [50s..55s]), PlayGaps=false", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                working = createTimedBeatmap(withKiai: true);
                Child = overlay = new PracticeSetupOverlay();

                var init = new OsuModPractice
                {
                    PlayIntro = { Value = true },
                    PlayGaps = { Value = false },
                    ContinueAfterLoop = { Value = true },
                };
                init.SetParts(new[]
                {
                    new ModPractice.PracticePart(10_000, 20_000, 2),
                    new ModPractice.PracticePart(35_000, 45_000, 2),
                    new ModPractice.PracticePart(50_000, 55_000, 2),
                });

                overlay.ShowForBeatmap(working, new OsuModPractice(), init);
            });

            AddUntilStep("overlay ready", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddStep("turn Repeat OFF", () =>
            {
                InputManager.MoveMouseTo(overlay.RepeatButton);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("3-part run preview ready (39s)", () =>
                !overlay.PreviewRepeatValue
                && !overlay.IsUsingOriginalPreview
                && overlay.IsPreviewCaughtUp
                && Math.Abs(overlay.PreviewTransformedEndMs - 39_000) < 1);

            int runObjCount = 0;
            AddStep("seek into disabled gap 0 at 34.75s", () =>
            {
                runObjCount = overlay.ChildrenOfType<DrawableRuleset>().Single().Objects.Count();
                overlay.SeekToMapTime(34_750);
            });
            AddUntilStep("original map preview loaded and caught up in gap", () =>
                overlay.IsPreviewingGap
                && overlay.IsUsingOriginalPreview
                && overlay.IsPreviewCaughtUp
                && overlay.ChildrenOfType<DrawableRuleset>().Single().Objects.Count() == working.Beatmap.HitObjects.Count);

            int rebuildsBeforePlay = 0;
            AddStep("start playback inside disabled gap 0", () =>
            {
                rebuildsBeforePlay = overlay.PreviewRebuildCount;
                InputManager.Key(Key.Space);
            });

            AddAssert("playback starts on original map inside gap", () =>
                overlay.IsPreviewPlaying && overlay.IsPreviewingGap && overlay.IsUsingOriginalPreview);

            AddUntilStep("playback hands over seamlessly to transformed practice run at Part 1 (35s)", () =>
            {
                var dr = overlay.ChildrenOfType<DrawableRuleset>().Single();
                double ph = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs;
                return overlay.IsPreviewPlaying
                       && !overlay.IsPreviewingGap
                       && !overlay.IsUsingOriginalPreview
                       && overlay.PreviewRebuildCount == rebuildsBeforePlay
                       && dr.Objects.Count() == runObjCount
                       && overlay.PreviewTimeMs >= 20_000
                       && ph >= 35_000
                       && ph < 45_000;
            });

            AddStep("seek near Part 1 end (44.85s original -> 29.85s run) while playing", () =>
                overlay.SeekPreviewTo(overlay.MapToPreviewTime(44_850)));

            AddUntilStep("run preview continues across second seam into Part 2 (>= 50s) with 0 rebuilds", () =>
                overlay.IsPreviewPlaying
                && !overlay.IsPreviewingGap
                && !overlay.IsUsingOriginalPreview
                && overlay.PreviewRebuildCount == rebuildsBeforePlay
                && overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs >= 50_000);

            AddStep("pause and restore Repeat ON", () =>
            {
                InputManager.Key(Key.Space);
                InputManager.MoveMouseTo(overlay.RepeatButton);
                InputManager.Click(MouseButton.Left);
            });
        }

        private static bool allDifficultyDrawNodesMatch(PracticeSummaryTimeline timeline, float[] expected)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var graph = typeof(PracticeSummaryTimeline).GetField("difficultyGraph", flags)!.GetValue(timeline)!;
            var nodes = (DrawNode?[])typeof(Drawable).GetField("drawNodes", flags)!.GetValue(graph)!;
            bool anyNode = false;

            for (int i = 0; i < nodes.Length; i++)
            {
                var node = nodes[i];
                if (node == null)
                    continue;

                anyNode = true;
                long lastVer = (long)node.GetType().GetField("lastValuesVersion", flags)!.GetValue(node)!;
                if (lastVer < 0)
                    continue;

                int barCount = (int)node.GetType().GetField("barCount", flags)!.GetValue(node)!;
                if (barCount != expected.Length)
                    return false;

                var barValues = (float[])node.GetType().GetField("barValues", flags)!.GetValue(node)!;
                for (int b = 0; b < barCount; b++)
                {
                    if (barValues[b] != expected[b])
                        return false;
                }
            }

            return anyNode;
        }

        [Test]
        public void TestAltDragScrubsOnlyWithoutMovingSections()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            ctrlDragTimeline(35_000, 45_000);
            commitFormField("Section start", "00:35:000");
            commitFormField("Section end", "00:45:000");

            // Activate Part 0 [10s..20s], seek playhead to 5s (well away from edges).
            clickTimelineAt(15_000);
            AddStep("seek playhead to 5s", () => overlay.SeekPreviewTo(overlay.MapToPreviewTime(5_000)));
            AddAssert("2 parts ready, part 0 active", () => overlay.Parts.Count == 2 && overlay.ActivePartIndex == 0);

            // Alt+drag starting directly on the active section's right edge (20s) -> scrubs playhead only, edge stays at 20s.
            AddStep("Alt+drag from active right edge (20s) to 30s (releasing Alt mid-drag)", () =>
            {
                InputManager.PressKey(Key.LAlt);
                InputManager.MoveMouseTo(timelineScreenPos(20_000));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(timelineScreenPos(25_000));
                InputManager.ReleaseKey(Key.LAlt);
                InputManager.MoveMouseTo(timelineScreenPos(30_000));
                InputManager.ReleaseButton(MouseButton.Left);
            });
            AddAssert("Alt+drag on section edge scrubbed to ~30s without resizing or creating parts", () =>
                overlay.Parts.Count == 2
                && Math.Abs(overlay.StartTimeMs - 10_000) < 0.5
                && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5
                && Math.Abs(overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs - 30_000) < 300);

            // Alt+drag starting inside active section (15s) -> scrubs playhead without moving section.
            AddStep("Alt+drag from inside active section (15s) to 26s", () =>
            {
                InputManager.PressKey(Key.LAlt);
                InputManager.MoveMouseTo(timelineScreenPos(15_000, 0.25f));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(timelineScreenPos(20_000, 0.25f));
                InputManager.MoveMouseTo(timelineScreenPos(26_000, 0.25f));
                InputManager.ReleaseButton(MouseButton.Left);
                InputManager.ReleaseKey(Key.LAlt);
            });
            AddAssert("Alt+drag inside section scrubbed to ~26s without moving section", () =>
                overlay.Parts.Count == 2
                && Math.Abs(overlay.StartTimeMs - 10_000) < 0.5
                && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5
                && Math.Abs(overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs - 26_000) < 300);

            // Alt+drag on empty space (50s..55s) -> scrubs playhead only, does NOT create a 3rd part.
            AddStep("Alt+drag on empty space (50s..55s)", () =>
            {
                InputManager.PressKey(Key.LAlt);
                InputManager.MoveMouseTo(timelineScreenPos(50_000));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(timelineScreenPos(52_500));
                InputManager.MoveMouseTo(timelineScreenPos(55_000));
                InputManager.ReleaseButton(MouseButton.Left);
                InputManager.ReleaseKey(Key.LAlt);
            });
            AddAssert("Alt+drag on empty space scrubbed to ~55s without creating part", () =>
                overlay.Parts.Count == 2
                && Math.Abs(overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().PlayheadMs - 55_000) < 300);
        }

        [Test]
        public void TestCtrlClickKiaiPillCreatesPartAndPlainClickReplacesActive()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            AddAssert("starts with 1 part [10s..20s]", () =>
                overlay.Parts.Count == 1
                && Math.Abs(overlay.StartTimeMs - 10_000) < 0.5
                && Math.Abs(overlay.EndTimeMs - 20_000) < 0.5);

            // Ctrl+click second kiai pill [35s..48s] creates a 2nd part with exact kiai bounds and activates it.
            AddStep("Ctrl+click second kiai pill", () =>
            {
                var pills = overlay.ChildrenOfType<PracticeSummaryTimeline.KiaiPillDrawable>()
                                   .OrderBy(p => p.X)
                                   .ToList();
                Assert.That(pills.Count, Is.EqualTo(2));

                InputManager.PressKey(Key.LControl);
                InputManager.MoveMouseTo(pills[1]);
                InputManager.Click(MouseButton.Left);
                InputManager.ReleaseKey(Key.LControl);
            });

            AddAssert("2nd part created with exact Kiai 2 bounds [35s..48s] and made active", () =>
                overlay.Parts.Count == 2
                && overlay.ActivePartIndex == 1
                && Math.Abs(overlay.StartTimeMs - 35_000) < 0.5
                && Math.Abs(overlay.EndTimeMs - 48_000) < 0.5
                && overlay.LoopCount == 1
                && overlay.SelectedKiaiLabel == "Kiai 2 · 0:35–0:48");

            // Ctrl+click overlapping kiai pill (Kiai 1 is already a part) is rejected cleanly.
            AddStep("Ctrl+click first kiai pill (overlaps existing part 0)", () =>
            {
                var pill0 = overlay.ChildrenOfType<PracticeSummaryTimeline.KiaiPillDrawable>()
                                   .OrderBy(p => p.X)
                                   .First();
                InputManager.PressKey(Key.LControl);
                InputManager.MoveMouseTo(pill0);
                InputManager.Click(MouseButton.Left);
                InputManager.ReleaseKey(Key.LControl);
            });

            AddAssert("overlapping Ctrl+click kiai pill rejected", () =>
                overlay.Parts.Count == 2 && overlay.ActivePartIndex == 1);

            // Remove part 1 so Kiai 2 is empty again, then plain-click Kiai 2 -> replaces active part 0 as today.
            rightClickRemovePartAt(40_000);
            AddAssert("back to 1 part [10s..20s]", () => overlay.Parts.Count == 1 && Math.Abs(overlay.StartTimeMs - 10_000) < 0.5);

            AddStep("plain click second kiai pill", () =>
            {
                var pill1 = overlay.ChildrenOfType<PracticeSummaryTimeline.KiaiPillDrawable>()
                                   .OrderBy(p => p.X)
                                   .Last();
                InputManager.MoveMouseTo(pill1);
                InputManager.Click(MouseButton.Left);
            });

            AddAssert("plain click replaced active part with Kiai 2 without adding a part", () =>
                overlay.Parts.Count == 1
                && Math.Abs(overlay.StartTimeMs - 35_000) < 0.5
                && Math.Abs(overlay.EndTimeMs - 48_000) < 0.5);
        }

        [Test]
        public void TestSmallerPlayheadGrabAreaAndTriangleOnlyCap()
        {
            setupOverlay(withKiai: true);
            selectDropdownOption("Kiai 1 · 0:10–0:20");

            AddStep("seek playhead to 30s", () => overlay.SeekPreviewTo(overlay.MapToPreviewTime(30_000)));
            AddUntilStep("preview caught up", () => overlay.IsPreviewCaughtUp);

            // At mid-height, 7px away from playhead must NOT hover the playhead (grab area reduced to ~4px).
            AddStep("hover 7px right of playhead at mid-height", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float px = (float)(timeline.PlayheadMs / timeline.TotalLengthMs) * timeline.DrawWidth;
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(px + 7f, timeline.DrawHeight * 0.5f)));
            });
            AddAssert("playhead NOT hovered 7px away", () =>
                !overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().IsPlayheadHovered);

            // At mid-height, 3px away from playhead MUST hover the playhead.
            AddStep("hover 3px right of playhead at mid-height", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float px = (float)(timeline.PlayheadMs / timeline.TotalLengthMs) * timeline.DrawWidth;
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(px + 3f, timeline.DrawHeight * 0.5f)));
            });
            AddAssert("playhead hovered 3px away", () =>
                overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().IsPlayheadHovered);

            // Top band 15px away from playhead must NOT hover the playhead (top cap only covers triangles).
            AddStep("hover top edge 15px away from playhead", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float px = (float)(timeline.PlayheadMs / timeline.TotalLengthMs) * timeline.DrawWidth;
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(px + 15f, 2f)));
            });
            AddAssert("top band away from triangle does not hover playhead", () =>
                !overlay.ChildrenOfType<PracticeSummaryTimeline>().Single().IsPlayheadHovered);

            // Place playhead right next to section end edge (4px left of end edge): mid-height grab on end edge must still resize end edge.
            AddStep("seek playhead near section end edge and drag end edge at mid-height", () =>
            {
                var timeline = overlay.ChildrenOfType<PracticeSummaryTimeline>().Single();
                float endPx = (float)(overlay.EndTimeMs / timeline.TotalLengthMs) * timeline.DrawWidth;
                double nearEndMs = (endPx - 4f) / timeline.DrawWidth * timeline.TotalLengthMs;
                overlay.SeekPreviewTo(overlay.MapToPreviewTime(nearEndMs));

                float midY = timeline.DrawHeight * 0.5f;
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(endPx, midY)));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(timeline.ToScreenSpace(new Vector2(endPx + 40f, midY)));
                InputManager.ReleaseButton(MouseButton.Left);
            });
            AddAssert("section edge near playhead remained grabbable and resized", () =>
                overlay.EndTimeMs > 22_000);
        }

        [Test]
        public void TestCursorAlphaAfterSwitchingPartsWhilePlaying()
        {
            AddStep("create overlay with 2 parts", () =>
            {
                SelectedMods.Value = Array.Empty<Mod>();
                Child = overlay = new PracticeSetupOverlay();

                var init = new OsuModPractice
                {
                    PlayIntro = { Value = true },
                    PlayGaps = { Value = true },
                    ContinueAfterLoop = { Value = true },
                };
                init.SetParts(new[]
                {
                    new ModPractice.PracticePart(10_000, 20_000, 3),
                    new ModPractice.PracticePart(35_000, 45_000, 2),
                });

                overlay.ShowForBeatmap(createTimedBeatmap(withKiai: true), new OsuModPractice(), init);
            });

            AddUntilStep("overlay ready", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddStep("start playback", () => InputManager.Key(Key.Space));
            AddUntilStep("playing and caught up", () => overlay.IsPreviewPlaying && overlay.IsPreviewCaughtUp);
            AddWaitStep("play a bit in part 0", 10);

            bool isCursorFullyVisible()
            {
                var dr = overlay.ChildrenOfType<DrawableRuleset>().SingleOrDefault();
                var cursor = dr?.Playfield?.Cursor;
                if (cursor == null || cursor.State.Value != Visibility.Visible || cursor.Alpha < 0.99f)
                    return false;

                var fadeField = cursor.GetType().GetField("fadeContainer", BindingFlags.Instance | BindingFlags.NonPublic);
                var fade = fadeField?.GetValue(cursor) as Drawable;
                return fade == null || fade.Alpha >= 0.99f;
            }

            AddAssert("cursor fully visible before switch", isCursorFullyVisible);

            // Switch Part 0 -> Part 1 by clicking Part 1 at 40s while playing (Repeat ON).
            int rebuilds = 0;
            AddStep("click part 1 at 40s while playing", () =>
            {
                rebuilds = overlay.PreviewRebuildCount;
                InputManager.MoveMouseTo(timelineScreenPos(40_000));
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("switched to part 1 and caught up", () =>
                overlay.ActivePartIndex == 1 && overlay.PreviewRebuildCount > rebuilds && overlay.IsPreviewCaughtUp);
            AddWaitStep("advance frames after switch 0->1", 10);
            AddAssert("cursor remains fully visible (alpha ~1) after switching 0->1 while playing", isCursorFullyVisible);

            // Switch Part 1 -> Part 0 while playing (Repeat ON).
            AddStep("click part 0 at 15s while playing", () =>
            {
                rebuilds = overlay.PreviewRebuildCount;
                InputManager.MoveMouseTo(timelineScreenPos(15_000));
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("switched to part 0 and caught up", () =>
                overlay.ActivePartIndex == 0 && overlay.PreviewRebuildCount > rebuilds && overlay.IsPreviewCaughtUp);
            AddWaitStep("advance frames after switch 1->0", 10);
            AddAssert("cursor remains fully visible (alpha ~1) after switching 1->0 while playing", isCursorFullyVisible);

            // Seek into Part 0's outro (40s) then click Part 1 while playing -> previously left fadeContainer at 0.05f.
            AddStep("seek to 40s while on part 0 then click part 1", () =>
            {
                overlay.SeekPreviewTo(overlay.MapToPreviewTime(40_000));
                rebuilds = overlay.PreviewRebuildCount;
                InputManager.MoveMouseTo(timelineScreenPos(40_000));
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("switched from 40s on part 0 to part 1", () =>
                overlay.ActivePartIndex == 1 && overlay.PreviewRebuildCount > rebuilds && overlay.IsPreviewCaughtUp);
            AddWaitStep("advance frames after seek+switch 0->1", 10);
            AddAssert("cursor remains fully visible after outro-seek switch 0->1 while playing", isCursorFullyVisible);

            // Repeat OFF: switching parts while playing does NOT rebuild the ruleset and keeps cursor fully visible.
            AddStep("turn Repeat OFF", () =>
            {
                InputManager.MoveMouseTo(overlay.RepeatButton);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("repeat OFF ready", () => !overlay.PreviewRepeatValue && overlay.IsPreviewCaughtUp);

            AddStep("switch part 1 -> part 0 while playing with Repeat OFF", () =>
            {
                rebuilds = overlay.PreviewRebuildCount;
                InputManager.MoveMouseTo(timelineScreenPos(15_000));
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("part 0 active and caught up without rebuild", () =>
                overlay.ActivePartIndex == 0 && overlay.IsPreviewCaughtUp);
            AddAssert("no ruleset rebuild occurred in Repeat OFF and cursor fully visible", () =>
                overlay.PreviewRebuildCount == rebuilds && isCursorFullyVisible());

            AddStep("pause and restore Repeat ON", () =>
            {
                InputManager.Key(Key.Space);
                InputManager.MoveMouseTo(overlay.RepeatButton);
                InputManager.Click(MouseButton.Left);
            });
        }

        [Test]
        public void TestRightClickToggleBlendSeamUpdatesPartUndoAndMod()
        {
            setupOverlay(withKiai: true);
            commitFormField("Section start", "00:05:000");
            commitFormField("Section end", "00:10:000");

            AddAssert("BlendSeam starts false", () => !overlay.Parts[0].BlendSeam);

            int rebuildsBefore = 0;

            AddStep("right-click section on timeline", () =>
            {
                rebuildsBefore = overlay.PreviewRebuildCount;
                InputManager.MoveMouseTo(timelineScreenPos(7_500));
                InputManager.Click(MouseButton.Right);
            });
            AddUntilStep("context menu open", () => overlay.ChildrenOfType<OsuContextMenu>().Any(m => m.State == MenuState.Open));
            AddStep("click 'Transition smoothing'", () =>
            {
                var item = overlay.ChildrenOfType<DrawableOsuMenuItem>().Single(i => i.Item.Text.Value.ToString() == "Transition smoothing");
                Assert.That(((ToggleMenuItem)item.Item).State.Value, Is.False);
                InputManager.MoveMouseTo(item);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("BlendSeam enabled and preview rebuilt", () =>
                overlay.Parts[0].BlendSeam && overlay.PreviewRebuildCount > rebuildsBefore && overlay.IsPreviewCaughtUp);

            AddStep("right-click section again to verify checked state and toggle off", () =>
            {
                InputManager.MoveMouseTo(timelineScreenPos(7_500));
                InputManager.Click(MouseButton.Right);
            });
            AddUntilStep("context menu open again", () => overlay.ChildrenOfType<OsuContextMenu>().Any(m => m.State == MenuState.Open));
            AddStep("click 'Transition smoothing' to disable", () =>
            {
                var item = overlay.ChildrenOfType<DrawableOsuMenuItem>().Single(i => i.Item.Text.Value.ToString() == "Transition smoothing");
                Assert.That(((ToggleMenuItem)item.Item).State.Value, Is.True);
                InputManager.MoveMouseTo(item);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("BlendSeam disabled", () => !overlay.Parts[0].BlendSeam);

            AddStep("undo restores BlendSeam = true", () => Assert.That(overlay.UndoSelection(), Is.True));
            AddAssert("BlendSeam restored true by undo", () => overlay.Parts[0].BlendSeam);

            AddStep("redo restores BlendSeam = false", () => Assert.That(overlay.RedoSelection(), Is.True));
            AddAssert("BlendSeam restored false by redo", () => !overlay.Parts[0].BlendSeam);

            AddStep("undo back to true and launch practice", () =>
            {
                Assert.That(overlay.UndoSelection(), Is.True);
                launched = null;
                var startButton = overlay.ChildrenOfType<OsuButton>().Single(b => b.Text.ToString() == "Start practice");
                InputManager.MoveMouseTo(startButton);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("launched mod carries BlendSeam = true", () => launched != null && launched.BlendSeam.Value);
        }

        [Test]
        public void TestDisablingTransitionSmoothingWhilePlayingPastLoopZeroHasNoBackwardFlashOrTrackRebuild()
        {
            setupOverlay(withKiai: true);
            commitFormField("Section start", "00:05:000");
            commitFormField("Section end", "00:10:000");
            AddUntilStep("initial unsmoothed preview ready", () => overlay.HasActivePreview && overlay.IsPreviewCaughtUp);

            AddStep("start preview playback", () => InputManager.Key(Key.Space));
            AddUntilStep("playing and audio track running", () =>
                overlay.IsPreviewPlaying && overlay.IsPreviewCaughtUp && overlay.IsPreviewTrackRunning && !overlay.IsSamplePlaybackDisabled);

            int rebuildsBefore = 0;
            int trackRebuildsBefore = 0;

            AddStep("open loop settings and enable smoothing", () =>
            {
                rebuildsBefore = overlay.PreviewRebuildCount;
                trackRebuildsBefore = overlay.PreviewTrackRebuildCount;
                var loopBtn = overlay.ChildrenOfType<OsuButton>().Single(b => b.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == "Loop settings"));
                InputManager.MoveMouseTo(loopBtn);
                InputManager.Click(MouseButton.Left);
            });
            AddStep("select SectionStart smoothing", () =>
            {
                var dropdown = overlay.ChildrenOfType<FormDropdown<PracticeSetupOverlay.StreamSmoothingMode>>().Single();
                dropdown.Current.Value = PracticeSetupOverlay.StreamSmoothingMode.SectionStart;
            });
            AddUntilStep("smoothed preview rebuilt and caught up", () =>
                overlay.Parts[0].BlendSeam && overlay.PreviewRebuildCount > rebuildsBefore && overlay.IsPreviewCaughtUp);
            AddAssert("enabling smoothing reused existing audio track", () => overlay.PreviewTrackRebuildCount == trackRebuildsBefore);

            AddStep("seek into loop 2 while playing", () => overlay.SeekPreviewTo(17_500));
            AddUntilStep("playing and caught up in loop 2", () =>
                overlay.IsPreviewPlaying
                && overlay.IsPreviewCaughtUp
                && overlay.PreviewPlayfieldTimeMs >= 17_400
                && !overlay.IsSamplePlaybackDisabled);

            double timeBeforeDisable = 0;
            double minDisplayedDuringDisable = double.MaxValue;
            double prevDisplayed = double.NaN;
            double maxBackwardDrop = 0;
            bool lostActivePreview = false;

            AddStep("disable transition smoothing while playing in loop 2", () =>
            {
                rebuildsBefore = overlay.PreviewRebuildCount;
                trackRebuildsBefore = overlay.PreviewTrackRebuildCount;
                timeBeforeDisable = overlay.PreviewPlayfieldTimeMs;
                prevDisplayed = timeBeforeDisable;
                minDisplayedDuringDisable = timeBeforeDisable;
                maxBackwardDrop = 0;
                lostActivePreview = false;

                var dropdown = overlay.ChildrenOfType<FormDropdown<PracticeSetupOverlay.StreamSmoothingMode>>().Single();
                dropdown.Current.Value = PracticeSetupOverlay.StreamSmoothingMode.Off;
            });

            AddUntilStep("unsmoothed preview swapped in smoothly without backward flash", () =>
            {
                if (!overlay.HasActivePreview)
                    lostActivePreview = true;

                double displayed = overlay.PreviewPlayfieldTimeMs;

                if (double.IsFinite(displayed))
                {
                    if (displayed < minDisplayedDuringDisable)
                        minDisplayedDuringDisable = displayed;

                    if (double.IsFinite(prevDisplayed) && prevDisplayed - displayed > maxBackwardDrop)
                        maxBackwardDrop = prevDisplayed - displayed;

                    prevDisplayed = displayed;
                }

                return !overlay.Parts[0].BlendSeam
                       && overlay.PreviewRebuildCount > rebuildsBefore
                       && overlay.IsPreviewCaughtUp;
            });

            AddAssert("never lost active preview during swap", () => !lostActivePreview);
            AddAssert("no preroll or loop-0 backward flash", () => minDisplayedDuringDisable >= timeBeforeDisable - 50 && maxBackwardDrop <= 50);
            AddAssert("audio track was not rebuilt when disabling smoothing", () => overlay.PreviewTrackRebuildCount == trackRebuildsBefore);
            AddAssert("preview host attached and unmuted after swap", () =>
                overlay.IsPreviewPlaying
                && overlay.IsActivePreviewHostAttached
                && !overlay.IsActivePreviewHostStopMuted
                && !overlay.IsSamplePlaybackDisabled);
        }
    }
}
