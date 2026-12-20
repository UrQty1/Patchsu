//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Extensions;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Patchsu;
using osu.Game.Practice;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osuTK.Graphics;
using Realms;

namespace osu.Game.Tests.Visual.SongSelect
{
    [HeadlessTest]
    public partial class TestScenePracticeBeatmapSaver : OsuTestScene
    {
        private const int sample_rate = 8000;

        private BeatmapManager beatmaps = null!;
        private PracticeBeatmapSaver saver = null!;

        private WorkingBeatmap original = null!;
        private DecodedPcmAudio pcm = null!;

        [BackgroundDependencyLoader]
        private void load(GameHost host, AudioManager audio)
        {
            Dependencies.Cache(beatmaps = new BeatmapManager(LocalStorage, Realm, null, audio, Resources, host, Beatmap.Default));
            saver = new PracticeBeatmapSaver(beatmaps, Realm, null);
        }

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("import beatmap", () =>
            {
                // GetTestBeatmapForImport returns a temporary copy (Import deletes its source).
                beatmaps.Import(TestResources.GetTestBeatmapForImport()).WaitSafely();

                var set = beatmaps.GetAllUsableBeatmapSets().First(s => s.Beatmaps.Any(b => b.DifficultyName == @"Insane"));
                original = beatmaps.GetWorkingBeatmap(set.Beatmaps.First(b => b.DifficultyName == @"Insane" && b.Ruleset.OnlineID == 0));

                // Synthetic silent PCM, as long as the beatmap plus a few seconds (headless runs can't decode the mp3).
                double lengthMs = original.Beatmap.HitObjects.Max(h => h.GetEndTime()) + 5000;
                pcm = new DecodedPcmAudio(new short[(int)(lengthMs / 1000 * sample_rate)], sample_rate, 1);
            });

            AddStep("delete practice sets", () => beatmaps.Delete(Realm.Run(r => findPracticeSets(r).Select(s => s.Detach()).ToList()), silent: true));
        }

        private OsuModPractice createMod(int firstObject, int lastObject, int loops, bool twoParts = false)
        {
            var objects = original.Beatmap.HitObjects;
            var parts = new List<ModPractice.PracticePart>
            {
                new ModPractice.PracticePart(objects[firstObject].StartTime - 10, objects[lastObject].StartTime - 10, loops),
            };

            if (twoParts)
                parts.Add(new ModPractice.PracticePart(objects[lastObject + 20].StartTime - 10, objects[lastObject + 40].StartTime - 10, 2));

            var mod = new OsuModPractice();
            mod.SetParts(parts);
            mod.BeatmapMD5.Value = original.BeatmapInfo.MD5Hash;
            mod.TransformationVersion.Value = ModPractice.CURRENT_FORMAT_VERSION;
            return mod;
        }

        /// <summary>
        /// Off the update thread, like the popup does.
        /// </summary>
        private PracticeBeatmapSaver.SaveResult save(OsuModPractice mod, string name = @"test") => Task.Run(() => saver.Save(original, mod, name, pcm)).GetResultSafely();

        private BeatmapInfo? findDuplicate(OsuModPractice mod) => Task.Run(() => saver.FindDuplicate(original, mod, pcm)).GetResultSafely();

        private List<BeatmapSetInfo> findPracticeSets(Realm r)
        {
            string tag = PracticeBeatmapSaver.GetSetTag(original);
            return r.All<BeatmapSetInfo>().Where(s => !s.DeletePending).AsEnumerable()
                    .Where(s => s.Beatmaps.Any(b => PracticeBeatmapSaver.HasTag(b.Metadata.Tags, tag))).ToList();
        }

        private int practiceSetCount() => Realm.Run(r => findPracticeSets(r).Count);

        /// <summary>
        /// Reads the single (managed) practice set, so its files are available.
        /// </summary>
        private T readPracticeSet<T>(Func<BeatmapSetInfo, T> read) => Realm.Run(r => read(findPracticeSets(r).Single()));

