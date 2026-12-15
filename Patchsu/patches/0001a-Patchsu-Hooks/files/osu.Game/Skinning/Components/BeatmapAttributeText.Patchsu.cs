//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Game.Beatmaps;
using osu.Game.Screens.Play;

namespace osu.Game.Skinning.Components
{
    public partial class BeatmapAttributeText
    {
        [Resolved]
        private GameplayState? gameplayState { get; set; }

        private bool tryBindGameplayDifficulty()
        {
            if (gameplayState == null)
                return false;

            var cts = difficultyCancellationSource = new CancellationTokenSource();

            difficultyCache.GetDifficultyAsync(beatmap.Value.BeatmapInfo, gameplayState.Ruleset.RulesetInfo, gameplayState.Mods, cts.Token)
                           .ContinueWith(task => Schedule(() =>
                           {
                               if (!cts.IsCancellationRequested && task.IsCompletedSuccessfully && task.GetResultSafely() is StarDifficulty difficulty)
                               {
                                   starDifficulty = difficulty;
                                   updateText();
                               }
                           }), CancellationToken.None);

            return true;
        }
    }
}
