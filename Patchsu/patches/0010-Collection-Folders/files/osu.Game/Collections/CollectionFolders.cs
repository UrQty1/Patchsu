//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Graphics.UserInterface;
using osu.Game.Database;
using osu.Game.Graphics.UserInterface;

namespace osu.Game.Collections
{
    /// <summary>
    /// Patchsu patch 10: collection folders.
    /// A collection named <c>"Parent/Child"</c> is a sub-collection of <c>"Parent"</c>. Nothing else is stored,
    /// so vanilla osu! (and collection exports) keep seeing ordinary collections with long names.
    /// </summary>
    public static class CollectionFolders
    {
        public const char SEPARATOR = '/';

        /// <summary>
        /// Splits a collection name into folder segments. Empty segments and spaces around separators are ignored,
        /// so <c>"A / B"</c>, <c>"A//B"</c> and <c>"A/B"</c> are the same folder.
        /// </summary>
        public static string[] Split(string? name)
        {
            name ??= string.Empty;

            string[] segments = SplitNonEmpty(name);

            // A name that is only separators / spaces stays a single top level folder.
            return segments.Length > 0 ? segments : new[] { name.Trim() };
        }

        internal static string[] SplitNonEmpty(string text)
            => text.Split(SEPARATOR, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        public static string Join(IEnumerable<string> segments) => string.Join(SEPARATOR, segments);

        public static string GetPath(string? name) => Join(Split(name));

        /// <summary>
        /// Whether <paramref name="segments"/> is <paramref name="folder"/> itself or anything inside it.
        /// </summary>
        public static bool IsSameOrInside(IReadOnlyList<string> segments, IReadOnlyList<string> folder)
        {
            if (segments.Count < folder.Count)
                return false;

            for (int i = 0; i < folder.Count; i++)
            {
                if (!string.Equals(segments[i], folder[i], StringComparison.Ordinal))
                    return false;
            }

            return true;
        }

        #region Tree

        public class Node
        {
            public required string[] Segments { get; init; }

            public required string Path { get; init; }

            public string Name => Segments[^1];

            public int Depth => Segments.Length - 1;

            public Node? Parent { get; init; }

            public List<Node> Children { get; } = new List<Node>();

            /// <summary>
            /// Collections whose name is exactly this folder (usually zero or one).
            /// Zero means the folder only exists because of its sub-collections.
            /// </summary>
            public List<BeatmapCollection> Collections { get; } = new List<BeatmapCollection>();

            public IEnumerable<Node> SelfAndDescendants() => Children.SelectMany(c => c.SelfAndDescendants()).Prepend(this);
        }

        /// <summary>
        /// Builds the folder tree. Order follows the incoming collection order (osu! sorts collections by name realm side).
        /// </summary>
        public static List<Node> BuildTree(IEnumerable<BeatmapCollection> collections)
        {
            var roots = new List<Node>();
            var byPath = new Dictionary<string, Node>(StringComparer.Ordinal);

            foreach (var collection in collections)
            {
                string[] segments = Split(collection.Name);
                Node? parent = null;

                for (int depth = 0; depth < segments.Length; depth++)
                {
                    string path = depth == 0 ? segments[0] : $"{parent!.Path}{SEPARATOR}{segments[depth]}";

                    if (!byPath.TryGetValue(path, out var node))
                    {
                        string[] nodeSegments = depth == segments.Length - 1 ? segments : segments[..(depth + 1)];
                        byPath[path] = node = new Node { Segments = nodeSegments, Path = path, Parent = parent };
                        (parent?.Children ?? roots).Add(node);
                    }

                    parent = node;
                }

                parent!.Collections.Add(collection);
            }

            return roots;
        }

        public static IEnumerable<Node> Flatten(IEnumerable<Node> roots) => roots.SelectMany(r => r.SelfAndDescendants());

        #endregion

        #region Menus

        /// <summary>
        /// Nests collection menu items by folder. A folder with sub-collections is its own collection's toggle (click
        /// toggles it) with a submenu holding its sub-collections.
        /// </summary>
        /// <param name="collections">All collections, in display order.</param>
        /// <param name="createItem">Creates the toggle for one collection. Its text is replaced by the folder name.</param>
        public static List<OsuMenuItem> CreateMenuItems(IEnumerable<BeatmapCollection> collections, Func<BeatmapCollection, OsuMenuItem> createItem)
            => BuildTree(collections).SelectMany(n => createMenuItems(n, createItem)).ToList();

        private static IEnumerable<OsuMenuItem> createMenuItems(Node node, Func<BeatmapCollection, OsuMenuItem> createItem)
        {
            var own = node.Collections.Select(c =>
            {
                var item = createItem(c);
                item.Text.Value = node.Name;
                return item;
            }).ToList();

            if (node.Children.Count == 0)
                return own;

            var children = node.Children.SelectMany(c => createMenuItems(c, createItem)).Cast<MenuItem>().ToArray();

            // A folder without a collection of its own ("A/B" exists, "A" doesn't) only opens the submenu.
            if (own.Count == 0)
                return new[] { new OsuMenuItem(node.Name, MenuItemType.Standard) { Items = children } };

            own[0].Items = children;
            return own;
        }

        #endregion

        #region Editing

        /// <summary>
        /// Creates an empty collection inside <paramref name="parent"/> (or at the top level).
        /// </summary>
        /// <returns>The new collection's name.</returns>
        public static string CreateCollection(RealmAccess realm, IReadOnlyList<string>? parent, string name)
        {
            // separators in the name nest it deeper.
            string[] relative = SplitNonEmpty(name);

            if (relative.Length == 0)
                relative = new[] { "New collection" };

            string fullName = Join((parent ?? Array.Empty<string>()).Concat(relative));

            realm.Write(r =>
            {
                var existing = r.All<BeatmapCollection>().AsEnumerable().Select(c => GetPath(c.Name)).ToHashSet(StringComparer.Ordinal);

                string candidate = fullName;

                for (int i = 2; existing.Contains(candidate); i++)
                    candidate = $"{fullName} ({i})";

                fullName = candidate;
                r.Add(new BeatmapCollection(fullName));
            });

            return fullName;
        }

        /// <summary>
        /// Moves a folder, with everything inside it, to a new path.
        /// </summary>
        /// <returns>The number of collections renamed.</returns>
        public static int MoveFolder(RealmAccess realm, IReadOnlyList<string> folder, IReadOnlyList<string> newPath)
        {
            if (newPath.Count == 0 || IsSameOrInside(newPath, folder))
                return 0;

            return realm.Write(r =>
            {
                var inside = collectionsIn(r, folder);

                foreach (var collection in inside)
                {
                    string[] segments = Split(collection.Name);
                    collection.Name = Join(newPath.Concat(segments.Skip(folder.Count)));
                    collection.LastModified = DateTimeOffset.UtcNow;
                }

                return inside.Count;
            });
        }

        /// <summary>
        /// Renames a folder in place. <paramref name="newName"/> may contain separators to nest it deeper.
        /// </summary>
        public static int RenameFolder(RealmAccess realm, IReadOnlyList<string> folder, string newName)
        {
            string[] relative = SplitNonEmpty(newName);

            if (relative.Length == 0)
                return 0;

            return MoveFolder(realm, folder, folder.Take(folder.Count - 1).Concat(relative).ToArray());
        }

        /// <summary>
        /// Moves a folder into <paramref name="newParent"/>, or to the top level when it is empty.
        /// </summary>
        public static int MoveFolderInto(RealmAccess realm, IReadOnlyList<string> folder, IReadOnlyList<string> newParent)
            => MoveFolder(realm, folder, newParent.Append(folder[^1]).ToArray());

        /// <summary>
        /// Moves the beatmaps of a folder and all its sub-collections into the parent collection (created if the parent
        /// folder only exists through its sub-collections), then removes the folder's collections.
        /// </summary>
        /// <returns>The number of collections merged.</returns>
        public static int MergeIntoParent(RealmAccess realm, IReadOnlyList<string> folder)
        {
            if (folder.Count < 2)
                return 0;

            string parentPath = Join(folder.Take(folder.Count - 1));

            return realm.Write(r =>
            {
                var inside = collectionsIn(r, folder);

                if (inside.Count == 0)
                    return 0;

                var parent = r.All<BeatmapCollection>().AsEnumerable().FirstOrDefault(c => GetPath(c.Name) == parentPath);

                if (parent == null)
                    r.Add(parent = new BeatmapCollection(parentPath));

                merge(r, inside, parent);
                return inside.Count;
            });
        }

        /// <summary>
        /// Moves the beatmaps of a folder and all its sub-collections into another collection (flattened), then removes
        /// the folder's collections. Does nothing if the target is inside the folder.
        /// </summary>
        /// <returns>The number of collections merged.</returns>
        public static int MergeInto(RealmAccess realm, IReadOnlyList<string> folder, Guid targetId) => realm.Write(r =>
        {
            var target = r.Find<BeatmapCollection>(targetId);

            if (target == null || IsSameOrInside(Split(target.Name), folder))
                return 0;

            var inside = collectionsIn(r, folder);

            if (inside.Count == 0)
                return 0;

            merge(r, inside, target);
            return inside.Count;
        });

        private static List<BeatmapCollection> collectionsIn(Realms.Realm r, IReadOnlyList<string> folder)
        {
            var result = new List<BeatmapCollection>();

            foreach (var c in r.All<BeatmapCollection>())
            {
                if (IsSameOrInside(Split(c.Name), folder))
                    result.Add(c);
            }

            return result;
        }

        private static void merge(Realms.Realm r, List<BeatmapCollection> sources, BeatmapCollection target)
        {
            var known = target.BeatmapMD5Hashes.ToHashSet();

            foreach (string hash in sources.SelectMany(c => c.BeatmapMD5Hashes))
            {
                if (known.Add(hash))
                    target.BeatmapMD5Hashes.Add(hash);
            }

            target.LastModified = DateTimeOffset.UtcNow;

            foreach (var c in sources)
                r.Remove(c);
        }

        /// <summary>
        /// Deletes a folder and everything inside it.
        /// </summary>
        public static int DeleteFolder(RealmAccess realm, IReadOnlyList<string> folder) => realm.Write(r =>
        {
            var toDelete = collectionsIn(r, folder);

            foreach (var c in toDelete)
                r.Remove(c);

            return toDelete.Count;
        });

        /// <summary>
        /// Counts the collections in a folder (including the folder's own) and the beatmaps they hold.
        /// </summary>
        public static (int collections, int beatmaps) CountFolder(RealmAccess realm, IReadOnlyList<string> folder) => realm.Run(r =>
        {
            int collections = 0;
            var hashes = new HashSet<string>();

            foreach (var c in r.All<BeatmapCollection>())
            {
                if (!IsSameOrInside(Split(c.Name), folder))
                    continue;

                collections++;
                hashes.UnionWith(c.BeatmapMD5Hashes);
            }

            return (collections, hashes.Count);
        });

        #endregion
    }
}
