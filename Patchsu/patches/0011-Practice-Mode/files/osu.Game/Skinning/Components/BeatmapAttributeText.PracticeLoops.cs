//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Allocation;
using osu.Game.Practice;
using osu.Game.Screens.Play;

namespace osu.Game.Skinning.Components
{
    /// <summary>
    /// Patchsu: live Practice mod loop counters (see <see cref="PracticeLoopTracker"/>). All show 0 without Practice.
    /// </summary>
    public partial class BeatmapAttributeText
    {
        [Resolved]
        private IGameplayClock? gameplayClock { get; set; }

        private bool practiceLoopsResolved;
        private PracticeLoopTracker? practiceLoops;

        private int getPracticeLoopValue(BeatmapAttribute attribute)
        {
            if (!practiceLoopsResolved)
                resolvePracticeLoops();

            if (practiceLoops == null)
                return 0;

            practiceLoops.Update(gameplayClock!.CurrentTime);

            switch (attribute)
            {
                case BeatmapAttribute.LoopsSectionDone:
                    return practiceLoops.SectionDone;

                case BeatmapAttribute.LoopsSectionAmount:
                    return practiceLoops.SectionAmount;

                case BeatmapAttribute.LoopsDone:
                    return practiceLoops.LoopsDone;

                default:
                    return practiceLoops.LoopsTotal;
            }
        }

        private void resolvePracticeLoops()
        {
            practiceLoopsResolved = true;

            if (gameplayClock == null)
                return;

            practiceLoops = PracticeLoopTracker.Create(gameplayState?.Mods);

            // Loops are time based, not judgement based, so poll the clock each frame and only rebuild the text when a number changes.
            if (practiceLoops != null)
                OnUpdate += _ => updatePracticeLoops();
        }

        private void updatePracticeLoops()
        {
            if (practiceLoops!.Update(gameplayClock!.CurrentTime))
                updateText();
        }
    }
}
