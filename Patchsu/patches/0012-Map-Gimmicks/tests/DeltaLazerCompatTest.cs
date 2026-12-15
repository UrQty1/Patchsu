//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.IO;
using osu.Game.Rulesets.Objects.Types;
using Decoder = osu.Game.Beatmaps.Formats.Decoder;

namespace osu.Game.Rulesets.Osu.Tests
{
    [TestFixture]
    public class DeltaLazerCompatTest
    {
        [Test]
        public void TestYuyoyuppeHealthAndFailRules()
        {
            var section = decode("[BeatmapSectionGimmicks]\n"
                                 + "4,10740.38,-12,SectionName=  HP test  |HP300=-0.05|HP100=0.1|HP50=0.25|HPMiss=0.7|EnableHPGimmick=True"
                                 + "|Max300s=90%|Max100s=3|Max50s=2.5%|MaxMisses=0|EnableCountLimits=1|EnableNoMiss=tRuE"
                                 + "|EnableNoMissedSliderEnd=True|ForceHidden=1|ForceHardRock=True|GreatOffsetThresholdMs=20\n").Gimmicks!.Sections.Single();

            Assert.That(section.Id, Is.EqualTo(4));
            Assert.That(section.Name, Is.EqualTo("HP test"));
            Assert.That(section.StartTime, Is.EqualTo(10740.38));
            Assert.That(section.EndTime, Is.EqualTo(-1));
            Assert.That(section.ForceHidden && section.ForceHardRock, Is.True);
            Assert.That(section.HP300, Is.EqualTo(5f));
            Assert.That(section.HP100, Is.EqualTo(-10f));
            Assert.That(section.HP50, Is.EqualTo(-25f));
            Assert.That(section.HPMiss, Is.EqualTo(-70f));
            Assert.That(section.NoDrain, Is.False);
            Assert.That(section.NoMiss && section.NoSliderBreak && section.EnableCountLimits, Is.True);
            Assert.That(section.Max300s.Value, Is.EqualTo(90f));
            Assert.That(section.Max300s.IsPercent, Is.True);
            Assert.That(section.Max100s.Value, Is.EqualTo(3f));
            Assert.That(section.Max100s.IsPercent, Is.False);
            Assert.That(section.Max50s.Value, Is.EqualTo(2.5f));
            Assert.That(section.Max50s.IsPercent, Is.True);
            Assert.That(section.MaxMisses.Value, Is.EqualTo(0f));
        }

        [Test]
        public void TestNoDrainEnablesHealthChanges()
        {
            var section = decode("[BeatmapSectionGimmicks]\n1,0,-1,HP300=-1|HPMiss=1|EnableHPGimmick=False|NoDrain=True\n").Gimmicks!.Sections.Single();

            Assert.That(section.NoDrain, Is.True);
            Assert.That(section.HP300, Is.EqualTo(100f));
            Assert.That(section.HPMiss, Is.EqualTo(-100f));
            Assert.That(section.HP50, Is.NaN);
        }

        [Test]
        public void TestAkiriAndMythAndRoidDifficulty()
        {
            var sections = decode("[BeatmapSectionGimmicks]\n"
                                  + "2,20334.34,-1,EnableDifficultyOverrides=True|SectionHPDrainRate=8|SectionTickRate=2|SectionApproachRate=11"
                                  + "|EnableGradualDifficultyChange=True|SectionApproachRateEndTimeMs=10|GradualDifficultyChangeEndTimeMs=10\n"
                                  + "1,10740.38,20334.34,GradualDifficultyChangeEndTimeMs=12240.63|KeepDifficultyOverridesAfterSection=1"
                                  + "|SectionCircleSize=6.5|SectionApproachRate=10.5|SectionOverallDifficulty=9|SectionDrainRate=4"
                                  + "|AllowUnsafeDifficultyOverrideValues=True|SectionStackLeniency=0|EnableGradualDifficultyChange=True|EnableDifficultyOverrides=True\n")
                           .Gimmicks!.Sections;

            Assert.That(sections, Has.Count.EqualTo(2));
            var first = sections[0];
            Assert.That(first.Id, Is.EqualTo(1));
            Assert.That(first.CircleSize, Is.EqualTo(6.5f));
            Assert.That(first.ApproachRate, Is.EqualTo(10.5f));
            Assert.That(first.OverallDifficulty, Is.EqualTo(9f));
            Assert.That(first.DrainRate, Is.EqualTo(4f));
            Assert.That(first.Gradual && first.KeepDifficulty, Is.True);
            Assert.That(first.GradualAt.IsDuration, Is.True);
            Assert.That(first.GradualAt.Value, Is.EqualTo(1500.25f));

            var second = sections[1];
            Assert.That(second.DrainRate, Is.EqualTo(8f));
            Assert.That(second.SliderTickRate, Is.EqualTo(2f));
            Assert.That(second.ApproachRate, Is.EqualTo(11f));
            Assert.That(second.Gradual, Is.True);
            Assert.That(second.GradualAt.Value, Is.Null);
            Assert.That(second.KeepDifficulty, Is.False);
        }

