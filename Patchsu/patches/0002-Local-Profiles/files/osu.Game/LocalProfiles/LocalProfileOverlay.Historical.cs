//Created for Patchsu. Not affiliated with ppy Pty Ltd
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Framework.IO.Stores;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Overlays.Profile;
using osu.Game.Overlays.Profile.Sections;
using osu.Game.Overlays.Profile.Sections.Historical;
using osuTK;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using osuTK.Graphics;

namespace osu.Game.LocalProfiles
{
    public partial class LocalProfileOverlay
    {
        /// <summary>
        /// "Historical", like the website's profile: play history (per month, or per week) and the most played beatmaps.
        /// </summary>
        private partial class HistoricalPanel : ProfileSection
        {
            public override LocalisableString Title => @"Historical";

            public override string Identifier => @"historical";

            // Rows below the visible part still get loaded (see UpdatingContainer); they just aren't drawn.
            protected override bool RequiresChildrenUpdate => true;

            private static readonly int[] expansion_steps = { ScoresPanel.COMPACT_COUNT, 50, 100, 150, LocalProfileStatistics.MOST_PLAYED_LIMIT };

            private readonly LocalProfileStatistics stats;
            private readonly Action<BeatmapInfo> presentBeatmap;

            private readonly Bindable<bool> byWeek = new Bindable<bool>();

            private Container chartContainer = null!;
            private FillFlowContainer mostPlayedFlow = null!;

