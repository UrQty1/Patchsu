//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osuTK;

namespace osu.Game.Screens.Edit.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): edits per-hit-object gimmick overrides for the selected notes on the right sidebar of <see cref="GimmicksScreen"/>.
    /// </summary>
    public partial class HitObjectGimmickToolboxGroup : EditorToolboxGroup
    {
        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        private readonly BindableList<HitObject> selectedHitObjects = new BindableList<HitObject>();

        private OsuSpriteText emptyHint = null!;
        private HitObjectGimmickSettingsFlow settings = null!;
        private GimmickContractedSummary summary = null!;

        public HitObjectGimmickToolboxGroup()
            : base("hit object")
        {
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Child = (summary = new GimmickContractedSummary(new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(5),
                Children = new Drawable[]
                {
                    emptyHint = new OsuSpriteText
                    {
                        Text = "Select a hit object.",
                        Font = OsuFont.GetFont(size: 13),
                        Colour = colourProvider.Content2,
                    },
                    settings = new HitObjectGimmickSettingsFlow(() => editorBeatmap.SelectedHitObjects),
                },
            }, HitObjectComposer.GIMMICK_RIGHT_TOOLBOX_WIDTH)).CreateHolder();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            selectedHitObjects.BindTo(editorBeatmap.SelectedHitObjects);
            selectedHitObjects.BindCollectionChanged((_, _) => refresh(), true);
            editorBeatmap.GimmicksChanged += refresh;
            editorBeatmap.BeatmapReprocessed += refresh;
        }

        private void refresh()
        {
            bool hasSelection = editorBeatmap.SelectedHitObjects.Count > 0;

            emptyHint.Alpha = hasSelection ? 0 : 1;
            settings.Alpha = hasSelection ? 1 : 0;

            if (hasSelection)
                settings.Refresh();

            updateSummary();
        }

        // the labels shown while the sidebar is contracted: values all selected notes share.
        private void updateSummary()
        {
            summary.Begin();

            var targets = editorBeatmap.SelectedHitObjects;

            if (targets.Count > 0)
            {
                var first = targets[0].Gimmick;
                bool approach = true, decoy = true, fake = true, hidden = true, sameKey = true;
                float cs = first?.CircleSize ?? float.NaN, ar = first?.ApproachRate ?? float.NaN, od = first?.OverallDifficulty ?? float.NaN, hp = first?.HPLoss ?? float.NaN;

                foreach (var obj in targets)
                {
                    var g = obj.Gimmick;
                    approach &= g?.HideApproachCircle == true;
                    decoy &= g?.IsDecoy == true;
                    fake &= g?.IsFakeNote == true;
                    hidden &= g?.ForceHidden == true;
                    sameKey &= (g?.RequiredKey ?? HitObjectRequiredKey.None) == (first?.RequiredKey ?? HitObjectRequiredKey.None);
                    cs = same(cs, g?.CircleSize);
                    ar = same(ar, g?.ApproachRate);
                    od = same(od, g?.OverallDifficulty);
                    hp = same(hp, g?.HPLoss);
                }

                if (approach) summary.AddLine("No AC");
                if (decoy) summary.AddLine("Decoy");
                if (fake) summary.AddLine("Fake");
                if (hidden) summary.AddLine("HD");

                if (sameKey && first?.RequiredKey is HitObjectRequiredKey key && key != HitObjectRequiredKey.None)
                    summary.AddLine(key == HitObjectRequiredKey.Left ? "Key: K1" : "Key: K2");

                summary.AddNumber("CS", cs);
                summary.AddNumber("AR", ar);
                summary.AddNumber("OD", od);
                summary.AddNumber("HP", hp, "%");
            }

            summary.Commit();

            static float same(float value, float? other) => float.IsNaN(value) || value != (other ?? float.NaN) ? float.NaN : value;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            selectedHitObjects.UnbindAll();

            if (editorBeatmap.IsNotNull())
            {
                editorBeatmap.GimmicksChanged -= refresh;
                editorBeatmap.BeatmapReprocessed -= refresh;
            }
        }
    }
}
