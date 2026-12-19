//Created for Patchsu. Not affiliated with ppy Pty Ltd
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using osu.Framework.Threading;
using osu.Game.Rulesets;

namespace osu.Game.LocalProfiles
{
    public partial class LocalProfileManager
    {
        /// <summary>
        /// A running Speedrun profile's time is saved this often (and on switching away or closing the game), so a crash loses little.
        /// </summary>
        private const double speedrun_save_interval = 60_000;

        /// <summary>
        /// The Speedrun profile whose time is running (the active one, until its goal is reached), or null.
        /// </summary>
        private Guid? speedrunProfileId;

        private double speedrunSecondsBefore;
        private DateTimeOffset? speedrunStarted;
        private readonly Stopwatch speedrunStopwatch = new Stopwatch();
        private ScheduledDelegate? speedrunSaveLoop;

        /// <summary>
        /// A Speedrun profile's run ended: its id, final RTA and IGT in seconds and whether it failed (ended by hand). Raised on the update thread.
        /// </summary>
        public event Action<Guid, double, double, bool>? SpeedrunCompleted;

        public LocalProfile CreateSpeedrunProfile(LocalSpeedrun goal) => Store.CreateSpeedrunProfile(goal);

        public int GetSpeedrunProfileCount() => Store.GetSpeedrunProfileCount();

        /// <summary>
        /// Whether this profile's speedrun timer is running right now (cheap; the profile page asks every frame).
        /// </summary>
        public bool IsSpeedrunRunning(Guid id) => speedrunProfileId == id;

        /// <summary>
        /// The running speedrun's IGT (active profile time) so far, in seconds (only for the profile <see cref="IsSpeedrunRunning"/> is true for).
        /// </summary>
        public double RunningSpeedrunSeconds => speedrunSecondsBefore + speedrunStopwatch.Elapsed.TotalSeconds;

        /// <summary>
        /// The running speedrun's RTA (real elapsed time since start) so far, in seconds.
        /// </summary>
        public double RunningSpeedrunRtaSeconds => speedrunStarted is DateTimeOffset started
            ? Math.Max(0, (DateTimeOffset.Now - started).TotalSeconds)
            : RunningSpeedrunSeconds;

        /// <summary>
        /// Include the real time saved by skipping a break in IGT, even when a rate mod is active (RTA is unaffected).
        /// </summary>
        internal void CountSkippedBreak(double skippedMilliseconds, double rate)
        {
            if (speedrunProfileId != null && skippedMilliseconds > 0 && rate > 0)
                speedrunSecondsBefore += skippedMilliseconds / rate / 1000;
        }

        /// <summary>
        /// Starts or stops the speedrun IGT timer to follow the active profile. IGT counts only while a Speedrun profile is active; RTA runs continuously from start.
        /// </summary>
        private void updateSpeedrunTimer()
        {
            var profile = activeProfile.Value;
            Guid? id = profile?.Speedrun != null && !profile.Died ? profile.Id : null;

            if (id == speedrunProfileId)
                return;

            stopSpeedrunTimer();

            if (id is not Guid newId)
                return;

            var run = Store.GetSpeedrun(newId);

            if (run == null || run.Completed != null)
                return;

            speedrunProfileId = newId;
            speedrunSecondsBefore = run.Seconds;
            speedrunStarted = run.Started ?? profile?.Created;
            speedrunStopwatch.Restart();
            speedrunSaveLoop = Scheduler.AddDelayed(saveSpeedrunTime, speedrun_save_interval, true);
        }

        private void saveSpeedrunTime()
        {
            if (speedrunProfileId is Guid id)
                Store.SetSpeedrunTime(id, RunningSpeedrunSeconds, false);
        }

        private void stopSpeedrunTimer()
        {
            saveSpeedrunTime();
            resetSpeedrunTimer();
        }

        private void resetSpeedrunTimer()
        {
            speedrunSaveLoop?.Cancel();
            speedrunSaveLoop = null;
            speedrunStopwatch.Reset();
            speedrunStarted = null;
            speedrunProfileId = null;
        }

        /// <summary>
        /// A profile's PP total for a ruleset is known (after a play, a deleted score, or from the profile page): when it is the running
        /// Speedrun profile and its goal is reached, the run ends: the timers stop and a notification shows the RTA time. Any thread.
        /// </summary>
        public void CheckSpeedrunGoal(Guid profileId, RulesetInfo ruleset, double pp)
        {
            string rulesetName = ruleset.ShortName;

            Schedule(() =>
            {
                if (speedrunProfileId != profileId)
                    return;

                var run = Store.GetSpeedrun(profileId);

                if (run == null || run.Completed != null || run.Ruleset != rulesetName || !run.IsReachedBy(pp))
                    return;

                double igtSeconds = Math.Round(RunningSpeedrunSeconds, 2);
                double rtaSeconds = Math.Round(RunningSpeedrunRtaSeconds, 2);

                resetSpeedrunTimer();
                Store.SetSpeedrunTime(profileId, igtSeconds, true, rtaSeconds: rtaSeconds);
                SpeedrunCompleted?.Invoke(profileId, rtaSeconds, igtSeconds, false);

                PostNotification?.Invoke(new LocalSpeedrunCompletedNotification(rtaSeconds));
            });
        }

        /// <summary>
        /// Ends the running Speedrun profile's run before its goal is reached (its timer clicked on the profile page): the times are final
        /// and a notification says how much PP was still missing. Update thread.
        /// </summary>
        public void StopSpeedrun(Guid profileId)
        {
            if (speedrunProfileId != profileId)
                return;

            var run = Store.GetSpeedrun(profileId);
            var profile = Store.GetProfile(profileId);

            if (run == null || profile == null || run.Completed != null)
                return;

            double igtSeconds = Math.Round(RunningSpeedrunSeconds, 2);
            double rtaSeconds = Math.Round(RunningSpeedrunRtaSeconds, 2);

            resetSpeedrunTimer();
            Store.SetSpeedrunTime(profileId, igtSeconds, true, failed: true, rtaSeconds: rtaSeconds);
            SpeedrunCompleted?.Invoke(profileId, rtaSeconds, igtSeconds, true);

            // The PP total needs the profile's scores: calculated off the update thread, the notification follows.
            var ruleset = rulesetStore.GetRuleset(run.Ruleset);

            if (ruleset == null || run.GoalPP is not double goalPP)
            {
                PostNotification?.Invoke(LocalSpeedrunCompletedNotification.Failed(rtaSeconds, null));
                return;
            }

            Task.Run(async () =>
            {
                var statistics = await calculateUserStatistics(profile, ruleset).ConfigureAwait(false);
                double? ppShort = statistics?.PP is decimal pp ? Math.Max(0, goalPP - Math.Round((double)pp)) : null;

                Schedule(() => PostNotification?.Invoke(LocalSpeedrunCompletedNotification.Failed(rtaSeconds, ppShort)));
            });
        }
    }
}
