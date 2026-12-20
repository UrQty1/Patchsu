//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Overlays.Notifications;
using osu.Game.Practice;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Select;
using osu.Game.Tests.Resources;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Navigation
{
    public partial class TestScenePracticeSaveNotification : OsuGameTestScene
    {
        private const int sample_rate = 8000;

        private BeatmapInfo original = null!;
        private DecodedPcmAudio pcm = null!;

        public override void SetUpSteps()
        {
            base.SetUpSteps();

            AddStep("import beatmap and prepare audio", () =>
            {
                Game.BeatmapManager.Import(TestResources.GetTestBeatmapForImport()).WaitSafely();

                var set = Game.BeatmapManager.GetAllUsableBeatmapSets().First(s => s.Beatmaps.Any(b => b.DifficultyName == @"Insane"));
                original = set.Beatmaps.First(b => b.DifficultyName == @"Insane" && b.Ruleset.OnlineID == 0);

                var working = Game.BeatmapManager.GetWorkingBeatmap(original);
                double lengthMs = working.Beatmap.HitObjects.Max(h => h.GetEndTime()) + 5000;
                pcm = new DecodedPcmAudio(new short[(int)(lengthMs / 1000 * sample_rate)], sample_rate, 1);
            });
        }

        private OsuModPractice createPracticeMod(int firstObject, int lastObject, int loops)
        {
            var objects = Game.BeatmapManager.GetWorkingBeatmap(original).Beatmap.HitObjects;
            var mod = new OsuModPractice
            {
                TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
            };
            mod.BeatmapMD5.Value = original.MD5Hash;
            mod.SetParts(new List<ModPractice.PracticePart>
            {
                new ModPractice.PracticePart(objects[firstObject].StartTime - 10, objects[lastObject].StartTime - 10, loops),
            });
            return mod;
        }

        private void openPracticeOnOriginal(Func<OsuModPractice> createMod)
        {
            AddStep("present original beatmap", () => Game.PresentBeatmap(original.BeatmapSet!, b => b.ID == original.ID));
            AddUntilStep("wait for song select on original", () =>
                Game.ScreenStack.CurrentScreen is SoloSongSelect songSelect
                && songSelect.CarouselItemsPresented
                && Game.Beatmap.Value.BeatmapInfo.ID == original.ID);

            AddStep("open practice setup overlay", () =>
                ((SoloSongSelect)Game.ScreenStack.CurrentScreen).Practice(original, createMod()));

            AddUntilStep("practice setup overlay visible", () =>
                (Game.ScreenStack.CurrentScreen as Drawable)?.ChildrenOfType<PracticeSetupOverlay>().SingleOrDefault()?.State.Value == Visibility.Visible);
        }

        private PracticeSetupOverlay currentPracticeOverlay()
            => ((Drawable)Game.ScreenStack.CurrentScreen).ChildrenOfType<PracticeSetupOverlay>().Single();

        private SimpleNotification? findNotificationContaining(string text)
            => Game.Notifications.ChildrenOfType<SimpleNotification>()
                   .LastOrDefault(n => !n.WasClosed && n.Text.ToString().Contains(text, StringComparison.Ordinal));

        [Test]
        public void TestClickCreatedNotificationNavigatesAndClosesOverlay()
        {
            Task saveTask = Task.CompletedTask;
            SimpleNotification? createdNotification = null;

            openPracticeOnOriginal(() => createPracticeMod(10, 40, 3));

            AddStep("save practice difficulty", () => saveTask = currentPracticeOverlay().SaveAsBeatmapForTest(@"saved-one", pcm));
            AddUntilStep("save finished", () => saveTask.IsCompleted);
            AddUntilStep("completion notification posted", () =>
            {
                createdNotification = findNotificationContaining(@"saved-one");
                return createdNotification is ProgressCompletionNotification;
            });

            AddAssert("notification prompts click to view", () =>
                createdNotification!.Text.ToString().EndsWith(@" Click to view.", StringComparison.Ordinal));

            AddUntilStep("notification toast visible", () =>
                createdNotification!.IsPresent && createdNotification.Alpha > 0.9f && createdNotification.ScreenSpaceDrawQuad.Width > 0);

            AddStep("click completion notification", () =>
            {
                InputManager.MoveMouseTo(createdNotification!);
                InputManager.Click(MouseButton.Left);
            });

            AddUntilStep("practice overlay hidden", () => currentPracticeOverlay().State.Value == Visibility.Hidden);
            AddUntilStep("navigated to saved difficulty", () => Game.Beatmap.Value.BeatmapInfo.DifficultyName, () => Is.EqualTo(@"saved-one"));
            AddAssert("notification closed", () => createdNotification!.WasClosed, () => Is.True);
        }

        [Test]
        public void TestEarlierNotificationSurvivesLaterSavesAndDuplicateNotificationNavigates()
        {
            Task firstTask = Task.CompletedTask;
            Task secondTask = Task.CompletedTask;
            Task duplicateTask = Task.CompletedTask;
            SimpleNotification? firstNotification = null;
            SimpleNotification? secondNotification = null;
            SimpleNotification? duplicateNotification = null;

            openPracticeOnOriginal(() => createPracticeMod(10, 40, 3));

            AddStep("save first difficulty", () => firstTask = currentPracticeOverlay().SaveAsBeatmapForTest(@"first-diff", pcm));
            AddUntilStep("first save finished", () => firstTask.IsCompleted);
            AddUntilStep("first completion notification posted", () =>
            {
                firstNotification = findNotificationContaining(@"first-diff");
                return firstNotification is ProgressCompletionNotification;
            });

            // Reopen with a different loop count so a second difficulty is appended to the same [Practice] set (changing its set hash).
            openPracticeOnOriginal(() => createPracticeMod(10, 40, 4));

            AddStep("save second difficulty", () => secondTask = currentPracticeOverlay().SaveAsBeatmapForTest(@"second-diff", pcm));
            AddUntilStep("second save finished", () => secondTask.IsCompleted);
            AddUntilStep("second completion notification posted", () =>
            {
                secondNotification = findNotificationContaining(@"second-diff");
                return secondNotification is ProgressCompletionNotification;
            });

            AddStep("save duplicate of second difficulty", () => duplicateTask = currentPracticeOverlay().SaveAsBeatmapForTest(@"duplicate-ignored", pcm));
            AddUntilStep("duplicate check finished", () => duplicateTask.IsCompleted);
            AddUntilStep("duplicate notification posted", () =>
            {
                duplicateNotification = findNotificationContaining(@"already exists in");
                return duplicateNotification != null;
            });

            AddAssert("duplicate notification prompts click to view", () =>
                duplicateNotification!.Text.ToString().EndsWith(@" Click to view.", StringComparison.Ordinal));

            // Click the FIRST notification even though adding the second difficulty changed the practice set's hash.
            AddStep("click earlier first notification", () => firstNotification!.TriggerClick());
            AddUntilStep("navigated to first difficulty", () => Game.Beatmap.Value.BeatmapInfo.DifficultyName, () => Is.EqualTo(@"first-diff"));
            AddUntilStep("practice overlay hidden", () => currentPracticeOverlay().State.Value == Visibility.Hidden);

            // Click the duplicate notification to jump to the second difficulty.
            AddStep("click duplicate notification", () => duplicateNotification!.TriggerClick());
            AddUntilStep("navigated to second difficulty", () => Game.Beatmap.Value.BeatmapInfo.DifficultyName, () => Is.EqualTo(@"second-diff"));
            AddAssert("second notification still present until clicked", () => !secondNotification!.WasClosed);
        }

        [Test]
        public void TestClickNotificationFromMainMenuAndAfterDeletion()
        {
            Task saveTask = Task.CompletedTask;
            SimpleNotification? menuNotification = null;

            openPracticeOnOriginal(() => createPracticeMod(10, 40, 3));

            AddStep("save difficulty", () => saveTask = currentPracticeOverlay().SaveAsBeatmapForTest(@"from-menu", pcm));
            AddUntilStep("save finished", () => saveTask.IsCompleted);
            AddUntilStep("completion notification posted", () =>
            {
                menuNotification = findNotificationContaining(@"from-menu");
                return menuNotification is ProgressCompletionNotification;
            });

            AddStep("close overlay and return to main menu", () =>
            {
                if (Game.MusicController.IsPlaying)
                    Game.MusicController.TogglePause();

                currentPracticeOverlay().Hide();
                Game.ScreenStack.CurrentScreen.Exit();
            });
            AddUntilStep("at main menu", () => Game.ScreenStack.CurrentScreen is MainMenu);

            AddStep("click notification from main menu", () => menuNotification!.TriggerClick());
            AddUntilStep("opened song select on saved difficulty", () =>
                Game.ScreenStack.CurrentScreen is SoloSongSelect songSelect
                && songSelect.CarouselItemsPresented
                && Game.Beatmap.Value.BeatmapInfo.DifficultyName == @"from-menu");

            // Now save another difficulty, delete the practice set, and verify clicking the stale notification is safe.
            Task staleTask = Task.CompletedTask;
            SimpleNotification? staleNotification = null;

            openPracticeOnOriginal(() => createPracticeMod(10, 40, 5));

            AddStep("save second difficulty", () => staleTask = currentPracticeOverlay().SaveAsBeatmapForTest(@"deleted-diff", pcm));
            AddUntilStep("second save finished", () => staleTask.IsCompleted);
            AddUntilStep("second notification posted", () =>
            {
                staleNotification = findNotificationContaining(@"deleted-diff");
                return staleNotification is ProgressCompletionNotification;
            });

            AddStep("delete practice set", () =>
            {
                var practiceSets = Game.Realm.Run(r => r.All<BeatmapSetInfo>().Where(s => !s.DeletePending).AsEnumerable()
                    .Where(s => s.Beatmaps.Any(b => b.Metadata.Tags.Contains(PracticeBeatmapSaver.SET_TAG_PREFIX, StringComparison.OrdinalIgnoreCase)))
                    .Select(s => s.Detach()).ToList());
                Game.BeatmapManager.Delete(practiceSets, silent: true);
            });

            AddStep("click deleted difficulty notification", () => staleNotification!.TriggerClick());
            AddAssert("stale notification closed cleanly", () => staleNotification!.WasClosed, () => Is.True);
            AddAssert("practice overlay stayed visible", () => currentPracticeOverlay().State.Value, () => Is.EqualTo(Visibility.Visible));
        }
    }
}
