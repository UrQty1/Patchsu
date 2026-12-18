//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Containers;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Online.API;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Scoring;
using osu.Game.Utils;

namespace osu.Game.Practice
{
    public partial class PracticeSetupOverlay
    {
        private void onSelectedModsChanged(ValueChangedEvent<IReadOnlyList<Mod>> e)
        {
            if (State.Value != Visibility.Visible || sourceBeatmap == null)
            {
                modsDirtyWhileHidden = true;
                modSettingChangeTracker?.Dispose();
                modSettingChangeTracker = null;
                return;
            }

            rebindModSettingChangeTracker(e.NewValue);
            onModsOrSettingsChanged();
        }

        private void rebindModSettingChangeTracker(IReadOnlyList<Mod>? mods)
        {
            modSettingChangeTracker?.Dispose();
            modSettingChangeTracker = mods != null && mods.Count > 0
                ? new ModSettingChangeTracker(mods)
                : null;

            if (modSettingChangeTracker != null)
            {
                modSettingChangeTracker.SettingChanged += mod =>
                {
                    if (State.Value != Visibility.Visible || sourceBeatmap == null)
                    {
                        modsDirtyWhileHidden = true;
                        return;
                    }

                    if (affectsDifficultyStrains(mod))
                        pendingStrainRecalc = true;

                    if (affectsStarRating(mod))
                        starRatingModRevision = getModSignatureId(selectedMods?.Value, affectsStarRating);

                    if (affectsPreviewBeatmap(mod))
                        previewModRevision = getModSignatureId(selectedMods?.Value, affectsPreviewBeatmap);

                    Scheduler.AddOnce(onModSettingChangedDeferred);
                };
            }
        }

        private void onModSettingChangedDeferred()
        {
            if (State.Value != Visibility.Visible || sourceBeatmap == null)
            {
                modsDirtyWhileHidden = true;
                return;
            }

            onModsOrSettingsChanged(settingsAlreadyClassified: true);
        }

        private void onModsOrSettingsChanged(bool settingsAlreadyClassified = false)
        {
            if (State.Value != Visibility.Visible || sourceBeatmap == null)
            {
                modsDirtyWhileHidden = true;
                return;
            }

            var currentMods = selectedMods?.Value;

            if (!settingsAlreadyClassified)
            {
                if (hasFilteredModDifference(lastObservedMods, currentMods, affectsDifficultyStrains))
                    pendingStrainRecalc = true;

                if (hasFilteredModDifference(lastObservedMods, currentMods, affectsStarRating))
                    starRatingModRevision = getModSignatureId(currentMods, affectsStarRating);

                if (hasFilteredModDifference(lastObservedMods, currentMods, affectsPreviewBeatmap))
                    previewModRevision = getModSignatureId(currentMods, affectsPreviewBeatmap);

                lastObservedMods = snapshotNonPracticeModRefs(currentMods);
            }

            cachedActiveRate = getActiveRate();
            applyPreviewTrackAdjustments();
            refreshSummary(rebuildPreview: false);

            modChangeDebounce?.Cancel();
            modChangeDebounce = Scheduler.AddDelayed(rebuildForModChange, mod_change_debounce_ms);
        }

        private static Mod[] snapshotNonPracticeModRefs(IReadOnlyList<Mod>? mods)
        {
            if (mods == null || mods.Count == 0)
                return Array.Empty<Mod>();

            var list = new List<Mod>(mods.Count);

            for (int i = 0; i < mods.Count; i++)
            {
                if (mods[i] != null && mods[i] is not ModPractice)
                    list.Add(mods[i]);
            }

            return list.Count > 0 ? list.ToArray() : Array.Empty<Mod>();
        }

        private static bool affectsDifficultyStrains(Mod mod)
        {
            if (mod is ModPractice)
                return false;

            if (mod is IApplicableToBeatmapConverter or IApplicableAfterBeatmapConversion or IApplicableToDifficulty or IApplicableToHitObject or IApplicableToBeatmapProcessor or IApplicableToRate)
                return true;

            if (mod is IApplicableToBeatmap && mod is not (ModWithVisibilityAdjustment or ModSynesthesia or ModNoScope))
                return true;

            return false;
        }

        private static bool affectsStarRating(Mod mod)
        {
            if (mod is ModPractice)
                return false;

            if (affectsDifficultyStrains(mod))
                return true;

            return mod is ModHidden or ModFlashlight or ModTouchDevice
                   || string.Equals(mod.Acronym, @"MF", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Cached preview builds hold converted beatmaps, so only mods that change the converted objects make them stale.</summary>
        private static bool affectsPreviewBeatmap(Mod mod)
            => IsPreviewMod(mod) && (classifyMod(mod) & (PreviewModImpact.Conversion | PreviewModImpact.BeatmapObjects)) != 0;

        /// <summary>
        /// The same mods (with the same settings) always get the same id, so the star rating, strain graph and preview build caches
        /// keyed by it hit again when a mod is toggled back.
        /// </summary>
        private int getModSignatureId(IReadOnlyList<Mod>? mods, Func<Mod, bool> filter)
        {
            var sb = modSignatureBuilder.Clear();

            if (mods != null)
            {
                foreach (var m in mods.Where(m => m != null && filter(m)).OrderBy(m => m.Acronym, StringComparer.Ordinal))
                {
                    sb.Append(m.Acronym).Append('{');

                    foreach (var setting in new APIMod(m).Settings.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                        sb.Append(setting.Key).Append('=').Append(Convert.ToString(setting.Value, CultureInfo.InvariantCulture)).Append(';');

                    sb.Append('}');
                }
            }

            string signature = sb.ToString();

            if (!modSignatureIds.TryGetValue(signature, out int id))
                modSignatureIds[signature] = id = modSignatureIds.Count + 1;

            return id;
        }

        private static bool hasFilteredModDifference(IReadOnlyList<Mod>? previous, IReadOnlyList<Mod>? current, Func<Mod, bool> predicate)
        {
            if (previous != null)
            {
                for (int i = 0; i < previous.Count; i++)
                {
                    var m = previous[i];
                    if (m != null && predicate(m) && !containsEqualMod(current, m))
                        return true;
                }
            }

            if (current != null)
            {
                for (int i = 0; i < current.Count; i++)
                {
                    var m = current[i];
                    if (m != null && predicate(m) && !containsEqualMod(previous, m))
                        return true;
                }
            }

            return false;
        }

        private bool isUsingOriginalPreviewSlot() => isPreviewingGap || currentPreviewUsesOriginalSlot;

        private PracticePreviewPlayfield.PreviewSlot getDesiredPreviewSlot()
            => isUsingOriginalPreviewSlot()
                ? PracticePreviewPlayfield.PreviewSlot.Original
                : PracticePreviewPlayfield.PreviewSlot.Main;

        private Track? getActivePreviewTrack() => isUsingOriginalPreviewSlot() ? originalPreviewTrack : previewTrack;

        private ITrackStore? getActivePreviewTrackStore() => isUsingOriginalPreviewSlot() ? originalPreviewTrackStore : previewTrackStore;

        private bool tryFindDisabledGap(double mapTimeMs, out double gapEndMs)
        {
            gapEndMs = 0;

            if (previewRepeat.Value || playGaps.Value || parts.Count < 2 || !double.IsFinite(mapTimeMs))
                return false;

            for (int i = 0; i < parts.Count - 1; i++)
            {
                double partEnd = parts[i].EndTime;
                double nextStart = parts[i + 1].StartTime;

                if (nextStart <= partEnd + ModPractice.BOUNDARY_EPSILON_MS)
                    continue;

                if (mapTimeMs > partEnd + 0.5 && mapTimeMs < nextStart - 0.5)
                {
                    gapEndMs = nextStart;
                    return true;
                }
            }

            return false;
        }

        private double getCurrentMapTimeMs()
        {
            if (isPreviewingGap)
                return double.IsFinite(previewTimeMs) ? Math.Clamp(previewTimeMs, 0, mapLengthMs) : 0;

            return getMappedTimelineTime(previewTimeMs);
        }

        internal void SeekPreviewTo(double previewClockTimeMs)
        {
            if (sourceBeatmap == null || !double.IsFinite(previewClockTimeMs))
                return;

            bool wasInGap = isPreviewingGap;
            isPreviewingGap = false;
            activeGapEndMs = 0;
            previewTimeMs = Math.Clamp(previewClockTimeMs, 0, getPreviewTransformedEndMs());

            if (wasInGap)
                handlePreviewSlotTransition(isSeek: true, forceScrubbing: false);
            else
                syncPlayfieldToCurrentTime(isSeek: true);

            updateClockAndPlayheadDisplay(forceClockUpdate: true);

            if (previewPlaying && !isScrubbing)
                startOrSeekActiveAudioTrack();
        }

        private void setPlayheadToMapTime(
            double mapTimeMs,
            bool atSeam,
            bool syncPlayfield,
            bool isSeek,
            bool forceScrubbing = false,
            bool seekAudioIfPlaying = false)
        {
            double clamped = double.IsFinite(mapTimeMs) ? Math.Clamp(mapTimeMs, 0, mapLengthMs) : 0;
            bool wasInGap = isPreviewingGap;

            if (!atSeam && tryFindDisabledGap(clamped, out double gapEndMs))
            {
                isPreviewingGap = true;
                activeGapEndMs = gapEndMs;
                previewTimeMs = clamped;
            }
            else
            {
                isPreviewingGap = false;
                activeGapEndMs = 0;
                previewTimeMs = atSeam ? mapToPreviewTimeAtActiveEndSeam(clamped) : MapToPreviewTime(clamped);
            }

            if (wasInGap != isPreviewingGap)
                handlePreviewSlotTransition(isSeek: isSeek, forceScrubbing: forceScrubbing);
            else if (syncPlayfield)
                syncPlayfieldToCurrentTime(isSeek: isSeek, forceScrubbing: forceScrubbing);

            if (seekAudioIfPlaying && previewPlaying && !isScrubbing && !forceScrubbing)
                startOrSeekActiveAudioTrack();
        }

        private void handlePreviewSlotTransition(bool isSeek, bool forceScrubbing)
        {
            if (isUsingOriginalPreviewSlot())
                previewTrack?.Stop();
            else
                originalPreviewTrack?.Stop();

            activateDesiredPreviewSlot(isSeek: isSeek, forceScrubbing: forceScrubbing);
        }

        private void activateDesiredPreviewSlot(bool isSeek, bool forceScrubbing = false)
        {
            bool scrubbing = isScrubbing || isKeyScrubbing || forceScrubbing;
            bool playing = previewPlaying && !scrubbing;
            var desired = getDesiredPreviewSlot();

            if (previewPlayfield.TryActivateSlot(desired, getPlayfieldClockTime(), isPlaying: playing, isScrubbing: scrubbing, isSeek: isSeek, playbackRate: cachedActiveRate))
                return;

            if (desired == PracticePreviewPlayfield.PreviewSlot.Original)
            {
                if (!originalBuildPending)
                    rebuildOriginalPreviewRuleset();
            }
            else if (!previewBuildPending)
            {
                rebuildMainPreviewRuleset();
            }
        }

        private bool anyPartHasEndSkip()
        {
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i].EndSkip > 0)
                    return true;
            }

            return false;
        }

