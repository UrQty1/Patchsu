//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Adapted from Modosu (Azuuryy), derived from MOsu (p-720), GPL-3.0.
// See LICENCE-Modosu.txt in the distribution.
using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Online.API;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using Realms;

namespace osu.Game.Rulesets.Osu.Mods
{
    public class OsuModMissChallenge : ModFailCondition, IApplicableToPlayer, IModosuMod
    {
        public override string Name => "Miss Challenge";
        public override IconUsage? Icon => OsuIcon.ModMissChallenge;
        public override string Acronym => "MC";
        public override LocalisableString Description => "Fail if the miss limit is exceeded.";
        public override ModType Type => ModType.DifficultyIncrease;
        public override bool Ranked => true;
        public override bool ValidForMultiplayer => false;
        public override bool ValidForMultiplayerAsFreeMod => false;
        private static Type[]? incompatible_mods;

        public override Type[] IncompatibleMods => incompatible_mods ??= base.IncompatibleMods
            .Concat(new[] { typeof(ModPerfect), typeof(ModSuddenDeath), typeof(OsuModTargetPractice) })
            .ToArray();

        [SettingSource("Use best local score", "Use the active profile's (Patchsu) best miss count for this map and matching mods.")]
        public BindableBool UseBestLocalScore { get; } = new BindableBool();

        [SettingSource("Max misses", "Fail once the miss count exceeds this limit.", SettingControlType = typeof(MissLimitSlider))]
        public BindableInt MaxMisses { get; } = new BindableInt(10) { MinValue = 1, MaxValue = 100 };

        private int missCount;

        public override IEnumerable<(LocalisableString setting, LocalisableString value)> SettingDescription
        {
            get
            {
                if (UseBestLocalScore.Value) yield return ("Use best local score", "On");
                if (!MaxMisses.IsDefault) yield return ("Max misses", MaxMisses.Value.ToString());
                if (!Restart.IsDefault) yield return ("Restart on fail", "On");
            }
        }

        public void ApplyToPlayer(Player player)
        {
            if (!UseBestLocalScore.Value || player.Dependencies.Get(typeof(RealmAccess)) is not RealmAccess realm)
                return;

            // The player's scores: with Patchsu's local profiles (0002) the active local profile is the API's local user,
            // otherwise the signed-in account. Read through the API only, so this patch doesn't need 0002.
            if (player.Dependencies.Get(typeof(IAPIProvider)) is not IAPIProvider api)
                return;

            int userId = api.LocalUser.Value.OnlineID;

            static string modKey(Mod mod)
            {
                if (mod is ModRateAdjust rate)
                    return $"{mod.GetType().Name}:{rate.SpeedChange.Value:F2}";
                if (mod is OsuModDifficultyAdjust difficulty)
                {
                    var parts = new List<string> { mod.GetType().Name };
                    if (!difficulty.CircleSize.IsDefault) parts.Add($"CS:{difficulty.CircleSize.Value:F1}");
                    if (!difficulty.ApproachRate.IsDefault) parts.Add($"AR:{difficulty.ApproachRate.Value:F1}");
                    return string.Join(",", parts);
                }
                return mod.GetType().Name;
            }

            static string[] keys(IEnumerable<Mod> mods) => mods.Where(m => m is not OsuModMissChallenge && m is not ModNoFail).Select(modKey).OrderBy(k => k).ToArray();

            var activeMods = keys(player.Mods.Value);
            string beatmapHash = player.Beatmap.Value.BeatmapInfo.Hash;
            string rulesetName = player.Ruleset.Value.ShortName;
            int minLimit = MaxMisses.MinValue;

            var (found, best) = realm.Run(r =>
            {
                bool hasMatch = false;
                int minMisses = int.MaxValue;

                foreach (var s in r.All<ScoreInfo>()
                                   .Filter($@"{nameof(ScoreInfo.User)}.{nameof(Models.RealmUser.OnlineID)} == $0 AND {nameof(ScoreInfo.BeatmapInfo)}.{nameof(osu.Game.Beatmaps.BeatmapInfo.Hash)} == $1 AND {nameof(ScoreInfo.Ruleset)}.{nameof(RulesetInfo.ShortName)} == $2 AND {nameof(ScoreInfo.DeletePending)} == false",
                                       userId, beatmapHash, rulesetName))
                {
                    int misses = s.Statistics.GetValueOrDefault(HitResult.Miss, int.MaxValue);
                    if (hasMatch && misses >= minMisses)
                        continue;

                    if (!keys(s.Mods).SequenceEqual(activeMods))
                        continue;

                    hasMatch = true;
                    minMisses = misses;
                    if (minMisses <= minLimit)
                        break;
                }

                return (hasMatch, minMisses);
            });

            if (found)
                MaxMisses.Value = Math.Clamp(best, MaxMisses.MinValue, MaxMisses.MaxValue);
        }

        protected override bool FailCondition(HealthProcessor healthProcessor, JudgementResult result)
            => result.Type == HitResult.Miss && ++missCount > MaxMisses.Value;

        public override void ResetSettingsToDefaults()
        {
            base.ResetSettingsToDefaults();
            missCount = 0;
        }
    }

    public partial class MissLimitSlider : SettingsSlider<int>
    {
        protected override void LoadComplete()
        {
            base.LoadComplete();
            if (SettingSourceObject is OsuModMissChallenge mod)
                mod.UseBestLocalScore.BindValueChanged(e => { if (e.NewValue) Hide(); else Show(); }, true);
        }
    }
}
