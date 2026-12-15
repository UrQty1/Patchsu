//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Play;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests.Mods
{
    [TestFixture]
    public class OsuModRandomV2RetrySeedTest
    {
        [Test]
        public void TestKeptStateGivesSameMapWithoutTouchingSongSelectMod()
        {
            var songSelectMod = new OsuModRandomV2
            {
                SeparatePatterns = { Value = true },
                AutoRandomizeJumps = { Value = true },
                AutoRandomizeJumpsRange = { Value = "2-4" },
            };

            var firstPlay = (OsuModRandomV2)songSelectMod.DeepClone();
            var firstBeatmap = createBeatmap();
            firstPlay.ApplyToBeatmap(firstBeatmap);

            var retry = (OsuModRandomV2)songSelectMod.DeepClone();
            ((IRetrySeededMod)retry).KeepRetryStateFrom(firstPlay);
            var retryBeatmap = createBeatmap();
            retry.ApplyToBeatmap(retryBeatmap);

            Assert.That(retry.Seed.Value, Is.EqualTo(firstPlay.Seed.Value));
            Assert.That(retry.JumpPatterns.Value, Is.EqualTo(firstPlay.JumpPatterns.Value));
            Assert.That(retry.AutoRandomizeJumps.Value, Is.False);

            for (int i = 0; i < firstBeatmap.HitObjects.Count; i++)
                Assert.That(retryBeatmap.HitObjects[i].Position, Is.EqualTo(firstBeatmap.HitObjects[i].Position));

            Assert.That(songSelectMod.Seed.Value, Is.Null, "Song select keeps rolling a new seed on the next play.");
            Assert.That(songSelectMod.AutoRandomizeJumps.Value, Is.True);
        }

        private static OsuBeatmap createBeatmap()
        {
            var beatmap = new OsuBeatmap
            {
                BeatmapInfo = { Difficulty = new BeatmapDifficulty { CircleSize = 4f } },
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 400 });

            for (int i = 0; i < 16; i++)
            {
                beatmap.HitObjects.Add(new HitCircle
                {
                    StartTime = 1000 + i * 200,
                    Position = new Vector2(100 + (i % 4) * 90, 120 + (i / 4) * 50),
                });
            }

            return beatmap;
        }
    }

    [HeadlessTest]
    public partial class TestSceneRandomV2RetrySeed : ScreenTestScene
    {
        [Cached]
        private readonly LeaderboardManager leaderboardManager = new LeaderboardManager();

        private PlayerLoader loader = null!;
        private Player? previousPlayer;

        private Player? currentPlayer => loader.CurrentPlayer;

        public TestSceneRandomV2RetrySeed()
        {
            Add(leaderboardManager);
        }

        [Test]
        public void TestRetrySeeds()
        {
            int? seed = null;

            loadPlayer(new OsuModRandomV2());
            AddStep("store seed", () => seed = currentSeed());
            AddAssert("pause menu has retry same seed", () => currentPlayer!.ChildrenOfType<PauseOverlay>().Single().Buttons.Any(b => b.Text.ToString() == "Retry same seed"));

            restart("retry same seed", () => currentPlayer!.Restart(false, true));
            AddAssert("same seed", currentSeed, () => Is.EqualTo(seed));

            restart("early quick retry", () => currentPlayer!.Restart(true));
            AddAssert("new seed", currentSeed, () => Is.Not.EqualTo(seed));
            AddStep("store seed", () => seed = currentSeed());

            restart("early retry", () => currentPlayer!.Restart());
            AddAssert("new seed", currentSeed, () => Is.Not.EqualTo(seed));
            AddStep("store seed", () => seed = currentSeed());

            restart("late retry same seed", () =>
            {
                currentPlayer!.Seek(currentPlayer.GameplayState.Beatmap.HitObjects[0].StartTime + 15000);
                currentPlayer.Restart(false, true);
            });
            AddAssert("same seed", currentSeed, () => Is.EqualTo(seed));

            AddAssert("song select seed untouched", () => SelectedMods.Value.OfType<OsuModRandomV2>().Single().Seed.Value == null);
        }

        [Test]
        public void TestNoButtonWithoutSeededMod()
        {
            loadPlayer(new OsuModHidden());
            AddAssert("no retry same seed", () => currentPlayer!.ChildrenOfType<PauseOverlay>().Single().Buttons.All(b => b.Text.ToString() != "Retry same seed"));
        }

        private void loadPlayer(Mod mod)
        {
            AddStep("load player", () =>
            {
                Ruleset.Value = new OsuRuleset().RulesetInfo;
                Beatmap.Value = CreateWorkingBeatmap(Ruleset.Value);
                SelectedMods.Value = new[] { mod };
                previousPlayer = null;
                LoadScreen(loader = new PlayerLoader(() => new TestPlayer(true, false)));
            });
            waitForNewPlayer();
        }

        private void restart(string name, System.Action action)
        {
            AddStep(name, () =>
            {
                previousPlayer = currentPlayer;
                action();
            });
            waitForNewPlayer();
        }

        private void waitForNewPlayer()
        {
            AddUntilStep("wait for new player", () => currentPlayer != null && currentPlayer != previousPlayer && currentPlayer.IsCurrentScreen() && currentPlayer.IsLoaded);
        }

        private int? currentSeed() => currentPlayer!.GameplayState.Mods.OfType<OsuModRandomV2>().Single().Seed.Value;
    }
}
