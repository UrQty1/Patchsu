//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0012 local test (not part of the patch).

using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osu.Game.Screens.Edit.Gimmicks;
using osu.Game.Tests.Beatmaps;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Editing
{
    public partial class TestSceneGimmickPointPiece : EditorTestScene
    {
        protected override Ruleset CreateEditorRuleset() => new OsuRuleset();

        protected override IBeatmap CreateBeatmap(RulesetInfo ruleset) => new TestBeatmap(ruleset, false);

        public override void SetUpSteps()
        {
            base.SetUpSteps();

            AddStep("add test objects", () =>
            {
                EditorBeatmap.Add(new HitCircle
                {
                    StartTime = 200,
                    Position = new Vector2(120, 192),
                    Gimmick = new HitObjectGimmick { HideApproachCircle = true },
                });

                EditorBeatmap.Add(new HitCircle
                {
                    StartTime = 500,
                    Position = new Vector2(256, 192),
                });

                EditorBeatmap.Add(new Slider
                {
                    StartTime = 800,
                    Position = new Vector2(360, 192),
                    Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(100, 0) }),
                    Gimmick = new HitObjectGimmick { CircleSize = 7 },
                });
            });
        }

        [Test]
        public void TestComposeKeepsSamplePointsAndGimmicksShowsOnlyModifiedDots()
        {
            AddUntilStep("compose has sample pieces and no gimmick dots", () =>
                this.ChildrenOfType<SamplePointPiece>().Any() && !this.ChildrenOfType<GimmickPointPiece>().Any());

            enterGimmicksMode();

            AddUntilStep("gimmicks tab has gimmick dots and no sample pieces", () =>
            {
                var screen = Editor.ChildrenOfType<GimmicksScreen>().SingleOrDefault();
                return screen != null
                       && screen.ChildrenOfType<GimmickPointPiece>().Count() == 3
                       && !screen.ChildrenOfType<SamplePointPiece>().Any()
                       && !screen.ChildrenOfType<NodeSamplePointPiece>().Any();
            });

            AddAssert("only modified notes show green dot", () =>
            {
                var pieces = this.ChildrenOfType<GimmickPointPiece>().ToArray();
                var modifiedCircle = pieces.Single(p => p.HitObject == EditorBeatmap.HitObjects[0]);
                var plainCircle = pieces.Single(p => p.HitObject == EditorBeatmap.HitObjects[1]);
                var modifiedSlider = pieces.Single(p => p.HitObject == EditorBeatmap.HitObjects[2]);

                return modifiedCircle.Alpha == 1 && modifiedCircle.IsPresent && modifiedCircle.Size == new Vector2(12)
                       && plainCircle.Alpha == 0 && !plainCircle.IsPresent
                       && modifiedSlider.Alpha == 1 && modifiedSlider.IsPresent;
            });

            AddStep("modify second note via beatmap", () =>
            {
                EditorBeatmap.HitObjects[1].Gimmick = new HitObjectGimmick { IsDecoy = true };
                EditorBeatmap.Update(EditorBeatmap.HitObjects[1]);
                EditorBeatmap.NotifyGimmicksChanged();
            });

            AddAssert("second note dot appears", () =>
            {
                var plainCircle = this.ChildrenOfType<GimmickPointPiece>().Single(p => p.HitObject == EditorBeatmap.HitObjects[1]);
                return plainCircle.Alpha == 1 && plainCircle.IsPresent;
            });
        }

        [Test]
        public void TestClickDotOpensGimmickPopoverAndEditsNote()
        {
            enterGimmicksMode();

            AddUntilStep("wait for gimmick dots", () => this.ChildrenOfType<GimmickPointPiece>().Count() == 3);

            AddStep("click modified note's dot", () =>
            {
                var piece = this.ChildrenOfType<GimmickPointPiece>().Single(p => p.HitObject == EditorBeatmap.HitObjects[0]);
                InputManager.MoveMouseTo(piece);
                InputManager.Click(MouseButton.Left);
            });

            AddUntilStep("gimmick popover opens", () =>
                this.ChildrenOfType<GimmickPointPiece.GimmickEditPopover>().SingleOrDefault(p => p.IsPresent) != null);

            AddStep("uncheck remove approach circle in popover", () =>
            {
                var popover = this.ChildrenOfType<GimmickPointPiece.GimmickEditPopover>().Single(p => p.IsPresent);
                var checkbox = popover.ChildrenOfType<FormCheckBox>().First();
                checkbox.Current.Value = false;
            });

            AddAssert("note gimmick cleared and dot hidden while popover stays open", () =>
            {
                var piece = this.ChildrenOfType<GimmickPointPiece>().Single(p => p.HitObject == EditorBeatmap.HitObjects[0]);
                var popover = this.ChildrenOfType<GimmickPointPiece.GimmickEditPopover>().SingleOrDefault(p => p.IsPresent);
                return EditorBeatmap.HitObjects[0].Gimmick == null && piece.Alpha == 0 && popover != null;
            });

            AddStep("enable decoy in the still-open popover", () =>
            {
                var popover = this.ChildrenOfType<GimmickPointPiece.GimmickEditPopover>().Single(p => p.IsPresent);
                var decoyCheck = popover.ChildrenOfType<FormCheckBox>().ElementAt(1);
                decoyCheck.Current.Value = true;
            });

            AddAssert("decoy applied and dot visible again", () =>
            {
                var piece = this.ChildrenOfType<GimmickPointPiece>().Single(p => p.HitObject == EditorBeatmap.HitObjects[0]);
                return EditorBeatmap.HitObjects[0].Gimmick?.IsDecoy == true && piece.Alpha == 1;
            });
        }

        [Test]
        public void TestPopoverEditsAllSelectedNotesWhenClickedNoteIsSelected()
        {
            enterGimmicksMode();

            AddUntilStep("wait for gimmick dots", () => this.ChildrenOfType<GimmickPointPiece>().Count() == 3);

            AddStep("select first two notes", () =>
            {
                EditorBeatmap.SelectedHitObjects.Clear();
                EditorBeatmap.SelectedHitObjects.Add(EditorBeatmap.HitObjects[0]);
                EditorBeatmap.SelectedHitObjects.Add(EditorBeatmap.HitObjects[1]);
            });

            AddStep("click first note's dot", () =>
            {
                var piece = this.ChildrenOfType<GimmickPointPiece>().Single(p => p.HitObject == EditorBeatmap.HitObjects[0]);
                InputManager.MoveMouseTo(piece);
                InputManager.Click(MouseButton.Left);
            });

            AddUntilStep("gimmick popover opens", () =>
                this.ChildrenOfType<GimmickPointPiece.GimmickEditPopover>().SingleOrDefault(p => p.IsPresent) != null);

            AddStep("enable decoy in popover", () =>
            {
                var popover = this.ChildrenOfType<GimmickPointPiece.GimmickEditPopover>().Single(p => p.IsPresent);
                var decoyCheck = popover.ChildrenOfType<FormCheckBox>().ElementAt(1);
                decoyCheck.Current.Value = true;
            });

            AddAssert("both selected notes became decoys and both dots are visible", () =>
            {
                var piece0 = this.ChildrenOfType<GimmickPointPiece>().Single(p => p.HitObject == EditorBeatmap.HitObjects[0]);
                var piece1 = this.ChildrenOfType<GimmickPointPiece>().Single(p => p.HitObject == EditorBeatmap.HitObjects[1]);
                return EditorBeatmap.HitObjects[0].Gimmick?.IsDecoy == true
                       && EditorBeatmap.HitObjects[1].Gimmick?.IsDecoy == true
                       && piece0.Alpha == 1
                       && piece1.Alpha == 1;
            });
        }

        [Test]
        public void TestDecoyAnimatesFromRedToComboColourDuringApproach()
        {
            var expectedRed = new Color4(235, 55, 55, 255);
            Color4 normalColour = default;
            HitCircle decoy = null!;
            HitCircle normalCircle = null!;

            AddStep("add normal and decoy circles", () =>
            {
                normalCircle = new HitCircle
                {
                    StartTime = 1800,
                    Position = new Vector2(180, 192),
                };
                decoy = new HitCircle
                {
                    StartTime = 2000,
                    Position = new Vector2(256, 192),
                    Gimmick = new HitObjectGimmick { IsDecoy = true },
                };
                EditorBeatmap.Add(normalCircle);
                EditorBeatmap.Add(decoy);
            });

            AddStep("seek to decoy early approach", () => EditorClock.Seek(decoy.StartTime - decoy.TimePreempt * 0.9));

            AddUntilStep("compose shows decoy like a normal circle", () =>
            {
                var drawable = this.ChildrenOfType<DrawableHitCircle>().FirstOrDefault(d => d.HitObject == decoy);
                return drawable != null && drawable.AccentColour.Value != expectedRed;
            });

            enterGimmicksMode();
            AddStep("seek to decoy early approach", () => EditorClock.Seek(decoy.StartTime - decoy.TimePreempt * 0.9));

            AddUntilStep("decoy holds red during initial 15% of approach", () =>
            {
                var normal = gimmickCircle(normalCircle);
                var drawable = gimmickCircle(decoy);
                if (normal == null || drawable == null)
                    return false;

                normalColour = normal.AccentColour.Value;
                return normalColour != expectedRed && drawable.AccentColour.Value == expectedRed;
            });

            AddStep("seek to decoy mid-fade", () => EditorClock.Seek(decoy.StartTime - decoy.TimePreempt * 0.4));

            AddUntilStep("decoy blends between red and combo colour", () =>
            {
                var drawable = gimmickCircle(decoy);
                return drawable != null && drawable.AccentColour.Value != expectedRed && drawable.AccentColour.Value != normalColour;
            });

            AddStep("seek to decoy late approach", () => EditorClock.Seek(decoy.StartTime - decoy.TimePreempt * 0.02));

            AddUntilStep("decoy nearly reaches combo colour before hit time", () =>
            {
                var drawable = gimmickCircle(decoy);
                if (drawable == null)
                    return false;

                // Interpolation.ValueAt blends Color4 in linear RGB, where the 95% fade is ~96% done at 98% of preempt.
                var c = ((Colour4)drawable.AccentColour.Value).ToLinear();
                var target = ((Colour4)normalColour).ToLinear();
                return System.MathF.Abs(c.R - target.R) < 0.05f
                       && System.MathF.Abs(c.G - target.G) < 0.05f
                       && System.MathF.Abs(c.B - target.B) < 0.05f;
            });
        }

        private DrawableHitCircle? gimmickCircle(HitObject hitObject)
            => Editor.ChildrenOfType<GimmicksScreen>().SingleOrDefault()?.ChildrenOfType<DrawableHitCircle>().FirstOrDefault(d => d.HitObject != null && d.HitObject.StartTime == hitObject.StartTime);

        private void enterGimmicksMode()
        {
            AddStep("enter gimmicks mode", () => Editor.Mode.Value = EditorScreenMode.Gimmicks);
            AddUntilStep("wait for gimmicks screen", () => Editor.ChildrenOfType<GimmicksScreen>().SingleOrDefault()?.IsLoaded == true);
        }
    }
}
