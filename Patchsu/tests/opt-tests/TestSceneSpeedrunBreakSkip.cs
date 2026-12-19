//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Timing;
using osu.Game.LocalProfiles;
using osu.Game.Patchsu;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Play;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Gameplay
{
    public partial class TestSceneSpeedrunBreakSkip : PlayerTestScene
    {
        private LocalProfileManager manager => Dependencies.Get<LocalProfileManager>();

        protected override bool HasCustomSteps => true;

        protected override Ruleset CreatePlayerRuleset() => new OsuRuleset();

        protected override IBeatmap CreateBeatmap(RulesetInfo ruleset) => new Beatmap
        {
            BeatmapInfo = { Ruleset = ruleset },
            HitObjects =
            {
                new HitCircle { StartTime = 1000, Position = new Vector2(256, 192) },
                new HitCircle { StartTime = 21000, Position = new Vector2(256, 192) },
            },
            Breaks = { new BreakPeriod(2000, 20000) },
        };

        [TestCase(false)]
        [TestCase(true)]
        public void TestOnlyConfirmedSkipCounts(bool doubleTime)
        {
            LocalProfile run = null!;
            double before = 0;
            double rtaBefore = 0;
            double expected = 0;

            AddStep("start speedrun", () =>
            {
                LocalInterfaceSettings.GetSkipBreaks().Value = true;
                LocalInterfaceSettings.GetDoublePressBreakSkip().Value = true;
                run = manager.CreateSpeedrunProfile(new LocalSpeedrun { TargetPP = 1000 });
                manager.Switch(run.Id);
            });
            AddUntilStep("timer running", () => manager.IsSpeedrunRunning(run.Id));
            AddStep("start play", () => LoadPlayer(doubleTime ? new Mod[] { new OsuModDoubleTime() } : System.Array.Empty<Mod>()));
            AddUntilStep("break skip shown", () => Player.IsLoaded && Player.IsBreakTime.Value
                                                                 && Player.ChildrenOfType<SkipOverlay>().Any(o => o.IsAlive && o.IsButtonVisible));
            AddStep("arm skip", () =>
            {
                before = manager.RunningSpeedrunSeconds;
                InputManager.Key(Key.Space);
            });
            AddAssert("no jump on first press", () => manager.RunningSpeedrunSeconds - before, () => Is.LessThan(1));
            AddStep("confirm skip", () =>
            {
                var clock = Player.GameplayClockContainer;
                rtaBefore = manager.RunningSpeedrunRtaSeconds;
                expected = manager.RunningSpeedrunSeconds + (20000 - BreakOverlay.BREAK_FADE_DURATION - 3000 - clock.CurrentTime) / (doubleTime ? 1500 : 1000);
                InputManager.Key(Key.Space);
            });
            AddUntilStep("clock skipped", () => Player.GameplayClockContainer.CurrentTime > 15000);
            AddAssert("only skipped real seconds added to IGT", () => manager.RunningSpeedrunSeconds, () => Is.EqualTo(expected).Within(0.5));
            AddAssert("RTA unaffected by break skip", () => manager.RunningSpeedrunRtaSeconds - rtaBefore, () => Is.LessThan(2));
            AddStep("switch away", () => manager.Switch(null));
            AddAssert("IGT jump saved", () => manager.Store.GetSpeedrun(run.Id)!.Seconds, () => Is.EqualTo(expected).Within(1));
        }
    }
}
