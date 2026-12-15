//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Game.Rulesets.Mods;
using osu.Game.Utils;

namespace osu.Game.Patchsu
{
    /// <summary>
    /// Patchsu (patch 8): binds user-allowed incompatible mod combinations when <see cref="OsuGameBase"/> loads.
    /// </summary>
    public sealed class ModCompatibilityGameModule : IPatchsuGameModule
    {
        public int Order => 8;

        private readonly List<Bindable<bool>> settings = new List<Bindable<bool>>();
        private Bindable<IReadOnlyList<Mod>>? selectedMods;

        public void OnGameLoaded(OsuGameBase game, DependencyContainer dependencies)
        {
            selectedMods = dependencies.Get<Bindable<IReadOnlyList<Mod>>>();

            foreach (var compatibilityOverride in ModCompatibilityOverrides.All)
            {
                var setting = compatibilityOverride.GetSetting();
                settings.Add(setting);
                compatibilityOverride.Enabled = setting.Value;
                setting.BindValueChanged(e => onModCompatibilityChanged(compatibilityOverride, e.NewValue));
            }
        }

        private void onModCompatibilityChanged(ModCompatibilityOverride compatibilityOverride, bool enabled)
        {
            compatibilityOverride.Enabled = enabled;

            if (selectedMods == null || selectedMods.Disabled)
                return;

            var mods = selectedMods.Value;

            // turned off while both are selected: keep the first one.
            if (!enabled && mods.Any(compatibilityOverride.First.IsInstanceOfType) && mods.Any(compatibilityOverride.Second.IsInstanceOfType) && !ModUtils.CheckCompatibleSet(mods))
                selectedMods.Value = mods.Where(m => !compatibilityOverride.Second.IsInstanceOfType(m)).ToArray();
            else
            {
                // so the mod select overlay re-evaluates which mods show as incompatible.
                selectedMods.TriggerChange();
            }
        }

        public void Dispose()
        {
            for (int i = 0; i < settings.Count; i++)
                settings[i].UnbindAll();

            settings.Clear();
            selectedMods = null;
        }
    }
}