        internal static int ComputePreviewLoopCount(double s, double e, double totalLen, bool cycle = false)
        {
            double len = Math.Max(MIN_SECTION_MS, e - s);
            int desired = (int)Math.Ceiling(preview_target_forward_duration_ms / len);
            int wavCap = ModPractice.ComputeMaxLoopsForWavCap(totalLen, s, e, continueAfterLoop: true, ModPractice.DEFAULT_WAV_CAP_BYTE_RATE);
            int limit = Math.Clamp(wavCap, preview_min_loops, preview_max_loops);
            // The preview wraps from the last copy to the first. Match their orientations.
            if (cycle && limit >= 5)
                return Math.Clamp((desired + 2) / 4, 1, (limit - 1) / 4) * 4 + 1;

            return Math.Clamp(desired, preview_min_loops, limit);
        }

        private void updatePreviewState()
        {
            if (parts.Count == 0 || sourceBeatmap == null)
            {
                previewLoopCount = 1;
                hasCurrentPreviewSection = false;
                currentPreviewUsesOriginalSlot = false;
                return;
            }

            bool repeat = previewRepeat.Value;
            previewPartsBuffer.Clear();

            if (repeat)
            {
                previewLoopCount = ComputePreviewLoopCount(startTimeMs, endTimeMs, mapLengthMs, parts[activePartIndex].Mirror == ModPractice.MirrorMode.Cycle);
                previewPartsBuffer.Add(parts[activePartIndex] with { LoopCount = previewLoopCount });
                currentPreviewSection = new ModPractice.PracticeSection(
                    previewPartsBuffer,
                    playIntro: true,
                    playGaps: true,
                    continueAfterLoop: true,
                    introObjectCount: 0,
                    partObjectCounts: Array.Empty<int>(),
                    gapObjectCounts: Array.Empty<int>(),
                    outroObjectCount: 0,
                    clippedObjectCount: 0);
                currentPreviewUsesOriginalSlot = false;
            }
            else if ((!playGaps.Value && parts.Count >= 2) || anyPartHasEndSkip())
            {
                previewLoopCount = 1;
                bool previewGaps = playGaps.Value || parts.Count < 2;

                // Build the real practice run (1 loop per part) so jumps show incoming approach circles, crossfaded seams
                // play identically to gameplay and end-skipped objects are gone. Disabled gaps use the lazy original-map slot.
                // With gaps played and no end skip the run equals the original map, so that slot is used instead (below).
                for (int i = 0; i < parts.Count; i++)
                    previewPartsBuffer.Add(parts[i] with { LoopCount = 1 });

                currentPreviewSection = new ModPractice.PracticeSection(
                    previewPartsBuffer,
                    playIntro: true,
                    playGaps: previewGaps,
                    continueAfterLoop: true,
                    introObjectCount: 0,
                    partObjectCounts: Array.Empty<int>(),
                    gapObjectCounts: Array.Empty<int>(),
                    outroObjectCount: 0,
                    clippedObjectCount: 0);
                currentPreviewUsesOriginalSlot = false;
            }
            else
            {
                previewLoopCount = 1;

                double fullStart = entireMapEndMs > entireMapStartMs + ModPractice.BOUNDARY_EPSILON_MS ? entireMapStartMs : parts[0].StartTime;
                double fullEnd = entireMapEndMs > entireMapStartMs + ModPractice.BOUNDARY_EPSILON_MS ? entireMapEndMs : parts[^1].EndTime;
                previewPartsBuffer.Add(new ModPractice.PracticePart(fullStart, fullEnd, 1));

                currentPreviewSection = new ModPractice.PracticeSection(
                    previewPartsBuffer,
                    playIntro: true,
                    playGaps: true,
                    continueAfterLoop: true,
                    introObjectCount: 0,
                    partObjectCounts: Array.Empty<int>(),
                    gapObjectCounts: Array.Empty<int>(),
                    outroObjectCount: 0,
                    clippedObjectCount: 0);
                currentPreviewUsesOriginalSlot = true;
            }

            currentPreviewSectionIsRepeat = repeat;
            hasCurrentPreviewSection = true;
        }

        private double getPreviewTransformedEndMs()
            => hasCurrentPreviewSection ? Math.Max(0, mapLengthMs + currentPreviewSection.ExtraDuration) : mapLengthMs;

        internal double MapToPreviewTime(double mapTimeMs)
        {
            double clamped = double.IsFinite(mapTimeMs) ? Math.Clamp(mapTimeMs, 0, mapLengthMs) : 0;

            if (!hasCurrentPreviewSection)
                return clamped;

            if (currentPreviewSectionIsRepeat && currentPreviewSection.Parts.Count > 0)
            {
                var p = currentPreviewSection.Parts[0];
                return mapToPreviewTimeForRange(clamped, p.StartTime, p.EndTime, mapLengthMs, p.LoopCount);
            }

            return ModPractice.MapOriginalTimeToPractice(clamped, currentPreviewSection);
        }

        internal double GetMappedTimelineTime(double previewClockMs) => getMappedTimelineTime(previewClockMs);

        private double getMappedTimelineTime(double previewClockMs)
        {
            if (!hasCurrentPreviewSection)
                return double.IsFinite(previewClockMs) ? Math.Clamp(previewClockMs, 0, mapLengthMs) : 0;

            if (currentPreviewSectionIsRepeat && currentPreviewSection.Parts.Count > 0)
            {
                var p = currentPreviewSection.Parts[0];
                return previewToMapTimeForRange(previewClockMs, p.StartTime, p.EndTime, mapLengthMs, p.LoopCount);
            }

            return Math.Clamp(ModPractice.MapPracticeTimeToOriginal(previewClockMs, currentPreviewSection), 0, mapLengthMs);
        }

        private double mapToPreviewTimeAtActiveEndSeam(double clampedMapTimeMs)
        {
            if (!hasCurrentPreviewSection)
                return clampedMapTimeMs;

            if (currentPreviewSectionIsRepeat)
                return clampedMapTimeMs;

            return MapToPreviewTime(clampedMapTimeMs);
        }

        internal int PreviewTrackRebuildCount { get; private set; }

        private static bool previewTimeMapsEqual(in ModPractice.PracticeSection a, in ModPractice.PracticeSection b)
        {
            if (a.PlayGaps != b.PlayGaps || a.Parts.Count != b.Parts.Count)
                return false;

            for (int i = 0; i < a.Parts.Count; i++)
            {
                var pa = a.Parts[i];
                var pb = b.Parts[i];

                if (pa.StartTime != pb.StartTime
                    || pa.EndTime != pb.EndTime
                    || pa.LoopCount != pb.LoopCount)
                    return false;
            }

            return true;
        }

        private static bool previewAudioEqual(in ModPractice.PracticeSection a, in ModPractice.PracticeSection b)
        {
            if (!previewTimeMapsEqual(a, b))
                return false;

            for (int i = 0; i < a.Parts.Count; i++)
            {
                if (a.Parts[i].FadeIn != b.Parts[i].FadeIn)
                    return false;
            }

            return true;
        }

