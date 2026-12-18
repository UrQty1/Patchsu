//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Mods;
using osu.Game.Utils;

namespace osu.Game.Practice
{
    public partial class PracticeSetupOverlay
    {
        private void cancelPracticeStarRating()
        {
            starRatingGeneration++;
            starRatingDebounce?.Cancel();
            starRatingDebounce = null;

            if (starRatingCts != null)
            {
                starRatingCts.Cancel();
                starRatingCts = null;
            }
        }

        private bool isFullUnloopedMapSection(in ModPractice.PracticeSection section)
            => sourceBeatmap != null
               && parts.Count == 1
               && loopCount == 1
               && playIntro.Value
               && continueAfterLoop.Value
               && section.ClippedObjectCount == 0
               && section.TotalObjectCount == sourceBeatmap.HitObjects.Count;

        private void schedulePracticeStarRating(in ModPractice.PracticeSection section, bool immediate = false)
        {
            if (State.Value != Visibility.Visible || workingBeatmap == null || sourceBeatmap == null || practiceModTemplate == null || cachedRuleset == null || parts.Count == 0)
                return;

            if (section.LoopObjectCount <= 0)
            {
                cancelPracticeStarRating();
                hasStarRatingInputKey = false;
                practiceStarRatingReady = true;
                starRatingDisplay.FadeOut(120, Easing.OutQuint);
                return;
            }

            double p0Start = parts[0].StartTime;
            double p0End = parts[0].EndTime;
            int p0Loops = parts[0].LoopCount;
            string extraPartsSig = (parts.Count > 1 ? ModPractice.SerializeExtraParts(parts, startIndex: 1) : string.Empty)
                                   + @"|" + parts[0].EndSkip.ToString(CultureInfo.InvariantCulture)
                                   + (parts[0].Mirror == ModPractice.MirrorMode.Cycle ? @"|cycle" : parts[0].Mirror == ModPractice.MirrorMode.Auto ? @"|mirror" : string.Empty)
                                   + (parts[0].BlendSeam ? $@"|b1,{parts[0].SmoothingStrength},{(int)parts[0].AdjustObjects}" : string.Empty);
            bool effectivePlayGaps = parts.Count <= 1 || playGaps.Value;

            if (hasStarRatingInputKey
                && Math.Abs(lastSrStartMs - p0Start) <= 0.5
                && Math.Abs(lastSrEndMs - p0End) <= 0.5
                && lastSrLoopCount == p0Loops
                && string.Equals(lastSrExtraParts, extraPartsSig, StringComparison.Ordinal)
                && lastSrPlayIntro == playIntro.Value
                && lastSrPlayGaps == effectivePlayGaps
                && lastSrContinueAfterLoop == continueAfterLoop.Value
                && lastSrModRevision == starRatingModRevision)
                return;

            cancelPracticeStarRating();

            hasStarRatingInputKey = true;
            lastSrStartMs = p0Start;
            lastSrEndMs = p0End;
            lastSrLoopCount = p0Loops;
            lastSrExtraParts = extraPartsSig;
            lastSrPlayIntro = playIntro.Value;
            lastSrPlayGaps = effectivePlayGaps;
            lastSrContinueAfterLoop = continueAfterLoop.Value;
            lastSrModRevision = starRatingModRevision;

            StarDifficulty? fullMapSr = cachedFullMapStarDifficultyModRevision == starRatingModRevision ? cachedFullMapStarDifficulty : null;
            if (fullMapSr == null && difficultyResults.TryGet(starRatingModRevision, out var cachedDifficulty))
                fullMapSr = cachedDifficulty.FullMapStarDifficulty;

            if (isFullUnloopedMapSection(section)
                && fullMapSr is StarDifficulty cachedSr
                && double.IsFinite(cachedSr.Stars))
            {
                practiceStarRatingReady = true;
                starRatingDisplay.Current.Value = cachedSr;
                starRatingDisplay.FadeIn(200, Easing.OutQuint);
                return;
            }

            practiceStarRatingReady = false;

            int generation = starRatingGeneration;

            if (immediate)
                runPracticeStarRating(generation);
            else
                starRatingDebounce = Scheduler.AddDelayed(() => runPracticeStarRating(generation), star_rating_debounce_ms);
        }

