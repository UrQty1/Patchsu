// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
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

        public HitObjectGimmickToolboxGroup()
            : base("hit object")
        {
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Child = new FillFlowContainer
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
            };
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