        private static bool previewSectionsEqual(in ModPractice.PracticeSection a, in ModPractice.PracticeSection b)
        {
            if (!previewAudioEqual(a, b))
                return false;

            for (int i = 0; i < a.Parts.Count; i++)
            {
                var pa = a.Parts[i];
                var pb = b.Parts[i];

                if (pa.EndSkip != pb.EndSkip
                    || pa.Mirror != pb.Mirror
                    || pa.BlendSeam != pb.BlendSeam
                    || (pa.BlendSeam && (pa.SmoothingStrength != pb.SmoothingStrength || pa.AdjustObjects != pb.AdjustObjects)))
                    return false;
            }

            return true;
        }

        private static double mapToPreviewTimeForRange(double mapTimeMs, double s, double e, double totalLen, int loops)
        {
            double t = double.IsFinite(mapTimeMs) ? Math.Clamp(mapTimeMs, 0, totalLen) : 0;
            double len = Math.Max(0, e - s);
            double extraDuration = (Math.Max(1, loops) - 1) * len;

            if (t < s)
                return t;

            if (t < e)
                return t;

            return t + extraDuration;
        }

        private static double previewToMapTimeForRange(double previewClockMs, double s, double e, double totalLen, int loops)
        {
            if (!double.IsFinite(previewClockMs))
                return 0;

            double len = Math.Max(0, e - s);
            double extraDuration = (Math.Max(1, loops) - 1) * len;

            if (previewClockMs < s)
                return Math.Clamp(previewClockMs, 0, totalLen);

            if (previewClockMs <= e)
                return Math.Clamp(previewClockMs, 0, totalLen);

            if (len > 0 && previewClockMs < e + extraDuration)
            {
                double intoExtra = (previewClockMs - e) % len;
                if (intoExtra < 0)
                    intoExtra += len;

                return Math.Clamp(s + intoExtra, 0, totalLen);
            }

            return Math.Clamp(previewClockMs - extraDuration, 0, totalLen);
        }

        private double getPlayfieldClockTime()
        {
            if (isUsingOriginalPreviewSlot())
                return getCurrentMapTimeMs();

            if (!hasBuiltPreviewSection)
                return previewTimeMs;

            return getPlayfieldClockTimeForSection(builtPreviewSection);
        }

        private double getPlayfieldClockTimeForSection(in ModPractice.PracticeSection targetSection)
        {
            if (!isPreviewingGap && (!hasCurrentPreviewSection || previewTimeMapsEqual(targetSection, currentPreviewSection)))
                return previewTimeMs;

            // While dragging a range edge, previewing a gap, or awaiting async rebuild, map current timeline time into the target ruleset's section.
            double mapTime = getCurrentMapTimeMs();
            return ModPractice.MapOriginalTimeToPractice(mapTime, targetSection);
        }

        private void syncPlayfieldToCurrentTime(bool isSeek, bool forceScrubbing = false)
        {
            bool scrubbing = isScrubbing || isKeyScrubbing || forceScrubbing;
            bool playing = previewPlaying && !scrubbing;
            previewPlayfield.SyncTime(getPlayfieldClockTime(), isPlaying: playing, isScrubbing: scrubbing, isSeek: isSeek, playbackRate: cachedActiveRate);
        }

        private void resetPreviewToStart()
        {
            setPlayheadToMapTime(startTimeMs, atSeam: false, syncPlayfield: true, isSeek: true);
            lastClockMs = int.MinValue;
            lastClockTextUpdateTime = double.NegativeInfinity;
            lastClockPercent = int.MinValue;
            lastPlayheadMs = double.NaN;
            updateClockAndPlayheadDisplay(forceClockUpdate: true);
        }

        private void movePlayheadToEdge(double edgeMs, bool atSeam, bool syncPlayfield, bool forceScrubbing = false)
        {
            setPlayheadToMapTime(
                edgeMs,
                atSeam: atSeam,
                syncPlayfield: syncPlayfield,
                isSeek: !forceScrubbing,
                forceScrubbing: forceScrubbing,
                seekAudioIfPlaying: true);

            updateClockAndPlayheadDisplay(forceClockUpdate: !forceScrubbing);
        }

        private void nudgePlayheadByBeat(int direction)
        {
            if (sourceBeatmap == null)
                return;

            double currentMapTime = getPlayheadNudgeOrigin();
            double beatLength = sourceBeatmap.ControlPointInfo.TimingPointAt(currentMapTime).BeatLength;
            if (!double.IsFinite(beatLength) || beatLength <= 0)
                beatLength = 500;

            seekPlayheadToMapTime(Math.Clamp(currentMapTime + direction * beatLength, 0, mapLengthMs));
        }

        private void nudgePlayheadByHitObject(int direction)
        {
            if (sourceBeatmap == null || hitObjectStartTimes.Count == 0)
                return;

            if (tryFindAdjacentTime(hitObjectStartTimes, getPlayheadNudgeOrigin(), direction, 0, mapLengthMs, out double target))
                seekPlayheadToMapTime(target);
        }

        /// <summary>
        /// Steps to the next edge of the visible difficulty bars, the same grid that Shift-dragging on the timeline snaps to.
        /// </summary>
        private void nudgePlayheadByDifficultyBar(int direction)
        {
            if (sourceBeatmap == null)
                return;

            double viewStart = timeline.ViewStartMs;
            double step = (timeline.ViewEndMs - viewStart) / timeline.DifficultyBarCount;
            if (!double.IsFinite(step) || step <= 0)
                return;

            // Half a millisecond of slack so standing on an edge moves to the next one instead of the same one.
            double index = (getPlayheadNudgeOrigin() - viewStart) / step;
            double slack = 0.5 / step;
            double targetIndex = direction > 0 ? Math.Floor(index + slack) + 1 : Math.Ceiling(index - slack) - 1;

            seekPlayheadToMapTime(Math.Clamp(viewStart + targetIndex * step, 0, mapLengthMs));
        }

        /// <summary>
        /// While the preview plays, time moves on between key repeats, so stepping back from the current time would land on the same
        /// hit object or bar edge every repeat. Quick successive steps continue from the last step's target instead.
        /// </summary>
        private double getPlayheadNudgeOrigin()
        {
            if (previewPlaying && Time.Current - lastPlayheadNudgeClockTime < playhead_nudge_chain_ms)
                return lastPlayheadNudgeTargetMs;

            return getCurrentMapTimeMs();
        }

        private void seekPlayheadToMapTime(double mapTimeMs)
        {
            lastPlayheadNudgeTargetMs = mapTimeMs;
            lastPlayheadNudgeClockTime = Time.Current;

            setPlayheadToMapTime(mapTimeMs, atSeam: false, syncPlayfield: true, isSeek: true, seekAudioIfPlaying: true);
            updateClockAndPlayheadDisplay(forceClockUpdate: true);
        }

        private void togglePreviewPlayback()
        {
            if (sourceBeatmap == null)
                return;

            if (previewPlaying)
                stopPreviewPlayback();
            else
                startPreviewPlayback();
        }

        private void startPreviewPlayback()
        {
            captureInitialMusicState();

            if (!isPreviewingGap)
            {
                double transformedEnd = getPreviewTransformedEndMs();
                if (previewTimeMs >= transformedEnd - 1 && parts.Count > 0)
                {
                    double restartTarget = previewRepeat.Value ? startTimeMs : parts[0].StartTime;
                    previewTimeMs = MapToPreviewTime(restartTarget);
                }
            }

            if (musicController != null && musicController.IsPlaying)
            {
                musicTouched = true;
                musicController.Stop();
            }

            previewPlaying = true;
            previewStartedInPopup = true;
            playPauseButton.Icon = pause_icon;
            syncPlayfieldToCurrentTime(isSeek: false);

            if (!isScrubbing)
                startOrSeekActiveAudioTrack();
        }

        private void startOrSeekActiveAudioTrack()
        {
            if (isUsingOriginalPreviewSlot())
            {
                previewTrack?.Stop();

                if (originalPreviewTrack != null && originalPreviewTrackValid)
                {
                    seekOriginalPreviewAudio(previewTimeMs);
                    if (!originalPreviewTrack.IsRunning)
                        originalPreviewTrack.Start();
                }
                else if (!(originalBuildPending && pendingOriginalBuildIncludesTrack))
                {
                    ensureOriginalPreviewTrackAsync();
                }

                // Pre-warm the practice run track while playing inside a disabled gap so audio handover at the next part is immediate.
                if (isPreviewingGap
                    && !(previewTrack != null && previewTrackRangeValid)
                    && !(previewBuildPending && pendingBuildIncludesTrack)
                    && (hasBuiltPreviewSection || hasCurrentPreviewSection))
                {
                    ensurePreviewTrackAsync();
                }
            }
            else
            {
                originalPreviewTrack?.Stop();

                if (previewTrack != null && previewTrackRangeValid)
                {
                    seekPreviewAudio(previewTimeMs);
                    if (!previewTrack.IsRunning)
                        previewTrack.Start();
                }
                else if (!(previewBuildPending && pendingBuildIncludesTrack))
                {
                    ensurePreviewTrackAsync();
                }
            }
        }

