//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.UserInterface;
using osu.Game.Collections;
using osu.Game.Database;
using osu.Game.Overlays;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// Patchsu patch 10: top-level collection box using the default <see cref="PanelGroup"/> look with the folder context menu.
    /// </summary>
    public partial class PanelCollectionGroup : PanelGroup, IHasPopover
    {
        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        [Resolved]
        private ManageCollectionsDialog? manageCollectionsDialog { get; set; }

        private Popover? pendingPopover;

        public override MenuItem[] ContextMenuItems =>
            Item?.Model is not CollectionFolderGroupDefinition folder
                ? base.ContextMenuItems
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
}
