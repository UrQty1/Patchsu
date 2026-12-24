//Created for Patchsu. Not affiliated with ppy Pty Ltd

namespace osu.Game.Screens.Footer
{
    /// <summary>
    /// Patchsu: a screen whose footer keeps the left buttons it shares with the screen it is entered from (or returns to) in place,
    /// while the other buttons slide down out of / up into the footer.
    /// </summary>
    public interface IKeepsSharedFooterButtons
    {
    }

    /// <summary>
    /// Patchsu: opts a rightmost footer button out of <see cref="ScreenFooter"/>'s bottom-right corner click shortcut
    /// (so clicking empty space in the corner does not accidentally trigger destructive actions like "Reset to SS").
    /// </summary>
    public interface INoFooterCornerClick
    {
    }
}
