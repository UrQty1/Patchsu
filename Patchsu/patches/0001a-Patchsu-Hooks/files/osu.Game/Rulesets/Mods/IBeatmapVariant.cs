// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Bindables;

namespace osu.Game.Rulesets.Mods
{
    public interface IBeatmapVariant
    {
        BindableInt TransformationVersion { get; }
        int DefaultTransformationVersion => 1;
        int LatestTransformationVersion => 1;

        static void Validate(IReadOnlyList<Mod> mods)
        {
            for (int i = 0; i < mods.Count; i++)
            {
                if (mods[i] is IBeatmapVariant variant && (variant.TransformationVersion.Value < 0 || variant.TransformationVersion.Value > variant.LatestTransformationVersion))
                    throw new UnsupportedBeatmapVariantException(mods[i], variant.TransformationVersion.Value);
            }
        }
    }

    /// <summary>
    /// A seeded mod whose rolled state (its <see cref="IHasSeed.Seed"/> and anything else it rolled while being applied) can be kept on a retry:
    /// always with the pause / fail menu's "Retry same seed", and on any early retry (within <see cref="EARLY_RETRY_WINDOW"/> after the first hit object)
    /// while <see cref="KeepSeedOnEarlyRetry"/> is on.
    /// </summary>
    public interface IRetrySeededMod : IHasSeed
    {
        /// <summary>
        /// How long after the first hit object a retry still counts as early, in milliseconds.
        /// </summary>
        public const double EARLY_RETRY_WINDOW = 10000;

        /// <summary>
        /// Whether a normal retry within <see cref="EARLY_RETRY_WINDOW"/> keeps the rolled state.
        /// </summary>
        bool KeepSeedOnEarlyRetry => false;

        /// <summary>
        /// Takes over the rolled state of the previous play's copy of this mod (by default every setting, which includes the rolled seed).
        /// </summary>
        void KeepRetryStateFrom(Mod previous) => ((Mod)this).CopyFrom(previous);
    }

    public interface IPreparesForDifficultyPreview
    {
        void PrepareForDifficultyPreview();
    }

    public sealed class UnsupportedBeatmapVariantException : InvalidOperationException
    {
        public UnsupportedBeatmapVariantException(Mod mod, int version)
            : base($"{mod.Name} variant version {version} is not supported by this client.")
        {
        }
    }
}