        private readonly record struct StarRatingKey(double Start, double End, int Loops, string ExtraParts, bool PlayIntro, bool PlayGaps, bool ContinueAfterLoop, int ModRevision);

        // Revisiting a recent section/loop count (e.g. 99 -> 10 -> 99) must not rebuild the whole looped beatmap again.
        private readonly BoundedLruCache<StarRatingKey, StarDifficulty> starRatingResults = new BoundedLruCache<StarRatingKey, StarDifficulty>(8);

        // Strain graph + full-map star rating per star-rating mod set (a superset of the strain mods), so toggling HD/HR/DT back skips the recalculation.
        private readonly BoundedLruCache<int, ((double[] Times, float[] Values)? Points, StarDifficulty? FullMapStarDifficulty)> difficultyResults =
            new BoundedLruCache<int, ((double[] Times, float[] Values)? Points, StarDifficulty? FullMapStarDifficulty)>(4);

        private void runPracticeStarRating(int generation)
        {
            starRatingDebounce = null;

            if (generation != starRatingGeneration || State.Value != Visibility.Visible || workingBeatmap == null || sourceBeatmap == null || practiceModTemplate == null || cachedRuleset == null || parts.Count == 0)
                return;

            bool effectivePlayGaps = parts.Count <= 1 || playGaps.Value;
            var resultKey = new StarRatingKey(parts[0].StartTime, parts[0].EndTime, parts[0].LoopCount, lastSrExtraParts, playIntro.Value, effectivePlayGaps, continueAfterLoop.Value, starRatingModRevision);

            if (starRatingResults.TryGet(resultKey, out var cachedResult))
            {
                practiceStarRatingReady = true;
                starRatingDisplay.Current.Value = cachedResult;
                starRatingDisplay.FadeIn(200, Easing.OutQuint);
                return;
            }

            var cts = new CancellationTokenSource();
            starRatingCts = cts;
            var token = cts.Token;

            var wb = workingBeatmap;
            var rs = cachedRuleset;

            var practiceMod = (ModPractice)practiceModTemplate.DeepClone();
            practiceMod.SetParts(parts);
            practiceMod.PlayIntro.Value = playIntro.Value;
            practiceMod.PlayGaps.Value = effectivePlayGaps;
            practiceMod.ContinueAfterLoop.Value = continueAfterLoop.Value;
            practiceMod.BeatmapMD5.Value = wb.BeatmapInfo.MD5Hash ?? string.Empty;
            practiceMod.TransformationVersion.Value = ModPractice.CURRENT_FORMAT_VERSION;

            var modsList = new List<Mod>();
            var active = selectedMods?.Value;

            if (active != null)
            {
                for (int i = 0; i < active.Count; i++)
                {
                    if (active[i] == null || active[i] is ModPractice)
                        continue;

                    var clone = active[i].DeepClone();
                    if (clone is IHasSeed { Seed.Value: null } seeded)
                        seeded.Seed.Value = 0;

                    modsList.Add(clone);
                }
            }

            modsList.Add(practiceMod);
            Mod[] mods = modsList.ToArray();

            if (!ModUtils.CheckCompatibleSet(mods, out var invalid))
                mods = mods.Except(invalid).Append(practiceMod).ToArray();

            Task.Run(() =>
            {
                StarDifficulty? result = null;

                try
                {
                    token.ThrowIfCancellationRequested();
                    var calculator = rs.CreateDifficultyCalculator(wb);

                    if (calculator != null)
                    {
                        var attrs = calculator.Calculate(mods, token);
                        token.ThrowIfCancellationRequested();
                        result = new StarDifficulty(attrs.StarRating, attrs.MaxCombo);
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, @"Failed to compute Practice setup star rating.");
                }

                if (token.IsCancellationRequested)
                    return;

                Schedule(() =>
                {
                    if (token.IsCancellationRequested || generation != starRatingGeneration || State.Value != Visibility.Visible || workingBeatmap != wb)
                        return;

                    practiceStarRatingReady = true;

                    if (result is StarDifficulty difficulty && double.IsFinite(difficulty.Stars))
                    {
                        starRatingResults.Set(resultKey, difficulty);
                        starRatingDisplay.Current.Value = difficulty;
                        starRatingDisplay.FadeIn(200, Easing.OutQuint);
                    }
                });
            }, token);
        }