        private void ensurePreviewTrackAsync()
        {
            if (State.Value != Visibility.Visible || workingBeatmap == null || sourceBeatmap == null)
                return;

            cancelPreviewTrackBuild();

            if (!hasBuiltPreviewSection && !hasCurrentPreviewSection)
                return;

            var sourceSection = hasBuiltPreviewSection ? builtPreviewSection : currentPreviewSection;
            if (sourceSection.Parts.Count == 0)
                return;

            var previewSection = analyzePartsFast(sourceSection.Parts, includeIntro: true, playGaps: sourceSection.PlayGaps, includeOutro: true);
            if (previewSection.LoopObjectCount <= 0)
                return;

            var cts = new CancellationTokenSource();
            previewTrackCts = cts;
            int generation = previewTrackGeneration;
            var token = cts.Token;

            var wb = workingBeatmap;
            var audio = audioManager;
            double transformedEnd = Math.Max(0, mapLengthMs + previewSection.ExtraDuration);
            double fallbackLength = Math.Max(1000, transformedEnd + 1000);

            Task.Run(() =>
            {
                Track? builtTrack = null;
                ITrackStore? builtTrackStore = null;

                try
                {
                    token.ThrowIfCancellationRequested();
                    var pcm = PracticeAudioCache.GetOrDecode(wb);
                    token.ThrowIfCancellationRequested();
                    (builtTrack, builtTrackStore) = PracticeAudioCache.CreatePracticeTrack(pcm, previewSection, audio, fallbackLength, wb.Beatmap.ControlPointInfo);
                    token.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException)
                {
                    builtTrack?.Dispose();
                    builtTrackStore?.Dispose();
                    return;
                }
                catch (Exception ex)
                {
                    builtTrack?.Dispose();
                    builtTrackStore?.Dispose();
                    Logger.Error(ex, @"Failed to prepare Practice setup preview track.");
                    return;
                }

                if (IsDisposed)
                {
                    builtTrack?.Dispose();
                    builtTrackStore?.Dispose();
                    return;
                }

                Schedule(() =>
                {
                    if (token.IsCancellationRequested || generation != previewTrackGeneration || State.Value != Visibility.Visible || workingBeatmap != wb)
                    {
                        builtTrack?.Dispose();
                        builtTrackStore?.Dispose();
                        return;
                    }

                    disposePreviewTrack();
                    previewTrack = builtTrack;
                    previewTrackStore = builtTrackStore;
                    previewTrackRangeValid = true;
                    PreviewTrackRebuildCount++;
                    previewTrack?.BindAdjustments(previewModAdjustments);

                    if (previewPlaying && !isScrubbing && !isUsingOriginalPreviewSlot() && previewTrack != null)
                    {
                        seekPreviewAudio(previewTimeMs);
                        previewTrack.Start();
                    }
                });
            }, token);
        }

        private void ensureOriginalPreviewTrackAsync()
        {
            if (State.Value != Visibility.Visible || workingBeatmap == null || sourceBeatmap == null)
                return;

            cancelOriginalPreviewTrackBuild();

            var cts = new CancellationTokenSource();
            originalTrackCts = cts;
            int generation = originalTrackGeneration;
            var token = cts.Token;

            var wb = workingBeatmap;
            var audio = audioManager;
            double fallbackLength = Math.Max(1000, mapLengthMs + 1000);

            Task.Run(() =>
            {
                Track? builtTrack = null;
                ITrackStore? builtTrackStore = null;

                try
                {
                    token.ThrowIfCancellationRequested();
                    var pcm = PracticeAudioCache.GetOrDecode(wb);
                    token.ThrowIfCancellationRequested();
                    (builtTrack, builtTrackStore) = PracticeAudioCache.CreatePracticeTrack(pcm, default, audio, fallbackLength);
                    token.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException)
                {
                    builtTrack?.Dispose();
                    builtTrackStore?.Dispose();
                    return;
                }
                catch (Exception ex)
                {
                    builtTrack?.Dispose();
                    builtTrackStore?.Dispose();
                    Logger.Error(ex, @"Failed to prepare Practice setup original preview track.");
                    return;
                }

                if (IsDisposed)
                {
                    builtTrack?.Dispose();
                    builtTrackStore?.Dispose();
                    return;
                }

                Schedule(() =>
                {
                    if (token.IsCancellationRequested || generation != originalTrackGeneration || State.Value != Visibility.Visible || workingBeatmap != wb)
                    {
                        builtTrack?.Dispose();
                        builtTrackStore?.Dispose();
                        return;
                    }

                    disposeOriginalPreviewTrack();
                    originalPreviewTrack = builtTrack;
                    originalPreviewTrackStore = builtTrackStore;
                    originalPreviewTrackValid = true;
                    originalPreviewTrack?.BindAdjustments(previewModAdjustments);

                    if (previewPlaying && !isScrubbing && isUsingOriginalPreviewSlot() && originalPreviewTrack != null)
                    {
                        seekOriginalPreviewAudio(previewTimeMs);
                        originalPreviewTrack.Start();
                    }
                });
            }, token);
        }

        private void cancelPreviewTrackBuild()
        {
            previewTrackGeneration++;

            if (previewTrackCts != null)
            {
                previewTrackCts.Cancel();
                previewTrackCts = null;
            }
        }

        private void cancelOriginalPreviewTrackBuild()
        {
            originalTrackGeneration++;

            if (originalTrackCts != null)
            {
                originalTrackCts.Cancel();
                originalTrackCts = null;
            }
        }

        public void PausePreview()
        {
            if (!IsLoaded)
                return;

            if (!previewPlaying)
                return;

            stopPreviewPlayback();

            // Song select is covered by another screen: keep the music going from the popup's playhead.
            if (previewStartedInPopup)
            {
                resumeSongSelectMusicAtPlayhead();
                previewStartedInPopup = false;
            }
        }

        private void stopPreviewPlayback()
        {
            previewPlaying = false;
            playPauseButton.Icon = play_icon;
            previewTrack?.Stop();
            originalPreviewTrack?.Stop();
            syncPlayfieldToCurrentTime(isSeek: false);
        }

        private void captureInitialMusicState()
        {
            if (musicStateCaptured || musicController == null)
                return;

            musicWasPlaying = musicController.IsPlaying;
            musicStateCaptured = true;
        }

        private void resumeSongSelectMusicAtPlayhead()
        {
            musicStateCaptured = false;
            musicTouched = false;

            if (musicController == null || sourceBeatmap == null)
                return;

            double originalTime = getCurrentMapTimeMs();
            double trackLength = musicController.CurrentTrack.Length;
            bool hasLength = double.IsFinite(trackLength) && trackLength > 0;

            if (hasLength)
                originalTime = Math.Clamp(originalTime, 0, trackLength);

            musicController.CurrentTrack.Seek(originalTime);

            if (!hasLength || originalTime < trackLength)
                musicController.Play();
        }

        private void restoreMusicState()
        {
            if (musicController == null || !musicStateCaptured)
                return;

            if (musicWasPlaying)
            {
                if (!musicController.IsPlaying)
                    musicController.Play();
            }
            else
            {
                if (musicController.IsPlaying)
                    musicController.Stop();
            }
        }

        private void seekActivePreviewAudio(double timeMs)
        {
            if (isUsingOriginalPreviewSlot())
                seekOriginalPreviewAudio(timeMs);
            else
                seekPreviewAudio(timeMs);
        }

        private void seekPreviewAudio(double transformedTimeMs)
        {
            if (previewTrack == null || !double.IsFinite(transformedTimeMs))
                return;

            double trackLen = previewTrack.Length;
            double clamped = double.IsFinite(trackLen) && trackLen > 0
                ? Math.Clamp(transformedTimeMs, 0, trackLen)
                : Math.Max(0, transformedTimeMs);

            lastAudioSeekClockTime = Time.Current;
            // A sync seek waits ~16 ms for the audio thread; the drift check above already ignores the track for seek_suppress_ms.
            previewTrack.SeekAsync(clamped);
        }

        private void seekOriginalPreviewAudio(double originalTimeMs)
        {
            if (originalPreviewTrack == null || !double.IsFinite(originalTimeMs))
                return;

            double trackLen = originalPreviewTrack.Length;
            double clamped = double.IsFinite(trackLen) && trackLen > 0
                ? Math.Clamp(originalTimeMs, 0, trackLen)
                : Math.Max(0, originalTimeMs);

            lastOriginalAudioSeekClockTime = Time.Current;
            originalPreviewTrack.SeekAsync(clamped);
        }

        private void disposePreviewTrack()
        {
            previewTrackRangeValid = false;
            lastAudioSeekClockTime = double.NegativeInfinity;

            if (previewTrack != null)
            {
                previewTrack.Stop();
                previewTrack.UnbindAdjustments(previewModAdjustments);
                previewTrack.Dispose();
                previewTrack = null;
            }

            if (previewTrackStore != null)
            {
                previewTrackStore.Dispose();
                previewTrackStore = null;
            }
        }

        private void disposeOriginalPreviewTrack()
        {
            originalPreviewTrackValid = false;
            lastOriginalAudioSeekClockTime = double.NegativeInfinity;

            if (originalPreviewTrack != null)
            {
                originalPreviewTrack.Stop();
                originalPreviewTrack.UnbindAdjustments(previewModAdjustments);
                originalPreviewTrack.Dispose();
                originalPreviewTrack = null;
            }

            if (originalPreviewTrackStore != null)
            {
                originalPreviewTrackStore.Dispose();
                originalPreviewTrackStore = null;
            }
        }

