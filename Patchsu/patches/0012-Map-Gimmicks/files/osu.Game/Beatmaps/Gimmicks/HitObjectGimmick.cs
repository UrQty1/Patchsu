// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using System.Text;

namespace osu.Game.Beatmaps.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): per-hit-object gimmick overrides attached to a <see cref="Rulesets.Objects.HitObject"/>.
    /// Stored in the .osu file's <c>[Gimmicks]</c> section as <c>O,Index,Key=Value|Flag|...</c>.
    /// </summary>
    public class HitObjectGimmick
    {
        /// <summary>
        /// Hides the approach circle for this hit object.
        /// </summary>
        public bool HideApproachCircle { get; set; }

        /// <summary>
        /// Turns a hit circle into a decoy (starts red and fades to its combo colour during approach; clicking causes a miss, ignoring is safe).
        /// </summary>
        public bool IsDecoy { get; set; }

        public float CircleSize { get; set; } = float.NaN;
        public float ApproachRate { get; set; } = float.NaN;
        public float OverallDifficulty { get; set; } = float.NaN;

        /// <summary>
        /// Percent of full HP taken away when this hit object is hit (-100 to 100; negative heals, NaN = unchanged).
        /// </summary>
        public float HPLoss { get; set; } = float.NaN;

        public bool IsEmpty => !HideApproachCircle && !IsDecoy
                               && float.IsNaN(CircleSize) && float.IsNaN(ApproachRate)
                               && float.IsNaN(OverallDifficulty) && float.IsNaN(HPLoss);

        public bool ChangesDifficulty => !float.IsNaN(CircleSize) || !float.IsNaN(ApproachRate) || !float.IsNaN(OverallDifficulty);

        public HitObjectGimmick Clone() => new HitObjectGimmick
        {
            HideApproachCircle = HideApproachCircle,
            IsDecoy = IsDecoy,
            CircleSize = CircleSize,
            ApproachRate = ApproachRate,
            OverallDifficulty = OverallDifficulty,
            HPLoss = HPLoss,
        };

        public static bool TryParse(string line, out int index, out HitObjectGimmick? gimmick)
        {
            index = -1;
            gimmick = null;

            if (!line.StartsWith("O,", StringComparison.Ordinal))
                return false;

            string[] split = line.Split(',', 3);
            if (split.Length < 3 || !int.TryParse(split[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out index) || index < 0)
                return false;

            var parsed = new HitObjectGimmick();

            foreach (string pair in split[2].Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = pair.IndexOf('=');
                string key = separator < 0 ? pair : pair[..separator];
                string? value = separator < 0 ? null : pair[(separator + 1)..];

                switch (key)
                {
                    case "NoApproach":
                        parsed.HideApproachCircle = value == null || value == "1";
                        break;

                    case "Decoy":
                        parsed.IsDecoy = value == null || value == "1";
                        break;

                    case "CS":
                        parsed.CircleSize = GimmickSection.ParseNumber(value);
                        break;

                    case "AR":
                        parsed.ApproachRate = GimmickSection.ParseNumber(value);
                        break;

                    case "OD":
                        parsed.OverallDifficulty = GimmickSection.ParseNumber(value);
                        break;

                    case "HPLoss":
                        parsed.HPLoss = GimmickSection.ParseNumber(value);
                        break;
                }
            }

            if (parsed.IsEmpty)
                return false;

            gimmick = parsed;
            return true;
        }

        public string ToLegacyString(int index)
        {
            var line = new StringBuilder(FormattableString.Invariant($"O,{index},"));
            bool first = true;

            if (HideApproachCircle) append("NoApproach", string.Empty);
            if (IsDecoy) append("Decoy", string.Empty);
            if (!float.IsNaN(CircleSize)) append("CS", CircleSize.ToString(CultureInfo.InvariantCulture));
            if (!float.IsNaN(ApproachRate)) append("AR", ApproachRate.ToString(CultureInfo.InvariantCulture));
            if (!float.IsNaN(OverallDifficulty)) append("OD", OverallDifficulty.ToString(CultureInfo.InvariantCulture));
            if (!float.IsNaN(HPLoss)) append("HPLoss", HPLoss.ToString(CultureInfo.InvariantCulture));

            return line.ToString();

            void append(string key, string value)
            {
                if (!first)
                    line.Append('|');

                line.Append(key);
                if (value.Length > 0)
                    line.Append('=').Append(value);

                first = false;
            }
        }
    }
}