        [Test]
        public void TestKatagiriFlashlight()
        {
            var section = decode("[BeatmapSectionGimmicks]\n"
                                 + "0,0,-1,FlashlightRadius=200|EnableGradualFlashlightRadiusChange=True|ForceNoApproachCircle=True|ForceFlashlight=1|ForceTraceable=True\n")
                          .Gimmicks!.Sections.Single();

            Assert.That(section.ForceFlashlight && section.Gradual, Is.True);
            Assert.That(section.FlashlightSize, Is.EqualTo(1.6f));
            Assert.That(section.HideApproachCircles && section.ForceTraceable, Is.True);
        }

        [TestCase("0")]
        [TestCase("-50")]
        [TestCase("NaN")]
        [TestCase("Infinity")]
        public void TestIgnoreInvalidRadius(string radius)
        {
            var section = decode($"[BeatmapSectionGimmicks]\n0,0,-1,ForceFlashlight=True|FlashlightRadius={radius}\n").Gimmicks!.Sections.Single();
            Assert.That(section.FlashlightSize, Is.NaN);
        }

        [Test]
        public void TestDisabledOverridesAndSpacers()
        {
            var sections = decode("[BeatmapSectionGimmicks]\n"
                                  + "1,0,10740.38\n2,10740.38,20334.34,\n3,0,-1,Unknown=1|ForceHidden=False|SectionName=  \n"
                                  + "4,0,-1,SectionName=Title only|EnableDifficultyOverrides=False|SectionCircleSize=8|EnableGradualDifficultyChange=True"
                                  + "|KeepDifficultyOverridesAfterSection=True|FlashlightRadius=200|EnableHPGimmick=False|HP300=-0.05|Max100s=2|EnableCountLimits=0\n")
                           .Gimmicks!.Sections;

            var named = sections.Single();
            Assert.That(named.Name, Is.EqualTo("Title only"));
            Assert.That(named.ChangesDifficulty || named.Gradual || named.KeepDifficulty, Is.False);
            Assert.That(named.FlashlightSize, Is.NaN);
            Assert.That(named.HasHealthRules, Is.False);
            Assert.That(named.Max100s.Value, Is.Null);
        }

        [Test]
        public void TestIgnoreMalformedLines()
        {
            var beatmap = decode("[BeatmapSectionGimmicks]\n"
                                 + "x,0,-1,ForceHidden=True\n0,NaN,20,ForceHidden=True\n1,0,Infinity,ForceHidden=True\n"
                                 + "2,9999999999,-1,ForceHidden=True\n3,0,-9999999999,ForceHidden=True\n"
                                 + "4,0,-1,EnableDifficultyOverrides=1|SectionCircleSize=NaN|SectionApproachRate=Infinity\n"
                                 + "[BeatmapHitObjectGimmicks]\nNaN,1,ForceHidden=True\n1000,x,ForceHidden=True\n1000,1\n"
                                 + "1000,1,Unknown|=True|ForceHidden=0|EnableDifficultyOverrides=1|SectionCircleSize=Infinity\n");

            Assert.That(beatmap.Gimmicks, Is.Null);
            Assert.That(beatmap.HitObjects.Single().Gimmick, Is.Null);
            Assert.That(encode(beatmap), Does.Not.Contain("Gimmicks]"));
        }

        [Test]
        public void TestKatagiriObjectOverrides()
        {
            var gimmick = decode("[BeatmapHitObjectGimmicks]\n"
                                 + "1000,1,SectionCircleSize=-2.5|SectionApproachRate=11|SectionOverallDifficulty=-4|EnableDifficultyOverrides=True"
                                 + "|ForceNoApproachCircle=1|ForceHidden=true|Unknown=True\n").HitObjects.Single().Gimmick;

            Assert.That(gimmick.HideApproachCircle && gimmick.ForceHidden, Is.True);
            Assert.That(gimmick.CircleSize, Is.EqualTo(-2.5f));
            Assert.That(gimmick.ApproachRate, Is.EqualTo(11f));
            Assert.That(gimmick.OverallDifficulty, Is.EqualTo(-4f));
        }

