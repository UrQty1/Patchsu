//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.Beatmaps.Legacy;
using osu.Game.IO;
using osu.Game.LocalProfiles;
using osu.Game.Online.API;
using osu.Game.Online.Leaderboards;
using osu.Game.Practice;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Beatmaps;
using osuTK;
using Realms;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class PracticeModeTest
    {
        private static readonly string real_1502044_osu =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".local/share/osu/files/1/15/153d4d5ecc168e721136d2ef880284c2c28390bfced5bedbb94d1c91111c9745");

        private static Beatmap decodeBeatmap(string path)
        {
            using var stream = File.OpenRead(path);
            using var reader = new LineBufferedReader(stream);
            return osu.Game.Beatmaps.Formats.Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
        }

        [Test]
        public void TestUnrollReal1502044PreservesAllSlidersAndExactSeamTimestamps()
        {
            if (!File.Exists(real_1502044_osu))
                Assert.Ignore("Beatmap 1502044 not present locally.");

            var raw = decodeBeatmap(real_1502044_osu);
            var working = new TestWorkingBeatmap(raw);
            var ruleset = new OsuRuleset();

            // 51114 = 4-note burst before Kiai slider (51408); 71996 = right after post-Kiai spinner (70305..71849).
            var mod = new OsuModPractice
            {
                StartTime = { Value = 51114 },
                EndTime = { Value = 71996 },
                LoopCount = { Value = 4 },
                PlayIntro = { Value = true },
                ContinueAfterLoop = { Value = true },
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };

            var section = ModPractice.AnalyzeSection(raw, 51114, 71996, 4, true, true);
            Assert.That(section.ClippedObjectCount, Is.EqualTo(0));
            Assert.That(section.LoopObjectCount, Is.GreaterThan(50));

            var playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod });

            Assert.That(playable.HitObjects.Count, Is.EqualTo(section.TotalObjectCount));

            // Verify all 32 sliders in the Kiai loop survived (4 copies = 128 loop sliders + intro/outro sliders).
            int totalSliders = playable.HitObjects.OfType<Slider>().Count();
            Assert.That(totalSliders, Is.GreaterThanOrEqualTo(128));

            // Verify 4 copies of the 4-note burst at 51114 + i * 20882 and spinner at 70305 + i * 20882.
            const double len = 71996 - 51114;

            for (int i = 0; i < 4; i++)
            {
                double burstStart = 51114 + i * len;
                double kiaiSliderStart = 51408 + i * len;
                double spinnerStart = 70305 + i * len;

                var burstObj = playable.HitObjects.FirstOrDefault(o => Math.Abs(o.StartTime - burstStart) < 0.5);
                Assert.That(burstObj, Is.InstanceOf<HitCircle>(), $"Missing burst note on loop {i}");
                if (i >= 1)
                    Assert.That(((OsuHitObject)burstObj!).NewCombo, Is.True, $"Loop {i} first object must force NewCombo");

                var kiaiSlider = playable.HitObjects.FirstOrDefault(o => Math.Abs(o.StartTime - kiaiSliderStart) < 0.5);
                Assert.That(kiaiSlider, Is.InstanceOf<Slider>(), $"Missing Kiai slider on loop {i}");
                Assert.That(playable.ControlPointInfo.EffectPointAt(kiaiSliderStart + 10).KiaiMode, Is.True, $"Kiai lost on loop {i}");

                var spinner = playable.HitObjects.FirstOrDefault(o => Math.Abs(o.StartTime - spinnerStart) < 0.5);
                Assert.That(spinner, Is.InstanceOf<Spinner>(), $"Missing post-Kiai spinner on loop {i}");
                Assert.That(playable.ControlPointInfo.EffectPointAt(spinnerStart + 10).KiaiMode, Is.False, $"Kiai should turn off before spinner on loop {i}");
            }

            // Verify outro slider (original 71996) shifted by 3 * len = 62646 -> 134642.
            double outroSliderStart = 71996 + 3 * len;
            var outroSlider = playable.HitObjects.FirstOrDefault(o => Math.Abs(o.StartTime - outroSliderStart) < 0.5);
            Assert.That(outroSlider, Is.InstanceOf<Slider>(), "Missing shifted outro slider");

            // Verify LegacyControlPointInfo preserved (needed by 0500 OsuModHitSounder).
            Assert.That(playable.ControlPointInfo, Is.InstanceOf<LegacyControlPointInfo>());
        }

        [Test]
        public void TestHardRockDeepCopiesSliderPathsAcrossEvenLoopCount()
        {
            if (!File.Exists(real_1502044_osu))
                Assert.Ignore("Beatmap 1502044 not present locally.");

            var raw = decodeBeatmap(real_1502044_osu);
            var working = new TestWorkingBeatmap(raw);
            var ruleset = new OsuRuleset();

            var practice = new OsuModPractice
            {
                StartTime = { Value = 51114 },
                EndTime = { Value = 71996 },
                LoopCount = { Value = 4 }, // even count — shared SliderPath would double-flip back to unflipped!
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };

            var baseline = working.GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { practice });
            var withHR = working.GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { new OsuModHardRock(), practice });

            const double len = 71996 - 51114;

            for (int i = 0; i < 4; i++)
            {
                double t = 51408 + i * len;
                var sBase = (Slider)baseline.HitObjects.First(o => Math.Abs(o.StartTime - t) < 0.5);
                var sHR = (Slider)withHR.HitObjects.First(o => Math.Abs(o.StartTime - t) < 0.5);

                // Every copy's slider path Y must be flipped relative to baseline (never double-flipped back).
                Assert.That(sHR.Path.ControlPoints[1].Position.Y, Is.EqualTo(-sBase.Path.ControlPoints[1].Position.Y).Within(0.01f),
                    $"Slider path double-flipped on loop {i}");
            }
        }

        [Test]
        public void TestTargetDurationCalculatorAndWavCap()
        {
            const int byteRate441 = 44100 * 2 * sizeof(short);
            // 2-minute map (120s), 30s section (30s..60s), target 1 hour (3600s) -> outside = 90s, (3600-90)/30 = 117 loops.
            int loops = ModPractice.ComputeLoopCountForTargetDuration(120_000, 30_000, 60_000, true, true, 3_600_000, 1.0, byteRate441);
            Assert.That(loops, Is.EqualTo(117));

            double totalMs = ModPractice.ComputePlayableDurationMs(120_000, 30_000, 60_000, loops, true, true, 1.0);
            Assert.That(totalMs, Is.EqualTo(3_600_000).Within(1.0));

            // With 1.5x DT, target 1 hour real-time = 1.5h unadjusted (5400s) -> (5400-90)/30 = 177 loops.
            int dtLoops = ModPractice.ComputeLoopCountForTargetDuration(120_000, 30_000, 60_000, true, true, 3_600_000, 1.5, byteRate441);
            Assert.That(dtLoops, Is.EqualTo(177));

            // Cap must stay strictly below int.MaxValue bytes even at 48kHz stereo.
            const int byteRate48 = 48000 * 2 * sizeof(short);
            int max48 = ModPractice.ComputeMaxLoopsForWavCap(120_000, 30_000, 60_000, true, byteRate48);
            long dataBytes = (long)(ModPractice.ComputePlayableDurationMs(120_000, 30_000, 60_000, max48, true, true, 1.0) / 1000.0 * byteRate48);
            Assert.That(dataBytes + 44, Is.LessThan(int.MaxValue));
        }

        [Test]
        public void TestVirtualLoopedWavStreamZeroCopyUnalignedReadsAndCrossfade()
        {
            const int sr = 1000; // 1 frame = 1 ms for crystal-clear assertions
            const int channels = 2;
            const int totalSrcFrames = 2000;
            short[] samples = new short[totalSrcFrames * channels];

            // Distinct constant levels: [0..400)=1000, [400..1000)=10000, [1000..2000)=20000
            for (int f = 0; f < totalSrcFrames; f++)
            {
                short v = f < 400 ? (short)1000 : f < 1000 ? (short)10000 : (short)20000;
                samples[f * 2] = v;
                samples[f * 2 + 1] = v;
            }

            var pcm = new DecodedPcmAudio(samples, sr, channels);
            var section = new ModPractice.PracticeSection(400, 1000, 4, true, true, 1, 1, 1, 0);

            using var stream = new VirtualLoopedWavStream(pcm, section, crossfadeMs: 20);
            Assert.That(stream, Is.InstanceOf<MemoryStream>());
            Assert.That(stream.Length, Is.EqualTo(44 + (2000 + 3 * 600) * 4));

            // Read via odd unaligned chunk sizes using Read(Span<byte>) and compare against full single-shot read.
            byte[] full = new byte[stream.Length];
            int fullRead = stream.Read(full.AsSpan());
            Assert.That(fullRead, Is.EqualTo(full.Length));
            Assert.That(Encoding.ASCII.GetString(full, 0, 4), Is.EqualTo("RIFF"));
            Assert.That(Encoding.ASCII.GetString(full, 8, 4), Is.EqualTo("WAVE"));

            stream.Position = 0;
            byte[] chunked = new byte[stream.Length];
            int pos = 0;

            while (pos < chunked.Length)
            {
                int take = Math.Min(13, chunked.Length - pos); // prime unaligned chunk size straddling header & samples
                int n = stream.Read(chunked.AsSpan(pos, take));
                Assert.That(n, Is.GreaterThan(0));
                pos += n;
            }

            Assert.That(chunked, Is.EqualTo(full));

            // Verify pre-seam InCubic crossfade at frame 990 (t ~= 0.52 -> t^3 ~= 0.14): blends gently toward 1000 (~8700).
            short sampleAt990 = BitConverter.ToInt16(full, 44 + 990 * 4);
            Assert.That(sampleAt990, Is.InRange((short)7500, (short)9500));

            // Verify near-seam frame 998 (t ~= 0.90 -> t^3 ~= 0.74): mostly incoming (~3300).
            short sampleAt998 = BitConverter.ToInt16(full, 44 + 998 * 4);
            Assert.That(sampleAt998, Is.InRange((short)2000, (short)4500));

            // Verify downbeat at seam 1000 hits full amplitude of sourceStartFrame (10000).
            short sampleAt1000 = BitConverter.ToInt16(full, 44 + 1000 * 4);
            Assert.That(sampleAt1000, Is.EqualTo((short)10000));

            // Verify Seek out of range returns -1.
            Assert.That(stream.Seek(-1, SeekOrigin.Begin), Is.EqualTo(-1));
            Assert.That(stream.Seek(stream.Length + 1, SeekOrigin.Begin), Is.EqualTo(-1));
        }

        [Test]
        public void TestVirtualLoopedWavStreamSeamPcmContinuityAndEqualGain()
        {
            const int sr = 44100;
            const int channels = 2;
            const int totalSrcFrames = sr * 6; // 6 seconds
            short[] samples = new short[totalSrcFrames * channels];

            // Two contrasting continuous sine waves:
            //   around S (1.0s): +20000 * cos(2*pi*220*t)  -> at S (1.0s), sample = +20000
            //   around E (3.0s): -20000 * cos(2*pi*220*t)  -> at E (3.0s), sample = -20000
            // A hard cut from E-1 to S would jump by ~40,000 in a single sample!
            for (int f = 0; f < totalSrcFrames; f++)
            {
                double t = (double)f / sr;
                double sign = f < sr * 2 ? 1.0 : -1.0;
                short v = (short)Math.Round(sign * 20000.0 * Math.Cos(2.0 * Math.PI * 220.0 * t));
                samples[f * 2] = v;
                samples[f * 2 + 1] = v;
            }

            var pcm = new DecodedPcmAudio(samples, sr, channels);
            var section = new ModPractice.PracticeSection(1000, 3000, 3, true, true, 1, 1, 1, 0);

            using var stream = new VirtualLoopedWavStream(pcm, section, ModPractice.CROSSFADE_DURATION_MS);
            byte[] wav = new byte[stream.Length];
            int totalRead = stream.Read(wav.AsSpan());
            Assert.That(totalRead, Is.EqualTo(wav.Length));

            // Hard-cut baseline jump across source E-1 -> S.
            int hardCutJump = Math.Abs(samples[sr * 1 * channels] - samples[(sr * 3 - 1) * channels]);
            Assert.That(hardCutJump, Is.GreaterThan(35_000));

            // Check both loop seams (seam 1 at 3.0s = frame 3*sr, seam 2 at 5.0s = frame 5*sr).
            int crossfadeFrames = (int)Math.Round(ModPractice.CROSSFADE_DURATION_MS / 1000.0 * sr);
            // Normal 220Hz sine peak per-sample step at 44.1kHz is 20000 * 2*pi*220/44100 ~= 627.
            const int max_allowed_step = 1200;

            foreach (int seamFrame in new[] { 3 * sr, 5 * sr })
            {
                int worstStep = 0;

                for (int f = seamFrame - crossfadeFrames - 2; f <= seamFrame + 2; f++)
                {
                    short prev = BitConverter.ToInt16(wav, VirtualLoopedWavStream.WAV_HEADER_SIZE + (f - 1) * channels * sizeof(short));
                    short curr = BitConverter.ToInt16(wav, VirtualLoopedWavStream.WAV_HEADER_SIZE + f * channels * sizeof(short));
                    int diff = Math.Abs(curr - prev);
                    if (diff > worstStep)
                        worstStep = diff;
                }

                Assert.That(worstStep, Is.LessThan(max_allowed_step),
                    $"Discontinuity at seam frame {seamFrame}: max sample-to-sample jump was {worstStep} (hard cut would be {hardCutJump}).");
            }

            // Correlated crossfade check: a constant +12000 signal (fully correlated across the seam) must keep unity gain (no dip, no boost/clip).
            short[] constantSamples = new short[totalSrcFrames * channels];
            Array.Fill(constantSamples, (short)12000);
            var constantPcm = new DecodedPcmAudio(constantSamples, sr, channels);
            using var constStream = new VirtualLoopedWavStream(constantPcm, section, ModPractice.CROSSFADE_DURATION_MS);
            byte[] constWav = new byte[constStream.Length];
            Assert.That(constStream.Read(constWav.AsSpan()), Is.EqualTo(constWav.Length));

            for (int f = 3 * sr - crossfadeFrames; f <= 3 * sr; f++)
            {
                short s = BitConverter.ToInt16(constWav, VirtualLoopedWavStream.WAV_HEADER_SIZE + f * channels * sizeof(short));
                Assert.That(s, Is.InRange((short)11999, (short)12001), $"Unexpected gain drift at frame {f}");
            }

            // Start-at-zero (S = 0 < crossfadeMs) check: crossfade must still apply (fade out to silence) with no hard cut into frame 0.
            short[] startZeroSamples = new short[totalSrcFrames * channels];
            for (int f = 0; f < totalSrcFrames; f++)
            {
                // Ramp up from 0 at frame 0, steady +20000 by end of section at 2.0s.
                short v = f < 100 ? (short)(f * 200) : (short)20000;
                startZeroSamples[f * 2] = v;
                startZeroSamples[f * 2 + 1] = v;
            }

            var startZeroPcm = new DecodedPcmAudio(startZeroSamples, sr, channels);
            var startZeroSection = new ModPractice.PracticeSection(0, 2000, 2, true, true, 0, 1, 1, 0);
            using var startZeroStream = new VirtualLoopedWavStream(startZeroPcm, startZeroSection, ModPractice.CROSSFADE_DURATION_MS);
            byte[] startZeroWav = new byte[startZeroStream.Length];
            Assert.That(startZeroStream.Read(startZeroWav.AsSpan()), Is.EqualTo(startZeroWav.Length));

            short beforeZeroSeam = BitConverter.ToInt16(startZeroWav, VirtualLoopedWavStream.WAV_HEADER_SIZE + (2 * sr - 1) * channels * sizeof(short));
            short atZeroSeam = BitConverter.ToInt16(startZeroWav, VirtualLoopedWavStream.WAV_HEADER_SIZE + (2 * sr) * channels * sizeof(short));
            Assert.That(Math.Abs(atZeroSeam - beforeZeroSeam), Is.LessThan(500),
                $"Hard cut at S=0 seam: before={beforeZeroSeam}, at={atZeroSeam}");
        }

        [Test]
        public void TestVirtualLoopedWavStreamEqualPowerCrossfadeKeepsUncorrelatedLoudness()
        {
            const int sr = 44100;
            const int channels = 2;
            int totalSrcFrames = sr * 4;

            var rng = new Random(1234);
            short[] samples = new short[totalSrcFrames * channels];

            for (int f = 0; f < totalSrcFrames; f++)
            {
                short v = (short)rng.Next(-8000, 8001);
                samples[f * 2] = v;
                samples[f * 2 + 1] = v;
            }

            var pcm = new DecodedPcmAudio(samples, sr, channels);
            var section = new ModPractice.PracticeSection(1000, 3000, 2, true, true, 1, 1, 1, 0);

            using var stream = new VirtualLoopedWavStream(pcm, section, ModPractice.CROSSFADE_DURATION_MS);
            Assert.That(ModPractice.CROSSFADE_DURATION_MS, Is.EqualTo(160.0));
            Assert.That(stream.PreFadeFrames, Is.EqualTo((long)Math.Round(ModPractice.CROSSFADE_DURATION_MS / 1000.0 * sr)));

            byte[] wav = new byte[stream.Length];
            Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));

            double rms(int start, int end)
            {
                double sum = 0;
                for (int f = start; f < end; f++)
                {
                    double v = BitConverter.ToInt16(wav, VirtualLoopedWavStream.WAV_HEADER_SIZE + f * channels * sizeof(short));
                    sum += v * v;
                }

                return Math.Sqrt(sum / (end - start));
            }

            double baseline = rms(sr / 2, sr);
            int seam = 3 * sr;
            int window = sr / 100;

            for (int f = seam - (int)stream.PreFadeFrames; f + window <= seam; f += window)
            {
                double db = 20 * Math.Log10(rms(f, f + window) / baseline);
                // Keep unrelated audio close to its original level even as the gains cross.
                Assert.That(db, Is.InRange(-0.9, 0.9), $"Loudness changed by {db:0.00} dB at frame {f}");
            }
        }

        [Test]
        public void TestAdaptiveFadesKeepMatchingAudioAtUnity()
        {
            const int rate = 12000;
            var samples = new short[13 * rate * 2];

            // Identical on both sides, with content in all three bands and different left/right channels.
            for (int f = 0; f < samples.Length / 2; f++)
            {
                double t = 2 * Math.PI * (f % rate) / rate;
                samples[2 * f] = (short)(9000 * Math.Sin(80 * t) + 12000 * Math.Cos(800 * t) + 9000 * Math.Sin(5000 * t));
                samples[2 * f + 1] = (short)(-18000 * Math.Cos(800 * t));
            }

            var pcm = new DecodedPcmAudio(samples, rate, 2);
            foreach (var style in Enum.GetValues<ModPractice.PracticeFadeStyle>())
            {
                if (style is ModPractice.PracticeFadeStyle.Cut or ModPractice.PracticeFadeStyle.OutIn)
                    continue;

                using var stream = new VirtualLoopedWavStream(pcm, makeLongFadeSection(style));
                int first = (int)(10 * rate - stream.PreFadeFrames);
                int count = (int)(stream.PreFadeFrames + stream.PostFadeFrames);
                Assert.That(count, Is.Positive, style.ToString());
                stream.Position = VirtualLoopedWavStream.WAV_HEADER_SIZE + first * 4;
                byte[] overlap = new byte[count * 4];
                stream.ReadExactly(overlap);
                int worst = 0;
                for (int i = 0; i < count * 2; i++)
                    worst = Math.Max(worst, Math.Abs(BitConverter.ToInt16(overlap, i * 2) - samples[first * 2 + i]));

                Assert.That(worst, Is.LessThanOrEqualTo(2), style.ToString());
            }
        }

        [TestCase(ModPractice.PracticeFadeStyle.FourBeat, -1000)]
        [TestCase(ModPractice.PracticeFadeStyle.FourBeatTail, 1000)]
        public void TestAdaptiveBeatFadeCoversQuietPassageHalfwayThrough(ModPractice.PracticeFadeStyle style, int offset)
        {
            const int rate = 10000;
            var samples = new short[13 * rate];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = (short)(15000 * Math.Sin(2 * Math.PI * (i < 7 * rate ? 500 : 800) * i / rate));

            int middle = offset * rate / 1000;
            Array.Clear(samples, 4 * rate + middle - rate / 8, rate / 4);
            using var stream = new VirtualLoopedWavStream(new DecodedPcmAudio(samples, rate, 1), makeLongFadeSection(style), smartSeam: false);
            stream.Position = VirtualLoopedWavStream.WAV_HEADER_SIZE + (10 * rate + middle - rate / 20) * 2;
            byte[] audio = new byte[rate / 10 * 2];
            stream.ReadExactly(audio);
            double power = 0;
            for (int i = 0; i < audio.Length; i += 2)
            {
                double sample = BitConverter.ToInt16(audio, i);
                power += sample * sample;
            }

            Assert.That(Math.Sqrt(power / (rate / 10)), Is.EqualTo(15000 / Math.Sqrt(2)).Within(300));
        }

        [Test]
        public void TestAdaptiveFadeLimitsPeaksAcrossBothChannels()
        {
            const int rate = 10000;
            var samples = new short[4 * rate * 2];
            for (int i = 0; i < samples.Length / 2; i++)
            {
                // Two unrelated tones peak together in the middle of the fade.
                samples[i * 2] = (short)(30000 * Math.Cos(2 * Math.PI * (i < 2 * rate ? 500 : 800) * i / rate));
                samples[i * 2 + 1] = (short)(samples[i * 2] / 2);
            }

            using var stream = new VirtualLoopedWavStream(new DecodedPcmAudio(samples, rate, 2), makeFadeSection(ModPractice.PracticeFadeStyle.Smooth), smartSeam: false);
            stream.Position = VirtualLoopedWavStream.WAV_HEADER_SIZE + (3 * rate - stream.PreFadeFrames / 2) * 4;
            byte[] peak = new byte[12];
            stream.ReadExactly(peak);
            int left = BitConverter.ToInt16(peak, 0);
            Assert.That(left, Is.InRange(32000, 32766));
            Assert.That(BitConverter.ToInt16(peak, 2), Is.EqualTo(left / 2).Within(1));

            // Two frames later the sum fits without limiting. The peak must not pull it down.
            int offset = 2 - (int)stream.PreFadeFrames / 2;
            double expected = (samples[(3 * rate + offset) * 2] + samples[(rate + offset) * 2]) / Math.Sqrt(2);
            Assert.That(BitConverter.ToInt16(peak, 8), Is.EqualTo(expected).Within(50));
        }

        [TestCase(ModPractice.PracticeFadeStyle.BeatTail, 1)]
        [TestCase(ModPractice.PracticeFadeStyle.TwoBeatTail, 2)]
        [TestCase(ModPractice.PracticeFadeStyle.ThreeBeatTail, 3)]
        [TestCase(ModPractice.PracticeFadeStyle.FourBeatTail, 4)]
        public void TestBeatTailFadesOnlyAfterSeamForNBeats(ModPractice.PracticeFadeStyle style, int beats)
        {
            const int sr = 1000;
            const int channels = 2;
            var rng = new Random(42);
            short[] samples = new short[10_000 * channels];

            for (int i = 0; i < samples.Length; i++)
                samples[i] = (short)rng.Next(-8000, 8001);

            // No control points: the fade beat falls back to 500 ms.
            var section = new ModPractice.PracticeSection(1000, 6000, 2, true, true, 1, 1, 1, 0, style);
            using var stream = new VirtualLoopedWavStream(new DecodedPcmAudio(samples, sr, channels), section);

            Assert.That(stream.PreFadeFrames, Is.EqualTo(0));
            Assert.That(stream.PostFadeFrames, Is.EqualTo(500 * beats));
        }

        [Test]
        public void TestBeatTailFallsBackToBeatCrossfadeOnVolumeMismatch()
        {
            const int sr = 1000;
            const int channels = 2;
            short[] samples = new short[10_000 * channels];

            // Quiet section start, loud section end: the tail check fails.
            for (int f = 0; f < 10_000; f++)
                samples[f * 2] = samples[f * 2 + 1] = f < 3000 ? (short)500 : (short)10000;

            var pcm = new DecodedPcmAudio(samples, sr, channels);
            using var tail = new VirtualLoopedWavStream(pcm, new ModPractice.PracticeSection(1000, 6000, 2, true, true, 1, 1, 1, 0, ModPractice.PracticeFadeStyle.BeatTail));
            using var beat = new VirtualLoopedWavStream(pcm, new ModPractice.PracticeSection(1000, 6000, 2, true, true, 1, 1, 1, 0, ModPractice.PracticeFadeStyle.Beat));

            byte[] tailWav = new byte[tail.Length];
            byte[] beatWav = new byte[beat.Length];
            tail.ReadExactly(tailWav);
            beat.ReadExactly(beatWav);

            Assert.That(tailWav, Is.EqualTo(beatWav));
        }

        [Test]
        public void TestVirtualLoopedWavStreamAdaptiveOverlapPreventsSilentGap()
        {
            const int sr = 44100;
            const int channels = 2;

            static double measureWavWindowRms(byte[] wav, int startFrame, int endFrame)
            {
                double sumSq = 0;
                int count = 0;

                for (int f = startFrame; f < endFrame; f++)
                {
                    for (int ch = 0; ch < channels; ch++)
                    {
                        short s = BitConverter.ToInt16(wav, VirtualLoopedWavStream.WAV_HEADER_SIZE + (f * channels + ch) * sizeof(short));
                        sumSq += (double)s * s;
                        count++;
                    }
                }

                return count > 0 ? Math.Sqrt(sumSq / count) / 32767.0 : 0;
            }

            static int maxSampleStep(byte[] wav, int startFrame, int endFrame)
            {
                int worst = 0;

                for (int f = Math.Max(1, startFrame); f <= endFrame; f++)
                {
                    short prev = BitConverter.ToInt16(wav, VirtualLoopedWavStream.WAV_HEADER_SIZE + (f - 1) * channels * sizeof(short));
                    short curr = BitConverter.ToInt16(wav, VirtualLoopedWavStream.WAV_HEADER_SIZE + f * channels * sizeof(short));
                    int diff = Math.Abs(curr - prev);
                    if (diff > worst)
                        worst = diff;
                }

                return worst;
            }

            // Case A: Silent pre-start lead-in (like Entire map S=820ms), audio starts right at S and continues past E.
            {
                int totalFrames = sr * 6;
                short[] samples = new short[totalFrames * channels];

                for (int f = sr; f < totalFrames; f++)
                {
                    double t = (double)f / sr;
                    double amp = f < 4 * sr ? 20000.0 : 16000.0;
                    short v = (short)Math.Round(amp * Math.Sin(2.0 * Math.PI * 220.0 * t));
                    samples[f * 2] = v;
                    samples[f * 2 + 1] = v;
                }

                var pcm = new DecodedPcmAudio(samples, sr, channels);
                var section = new ModPractice.PracticeSection(1000, 4000, 3, true, true, 0, 1, 1, 0);

                using var stream = new VirtualLoopedWavStream(pcm, section, ModPractice.CROSSFADE_DURATION_MS);
                Assert.That(stream.PreFadeFrames, Is.EqualTo(0));
                Assert.That(stream.PostFadeFrames, Is.GreaterThan(0));

                byte[] wav = new byte[stream.Length];
                Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));

                int seam = 4 * sr;
                int binFrames = sr / 50; // 20 ms bins

                for (int f = seam - sr / 4; f < seam + sr / 4; f += binFrames)
                {
                    double rms = measureWavWindowRms(wav, f, f + binFrames);
                    Assert.That(rms, Is.GreaterThan(0.15), $"Silent dip detected near seam at offset {(f - seam) * 1000.0 / sr:F0} ms (rms={rms:F4})");
                }

                Assert.That(maxSampleStep(wav, seam - 10, seam + (int)stream.PostFadeFrames + 10), Is.LessThan(1200));
            }

            // Case B: Silent lead-in continuing AFTER S (e.g. S=0 with 600ms silent intro), audio tail continues past E.
            {
                int totalFrames = sr * 6;
                short[] samples = new short[totalFrames * channels];
                int musicStart = (int)(0.6 * sr);

                for (int f = musicStart; f < totalFrames; f++)
                {
                    double t = (double)f / sr;
                    short v = (short)Math.Round(18000.0 * Math.Sin(2.0 * Math.PI * 220.0 * t));
                    samples[f * 2] = v;
                    samples[f * 2 + 1] = v;
                }

                var pcm = new DecodedPcmAudio(samples, sr, channels);
                var section = new ModPractice.PracticeSection(0, 4000, 2, true, true, 0, 1, 1, 0);

                using var stream = new VirtualLoopedWavStream(pcm, section, ModPractice.CROSSFADE_DURATION_MS);
                Assert.That(stream.PreFadeFrames, Is.EqualTo(0));
                Assert.That(stream.PostFadeFrames, Is.GreaterThan((long)(0.5 * sr)));

                byte[] wav = new byte[stream.Length];
                Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));

                int seam = 4 * sr;
                int binFrames = sr / 20; // 50 ms bins across the 600 ms silent lead-in

                for (int f = seam - sr / 5; f < seam + (int)(0.55 * sr); f += binFrames)
                {
                    double rms = measureWavWindowRms(wav, f, f + binFrames);
                    Assert.That(rms, Is.GreaterThan(0.35), $"Silent gap in lead-in at offset {(f - seam) * 1000.0 / sr:F0} ms (rms={rms:F4})");
                }

                Assert.That(maxSampleStep(wav, seam - 10, seam + (int)stream.PostFadeFrames + 10), Is.LessThan(1200));
            }

            // Case C: Silent outgoing tail BEFORE E, loud audio BEFORE S -> extended pre-seam fade-in fills gap.
            {
                int totalFrames = sr * 6;
                short[] samples = new short[totalFrames * channels];
                int silenceStart = (int)(3.4 * sr);

                for (int f = 0; f < silenceStart; f++)
                {
                    double t = (double)f / sr;
                    short v = (short)Math.Round(18000.0 * Math.Sin(2.0 * Math.PI * 220.0 * t));
                    samples[f * 2] = v;
                    samples[f * 2 + 1] = v;
                }

                var pcm = new DecodedPcmAudio(samples, sr, channels);
                var section = new ModPractice.PracticeSection(1500, 4000, 2, true, true, 1, 1, 1, 0);

                using var stream = new VirtualLoopedWavStream(pcm, section, ModPractice.CROSSFADE_DURATION_MS);
                Assert.That(stream.PostFadeFrames, Is.EqualTo(0));
                Assert.That(stream.PreFadeFrames, Is.GreaterThan((long)(0.5 * sr)));

                byte[] wav = new byte[stream.Length];
                Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));

                int seam = 4 * sr;
                int binFrames = sr / 20;

                // Last 400 ms before seam (which was dead silence in source) should now carry faded-in audio.
                for (int f = seam - (int)(0.4 * sr); f < seam; f += binFrames)
                {
                    double rms = measureWavWindowRms(wav, f, f + binFrames);
                    Assert.That(rms, Is.GreaterThan(0.35), $"Silent gap before E at offset {(f - seam) * 1000.0 / sr:F0} ms (rms={rms:F4})");
                }

                Assert.That(maxSampleStep(wav, seam - (int)stream.PreFadeFrames - 10, seam + 10), Is.LessThan(1200));
            }
        }

        [Test]
        public void TestMapPracticeTimeToOriginalIntroLoopOutroAndPlayIntroOff()
        {
            // PlayIntro = true: S=10s, E=25s, L=15s, 4 loops -> loops end at 10s + 60s = 70s.
            var withIntro = new ModPractice.PracticeSection(10_000, 25_000, 4, true, true, 10, 20, 10, 0);

            Assert.That(ModPractice.MapPracticeTimeToOriginal(4_200, withIntro), Is.EqualTo(4_200).Within(0.01));
            Assert.That(ModPractice.MapPracticeTimeToOriginal(10_000, withIntro), Is.EqualTo(10_000).Within(0.01));
            Assert.That(ModPractice.MapPracticeTimeToOriginal(17_500, withIntro), Is.EqualTo(17_500).Within(0.01));
            Assert.That(ModPractice.MapPracticeTimeToOriginal(25_000, withIntro), Is.EqualTo(10_000).Within(0.01));
            Assert.That(ModPractice.MapPracticeTimeToOriginal(32_500, withIntro), Is.EqualTo(17_500).Within(0.01));
            Assert.That(ModPractice.MapPracticeTimeToOriginal(55_000, withIntro), Is.EqualTo(10_000).Within(0.01));
            Assert.That(ModPractice.MapPracticeTimeToOriginal(69_500, withIntro), Is.EqualTo(24_500).Within(0.01));
            Assert.That(ModPractice.MapPracticeTimeToOriginal(70_000, withIntro), Is.EqualTo(25_000).Within(0.01));
            Assert.That(ModPractice.MapPracticeTimeToOriginal(75_500, withIntro), Is.EqualTo(30_500).Within(0.01));

            // PlayIntro = false: ModPractice keeps loop 0 in [S, E) coordinates; overrideStart starts just before S.
            var withoutIntro = new ModPractice.PracticeSection(51_408, 70_231, 3, false, false, 0, 50, 0, 0);
            const double kiaiLen = 70_231 - 51_408;

            Assert.That(ModPractice.MapPracticeTimeToOriginal(50_408, withoutIntro), Is.EqualTo(50_408).Within(0.01));
            Assert.That(ModPractice.MapPracticeTimeToOriginal(55_000, withoutIntro), Is.EqualTo(55_000).Within(0.01));
            Assert.That(ModPractice.MapPracticeTimeToOriginal(51_408 + 2 * kiaiLen + 3_000, withoutIntro), Is.EqualTo(54_408).Within(0.01));
            // 2.5s results delay past last loop end maps into original song after E.
            Assert.That(ModPractice.MapPracticeTimeToOriginal(70_231 + 2 * kiaiLen + 2_500, withoutIntro), Is.EqualTo(72_731).Within(0.01));

            // Edge cases: negative, NaN, single loop.
            Assert.That(ModPractice.MapPracticeTimeToOriginal(-500, withIntro), Is.EqualTo(0));
            Assert.That(ModPractice.MapPracticeTimeToOriginal(double.NaN, withIntro), Is.EqualTo(0));

            var singleLoop = new ModPractice.PracticeSection(10_000, 25_000, 1, true, true, 10, 20, 10, 0);
            Assert.That(ModPractice.MapPracticeTimeToOriginal(40_000, singleLoop), Is.EqualTo(40_000).Within(0.01));
        }

        [Test]
        public void TestPracticeRankHelpersInformationalPPAndLeaderboardDemotion()
        {
            var ruleset = new OsuRuleset();
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    Ruleset = ruleset.RulesetInfo,
                    Length = 30_000,
                    Status = BeatmapOnlineStatus.Ranked,
                },
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 250 });

            for (int t = 1000; t <= 25_000; t += 250)
            {
                beatmap.HitObjects.Add(new HitCircle
                {
                    StartTime = t,
                    Position = new Vector2(100 + (t / 250 % 4) * 90, 100 + (t / 500 % 3) * 80),
                });
            }

            var working = new TestWorkingBeatmap(beatmap);

            var practiceMod = new OsuModPractice
            {
                StartTime = { Value = 4000 },
                EndTime = { Value = 12000 },
                LoopCount = { Value = 3 },
                PlayIntro = { Value = true },
                ContinueAfterLoop = { Value = true },
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };

            var playableLooped = working.GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { practiceMod });
            var scoreProcessor = ruleset.CreateScoreProcessor();
            scoreProcessor.Mods.Value = new Mod[] { practiceMod };
            scoreProcessor.ApplyBeatmap(playableLooped);

            var practicePass = new ScoreInfo(beatmap.BeatmapInfo, ruleset.RulesetInfo)
            {
                Passed = true,
                Rank = ScoreRank.S,
                Accuracy = 0.99,
                MaxCombo = scoreProcessor.MaximumCombo,
                TotalScore = 1_000_000,
                Mods = new Mod[] { practiceMod },
                Statistics = new Dictionary<HitResult, int>
                {
                    [HitResult.Great] = playableLooped.HitObjects.Count - 2,
                    [HitResult.Ok] = 2,
                    [HitResult.Miss] = 0,
                },
                MaximumStatistics = scoreProcessor.MaximumStatistics,
            };
            var practiceFail = new ScoreInfo(beatmap.BeatmapInfo, ruleset.RulesetInfo)
            {
                Rank = ScoreRank.F,
                TotalScore = 500_000,
                Mods = new Mod[] { practiceMod },
            };
            var normalScore = new ScoreInfo(beatmap.BeatmapInfo, ruleset.RulesetInfo)
            {
                Rank = ScoreRank.A,
                TotalScore = 600_000,
                Mods = Array.Empty<Mod>(),
            };

            Assert.That(NoPerformanceMods.IsNoPerformanceScore(practicePass), Is.True);
            Assert.That(NoPerformanceMods.IsNoPerformanceScore(normalScore), Is.False);
            Assert.That(LocalProfilePolicy.HasUnrankedMods(practicePass, countAllAsRanked: true, countRelaxAutopilot: true), Is.True);
            Assert.That(PracticeScoreHelper.ShouldDisplayPracticeRank(practicePass), Is.True);
            Assert.That(PracticeScoreHelper.ShouldDisplayPracticeRank(practiceFail), Is.False);
            Assert.That(PracticeScoreHelper.GetSubRankLetter(ScoreRank.XH), Is.EqualTo("SS"));
            Assert.That(PracticeScoreHelper.GetSubRankLetter(ScoreRank.S), Is.EqualTo("S"));
            Assert.That(PracticeScoreHelper.GetSubRankLetter(ScoreRank.A), Is.EqualTo("A"));

            // PerformanceCalculator calculates non-zero informational PP on the practice-transformed (looped) beatmap.
            var diffAttrs = ruleset.CreateDifficultyCalculator(working).Calculate(practicePass.Mods);
            var perfCalc = ruleset.CreatePerformanceCalculator()!;
            var perfAttrs = perfCalc.Calculate(practicePass, diffAttrs);
            Assert.That(perfAttrs.Total, Is.GreaterThan(0));

            // Leaderboard ordering must demote Practice below normal scores (even when reversed!).
            var ordered = new[] { practicePass, normalScore }.OrderByTotalScore().ToArray();
            Assert.That(ordered[0], Is.SameAs(normalScore));
            Assert.That(ordered[1], Is.SameAs(practicePass));

            var reversed = new[] { practicePass, normalScore }.OrderByCriteria(LeaderboardSortMode.Score, reversed: true).ToArray();
            Assert.That(reversed[0], Is.SameAs(normalScore));
            Assert.That(reversed[1], Is.SameAs(practicePass));
        }

        [Test]
        public void TestVirtualLoopedWavStreamChunkedReadMatchesReferencePerFrame()
        {
            const int sr = 1000;
            const int channels = 2;

            // Put the overlapping signals on opposite channels so their correlation is exactly zero.
            static byte[] renderReferencePerFrame(DecodedPcmAudio pcm, ModPractice.PracticeSection section, long preFade, long postFade)
            {
                int chCount = pcm.Channels;
                int blockAlign = chCount * sizeof(short);
                short[] src = pcm.Samples;
                long srcFrames = pcm.FrameCount;
                double s = section.StartTime;
                double e = section.EndTime;
                double len = section.SectionLength;
                int loops = section.LoopCount;
                long srcStart = Math.Max(0, (long)Math.Round(s / 1000.0 * pcm.SampleRate));
                long srcEnd = Math.Max(srcStart + 1, (long)Math.Round(e / 1000.0 * pcm.SampleRate));

                long[] seams = new long[loops + 1];
                for (int i = 0; i <= loops; i++)
                    seams[i] = Math.Max(0, (long)Math.Round((s + i * len) / 1000.0 * pcm.SampleRate));

                long outroFrames = section.ContinueAfterLoop
                    ? Math.Max(0, srcFrames - srcEnd)
                    : Math.Min(Math.Max(0, srcFrames - srcEnd), (long)Math.Round(ModPractice.OUTRO_TAIL_MS / 1000.0 * pcm.SampleRate));

                long totalFrames = seams[loops] + outroFrames;
                byte[] output = new byte[totalFrames * blockAlign];

                for (long vf = 0; vf < totalFrames; vf++)
                {
                    long fA;
                    long fB = -1;
                    float gA = 1f;
                    float gB = 0f;

                    if (vf < seams[1])
                    {
                        fA = vf;
                        if (loops > 1 && preFade > 0)
                        {
                            long dist = seams[1] - vf;
                            if (dist > 0 && dist <= preFade)
                            {
                                long into = preFade - dist;
                                fB = srcStart - preFade + into;
                                float t = Math.Clamp((float)(into + 1) / (preFade + 1), 0f, 1f);
                                float t3 = t * t * t;
                                gA = 1f - t3;
                                gB = t3;
                            }
                        }
                    }
                    else if (vf < seams[loops])
                    {
                        int loopIdx = 1;
                        while (loopIdx < loops - 1 && vf >= seams[loopIdx + 1])
                            loopIdx++;

                        long off = vf - seams[loopIdx];
                        fA = srcStart + off;

                        if (postFade > 0 && off < postFade)
                        {
                            fB = srcEnd + off;
                            float angle = Math.Clamp((float)(off + 1) / (postFade + 1), 0f, 1f) * (MathF.PI / 2);
                            gB = MathF.Cos(angle);
                            gA = MathF.Sin(angle);
                        }
                        else if (loopIdx < loops - 1 && preFade > 0)
                        {
                            long dist = seams[loopIdx + 1] - vf;
                            if (dist > 0 && dist <= preFade)
                            {
                                long into = preFade - dist;
                                fB = srcStart - preFade + into;
                                float t = Math.Clamp((float)(into + 1) / (preFade + 1), 0f, 1f);
                                float t3 = t * t * t;
                                gA = 1f - t3;
                                gB = t3;
                            }
                        }
                    }
                    else
                    {
                        fA = srcEnd + (vf - seams[loops]);
                    }

                    float scale = 1 / MathF.Sqrt(gA * gA + gB * gB);
                    gA *= scale;
                    gB *= scale;

                    for (int ch = 0; ch < chCount; ch++)
                    {
                        int a = fA >= 0 && fA < srcFrames ? src[fA * chCount + ch] : 0;
                        short sample;

                        if (gB <= 0f && gA >= 1f)
                            sample = (short)a;
                        else
                        {
                            int b = fB >= 0 && fB < srcFrames ? src[fB * chCount + ch] : 0;
                            sample = (short)Math.Clamp((int)Math.Round(a * gA + b * gB), short.MinValue, short.MaxValue);
                        }

                        long dst = vf * blockAlign + ch * sizeof(short);
                        output[dst] = (byte)(sample & 0xFF);
                        output[dst + 1] = (byte)((sample >> 8) & 0xFF);
                    }
                }

                return output;
            }

            // Case 1: pre-fade with varied L/R synthetic waveforms across intro, 4 loops, outro, and various chunk sizes.
            {
                const int totalFrames = 2000;
                short[] samples = new short[totalFrames * channels];

                for (int f = 0; f < totalFrames; f++)
                {
                    samples[f * 2] = (short)(Math.Sin(f * 0.13) * 18000);
                    samples[f * 2 + 1] = (short)(Math.Cos(f * 0.09) * 15000);
                }

                for (int f = 240; f < 300; f++)
                {
                    samples[f * 2] = 0;
                    samples[(f + 600) * 2 + 1] = 0;
                }

                var pcm = new DecodedPcmAudio(samples, sr, channels);
                var section = new ModPractice.PracticeSection(300, 900, 4, true, true, 1, 1, 1, 0);

                using var stream = new VirtualLoopedWavStream(pcm, section, crossfadeMs: 60, smartSeam: false);
                Assert.That(stream.PreFadeFrames, Is.GreaterThan(0));
                Assert.That(stream.PostFadeFrames, Is.EqualTo(0));

                byte[] expectedPcm = renderReferencePerFrame(pcm, section, stream.PreFadeFrames, stream.PostFadeFrames);

                foreach (int chunkSize in new[] { 1, 7, 13, 64, 513, 4096 })
                {
                    stream.Position = VirtualLoopedWavStream.WAV_HEADER_SIZE;
                    byte[] actualPcm = new byte[expectedPcm.Length];
                    int offset = 0;

                    while (offset < actualPcm.Length)
                    {
                        int n = stream.Read(actualPcm, offset, Math.Min(chunkSize, actualPcm.Length - offset));
                        Assert.That(n, Is.GreaterThan(0));
                        offset += n;
                    }

                    Assert.That(actualPcm, Is.EqualTo(expectedPcm), $"Mismatch with chunkSize={chunkSize} on pre-fade stream");
                }
            }

            // Case 2: S < crossfadeMs (out-of-bounds negative sourceFrameB during pre-fade).
            {
                const int totalFrames = 1200;
                short[] samples = new short[totalFrames * channels];

                for (int f = 0; f < totalFrames; f++)
                {
                    samples[f * 2] = (short)(Math.Sin(f * 0.2) * 14000);
                    samples[f * 2 + 1] = (short)(Math.Cos(f * 0.15) * 14000);
                }

                // No usable lead-in or continuation. Frames before the song must be padded with zeros.
                Array.Clear(samples, 0, 10 * channels);
                Array.Clear(samples, 500 * channels, 80 * channels);
                var pcm = new DecodedPcmAudio(samples, sr, channels);
                var section = new ModPractice.PracticeSection(10, 500, 3, true, false, 0, 1, 1, 0);

                using var stream = new VirtualLoopedWavStream(pcm, section, crossfadeMs: 80, smartSeam: false);
                byte[] expectedPcm = renderReferencePerFrame(pcm, section, stream.PreFadeFrames, stream.PostFadeFrames);

                stream.Position = VirtualLoopedWavStream.WAV_HEADER_SIZE;
                byte[] actualPcm = new byte[expectedPcm.Length];
                int read = stream.Read(actualPcm.AsSpan());
                Assert.That(read, Is.EqualTo(expectedPcm.Length));
                Assert.That(actualPcm, Is.EqualTo(expectedPcm));
            }

            // Case 3: adaptive post-fade (quiet pre-start, loud post-start, loud continuation after E).
            {
                const int totalFrames = 2400;
                short[] samples = new short[totalFrames * channels];

                for (int f = 400; f < totalFrames; f++)
                {
                    samples[f * 2] = (short)(Math.Sin(f * 0.11) * 19000);
                    samples[f * 2 + 1] = (short)(Math.Cos(f * 0.17) * 17000);
                }

                for (int f = 400; f < 480; f++)
                {
                    samples[f * 2] = 0;
                    samples[(f + 800) * 2 + 1] = 0;
                }

                var pcm = new DecodedPcmAudio(samples, sr, channels);
                var section = new ModPractice.PracticeSection(400, 1200, 3, true, true, 0, 1, 1, 0);

                using var stream = new VirtualLoopedWavStream(pcm, section, crossfadeMs: 80, smartSeam: false);
                Assert.That(stream.PreFadeFrames, Is.EqualTo(0));
                Assert.That(stream.PostFadeFrames, Is.GreaterThan(0));

                byte[] expectedPcm = renderReferencePerFrame(pcm, section, stream.PreFadeFrames, stream.PostFadeFrames);

                stream.Position = VirtualLoopedWavStream.WAV_HEADER_SIZE;
                byte[] actualPcm = new byte[expectedPcm.Length];
                int pos = 0;

                while (pos < actualPcm.Length)
                    pos += stream.Read(actualPcm.AsSpan(pos, Math.Min(19, actualPcm.Length - pos)));

                Assert.That(actualPcm, Is.EqualTo(expectedPcm));
            }
        }

        [Test]
        public void TestVirtualLoopedWavStreamAdaptivePostFadeDoesNotClipSharpAttack()
        {
            const int sr = 44100;
            const int channels = 2;
            int totalFrames = sr * 6;
            short[] samples = new short[totalFrames * channels];

            // Silent before S (1s), full-scale sharp attack at S and loud continuation past E (4s).
            for (int f = sr; f < totalFrames; f++)
            {
                samples[f * 2] = 30_000;
                samples[f * 2 + 1] = 30_000;
            }

            var pcm = new DecodedPcmAudio(samples, sr, channels);
            var section = new ModPractice.PracticeSection(1000, 4000, 2, true, true, 0, 1, 1, 0);

            using var stream = new VirtualLoopedWavStream(pcm, section, ModPractice.CROSSFADE_DURATION_MS);
            Assert.That(stream.PreFadeFrames, Is.EqualTo(0));
            Assert.That(stream.PostFadeFrames, Is.GreaterThan(0));

            byte[] wav = new byte[stream.Length];
            Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));

            int seam = 4 * sr;

            for (int f = seam; f < seam + (int)stream.PostFadeFrames; f++)
            {
                short s = BitConverter.ToInt16(wav, VirtualLoopedWavStream.WAV_HEADER_SIZE + f * channels * sizeof(short));
                Assert.That(s, Is.InRange((short)29_998, (short)30_002), $"Post-fade frame {f - seam} clipped or dipped: {s}");
            }
        }

        [Test]
        public void TestControlPointsAtLoopEdgesSurviveOnEveryLoop()
        {
            static Beatmap buildEdgeControlPointBeatmap()
            {
                var ruleset = new OsuRuleset();
                var beatmap = new Beatmap
                {
                    BeatmapInfo =
                    {
                        Ruleset = ruleset.RulesetInfo,
                        Length = 30_000,
                    },
                    ControlPointInfo = new LegacyControlPointInfo(),
                };

                var cpi = (LegacyControlPointInfo)beatmap.ControlPointInfo;
                cpi.Add(0, new TimingControlPoint { BeatLength = 500 });
                cpi.Add(10_000.0, new TimingControlPoint { BeatLength = 400 }); // exact S
                cpi.Add(10_000.5, new EffectControlPoint { KiaiMode = true });  // (S, S + 1ms]
                cpi.Add(19_999.5, new EffectControlPoint { KiaiMode = false }); // [E - 1ms, E)
                cpi.Add(20_000.0, new TimingControlPoint { BeatLength = 300 }); // exact E
                cpi.Add(20_000.5, new EffectControlPoint { KiaiMode = true });  // (E, E + 1ms]

                beatmap.HitObjects.Add(new HitCircle { StartTime = 5_000, Position = new Vector2(100, 100) });
                beatmap.HitObjects.Add(new HitCircle { StartTime = 12_000, Position = new Vector2(200, 100) });
                beatmap.HitObjects.Add(new HitCircle { StartTime = 18_000, Position = new Vector2(300, 100) });
                beatmap.HitObjects.Add(new HitCircle { StartTime = 25_000, Position = new Vector2(400, 100) });

                return beatmap;
            }

            var ruleset = new OsuRuleset();
            const double s = 10_000;
            const double e = 20_000;
            const double len = e - s;
            const int loops = 4;

            // Exact boundaries keep all edge points on every loop and outro.
            var mod = new OsuModPractice
            {
                StartTime = { Value = s },
                EndTime = { Value = e },
                LoopCount = { Value = loops },
                PlayIntro = { Value = true },
                ContinueAfterLoop = { Value = true },
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };

            var playable = new TestWorkingBeatmap(buildEdgeControlPointBeatmap()).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod });
            var cpi = playable.ControlPointInfo;

            for (int i = 0; i < loops; i++)
            {
                double offset = i * len;
                Assert.That(cpi.TimingPointAt(s + offset).BeatLength, Is.EqualTo(400).Within(0.01), $"Loop {i} start timing point");
                Assert.That(cpi.EffectPoints.Any(ep => Math.Abs(ep.Time - (10_000.5 + offset)) < 0.01 && ep.KiaiMode), Is.True, $"Loop {i} missing (S, S+1ms] effect point");
                Assert.That(cpi.EffectPoints.Any(ep => Math.Abs(ep.Time - (19_999.5 + offset)) < 0.01 && !ep.KiaiMode), Is.True, $"Loop {i} missing [E-1ms, E) effect point");
            }

            double outroOffset = (loops - 1) * len;
            Assert.That(cpi.TimingPointAt(e + outroOffset).BeatLength, Is.EqualTo(300).Within(0.01), "Outro E timing point");
            Assert.That(cpi.EffectPoints.Any(ep => Math.Abs(ep.Time - (20_000.5 + outroOffset)) < 0.01 && ep.KiaiMode), Is.True, "Outro missing (E, E+1ms] effect point");
        }

        [Test]
        public void TestApplyToBeatmapClampsLoopCountToWavCap()
        {
            var ruleset = new OsuRuleset();
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    Ruleset = ruleset.RulesetInfo,
                    Length = 60_000,
                },
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            beatmap.HitObjects.Add(new HitCircle { StartTime = 15_000, Position = new Vector2(200, 200) });

            var mod = new OsuModPractice
            {
                StartTime = { Value = 10_000 },
                EndTime = { Value = 40_000 },
                LoopCount = { Value = 2000 },
                PlayIntro = { Value = true },
                ContinueAfterLoop = { Value = true },
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };

            Assert.That(mod.TryResolveSection(beatmap.BeatmapInfo, beatmap, out var section), Is.True);
            int expectedCap = ModPractice.ComputeMaxLoopsForWavCap(60_000, 10_000, 40_000, true, ModPractice.DEFAULT_WAV_CAP_BYTE_RATE);
            Assert.That(section.LoopCount, Is.EqualTo(expectedCap));
            Assert.That(section.LoopCount, Is.LessThan(2000));

            var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod });
            Assert.That(playable.HitObjects.Count, Is.EqualTo(expectedCap));

            // VirtualLoopedWavStream at 48kHz stereo agrees on the exact same loop count.
            var pcm48 = new DecodedPcmAudio(new short[48000 * 2 * 60], 48000, 2);
            using var wav = new VirtualLoopedWavStream(pcm48, section);
            Assert.That(wav.LoopCount, Is.EqualTo(expectedCap));
        }

        [Test]
        public void Generate1502044KiaiLoopOsz()
        {
            if (Environment.GetEnvironmentVariable("PATCHSU_GENERATE_1502044") != "1")
                Assert.Ignore("Set PATCHSU_GENERATE_1502044=1 to generate test .osz.");

            string osuData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/share/osu");
            string realmSrc = Path.Combine(osuData, "client.realm");
            string outDir = Environment.GetEnvironmentVariable("PATCHSU_OUTPUT_DIR")
                            ?? Path.Combine(Path.GetTempPath(), "p11-output");
            Directory.CreateDirectory(outDir);

            // Copy client.realm read-only into /tmp to read file hashes without touching live osu! data.
            string tmpDir = Path.Combine(Path.GetTempPath(), "p11-ro-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);

            try
            {
                string realmCopy = Path.Combine(tmpDir, "client.realm");
                File.Copy(realmSrc, realmCopy, overwrite: true);

                string? audioHash = null;
                string? bgHash = null;
                string? osuHash = null;

                var realmConfig = new RealmConfiguration(realmCopy)
                {
                    IsReadOnly = true,
                    SchemaVersion = 53,
                };

                using (var realm = Realm.GetInstance(realmConfig))
                {
                    var set = realm.All<BeatmapSetInfo>().FirstOrDefault(s => s.OnlineID == 659776);
                    Assert.That(set, Is.Not.Null, "BeatmapSet 659776 not found in local Realm copy.");

                    foreach (var f in set!.Files)
                    {
                        if (string.Equals(f.Filename, "audio (2).mp3", StringComparison.OrdinalIgnoreCase))
                            audioHash = f.File.Hash;
                        else if (string.Equals(f.Filename, "haruka.jpg", StringComparison.OrdinalIgnoreCase))
                            bgHash = f.File.Hash;
                        else if (f.Filename.Contains("Kizuna", StringComparison.OrdinalIgnoreCase) && f.Filename.EndsWith(".osu", StringComparison.OrdinalIgnoreCase))
                            osuHash = f.File.Hash;
                    }
                }

                Assert.That(audioHash, Is.Not.Null, "Could not locate audio (2).mp3 hash");
                string audioPath = Path.Combine(osuData, "files", audioHash![..1], audioHash[..2], audioHash);
                string? bgPath = bgHash != null ? Path.Combine(osuData, "files", bgHash[..1], bgHash[..2], bgHash) : null;
                string osuPath = osuHash != null ? Path.Combine(osuData, "files", osuHash[..1], osuHash[..2], osuHash) : real_1502044_osu;

                Assert.That(File.Exists(audioPath), Is.True, $"Missing audio file {audioPath}");

                // Decode source MP3 to raw 16-bit 44.1kHz stereo PCM via ffmpeg (works headless without audio hardware).
                string rawPcmPath = Path.Combine(tmpDir, "src.pcm");
                runProcess("ffmpeg", $"-y -v error -i \"{audioPath}\" -f s16le -acodec pcm_s16le -ac 2 -ar 44100 \"{rawPcmPath}\"");

                byte[] pcmBytes = File.ReadAllBytes(rawPcmPath);
                short[] pcmSamples = new short[pcmBytes.Length / 2];
                Buffer.BlockCopy(pcmBytes, 0, pcmSamples, 0, pcmSamples.Length * 2);
                var decodedPcm = new DecodedPcmAudio(pcmSamples, 44100, 2);

                // Unroll beatmap using our exact OsuModPractice (51114..71996, 4x loops, PlayIntro + ContinueAfterLoop).
                var rawBeatmap = decodeBeatmap(osuPath);
                var working = new TestWorkingBeatmap(rawBeatmap);
                var ruleset = new OsuRuleset();

                var practiceMod = new OsuModPractice
                {
                    StartTime = { Value = 51114 },
                    EndTime = { Value = 71996 },
                    LoopCount = { Value = 4 },
                    PlayIntro = { Value = true },
                    ContinueAfterLoop = { Value = true },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };

                Assert.That(practiceMod.TryResolveSection(rawBeatmap.BeatmapInfo, rawBeatmap, out var section), Is.True);
                var playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { practiceMod });

                // Render crossfaded looped audio through our exact VirtualLoopedWavStream (150ms pre-seam InCubic crossfade).
                string loopedWavPath = Path.Combine(tmpDir, "looped.wav");
                using (var wavStream = new VirtualLoopedWavStream(decodedPcm, section, ModPractice.CROSSFADE_DURATION_MS))
                using (var outFs = File.Create(loopedWavPath))
                    wavStream.CopyTo(outFs);

                string loopedOggPath = Path.Combine(tmpDir, "audio-practice-kiai-x4.ogg");
                runProcess("ffmpeg", $"-y -v error -i \"{loopedWavPath}\" -c:a libvorbis -q:a 6 \"{loopedOggPath}\"");

                // Encode unrolled beatmap with LegacyBeatmapEncoder.
                playable.BeatmapInfo.DifficultyName = "Kizuna [Practice Kiai x4]";
                playable.BeatmapInfo.Metadata.AudioFile = "audio-practice-kiai-x4.ogg";
                playable.BeatmapInfo.OnlineID = -1;
                if (playable.BeatmapInfo.BeatmapSet != null)
                    playable.BeatmapInfo.BeatmapSet.OnlineID = -1;

                string unrolledOsuPath = Path.Combine(tmpDir, "Horie Yui - True truly love (Riana) [Kizuna Practice Kiai x4].osu");
                using (var sw = new StreamWriter(unrolledOsuPath, false, new UTF8Encoding(false)))
                    new LegacyBeatmapEncoder(playable, null, null).Encode(sw);

                // Package generated .osz.
                string generatedOsz = Path.Combine(outDir, "659776-True-truly-love-Kizuna-Practice-Kiai-x4.osz");
                if (File.Exists(generatedOsz)) File.Delete(generatedOsz);

                using (var zip = ZipFile.Open(generatedOsz, ZipArchiveMode.Create))
                {
                    zip.CreateEntryFromFile(unrolledOsuPath, Path.GetFileName(unrolledOsuPath));
                    zip.CreateEntryFromFile(loopedOggPath, "audio-practice-kiai-x4.ogg");
                    if (bgPath != null && File.Exists(bgPath))
                        zip.CreateEntryFromFile(bgPath, "haruka.jpg");
                }

                // Also package clean original 1502044 .osz so the isolated test game can test in-game Practice Mode directly on it!
                string originalOsz = Path.Combine(outDir, "659776-True-truly-love-Kizuna-Original.osz");
                if (File.Exists(originalOsz)) File.Delete(originalOsz);

                using (var zip = ZipFile.Open(originalOsz, ZipArchiveMode.Create))
                {
                    zip.CreateEntryFromFile(osuPath, "Horie Yui - True truly love (Riana) [Kizuna].osu");
                    zip.CreateEntryFromFile(audioPath, "audio (2).mp3");
                    if (bgPath != null && File.Exists(bgPath))
                        zip.CreateEntryFromFile(bgPath, "haruka.jpg");
                }

                Assert.That(new System.IO.FileInfo(generatedOsz).Length, Is.GreaterThan(100_000));
                Assert.That(new System.IO.FileInfo(originalOsz).Length, Is.GreaterThan(100_000));
                TestContext.Out.WriteLine($"GENERATED OSZ: {generatedOsz} ({new System.IO.FileInfo(generatedOsz).Length:N0} bytes)");
                TestContext.Out.WriteLine($"ORIGINAL OSZ:  {originalOsz} ({new System.IO.FileInfo(originalOsz).Length:N0} bytes)");
                TestContext.Out.WriteLine($"Unrolled objects: {playable.HitObjects.Count}, Sliders: {playable.HitObjects.OfType<Slider>().Count()}, Duration: {playable.GetLastObjectTime():F0} ms");
            }
            finally
            {
                try { Directory.Delete(tmpDir, recursive: true); } catch { }
            }
        }

        private static void runProcess(string fileName, string args)
        {
            using var proc = Process.Start(new ProcessStartInfo(fileName, args)
            {
                RedirectStandardError = true,
                UseShellExecute = false,
            })!;
            string stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            Assert.That(proc.ExitCode, Is.EqualTo(0), $"{fileName} failed: {stderr}");
        }

        [TestCase("00:15:250", true, 15_250)]
        [TestCase("01:12:448", true, 72_448)]
        [TestCase("00:22.500", true, 22_500)]
        [TestCase("0:30", true, 30_000)]
        [TestCase("1:02", true, 62_000)]
        [TestCase("12345", true, 12_345)]
        [TestCase("0", true, 0)]
        [TestCase("01:12:448 (1,2,3) - ", true, 72_448)]
        [TestCase("00:10:000 (1,2,3) -", true, 10_000)]
        [TestCase("  00:05:100  ", true, 5_100)]
        [TestCase("", false, 0)]
        [TestCase("   ", false, 0)]
        [TestCase(null, false, 0)]
        [TestCase("-100", false, 0)]
        [TestCase("-1:00", false, 0)]
        [TestCase("1:-5", false, 0)]
        [TestCase("1:92", false, 0)]
        [TestCase("1:60", false, 0)]
        [TestCase("0:60:000", false, 0)]
        [TestCase("1:00:-5", false, 0)]
        [TestCase("NaN", false, 0)]
        [TestCase("Infinity", false, 0)]
        [TestCase("not-a-time", false, 0)]
        public void TestTryParseTimeMs(string? input, bool expectedSuccess, double expectedMs)
        {
            bool ok = PracticeSetupOverlay.TryParseTimeMs(input, out double ms);
            Assert.That(ok, Is.EqualTo(expectedSuccess));

            if (expectedSuccess)
                Assert.That(ms, Is.EqualTo(expectedMs).Within(0.001));
        }

        [TestCase("10:00", true, 600_000)]
        [TestCase("01:14", true, 74_000)]
        [TestCase("1:00:00", true, 3_600_000)]
        [TestCase("1:05:30", true, 3_930_000)]
        [TestCase("90", true, 90_000)]
        [TestCase("1:60:00", false, 0)]
        [TestCase("1:00:60", false, 0)]
        [TestCase("1:-5:00", false, 0)]
        [TestCase("1:00:-5", false, 0)]
        [TestCase("1:-5", false, 0)]
        [TestCase("1:92", false, 0)]
        [TestCase("-10", false, 0)]
        public void TestTryParseTimeMsDurationMode(string? input, bool expectedSuccess, double expectedMs)
        {
            bool ok = PracticeSetupOverlay.TryParseTimeMs(input, out double ms, allowHours: true, bareNumberIsSeconds: true);
            Assert.That(ok, Is.EqualTo(expectedSuccess));

            if (expectedSuccess)
                Assert.That(ms, Is.EqualTo(expectedMs).Within(0.001));
        }

        [Test]
        public void TestMultiPartParsingAndValidation()
        {
            var mod = new OsuModPractice
            {
                StartTime = { Value = 10_000 },
                EndTime = { Value = 20_000 },
                LoopCount = { Value = 2 },
                ExtraParts = { Value = "90000:115000:3;140000:150000:4" },
            };

            var parts = mod.GetParts();
            Assert.That(parts.Count, Is.EqualTo(3));
            Assert.That(parts[0], Is.EqualTo(new ModPractice.PracticePart(10_000, 20_000, 2)));
            Assert.That(parts[1], Is.EqualTo(new ModPractice.PracticePart(90_000, 115_000, 3)));
            Assert.That(parts[2], Is.EqualTo(new ModPractice.PracticePart(140_000, 150_000, 4)));

            // Unsorted extra parts (including one earlier than part 1) are returned sorted by start.
            mod.StartTime.Value = 50_000;
            mod.EndTime.Value = 60_000;
            mod.LoopCount.Value = 2;
            mod.ExtraParts.Value = "80000:90000:5;10000:20000:3";
            parts = mod.GetParts();
            Assert.That(parts.Count, Is.EqualTo(3));
            Assert.That(parts[0].StartTime, Is.EqualTo(10_000));
            Assert.That(parts[1].StartTime, Is.EqualTo(50_000));
            Assert.That(parts[2].StartTime, Is.EqualTo(80_000));

            // Touching parts are allowed (end == next start).
            mod.StartTime.Value = 10_000;
            mod.EndTime.Value = 20_000;
            mod.LoopCount.Value = 2;
            mod.ExtraParts.Value = "20000:30000:3;30000:40000:1";
            parts = mod.GetParts();
            Assert.That(parts.Count, Is.EqualTo(3));

            // Overlapping extras and malformed entries fall back safely without dropping part 1 or valid extras.
            mod.StartTime.Value = 10_000;
            mod.EndTime.Value = 20_000;
            mod.LoopCount.Value = 2;
            mod.ExtraParts.Value = "garbage;15000:25000:3;5000:12000:2;30000:30000:2;40000:35000:2;-100:5000:2;50000:60000:0;50000:60000:3;55000:65000:2;NaN:70000:2";
            parts = mod.GetParts();
            Assert.That(parts.Count, Is.EqualTo(2));
            Assert.That(parts[0], Is.EqualTo(new ModPractice.PracticePart(10_000, 20_000, 2)));
            Assert.That(parts[1], Is.EqualTo(new ModPractice.PracticePart(50_000, 60_000, 3)));

            // Cap at MAX_PARTS (8) total.
            mod.StartTime.Value = 1_000;
            mod.EndTime.Value = 2_000;
            mod.LoopCount.Value = 1;
            mod.ExtraParts.Value = string.Join(';', Enumerable.Range(2, 10).Select(i => $"{i * 2000}:{i * 2000 + 1000}:2"));
            parts = mod.GetParts();
            Assert.That(parts.Count, Is.EqualTo(ModPractice.MAX_PARTS));

            // Invalid part 1 falls back to empty even if ExtraParts has data.
            mod.StartTime.Value = 0;
            mod.EndTime.Value = 0;
            Assert.That(mod.GetParts().Count, Is.EqualTo(0));

            // SetParts sorts, validates, writes part 1 to StartTime/EndTime/LoopCount and extras to ExtraParts.
            mod.SetParts(new[]
            {
                new ModPractice.PracticePart(40_000, 50_000, 3),
                new ModPractice.PracticePart(10_000, 20_000, 2),
                new ModPractice.PracticePart(15_000, 25_000, 4), // overlaps -> dropped
            });
            Assert.That(mod.StartTime.Value, Is.EqualTo(10_000));
            Assert.That(mod.EndTime.Value, Is.EqualTo(20_000));
            Assert.That(mod.LoopCount.Value, Is.EqualTo(2));
            Assert.That(mod.ExtraParts.Value, Is.EqualTo("40000:50000:3:0"));
            Assert.That(mod.GetParts().Count, Is.EqualTo(2));
        }

        [Test]
        public void TestSinglePartMatchesOriginalSinglePartBehaviourExactly()
        {
            var ruleset = new OsuRuleset();
            var beatmap = buildMultiPartTestBeatmap(ruleset);

            var mod = new OsuModPractice
            {
                StartTime = { Value = 10_000 },
                EndTime = { Value = 20_000 },
                LoopCount = { Value = 3 },
                PlayIntro = { Value = true },
                PlayGaps = { Value = true },
                ContinueAfterLoop = { Value = true },
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };

            Assert.That(mod.TryResolveSection(beatmap.BeatmapInfo, beatmap, out var section), Is.True);
            Assert.That(section.Parts.Count, Is.EqualTo(1));
            Assert.That(section.StartTime, Is.EqualTo(10_000));
            Assert.That(section.EndTime, Is.EqualTo(20_000));
            Assert.That(section.LoopCount, Is.EqualTo(3));
            Assert.That(section.SectionLength, Is.EqualTo(10_000));
            Assert.That(section.ExtraDuration, Is.EqualTo(20_000));

            var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod });

            // Intro: 2000, 6000; Part 1 [10000, 20000): 12000, 16000 (x3 -> +0, +10000, +20000);
            // Everything >= 20000 shifted by +20000: 22000->42000, 26000->46000, 32000->52000, 36000->56000, 42000->62000, 46000->66000, 52000->72000, 56000->76000.
            double[] expectedTimes = { 2_000, 6_000, 12_000, 16_000, 22_000, 26_000, 32_000, 36_000, 42_000, 46_000, 52_000, 56_000, 62_000, 66_000, 72_000, 76_000 };
            Assert.That(playable.HitObjects.Select(o => o.StartTime).ToArray(), Is.EqualTo(expectedTimes));

            // Time mapping matches exact 1-part formulas both ways.
            Assert.That(ModPractice.MapPracticeTimeToOriginal(5_000, section), Is.EqualTo(5_000).Within(0.01));
            Assert.That(ModPractice.MapPracticeTimeToOriginal(25_000, section), Is.EqualTo(15_000).Within(0.01));
            Assert.That(ModPractice.MapPracticeTimeToOriginal(45_000, section), Is.EqualTo(25_000).Within(0.01));
            Assert.That(ModPractice.MapOriginalTimeToPractice(5_000, section), Is.EqualTo(5_000).Within(0.01));
            Assert.That(ModPractice.MapOriginalTimeToPractice(15_000, section), Is.EqualTo(15_000).Within(0.01));
            Assert.That(ModPractice.MapOriginalTimeToPractice(25_000, section), Is.EqualTo(45_000).Within(0.01));
        }

        [Test]
        public void TestTwoPartsWithGapsOnAndOff()
        {
            var ruleset = new OsuRuleset();

            // Part 1: [10_000, 20_000) x 2 (len 10s)
            // Gap 1:  [20_000, 30_000)     (len 10s)
            // Part 2: [30_000, 40_000) x 3 (len 10s)
            // Outro:  [40_000, 60_000)
            // --- Gaps ON ---
            {
                var beatmap = buildMultiPartTestBeatmap(ruleset);
                var mod = new OsuModPractice
                {
                    PlayIntro = { Value = true },
                    PlayGaps = { Value = true },
                    ContinueAfterLoop = { Value = true },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };
                mod.SetParts(new[]
                {
                    new ModPractice.PracticePart(10_000, 20_000, 2),
                    new ModPractice.PracticePart(30_000, 40_000, 3),
                });

                Assert.That(mod.TryResolveSection(beatmap.BeatmapInfo, beatmap, out var section), Is.True);
                var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod });

                // Intro: 2k, 6k
                // Part 1 loop 0 [10k,20k): 12k, 16k
                // Part 1 loop 1 [20k,30k): 22k, 26k
                // Gap 1 [30k,40k) from [20k,30k) (+10k): 32k, 36k
                // Part 2 loop 0 [40k,50k) from [30k,40k) (+10k): 42k, 46k
                // Part 2 loop 1 [50k,60k) from [30k,40k) (+20k): 52k, 56k
                // Part 2 loop 2 [60k,70k) from [30k,40k) (+30k): 62k, 66k
                // Outro [70k,90k) from [40k,60k) (+30k): 72k, 76k, 82k, 86k
                double[] expectedTimes =
                {
                    2_000, 6_000,
                    12_000, 16_000, 22_000, 26_000,
                    32_000, 36_000,
                    42_000, 46_000, 52_000, 56_000, 62_000, 66_000,
                    72_000, 76_000, 82_000, 86_000,
                };
                Assert.That(playable.HitObjects.Select(o => o.StartTime).ToArray(), Is.EqualTo(expectedTimes));
                Assert.That(playable.HitObjects.Count, Is.EqualTo(section.TotalObjectCount));

                // Control points: Part 1 BPM=400 Kiai=true, Gap 1 BPM=500 Kiai=false, Part 2 BPM=300 Kiai=true, Outro BPM=600 Kiai=false.
                var cpi = playable.ControlPointInfo;
                Assert.That(cpi.TimingPointAt(12_000).BeatLength, Is.EqualTo(400).Within(0.01));
                Assert.That(cpi.TimingPointAt(22_000).BeatLength, Is.EqualTo(400).Within(0.01));
                Assert.That(cpi.EffectPointAt(22_000).KiaiMode, Is.True);
                Assert.That(cpi.TimingPointAt(32_000).BeatLength, Is.EqualTo(500).Within(0.01));
                Assert.That(cpi.EffectPointAt(32_000).KiaiMode, Is.False);
                Assert.That(cpi.TimingPointAt(42_000).BeatLength, Is.EqualTo(300).Within(0.01));
                Assert.That(cpi.EffectPointAt(42_000).KiaiMode, Is.True);
                Assert.That(cpi.TimingPointAt(52_000).BeatLength, Is.EqualTo(300).Within(0.01));
                Assert.That(cpi.TimingPointAt(62_000).BeatLength, Is.EqualTo(300).Within(0.01));
                Assert.That(cpi.TimingPointAt(72_000).BeatLength, Is.EqualTo(600).Within(0.01));
                Assert.That(cpi.EffectPointAt(72_000).KiaiMode, Is.False);

                // Time mapping both ways.
                Assert.That(ModPractice.MapPracticeTimeToOriginal(5_000, section), Is.EqualTo(5_000).Within(0.01));
                Assert.That(ModPractice.MapPracticeTimeToOriginal(23_000, section), Is.EqualTo(13_000).Within(0.01));
                Assert.That(ModPractice.MapPracticeTimeToOriginal(34_000, section), Is.EqualTo(24_000).Within(0.01));
                Assert.That(ModPractice.MapPracticeTimeToOriginal(55_000, section), Is.EqualTo(35_000).Within(0.01));
                Assert.That(ModPractice.MapPracticeTimeToOriginal(65_000, section), Is.EqualTo(35_000).Within(0.01));
                Assert.That(ModPractice.MapPracticeTimeToOriginal(75_000, section), Is.EqualTo(45_000).Within(0.01));

                Assert.That(ModPractice.MapOriginalTimeToPractice(5_000, section), Is.EqualTo(5_000).Within(0.01));
                Assert.That(ModPractice.MapOriginalTimeToPractice(13_000, section), Is.EqualTo(13_000).Within(0.01));
                Assert.That(ModPractice.MapOriginalTimeToPractice(24_000, section), Is.EqualTo(34_000).Within(0.01));
                Assert.That(ModPractice.MapOriginalTimeToPractice(35_000, section), Is.EqualTo(45_000).Within(0.01));
                Assert.That(ModPractice.MapOriginalTimeToPractice(45_000, section), Is.EqualTo(75_000).Within(0.01));
            }

            // --- Gaps OFF ---
            {
                var beatmap = buildMultiPartTestBeatmap(ruleset);
                var mod = new OsuModPractice
                {
                    PlayIntro = { Value = true },
                    PlayGaps = { Value = false },
                    ContinueAfterLoop = { Value = true },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };
                mod.SetParts(new[]
                {
                    new ModPractice.PracticePart(10_000, 20_000, 2),
                    new ModPractice.PracticePart(30_000, 40_000, 3),
                });

                Assert.That(mod.TryResolveSection(beatmap.BeatmapInfo, beatmap, out var section), Is.True);
                var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod });

                // Intro: 2k, 6k
                // Part 1 loop 0 [10k,20k): 12k, 16k
                // Part 1 loop 1 [20k,30k): 22k, 26k
                // (Gap 1 skipped!)
                // Part 2 loop 0 [30k,40k) from [30k,40k) (+0): 32k, 36k  (forces NewCombo on first note after jump)
                // Part 2 loop 1 [40k,50k) from [30k,40k) (+10k): 42k, 46k
                // Part 2 loop 2 [50k,60k) from [30k,40k) (+20k): 52k, 56k
                // Outro [60k,80k) from [40k,60k) (+20k): 62k, 66k, 72k, 76k
                double[] expectedTimes =
                {
                    2_000, 6_000,
                    12_000, 16_000, 22_000, 26_000,
                    32_000, 36_000, 42_000, 46_000, 52_000, 56_000,
                    62_000, 66_000, 72_000, 76_000,
                };
                Assert.That(playable.HitObjects.Select(o => o.StartTime).ToArray(), Is.EqualTo(expectedTimes));
                Assert.That(playable.HitObjects.Count, Is.EqualTo(section.TotalObjectCount));

                var part2FirstObj = (OsuHitObject)playable.HitObjects.First(o => Math.Abs(o.StartTime - 32_000) < 0.5);
                Assert.That(part2FirstObj.NewCombo, Is.True, "Part 2 first note must force NewCombo after skipped gap");

                // Control points switch cleanly to Part 2 BPM=300 at 30_000 despite skipped gap.
                var cpi = playable.ControlPointInfo;
                Assert.That(cpi.TimingPointAt(29_500).BeatLength, Is.EqualTo(400).Within(0.01));
                Assert.That(cpi.TimingPointAt(30_000).BeatLength, Is.EqualTo(300).Within(0.01));
                Assert.That(cpi.TimingPointAt(40_000).BeatLength, Is.EqualTo(300).Within(0.01));
                Assert.That(cpi.TimingPointAt(50_000).BeatLength, Is.EqualTo(300).Within(0.01));
                Assert.That(cpi.TimingPointAt(60_000).BeatLength, Is.EqualTo(600).Within(0.01));

                // Time mapping both ways (skipped gap [20k, 30k) maps forward to seam at 30k).
                Assert.That(ModPractice.MapPracticeTimeToOriginal(29_900, section), Is.EqualTo(19_900).Within(0.01));
                Assert.That(ModPractice.MapPracticeTimeToOriginal(30_000, section), Is.EqualTo(30_000).Within(0.01));
                Assert.That(ModPractice.MapPracticeTimeToOriginal(45_000, section), Is.EqualTo(35_000).Within(0.01));
                Assert.That(ModPractice.MapPracticeTimeToOriginal(65_000, section), Is.EqualTo(45_000).Within(0.01));

                Assert.That(ModPractice.MapOriginalTimeToPractice(15_000, section), Is.EqualTo(15_000).Within(0.01));
                Assert.That(ModPractice.MapOriginalTimeToPractice(25_000, section), Is.EqualTo(30_000).Within(0.01));
                Assert.That(ModPractice.MapOriginalTimeToPractice(35_000, section), Is.EqualTo(35_000).Within(0.01));
                Assert.That(ModPractice.MapOriginalTimeToPractice(45_000, section), Is.EqualTo(65_000).Within(0.01));
            }
        }

        [Test]
        public void TestEndSkipKeepsLastPassWhenRunContinues()
        {
            var ruleset = new OsuRuleset();

            double[] play(bool playGaps, bool outro, params ModPractice.PracticePart[] parts)
            {
                var beatmap = buildMultiPartTestBeatmap(ruleset);
                var mod = new OsuModPractice
                {
                    PlayIntro = { Value = true },
                    PlayGaps = { Value = playGaps },
                    ContinueAfterLoop = { Value = outro },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };
                mod.SetParts(parts);
                return new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod }).HitObjects.Select(o => o.StartTime).ToArray();
            }

            var single = new ModPractice.PracticePart(10_000, 20_000, 2, EndSkip: 1);

            // Outro on: only loop 0 drops 16k; the last pass keeps 26k and the outro follows.
            Assert.That(play(true, true, single), Is.EqualTo(new double[] { 2_000, 6_000, 12_000, 22_000, 26_000, 32_000, 36_000, 42_000, 46_000, 52_000, 56_000, 62_000, 66_000 }));

            // Outro off: the run ends there, so every pass drops its last object.
            Assert.That(play(true, false, single), Is.EqualTo(new double[] { 2_000, 6_000, 12_000, 22_000 }));

            var first = new ModPractice.PracticePart(10_000, 20_000, 2, EndSkip: 1);
            var second = new ModPractice.PracticePart(30_000, 40_000, 2, EndSkip: 1);

            // Gaps on: part 1 keeps its last pass before the gap, part 2 drops it because the run ends.
            Assert.That(play(true, false, first, second), Is.EqualTo(new double[] { 2_000, 6_000, 12_000, 22_000, 26_000, 32_000, 36_000, 42_000, 52_000 }));

            // Gaps off: part 1 jumps to part 2, so it drops on its last pass; part 2 continues into the outro.
            Assert.That(play(false, true, first, second), Is.EqualTo(new double[] { 2_000, 6_000, 12_000, 22_000, 32_000, 42_000, 46_000, 52_000, 56_000, 62_000, 66_000 }));

            // Gaps off but the parts touch: nothing is jumped over, so part 1 keeps its last pass.
            var touching = new ModPractice.PracticePart(20_000, 30_000, 1);
            Assert.That(play(false, false, first, touching), Is.EqualTo(new double[] { 2_000, 6_000, 12_000, 22_000, 26_000, 32_000, 36_000 }));
        }

        [Test]
        public void TestThreePartsWithGapsOnAndOff()
        {
            var ruleset = new OsuRuleset();
            var threeParts = new[]
            {
                new ModPractice.PracticePart(10_000, 15_000, 2), // [10k,15k) -> obj 12k
                new ModPractice.PracticePart(20_000, 25_000, 3), // [20k,25k) -> obj 22k
                new ModPractice.PracticePart(40_000, 45_000, 2), // [40k,45k) -> obj 42k
            };

            // Gaps ON: Intro [0,10k) -> P1x2 [10k,20k) -> G1 [20k,25k) (orig [15k,20k), obj 16k->21k)
            // -> P2x3 [25k,40k) (obj 22k -> 27k,32k,37k) -> G2 [40k,55k) (orig [25k,40k), objs 26k,32k,36k -> 41k,47k,51k)
            // -> P3x2 [55k,65k) (obj 42k -> 57k,62k) -> Outro [65k,80k) (orig [45k,60k), objs 46k,52k,56k -> 66k,72k,76k)
            {
                var beatmap = buildMultiPartTestBeatmap(ruleset);
                var mod = new OsuModPractice
                {
                    PlayIntro = { Value = true },
                    PlayGaps = { Value = true },
                    ContinueAfterLoop = { Value = true },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };
                mod.SetParts(threeParts);

                Assert.That(mod.TryResolveSection(beatmap.BeatmapInfo, beatmap, out var section), Is.True);
                var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod });

                double[] expectedOn =
                {
                    2_000, 6_000,
                    12_000, 17_000,
                    21_000,
                    27_000, 32_000, 37_000,
                    41_000, 47_000, 51_000,
                    57_000, 62_000,
                    66_000, 72_000, 76_000,
                };
                Assert.That(playable.HitObjects.Select(o => o.StartTime).ToArray(), Is.EqualTo(expectedOn));

                Assert.That(ModPractice.MapPracticeTimeToOriginal(21_000, section), Is.EqualTo(16_000).Within(0.01));
                Assert.That(ModPractice.MapPracticeTimeToOriginal(37_000, section), Is.EqualTo(22_000).Within(0.01));
                Assert.That(ModPractice.MapPracticeTimeToOriginal(47_000, section), Is.EqualTo(32_000).Within(0.01));
                Assert.That(ModPractice.MapPracticeTimeToOriginal(62_000, section), Is.EqualTo(42_000).Within(0.01));
                Assert.That(ModPractice.MapPracticeTimeToOriginal(72_000, section), Is.EqualTo(52_000).Within(0.01));

                Assert.That(ModPractice.MapOriginalTimeToPractice(16_000, section), Is.EqualTo(21_000).Within(0.01));
                Assert.That(ModPractice.MapOriginalTimeToPractice(22_000, section), Is.EqualTo(27_000).Within(0.01));
                Assert.That(ModPractice.MapOriginalTimeToPractice(32_000, section), Is.EqualTo(47_000).Within(0.01));
                Assert.That(ModPractice.MapOriginalTimeToPractice(42_000, section), Is.EqualTo(57_000).Within(0.01));
                Assert.That(ModPractice.MapOriginalTimeToPractice(52_000, section), Is.EqualTo(72_000).Within(0.01));
            }

            // Gaps OFF: Intro [0,10k) -> P1x2 [10k,20k) -> P2x3 [20k,35k) -> P3x2 [35k,45k) -> Outro [45k,60k)
            // Notice cumulative offset is 0 at Outro (20s of extra loops - 20s of skipped gaps = 0)!
            {
                var beatmap = buildMultiPartTestBeatmap(ruleset);
                var mod = new OsuModPractice
                {
                    PlayIntro = { Value = true },
                    PlayGaps = { Value = false },
                    ContinueAfterLoop = { Value = true },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };
                mod.SetParts(threeParts);

                Assert.That(mod.TryResolveSection(beatmap.BeatmapInfo, beatmap, out var section), Is.True);
                var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod });

                double[] expectedOff =
                {
                    2_000, 6_000,
                    12_000, 17_000,
                    22_000, 27_000, 32_000,
                    37_000, 42_000,
                    46_000, 52_000, 56_000,
                };
                Assert.That(playable.HitObjects.Select(o => o.StartTime).ToArray(), Is.EqualTo(expectedOff));
                Assert.That(section.ExtraDuration, Is.EqualTo(0).Within(0.01));

                // Control points across all 3 parts and outro.
                var cpi = playable.ControlPointInfo;
                Assert.That(cpi.TimingPointAt(12_000).BeatLength, Is.EqualTo(400).Within(0.01)); // Part 1
                Assert.That(cpi.TimingPointAt(22_000).BeatLength, Is.EqualTo(500).Within(0.01)); // Part 2
                Assert.That(cpi.TimingPointAt(37_000).BeatLength, Is.EqualTo(600).Within(0.01)); // Part 3 (40k..45k)
                Assert.That(cpi.TimingPointAt(46_000).BeatLength, Is.EqualTo(600).Within(0.01)); // Outro

                // Time mapping both ways.
                Assert.That(ModPractice.MapPracticeTimeToOriginal(37_000, section), Is.EqualTo(42_000).Within(0.01));
                Assert.That(ModPractice.MapPracticeTimeToOriginal(42_000, section), Is.EqualTo(42_000).Within(0.01));
                Assert.That(ModPractice.MapOriginalTimeToPractice(18_000, section), Is.EqualTo(20_000).Within(0.01)); // skipped gap 1 -> P2 seam
                Assert.That(ModPractice.MapOriginalTimeToPractice(30_000, section), Is.EqualTo(35_000).Within(0.01)); // skipped gap 2 -> P3 seam
                Assert.That(ModPractice.MapOriginalTimeToPractice(42_000, section), Is.EqualTo(37_000).Within(0.01));
                Assert.That(ModPractice.MapOriginalTimeToPractice(52_000, section), Is.EqualTo(52_000).Within(0.01));
            }
        }

        [Test]
        public void TestVirtualLoopedWavStreamMultiPartSeamPositionsAndContinuity()
        {
            const int sr = 1000; // 1 frame = 1 ms
            const int channels = 2;
            const int totalSrcFrames = 10_000;
            short[] samples = new short[totalSrcFrames * channels];

            // Distinct non-silent levels per 1s band so every seam & continuous region is verifiable.
            for (int f = 0; f < totalSrcFrames; f++)
            {
                short v = (short)(3000 + (f / 1000) * 2000);
                samples[f * 2] = v;
                samples[f * 2 + 1] = v;
            }

            var pcm = new DecodedPcmAudio(samples, sr, channels);
            var twoParts = new[]
            {
                new ModPractice.PracticePart(1000, 3000, 2), // [1000,3000) x 2 -> virtual [1000,5000)
                new ModPractice.PracticePart(5000, 7000, 2), // [5000,7000) x 2
            };

            // Gaps ON: seams ONLY at repeat boundaries (3000 and 9000); part->gap (5000) and gap->part (7000) are continuous!
            {
                var sectionOn = new ModPractice.PracticeSection(twoParts, true, playGaps: true, true, 1, new[] { 1, 1 }, new[] { 1 }, 1, 0);
                using var stream = new VirtualLoopedWavStream(pcm, sectionOn, crossfadeMs: 40);

                // Total frames = 10000 + 2000 (P1 extra) + 2000 (P2 extra) = 14000.
                Assert.That(stream.TotalFrames, Is.EqualTo(14_000));
                Assert.That(stream.SeamFrames, Is.EqualTo(new long[] { 3000, 9000 }));

                byte[] wav = new byte[stream.Length];
                Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));

                // Around part 1 -> gap 1 (virtual 5000, source 3000): ZERO crossfade blending; exact source samples!
                for (int offset = -50; offset < 50; offset++)
                {
                    int vf = 5000 + offset;
                    int sf = 3000 + offset;
                    short actual = BitConverter.ToInt16(wav, VirtualLoopedWavStream.WAV_HEADER_SIZE + vf * channels * sizeof(short));
                    Assert.That(actual, Is.EqualTo(samples[sf * channels]), $"Unexpected alteration across continuous part->gap at offset {offset}");
                }

                // Around gap 1 -> part 2 (virtual 7000, source 5000): exact source samples!
                for (int offset = -50; offset < 50; offset++)
                {
                    int vf = 7000 + offset;
                    int sf = 5000 + offset;
                    short actual = BitConverter.ToInt16(wav, VirtualLoopedWavStream.WAV_HEADER_SIZE + vf * channels * sizeof(short));
                    Assert.That(actual, Is.EqualTo(samples[sf * channels]), $"Unexpected alteration across continuous gap->part at offset {offset}");
                }
            }

            // Gaps OFF: seams at part 1 repeat (3000), part 1 -> part 2 jump (5000), and part 2 repeat (7000)!
            {
                var sectionOff = new ModPractice.PracticeSection(twoParts, true, playGaps: false, true, 1, new[] { 1, 1 }, new[] { 1 }, 1, 0);
                using var stream = new VirtualLoopedWavStream(pcm, sectionOff, crossfadeMs: 40);

                // Total frames = 10000 + 2000 + 2000 - 2000 (skipped gap) = 12000.
                Assert.That(stream.TotalFrames, Is.EqualTo(12_000));
                Assert.That(stream.SeamFrames, Is.EqualTo(new long[] { 3000, 5000, 7000 }));

                byte[] wav = new byte[stream.Length];
                Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));

                // At virtual 4990 (pre-fade before part1->part2 jump seam at 5000): outgoing is band 2 (7000), incoming pre-start is band 4 (11000).
                short blended = BitConverter.ToInt16(wav, VirtualLoopedWavStream.WAV_HEADER_SIZE + 4990 * channels * sizeof(short));
                Assert.That(blended, Is.InRange((short)7100, (short)10900), "Part-to-part jump with gaps off must crossfade");

                // Right at virtual 5000 (downbeat of part 2): full source frame 5000 (band 5 = 13000).
                short atJump = BitConverter.ToInt16(wav, VirtualLoopedWavStream.WAV_HEADER_SIZE + 5000 * channels * sizeof(short));
                Assert.That(atJump, Is.EqualTo(samples[5000 * channels]));
            }

            // Touching parts [1000,3000) x 2 and [3000,5000) x 2 with Gaps OFF: NO seam at 5000 (continuous)!
            {
                var touching = new[]
                {
                    new ModPractice.PracticePart(1000, 3000, 2),
                    new ModPractice.PracticePart(3000, 5000, 2),
                };
                var sectionTouching = new ModPractice.PracticeSection(touching, true, playGaps: false, true, 1, new[] { 1, 1 }, new[] { 0 }, 1, 0);
                using var stream = new VirtualLoopedWavStream(pcm, sectionTouching, crossfadeMs: 40);

                Assert.That(stream.SeamFrames, Is.EqualTo(new long[] { 3000, 7000 }));
            }
        }

        [Test]
        public void TestWavCapAndLoopClampingOverSeveralParts()
        {
            const int byteRate48 = 48000 * 2 * sizeof(short);
            const double trackMs = 120_000;

            var parts = new[]
            {
                new ModPractice.PracticePart(10_000, 30_000, 400), // 20s x 400 = 8000s
                new ModPractice.PracticePart(40_000, 70_000, 400), // 30s x 400 = 12000s
                new ModPractice.PracticePart(80_000, 100_000, 200), // 20s x 200 = 4000s
            };

            // ComputeMaxLoopsForWavCap for part 0 accounts for parts 1 and 2 already using budget.
            int singlePartCap = ModPractice.ComputeMaxLoopsForWavCap(trackMs, 10_000, 30_000, true, byteRate48);
            int multiPartCap0 = ModPractice.ComputeMaxLoopsForWavCap(trackMs, new[]
            {
                new ModPractice.PracticePart(10_000, 30_000, 1),
                new ModPractice.PracticePart(40_000, 70_000, 100), // 3000s used by part 2
            }, 0, playGaps: true, continueAfterLoop: true, byteRate48);
            Assert.That(multiPartCap0, Is.LessThan(singlePartCap));

            // ClampPartsToWavCap scales down all parts so total WAV stays strictly below int.MaxValue bytes.
            var clamped = ModPractice.ClampPartsToWavCap(trackMs, parts, playGaps: true, continueAfterLoop: true, byteRate48);
            Assert.That(clamped.Length, Is.EqualTo(3));
            Assert.That(clamped.All(p => p.LoopCount >= 1), Is.True);

            double totalAudioMs = ModPractice.ComputePlayableDurationMs(trackMs, clamped, playIntro: true, playGaps: true, continueAfterLoop: true, rate: 1.0);
            long totalDataBytes = (long)(totalAudioMs / 1000.0 * byteRate48);
            Assert.That(totalDataBytes + VirtualLoopedWavStream.WAV_HEADER_SIZE, Is.LessThan(int.MaxValue));

            // Proportions roughly preserved (part 0 and part 1 had 400 loops vs part 2's 200 loops -> ~2:1).
            Assert.That(clamped[0].LoopCount, Is.GreaterThan(clamped[2].LoopCount));
            Assert.That(clamped[1].LoopCount, Is.GreaterThan(clamped[2].LoopCount));

            // VirtualLoopedWavStream clamps identically and produces valid RIFF length < int.MaxValue.
            var pcm48 = new DecodedPcmAudio(new short[48000 * 2 * 120], 48000, 2);
            var section = new ModPractice.PracticeSection(parts, true, playGaps: true, true, 1, new[] { 1, 1, 1 }, new[] { 1, 1 }, 1, 0);
            using var wav = new VirtualLoopedWavStream(pcm48, section);
            Assert.That(wav.Length, Is.LessThan(int.MaxValue));
            Assert.That(wav.PartLoopCounts, Is.EqualTo(clamped.Select(p => p.LoopCount).ToArray()));
        }

        [Test]
        public void TestMultiPartPlayableDurationAndTargetLengthSpread()
        {
            const int byteRate48 = 48000 * 2 * sizeof(short);
            const double trackMs = 120_000;

            // Playable duration with intro, 2 parts, gap, outro, and rate.
            var parts = new[]
            {
                new ModPractice.PracticePart(10_000, 20_000, 2), // 10s x 2 = 20s
                new ModPractice.PracticePart(40_000, 60_000, 4), // 20s x 4 = 80s
            };
            // Intro=10s, P1=20s, Gap=20s, P2=80s, Outro=60s -> 190s (with gaps), 170s (without gaps).
            Assert.That(ModPractice.ComputePlayableDurationMs(trackMs, parts, true, true, true, 1.0), Is.EqualTo(190_000).Within(0.01));
            Assert.That(ModPractice.ComputePlayableDurationMs(trackMs, parts, true, false, true, 1.0), Is.EqualTo(170_000).Within(0.01));
            Assert.That(ModPractice.ComputePlayableDurationMs(trackMs, parts, false, false, false, 1.0), Is.EqualTo(100_000).Within(0.01));
            Assert.That(ModPractice.ComputePlayableDurationMs(trackMs, parts, false, false, false, 2.0), Is.EqualTo(50_000).Within(0.01));

            // Exact proportional spread: parts=100s (2:4), target parts=250s (no intro/gaps/outro) -> scale 2.5 -> (5, 10).
            var scaled = ModPractice.ComputeLoopCountsForTargetDuration(trackMs, parts, false, false, false, 250_000, 1.0, byteRate48);
            Assert.That(scaled, Is.EqualTo(new[] { 5, 10 }));

            // Rounding refinement: two equal 10s parts at (1, 1), target 30s -> total must be 30s (one 2, one 1), not 40s (2, 2).
            var equalParts = new[]
            {
                new ModPractice.PracticePart(10_000, 20_000, 1),
                new ModPractice.PracticePart(30_000, 40_000, 1),
            };
            var refined = ModPractice.ComputeLoopCountsForTargetDuration(trackMs, equalParts, false, false, false, 30_000, 1.0, byteRate48);
            Assert.That(refined.Sum(), Is.EqualTo(3));
            Assert.That(refined.All(c => c >= 1), Is.True);

            // Floor-at-1 rebalance: (1, 10) of 10s each = 110s, target 50s -> part 0 stays 1 (10s), part 1 becomes 4 (40s) -> exact 50s.
            var unbalanced = new[]
            {
                new ModPractice.PracticePart(10_000, 20_000, 1),
                new ModPractice.PracticePart(30_000, 40_000, 10),
            };
            var rebalanced = ModPractice.ComputeLoopCountsForTargetDuration(trackMs, unbalanced, false, false, false, 50_000, 1.0, byteRate48);
            Assert.That(rebalanced, Is.EqualTo(new[] { 1, 4 }));

            // Tiny target clamps every part to 1.
            var tiny = ModPractice.ComputeLoopCountsForTargetDuration(trackMs, parts, false, false, false, 5_000, 1.0, byteRate48);
            Assert.That(tiny, Is.EqualTo(new[] { 1, 1 }));

            // Huge target respects WAV cap.
            var huge = ModPractice.ComputeLoopCountsForTargetDuration(trackMs, parts, true, true, true, 10 * 3_600_000.0, 1.0, byteRate48);
            var hugeParts = new[] { parts[0] with { LoopCount = huge[0] }, parts[1] with { LoopCount = huge[1] } };
            double hugeAudioMs = ModPractice.ComputePlayableDurationMs(trackMs, hugeParts, true, true, true, 1.0);
            Assert.That((long)(hugeAudioMs / 1000.0 * byteRate48) + VirtualLoopedWavStream.WAV_HEADER_SIZE, Is.LessThan(int.MaxValue));
        }

        [Test]
        public void TestAdjustRangeForStartAndEndCrossing()
        {
            const double mapLen = 60_000;

            // Normal resize without crossing.
            Assert.That(PracticeSetupOverlay.AdjustRangeForStartChange(10_000, 20_000, 14_000, mapLen), Is.EqualTo((14_000.0, 20_000.0)));
            Assert.That(PracticeSetupOverlay.AdjustRangeForEndChange(10_000, 20_000, 25_000, mapLen), Is.EqualTo((10_000.0, 25_000.0)));

            // Approaching within MIN_SECTION_MS without crossing keeps the minimum gap.
            Assert.That(PracticeSetupOverlay.AdjustRangeForStartChange(10_000, 20_000, 19_950, mapLen), Is.EqualTo((19_900.0, 20_000.0)));
            Assert.That(PracticeSetupOverlay.AdjustRangeForEndChange(10_000, 20_000, 10_050, mapLen), Is.EqualTo((10_000.0, 10_100.0)));

            // Moving start past end shifts the whole section forward keeping its 10s length.
            Assert.That(PracticeSetupOverlay.AdjustRangeForStartChange(10_000, 20_000, 30_000, mapLen), Is.EqualTo((30_000.0, 40_000.0)));
            Assert.That(PracticeSetupOverlay.AdjustRangeForStartChange(10_000, 20_000, 20_000, mapLen), Is.EqualTo((20_000.0, 30_000.0)));

            // Moving start past end near map end lands start at target and clamps end to map range.
            Assert.That(PracticeSetupOverlay.AdjustRangeForStartChange(10_000, 20_000, 55_000, mapLen), Is.EqualTo((55_000.0, 60_000.0)));
            Assert.That(PracticeSetupOverlay.AdjustRangeForStartChange(10_000, 20_000, 59_950, mapLen), Is.EqualTo((59_900.0, 60_000.0)));

            // Moving end before start shifts the whole section backward keeping its 10s length.
            Assert.That(PracticeSetupOverlay.AdjustRangeForEndChange(30_000, 40_000, 20_000, mapLen), Is.EqualTo((10_000.0, 20_000.0)));
            Assert.That(PracticeSetupOverlay.AdjustRangeForEndChange(30_000, 40_000, 30_000, mapLen), Is.EqualTo((20_000.0, 30_000.0)));

            // Moving end before start near 0 lands end at target and clamps start to 0.
            Assert.That(PracticeSetupOverlay.AdjustRangeForEndChange(30_000, 40_000, 5_000, mapLen), Is.EqualTo((0.0, 5_000.0)));
            Assert.That(PracticeSetupOverlay.AdjustRangeForEndChange(30_000, 40_000, 50, mapLen), Is.EqualTo((0.0, 100.0)));
        }

        private static Beatmap buildMultiPartTestBeatmap(OsuRuleset ruleset)
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    Ruleset = ruleset.RulesetInfo,
                    Length = 60_000,
                },
                ControlPointInfo = new LegacyControlPointInfo(),
            };

            var cpi = (LegacyControlPointInfo)beatmap.ControlPointInfo;
            cpi.Add(0, new TimingControlPoint { BeatLength = 500 });
            cpi.Add(0, new EffectControlPoint { KiaiMode = false });
            cpi.Add(10_000, new TimingControlPoint { BeatLength = 400 });
            cpi.Add(10_000, new EffectControlPoint { KiaiMode = true });
            cpi.Add(20_000, new TimingControlPoint { BeatLength = 500 });
            cpi.Add(20_000, new EffectControlPoint { KiaiMode = false });
            cpi.Add(30_000, new TimingControlPoint { BeatLength = 300 });
            cpi.Add(30_000, new EffectControlPoint { KiaiMode = true });
            cpi.Add(40_000, new TimingControlPoint { BeatLength = 600 });
            cpi.Add(40_000, new EffectControlPoint { KiaiMode = false });

            // Two HitCircles in every 10s band: at +2000 and +6000.
            for (int band = 0; band < 6; band++)
            {
                beatmap.HitObjects.Add(new HitCircle { StartTime = band * 10_000 + 2_000, Position = new Vector2(150, 150) });
                beatmap.HitObjects.Add(new HitCircle { StartTime = band * 10_000 + 6_000, Position = new Vector2(300, 150) });
            }

            return beatmap;
        }

        [Test]
        public void TestVirtualLoopedWavStreamFadeStyles()
        {
            const int sr = 10000;
            const int channels = 2;
            int totalFrames = sr * 4;
            short[] samples = new short[totalFrames * channels];

            for (int f = 0; f < totalFrames; f++)
            {
                short v = (short)(f < sr * 2 ? 12000 : 18000);
                samples[f * 2] = v;
                samples[f * 2 + 1] = v;
            }

            var pcm = new DecodedPcmAudio(samples, sr, channels);

            ModPractice.PracticeSection makeSection(ModPractice.PracticeFadeStyle style) => new ModPractice.PracticeSection(
                new[] { new ModPractice.PracticePart(1000, 3000, 2, style) },
                playIntro: true,
                playGaps: true,
                continueAfterLoop: true,
                introObjectCount: 1,
                partObjectCounts: new[] { 1 },
                gapObjectCounts: Array.Empty<int>(),
                outroObjectCount: 1,
                clippedObjectCount: 0);

            using var punchy = new VirtualLoopedWavStream(pcm, makeSection(ModPractice.PracticeFadeStyle.Punchy));
            using var smooth = new VirtualLoopedWavStream(pcm, makeSection(ModPractice.PracticeFadeStyle.Smooth));
            using var cut = new VirtualLoopedWavStream(pcm, makeSection(ModPractice.PracticeFadeStyle.Cut));

            Assert.That(punchy.PreFadeFrames, Is.EqualTo((long)Math.Round(ModPractice.CROSSFADE_DURATION_MS / 1000.0 * sr)));
            Assert.That(smooth.PreFadeFrames, Is.EqualTo((long)Math.Round(ModPractice.SMOOTH_CROSSFADE_DURATION_MS / 1000.0 * sr)));
            Assert.That(cut.PreFadeFrames, Is.EqualTo(0));
            Assert.That(cut.PostFadeFrames, Is.EqualTo(0));

            // Smooth never exceeds unity gain on a constant full-amplitude signal.
            short[] constSamples = new short[totalFrames * channels];
            Array.Fill(constSamples, (short)20000);
            var constPcm = new DecodedPcmAudio(constSamples, sr, channels);

            using var smoothConst = new VirtualLoopedWavStream(constPcm, makeSection(ModPractice.PracticeFadeStyle.Smooth));
            byte[] smoothWav = new byte[smoothConst.Length];
            Assert.That(smoothConst.Read(smoothWav.AsSpan()), Is.EqualTo(smoothWav.Length));

            int seam = 3 * sr;
            for (int f = seam - (int)smoothConst.PreFadeFrames; f <= seam; f++)
            {
                short s = BitConverter.ToInt16(smoothWav, VirtualLoopedWavStream.WAV_HEADER_SIZE + f * channels * sizeof(short));
                Assert.That(s, Is.LessThanOrEqualTo(20001));
            }

            // Cut preserves exact outgoing sample right before the seam and incoming sample at the seam.
            byte[] cutWav = new byte[cut.Length];
            Assert.That(cut.Read(cutWav.AsSpan()), Is.EqualTo(cutWav.Length));
            short beforeCut = BitConverter.ToInt16(cutWav, VirtualLoopedWavStream.WAV_HEADER_SIZE + (seam - 1) * channels * sizeof(short));
            short atCut = BitConverter.ToInt16(cutWav, VirtualLoopedWavStream.WAV_HEADER_SIZE + seam * channels * sizeof(short));
            Assert.That(beforeCut, Is.EqualTo(18000));
            Assert.That(atCut, Is.EqualTo(12000));
        }

        private static DecodedPcmAudio makeStepPcm(int sr, int channels, int seconds)
        {
            short[] samples = new short[sr * seconds * channels];

            for (int f = 0; f < sr * seconds; f++)
            {
                short v = (short)(f < sr * 2 ? 12000 : 18000);
                for (int ch = 0; ch < channels; ch++)
                    samples[f * channels + ch] = v;
            }

            return new DecodedPcmAudio(samples, sr, channels);
        }

        private static ModPractice.PracticeSection makeFadeSection(ModPractice.PracticeFadeStyle style) => new ModPractice.PracticeSection(
            new[] { new ModPractice.PracticePart(1000, 3000, 2, style) },
            playIntro: true,
            playGaps: true,
            continueAfterLoop: true,
            introObjectCount: 1,
            partObjectCounts: new[] { 1 },
            gapObjectCounts: Array.Empty<int>(),
            outroObjectCount: 1,
            clippedObjectCount: 0);

        private static short readWavSample(byte[] wav, int frame, int channels)
            => BitConverter.ToInt16(wav, VirtualLoopedWavStream.WAV_HEADER_SIZE + frame * channels * sizeof(short));

        [Test]
        public void TestBeatFadeFollowsTimingPoints()
        {
            const int sr = 10000;
            const int channels = 2;
            var pcm = makeStepPcm(sr, channels, 4);
            var section = makeFadeSection(ModPractice.PracticeFadeStyle.Beat);

            var cpi150 = new ControlPointInfo();
            cpi150.Add(0, new TimingControlPoint { BeatLength = 400 });

            // 400 BPM folds into 300 ms (two beats).
            var cpi400 = new ControlPointInfo();
            cpi400.Add(0, new TimingControlPoint { BeatLength = 150 });

            using var noTiming = new VirtualLoopedWavStream(pcm, section);
            using var bpm150 = new VirtualLoopedWavStream(pcm, section, controlPoints: cpi150);
            using var bpm400 = new VirtualLoopedWavStream(pcm, section, controlPoints: cpi400);

            Assert.That(noTiming.PreFadeFrames, Is.EqualTo(5000));
            Assert.That(bpm150.PreFadeFrames, Is.EqualTo(4000));
            Assert.That(bpm400.PreFadeFrames, Is.EqualTo(3000));
            Assert.That(bpm150.PostFadeFrames, Is.EqualTo(0));

            // Fully correlated signals should meet at their average without a 3 dB boost.
            byte[] wav = new byte[bpm150.Length];
            Assert.That(bpm150.Read(wav.AsSpan()), Is.EqualTo(wav.Length));

            int seam = 3 * sr;
            Assert.That(readWavSample(wav, seam - 2000, channels), Is.EqualTo(15000).Within(10));
            Assert.That(readWavSample(wav, seam, channels), Is.EqualTo(12000));
            Assert.That(readWavSample(wav, seam - 4100, channels), Is.EqualTo(18000));
        }

        [Test]
        public void TestOutInFadeNeverOverlapsParts()
        {
            const int sr = 10000;
            const int channels = 2;
            var pcm = makeStepPcm(sr, channels, 4);

            using var stream = new VirtualLoopedWavStream(pcm, makeFadeSection(ModPractice.PracticeFadeStyle.OutIn));

            // Default 500 ms beat: half a beat out, a quarter beat in.
            Assert.That(stream.PreFadeFrames, Is.EqualTo(2500));
            Assert.That(stream.PostFadeFrames, Is.EqualTo(1250));

            byte[] wav = new byte[stream.Length];
            Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));

            int seam = 3 * sr;
            Assert.That(readWavSample(wav, seam - 2600, channels), Is.EqualTo(18000));
            // Only the outgoing part is heard while it fades out (incoming 12000 would push this above 9000).
            Assert.That(readWavSample(wav, seam - 1250, channels), Is.EqualTo(9000).Within(30));
            Assert.That(Math.Abs((int)readWavSample(wav, seam - 1, channels)), Is.LessThan(200));
            Assert.That(Math.Abs((int)readWavSample(wav, seam, channels)), Is.LessThan(200));
            Assert.That(readWavSample(wav, seam + 1250, channels), Is.EqualTo(12000));
        }

        [Test]
        public void TestSmartSeamMovesFadeToMatchingAudio()
        {
            const int sr = 10000;
            const int channels = 2;
            const int frames = sr * 4;
            var rng = new Random(1234);
            short[] samples = new short[frames * channels];

            for (int f = 0; f < frames; f++)
            {
                short v = (short)rng.Next(-10000, 10000);
                samples[f * channels] = v;
                samples[f * channels + 1] = v;
            }

            // Section 1000–3000 ms: the jump goes from frame 30000 back to 10000. Make the audio one beat (500 ms) before both
            // edges identical, so the 160 ms swap should land there instead of right at the jump.
            const int source_start = 10000;
            const int source_end = 30000;
            Array.Copy(samples, (source_start - 6600) * channels, samples, (source_end - 6600) * channels, 1600 * channels);

            var pcm = new DecodedPcmAudio(samples, sr, channels);
            using var stream = new VirtualLoopedWavStream(pcm, makeFadeSection(ModPractice.PracticeFadeStyle.Punchy));

            Assert.That(stream.PreFadeFrames, Is.EqualTo(6600));
            Assert.That(stream.PostFadeFrames, Is.EqualTo(0));

            byte[] wav = new byte[stream.Length];
            Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));

            // Between the moved swap and the jump, the incoming part's lead-in plays untouched, so the jump itself is seamless.
            int seam = 3 * sr;
            for (int d = 1; d <= 4900; d += 7)
                Assert.That(readWavSample(wav, seam - d, channels), Is.EqualTo(samples[(source_start - d) * channels]));

            Assert.That(readWavSample(wav, seam, channels), Is.EqualTo(samples[source_start * channels]));
            Assert.That(readWavSample(wav, seam - 6700, channels), Is.EqualTo(samples[(source_end - 6700) * channels]));
        }

        // Part 4000–10000 ms: long enough for the full band fades at the default 500 ms beat, with real audio in the 2.5 s lead-in.
        private static ModPractice.PracticeSection makeLongFadeSection(ModPractice.PracticeFadeStyle style) => new ModPractice.PracticeSection(
            new[] { new ModPractice.PracticePart(4000, 10000, 2, style) },
            playIntro: true,
            playGaps: true,
            continueAfterLoop: true,
            introObjectCount: 1,
            partObjectCounts: new[] { 1 },
            gapObjectCounts: Array.Empty<int>(),
            outroObjectCount: 1,
            clippedObjectCount: 0);

        [TestCase(ModPractice.PracticeFadeStyle.Stagger, 9250, 0)]
        [TestCase(ModPractice.PracticeFadeStyle.Blend, 10000, 2500)]
        public void TestBandFadeKeepsIdenticalAudioUnchanged(ModPractice.PracticeFadeStyle style, int expectedPre, int expectedPost)
        {
            const int sr = 10000;
            const int channels = 2;
            short[] samples = new short[sr * 13 * channels];
            Array.Fill(samples, (short)20000);
            var pcm = new DecodedPcmAudio(samples, sr, channels);

            using var stream = new VirtualLoopedWavStream(pcm, makeLongFadeSection(style));

            Assert.That(stream.PreFadeFrames, Is.EqualTo(expectedPre));
            Assert.That(stream.PostFadeFrames, Is.EqualTo(expectedPost));

            byte[] wav = new byte[stream.Length];
            Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));

            // Same audio on both sides: the bands add back up to the original, whatever each band does.
            int seam = 10 * sr;
            for (int f = seam - expectedPre - 10; f < seam + expectedPost + 10; f++)
                Assert.That(readWavSample(wav, f, channels), Is.EqualTo(20000).Within(3), $"frame {f}");
        }

        [Test]
        public void TestStaggerSwapsVocalsBeforeHighsAndBass()
        {
            const int sr = 48000;
            const int channels = 2;
            const int frames = sr * 13;
            short[] samples = new short[frames * channels];

            // Incoming side (before 7 s): 1 kHz tone (mid band). Outgoing side (after 7 s): 80 Hz tone (bass).
            for (int f = 0; f < frames; f++)
            {
                double v = f < sr * 7 ? Math.Sin(2 * Math.PI * 1000 * f / sr) : Math.Sin(2 * Math.PI * 80 * f / sr);
                samples[f * channels] = samples[f * channels + 1] = (short)(v * 8000);
            }

            var pcm = new DecodedPcmAudio(samples, sr, channels);
            using var stream = new VirtualLoopedWavStream(pcm, makeLongFadeSection(ModPractice.PracticeFadeStyle.Stagger));
            byte[] wav = new byte[stream.Length];
            Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));

            // Default 500 ms beat: mids blend over 1.35 beats (0.925 s to 0.25 s before the jump), highs and bass over the last 0.5 beat (0.25 s).
            Assert.That(stream.PreFadeFrames, Is.EqualTo((long)Math.Round(sr * 0.925)));

            int seam = 10 * sr;

            double level(int from, int to, double hz)
            {
                double re = 0, im = 0;

                for (int f = from; f < to; f++)
                {
                    double t = 2 * Math.PI * hz * f / sr;
                    re += readWavSample(wav, f, channels) * Math.Cos(t);
                    im += readWavSample(wav, f, channels) * Math.Sin(t);
                }

                return 2 * Math.Sqrt(re * re + im * im) / (to - from);
            }

            // Before the fade: only the outgoing bass, played untouched.
            int before = seam - (int)(1.0 * sr);
            Assert.That(readWavSample(wav, before, channels), Is.EqualTo(samples[(10 * sr - (int)(1.0 * sr)) * channels]));
            Assert.That(level(seam - (int)(1.3 * sr), before, 80), Is.EqualTo(8000).Within(150));

            // Halfway through the vocal blend (midpoint of 0.925 s..0.25 s is 0.5875 s).
            Assert.That(level(seam - (int)(0.6875 * sr), seam - (int)(0.4875 * sr), 1000), Is.EqualTo(8000 * Math.Sqrt(0.5)).Within(500));

            // Vocals have switched, bass has not started yet.
            Assert.That(level(seam - (int)(0.25 * sr), seam - (int)(0.22 * sr), 1000), Is.EqualTo(8000).Within(400));
            Assert.That(level(seam - (int)(0.25 * sr), seam - (int)(0.22 * sr), 80), Is.EqualTo(8000).Within(600));

            // Right before the jump the outgoing bass is almost gone.
            Assert.That(level(seam - (int)(0.06 * sr), seam - (int)(0.01 * sr), 80), Is.LessThan(800));
        }

        [Test]
        public void TestAutosaveRoundTripInvalidFallbackAndTwentyCap()
        {
            var settings = osu.Game.Patchsu.PatchsuSettings.Current;
            var backup = settings.Get<Dictionary<string, PracticeSetupOverlay.SavedPracticeSetup>>(
                PracticeSetupOverlay.AUTOSAVE_SETTINGS_SECTION, PracticeSetupOverlay.AUTOSAVE_SETTINGS_KEY);

            try
            {
                settings.Set(
                    PracticeSetupOverlay.AUTOSAVE_SETTINGS_SECTION,
                    PracticeSetupOverlay.AUTOSAVE_SETTINGS_KEY,
                    new Dictionary<string, PracticeSetupOverlay.SavedPracticeSetup>());

                var parts = new[]
                {
                    new ModPractice.PracticePart(5_000, 15_000, 3, ModPractice.PracticeFadeStyle.Smooth, BlendSeam: true, SmoothingStrength: 60, AdjustObjects: ModPractice.AdjustmentSide.Both, Mirror: ModPractice.MirrorMode.Auto),
                    new ModPractice.PracticePart(25_000, 35_000, 2, ModPractice.PracticeFadeStyle.Cut, Mirror: ModPractice.MirrorMode.Cycle),
                };

                PracticeSetupOverlay.SaveAutosaveSetup(settings, "md5-roundtrip", parts, activeIndex: 1, intro: false, gaps: false, outro: false);

                bool loaded = PracticeSetupOverlay.TryLoadAutosaveSetup(
                    settings, "md5-roundtrip", mapLengthMs: 60_000,
                    out var restored, out int activeIndex, out bool intro, out bool gaps, out bool outro);

                Assert.That(loaded, Is.True);
                Assert.That(restored, Is.EqualTo(parts));
                Assert.That(activeIndex, Is.EqualTo(1));
                Assert.That(intro, Is.False);
                Assert.That(gaps, Is.False);
                Assert.That(outro, Is.False);

                // Invalid against a shorter beatmap falls back to default.
                Assert.That(PracticeSetupOverlay.TryLoadAutosaveSetup(
                    settings, "md5-roundtrip", mapLengthMs: 20_000,
                    out _, out _, out _, out _, out _), Is.False);

                // Cap at 20 most recent beatmaps (oldest evicted).
                for (int i = 0; i < 25; i++)
                {
                    PracticeSetupOverlay.SaveAutosaveSetup(
                        settings, $"md5-cap-{i}",
                        new[] { new ModPractice.PracticePart(1_000, 5_000, 1) },
                        activeIndex: 0, intro: true, gaps: true, outro: true);
                }

                var stored = settings.Get<Dictionary<string, PracticeSetupOverlay.SavedPracticeSetup>>(
                    PracticeSetupOverlay.AUTOSAVE_SETTINGS_SECTION, PracticeSetupOverlay.AUTOSAVE_SETTINGS_KEY);

                Assert.That(stored, Is.Not.Null);
                Assert.That(stored!.Count, Is.EqualTo(PracticeSetupOverlay.MAX_AUTOSAVE_ENTRIES));
                Assert.That(stored.ContainsKey("md5-roundtrip"), Is.False);
                Assert.That(stored.ContainsKey("md5-cap-4"), Is.False);
                Assert.That(stored.ContainsKey("md5-cap-5"), Is.True);
                Assert.That(stored.ContainsKey("md5-cap-24"), Is.True);
            }
            finally
            {
                settings.Set(
                    PracticeSetupOverlay.AUTOSAVE_SETTINGS_SECTION,
                    PracticeSetupOverlay.AUTOSAVE_SETTINGS_KEY,
                    backup ?? new Dictionary<string, PracticeSetupOverlay.SavedPracticeSetup>());
            }
        }

        [Test]
        public void TestClippedObjectWarningText()
        {
            Assert.That(new[] { 1, 2, 3, 4, 11, 12, 13, 21, 22, 23, 101, 111, 112 }.Select(ModPractice.FormatOrdinal),
                Is.EqualTo(new[] { "1st", "2nd", "3rd", "4th", "11th", "12th", "13th", "21st", "22nd", "23rd", "101st", "111th", "112th" }));

            var onePart = new List<ModPractice.ClippedObject>
            {
                new ModPractice.ClippedObject(0, 30_500),
                new ModPractice.ClippedObject(1, 38_200),
                new ModPractice.ClippedObject(1, 41_000),
            };

            Assert.That(ModPractice.BuildClippedObjectWarning(onePart, 1), Is.EqualTo(
                "1 slider/spinner(s) at 0:30 cross the start section boundary and will be skipped.\n"
                + "2 slider/spinner(s) at 0:38, 0:41 cross the end section boundary and will be skipped."));

            var multiPart = new List<ModPractice.ClippedObject>
            {
                new ModPractice.ClippedObject(3, 38_000),
                new ModPractice.ClippedObject(4, 50_000),
            };

            Assert.That(ModPractice.BuildClippedObjectWarning(multiPart, 3), Is.EqualTo(
                "1 slider/spinner(s) at 0:38 cross the end section boundary of 2nd and will be skipped.\n"
                + "1 slider/spinner(s) at 0:50 cross the start section boundary of 3rd and will be skipped."));

            Assert.That(ModPractice.BuildClippedObjectWarning(new List<ModPractice.ClippedObject>(), 2), Is.Empty);
        }

        [Test]
        public void TestCollectClippedObjectsByBoundary()
        {
            var beatmap = new Beatmap { BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo } };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            beatmap.HitObjects.Add(new Spinner { StartTime = 1_000, EndTime = 6_000 }); // intro, crosses part 1 start
            beatmap.HitObjects.Add(new HitCircle { StartTime = 7_000 });
            beatmap.HitObjects.Add(new Spinner { StartTime = 9_000, EndTime = 12_000 }); // part 1, crosses part 1 end
            beatmap.HitObjects.Add(new Spinner { StartTime = 13_000, EndTime = 16_000 }); // gap, crosses part 2 start
            beatmap.HitObjects.Add(new Spinner { StartTime = 17_000, EndTime = 18_000 }); // inside part 2

            var parts = new[]
            {
                new ModPractice.PracticePart(5_000, 10_000, 1),
                new ModPractice.PracticePart(15_000, 20_000, 1),
            };

            var result = new List<ModPractice.ClippedObject>();
            ModPractice.CollectClippedObjects(beatmap, parts, result);

            Assert.That(result, Is.EqualTo(new[]
            {
                new ModPractice.ClippedObject(0, 1_000),
                new ModPractice.ClippedObject(1, 9_000),
                new ModPractice.ClippedObject(2, 13_000),
            }));

            Assert.That(ModPractice.BuildClippedObjectWarning(result, parts.Length), Is.EqualTo(
                "1 slider/spinner(s) at 0:01 cross the start section boundary of 1st and will be skipped.\n"
                + "1 slider/spinner(s) at 0:09 cross the end section boundary of 1st and will be skipped.\n"
                + "1 slider/spinner(s) at 0:13 cross the start section boundary of 2nd and will be skipped."));

            var section = ModPractice.AnalyzeSection(beatmap, parts, playIntro: true, playGaps: true, continueAfterLoop: true);
            Assert.That(result.Count, Is.EqualTo(section.ClippedObjectCount));
        }

        [Test]
        public void TestBlendSeamSerializationAndDigestCompatibility()
        {
            var baseMod = new OsuModPractice
            {
                PlayIntro = { Value = true },
                PlayGaps = { Value = true },
                ContinueAfterLoop = { Value = true },
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };
            baseMod.SetParts(new[]
            {
                new ModPractice.PracticePart(1_000, 3_000, 3, ModPractice.PracticeFadeStyle.Punchy, EndSkip: 0, BlendSeam: false),
                new ModPractice.PracticePart(5_000, 7_000, 2, ModPractice.PracticeFadeStyle.Smooth, EndSkip: 2, BlendSeam: false),
            });

            // Versions 1 and 2 had identical unsmoothed maps. Version 3 can remove a duplicate tap.
            Assert.That(baseMod.BlendSeam.Value, Is.False);
            Assert.That(baseMod.ExtraParts.Value, Is.EqualTo("5000:7000:2:1:2"));
            string currentDigest = PracticeScoreHelper.GetSettingsDigest(baseMod);
            baseMod.TransformationVersion.Value = 2;
            string baseDigest = PracticeScoreHelper.GetSettingsDigest(baseMod);
            Assert.That(currentDigest, Is.Not.EqualTo(baseDigest));
            baseMod.TransformationVersion.Value = 1;
            Assert.That(PracticeScoreHelper.GetSettingsDigest(baseMod), Is.EqualTo(baseDigest));

            var blendedMod = new OsuModPractice
            {
                PlayIntro = { Value = true },
                PlayGaps = { Value = true },
                ContinueAfterLoop = { Value = true },
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };
            blendedMod.SetParts(new[]
            {
                new ModPractice.PracticePart(1_000, 3_000, 3, ModPractice.PracticeFadeStyle.Punchy, EndSkip: 0, BlendSeam: true),
                new ModPractice.PracticePart(5_000, 7_000, 2, ModPractice.PracticeFadeStyle.Smooth, EndSkip: 0, BlendSeam: true),
                new ModPractice.PracticePart(9_000, 11_000, 2, ModPractice.PracticeFadeStyle.Cut, EndSkip: 1, BlendSeam: true),
            });

            Assert.That(blendedMod.BlendSeam.Value, Is.True);
            Assert.That(blendedMod.ExtraParts.Value, Is.EqualTo("5000:7000:2:1:0:1;9000:11000:2:2:1:1"));

            var parsed = blendedMod.GetParts();
            Assert.That(parsed.Count, Is.EqualTo(3));
            Assert.That(parsed[0].BlendSeam, Is.True);
            Assert.That(parsed[1].BlendSeam, Is.True);
            Assert.That(parsed[1].EndSkip, Is.EqualTo(0));
            Assert.That(parsed[2].BlendSeam, Is.True);
            Assert.That(parsed[2].EndSkip, Is.EqualTo(1));

            string blendedDigest = PracticeScoreHelper.GetSettingsDigest(blendedMod);
            Assert.That(blendedDigest, Is.Not.EqualTo(baseDigest));
            blendedMod.TransformationVersion.Value = 1;
            Assert.That(PracticeScoreHelper.GetSettingsDigest(blendedMod), Is.Not.EqualTo(blendedDigest));
            Assert.That(blendedMod.SettingDescription.Any(d => d.value.ToString().Contains("blend seam", StringComparison.Ordinal)), Is.True);
        }

        [TestCase(ModPractice.AdjustmentSide.SectionStart, 100, 2, 1800, 160, 344)]
        [TestCase(ModPractice.AdjustmentSide.SectionStart, 50, 2, 1800, 160, 272)]
        [TestCase(ModPractice.AdjustmentSide.SectionEnd, 100, 2, 1800, 106, 200)]
        [TestCase(ModPractice.AdjustmentSide.Both, 100, 2, 1800, 106, 275)]
        [TestCase(ModPractice.AdjustmentSide.SectionStart, 100, 1, 1800, 160, 200)] // Old replay.
        [TestCase(ModPractice.AdjustmentSide.SectionStart, 100, 2, 2000, 160, 200)] // Different rhythm.
        public void TestBlendSeamJumpSettings(ModPractice.AdjustmentSide side, int strength, int version, int successorTime, int endX, int startX)
        {
            var ruleset = new OsuRuleset();
            var map = new Beatmap { BeatmapInfo = { Ruleset = ruleset.RulesetInfo } };
            map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 400 });
            map.HitObjects.Add(new HitCircle { StartTime = 1000, Position = new Vector2(200, 120) });
            map.HitObjects.Add(new HitCircle { StartTime = 1200, Position = new Vector2(200, 320) });
            map.HitObjects.Add(new HitCircle { StartTime = 1400, Position = new Vector2(430, 120) });
            map.HitObjects.Add(new HitCircle { StartTime = 1600, Position = new Vector2(160, 120) });
            map.HitObjects.Add(new HitCircle { StartTime = successorTime, Position = new Vector2(400, 120) });

            var mod = new OsuModPractice { ContinueAfterLoop = { Value = false }, TransformationVersion = { Value = version } };
            mod.SetParts(new[] { new ModPractice.PracticePart(1000, 1800, 2, BlendSeam: true, SmoothingStrength: strength, AdjustObjects: side) });
            var objects = new TestWorkingBeatmap(map).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod }).HitObjects.Cast<OsuHitObject>().ToArray();
            Assert.That(objects[3].Position.X, Is.EqualTo(endX).Within(0.001));
            Assert.That(objects[4].Position.X, Is.EqualTo(startX).Within(0.001));
            Assert.That(objects[2].Position, Is.EqualTo(objects[6].Position));
            Assert.That(objects[5].Position, Is.EqualTo(objects[1].Position));
        }

        private static OsuHitObject[] loopObjects(Beatmap map, ModPractice.PracticePart part, int version = ModPractice.CURRENT_FORMAT_VERSION)
        {
            var ruleset = new OsuRuleset();
            map.BeatmapInfo.Ruleset = ruleset.RulesetInfo;
            var mod = new OsuModPractice
            {
                PlayIntro = { Value = false },
                ContinueAfterLoop = { Value = false },
                TransformationVersion = { Value = version },
            };
            mod.SetParts(new[] { part });
            return new TestWorkingBeatmap(map).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod }).HitObjects.Cast<OsuHitObject>().ToArray();
        }

        [TestCase(2, 0, 6)]
        [TestCase(3, 0, 5)]
        [TestCase(3, 1, 5)]
        [TestCase(3, 2, 6)]
        public void TestSliderTailReplacesOnlyCoincidentRestartCircle(int version, int gap, int count)
        {
            var map = new Beatmap { Difficulty = new BeatmapDifficulty { SliderMultiplier = 1 } };
            map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            map.HitObjects.Add(new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) });
            map.HitObjects.Add(new HitCircle { StartTime = 1125, Position = new Vector2(160, 100) });
            map.HitObjects.Add(new Slider
            {
                StartTime = 1250,
                Position = new Vector2(300, 100),
                Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(50, 0) }),
                RepeatCount = 1,
            });

            var objects = loopObjects(map, new ModPractice.PracticePart(1000, 1750 + gap, 2), version);
            Assert.That(objects.Length, Is.EqualTo(count));
            Assert.That(((Slider)objects[2]).EndTime, Is.EqualTo(1750).Within(0.001));
            Assert.That(objects[3].NewCombo, Is.True);
            Assert.That(objects[^2].StartTime, Is.EqualTo(1875 + gap));
            Assert.That(objects[^2].Position, Is.EqualTo(objects[1].Position));
        }

        [TestCase(100, ModPractice.AdjustmentSide.SectionStart, 300, 300)]
        [TestCase(50, ModPractice.AdjustmentSide.SectionStart, 300, 200)]
        [TestCase(100, ModPractice.AdjustmentSide.SectionEnd, 100, 100)]
        [TestCase(100, ModPractice.AdjustmentSide.Both, 200, 200)]
        public void TestStackedBurstUsesMappedContinuation(int strength, ModPractice.AdjustmentSide side, int end, int start)
        {
            var map = new Beatmap();
            map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 400 });
            int[] xs = { 100, 180, 240, 250, 300, 300, 300, 300, 300 };
            for (int i = 0; i < xs.Length; i++)
                map.HitObjects.Add(new HitCircle { StartTime = 1000 + 100 * i, Position = new Vector2(xs[i], 100) });

            var objects = loopObjects(map, new ModPractice.PracticePart(1000, 1800, 2, BlendSeam: true, SmoothingStrength: strength, AdjustObjects: side));
            for (int i = 4; i < 8; i++)
                Assert.That(objects[i].X, Is.EqualTo(end));
            Assert.That(objects[8].X, Is.EqualTo(start));
            Assert.That(objects[9].X, Is.EqualTo(180));
        }

        [TestCase(100, 80)]
        [TestCase(412, 80)]
        [TestCase(100, 304)]
        [TestCase(412, 304)]
        public void TestAutoMirrorFollowsContinuationAndReflectsSlider(int x, int y)
        {
            var map = new Beatmap();
            map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            map.HitObjects.Add(new Slider
            {
                StartTime = 1000,
                Position = new Vector2(100, 80),
                Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(20, 10) }),
            });
            map.HitObjects.Add(new HitCircle { StartTime = 1250, Position = new Vector2(230, 200) });
            map.HitObjects.Add(new HitCircle { StartTime = 1500, Position = new Vector2(260, 150) });
            map.HitObjects.Add(new HitCircle { StartTime = 1750, Position = new Vector2(x - 50, y) });
            map.HitObjects.Add(new HitCircle { StartTime = 2000, Position = new Vector2(x, y) });

            var objects = loopObjects(map, new ModPractice.PracticePart(1000, 2000, 3, Mirror: ModPractice.MirrorMode.Auto));
            Assert.That(objects[4].Position, Is.EqualTo(new Vector2(x, y)));
            Assert.That(objects[4].EndPosition, Is.EqualTo(new Vector2(x + (x == 100 ? 20 : -20), y + (y == 80 ? 10 : -10))));
            Assert.That(objects[5].Position, Is.EqualTo(new Vector2(x == 100 ? 230 : 282, y == 80 ? 200 : 184)));
            Assert.That(objects[0].EndPosition, Is.EqualTo(new Vector2(120, 90)));
            Assert.That(objects[8].EndPosition, Is.EqualTo(objects[0].EndPosition));
        }

        [TestCase(3206402, 54704, 74704, 165, 17)]
        [TestCase(3633622, 26061, 42061, 172, 9)]
        [TestCase(2146365, 169548, 209258, 188, 81)]
        public void TestInterruptedBurst(int id, int start, int end, int previousDistance, int expectedDistance)
        {
            var map = kiaiMap(id);
            var part = new ModPractice.PracticePart(start, end, 3, BlendSeam: true, AdjustObjects: ModPractice.AdjustmentSide.Both, Mirror: ModPractice.MirrorMode.Auto);
            var old = loopObjects(map, part, 3);
            var objects = loopObjects(map, part);
            int count = objects.Length / 3;
            Assert.That((old[count].Position - old[count - 1].Position).Length, Is.EqualTo(previousDistance).Within(1));
            for (int i = count; i < objects.Length; i += count)
            {
                Assert.That((objects[i].Position - objects[i - 1].Position).Length, Is.EqualTo(expectedDistance).Within(1));
                Assert.That(objects[i].StartTime, Is.EqualTo(old[i].StartTime));
                Assert.That((objects[i - 1].Position - objects[i - 2].Position).Length,
                    Is.EqualTo((old[i - 1].Position - old[i - 2].Position).Length).Within(0.01));
            }
        }

        [Test]
        public void TestCycleMirrorsEveryPass()
        {
            var map = kiaiMap(221777);
            var objects = loopObjects(map, new ModPractice.PracticePart(195904, 240042, 36, Mirror: ModPractice.MirrorMode.Cycle));
            int count = objects.Length / 36;
            for (int pass = 0; pass < 36; pass++)
            {
                float x = pass % 2 == 0 ? 246 : 266;
                float y = pass % 4 < 2 ? 299 : 85;
                var head = (Slider)objects[count * pass];
                Assert.That(head.Position, Is.EqualTo(new Vector2(x, y)));
                Assert.That(head.EndPosition.Y - head.Y, Is.EqualTo((pass % 4 < 2 ? 1 : -1) * (objects[0].EndPosition.Y - 299)).Within(0.01));
                Assert.That(head.StartTime, Is.EqualTo(195904 + pass * 44138));
            }
        }

        [TestCase(ModPractice.AdjustmentSide.SectionStart, 100, 0, 230)]
        [TestCase(ModPractice.AdjustmentSide.SectionEnd, 100, -230, 0)]
        [TestCase(ModPractice.AdjustmentSide.Both, 50, -57.5f, 57.5f)]
        [TestCase(ModPractice.AdjustmentSide.Both, 100, -115, 115)]
        public void TestSliderStreamRespectsSideAndStrength(ModPractice.AdjustmentSide side, int strength, float endShift, float startShift)
        {
            var map = new Beatmap { Difficulty = new BeatmapDifficulty { SliderMultiplier = 2 } };
            map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 400 });
            // Give each taper a full run perpendicular to the shift, clear of both edges.
            map.HitObjects.Add(new HitCircle { StartTime = 1000, Position = new Vector2(372, 100) });
            for (int i = 0; i < 7; i++)
                map.HitObjects.Add(new HitCircle { StartTime = 1100 + i * 100, Position = new Vector2(332, 100 + i * 40) });

            for (int i = 0; i < 7; i++)
                map.HitObjects.Add(new HitCircle { StartTime = 1800 + i * 100, Position = new Vector2(280, 380 - i * 40) });

            map.HitObjects.Add(new Slider
            {
                StartTime = 2500,
                Position = new Vector2(280, 100),
                Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(50, 0) }),
            });

            var part = new ModPractice.PracticePart(1000, 2700, 2, BlendSeam: true, SmoothingStrength: strength, AdjustObjects: side, Mirror: ModPractice.MirrorMode.Cycle);
            var old = loopObjects(map, part, 5);
            var objects = loopObjects(map, part);
            Assert.That(old[15].EndPosition.X, Is.EqualTo(330));
            Assert.That(old[16].X, Is.EqualTo(140));
            Assert.That(objects[15].EndPosition.X, Is.EqualTo(330 + endShift));
            Assert.That(objects[15].X, Is.EqualTo(280 + endShift));
            Assert.That(objects[16].X, Is.EqualTo(140 + startShift));
            Assert.That(objects[17].X - objects[16].X, Is.EqualTo(40));
        }

        [TestCase(5864058, 54753, 73419, 54)]
        [TestCase(3648544, 255902, 266605, 48)]
        [TestCase(3648544, 255902, 266603, 46)]
        public void TestMirroredSliderIntoStream(int id, int start, int end, int spacing)
        {
            var map = kiaiMap(id);
            foreach (var mirror in new[] { ModPractice.MirrorMode.Cycle, ModPractice.MirrorMode.Auto })
            {
                var part = new ModPractice.PracticePart(start, end, 5, BlendSeam: true, AdjustObjects: ModPractice.AdjustmentSide.Both, Mirror: mirror);
                var raw = loopObjects(map, part with { BlendSeam = false });
                var objects = loopObjects(map, part);
                int count = objects.Length / 5;
                for (int i = count; i < objects.Length; i += count)
                {
                    var slider = (Slider)objects[i - 1];
                    Vector2 exit = slider.EndPosition - slider.Position - slider.Path.PositionAt(0.9);
                    Vector2 gap = objects[i].Position - slider.EndPosition;
                    Vector2 entry = objects[i + 1].Position - objects[i].Position;
                    Assert.That(gap.Length, Is.EqualTo(spacing).Within(1));
                    Assert.That(Vector2.Dot(exit.Normalized(), gap.Normalized()), Is.GreaterThan(0.4f));
                    Assert.That(Vector2.Dot(gap.Normalized(), entry.Normalized()), Is.GreaterThan(0.4f));
                    Assert.That((entry - (raw[i + 1].Position - raw[i].Position)).Length, Is.LessThan(0.01));
                    Assert.That(slider.EndTime, Is.EqualTo(((Slider)raw[i - 1]).EndTime));
                    Assert.That(objects[i].StartTime, Is.EqualTo(raw[i].StartTime));
                    Assert.That(objects[i + 10].Position, Is.EqualTo(raw[i + 10].Position));
                    for (int j = i - 10; j <= i + 10; j++)
                        Assert.That((objects[j].Position - objects[j - 1].EndPosition).Length, Is.LessThan(100));
                }
            }
        }

        [Test]
        public void TestAutoAvoidsReversingOverSliderWithoutSmoothing()
        {
            var map = kiaiMap(3648544);
            var part = new ModPractice.PracticePart(255902, 266603, 2, Mirror: ModPractice.MirrorMode.Auto);
            var old = loopObjects(map, part, 5);
            var objects = loopObjects(map, part);
            int i = objects.Length / 2;
            Assert.That(old[i].Position, Is.EqualTo(new Vector2(226, 39)));
            Assert.That(objects[i].Position, Is.EqualTo(new Vector2(286, 345)));
            Assert.That(objects[i - 1].EndPosition, Is.EqualTo(old[i - 1].EndPosition));
        }

        [Test]
        public void TestSliderTailReplacedStartSmoothsIntoStream()
        {
            var map = new Beatmap { Difficulty = new BeatmapDifficulty { SliderMultiplier = 2 } };
            map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 400 });
            // Opening circle at 1000 coincides with the outgoing slider tail at 2600 (50px at 200px/beat = 100ms).
            map.HitObjects.Add(new HitCircle { StartTime = 1000, Position = new Vector2(412, 100) });
            map.HitObjects.Add(new HitCircle { StartTime = 1100, Position = new Vector2(372, 100) });
            for (int i = 0; i < 7; i++)
                map.HitObjects.Add(new HitCircle { StartTime = 1200 + i * 100, Position = new Vector2(332, 100 + i * 40) });

            for (int i = 0; i < 6; i++)
                map.HitObjects.Add(new HitCircle { StartTime = 1900 + i * 100, Position = new Vector2(280, 340 - i * 40) });

            map.HitObjects.Add(new Slider
            {
                StartTime = 2500,
                Position = new Vector2(280, 100),
                Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(50, 0) }),
            });

            var part = new ModPractice.PracticePart(1000, 2600, 2, BlendSeam: true, SmoothingStrength: 100, AdjustObjects: ModPractice.AdjustmentSide.Both, Mirror: ModPractice.MirrorMode.Cycle);
            var old = loopObjects(map, part, 5);
            var objects = loopObjects(map, part);

            // Opening circle on loop 2 is dropped by the slider tail in both v5 and v6.
            Assert.That(old.Length, Is.EqualTo(31));
            Assert.That(objects.Length, Is.EqualTo(31));
            Assert.That(old[15].EndPosition.X, Is.EqualTo(330));
            Assert.That(old[16].X, Is.EqualTo(140));
            Assert.That(objects[15].EndPosition.X, Is.EqualTo(215));
            Assert.That(objects[16].X, Is.EqualTo(255));
            Assert.That(objects[17].X - objects[16].X, Is.EqualTo(40));
        }

        [Test]
        public void TestGloryDaysSliderTailCutSmoothsIntoStream()
        {
            var map = kiaiMap(3648544);
            foreach (var mirror in new[] { ModPractice.MirrorMode.Cycle, ModPractice.MirrorMode.Auto, ModPractice.MirrorMode.Off })
            {
                var part = new ModPractice.PracticePart(255818.0, 266520.2696629214, 5, BlendSeam: true, AdjustObjects: ModPractice.AdjustmentSide.Both, Mirror: mirror);
                var raw = loopObjects(map, part with { BlendSeam = false });
                var old = loopObjects(map, part, 5);
                var objects = loopObjects(map, part);
                int firstPass = (objects.Length + 4) / 5;
                int repeatPass = firstPass - 1;

                Assert.That(objects.Length, Is.EqualTo(raw.Length));
                Assert.That(old.Length, Is.EqualTo(objects.Length));

                for (int i = firstPass; i < objects.Length; i += repeatPass)
                {
                    var slider = (Slider)objects[i - 1];
                    Vector2 exit = slider.EndPosition - slider.Position - slider.Path.PositionAt(0.9);
                    Vector2 gap = objects[i].Position - slider.EndPosition;
                    Vector2 entry = objects[i + 1].Position - objects[i].Position;
                    Assert.That(gap.Length, Is.EqualTo(47).Within(2));
                    Assert.That(Vector2.Dot(exit.Normalized(), gap.Normalized()), Is.GreaterThan(0.4f));
                    Assert.That(Vector2.Dot(gap.Normalized(), entry.Normalized()), Is.GreaterThan(0.4f));
                    Assert.That((entry - (raw[i + 1].Position - raw[i].Position)).Length, Is.LessThan(0.01));
                    Assert.That(slider.EndTime, Is.EqualTo(((Slider)raw[i - 1]).EndTime));
                    Assert.That(objects[i].StartTime, Is.EqualTo(raw[i].StartTime));
                    Assert.That(objects[i + 10].Position, Is.EqualTo(raw[i + 10].Position));
                    for (int j = i - 10; j <= i + 10; j++)
                        Assert.That((objects[j].Position - objects[j - 1].EndPosition).Length, Is.LessThan(100));
                }
            }
        }

        [Test]
        public void TestCycleBridgesOppositeStreams()
        {
            var map = new Beatmap();
            map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 400 });
            for (int i = 0; i <= 4; i++)
                map.HitObjects.Add(new HitCircle { StartTime = 1000 + 100 * i, Position = new Vector2(80 + 40 * i, 160) });

            var part = new ModPractice.PracticePart(1000, 1400, 2, BlendSeam: true, AdjustObjects: ModPractice.AdjustmentSide.Both, Mirror: ModPractice.MirrorMode.Cycle);
            var old = loopObjects(map, part, 4);
            var objects = loopObjects(map, part);
            Assert.That(old[3].Position, Is.EqualTo(old[5].Position));
            Assert.That(objects[3].Position - objects[2].Position, Is.EqualTo(new Vector2(40, 0)));
            Assert.That(objects[5].Position - objects[4].Position, Is.EqualTo(new Vector2(-40, 0)));
            Assert.That(objects[4].X, Is.EqualTo(objects[3].X));
            Assert.That(Math.Abs(objects[4].Y - objects[3].Y), Is.EqualTo(40));
        }

        [TestCase(126038, 75.8f)]
        [TestCase(126371, 9.4f)]
        [TestCase(126704, 215.8f)]
        public void TestCycleTurnsIntoLionheartStream(int end, float spacing)
        {
            var map = kiaiMap(3206402);
            var part = new ModPractice.PracticePart(108038, end, 5, BlendSeam: true, AdjustObjects: ModPractice.AdjustmentSide.Both, Mirror: ModPractice.MirrorMode.Cycle);
            var old = loopObjects(map, part, 4);
            var objects = loopObjects(map, part);
            int count = objects.Length / 5;
            for (int i = count; i < objects.Length; i += count)
            {
                Vector2 approach = objects[i - 1].Position - objects[i - 2].Position;
                Vector2 join = objects[i].Position - objects[i - 1].Position;
                Vector2 exit = objects[i + 1].Position - objects[i].Position;
                Assert.That(join.Length, Is.EqualTo(spacing).Within(0.1));
                Assert.That(Vector2.Dot(approach.Normalized(), join.Normalized()), Is.GreaterThan(-0.05f));
                Assert.That(Vector2.Dot(join.Normalized(), exit.Normalized()), Is.GreaterThan(-0.05f));
                Assert.That(approach.Length, Is.EqualTo((old[i - 1].Position - old[i - 2].Position).Length).Within(approach.Length * 0.15f));
                Assert.That((exit - (old[i + 1].Position - old[i].Position)).Length, Is.LessThan(0.01));
                Assert.That(objects[i].StartTime, Is.EqualTo(old[i].StartTime));
                Assert.That(objects[i + 12].Position, Is.EqualTo(old[i + 12].Position));
            }
        }

        [TestCase(ModPractice.MirrorMode.Off, false)]
        [TestCase(ModPractice.MirrorMode.Auto, false)]
        [TestCase(ModPractice.MirrorMode.Cycle, false)]
        [TestCase(ModPractice.MirrorMode.Cycle, true)]
        public void TestShortSliderTravelAfterTrim(ModPractice.MirrorMode mirror, bool smooth)
        {
            var map = kiaiMap(3057732);
            var part = new ModPractice.PracticePart(260467, 312257, 5, BlendSeam: smooth, AdjustObjects: ModPractice.AdjustmentSide.Both, Mirror: mirror);
            var old = loopObjects(map, part, 4);
            var objects = loopObjects(map, part);
            int count = objects.Length / 5;
            for (int i = count; i < objects.Length; i += count)
            {
                var last = (Slider)objects[i - 1];
                var first = (Slider)objects[i];
                double gap = first.StartTime - last.EndTime;
                Assert.That(gap, Is.EqualTo(50).Within(1));
                Assert.That(first.StartTime, Is.EqualTo(old[i].StartTime));
                Assert.That(last.StartTime, Is.EqualTo(old[i - 1].StartTime));
                Assert.That(last.EndTime, Is.EqualTo(((Slider)old[i - 1]).EndTime).Within(0.001));
                Assert.That((old[i].Position - old[i - 1].EndPosition).Length, Is.EqualTo(178).Within(1));
                Assert.That((first.Position - last.EndPosition).Length, Is.LessThanOrEqualTo(gap + 0.01));
                Assert.That((last.Position - objects[i - 2].EndPosition).Length, Is.LessThan(145));
                Assert.That(first.Position, Is.EqualTo(old[i].Position));
            }
        }

        [Test]
        public void TestConsecutiveSlidersAtLoopBoundary()
        {
            var map = kiaiMap(111049);
            var part = new ModPractice.PracticePart(60725, 71392, 3);
            var original = loopObjects(map, part, 3);
            var objects = loopObjects(map, part);
            Assert.That(objects.Length, Is.EqualTo(original.Length));
            int count = objects.Length / 3;
            for (int i = count; i < objects.Length; i += count)
            {
                Assert.That(objects[i], Is.TypeOf<Slider>());
                Assert.That(objects[i].StartTime, Is.EqualTo(original[i].StartTime));
                Assert.That(objects[i].StartTime - ((Slider)original[i - 1]).EndTime, Is.EqualTo(0).Within(1));
                Assert.That(objects[i].StartTime - ((Slider)objects[i - 1]).EndTime, Is.EqualTo(333).Within(1));
            }

            Assert.That(((Slider)objects[^1]).Duration, Is.EqualTo(((Slider)original[^1]).Duration).Within(0.001));
        }

        private static Beatmap kiaiMap(int id)
        {
            string? directory = Environment.GetEnvironmentVariable("KIAI_MAPS");
            string path = Path.Combine(directory ?? string.Empty, $"{id}.osu");
            if (directory == null || !File.Exists(path))
                Assert.Ignore($"Set KIAI_MAPS to the directory containing {id}.osu.");

            return decodeBeatmap(path);
        }

        [Test]
        public void TestStackedKiai1261879()
        {
            var objects = loopObjects(kiaiMap(1261879), new ModPractice.PracticePart(109321, 126483, 2, BlendSeam: true));
            for (int i = 104; i <= 108; i++)
                Assert.That(objects[i].Position, Is.EqualTo(new Vector2(304, 332)));
            Assert.That(objects[109].Position, Is.EqualTo(objects[1].Position));
        }

        [Test]
        public void TestSliderTailKiai5211256()
        {
            var objects = loopObjects(kiaiMap(5211256), new ModPractice.PracticePart(165142, 210142, 3, BlendSeam: true));
            Assert.That(objects.Length, Is.EqualTo(281 * 3 - 2));
            for (int i = 281; i < objects.Length; i += 280)
            {
                var slider = (Slider)objects[i - 1];
                Assert.That(objects[i].StartTime - slider.EndTime, Is.EqualTo(117.25).Within(0.001));
                Assert.That(objects[i].Position, Is.EqualTo(objects[1].Position));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestAutoMirrorTowerOfHeaven(bool smoothing)
        {
            var objects = loopObjects(kiaiMap(845391), new ModPractice.PracticePart(120971, 164857, 79, BlendSeam: smoothing, Mirror: ModPractice.MirrorMode.Auto));
            Assert.That(objects.Length, Is.EqualTo(335 * 79));
            for (int i = 335; i < objects.Length; i += 335)
            {
                Assert.That((objects[i].Position - objects[i - 1].EndPosition).Length, Is.EqualTo(86.89f).Within(0.1));
                Assert.That(objects[i].Position.Y, Is.EqualTo(342));
            }
        }

        [Test]
        public void TestAutoMirrorLeavesUnknownMotherGooseAlone()
        {
            var objects = loopObjects(kiaiMap(3746190), new ModPractice.PracticePart(236134, 253432, 2, BlendSeam: true, Mirror: ModPractice.MirrorMode.Auto));
            for (int i = 0; i < objects.Length / 2; i++)
                Assert.That(objects[i + objects.Length / 2].Position, Is.EqualTo(objects[i].Position));
        }

        [TestCase(3279670, 154202, 200434, true)]
        [TestCase(3746190, 236134, 253432, false)]
        [TestCase(2674418, 83977, 103177, true)]
        public void TestBlendSeamKiaiJumps(int id, int start, int end, bool shouldMove)
        {
            var map = kiaiMap(id);
            var objects = loopObjects(map, new ModPractice.PracticePart(start, end, 2, BlendSeam: true));
            int i = objects.Length / 2;
            var last = objects[i - 1];
            var first = objects[i];
            var original = objects[0];
            for (int j = shouldMove ? 1 : 0; j < i; j++)
                Assert.That(objects[i + j].Position, Is.EqualTo(objects[j].Position));

            if (!shouldMove)
                return;

            var target = ((IHasPosition)map.HitObjects.First(o => o.StartTime == end)).Position;
            Assert.That(first.StartTime, Is.EqualTo(end));
            Assert.That((first.Position - target).Length, Is.LessThan((original.Position - target).Length));
            Assert.That((first.Position - last.EndPosition).Length, Is.InRange((target - last.EndPosition).Length * 0.75f, (target - last.EndPosition).Length));
            Assert.That((objects[i + 1].Position - first.EndPosition).Length, Is.GreaterThanOrEqualTo((objects[1].Position - original.EndPosition).Length * 0.799f));
            Assert.That(((first.EndPosition - first.Position) - (original.EndPosition - original.Position)).Length, Is.LessThan(0.001f));
        }

        [TestCase(106373, 148, 272)]
        [TestCase(106446, 142, 226)]
        [TestCase(106519, 136, 180)]
        public void TestBlendSeamIncomingSlider5153815(int end, int x, int y)
        {
            string? path = Environment.GetEnvironmentVariable("LOOP_MAP");
            if (!File.Exists(path))
                Assert.Ignore("Set LOOP_MAP to the 5153815 beatmap file.");

            var map = decodeBeatmap(path!);
            var ruleset = new OsuRuleset();
            map.BeatmapInfo.Ruleset = ruleset.RulesetInfo;
            var mod = new OsuModPractice
            {
                PlayIntro = { Value = false },
                ContinueAfterLoop = { Value = false },
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };
            mod.SetParts(new[] { new ModPractice.PracticePart(85446, end, 2, BlendSeam: true) });
            var objects = new TestWorkingBeatmap(map).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod }).HitObjects.Cast<OsuHitObject>().ToList();
            int i = objects.Count / 2;
            var first = (Slider)objects[0];
            var next = (Slider)objects[i];
            var last = objects[i - 1];
            var v = next.Position - last.Position;
            Assert.That(last.Position, Is.EqualTo(new Vector2(x, y)));
            Assert.That(objects[i - 2].Position, Is.EqualTo(new Vector2(x + 6, y + 46)));
            Assert.That(next.StartTime, Is.EqualTo(end));
            Assert.That(v.Length, Is.EqualTo(46.39f).Within(0.1f));
            Assert.That(next.Duration, Is.EqualTo(first.Duration).Within(0.001));
            Assert.That(next.EndPosition - next.Position, Is.EqualTo(first.EndPosition - first.Position).Using<Vector2>((x,y) => (x-y).Length < 0.001f));
            Assert.That(Vector2.Dot(v.Normalized(), (last.Position - objects[i - 2].Position).Normalized()), Is.GreaterThan(0.6f));
            Assert.That(Vector2.Dot(v.Normalized(), next.Path.PositionAt(0.1).Normalized()), Is.GreaterThan(0.6f));
            Assert.That(objects[i + 1].Position, Is.EqualTo(objects[1].Position));
        }

        [Test]
        public void TestShortLoopPreviewAndGameplayMoveTheSameNotes()
        {
            var ruleset = new OsuRuleset();
            var map = new Beatmap { BeatmapInfo = { Ruleset = ruleset.RulesetInfo } };
            map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            for (int i = 0; i < 6; i++)
                map.HitObjects.Add(new HitCircle { StartTime = 1000 + i * 125, Position = new Vector2(150 + (i % 3) * 30, i < 3 ? 100 : 150) });

            var working = new TestWorkingBeatmap(map);

            OsuHitObject[] build(int loops)
            {
                var mod = new OsuModPractice();
                mod.SetParts(new[] { new ModPractice.PracticePart(1000, 1750, loops, BlendSeam: true) });
                return working.GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod }).HitObjects.Cast<OsuHitObject>().ToArray();
            }

            var gameplay = build(2);
            var preview = build(PracticeSetupOverlay.ComputePreviewLoopCount(1000, 1750, 2000));
            Assert.That(gameplay[6].Position, Is.Not.EqualTo(gameplay[0].Position));
            for (int i = 0; i < gameplay.Length; i++)
                Assert.That(preview[i].Position, Is.EqualTo(gameplay[i].Position));
        }

        [TestCase(0, 125, 35)]
        [TestCase(1, 125, -35)]
        [TestCase(1, 75, -21)]
        public void TestIsolatedSliderJoinUsesFinalSpanAndGap(int repeats, int gap, int travel)
        {
            var ruleset = new OsuRuleset();
            var map = new Beatmap
            {
                BeatmapInfo = { Ruleset = ruleset.RulesetInfo },
                Difficulty = new BeatmapDifficulty { SliderMultiplier = 1.4 },
            };
            map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            Slider slider(int time, int x, int length) => new Slider
            {
                StartTime = time,
                Position = new Vector2(x, 150),
                Path = new SliderPath(new[]
                {
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(length, 0)),
                }),
            };

            var last = slider(1000, 200, 35);
            last.RepeatCount = repeats;
            map.HitObjects.Add(last);
            map.HitObjects.Add(slider(3000, repeats == 0 ? 180 : 260, repeats == 0 ? 35 : -35));
            var mod = new OsuModPractice { PlayGaps = { Value = false } };
            mod.SetParts(new[]
            {
                new ModPractice.PracticePart(1000, 1000 + 125 * (repeats + 1) + gap, 1, BlendSeam: true),
                new ModPractice.PracticePart(3000, 3500, 1),
            });

            var result = new TestWorkingBeatmap(map).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod });
            var from = (Slider)result.HitObjects[0];
            var to = (Slider)result.HitObjects[1];
            Assert.That(to.Position.X - from.EndPosition.X, Is.EqualTo(travel).Within(0.01));
            Assert.That(to.Duration, Is.EqualTo(125).Within(0.01));
            Assert.That(to.StartTime - from.EndTime, Is.EqualTo(gap).Within(0.01));
        }

        [TestCase(120, true)]
        [TestCase(360, false)]
        public void TestTransitionProtectsNeighbouringJump(int headX, bool shouldMove)
        {
            var ruleset = new OsuRuleset();
            var map = new Beatmap
            {
                BeatmapInfo = { Ruleset = ruleset.RulesetInfo },
                Difficulty = new BeatmapDifficulty { SliderMultiplier = 1.4 },
            };
            map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            map.HitObjects.Add(new HitCircle { StartTime = 1000, Position = new Vector2(200, 150) });
            map.HitObjects.Add(new HitCircle { StartTime = 1125, Position = new Vector2(240, 150) });
            map.HitObjects.Add(new Slider
            {
                StartTime = 3000,
                Position = new Vector2(headX, 150),
                Path = new SliderPath(new[]
                {
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(35, 0)),
                }),
            });
            map.HitObjects.Add(new HitCircle { StartTime = 3250, Position = new Vector2(headX - 75, 150) });

            var mod = new OsuModPractice { PlayGaps = { Value = false } };
            mod.SetParts(new[]
            {
                new ModPractice.PracticePart(1000, 1250, 1, BlendSeam: true),
                new ModPractice.PracticePart(3000, 3500, 1),
            });

            var result = new TestWorkingBeatmap(map).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod });
            var slider = (Slider)result.HitObjects[2];
            var following = (HitCircle)result.HitObjects[3];
            Assert.That(slider.Position.X > headX, Is.EqualTo(shouldMove));
            if (!shouldMove)
                Assert.That(slider.Position.X, Is.EqualTo(headX));
            Assert.That(following.Position.X, Is.EqualTo(headX - 75));
            Assert.That((following.Position - slider.EndPosition).Length, Is.LessThan(171));
        }

        [Test]
        public void TestBlendSeamNudgesFastStreamAndPreservesAnchors()
        {
            // 120 BPM (BeatLength = 500ms) => 1/4 beat = 125ms.
            // 10-note horizontal stream with 30px spacing on the top row (y=120), then looping back from x=270 to x=180?
            // Build a 10-note U-shape / offset stream where the seam gap is 85px (<= 100px) and forward-flowing.
            var beatmap = new Beatmap
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
                Difficulty = new BeatmapDifficulty { CircleSize = 4 },
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            // 10 notes at 1000..2125ms (125ms apart), section [1000, 2250] so loop 1 starts at 2250 (125ms after 2125).
            // First 5 notes move right from (140, 150) to (260, 150) by +30px; last 5 notes sit at y=230 moving right from (20, 230) to (140, 230)?
            // Better: clean horizontal stream from (100, 140) to (190, 140) (4 notes), then drops down smoothly, ending at (110, 220) -> seam to (100, 140) is (-10, -80) = 80.6px!
            Vector2[] positions =
            {
                new Vector2(100, 140),
                new Vector2(130, 140),
                new Vector2(160, 140),
                new Vector2(190, 140),
                new Vector2(220, 140),
                new Vector2(220, 170),
                new Vector2(220, 200),
                new Vector2(190, 220),
                new Vector2(160, 220),
                new Vector2(130, 220),
            };

            for (int i = 0; i < positions.Length; i++)
            {
                beatmap.HitObjects.Add(new HitCircle
                {
                    StartTime = 1_000 + i * 125,
                    Position = positions[i],
                });
            }

            var working = new TestWorkingBeatmap(beatmap);
            var ruleset = new OsuRuleset();

            var unblendedMod = new OsuModPractice
            {
                PlayIntro = { Value = false },
                ContinueAfterLoop = { Value = false },
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };
            unblendedMod.SetParts(new[] { new ModPractice.PracticePart(1_000, 2_250, 2, BlendSeam: false) });

            var blendedMod = new OsuModPractice
            {
                PlayIntro = { Value = false },
                ContinueAfterLoop = { Value = false },
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };
            blendedMod.SetParts(new[] { new ModPractice.PracticePart(1_000, 2_250, 2, BlendSeam: true) });

            var unblended = working.GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { unblendedMod }).HitObjects.Cast<OsuHitObject>().ToList();
            var blended = working.GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { blendedMod }).HitObjects.Cast<OsuHitObject>().ToList();

            Assert.That(blended.Count, Is.EqualTo(20));

            float rawSeamDist = (unblended[10].Position - unblended[9].Position).Length;
            float blendedSeamDist = (blended[10].Position - blended[9].Position).Length;

            Assert.That(rawSeamDist, Is.EqualTo(Vector2.Distance(new Vector2(130, 220), new Vector2(100, 140))).Within(0.01f));
            Assert.That(rawSeamDist, Is.GreaterThan(80f).And.LessThan(OsuModPractice.MAX_SEAM_BLEND_DISTANCE));
            Assert.That(blendedSeamDist, Is.LessThan(rawSeamDist - 35f));

            // Timestamps stay identical and outer anchors far from the seam stay untouched.
            for (int i = 0; i < 20; i++)
                Assert.That(blended[i].StartTime, Is.EqualTo(unblended[i].StartTime).Within(0.01));

            Assert.That(blended[0].Position, Is.EqualTo(unblended[0].Position));
            Assert.That(blended[19].Position, Is.EqualTo(unblended[19].Position));
        }

        [Test]
        public void TestBlendSeamIgnoresSlowOrFarOrSpinnerSeams()
        {
            var ruleset = new OsuRuleset();

            // 1) 1/3 beat (166.7ms at 120 BPM) with 80px seam gap -> must NOT blend.
            {
                var beatmap = new Beatmap { BeatmapInfo = { Ruleset = ruleset.RulesetInfo } };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
                double step = 500.0 / 3.0;

                for (int i = 0; i < 6; i++)
                    beatmap.HitObjects.Add(new HitCircle { StartTime = 1_000 + i * step, Position = new Vector2(100 + i * 16, 150) });

                var mod = new OsuModPractice { PlayIntro = { Value = false }, ContinueAfterLoop = { Value = false }, TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION } };
                mod.SetParts(new[] { new ModPractice.PracticePart(1_000, 1_000 + 6 * step, 2, BlendSeam: true) });

                var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod }).HitObjects.Cast<OsuHitObject>().ToList();
                Assert.That(playable[5].Position, Is.EqualTo(new Vector2(180, 150)));
                Assert.That(playable[6].Position, Is.EqualTo(new Vector2(100, 150)));
            }

            // 2) 1/4 beat (125ms at 120 BPM) with 120px seam gap (four times the local spacing) -> must NOT blend.
            {
                var beatmap = new Beatmap { BeatmapInfo = { Ruleset = ruleset.RulesetInfo } };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

                for (int i = 0; i < 5; i++)
                    beatmap.HitObjects.Add(new HitCircle { StartTime = 1_000 + i * 125, Position = new Vector2(100 + i * 30, 150) });

                var mod = new OsuModPractice { PlayIntro = { Value = false }, ContinueAfterLoop = { Value = false }, TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION } };
                mod.SetParts(new[] { new ModPractice.PracticePart(1_000, 1_625, 2, BlendSeam: true) });

                var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod }).HitObjects.Cast<OsuHitObject>().ToList();
                Assert.That(playable[4].Position, Is.EqualTo(new Vector2(220, 150)));
                Assert.That(playable[5].Position, Is.EqualTo(new Vector2(100, 150)));
            }

            // 3) 1/4 beat with 30px seam gap (already matches 30px stream spacing) -> must NOT move notes.
            {
                var beatmap = new Beatmap { BeatmapInfo = { Ruleset = ruleset.RulesetInfo } };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

                Vector2[] ring =
                {
                    new Vector2(200, 200),
                    new Vector2(230, 200),
                    new Vector2(230, 230),
                    new Vector2(200, 230),
                };

                for (int i = 0; i < ring.Length; i++)
                    beatmap.HitObjects.Add(new HitCircle { StartTime = 1_000 + i * 125, Position = ring[i] });

                var mod = new OsuModPractice { PlayIntro = { Value = false }, ContinueAfterLoop = { Value = false }, TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION } };
                mod.SetParts(new[] { new ModPractice.PracticePart(1_000, 1_500, 2, BlendSeam: true) });

                var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod }).HitObjects.Cast<OsuHitObject>().ToList();
                Assert.That(playable[3].Position, Is.EqualTo(ring[3]));
                Assert.That(playable[4].Position, Is.EqualTo(ring[0]));
            }

            // 4) Spinner at seam -> must NOT blend.
            {
                var beatmap = new Beatmap { BeatmapInfo = { Ruleset = ruleset.RulesetInfo } };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
                beatmap.HitObjects.Add(new HitCircle { StartTime = 1_000, Position = new Vector2(200, 150) });
                beatmap.HitObjects.Add(new Spinner { StartTime = 1_125, EndTime = 1_500, Position = new Vector2(256, 192) });

                var mod = new OsuModPractice { PlayIntro = { Value = false }, ContinueAfterLoop = { Value = false }, TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION } };
                mod.SetParts(new[] { new ModPractice.PracticePart(1_000, 1_625, 2, BlendSeam: true) });

                var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod }).HitObjects.Cast<OsuHitObject>().ToList();
                Assert.That(playable[2].Position, Is.EqualTo(new Vector2(200, 150)));
            }
        }

        [Test]
        public void TestBlendSeamClampsToPlayfieldAndShiftsSlidersRigidly()
        {
            var ruleset = new OsuRuleset();
            var beatmap = new Beatmap { BeatmapInfo = { Ruleset = ruleset.RulesetInfo } };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            // Fast 1/4 notes near bottom-right corner including a slider whose tail reaches x=510, y=380.
            beatmap.HitObjects.Add(new HitCircle { StartTime = 1_000, Position = new Vector2(490, 300) });
            beatmap.HitObjects.Add(new HitCircle { StartTime = 1_125, Position = new Vector2(495, 325) });
            beatmap.HitObjects.Add(new HitCircle { StartTime = 1_250, Position = new Vector2(498, 350) });
            beatmap.HitObjects.Add(new Slider
            {
                StartTime = 1_375,
                Position = new Vector2(480, 380),
                Path = new SliderPath(new[]
                {
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(30, 0)),
                }),
                RepeatCount = 0,
            });

            var mod = new OsuModPractice { PlayIntro = { Value = false }, ContinueAfterLoop = { Value = false }, TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION } };
            // Slider duration at SV 1, SM 1.4, BeatLength 500: velocity = 140/500 = 0.28 px/ms -> 30 / 0.28 = 107.14ms -> ends at ~1482ms.
            // Section end at 1580 => seam gap ~98ms <= 1/4 beat (125ms), seam distance from (510, 380) to (490, 300) = 82.5px <= 100px.
            mod.SetParts(new[] { new ModPractice.PracticePart(1_000, 1_580, 2, BlendSeam: true) });

            var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod }).HitObjects.Cast<OsuHitObject>().ToList();

            Assert.That(playable.Count, Is.EqualTo(8));

            foreach (var obj in playable)
            {
                Assert.That(obj.Position.X, Is.InRange(0f, 512f));
                Assert.That(obj.Position.Y, Is.InRange(0f, 384f));

                if (obj is Slider s)
                {
                    Assert.That(s.Path.Distance, Is.EqualTo(30.0).Within(0.01));
                    for (int i = 0; i <= 8; i++)
                    {
                        var p = s.Position + s.Path.PositionAt(i / 8.0);
                        Assert.That(p.X, Is.InRange(0f, 512.01f));
                        Assert.That(p.Y, Is.InRange(0f, 384.01f));
                    }
                }
            }

            // Seam distance was shortened while keeping the slider rigid and in bounds.
            float blendedSeam = (playable[4].Position - playable[3].EndPosition).Length;
            Assert.That(blendedSeam, Is.LessThan(70f));
        }

        [Test]
        public void TestSmoothingSettingsRoundTripAndDigest()
        {
            var mod = new OsuModPractice();
            var first = new ModPractice.PracticePart(1000, 3000, 2, BlendSeam: true);
            var second = new ModPractice.PracticePart(5000, 7000, 2, BlendSeam: true);
            mod.SetParts(new[] { first, second });
            string original = PracticeScoreHelper.GetSettingsDigest(mod);
            Assert.That(mod.GetParts()[1], Is.EqualTo(second));

            mod.SetParts(new[] { first with { Mirror = ModPractice.MirrorMode.Auto }, second with { Mirror = ModPractice.MirrorMode.Auto } });
            Assert.That(mod.GetParts().All(p => p.Mirror == ModPractice.MirrorMode.Auto), Is.True);
            Assert.That(PracticeScoreHelper.GetSettingsDigest(mod), Is.Not.EqualTo(original));
            string auto = PracticeScoreHelper.GetSettingsDigest(mod);
            mod.SetParts(new[] { first with { Mirror = ModPractice.MirrorMode.Cycle }, second with { Mirror = ModPractice.MirrorMode.Cycle } });
            Assert.That(mod.GetParts().All(p => p.Mirror == ModPractice.MirrorMode.Cycle), Is.True);
            Assert.That(PracticeScoreHelper.GetSettingsDigest(mod), Is.Not.EqualTo(auto));
            mod.SetParts(new[] { first, second });
            Assert.That(mod.AutoMirror.Value || mod.CycleMirror.Value, Is.False);

            mod.SmoothingStrength.Value = 50;
            Assert.That(PracticeScoreHelper.GetSettingsDigest(mod), Is.Not.EqualTo(original));
            mod.SmoothingStrength.Value = 100;
            mod.AdjustObjects.Value = ModPractice.AdjustmentSide.Both;
            Assert.That(PracticeScoreHelper.GetSettingsDigest(mod), Is.Not.EqualTo(original));

            var parts = new[]
            {
                first with { SmoothingStrength = 30, AdjustObjects = ModPractice.AdjustmentSide.SectionEnd },
                second with { SmoothingStrength = 75, AdjustObjects = ModPractice.AdjustmentSide.Both },
            };
            mod.SetParts(parts);
            Assert.That(mod.GetParts(), Is.EqualTo(parts));
            mod.SetParts(new[] { first with { SmoothingStrength = -1 }, second with { SmoothingStrength = 120 } });
            Assert.That(mod.SmoothingStrength.Value, Is.Zero);
            Assert.That(mod.GetParts()[1], Is.EqualTo(second));
            mod.SetParts(null);
            Assert.That(mod.SmoothingStrength.Value, Is.EqualTo(100));
            Assert.That(mod.AdjustObjects.Value, Is.EqualTo(ModPractice.AdjustmentSide.SectionStart));
        }

        [TestCase(100, ModPractice.AdjustmentSide.SectionStart, true, 150, 150)]
        [TestCase(50, ModPractice.AdjustmentSide.SectionEnd, true, 190, 230)]
        [TestCase(50, ModPractice.AdjustmentSide.Both, false, 170, 210)]
        [TestCase(0, ModPractice.AdjustmentSide.Both, true, 150, 230)]
        public void TestBlendSeamWorksAcrossDirectPartJumpWhenPlayGapsOff(int strength, ModPractice.AdjustmentSide side, bool outgoing, int endY, int startY)
        {
            var ruleset = new OsuRuleset();
            var beatmap = new Beatmap { BeatmapInfo = { Ruleset = ruleset.RulesetInfo } };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            // Part 1: [1000, 1500] (4 notes at 1000, 1125, 1250, 1375), ends at (190, 150).
            for (int i = 0; i < 4; i++)
                beatmap.HitObjects.Add(new HitCircle { StartTime = 1_000 + i * 125, Position = new Vector2(100 + i * 30, 150) });

            // Gap: [1500, 3000]
            beatmap.HitObjects.Add(new HitCircle { StartTime = 2_000, Position = new Vector2(400, 300) });

            // Part 2: [3000, 3500] (4 notes at 3000, 3125, 3250, 3375), starts at (220, 230) -> seam from (190, 150) is (+30, +80) = 85.4px, dt = 125ms (1/4).
            for (int i = 0; i < 4; i++)
                beatmap.HitObjects.Add(new HitCircle { StartTime = 3_000 + i * 125, Position = new Vector2(220 + i * 30, 230) });

            var mod = new OsuModPractice
            {
                PlayIntro = { Value = false },
                PlayGaps = { Value = false },
                ContinueAfterLoop = { Value = false },
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };
            mod.SetParts(new[]
            {
                new ModPractice.PracticePart(1_000, 1_500, 1, BlendSeam: outgoing, SmoothingStrength: strength, AdjustObjects: side),
                new ModPractice.PracticePart(3_000, 3_500, 1, BlendSeam: true, SmoothingStrength: outgoing ? 100 : strength, AdjustObjects: outgoing ? ModPractice.AdjustmentSide.SectionStart : side),
            });

            var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod }).HitObjects.Cast<OsuHitObject>().ToList();
            Assert.That(playable.Count, Is.EqualTo(8));

            Assert.That(playable[3].Position, Is.EqualTo(new Vector2(190, endY)));
            Assert.That(playable[4].Position, Is.EqualTo(new Vector2(220, startY)));
        }

        [Test]
        public void TestBlendSeamSmoothsLateralSKinkAcrossSeam()
        {
            var ruleset = new OsuRuleset();
            var beatmap = new Beatmap
            {
                BeatmapInfo = { Ruleset = ruleset.RulesetInfo },
                Difficulty = new BeatmapDifficulty { CircleSize = 4 },
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            // Part 1 ends heading down-right (13 -> 14 -> 15), Part 2 starts down-left of 15 and heads down-right (1 -> 2 -> 3).
            Vector2[] part1 =
            {
                new Vector2(180, 120),
                new Vector2(200, 96),
                new Vector2(225, 78),
                new Vector2(245, 110),
                new Vector2(267, 138),
            };
            Vector2[] part2 =
            {
                new Vector2(249, 193),
                new Vector2(261, 228),
                new Vector2(273, 263),
                new Vector2(287, 296),
                new Vector2(301, 328),
            };

            for (int i = 0; i < part1.Length; i++)
                beatmap.HitObjects.Add(new HitCircle { StartTime = 1_000 + i * 125, Position = part1[i] });

            beatmap.HitObjects.Add(new HitCircle { StartTime = 2_500, Position = new Vector2(400, 100) });

            for (int i = 0; i < part2.Length; i++)
                beatmap.HitObjects.Add(new HitCircle { StartTime = 4_000 + i * 125, Position = part2[i] });

            var mod = new OsuModPractice
            {
                PlayIntro = { Value = false },
                PlayGaps = { Value = false },
                ContinueAfterLoop = { Value = false },
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };
            mod.SetParts(new[]
            {
                new ModPractice.PracticePart(1_000, 1_625, 1, BlendSeam: true),
                new ModPractice.PracticePart(4_000, 4_625, 1, BlendSeam: false),
            });

            var playable = new TestWorkingBeatmap(beatmap).GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { mod }).HitObjects.Cast<OsuHitObject>().ToList();
            Assert.That(playable.Count, Is.EqualTo(10));

            // Raw seam jumped leftward (dx = -18, len = 57.9); blended seam should flow smoothly down-right with ~37px spacing.
            Vector2 seamStep = playable[5].Position - playable[4].Position;
            Assert.That(seamStep.X, Is.GreaterThan(0f));
            Assert.That(seamStep.Length, Is.InRange(30f, 43f));

            // Incoming and outgoing seam turn angles should both be smooth (dot > 0.95).
            Vector2 prevStep = playable[4].Position - playable[3].Position;
            Vector2 nextStep = playable[6].Position - playable[5].Position;
            Assert.That(Vector2.Dot(Vector2.Normalize(prevStep), Vector2.Normalize(seamStep)), Is.GreaterThan(0.95f));
            Assert.That(Vector2.Dot(Vector2.Normalize(seamStep), Vector2.Normalize(nextStep)), Is.GreaterThan(0.95f));
        }

        [Test]
        public void TestVirtualLoopedWavStreamOutroTailCapAndFadeOut()
        {
            const int sr = 1000; // 1 frame = 1 ms
            const int channels = 2;
            const short level = 12_000;

            static DecodedPcmAudio makeConstantPcm(int frames)
            {
                short[] samples = new short[frames * channels];
                Array.Fill(samples, level);
                return new DecodedPcmAudio(samples, sr, channels);
            }

            // Case A: ContinueAfterLoop = false with 45s remaining -> capped to 30s tail with a 2s fade-out at the end.
            {
                var pcm = makeConstantPcm(50_000);
                var section = new ModPractice.PracticeSection(2_000, 5_000, 2, true, continueAfterLoop: false, 1, 1, 1, 0);
                using var stream = new VirtualLoopedWavStream(pcm, section, crossfadeMs: 40, smartSeam: false);

                // Intro (2s) + 2 loops (6s) + 30s outro tail = 38s.
                Assert.That(stream.TotalFrames, Is.EqualTo(38_000));
                Assert.That(stream.OutroFadeLengthFrames, Is.EqualTo(2_000));
                Assert.That(stream.OutroFadeStartFrame, Is.EqualTo(36_000));

                byte[] bulk = new byte[stream.Length];
                Assert.That(stream.Read(bulk.AsSpan()), Is.EqualTo(bulk.Length));

                // Unaligned reads must match bulk reads bit-for-bit across the outro fade-out.
                stream.Position = 0;
                byte[] chunked = new byte[stream.Length];
                int offset = 0;

                while (offset < chunked.Length)
                {
                    int n = stream.Read(chunked, offset, Math.Min(7, chunked.Length - offset));
                    Assert.That(n, Is.GreaterThan(0));
                    offset += n;
                }

                Assert.That(chunked, Is.EqualTo(bulk));

                // Before the 2s fade-out: untouched source audio.
                Assert.That(readWavSample(bulk, 35_999, channels), Is.EqualTo(level));
                // Start of fade-out: near full amplitude; midpoint: ~half; last frame: silent.
                Assert.That(readWavSample(bulk, 36_000, channels), Is.InRange((short)(level - 50), level));
                Assert.That(readWavSample(bulk, 36_999, channels), Is.InRange((short)(level / 2 - 50), (short)(level / 2 + 50)));
                Assert.That(readWavSample(bulk, 37_999, channels), Is.EqualTo((short)0));
            }

            // Case B: ContinueAfterLoop = false with only 15s remaining -> plays to natural end with no fade-out.
            {
                var pcm = makeConstantPcm(20_000);
                var section = new ModPractice.PracticeSection(2_000, 5_000, 2, true, continueAfterLoop: false, 1, 1, 1, 0);
                using var stream = new VirtualLoopedWavStream(pcm, section, crossfadeMs: 40, smartSeam: false);

                Assert.That(stream.TotalFrames, Is.EqualTo(23_000));
                Assert.That(stream.OutroFadeLengthFrames, Is.EqualTo(0));

                byte[] wav = new byte[stream.Length];
                Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));
                Assert.That(readWavSample(wav, 22_999, channels), Is.EqualTo(level));
            }

            // Case C: ContinueAfterLoop = true -> full 45s remaining kept with no fade-out.
            {
                var pcm = makeConstantPcm(50_000);
                var section = new ModPractice.PracticeSection(2_000, 5_000, 2, true, continueAfterLoop: true, 1, 1, 1, 0);
                using var stream = new VirtualLoopedWavStream(pcm, section, crossfadeMs: 40, smartSeam: false);

                Assert.That(stream.TotalFrames, Is.EqualTo(53_000));
                Assert.That(stream.OutroFadeLengthFrames, Is.EqualTo(0));

                byte[] wav = new byte[stream.Length];
                Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));
                Assert.That(readWavSample(wav, 52_999, channels), Is.EqualTo(level));
            }
        }

        [Test]
        public void TestVirtualLoopedWavStreamIntroClipAndFadeIn()
        {
            const int sr = 1000; // 1 frame = 1 ms
            const int channels = 2;

            // Distinct non-zero sample per frame region so we can verify the exact source slice kept.
            static DecodedPcmAudio makeTaggedPcm(int frames)
            {
                short[] samples = new short[frames * channels];

                for (int f = 0; f < frames; f++)
                {
                    // Encode 1-second bucket into amplitude (1000..25000) so [30s..45s) differs from [0..15s).
                    short value = (short)(4_000 + (f / 1000) * 300);
                    samples[f * channels] = value;
                    samples[f * channels + 1] = value;
                }

                return new DecodedPcmAudio(samples, sr, channels);
            }

            // Case A: maxIntroMs = 15s with 45s intro -> trims 30s, keeps [30s..45s) with a 2s fade-in.
            {
                var pcm = makeTaggedPcm(60_000);
                var section = new ModPractice.PracticeSection(45_000, 50_000, 2, playIntro: false, continueAfterLoop: true, 0, 1, 1, 0);
                using var stream = new VirtualLoopedWavStream(pcm, section, crossfadeMs: 40, smartSeam: false, maxIntroMs: PracticeBeatmapSaver.INTRO_LEAD_IN_MS);

                // Kept intro (15s) + 2 loops (10s) + outro (10s) = 35s.
                Assert.That(stream.TrimmedIntroFrames, Is.EqualTo(30_000));
                Assert.That(stream.TrimmedIntroMs, Is.EqualTo(30_000).Within(0.001));
                Assert.That(stream.TotalFrames, Is.EqualTo(35_000));
                Assert.That(stream.IntroFadeLengthFrames, Is.EqualTo(2_000));
                Assert.That(stream.SeamFrames, Is.EqualTo(new long[] { 20_000 }));

                byte[] bulk = new byte[stream.Length];
                Assert.That(stream.Read(bulk.AsSpan()), Is.EqualTo(bulk.Length));

                // Unaligned reads must match bulk reads bit-for-bit across the intro fade-in.
                stream.Position = 0;
                byte[] chunked = new byte[stream.Length];
                int offset = 0;

                while (offset < chunked.Length)
                {
                    int n = stream.Read(chunked, offset, Math.Min(7, chunked.Length - offset));
                    Assert.That(n, Is.GreaterThan(0));
                    offset += n;
                }

                Assert.That(chunked, Is.EqualTo(bulk));

                // Frame 0 starts silent; midpoint (~1s) is ~half of source frame 31_000; frame 2_000 is untouched source frame 32_000.
                short src31000 = pcm.Samples[31_000 * channels];
                short src32000 = pcm.Samples[32_000 * channels];
                short src45000 = pcm.Samples[45_000 * channels];

                Assert.That(readWavSample(bulk, 0, channels), Is.EqualTo((short)0));
                Assert.That(readWavSample(bulk, 1_000, channels), Is.InRange((short)(src31000 / 2 - 50), (short)(src31000 / 2 + 50)));
                Assert.That(readWavSample(bulk, 2_000, channels), Is.EqualTo(src32000));
                // Part 1 loop 0 starts seamlessly at frame 15_000 from source frame 45_000.
                Assert.That(readWavSample(bulk, 15_000, channels), Is.EqualTo(src45000));
            }

            // Case B: maxIntroMs = 15s with 10s intro -> no trimming and no fade-in.
            {
                var pcm = makeTaggedPcm(30_000);
                var section = new ModPractice.PracticeSection(10_000, 15_000, 2, playIntro: false, continueAfterLoop: true, 0, 1, 1, 0);
                using var stream = new VirtualLoopedWavStream(pcm, section, crossfadeMs: 40, smartSeam: false, maxIntroMs: PracticeBeatmapSaver.INTRO_LEAD_IN_MS);

                Assert.That(stream.TrimmedIntroFrames, Is.EqualTo(0));
                Assert.That(stream.IntroFadeLengthFrames, Is.EqualTo(0));
                Assert.That(stream.TotalFrames, Is.EqualTo(35_000));

                byte[] wav = new byte[stream.Length];
                Assert.That(stream.Read(wav.AsSpan()), Is.EqualTo(wav.Length));
                Assert.That(readWavSample(wav, 0, channels), Is.EqualTo(pcm.Samples[0]));
            }

            // Case C: maxIntroMs = null (live PR mod) -> full 45s intro kept with no trimming or fade-in.
            {
                var pcm = makeTaggedPcm(60_000);
                var section = new ModPractice.PracticeSection(45_000, 50_000, 2, playIntro: false, continueAfterLoop: true, 0, 1, 1, 0);
                using var stream = new VirtualLoopedWavStream(pcm, section, crossfadeMs: 40, smartSeam: false);

                Assert.That(stream.TrimmedIntroFrames, Is.EqualTo(0));
                Assert.That(stream.IntroFadeLengthFrames, Is.EqualTo(0));
                Assert.That(stream.TotalFrames, Is.EqualTo(65_000));
            }
        }
    }
}
