//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Graphics.Carousel;
using osu.Game.Overlays;
using osu.Game.Screens.Select;
using osu.Game.Tests.Beatmaps.IO;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Tests.Visual.SongSelect
{
    /// <summary>
    /// Patchsu (0012): carousel beatmap panels show stars above and below the ruleset icon on maps with gimmicks.
    /// </summary>
    [HeadlessTest]
    public partial class TestScenePanelBeatmapGimmick : OsuTestScene
    {
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Aquamarine);

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        private BeatmapSetInfo importedSet = null!;

        [BackgroundDependencyLoader]
        private void load(OsuGameBase osu)
        {
            importedSet = BeatmapImportHelper.LoadQuickOszIntoOsu(osu).GetResultSafely();
        }

        [Test]
        public void TestStreamScannerFormats()
        {
            Assert.That(scan("osu file format v14\n[HitObjects]\n256,192,1000,1,0,0:0:0:0:\n"), Is.False);
            Assert.That(scan("osu file format v14\n[Gimmicks]\n// comment only\n\n[HitObjects]\n"), Is.False);
            Assert.That(scan("osu file format v14\n[Gimmicks]\n1,0,-1,HD\n"), Is.True);
            Assert.That(scan("osu file format v14\n[Gimmicks]\nO,0,Decoy\n"), Is.True);
            Assert.That(scan("osu file format v14\n[BeatmapSectionGimmicks]\n1,0,-1,ForceHidden=True\n"), Is.True);
            Assert.That(scan("osu file format v14\n[BeatmapSectionGimmicks]\n1,0,-1,ForceHidden=False\n"), Is.False);
            Assert.That(scan("osu file format v14\n[BeatmapHitObjectGimmicks]\n1000,1,ForceHidden=True\n"), Is.True);
            Assert.That(scan("osu file format v14\n[BeatmapHitObjectGimmicks]\n1000,1,ForceHidden=False\n"), Is.False);

            static bool scan(string content)
            {
                using var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
                return BeatmapGimmickCache.HasGimmicksInStream(ms);
            }
        }

        [Test]
        public void TestPanelBeatmapAndStandaloneStars()
        {
            BeatmapInfo plainBeatmap = null!;
            BeatmapInfo sectionGimmickBeatmap = null!;
            BeatmapInfo objectGimmickBeatmap = null!;

            PanelBeatmap plainPanel = null!;
            PanelBeatmap gimmickPanel = null!;
            PanelBeatmap objectGimmickPanel = null!;
            PanelBeatmapStandalone plainStandalone = null!;
            PanelBeatmapStandalone gimmickStandalone = null!;

            AddStep("create plain and gimmick difficulties", () =>
            {
                var osuMaps = importedSet.Beatmaps.Where(b => b.Ruleset.OnlineID == 0).ToList();
                var baseWorking = beatmapManager.GetWorkingBeatmap(osuMaps[0]);

                plainBeatmap = baseWorking.BeatmapInfo;

                var sectionCopy = beatmapManager.CopyExistingDifficulty(importedSet, baseWorking);
                var gimmicks = new BeatmapGimmicks();
                gimmicks.Add(new GimmickSection { StartTime = 0, EndTime = -1, ForceHidden = true });
                sectionCopy.Beatmap.Gimmicks = gimmicks;
                beatmapManager.Save(sectionCopy.BeatmapInfo, sectionCopy.Beatmap);
                sectionGimmickBeatmap = sectionCopy.BeatmapInfo;

                var objectCopy = beatmapManager.CopyExistingDifficulty(importedSet, baseWorking);
                objectCopy.Beatmap.HitObjects[0].Gimmick = new HitObjectGimmick { HideApproachCircle = true };
                beatmapManager.Save(objectCopy.BeatmapInfo, objectCopy.Beatmap);
                objectGimmickBeatmap = objectCopy.BeatmapInfo;

                Child = new FillFlowContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Width = 500,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 8),
                    Children = new Drawable[]
                    {
                        plainPanel = new PanelBeatmap { Item = new CarouselItem(new GroupedBeatmap(null, plainBeatmap)) },
                        gimmickPanel = new PanelBeatmap { Item = new CarouselItem(new GroupedBeatmap(null, sectionGimmickBeatmap)) },
                        objectGimmickPanel = new PanelBeatmap { Item = new CarouselItem(new GroupedBeatmap(null, objectGimmickBeatmap)) },
                        plainStandalone = new PanelBeatmapStandalone { Item = new CarouselItem(new GroupedBeatmap(null, plainBeatmap)) },
                        gimmickStandalone = new PanelBeatmapStandalone { Item = new CarouselItem(new GroupedBeatmap(null, sectionGimmickBeatmap)) },
                    }
                };
            });

            AddUntilStep("gimmick panels show stars", () =>
                getIcon(gimmickPanel).HasGimmicks
                && getIcon(objectGimmickPanel).HasGimmicks
                && getIcon(gimmickStandalone).HasGimmicks);

            AddAssert("plain panels hide stars", () =>
                !getIcon(plainPanel).HasGimmicks
                && !getIcon(plainStandalone).HasGimmicks
                && getStars(plainPanel).All(s => s.Alpha == 0)
                && getStars(plainStandalone).All(s => s.Alpha == 0));

            AddAssert("gimmick panels show two stars around ruleset icon", () =>
            {
                var icon = getIcon(gimmickPanel);
                var stars = getStars(gimmickPanel);
                var rulesetBounds = icon.DifficultyIcon.ScreenSpaceDrawQuad.AABBFloat;
                var topBounds = stars[0].ScreenSpaceDrawQuad.AABBFloat;
                var bottomBounds = stars[1].ScreenSpaceDrawQuad.AABBFloat;

                return stars.Length == 2
                       && stars.All(s => s.Alpha == 1)
                       && topBounds.Bottom < rulesetBounds.Top
                       && bottomBounds.Top > rulesetBounds.Bottom;
            });

            AddAssert("bump width unchanged between plain and gimmick panels", () =>
                getIcon(gimmickPanel).DrawWidth, () => Is.EqualTo(getIcon(plainPanel).DrawWidth).Within(0.01f));

            AddAssert("standalone bump width unchanged", () =>
                getIcon(gimmickStandalone).DrawWidth, () => Is.EqualTo(getIcon(plainStandalone).DrawWidth).Within(0.01f));

            AddStep("recycle gimmick panel to plain beatmap", () =>
            {
                gimmickPanel.Item = new CarouselItem(new GroupedBeatmap(null, plainBeatmap));
            });

            AddAssert("recycled panel immediately hides stars", () => !getIcon(gimmickPanel).HasGimmicks);

            AddStep("recycle panel back to gimmick beatmap", () =>
            {
                gimmickPanel.Item = new CarouselItem(new GroupedBeatmap(null, sectionGimmickBeatmap));
            });

            AddAssert("cached gimmick beatmap immediately restores stars", () => getIcon(gimmickPanel).HasGimmicks);

            AddStep("remove gimmicks and re-save", () =>
            {
                var working = beatmapManager.GetWorkingBeatmap(sectionGimmickBeatmap);
                working.Beatmap.Gimmicks = null;
                beatmapManager.Save(working.BeatmapInfo, working.Beatmap);
                gimmickPanel.Item = new CarouselItem(new GroupedBeatmap(null, working.BeatmapInfo));
            });

            AddUntilStep("stars hide after removing gimmicks", () => !getIcon(gimmickPanel).HasGimmicks);
        }

        private static PanelGimmickIcon getIcon(Drawable panel) => panel.ChildrenOfType<PanelGimmickIcon>().Single();

        private static SpriteIcon[] getStars(Drawable panel)
            => getIcon(panel).Children.OfType<SpriteIcon>().ToArray();
    }
}
