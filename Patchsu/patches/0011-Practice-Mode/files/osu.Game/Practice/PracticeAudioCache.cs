//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using ManagedBass;
using osu.Framework.Audio;
using osu.Framework.Audio.Callbacks;
using osu.Framework.Audio.Track;
using osu.Framework.IO.Stores;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Practice
{
    /// <summary>
    /// Decoded 16-bit interleaved PCM representation of a beatmap's audio track.
    /// </summary>
    public sealed class DecodedPcmAudio
    {
        public short[] Samples { get; }
        public int SampleRate { get; }
        public int Channels { get; }
        public long FrameCount => Samples.LongLength / Channels;
        public int ByteRate => SampleRate * Channels * sizeof(short);
        public double DurationMs => SampleRate > 0 ? (double)FrameCount / SampleRate * 1000.0 : 0;

        public DecodedPcmAudio(short[] samples, int sampleRate, int channels)
        {
            Samples = samples;
            SampleRate = sampleRate;
            Channels = channels;
        }
    }

    /// <summary>
    /// Patchsu: thread-safe 1-slot cache of decoded 16-bit PCM audio so Practice retries do zero re-decoding and zero LOH churn.
    /// </summary>
    public static class PracticeAudioCache
    {
        private static readonly Lock cache_lock = new Lock();
        private static string? cachedKey;
        private static DecodedPcmAudio? cachedAudio;
        private static string? inFlightKey;
        private static Task<DecodedPcmAudio?>? inFlightTask;

        public static DecodedPcmAudio? TryGetCached(WorkingBeatmap? working)
        {
            string? storagePath = getStoragePath(working);
            if (string.IsNullOrEmpty(storagePath))
                return null;

            lock (cache_lock)
            {
                if (cachedAudio != null && string.Equals(cachedKey, storagePath, StringComparison.Ordinal))
                    return cachedAudio;
            }

            return null;
        }

        public static DecodedPcmAudio? GetOrDecode(WorkingBeatmap working)
        {
            string? storagePath = getStoragePath(working);
            if (string.IsNullOrEmpty(storagePath))
                return null;

            string key = storagePath;
            Task<DecodedPcmAudio?>? existingTask = null;
            TaskCompletionSource<DecodedPcmAudio?>? ownTcs = null;

            lock (cache_lock)
            {
                if (cachedAudio != null && string.Equals(cachedKey, key, StringComparison.Ordinal))
                    return cachedAudio;

                if (inFlightTask != null && string.Equals(inFlightKey, key, StringComparison.Ordinal))
                {
                    existingTask = inFlightTask;
                }
                else
                {
                    ownTcs = new TaskCompletionSource<DecodedPcmAudio?>(TaskCreationOptions.RunContinuationsAsynchronously);
                    inFlightKey = key;
                    inFlightTask = ownTcs.Task;
                }
            }

            if (existingTask != null)
                return existingTask.GetAwaiter().GetResult();

            DecodedPcmAudio? decoded = null;

            try
            {
                decoded = DecodeFromWorkingBeatmap(working, storagePath);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, @"Patchsu Practice: failed to decode beatmap audio.");
            }
            finally
            {
                lock (cache_lock)
                {
                    if (ReferenceEquals(inFlightTask, ownTcs!.Task))
                    {
                        if (decoded != null)
                        {
                            cachedKey = key;
                            cachedAudio = decoded;
                        }

                        inFlightKey = null;
                        inFlightTask = null;
                    }
                }

                ownTcs!.TrySetResult(decoded);
            }

            return decoded;
        }

        public static void Clear()
        {
            lock (cache_lock)
            {
                cachedKey = null;
                cachedAudio = null;
                inFlightKey = null;
                inFlightTask = null;
            }
        }

        private static string? getStoragePath(WorkingBeatmap? working)
        {
            string? audioFile = working?.Metadata?.AudioFile;
            if (string.IsNullOrEmpty(audioFile))
                return null;

            return working?.BeatmapSetInfo?.GetPathForFile(audioFile);
        }

        public static DecodedPcmAudio? DecodeFromWorkingBeatmap(WorkingBeatmap working, string storagePath)
        {
            using Stream? stream = working.GetStream(storagePath);
            return stream == null ? null : DecodeStream(stream);
        }

        public static DecodedPcmAudio? DecodeStream(Stream stream)
        {
            if (Bass.CurrentDevice < 0)
                return null;

            if (!stream.CanSeek)
            {
                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                ms.Position = 0;
                return decodeSeekableStream(ms);
            }

            return decodeSeekableStream(stream);
        }

        private static DecodedPcmAudio? decodeSeekableStream(Stream stream)
        {
            stream.Position = 0;

            using var callbacks = new FileCallbacks(new DataStreamFileProcedures(stream));
            // Decode 16-bit PCM directly (no BassFlags.Float) into a pre-sized short[] to avoid 2-3x peak LOH memory.
            int handle = Bass.CreateStream(StreamSystem.NoBuffer, BassFlags.Decode | BassFlags.Prescan, callbacks.Callbacks, callbacks.Handle);

            if (handle == 0)
            {
                Logger.Log($@"Patchsu Practice: BASS decode failed ({Bass.LastError}).");
                return null;
            }

            try
            {
                if (!Bass.ChannelGetInfo(handle, out ChannelInfo info))
                    return null;

                int sampleRate = info.Frequency;
                int channels = info.Channels;

                if (sampleRate <= 0 || channels <= 0 || channels > 8)
                    return null;

                long estimatedBytes = Bass.ChannelGetLength(handle);
                int estimatedSamples = estimatedBytes > 0 && estimatedBytes / sizeof(short) < int.MaxValue / 2
                    ? (int)(estimatedBytes / sizeof(short))
                    : sampleRate * channels * 60;

                int capacity = Math.Max(channels * 1024, estimatedSamples);
                short[] buffer = new short[capacity];
                int totalSamples = 0;
                short[]? probeBuffer = null;

                while (true)
                {
                    if (totalSamples < buffer.Length)
                    {
                        var pinned = GCHandle.Alloc(buffer, GCHandleType.Pinned);

                        try
                        {
                            IntPtr basePtr = pinned.AddrOfPinnedObject();

                            while (totalSamples < buffer.Length)
                            {
                                int maxReadSamples = Math.Min(buffer.Length - totalSamples, 65536);
                                int readBytes = Bass.ChannelGetData(handle, IntPtr.Add(basePtr, totalSamples * sizeof(short)), maxReadSamples * sizeof(short));

                                if (readBytes <= 0)
                                {
                                    totalSamples -= totalSamples % channels;
                                    if (totalSamples < channels)
                                        return null;

                                    if (totalSamples != buffer.Length)
                                        Array.Resize(ref buffer, totalSamples);

                                    return new DecodedPcmAudio(buffer, sampleRate, channels);
                                }

                                totalSamples += readBytes / sizeof(short);
                            }
                        }
                        finally
                        {
                            pinned.Free();
                        }
                    }

                    // Buffer is full: probe with a small scratch buffer before resizing so exact Prescan lengths never reallocate.
                    probeBuffer ??= new short[4096];
                    int probeBytes = Bass.ChannelGetData(handle, probeBuffer, probeBuffer.Length * sizeof(short));

                    if (probeBytes <= 0)
                        break;

                    int probeSamples = probeBytes / sizeof(short);
                    long growBy = Math.Max(buffer.Length / 4, Math.Max(sampleRate * channels * 10, probeSamples));
                    long targetLen = Math.Min(int.MaxValue / 2, (long)buffer.Length + growBy);

                    if (targetLen <= totalSamples + probeSamples)
                        break;

                    Array.Resize(ref buffer, (int)targetLen);
                    Array.Copy(probeBuffer, 0, buffer, totalSamples, probeSamples);
                    totalSamples += probeSamples;
                }

                totalSamples -= totalSamples % channels;
                if (totalSamples < channels)
                    return null;

                if (totalSamples != buffer.Length)
                    Array.Resize(ref buffer, totalSamples);

                return new DecodedPcmAudio(buffer, sampleRate, channels);
            }
            finally
            {
                Bass.StreamFree(handle);
            }
        }

        /// <summary>
        /// Creates a seekable zero-copy looped <see cref="Track"/> and its backing <see cref="ITrackStore"/> (both must be disposed).
        /// Falls back cleanly to <see cref="ITrackStore.GetVirtual"/> on headless/dummy devices or missing audio.
        /// </summary>
        public static (Track Track, ITrackStore? OwnedStore) CreatePracticeTrack(
            WorkingBeatmap working,
            ModPractice.PracticeSection section,
            AudioManager? audio,
            double fallbackLengthMs)
        {
            if (audio == null)
                return (new TrackVirtual(fallbackLengthMs), null);

            var pcm = GetOrDecode(working);
            return CreatePracticeTrack(pcm, section, audio, fallbackLengthMs, working.Beatmap.ControlPointInfo);
        }

        /// <summary>
        /// Creates a seekable zero-copy looped <see cref="Track"/> from an already-decoded <see cref="DecodedPcmAudio"/>.
        /// Used by both gameplay and the Practice setup preview so section changes reuse cached PCM without re-decoding.
        /// </summary>
        public static (Track Track, ITrackStore? OwnedStore) CreatePracticeTrack(
            DecodedPcmAudio? pcm,
            ModPractice.PracticeSection section,
            AudioManager? audio,
            double fallbackLengthMs,
            ControlPointInfo? controlPoints = null)
        {
            if (audio == null)
                return (new TrackVirtual(fallbackLengthMs), null);

            if (pcm == null || pcm.FrameCount <= 0)
                return (audio.Tracks.GetVirtual(fallbackLengthMs), null);

            var wavStream = new VirtualLoopedWavStream(pcm, section, controlPoints: controlPoints);
            var resourceStore = new PracticeTrackResourceStore(wavStream);
            var trackStore = audio.GetTrackStore(resourceStore);
            var track = trackStore.Get(PracticeTrackResourceStore.TRACK_NAME);

            if (track == null || track.IsDummyDevice)
            {
                track?.Dispose();
                trackStore.Dispose();
                return (audio.Tracks.GetVirtual(fallbackLengthMs), null);
            }

            return (track, trackStore);
        }

        private sealed class PracticeTrackResourceStore : IResourceStore<byte[]>
        {
            public const string TRACK_NAME = @"practice-loop.wav";

            private VirtualLoopedWavStream? stream;

            public PracticeTrackResourceStore(VirtualLoopedWavStream stream)
            {
                this.stream = stream;
            }

            public byte[] Get(string name) => throw new NotSupportedException();

            public Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();

            public Stream? GetStream(string name)
            {
                if (!string.Equals(name, TRACK_NAME, StringComparison.Ordinal))
                    return null;

                // Hand ownership to TrackBass (which disposes dataStream on disposal).
                var handed = stream;
                stream = null;
                return handed;
            }

            public IEnumerable<string> GetAvailableResources() => new[] { TRACK_NAME };

            public void Dispose()
            {
                stream?.Dispose();
                stream = null;
            }
        }
    }

    /// <summary>
    /// Patchsu: zero-copy virtual RIFF/WAV <see cref="MemoryStream"/> subclass that follows the ordered Practice segment list
    /// with absolute-time frame boundaries and complementary InCubic / adaptive raised-cosine seam crossfades.
    /// Subclassing <see cref="MemoryStream"/> bypasses osu.Framework's <c>AsyncBufferStream</c> whole-file LOH copy.
    /// </summary>
    public sealed class VirtualLoopedWavStream : MemoryStream
    {
        public const int WAV_HEADER_SIZE = 44;

        private const double max_adaptive_overlap_ms = 1000.0;
        private const double quiet_scan_step_ms = 50.0;
        private const float near_silent_rms = 0.015f;
        private const float quiet_relative_ratio = 0.08f;

        // Beat lengths are folded into this range, so very fast or very slow maps still get usable fades.
        private const double min_fade_beat_ms = 250.0;
        private const double max_fade_beat_ms = 1000.0;
        private const double fallback_beat_ms = 500.0;

        // Smart seam: how far the crossfade may move away from the jump, in beats.
        private const double smart_seam_max_shift_before_beats = 1.0;
        private const double smart_seam_max_shift_after_beats = 0.5;
        private const int smart_seam_cost_samples = 1024;

        // Band fades: crossover frequencies and the extra audio filtered on each side so the filters settle.
        private const double band_low_hz = 200.0;
        private const double band_high_hz = 4000.0;
        private const double band_pad_ms = 50.0;
        private const double band_bass_swap_ms = 20.0;
        private const double stagger_mids_beats = 1.35;
        private const double stagger_rhythm_beats = 0.5;

        private readonly struct AudioChunk
        {
            public readonly long VirtualStartFrame;
            public readonly long VirtualEndFrame;
            public readonly long SourceStartFrame;
            public readonly long SourceEndFrame;
            public readonly double DurationMs;
            public readonly ModPractice.PracticeFadeStyle FadeIn;
            public readonly int LeadingSeamIndex;
            public readonly int TrailingSeamIndex;

            public AudioChunk(
                long virtualStartFrame,
                long virtualEndFrame,
                long sourceStartFrame,
                long sourceEndFrame,
                double durationMs,
                ModPractice.PracticeFadeStyle fadeIn = ModPractice.PracticeFadeStyle.Punchy,
                int leadingSeamIndex = -1,
                int trailingSeamIndex = -1)
            {
                VirtualStartFrame = virtualStartFrame;
                VirtualEndFrame = virtualEndFrame;
                SourceStartFrame = sourceStartFrame;
                SourceEndFrame = sourceEndFrame;
                DurationMs = durationMs;
                FadeIn = fadeIn;
                LeadingSeamIndex = leadingSeamIndex;
                TrailingSeamIndex = trailingSeamIndex;
            }

            public AudioChunk WithSeams(int leading, int trailing)
                => new AudioChunk(VirtualStartFrame, VirtualEndFrame, SourceStartFrame, SourceEndFrame, DurationMs, FadeIn, leading, trailing);

            public AudioChunk WithEndFrame(long newEndFrame)
                => new AudioChunk(VirtualStartFrame, newEndFrame, SourceStartFrame, SourceEndFrame, DurationMs, FadeIn, LeadingSeamIndex, TrailingSeamIndex);
        }

        private readonly struct SeamFadeSpec
        {
            public readonly long OutgoingEndFrame;
            public readonly long IncomingStartFrame;
            public readonly long PreFadeFrames;
            public readonly long PostFadeFrames;
            public readonly float[]? PreGainA;
            public readonly float[]? PreGainB;
            public readonly float[]? PostGainA;
            public readonly float[]? PostGainB;

            /// <summary>
            /// Band fades are mixed once into these (interleaved, <see cref="PreFadeFrames"/> / <see cref="PostFadeFrames"/> long) and only copied while reading.
            /// </summary>
            public readonly short[]? RenderedPre;

            public readonly short[]? RenderedPost;

            public SeamFadeSpec(
                long outgoingEndFrame,
                long incomingStartFrame,
                long preFadeFrames,
                long postFadeFrames,
                float[]? preGainA,
                float[]? preGainB,
                float[]? postGainA,
                float[]? postGainB,
                short[]? renderedPre = null,
                short[]? renderedPost = null)
            {
                RenderedPre = renderedPre;
                RenderedPost = renderedPost;
                OutgoingEndFrame = outgoingEndFrame;
                IncomingStartFrame = incomingStartFrame;
                PreFadeFrames = preFadeFrames;
                PostFadeFrames = postFadeFrames;
                PreGainA = preGainA;
                PreGainB = preGainB;
                PostGainA = postGainA;
                PostGainB = postGainB;
            }
        }

        private readonly DecodedPcmAudio pcm;
        private readonly byte[] header = new byte[WAV_HEADER_SIZE];
        private readonly AudioChunk[] chunks;
        private readonly SeamFadeSpec[] seamSpecs;
        private readonly long[] seamFrames;
        private readonly int[] partLoopCounts;
        private readonly long totalFrames;
        private readonly long totalByteLength;
        private readonly int blockAlign;
        private readonly long outroFadeStartFrame;
        private readonly long outroFadeLengthFrames;

        private long position;
        private bool disposed;

        public long TotalFrames => totalFrames;
        internal int LoopCount => partLoopCounts.Length > 0 ? partLoopCounts[0] : 1;
        internal IReadOnlyList<int> PartLoopCounts => partLoopCounts;
        internal IReadOnlyList<long> SeamFrames => seamFrames;
        internal long PreFadeFrames => seamSpecs.Length > 0 ? seamSpecs[0].PreFadeFrames : 0;
        internal long PostFadeFrames => seamSpecs.Length > 0 ? seamSpecs[0].PostFadeFrames : 0;
        internal long OutroFadeStartFrame => outroFadeStartFrame;
        internal long OutroFadeLengthFrames => outroFadeLengthFrames;

        public VirtualLoopedWavStream(DecodedPcmAudio pcm, ModPractice.PracticeSection section, double crossfadeMs = ModPractice.CROSSFADE_DURATION_MS,
                                      ControlPointInfo? controlPoints = null, bool smartSeam = true)
            : base(Array.Empty<byte>(), writable: false)
        {
            this.pcm = pcm;
            blockAlign = pcm.Channels * sizeof(short);

            int sampleRate = pcm.SampleRate;
            long maxAllowedFrames = (int.MaxValue - 1024 - WAV_HEADER_SIZE) / blockAlign;

            var clampedParts = ModPractice.ClampPartsToWavCap(
                pcm.DurationMs,
                section.Parts,
                section.PlayGaps,
                section.ContinueAfterLoop,
                pcm.ByteRate);

            if (clampedParts.Length == 0)
            {
                partLoopCounts = Array.Empty<int>();
                seamSpecs = Array.Empty<SeamFadeSpec>();
                seamFrames = Array.Empty<long>();
                totalFrames = Math.Min(pcm.FrameCount, maxAllowedFrames);
                outroFadeStartFrame = totalFrames;
                outroFadeLengthFrames = 0;
                chunks = totalFrames > 0
                    ? new[] { new AudioChunk(0, totalFrames, 0, totalFrames, pcm.DurationMs) }
                    : Array.Empty<AudioChunk>();
                long emptyDataBytes = totalFrames * blockAlign;
                totalByteLength = WAV_HEADER_SIZE + emptyDataBytes;
                writeWavHeader(header, (uint)emptyDataBytes, sampleRate, (short)pcm.Channels);
                return;
            }

            partLoopCounts = new int[clampedParts.Length];
            for (int i = 0; i < clampedParts.Length; i++)
                partLoopCounts[i] = clampedParts[i].LoopCount;

            var timeMap = ModPractice.BuildTimeMap(clampedParts, section.PlayGaps);
            var chunkList = new List<AudioChunk>(timeMap.Length + 8);
            long lastPartSrcStart = 0;
            long outroVirtualStart = 0;
            bool outroTruncated = false;

            for (int segIdx = 0; segIdx < timeMap.Length; segIdx++)
            {
                var seg = timeMap[segIdx];

                switch (seg.Kind)
                {
                    case ModPractice.PracticeSegmentKind.Intro:
                    {
                        long vEnd = Math.Max(0, (long)Math.Round(seg.PracticeEnd / 1000.0 * sampleRate));
                        if (vEnd > 0)
                            chunkList.Add(new AudioChunk(0, vEnd, 0, vEnd, seg.SourceLength));
                        break;
                    }

                    case ModPractice.PracticeSegmentKind.PartLoop:
                    {
                        long srcStart = Math.Max(0, (long)Math.Round(seg.SourceStart / 1000.0 * sampleRate));
                        long srcEnd = Math.Max(srcStart + 1, (long)Math.Round(seg.SourceEnd / 1000.0 * sampleRate));
                        lastPartSrcStart = srcStart;

                        double len = seg.SourceLength;
                        int loops = seg.LoopCount;
                        var fadeIn = seg.PartIndex >= 0 && seg.PartIndex < clampedParts.Length
                            ? ModPractice.NormalizeFadeStyle(clampedParts[seg.PartIndex].FadeIn)
                            : ModPractice.PracticeFadeStyle.Punchy;

                        for (int i = 0; i < loops; i++)
                        {
                            double pStartMs = seg.PracticeStart + i * len;
                            double pEndMs = i == loops - 1 ? seg.PracticeEnd : seg.PracticeStart + (i + 1) * len;
                            long vStart = Math.Max(0, (long)Math.Round(pStartMs / 1000.0 * sampleRate));
                            long vEnd = Math.Max(vStart, (long)Math.Round(pEndMs / 1000.0 * sampleRate));

                            if (vEnd > vStart)
                                chunkList.Add(new AudioChunk(vStart, vEnd, srcStart, srcEnd, len, fadeIn));
                        }

                        break;
                    }

                    case ModPractice.PracticeSegmentKind.Gap:
                    {
                        long vStart = Math.Max(0, (long)Math.Round(seg.PracticeStart / 1000.0 * sampleRate));
                        long vEnd = Math.Max(vStart, (long)Math.Round(seg.PracticeEnd / 1000.0 * sampleRate));
                        long srcStart = Math.Max(0, (long)Math.Round(seg.SourceStart / 1000.0 * sampleRate));
                        long srcEnd = Math.Max(srcStart, (long)Math.Round(seg.SourceEnd / 1000.0 * sampleRate));

                        if (vEnd > vStart)
                            chunkList.Add(new AudioChunk(vStart, vEnd, srcStart, srcEnd, seg.SourceLength));
                        break;
                    }

                    case ModPractice.PracticeSegmentKind.Outro:
                    {
                        long vStart = Math.Max(0, (long)Math.Round(seg.PracticeStart / 1000.0 * sampleRate));
                        long srcStart = Math.Max(lastPartSrcStart + 1, (long)Math.Round(seg.SourceStart / 1000.0 * sampleRate));
                        long remainingFrames = Math.Max(0, pcm.FrameCount - srcStart);
                        long maxTailFrames = (long)Math.Round(ModPractice.OUTRO_TAIL_MS / 1000.0 * sampleRate);
                        long outroFrames = section.ContinueAfterLoop
                            ? remainingFrames
                            : Math.Min(remainingFrames, maxTailFrames);

                        if (outroFrames > 0)
                        {
                            chunkList.Add(new AudioChunk(vStart, vStart + outroFrames, srcStart, srcStart + outroFrames, (double)outroFrames / sampleRate * 1000.0));
                            outroVirtualStart = vStart;
                            outroTruncated = !section.ContinueAfterLoop && outroFrames < remainingFrames;
                        }

                        break;
                    }
                }
            }

            // Build deduplicated seam fade specs wherever consecutive chunks jump to a different source frame.
            var specList = new List<SeamFadeSpec>();
            var specCache = new Dictionary<(long OutEnd, long InStart, long OutFrames, long InFrames, ModPractice.PracticeFadeStyle FadeIn), int>();
            var seamFrameList = new List<long>();

            for (int c = 0; c < chunkList.Count - 1; c++)
            {
                var prev = chunkList[c];
                var next = chunkList[c + 1];

                if (prev.SourceEndFrame == next.SourceStartFrame)
                    continue;

                long outFrames = Math.Max(1, prev.SourceEndFrame - prev.SourceStartFrame);
                long inFrames = Math.Max(1, next.SourceEndFrame - next.SourceStartFrame);
                var key = (prev.SourceEndFrame, next.SourceStartFrame, outFrames, inFrames, next.FadeIn);

                if (!specCache.TryGetValue(key, out int specIdx))
                {
                    specIdx = specList.Count;
                    double minDurationMs = Math.Min(prev.DurationMs, next.DurationMs);
                    double beatMs = Math.Min(
                        fadeBeatLengthAt(controlPoints, prev.SourceEndFrame * 1000.0 / sampleRate),
                        fadeBeatLengthAt(controlPoints, next.SourceStartFrame * 1000.0 / sampleRate));
                    specList.Add(computeSeamFadeSpec(pcm, prev.SourceEndFrame, next.SourceStartFrame, outFrames, inFrames, minDurationMs, crossfadeMs, next.FadeIn, beatMs, smartSeam));
                    specCache[key] = specIdx;
                }

                chunkList[c] = prev.WithSeams(prev.LeadingSeamIndex, specIdx);
                chunkList[c + 1] = next.WithSeams(specIdx, next.TrailingSeamIndex);
                seamFrameList.Add(next.VirtualStartFrame);
            }

            // Enforce the 2 GB WAV frame cap on the final chunk list.
            long rawTotalFrames = chunkList.Count > 0 ? chunkList[^1].VirtualEndFrame : 0;
            totalFrames = Math.Min(rawTotalFrames, maxAllowedFrames);

            while (chunkList.Count > 0 && chunkList[^1].VirtualStartFrame >= totalFrames)
                chunkList.RemoveAt(chunkList.Count - 1);

            if (chunkList.Count > 0 && chunkList[^1].VirtualEndFrame > totalFrames)
                chunkList[^1] = chunkList[^1].WithEndFrame(totalFrames);

            if (outroTruncated && totalFrames > outroVirtualStart)
            {
                long actualOutroFrames = totalFrames - outroVirtualStart;
                long fadeFrames = Math.Min(actualOutroFrames, (long)Math.Round(ModPractice.OUTRO_FADE_OUT_MS / 1000.0 * sampleRate));
                outroFadeStartFrame = totalFrames - fadeFrames;
                outroFadeLengthFrames = fadeFrames;
            }
            else
            {
                outroFadeStartFrame = totalFrames;
                outroFadeLengthFrames = 0;
            }

            chunks = chunkList.ToArray();
            seamSpecs = specList.ToArray();
            seamFrames = seamFrameList.ToArray();

            long dataBytes = totalFrames * blockAlign;
            totalByteLength = WAV_HEADER_SIZE + dataBytes;

            writeWavHeader(header, (uint)dataBytes, sampleRate, (short)pcm.Channels);
        }

        private static SeamFadeSpec computeSeamFadeSpec(
            DecodedPcmAudio pcm,
            long sourceEndFrame,
            long sourceStartFrame,
            long outgoingSectionFrames,
            long incomingSectionFrames,
            double minDurationMs,
            double crossfadeMs,
            ModPractice.PracticeFadeStyle fadeStyle,
            double beatMs,
            bool smartSeam)
        {
            if (fadeStyle == ModPractice.PracticeFadeStyle.Cut)
                return new SeamFadeSpec(sourceEndFrame, sourceStartFrame, 0, 0, null, null, null, null);

            if (fadeStyle == ModPractice.PracticeFadeStyle.OutIn)
                return computeOutInSeamFadeSpec(pcm, sourceEndFrame, sourceStartFrame, outgoingSectionFrames, incomingSectionFrames, minDurationMs, beatMs);

            if (fadeStyle is ModPractice.PracticeFadeStyle.Tail or ModPractice.PracticeFadeStyle.BassFirst or ModPractice.PracticeFadeStyle.PunchyTail
                or ModPractice.PracticeFadeStyle.HighTail or ModPractice.PracticeFadeStyle.VocalTail or ModPractice.PracticeFadeStyle.CrossfadeTail
                or ModPractice.PracticeFadeStyle.BeatTail or ModPractice.PracticeFadeStyle.TwoBeatTail or ModPractice.PracticeFadeStyle.ThreeBeatTail
                or ModPractice.PracticeFadeStyle.FourBeatTail)
            {
                var tail = computeTailSeamFadeSpec(pcm, sourceEndFrame, sourceStartFrame, incomingSectionFrames, minDurationMs, beatMs, crossfadeMs, fadeStyle);

                if (tail.HasValue)
                    return tail.Value;

                // N Beat tails fall back to the matching N Beat crossfade, the other tails to Punchy.
                fadeStyle = fadeStyle switch
                {
                    ModPractice.PracticeFadeStyle.BeatTail => ModPractice.PracticeFadeStyle.Beat,
                    ModPractice.PracticeFadeStyle.TwoBeatTail => ModPractice.PracticeFadeStyle.TwoBeat,
                    ModPractice.PracticeFadeStyle.ThreeBeatTail => ModPractice.PracticeFadeStyle.ThreeBeat,
                    ModPractice.PracticeFadeStyle.FourBeatTail => ModPractice.PracticeFadeStyle.FourBeat,
                    _ => ModPractice.PracticeFadeStyle.Punchy,
                };
            }

            double styleCrossfadeMs = fadeStyle switch
            {
                ModPractice.PracticeFadeStyle.Smooth => ModPractice.SMOOTH_CROSSFADE_DURATION_MS,
                ModPractice.PracticeFadeStyle.Beat or ModPractice.PracticeFadeStyle.Stagger or ModPractice.PracticeFadeStyle.Blend => beatMs,
                ModPractice.PracticeFadeStyle.TwoBeat => beatMs * 2,
                ModPractice.PracticeFadeStyle.ThreeBeat => beatMs * 3,
                ModPractice.PracticeFadeStyle.FourBeat => beatMs * 4,
                _ => crossfadeMs,
            };

            int sampleRate = pcm.SampleRate;
            double effectiveCrossfadeMs = Math.Clamp(styleCrossfadeMs, 0, minDurationMs * 0.5);
            long baseCrossfadeFrames = Math.Max(0, (long)Math.Round(effectiveCrossfadeMs / 1000.0 * sampleRate));

            long preFadeFrames = Math.Min(baseCrossfadeFrames, outgoingSectionFrames / 2);
            long postFadeFrames = 0;
            bool adaptivePreFade = false;
            bool adaptive = false;

            if (baseCrossfadeFrames > 0)
            {
                long maxPreOverlapFrames = Math.Min((long)Math.Round(max_adaptive_overlap_ms / 1000.0 * sampleRate), outgoingSectionFrames / 2);
                maxPreOverlapFrames = Math.Max(preFadeFrames, Math.Min(maxPreOverlapFrames, outgoingSectionFrames / 2));

                long basePostFrames = Math.Min(baseCrossfadeFrames, incomingSectionFrames / 2);
                long maxPostOverlapFrames = Math.Min((long)Math.Round(max_adaptive_overlap_ms / 1000.0 * sampleRate), incomingSectionFrames / 2);
                maxPostOverlapFrames = Math.Max(basePostFrames, Math.Min(maxPostOverlapFrames, incomingSectionFrames / 2));

                float preEndRms = measureWindowRms(pcm, sourceEndFrame - baseCrossfadeFrames, sourceEndFrame);
                float postEndRms = measureWindowRms(pcm, sourceEndFrame, sourceEndFrame + baseCrossfadeFrames);
                float preStartRms = measureWindowRms(pcm, sourceStartFrame - baseCrossfadeFrames, sourceStartFrame);
                float postStartRms = measureWindowRms(pcm, sourceStartFrame, sourceStartFrame + baseCrossfadeFrames);

                bool preStartQuiet = preStartRms < Math.Max(near_silent_rms, preEndRms * quiet_relative_ratio);
                bool postStartQuiet = postStartRms < Math.Max(near_silent_rms, preEndRms * quiet_relative_ratio);
                bool preEndQuiet = preEndRms < Math.Max(near_silent_rms, postStartRms * quiet_relative_ratio);
                bool hasPostEnd = postEndRms >= near_silent_rms;
                bool hasPreStart = preStartRms >= near_silent_rms;

                long stepFrames = Math.Max(1, (long)Math.Round(quiet_scan_step_ms / 1000.0 * sampleRate));

                if ((preStartQuiet || postStartQuiet) && hasPostEnd)
                {
                    // Keep outgoing audio at full gain through the seam and fade out the song's continuation after E
                    // over the start of the next segment, preventing any silent dip when pre-start / start is quiet.
                    preFadeFrames = 0;

                    if (!postStartQuiet)
                        postFadeFrames = Math.Min(maxPostOverlapFrames, baseCrossfadeFrames);
                    else
                    {
                        long bridge = baseCrossfadeFrames;

                        while (bridge < maxPostOverlapFrames)
                        {
                            float incomingRms = measureWindowRms(pcm, sourceStartFrame + bridge, sourceStartFrame + bridge + stepFrames);
                            float outgoingRms = measureWindowRms(pcm, sourceEndFrame + bridge, sourceEndFrame + bridge + stepFrames);

                            if (incomingRms >= near_silent_rms || outgoingRms < near_silent_rms * 0.5f)
                                break;

                            bridge += stepFrames;
                        }

                        postFadeFrames = Math.Min(maxPostOverlapFrames, Math.Max(baseCrossfadeFrames * 2, bridge + baseCrossfadeFrames));
                    }

                    adaptive = true;
                }
                else if (preEndQuiet && hasPreStart)
                {
                    // Outgoing tail before E is near-silent; extend pre-seam fade-in using audio before incoming start.
                    long bridge = baseCrossfadeFrames;

                    while (bridge < maxPreOverlapFrames)
                    {
                        float outgoingRms = measureWindowRms(pcm, sourceEndFrame - bridge - stepFrames, sourceEndFrame - bridge);
                        float incomingRms = measureWindowRms(pcm, sourceStartFrame - bridge - stepFrames, sourceStartFrame - bridge);

                        if (outgoingRms >= near_silent_rms || incomingRms < near_silent_rms * 0.5f)
                            break;

                        bridge += stepFrames;
                    }

                    preFadeFrames = Math.Min(maxPreOverlapFrames, Math.Max(baseCrossfadeFrames * 2, bridge + baseCrossfadeFrames));
                    adaptivePreFade = true;
                    adaptive = true;
                }
            }

            // Band fades fall back to the adaptive single-band blend when one side is near-silent: there is nothing to split there.
            if (!adaptive && fadeStyle is ModPractice.PracticeFadeStyle.Stagger or ModPractice.PracticeFadeStyle.Blend)
                return computeBandSeamFadeSpec(pcm, sourceEndFrame, sourceStartFrame, outgoingSectionFrames, incomingSectionFrames, beatMs, fadeStyle);

            if (smartSeam && !adaptive && preFadeFrames > 0)
                return computeSmartSeamFadeSpec(pcm, sourceEndFrame, sourceStartFrame, outgoingSectionFrames, incomingSectionFrames, preFadeFrames, beatMs, fadeStyle);

            float[]? preGainA = null;
            float[]? preGainB = null;
            float[]? postGainA = null;
            float[]? postGainB = null;

            if (preFadeFrames > 0)
            {
                int n = (int)preFadeFrames;
                preGainA = new float[n];
                preGainB = new float[n];

                if (adaptivePreFade || fadeStyle == ModPractice.PracticeFadeStyle.Smooth)
                {
                    for (int k = 0; k < n; k++)
                        raisedCosineGains((float)(k + 1) / (n + 1), out preGainA[k], out preGainB[k]);
                }
                else
                {
                    for (int k = 0; k < n; k++)
                        inCubicCrossfadeGains((float)(k + 1) / (n + 1), out preGainA[k], out preGainB[k]);
                }
            }

            if (postFadeFrames > 0)
            {
                int n = (int)postFadeFrames;
                postGainA = new float[n];
                postGainB = new float[n];

                for (int k = 0; k < n; k++)
                    raisedCosineGains((float)(k + 1) / (n + 1), out postGainB[k], out postGainA[k]);
            }

            return new SeamFadeSpec(sourceEndFrame, sourceStartFrame, preFadeFrames, postFadeFrames, preGainA, preGainB, postGainA, postGainB);
        }

        /// <summary>
        /// Smart seam: keeps the crossfade length of <paramref name="fadeStyle"/> but moves it, on a beat grid near the jump,
        /// to where the outgoing and incoming audio sound most alike (usually between vocal phrases).
        /// The jump itself never moves, so the audio stays in sync with the hit objects.
        /// </summary>
        private static SeamFadeSpec computeSmartSeamFadeSpec(
            DecodedPcmAudio pcm,
            long sourceEndFrame,
            long sourceStartFrame,
            long outgoingSectionFrames,
            long incomingSectionFrames,
            long windowFrames,
            double beatMs,
            ModPractice.PracticeFadeStyle fadeStyle)
        {
            int sampleRate = pcm.SampleRate;
            long beatFrames = Math.Max(1, (long)Math.Round(beatMs / 1000.0 * sampleRate));
            // Long beat fades move by half beats, short swaps by quarter beats.
            long stepFrames = Math.Max(1, fadeStyle is ModPractice.PracticeFadeStyle.Beat or ModPractice.PracticeFadeStyle.TwoBeat or ModPractice.PracticeFadeStyle.ThreeBeat or ModPractice.PracticeFadeStyle.FourBeat ? beatFrames / 2 : beatFrames / 4);
            int maxBefore = (int)Math.Round(smart_seam_max_shift_before_beats * beatFrames / stepFrames);
            int maxAfter = (int)Math.Round(smart_seam_max_shift_after_beats * beatFrames / stepFrames);

            long shift = 0;
            double bestCost = double.MaxValue;

            for (int k = -maxBefore; k <= maxAfter; k++)
            {
                long s = k * stepFrames;

                // The fade covers [s - window, s) around the jump; each side may only use up to half of its chunk.
                if (Math.Max(0, windowFrames - s) > outgoingSectionFrames / 2 || Math.Max(0, s) > incomingSectionFrames / 2)
                    continue;

                double cost = measureSeamDifference(pcm, sourceEndFrame, sourceStartFrame, s - windowFrames, windowFrames);
                // Prefer the default spot (finishing at the jump) unless another one is clearly better; prefer before the jump over after it.
                cost *= 1 + 0.1 * Math.Abs(k) + (k > 0 ? 0.1 : 0);

                if (cost < bestCost)
                {
                    bestCost = cost;
                    shift = s;
                }
            }

            long fadeStart = shift - windowFrames;
            long preFrames = Math.Max(0, -fadeStart);
            long postFrames = Math.Max(0, shift);

            float[]? preGainA = null;
            float[]? preGainB = null;
            float[]? postGainA = null;
            float[]? postGainB = null;

            if (preFrames > 0)
            {
                preGainA = new float[preFrames];
                preGainB = new float[preFrames];

                for (long k = 0; k < preFrames; k++)
                    crossfadeGains(fadeStyle, (float)(k - preFrames - fadeStart + 1) / (windowFrames + 1), out preGainA[k], out preGainB[k]);
            }

            if (postFrames > 0)
            {
                postGainA = new float[postFrames];
                postGainB = new float[postFrames];

                for (long k = 0; k < postFrames; k++)
                    crossfadeGains(fadeStyle, (float)(k - fadeStart + 1) / (windowFrames + 1), out postGainB[k], out postGainA[k]);
            }

            return new SeamFadeSpec(sourceEndFrame, sourceStartFrame, preFrames, postFrames, preGainA, preGainB, postGainA, postGainB);
        }

        /// <summary>
        /// Tail fades: the incoming part starts at the jump while the song's continuation after the outgoing end fades out over it.
        /// Audio before the incoming start is never used, so a quiet lead-in can't cause a dip.
        /// Bass tail: mids/highs swap in half a beat (80–200 ms), the outgoing bass rings on for <see cref="ModPractice.TAIL_BASS_FADE_MS"/>.
        /// Bass first: bass swaps in <see cref="ModPractice.TAIL_BASS_SWAP_MS"/>, the outgoing mids/highs ring on for <see cref="ModPractice.TAIL_BASS_FADE_MS"/>.
        /// High / Vocal tail: like Bass tail, but the outgoing highs (above <see cref="band_high_hz"/>) / mids ring on instead.
        /// Crossfade tail: one band, the Crossfade length with an equal-power curve (no dip in the middle).
        /// N Beat tail: like Crossfade tail, but 1–4 beats long.
        /// Punchy tail: one band, the Punchy length with a flipped cubic (new part loud almost at once, old part drops off).
        /// Returns null when the two sides aren't about the same volume; the caller then falls back to Punchy.
        /// </summary>
        private static SeamFadeSpec? computeTailSeamFadeSpec(
            DecodedPcmAudio pcm,
            long sourceEndFrame,
            long sourceStartFrame,
            long incomingSectionFrames,
            double minDurationMs,
            double beatMs,
            double crossfadeMs,
            ModPractice.PracticeFadeStyle fadeStyle)
        {
            int sampleRate = pcm.SampleRate;
            int channels = pcm.Channels;
            long maxFrames = Math.Min((long)Math.Round(minDurationMs * 0.5 / 1000.0 * sampleRate), incomingSectionFrames / 2);
            long msToFrames(double ms) => Math.Min(Math.Max(1, (long)Math.Round(ms / 1000.0 * sampleRate)), maxFrames);

            long swapFrames = msToFrames(Math.Clamp(beatMs / 2, ModPractice.TAIL_CROSSFADE_MIN_MS, ModPractice.TAIL_CROSSFADE_MAX_MS));
            long ringFrames = Math.Max(swapFrames, msToFrames(ModPractice.TAIL_BASS_FADE_MS));

            // Fade lengths per band: incoming bands rise, outgoing bands fall.
            long inLow = swapFrames, inMid = swapFrames, inHigh = swapFrames;
            long outLow = swapFrames, outMid = swapFrames, outHigh = swapFrames;

            switch (fadeStyle)
            {
                case ModPractice.PracticeFadeStyle.PunchyTail:
                    inHigh = msToFrames(crossfadeMs);
                    break;

                case ModPractice.PracticeFadeStyle.BassFirst:
                    inLow = outLow = msToFrames(ModPractice.TAIL_BASS_SWAP_MS);
                    outMid = outHigh = ringFrames;
                    break;

                case ModPractice.PracticeFadeStyle.HighTail:
                    outHigh = ringFrames;
                    break;

                case ModPractice.PracticeFadeStyle.VocalTail:
                    outMid = ringFrames;
                    break;

                default:
                    outLow = ringFrames;
                    break;
            }

            if (maxFrames < 8)
                return null;

            float outgoingRms = measureWindowRms(pcm, sourceEndFrame, sourceEndFrame + swapFrames);
            float incomingRms = measureWindowRms(pcm, sourceStartFrame, sourceStartFrame + swapFrames);

            if (outgoingRms < near_silent_rms || incomingRms < near_silent_rms
                || outgoingRms < incomingRms * 0.5f || incomingRms < outgoingRms * 0.5f)
                return null;

            double equalPowerTailMs = fadeStyle switch
            {
                ModPractice.PracticeFadeStyle.CrossfadeTail => ModPractice.SMOOTH_CROSSFADE_DURATION_MS,
                ModPractice.PracticeFadeStyle.BeatTail => beatMs,
                ModPractice.PracticeFadeStyle.TwoBeatTail => beatMs * 2,
                ModPractice.PracticeFadeStyle.ThreeBeatTail => beatMs * 3,
                ModPractice.PracticeFadeStyle.FourBeatTail => beatMs * 4,
                _ => 0,
            };

            if (equalPowerTailMs > 0)
            {
                long frames = msToFrames(equalPowerTailMs);
                float[] gainIn = new float[frames];
                float[] gainOut = new float[frames];

                for (long k = 0; k < frames; k++)
                    equalPowerGains((float)(k + 1) / (frames + 1), out gainOut[k], out gainIn[k]);

                return new SeamFadeSpec(sourceEndFrame, sourceStartFrame, 0, frames, null, null, gainIn, gainOut);
            }

            if (fadeStyle == ModPractice.PracticeFadeStyle.PunchyTail)
            {
                // Flipped Punchy: OutCubic rise for the new part, cubic drop for the old one. Plain gain tables, no pre-mix.
                float[] gainIn = new float[inHigh];
                float[] gainOut = new float[inHigh];

                for (long k = 0; k < inHigh; k++)
                {
                    float rest = 1f - (float)(k + 1) / (inHigh + 1);
                    gainOut[k] = rest * rest * rest;
                    gainIn[k] = 1f - gainOut[k];
                }

                return new SeamFadeSpec(sourceEndFrame, sourceStartFrame, 0, inHigh, null, null, gainIn, gainOut);
            }

            long postFrames = Math.Max(Math.Max(Math.Max(inLow, inMid), inHigh), Math.Max(Math.Max(outLow, outMid), outHigh));
            long padFrames = (long)Math.Round(band_pad_ms / 1000.0 * sampleRate);
            int n = (int)(postFrames + 2 * padFrames);

            var lowCoefficients = BiquadCoefficients.Lowpass(Math.Min(band_low_hz, sampleRate * 0.2), sampleRate);
            var highCoefficients = BiquadCoefficients.Lowpass(Math.Min(band_high_hz, sampleRate * 0.4), sampleRate);
            short[] renderedPost = new short[postFrames * channels];

            var pool = ArrayPool<float>.Shared;
            float[] outRaw = pool.Rent(n);
            float[] outLowBand = pool.Rent(n);
            float[] outBelowHigh = pool.Rent(n);
            float[] inRaw = pool.Rent(n);
            float[] inLowBand = pool.Rent(n);
            float[] inBelowHigh = pool.Rent(n);

            try
            {
                short[] src = pcm.Samples;
                long frameCount = pcm.FrameCount;

                for (int ch = 0; ch < channels; ch++)
                {
                    for (int i = 0; i < n; i++)
                    {
                        long fo = sourceEndFrame - padFrames + i;
                        long fi = sourceStartFrame - padFrames + i;
                        outRaw[i] = fo >= 0 && fo < frameCount ? src[fo * channels + ch] : 0;
                        inRaw[i] = fi >= 0 && fi < frameCount ? src[fi * channels + ch] : 0;
                    }

                    zeroPhaseLowpass(outRaw, outLowBand, n, lowCoefficients);
                    zeroPhaseLowpass(outRaw, outBelowHigh, n, highCoefficients);
                    zeroPhaseLowpass(inRaw, inLowBand, n, lowCoefficients);
                    zeroPhaseLowpass(inRaw, inBelowHigh, n, highCoefficients);

                    for (long d = 0; d < postFrames; d++)
                    {
                        int i = (int)(d + padFrames);

                        equalPowerGains(Math.Min(1f, (float)(d + 1) / (inLow + 1)), out _, out float gInLow);
                        equalPowerGains(Math.Min(1f, (float)(d + 1) / (inMid + 1)), out _, out float gInMid);
                        equalPowerGains(Math.Min(1f, (float)(d + 1) / (inHigh + 1)), out _, out float gInHigh);
                        equalPowerGains(Math.Min(1f, (float)(d + 1) / (outLow + 1)), out float gOutLow, out _);
                        equalPowerGains(Math.Min(1f, (float)(d + 1) / (outMid + 1)), out float gOutMid, out _);
                        equalPowerGains(Math.Min(1f, (float)(d + 1) / (outHigh + 1)), out float gOutHigh, out _);

                        float mixed = gInLow * inLowBand[i] + gInMid * (inBelowHigh[i] - inLowBand[i]) + gInHigh * (inRaw[i] - inBelowHigh[i])
                                      + gOutLow * outLowBand[i] + gOutMid * (outBelowHigh[i] - outLowBand[i]) + gOutHigh * (outRaw[i] - outBelowHigh[i]);
                        renderedPost[d * channels + ch] = (short)Math.Clamp((int)Math.Round(mixed), short.MinValue, short.MaxValue);
                    }
                }
            }
            finally
            {
                pool.Return(outRaw);
                pool.Return(outLowBand);
                pool.Return(outBelowHigh);
                pool.Return(inRaw);
                pool.Return(inLowBand);
                pool.Return(inBelowHigh);
            }

            return new SeamFadeSpec(sourceEndFrame, sourceStartFrame, 0, postFrames, null, null, null, null, null, renderedPost);
        }

        /// <summary>
        /// Out → In: the outgoing part fades out over half a beat before the jump, then the incoming part fades in quickly after it.
        /// The two parts never play at the same time, so different vocals never overlap.
        /// </summary>
        private static SeamFadeSpec computeOutInSeamFadeSpec(
            DecodedPcmAudio pcm,
            long sourceEndFrame,
            long sourceStartFrame,
            long outgoingSectionFrames,
            long incomingSectionFrames,
            double minDurationMs,
            double beatMs)
        {
            int sampleRate = pcm.SampleRate;
            double outMs = Math.Clamp(Math.Clamp(beatMs / 2, 60, 400), 0, minDurationMs * 0.5);
            double inMs = Math.Clamp(Math.Clamp(beatMs / 4, 30, 150), 0, minDurationMs * 0.5);
            long preFrames = Math.Min((long)Math.Round(outMs / 1000.0 * sampleRate), outgoingSectionFrames / 2);
            long postFrames = Math.Min((long)Math.Round(inMs / 1000.0 * sampleRate), incomingSectionFrames / 2);

            float[]? preGainA = null;
            float[]? preGainB = null;
            float[]? postGainA = null;
            float[]? postGainB = null;

            if (preFrames > 0)
            {
                preGainA = new float[preFrames];
                preGainB = new float[preFrames];

                for (long k = 0; k < preFrames; k++)
                    raisedCosineGains((float)(k + 1) / (preFrames + 1), out preGainA[k], out _);
            }

            if (postFrames > 0)
            {
                postGainA = new float[postFrames];
                postGainB = new float[postFrames];

                // Equal-power rise: gets loud early so the first beat's attack is still heard.
                for (long k = 0; k < postFrames; k++)
                    postGainA[k] = MathF.Sin((float)(k + 1) / (postFrames + 1) * (MathF.PI / 2));
            }

            return new SeamFadeSpec(sourceEndFrame, sourceStartFrame, preFrames, postFrames, preGainA, preGainB, postGainA, postGainB);
        }

        /// <summary>
        /// Stagger / Blend: splits both sides into low (bass), mid (vocals) and high (hats) bands and fades each band at its own time.
        /// The bands are made by subtraction, so they always add back up to the exact original and the fade has no edges to click on.
        /// </summary>
        private static SeamFadeSpec computeBandSeamFadeSpec(
            DecodedPcmAudio pcm,
            long sourceEndFrame,
            long sourceStartFrame,
            long outgoingSectionFrames,
            long incomingSectionFrames,
            double beatMs,
            ModPractice.PracticeFadeStyle fadeStyle)
        {
            int sampleRate = pcm.SampleRate;
            int channels = pcm.Channels;
            bool stagger = fadeStyle == ModPractice.PracticeFadeStyle.Stagger;

            // Vocal first: mids blend over 1.35 beats first, then highs and bass together over the last half beat (nothing after).
            // Blend: highs over the last 2 beats, mids fade out over the last beat and back in over half a beat after the jump.
            double beatsBefore = stagger ? stagger_mids_beats + stagger_rhythm_beats : 2;
            double beatsAfter = stagger ? 0 : 0.5;

            // Each side may use at most half of its chunk; shorter parts get proportionally shorter fades.
            double beat = beatMs / 1000.0 * sampleRate;
            beat = Math.Min(beat, outgoingSectionFrames / 2.0 / beatsBefore);
            if (beatsAfter > 0)
                beat = Math.Min(beat, incomingSectionFrames / 2.0 / beatsAfter);

            if (beat < 8)
                return new SeamFadeSpec(sourceEndFrame, sourceStartFrame, 0, 0, null, null, null, null);

            var lengths = new BandFadeLengths(
                beat: (long)Math.Round(beat),
                bassSwap: Math.Max(1, Math.Min((long)Math.Round(beat / 4), (long)Math.Round(band_bass_swap_ms / 1000.0 * sampleRate))),
                post: (long)Math.Round(beat * beatsAfter));

            long preFrames = (long)Math.Round(beat * beatsBefore);
            long postFrames = lengths.Post;
            long padFrames = (long)Math.Round(band_pad_ms / 1000.0 * sampleRate);
            long firstOffset = -preFrames - padFrames;
            int n = (int)(preFrames + postFrames + 2 * padFrames);

            var lowCoefficients = BiquadCoefficients.Lowpass(Math.Min(band_low_hz, sampleRate * 0.2), sampleRate);
            var highCoefficients = BiquadCoefficients.Lowpass(Math.Min(band_high_hz, sampleRate * 0.4), sampleRate);

            short[]? renderedPre = preFrames > 0 ? new short[preFrames * channels] : null;
            short[]? renderedPost = postFrames > 0 ? new short[postFrames * channels] : null;

            var pool = ArrayPool<float>.Shared;
            float[] outRaw = pool.Rent(n);
            float[] outLow = pool.Rent(n);
            float[] outBelowHigh = pool.Rent(n);
            float[] inRaw = pool.Rent(n);
            float[] inLow = pool.Rent(n);
            float[] inBelowHigh = pool.Rent(n);

            try
            {
                short[] src = pcm.Samples;
                long frameCount = pcm.FrameCount;

                for (int ch = 0; ch < channels; ch++)
                {
                    for (int i = 0; i < n; i++)
                    {
                        long fo = sourceEndFrame + firstOffset + i;
                        long fi = sourceStartFrame + firstOffset + i;
                        outRaw[i] = fo >= 0 && fo < frameCount ? src[fo * channels + ch] : 0;
                        inRaw[i] = fi >= 0 && fi < frameCount ? src[fi * channels + ch] : 0;
                    }

                    zeroPhaseLowpass(outRaw, outLow, n, lowCoefficients);
                    zeroPhaseLowpass(outRaw, outBelowHigh, n, highCoefficients);
                    zeroPhaseLowpass(inRaw, inLow, n, lowCoefficients);
                    zeroPhaseLowpass(inRaw, inBelowHigh, n, highCoefficients);

                    for (long d = -preFrames; d < postFrames; d++)
                    {
                        int i = (int)(d - firstOffset);
                        bandGains(stagger, d, lengths, out var g);

                        float mixed = g.OutLow * outLow[i] + g.OutMid * (outBelowHigh[i] - outLow[i]) + g.OutHigh * (outRaw[i] - outBelowHigh[i])
                                      + g.InLow * inLow[i] + g.InMid * (inBelowHigh[i] - inLow[i]) + g.InHigh * (inRaw[i] - inBelowHigh[i]);
                        short sample = (short)Math.Clamp((int)Math.Round(mixed), short.MinValue, short.MaxValue);

                        if (d < 0)
                            renderedPre![(d + preFrames) * channels + ch] = sample;
                        else
                            renderedPost![d * channels + ch] = sample;
                    }
                }
            }
            finally
            {
                pool.Return(outRaw);
                pool.Return(outLow);
                pool.Return(outBelowHigh);
                pool.Return(inRaw);
                pool.Return(inLow);
                pool.Return(inBelowHigh);
            }

            return new SeamFadeSpec(sourceEndFrame, sourceStartFrame, preFrames, postFrames, null, null, null, null, renderedPre, renderedPost);
        }

        private struct BandGainSet
        {
            public float OutLow, InLow, OutMid, InMid, OutHigh, InHigh;
        }

        private readonly struct BandFadeLengths
        {
            public readonly long Beat;
            public readonly long BassSwap;
            public readonly long Post;

            public BandFadeLengths(long beat, long bassSwap, long post)
            {
                Beat = beat;
                BassSwap = bassSwap;
                Post = post;
            }
        }

        /// <summary>
        /// Per-band gains at <paramref name="d"/> frames from the jump. Everything has switched to the incoming side by the jump.
        /// Vocal first: mids blend first (from 1.85 beats to half a beat before), then highs and bass together over the last half beat.
        /// Blend: highs blend over the last 2 beats, mids fade out over the last beat and the new mids fade in over half a beat after the jump,
        /// bass swaps right at the jump.
        /// </summary>
        private static void bandGains(bool stagger, long d, in BandFadeLengths l, out BandGainSet g)
        {
            g = default;

            if (stagger)
            {
                long midsLength = (long)Math.Round(stagger_mids_beats * l.Beat);
                long rhythmLength = (long)Math.Round(stagger_rhythm_beats * l.Beat);
                equalPowerGains(ramp(d, -midsLength - rhythmLength, midsLength), out g.OutMid, out g.InMid);
                equalPowerGains(ramp(d, -rhythmLength, rhythmLength), out g.OutHigh, out g.InHigh);
                raisedCosineGains(ramp(d, -rhythmLength, rhythmLength), out g.OutLow, out g.InLow);
                return;
            }

            raisedCosineGains(ramp(d, -l.BassSwap, l.BassSwap), out g.OutLow, out g.InLow);
            equalPowerGains(ramp(d, -2 * l.Beat, 2 * l.Beat), out g.OutHigh, out g.InHigh);

            if (d < 0)
                raisedCosineGains(ramp(d, -l.Beat, l.Beat), out g.OutMid, out _);
            else
                g.InMid = MathF.Sin(ramp(d, 0, l.Post) * (MathF.PI / 2));
        }

        /// <summary>
        /// Fade progress (0..1) at <paramref name="d"/> for a fade of <paramref name="length"/> frames starting at <paramref name="start"/>.
        /// </summary>
        private static float ramp(long d, long start, long length)
        {
            if (length <= 0)
                return d >= start ? 1f : 0f;

            return Math.Clamp((float)(d - start + 1) / (length + 1), 0f, 1f);
        }

        private readonly struct BiquadCoefficients
        {
            public readonly double B0, B1, B2, A1, A2;

            private BiquadCoefficients(double b0, double b1, double b2, double a1, double a2)
            {
                B0 = b0;
                B1 = b1;
                B2 = b2;
                A1 = a1;
                A2 = a2;
            }

            /// <summary>
            /// Second-order Butterworth low-pass (RBJ cookbook).
            /// </summary>
            public static BiquadCoefficients Lowpass(double cutoffHz, int sampleRate)
            {
                double w0 = 2 * Math.PI * cutoffHz / sampleRate;
                double cos = Math.Cos(w0);
                double alpha = Math.Sin(w0) / (2 * Math.Sqrt(0.5));
                double a0 = 1 + alpha;
                double b0 = (1 - cos) / 2 / a0;
                return new BiquadCoefficients(b0, 2 * b0, b0, -2 * cos / a0, (1 - alpha) / a0);
            }
        }

        /// <summary>
        /// Low-pass filters forwards and then backwards, which cancels the phase shift (no smearing in time).
        /// </summary>
        private static void zeroPhaseLowpass(float[] input, float[] output, int n, in BiquadCoefficients c)
        {
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0;

            for (int i = 0; i < n; i++)
            {
                double x = input[i];
                double y = c.B0 * x + c.B1 * x1 + c.B2 * x2 - c.A1 * y1 - c.A2 * y2;
                x2 = x1;
                x1 = x;
                y2 = y1;
                y1 = y;
                output[i] = (float)y;
            }

            x1 = x2 = y1 = y2 = 0;

            for (int i = n - 1; i >= 0; i--)
            {
                double x = output[i];
                double y = c.B0 * x + c.B1 * x1 + c.B2 * x2 - c.A1 * y1 - c.A2 * y2;
                x2 = x1;
                x1 = x;
                y2 = y1;
                y1 = y;
                output[i] = (float)y;
            }
        }

        /// <summary>
        /// How different the outgoing (after <paramref name="sourceEndFrame"/>) and incoming (after <paramref name="sourceStartFrame"/>) audio is
        /// over a fade window starting <paramref name="offsetFrames"/> from the jump. Weighted to the middle of the fade, where both are loudest.
        /// </summary>
        private static double measureSeamDifference(DecodedPcmAudio pcm, long sourceEndFrame, long sourceStartFrame, long offsetFrames, long lengthFrames)
        {
            if (lengthFrames <= 0)
                return 0;

            short[] src = pcm.Samples;
            long frameCount = pcm.FrameCount;
            int channels = pcm.Channels;
            long step = Math.Max(1, lengthFrames / smart_seam_cost_samples);

            double sum = 0;
            double weightSum = 0;

            for (long i = 0; i < lengthFrames; i += step)
            {
                double t = (i + 0.5) / lengthFrames;
                double w = t * (1 - t);
                long fa = sourceEndFrame + offsetFrames + i;
                long fb = sourceStartFrame + offsetFrames + i;
                double diff = 0;

                for (int ch = 0; ch < channels; ch++)
                {
                    int a = fa >= 0 && fa < frameCount ? src[fa * channels + ch] : 0;
                    int b = fb >= 0 && fb < frameCount ? src[fb * channels + ch] : 0;
                    diff += a - b;
                }

                diff /= channels;
                sum += w * diff * diff;
                weightSum += w;
            }

            return weightSum > 0 ? sum / weightSum : 0;
        }

        /// <summary>
        /// The beat length near <paramref name="timeMs"/>, folded by halving or doubling into 250–1000 ms.
        /// </summary>
        private static double fadeBeatLengthAt(ControlPointInfo? controlPoints, double timeMs)
        {
            double beat = controlPoints?.TimingPointAt(timeMs).BeatLength ?? fallback_beat_ms;

            if (!double.IsFinite(beat) || beat <= 0)
                return fallback_beat_ms;

            while (beat < min_fade_beat_ms)
                beat *= 2;
            while (beat > max_fade_beat_ms)
                beat /= 2;

            return beat;
        }

        private static void crossfadeGains(ModPractice.PracticeFadeStyle fadeStyle, float t, out float gainOut, out float gainIn)
        {
            switch (fadeStyle)
            {
                case ModPractice.PracticeFadeStyle.Smooth:
                    raisedCosineGains(t, out gainOut, out gainIn);
                    break;

                case ModPractice.PracticeFadeStyle.Beat:
                case ModPractice.PracticeFadeStyle.TwoBeat:
                case ModPractice.PracticeFadeStyle.ThreeBeat:
                case ModPractice.PracticeFadeStyle.FourBeat:
                    equalPowerGains(t, out gainOut, out gainIn);
                    break;

                default:
                    inCubicCrossfadeGains(t, out gainOut, out gainIn);
                    break;
            }
        }

        public override bool CanRead => !disposed;
        public override bool CanSeek => !disposed;
        public override bool CanWrite => false;
        public override long Length => totalByteLength;

        public override long Position
        {
            get => position;
            set
            {
                if (value < 0 || value > totalByteLength)
                    throw new ArgumentOutOfRangeException(nameof(value));

                position = value;
            }
        }

        public override long Seek(long offset, SeekOrigin loc)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            long target = loc switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => position + offset,
                SeekOrigin.End => totalByteLength + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(loc)),
            };

            if (target < 0 || target > totalByteLength)
                return -1;

            position = target;
            return position;
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (disposed || buffer.IsEmpty || position >= totalByteLength)
                return 0;

            int bytesToRead = (int)Math.Min(buffer.Length, totalByteLength - position);
            int written = 0;

            // 1. Copy WAV header bytes if position is within [0, 44).
            if (position < WAV_HEADER_SIZE)
            {
                int headerTake = (int)Math.Min(bytesToRead, WAV_HEADER_SIZE - position);
                header.AsSpan((int)position, headerTake).CopyTo(buffer.Slice(0, headerTake));
                position += headerTake;
                written += headerTake;
            }

            // 2. Synthesize PCM bytes for the remaining slice in contiguous chunks (clamped to seam and fade boundaries).
            int channels = pcm.Channels;
            short[] src = pcm.Samples;
            long srcFrameCount = pcm.FrameCount;

            while (written < bytesToRead)
            {
                long dataBytePos = position - WAV_HEADER_SIZE;
                long virtualFrame = dataBytePos / blockAlign;
                int byteInFrame = (int)(dataBytePos % blockAlign);

                int chunkIdx = findChunkIndex(virtualFrame);
                ref readonly var chunk = ref chunks[chunkIdx];

                long offsetInChunk = virtualFrame - chunk.VirtualStartFrame;
                long srcFrameA = chunk.SourceStartFrame + offsetInChunk;
                long srcFrameB = -1;
                float[]? gainTableA = null;
                float[]? gainTableB = null;
                short[]? rendered = null;
                int fadeOffset = 0;
                long segmentEndFrame;

                long postFadeEnd = chunk.LeadingSeamIndex >= 0 && seamSpecs[chunk.LeadingSeamIndex].PostFadeFrames > 0
                    ? Math.Min(chunk.VirtualEndFrame, chunk.VirtualStartFrame + seamSpecs[chunk.LeadingSeamIndex].PostFadeFrames)
                    : chunk.VirtualStartFrame;

                long preFadeStart = chunk.TrailingSeamIndex >= 0 && seamSpecs[chunk.TrailingSeamIndex].PreFadeFrames > 0
                    ? Math.Max(postFadeEnd, chunk.VirtualEndFrame - seamSpecs[chunk.TrailingSeamIndex].PreFadeFrames)
                    : chunk.VirtualEndFrame;

                if (virtualFrame < postFadeEnd)
                {
                    ref readonly var seam = ref seamSpecs[chunk.LeadingSeamIndex];
                    srcFrameB = seam.OutgoingEndFrame + offsetInChunk;
                    gainTableA = seam.PostGainA;
                    gainTableB = seam.PostGainB;
                    rendered = seam.RenderedPost;
                    fadeOffset = (int)offsetInChunk;
                    segmentEndFrame = postFadeEnd;
                }
                else if (virtualFrame < preFadeStart)
                {
                    segmentEndFrame = preFadeStart;
                }
                else
                {
                    ref readonly var seam = ref seamSpecs[chunk.TrailingSeamIndex];
                    long intoFade = seam.PreFadeFrames - (chunk.VirtualEndFrame - virtualFrame);
                    srcFrameB = seam.IncomingStartFrame - seam.PreFadeFrames + intoFade;
                    gainTableA = seam.PreGainA;
                    gainTableB = seam.PreGainB;
                    rendered = seam.RenderedPre;
                    fadeOffset = (int)intoFade;
                    segmentEndFrame = chunk.VirtualEndFrame;
                }

                if (outroFadeLengthFrames > 0 && virtualFrame < outroFadeStartFrame)
                    segmentEndFrame = Math.Min(segmentEndFrame, outroFadeStartFrame);

                // Handle partial leading or trailing unaligned frame (at most blockAlign - 1 bytes).
                if (byteInFrame != 0 || bytesToRead - written < blockAlign)
                {
                    float gA = gainTableA != null ? gainTableA[fadeOffset] : 1f;
                    float gB = gainTableB != null ? gainTableB[fadeOffset] : 0f;
                    float tailGain = outroFadeLengthFrames > 0 && virtualFrame >= outroFadeStartFrame ? outroFadeGain(virtualFrame) : 1f;
                    int bytesLeftInFrame = Math.Min(blockAlign - byteInFrame, bytesToRead - written);

                    for (int b = 0; b < bytesLeftInFrame; b++)
                    {
                        int posInFrame = byteInFrame + b;
                        int ch = posInFrame / sizeof(short);
                        int byteInSample = posInFrame % sizeof(short);
                        short sample = rendered != null
                            ? rendered[fadeOffset * channels + ch]
                            : sampleAt(src, srcFrameCount, channels, srcFrameA, gA, srcFrameB, gB, ch);
                        if (tailGain < 1f)
                            sample = scaleSample(sample, tailGain);
                        buffer[written++] = byteInSample == 0 ? (byte)(sample & 0xFF) : (byte)((sample >> 8) & 0xFF);
                    }

                    position += bytesLeftInFrame;
                    continue;
                }

                long remainingFullFrames = (bytesToRead - written) / blockAlign;
                long framesToProcess = Math.Min(remainingFullFrames, Math.Max(1, segmentEndFrame - virtualFrame));
                int writtenStart = written;

                if (rendered != null)
                {
                    // Pre-mixed band fade: plain copy.
                    int count = (int)framesToProcess;
                    int chunkBytes = count * blockAlign;
                    var renderedSpan = rendered.AsSpan(fadeOffset * channels, count * channels);

                    if (BitConverter.IsLittleEndian)
                        MemoryMarshal.AsBytes(renderedSpan).CopyTo(buffer.Slice(written, chunkBytes));
                    else
                    {
                        int dstIdx = written;

                        foreach (short s in renderedSpan)
                        {
                            buffer[dstIdx++] = (byte)(s & 0xFF);
                            buffer[dstIdx++] = (byte)((s >> 8) & 0xFF);
                        }
                    }

                    written += chunkBytes;
                    position += chunkBytes;
                }
                else if (gainTableA == null)
                {
                    // Plain contiguous span: bulk-copy in-bounds PCM directly with MemoryMarshal.
                    long framesLeft = framesToProcess;
                    long curSrc = srcFrameA;

                    if (curSrc < 0)
                    {
                        long zeroFrames = Math.Min(framesLeft, -curSrc);
                        int zeroBytes = (int)(zeroFrames * blockAlign);
                        buffer.Slice(written, zeroBytes).Clear();
                        written += zeroBytes;
                        position += zeroBytes;
                        curSrc += zeroFrames;
                        framesLeft -= zeroFrames;
                    }

                    if (framesLeft > 0 && curSrc < srcFrameCount)
                    {
                        long copyFrames = Math.Min(framesLeft, srcFrameCount - curSrc);
                        int copyBytes = (int)(copyFrames * blockAlign);
                        Span<byte> dstSpan = buffer.Slice(written, copyBytes);

                        if (BitConverter.IsLittleEndian)
                        {
                            MemoryMarshal.AsBytes(src.AsSpan((int)(curSrc * channels), (int)(copyFrames * channels))).CopyTo(dstSpan);
                        }
                        else
                        {
                            int dstIdx = 0;
                            long sampleIdx = curSrc * channels;
                            long sampleEnd = sampleIdx + copyFrames * channels;

                            for (; sampleIdx < sampleEnd; sampleIdx++)
                            {
                                short s = src[sampleIdx];
                                dstSpan[dstIdx++] = (byte)(s & 0xFF);
                                dstSpan[dstIdx++] = (byte)((s >> 8) & 0xFF);
                            }
                        }

                        written += copyBytes;
                        position += copyBytes;
                        framesLeft -= copyFrames;
                    }

                    if (framesLeft > 0)
                    {
                        int zeroBytes = (int)(framesLeft * blockAlign);
                        buffer.Slice(written, zeroBytes).Clear();
                        written += zeroBytes;
                        position += zeroBytes;
                    }
                }
                else
                {
                    // Fade span: tight frame loop using precomputed gain tables (no trig, no binary search, no div/mod).
                    int count = (int)framesToProcess;
                    int chunkBytes = count * blockAlign;
                    bool allInBounds = srcFrameA >= 0 && srcFrameA + count <= srcFrameCount
                                       && srcFrameB >= 0 && srcFrameB + count <= srcFrameCount;

                    if (BitConverter.IsLittleEndian)
                    {
                        Span<short> dstShorts = MemoryMarshal.Cast<byte, short>(buffer.Slice(written, chunkBytes));

                        if (allInBounds)
                        {
                            int idxA = (int)(srcFrameA * channels);
                            int idxB = (int)(srcFrameB * channels);
                            int outIdx = 0;

                            for (int f = 0; f < count; f++)
                            {
                                float gA = gainTableA[fadeOffset + f];
                                float gB = gainTableB![fadeOffset + f];

                                for (int ch = 0; ch < channels; ch++)
                                {
                                    float mixed = src[idxA++] * gA + src[idxB++] * gB;
                                    dstShorts[outIdx++] = (short)Math.Clamp((int)Math.Round(mixed), short.MinValue, short.MaxValue);
                                }
                            }
                        }
                        else
                        {
                            int outIdx = 0;

                            for (int f = 0; f < count; f++)
                            {
                                float gA = gainTableA[fadeOffset + f];
                                float gB = gainTableB![fadeOffset + f];
                                long fA = srcFrameA + f;
                                long fB = srcFrameB + f;

                                for (int ch = 0; ch < channels; ch++)
                                    dstShorts[outIdx++] = sampleAt(src, srcFrameCount, channels, fA, gA, fB, gB, ch);
                            }
                        }
                    }
                    else
                    {
                        int dstIdx = written;

                        for (int f = 0; f < count; f++)
                        {
                            float gA = gainTableA[fadeOffset + f];
                            float gB = gainTableB![fadeOffset + f];
                            long fA = srcFrameA + f;
                            long fB = srcFrameB + f;

                            for (int ch = 0; ch < channels; ch++)
                            {
                                short sample = sampleAt(src, srcFrameCount, channels, fA, gA, fB, gB, ch);
                                buffer[dstIdx++] = (byte)(sample & 0xFF);
                                buffer[dstIdx++] = (byte)((sample >> 8) & 0xFF);
                            }
                        }
                    }

                    written += chunkBytes;
                    position += chunkBytes;
                }

                if (outroFadeLengthFrames > 0 && virtualFrame >= outroFadeStartFrame)
                    applyOutroFade(buffer.Slice(writtenStart, written - writtenStart), virtualFrame, channels);
            }

            return written;
        }

        public override int ReadByte()
        {
            Span<byte> single = stackalloc byte[1];
            return Read(single) == 1 ? single[0] : -1;
        }

        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Write(ReadOnlySpan<byte> buffer) => throw new NotSupportedException();
        public override void WriteByte(byte value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            disposed = true;
            base.Dispose(disposing);
        }

        private int findChunkIndex(long virtualFrame)
        {
            int lo = 0;
            int hi = chunks.Length - 1;

            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;

                if (virtualFrame < chunks[mid].VirtualStartFrame)
                    hi = mid - 1;
                else if (virtualFrame >= chunks[mid].VirtualEndFrame)
                    lo = mid + 1;
                else
                    return mid;
            }

            return Math.Clamp(lo, 0, chunks.Length - 1);
        }

        private static float measureWindowRms(DecodedPcmAudio pcm, long startFrame, long endFrame)
        {
            if (endFrame <= startFrame)
                return 0f;

            short[] src = pcm.Samples;
            long frameCount = pcm.FrameCount;
            int channels = pcm.Channels;
            long length = endFrame - startFrame;
            long step = Math.Max(1, length / 1024);

            double sumSq = 0;
            long sampleCount = 0;

            for (long f = startFrame; f < endFrame; f += step)
            {
                if (f >= 0 && f < frameCount)
                {
                    long baseIdx = f * channels;

                    for (int ch = 0; ch < channels; ch++)
                    {
                        double s = src[baseIdx + ch];
                        sumSq += s * s;
                    }
                }

                sampleCount += channels;
            }

            return sampleCount > 0 ? (float)(Math.Sqrt(sumSq / sampleCount) / 32767.0) : 0f;
        }

        /// <summary>
        /// Complementary InCubic crossfade at progress <paramref name="t"/> (0..1): outgoing fades out as <c>1 - t³</c>,
        /// incoming fades in as <c>t³</c>, so <c>gainOut + gainIn = 1</c> (no clipping) with a punchy late transition.
        /// </summary>
        private static void inCubicCrossfadeGains(float t, out float gainOut, out float gainIn)
        {
            float clamped = Math.Clamp(t, 0f, 1f);
            float t3 = clamped * clamped * clamped;
            gainOut = 1f - t3;
            gainIn = t3;
        }

        private static void raisedCosineGains(float t, out float gainOut, out float gainIn)
        {
            float angle = Math.Clamp(t, 0f, 1f) * (MathF.PI / 2);
            float c = MathF.Cos(angle);
            float sVal = MathF.Sin(angle);
            gainOut = c * c;
            gainIn = sVal * sVal;
        }

        /// <summary>
        /// Equal-power crossfade (<c>gainOut² + gainIn² = 1</c>): no volume dip in the middle when the two sides are different music.
        /// </summary>
        private static void equalPowerGains(float t, out float gainOut, out float gainIn)
        {
            float angle = Math.Clamp(t, 0f, 1f) * (MathF.PI / 2);
            gainOut = MathF.Cos(angle);
            gainIn = MathF.Sin(angle);
        }

        private float outroFadeGain(long virtualFrame)
        {
            long intoFade = virtualFrame - outroFadeStartFrame;
            if (intoFade < 0)
                return 1f;
            if (intoFade >= outroFadeLengthFrames - 1)
                return 0f;

            float t = (float)(intoFade + 1) / outroFadeLengthFrames;
            float c = MathF.Cos(t * (MathF.PI / 2f));
            return c * c;
        }

        private static short scaleSample(short sample, float gain)
            => (short)Math.Clamp((int)Math.Round(sample * gain), short.MinValue, short.MaxValue);

        private void applyOutroFade(Span<byte> span, long startVirtualFrame, int channels)
        {
            int frameCount = span.Length / blockAlign;

            if (BitConverter.IsLittleEndian)
            {
                Span<short> shorts = MemoryMarshal.Cast<byte, short>(span);

                for (int f = 0; f < frameCount; f++)
                {
                    float gain = outroFadeGain(startVirtualFrame + f);
                    int baseIdx = f * channels;

                    for (int ch = 0; ch < channels; ch++)
                        shorts[baseIdx + ch] = scaleSample(shorts[baseIdx + ch], gain);
                }
            }
            else
            {
                int idx = 0;

                for (int f = 0; f < frameCount; f++)
                {
                    float gain = outroFadeGain(startVirtualFrame + f);

                    for (int ch = 0; ch < channels; ch++)
                    {
                        short sample = (short)(span[idx] | (span[idx + 1] << 8));
                        short scaled = scaleSample(sample, gain);
                        span[idx] = (byte)(scaled & 0xFF);
                        span[idx + 1] = (byte)((scaled >> 8) & 0xFF);
                        idx += sizeof(short);
                    }
                }
            }
        }

        private static short sampleAt(short[] src, long srcFrameCount, int channels, long frameA, float gainA, long frameB, float gainB, int ch)
        {
            int a = frameA >= 0 && frameA < srcFrameCount ? src[frameA * channels + ch] : 0;

            if (gainB <= 0f && gainA >= 1f)
                return (short)a;

            int b = frameB >= 0 && frameB < srcFrameCount ? src[frameB * channels + ch] : 0;
            float mixed = a * gainA + b * gainB;
            return (short)Math.Clamp((int)Math.Round(mixed), short.MinValue, short.MaxValue);
        }

        private static void writeWavHeader(byte[] dst, uint dataBytes, int sampleRate, short channels)
        {
            short blockAlign = (short)(channels * sizeof(short));
            int byteRate = sampleRate * blockAlign;
            uint riffSize = dataBytes + 36;

            // "RIFF"
            dst[0] = (byte)'R'; dst[1] = (byte)'I'; dst[2] = (byte)'F'; dst[3] = (byte)'F';
            writeUInt32(dst, 4, riffSize);
            // "WAVEfmt "
            dst[8] = (byte)'W'; dst[9] = (byte)'A'; dst[10] = (byte)'V'; dst[11] = (byte)'E';
            dst[12] = (byte)'f'; dst[13] = (byte)'m'; dst[14] = (byte)'t'; dst[15] = (byte)' ';
            writeUInt32(dst, 16, 16); // PCM fmt chunk size
            writeUInt16(dst, 20, 1);  // AudioFormat = 1 (PCM)
            writeUInt16(dst, 22, (ushort)channels);
            writeUInt32(dst, 24, (uint)sampleRate);
            writeUInt32(dst, 28, (uint)byteRate);
            writeUInt16(dst, 32, (ushort)blockAlign);
            writeUInt16(dst, 34, 16); // BitsPerSample
            // "data"
            dst[36] = (byte)'d'; dst[37] = (byte)'a'; dst[38] = (byte)'t'; dst[39] = (byte)'a';
            writeUInt32(dst, 40, dataBytes);
        }

        private static void writeUInt16(byte[] dst, int offset, ushort value)
        {
            dst[offset] = (byte)(value & 0xFF);
            dst[offset + 1] = (byte)((value >> 8) & 0xFF);
        }

        private static void writeUInt32(byte[] dst, int offset, uint value)
        {
            dst[offset] = (byte)(value & 0xFF);
            dst[offset + 1] = (byte)((value >> 8) & 0xFF);
            dst[offset + 2] = (byte)((value >> 16) & 0xFF);
            dst[offset + 3] = (byte)((value >> 24) & 0xFF);
        }
    }
}
