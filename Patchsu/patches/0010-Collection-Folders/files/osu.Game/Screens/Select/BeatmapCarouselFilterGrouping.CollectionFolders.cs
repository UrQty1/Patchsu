//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Graphics.Carousel;
using osu.Game.Localisation;
using osu.Game.Screens.Select.Filter;

namespace osu.Game.Screens.Select
{
    // Patchsu patch 10: "Group by: Collections" shows nested collection folders instead of flat group headers.
    public partial class BeatmapCarouselFilterGrouping
    {
        /// <summary>
        /// Whether the last filter run produced collection folders (<see cref="CollectionFolderGroupDefinition"/> groups).
        /// </summary>
        public bool UsesCollectionFolders { get; private set; }

        private class FolderBuild
        {
            public required CollectionFolderGroupDefinition Definition { get; init; }
            public List<FolderBuild> Children { get; } = new List<FolderBuild>();
            public HashSet<string> Hashes { get; } = new HashSet<string>();
            public List<CarouselItem> Items { get; } = new List<CarouselItem>();
            public int SubtreeItemCount;
        }

        /// <summary>
        /// Whether to show folders for this filter: "Group by: Collections", or "Group by: None" while filtering to a
        /// collection which has sub-collections (<see cref="FilterCriteria.CollectionFolder"/>).
        /// </summary>
        private static bool shouldUseCollectionFolders(FilterCriteria criteria)
            => criteria.Group == GroupMode.Collections || (criteria.Group == GroupMode.None && criteria.CollectionFolder != null);

