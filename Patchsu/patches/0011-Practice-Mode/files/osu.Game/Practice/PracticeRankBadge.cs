// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Select;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Practice
{
    /// <summary>
    /// Patchsu: builds the Practice mode <c>P</c>+sub-rank badge visuals and leaderboard context menu item
    /// so stock rank and leaderboard files only need minimal hook lines.
    /// </summary>
    internal static class PracticeRankBadge
    {
        private const float results_sub_rank_font_size = 16;

        /// <summary>
        /// Badge text content (<c>P</c> + coloured sub-rank) inside <see cref="Online.Leaderboards.DrawableRank"/>.
        /// </summary>
        public static Drawable CreateDrawableRankText(ScoreRank rank)
        {
            string sub = PracticeScoreHelper.GetSubRankLetter(rank);
            bool doubleSub = sub.Length > 1;

            return new FillFlowContainer
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Padding = new MarginPadding { Top = 4 },
                Spacing = new Vector2(doubleSub ? 0 : 1, 0),
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        Colour = PracticeScoreHelper.PRACTICE_BADGE_TEXT_COLOUR,
                        Font = OsuFont.Numeric.With(size: doubleSub ? 22 : 24),
                        Text = @"P",
                        ShadowColour = Color4.Black.Opacity(0.25f),
                        ShadowOffset = new Vector2(0, 0.08f),
                        Shadow = true,
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        Spacing = new Vector2(doubleSub ? -2 : 0, 0),
                        Margin = new MarginPadding { Bottom = 1.5f },
                        Colour = PracticeScoreHelper.GetPracticeBadgeSubRankColour(rank),
                        Font = OsuFont.Numeric.With(size: doubleSub ? 11 : 13),
                        Text = sub,
                        ShadowColour = Color4.Black.Opacity(0.25f),
                        ShadowOffset = new Vector2(0, 0.08f),
                        Shadow = true,
                    },
                },
            };
        }

        /// <summary>
        /// Glowing <c>P</c> + sub-rank display inside the results screen <see cref="Screens.Ranking.Expanded.Accuracy.RankText"/>.
        /// </summary>
        public static Drawable CreateResultsRankDisplay(ScoreRank rank) => new Container
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            AutoSizeAxes = Axes.Both,
            Children = new Drawable[]
            {
                new GlowingSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    GlowColour = OsuColour.ForRank(rank),
                    Text = @"P",
                    Font = OsuFont.Numeric.With(size: 76),
                    UseFullGlyphHeight = false,
                },
                new GlowingSpriteText
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    BypassAutoSizeAxes = Axes.Both,
                    GlowColour = OsuColour.ForRank(rank),
                    Text = PracticeScoreHelper.GetSubRankLetter(rank),
                    Font = OsuFont.Numeric.With(size: results_sub_rank_font_size),
                    UseFullGlyphHeight = false,
                },
            },
        };

        /// <summary>
        /// Flash overlay content matching <see cref="CreateResultsRankDisplay"/> for the results rank animation.
        /// </summary>
        public static Drawable CreateResultsRankFlash(ScoreRank rank) => new Container
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            AutoSizeAxes = Axes.Both,
            Children = new Drawable[]
            {
                new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Text = @"P",
                    Font = OsuFont.Numeric.With(size: 76),
                    UseFullGlyphHeight = false,
                    Shadow = false,
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    BypassAutoSizeAxes = Axes.Both,
                    Text = PracticeScoreHelper.GetSubRankLetter(rank),
                    Font = OsuFont.Numeric.With(size: results_sub_rank_font_size),
                    UseFullGlyphHeight = false,
                    Shadow = false,
                },
            },
        };

        /// <summary>
        /// Compact <c>P</c> + sub-rank grade text for song select <see cref="BeatmapLeaderboardScore"/> rows.
        /// </summary>
        public static Drawable CreateLeaderboardGradeText(ScoreRank rank)
        {
            string sub = PracticeScoreHelper.GetSubRankLetter(rank);

            return new FillFlowContainer
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(0.5f, 0),
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        Colour = PracticeScoreHelper.PRACTICE_BADGE_TEXT_COLOUR,
                        Font = OsuFont.Numeric.With(size: 14),
                        Text = @"P",
                        ShadowColour = Color4.Black.Opacity(0.25f),
                        ShadowOffset = new Vector2(0, 0.08f),
                        Shadow = true,
                        UseFullGlyphHeight = false,
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        Spacing = new Vector2(-1.5f, 0),
                        Margin = new MarginPadding { Bottom = 1 },
                        Colour = PracticeScoreHelper.GetPracticeBadgeSubRankColour(rank),
                        Font = OsuFont.Numeric.With(size: sub.Length > 1 ? 7.5f : 8.5f),
                        Text = sub,
                        ShadowColour = Color4.Black.Opacity(0.25f),
                        ShadowOffset = new Vector2(0, 0.08f),
                        Shadow = true,
                        UseFullGlyphHeight = false,
                    },
                },
            };
        }

        /// <summary>
        /// Creates the "Use this practice" context menu item for a leaderboard score, or <c>null</c> if not applicable.
        /// </summary>
        public static OsuMenuItem? TryCreateUsePracticeMenuItem(ScoreInfo score, Drawable owner, Action<ScoreInfo, ModPractice>? usePracticeOverride = null)
        {
            var practiceMod = score.Mods.OfType<ModPractice>().FirstOrDefault();

            if (practiceMod == null || score.BeatmapInfo == null)
                return null;

            var usePractice = usePracticeOverride;

            if (usePractice == null && owner.FindClosestParent<SoloSongSelect>() is SoloSongSelect soloSongSelect)
                usePractice = (s, mod) => soloSongSelect.Practice(s.BeatmapInfo!, mod);

            if (usePractice == null)
                return null;

            return new OsuMenuItem(@"Use this practice", MenuItemType.Standard, () => usePractice(score, practiceMod))
            {
                CustomColour = PracticeScoreHelper.PRACTICE_COLOUR,
            };
        }
    }
}
