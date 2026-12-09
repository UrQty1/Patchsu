// Scratch measurement harness for Random V2 literal streams. Not part of any patch.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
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
    [TestFixture]
    [Explicit]
    public class RandomV2StreamMetrics
    {
        private static readonly string[] names =
        {
            "Ladder", "Cross", "Offset12", "DoubleArc", "Boomerang", "Funnel", "Clusters", "Zigzag", "Arc", "BackForth", "Triangle", "Square", "Star", "HubSpoke", "Octagon", "Spiral"
        };

        private static IEnumerable<(string name, string osu)> maps()
        {
            string dir = Environment.GetEnvironmentVariable("RV2_MAPS") ?? throw new InvalidOperationException("RV2_MAPS");
            foreach (string osz in Directory.GetFiles(dir, "*.osz"))
            {
                using var zip = ZipFile.OpenRead(osz);
                foreach (var e in zip.Entries.Where(e => e.Name.EndsWith(".osu", StringComparison.Ordinal)))
                {
                    if (e.Name.Contains("[D]") || e.Name.Contains("[HP0]") || e.Name.Contains("[AR10]"))
                        continue;
                    using var r = new StreamReader(e.Open());
                    yield return (e.Name, r.ReadToEnd());
                }
            }
        }

        private static IBeatmap load(string osu, Mod[] mods)
        {
            using var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(osu));
            using var reader = new LineBufferedReader(ms);
            var beatmap = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
            beatmap.BeatmapInfo.Ruleset = new OsuRuleset().RulesetInfo;
            return new FlatWorkingBeatmap(beatmap).GetPlayableBeatmap(new OsuRuleset().RulesetInfo, mods);
        }

        private struct M
        {
            public int ExitJump, Revisit, Notes, Overlap, Stacked, Spike, Clamped, Reversal;
            public double Ms;

            public void Add(M o)
            {
                ExitJump += o.ExitJump; Revisit += o.Revisit; Notes += o.Notes; Overlap += o.Overlap; Stacked += o.Stacked; Spike += o.Spike; Clamped += o.Clamped; Reversal += o.Reversal; Ms += o.Ms;
            }

            public override string ToString() => Notes == 0
                ? "no stream notes"
                : $"notes={Notes,5} REVISIT/100={100.0 * Revisit / Notes,5:0.0} exitjump={ExitJump,4} overlap/100={100.0 * Overlap / Notes,6:0.0} stacked/100={100.0 * Stacked / Notes,5:0.0} spike/100={100.0 * Spike / Notes,5:0.0} clamped/100={100.0 * Clamped / Notes,5:0.0} reversal/100={100.0 * Reversal / Notes,5:0.0} ms={Ms,7:0}";
        }

        private static M measure(IBeatmap b)
        {
            var m = new M();
            var objs = b.HitObjects.Cast<OsuHitObject>().ToList();
            float r = (float)objs[0].Radius;
            int i = 0;
            while (i < objs.Count)
            {
                int j = i + 1;
                while (j < objs.Count && objs[j - 1] is HitCircle && objs[j] is HitCircle)
                {
                    double gap = objs[j].StartTime - objs[j - 1].StartTime;
                    double bl = b.ControlPointInfo.TimingPointAt(objs[j].StartTime).BeatLength;
                    if (gap <= 0 || gap > bl / 3 + 1) break;
                    j++;
                }

                int n = j - i;
                if (n >= 6)
                {
                    m.Notes += n;
                    if (j < objs.Count && Vector2.Distance(objs[j - 1].Position, objs[j].Position) > 4 * r && objs[j].StartTime - objs[j - 1].StartTime <= 1.5 * (objs[j - 1].StartTime - objs[j - 2].StartTime)) m.ExitJump++;
                    var steps = new List<float>();
                    for (int k = i + 1; k < j; k++) steps.Add(Vector2.Distance(objs[k].Position, objs[k - 1].Position));
                    var sorted = steps.OrderBy(x => x).ToList();
                    float median = sorted[sorted.Count / 2];
                    for (int k = i; k < j; k++)
                    {
                        var p = objs[k].Position;
                        if (p.X <= 0.01f || p.X >= 511.99f || p.Y <= 0.01f || p.Y >= 383.99f) m.Clamped++;
                        if (k > i && steps[k - i - 1] < 0.4f * r) m.Stacked++;
                        if (k > i && steps[k - i - 1] > 2.5f * median && steps[k - i - 1] > 2 * r) m.Spike++;
                        if (k > i + 1)
                        {
                            Vector2 a = objs[k - 1].Position - objs[k - 2].Position, c = p - objs[k - 1].Position;
                            if (a.Length > 1 && c.Length > 1 && Vector2.Dot(a, c) / (a.Length * c.Length) < -0.85f) m.Reversal++;
                        }
                        // revisit: lands on an earlier note still on screen after the path moved away
                        float path = 0;
                        for (int q = k - 1; q >= i; q--)
                        {
                            path += Vector2.Distance(objs[q + 1].Position, objs[q].Position);
                            if (objs[k].StartTime - objs[q].StartTime >= objs[k].TimePreempt) break;
                            if (path > 4 * r && Vector2.Distance(objs[q].Position, p) < 1.0f * r) { m.Revisit++; break; }
                        }
                        // visible overlap with an earlier non-adjacent note still on screen (~ within 8 notes)
                        for (int q = Math.Max(i, k - 8); q < k - 1; q++)
                        {
                            if (Vector2.Distance(objs[q].Position, p) < 1.2f * r) { m.Overlap++; break; }
                        }
                    }
                }

                i = Math.Max(j, i + 1);
            }

            return m;
        }

        private static OsuModRandomV2 mod(int mask, bool literal, int seed, float streamSpacing = 1)
        {
            var mod = new OsuModRandomV2();
            mod.Seed.Value = seed;
            mod.CustomAngle.Value = mask != 0;
            mod.Angle.Value = OsuModRandomV2.AngleEnum.Custom;
            mod.PatternMask.Value = mask;
            mod.LiteralStreamPatterns.Value = literal;
            mod.StreamDistanceMultiplier.Value = streamSpacing;
            return mod;
        }

        [Test]
        public void Combinations()
        {
            var rng = new Random(5);
            foreach (var (name, osu) in maps())
            {
                for (int c = 0; c < 24; c++)
                {
                    OsuModRandomV2 create()
                    {
                        var r = new Random(c);
                        var m = mod(r.Next(1, 1 << 16), true, c, (float)(0.3 + r.NextDouble() * 3));
                        m.MirrorResponses.Value = r.Next(2) == 0;
                        m.ProgressiveSpacing.Value = r.Next(2) == 0;
                        m.SeparatePatterns.Value = r.Next(2) == 0;
                        m.StreamPatterns.Value = r.Next(1, 1 << 16);
                        m.BurstPatterns.Value = r.Next(0, 1 << 16);
                        m.JumpPatterns.Value = r.Next(0, 1 << 16);
                        m.ApplyThresholdToPatterns.Value = r.Next(2) == 0;
                        m.Divisor.Value = r.Next(1, 17);
                        m.RemoveStacks.Value = r.Next(2) == 0;
                        m.BurstDistanceMultiplier.Value = 1 + r.Next(7) * 0.5f;
                        m.ExpoBursts.Value = r.Next(2) == 0;
                        return m;
                    }

                    var objsA = load(osu, new Mod[] { create() }).HitObjects.Cast<OsuHitObject>().ToArray();
                    var a = objsA.Select(h => h.Position).ToArray();
                    var b = load(osu, new Mod[] { create() }).HitObjects.Cast<OsuHitObject>().Select(h => h.Position).ToArray();
                    Assert.That(b, Is.EqualTo(a), $"{name} combo {c}");
                    var cm = create();
                    foreach (var h in objsA.Where(h => !(float.IsFinite(h.X) && float.IsFinite(h.Y) && h.X >= 0 && h.X <= 512 && h.Y >= 0 && h.Y <= 384)).Take(3))
                        TestContext.Progress.WriteLine($"OOB {name} combo {c} sp={cm.StreamDistanceMultiplier.Value:0.00} mirror={cm.MirrorResponses.Value} prog={cm.ProgressiveSpacing.Value} sep={cm.SeparatePatterns.Value} thr={cm.ApplyThresholdToPatterns.Value}/{cm.Divisor.Value} rs={cm.RemoveStacks.Value} {h.GetType().Name} t={h.StartTime} pos={h.Position}");
                    
                }
            }
        }

        [Test]
        public void Bench()
        {
            var (_, osu) = maps().First(m => m.name.Contains("LAMA"));
            foreach (int mask in new[] { -1, 0, 1 << 11, 1 << 12, 1 << 13, 1 << 8, 0x7FFF })
            {
                for (int warm = 0; warm < 3; warm++)
                    load(osu, mask < 0 ? Array.Empty<Mod>() : new Mod[] { mod(mask, true, warm) });
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                var sw = Stopwatch.StartNew();
                const int n = 20;
                for (int i = 0; i < n; i++)
                    load(osu, mask < 0 ? Array.Empty<Mod>() : new Mod[] { mod(mask, true, i) });
                sw.Stop();
                TestContext.Progress.WriteLine($"BENCH mask={mask,6} {sw.Elapsed.TotalMilliseconds / n,7:0.00} ms  {(GC.GetAllocatedBytesForCurrentThread() - bytes) / n / 1024,7} KB");
            }
        }

        [Test]
        public void Deterministic()
        {
            foreach (var (name, osu) in maps())
            {
                foreach (int mask in new[] { 0x7FFF, 1 << 11, 1 << 12, 1 << 13 })
                {
                    var decoded = load(osu, Array.Empty<Mod>());
                    var a = load(osu, new Mod[] { mod(mask, true, 99) }).HitObjects.Cast<OsuHitObject>().Select(h => h.Position).ToArray();
                    var reused = mod(mask, true, 99);
                    load(osu, new Mod[] { reused });
                    var b = load(osu, new Mod[] { reused }).HitObjects.Cast<OsuHitObject>().Select(h => h.Position).ToArray();
                    Assert.That(b, Is.EqualTo(a), $"{name} mask {mask}");
                    Assert.That(a.All(p => float.IsFinite(p.X) && float.IsFinite(p.Y) && p.X >= 0 && p.X <= 512 && p.Y >= 0 && p.Y <= 384), $"{name} mask {mask} in bounds");
                    Assert.That(a.Length, Is.EqualTo(decoded.HitObjects.Count));
                }
            }
        }

        [Test]
        public void Dump()
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            // RV2_DUMP=patternIndex,literal(0/1),seed,mapSubstring  -> writes streams as CSV to RV2_OUT
            string[] a = (Environment.GetEnvironmentVariable("RV2_DUMP") ?? "11,1,1,LAMA").Split(',');
            int p = int.Parse(a[0]);
            var (_, osu) = maps().First(m => m.name.Contains(a[3]));
            string[] len = (Environment.GetEnvironmentVariable("RV2_LEN") ?? "6,9999").Split(',');
            int dumpMin = int.Parse(len[0]), dumpMax = int.Parse(len[1]);
            var dm = mod(p < 0 ? 0 : 1 << p, a[1] == "1", int.Parse(a[2]));
            if (dumpMax < 6) { dm.SeparatePatterns.Value = true; dm.CustomAngle.Value = true; dm.BurstPatterns.Value = p < 0 ? 0 : 1 << p; dm.StreamPatterns.Value = 0; dm.JumpPatterns.Value = 0; }
            var b = load(osu, new Mod[] { dm });
            var objs = b.HitObjects.Cast<OsuHitObject>().ToList();
            using var w = new StreamWriter(Environment.GetEnvironmentVariable("RV2_OUT")!);
            w.WriteLine($"radius,{objs[0].Radius}");
            int i = 0, streamId = 0;
            while (i < objs.Count)
            {
                int j = i + 1;
                while (j < objs.Count && objs[j - 1] is HitCircle && objs[j] is HitCircle)
                {
                    double gap = objs[j].StartTime - objs[j - 1].StartTime;
                    double bl = b.ControlPointInfo.TimingPointAt(objs[j].StartTime).BeatLength;
                    if (gap <= 0 || gap > bl / 3 + 1) break;
                    j++;
                }

                if (j - i >= dumpMin && j - i <= dumpMax)
                {
                    int from = Math.Max(0, i - 2), to = Math.Min(objs.Count, j + 2);
                    for (int k = from; k < to; k++)
                        w.WriteLine($"{streamId},{k},{(k >= i && k < j ? 1 : 0)},{objs[k].StartTime},{objs[k].X},{objs[k].Y}");
                    streamId++;
                }

                i = Math.Max(j, i + 1);
            }
        }

        // Bursts: runs of 3-5 circles at most 1/3 beat apart, in separate pattern mode with only burst patterns set.
        private static List<(int start, int end)> bursts(IBeatmap b)
        {
            var list = new List<(int, int)>();
            var objs = b.HitObjects.Cast<OsuHitObject>().ToList();
            int i = 0;
            while (i < objs.Count)
            {
                int j = i + 1;
                while (j < objs.Count && objs[j - 1] is HitCircle && objs[j] is HitCircle)
                {
                    double gap = objs[j].StartTime - objs[j - 1].StartTime;
                    double bl = b.ControlPointInfo.TimingPointAt(objs[j].StartTime).BeatLength;
                    if (gap <= 0 || gap > bl / 3 + 1) break;
                    j++;
                }

                if (j - i >= 3 && j - i <= 5) list.Add((i, j));
                i = Math.Max(j, i + 1);
            }

            return list;
        }

        private static OsuModRandomV2 burstMod(int burstMask, int seed, Action<OsuModRandomV2>? extra = null)
        {
            var m = mod(0, false, seed, float.Parse(Environment.GetEnvironmentVariable("RV2_SPACING") ?? "1", System.Globalization.CultureInfo.InvariantCulture));
            m.CustomAngle.Value = true;
            m.SeparatePatterns.Value = true;
            m.BurstPatterns.Value = burstMask;
            m.BurstDistanceMultiplier.Value = float.Parse(Environment.GetEnvironmentVariable("RV2_BURSTSP") ?? "1", System.Globalization.CultureInfo.InvariantCulture);
            m.ExpoBursts.Value = Environment.GetEnvironmentVariable("RV2_EXPOB") != null;
            extra?.Invoke(m);
            return m;
        }

        [Test]
        public void Bursts()
        {
            var all = maps().ToList();
            var configs = new List<(string label, int mask, Action<OsuModRandomV2>? extra)> { ("none", 0, null) };
            bool lit = Environment.GetEnvironmentVariable("RV2_FLOW") == null;
            for (int p = 0; p < names.Length; p++) configs.Add((names[p], 1 << p, m => m.LiteralStreamPatterns.Value = lit));
            configs.Add(("all+mirror", 0xFFFF, m => { m.MirrorResponses.Value = true; m.LiteralStreamPatterns.Value = lit; }));
            configs.Add(("all+prog", 0xFFFF, m => { m.ProgressiveSpacing.Value = true; m.LiteralStreamPatterns.Value = lit; }));
            configs.Add(("all", 0xFFFF, m => m.LiteralStreamPatterns.Value = lit));
            configs.Add(("Square+prog", 1 << 11, m => { m.ProgressiveSpacing.Value = true; m.LiteralStreamPatterns.Value = lit; }));
            configs.Add(("Star+mirror", 1 << 12, m => { m.MirrorResponses.Value = true; m.LiteralStreamPatterns.Value = lit; }));

            foreach (var (label, mask, extra) in configs)
            {
                int total = 0, changed = 0, overlaps = 0, notes = 0, outside = 0, edge = 0;
                double disp = 0, turn = 0, stepRatio = 0, stepR = 0; int turns = 0, stepN = 0;
                for (int seed = 1; seed <= 3; seed++)
                {
                    foreach (var (_, osu) in all)
                    {
                        var baseB = load(osu, new Mod[] { burstMod(0, seed) });
                        var bo = baseB.HitObjects.Cast<OsuHitObject>().ToList();
                        var o = load(osu, new Mod[] { burstMod(mask, seed, extra) }).HitObjects.Cast<OsuHitObject>().ToList();
                        float r = (float)bo[0].Radius;
                        foreach (var (s, e) in bursts(baseB))
                        {
                            total++;
                            float maxD = 0;
                            for (int k = s; k < e; k++)
                            {
                                float d = Vector2.Distance(o[k].Position, bo[k].Position);
                                maxD = Math.Max(maxD, d); disp += d; notes++;
                                if (k > s) { stepR += Vector2.Distance(o[k].Position, o[k - 1].Position) / r; stepRatio += Vector2.Distance(o[k].Position, o[k - 1].Position) / Math.Max(1, Vector2.Distance(bo[k].Position, bo[k - 1].Position)); stepN++; }
                                if (k > s + 1)
                                {
                                    Vector2 a = o[k - 1].Position - o[k - 2].Position, c = o[k].Position - o[k - 1].Position;
                                    if (a.Length > 1 && c.Length > 1) { turn += MathHelper.RadiansToDegrees(MathF.Acos(Math.Clamp(Vector2.Dot(a, c) / (a.Length * c.Length), -1, 1))); turns++; }
                                }
                                for (int q = s; q < k - 1; q++)
                                    if (Vector2.Distance(o[q].Position, o[k].Position) < 1.2f * r) { overlaps++; break; }
                            }
                            if (maxD > 2) changed++;
                            // a burst note covering a note outside the burst that is on screen at the same time
                            for (int k = s; k < e; k++)
                            {
                                if (o[k].X <= 0.01f || o[k].X >= 511.99f || o[k].Y <= 0.01f || o[k].Y >= 383.99f) edge++;
                                for (int q = Math.Max(0, s - 6); q < Math.Min(o.Count, e + 6); q++)
                                {
                                    if (q >= s && q < e) continue;
                                    if (Math.Abs(o[q].StartTime - o[k].StartTime) < o[k].TimePreempt * 0.6 && Vector2.Distance(o[q].Position, o[k].Position) < 1.2f * r) { outside++; break; }
                                }
                            }
                        }
                    }
                }

                TestContext.Progress.WriteLine($"BURST {label,-15} bursts={total} changed={100.0 * changed / total,5:0.0}% disp={disp / notes,6:0.0}px turn={turn / Math.Max(1, turns),5:0.0}deg step={stepRatio / Math.Max(1, stepN),5:0.00}x ({stepR / Math.Max(1, stepN):0.00}r) overlap/100={100.0 * overlaps / notes,5:0.0} covers-other/100={100.0 * outside / notes,5:0.0} edge/100={100.0 * edge / notes,5:0.0}");
            }

            // reference: base (no burst patterns) turn/step
            {
                double turn = 0; int turns = 0;
                foreach (var (_, osu) in all)
                {
                    var baseB = load(osu, new Mod[] { burstMod(0, 1) });
                    var o = baseB.HitObjects.Cast<OsuHitObject>().ToList();
                    foreach (var (s, e) in bursts(baseB))
                        for (int k = s + 2; k < e; k++)
                        {
                            Vector2 a = o[k - 1].Position - o[k - 2].Position, c = o[k].Position - o[k - 1].Position;
                            if (a.Length > 1 && c.Length > 1) { turn += MathHelper.RadiansToDegrees(MathF.Acos(Math.Clamp(Vector2.Dot(a, c) / (a.Length * c.Length), -1, 1))); turns++; }
                        }
                }
                TestContext.Progress.WriteLine($"BURST base turn={turn / turns:0.0}deg");
            }
        }

        /// <summary>
        /// Replay check: RV2_COMPAT=record saves each config as the APIMod JSON a score would store plus a hash of the positions;
        /// RV2_COMPAT=check loads that JSON with the current build and compares. RV2_COMPAT_FILE is the file.
        /// </summary>
        [Test]
        public void Compat()
        {
            string mode = Environment.GetEnvironmentVariable("RV2_COMPAT") ?? "record";
            string file = Environment.GetEnvironmentVariable("RV2_COMPAT_FILE")!;
            var all = maps().ToList();

            string hash(OsuModRandomV2 m)
            {
                var sb = new System.Text.StringBuilder();
                foreach (var (_, osu) in all)
                    foreach (var o in load(osu, new Mod[] { m }).HitObjects.Cast<OsuHitObject>())
                        sb.Append(BitConverter.SingleToInt32Bits(o.X)).Append(',').Append(BitConverter.SingleToInt32Bits(o.Y)).Append(';');
                return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(sb.ToString())))[..16];
            }

            if (mode == "record")
            {
                var lines = new List<string>();
                var rng = new Random(11);
                for (int c = 0; c < 60; c++)
                {
                    var m = new OsuModRandomV2();
                    m.Seed.Value = c + 1;
                    int kind = c % 6;
                    int mask = rng.Next(1, 1 << 16);
                    // 0 random, 1 angle style, 2 shared patterns, 3 shared + mirror/progressive, 4 per type, 5 per type + toggles
                    if (kind == 1) { m.CustomAngle.Value = true; m.Angle.Value = (OsuModRandomV2.AngleEnum)rng.Next(3); }
                    if (kind >= 2) { m.CustomAngle.Value = true; m.Angle.Value = OsuModRandomV2.AngleEnum.Custom; m.PatternMask.Value = mask; }
                    if (kind == 3 || kind == 5) { m.MirrorResponses.Value = rng.Next(2) == 0; m.ProgressiveSpacing.Value = !m.MirrorResponses.Value || rng.Next(2) == 0; }
                    if (kind >= 4)
                    {
                        m.SeparatePatterns.Value = true;
                        m.JumpPatterns.Value = rng.Next(1, 1 << 16);
                        m.StreamPatterns.Value = rng.Next(1, 1 << 16);
                        m.BurstPatterns.Value = rng.Next(0, 1 << 16);
                    }
                    m.AimDistanceMultiplier.Value = (float)Math.Round(0.5 + rng.NextDouble() * 1.5, 1);
                    m.StreamDistanceMultiplier.Value = (float)Math.Round(0.5 + rng.NextDouble() * 1.5, 1);
                    m.ApplyThresholdToPatterns.Value = rng.Next(3) == 0;
                    lines.Add(Newtonsoft.Json.JsonConvert.SerializeObject(new osu.Game.Online.API.APIMod(m)) + "\t" + hash(m));
                }

                File.WriteAllLines(file, lines);
                TestContext.Progress.WriteLine($"COMPAT recorded {lines.Count}");
                return;
            }

            int same = 0, diff = 0;
            foreach (string line in File.ReadAllLines(file))
            {
                string[] parts = line.Split('\t');
                var apiMod = Newtonsoft.Json.JsonConvert.DeserializeObject<osu.Game.Online.API.APIMod>(parts[0])!;
                var m = (OsuModRandomV2)osu.Game.Scoring.ConfiguredModExtensions.ToMod(apiMod, new OsuRuleset());
                if (hash(m) == parts[1]) same++;
                else
                {
                    diff++;
                    TestContext.Progress.WriteLine($"COMPAT DIFF {parts[0]}");
                }
            }

            TestContext.Progress.WriteLine($"COMPAT same={same} diff={diff}");
            Assert.That(diff, Is.Zero);
        }

        [Test]
        public void Report()
        {
            float spacing = float.Parse(Environment.GetEnvironmentVariable("RV2_SPACING") ?? "1", System.Globalization.CultureInfo.InvariantCulture);
            string only = Environment.GetEnvironmentVariable("RV2_ONLY") ?? "";
            var all = maps().ToList();
            foreach (var (name, osu) in all)
                TestContext.Progress.WriteLine($"MAP {name} vanilla: {measure(load(osu, Array.Empty<Mod>()))}");

            var configs = new List<(string label, int mask, bool literal)> { ("no patterns", 0, false) };
            for (int p = 0; p < names.Length; p++)
            {
                if (only.Length > 0 && !only.Split(',').Contains(names[p])) continue;
                configs.Add(($"{names[p]} flow", 1 << p, false));
                configs.Add(($"{names[p]} LITERAL", 1 << p, true));
            }

            foreach (var (label, mask, literal) in configs)
            {
                var total = new M();
                foreach (var (_, osu) in all)
                {
                    for (int seed = 1; seed <= 3; seed++)
                    {
                        var sw = Stopwatch.StartNew();
                        var b = load(osu, new Mod[] { mod(mask, literal, seed, spacing) });
                        sw.Stop();
                        var m = measure(b);
                        m.Ms = sw.Elapsed.TotalMilliseconds;
                        total.Add(m);
                    }
                }

                TestContext.Progress.WriteLine($"{label,-20} {total}");
            }
        }
    }
}