            public HistoricalPanel(LocalProfileStatistics stats, Action<BeatmapInfo> presentBeatmap)
            {
                this.stats = stats;
                this.presentBeatmap = presentBeatmap;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                // The game's own profile section (title with underline, rounded background), like the website profile.
                Children = new Drawable[]
                {
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 4),
                        Children = new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Children = new Drawable[]
                                {
                                    new SubsectionHeader(@"Play History"),
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(6, 0),
                                        Children = new Drawable[]
                                        {
                                            new PeriodButton(@"Months", false, byWeek),
                                            new PeriodButton(@"Weeks", true, byWeek),
                                        },
                                    },
                                },
                            },
                            chartContainer = new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Padding = new MarginPadding { Top = 10, Left = 20, Right = 40, Bottom = 10 },
                            },
                            new SubsectionHeader(@"Most Played Beatmaps", stats.MostPlayedCount)
                            {
                                Margin = new MarginPadding { Top = 15 },
                            },
                            mostPlayedFlow = new UpdatingFillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 4),
                            },
                        },
                    },
                };

                fillMostPlayed(0);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                byWeek.BindValueChanged(_ => updateChart(), true);
            }

            private void updateChart()
            {
                var values = (byWeek.Value ? stats.WeeklyPlays : stats.MonthlyPlays).ToArray();

                if (values.Length < 2)
                {
                    chartContainer.Child = createEmptyText(@"Play history appears after your first counted plays.");
                    return;
                }

                chartContainer.Child = new ProfileLineChart(@"Plays")
                {
                    TickDateFormat = byWeek.Value ? @"d MMM yyyy" : @"MMM yyyy",
                    TooltipDateFormat = byWeek.Value ? @"'Week of' d MMMM yyyy" : @"MMMM yyyy",
                    Values = values,
                };
            }

            [Resolved]
            private osu.Game.Database.RealmAccess realm { get; set; } = null!;

            private void fillMostPlayed(int step)
            {
                mostPlayedFlow.Clear();

                if (stats.MostPlayed.Count == 0)
                {
                    mostPlayedFlow.Add(createEmptyText(@"No plays yet in this mode."));
                    return;
                }

                appendPage(mostPlayedFlow, stats.MostPlayed, expansion_steps, 0, step, false, (adding, _, _) =>
                {
                    // The first rows were loaded with the statistics; "show more" loads the next beatmaps here.
                    LocalBeatmapEntry.Load(adding, realm);

                    foreach (var entry in adding)
                    {
                        var beatmap = entry.Beatmap;

                        // Beatmaps no longer in the database can't be shown (their plays still count towards the total).
                        if (beatmap == null)
                            continue;

                        mostPlayedFlow.Add(new MostPlayedRow(beatmap, entry.Plays) { Action = () => presentBeatmap(beatmap) });
                    }
                }, a => Schedule(a));
            }
        }

        /// <summary>
        /// "Months" / "Weeks" switch for the play history chart.
        /// </summary>
        private partial class PeriodButton : OsuClickableContainer
        {
            private readonly string text;
            private readonly bool weeks;
            private readonly Bindable<bool> byWeek;

            private Box background = null!;
            private OsuSpriteText label = null!;

            [Resolved]
            private OverlayColourProvider colours { get; set; } = null!;

            public PeriodButton(string text, bool weeks, Bindable<bool> byWeek)
            {
                this.text = text;
                this.weeks = weeks;
                this.byWeek = byWeek;

                AutoSizeAxes = Axes.X;
                Height = 26;
                Masking = true;
                CornerRadius = 13;
                Action = () => byWeek.Value = weeks;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Children = new Drawable[]
                {
                    background = new Box { RelativeSizeAxes = Axes.Both },
                    label = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Text = text,
                        Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                        Margin = new MarginPadding { Horizontal = 14 },
                    },
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                byWeek.BindValueChanged(_ => updateState(), true);
            }

            private void updateState()
            {
                bool selected = byWeek.Value == weeks;
                background.FadeColour(selected ? colours.Highlight1 : IsHovered ? colours.Background2 : colours.Background3, 150);
                label.FadeColour(selected ? Color4.White : colours.Content2, 150);
            }

            protected override bool OnHover(HoverEvent e)
            {
                updateState();
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                updateState();
                base.OnHoverLost(e);
            }
        }

        /// <summary>
        /// One most played beatmap: background, "title [difficulty] by artist", "mapped by …", and ▶ play count. Click: show it in song select.
        /// </summary>
        private partial class MostPlayedRow : ProfileListRow
        {
            protected override float HoverAlpha => 0.06f;

            private readonly BeatmapInfo beatmap;
            private readonly long plays;

            public MostPlayedRow(BeatmapInfo beatmap, long plays)
            {
                this.beatmap = beatmap;
                this.plays = plays;

                RelativeSizeAxes = Axes.X;
                Height = 60;
                Masking = true;
                CornerRadius = 8;
                TooltipText = @"Show in song select";
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colours, OsuColour osuColour)
            {
                var metadata = beatmap.Metadata;

                // One cached picture per row (see ScoreRow), redrawn only when the row changes (hover, the thumbnail loading).
                Child = new CachedDrawBuffer
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        // Website item colours: lighter than the section behind it.
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = colours.Background2,
                        },
                        CreateHoverBox(),
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            ColumnDimensions = new[]
                            {
                                new Dimension(GridSizeMode.Absolute, 80),
                                new Dimension(GridSizeMode.Absolute, 12),
                                new Dimension(),
                                new Dimension(GridSizeMode.AutoSize),
                            },
                            Content = new[]
                            {
                                new Drawable[]
                                {
                                    new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Masking = true,
                                        CornerRadius = 8,
                                        // Loaded once the row has been on screen briefly, dropped a while after it left (like the game's own background sprites).
                                        Child = new DelayedLoadUnloadWrapper(() => new BeatmapThumbnail(beatmap), 500, 10000)
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                        },
                                    },
                                    Empty(),
                                    new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Direction = FillDirection.Vertical,
                                        Children = new Drawable[]
                                        {
                                            new OsuTextFlowContainer(t => t.Font = OsuFont.GetFont(size: 17, weight: FontWeight.Bold))
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                            }.With(f =>
                                            {
                                                // Like the website: just the song title here (the artist only follows after "by").
                                                f.AddText(new RomanisableString(metadata.TitleUnicode, metadata.Title));
                                                f.AddText($@" [{beatmap.DifficultyName}] ");
                                                f.AddText($@"by {metadata.Artist}", t => t.Font = OsuFont.GetFont(size: 17, weight: FontWeight.Regular));
                                            }),
                                            new FillFlowContainer
                                            {
                                                AutoSizeAxes = Axes.Both,
                                                Direction = FillDirection.Horizontal,
                                                Children = new Drawable[]
                                                {
                                                    new OsuSpriteText
                                                    {
                                                        Text = @"mapped by ",
                                                        Font = OsuFont.GetFont(size: 12),
                                                        Colour = colours.Foreground1,
                                                    },
                                                    new MapperLink(metadata.Author),
                                                },
                                            },
                                        },
                                    },
                                    new FillFlowContainer
                                    {
                                        AutoSizeAxes = Axes.Both,
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(5, 0),
                                        Margin = new MarginPadding { Horizontal = 15 },
                                        Colour = osuColour.Yellow,
                                        Children = new Drawable[]
                                        {
                                            new SpriteIcon
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Icon = FontAwesome.Solid.Play,
                                                Size = new Vector2(14),
                                            },
                                            new OsuSpriteText
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Text = plays.ToString(@"N0"),
                                                Font = OsuFont.GetFont(size: 22, weight: FontWeight.Regular),
                                                // Text sits low in its box (room below the baseline): lift the digits to the arrow's middle.
                                                Y = -4,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                };
            }
        }

        /// <summary>
        /// The mapper's name; clicking it opens their profile (needs the online account for lookups when a local profile is active).
        /// </summary>
        private partial class MapperLink : OsuHoverContainer
        {
            private readonly osu.Game.Models.RealmUser author;

            [Resolved]
            private OsuGame? game { get; set; }

            public MapperLink(osu.Game.Models.RealmUser author)
            {
                this.author = author;
                AutoSizeAxes = Axes.Both;
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colours)
            {
                IdleColour = colours.Light2;
                HoverColour = colours.Light1;

                Child = new OsuSpriteText
                {
                    Text = author.Username,
                    Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                };

                // Every mapper is clickable: by their online ID, or by name for beatmaps that don't store it.
                if (!string.IsNullOrEmpty(author.Username))
                {
                    TooltipText = @"View profile";
                    Action = () => game?.ShowUser(new APIUser { Id = author.OnlineID > 1 ? author.OnlineID : 1, Username = author.Username }); // ID 1: looked up by name
                }
            }
        }

        /// <summary>
        /// A "Most Played" row's picture: the beatmap's background shrunk to thumbnail size (see <see cref="BeatmapThumbnails"/>),
        /// instead of the full-size background (up to about 8 MB on the GPU each, for an 80×60 picture).
        /// </summary>
        private partial class BeatmapThumbnail : Sprite
        {
            private readonly BeatmapInfo beatmap;

            public BeatmapThumbnail(BeatmapInfo beatmap)
            {
                this.beatmap = beatmap;

                RelativeSizeAxes = Axes.Both;
                FillMode = FillMode.Fill;
                Anchor = Anchor.Centre;
                Origin = Anchor.Centre;
            }

            [BackgroundDependencyLoader]
            private void load(GameHost host, Storage storage)
            {
                Texture = BeatmapThumbnails.Get(host, storage, beatmap);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                this.FadeInFromZero(400, Easing.OutQuint);
            }
        }

        /// <summary>
        /// Beatmap backgrounds shrunk to <see cref="max_height"/> once, kept while any row shows them (shared between rows and page refreshes).
        /// </summary>
        private static class BeatmapThumbnails
        {
            /// <summary>
            /// Twice the row's picture height, for high-DPI screens.
            /// </summary>
            private const int max_height = 120;

            private static readonly ConditionalWeakTable<GameHost, LargeTextureStore> stores = new ConditionalWeakTable<GameHost, LargeTextureStore>();

            public static Texture? Get(GameHost host, Storage storage, BeatmapInfo beatmap)
            {
                string? file = beatmap.Metadata?.BackgroundFile;

                if (string.IsNullOrEmpty(file) || beatmap.BeatmapSet == null)
                    return null;

                string? path = beatmap.BeatmapSet.GetPathForFile(file);

                if (path == null)
                    return null;

                LargeTextureStore store;

                lock (stores)
                {
                    store = stores.GetValue(host, h => new LargeTextureStore(h.Renderer,
                        new ShrinkingTextureLoaderStore(h.CreateTextureLoaderStore(new StorageBackedResourceStore(storage.GetStorageForDirectory(@"files"))))));
                }

                try
                {
                    return store.Get(path);
                }
                catch (Exception e)
                {
                    Logger.Log($@"Patchsu: could not load the background of {beatmap} for its thumbnail: {e.Message}");
                    return null;
                }
            }

            private class ShrinkingTextureLoaderStore : IResourceStore<TextureUpload>
            {
                private readonly IResourceStore<TextureUpload> textureStore;

                public ShrinkingTextureLoaderStore(IResourceStore<TextureUpload> textureStore)
                {
                    this.textureStore = textureStore;
                }

                public TextureUpload Get(string name)
                {
                    var upload = textureStore.Get(name);
                    return upload == null ? null! : shrink(upload);
                }

                public async Task<TextureUpload> GetAsync(string name, CancellationToken cancellationToken = default)
                {
                    var upload = await textureStore.GetAsync(name, cancellationToken).ConfigureAwait(false);
                    return upload == null ? null! : shrink(upload);
                }

                private static TextureUpload shrink(TextureUpload upload)
                {
                    if (upload.Height <= max_height)
                        return upload;

                    var image = SixLabors.ImageSharp.Image.LoadPixelData(upload.Data, upload.Width, upload.Height);
                    int width = Math.Max(1, (int)Math.Round((double)upload.Width * max_height / upload.Height));

                    // The full-size upload is no longer used.
                    upload.Dispose();

                    image.Mutate(i => i.Resize(width, max_height));
                    return new TextureUpload(image);
                }

                public Stream? GetStream(string name) => textureStore.GetStream(name);

                public IEnumerable<string> GetAvailableResources() => textureStore.GetAvailableResources();

                public void Dispose() => textureStore.Dispose();
            }
        }
}
}