        private int addCollectionFolders(List<CarouselItem> items, List<CarouselItem> newItems,
                                         Dictionary<object, (CarouselItem, int)> newItemMap,
                                         Dictionary<GroupedBeatmapSet, HashSet<CarouselItem>> newSetMap,
                                         Dictionary<GroupDefinition, HashSet<CarouselItem>> newGroupMap,
                                         FilterCriteria criteria,
                                         CancellationToken cancellationToken)
        {
            // NOTE: the incoming order (realm side name sort) is significant, see `BeatmapCarousel.GetAllCollections()`.
            var tree = CollectionFolders.BuildTree(GetCollections());

            int order = 0;
            var roots = new List<FolderBuild>();

            // Filtering to one collection: its sub-collections are the top level folders, and its own beatmaps follow
            // them without a folder (like "Group by: None").
            FolderBuild? filteredRoot = null;

            if (criteria.Group != GroupMode.Collections && criteria.CollectionFolder != null)
            {
                var node = CollectionFolders.Flatten(tree).FirstOrDefault(n => n.Segments.SequenceEqual(criteria.CollectionFolder));

                filteredRoot = new FolderBuild { Definition = new CollectionFolderGroupDefinition(order++, criteria.CollectionFolder, null) };

                if (node != null)
                {
                    foreach (var collection in node.Collections)
                        filteredRoot.Hashes.UnionWith(collection.BeatmapMD5Hashes);

                    foreach (var child in node.Children)
                        roots.Add(createBuild(child, null));
                }
            }
            else
            {
                foreach (var root in tree)
                    roots.Add(createBuild(root, null));
            }

            FolderBuild createBuild(CollectionFolders.Node node, CollectionFolderGroupDefinition? parent)
            {
                var build = new FolderBuild { Definition = new CollectionFolderGroupDefinition(order++, node.Segments, parent) };

                foreach (var collection in node.Collections)
                    build.Hashes.UnionWith(collection.BeatmapMD5Hashes);

                foreach (var child in node.Children)
                    build.Children.Add(createBuild(child, build.Definition));

                return build;
            }

            FolderBuild? uncollected = filteredRoot == null
                ? new FolderBuild { Definition = CollectionFolderGroupDefinition.CreateNotInCollection() }
                : null;

            // MD5 → folders holding it directly (see `defineGroupsByCollection` for why this is pre-built).
            var md5ToFolders = new Dictionary<string, List<FolderBuild>>();

            void indexFolder(FolderBuild folder)
            {
                foreach (string md5 in folder.Hashes)
                {
                    if (!md5ToFolders.TryGetValue(md5, out var list))
                        md5ToFolders[md5] = list = new List<FolderBuild>();

                    list.Add(folder);
                }

                foreach (var child in folder.Children)
                    indexFolder(child);
            }

            foreach (var root in roots)
                indexFolder(root);

            if (filteredRoot != null)
                indexFolder(filteredRoot);

            foreach (var item in items)
            {
                var beatmap = (BeatmapInfo)item.Model;

                if (string.IsNullOrEmpty(beatmap.MD5Hash))
                    continue;

                if (md5ToFolders.TryGetValue(beatmap.MD5Hash, out var folders))
                {
                    foreach (var folder in folders)
                        folder.Items.Add(item);
                }
                else
                    uncollected?.Items.Add(item);
            }

            if (uncollected != null)
                roots.Add(uncollected);

            foreach (var root in roots)
                countSubtree(root);

            int displayedBeatmapsCount = 0;
            var groupChain = new List<HashSet<CarouselItem>>();

            if (filteredRoot != null)
                emitContents(roots, filteredRoot, null, null);
            else
            {
                foreach (var root in roots)
                    emit(root);
            }

            return displayedBeatmapsCount;

            void emit(FolderBuild folder)
            {
                // Folders with nothing in them (after filtering) are hidden, like vanilla's empty collection groups.
                if (folder.SubtreeItemCount == 0)
                    return;

                cancellationToken.ThrowIfCancellationRequested();

                var group = folder.Definition;

                if (group.Parent != null)
                    group.Parent.HasSubFolders = true;

                groupChain.Add(newGroupMap[group] = new HashSet<CarouselItem>());

                var header = new CarouselItem(group)
                {
                    DrawHeight = group.IsTopLevel ? PanelGroup.HEIGHT : PanelCollectionFolder.HEIGHT,
                    DepthLayer = -2,
                };

                addItem(header, null);
                header.IsVisible = group.Depth == 0;

                emitContents(folder.Children, folder, group, header);

                groupChain.RemoveAt(groupChain.Count - 1);
            }

            // Sub-folders always come first (by name), then the folder's own beatmaps in the current sort.
            void emitContents(List<FolderBuild> children, FolderBuild folder, CollectionFolderGroupDefinition? group, CarouselItem? header)
            {
                foreach (var child in children)
                    emit(child);

                emitItems(folder.Items, group, header);
            }

            // Without a group (filtered root), sets are always shown, like "Group by: None".
            void emitItems(List<CarouselItem> folderItems, CollectionFolderGroupDefinition? group, CarouselItem? header)
            {
                BeatmapInfo? lastBeatmap = null;
                HashSet<CarouselItem>? currentSetItems = null;

                foreach (var item in folderItems)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var beatmap = (BeatmapInfo)item.Model;

                    bool newBeatmapSet = lastBeatmap?.BeatmapSet!.ID != beatmap.BeatmapSet!.ID;

                    if (newBeatmapSet)
                    {
                        var groupedBeatmapSet = new GroupedBeatmapSet(group, beatmap.BeatmapSet!);

                        if (!newSetMap.TryGetValue(groupedBeatmapSet, out currentSetItems))
                            newSetMap[groupedBeatmapSet] = currentSetItems = new HashSet<CarouselItem>();

                        if (header != null)
                            header.NestedItemCount++;

                        if (BeatmapSetsGroupedTogether)
                        {
                            var setItem = new CarouselItem(groupedBeatmapSet)
                            {
                                DrawHeight = PanelBeatmapSet.HEIGHT,
                                DepthLayer = -1
                            };

                            addItem(setItem, currentSetItems);
                            setItem.IsVisible = group == null;
                        }
                    }
                    else if (header != null && !BeatmapSetsGroupedTogether)
                        header.NestedItemCount++;

                    var beatmapItem = new CarouselItem(new GroupedBeatmap(group, beatmap))
                    {
                        DrawHeight = BeatmapSetsGroupedTogether ? PanelBeatmap.HEIGHT : PanelBeatmapStandalone.HEIGHT,
                    };

                    addItem(beatmapItem, currentSetItems);
                    beatmapItem.IsVisible = group == null && !BeatmapSetsGroupedTogether;

                    lastBeatmap = beatmap;
                    displayedBeatmapsCount++;
                }
            }

