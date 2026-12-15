// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//Patched for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Edit.Tools;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Edit.Blueprints;
using osu.Game.Rulesets.Osu.Edit.Blueprints.HitCircles.Components;
using osu.Game.Rulesets.Osu.Edit.Blueprints.Sliders.Components;
using osu.Game.Rulesets.Osu.Edit.Blueprints.Spinners.Components;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Edit.Compose.Components;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit
{
    /// <summary>
    /// Patchsu (0012): select-only osu! composer used by the gimmicks editor screen,
    /// backed by a live <see cref="OsuGimmickEditorPreview"/> clone without compose placement/grid toolboxes.
    /// </summary>
    public partial class OsuGimmickHitObjectComposer : HitObjectComposer<OsuHitObject, OsuAction>
    {
        private static readonly Regex selection_regex = new Regex(@"^\d+(,\d+)*$", RegexOptions.Compiled);

        private OsuGimmickEditorPreview? gimmickPreview;

        public OsuGimmickHitObjectComposer(Ruleset ruleset)
            : base(ruleset)
        {
        }

        public override Bindable<TernaryState> SelectionNewComboState { get; } = new Bindable<TernaryState>();

        public override bool ShowsHitObjectGimmicks => true;

        protected override IBeatmap CreatePlayfieldBeatmap()
        {
            gimmickPreview ??= new OsuGimmickEditorPreview(EditorBeatmap, Ruleset);
            return gimmickPreview.PreviewBeatmap;
        }

        protected override IReadOnlyList<Mod> CreatePlayfieldMods()
            => gimmickPreview?.PreviewMods ?? base.CreatePlayfieldMods();

        protected override DrawableRuleset<OsuHitObject> CreateDrawableRuleset(Ruleset ruleset, IBeatmap beatmap, IReadOnlyList<Mod> mods)
            => new DrawableOsuEditorRuleset(ruleset, beatmap, mods);

        protected override IReadOnlyList<CompositionTool<OsuAction>> CompositionTools => Array.Empty<CompositionTool<OsuAction>>();

        protected override IEnumerable<Drawable> CreateTernaryButtons() => Array.Empty<Drawable>();

        protected override ComposeBlueprintContainer CreateBlueprintContainer() => new OsuGimmickBlueprintContainer(this);

        public override HitObject MapBeatmapToPlayfieldObject(HitObject beatmapObject)
            => gimmickPreview?.MapBeatmapToPlayfieldObject(beatmapObject) ?? beatmapObject;

        public override HitObject MapPlayfieldToBeatmapObject(HitObject playfieldObject)
            => gimmickPreview?.MapPlayfieldToBeatmapObject(playfieldObject) ?? playfieldObject;

        internal bool IsVisibilityModActiveAt(double time)
            => gimmickPreview?.IsVisibilityModActiveAt(time) == true;

        [BackgroundDependencyLoader]
        private void load()
        {
            PlayfieldContentContainer.Padding = new MarginPadding(10);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            gimmickPreview?.Attach(DrawableRuleset, action => Scheduler.AddOnce(action), RegeneratePlayfieldAutoplay);
        }

        public override string ConvertSelectionToString()
            => string.Join(',', EditorBeatmap.SelectedHitObjects.Cast<OsuHitObject>().OrderBy(h => h.StartTime)
                                             .Select(h => (h.IndexInCurrentCombo + 1).ToString(CultureInfo.InvariantCulture)));

        public override void SelectFromTimestamp(double timestamp, string objectDescription)
        {
            if (!selection_regex.IsMatch(objectDescription))
                return;

            List<OsuHitObject> remainingHitObjects = EditorBeatmap.HitObjects.Cast<OsuHitObject>().Where(h => h.StartTime >= timestamp).ToList();
            string[] splitDescription = objectDescription.Split(',');

            for (int i = 0; i < splitDescription.Length; i++)
            {
                if (!int.TryParse(splitDescription[i], out int combo) || combo < 1)
                    continue;

                OsuHitObject? current = remainingHitObjects.FirstOrDefault(h => h.IndexInCurrentCombo + 1 == combo);
                if (current == null)
                    continue;

                EditorBeatmap.SelectedHitObjects.Add(current);

                if (i < splitDescription.Length - 1)
                    remainingHitObjects = remainingHitObjects.Where(h => h != current && h.StartTime >= current.StartTime).ToList();
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            gimmickPreview?.Dispose();
            base.Dispose(isDisposing);
        }

        private partial class OsuGimmickBlueprintContainer : ComposeBlueprintContainer
        {
            private readonly OsuGimmickHitObjectComposer gimmickComposer;

            public OsuGimmickBlueprintContainer(OsuGimmickHitObjectComposer composer)
                : base(composer)
            {
                gimmickComposer = composer;
            }

            protected override void TransferBlueprintFor(HitObject hitObject, DrawableHitObject drawableObject)
            {
                if (GetBlueprintFor(hitObject) != null)
                    base.TransferBlueprintFor(hitObject, drawableObject);
            }

            public override HitObjectSelectionBlueprint? CreateHitObjectBlueprintFor(HitObject hitObject) => hitObject switch
            {
                HitCircle circle => new GimmickHitCircleSelectionBlueprint(circle, gimmickComposer),
                Slider slider => new GimmickSliderSelectionBlueprint(slider, gimmickComposer),
                Spinner spinner => new GimmickSpinnerSelectionBlueprint(spinner),
                _ => base.CreateHitObjectBlueprintFor(hitObject),
            };

            protected override bool TryMoveBlueprints(DragEvent e, IList<(SelectionBlueprint<HitObject> blueprint, Vector2[] originalSnapPositions)> blueprints)
                => false;
        }

        private partial class GimmickHitCircleSelectionBlueprint : OsuSelectionBlueprint<HitCircle>
        {
            private readonly OsuGimmickHitObjectComposer composer;
            private readonly HitCirclePiece circlePiece;
            private readonly GimmickHitCircleOverlapMarker marker;
            private bool wasSuppressingHitAnimations;

            private new DrawableHitCircle? DrawableObject => base.DrawableObject as DrawableHitCircle;

            public GimmickHitCircleSelectionBlueprint(HitCircle circle, OsuGimmickHitObjectComposer composer)
                : base(circle)
            {
                this.composer = composer;

                InternalChildren = new Drawable[]
                {
                    marker = new GimmickHitCircleOverlapMarker(),
                    circlePiece = new HitCirclePiece(),
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                ShowHitMarkers.BindValueChanged(_ =>
                {
                    if (!ShowHitMarkers.Value)
                        DrawableObject?.RestoreHitAnimations();
                });
            }

            protected override void Update()
            {
                base.Update();

                var displayObject = DrawableObject?.HitObject as HitCircle ?? HitObject;
                circlePiece.UpdateFrom(displayObject);

                bool suppressHitAnimations = ShowHitMarkers.Value && !composer.IsVisibilityModActiveAt(HitObject.StartTime);
                marker.Alpha = suppressHitAnimations ? 1 : 0;

                if (suppressHitAnimations)
                {
                    marker.RequiredKey = DrawableObject?.GetRequiredKey() ?? HitObjectRequiredKey.None;
                    marker.UpdateFrom(displayObject);
                    DrawableObject?.SuppressHitAnimations();
                }
                else if (wasSuppressingHitAnimations && DrawableObject != null)
                {
                    if (DrawableObject.Result?.IsHit == true)
                        DrawableObject.RestoreHitAnimations();
                    else
                        DrawableObject.RefreshStateTransforms();
                }

                wasSuppressingHitAnimations = suppressHitAnimations;
            }

            public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => DrawableObject?.HitArea.ReceivePositionalInputAt(screenSpacePos) == true;

            public override Quad SelectionQuad => circlePiece.ScreenSpaceDrawQuad;
        }

        private partial class GimmickSliderSelectionBlueprint : OsuSelectionBlueprint<Slider>
        {
            private readonly OsuGimmickHitObjectComposer composer;
            private readonly SliderBodyPiece bodyPiece;
            private readonly HitCirclePiece headPiece;
            private readonly GimmickHitCircleOverlapMarker headMarker;
            private readonly HitCirclePiece tailPiece;
            private bool wasSuppressingHitAnimations;

            private new DrawableSlider? DrawableObject => base.DrawableObject as DrawableSlider;
            private Slider displaySlider => DrawableObject?.HitObject as Slider ?? HitObject;

            public override Quad SelectionQuad
            {
                get
                {
                    var result = bodyPiece.ScreenSpaceDrawQuad.AABBFloat;
                    result = RectangleF.Union(result, headPiece.ScreenSpaceDrawQuad.AABBFloat);
                    result = RectangleF.Union(result, tailPiece.ScreenSpaceDrawQuad.AABBFloat);
                    return result;
                }
            }

            public GimmickSliderSelectionBlueprint(Slider slider, OsuGimmickHitObjectComposer composer)
                : base(slider)
            {
                this.composer = composer;

                InternalChildren = new Drawable[]
                {
                    bodyPiece = new SliderBodyPiece(),
                    headMarker = new GimmickHitCircleOverlapMarker(),
                    headPiece = new HitCirclePiece(),
                    tailPiece = new HitCirclePiece(),
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                bodyPiece.UpdateFrom(displaySlider);

                ShowHitMarkers.BindValueChanged(_ =>
                {
                    if (!ShowHitMarkers.Value)
                        DrawableObject?.RestoreHitAnimations();
                });
            }

            protected override void Update()
            {
                base.Update();

                var slider = displaySlider;
                bodyPiece.UpdateFrom(slider);
                headPiece.UpdateFrom(slider.HeadCircle);
                tailPiece.UpdateFrom(slider.RepeatCount % 2 == 0 ? slider.TailCircle : slider.LastRepeat!);

                bool suppressHitAnimations = ShowHitMarkers.Value && !composer.IsVisibilityModActiveAt(HitObject.StartTime);
                headMarker.Alpha = suppressHitAnimations ? 1 : 0;

                if (suppressHitAnimations)
                {
                    headMarker.RequiredKey = DrawableObject?.HeadCircle.GetRequiredKey() ?? HitObjectRequiredKey.None;
                    headMarker.UpdateFrom(slider.HeadCircle);
                    DrawableObject?.SuppressHitAnimations();
                }
                else if (wasSuppressingHitAnimations && DrawableObject != null)
                {
                    if (DrawableObject.Result?.IsHit == true)
                        DrawableObject.RestoreHitAnimations();
                    else
                        DrawableObject.RefreshStateTransforms();
                }

                wasSuppressingHitAnimations = suppressHitAnimations;
            }

            protected override void OnDeselected()
            {
                base.OnDeselected();
                bodyPiece.RecyclePath();
            }

            public override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
                => bodyPiece.ReceivePositionalInputAt(screenSpacePos)
                   && (IsSelected || DrawableObject?.Body.Alpha > 0 || DrawableObject?.HeadCircle.Alpha > 0);
        }

        private partial class GimmickSpinnerSelectionBlueprint : OsuSelectionBlueprint<Spinner>
        {
            private readonly SpinnerPiece piece;

            public GimmickSpinnerSelectionBlueprint(Spinner spinner)
                : base(spinner)
            {
                InternalChild = piece = new SpinnerPiece();
            }

            protected override void Update()
            {
                base.Update();
                piece.UpdateFrom(DrawableObject?.HitObject as Spinner ?? HitObject);
            }

            public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => piece.ReceivePositionalInputAt(screenSpacePos);
        }
    }
}
