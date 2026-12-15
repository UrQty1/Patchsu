//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Game.Rulesets.Mods;

namespace osu.Game.Beatmaps
{
    public partial class BeatmapDifficultyCache
    {
        // Clone seeded / preview-prepared mods before beatmap conversion so ApplyToBeatmap never mutates a cache key in place.
        private static Mod[] prepareCalculationMods(Mod[] orderedMods)
        {
            bool needsModClone = false;

            for (int i = 0; i < orderedMods.Length; i++)
            {
                if (orderedMods[i] is IHasSeed || orderedMods[i] is IPreparesForDifficultyPreview)
                {
                    needsModClone = true;
                    break;
                }
            }

            if (!needsModClone)
                return orderedMods;

            Mod[] calculationMods = new Mod[orderedMods.Length];

            for (int i = 0; i < calculationMods.Length; i++)
            {
                Mod mod = orderedMods[i];

                if (mod is IHasSeed || mod is IPreparesForDifficultyPreview)
                {
                    Mod clone = mod.DeepClone();

                    if (clone is IHasSeed { Seed.Value: null } seeded)
                        seeded.Seed.Value = 0;

                    if (clone is IPreparesForDifficultyPreview preview)
                        preview.PrepareForDifficultyPreview();

                    calculationMods[i] = clone;
                }
                else
                {
                    calculationMods[i] = mod;
                }
            }

            return calculationMods;
        }
    }
}