        [Test]
        public void TestCreateSet()
        {
            PracticeBeatmapSaver.SaveResult result = default;

            AddStep("save", () => result = save(createMod(10, 40, 3), @"Insane 0:10–0:20 ×3"));
            AddAssert("set created", () => result.Kind, () => Is.EqualTo(PracticeBeatmapSaver.SaveResultKind.CreatedSet));
            AddAssert("one practice set", practiceSetCount, () => Is.EqualTo(1));
            AddAssert("set is local and titled", () => readPracticeSet(set =>
            {
                var b = set.Beatmaps.Single();
                return set.OnlineID <= 0 && b.OnlineID <= 0
                                         && b.Metadata.Title == original.Metadata.Title + PracticeBeatmapSaver.TITLE_SUFFIX
                                         && b.DifficultyName == @"Insane 0:10–0:20 ×3";
            }));
            AddAssert("own ogg and original background", () => readPracticeSet(set =>
            {
                var b = set.Beatmaps.Single();
                return b.Metadata.AudioFile.StartsWith(@"practice-", StringComparison.Ordinal)
                       && b.Metadata.AudioFile.EndsWith(@".ogg", StringComparison.Ordinal)
                       && set.GetFile(b.Metadata.AudioFile) != null
                       && set.GetFile(original.Metadata.BackgroundFile)?.File.Hash == original.BeatmapSetInfo.GetFile(original.Metadata.BackgroundFile)?.File.Hash;
            }));
            AddAssert("preview at first part start", () => readPracticeSet(set => set.Beatmaps.Single().Metadata.PreviewTime),
                () => Is.EqualTo((int)Math.Round(original.Beatmap.HitObjects[10].StartTime - 10)));
        }

        [Test]
        public void TestSecondSaveAppendsAndRecreatesAfterDelete()
        {
            PracticeBeatmapSaver.SaveResult first = default;
            PracticeBeatmapSaver.SaveResult second = default;

            AddStep("save first", () => first = save(createMod(10, 40, 3)));
            AddStep("save second", () => second = save(createMod(10, 40, 2, twoParts: true)));
            AddAssert("second appended", () => second.Kind, () => Is.EqualTo(PracticeBeatmapSaver.SaveResultKind.AddedDifficulty));
            AddAssert("same set", () => second.Beatmap.BeatmapSet!.ID, () => Is.EqualTo(first.Beatmap.BeatmapSet!.ID));
            AddAssert("one set with two difficulties", () => readPracticeSet(set => set.Beatmaps.Count), () => Is.EqualTo(2));
            AddAssert("no leftover .osu files", () => readPracticeSet(set => set.Files.Count(f => f.Filename.EndsWith(@".osu", StringComparison.Ordinal))), () => Is.EqualTo(2));
            AddAssert("each difficulty has its own wav", () => readPracticeSet(set => set.Beatmaps.Select(b => b.Metadata.AudioFile).Distinct().Count()), () => Is.EqualTo(2));
            AddAssert("original untouched", () => beatmaps.QueryBeatmapSet(s => s.ID == original.BeatmapSetInfo.ID)!.PerformRead(s => s.Beatmaps.Count),
                () => Is.EqualTo(original.BeatmapSetInfo.Beatmaps.Count));

            AddStep("delete practice set", () => beatmaps.Delete(readPracticeSet(set => set.Detach())));
            AddStep("save again", () => first = save(createMod(10, 40, 3)));
            AddAssert("set recreated", () => first.Kind, () => Is.EqualTo(PracticeBeatmapSaver.SaveResultKind.CreatedSet));
            AddAssert("new set has one difficulty", () => readPracticeSet(set => set.Beatmaps.Count), () => Is.EqualTo(1));
        }

