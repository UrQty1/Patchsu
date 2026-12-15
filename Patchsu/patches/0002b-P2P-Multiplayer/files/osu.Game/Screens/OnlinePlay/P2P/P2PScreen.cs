//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game.Graphics;
using osu.Game.Graphics.Backgrounds;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.LocalProfiles;
using osu.Game.Online.API;
using osu.Game.Online.P2P;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Screens.Backgrounds;
using osu.Game.Screens.OnlinePlay.Matchmaking.Match;
using osu.Game.Screens.Ranking;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.OnlinePlay.P2P
{
    /// <summary>
    /// Patchsu: P2P multiplayer lobby (LAN test). Entering opens a lobby on this machine; its code lets others join.
    /// Everyone else in the lobby floats around your own avatar.
    /// </summary>
    public partial class P2PScreen : OsuScreen
    {
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Purple);

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private Clipboard clipboard { get; set; } = null!;

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        [Resolved]
        private LocalProfileManager? localProfiles { get; set; }

        private P2PLobby? lobby;
        private string? hostCode;

        /// <summary>
        /// What "Your code" shows. The box can be selected and copied from, but anything typed into it is put back.
        /// </summary>
        private string shownCode = string.Empty;

        private FormTextBox codeBox = null!;
        private FormTextBox joinBox = null!;
        private RoundedButton connectButton = null!;
        private Container peersContainer = null!;

        private Header header = null!;
        private Drawable notice = null!;
        private Drawable leftColumn = null!;
        private Drawable centre = null!;
        private Drawable infoPanel = null!;

        private readonly Dictionary<int, P2PFloatingAvatar> peerAvatars = new Dictionary<int, P2PFloatingAvatar>();

        protected override BackgroundScreen CreateBackground() => new P2PBackground();

        [BackgroundDependencyLoader]
        private void load(OsuColour colours)
        {
            OsuTextFlowContainer info;

            InternalChildren = new Drawable[]
            {
                header = new Header("Multiplayer · P2P", null),
                notice = new CircularContainer
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Y = Header.HEIGHT + 10,
                    AutoSizeAxes = Axes.Both,
                    Masking = true,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = colours.Yellow,
                        },
                        new FillFlowContainer
                        {
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(8, 0),
                            Padding = new MarginPadding { Horizontal = 16, Vertical = 6 },
                            Children = new Drawable[]
                            {
                                new SpriteIcon
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Icon = FontAwesome.Solid.Fire,
                                    Size = new Vector2(16),
                                    Colour = Color4.Black,
                                },
                                new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Text = "This feature is very early in development",
                                    Font = OsuFont.Default.With(size: 18, weight: FontWeight.SemiBold),
                                    Colour = Color4.Black,
                                },
                            }
                        }
                    }
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    // Same space above and below, so the content sits in the middle of the screen.
                    Padding = new MarginPadding { Vertical = Header.HEIGHT + 50, Horizontal = 20 },
                    ColumnDimensions = new[]
                    {
                        new Dimension(GridSizeMode.Absolute, 320),
                        new Dimension(),
                        new Dimension(GridSizeMode.Absolute, 340),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            leftColumn = new FillFlowContainer
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 20),
                                Children = new[]
                                {
                                    createPanel(new RoundedButton
                                        {
                                            Anchor = Anchor.TopCentre,
                                            Origin = Anchor.TopCentre,
                                            Width = 200,
                                            Text = "Create Code",
                                            Action = showCode,
                                        },
                                        codeBox = new FormTextBox
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Caption = "Your code",
                                            HintText = "Share it with the people who should join you. Copied when created.",
                                        }),
                                    createPanel(joinBox = new FormTextBox
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Caption = "Code",
                                            HintText = "The code of the person you want to join.",
                                            LengthLimit = 9,
                                        },
                                        connectButton = new RoundedButton
                                        {
                                            Anchor = Anchor.TopCentre,
                                            Origin = Anchor.TopCentre,
                                            Width = 200,
                                            Text = "Connect via Code",
                                            Action = connect,
                                        }),
                                }
                            },
                            centre = new Container
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                RelativeSizeAxes = Axes.Both,
                                Children = new Drawable[]
                                {
                                    peersContainer = new AspectContainer
                                    {
                                        Anchor = Anchor.Centre,
                                        Origin = Anchor.Centre,
                                        RelativeSizeAxes = Axes.Y,
                                        Height = 0.9f,
                                    },
                                    new MatchmakingAvatar(api.LocalUser.Value, true)
                                    {
                                        Anchor = Anchor.Centre,
                                        Origin = Anchor.Centre,
                                        Scale = new Vector2(4),
                                    },
                                }
                            },
                            infoPanel = new Container
                            {
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Masking = true,
                                CornerRadius = 10,
                                Children = new Drawable[]
                                {
                                    new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Colour = colourProvider.Background5,
                                        Alpha = 0.9f,
                                    },
                                    info = new OsuTextFlowContainer(s => s.Font = OsuFont.Default.With(size: 16))
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Padding = new MarginPadding(15),
                                        TextAnchor = Anchor.TopCentre,
                                        ParagraphSpacing = 0.4f,
                                    },
                                }
                            },
                        }
                    }
                },
            };

            info.AddParagraph("Whenever you enter this screen, it opens a server on your machine for people to connect via 8 symbol code you share.");
            info.AddParagraph("When they connect to you, they should appear as floating circle in a few seconds.");
            info.AddParagraph("If ", heading);
            info.AddText("NOTHING", s =>
            {
                heading(s);
                s.Font = s.Font.With(weight: FontWeight.Bold);
                s.Colour = colours.Pink;
            });
            info.AddText(" is happening:", heading);
            info.AddParagraph("1. Make sure Patchsu is not blocked by firewall");
            info.AddParagraph("2. Check if you have VPN on");
            info.AddParagraph("3. For now both of you have to be on the same network (LAN)");
            info.AddParagraph("Personal recommendations:", heading);
            info.AddParagraph("1. Login into your osu! account to download beatmaps directly from Bancho");
            info.AddParagraph("2. Hop in voice with your bro :)");

            static void heading(SpriteText s) => s.Font = OsuFont.Default.With(size: 24);
        }

        private Drawable createPanel(params Drawable[] content) => new Container
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Masking = true,
            CornerRadius = 10,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colourProvider.Background5,
                    Alpha = 0.9f,
                },
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 15),
                    Padding = new MarginPadding(20),
                    Children = content,
                }
            }
        };

        protected override void LoadComplete()
        {
            base.LoadComplete();

            codeBox.Current.BindValueChanged(v =>
            {
                if (v.NewValue != shownCode)
                    Schedule(() => codeBox.Current.Value = shownCode);
            });

            startHosting();
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);

            // Each part comes in from its own side, one after another (like ranked play's queue screen).
            appear(header, new Vector2(-30, 0), 0);
            appear(notice, new Vector2(0, -20), 100);
            appear(leftColumn, new Vector2(-60, 0), 150);
            appear(infoPanel, new Vector2(60, 0), 250);

            centre.ScaleTo(0.8f).FadeOut()
                  .Delay(200)
                  .ScaleTo(1, 1000, Easing.OutElasticHalf)
                  .FadeIn(500, Easing.OutQuint);
        }

        private static void appear(Drawable drawable, Vector2 offset, double delay)
        {
            var position = drawable.Position;

            drawable.MoveTo(position + offset).FadeOut()
                    .Delay(delay)
                    .MoveTo(position, 800, Easing.OutQuint)
                    .FadeIn(500, Easing.OutQuint);
        }

        private void setShownCode(string code)
        {
            shownCode = code;
            codeBox.Current.Value = code;
        }

        private P2PPeer createSelf()
        {
            var user = api.LocalUser.Value;
            byte[]? avatar = null;

            if (localProfiles != null && user.Id <= LocalProfilePolicy.LOCAL_PROFILE_ID_CEILING)
            {
                try
                {
                    string? file = localProfiles.Store.GetAvatarFile(user.Id);

                    if (file != null)
                    {
                        using var stream = localProfiles.Store.AvatarStorage.GetStream(file);

                        if (stream != null && stream.Length <= P2PLobby.MAX_AVATAR_SIZE)
                        {
                            using var memory = new MemoryStream();
                            stream.CopyTo(memory);
                            avatar = memory.ToArray();
                        }
                    }
                }
                catch (Exception e)
                {
                    Logger.Error(e, "P2P: couldn't read the profile picture");
                }
            }

            return new P2PPeer { Username = user.Username, UserId = user.Id, Avatar = avatar };
        }

        private void startHosting()
        {
            hostCode = null;
            setShownCode(string.Empty);

            try
            {
                setLobby(P2PLobby.Host(createSelf()));
                hostCode = P2PLobby.CreateCode();
            }
            catch (SocketException e)
            {
                setLobby(null);
                notifications?.Post(new SimpleErrorNotification { Text = $"Couldn't open a P2P lobby on port {P2PLobby.PORT}: {e.Message}" });
            }
        }

        private void showCode()
        {
            if (lobby?.IsHost != true)
                startHosting();

            if (hostCode == null)
            {
                notifications?.Post(new SimpleErrorNotification { Text = "Couldn't find your local network address." });
                return;
            }

            setShownCode(hostCode);
            clipboard.SetText(hostCode);
        }

        private void connect()
        {
            string code = joinBox.Current.Value;

            if (!P2PLobby.TryDecodeCode(code, out _))
            {
                notifications?.Post(new SimpleErrorNotification { Text = "This code is not valid." });
                return;
            }

            setLobby(null);
            connectButton.Enabled.Value = false;
            setShownCode(string.Empty);

            P2PLobby.JoinAsync(code, createSelf()).ContinueWith(t => Schedule(() =>
            {
                connectButton.Enabled.Value = true;

                if (t.IsCompletedSuccessfully)
                {
                    if (this.IsCurrentScreen())
                        setLobby(t.GetResultSafely());
                    else
                        t.GetResultSafely().Dispose();

                    return;
                }

                notifications?.Post(new SimpleErrorNotification { Text = $"Couldn't connect: {t.Exception?.GetBaseException().Message}" });
                startHosting();
            }));
        }

        private void setLobby(P2PLobby? newLobby)
        {
            lobby?.Dispose();
            lobby = newLobby;

            updatePeers(Array.Empty<P2PPeer>());

            if (newLobby == null)
                return;

            newLobby.PeersChanged += peers => Schedule(() =>
            {
                if (lobby == newLobby)
                    updatePeers(peers);
            });

            newLobby.Disconnected += () => Schedule(() =>
            {
                if (lobby != newLobby)
                    return;

                notifications?.Post(new SimpleNotification { Text = "Lost the connection to the lobby." });
                startHosting();
            });
        }

        private void updatePeers(IReadOnlyCollection<P2PPeer> peers)
        {
            foreach (int id in peerAvatars.Keys.Where(id => peers.All(p => p.Id != id)).ToArray())
            {
                // Ones still loading are dropped when they finish.
                if (peerAvatars[id].IsLoaded)
                    peerAvatars[id].FadeOut(500).Expire();

                peerAvatars.Remove(id);
            }

            foreach (var peer in peers.Where(p => !peerAvatars.ContainsKey(p.Id)))
            {
                var avatar = peerAvatars[peer.Id] = new P2PFloatingAvatar(peer);

                LoadComponentAsync(avatar, loaded =>
                {
                    if (peerAvatars.ContainsValue(loaded))
                        peersContainer.Add(loaded);
                    else
                        loaded.Dispose();
                });
            }
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            setLobby(null);

            this.FadeOut(250, Easing.OutQuint);
            leftColumn.MoveToX(-60, 400, Easing.OutQuint);
            infoPanel.MoveToX(60, 400, Easing.OutQuint);
            centre.ScaleTo(0.9f, 400, Easing.OutQuint);

            return base.OnExiting(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            lobby?.Dispose();
        }

        /// <summary>
        /// osu!'s own "bg2" background, slightly blurred and 40% darker, so the menu's light backgrounds don't show through.
        /// </summary>
        private partial class P2PBackground : BackgroundScreenCustom
        {
            public P2PBackground()
                : base(@"Backgrounds/bg2")
            {
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                var background = InternalChildren.OfType<Background>().Single();
                background.BlurTo(new Vector2(5));
                background.Colour = OsuColour.Gray(0.6f);
            }
        }
    }
}
