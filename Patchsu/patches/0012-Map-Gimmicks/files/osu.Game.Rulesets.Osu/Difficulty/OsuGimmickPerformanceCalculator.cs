//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Audio;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Users;

namespace osu.Game.Rulesets.Osu.Difficulty
{
    /// <summary>
    /// Patchsu (0012): <see cref="OsuPerformanceCalculator"/> that judges plays of gimmick maps with the gimmick sections' mods:
    /// hit windows and approach rate are the objects' average after their section's speed and difficulty
    /// (see <see cref="OsuGimmickDifficultyCalculator.GimmickTiming"/>), and flashlight sections give flashlight PP
    /// from the objects inside them. Plays of maps without gimmicks are calculated as usual.
    /// </summary>
    public class OsuGimmickPerformanceCalculator : OsuPerformanceCalculator
    {
        // Reused while the same play is calculated again (the HUD counter calculates its play after every judgement).
        private IScoreInfo? lastScore;
        private bool lastFlashlight;
        private Mod[]? lastMods;
        private GimmickScoreInfo? substitute;
        private Mod[]? substituteMods;
        private readonly GimmickClockRate clockRate = new GimmickClockRate();

        protected override PerformanceAttributes CreatePerformanceAttributes(IScoreInfo score, Mod[] mods, DifficultyAttributes attributes)
        {
            if (!OsuGimmickDifficultyCalculator.TryGetTiming(attributes, out var timing))
                return base.CreatePerformanceAttributes(score, mods, attributes);

            bool flashlight = ((OsuDifficultyAttributes)attributes).FlashlightDifficulty != null;

            if (substitute == null || substituteMods == null || !ReferenceEquals(score, lastScore) || flashlight != lastFlashlight || !sameMods(mods, lastMods))
            {
                (substitute, substituteMods) = createSubstitute(score, mods, flashlight, clockRate);
                lastScore = score;
                lastFlashlight = flashlight;
                lastMods = mods;
            }

            substitute.Difficulty.OverallDifficulty = (float)timing.OverallDifficulty;
            substitute.Difficulty.ApproachRate = (float)timing.ApproachRate;
            clockRate.Rate = timing.ClockRate;

            return base.CreatePerformanceAttributes(substitute, substituteMods, attributes);
        }

        private static bool sameMods(Mod[] a, Mod[]? b)
        {
            if (b == null || a.Length != b.Length)
                return false;

            for (int i = 0; i < a.Length; i++)
            {
                if (!a[i].Equals(b[i]))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// A wrapper of <paramref name="score"/> with its speed and difficulty mods replaced by the timing (see <see cref="GimmickClockRate"/>),
        /// with flashlight added when the map forces it.
        /// </summary>
        private static (GimmickScoreInfo score, Mod[] mods) createSubstitute(IScoreInfo score, Mod[] mods, bool flashlight, GimmickClockRate clockRate)
        {
            var difficulty = new BeatmapDifficulty(score.Beatmap!.Difficulty);

            foreach (var mod in IApplicableToDifficulty.InApplicationOrder(mods))
                mod.ApplyToDifficulty(difficulty);

            var substituteMods = mods.Where(m => m is not IApplicableToDifficulty && m is not IApplicableToRate).Append(clockRate).ToList();

            if (flashlight && !substituteMods.Any(m => m is OsuModFlashlight))
                substituteMods.Add(new OsuModFlashlight());

            return (new GimmickScoreInfo(score, difficulty), substituteMods.ToArray());
        }

        /// <summary>
        /// Lightweight <see cref="IScoreInfo"/> delegate whose beatmap exposes the section-averaged <see cref="Difficulty"/>.
        /// </summary>
        private sealed class GimmickScoreInfo : IScoreInfo
        {
            private readonly IScoreInfo inner;
            private readonly BeatmapInfo beatmap;

            public BeatmapDifficulty Difficulty { get; }

            public GimmickScoreInfo(IScoreInfo inner, BeatmapDifficulty difficulty)
            {
                this.inner = inner;
                Difficulty = difficulty;
                beatmap = new BeatmapInfo(inner.Ruleset as RulesetInfo ?? new OsuRuleset().RulesetInfo, difficulty);
            }

            public long OnlineID => inner.OnlineID;
            public IUser User => inner.User;
            public long TotalScore => inner.TotalScore;
            public int MaxCombo => inner.MaxCombo;
            public double Accuracy => inner.Accuracy;
            public long LegacyOnlineID => inner.LegacyOnlineID;
            public long? LegacyTotalScore => inner.LegacyTotalScore;
            public DateTimeOffset Date => inner.Date;
            public double? PP => inner.PP;
            public IBeatmapInfo Beatmap => beatmap;
            public IRulesetInfo Ruleset => inner.Ruleset;
            public ScoreRank Rank => inner.Rank;
            public IEnumerable<IConfiguredMod> Mods => inner.Mods;
            public IReadOnlyDictionary<HitResult, int> Statistics => inner.Statistics;
            public IReadOnlyDictionary<HitResult, int> MaximumStatistics => inner.MaximumStatistics;
            public bool IsReplayAvailable => inner.IsReplayAvailable;
        }

        /// <summary>
        /// The timing's clock rate, in place of the play's own speed mods.
        /// </summary>
        private sealed class GimmickClockRate : Mod, IApplicableToRate
        {
            public double Rate = 1;

            public override string Name => @"Gimmick clock rate";
            public override string Acronym => @"GCR";
            public override LocalisableString Description => @"The average speed of a gimmick map's sections.";
            public override ModType Type => ModType.System;
            public override bool UserPlayable => false;

            public double ApplyToRate(double time, double rate = 1) => rate * Rate;

            public void ApplyToTrack(IAdjustableAudioComponent track)
            {
            }

            public void ApplyToSample(IAdjustableAudioComponent sample)
            {
            }
        }
    }
}
