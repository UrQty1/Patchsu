//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Threading.Tasks;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Online;
using osu.Game.Rulesets;
using osu.Game.Scoring;

namespace osu.Game.LocalProfiles
{
    public partial class LocalProfileManager
    {
        /// <summary>
        /// Patch 4: shows on the toolbar how the active profile's PP and estimated rank changed when "Reduce PP for pauses"
        /// was turned on or off (the same animation as after a play), so the PP lost to pauses is visible.
        /// The setting must already be saved; <paramref name="penaltyBefore"/> is its old value.
        /// </summary>
        private void showPausePenaltyChange(bool penaltyBefore, RulesetInfo? ruleset)
        {
            var profile = Store.ActiveProfile;
            bool penaltyAfter = Store.Options.PausePenalty;

            if (profile == null || penaltyBefore == penaltyAfter || beatmapManager == null || ruleset == null || !ruleset.IsLegacyRuleset())
                return;

            ruleset = ruleset.Detach();

            Task.Run(async () =>
            {
                // The override flows into the statistics pass awaited right after it (and only there).
                LocalPausePenalty.Override.Value = penaltyBefore;
                var oldStatistics = await calculateUserStatistics(profile, ruleset).ConfigureAwait(false);

                LocalPausePenalty.Override.Value = penaltyAfter;
                var newStatistics = await calculateUserStatistics(profile, ruleset).ConfigureAwait(false);

                LocalPausePenalty.Override.Value = null;

                if (oldStatistics == null || newStatistics == null)
                    return;

                if (oldStatistics.PP == newStatistics.PP && oldStatistics.GlobalRank == newStatistics.GlobalRank)
                    return;

                Schedule(() =>
                {
                    if (activeProfile.Value?.Id == profile.Id)
                        latestStatisticsUpdate.Value = new ScoreBasedUserStatisticsUpdate(new ScoreInfo(), oldStatistics, newStatistics);
                });
            });
        }
    }
}
