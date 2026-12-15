//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Collections.Generic;
using System.Linq;
using osu.Game.Configuration;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Overlays.Mods
{
    public partial class ModCustomisationPanel
    {
        private void updateModsPatchsu()
        {
            // Patchsu: keep existing sections for mods that remain selected so toggling other mods doesn't destroy and rebuild heavy settings trees.
            var selected = SelectedMods.Value;
            var existingByMod = new Dictionary<Mod, ModCustomisationSection>(ReferenceEqualityComparer.Instance);
            var existingSections = new List<ModCustomisationSection>();

            foreach (var child in sectionsFlow)
            {
                if (child is ModCustomisationSection section)
                {
                    existingByMod[section.Mod] = section;
                    existingSections.Add(section);
                }
            }

            var kept = new HashSet<Mod>(ReferenceEqualityComparer.Instance);
            var orderedSections = new List<ModCustomisationSection>(selected.Count);

            // Importantly, the selected mods bindable is already ordered by the mod select overlay (following the order of mod columns and panels).
            // Using AsOrdered produces a slightly different order (e.g. DT and NC no longer becoming adjacent),
            // which breaks user expectations when interacting with the overlay.
            foreach (var mod in selected)
            {
                if (existingByMod.TryGetValue(mod, out var existing))
                {
                    kept.Add(mod);
                    orderedSections.Add(existing);
                    continue;
                }

                if (createSectionForMod(mod) is ModCustomisationSection created)
                    orderedSections.Add(created);
            }

            if (orderedSections.Count == existingSections.Count)
            {
                bool identical = true;
                for (int i = 0; i < orderedSections.Count; i++)
                {
                    if (!ReferenceEquals(orderedSections[i], existingSections[i]))
                    {
                        identical = false;
                        break;
                    }
                }

                if (identical)
                    return;
            }

            foreach (var section in existingSections)
                sectionsFlow.Remove(section, !kept.Contains(section.Mod));

            foreach (var section in orderedSections)
                sectionsFlow.Add(section);
        }

        private ModCustomisationSection? createSectionForMod(Mod mod)
        {
            var settings = mod.CreateSettingsControls().ToList();

            if (settings.Count > 0)
                return new ModCustomisationSection(mod, settings);

            return null;
        }
    }
}
