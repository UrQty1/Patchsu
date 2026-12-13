// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.Mods
{
    /// <summary>
    /// Patchsu: marks a mod that awards no performance points and must be excluded from aggregated totals,
    /// profiles, PP sorting, carousel top-rank, and personal bests (e.g. Practice mode),
    /// while individual score views may still calculate and display informational PP.
    /// </summary>
    public interface INoPerformanceMod : IMod
    {
    }

    /// <summary>
    /// Patchsu: lock-free fast lookup for <see cref="INoPerformanceMod"/> acronyms across Realm scores and UI paths.
    /// </summary>
    public static class NoPerformanceMods
    {
        private static readonly Lock registration_lock = new Lock();
        private const string practice_acronym = @"PR";
        private static readonly HashSet<string> registered_acronyms = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { practice_acronym };

        private static volatile string[] acronymSnapshot = new[] { practice_acronym };
        private static volatile string[] jsonTokenSnapshot = new[] { $"\"acronym\":\"{practice_acronym}\"" };

        public static void RegisterMods(IEnumerable<Mod> mods)
        {
            foreach (var mod in mods)
            {
                if (mod is INoPerformanceMod)
                    RegisterAcronym(mod.Acronym);
            }
        }

        public static void RegisterAcronym(string acronym)
        {
            if (string.IsNullOrWhiteSpace(acronym))
                return;

            lock (registration_lock)
            {
                if (!registered_acronyms.Add(acronym))
                    return;

                acronymSnapshot = registered_acronyms.ToArray();
                jsonTokenSnapshot = registered_acronyms.Select(a => $"\"acronym\":\"{a}\"").ToArray();
            }
        }

        public static bool IsNoPerformanceAcronym(string? acronym)
        {
            if (string.IsNullOrEmpty(acronym))
                return false;

            string[] snapshot = acronymSnapshot;

            for (int i = 0; i < snapshot.Length; i++)
            {
                if (string.Equals(snapshot[i], acronym, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        public static bool IsNoPerformanceModsJson(string? modsJson)
        {
            if (string.IsNullOrEmpty(modsJson) || modsJson == "[]")
                return false;

            string[] tokens = jsonTokenSnapshot;

            for (int i = 0; i < tokens.Length; i++)
            {
                if (modsJson.Contains(tokens[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        public static bool IsNoPerformanceScore(IScoreInfo? score)
        {
            if (score == null)
                return false;

            if (score is ScoreInfo scoreInfo)
                return IsNoPerformanceModsJson(scoreInfo.ModsJson);

            foreach (var mod in score.Mods)
            {
                if (IsNoPerformanceAcronym(mod.Acronym))
                    return true;
            }

            return false;
        }

        public static IEnumerable<ScoreInfo> DemoteScores(IEnumerable<ScoreInfo> scores)
            => scores.OrderBy(s => IsNoPerformanceScore(s) ? 1 : 0);
    }
}
