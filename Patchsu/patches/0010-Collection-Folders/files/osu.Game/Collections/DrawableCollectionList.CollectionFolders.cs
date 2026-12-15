//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Graphics;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation;
using osuTK;
using osuTK.Input;

namespace osu.Game.Collections
{
    // Patchsu patch 10: a row dragged with the right mouse button merges into the row it's dropped on (middle of the row),
    // or moves next to it (top edge) / inside it (bottom edge), shown by a line where it would go.
    public partial class DrawableCollectionList
    {
        [Resolved]
        private OsuContextMenuContainer? contextMenuContainer { get; set; }

        private DrawableCollectionListItem? mergeSource;
        private string[] mergeSourcePath = Array.Empty<string>();
        private MergeDragPreview? mergePreview;
        private Container? moveLine;

        /// <summary>
        /// Whether the dragged row would move (next to / inside the row under the cursor) when dropped.
        /// </summary>
        public bool ShowingMoveLine => moveLine?.Alpha > 0;

        /// <summary>
        /// Preview position relative to the cursor.
        /// </summary>
        private Vector2 mergeGrabOffset;

        private DrawableCollectionListItem? hoveredRow;
        private DropKind hoveredKind;
        private DrawableCollectionListItem? dropRow;
        private DropKind dropKind;

        private enum DropKind
        {
            None,

            /// <summary>
            /// Merge into the row.
            /// </summary>
            Merge,

            /// <summary>
            /// Move next to the row (into the row's parent).
            /// </summary>
            Beside,

            /// <summary>
            /// Move inside the row, as its sub-collection.
            /// </summary>
            Inside,
        }

        private void beginMergeDrag(DrawableCollectionListItem source)
        {
            if (mergeSource != null)
                return;

            contextMenuContainer?.CloseMenu();

            mergeSource = source;
            mergeSourcePath = source.FolderPath;
            source.FadeTo(0.5f, 100);

            var nameBox = source.NameBox;
            var mouse = GetContainingInputManager()!.CurrentState.Mouse.Position;
            mergeGrabOffset = ToLocalSpace(nameBox.ScreenSpaceDrawQuad.TopLeft) - ToLocalSpace(mouse);

            AddInternal(mergePreview = new MergeDragPreview(source.DisplayName, source.BeatmapCount)
            {
                Size = nameBox.DrawSize,
            });

            // above the preview, so it isn't dimmed by it.
            AddInternal(moveLine = new Container
            {
                Origin = Anchor.CentreLeft,
                Height = 3,
                Masking = true,
                CornerRadius = 1.5f,
                Alpha = 0,
                Child = new Box { RelativeSizeAxes = Axes.Both, Colour = colours.Yellow },
            });

            updateMergeDrag();
        }

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        protected override void Update()
        {
            base.Update();

            if (mergeSource != null)
                updateMergeDrag();
        }

