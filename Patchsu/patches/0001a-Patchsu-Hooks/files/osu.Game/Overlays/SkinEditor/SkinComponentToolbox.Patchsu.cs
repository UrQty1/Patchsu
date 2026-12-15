//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Localisation;
using osu.Game.Rulesets;
using osu.Game.Skinning;

namespace osu.Game.Overlays.SkinEditor
{
    public partial class SkinComponentToolbox
    {
        /// <summary>
        /// Patchsu: the <see cref="SkinComponentGroupAttribute"/> group listed here (null: the regular, ungrouped components).
        /// </summary>
        private readonly string? group;

        /// <summary>
        /// Patchsu: a toolbox with only the components of one <see cref="SkinComponentGroupAttribute"/> group, titled by the group.
        /// </summary>
        public SkinComponentToolbox(SkinnableContainer target, RulesetInfo? ruleset, string group)
            : base(ruleset == null ? group : LocalisableString.Interpolate($"{group} ({ruleset.Name})"))
        {
            this.target = target;
            this.ruleset = ruleset;
            this.group = group;
        }

        private void updateGroupVisibility()
        {
            // Patchsu: a group section with nothing placeable on this layer is hidden.
            if (group != null)
                Alpha = fill.Count > 0 ? 1 : 0;
        }
    }
}
