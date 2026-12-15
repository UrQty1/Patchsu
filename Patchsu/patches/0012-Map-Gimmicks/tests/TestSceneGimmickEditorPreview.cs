//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0012 local test (not part of the patch).

using System;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Online.API;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Edit.Blueprints.HitCircles;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Gimmicks;
using osu.Game.Tests.Beatmaps;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Editing
{
    public partial class TestSceneGimmickEditorPreview : EditorTestScene
    {
        protected override Ruleset CreateEditorRuleset() => new OsuRuleset();

        protected override IBeatmap CreateBeatmap(RulesetInfo ruleset) => new TestBeatmap(ruleset, false);

        public override void SetUpSteps()
        {
            base.SetUpSteps();

            AddStep("add test objects", () =>
            {
                EditorBeatmap.Difficulty.CircleSize = 5;
                EditorBeatmap.Difficulty.ApproachRate = 5;
                EditorBeatmap.Difficulty.SliderTickRate = 1;

                EditorBeatmap.Add(new HitCircle
                {
                    StartTime = 1000,
                    Position = new Vector2(120, 80),
                });

                EditorBeatmap.Add(new HitCircle
                {
                    StartTime = 2000,
                    Position = new Vector2(380, 300),
                });

                EditorBeatmap.Add(new Slider
                {
                    StartTime = 3000,
                    Position = new Vector2(200, 100),
                    Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(0, 150) }),
                });

                EditorBeatmap.UpdateAllHitObjects();
            });
        }

        [Test]
        public void TestSectionDifficultyAndPerObjectOverridesPreviewLive()
        {
            float baseScale = 0;
            double basePreempt = 0;
            int baseTicks = 0;

            enterGimmicksMode();

            AddStep("seek to first circle", () => EditorClock.Seek(900));

            AddUntilStep("capture base preview metrics", () =>
            {
                var circle = findDrawableCircle(1000);
                if (circle == null)
                    return false;

                baseScale = circle.HitObject.Scale;
                basePreempt = circle.HitObject.TimePreempt;
                return baseScale > 0 && basePreempt > 0;
            });

            AddStep("seek to slider", () => EditorClock.Seek(2900));

            AddUntilStep("capture base slider ticks", () =>
            {
                var slider = findDrawableSlider(3000);
                if (slider == null)
                    return false;

                baseTicks = slider.HitObject.NestedHitObjects.OfType<SliderTick>().Count();
                return true;
            });

            AddStep("add difficulty section (CS 8, AR 10, TickRate 4)", () =>
            {
                ((IBeatmap)EditorBeatmap).Gimmicks = gimmicks(new GimmickSection
                {
                    Id = 1,
                    StartTime = 500,
                    EndTime = 4000,
                    CircleSize = 8,
                    ApproachRate = 10,
                    SliderTickRate = 4,
                });
                EditorBeatmap.NotifyGimmicksChanged();
            });

            AddUntilStep("slider preview shows higher CS, AR and more ticks", () =>
            {
                var slider = findDrawableSlider(3000);
                if (slider == null)
                    return false;

                int newTicks = slider.HitObject.NestedHitObjects.OfType<SliderTick>().Count();
                return slider.HitObject.Scale < baseScale
                       && slider.HitObject.TimePreempt < basePreempt
                       && newTicks > baseTicks;
            });

            AddAssert("real EditorBeatmap objects are not mutated", () =>
            {
                var realCircle = (HitCircle)EditorBeatmap.HitObjects[0];
                var realSlider = (Slider)EditorBeatmap.HitObjects[2];
                return MathF.Abs(realCircle.Scale - baseScale) < 0.0001f
                       && Math.Abs(realCircle.TimePreempt - basePreempt) < 0.001
                       && realSlider.NestedHitObjects.OfType<SliderTick>().Count() == baseTicks;
            });

            AddStep("seek to first circle and set per-object CS 2 / AR 4", () =>
            {
                EditorClock.Seek(900);
                EditorBeatmap.HitObjects[0].Gimmick = new HitObjectGimmick
                {
                    CircleSize = 2,
                    ApproachRate = 4,
                };
                EditorBeatmap.Update(EditorBeatmap.HitObjects[0]);
                EditorBeatmap.NotifyGimmicksChanged();
            });

            AddUntilStep("per-object CS and AR override section values in preview", () =>
            {
                var circle = findDrawableCircle(1000);
                return circle != null
                       && circle.HitObject.Scale > baseScale
                       && circle.HitObject.TimePreempt > basePreempt;
            });

            AddStep("return to compose mode", () => Editor.Mode.Value = EditorScreenMode.Compose);

            AddUntilStep("compose mode shows unmodded base scale", () =>
            {
                var compose = Editor.ChildrenOfType<osu.Game.Screens.Edit.Compose.ComposeScreen>().FirstOrDefault(s => s is not GimmicksScreen);
                var circle = compose?.ChildrenOfType<DrawableHitCircle>().FirstOrDefault(d => d.HitObject != null && Math.Abs(d.HitObject.StartTime - 1000) < 1);
                return circle != null && MathF.Abs(circle.HitObject.Scale - baseScale) < 0.0001f;
            });
        }

        [Test]
        public void TestHardRockPreviewFlipsObjectsAndBlueprintsWithoutMutatingBeatmap()
        {
            enterGimmicksMode();

            AddStep("seek to first circle", () => EditorClock.Seek(900));

            AddUntilStep("first circle starts unflipped at Y=80", () =>
            {
                var circle = findDrawableCircle(1000);
                return circle != null && MathF.Abs(circle.HitObject.Y - 80) < 0.01f;
            });

            AddStep("enable Hard Rock on section covering first circle and slider", () =>
            {
                ((IBeatmap)EditorBeatmap).Gimmicks = gimmicks(new GimmickSection
                {
                    Id = 1,
                    StartTime = 500,
                    EndTime = 3500,
                    ForceHardRock = true,
                });
                EditorBeatmap.NotifyGimmicksChanged();
            });

            AddUntilStep("preview circle flips to Y=304 while real circle stays at Y=80", () =>
            {
                var circle = findDrawableCircle(1000);
                var realCircle = (HitCircle)EditorBeatmap.HitObjects[0];
                return circle != null
                       && MathF.Abs(circle.HitObject.Y - 304) < 0.01f
                       && MathF.Abs(realCircle.Y - 80) < 0.01f;
            });

            AddStep("click preview circle at flipped screen position", () =>
            {
                var circle = findDrawableCircle(1000)!;
                InputManager.MoveMouseTo(circle.ScreenSpaceDrawQuad.Centre);
                InputManager.Click(MouseButton.Left);
            });

            AddUntilStep("clicking flipped preview selects the real hit object and aligns blueprint", () =>
            {
                if (EditorBeatmap.SelectedHitObjects.Count != 1 || EditorBeatmap.SelectedHitObjects[0] != EditorBeatmap.HitObjects[0])
                    return false;

                var circle = findDrawableCircle(1000);
                var blueprint = gimmicksScreen()?.ChildrenOfType<osu.Game.Rulesets.Edit.HitObjectSelectionBlueprint>().FirstOrDefault(b => b.Item == EditorBeatmap.HitObjects[0]);
                if (circle == null || blueprint == null)
                    return false;

                return Vector2.Distance(blueprint.SelectionQuad.Centre, circle.ScreenSpaceDrawQuad.Centre) < 2f;
            });

            AddStep("remove Hard Rock from section", () =>
            {
                ((IBeatmap)EditorBeatmap).Gimmicks = null;
                EditorBeatmap.NotifyGimmicksChanged();
            });

            AddUntilStep("preview circle returns to Y=80", () =>
            {
                var circle = findDrawableCircle(1000);
                return circle != null && MathF.Abs(circle.HitObject.Y - 80) < 0.01f;
            });
        }

        [Test]
        public void TestHiddenNoApproachAndTraceablePreviewLive()
        {
            enterGimmicksMode();

            // Use the second circle (2000 ms) so IncreaseFirstObjectVisibility does not alter normal Hidden behaviour.
            AddStep("seek near hit time of second circle", () => EditorClock.Seek(1950));

            AddUntilStep("plain circle and approach circle are visible", () =>
            {
                var circle = findDrawableCircle(2000);
                return circle != null && circle.Alpha > 0.5f && circle.CirclePiece.Alpha > 0.5f && circle.ApproachCircle.Alpha > 0.1f;
            });

            AddStep("enable ForceHidden", () =>
            {
                ((IBeatmap)EditorBeatmap).Gimmicks = gimmicks(new GimmickSection
                {
                    Id = 1,
                    StartTime = 1500,
                    EndTime = 2500,
                    ForceHidden = true,
                });
                EditorBeatmap.NotifyGimmicksChanged();
            });

            AddUntilStep("Hidden fades out circle and hides approach circle", () =>
            {
                var circle = findDrawableCircle(2000);
                return circle != null && circle.Alpha < 0.05f && circle.ApproachCircle.Alpha < 0.01f;
            });

            AddStep("turn on Invert", () =>
            {
                ((IBeatmap)EditorBeatmap).Gimmicks = gimmicks(new GimmickSection
                {
                    Id = 1,
                    StartTime = 1500,
                    EndTime = 2500,
                    ForceHidden = true,
                    RemoveSelectedMods = true,
                });
                EditorBeatmap.NotifyGimmicksChanged();
            });

            AddUntilStep("inverted Hidden isn't previewed", () =>
            {
                var circle = findDrawableCircle(2000);
                return circle != null && circle.Alpha > 0.5f && circle.ApproachCircle.Alpha > 0.1f;
            });

            AddStep("turn Invert off", () =>
            {
                ((IBeatmap)EditorBeatmap).Gimmicks!.Sections[0].RemoveSelectedMods = false;
                EditorBeatmap.NotifyGimmicksChanged();
            });

            AddUntilStep("Hidden fades out circle again", () =>
            {
                var circle = findDrawableCircle(2000);
                return circle != null && circle.Alpha < 0.05f;
            });

            AddStep("seek slightly past StartTime to verify hit markers do not pop Hidden back", () => EditorClock.Seek(2050));

            AddAssert("Hidden circle stays faded past hit time", () =>
            {
                var circle = findDrawableCircle(2000);
                return circle == null || circle.Alpha < 0.05f;
            });

            AddStep("seek back to 1950 and switch to HideApproachCircles", () =>
            {
                EditorClock.Seek(1950);
                ((IBeatmap)EditorBeatmap).Gimmicks = gimmicks(new GimmickSection
                {
                    Id = 1,
                    StartTime = 1500,
                    EndTime = 2500,
                    HideApproachCircles = true,
                });
                EditorBeatmap.NotifyGimmicksChanged();
            });

            AddUntilStep("NoApproach keeps circle visible and hides approach circle", () =>
            {
                var circle = findDrawableCircle(2000);
                return circle != null && circle.Alpha > 0.5f && circle.CirclePiece.Alpha > 0.5f && circle.ApproachCircle.Alpha < 0.01f;
            });

            AddStep("switch to ForceTraceable", () =>
            {
                ((IBeatmap)EditorBeatmap).Gimmicks = gimmicks(new GimmickSection
                {
                    Id = 1,
                    StartTime = 1500,
                    EndTime = 2500,
                    ForceTraceable = true,
                });
                EditorBeatmap.NotifyGimmicksChanged();
            });

            AddUntilStep("Traceable hides circle piece while keeping approach circle visible", () =>
            {
                var circle = findDrawableCircle(2000);
                return circle != null && circle.Alpha > 0.5f && circle.CirclePiece.Alpha < 0.01f && circle.ApproachCircle.Alpha > 0.1f;
            });

            AddStep("clear visibility mods", () =>
            {
                ((IBeatmap)EditorBeatmap).Gimmicks = null;
                EditorBeatmap.NotifyGimmicksChanged();
            });

            AddUntilStep("plain circle and approach circle restore", () =>
            {
                var circle = findDrawableCircle(2000);
                return circle != null && circle.Alpha > 0.5f && circle.CirclePiece.Alpha > 0.5f && circle.ApproachCircle.Alpha > 0.1f;
            });
        }

        [Test]
        public void TestFlashlightPreviewIs30PercentDimmedAndTracksAutoplay()
        {
            enterGimmicksMode();

            AddStep("seek inside range", () => EditorClock.Seek(1000));

            AddUntilStep("flashlight starts hidden when no section forces FL", () =>
            {
                var fl = this.ChildrenOfType<ModFlashlight<OsuHitObject>.Flashlight>().SingleOrDefault();
                return fl != null && fl.Alpha == 0;
            });

            AddStep("enable Flashlight section", () =>
            {
                ((IBeatmap)EditorBeatmap).Gimmicks = gimmicks(new GimmickSection
                {
                    Id = 1,
                    StartTime = 500,
                    EndTime = 2500,
                    ForceFlashlight = true,
                    FlashlightSize = 0.5f,
                });
                EditorBeatmap.NotifyGimmicksChanged();
            });

            AddUntilStep("flashlight shows at 30% overlay dim inside section", () =>
            {
                var fl = this.ChildrenOfType<ModFlashlight<OsuHitObject>.Flashlight>().SingleOrDefault();
                return fl != null
                       && fl.Alpha > 0.99f
                       && MathF.Abs(((osuTK.Graphics.Color4)fl.Colour).A - 0.3f) < 0.001f;
            });

            AddStep("seek outside Flashlight section", () => EditorClock.Seek(3000));

            AddUntilStep("flashlight fades out outside section", () =>
            {
                var fl = this.ChildrenOfType<ModFlashlight<OsuHitObject>.Flashlight>().SingleOrDefault();
                return fl != null && fl.Alpha < 0.01f;
            });

            AddStep("remove Flashlight section and seek back to 1000", () =>
            {
                ((IBeatmap)EditorBeatmap).Gimmicks = null;
                EditorBeatmap.NotifyGimmicksChanged();
                EditorClock.Seek(1000);
            });

            AddUntilStep("flashlight stays hidden after removal", () =>
            {
                var fl = this.ChildrenOfType<ModFlashlight<OsuHitObject>.Flashlight>().SingleOrDefault();
                return fl != null && fl.Alpha == 0;
            });
        }

        [Test]
        public void TestBlindsPreviewIs30PercentDimmed()
        {
            enterGimmicksMode();

            AddStep("enable Blinds section and seek inside it", () =>
            {
                ((IBeatmap)EditorBeatmap).Gimmicks = gimmicks(new GimmickSection
                {
                    Id = 1,
                    StartTime = 500,
                    EndTime = 2500,
                    Mods = JsonConvert.SerializeObject(new[] { new APIMod(new OsuModBlinds()) }),
                });
                EditorBeatmap.NotifyGimmicksChanged();
                EditorClock.Seek(1500);
            });

            AddUntilStep("blinds show at 30% inside section", () => blinds()?.Alpha is float alpha && MathF.Abs(alpha - 0.3f) < 0.001f);

            AddStep("seek outside Blinds section", () => EditorClock.Seek(3000));
            AddUntilStep("blinds hidden outside section", () => blinds()?.Alpha == 0);

            AddStep("remove Blinds section and seek back", () =>
            {
                ((IBeatmap)EditorBeatmap).Gimmicks = null;
                EditorBeatmap.NotifyGimmicksChanged();
                EditorClock.Seek(1500);
            });
            AddUntilStep("blinds stay hidden after removal", () => blinds()?.Alpha == 0);

            OsuModBlinds.DrawableOsuBlinds? blinds() => this.ChildrenOfType<OsuModBlinds.DrawableOsuBlinds>().SingleOrDefault();
        }

        [Test]
        public void TestGradualDifficultyAndObjectAddRemoveInGimmicksMode()
        {
            enterGimmicksMode();

            AddStep("add gradual CS section spanning both circles", () =>
            {
                ((IBeatmap)EditorBeatmap).Gimmicks = gimmicks(new GimmickSection
                {
                    Id = 1,
                    StartTime = 1000,
                    EndTime = 3000,
                    CircleSize = 9,
                    Gradual = true,
                });
                EditorBeatmap.NotifyGimmicksChanged();
            });

            float scaleAt1000 = 0;
            float scaleAt2000 = 0;

            AddStep("seek to 1000", () => EditorClock.Seek(1000));
            AddUntilStep("capture scale at 1000", () =>
            {
                var c = findDrawableCircle(1000);
                if (c == null)
                    return false;

                scaleAt1000 = c.HitObject.Scale;
                return scaleAt1000 > 0;
            });

            AddStep("seek to 2000", () => EditorClock.Seek(2000));
            AddUntilStep("circle at 2000 is smaller than circle at 1000 due to gradual CS", () =>
            {
                var c = findDrawableCircle(2000);
                if (c == null)
                    return false;

                scaleAt2000 = c.HitObject.Scale;
                return scaleAt2000 < scaleAt1000;
            });

            HitCircle added = null!;

            AddStep("add and then remove a circle while in gimmicks mode", () =>
            {
                added = new HitCircle { StartTime = 2500, Position = new Vector2(256, 192) };
                EditorBeatmap.Add(added);
            });

            AddStep("seek to 2500", () => EditorClock.Seek(2500));
            AddUntilStep("newly added circle previews gradual scale", () =>
            {
                var c = findDrawableCircle(2500);
                return c != null && c.HitObject.Scale < scaleAt2000;
            });

            AddStep("remove added circle", () => EditorBeatmap.Remove(added));
            AddUntilStep("removed circle disappears from preview", () => findDrawableCircle(2500) == null);
        }

        [Test]
        public void TestRequiredKeyPreviewAndDecoyExclusion()
        {
            enterGimmicksMode();

            AddStep("select first circle and set RequiredKey = Left via toolbox", () =>
            {
                EditorClock.Seek(900);
                EditorBeatmap.SelectedHitObjects.Clear();
                EditorBeatmap.SelectedHitObjects.Add(EditorBeatmap.HitObjects[0]);
            });

            AddUntilStep("wait for hit object gimmick settings flow", () =>
                gimmicksScreen()?.ChildrenOfType<HitObjectGimmickSettingsFlow>().Any(f => f.IsLoaded && f.IsPresent) == true);

            AddStep("choose Left in required key dropdown", () =>
            {
                var flow = gimmicksScreen()!.ChildrenOfType<HitObjectGimmickSettingsFlow>().Single();
                var dropdown = flow.ChildrenOfType<osu.Game.Graphics.UserInterfaceV2.FormDropdown<HitObjectRequiredKey?>>().Single();
                dropdown.Current.Value = HitObjectRequiredKey.Left;
            });

            AddUntilStep("circle preview shows split approach and circle piece", () =>
            {
                var c = findDrawableCircle(1000);
                if (c == null)
                    return false;

                bool approachHasSplit = c.ApproachCircle.ChildrenOfType<osu.Framework.Graphics.Sprites.Sprite>().Count(s => s.Alpha > 0.5f) == 2;
                bool circleHasSplit = c.CirclePiece.ChildrenOfType<osu.Framework.Graphics.Containers.Container>().Any(container => container.Masking && container.Parent?.Alpha > 0.5f);
                return c.HitObject.Gimmick?.RequiredKey == HitObjectRequiredKey.Left && approachHasSplit && circleHasSplit;
            });

            AddStep("seek just past the circle", () => EditorClock.Seek(1100));
            AddUntilStep("hit marker ring is split too", () =>
                gimmicksScreen()!.ChildrenOfType<osu.Game.Rulesets.Osu.Edit.Blueprints.HitCircles.Components.GimmickHitCircleOverlapMarker>()
                                 .Any(m => m.RequiredKey == HitObjectRequiredKey.Left && m.ShowsSplitRing));
            AddStep("seek back", () => EditorClock.Seek(900));

            AddStep("toggle decoy on same circle", () =>
            {
                var flow = gimmicksScreen()!.ChildrenOfType<HitObjectGimmickSettingsFlow>().Single();
                var decoyCheck = flow.ChildrenOfType<osu.Game.Graphics.UserInterfaceV2.FormCheckBox>().ElementAt(1);
                decoyCheck.Current.Value = true;
            });

            AddAssert("enabling decoy clears required key", () =>
                EditorBeatmap.HitObjects[0].Gimmick?.IsDecoy == true
                && EditorBeatmap.HitObjects[0].Gimmick?.RequiredKey == HitObjectRequiredKey.None);

            AddStep("set RequiredKey = Right on slider", () =>
            {
                EditorClock.Seek(2900);
                EditorBeatmap.SelectedHitObjects.Clear();
                EditorBeatmap.SelectedHitObjects.Add(EditorBeatmap.HitObjects[2]);
            });

            AddStep("choose Right in required key dropdown for slider", () =>
            {
                var flow = gimmicksScreen()!.ChildrenOfType<HitObjectGimmickSettingsFlow>().Single();
                var dropdown = flow.ChildrenOfType<osu.Game.Graphics.UserInterfaceV2.FormDropdown<HitObjectRequiredKey?>>().Single();
                dropdown.Current.Value = HitObjectRequiredKey.Right;
            });

            AddUntilStep("slider head preview shows split approach circle", () =>
            {
                var s = findDrawableSlider(3000);
                if (s == null)
                    return false;

                return s.HitObject.Gimmick?.RequiredKey == HitObjectRequiredKey.Right
                       && s.HeadCircle.ApproachCircle.ChildrenOfType<osu.Framework.Graphics.Sprites.Sprite>().Count(sp => sp.Alpha > 0.5f) == 2;
            });

            AddStep("return to compose mode", () => Editor.Mode.Value = EditorScreenMode.Compose);

            AddUntilStep("compose shows slider head without required key split", () =>
            {
                var compose = Editor.ChildrenOfType<osu.Game.Screens.Edit.Compose.ComposeScreen>().FirstOrDefault(c => c is not GimmicksScreen);
                var s = compose?.ChildrenOfType<DrawableSlider>().FirstOrDefault(d => d.HitObject != null && Math.Abs(d.HitObject.StartTime - 3000) < 1);

                return s != null
                       && s.HitObject.Gimmick?.RequiredKey == HitObjectRequiredKey.Right
                       && s.HeadCircle.ApproachCircle.ChildrenOfType<osu.Framework.Graphics.Sprites.Sprite>().Count(sp => sp.Alpha > 0.5f) < 2;
            });
        }

        private GimmicksScreen? gimmicksScreen()
            => Editor.ChildrenOfType<GimmicksScreen>().SingleOrDefault();

        private DrawableHitCircle? findDrawableCircle(double startTime)
            => gimmicksScreen()?.ChildrenOfType<DrawableHitCircle>().FirstOrDefault(d => d.HitObject != null && Math.Abs(d.HitObject.StartTime - startTime) < 1);

        private DrawableSlider? findDrawableSlider(double startTime)
            => gimmicksScreen()?.ChildrenOfType<DrawableSlider>().FirstOrDefault(d => d.HitObject != null && Math.Abs(d.HitObject.StartTime - startTime) < 1);

        private void enterGimmicksMode()
        {
            AddStep("enter gimmicks mode", () => Editor.Mode.Value = EditorScreenMode.Gimmicks);
            AddUntilStep("wait for gimmicks screen", () => Editor.ChildrenOfType<GimmicksScreen>().SingleOrDefault()?.IsLoaded == true);
        }

        private static BeatmapGimmicks gimmicks(params GimmickSection[] sections)
        {
            var g = new BeatmapGimmicks();
            foreach (var s in sections)
                g.Add(s);
            return g;
        }
    }
}