        [Test]
        public void TestRestoreLegacySetup()
        {
            AddStep("match only the saved setup", () =>
            {
                var settings = PatchsuSettings.Current;
                var backup = settings.Get<Dictionary<string, PracticeSetupOverlay.SavedPracticeSetup>>(
                    PracticeSetupOverlay.AUTOSAVE_SETTINGS_SECTION, PracticeSetupOverlay.AUTOSAVE_SETTINGS_KEY);
                var mod = createMod(10, 40, 3, twoParts: true);
                mod.TransformationVersion.Value = 3;
                mod.PlayGaps.Value = false;
                var info = original.BeatmapInfo;
                string setTag = PracticeBeatmapSaver.GetSetTag(original);
                string setupTag = PracticeBeatmapSaver.SETUP_TAG_PREFIX + PracticeBeatmapSaver.GetSetupDigest(info.MD5Hash, mod);
                string tags = $@"{setTag} {setupTag} {PracticeBeatmapSaver.SOURCE_TAG_PREFIX}{info.ID:N}";

                try
                {
                    PracticeSetupOverlay.SaveAutosaveSetup(settings, info.MD5Hash, mod.GetParts(), 0, true, false, true);
                    Assert.That(restore(tags)?.Settings.GetParts(), Is.EqualTo(mod.GetParts()));
                    Assert.That(restore($@"{setTag} {setupTag}")?.Source.ID, Is.EqualTo(info.ID));

                    PracticeSetupOverlay.SaveAutosaveSetup(settings, info.MD5Hash, mod.GetParts(), 0, true, true, true);
                    Assert.That(restore(tags), Is.Null);

                    Realm.Write(r =>
                    {
                        var source = r.Find<BeatmapInfo>(info.ID)!;
                        r.Add(new ScoreInfo(source, source.Ruleset)
                        {
                            Mods = new Mod[] { mod },
                            BeatmapHash = PracticeScoreHelper.GetVariantBeatmapHash(source.Hash, mod),
                        });
                    });
                    Assert.That(restore(tags)?.Settings.PlayGaps.Value, Is.False);
                }
                finally
                {
                    settings.Set(PracticeSetupOverlay.AUTOSAVE_SETTINGS_SECTION, PracticeSetupOverlay.AUTOSAVE_SETTINGS_KEY,
                        backup ?? new Dictionary<string, PracticeSetupOverlay.SavedPracticeSetup>());
                }
            });
        }

        private (BeatmapInfo Source, ModPractice Settings)? restore(string tags) =>
            Realm.Run(r => PracticeBeatmapSaver.ResolveSetup(r, tags, new OsuModPractice()));

        [Test]
        public void TestRestoreNestedSetup()
        {
            AddStep("save practice of a practice difficulty", () =>
            {
                var first = save(createMod(10, 40, 3)).Beatmap;
                var parent = beatmaps.GetWorkingBeatmap(first, true);
                var mod = createMod(10, 30, 2);
                mod.BeatmapMD5.Value = first.MD5Hash;
                var nested = saver.Save(parent, mod, @"nested", pcm).Beatmap;
                string tags = nested.Metadata.Tags;
                Assert.That(tags.Split(' ').Count(t => t.StartsWith(PracticeBeatmapSaver.DATA_TAG_PREFIX, StringComparison.Ordinal)), Is.EqualTo(1));
                Assert.That(restore(tags)?.Source.ID, Is.EqualTo(first.ID));
                Assert.That(restore(tags + @"broken"), Is.Null);
                Assert.That(restore(tags.Replace(first.MD5Hash, original.BeatmapInfo.MD5Hash, StringComparison.Ordinal)), Is.Null);
            });
        }

