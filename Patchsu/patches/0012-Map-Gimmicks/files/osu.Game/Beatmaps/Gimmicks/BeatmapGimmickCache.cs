//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Platform;
using osu.Framework.Threading;

namespace osu.Game.Beatmaps.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): caches whether a beatmap's .osu file contains any map gimmicks, keyed by content hash per <see cref="Storage"/>.
    /// </summary>
    public static class BeatmapGimmickCache
    {
        private static readonly ConditionalWeakTable<Storage, StorageCache> caches = new ConditionalWeakTable<Storage, StorageCache>();
        private static readonly ThreadedTaskScheduler scan_scheduler = new ThreadedTaskScheduler(1, nameof(BeatmapGimmickCache));

        public static bool CanHaveGimmicks(BeatmapInfo? beatmap)
            => beatmap != null
               && !string.IsNullOrEmpty(beatmap.Hash)
               && beatmap.Hash.Length >= 2
               && string.Equals(beatmap.Ruleset?.ShortName, @"osu", StringComparison.Ordinal);

        public static bool TryGetCached(Storage? storage, BeatmapInfo? beatmap, out bool hasGimmicks)
        {
            if (storage == null || !CanHaveGimmicks(beatmap))
            {
                hasGimmicks = false;
                return true;
            }

            return getCache(storage).Entries.TryGetValue(beatmap!.Hash, out hasGimmicks);
        }

        public static Task<bool> HasGimmicksAsync(Storage? storage, BeatmapInfo? beatmap, CancellationToken cancellationToken = default)
        {
            if (TryGetCached(storage, beatmap, out bool cached))
                return Task.FromResult(cached);

            string hash = beatmap!.Hash;
            var cache = getCache(storage!);

            return Task.Factory.StartNew(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (cache.Entries.TryGetValue(hash, out bool existing))
                    return existing;

                string path = Path.Combine(hash.Remove(1), hash.Remove(2), hash);

                try
                {
                    if (!cache.FilesStorage.Exists(path))
                    {
                        cache.Entries[hash] = false;
                        return false;
                    }

                    using var stream = cache.FilesStorage.GetStream(path);

                    if (stream == null)
                    {
                        cache.Entries[hash] = false;
                        return false;
                    }

                    bool result = HasGimmicksInStream(stream);
                    cache.Entries[hash] = result;
                    return result;
                }
                catch (IOException)
                {
                    return false;
                }
                catch (UnauthorizedAccessException)
                {
                    return false;
                }
            }, cancellationToken, TaskCreationOptions.DenyChildAttach, scan_scheduler);
        }

        /// <summary>
        /// Scans a .osu stream for any valid Patchsu <c>[Gimmicks]</c> or DeltaLazer gimmick entry without decoding the beatmap.
        /// </summary>
        public static bool HasGimmicksInStream(Stream stream)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true);

            int section = 0;
            Beatmap? deltaProbe = null;

            while (reader.ReadLine() is string rawLine)
            {
                ReadOnlySpan<char> span = rawLine.AsSpan().Trim();
                if (span.IsEmpty || span.StartsWith("//"))
                    continue;

                if (span[0] == '[' && span[^1] == ']')
                {
                    if (span.SequenceEqual("[Gimmicks]"))
                        section = 1;
                    else if (span.SequenceEqual("[BeatmapSectionGimmicks]"))
                        section = 2;
                    else if (span.SequenceEqual("[BeatmapHitObjectGimmicks]"))
                        section = 3;
                    else
                        section = 0;

                    continue;
                }

                if (section == 0)
                    continue;

                string line = span.Length == rawLine.Length ? rawLine : span.ToString();

                switch (section)
                {
                    case 1:
                        if (HitObjectGimmick.TryParse(line, out _, out var objGimmick) && objGimmick != null)
                            return true;

                        if (GimmickSection.Parse(line) != null)
                            return true;

                        break;

                    case 2:
                        deltaProbe ??= new Beatmap();
                        DeltaLazerGimmicks.ParseSectionLine(deltaProbe, line);
                        if (deltaProbe.Gimmicks is { Sections.Count: > 0 })
                            return true;

                        break;

                    case 3:
                        if (DeltaLazerGimmicks.HasHitObjectGimmick(line))
                            return true;

                        break;
                }
            }

            return false;
        }

        private static StorageCache getCache(Storage storage)
            => caches.GetValue(storage, static s => new StorageCache(s.GetStorageForDirectory(@"files")));

        private sealed class StorageCache
        {
            public readonly Storage FilesStorage;
            public readonly ConcurrentDictionary<string, bool> Entries = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);

            public StorageCache(Storage filesStorage)
            {
                FilesStorage = filesStorage;
            }
        }
    }
}