        private void updateMergeDrag()
        {
            var mouse = GetContainingInputManager()!.CurrentState.Mouse;

            if (!mouse.IsPressed(MouseButton.Right) || mergeSource?.Parent == null)
            {
                endMergeDrag();
                return;
            }

            mergePreview!.Position = ToLocalSpace(mouse.Position) - ChildOffset + mergeGrabOffset;

            DrawableCollectionListItem? row = null;
            var kind = DropKind.None;

            if (scroll.ScreenSpaceDrawQuad.Contains(mouse.Position))
            {
                // half the spacing between rows counts towards the row next to it, so there's no dead gap.
                float gap = flow.Spacing.Y / 2;

                foreach (var item in flow)
                {
                    if (item is not DrawableCollectionListItem drawable || !drawable.IsPresent || !drawable.Model.IsManaged)
                        continue;

                    var local = drawable.ToLocalSpace(mouse.Position);

                    if (local.X < 0 || local.X > drawable.DrawWidth || local.Y < -gap || local.Y > drawable.DrawHeight + gap)
                        continue;

                    row = drawable;
                    float position = local.Y / drawable.DrawHeight;
                    kind = position < 0.25f ? DropKind.Beside : position > 0.75f ? DropKind.Inside : DropKind.Merge;
                    break;
                }
            }

            if (row != hoveredRow || kind != hoveredKind)
            {
                hoveredRow = row;
                hoveredKind = kind;

                dropRow?.SetMergeTarget(false);

                if (row != null && isValidDrop(row.FolderPath, kind))
                {
                    dropRow = row;
                    dropKind = kind;
                }
                else
                {
                    dropRow = null;
                    dropKind = DropKind.None;
                }

                if (dropKind == DropKind.Merge)
                    dropRow!.SetMergeTarget(true);

                moveLine!.Alpha = dropKind == DropKind.Beside || dropKind == DropKind.Inside ? 1 : 0;
            }

            if (moveLine!.Alpha > 0)
            {
                var nameBox = dropRow!.NameBox;
                var topLeft = ToLocalSpace(nameBox.ScreenSpaceDrawQuad.TopLeft) - ChildOffset;
                float indent = dropKind == DropKind.Inside ? DrawableCollectionListItem.FOLDER_INDENT : 0;
                float gap = flow.Spacing.Y / 2;

                moveLine.Position = new Vector2(topLeft.X + indent, dropKind == DropKind.Inside ? topLeft.Y + nameBox.DrawHeight + gap : topLeft.Y - gap);
                moveLine.Width = nameBox.DrawWidth - indent;
            }
        }

        private bool isValidDrop(string[] rowPath, DropKind kind)
        {
            switch (kind)
            {
                case DropKind.Merge:
                    // not into itself or its own sub-collections.
                    return !CollectionFolders.IsSameOrInside(rowPath, mergeSourcePath);

                case DropKind.Beside:
                case DropKind.Inside:
                    string[] newParent = getNewParent(rowPath, kind);

                    // not inside itself, and not where it already is.
                    return !CollectionFolders.IsSameOrInside(newParent, mergeSourcePath)
                           && !newParent.AsSpan().SequenceEqual(mergeSourcePath.AsSpan(0, mergeSourcePath.Length - 1));

                default:
                    return false;
            }
        }

        private static string[] getNewParent(string[] rowPath, DropKind kind) => kind == DropKind.Inside ? rowPath : rowPath[..^1];

        private void endMergeDrag()
        {
            if (dropRow != null && dropRow.Model.IsManaged)
            {
                switch (dropKind)
                {
                    case DropKind.Merge:
                        Guid targetId = dropRow.Model.ID;
                        CollectionFolders.MergeInto(realm, mergeSourcePath, targetId);
                        break;

                    case DropKind.Beside:
                    case DropKind.Inside:
                        CollectionFolders.MoveFolderInto(realm, mergeSourcePath, getNewParent(dropRow.FolderPath, dropKind));
                        break;
                }
            }

            mergeSource?.FadeTo(1, 100);
            dropRow?.SetMergeTarget(false);
            mergePreview?.FadeOut(100).Expire();
            moveLine?.Expire();

            mergeSource = hoveredRow = dropRow = null;
            hoveredKind = dropKind = DropKind.None;
            mergePreview = null;
            moveLine = null;
        }

        /// <summary>
        /// A see-through copy of the dragged row's name box that follows the cursor.
        /// </summary>
        private partial class MergeDragPreview : CompositeDrawable
        {
            private readonly string name;
            private readonly int count;

            public MergeDragPreview(string name, int count)
            {
                this.name = name;
                this.count = count;

                Alpha = 0.5f;
                Masking = true;
                CornerRadius = 10;
                CornerExponent = 2.5f;
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = colours.GreySeaFoamDarker.Darken(0.5f),
                    },
                    new FillFlowContainer
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Vertical,
                        X = DrawableCollectionListItem.TEXT_PADDING,
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Text = name,
                                Font = OsuFont.Default.With(size: DrawableCollectionListItem.NAME_TEXT_SIZE),
                            },
                            new OsuSpriteText
                            {
                                Text = CommonStrings.ItemsCount(count),
                                Font = OsuFont.Default.With(size: 12, weight: FontWeight.SemiBold),
                                Colour = colours.Yellow,
                            },
                        }
                    },
                };
            }
        }
    }
}