        private void cancelPreviewBuild()
        {
            previewBuildGeneration++;
            previewBuildPending = false;
            pendingBuildIncludesTrack = false;

            if (previewBuildCts != null)
            {
                previewBuildCts.Cancel();
                previewBuildCts = null;
            }
        }

        private void cancelOriginalPreviewBuild()
        {
            originalBuildGeneration++;
            originalBuildPending = false;
            pendingOriginalBuildIncludesTrack = false;

            if (originalBuildCts != null)
            {
                originalBuildCts.Cancel();
                originalBuildCts = null;
            }
        }

        private void invalidateMainPreviewSlot()
        {
            cancelPreviewBuild();
            previewPlayfield.ClearSlot(PracticePreviewPlayfield.PreviewSlot.Main);
            hasBuiltPreviewSection = false;
            builtPreviewBeatmap = null;
            builtAutoplayScore = null;
            builtPreviewMods = null;
        }

        private void invalidateOriginalPreviewSlot()
        {
            cancelOriginalPreviewBuild();
            previewPlayfield.ClearSlot(PracticePreviewPlayfield.PreviewSlot.Original);
            hasBuiltOriginalPreview = false;
            builtOriginalBeatmap = null;
            builtOriginalAutoplayScore = null;
            builtOriginalMods = null;
        }

        private void clearPreview()
        {
            disposePreviewTrack();
            disposeOriginalPreviewTrack();
            previewPlayfield.ClearRuleset();
            hasBuiltPreviewSection = false;
            builtPreviewBeatmap = null;
            builtAutoplayScore = null;
            builtPreviewMods = null;
            hasBuiltOriginalPreview = false;
            builtOriginalBeatmap = null;
            builtOriginalAutoplayScore = null;
            builtOriginalMods = null;
            previewBuildCache.Clear();
        }

        private void applyPreviewTrackAdjustments()
        {
            previewTrack?.UnbindAdjustments(previewModAdjustments);
            originalPreviewTrack?.UnbindAdjustments(previewModAdjustments);
            previewModAdjustments = new AudioAdjustments();

            var active = selectedMods?.Value;

            if (active != null)
            {
                for (int i = 0; i < active.Count; i++)
                {
                    if (IsPreviewMod(active[i]) && active[i] is IApplicableToTrack)
                        ((IApplicableToTrack)active[i].DeepClone()).ApplyToTrack(previewModAdjustments);
                }
            }

            previewTrack?.BindAdjustments(previewModAdjustments);
            originalPreviewTrack?.BindAdjustments(previewModAdjustments);
        }

        private void rebuildForModChange()
        {
            modChangeDebounce = null;

            if (State.Value != Visibility.Visible || sourceBeatmap == null)
                return;

            bool recalcStrains = pendingStrainRecalc;
            pendingStrainRecalc = false;

            if (isUsingOriginalPreviewSlot())
            {
                if (originalBuildPending && pendingOriginalMods != null && !needsPreviewRebuild(ClassifyModChange(pendingOriginalMods, selectedMods.Value)))
                {
                    // The build in flight (first open, section edit or track build) already has these mods.
                }
                else if (builtOriginalMods == null || builtOriginalBeatmap == null || !hasBuiltOriginalPreview || (originalBuildPending && pendingOriginalBuildIncludesTrack))
                {
                    invalidateMainPreviewSlot();
                    rebuildOriginalPreviewRuleset();
                    if (isPreviewingGap && !currentPreviewUsesOriginalSlot)
                        rebuildMainPreviewRuleset();
                }
                else if (!originalBuildPending || pendingOriginalMods == null || needsPreviewRebuild(ClassifyModChange(pendingOriginalMods, selectedMods.Value)))
                {
                    var impact = ClassifyModChange(builtOriginalMods, selectedMods.Value);

                    if (needsPreviewRebuild(impact) || (originalBuildPending && !pendingOriginalModOnly))
                    {
                        invalidateMainPreviewSlot();
                        rebuildOriginalPreviewRuleset(originalBuildPending && !pendingOriginalModOnly ? null : impact);
                        if (isPreviewingGap && !currentPreviewUsesOriginalSlot)
                            rebuildMainPreviewRuleset();
                    }
                    else if (originalBuildPending)
                    {
                        // Toggled back to the displayed mods while a mod-only build was in flight: drop it.
                        cancelOriginalPreviewBuild();
                    }
                }
            }
            else
            {
                if (previewBuildPending && pendingPreviewMods != null && !needsPreviewRebuild(ClassifyModChange(pendingPreviewMods, selectedMods.Value)))
                {
                    // The build in flight (first open, section edit or track build) already has these mods.
                }
                else if (builtPreviewMods == null || builtPreviewBeatmap == null || !hasBuiltPreviewSection || (previewBuildPending && pendingBuildIncludesTrack))
                {
                    invalidateOriginalPreviewSlot();
                    rebuildMainPreviewRuleset();
                }
                else if (!previewBuildPending || pendingPreviewMods == null || needsPreviewRebuild(ClassifyModChange(pendingPreviewMods, selectedMods.Value)))
                {
                    var impact = ClassifyModChange(builtPreviewMods, selectedMods.Value);

                    if (needsPreviewRebuild(impact) || (previewBuildPending && !pendingPreviewModOnly))
                    {
                        invalidateOriginalPreviewSlot();
                        // A section build in flight must restart as a section build, not as a mod swap of the old section.
                        rebuildMainPreviewRuleset(previewBuildPending && !pendingPreviewModOnly ? null : impact);
                    }
                    else if (previewBuildPending)
                    {
                        // Toggled back to the displayed mods while a mod-only build was in flight: drop it.
                        cancelPreviewBuild();
                    }
                }
            }

            // On a full unlooped map the strain pass also gives the star rating, so it may fill the pill first.
            if (recalcStrains)
                startDifficultyCalculation(clearExisting: false, applyResultToStarRating: true);
        }

        /// <summary>
        /// A rate-only change (DT/HT) needs no rebuild: the preview clock already follows the track rate, and the autoplay
        /// replay only differs in tiny details. The kept <see cref="builtPreviewMods"/> make the next real rebuild pick it up.
        /// </summary>
        private bool needsPreviewRebuild(PreviewModImpact impact)
        {
            // Other rulesets read rate mods into drawables (e.g. mania keeps its scroll speed with them).
            if (cachedRuleset?.RulesetInfo.OnlineID != 0)
                return impact != PreviewModImpact.None;

            return (impact & ~PreviewModImpact.Rate) != PreviewModImpact.None;
        }

        [Flags]
        internal enum PreviewModImpact
        {
            None = 0,

            /// <summary>The drawable ruleset needs the new mods (they change drawables, the playfield or samples).</summary>
            Ruleset = 1,

            /// <summary>Rate changed: the autoplay replay must be regenerated (osu! auto reads rate mods).</summary>
            Rate = 2,

            /// <summary>An <see cref="IApplicableToBeatmap"/> mod changed: re-convert, keep the replay if no object moved.</summary>
            BeatmapObjects = 4,

            /// <summary>Conversion or difficulty changed: re-convert and regenerate the replay.</summary>
            Conversion = 8,
        }

        /// <summary>
        /// Mods the preview applies. The preview is always autoplay, so automation mods (Relax, Autopilot, Spun Out, Autoplay, Cinema)
        /// only change input it doesn't have.
        /// </summary>
        internal static bool IsPreviewMod(Mod? m) => m != null && m.Type != ModType.Automation && m is not (ModPractice or ModTouchDevice);

        internal static PreviewModImpact ClassifyModChange(IReadOnlyList<Mod> oldMods, IReadOnlyList<Mod>? newMods)
        {
            var impact = PreviewModImpact.None;

            for (int i = 0; i < oldMods.Count; i++)
            {
                if (IsPreviewMod(oldMods[i]) && !containsEqualMod(newMods, oldMods[i]))
                    impact |= classifyMod(oldMods[i]);
            }

            if (newMods != null)
            {
                for (int i = 0; i < newMods.Count; i++)
                {
                    if (IsPreviewMod(newMods[i]) && !containsEqualMod(oldMods, newMods[i]))
                        impact |= classifyMod(newMods[i]);
                }
            }

            return impact;
        }

        private static PreviewModImpact classifyMod(Mod mod)
        {
            if (mod is IApplicableToBeatmapConverter or IApplicableAfterBeatmapConversion or IApplicableToDifficulty or IApplicableToHitObject or IApplicableToBeatmapProcessor)
                return PreviewModImpact.Conversion;

            // Mods that only touch scoring, health, failing, the HUD or the player (No Fail, Sudden Death, Perfect, ...) don't show in the preview.
            var impact = PreviewModImpact.None;

            // IApplicableToSample only reaches storyboard samples, which the preview doesn't have.
            if (mod is IApplicableToDrawableHitObject or IUpdatableByPlayfield || isApplicableToDrawableRuleset(mod))
                impact |= PreviewModImpact.Ruleset;
            if (mod is IApplicableToBeatmap)
                impact |= PreviewModImpact.BeatmapObjects | PreviewModImpact.Ruleset;
            if (mod is IApplicableToRate)
                impact |= PreviewModImpact.Rate;

            return impact;
        }

        private static bool isApplicableToDrawableRuleset(Mod mod)
        {
            foreach (var i in mod.GetType().GetInterfaces())
            {
                if (i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IApplicableToDrawableRuleset<>))
                    return true;
            }

