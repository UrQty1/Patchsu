// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//Patched for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Game.Collections;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Graphics.Backgrounds;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;
using WebCommonStrings = osu.Game.Resources.Localisation.Web.CommonStrings;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// Patchsu patch 10: a compact mini-group row for sub-collections, matching <see cref="PanelGroup"/>'s blue accent and triangles.
    /// </summary>
    public partial class PanelCollectionFolder : Panel, IHasPopover
    {
        public const float HEIGHT = 38;

        /// <summary>
        /// Half of <see cref="PanelGroup"/>'s collapsed slide (50 px), matching beatmap difficulty panels.
        /// </summary>
        protected override float CollapsedXOffset => 50f;

        private Drawable chevronIcon = null!;
        private TrianglesV2 triangles = null!;
        private SpriteIcon folderIcon = null!;
        private OsuSpriteText titleText = null!;
        private CircularContainer countPill = null!;
        private OsuSpriteText countText = null!;
        private Box glow = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        [Resolved]
        private ManageCollectionsDialog? manageCollectionsDialog { get; set; }

        private CollectionFolderGroupDefinition folder
        {
            get
            {
                Debug.Assert(Item != null);
                return (CollectionFolderGroupDefinition)Item.Model;
            }
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Height = HEIGHT;

            Icon = chevronIcon = new Container
            {
                AlwaysPresent = true,
                RelativeSizeAxes = Axes.Y,
                Width = 4f,
                Alpha = 0f,
                Child = new SpriteIcon
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Icon = FontAwesome.Solid.ChevronDown,
                    Size = new Vector2(10),
                    Colour = colourProvider.Background3,
                },
            };

            Background = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = colourProvider.Highlight1,
            };

            AccentColour = colourProvider.Highlight1;

            Content.Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colourProvider.Background5,
                },
                triangles = new TrianglesV2
                {
                    RelativeSizeAxes = Axes.Both,
                    Thickness = 0.02f,
                    SpawnRatio = 0.4f,
                    Colour = ColourInfo.GradientHorizontal(colourProvider.Background6, colourProvider.Background5),
                },
                glow = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Width = 0.5f,
                    Alpha = 0f,
                    Colour = ColourInfo.GradientHorizontal(colourProvider.Highlight1, colourProvider.Highlight1.Opacity(0f)),
                },
                new FillFlowContainer
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(7, 0),
                    X = 10f,
                    Children = new Drawable[]
                    {
                        folderIcon = new SpriteIcon
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Size = new Vector2(15),
                            Icon = FontAwesome.Solid.Folder,
                            Colour = colourProvider.Content2,
                        },
                        titleText = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Font = OsuFont.Style.Heading2,
                            UseFullGlyphHeight = false,
                        },
                    }
                },
                countPill = new CircularContainer
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Size = new Vector2(50f, 14f),
                    Margin = new MarginPadding { Right = 30f },
                    Masking = true,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4.Black.Opacity(0.7f),
                        },
                        countText = new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Font = OsuFont.Style.Caption1.With(weight: FontWeight.Bold),
                            UseFullGlyphHeight = false,
                        }
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            Expanded.BindValueChanged(_ => updateExpandedState(animated: true), true);
        }

        private void updateExpandedState(bool animated)
        {
            const float duration = 500;
            float d = animated ? duration : 0;

            bool expanded = Expanded.Value;
            bool isDeep = Item?.Model is CollectionFolderGroupDefinition { IsDeep: true };

            chevronIcon.ResizeWidthTo(expanded ? 18f : 4f, d, Easing.OutQuint);
            chevronIcon.FadeTo(expanded ? 1f : 0f, d, Easing.OutQuint);

            ColourInfo triangleColour = expanded
                ? ColourInfo.GradientHorizontal(colourProvider.Highlight1.Opacity(0.18f), colourProvider.Highlight1.Opacity(0f))
                : ColourInfo.GradientHorizontal(colourProvider.Background6, colourProvider.Background5);

            triangles.FadeColour(triangleColour, d, Easing.OutQuint);
            triangles.FadeTo(isDeep ? 0.65f : 1f, d, Easing.OutQuint);

            glow.FadeTo(expanded ? (isDeep ? 0.20f : 0.28f) : 0f, d, Easing.OutQuint);

            folderIcon.Icon = expanded ? FontAwesome.Solid.FolderOpen : FontAwesome.Solid.Folder;
            folderIcon.FadeColour(expanded ? colourProvider.Highlight1 : colourProvider.Content2, d, Easing.OutQuint);
        }

        protected override void PrepareForUse()
        {
            base.PrepareForUse();

            titleText.Text = folder.Title;
            countText.Text = Item!.NestedItemCount.ToString("N0");
            updateExpandedState(animated: false);
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            // Keep the count pill pinned to the screen regardless of the X position of TopLevelContent (see PanelGroup).
            countPill.X = -TopLevelContent.X;
        }

        private Popover? pendingPopover;

        public override MenuItem[] ContextMenuItems =>
            Item == null
                ? Array.Empty<MenuItem>()
                : CollectionFolderMenu.CreateItems(
                    folder,
                    Expanded.Value,
                    () => TriggerClick(),
                    realm,
                    dialogOverlay,
                    manageCollectionsDialog,
                    popover =>
                    {
                        pendingPopover = popover;
                        this.ShowPopover();
                    });

        public Popover GetPopover() => pendingPopover ?? CollectionFolderMenu.CreateEmptyPopover();
    }

    /// <summary>
    /// Patchsu patch 10: shared context menu and name popover used by both <see cref="PanelCollectionGroup"/> and <see cref="PanelCollectionFolder"/>.
    /// </summary>
    internal static partial class CollectionFolderMenu
    {
        public static MenuItem[] CreateItems(
            CollectionFolderGroupDefinition current,
            bool expanded,
            Action toggleExpand,
            RealmAccess realm,
            IDialogOverlay? dialogOverlay,
            ManageCollectionsDialog? manageCollectionsDialog,
            Action<Popover> showPopover)
        {
            var segments = current.Segments.ToArray();

            var items = new List<MenuItem>
            {
                new OsuMenuItem(expanded ? WebCommonStrings.ButtonsCollapse.ToSentence() : WebCommonStrings.ButtonsExpand.ToSentence(), MenuItemType.Highlighted, toggleExpand)
            };

            if (current.IsNotInCollection)
                return items.ToArray();

            items.Add(new OsuMenuItemSpacer());

            items.Add(new OsuMenuItem("New sub-collection...", MenuItemType.Standard,
                () => showPopover(new FolderNamePopover($"New sub-collection in \"{current.Title}\"", string.Empty, name => CollectionFolders.CreateCollection(realm, segments, name), true)))
            {
                Icon = FontAwesome.Solid.FolderPlus
            });

            items.Add(new OsuMenuItem("Rename...", MenuItemType.Standard,
                () => showPopover(new FolderNamePopover($"Rename \"{current.Title}\"", current.Title.ToString(), name => CollectionFolders.RenameFolder(realm, segments, name))))
            {
                Icon = FontAwesome.Solid.PencilAlt
            });

            var moveTargets = createMoveTargets(realm, segments);

            if (moveTargets.Count > 0)
                items.Add(new OsuMenuItem("Move to") { Items = moveTargets });

            // its beatmaps (sub-collections included) go into the parent collection.
            if (segments.Length > 1)
            {
                items.Add(new OsuMenuItem("Merge into parent", MenuItemType.Standard, () => CollectionFolders.MergeIntoParent(realm, segments))
                {
                    Icon = FontAwesome.Solid.CompressArrowsAlt
                });
            }

            if (manageCollectionsDialog != null)
                items.Add(new OsuMenuItem("Manage collections...", MenuItemType.Standard, manageCollectionsDialog.Show));

            items.Add(new OsuMenuItemSpacer());
            items.Add(new OsuMenuItem(WebCommonStrings.ButtonsDelete, MenuItemType.Destructive, () => confirmDelete(realm, dialogOverlay, segments)));

            return items.ToArray();
        }

        public static Popover CreateEmptyPopover() => new FolderNamePopover(string.Empty, string.Empty, _ => { });

        private static List<MenuItem> createMoveTargets(RealmAccess realm, string[] segments)
        {
            var targets = new List<MenuItem>();

            if (segments.Length > 1)
                targets.Add(new OsuMenuItem("Top level", MenuItemType.Standard, () => CollectionFolders.MoveFolderInto(realm, segments, Array.Empty<string>())));

            var folders = realm.Run(r => CollectionFolders.Flatten(CollectionFolders.BuildTree(r.All<BeatmapCollection>().OrderBy(c => c.Name).AsEnumerable()))
                                                          .Select(n => n.Segments)
                                                          .ToList());

            foreach (string[] target in folders)
            {
                // can't move into itself, anything inside it, or where it already is.
                if (CollectionFolders.IsSameOrInside(target, segments) || target.AsSpan().SequenceEqual(segments.AsSpan(0, segments.Length - 1)))
                    continue;

                targets.Add(new OsuMenuItem(string.Join(" / ", target), MenuItemType.Standard, () => CollectionFolders.MoveFolderInto(realm, segments, target)));
            }

            return targets;
        }

        private static void confirmDelete(RealmAccess realm, IDialogOverlay? dialogOverlay, string[] segments)
        {
            var (collections, beatmaps) = CollectionFolders.CountFolder(realm, segments);

            if (collections == 0)
                return;

            void delete() => CollectionFolders.DeleteFolder(realm, segments);

            if (beatmaps == 0 && collections == 1)
                delete();
            else
                dialogOverlay?.Push(new DeleteFolderDialog(CollectionFolders.Join(segments), collections, beatmaps, delete));
        }

        private partial class DeleteFolderDialog : DeletionDialog
        {
            public DeleteFolderDialog(string path, int collections, int beatmaps, Action deleteAction)
            {
                BodyText = collections > 1
                    ? $"{path} and {collections - 1:N0} sub-collection{(collections == 2 ? string.Empty : "s")} ({beatmaps:N0} beatmap{(beatmaps == 1 ? string.Empty : "s")})"
                    : $"{path} ({beatmaps:N0} beatmap{(beatmaps == 1 ? string.Empty : "s")})";
                DangerousAction = deleteAction;
            }
        }

        private partial class FolderNamePopover : OsuPopover
        {
            private readonly Action<string> commit;
            private readonly OsuTextBox textBox;

            public FolderNamePopover(string title, string initialText, Action<string> commit, bool showsEmptyHint = false)
            {
                this.commit = commit;

                Child = new FillFlowContainer
                {
                    Width = 280,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 8),
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Text = title,
                            Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                        },
                        textBox = new OsuTextBox
                        {
                            RelativeSizeAxes = Axes.X,
                            Text = initialText,
                            PlaceholderText = "Name",
                            CommitOnFocusLost = false,
                        },
                        new OsuTextFlowContainer(s => s.Font = OsuFont.Style.Caption2)
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Alpha = 0.6f,
                            Text = showsEmptyHint
                                ? $"Enter to confirm. \"{CollectionFolders.SEPARATOR}\" nests it deeper. It shows up here once it has a beatmap."
                                : $"Enter to confirm. \"{CollectionFolders.SEPARATOR}\" nests it deeper.",
                        },
                    }
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                textBox.OnCommit += (_, _) =>
                {
                    string text = textBox.Text.Trim();

                    if (text.Length > 0)
                        commit(text);

                    this.HidePopover();
                };

                ScheduleAfterChildren(() =>
                {
                    GetContainingFocusManager()?.ChangeFocus(textBox);
                    textBox.SelectAll();
                });
            }

            protected override bool OnKeyDown(KeyDownEvent e)
            {
                // Keep typing out of song select (e.g. the search box or carousel hotkeys).
                if (e.Key == Key.Escape)
                {
                    this.HidePopover();
                    return true;
                }

                return base.OnKeyDown(e);
            }
        }
    }
}
