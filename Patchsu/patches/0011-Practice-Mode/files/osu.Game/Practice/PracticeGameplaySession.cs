// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Graphics;
using osu.Game.Beatmaps;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens.Play;
using osu.Game.Storyboards;

namespace osu.Game.Practice
{
    /// <summary>
    /// Patchsu: owns a Practice gameplay run's looped track, clock container factory, and music handoff/cleanup,
    /// keeping <see cref="Player"/> hooks minimal.
    /// </summary>
    internal sealed partial class PracticeGameplaySession : Component
    {
        private readonly ModPractice.PracticeSection section;
        private readonly IBeatmap playableBeatmap;
        private readonly Storyboard storyboard;
        private readonly double gameplayStartTime;
        private readonly double? overrideStartTime;

        private Track? track;
        private ITrackStore? store;
        private MasterGameplayClockContainer? clockContainer;

        public bool SuppressedIntro => overrideStartTime != null;

        private PracticeGameplaySession(
            ModPractice.PracticeSection section,
            IBeatmap playableBeatmap,
            Storyboard storyboard,
            double gameplayStartTime,
            double? overrideStartTime,
            Track track,
            ITrackStore? store)
        {
            this.section = section;
            this.playableBeatmap = playableBeatmap;
            this.storyboard = storyboard;
            this.gameplayStartTime = gameplayStartTime;
            this.overrideStartTime = overrideStartTime;
            this.track = track;
            this.store = store;
        }

        public static DecodedPcmAudio? PrepareAndClampLoops(WorkingBeatmap working, ModPractice practiceMod)
        {
            var pcm = PracticeAudioCache.GetOrDecode(working);

            if (pcm != null)
            {
                var parts = practiceMod.GetParts();

                if (parts.Count > 0)
                {
                    var clamped = ModPractice.ClampPartsToWavCap(
                        pcm.DurationMs,
                        parts,
                        practiceMod.PlayGaps.Value,
                        practiceMod.ContinueAfterLoop.Value,
                        pcm.ByteRate);
                    practiceMod.SetParts(clamped);
                }
            }

            return pcm;
        }

        public static double ResolveStarRating(
            BeatmapDifficultyCache? difficultyCache,
            WorkingBeatmap working,
            Ruleset ruleset,
            IReadOnlyList<Mod> gameplayMods,
            CancellationToken cancellationToken)
        {
            if (difficultyCache != null)
            {
                var cached = difficultyCache.GetDifficultyAsync(working.BeatmapInfo, ruleset.RulesetInfo, gameplayMods, cancellationToken)
                                            .GetAwaiter()
                                            .GetResult();

                cancellationToken.ThrowIfCancellationRequested();

                if (cached is StarDifficulty difficulty && double.IsFinite(difficulty.Stars) && difficulty.Stars > 0)
                    return difficulty.Stars;
            }

            cancellationToken.ThrowIfCancellationRequested();

            var computed = ruleset.CreateDifficultyCalculator(working).Calculate(gameplayMods, cancellationToken);
            return double.IsFinite(computed.StarRating) && computed.StarRating > 0 ? computed.StarRating : 0;
        }

        public static PracticeGameplaySession Create(
            WorkingBeatmap working,
            IBeatmap playableBeatmap,
            Storyboard storyboard,
            double gameplayStartTime,
            ModPractice.PracticeSection section,
            DecodedPcmAudio? pcm,
            AudioManager? audio)
        {
            double fallbackLength = Math.Max(playableBeatmap.GetLastObjectTime() + 2000, working.Track.Length + section.ExtraDuration);
            var (pTrack, pStore) = PracticeAudioCache.CreatePracticeTrack(pcm, section, audio, fallbackLength, working.Beatmap.ControlPointInfo);

            double? overrideStart = !section.PlayIntro && gameplayStartTime - MasterGameplayClockContainer.MINIMUM_SKIP_TIME > 0
                ? gameplayStartTime - MasterGameplayClockContainer.MINIMUM_SKIP_TIME
                : null;

            return new PracticeGameplaySession(section, playableBeatmap, storyboard, gameplayStartTime, overrideStart, pTrack, pStore);
        }

        public MasterGameplayClockContainer CreateClockContainer(bool shouldValidatePlaybackRate = false)
            => clockContainer = new MasterGameplayClockContainer(track!, playableBeatmap, storyboard, gameplayStartTime, overrideStartTime)
            {
                ShouldValidatePlaybackRate = shouldValidatePlaybackRate,
            };

        public void OnSuspending(MusicController musicController, double practiceTime)
        {
            musicController.ResetTrackAdjustments();

            double originalTime = ModPractice.MapPracticeTimeToOriginal(practiceTime, section);
            double trackLength = musicController.CurrentTrack.Length;
            bool hasLength = double.IsFinite(trackLength) && trackLength > 0;

            if (hasLength)
                originalTime = Math.Clamp(originalTime, 0, trackLength);

            // Queue the original track's seek and start on the audio thread first, then stop the looped track.
            // Both calls are processed in order there, so the slow seek (compressed tracks) no longer blocks the update thread
            // while the looped track is already silent, and the loop only goes quiet once the original is about to start.
            musicController.CurrentTrack.SeekAsync(originalTime);

            if (!hasLength || originalTime < trackLength)
                musicController.Play();

            detachTrack();

            // Bind after detachTrack(): StopUsingBeatmapClock() calls addAdjustmentsToTrack() -> musicController.ResetTrackAdjustments(),
            // which would wipe adjustments bound before it.
            if (clockContainer != null)
            {
                unbindHandoffTrack();
                handoffTrack = musicController.CurrentTrack;
                handoffTrack.BindAdjustments(clockContainer.AdjustmentsFromMods);
            }

            // Disposing the looped track and its store is not needed for the switch, so keep it out of this frame.
            if (pendingTrack != null || pendingStore != null)
                Scheduler.AddDelayed(disposePending, 1000);
        }

        public void OnExiting(bool isRestarting)
        {
            ReleaseTrack();

            if (!isRestarting)
                PracticeAudioCache.Clear();
        }

        public void ReleaseTrack()
        {
            unbindHandoffTrack();
            detachTrack();
            disposePending();
        }

        private IAdjustableAudioComponent? handoffTrack;
        private Track? pendingTrack;
        private ITrackStore? pendingStore;

        private void unbindHandoffTrack()
        {
            if (handoffTrack == null)
                return;

            if (clockContainer != null)
                handoffTrack.UnbindAdjustments(clockContainer.AdjustmentsFromMods);

            handoffTrack = null;
        }

        private void detachTrack()
        {
            if (track == null && store == null)
                return;

            if (clockContainer is { IsLoaded: true } && ReferenceEquals(clockContainer.Track, track))
                clockContainer.StopUsingBeatmapClock();

            track?.Stop();

            pendingTrack = track;
            pendingStore = store;
            track = null;
            store = null;
        }

        private void disposePending()
        {
            pendingTrack?.Dispose();
            pendingTrack = null;

            pendingStore?.Dispose();
            pendingStore = null;
        }

        protected override void Dispose(bool isDisposing)
        {
            ReleaseTrack();
            base.Dispose(isDisposing);
        }
    }
}
