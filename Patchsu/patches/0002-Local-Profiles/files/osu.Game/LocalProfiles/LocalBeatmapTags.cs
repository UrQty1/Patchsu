//Created for Patchsu. Not affiliated with ppy Pty Ltd
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;

namespace osu.Game.LocalProfiles
{
    /// <summary>
    /// Tags you give beatmaps yourself (instead of the stripped online tag voting), per difficulty.
    /// Kept in "patchsu-osu/beatmap-tags.json", so the shared database is never changed.
    /// They show in song select's beatmap details, can be searched like voted tags (tag="jumps/cross-screen"! or plain text),
    /// and profiles can switch automatically on them.
    /// </summary>
    public class LocalBeatmapTags
    {
        private const string file = LocalProfileStore.DIRECTORY + @"/beatmap-tags.json";

        private static readonly JsonSerializer serializer = JsonSerializer.CreateDefault(new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            CheckAdditionalContent = true,
        });

        /// <summary>
        /// The tags of the running game (song select's filtering runs on background threads and reads them from here).
        /// </summary>
        public static LocalBeatmapTags? Current { get; internal set; }

        /// <summary>
        /// Invoked (on any thread) when tags change.
        /// </summary>
        public event Action? Changed;

        private readonly Storage storage;
        private readonly object sync = new object();

        /// <summary>
        /// Replaced (never changed in place) on every change, so song select's filtering reads it without locking.
        /// </summary>
        private volatile Dictionary<string, string[]> tags;

        public LocalBeatmapTags(Storage storage)
        {
            this.storage = storage;
            tags = read() ?? new Dictionary<string, string[]>();
        }

        /// <summary>
        /// The local tags of a beatmap difficulty (keyed by its MD5 hash).
        /// </summary>
        public IReadOnlyList<string> Get(IBeatmapInfo? beatmap)
        {
            string? key = beatmap?.MD5Hash;

            if (string.IsNullOrEmpty(key))
                return Array.Empty<string>();

            // Called for every beatmap while song select filters: no copying and no lock (the dictionary and its arrays are never changed, only replaced).
            var current = tags;
            return current.Count > 0 && current.TryGetValue(key, out string[]? list) ? list : Array.Empty<string>();
        }

        public static string Normalise(string tag) => string.Join(' ', (tag ?? string.Empty).Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

        public void Add(IBeatmapInfo beatmap, string tag)
        {
            tag = Normalise(tag);

            if (string.IsNullOrEmpty(tag) || string.IsNullOrEmpty(beatmap.MD5Hash))
                return;

            lock (sync)
            {
                string[] list = tags.GetValueOrDefault(beatmap.MD5Hash) ?? Array.Empty<string>();

                if (list.Contains(tag))
                    return;

                tags = new Dictionary<string, string[]>(tags) { [beatmap.MD5Hash] = list.Append(tag).ToArray() };
                save();
            }

            Changed?.Invoke();
        }

        public void Remove(IBeatmapInfo beatmap, string tag)
        {
            lock (sync)
            {
                if (string.IsNullOrEmpty(beatmap.MD5Hash) || !tags.TryGetValue(beatmap.MD5Hash, out string[]? list) || !list.Contains(tag))
                    return;

                string[] remaining = list.Where(t => t != tag).ToArray();
                var changed = new Dictionary<string, string[]>(tags);

                if (remaining.Length == 0)
                    changed.Remove(beatmap.MD5Hash);
                else
                    changed[beatmap.MD5Hash] = remaining;

                tags = changed;
                save();
            }

            Changed?.Invoke();
        }

        /// <summary>
        /// Every local tag used so far (for suggestions).
        /// </summary>
        public IReadOnlyList<string> AllTags()
        {
            return tags.Values.SelectMany(t => t).Distinct().OrderBy(t => t).ToArray();
        }

        private Dictionary<string, string[]>? read()
        {
            try
            {
                if (!storage.Exists(file))
                    return null;

                using (var stream = storage.GetStream(file, FileAccess.Read, FileMode.Open))
                using (var reader = new StreamReader(stream))
                using (var json = new JsonTextReader(reader))
                    return serializer.Deserialize<Dictionary<string, string[]>>(json);
            }
            catch (Exception e)
            {
                Logger.Error(e, $@"Patchsu: could not read {file}; starting without local beatmap tags.");
                return null;
            }
        }

        private void save()
        {
            try
            {
                using (var stream = storage.CreateFileSafely(file))
                using (var writer = new StreamWriter(stream))
                using (var json = new JsonTextWriter(writer))
                    serializer.Serialize(json, tags);
            }
            catch (Exception e)
            {
                Logger.Error(e, $@"Patchsu: could not save {file}.");
            }
        }
    }
}
