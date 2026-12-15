//Created for Patchsu. Not affiliated with ppy Pty Ltd

#nullable disable

using osu.Framework.Graphics;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Edit;

namespace osu.Game.Screens.Edit.Compose
{
    public partial class ComposeScreen
    {
        // Patchsu (0012): allow subclassing by GimmicksScreen.
        protected ComposeScreen(EditorScreenMode type)
            : base(type)
        {
        }

        protected Ruleset Ruleset => ruleset;
        protected HitObjectComposer Composer => composer;

        protected virtual HitObjectComposer CreateHitObjectComposer(Ruleset ruleset) => ruleset?.CreateHitObjectComposer();

        protected Drawable WrapSkinnableContent(Drawable content) => wrapSkinnableContent(content);
    }
}
