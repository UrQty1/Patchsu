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
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    /// <summary>
    /// Literal shaped streams must not put a note on top of an earlier note that is still on screen.
    /// </summary>
    [TestFixture]
    public class OsuModRandomV2LiteralStreamTest
    {
        private static readonly string[] beatmaps = { "1124896", "1341554", "2593923", "801165" };

        // Ladder, Cross, Offset 1-2s, Boomerang, Triangle, Square, Star, Octagon, Spiral.
        private static readonly int[] shapes = { 0, 1, 2, 4, 10, 11, 12, 14, 15 };

        [TestCaseSource(nameof(shapes))]
        public void TestNotesDoNotLandOnVisibleNotes(int shape)
        {
            int notes = 0, revisits = 0;

            foreach (string name in beatmaps)
            {
                for (int seed = 1; seed <= 3; seed++)
                {
                    countRevisits(apply(name, createMod(1 << shape, seed)), ref notes, ref revisits);
                }
            }

            Assert.That(notes, Is.GreaterThan(100), "test beatmaps have streams");
            Assert.That(100.0 * revisits / notes, Is.LessThan(5), $"{revisits} of {notes} stream notes land on a visible note");
        }

        /// <summary>
        /// Bursts (3 to 5 fast notes) keep the map's tight spacing by default, so any shape is a blob of overlapping circles.
        /// With burst spacing above 1x, notes that are not next to each other don't cover each other.
        /// </summary>
        [TestCaseSource(nameof(burstShapes))]
        public void TestBurstNotesDoNotCoverEachOther(int shape)
        {
            int notes = 0, overlaps = 0;

            foreach (string name in beatmaps)
            {
                for (int seed = 1; seed <= 3; seed++)
                {
                    var mod = createMod(0, seed);
                    mod.LiteralStreamPatterns.Value = false;
                    mod.BurstPatterns.Value = 1 << shape;
                    mod.BurstDistanceMultiplier.Value = 2;

                    var beatmap = apply(name, mod);
                    var objects = beatmap.HitObjects.Cast<OsuHitObject>().ToList();
                    float radius = (float)objects[0].Radius;

                    foreach (var (start, end) in fastRuns(beatmap, 3, 5))
                    {
                        for (int k = start + 2; k < end; k++)
                        {
                            notes++;
                            for (int q = start; q < k - 1; q++)
                            {
                                if (Vector2.Distance(objects[q].Position, objects[k].Position) < 1.2f * radius)
                                {
                                    overlaps++;
                                    break;
                                }
                            }
                        }
                    }
                }
            }

            Assert.That(notes, Is.GreaterThan(50), "test beatmaps have bursts");
            Assert.That(100.0 * overlaps / notes, Is.LessThan(2), $"{overlaps} of {notes} burst notes cover an earlier burst note");
        }

        // Every shape, including the ones that fold back on themselves (funnel, back and forth, hub and spoke).
        private static readonly int[] burstShapes = Enumerable.Range(0, 16).ToArray();

        [Test]
        public void TestSameSeedGivesSamePositions()
        {
            foreach (string name in beatmaps)
            {
                var first = apply(name, createMod(0xFFFF, 42)).HitObjects.Cast<OsuHitObject>().Select(h => h.Position).ToArray();
                var second = apply(name, createMod(0xFFFF, 42)).HitObjects.Cast<OsuHitObject>().Select(h => h.Position).ToArray();

                Assert.That(second, Is.EqualTo(first), name);
            }
        }

        private static OsuModRandomV2 createMod(int patterns, int seed)
        {
            var mod = new OsuModRandomV2();
            mod.Seed.Value = seed;
            mod.CustomAngle.Value = true;
            mod.Angle.Value = OsuModRandomV2.AngleEnum.Custom;
            mod.PatternMask.Value = patterns;
            mod.LiteralStreamPatterns.Value = true;
            return mod;
        }

        private static IBeatmap apply(string name, Mod mod)
        {
            using var stream = typeof(OsuModRandomV2LiteralStreamTest).Assembly.GetManifestResourceStream($"osu.Game.Rulesets.Osu.Tests.Resources.Testing.Beatmaps.{name}.osu")
                               ?? throw new FileNotFoundException(name);
            using var reader = new LineBufferedReader(stream);
            var beatmap = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
            beatmap.BeatmapInfo.Ruleset = new OsuRuleset().RulesetInfo;

            return new FlatWorkingBeatmap(beatmap).GetPlayableBeatmap(new OsuRuleset().RulesetInfo, new[] { mod });
        }

        /// <summary>
        /// A revisit is a stream note within one radius of an earlier note that is still on screen, after the path moved more than 4 radii away.
        /// Streams are 6 or more circles at most 1/3 of a beat apart.
        /// </summary>
        private static void countRevisits(IBeatmap beatmap, ref int notes, ref int revisits)
        {
            var objects = beatmap.HitObjects.Cast<OsuHitObject>().ToList();
            float radius = (float)objects[0].Radius;

            foreach (var (start, end) in fastRuns(beatmap, 6, int.MaxValue))
            {
                notes += end - start;

                for (int k = start + 2; k < end; k++)
                {
                    float path = 0;
                    for (int q = k - 1; q >= start; q--)
                    {
                        path += Vector2.Distance(objects[q + 1].Position, objects[q].Position);
                        if (objects[k].StartTime - objects[q].StartTime >= objects[k].TimePreempt)
                            break;

                        if (path > 4 * radius && Vector2.Distance(objects[q].Position, objects[k].Position) < radius)
                        {
                            revisits++;
                            break;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Runs of circles at most 1/3 of a beat apart, with between <paramref name="min"/> and <paramref name="max"/> notes.
        /// </summary>
        private static IEnumerable<(int Start, int End)> fastRuns(IBeatmap beatmap, int min, int max)
        {
            var objects = beatmap.HitObjects;

            for (int start = 0; start < objects.Count;)
            {
                int end = start + 1;
                while (end < objects.Count && objects[end - 1] is HitCircle && objects[end] is HitCircle
                       && objects[end].StartTime - objects[end - 1].StartTime is > 0 and var gap
                       && gap <= beatmap.ControlPointInfo.TimingPointAt(objects[end].StartTime).BeatLength / 3 + 1)
                    end++;

                if (end - start >= min && end - start <= max)
                    yield return (start, end);

                start = end;
            }
        }
    }
}
