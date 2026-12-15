//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Practice
{
    /// <summary>
    /// Patchsu: live Practice mod loop counts for a gameplay time.
    /// <see cref="SectionDone"/>/<see cref="SectionAmount"/> count inside the current part
    /// (intro and gaps show 0 of the next part, the outro keeps the last part's final value),
    /// <see cref="LoopsDone"/>/<see cref="LoopsTotal"/> count across the whole run.
    /// </summary>
    public sealed class PracticeLoopTracker
    {
        public int SectionDone { get; private set; }
        public int SectionAmount { get; private set; }
        public int LoopsDone { get; private set; }
        public int LoopsTotal { get; }

        private readonly IReadOnlyList<ModPractice.TimeMapSegment> timeMap;

        // Loops played before each part (indexed by part), so the run-wide counter needs no summing per frame.
        private readonly int[] loopsBefore;

        private PracticeLoopTracker(ModPractice.PracticeSection section)
        {
            var parts = section.Parts;
            loopsBefore = new int[parts.Count];

            for (int i = 0; i < parts.Count; i++)
            {
                loopsBefore[i] = LoopsTotal;
                LoopsTotal += Math.Max(1, parts[i].LoopCount);
            }

            timeMap = section.TimeMap;
            Update(0);
        }

        /// <summary>
        /// A tracker for the Practice mod in <paramref name="mods"/>, or null without one (or without an applied section).
        /// </summary>
        public static PracticeLoopTracker? Create(IReadOnlyList<Mod>? mods)
        {
            if (mods == null)
                return null;

            for (int i = 0; i < mods.Count; i++)
            {
                if (mods[i] is not ModPractice practice)
                    continue;

                if (practice.LastAppliedSection is not ModPractice.PracticeSection section || section.TimeMap.Count == 0 || section.Parts.Count == 0)
                    return null;

                return new PracticeLoopTracker(section);
            }

            return null;
        }

        /// <summary>
        /// Moves the counts to <paramref name="time"/>. Returns whether any of them changed.
        /// </summary>
        public bool Update(double time)
        {
            int lo = 0;
            int hi = timeMap.Count - 1;

            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (time >= timeMap[mid].PracticeEnd)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            var seg = timeMap[lo];
            int sectionDone, sectionAmount, loopsDone;

            switch (seg.Kind)
            {
                case ModPractice.PracticeSegmentKind.PartLoop:
                    int current = seg.SourceLength > 0 ? (int)Math.Floor((time - seg.PracticeStart) / seg.SourceLength) + 1 : 1;
                    sectionDone = Math.Clamp(current, 1, seg.LoopCount);
                    sectionAmount = seg.LoopCount;
                    loopsDone = loopsBefore[seg.PartIndex] + sectionDone;
                    break;

                case ModPractice.PracticeSegmentKind.Gap:
                    // A gap's part index is the part before it.
                    int next = Math.Min(seg.PartIndex + 1, loopsBefore.Length - 1);
                    sectionDone = 0;
                    sectionAmount = (next + 1 < loopsBefore.Length ? loopsBefore[next + 1] : LoopsTotal) - loopsBefore[next];
                    loopsDone = loopsBefore[next];
                    break;

                case ModPractice.PracticeSegmentKind.Outro:
                    sectionAmount = LoopsTotal - loopsBefore[^1];
                    sectionDone = sectionAmount;
                    loopsDone = LoopsTotal;
                    break;

                default:
                    sectionDone = 0;
                    sectionAmount = (loopsBefore.Length > 1 ? loopsBefore[1] : LoopsTotal) - loopsBefore[0];
                    loopsDone = 0;
                    break;
            }

            if (sectionDone == SectionDone && sectionAmount == SectionAmount && loopsDone == LoopsDone)
                return false;

            SectionDone = sectionDone;
            SectionAmount = sectionAmount;
            LoopsDone = loopsDone;
            return true;
        }
    }
}