        [Test]
        public void TestDuplicateDetection()
        {
            PracticeBeatmapSaver.SaveResult result = default;

            AddStep("save", () => save(createMod(10, 40, 3)));
            AddAssert("duplicate found", () => findDuplicate(createMod(10, 40, 3)), () => Is.Not.Null);
            AddAssert("other loop count isn't a duplicate", () => findDuplicate(createMod(10, 40, 4)), () => Is.Null);
            AddStep("save same again", () => result = save(createMod(10, 40, 3), @"other name"));
            AddAssert("reported as duplicate", () => result.Kind, () => Is.EqualTo(PracticeBeatmapSaver.SaveResultKind.Duplicate));
            AddAssert("still one difficulty", () => readPracticeSet(set => set.Beatmaps.Count), () => Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestRoundTripMatchesGameplay(bool twoParts)
        {
            PracticeBeatmapSaver.SaveResult result = default;
            IBeatmap expected = null!;
            IBeatmap saved = null!;
            WorkingBeatmap savedWorking = null!;

            AddStep("save", () => result = save(createMod(10, 40, 3, twoParts)));
            AddAssert("created", () => result.Kind, () => Is.EqualTo(PracticeBeatmapSaver.SaveResultKind.CreatedSet));
            AddStep("load both", () =>
            {
                var mod = createMod(10, 40, 3, twoParts);
                PracticeBeatmapSaver.ClampToAudio(mod, pcm);
                expected = original.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, new Mod[] { mod });

                savedWorking = beatmaps.GetWorkingBeatmap(result.Beatmap, true);
                saved = savedWorking.GetPlayableBeatmap(new OsuRuleset().RulesetInfo);
            });

            AddAssert("object count matches", () => saved.HitObjects.Count, () => Is.EqualTo(expected.HitObjects.Count));
            AddAssert("object times match", () => saved.HitObjects.Select(h => h.StartTime).Zip(expected.HitObjects.Select(h => h.StartTime)).All(p => Math.Abs(p.First - p.Second) < 0.01));
            AddAssert("object end times match", () => saved.HitObjects.Select(h => h.GetEndTime()).Zip(expected.HitObjects.Select(h => h.GetEndTime())).All(p => Math.Abs(p.First - p.Second) < 0.5));
            AddAssert("new combos match", () => saved.HitObjects.Select(h => ((IHasComboInformation)h).ComboIndex)
                                                     .SequenceEqual(expected.HitObjects.Select(h => ((IHasComboInformation)h).ComboIndex)));
            AddAssert("timing points match", () => saved.ControlPointInfo.TimingPoints.Select(t => (t.Time, t.BeatLength))
                                                       .SequenceEqual(expected.ControlPointInfo.TimingPoints.Select(t => (t.Time, t.BeatLength))));
            AddAssert("kiai points match", () => saved.ControlPointInfo.EffectPoints.Where(e => e.KiaiMode).Select(e => e.Time)
                                                     .SequenceEqual(expected.ControlPointInfo.EffectPoints.Where(e => e.KiaiMode).Select(e => e.Time)));
            AddAssert("breaks match", () => saved.Breaks.Select(b => (b.StartTime, b.EndTime)).SequenceEqual(expected.Breaks.Select(b => (b.StartTime, b.EndTime))));
            AddAssert("combo colours match", () => comboColours(savedWorking), () => Is.EqualTo(comboColours(original)));
            AddAssert("ogg length matches practice duration and is compressed", () =>
            {
                string path = readPracticeSet(set => set.GetPathForFile(result.Beatmap.Metadata.AudioFile))!;
                using var stream = savedWorking.GetStream(path)!;

                long totalFrames = readOggGranulePosition(stream);
                double oggMs = totalFrames / (double)sample_rate * 1000;

                var mod = createMod(10, 40, 3, twoParts);
                PracticeBeatmapSaver.ClampToAudio(mod, pcm);
                double expectedMs = ModPractice.ComputePlayableDurationMs(pcm.DurationMs, mod.GetParts(), playIntro: true, mod.PlayGaps.Value, mod.ContinueAfterLoop.Value);
                long rawPcmBytes = (long)(expectedMs / 1000 * sample_rate) * sizeof(short);

                return result.Beatmap.Metadata.AudioFile.EndsWith(@".ogg", StringComparison.Ordinal)
                       && totalFrames > 0
                       && stream.Length < rawPcmBytes / 2
                       && Math.Abs(oggMs - expectedMs) < 2;
            });
        }

        [Test]
        public void TestSavedPracticeDifficultyKeepsOutroTailWhenContinueAfterLoopOff()
        {
            PracticeBeatmapSaver.SaveResult result = default;
            OsuModPractice mod = null!;
            DecodedPcmAudio longPcm = null!;

            AddStep("save with outro off and >30s song remaining", () =>
            {
                mod = createMod(10, 40, 2);
                mod.ContinueAfterLoop.Value = false;

                double endMs = mod.GetParts()[0].EndTime;
                double longLengthMs = endMs + ModPractice.OUTRO_TAIL_MS + 15_000;
                longPcm = new DecodedPcmAudio(new short[(int)(longLengthMs / 1000 * sample_rate)], sample_rate, 1);

                result = Task.Run(() => saver.Save(original, mod, @"outro-tail", longPcm)).GetResultSafely();
            });

            AddAssert("saved ogg includes 30s outro tail", () =>
            {
                var savedWorking = beatmaps.GetWorkingBeatmap(result.Beatmap, true);
                string path = readPracticeSet(set => set.GetPathForFile(result.Beatmap.Metadata.AudioFile))!;
                using var stream = savedWorking.GetStream(path)!;

                long totalFrames = readOggGranulePosition(stream);
                double oggMs = totalFrames / (double)sample_rate * 1000;
                double expectedMs = ModPractice.ComputePlayableDurationMs(longPcm.DurationMs, mod.GetParts(), playIntro: true, mod.PlayGaps.Value, continueAfterLoop: false)
                                    + ModPractice.OUTRO_TAIL_MS;

                return result.Kind == PracticeBeatmapSaver.SaveResultKind.CreatedSet
                       && Math.Abs(oggMs - expectedMs) < 5;
            });
        }

        [Test]
        public void TestSavedPracticeDifficultyClipsIntroTo15SecondsWhenPlayIntroOff()
        {
            PracticeBeatmapSaver.SaveResult result = default;
            OsuModPractice mod = null!;
            IBeatmap expected = null!;
            IBeatmap saved = null!;
            WorkingBeatmap savedWorking = null!;
            double expectedTrimMs = 0;

            AddStep("save late section with PlayIntro off", () =>
            {
                var objects = original.Beatmap.HitObjects;
                int firstIdx = Enumerable.Range(0, objects.Count).First(i => objects[i].StartTime > 45_000);
                int lastIdx = Math.Min(objects.Count - 1, firstIdx + 30);

                mod = createMod(firstIdx, lastIdx, 2);
                mod.PlayIntro.Value = false;

                double partStart = mod.GetParts()[0].StartTime;
                long fullIntroFrames = (long)Math.Round(partStart / 1000.0 * sample_rate);
                long maxIntroFrames = (long)Math.Round(PracticeBeatmapSaver.INTRO_LEAD_IN_MS / 1000.0 * sample_rate);
                expectedTrimMs = (fullIntroFrames - maxIntroFrames) * 1000.0 / sample_rate;

                result = save(mod, @"clipped-intro");
            });

            AddStep("load expected and saved", () =>
            {
                var modCopy = (OsuModPractice)mod.DeepClone();
                PracticeBeatmapSaver.ClampToAudio(modCopy, pcm);
                expected = original.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, new Mod[] { modCopy });

                savedWorking = beatmaps.GetWorkingBeatmap(result.Beatmap, true);
                saved = savedWorking.GetPlayableBeatmap(new OsuRuleset().RulesetInfo);
            });

            AddAssert("trim amount is positive", () => expectedTrimMs, () => Is.GreaterThan(25_000));
            AddAssert("object count matches", () => saved.HitObjects.Count, () => Is.EqualTo(expected.HitObjects.Count));
            AddAssert("object times shifted by trimmed intro", () =>
                saved.HitObjects.Select(h => h.StartTime).Zip(expected.HitObjects.Select(h => h.StartTime))
                     .All(p => Math.Abs((p.Second - p.First) - expectedTrimMs) < 0.05));
            AddAssert("object end times shifted by trimmed intro", () =>
                saved.HitObjects.Select(h => h.GetEndTime()).Zip(expected.HitObjects.Select(h => h.GetEndTime()))
                     .All(p => Math.Abs((p.Second - p.First) - expectedTrimMs) < 0.5));
            AddAssert("preview time shifted to 15s", () => result.Beatmap.Metadata.PreviewTime,
                () => Is.InRange((int)PracticeBeatmapSaver.INTRO_LEAD_IN_MS - 2, (int)PracticeBeatmapSaver.INTRO_LEAD_IN_MS + 2));
            AddAssert("saved ogg clipped to 15s intro", () =>
            {
                string path = readPracticeSet(set => set.GetPathForFile(result.Beatmap.Metadata.AudioFile))!;
                using var stream = savedWorking.GetStream(path)!;

                long totalFrames = readOggGranulePosition(stream);
                double oggMs = totalFrames / (double)sample_rate * 1000;
                double expectedMs = ModPractice.ComputePlayableDurationMs(pcm.DurationMs, mod.GetParts(), playIntro: true, mod.PlayGaps.Value, mod.ContinueAfterLoop.Value)
                                    - expectedTrimMs;

                return totalFrames > 0 && Math.Abs(oggMs - expectedMs) < 5;
            });
            AddAssert("reopen setup restores original unshifted parts", () =>
            {
                var restored = restore(result.Beatmap.Metadata.Tags);
                return restored != null
                       && restored.Value.Source.ID == original.BeatmapInfo.ID
                       && !restored.Value.Settings.PlayIntro.Value
                       && restored.Value.Settings.GetParts().SequenceEqual(mod.GetParts());
            });
        }