            void addItem(CarouselItem i, HashSet<CarouselItem>? setItems)
            {
                newItems.Add(i);
                newItemMap[i.Model] = (i, newItems.Count - 1);

                // A folder's group items cover everything inside it, sub-folders included.
                foreach (var g in groupChain)
                    g.Add(i);

                setItems?.Add(i);
                i.IsVisible = false;
            }

            static int countSubtree(FolderBuild folder)
            {
                int count = folder.Items.Count;

                foreach (var child in folder.Children)
                    count += countSubtree(child);

                return folder.SubtreeItemCount = count;
            }
        }
    }

    /// <summary>
    /// Patchsu patch 10: a collection folder in the carousel. Folders are nested by <see cref="Parent"/>.
    /// </summary>
    public sealed record CollectionFolderGroupDefinition : GroupDefinition
    {
        /// <summary>
        /// The folder path segments (<c>["Parent", "Child"]</c>). Empty for "Not in collection".
        /// </summary>
        public IReadOnlyList<string> Segments { get; }

        public string Path { get; }

        public CollectionFolderGroupDefinition? Parent { get; }

        public int Depth { get; }

        public bool HasSubFolders { get; internal set; }

        /// <summary>
        /// The "Not in collection" folder, which isn't a real collection and can't be edited.
        /// </summary>
        public bool IsNotInCollection { get; }

        /// <summary>
        /// Top-level collection boxes ("Group by: Collections" roots and "Not in collection") use the default
        /// <see cref="PanelGroup"/> style; sub-collections use the smaller <see cref="PanelCollectionFolder"/> style.
        /// </summary>
        public bool IsTopLevel => IsNotInCollection || Segments.Count == 1;

        /// <summary>
        /// A sub-folder nested inside another sub-folder (depth 2+ in "Group by: Collections", or depth 1+ in collection dropdown filter).
        /// </summary>
        public bool IsDeep => !IsTopLevel && Parent != null && !Parent.IsTopLevel;

        public CollectionFolderGroupDefinition(int order, IReadOnlyList<string> segments, CollectionFolderGroupDefinition? parent)
            : this(order, segments.Count > 0 ? segments[^1] : string.Empty, segments, parent, false)
        {
        }

        private CollectionFolderGroupDefinition(int order, LocalisableString title, IReadOnlyList<string> segments, CollectionFolderGroupDefinition? parent, bool notInCollection)
            : base(order, title)
        {
            Segments = segments;
            Path = CollectionFolders.Join(segments);
            Parent = parent;
            Depth = parent == null ? 0 : parent.Depth + 1;
            IsNotInCollection = notInCollection;
        }

        public static CollectionFolderGroupDefinition CreateNotInCollection()
            => new CollectionFolderGroupDefinition(int.MaxValue, BeatmapCarouselFilterGroupingStrings.NotInCollection, Array.Empty<string>(), null, true);

        /// <summary>
        /// Whether this folder is <paramref name="other"/> or one of its parents.
        /// </summary>
        public bool IsSelfOrAncestorOf(CollectionFolderGroupDefinition? other)
        {
            for (var f = other; f != null; f = f.Parent)
            {
                if (Equals(f))
                    return true;
            }

            return false;
        }

        public bool Equals(CollectionFolderGroupDefinition? other)
        {
            if (ReferenceEquals(this, other))
                return true;

            return other != null && IsNotInCollection == other.IsNotInCollection && string.Equals(Path, other.Path, StringComparison.Ordinal);
        }

        public override int GetHashCode() => HashCode.Combine(Path, IsNotInCollection);
    }
}
