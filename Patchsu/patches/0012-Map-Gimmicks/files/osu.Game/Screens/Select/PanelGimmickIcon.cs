//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Graphics.Containers;
using osuTK;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// Patchsu (0012): wraps the carousel panel's ruleset icon and adds a small star above and below it for maps with gimmicks.
    /// </summary>
    public partial class PanelGimmickIcon : Container
    {
        public ConstrainedIconContainer DifficultyIcon { get; }

        public Drawable Icon
        {
            get => DifficultyIcon.Icon;
            set => DifficultyIcon.Icon = value;
        }

        private readonly SpriteIcon topStar;
        private readonly SpriteIcon bottomStar;

        [Resolved]
        private Storage? storage { get; set; }

        private CancellationTokenSource? scanCancellationSource;
        private BeatmapInfo? currentBeatmap;
        private string? currentHash;
        private bool hasGimmicks;

        public bool HasGimmicks
        {
            get => hasGimmicks;
            set
            {
                if (hasGimmicks == value)
                    return;

                hasGimmicks = value;
                float alpha = value ? 1 : 0;
                topStar.Alpha = alpha;
                bottomStar.Alpha = alpha;
            }
        }

        public PanelGimmickIcon(float iconSize, float starSize, float spacing, MarginPadding margin)
        {
            Size = new Vector2(iconSize, iconSize + 2 * (starSize + spacing));
            Margin = margin;

            Children = new Drawable[]
            {
                topStar = new SpriteIcon
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Size = new Vector2(starSize),
                    Icon = FontAwesome.Solid.Star,
                    Alpha = 0,
                },
                DifficultyIcon = new ConstrainedIconContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(iconSize),
                },
                bottomStar = new SpriteIcon
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Size = new Vector2(starSize),
                    Icon = FontAwesome.Solid.Star,
                    Alpha = 0,
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (currentBeatmap != null)
                refreshGimmicks(currentBeatmap);
        }

        public void SetBeatmap(BeatmapInfo? beatmap)
        {
            CancelPending();
            currentBeatmap = beatmap;
            currentHash = beatmap?.Hash;

            if (beatmap == null)
            {
                HasGimmicks = false;
                return;
            }

            if (IsLoaded)
                refreshGimmicks(beatmap);
        }

        public void CancelPending()
        {
            scanCancellationSource?.Cancel();
            scanCancellationSource?.Dispose();
            scanCancellationSource = null;
        }

        private void refreshGimmicks(BeatmapInfo beatmap)
        {
            if (BeatmapGimmickCache.TryGetCached(storage, beatmap, out bool cached))
            {
                HasGimmicks = cached;
                return;
            }

            HasGimmicks = false;

            string hash = beatmap.Hash;
            var cts = scanCancellationSource = new CancellationTokenSource();
            var token = cts.Token;

            BeatmapGimmickCache.HasGimmicksAsync(storage, beatmap, token).ContinueWith(task =>
            {
                if (token.IsCancellationRequested || task.Status != TaskStatus.RanToCompletion)
                    return;

                bool result = task.GetResultSafely();
                Schedule(() =>
                {
                    if (!token.IsCancellationRequested && currentHash == hash)
                        HasGimmicks = result;
                });
            }, TaskContinuationOptions.ExecuteSynchronously);
        }

        protected override void Dispose(bool isDisposing)
        {
            CancelPending();
            base.Dispose(isDisposing);
        }
    }
}
