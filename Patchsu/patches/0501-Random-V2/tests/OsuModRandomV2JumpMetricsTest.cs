// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.IO;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    [TestFixture]
    public class OsuModRandomV2JumpMetricsTest
    {
        private static readonly string[] beatmaps = { "1124896", "1341554", "2593923", "801165" };
        private const float octagon_diagonal = 0.70710678f;

        private sealed record ShapeDef(int Index, string Name, bool IsOpen, Vector2[] Points);

        private static readonly ShapeDef[] shapes =
        {
            new(0, "Ladder", true, new Vector2[] { new(0, 0), new(3, 0), new(3, 1), new(0, 1), new(0, 2), new(3, 2) }),
            new(1, "Cross", false, new Vector2[] { new(0, 0), new(3, 2), new(3, 0), new(0, 2) }),
            new(2, "Offset 1-2s", false, new Vector2[] { new(0, 0), new(3, 1), new(3.5f, 2), new(0, 2), new(0.5f, 1), new(3, 0) }),
            new(3, "Double Arc", true, new Vector2[] { new(0, 0), new(1, -1), new(2, -1), new(3, 0), new(4, 1), new(5, 1), new(6, 0) }),
            new(4, "Boomerang", false, new Vector2[] { new(0, 0), new(1, -1), new(2, -1.5f), new(3, -0.5f), new(2, 0.5f), new(1, 0.4f) }),
            new(5, "Funnel", true, new Vector2[] { new(-2, 0), new(2, 0.5f), new(-1.3f, 1), new(1.3f, 1.5f), new(-0.6f, 2), new(0.6f, 2.5f) }),
            new(6, "Clusters", true, new Vector2[] { new(0, 0), new(0.5f, 0.3f), new(1, 0), new(3, 1.5f), new(3.5f, 1.2f), new(4, 1.5f) }),
            new(7, "Zigzag", true, new Vector2[] { new(0, 0), new(1, 1), new(2, 0), new(3, 1), new(4, 0), new(5, 1) }),
            new(8, "Arc", true, new Vector2[] { new(-2, 0), new(-1.7f, -1), new(-1, -1.7f), new(0, -2), new(1, -1.7f), new(1.7f, -1), new(2, 0) }),
            new(9, "Back and Forth", true, new Vector2[] { new(0, 0), new(2, 0.25f), new(0.5f, 0.5f), new(2.5f, 0.75f) }),
            new(10, "Triangle", false, new Vector2[] { new(0, 0), new(1, -1.73f), new(2, 0) }),
            new(11, "Square (90)", false, new Vector2[] { new(0, 0), new(1, 0), new(1, 1), new(0, 1) }),
            new(12, "Star", false, new Vector2[] { new(0, -2), new(1.18f, 1.62f), new(-1.9f, -0.62f), new(1.9f, -0.62f), new(-1.18f, 1.62f) }),
            new(13, "Hub and Spoke", false, new Vector2[] { new(0, 0), new(1, 0), new(0, 0), new(0, 1), new(0, 0), new(-1, 0), new(0, 0), new(0, -1) }),
            new(14, "Octagon (45)", false, new Vector2[]
            {
                new(1, 0), new(octagon_diagonal, octagon_diagonal), new(0, 1), new(-octagon_diagonal, octagon_diagonal),
                new(-1, 0), new(-octagon_diagonal, -octagon_diagonal), new(0, -1), new(octagon_diagonal, -octagon_diagonal)
            }),
            new(15, "Spiral", true, new Vector2[]
            {
                new(-0.42f, -1.02f), new(0.63f, -1.17f), new(1.43f, -0.5f), new(1.6f, 0.52f), new(1.13f, 1.44f),
                new(0.25f, 1.95f), new(-0.77f, 1.95f), new(-1.67f, 1.46f), new(-2.25f, 0.63f), new(-2.41f, -0.38f)
            }),
        };

        [Test]
        public void TestAllShapesResembleTargetPattern()
        {
            var pathPts = new List<Vector2>();

            // Coverage check: even slider-heavy maps (1341554, 801165) must have jump runs shaped.
            foreach (string name in beatmaps)
            {
                var beatmap = apply(name, 1, 1 << 11);
                var runs = exactJumpRuns(beatmap).ToList();
                Assert.That(runs.Count, Is.GreaterThanOrEqualTo(30), $"{name} should have shaped jump runs");
            }

            // Shape fidelity & slider safety across all 16 patterns.
            foreach (var shape in shapes)
            {
                int runs = 0, good = 0, outOfBoundsSliders = 0;
                var residuals = new List<double>();

                foreach (string name in beatmaps)
                {
                    var beatmap = apply(name, 1, 1 << shape.Index);
                    var objects = beatmap.HitObjects.Cast<OsuHitObject>().ToList();

                    foreach (var (start, end) in exactJumpRuns(beatmap))
                    {
                        runs++;
                        int m = Math.Min(end - start, shape.Points.Length);
                        var pPos = new Vector2[m];
                        var qPts = new Vector2[m];
                        for (int k = 0; k < m; k++)
                        {
                            pPos[k] = objects[start + k].Position;
                            qPts[k] = shape.Points[k];
                        }

                        double d = procrustesResidual(pPos, qPts);
                        residuals.Add(d);
                        if (d < 0.15)
                            good++;

                        for (int k = start; k < end; k++)
                        {
                            if (objects[k] is not Slider s)
                                continue;

                            s.Path.GetPathToProgress(pathPts, 0, 1);
                            foreach (var pt in pathPts)
                            {
                                var w = s.Position + pt;
                                if (w.X < -0.5f || w.X > 512.5f || w.Y < -0.5f || w.Y > 384.5f)
                                {
                                    outOfBoundsSliders++;
                                    break;
                                }
                            }
                        }
                    }
                }

                residuals.Sort();
                double medD = residuals[residuals.Count / 2];
                double pctGood = 100.0 * good / runs;
                Assert.That(pctGood, Is.GreaterThan(95.0), $"{shape.Name}: only {pctGood:F1}% of runs matched (d < 0.15)");
                Assert.That(medD, Is.LessThan(0.05), $"{shape.Name}: median Procrustes residual {medD:F3}");
                Assert.That(outOfBoundsSliders, Is.EqualTo(0), $"{shape.Name}: {outOfBoundsSliders} sliders fell outside playfield bounds");
            }
        }

        [Test]
        public void TestLiveReapplicationIsDeterministic()
        {
            foreach (string name in beatmaps)
            {
                using var stream = typeof(OsuModRandomV2JumpMetricsTest).Assembly.GetManifestResourceStream($"osu.Game.Rulesets.Osu.Tests.Resources.Testing.Beatmaps.{name}.osu")!;
                using var reader = new LineBufferedReader(stream);
                var decoded = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
                decoded.BeatmapInfo.Ruleset = new OsuRuleset().RulesetInfo;
                var playable = new FlatWorkingBeatmap(decoded).GetPlayableBeatmap(new OsuRuleset().RulesetInfo);

                var mod = new OsuModRandomV2();
                mod.Seed.Value = 42;
                mod.CustomAngle.Value = true;
                mod.Angle.Value = OsuModRandomV2.AngleEnum.Custom;
                mod.JumpPatterns.Value = 0xFFFF;
                mod.MirrorResponses.Value = true;
                mod.ProgressiveSpacing.Value = true;

                mod.ApplyToBeatmap(playable);
                var firstPos = playable.HitObjects.Cast<OsuHitObject>().Select(o => (o.Position, o.EndPosition)).ToArray();

                mod.ApplyToBeatmap(playable);
                var secondPos = playable.HitObjects.Cast<OsuHitObject>().Select(o => (o.Position, o.EndPosition)).ToArray();

                for (int i = 0; i < firstPos.Length; i++)
                {
                    Assert.That(Vector2.Distance(firstPos[i].Position, secondPos[i].Position), Is.LessThan(1e-3f), $"{name} obj {i} pos");
                    Assert.That(Vector2.Distance(firstPos[i].EndPosition, secondPos[i].EndPosition), Is.LessThan(1e-3f), $"{name} obj {i} endPos");
                }
            }
        }

        [Test]
        [Explicit]
        public void DiagnoseJumpPatterns()
        {
            TestContext.Out.WriteLine("=== MAP COVERAGE & RUN STRUCTURE ===");
            foreach (string name in beatmaps)
            {
                var beatmap = apply(name, 1, 1 << 11);
                analyzeMapStructure(name, beatmap);
            }

            TestContext.Out.WriteLine();
            TestContext.Out.WriteLine("=== PER-SHAPE PROCRUSTES METRICS (4 maps x 3 seeds, Position vs StackedPosition) ===");
            TestContext.Out.WriteLine($"{"Shape",-15} {"Runs",4} {"Hij",3} {"MedD",6} {"StckD",6} {"<0.08",6} {"<0.15",6} {"St<15",6} {"Clamp%",6} {"Ovlp%",6} {"MedStep",7} {"MaxStep",7}");

            foreach (var shape in shapes)
            {
                var posResiduals = new List<double>();
                var stackedResiduals = new List<double>();
                var medSteps = new List<double>();
                int runs = 0, hijacked = 0, clampedRuns = 0, overlapRuns = 0, stackedNotes = 0, totalRunNotes = 0;
                double maxStackOffset = 0;

                foreach (string name in beatmaps)
                {
                    for (int seed = 1; seed <= 3; seed++)
                    {
                        var beatmap = apply(name, seed, 1 << shape.Index);
                        var objects = beatmap.HitObjects.Cast<OsuHitObject>().ToList();
                        float radius = (float)objects[0].Radius;

                        foreach (var (start, end) in exactJumpRuns(beatmap))
                        {
                            runs++;
                            int count = end - start - 1;
                            int rapidCount = 0;
                            for (int i = 0; i < count; i++)
                            {
                                int idx = start + i + 1;
                                double bl = beatmap.ControlPointInfo.TimingPointAt(objects[idx].StartTime).BeatLength;
                                if (objects[idx].StartTime - objects[idx - 1].StartTime + 1 < bl / 2)
                                    rapidCount++;
                            }

                            if (rapidCount >= 2 && rapidCount * 2 >= count)
                                hijacked++;

                            int m = Math.Min(end - start, shape.Points.Length);
                            var pPos = new Vector2[m];
                            var pStacked = new Vector2[m];
                            var qPts = new Vector2[m];

                            for (int k = 0; k < m; k++)
                            {
                                pPos[k] = objects[start + k].Position;
                                pStacked[k] = objects[start + k].StackedPosition;
                                qPts[k] = shape.Points[k];
                            }

                            posResiduals.Add(procrustesResidual(pPos, qPts));
                            stackedResiduals.Add(procrustesResidual(pStacked, qPts));

                            bool anyClamped = false;
                            var steps = new List<double>();
                            for (int k = start; k < end; k++)
                            {
                                totalRunNotes++;
                                if (objects[k].StackHeight != 0)
                                {
                                    stackedNotes++;
                                    maxStackOffset = Math.Max(maxStackOffset, objects[k].StackOffset.Length);
                                }

                                var p = objects[k].Position;
                                if (p.X <= 0.01f || p.X >= 511.99f || p.Y <= 0.01f || p.Y >= 383.99f)
                                    anyClamped = true;

                                if (k > start)
                                    steps.Add(Vector2.Distance(objects[k - 1].Position, p));
                            }

                            if (anyClamped)
                                clampedRuns++;

                            steps.Sort();
                            double medStep = steps[steps.Count / 2];
                            medSteps.Add(medStep);
                            if (medStep < 1.5f * radius)
                                overlapRuns++;
                        }
                    }
                }

                posResiduals.Sort();
                stackedResiduals.Sort();
                medSteps.Sort();

                double medD = posResiduals.Count > 0 ? posResiduals[posResiduals.Count / 2] : 0;
                double medSD = stackedResiduals.Count > 0 ? stackedResiduals[stackedResiduals.Count / 2] : 0;
                double pct08 = runs > 0 ? 100.0 * posResiduals.Count(d => d < 0.08) / runs : 0;
                double pct15 = runs > 0 ? 100.0 * posResiduals.Count(d => d < 0.15) / runs : 0;
                double pctSt15 = runs > 0 ? 100.0 * stackedResiduals.Count(d => d < 0.15) / runs : 0;
                double clampPct = runs > 0 ? 100.0 * clampedRuns / runs : 0;
                double ovlpPct = runs > 0 ? 100.0 * overlapRuns / runs : 0;
                double mStep = medSteps.Count > 0 ? medSteps[medSteps.Count / 2] : 0;
                double maxStep = medSteps.Count > 0 ? medSteps[^1] : 0;

                TestContext.Out.WriteLine($"{shape.Name,-15} {runs,4} {hijacked,3} {medD,6:F3} {medSD,6:F3} {pct08,5:F1}% {pct15,5:F1}% {pctSt15,5:F1}% {clampPct,5:F1}% {ovlpPct,5:F1}% {mStep,7:F1} {maxStep,7:F1}");

                if (shape.Index == 11)
                    TestContext.Out.WriteLine($"  (Square stack info: {stackedNotes}/{totalRunNotes} notes have StackHeight!=0, max StackOffset={maxStackOffset:F1}px)");
            }

            TestContext.Out.WriteLine();
            TestContext.Out.WriteLine("=== SAMPLE RUN DUMPS ===");
            foreach (int shapeIdx in new[] { 11, 1, 0, 12, 6 })
            {
                var shape = shapes[shapeIdx];
                TestContext.Out.WriteLine($"--- {shape.Name} ---");
                int dumped = 0;
                foreach (string name in beatmaps)
                {
                    var beatmap = apply(name, 1, 1 << shapeIdx);
                    var objects = beatmap.HitObjects.Cast<OsuHitObject>().ToList();
                    foreach (var (start, end) in exactJumpRuns(beatmap))
                    {
                        if (dumped >= 4)
                            break;

                        int m = Math.Min(end - start, shape.Points.Length);
                        var pPos = Enumerable.Range(start, m).Select(i => objects[i].Position).ToArray();
                        var pStacked = Enumerable.Range(start, m).Select(i => objects[i].StackedPosition).ToArray();
                        var qPts = shape.Points.Take(m).ToArray();
                        double d = procrustesResidual(pPos, qPts);
                        double ds = procrustesResidual(pStacked, qPts);
                        var stepLens = Enumerable.Range(start + 1, end - start - 1)
                            .Select(i => Vector2.Distance(objects[i - 1].Position, objects[i].Position))
                            .ToArray();
                        var angles = new List<string>();
                        for (int i = start + 1; i < end - 1; i++)
                        {
                            Vector2 a = objects[i].Position - objects[i - 1].Position;
                            Vector2 b = objects[i + 1].Position - objects[i].Position;
                            float deg = a.Length > 1e-3f && b.Length > 1e-3f
                                ? MathF.Acos(Math.Clamp(Vector2.Dot(a, b) / (a.Length * b.Length), -1f, 1f)) * 180f / MathF.PI
                                : 0f;
                            angles.Add($"{deg:F0}d");
                        }

                        string coords = string.Join(" -> ", Enumerable.Range(start, end - start).Select(i => $"({objects[i].Position.X:F0},{objects[i].Position.Y:F0})[sh={objects[i].StackHeight}]"));
                        TestContext.Out.WriteLine($"  map={name} [{start}..{end}) len={end - start} d={d:F3} stD={ds:F3} steps=[{string.Join(",", stepLens.Select(s => $"{s:F0}"))}] turns=[{string.Join(",", angles)}]");
                        TestContext.Out.WriteLine($"    pts: {coords}");
                        dumped++;
                    }
                }
            }
        }

        [Test]
        [Explicit]
        public void DiagnoseFailuresAndModes()
        {
            TestContext.Out.WriteLine("=== INSPECT FAILING RUNS (d >= 0.15) FOR SQUARE (11), STAR (12), ZIGZAG (7), OCTAGON (14) ===");
            foreach (int shapeIdx in new[] { 11, 12, 7, 14 })
            {
                var shape = shapes[shapeIdx];
                int total = 0, fail = 0, failHasRapid = 0, failHasZeroJump = 0, failClamped = 0;
                int dumped = 0;

                foreach (string name in beatmaps)
                {
                    var beatmap = apply(name, 1, 1 << shapeIdx);
                    var objects = beatmap.HitObjects.Cast<OsuHitObject>().ToList();
                    foreach (var (start, end) in exactJumpRuns(beatmap))
                    {
                        total++;
                        int m = Math.Min(end - start, shape.Points.Length);
                        var pPos = Enumerable.Range(start, m).Select(i => objects[i].Position).ToArray();
                        var qPts = shape.Points.Take(m).ToArray();
                        double d = procrustesResidual(pPos, qPts);
                        if (d < 0.15)
                            continue;

                        fail++;
                        bool hasRapid = false;
                        bool anyZero = false;
                        bool clamped = false;
                        var gaps = new List<string>();
                        var lens = new List<string>();
                        for (int k = start; k < end; k++)
                        {
                            var p = objects[k].Position;
                            if (p.X <= 0.01f || p.X >= 511.99f || p.Y <= 0.01f || p.Y >= 383.99f)
                                clamped = true;
                            if (k > start)
                            {
                                double bl = beatmap.ControlPointInfo.TimingPointAt(objects[k].StartTime).BeatLength;
                                double g = objects[k].StartTime - objects[k - 1].StartTime;
                                if (g + 1 < bl / 2)
                                    hasRapid = true;
                                float dist = Vector2.Distance(objects[k - 1].Position, p);
                                if (dist < 1f)
                                    anyZero = true;
                                gaps.Add($"{g / bl:F2}b");
                                lens.Add($"{dist:F0}");
                            }
                        }

                        if (hasRapid) failHasRapid++;
                        if (anyZero) failHasZeroJump++;
                        if (clamped) failClamped++;

                        if (dumped < 5)
                        {
                            TestContext.Out.WriteLine($"  {shape.Name} FAIL map={name} [{start}..{end}) len={end - start} d={d:F3} rapid={hasRapid} zero={anyZero} clamp={clamped}");
                            TestContext.Out.WriteLine($"    gaps=[{string.Join(",", gaps)}] lens=[{string.Join(",", lens)}]");
                            dumped++;
                        }
                    }
                }

                TestContext.Out.WriteLine($"  SUMMARY {shape.Name}: fail={fail}/{total} (hasRapid={failHasRapid}, hasZero={failHasZeroJump}, clamped={failClamped})");
            }

            TestContext.Out.WriteLine();
            TestContext.Out.WriteLine("=== CHECK SHARED-LIST (v1 applyPatterns) & SPACING MULTIPLIERS FOR SQUARE (11) & LADDER (0) ===");
            foreach (var (label, configure) in new (string, Action<OsuModRandomV2>)[]
                     {
                         ("v2 JumpPatterns (default)", m => { m.SeparatePatterns.Value = true; m.JumpPatterns.Value = 1 << 11; }),
                         ("v1 PatternMask (shared)", m => { m.SeparatePatterns.Value = false; m.PatternMask.Value = 1 << 11; }),
                         ("v2 AimDist=1.5", m => { m.SeparatePatterns.Value = true; m.JumpPatterns.Value = 1 << 11; m.AimDistanceMultiplier.Value = 1.5f; }),
                         ("v2 AimDist=2.0", m => { m.SeparatePatterns.Value = true; m.JumpPatterns.Value = 1 << 11; m.AimDistanceMultiplier.Value = 2.0f; }),
                         ("v2 ExpoJumps=true Aim=2.0", m => { m.SeparatePatterns.Value = true; m.JumpPatterns.Value = 1 << 11; m.ExpoJumps.Value = true; m.AimDistanceMultiplier.Value = 2.0f; }),
                         ("v2 ApplyThresh=true Div=2", m => { m.SeparatePatterns.Value = true; m.JumpPatterns.Value = 1 << 11; m.ApplyThresholdToPatterns.Value = true; m.Divisor.Value = 2; }),
                         ("v2 ApplyThresh=true Div=4", m => { m.SeparatePatterns.Value = true; m.JumpPatterns.Value = 1 << 11; m.ApplyThresholdToPatterns.Value = true; m.Divisor.Value = 4; }),
                     })
            {
                var shape = shapes[11];
                int runs = 0, good = 0, clamped = 0;
                var steps = new List<double>();
                foreach (string name in beatmaps)
                {
                    var mod = new OsuModRandomV2();
                    mod.Seed.Value = 1;
                    mod.CustomAngle.Value = true;
                    mod.Angle.Value = OsuModRandomV2.AngleEnum.Custom;
                    configure(mod);

                    var beatmap = applyMod(name, mod);
                    var objects = beatmap.HitObjects.Cast<OsuHitObject>().ToList();
                    foreach (var (start, end) in exactJumpRuns(beatmap))
                    {
                        runs++;
                        int m = Math.Min(end - start, shape.Points.Length);
                        double d = procrustesResidual(
                            Enumerable.Range(start, m).Select(i => objects[i].Position).ToArray(),
                            shape.Points.Take(m).ToArray());
                        if (d < 0.15) good++;
                        if (Enumerable.Range(start, end - start).Any(k => objects[k].Position.X <= 0.01f || objects[k].Position.X >= 511.99f || objects[k].Position.Y <= 0.01f || objects[k].Position.Y >= 383.99f))
                            clamped++;
                        for (int k = start + 1; k < end; k++)
                            steps.Add(Vector2.Distance(objects[k - 1].Position, objects[k].Position));
                    }
                }
                steps.Sort();
                TestContext.Out.WriteLine($"  {label,-28} runs={runs} <0.15={100.0 * good / Math.Max(1, runs):F1}% clamp={100.0 * clamped / Math.Max(1, runs):F1}% medStep={(steps.Count > 0 ? steps[steps.Count / 2] : 0):F1}");
            }

            TestContext.Out.WriteLine();
            TestContext.Out.WriteLine("=== CHECK LONG RUNS (runLen > shapePoints) SECOND HALF & OVERLAPS ===");
            foreach (int shapeIdx in new[] { 0, 1, 7, 10, 11, 12, 14 })
            {
                var shape = shapes[shapeIdx];
                int longRuns = 0, revisitNotes = 0, totalLongNotes = 0;
                foreach (string name in beatmaps)
                {
                    var beatmap = apply(name, 1, 1 << shapeIdx);
                    var objects = beatmap.HitObjects.Cast<OsuHitObject>().ToList();
                    float radius = (float)objects[0].Radius;
                    foreach (var (start, end) in exactJumpRuns(beatmap))
                    {
                        if (end - start <= shape.Points.Length)
                            continue;
                        longRuns++;
                        for (int k = start + 2; k < end; k++)
                        {
                            totalLongNotes++;
                            for (int q = start; q < k - 1; q++)
                            {
                                if (Vector2.Distance(objects[q].Position, objects[k].Position) < 0.5f * radius)
                                {
                                    revisitNotes++;
                                    break;
                                }
                            }
                        }
                    }
                }
                TestContext.Out.WriteLine($"  {shape.Name,-15} longRuns={longRuns,3} exactStack/Revisit(<0.5r)={revisitNotes}/{totalLongNotes} ({(totalLongNotes > 0 ? 100.0 * revisitNotes / totalLongNotes : 0):F1}%)");
            }
        }

        [Test]
        [Explicit]
        public void DiagnoseSlidersAndDoubles()
        {
            TestContext.Out.WriteLine("=== SLIDER CHARACTERISTICS & COVERAGE POLICIES ===");
            foreach (string name in beatmaps)
            {
                var beatmap = apply(name, 1, 1 << 11);
                var objects = beatmap.HitObjects.Cast<OsuHitObject>().ToList();
                var sliders = objects.OfType<Slider>().ToList();

                int durLe05 = 0, durLe10 = 0, durLe15 = 0, durGt15 = 0;
                int spanLe80 = 0, spanLe160 = 0, spanGt160 = 0;
                foreach (var s in sliders)
                {
                    double bl = beatmap.ControlPointInfo.TimingPointAt(s.StartTime).BeatLength;
                    double beats = s.Duration / bl;
                    if (beats <= 0.55) durLe05++;
                    else if (beats <= 1.05) durLe10++;
                    else if (beats <= 1.55) durLe15++;
                    else durGt15++;

                    float span = Vector2.Distance(s.Position, s.EndPosition);
                    if (span <= 80) spanLe80++;
                    else if (span <= 160) spanLe160++;
                    else spanGt160++;
                }

                // Count non-rapid objects (outside 3+ rapid runs)
                var inRapid = new bool[objects.Count];
                for (int i = 0; i < objects.Count;)
                {
                    if (objects[i] is HitCircle && startsRapidRun(beatmap, i))
                    {
                        int j = i + 1;
                        while (j < objects.Count && isPatternRapidPair(beatmap, j - 1, j))
                            j++;
                        for (int k = i; k < j; k++) inRapid[k] = true;
                        i = j;
                    }
                    else i++;
                }

                int totalJumpCircles = 0, totalNonRapidObjs = 0;
                for (int i = 0; i < objects.Count; i++)
                {
                    if (objects[i] is Spinner || inRapid[i]) continue;
                    totalNonRapidObjs++;
                    if (objects[i] is HitCircle) totalJumpCircles++;
                }

                // Policy 0: Circles only (current)
                // Policy 1: Circles + up to 1 trailing slider (C-C-C-S)
                // Policy 2: Circles + short sliders (dur <= 0.75b)
                // Policy 3: Circles + sliders (dur <= 1.1b)
                // Policy 4: Circles + all sliders (gap from prev EndTime < 1.25b)
                (int runs, int objs, int circles) evalPolicy(Func<OsuHitObject, double, bool> allowMidSlider, bool allowTrailingSlider, bool splitOnRapidStep)
                {
                    int runs = 0, runObjs = 0, runCircles = 0;
                    for (int start = 0; start < objects.Count;)
                    {
                        if (objects[start] is Spinner || inRapid[start])
                        {
                            start++;
                            continue;
                        }

                        if (objects[start] is Slider s0)
                        {
                            double bl0 = beatmap.ControlPointInfo.TimingPointAt(s0.StartTime).BeatLength;
                            if (!allowMidSlider(s0, bl0))
                            {
                                start++;
                                continue;
                            }
                        }

                        int end = start + 1;
                        while (end < objects.Count && !inRapid[end] && objects[end] is not Spinner)
                        {
                            var prev = objects[end - 1];
                            var curr = objects[end];
                            double bl = beatmap.ControlPointInfo.TimingPointAt(curr.StartTime).BeatLength;
                            double gap = curr.StartTime - prev.GetEndTime();
                            if (gap >= bl * 1.25)
                                break;
                            if (splitOnRapidStep && prev is HitCircle && curr is HitCircle && curr.StartTime - prev.StartTime + 1 < bl / 2)
                                break;
                            if (end - start >= 8 && gap + 1 >= bl / 2 && (curr.NewCombo || isHitObjectOnBeat(beatmap.ControlPointInfo.TimingPointAt(curr.StartTime), curr, true)))
                                break;

                            if (curr is Slider s)
                            {
                                if (allowMidSlider(s, bl))
                                {
                                    end++;
                                    continue;
                                }
                                if (allowTrailingSlider)
                                {
                                    end++;
                                    break;
                                }
                                break;
                            }

                            end++;
                        }

                        if (end - start >= 4)
                        {
                            runs++;
                            runObjs += end - start;
                            for (int k = start; k < end; k++)
                                if (objects[k] is HitCircle)
                                    runCircles++;
                        }

                        start = end;
                    }
                    return (runs, runObjs, runCircles);
                }

                var p0 = evalPolicy((_, _) => false, false, false);
                var p0s = evalPolicy((_, _) => false, false, true);
                var p1 = evalPolicy((_, _) => false, true, true);
                var p2 = evalPolicy((o, bl) => o is Slider s && s.Duration <= bl * 0.75 + 1, true, true);
                var p3 = evalPolicy((o, bl) => o is Slider s && s.Duration <= bl * 1.05 + 1, true, true);
                var p4 = evalPolicy((o, _) => o is Slider, true, true);

                TestContext.Out.WriteLine($"map {name}: sliders={sliders.Count} (<=0.5b:{durLe05} <=1b:{durLe10} <=1.5b:{durLe15} >1.5b:{durGt15} | endSpan <=80:{spanLe80} <=160:{spanLe160} >160:{spanGt160})");
                TestContext.Out.WriteLine($"  P0 circles only:         runs={p0.runs,3} objs={p0.objs,4}/{totalNonRapidObjs} ({100.0 * p0.objs / totalNonRapidObjs,5:F1}%) jumpC={p0.circles,3}/{totalJumpCircles} ({100.0 * p0.circles / totalJumpCircles,5:F1}%)");
                TestContext.Out.WriteLine($"  P0s circles(splitDbl):   runs={p0s.runs,3} objs={p0s.objs,4}/{totalNonRapidObjs} ({100.0 * p0s.objs / totalNonRapidObjs,5:F1}%) jumpC={p0s.circles,3}/{totalJumpCircles} ({100.0 * p0s.circles / totalJumpCircles,5:F1}%)");
                TestContext.Out.WriteLine($"  P1 +trailing slider:     runs={p1.runs,3} objs={p1.objs,4}/{totalNonRapidObjs} ({100.0 * p1.objs / totalNonRapidObjs,5:F1}%) jumpC={p1.circles,3}/{totalJumpCircles} ({100.0 * p1.circles / totalJumpCircles,5:F1}%)");
                TestContext.Out.WriteLine($"  P2 +sliders<=0.75b:      runs={p2.runs,3} objs={p2.objs,4}/{totalNonRapidObjs} ({100.0 * p2.objs / totalNonRapidObjs,5:F1}%) jumpC={p2.circles,3}/{totalJumpCircles} ({100.0 * p2.circles / totalJumpCircles,5:F1}%)");
                TestContext.Out.WriteLine($"  P3 +sliders<=1.0b:       runs={p3.runs,3} objs={p3.objs,4}/{totalNonRapidObjs} ({100.0 * p3.objs / totalNonRapidObjs,5:F1}%) jumpC={p3.circles,3}/{totalJumpCircles} ({100.0 * p3.circles / totalJumpCircles,5:F1}%)");
                TestContext.Out.WriteLine($"  P4 +all sliders:         runs={p4.runs,3} objs={p4.objs,4}/{totalNonRapidObjs} ({100.0 * p4.objs / totalNonRapidObjs,5:F1}%) jumpC={p4.circles,3}/{totalJumpCircles} ({100.0 * p4.circles / totalJumpCircles,5:F1}%)");
            }
        }

        [Test]
        [Explicit]
        public void CheckNonJumpInvariance()
        {
            // Explicit: record with the old build (WRITE_BASELINE=1), then check with the new one.
            string baselinePath = Environment.GetEnvironmentVariable("RV2_JUMP_BASELINE") ?? Path.Combine(Path.GetTempPath(), "rv2-nonjump-baseline.txt");

            var cases = new (string Name, Action<OsuModRandomV2> Config)[]
            {
                ("no_patterns", m => { m.CustomAngle.Value = false; }),
                ("fixed_angle_90", m => { m.CustomAngle.Value = true; m.Angle.Value = OsuModRandomV2.AngleEnum.Ninety; }),
                ("stream_only_square", m => { m.CustomAngle.Value = true; m.Angle.Value = OsuModRandomV2.AngleEnum.Custom; m.StreamPatterns.Value = 1 << 11; }),
                ("stream_only_literal_star", m => { m.CustomAngle.Value = true; m.Angle.Value = OsuModRandomV2.AngleEnum.Custom; m.StreamPatterns.Value = 1 << 12; m.LiteralStreamPatterns.Value = true; }),
                ("stream_only_all_literal", m => { m.CustomAngle.Value = true; m.Angle.Value = OsuModRandomV2.AngleEnum.Custom; m.StreamPatterns.Value = 0xFFFF; m.LiteralStreamPatterns.Value = true; }),
                ("burst_only_square_1x", m => { m.CustomAngle.Value = true; m.Angle.Value = OsuModRandomV2.AngleEnum.Custom; m.BurstPatterns.Value = 1 << 11; }),
                ("burst_only_star_2x", m => { m.CustomAngle.Value = true; m.Angle.Value = OsuModRandomV2.AngleEnum.Custom; m.BurstPatterns.Value = 1 << 12; m.BurstDistanceMultiplier.Value = 2f; }),
                ("stream_and_burst_mirror_prog", m => { m.CustomAngle.Value = true; m.Angle.Value = OsuModRandomV2.AngleEnum.Custom; m.StreamPatterns.Value = 1 << 7 | 1 << 11; m.BurstPatterns.Value = 1 << 1 | 1 << 12; m.MirrorResponses.Value = true; m.ProgressiveSpacing.Value = true; m.BurstDistanceMultiplier.Value = 1.8f; }),
            };

            var lines = new List<string>();
            foreach (var (caseName, cfg) in cases)
            {
                foreach (string mapName in beatmaps)
                {
                    var mod = new OsuModRandomV2();
                    mod.Seed.Value = 7;
                    cfg(mod);
                    var b = applyMod(mapName, mod);
                    ulong hash = 14695981039346656037UL;
                    foreach (OsuHitObject obj in b.HitObjects)
                    {
                        hash = fnv(hash, BitConverter.SingleToInt32Bits(obj.Position.X));
                        hash = fnv(hash, BitConverter.SingleToInt32Bits(obj.Position.Y));
                        hash = fnv(hash, BitConverter.SingleToInt32Bits(obj.EndPosition.X));
                        hash = fnv(hash, BitConverter.SingleToInt32Bits(obj.EndPosition.Y));
                    }
                    lines.Add($"{caseName}|{mapName}|{hash:X16}");
                }
            }

            if (Environment.GetEnvironmentVariable("WRITE_BASELINE") == "1")
            {
                File.WriteAllLines(baselinePath, lines);
                TestContext.Out.WriteLine($"Wrote {lines.Count} baseline hashes to {baselinePath}");
                return;
            }

            Assert.That(File.Exists(baselinePath), Is.True, "Baseline file missing");
            var expected = File.ReadAllLines(baselinePath);
            Assert.That(lines, Is.EqualTo(expected), "Non-jump output diverged from HEAD baseline!");
            TestContext.Out.WriteLine($"All {lines.Count} non-jump invariance hashes match HEAD bit-for-bit.");
        }

        private static ulong fnv(ulong h, int v) => (h ^ (uint)v) * 1099511628211UL;

        [Test]
        [Explicit]
        public void DiagnoseZigzagAndSliders()
        {
            TestContext.Out.WriteLine("=== ZIGZAG NON-ALTERNATING TURNS BREAKDOWN ===");
            int totalTurns = 0, altTurns = 0, atRunBoundary = 0, atChunkBoundary = 0, insideChunk = 0;
            foreach (string name in beatmaps)
            {
                var beatmap = apply(name, 1, 1 << 7);
                var objects = beatmap.HitObjects.Cast<OsuHitObject>().ToList();
                var realRuns = exactJumpRuns(beatmap).ToList();

                // Replicate OsuModRandomV2JumpPatternTest.jumpRuns
                bool jumpPair(int i)
                {
                    if (objects[i - 1] is not HitCircle || objects[i] is not HitCircle)
                        return false;
                    double beat = beatmap.ControlPointInfo.TimingPointAt(objects[i].StartTime).BeatLength;
                    double gap = objects[i].StartTime - objects[i - 1].StartTime;
                    return gap + 1 >= beat / 2 && gap < beat * 1.25;
                }

                for (int start = 0; start < objects.Count;)
                {
                    int end = start + 1;
                    while (end < objects.Count && end - start < 8 && jumpPair(end))
                        end++;
                    bool fastAround = (start > 0 && objects[start - 1] is HitCircle && objects[start].StartTime - objects[start - 1].StartTime + 1 < beatmap.ControlPointInfo.TimingPointAt(objects[start].StartTime).BeatLength / 2)
                                      || (end < objects.Count && objects[end] is HitCircle && objects[end].StartTime - objects[end - 1].StartTime + 1 < beatmap.ControlPointInfo.TimingPointAt(objects[end].StartTime).BeatLength / 2);

                    if (end - start >= 4 && !fastAround && (start == 0 || !jumpPair(start)))
                    {
                        float? prevTurn = null;
                        for (int k = start + 1; k + 1 < end; k++)
                        {
                            Vector2 a = objects[k].Position - objects[k - 1].Position;
                            Vector2 b = objects[k + 1].Position - objects[k].Position;
                            float turn = a.X * b.Y - a.Y * b.X;
                            if (prevTurn.HasValue)
                            {
                                totalTurns++;
                                if (Math.Sign(turn) != Math.Sign(prevTurn.Value))
                                    altTurns++;
                                else
                                {
                                    // Find which real run(s) contain k-2..k+1
                                    var r1 = realRuns.FirstOrDefault(r => k - 2 >= r.Start && k - 2 < r.End);
                                    var r2 = realRuns.FirstOrDefault(r => k + 1 >= r.Start && k + 1 < r.End);
                                    if (r1 != r2 || r1 == default)
                                        atRunBoundary++;
                                    else
                                    {
                                        int runLen = r1.End - r1.Start - 1;
                                        if (runLen >= 8)
                                            atChunkBoundary++;
                                        else
                                            insideChunk++;
                                    }
                                }
                            }
                            prevTurn = turn;
                        }
                    }

                    start = end;
                }
            }
            TestContext.Out.WriteLine($"Zigzag turns: {altTurns}/{totalTurns} ({100.0 * altTurns / Math.Max(1, totalTurns):F1}%) | failures: atRunBoundary={atRunBoundary}, atChunkBoundary={atChunkBoundary}, insideChunk={insideChunk}");

            TestContext.Out.WriteLine();
            TestContext.Out.WriteLine("=== SLIDER BOUNDS & JUMP DISTANCE AUDIT (Square 11, Ladder 0, Zigzag 7) ===");
            foreach (int shapeIdx in new[] { 11, 0, 7 })
            {
                int totalSliders = 0, outOfBounds = 0, stretchedDoubles = 0, totalDoubles = 0;
                var tailToNext = new List<double>();
                var pathPts = new List<Vector2>();

                foreach (string name in beatmaps)
                {
                    var orig = apply(name, 1, 0);
                    var origObjs = orig.HitObjects.Cast<OsuHitObject>().ToList();
                    var modBeatmap = apply(name, 1, 1 << shapeIdx);
                    var objs = modBeatmap.HitObjects.Cast<OsuHitObject>().ToList();

                    foreach (var (start, end) in exactJumpRuns(modBeatmap))
                    {
                        for (int k = start; k < end; k++)
                        {
                            if (objs[k] is Slider s)
                            {
                                totalSliders++;
                                s.Path.GetPathToProgress(pathPts, 0, 1);
                                bool oob = false;
                                foreach (var pt in pathPts)
                                {
                                    var w = s.Position + pt;
                                    if (w.X < -0.5f || w.X > 512.5f || w.Y < -0.5f || w.Y > 384.5f)
                                    {
                                        oob = true;
                                        break;
                                    }
                                }
                                if (oob) outOfBounds++;

                                if (k + 1 < end)
                                    tailToNext.Add(Vector2.Distance(s.EndPosition, objs[k + 1].Position));
                            }
                        }

                        if (end < objs.Count && objs[end] is HitCircle && isRapidPairStep(modBeatmap, end))
                        {
                            totalDoubles++;
                            float origDist = Vector2.Distance(origObjs[end - 1].EndPosition, origObjs[end].Position);
                            float newDist = Vector2.Distance(objs[end - 1].EndPosition, objs[end].Position);
                            if (newDist > origDist + 30f)
                                stretchedDoubles++;
                        }
                    }
                }

                tailToNext.Sort();
                double medT = tailToNext.Count > 0 ? tailToNext[tailToNext.Count / 2] : 0;
                double p95T = tailToNext.Count > 0 ? tailToNext[(int)(tailToNext.Count * 0.95)] : 0;
                double maxT = tailToNext.Count > 0 ? tailToNext[^1] : 0;
                TestContext.Out.WriteLine($"  {shapes[shapeIdx].Name,-10}: sliders={totalSliders} OOB={outOfBounds} ({100.0 * outOfBounds / Math.Max(1, totalSliders):F1}%) | tail->next med={medT:F1} p95={p95T:F1} max={maxT:F1} | trailingDoubles stretched={stretchedDoubles}/{totalDoubles}");
            }
        }

        [Test]
        [Explicit]
        public void CheckEdgeCasesAndDumpVisuals()
        {
            // 1. Live re-application (OriginalHitObjectStateStore.Restore + RotateSlider round-trip)
            foreach (string name in beatmaps)
            {
                using var stream = typeof(OsuModRandomV2JumpMetricsTest).Assembly.GetManifestResourceStream($"osu.Game.Rulesets.Osu.Tests.Resources.Testing.Beatmaps.{name}.osu")!;
                using var reader = new LineBufferedReader(stream);
                var decoded = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
                decoded.BeatmapInfo.Ruleset = new OsuRuleset().RulesetInfo;
                var working = new FlatWorkingBeatmap(decoded);
                var playable = working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo);

                var mod = new OsuModRandomV2();
                mod.Seed.Value = 42;
                mod.CustomAngle.Value = true;
                mod.Angle.Value = OsuModRandomV2.AngleEnum.Custom;
                mod.JumpPatterns.Value = 0xFFFF;
                mod.MirrorResponses.Value = true;
                mod.ProgressiveSpacing.Value = true;

                mod.ApplyToBeatmap(playable);
                var firstPos = playable.HitObjects.Cast<OsuHitObject>().Select(o => (o.Position, o.EndPosition)).ToArray();

                mod.ApplyToBeatmap(playable);
                var secondPos = playable.HitObjects.Cast<OsuHitObject>().Select(o => (o.Position, o.EndPosition)).ToArray();

                for (int i = 0; i < firstPos.Length; i++)
                {
                    Assert.That(Vector2.Distance(firstPos[i].Position, secondPos[i].Position), Is.LessThan(1e-3f), $"{name} obj {i} pos");
                    Assert.That(Vector2.Distance(firstPos[i].EndPosition, secondPos[i].EndPosition), Is.LessThan(1e-3f), $"{name} obj {i} endPos");
                }
            }
            TestContext.Out.WriteLine("Live re-application (Restore + RotateSlider): PASS");

            // 2. Check modes: shared list, multi-pattern + MirrorResponses + ProgressiveSpacing, AimDist 0.5 / 2.0, ExpoJumps, InfinitePlayArea, ExtendPlayArea, ApplyThresholdToPatterns
            var modeChecks = new (string Label, Action<OsuModRandomV2> Config, int ExpectedShape)[]
            {
                ("Shared PatternMask (Square)", m => { m.SeparatePatterns.Value = false; m.PatternMask.Value = 1 << 11; }, 11),
                ("AimDist=0.5 (Square)", m => { m.JumpPatterns.Value = 1 << 11; m.AimDistanceMultiplier.Value = 0.5f; }, 11),
                ("AimDist=2.0 (Square)", m => { m.JumpPatterns.Value = 1 << 11; m.AimDistanceMultiplier.Value = 2.0f; }, 11),
                ("ExpoJumps+Aim=2.0 (Ladder)", m => { m.JumpPatterns.Value = 1 << 0; m.ExpoJumps.Value = true; m.AimDistanceMultiplier.Value = 2.0f; }, 0),
                ("InfinitePlayArea (Clusters)", m => { m.JumpPatterns.Value = 1 << 6; m.InfinitePlayArea.Value = true; }, 6),
                ("ExtendPlayArea (Cross)", m => { m.JumpPatterns.Value = 1 << 1; m.ExtendPlayArea.Value = true; }, 1),
                ("Mirror+Prog (Square)", m => { m.JumpPatterns.Value = 1 << 11; m.MirrorResponses.Value = true; m.ProgressiveSpacing.Value = true; }, 11),
                ("ApplyThresh Div=4 (Star)", m => { m.JumpPatterns.Value = 1 << 12; m.ApplyThresholdToPatterns.Value = true; m.Divisor.Value = 4; }, 12),
            };

            foreach (var (label, cfg, shapeIdx) in modeChecks)
            {
                var shape = shapes[shapeIdx];
                int runs = 0, good = 0, nanCount = 0;
                foreach (string name in beatmaps)
                {
                    var mod = new OsuModRandomV2();
                    mod.Seed.Value = 1;
                    mod.CustomAngle.Value = true;
                    mod.Angle.Value = OsuModRandomV2.AngleEnum.Custom;
                    cfg(mod);

                    var b = applyMod(name, mod);
                    var objs = b.HitObjects.Cast<OsuHitObject>().ToList();
                    foreach (var o in objs)
                    {
                        if (!float.IsFinite(o.Position.X) || !float.IsFinite(o.Position.Y) || !float.IsFinite(o.EndPosition.X) || !float.IsFinite(o.EndPosition.Y))
                            nanCount++;
                    }

                    foreach (var (start, end) in exactJumpRuns(b))
                    {
                        runs++;
                        int m = Math.Min(end - start, shape.Points.Length);
                        double d = procrustesResidual(
                            Enumerable.Range(start, m).Select(i => objs[i].Position).ToArray(),
                            shape.Points.Take(m).ToArray());
                        if (d < 0.15) good++;
                    }
                }
                Assert.That(nanCount, Is.EqualTo(0), $"{label} had NaN/Inf positions");
                TestContext.Out.WriteLine($"  {label,-30}: runs={runs,3} <0.15={100.0 * good / Math.Max(1, runs),5:F1}% NaN={nanCount}");
            }

            // 3. Dump JSON coordinates of sample jump runs for visual PNG rendering
            string dumpPath = Environment.GetEnvironmentVariable("RV2_JUMP_DUMP") ?? Path.Combine(Path.GetTempPath(), "rv2-visual-runs.txt");
            var lines = new List<string>();
            var pathPts = new List<Vector2>();
            foreach (var (mapName, shapeIdx) in new[]
                     {
                         ("1124896", 11), ("1341554", 11), ("1124896", 0), ("1124896", 1),
                         ("1124896", 12), ("1124896", 5), ("1124896", 6), ("1124896", 7),
                     })
            {
                var b = apply(mapName, 1, 1 << shapeIdx);
                var objs = b.HitObjects.Cast<OsuHitObject>().ToList();
                var run = exactJumpRuns(b).Skip(1).First();
                lines.Add($"RUN|{shapes[shapeIdx].Name}|{mapName}|{run.Start}|{run.End}|{objs[0].Radius:F1}");
                for (int k = run.Start; k < run.End; k++)
                {
                    var o = objs[k];
                    if (o is Slider s)
                    {
                        s.Path.GetPathToProgress(pathPts, 0, 1);
                        string pts = string.Join(";", pathPts.Select(p => $"{s.Position.X + p.X:F1},{s.Position.Y + p.Y:F1}"));
                        lines.Add($"S|{k - run.Start + 1}|{s.Position.X:F1},{s.Position.Y:F1}|{pts}");
                    }
                    else
                    {
                        lines.Add($"C|{k - run.Start + 1}|{o.Position.X:F1},{o.Position.Y:F1}");
                    }
                }
            }
            File.WriteAllLines(dumpPath, lines);
            TestContext.Out.WriteLine($"Dumped visual runs to {dumpPath}");
        }

        private static IBeatmap applyMod(string name, OsuModRandomV2 mod)
        {
            using var stream = typeof(OsuModRandomV2JumpMetricsTest).Assembly.GetManifestResourceStream($"osu.Game.Rulesets.Osu.Tests.Resources.Testing.Beatmaps.{name}.osu")
                               ?? throw new FileNotFoundException(name);
            using var reader = new LineBufferedReader(stream);
            var beatmap = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
            beatmap.BeatmapInfo.Ruleset = new OsuRuleset().RulesetInfo;

            return new FlatWorkingBeatmap(beatmap).GetPlayableBeatmap(new OsuRuleset().RulesetInfo, new[] { mod });
        }

        private static void analyzeMapStructure(string name, IBeatmap beatmap)
        {
            var objects = beatmap.HitObjects.Cast<OsuHitObject>().ToList();
            int total = objects.Count;
            int circles = objects.Count(o => o is HitCircle);
            int sliders = objects.Count(o => o is Slider);
            int spinners = objects.Count(o => o is Spinner);

            int streamCircles = 0, burstCircles = 0, jumpRunCircles = 0, unshapedJumpCircles = 0;
            int jumpRunCount = 0;
            var lenHist = new Dictionary<int, int>();
            var stopReasons = new Dictionary<string, int>();

            for (int start = 0; start < objects.Count;)
            {
                if (objects[start] is not HitCircle)
                {
                    start++;
                    continue;
                }

                int end = start + 1;
                if (startsRapidRun(beatmap, start))
                {
                    while (end < objects.Count && isPatternRapidPair(beatmap, end - 1, end))
                        end++;
                    if (end - start >= 6)
                        streamCircles += end - start;
                    else
                        burstCircles += end - start;
                }
                else
                {
                    while (end < objects.Count && objects[end] is HitCircle && !isPatternBoundary(beatmap, start, end) && !startsRapidRun(beatmap, end))
                        end++;

                    int len = end - start;
                    int bucket = Math.Min(len, 9);
                    lenHist[bucket] = lenHist.GetValueOrDefault(bucket) + 1;

                    if (len >= 4)
                    {
                        jumpRunCount++;
                        jumpRunCircles += len;
                    }
                    else
                    {
                        unshapedJumpCircles += len;
                    }

                    string reason;
                    if (end >= objects.Count)
                        reason = "EOF";
                    else if (objects[end] is Slider)
                        reason = "Slider";
                    else if (objects[end] is Spinner)
                        reason = "Spinner";
                    else if (startsRapidRun(beatmap, end))
                        reason = "RapidStart";
                    else
                    {
                        double bl = beatmap.ControlPointInfo.TimingPointAt(objects[end].StartTime).BeatLength;
                        double gap = objects[end].StartTime - objects[end - 1].StartTime;
                        reason = gap >= bl * 1.25 ? "Gap>=1.25b" : "Bound8+";
                    }

                    stopReasons[reason] = stopReasons.GetValueOrDefault(reason) + 1;
                }

                start = end;
            }

            // Counterfactual: how many non-rapid objects (circles + slider heads) would be in >=4 runs if sliders didn't break jump runs?
            int cfRunObjs = 0, cfRunCircles = 0, cfRuns = 0;
            for (int start = 0; start < objects.Count;)
            {
                if (objects[start] is Spinner)
                {
                    start++;
                    continue;
                }

                if (objects[start] is HitCircle && startsRapidRun(beatmap, start))
                {
                    int end = start + 1;
                    while (end < objects.Count && isPatternRapidPair(beatmap, end - 1, end))
                        end++;
                    start = end;
                    continue;
                }

                int e = start + 1;
                while (e < objects.Count && objects[e] is not Spinner && !startsRapidRun(beatmap, e))
                {
                    double bl = beatmap.ControlPointInfo.TimingPointAt(objects[e].StartTime).BeatLength;
                    double gap = objects[e].StartTime - objects[e - 1].GetEndTime();
                    if (gap >= bl * 1.25)
                        break;
                    if (e - start >= 8 && gap + 1 >= bl / 2 && objects[e].NewCombo)
                        break;
                    e++;
                }

                if (e - start >= 4)
                {
                    cfRuns++;
                    cfRunObjs += e - start;
                    for (int k = start; k < e; k++)
                        if (objects[k] is HitCircle)
                            cfRunCircles++;
                }

                start = e;
            }

            int totalJumpCircles = jumpRunCircles + unshapedJumpCircles;
            string histStr = string.Join(" ", Enumerable.Range(1, 9).Select(k => $"{(k == 9 ? "9+" : k.ToString())}:{lenHist.GetValueOrDefault(k)}"));
            string stopStr = string.Join(" ", stopReasons.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key}={kv.Value}"));
            TestContext.Out.WriteLine(
                $"map {name}: total={total} (C={circles}, S={sliders}, Sp={spinners}) | streamC={streamCircles} burstC={burstCircles} | "
                + $"jumpC={totalJumpCircles}: IN-RUN={jumpRunCircles} ({(totalJumpCircles > 0 ? 100.0 * jumpRunCircles / totalJumpCircles : 0):F1}% in {jumpRunCount} runs), unshaped={unshapedJumpCircles}");
            TestContext.Out.WriteLine($"  jump run lengths: {histStr}");
            TestContext.Out.WriteLine($"  jump run ended by: {stopStr}");
            TestContext.Out.WriteLine($"  if sliders allowed in runs: {cfRuns} runs, {cfRunObjs} objs ({cfRunCircles}/{totalJumpCircles} = {(totalJumpCircles > 0 ? 100.0 * cfRunCircles / totalJumpCircles : 0):F1}% of jump circles)");
        }

        private static double procrustesResidual(Vector2[] p, Vector2[] q)
        {
            int n = p.Length;
            if (n < 2)
                return 0;

            Vector2 mp = Vector2.Zero, mq = Vector2.Zero;
            for (int i = 0; i < n; i++)
            {
                mp += p[i];
                mq += q[i];
            }
            mp /= n;
            mq /= n;

            double np = 0, nq = 0;
            for (int i = 0; i < n; i++)
            {
                np += (p[i] - mp).LengthSquared;
                nq += (q[i] - mq).LengthSquared;
            }

            if (np < 1e-6 || nq < 1e-6)
                return 1;

            double invNp = 1.0 / Math.Sqrt(np);
            double invNq = 1.0 / Math.Sqrt(nq);

            double bestSim = 0;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                double a = 0, b = 0;
                for (int i = 0; i < n; i++)
                {
                    double px = (p[i].X - mp.X) * invNp;
                    double py = (p[i].Y - mp.Y) * invNp;
                    double qx = (q[i].X - mq.X) * invNq;
                    double qy = (q[i].Y - mq.Y) * invNq * sign;
                    a += px * qx + py * qy;
                    b += px * qy - py * qx;
                }

                double sim = Math.Sqrt(a * a + b * b);
                if (sim > bestSim)
                    bestSim = sim;
            }

            bestSim = Math.Min(1.0, bestSim);
            return Math.Sqrt(Math.Max(0.0, 1.0 - bestSim * bestSim));
        }

        private static IBeatmap apply(string name, int seed, int jumpPatterns)
        {
            var mod = new OsuModRandomV2();
            mod.Seed.Value = seed;
            mod.CustomAngle.Value = true;
            mod.Angle.Value = OsuModRandomV2.AngleEnum.Custom;
            mod.JumpPatterns.Value = jumpPatterns;

            using var stream = typeof(OsuModRandomV2JumpMetricsTest).Assembly.GetManifestResourceStream($"osu.Game.Rulesets.Osu.Tests.Resources.Testing.Beatmaps.{name}.osu")
                               ?? throw new FileNotFoundException(name);
            using var reader = new LineBufferedReader(stream);
            var beatmap = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
            beatmap.BeatmapInfo.Ruleset = new OsuRuleset().RulesetInfo;

            return new FlatWorkingBeatmap(beatmap).GetPlayableBeatmap(new OsuRuleset().RulesetInfo, new[] { mod });
        }

        private static IEnumerable<(int Start, int End)> exactJumpRuns(IBeatmap beatmap)
        {
            var objects = beatmap.HitObjects;
            for (int start = 0; start < objects.Count;)
            {
                if (objects[start] is HitCircle && startsRapidRun(beatmap, start))
                {
                    int rapidEnd = start + 1;
                    while (rapidEnd < objects.Count && isPatternRapidPair(beatmap, rapidEnd - 1, rapidEnd))
                        rapidEnd++;
                    start = rapidEnd;
                    continue;
                }

                if (!isJumpObj(beatmap, start))
                {
                    start++;
                    continue;
                }

                int end = start + 1;
                while (end < objects.Count
                       && isJumpObj(beatmap, end)
                       && !isJumpBoundary(beatmap, start, end)
                       && !startsRapidRun(beatmap, end)
                       && !isRapidPairStep(beatmap, end))
                {
                    end++;
                }

                if (end - start >= 4)
                    yield return (start, end);

                start = end;
            }
        }

        private static bool isJumpObj(IBeatmap beatmap, int index)
        {
            var obj = beatmap.HitObjects[index];
            if (obj is HitCircle)
                return true;

            if (obj is Slider slider)
            {
                double bl = beatmap.ControlPointInfo.TimingPointAt(slider.StartTime).BeatLength;
                return slider.Duration <= bl + 1;
            }

            return false;
        }

        private static bool isRapidPairStep(IBeatmap beatmap, int index)
        {
            var curr = beatmap.HitObjects[index];
            double bl = beatmap.ControlPointInfo.TimingPointAt(curr.StartTime).BeatLength;
            return curr.StartTime - beatmap.HitObjects[index - 1].StartTime + 1 < bl / 2;
        }

        private static bool isJumpBoundary(IBeatmap beatmap, int start, int next)
        {
            var prev = (OsuHitObject)beatmap.HitObjects[next - 1];
            var current = (OsuHitObject)beatmap.HitObjects[next];
            var timingPoint = beatmap.ControlPointInfo.TimingPointAt(current.StartTime);
            double beatLength = timingPoint.BeatLength;
            double tailGap = current.StartTime - prev.GetEndTime();
            double headGap = current.StartTime - prev.StartTime;

            return tailGap >= beatLength * 1.25 || (next - start >= 8 && headGap + 1 >= beatLength / 2 &&
                (current.NewCombo || isHitObjectOnBeat(timingPoint, current, true)));
        }

        private static bool startsRapidRun(IBeatmap beatmap, int start) =>
            start + 2 < beatmap.HitObjects.Count
            && isPatternRapidPair(beatmap, start, start + 1)
            && isPatternRapidPair(beatmap, start + 1, start + 2);

        private static bool isPatternRapidPair(IBeatmap beatmap, int left, int right)
        {
            if (beatmap.HitObjects[left] is not HitCircle previous || beatmap.HitObjects[right] is not (HitCircle or Slider))
                return false;

            var current = beatmap.HitObjects[right];
            double gap = current.StartTime - previous.StartTime;
            double beatLength = beatmap.ControlPointInfo.TimingPointAt(current.StartTime).BeatLength;
            return gap > 0 && gap <= beatLength / 3 + 1;
        }

        private static bool isPatternBoundary(IBeatmap beatmap, int start, int next)
        {
            var current = (OsuHitObject)beatmap.HitObjects[next];
            var timingPoint = beatmap.ControlPointInfo.TimingPointAt(current.StartTime);
            double beatLength = timingPoint.BeatLength;
            double gap = current.StartTime - beatmap.HitObjects[next - 1].StartTime;

            return gap >= beatLength * 1.25 || (next - start >= 8 && gap + 1 >= beatLength / 2 &&
                (current.NewCombo || isHitObjectOnBeat(timingPoint, current, true)));
        }

        private static bool isHitObjectOnBeat(TimingControlPoint timingPoint, OsuHitObject hitObject, bool downbeatsOnly = false)
        {
            double timeSinceTimingPoint = hitObject.StartTime - timingPoint.Time;
            double beatLength = timingPoint.BeatLength;

            if (downbeatsOnly)
                beatLength *= timingPoint.TimeSignature.Numerator;

            return Math.Abs(timeSinceTimingPoint + 1) % beatLength < 2;
        }
    }
}
