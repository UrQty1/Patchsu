//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;

namespace osu.Game.Screens.Edit
{
    public partial class Editor
    {
        private bool selectGimmicksMode()
        {
            screenSwitcher.SelectItem(EditorScreenMode.Gimmicks);
            return true;
        }

        private static EditorScreen createAdditionalScreen(EditorScreenMode mode) => mode switch
        {
            EditorScreenMode.Gimmicks => new Gimmicks.GimmicksScreen(),
            _ => throw new InvalidOperationException("Editor menu bar switched to an unsupported mode"),
        };

        private void updateSamplesAfterScreenChange(EditorScreen? lastScreen)
        {
            if (lastScreen != currentScreen)
                samplePlaybackDisabled.Value = true;

            updateSampleDisabledState();
        }
    }
}
