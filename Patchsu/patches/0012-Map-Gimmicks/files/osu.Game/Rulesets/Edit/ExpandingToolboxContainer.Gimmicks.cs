//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Graphics;
using osuTK;

namespace osu.Game.Rulesets.Edit
{
    public partial class ExpandingToolboxContainer
    {
        /// <summary>
        /// Patchsu (0012): a toolbox group that keeps one of its parts in place (instead of its top) while the toolbox expands or contracts,
        /// e.g. the hovered row of the Gimmicks tab's section list.
        /// </summary>
        public interface IHasScrollAnchor
        {
            /// <returns>The part of this group at <paramref name="screenSpacePosition"/> to keep in place, or null for the whole group.</returns>
            Drawable? GetScrollAnchor(Vector2 screenSpacePosition);
        }
    }
}
