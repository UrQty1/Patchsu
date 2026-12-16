//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace osu.Game.Screens.Select.Filter
{
    /// <summary>
    /// Patchsu (patch 3b): the "playdoneby" search keyword. Keeps beatmaps that have a local score
    /// (in the selected ruleset) set by matching players.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><c>playdoneby=other</c> / <c>playdoneby=others</c>: a score set by anyone other than the active user/profile.</item>
    /// <item><c>playdoneby=me</c> / <c>playdoneby=self</c>: a score set by the active user/profile (<c>!=me</c> is the same as <c>=other</c>).</item>
    /// <item><c>playdoneby=mrekk</c>: a score whose player's username contains <c>mrekk</c> (case-insensitive).</item>
    /// <item><c>playdoneby='white cat'</c> (or <c>"white cat"</c>): quoted name (for spaces, or literal <c>'other'</c> / <c>'me'</c>).</item>
    /// <item><c>playdoneby!=mrekk</c>: a score whose player's username does not contain <c>mrekk</c>.</item>
    /// </list>
    /// Several conditions must all hold for the same score (<c>playdoneby=other playdoneby!=mrekk</c>), and they also have to hold for the
    /// same score as <c>scorewithmod</c> and <c>playdate</c>. <c>playsdoneby</c>, <c>scoredoneby</c> and <c>scoresdoneby</c> are the same keyword.
    /// </remarks>
    public class ScoreUserFilter
    {
        /// <summary>
        /// The keyword supports single- and double-quoted names (including an open quote while typing), so it is read before the generic query parser.
        /// </summary>
        private static readonly Regex keyword_regex = new Regex(
            @"\b(?:playdoneby|playsdoneby|scoredoneby|scoresdoneby)(?<op>!?[:=])(?<value>'[^']*(?:'|$)|""[^""]*(?:""|$)|\S+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly List<Condition> conditions = new List<Condition>();

        /// <summary>
        /// Identifies what this filter matches (for caching results).
        /// </summary>
        public string Key => string.Join(' ', conditions.Select(c => c.ToString()));

        /// <summary>
        /// Takes every "playdoneby" keyword out of <paramref name="query"/> into <see cref="FilterCriteria.ScoreUser"/>.
        /// A keyword with an empty value is left in the query.
        /// </summary>
        /// <returns>The query without those keywords.</returns>
        public static string Extract(FilterCriteria criteria, string query)
        {
            foreach (Match match in keyword_regex.Matches(query))
            {
                string rawValue = match.Groups["value"].Value;
                bool quoted = false;
                string text = rawValue;

                if (rawValue.Length >= 1 && (rawValue[0] == '\'' || rawValue[0] == '"'))
                {
                    quoted = true;
                    char quote = rawValue[0];
                    text = rawValue.Length >= 2 && rawValue[^1] == quote
                        ? rawValue[1..^1]
                        : rawValue[1..];
                }

                text = text.Trim();

                if (text.Length == 0)
                    continue;

                bool negated = match.Groups["op"].Value.StartsWith('!');
                var kind = parseKind(text, quoted);

                criteria.ScoreUser ??= new ScoreUserFilter();
                criteria.ScoreUser.conditions.Add(new Condition(negated, kind, text));

                query = query.Replace(match.Value, string.Empty);
            }

            return query;
        }

        /// <summary>
        /// Returns a check for a score's user (<c>OnlineID</c>, <c>Username</c>) relative to the active user/profile.
        /// </summary>
        public Func<int, string, bool> CreateMatcher(int localUserId, string localUsername)
        {
            var checks = conditions.ToArray();

            return (scoreUserId, scoreUsername) =>
            {
                for (int i = 0; i < checks.Length; i++)
                {
                    if (!checks[i].Matches(scoreUserId, scoreUsername, localUserId, localUsername))
                        return false;
                }

                return true;
            };
        }

        /// <summary>
        /// Whether a local score belongs to the active user/profile.
        /// </summary>
        public static bool IsLocalUserScore(int scoreUserId, string scoreUsername, int localUserId, string localUsername)
        {
            // With 0002, an offline local profile has a negative ID and owns only scores with that exact ID.
            if (localUserId < 0)
                return scoreUserId == localUserId;

            if (localUserId > 1 && scoreUserId == localUserId)
                return true;

            // Offline/guest scores have OnlineID 0 (GuestUser) or 1 (unlinked default).
            // An offline-imported .osr replay can also keep OnlineID == 1 with the replay player's username,
            // so only treat it as the active user's when the username is empty, "Guest", or matches the active user.
            if (scoreUserId >= 0 && scoreUserId <= 1)
            {
                return string.IsNullOrEmpty(scoreUsername)
                       || scoreUsername.Equals(@"Guest", StringComparison.OrdinalIgnoreCase)
                       || (!string.IsNullOrEmpty(localUsername) && scoreUsername.Equals(localUsername, StringComparison.OrdinalIgnoreCase));
            }

            return false;
        }

        private static MatchKind parseKind(string text, bool quoted)
        {
            if (quoted)
                return MatchKind.Username;

            if (text.Equals(@"other", StringComparison.OrdinalIgnoreCase) || text.Equals(@"others", StringComparison.OrdinalIgnoreCase))
                return MatchKind.Other;

            if (text.Equals(@"me", StringComparison.OrdinalIgnoreCase) || text.Equals(@"self", StringComparison.OrdinalIgnoreCase))
                return MatchKind.Self;

            return MatchKind.Username;
        }

        private enum MatchKind
        {
            Username,
            Other,
            Self,
        }

        private readonly record struct Condition(bool Negated, MatchKind Kind, string Text)
        {
            public bool Matches(int scoreUserId, string scoreUsername, int localUserId, string localUsername)
            {
                bool result = Kind switch
                {
                    MatchKind.Other => !IsLocalUserScore(scoreUserId, scoreUsername, localUserId, localUsername),
                    MatchKind.Self => IsLocalUserScore(scoreUserId, scoreUsername, localUserId, localUsername),
                    _ => scoreUsername.Contains(Text, StringComparison.OrdinalIgnoreCase),
                };

                return Negated ? !result : result;
            }

            public override string ToString()
            {
                string prefix = Negated ? "!=" : "=";

                return Kind switch
                {
                    MatchKind.Other => prefix + "@other",
                    MatchKind.Self => prefix + "@self",
                    _ => prefix + "'" + Text.ToLowerInvariant() + "'",
                };
            }
        }
    }
}
