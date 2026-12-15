//Created for Patchsu. Not affiliated with ppy Pty Ltd
using System;
using System.Linq;
using osu.Framework.Graphics.UserInterface;
using osu.Game.Graphics.UserInterface;
using osu.Game.Scoring;

namespace osu.Game.LocalProfiles
{
    /// <summary>
    /// "Transfer score" (right-click a local score on the song select leaderboard or on the profile page): a submenu with the local profiles.
    /// </summary>
    public static class LocalProfileScoreTransfer
    {
        public static MenuItem CreateMenuItem(LocalProfileManager manager, ScoreInfo score, Action? transferred = null)
        {
            var targets = manager.GetProfiles().Where(p => p.UserId != score.UserID).ToArray();

            MenuItem[] items = targets.Length == 0
                ? new MenuItem[] { new OsuMenuItem(@"No other local profiles", MenuItemType.Standard) { Action = { Disabled = true } } }
                : targets.Select(p =>
                {
                    Guid id = p.Id;

                    return (MenuItem)new OsuMenuItem(p.Name, MenuItemType.Standard, () =>
                    {
                        manager.TransferScore(score, id);
                        transferred?.Invoke();
                    });
                }).ToArray();

            return new OsuMenuItem(@"Transfer score", MenuItemType.Standard)
            {
                Items = items,
            };
        }
    }
}
