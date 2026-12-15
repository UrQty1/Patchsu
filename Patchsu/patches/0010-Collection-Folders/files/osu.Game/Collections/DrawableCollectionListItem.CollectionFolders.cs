//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Threading;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Collections
{
    // Patchsu patch 10: right-click menu (merge into, rename, new sub-collection).
    // Holding the left mouse button on the name box drags the row onto another one to merge or move it.
    public partial class DrawableCollectionListItem : IHasContextMenu
    {
        /// <summary>
        /// How long the left mouse button is held on the name box before the row starts dragging.
        /// </summary>
        public const double MERGE_HOLD_DURATION = 500;

        /// <summary>
        /// Space left of the name in the name box.
        /// </summary>
        public const float TEXT_PADDING = item_height / 2;

        /// <summary>
        /// Size of the name in the name box (the text area left above the beatmap count).
        /// </summary>
        public const float NAME_TEXT_SIZE = (item_height - 12) / 2;

        /// <summary>
        /// Indent of a sub-collection row under its parent.
        /// </summary>
        public const float FOLDER_INDENT = 25;

        /// <summary>
        /// The "+" and delete buttons are a bit wider when both show.
        /// </summary>
        private const float folder_button_width = item_height;

        /// <summary>
        /// Indent level in the folder tree.
        /// </summary>
        public int FolderDepth { get; init; }

        /// <summary>
        /// Path of the parent collection row. The text box only shows (and edits) the rest of the name.
        /// </summary>
        public string[] FolderParent { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Creates a sub-collection inside the given folder. The "+" button is hidden when null.
        /// </summary>
        public Action<string[]>? AddSubCollection { get; init; }

        /// <summary>
        /// Focuses the name text box with everything selected.
        /// </summary>
        public void FocusName() => Schedule(() =>
        {
            GetContainingFocusManager()?.ChangeFocus(TextBox);
            TextBox.SelectAll();
        });

        /// <summary>
        /// Starts dragging this row to merge it into another one. Null turns the hold off.
        /// </summary>
        public Action<DrawableCollectionListItem>? BeginMergeDrag { get; init; }

        /// <summary>
        /// The name text box, which the drag preview copies.
        /// </summary>
        public Drawable NameBox => TextBox;

        public string DisplayName => TextBox.Current.Value;

        public int BeatmapCount => Model.PerformRead(c => c.IsValid ? c.BeatmapMD5Hashes.Count : 0);

        public string[] FolderPath => CollectionFolders.Split(Model.PerformRead(c => c.IsValid ? c.Name : string.Empty));

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        private ScheduledDelegate? mergeHoldDelegate;
        private Vector2 mergeHoldPosition;
        private bool isMergeDragging;

        /// <summary>
        /// How far the cursor moves before the hold counts as a text selection instead.
        /// </summary>
        private const float merge_hold_tolerance = 10;

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            if (e.Button == MouseButton.Left && BeginMergeDrag != null && Model.IsManaged && TextBox.ReceivePositionalInputAt(e.ScreenSpaceMousePosition))
            {
                mergeHoldDelegate?.Cancel();
                mergeHoldPosition = e.ScreenSpaceMousePosition;
                mergeHoldDelegate = Scheduler.AddDelayed(() =>
                {
                    mergeHoldDelegate = null;

                    if (Vector2.Distance(GetContainingInputManager()!.CurrentState.Mouse.Position, mergeHoldPosition) > merge_hold_tolerance)
                        return;

                    // the press focused the name box, the row is dragged instead.
                    if (TextBox.HasFocus)
                        GetContainingFocusManager()?.ChangeFocus(null);

                    isMergeDragging = true;
                    BeginMergeDrag(this);
                }, MERGE_HOLD_DURATION);
            }

            return base.OnMouseDown(e);
        }

        protected override bool OnMouseMove(MouseMoveEvent e)
        {
            if (mergeHoldDelegate != null && Vector2.Distance(e.ScreenSpaceMousePosition, mergeHoldPosition) > merge_hold_tolerance)
                cancelMergeHold();

            return base.OnMouseMove(e);
        }

        // takes the drag while the row is dragged, so the list doesn't scroll and the name box doesn't select text.
        protected override bool OnDragStart(DragStartEvent e) => isMergeDragging || base.OnDragStart(e);

        protected override void OnMouseUp(MouseUpEvent e)
        {
            if (e.Button == MouseButton.Left)
            {
                cancelMergeHold();
                isMergeDragging = false;
            }

            base.OnMouseUp(e);
        }

        private void cancelMergeHold()
        {
            mergeHoldDelegate?.Cancel();
            mergeHoldDelegate = null;
        }

        /// <summary>
        /// Highlights the row as the one a dragged row merges into.
        /// </summary>
        public void SetMergeTarget(bool isTarget)
        {
            IsMergeTarget = isTarget;

            // the same border as a focused name box.
            TextBox.BorderThickness = isTarget || TextBox.HasFocus ? 3 : 0;
        }

        public bool IsMergeTarget { get; private set; }

        public MenuItem[] ContextMenuItems
        {
            get
            {
                if (!Model.IsManaged)
                    return Array.Empty<MenuItem>();

                string[] path = FolderPath;
                var items = new List<MenuItem>();

                // anything but itself and its own sub-collections.
                var mergeTargets = realm.Run(r => CollectionFolders.BuildTree(r.All<BeatmapCollection>()
                                                                               .OrderBy(c => c.Name)
                                                                               .AsEnumerable()
                                                                               .Where(c => !CollectionFolders.IsSameOrInside(CollectionFolders.Split(c.Name), path)))
                                                                    .SelectMany(n => createMergeTargets(n, path))
                                                                    .ToList());

                if (mergeTargets.Count > 0)
                    items.Add(new OsuMenuItem("Merge into") { Icon = FontAwesome.Solid.CompressArrowsAlt, Items = mergeTargets });

                items.Add(new OsuMenuItem("Rename", MenuItemType.Standard, FocusName) { Icon = FontAwesome.Solid.PencilAlt });

                if (AddSubCollection != null)
                    items.Add(new OsuMenuItem("New sub-collection", MenuItemType.Standard, () => AddSubCollection(path)) { Icon = FontAwesome.Solid.FolderPlus });

                return items.ToArray();
            }
        }

        /// <summary>
        /// A folder with sub-collections opens a submenu that starts with the folder's own collection.
        /// </summary>
        private IEnumerable<MenuItem> createMergeTargets(CollectionFolders.Node node, string[] source)
        {
            var items = node.Collections.Select(c =>
            {
                Guid id = c.ID;
                return (MenuItem)new OsuMenuItem(node.Name, MenuItemType.Standard, () => CollectionFolders.MergeInto(realm, source, id));
            }).ToList();

            if (node.Children.Count == 0)
                return items;

            if (items.Count > 0)
                items.Add(new OsuMenuItemSpacer());

            items.AddRange(node.Children.SelectMany(c => createMergeTargets(c, source)));

            return new MenuItem[] { new OsuMenuItem(node.Name) { Items = items } };
        }

        protected override void Dispose(bool isDisposing)
        {
            mergeHoldDelegate?.Cancel();
            base.Dispose(isDisposing);
        }

        private partial class ItemTextBox
        {
            // the row takes the drag while it's dragged (see OnDragStart above).
            protected override bool OnDragStart(DragStartEvent e) => this.FindClosestParent<DrawableCollectionListItem>()?.isMergeDragging != true && base.OnDragStart(e);
        }

        private partial class ItemContent
        {
            public string[] FolderParent { get; init; } = Array.Empty<string>();

            public Action<string[]>? AddSubCollection { get; init; }

            /// <summary>
            /// Left indent (padding, so the buttons stay on screen).
            /// </summary>
            public float Indent
            {
                init => Padding = new MarginPadding { Left = value };
            }

            private bool showAddButton => collection.IsManaged && AddSubCollection != null;

            [Resolved]
            private RealmAccess realm { get; set; } = null!;

            private AddSubCollectionButton createAddSubCollectionButton() => new AddSubCollectionButton
            {
                Anchor = Anchor.CentreRight,
                Origin = Anchor.CentreRight,
                X = -folder_button_width,
                IsTextBoxHovered = v => TextBox.ReceivePositionalInputAt(v),
                Action = () => AddSubCollection!(CollectionFolders.Split(collection.PerformRead(c => c.IsValid ? c.Name : string.Empty))),
            };

            /// <summary>
            /// The name below the parent collection row ("Parent/Child" shows as "Child").
            /// </summary>
            private string displayName(string name)
            {
                if (FolderParent.Length == 0)
                    return name;

                string[] segments = CollectionFolders.Split(name);
                return CollectionFolders.IsSameOrInside(segments, FolderParent) ? CollectionFolders.Join(segments.Skip(FolderParent.Length)) : name;
            }

            private void commitFolderName()
            {
                if (!collection.IsManaged)
                    return;

                string oldName = collection.PerformRead(c => c.Name);

                if (displayName(oldName) == TextBox.Current.Value)
                    return;

                if (FolderParent.Length == 0)
                {
                    // top level rows keep the vanilla behaviour, plus sub-collections follow a renamed parent.
                    string[] newPath = CollectionFolders.Split(TextBox.Current.Value);

                    if (TextBox.Current.Value.Contains(CollectionFolders.SEPARATOR) || CollectionFolders.MoveFolder(realm, CollectionFolders.Split(oldName), newPath) == 0)
                        collection.PerformWrite(c => c.Name = TextBox.Current.Value);
                    return;
                }

                string[] relative = CollectionFolders.SplitNonEmpty(TextBox.Current.Value);

                if (relative.Length == 0)
                {
                    TextBox.Current.Value = displayName(oldName);
                    return;
                }

                string[] target = FolderParent.Concat(relative).ToArray();

                // move sub-collections along with it, unless it's being moved inside itself.
                if (CollectionFolders.MoveFolder(realm, CollectionFolders.Split(oldName), target) == 0)
                    collection.PerformWrite(c => c.Name = CollectionFolders.Join(target));
            }
        }

        /// <summary>
        /// Adds a sub-collection.
        /// </summary>
        public partial class AddSubCollectionButton : OsuClickableContainer
        {
            public Func<Vector2, bool> IsTextBoxHovered = null!;

            private Drawable fadeContainer = null!;
            private Drawable background = null!;

            public AddSubCollectionButton()
            {
                RelativeSizeAxes = Axes.Y;

                Width = folder_button_width + item_height / 2; // add corner radius to cover with fill
                TooltipText = "Add sub-collection";
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                Child = fadeContainer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Alpha = 0.1f,
                    Children = new[]
                    {
                        background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = colours.Green
                        },
                        new SpriteIcon
                        {
                            Anchor = Anchor.CentreRight,
                            Origin = Anchor.Centre,
                            X = -folder_button_width * 0.5f,
                            Size = new Vector2(10),
                            Icon = FontAwesome.Solid.Plus
                        }
                    }
                };
            }

            public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => base.ReceivePositionalInputAt(screenSpacePos) && !IsTextBoxHovered(screenSpacePos);

            protected override bool OnHover(HoverEvent e)
            {
                fadeContainer.FadeTo(1f, 100, Easing.Out);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                fadeContainer.FadeTo(0.1f, 100);
                base.OnHoverLost(e);
            }

            protected override bool OnClick(ClickEvent e)
            {
                background.FlashColour(Color4.White, 150);

                return base.OnClick(e);
            }
        }
    }
}