        private void cancelDifficultyCalculation(bool dispose = false)
        {
            difficultyGeneration++;

            var cts = difficultyCts;
            difficultyCts = null;

            if (cts != null)
            {
                cts.Cancel();
                if (dispose)
                    cts.Dispose();
            }
        }

        private void startDifficultyCalculation(bool clearExisting = true, bool applyResultToStarRating = false)
        {
            cancelDifficultyCalculation();

            if (clearExisting)
            {
                difficultyGraphReady = false;
                timeline.SetDifficultyPoints(null, null);
            }

            if (workingBeatmap == null || cachedRuleset == null || !double.IsFinite(mapLengthMs) || mapLengthMs <= 0)
                return;

            int srModRevSnapshot = starRatingModRevision;

            if (difficultyResults.TryGet(srModRevSnapshot, out var cachedResult))
            {
                applyDifficultyResult(cachedResult, srModRevSnapshot, applyResultToStarRating);
                return;
            }

            var cts = new CancellationTokenSource();
            difficultyCts = cts;
            int generation = difficultyGeneration;
            var token = cts.Token;

            var wb = workingBeatmap;
            var rs = cachedRuleset;
            var modsList = new List<Mod>();
            var active = selectedMods?.Value;

            if (active != null)
            {
                for (int i = 0; i < active.Count; i++)
                {
                    if (active[i] == null || active[i] is ModPractice)
                        continue;

                    var clone = active[i].DeepClone();
                    if (clone is IHasSeed { Seed.Value: null } seeded)
                        seeded.Seed.Value = 0;

                    modsList.Add(clone);
                }
            }

            Mod[] modsSnapshot = modsList.ToArray();

            Task.Run(() =>
            {
                ((double[] Times, float[] Values)? Points, StarDifficulty? FullMapStarDifficulty) computed;

                try
                {
                    computed = ComputeDifficultyPointsAndAttributes(wb, rs, modsSnapshot, token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception e)
                {
                    Logger.Error(e, @"Failed to compute Practice timeline difficulty graph.");
                    return;
                }

                if (token.IsCancellationRequested)
                    return;

                Schedule(() =>
                {
                    if (token.IsCancellationRequested || generation != difficultyGeneration || State.Value != Visibility.Visible || workingBeatmap == null || sourceBeatmap == null)
                        return;

                    if (computed.Points != null)
                        difficultyResults.Set(srModRevSnapshot, computed);

                    applyDifficultyResult(computed, srModRevSnapshot, applyResultToStarRating);
                });
            }, token);
        }

        private void applyDifficultyResult(((double[] Times, float[] Values)? Points, StarDifficulty? FullMapStarDifficulty) computed, int srModRevision, bool applyResultToStarRating)
        {
            difficultyGraphReady = true;
            timeline.SetDifficultyPoints(computed.Points?.Times, computed.Points?.Values);

            if (computed.FullMapStarDifficulty is StarDifficulty fullSr && double.IsFinite(fullSr.Stars))
            {
                cachedFullMapStarDifficulty = fullSr;
                cachedFullMapStarDifficultyModRevision = srModRevision;

                if (applyResultToStarRating && srModRevision == starRatingModRevision && !practiceStarRatingReady && parts.Count > 0)
                {
                    var curSec = analyzePartsFast(parts, playIntro.Value, playGaps.Value, continueAfterLoop.Value);

                    if (isFullUnloopedMapSection(curSec))
                    {
                        // Same number the pending practice star rating would compute: drop it.
                        cancelPracticeStarRating();
                        practiceStarRatingReady = true;
                        starRatingDisplay.Current.Value = fullSr;
                        starRatingDisplay.FadeIn(200, Easing.OutQuint);
                    }
                }
            }
        }

        /// <summary>
        /// Per-object strain points for the timeline graph (times sorted ascending, strongest skill's strain normalised 0..1)
        /// and full-map star difficulty computed together in one pass.
        /// </summary>
        internal static ((double[] Times, float[] Values)? Points, StarDifficulty? FullMapStarDifficulty) ComputeDifficultyPointsAndAttributes(
            WorkingBeatmap working, Ruleset ruleset, Mod[] mods, CancellationToken token)
        {
            var calculator = ruleset.CreateDifficultyCalculator(working);
            if (calculator == null)
                return (null, null);

            var (attrs, skills, objectTimes) = calculator.CalculateSkillStrains(mods, token);
            token.ThrowIfCancellationRequested();

            StarDifficulty? fullMapSr = attrs != null && double.IsFinite(attrs.StarRating)
                ? new StarDifficulty(attrs.StarRating, attrs.MaxCombo)
                : null;

            if (skills == null || objectTimes == null || skills.Length == 0 || objectTimes.Length == 0)
                return (null, fullMapSr);

            // For osu!, combine primary Aim (with sliders) + Speed; for other rulesets, combine all applicable skills.
            var chosen = new List<Skill>(skills.Length);
            Skill? osuAim = null;
            Skill? osuSpeed = null;

            for (int i = 0; i < skills.Length; i++)
            {
                if (skills[i] == null)
                    continue;

                string typeName = skills[i].GetType().Name;
                if (osuAim == null && typeName == @"Aim")
                    osuAim = skills[i];
                else if (osuSpeed == null && typeName == @"Speed")
                    osuSpeed = skills[i];
            }

            if (osuAim != null && osuSpeed != null)
            {
                chosen.Add(osuAim);
                chosen.Add(osuSpeed);
            }
            else
            {
                for (int i = 0; i < skills.Length; i++)
                {
                    if (skills[i] != null && (skills[i] is StrainSkill || skills[i].GetObjectDifficulties().Count == objectTimes.Length))
                        chosen.Add(skills[i]);
                }
            }

            if (chosen.Count == 0)
                return (null, fullMapSr);

            float[] objectValues = new float[objectTimes.Length];
            var peakTimes = new List<double>();
            var peakValues = new List<float>();

            for (int sIdx = 0; sIdx < chosen.Count; sIdx++)
            {
                token.ThrowIfCancellationRequested();

                var skill = chosen[sIdx];
                var objectDiffs = skill.GetObjectDifficulties();

                if (objectDiffs.Count == objectTimes.Length && objectDiffs.Count > 0)
                {
                    double maxVal = 0;

                    for (int i = 0; i < objectDiffs.Count; i++)
                    {
                        if (double.IsFinite(objectDiffs[i]) && objectDiffs[i] > maxVal)
                            maxVal = objectDiffs[i];
                    }

                    if (maxVal <= 0)
                        continue;

                    for (int i = 0; i < objectTimes.Length; i++)
                    {
                        double v = objectDiffs[i];
                        if (!double.IsFinite(objectTimes[i]) || !double.IsFinite(v) || v <= 0)
                            continue;

                        float norm = (float)(v / maxVal);
                        if (norm > objectValues[i])
                            objectValues[i] = norm;
                    }
                }
                else if (skill is StrainSkill strainSkill)
                {
                    var peaks = strainSkill.GetCurrentStrainPeaks().ToArray();
                    if (peaks.Length == 0)
                        continue;

                    double maxVal = 0;
                    for (int i = 0; i < peaks.Length; i++)
                    {
                        if (double.IsFinite(peaks[i]) && peaks[i] > maxVal)
                            maxVal = peaks[i];
                    }

                    if (maxVal <= 0)
                        continue;

                    double firstTime = double.IsFinite(objectTimes[0]) ? objectTimes[0] : 0;
                    double rate = ModUtils.CalculateRateWithMods(mods);
                    double stepMs = PracticeSummaryTimeline.DIFFICULTY_POINT_SPAN_MS * (double.IsFinite(rate) && rate > 0.05 ? rate : 1.0);

                    for (int i = 0; i < peaks.Length; i++)
                    {
                        double v = peaks[i];
                        double t = firstTime + i * stepMs;
                        if (!double.IsFinite(v) || v <= 0 || !double.IsFinite(t))
                            continue;

                        peakTimes.Add(t);
                        peakValues.Add((float)(v / maxVal));
                    }
                }
            }

            int count = 0;

            for (int i = 0; i < objectTimes.Length; i++)
            {
                if (objectValues[i] > 0)
                    count++;
            }

            double[] times = new double[count + peakTimes.Count];
            float[] values = new float[times.Length];
            int w = 0;

            for (int i = 0; i < objectTimes.Length; i++)
            {
                if (objectValues[i] <= 0)
                    continue;

                times[w] = objectTimes[i];
                values[w++] = objectValues[i];
            }

            for (int i = 0; i < peakTimes.Count; i++)
            {
                times[w] = peakTimes[i];
                values[w++] = peakValues[i];
            }

            if (times.Length == 0)
                return (null, fullMapSr);

            Array.Sort(times, values);
            return ((times, values), fullMapSr);
        }

        private void detectTimelineMetadata(IBeatmap beatmap)
        {
            kiaiRanges.Clear();
            bookmarks.Clear();
            timingPoints.Clear();

            double? openStart = null;

            foreach (var ep in beatmap.ControlPointInfo.EffectPoints)
            {
                if (ep.KiaiMode && openStart == null)
                {
                    openStart = ep.Time;
                }
                else if (!ep.KiaiMode && openStart != null)
                {
                    if (ep.Time > openStart.Value + 500)
                        kiaiRanges.Add((openStart.Value, ep.Time));

                    openStart = null;
                }
            }

            if (openStart != null && mapLengthMs > openStart.Value + 500)
                kiaiRanges.Add((openStart.Value, mapLengthMs));

            if (beatmap.Bookmarks != null)
            {
                for (int i = 0; i < beatmap.Bookmarks.Length; i++)
                {
                    int bm = beatmap.Bookmarks[i];
                    if (bm >= 0 && bm <= mapLengthMs)
                        bookmarks.Add(bm);
                }
            }

            double lastTpTime = double.NegativeInfinity;

            foreach (var tp in beatmap.ControlPointInfo.TimingPoints)
            {
                if (tp.Time - lastTpTime >= 500 && tp.Time >= 0 && tp.Time <= mapLengthMs)
                {
                    timingPoints.Add(tp.Time);
                    lastTpTime = tp.Time;
                }
            }
        }

        private static void deduplicateSorted(List<double> times)
        {
            if (times.Count <= 1)
                return;

            times.Sort();

            int write = 1;

            for (int i = 1; i < times.Count; i++)
            {
                if (times[i] - times[write - 1] > 0.5)
                    times[write++] = times[i];
            }

            if (write < times.Count)
                times.RemoveRange(write, times.Count - write);
        }

        private int getLoopCap()
        {
            if (parts.Count == 0)
                return 1;

            var cachedPcm = PracticeAudioCache.TryGetCached(workingBeatmap);
            int byteRate = cachedPcm != null ? Math.Max(cachedPcm.ByteRate, ModPractice.DEFAULT_WAV_CAP_BYTE_RATE) : ModPractice.DEFAULT_WAV_CAP_BYTE_RATE;
            double lenMs = cachedPcm != null ? Math.Max(trackLengthMs, cachedPcm.DurationMs) : trackLengthMs;
            return ModPractice.ComputeMaxLoopsForWavCap(lenMs, parts, activePartIndex, playGaps.Value, continueAfterLoop.Value, byteRate);
        }

        private void clampAllPartsToWavCap()
        {
            if (parts.Count == 0)
                return;

            var cachedPcm = PracticeAudioCache.TryGetCached(workingBeatmap);
            int byteRate = cachedPcm != null ? Math.Max(cachedPcm.ByteRate, ModPractice.DEFAULT_WAV_CAP_BYTE_RATE) : ModPractice.DEFAULT_WAV_CAP_BYTE_RATE;
            double lenMs = cachedPcm != null ? Math.Max(trackLengthMs, cachedPcm.DurationMs) : trackLengthMs;
            var clamped = ModPractice.ClampPartsToWavCap(lenMs, parts, playGaps.Value, continueAfterLoop.Value, byteRate);

            for (int i = 0; i < parts.Count && i < clamped.Length; i++)
                parts[i] = clamped[i];
        }

        private ModPractice.PracticeSection analyzePartsFast(IReadOnlyList<ModPractice.PracticePart> partsList, bool includeIntro, bool playGaps, bool includeOutro)
        {
            if (partsList.Count == 1)
            {
                var single = analyzeSectionFast(partsList[0].StartTime, partsList[0].EndTime, partsList[0].LoopCount, includeIntro, includeOutro, partsList[0].FadeIn);

                // The single-part shortcut rebuilds the part from its range, so carry the end skip and seam blend over.
                return (partsList[0].EndSkip > 0 || partsList[0].BlendSeam || partsList[0].Mirror != ModPractice.MirrorMode.Off) && single.Parts.Count == 1
                    ? single.WithParts(new[] { partsList[0] with { LoopCount = single.Parts[0].LoopCount } })
                    : single;
            }

            var spans = cachedObjectSpans;

            if (spans == null || cachedHasNonFiniteObject || partsList.Count == 0)
                return ModPractice.AnalyzeSection(sourceBeatmap!, partsList, includeIntro, playGaps, includeOutro);

            int count = spans.Length;
            int partCount = partsList.Count;
            int gapCount = Math.Max(0, partCount - 1);
            int[] partObjs = new int[partCount];
            int[] gapObjs = gapCount > 0 ? new int[gapCount] : Array.Empty<int>();
            int totalClipped = 0;

            double firstStart = partsList[0].StartTime;
            int idxPrev = lowerBoundStart(spans, firstStart - ModPractice.BOUNDARY_EPSILON_MS);
            int clippedIntro = countClippedInRange(spans, 0, idxPrev, firstStart + ModPractice.BOUNDARY_EPSILON_MS);
            int intro = idxPrev - clippedIntro;
            totalClipped += clippedIntro;

            for (int p = 0; p < partCount; p++)
            {
                double partEnd = partsList[p].EndTime;
                int idxPartEnd = Math.Max(idxPrev, lowerBoundStart(spans, partEnd - ModPractice.BOUNDARY_EPSILON_MS));
                int clippedPart = countClippedInRange(spans, idxPrev, idxPartEnd, partEnd + ModPractice.BOUNDARY_EPSILON_MS);
                partObjs[p] = (idxPartEnd - idxPrev) - clippedPart;
                totalClipped += clippedPart;
                idxPrev = idxPartEnd;

                if (p < partCount - 1)
                {
                    double nextStart = partsList[p + 1].StartTime;
                    int idxGapEnd = Math.Max(idxPrev, lowerBoundStart(spans, nextStart - ModPractice.BOUNDARY_EPSILON_MS));
                    int clippedGap = countClippedInRange(spans, idxPrev, idxGapEnd, nextStart + ModPractice.BOUNDARY_EPSILON_MS);
                    gapObjs[p] = (idxGapEnd - idxPrev) - clippedGap;
                    totalClipped += clippedGap;
                    idxPrev = idxGapEnd;
                }
            }

            int outro = count - idxPrev;
            return new ModPractice.PracticeSection(partsList, includeIntro, playGaps, includeOutro, intro, partObjs, gapObjs, outro, totalClipped);
        }

        private int countClippedInRange((double Start, double End)[] spans, int rangeStart, int rangeEnd, double endThreshold)
        {
            if (rangeEnd <= rangeStart)
                return 0;

            int scanFrom = Math.Max(rangeStart, lowerBoundStart(spans, endThreshold - cachedMaxObjectDuration));
            int clipped = 0;

            for (int i = scanFrom; i < rangeEnd; i++)
            {
                if (spans[i].End > endThreshold)
                    clipped++;
            }

            return clipped;
        }

        /// <summary>
        /// Lists the objects counted by <see cref="analyzePartsFast"/> as clipped, with the boundary each one crosses.
        /// Only used when the warning text needs rebuilding, not on every analysis.
        /// </summary>
        private void collectClippedObjects(IReadOnlyList<ModPractice.PracticePart> partsList, List<ModPractice.ClippedObject> result)
        {
            var spans = cachedObjectSpans;

            if (spans == null || cachedHasNonFiniteObject)
            {
                ModPractice.CollectClippedObjects(sourceBeatmap!, partsList, result);
                return;
            }

            result.Clear();

            if (partsList.Count == 0)
                return;

            double firstStart = partsList[0].StartTime;
            int idxPrev = lowerBoundStart(spans, firstStart - ModPractice.BOUNDARY_EPSILON_MS);
            collectClippedInRange(spans, 0, idxPrev, firstStart + ModPractice.BOUNDARY_EPSILON_MS, 0, result);

            for (int p = 0; p < partsList.Count; p++)
            {
                double partEnd = partsList[p].EndTime;
                int idxPartEnd = Math.Max(idxPrev, lowerBoundStart(spans, partEnd - ModPractice.BOUNDARY_EPSILON_MS));
                collectClippedInRange(spans, idxPrev, idxPartEnd, partEnd + ModPractice.BOUNDARY_EPSILON_MS, 2 * p + 1, result);
                idxPrev = idxPartEnd;

                if (p < partsList.Count - 1)
                {
                    double nextStart = partsList[p + 1].StartTime;
                    int idxGapEnd = Math.Max(idxPrev, lowerBoundStart(spans, nextStart - ModPractice.BOUNDARY_EPSILON_MS));
                    collectClippedInRange(spans, idxPrev, idxGapEnd, nextStart + ModPractice.BOUNDARY_EPSILON_MS, 2 * p + 2, result);
                    idxPrev = idxGapEnd;
                }
            }
        }

        private void collectClippedInRange((double Start, double End)[] spans, int rangeStart, int rangeEnd, double endThreshold, int boundary,
                                           List<ModPractice.ClippedObject> result)
        {
            if (rangeEnd <= rangeStart)
                return;

            int scanFrom = Math.Max(rangeStart, lowerBoundStart(spans, endThreshold - cachedMaxObjectDuration));

            for (int i = scanFrom; i < rangeEnd; i++)
            {
                if (spans[i].End > endThreshold)
                    result.Add(new ModPractice.ClippedObject(boundary, spans[i].Start));
            }
        }

        private ModPractice.PracticeSection analyzeSectionFast(double startTime, double endTime, int loops, bool includeIntro, bool includeOutro,
                                                                ModPractice.PracticeFadeStyle fadeIn = ModPractice.PracticeFadeStyle.Punchy)
        {
            var spans = cachedObjectSpans;

            if (spans == null || cachedHasNonFiniteObject)
                return ModPractice.AnalyzeSection(sourceBeatmap!, startTime, endTime, loops, includeIntro, includeOutro);

            int count = spans.Length;
            int idxStart = lowerBoundStart(spans, startTime - ModPractice.BOUNDARY_EPSILON_MS);
            int idxEnd = Math.Max(idxStart, lowerBoundStart(spans, endTime - ModPractice.BOUNDARY_EPSILON_MS));

            int outro = count - idxEnd;

            // Only objects with Start >= boundary + eps - maxObjectDuration can possibly extend past boundary + eps.
            double introEndThreshold = startTime + ModPractice.BOUNDARY_EPSILON_MS;
            int scanIntroFrom = lowerBoundStart(spans, introEndThreshold - cachedMaxObjectDuration);
            int clippedIntro = 0;

            for (int i = scanIntroFrom; i < idxStart; i++)
            {
                if (spans[i].End > introEndThreshold)
                    clippedIntro++;
            }

            int intro = idxStart - clippedIntro;

            double loopEndThreshold = endTime + ModPractice.BOUNDARY_EPSILON_MS;
            int scanLoopFrom = Math.Max(idxStart, lowerBoundStart(spans, loopEndThreshold - cachedMaxObjectDuration));
            int clippedLoop = 0;

            for (int i = scanLoopFrom; i < idxEnd; i++)
            {
                if (spans[i].End > loopEndThreshold)
                    clippedLoop++;
            }

            int loop = (idxEnd - idxStart) - clippedLoop;
            return new ModPractice.PracticeSection(startTime, endTime, Math.Max(1, loops), includeIntro, includeOutro, intro, loop, outro, clippedIntro + clippedLoop, fadeIn);
        }

        private static int lowerBoundStart((double Start, double End)[] spans, double threshold)
        {
            int lo = 0;
            int hi = spans.Length;

            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (spans[mid].Start < threshold)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            return lo;
        }

        private double getActiveRate()
        {
            var mods = selectedMods?.Value;
            if (mods == null || mods.Count == 0)
                return 1.0;

            double rate = ModUtils.CalculateRateWithMods(mods.Where(static m => m != null && m is not INoPerformanceMod));
            return double.IsFinite(rate) && rate > 0.05 ? rate : 1.0;
        }
    }
}
