// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.IO;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    /// <summary>
    /// Jump patterns must be readable: even spacing inside a run and the shape's turns (zigzag alternates left and right).
    /// </summary>
    [TestFixture]
    public class OsuModRandomV2JumpPatternTest
    {
        private static readonly string[] beatmaps = { "1124896", "1341554", "2593923", "801165" };

        [Test]
        public void TestZigzagJumpsAlternateAndKeepEvenSpacing()
        {
            int runs = 0, turns = 0, alternating = 0;
            double spread = 0;

            foreach (string name in beatmaps)
            {
                for (int seed = 1; seed <= 3; seed++)
                {
                    var beatmap = apply(name, seed, 1 << 7);
                    var objects = beatmap.HitObjects.Cast<OsuHitObject>().ToList();

                    foreach (var (start, end) in jumpRuns(beatmap))
                    {
                        runs++;
                        var lengths = new List<float>();
                        float? previousTurn = null;

                        for (int k = start + 1; k < end; k++)
                        {
                            Vector2 a = objects[k].Position - objects[k - 1].Position;
                            lengths.Add(a.Length);
                            if (k + 1 >= end)
                                break;

                            Vector2 b = objects[k + 1].Position - objects[k].Position;
                            float turn = a.X * b.Y - a.Y * b.X;
                            if (previousTurn.HasValue)
                            {
                                turns++;
                                if (Math.Sign(turn) != Math.Sign(previousTurn.Value))
                                    alternating++;
                            }

                            previousTurn = turn;
                        }

                        // Inner steps only: the first and last step blend into the notes around the run.
                        var inner = lengths.Skip(1).Take(lengths.Count - 2).ToList();
                        if (inner.Count >= 2)
                            spread += (inner.Max() - inner.Min()) / Math.Max(1, inner.Average());
                    }
                }
            }

            TestContext.Out.WriteLine($"runs {runs}, alternating turns {alternating}/{turns} ({100.0 * alternating / turns:F1}%), inner spacing spread {spread / runs:F3}");
            Assert.That(runs, Is.GreaterThan(30), "test beatmaps have jump runs");
            Assert.That(100.0 * alternating / turns, Is.GreaterThan(85));
            Assert.That(spread / runs, Is.LessThan(0.35));
        }

        private static IBeatmap apply(string name, int seed, int jumpPatterns)
        {
            var mod = new OsuModRandomV2();
            mod.Seed.Value = seed;
            mod.CustomAngle.Value = true;
            mod.Angle.Value = OsuModRandomV2.AngleEnum.Custom;
            mod.JumpPatterns.Value = jumpPatterns;

            using var stream = typeof(OsuModRandomV2JumpPatternTest).Assembly.GetManifestResourceStream($"osu.Game.Rulesets.Osu.Tests.Resources.Testing.Beatmaps.{name}.osu")
                               ?? throw new FileNotFoundException(name);
            using var reader = new LineBufferedReader(stream);
            var beatmap = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
            beatmap.BeatmapInfo.Ruleset = new OsuRuleset().RulesetInfo;

            return new FlatWorkingBeatmap(beatmap).GetPlayableBeatmap(new OsuRuleset().RulesetInfo, new[] { mod });
        }

        /// <summary>
        /// Runs of 4 to 8 circles, each 1/2 to 1 beat after the previous one (the first 8 notes of a jump run are never split).
        /// </summary>
        private static IEnumerable<(int Start, int End)> jumpRuns(IBeatmap beatmap)
        {
            var objects = beatmap.HitObjects;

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

                // Skip runs that touch faster notes: those are split differently.
                bool fastAround = (start > 0 && objects[start - 1] is HitCircle && objects[start].StartTime - objects[start - 1].StartTime + 1 < beatmap.ControlPointInfo.TimingPointAt(objects[start].StartTime).BeatLength / 2)
                                  || (end < objects.Count && objects[end] is HitCircle && objects[end].StartTime - objects[end - 1].StartTime + 1 < beatmap.ControlPointInfo.TimingPointAt(objects[end].StartTime).BeatLength / 2);

                if (end - start >= 4 && !fastAround && (start == 0 || !jumpPair(start)))
                    yield return (start, end);

                start = end;
            }
        }
    }
}