        [Test]
        public void TestSeURaStackedObjects()
        {
            var objects = decode("[BeatmapHitObjectGimmicks]\n"
                                 + "1000,1,ForceHidden=True\n1000,1,IsFakeNote=True\n1000,1,ForceNoApproachCircle=True\n"
                                 + "2000,2,IsFakeNote=1|FakePunishMode=Miss\n2000,2,ForceHidden=True\n"
                                 + "2000,2,ForceNoApproachCircle=True\n",
                                 "100,100,1000,1,0\n200,100,1000,1,0\n300,100,1000,1,0\n"
                                 + "100,100,2000,1,0\n200,100,2000,5,0\n").HitObjects;

            Assert.That(objects, Has.Count.EqualTo(5));
            Assert.That(objects[0].Gimmick.ToLegacyString(0), Is.EqualTo("O,0,HD"));
            Assert.That(objects[1].Gimmick.ToLegacyString(1), Is.EqualTo("O,1,Fake"));
            Assert.That(objects[2].Gimmick.ToLegacyString(2), Is.EqualTo("O,2,NoApproach"));
            Assert.That(objects[3].Gimmick.ToLegacyString(3), Is.EqualTo("O,3,HD"));
            Assert.That(objects[4].Gimmick.ToLegacyString(4), Is.EqualTo("O,4,Decoy"));
        }

        [Test]
        public void TestComboIndexIncludesPreviousGroupsAndIgnoresColourOffsets()
        {
            var objects = decode("[BeatmapHitObjectGimmicks]\n3000,3,ForceHidden=1\n",
                                 "256,192,1000,1,0\n256,192,2000,21,0\n256,192,3000,1,0\n256,192,3000,5,0\n").HitObjects;

            Assert.That(objects[2].Gimmick, Is.Null);
            Assert.That(objects[3].Gimmick.ForceHidden, Is.True);
        }

        [Test]
        public void TestFakePunishmentOnlyAppliesToCircles()
        {
            var objects = decode("[BeatmapHitObjectGimmicks]\n"
                                 + "1000,1,FakePunishMode=mIsS|IsFakeNote=True\n2000,1,IsFakeNote=True|FakePunishMode=Miss\n"
                                 + "3000,1,IsFakeNote=1\n4000,1,IsFakeNote=True|FakePunishMode=Miss\n",
                                 "256,192,1000,1,0\n256,192,2000,2,0,L|356:192,1,100\n"
                                 + "256,192,3000,2,0,L|356:192,1,100\n256,192,4000,8,0,4500\n").HitObjects;

            Assert.That(objects, Has.Count.EqualTo(4));
            Assert.That(objects[0], Is.Not.InstanceOf<IHasDuration>());
            Assert.That(objects[0].Gimmick.IsDecoy, Is.True);
            Assert.That(objects[0].Gimmick.IsFakeNote, Is.False);

            foreach (var obj in objects.Skip(1))
            {
                Assert.That(obj, Is.InstanceOf<IHasDuration>());
                Assert.That(obj.Gimmick.IsFakeNote, Is.True);
                Assert.That(obj.Gimmick.IsDecoy, Is.False);
            }
        }

        [Test]
        public void TestAutoHitAloneLeavesRealNotesPlayable()
        {
            var objects = decode("[BeatmapHitObjectGimmicks]\n"
                                 + "1000,1,FakeAutoHitOnApproachClose=True|FakePunishMode=Miss|SectionCircleSize=-3\n"
                                 + "2000,1,ForceHidden=True|FakeAutoHitOnApproachClose=True|IsFakeNote=False|FakePunishMode=Miss\n",
                                 "256,192,1000,1,0\n256,192,2000,1,0\n").HitObjects;

            Assert.That(objects[0].Gimmick, Is.Null);
            Assert.That(objects[1].Gimmick.ForceHidden, Is.True);
            Assert.That(objects[1].Gimmick.IsFakeNote || objects[1].Gimmick.IsDecoy, Is.False);
        }

