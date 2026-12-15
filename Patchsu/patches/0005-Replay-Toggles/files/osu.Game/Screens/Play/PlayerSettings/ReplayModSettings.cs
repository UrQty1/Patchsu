//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Screens.Play.PlayerSettings
{
    /// <summary>
    /// Patchsu: switches the visual / audio effects of a replay's mods on and off.
    /// Only what you see and hear changes; the replay and its score are untouched.
    /// </summary>
    public partial class ReplayModSettings : PlayerSettingsGroup
    {
        private readonly IReadOnlyList<(Mod mod, BindableBool enabled)> toggles;

        /// <param name="toggles">Each mod with its on/off state (shared with the mod icons on screen).</param>
        public ReplayModSettings(IReadOnlyList<(Mod mod, BindableBool enabled)> toggles)
            : base("Mod effects")
        {
            this.toggles = toggles;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = toggles.Select(t => new PlayerCheckbox
            {
                LabelText = t.mod.Name,
                TooltipText = "Untick (or click the mod's icon) to watch without this mod's visual / audio effects. The replay and its score stay the same.",
                Current = t.enabled,
            }).ToArray();
        }
    }
}
