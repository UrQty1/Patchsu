// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;

namespace osu.Game.Practice
{
    /// <summary>
    /// Patchsu: small thread-safe bounded LRU cache used for transient <see cref="Rulesets.Mods.INoPerformanceMod"/>
    /// difficulty lookups so scrubbing Practice sections never grows the main unbounded difficulty cache.
    /// </summary>
    internal sealed class BoundedLruCache<TKey, TValue>
        where TKey : IEquatable<TKey>
    {
        private readonly int capacity;
        private readonly Lock syncLock = new Lock();
        private readonly LinkedList<(TKey Key, TValue Value)> entries = new LinkedList<(TKey, TValue)>();

        public BoundedLruCache(int capacity)
        {
            this.capacity = capacity;
        }

        public bool TryGet(in TKey key, out TValue value)
        {
            lock (syncLock)
            {
                for (var node = entries.First; node != null; node = node.Next)
                {
                    if (node.Value.Key.Equals(key))
                    {
                        if (node != entries.First)
                        {
                            entries.Remove(node);
                            entries.AddFirst(node);
                        }

                        value = node.Value.Value;
                        return true;
                    }
                }
            }

            value = default!;
            return false;
        }

        public void Set(in TKey key, TValue value)
        {
            lock (syncLock)
            {
                for (var node = entries.First; node != null; node = node.Next)
                {
                    if (node.Value.Key.Equals(key))
                    {
                        entries.Remove(node);
                        break;
                    }
                }

                entries.AddFirst((key, value));

                while (entries.Count > capacity)
                    entries.RemoveLast();
            }
        }

        public void RemoveWhere(Predicate<TKey> match)
        {
            lock (syncLock)
            {
                var node = entries.First;

                while (node != null)
                {
                    var next = node.Next;
                    if (match(node.Value.Key))
                        entries.Remove(node);
                    node = next;
                }
            }
        }

        public void Clear()
        {
            lock (syncLock)
                entries.Clear();
        }
    }
}
