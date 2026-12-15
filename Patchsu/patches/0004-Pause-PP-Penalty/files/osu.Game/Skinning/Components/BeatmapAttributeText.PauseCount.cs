//Created for Patchsu. Not affiliated with ppy Pty Ltd

namespace osu.Game.Skinning.Components
{
    /// <summary>
    /// Patchsu: <see cref="BeatmapAttribute.PauseCount"/>, how many times the current play was paused (every pause, not only
    /// the ones that cost PP). Shows 0 outside gameplay.
    /// </summary>
    public partial class BeatmapAttributeText
    {
        private bool pauseCountShown;
        private int shownPauseCount;

        private int getPauseCount()
        {
            pauseCountShown = true;
            return shownPauseCount = gameplayState?.Score.ScoreInfo.Pauses.Count ?? 0;
        }

        protected override void Update()
        {
            base.Update();

            // Pauses aren't judgements, so check the count every frame (only once the attribute has been displayed).
            if (pauseCountShown && gameplayState != null && gameplayState.Score.ScoreInfo.Pauses.Count != shownPauseCount)
                updateText();
        }
    }
}