        [Test]
        public void TestSavedPracticeDifficultyKeepsShortIntroWhenPlayIntroOff()
        {
            PracticeBeatmapSaver.SaveResult result = default;
            OsuModPractice mod = null!;
            IBeatmap expected = null!;
            IBeatmap saved = null!;

            AddStep("save early section (<15s) with PlayIntro off", () =>
            {
                var objects = original.Beatmap.HitObjects;
                int firstIdx = Enumerable.Range(0, objects.Count).First(i => objects[i].StartTime > 2_000 && objects[i].StartTime < 10_000);
                int lastIdx = Math.Min(objects.Count - 1, firstIdx + 20);

                mod = createMod(firstIdx, lastIdx, 2);
                mod.PlayIntro.Value = false;
                result = save(mod, @"short-intro");

                var modCopy = (OsuModPractice)mod.DeepClone();
                PracticeBeatmapSaver.ClampToAudio(modCopy, pcm);
                expected = original.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, new Mod[] { modCopy });

                var savedWorking = beatmaps.GetWorkingBeatmap(result.Beatmap, true);
                saved = savedWorking.GetPlayableBeatmap(new OsuRuleset().RulesetInfo);
            });

            AddAssert("object times unchanged", () =>
                saved.HitObjects.Select(h => h.StartTime).Zip(expected.HitObjects.Select(h => h.StartTime))
                     .All(p => Math.Abs(p.First - p.Second) < 0.05));
            AddAssert("preview time unchanged", () => result.Beatmap.Metadata.PreviewTime,
                () => Is.EqualTo((int)Math.Round(mod.GetParts()[0].StartTime)));
        }

        private static long readOggGranulePosition(Stream stream)
        {
            byte[] header = new byte[27];
            byte[] segments = new byte[255];
            long lastGranule = -1;

            while (true)
            {
                int read = stream.Read(header, 0, header.Length);
                if (read == 0)
                    break;

                if (read < header.Length || header[0] != 'O' || header[1] != 'g' || header[2] != 'g' || header[3] != 'S')
                    return -1;

                long granule = BitConverter.ToInt64(header, 6);
                if (granule >= 0)
                    lastGranule = granule;

                int segCount = header[26];
                stream.ReadExactly(segments.AsSpan(0, segCount));

                int bodyBytes = 0;
                for (int i = 0; i < segCount; i++)
                    bodyBytes += segments[i];

                stream.Seek(bodyBytes, SeekOrigin.Current);
            }

            return lastGranule;
        }

        private static Color4[] comboColours(WorkingBeatmap working)
            => working.Skin.GetConfig<GlobalSkinColours, IReadOnlyList<Color4>>(GlobalSkinColours.ComboColours)?.Value?.ToArray() ?? Array.Empty<Color4>();
    }
}