        [Test]
        public void TestFakeAutoHitDropsPunishmentAndMapsHitsounds()
        {
            var beatmap = decode("[BeatmapHitObjectGimmicks]\n"
                                 + "1000,1,IsFakeNote=True|FakePunishMode=Miss|FakePlayHitsound=True|FakeAutoHitOnApproachClose=True|FakeAutoHitPlayHitsound=True\n"
                                 + "2000,1,IsFakeNote=True|FakeAutoHitOnApproachClose=True|FakeAutoHitPlayHitsound=False\n"
                                 + "3000,1,IsFakeNote=True|FakePlayHitsound=False\n"
                                 + "4000,1,IsFakeNote=True|FakePlayHitsound=False|FakeAutoHitPlayHitsound=True\n"
                                 + "5000,1,IsFakeNote=True|FakePunishMode=Miss\n",
                                 "256,192,1000,1,0\n256,192,2000,1,0\n256,192,3000,1,0\n256,192,4000,1,0\n256,192,5000,1,0\n");

            var objects = beatmap.HitObjects;
            Assert.That(objects[0].Gimmick, Is.Not.Null);
            Assert.That(objects[0].Gimmick.IsFakeNote, Is.True);
            Assert.That(objects[0].Gimmick.IsDecoy, Is.False);
            Assert.That(objects[0].Gimmick.PlayFakeHitsounds, Is.True);
            Assert.That(objects[0].Gimmick.ToLegacyString(0), Is.EqualTo("O,0,Fake"));

            Assert.That(objects[1].Gimmick.IsFakeNote, Is.True);
            Assert.That(objects[1].Gimmick.PlayFakeHitsounds, Is.False);
            Assert.That(objects[1].Gimmick.ToLegacyString(1), Is.EqualTo("O,1,Fake|FakeHitsounds=0"));

            Assert.That(objects[2].Gimmick.IsFakeNote, Is.True);
            Assert.That(objects[2].Gimmick.PlayFakeHitsounds, Is.False);

            Assert.That(objects[3].Gimmick.IsFakeNote, Is.True);
            Assert.That(objects[3].Gimmick.PlayFakeHitsounds, Is.True);

            Assert.That(objects[4].Gimmick.IsDecoy, Is.True);
            Assert.That(objects[4].Gimmick.IsFakeNote, Is.False);

            var roundTripped = decodeText(encode(beatmap)).HitObjects;
            Assert.That(roundTripped[0].Gimmick.PlayFakeHitsounds, Is.True);
            Assert.That(roundTripped[1].Gimmick.PlayFakeHitsounds, Is.False);
        }

        [Test]
        public void TestTimeToleranceAndClosestMatch()
        {
            var objects = decode("[BeatmapHitObjectGimmicks]\n"
                                 + "999,1,ForceHidden=True\n2001,1,ForceHidden=True\n3001.01,1,ForceHidden=True\n4001,1,ForceHidden=True\n",
                                 "256,192,1000,1,0\n256,192,2000,1,0\n256,192,3000,1,0\n256,192,4000,1,0\n256,192,4001,1,0\n").HitObjects;

            Assert.That(objects.Select(o => o.Gimmick != null), Is.EqualTo(new[] { true, true, false, false, true }));
        }

        [Test]
        public void TestEncodeAsNativeGimmicks()
        {
            var beatmap = decode("[BeatmapSectionGimmicks]\n"
                                 + "2,500,2500,ForceHidden=True|KeepDifficultyOverridesAfterSection=True|SectionApproachRate=9|EnableDifficultyOverrides=1\n"
                                 + "[BeatmapHitObjectGimmicks]\n1000,1,ForceHidden=True|IsFakeNote=True\n");
            string encoded = encode(beatmap);

            Assert.That(encoded, Does.Not.Contain("[BeatmapSectionGimmicks]").And.Not.Contain("[BeatmapHitObjectGimmicks]"));
            Assert.That(encoded, Does.Contain("[Gimmicks]").And.Contain("2,500,2500,HD|AR=9|KeepDiff").And.Contain("O,0,HD|Fake"));

            var decoded = decodeText(encoded);
            Assert.That(decoded.Gimmicks!.Sections.Single().ToLegacyString(), Is.EqualTo(beatmap.Gimmicks!.Sections.Single().ToLegacyString()));
            Assert.That(decoded.HitObjects.Single().Gimmick.ToLegacyString(0), Is.EqualTo(beatmap.HitObjects.Single().Gimmick.ToLegacyString(0)));
        }

        [Test]
        public void TestNativeGimmicksKeepNativeUnitsAndObjectIndices()
        {
            var beatmap = decode("[Gimmicks]\n1,0,-1,HD|HP300=-0.05|HPMiss=0.7\nO,1,NoApproach|Key=Right|CS=5\n",
                                 "256,192,1000,1,0\n128,192,1000,1,0\n");

            var section = beatmap.Gimmicks!.Sections.Single();
            Assert.That(section.ForceHidden, Is.True);
            Assert.That(section.HP300, Is.EqualTo(-0.05f));
            Assert.That(section.HPMiss, Is.EqualTo(0.7f));
            Assert.That(beatmap.HitObjects[0].Gimmick, Is.Null);
            Assert.That(beatmap.HitObjects[1].Gimmick.ToLegacyString(1), Is.EqualTo("O,1,NoApproach|Key=Right|CS=5"));
        }

        private static Beatmap decode(string gimmicks, string objects = "256,192,1000,1,0\n")
            => decodeText("osu file format v14\n\n[General]\nMode: 0\n\n[TimingPoints]\n0,500,4,2,0,100,1,0\n\n[HitObjects]\n" + objects + "\n" + gimmicks);

        private static Beatmap decodeText(string text)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
            using var reader = new LineBufferedReader(stream);
            return Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
        }

        private static string encode(IBeatmap beatmap)
        {
            using var writer = new StringWriter();
            new LegacyBeatmapEncoder(beatmap, null, null).Encode(writer);
            return writer.ToString();
        }
    }
}
