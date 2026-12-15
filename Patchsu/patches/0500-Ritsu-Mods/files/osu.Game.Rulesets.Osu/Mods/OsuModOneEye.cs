//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Copyright (c) 2026 Ritsu contributors. Licensed under the MIT Licence.

using System;
using System.Linq;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.Osu.Mods
{
    public class OsuModOneEye : Mod, IApplicableToDifficulty, IRitsuExclusiveMod
#if PATCHSU_REPLAY_MOD_TOGGLES
        , IAdjustsOsuHitObjectTiming
#endif
    {
        public override string Name => "One Eye";
        public override string Acronym => "OE";
        public override IconUsage? Icon => OsuIcon.ModOneEye;
        public override ModType Type => ModType.DifficultyIncrease;
        public override bool Ranked => true;
        public override LocalisableString Description => "Halve approach rate.";
        public override bool ValidForMultiplayer => false;
        public override bool ValidForMultiplayerAsFreeMod => false;

        private static Type[]? incompatible_mods;

        public override Type[] IncompatibleMods => incompatible_mods ??= OsuModBeatmapVariant.OptionalTypes(OsuModBeatmapVariant.MAFHAM_TYPE_NAME).ToArray();

        int IApplicableToDifficulty.DifficultyAdjustmentOrder => int.MaxValue;

        public void ApplyToDifficulty(BeatmapDifficulty difficulty) => difficulty.ApproachRate *= 0.5f;
#if PATCHSU_REPLAY_MOD_TOGGLES

        /// <summary>
        /// Patchsu (replay mod toggles, built when 0005 is applied): hit objects appear with the beatmap's real approach rate again.
        /// Only the approach timing changes; positions, stacking and judgements stay as recorded.
        /// </summary>
        public void SetReplayEffectsEnabled(bool enabled, ReplayModToggleContext context) => OsuReplayHitObjectTiming.Update(context);
#endif
    }
}