            return false;
        }

        private static bool containsEqualMod(IReadOnlyList<Mod>? mods, Mod mod)
        {
            if (mods == null)
                return false;

            for (int i = 0; i < mods.Count; i++)
            {
                if (mods[i] != null && mods[i].Equals(mod))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Whether two converted beatmaps have the same objects at the same times and positions, so an autoplay replay of one plays the other.
        /// </summary>
        internal static bool HasSameObjectLayout(IBeatmap a, IBeatmap b)
        {
            if (a.HitObjects.Count != b.HitObjects.Count)
                return false;

            for (int i = 0; i < a.HitObjects.Count; i++)
            {
                var x = a.HitObjects[i];
                var y = b.HitObjects[i];

                if (x.GetType() != y.GetType() || Math.Abs(x.StartTime - y.StartTime) > 0.01 || Math.Abs(x.GetEndTime() - y.GetEndTime()) > 0.01)
                    return false;

                if (x is IHasPosition px && y is IHasPosition py && px.Position != py.Position)
                    return false;
            }

            return true;
        }

        private void rebuildPreviewRuleset(PreviewModImpact? modImpact = null)
        {
            if (State.Value != Visibility.Visible || workingBeatmap == null || sourceBeatmap == null || practiceModTemplate == null || cachedRuleset == null
                || workingBeatmap.BeatmapInfo?.Ruleset == null)
            {
                cancelPreviewBuild();
                cancelOriginalPreviewBuild();
                clearPreview();
                return;
            }

            if (modImpact != null)
            {
                if (isUsingOriginalPreviewSlot())
                    rebuildOriginalPreviewRuleset(modImpact);
                else
                    rebuildMainPreviewRuleset(modImpact);

                return;
            }

            updatePreviewState();

            if (!hasCurrentPreviewSection || currentPreviewSection.Parts.Count == 0)
            {
                cancelPreviewBuild();
                cancelOriginalPreviewBuild();
                clearPreview();
                return;
            }

            if (currentPreviewUsesOriginalSlot)
            {
                previewTrack?.Stop();

                if (hasBuiltOriginalPreview && previewPlayfield.HasLoadedSlot(PracticePreviewPlayfield.PreviewSlot.Original))
                {
                    activateDesiredPreviewSlot(isSeek: true);

                    if (previewPlaying && !isScrubbing)
                        startOrSeekActiveAudioTrack();

                    updateClockAndPlayheadDisplay(forceClockUpdate: true);
                    return;
                }

                previewPlayfield.PrepareSlotForBuild(PracticePreviewPlayfield.PreviewSlot.Original);
                rebuildOriginalPreviewRuleset();
                return;
            }

            if (isPreviewingGap)
            {
                if (hasBuiltOriginalPreview && previewPlayfield.HasLoadedSlot(PracticePreviewPlayfield.PreviewSlot.Original))
                    activateDesiredPreviewSlot(isSeek: true);
                else if (!originalBuildPending)
                {
                    previewPlayfield.PrepareSlotForBuild(PracticePreviewPlayfield.PreviewSlot.Original);
                    rebuildOriginalPreviewRuleset();
                }
            }
            else
            {
                originalPreviewTrack?.Stop();
            }

            if (hasBuiltPreviewSection
                && previewPlayfield.HasLoadedSlot(PracticePreviewPlayfield.PreviewSlot.Main)
                && previewSectionsEqual(builtPreviewSection, currentPreviewSection))
            {
                if (!isPreviewingGap)
                    activateDesiredPreviewSlot(isSeek: true);

                if (previewPlaying && !isScrubbing)
                    startOrSeekActiveAudioTrack();

                updateClockAndPlayheadDisplay(forceClockUpdate: true);
                return;
            }

            if (!isPreviewingGap)
                previewPlayfield.PrepareSlotForBuild(PracticePreviewPlayfield.PreviewSlot.Main);

            rebuildMainPreviewRuleset();
        }

        private void rebuildMainPreviewRuleset(PreviewModImpact? modImpact = null)
        {
            cancelPreviewBuild();

            if (State.Value != Visibility.Visible || workingBeatmap == null || sourceBeatmap == null || practiceModTemplate == null || cachedRuleset == null
                || workingBeatmap.BeatmapInfo?.Ruleset == null)
            {
                clearPreview();
                return;
            }

            // Mod-only rebuilds keep the built section and track; only section changes rebuild the audio.
            bool modOnly = modImpact != null && hasBuiltPreviewSection && builtPreviewBeatmap != null && builtPreviewMods != null;
            PreviewModImpact impact = modImpact ?? PreviewModImpact.Conversion;

            ModPractice.PracticeSection previewSection;

            if (modOnly)
            {
                previewSection = builtPreviewSection;
            }
            else
            {
                updatePreviewState();

                if (!hasCurrentPreviewSection || currentPreviewSection.Parts.Count == 0 || currentPreviewUsesOriginalSlot)
                    return;

                for (int i = 0; i < currentPreviewSection.Parts.Count; i++)
                {
                    var p = currentPreviewSection.Parts[i];
                    if (p.EndTime <= p.StartTime + ModPractice.BOUNDARY_EPSILON_MS)
                    {
                        invalidateMainPreviewSlot();
                        return;
                    }
                }

                previewSection = analyzePartsFast(currentPreviewSection.Parts, includeIntro: true, playGaps: currentPreviewSection.PlayGaps, includeOutro: true);
            }

            if (previewSection.LoopObjectCount <= 0)
            {
                invalidateMainPreviewSlot();
                return;
            }

            // Create the preview's looped BASS track lazily on first play, not on open.
            // Keep the current track when only beatmap-only settings changed (smoothing, end skip, mods);
            // otherwise rebuild alongside the ruleset while playing, or drop it while paused.
            bool canReuseTrack = modOnly
                                 || (hasBuiltPreviewSection
                                     && previewTrack != null
                                     && previewTrackRangeValid
                                     && previewAudioEqual(builtPreviewSection, previewSection));
            bool buildTrack = !canReuseTrack && previewPlaying;

            if (!canReuseTrack && !buildTrack)
            {
                cancelPreviewTrackBuild();
                disposePreviewTrack();
            }
            else if (buildTrack)
            {
                cancelPreviewTrackBuild();
            }

            var cts = new CancellationTokenSource();
            previewBuildCts = cts;
            int generation = previewBuildGeneration;
            var token = cts.Token;
            previewBuildPending = true;
            pendingBuildIncludesTrack = buildTrack;
            pendingPreviewModOnly = modOnly;

            var wb = workingBeatmap;
            var rs = cachedRuleset;
            var rulesetInfo = wb.BeatmapInfo.Ruleset;
            var audio = audioManager;
            double mapLen = mapLengthMs;

            IBeatmap? oldBeatmap = modOnly ? builtPreviewBeatmap : null;
            Score? oldScore = modOnly ? builtAutoplayScore : null;

            // Every new DrawableRuleset gets fresh mod clones (like Player) so config-bound mods like HD never bind twice.
            var previewPracticeMod = (ModPractice)practiceModTemplate.DeepClone();
            previewPracticeMod.SetParts(previewSection.Parts);
            previewPracticeMod.PlayIntro.Value = true;
            previewPracticeMod.PlayGaps.Value = previewSection.PlayGaps;
            previewPracticeMod.ContinueAfterLoop.Value = true;
            previewPracticeMod.BeatmapMD5.Value = wb.BeatmapInfo.MD5Hash ?? string.Empty;
            previewPracticeMod.TransformationVersion.Value = ModPractice.CURRENT_FORMAT_VERSION;

            var previewMods = new List<Mod> { previewPracticeMod };
            var active = selectedMods?.Value;

            if (active != null)
            {
                for (int i = 0; i < active.Count; i++)
                {
                    var m = active[i];
                    if (IsPreviewMod(m))
                        previewMods.Add(m.DeepClone());
                }
            }

            Mod[] finalMods = previewMods.ToArray();

            if (!ModUtils.CheckCompatibleSet(finalMods, out var invalid))
                finalMods = finalMods.Except(invalid).Append(previewPracticeMod).ToArray();

            pendingPreviewMods = finalMods;

            // Only re-convert when the set of beatmap-affecting mods actually changed (or an unknown mutating drawable-beatmap mod needs fresh state).
            // Unchanged idempotent observers (HD, TimeRamp, NoScope, Synesthesia, AdaptiveSpeed) simply re-initialize against the reused beatmap.
            bool canCacheSectionBuild = !hasNonIdempotentBeatmapDrawableMod(finalMods) && previewSection.Parts.Count == 1;
            int cacheModRevision = previewModRevision;
            bool blendSeam = previewSection.Parts[0].BlendSeam;
            PreviewBuildCacheKey cacheKey = canCacheSectionBuild
                ? new PreviewBuildCacheKey(
                    previewSection.Parts[0].StartTime,
                    previewSection.Parts[0].EndTime,
                    previewSection.Parts[0].LoopCount,
                    previewSection.Parts[0].EndSkip,
                    previewSection.Parts[0].Mirror,
                    blendSeam,
                    blendSeam ? previewSection.Parts[0].SmoothingStrength : 0,
                    blendSeam ? previewSection.Parts[0].AdjustObjects : default,
                    cacheModRevision)
                : default;

            bool cacheHit = false;

            bool modChangesObjects = (impact & (PreviewModImpact.Conversion | PreviewModImpact.BeatmapObjects)) != 0;

            // The cache is keyed by the beatmap-mod signature, so toggling HD/HR back also reuses the earlier conversion and replay.
            if ((!modOnly || modChangesObjects) && canCacheSectionBuild && previewBuildCache.TryGet(cacheKey, out var cachedBuild))
            {
                oldBeatmap = cachedBuild.Beatmap;
                oldScore = cachedBuild.Score;
                cacheHit = true;
            }

            bool convert = (!cacheHit && (!modOnly || modChangesObjects))
                           || hasNonIdempotentBeatmapDrawableMod(finalMods);
            bool replayMustChange = !cacheHit && (!modOnly || (impact & (PreviewModImpact.Conversion | PreviewModImpact.Rate)) != 0);

            Task.Run(() =>
            {
                IBeatmap? previewBeatmap;
                Score? autoplayScore = null;
                osu.Game.Rulesets.UI.DrawableRuleset? drawableRuleset = null;
                Track? builtTrack = null;
                ITrackStore? builtTrackStore = null;

                void disposeBuiltTrack()
                {
                    var t = Interlocked.Exchange(ref builtTrack, null);
                    var st = Interlocked.Exchange(ref builtTrackStore, null);
                    t?.Dispose();
                    st?.Dispose();
                }

                void disposeBuiltRuleset()
                {
                    var dr = Interlocked.Exchange(ref drawableRuleset, null);
                    dr?.Dispose();
                }

                try
                {
                    token.ThrowIfCancellationRequested();
                    previewBeatmap = convert ? wb.GetPlayableBeatmap(rulesetInfo, finalMods, token) : oldBeatmap;
                    token.ThrowIfCancellationRequested();

                    if (previewBeatmap == null || previewBeatmap.HitObjects.Count == 0)
                    {
                        Schedule(() =>
                        {
                            if (generation == previewBuildGeneration)
                            {
                                previewBuildPending = false;
                                pendingBuildIncludesTrack = false;
                            }
                        });
                        return;
                    }

                    if (!convert)
                    {
                        for (int i = 0; i < finalMods.Length; i++)
                        {
                            if (finalMods[i] is not ModPractice && finalMods[i] is IApplicableToBeatmap app && isIdempotentBeatmapObserver(finalMods[i]))
                                app.ApplyToBeatmap(previewBeatmap);
                        }
                    }

                    autoplayScore = oldScore;

                    if (replayMustChange || autoplayScore == null || (oldBeatmap != null && previewBeatmap != oldBeatmap && !HasSameObjectLayout(oldBeatmap, previewBeatmap)))
                    {
                        try
                        {
                            autoplayScore = rs.GetAutoplayMod()?.CreateScoreFromReplayData(previewBeatmap, finalMods);
                            if (autoplayScore?.Replay == null || autoplayScore.Replay.Frames.Count == 0)
                                autoplayScore = null;
                        }
                        catch (Exception ex)
                        {
                            Logger.Error(ex, @"Failed to generate autoplay replay for Practice setup preview.");
                            autoplayScore = null;
                        }
                    }

                    token.ThrowIfCancellationRequested();

                    // Build DrawableRuleset and looped preview track off the update thread so mod changes never hitch the UI.
                    drawableRuleset = rs.CreateDrawableRulesetWith(previewBeatmap, finalMods);
                    token.ThrowIfCancellationRequested();

                    if (buildTrack)
                    {
                        // Cached per beatmap in PracticeAudioCache, so section edits reuse PCM without re-decoding.
                        var pcm = PracticeAudioCache.GetOrDecode(wb);
                        token.ThrowIfCancellationRequested();

                        double transformedEnd = Math.Max(0, mapLen + previewSection.ExtraDuration);
                        double fallbackLength = Math.Max(1000, Math.Max(transformedEnd + 1000, previewBeatmap.GetLastObjectTime() + 1000));
                        (builtTrack, builtTrackStore) = PracticeAudioCache.CreatePracticeTrack(pcm, previewSection, audio, fallbackLength, wb.Beatmap.ControlPointInfo);
                    }

                    token.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException)
                {
                    disposeBuiltRuleset();
                    disposeBuiltTrack();
                    return;
                }
                catch (Exception ex)
                {
                    disposeBuiltRuleset();
                    disposeBuiltTrack();
                    Logger.Error(ex, @"Failed to prepare Practice setup preview beatmap.");
                    Schedule(() =>
                    {
                        if (generation == previewBuildGeneration)
                        {
                            previewBuildPending = false;
                            pendingBuildIncludesTrack = false;
                        }
                    });
                    return;
                }

                if (IsDisposed)
                {
                    disposeBuiltRuleset();
                    disposeBuiltTrack();
                    return;
                }

                Schedule(() =>
                {
                    if (token.IsCancellationRequested || generation != previewBuildGeneration || State.Value != Visibility.Visible || workingBeatmap != wb)
                    {
                        disposeBuiltRuleset();
                        disposeBuiltTrack();
                        return;
                    }

                    var rulesetToLoad = Interlocked.Exchange(ref drawableRuleset, null);
                    if (rulesetToLoad == null)
                    {
                        disposeBuiltTrack();
                        return;
                    }

                    bool handedOff = false;

                    try
                    {
                        previewPlayfield.LoadRulesetAsync(
                            rulesetToLoad,
                            rs,
                            previewBeatmap,
                            wb.Skin,
                            autoplayScore,
                            getTargetTimeMs: () => getPlayfieldClockTimeForSection(previewSection),
                            getIsPlaying: () => previewPlaying,
                            getIsScrubbing: () => isScrubbing,
                            getPlaybackRate: () => cachedActiveRate,
                            beatmapSkinsSetting,
                            beatmapColoursSetting,
                            beatmapHitsoundsSetting,
                            token,
                            onLoaded: () =>
                            {
                                if (token.IsCancellationRequested || generation != previewBuildGeneration || State.Value != Visibility.Visible || workingBeatmap != wb)
                                {
                                    disposeBuiltTrack();
                                    return;
                                }

                                builtPreviewSection = previewSection;
                                hasBuiltPreviewSection = true;
                                previewBuildPending = false;
                                pendingBuildIncludesTrack = false;
                                builtPreviewBeatmap = previewBeatmap;
                                builtAutoplayScore = autoplayScore;
                                builtPreviewMods = finalMods;
                                if (canCacheSectionBuild && cacheModRevision == previewModRevision && previewBeatmap != null)
                                    previewBuildCache.Set(cacheKey, (previewBeatmap, autoplayScore));
                                PreviewRebuildCount++;

                                if (buildTrack)
                                {
                                    var track = Interlocked.Exchange(ref builtTrack, null);
                                    var store = Interlocked.Exchange(ref builtTrackStore, null);
                                    disposePreviewTrack();
                                    previewTrack = track;
                                    previewTrackStore = store;
                                    previewTrackRangeValid = track != null;
                                    if (track != null)
                                        PreviewTrackRebuildCount++;
                                    previewTrack?.BindAdjustments(previewModAdjustments);

                                    if (previewPlaying && !isScrubbing && !isUsingOriginalPreviewSlot() && previewTrack != null)
                                    {
                                        seekPreviewAudio(previewTimeMs);
                                        previewTrack.Start();
                                    }
                                }

                                updateClockAndPlayheadDisplay(forceClockUpdate: true);
                            },
                            onCancelled: () =>
                            {
                                disposeBuiltTrack();

                                if (generation == previewBuildGeneration)
                                {
                                    previewBuildPending = false;
                                    pendingBuildIncludesTrack = false;
                                }
                            },
                            onFailed: () =>
                            {
                                disposeBuiltTrack();

                                if (generation == previewBuildGeneration)
                                {
                                    previewBuildPending = false;
                                    pendingBuildIncludesTrack = false;
                                }
                            },
                            slot: PracticePreviewPlayfield.PreviewSlot.Main);

                        handedOff = true;
                    }
                    catch (Exception ex)
                    {
                        if (!handedOff)
                        {
                            rulesetToLoad.Dispose();
                            disposeBuiltTrack();
                        }

                        Logger.Error(ex, @"Failed to build Practice setup preview playfield.");
                        if (generation == previewBuildGeneration)
                        {
                            previewBuildPending = false;
                            pendingBuildIncludesTrack = false;
                        }
                    }
                });
            }, token);
        }

        private void rebuildOriginalPreviewRuleset(PreviewModImpact? modImpact = null)
        {
            cancelOriginalPreviewBuild();

            if (State.Value != Visibility.Visible || workingBeatmap == null || sourceBeatmap == null || cachedRuleset == null
                || workingBeatmap.BeatmapInfo?.Ruleset == null)
            {
                return;
            }

            bool modOnly = modImpact != null && hasBuiltOriginalPreview && builtOriginalBeatmap != null && builtOriginalMods != null;
            PreviewModImpact impact = modImpact ?? PreviewModImpact.Conversion;
            bool buildTrack = !modOnly && previewPlaying && !(originalPreviewTrack != null && originalPreviewTrackValid);

            if (buildTrack)
                cancelOriginalPreviewTrackBuild();

            var cts = new CancellationTokenSource();
            originalBuildCts = cts;
            int generation = originalBuildGeneration;
            var token = cts.Token;
            originalBuildPending = true;
            pendingOriginalBuildIncludesTrack = buildTrack;
            pendingOriginalModOnly = modOnly;

            var wb = workingBeatmap;
            var rs = cachedRuleset;
            var rulesetInfo = wb.BeatmapInfo.Ruleset;
            var audio = audioManager;
            double mapLen = mapLengthMs;

            IBeatmap? oldBeatmap = modOnly ? builtOriginalBeatmap : null;
            Score? oldScore = modOnly ? builtOriginalAutoplayScore : null;

            var previewMods = new List<Mod>();
            var active = selectedMods?.Value;

            if (active != null)
            {
                for (int i = 0; i < active.Count; i++)
                {
                    var m = active[i];
                    if (IsPreviewMod(m))
                        previewMods.Add(m.DeepClone());
                }
            }

            Mod[] finalMods = previewMods.ToArray();

            if (finalMods.Length > 1 && !ModUtils.CheckCompatibleSet(finalMods, out var invalid))
                finalMods = finalMods.Except(invalid).ToArray();

            pendingOriginalMods = finalMods;

            bool convert = !modOnly
                           || (impact & (PreviewModImpact.Conversion | PreviewModImpact.BeatmapObjects)) != 0
                           || hasNonIdempotentBeatmapDrawableMod(finalMods);
            bool replayMustChange = !modOnly || (impact & (PreviewModImpact.Conversion | PreviewModImpact.Rate)) != 0;

            Task.Run(() =>
            {
                IBeatmap? originalBeatmap;
                Score? autoplayScore = null;
                osu.Game.Rulesets.UI.DrawableRuleset? drawableRuleset = null;
                Track? builtTrack = null;
                ITrackStore? builtTrackStore = null;

                void disposeBuiltTrack()
                {
                    var t = Interlocked.Exchange(ref builtTrack, null);
                    var st = Interlocked.Exchange(ref builtTrackStore, null);
                    t?.Dispose();
                    st?.Dispose();
                }

                void disposeBuiltRuleset()
                {
                    var dr = Interlocked.Exchange(ref drawableRuleset, null);
                    dr?.Dispose();
                }

                try
                {
                    token.ThrowIfCancellationRequested();
                    originalBeatmap = convert ? wb.GetPlayableBeatmap(rulesetInfo, finalMods, token) : oldBeatmap;
                    token.ThrowIfCancellationRequested();

                    if (originalBeatmap == null || originalBeatmap.HitObjects.Count == 0)
                    {
                        Schedule(() =>
                        {
                            if (generation == originalBuildGeneration)
                            {
                                originalBuildPending = false;
                                pendingOriginalBuildIncludesTrack = false;
                            }
                        });
                        return;
                    }

                    if (!convert)
                    {
                        for (int i = 0; i < finalMods.Length; i++)
                        {
                            if (finalMods[i] is IApplicableToBeatmap app && isIdempotentBeatmapObserver(finalMods[i]))
                                app.ApplyToBeatmap(originalBeatmap);
                        }
                    }

                    autoplayScore = oldScore;

                    if (replayMustChange || autoplayScore == null || (oldBeatmap != null && originalBeatmap != oldBeatmap && !HasSameObjectLayout(oldBeatmap, originalBeatmap)))
                    {
                        try
                        {
                            autoplayScore = rs.GetAutoplayMod()?.CreateScoreFromReplayData(originalBeatmap, finalMods);
                            if (autoplayScore?.Replay == null || autoplayScore.Replay.Frames.Count == 0)
                                autoplayScore = null;
                        }
                        catch (Exception ex)
                        {
                            Logger.Error(ex, @"Failed to generate autoplay replay for Practice setup original preview.");
                            autoplayScore = null;
                        }
                    }

                    token.ThrowIfCancellationRequested();

                    drawableRuleset = rs.CreateDrawableRulesetWith(originalBeatmap, finalMods);
                    token.ThrowIfCancellationRequested();

                    if (buildTrack)
                    {
                        var pcm = PracticeAudioCache.GetOrDecode(wb);
                        token.ThrowIfCancellationRequested();

                        double fallbackLength = Math.Max(1000, Math.Max(mapLen + 1000, originalBeatmap.GetLastObjectTime() + 1000));
                        (builtTrack, builtTrackStore) = PracticeAudioCache.CreatePracticeTrack(pcm, default, audio, fallbackLength);
                    }

                    token.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException)
                {
                    disposeBuiltRuleset();
                    disposeBuiltTrack();
                    return;
                }
                catch (Exception ex)
                {
                    disposeBuiltRuleset();
                    disposeBuiltTrack();
                    Logger.Error(ex, @"Failed to prepare Practice setup original preview beatmap.");
                    Schedule(() =>
                    {
                        if (generation == originalBuildGeneration)
                        {
                            originalBuildPending = false;
                            pendingOriginalBuildIncludesTrack = false;
                        }
                    });
                    return;
                }

                if (IsDisposed)
                {
                    disposeBuiltRuleset();
                    disposeBuiltTrack();
                    return;
                }

                Schedule(() =>
                {
                    if (token.IsCancellationRequested || generation != originalBuildGeneration || State.Value != Visibility.Visible || workingBeatmap != wb)
                    {
                        disposeBuiltRuleset();
                        disposeBuiltTrack();
                        return;
                    }

                    var rulesetToLoad = Interlocked.Exchange(ref drawableRuleset, null);
                    if (rulesetToLoad == null)
                    {
                        disposeBuiltTrack();
                        return;
                    }

                    bool handedOff = false;

                    try
                    {
                        previewPlayfield.LoadRulesetAsync(
                            rulesetToLoad,
                            rs,
                            originalBeatmap,
                            wb.Skin,
                            autoplayScore,
                            getTargetTimeMs: getCurrentMapTimeMs,
                            getIsPlaying: () => previewPlaying,
                            getIsScrubbing: () => isScrubbing,
                            getPlaybackRate: () => cachedActiveRate,
                            beatmapSkinsSetting,
                            beatmapColoursSetting,
                            beatmapHitsoundsSetting,
                            token,
                            onLoaded: () =>
                            {
                                if (token.IsCancellationRequested || generation != originalBuildGeneration || State.Value != Visibility.Visible || workingBeatmap != wb)
                                {
                                    disposeBuiltTrack();
                                    return;
                                }

                                hasBuiltOriginalPreview = true;
                                originalBuildPending = false;
                                pendingOriginalBuildIncludesTrack = false;
                                builtOriginalBeatmap = originalBeatmap;
                                builtOriginalAutoplayScore = autoplayScore;
                                builtOriginalMods = finalMods;
                                PreviewRebuildCount++;

                                if (buildTrack)
                                {
                                    var track = Interlocked.Exchange(ref builtTrack, null);
                                    var store = Interlocked.Exchange(ref builtTrackStore, null);
                                    disposeOriginalPreviewTrack();
                                    originalPreviewTrack = track;
                                    originalPreviewTrackStore = store;
                                    originalPreviewTrackValid = track != null;
                                    originalPreviewTrack?.BindAdjustments(previewModAdjustments);

                                    if (previewPlaying && !isScrubbing && isUsingOriginalPreviewSlot() && originalPreviewTrack != null)
                                    {
                                        seekOriginalPreviewAudio(previewTimeMs);
                                        originalPreviewTrack.Start();
                                    }
                                }

                                updateClockAndPlayheadDisplay(forceClockUpdate: true);
                            },
                            onCancelled: () =>
                            {
                                disposeBuiltTrack();

                                if (generation == originalBuildGeneration)
                                {
                                    originalBuildPending = false;
                                    pendingOriginalBuildIncludesTrack = false;
                                }
                            },
                            onFailed: () =>
                            {
                                disposeBuiltTrack();

                                if (generation == originalBuildGeneration)
                                {
                                    originalBuildPending = false;
                                    pendingOriginalBuildIncludesTrack = false;
                                }
                            },
                            slot: PracticePreviewPlayfield.PreviewSlot.Original);

                        handedOff = true;
                    }
                    catch (Exception ex)
                    {
                        if (!handedOff)
                        {
                            rulesetToLoad.Dispose();
                            disposeBuiltTrack();
                        }

                        Logger.Error(ex, @"Failed to build Practice setup original preview playfield.");
                        if (generation == originalBuildGeneration)
                        {
                            originalBuildPending = false;
                            pendingOriginalBuildIncludesTrack = false;
                        }
                    }
                });
            }, token);
        }

        private static bool isIdempotentBeatmapObserver(Mod mod)
            => mod is ModWithVisibilityAdjustment or ModTimeRamp or ModNoScope or ModAdaptiveSpeed
               || string.Equals(mod.Acronym, @"SY", StringComparison.OrdinalIgnoreCase);

        private static bool hasNonIdempotentBeatmapDrawableMod(Mod[] mods)
        {
            for (int i = 0; i < mods.Length; i++)
            {
                var m = mods[i];
                if (m is not ModPractice && m is IApplicableToBeatmap && !isIdempotentBeatmapObserver(m)
                    && (m is IApplicableToDrawableHitObject or IUpdatableByPlayfield))
                    return true;
            }

            return false;
        }
    }
}
