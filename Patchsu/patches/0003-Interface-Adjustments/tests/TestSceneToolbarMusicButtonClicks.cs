//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Moq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Mixing;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Audio.Effects;
using osu.Game.Graphics.Containers;
using osu.Game.Overlays;
using osu.Game.Overlays.Toolbar;
using osu.Game.Patchsu;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Menus
{
    /// <summary>
    /// Patchsu patch 3: middle-click the toolbar music button mutes the music volume (muted icon), right-click ducks the music.
    /// </summary>
    public partial class TestSceneToolbarMusicButtonClicks : OsuManualInputManagerTestScene
    {
        [Resolved]
        private AudioManager audio { get; set; } = null!;

        [Cached]
        private readonly NowPlayingOverlay nowPlayingOverlay = new NowPlayingOverlay();

        [Cached]
        private readonly VolumeOverlay volumeOverlay = new VolumeOverlay();

        private readonly Mock<TestSceneToolbar.TestNotificationOverlay> notifications = new Mock<TestSceneToolbar.TestNotificationOverlay>();

        private Toolbar toolbar = null!;
        private ToolbarMusicButton button = null!;
        private TemporaryNativeStorage? tempStorage;

        [BackgroundDependencyLoader]
        private void load()
        {
            Dependencies.CacheAs<INotificationOverlay>(notifications.Object);
            notifications.SetupGet(n => n.UnreadCount).Returns(new osu.Framework.Bindables.BindableInt());
        }

        private void recreateToolbar()
        {
            Remove(nowPlayingOverlay, false);
            Remove(volumeOverlay, false);
            Children = new Drawable[]
            {
                nowPlayingOverlay,
                volumeOverlay,
                toolbar = new Toolbar { State = { Value = Visibility.Visible } },
            };
        }

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("set music volume", () => audio.VolumeTrack.Value = 0.6);
            AddStep("don't swap clicks", () => LocalInterfaceSettings.GetSwapMusicButtonClicks().Value = false);
            AddStep("create toolbar", recreateToolbar);
            AddStep("find button", () => button = toolbar.ChildrenOfType<ToolbarMusicButton>().Single());
            AddStep("hover button", () => InputManager.MoveMouseTo(button));
        }

        private IconUsage shownIcon => button.ChildrenOfType<SpriteIcon>().First().Icon;

        private int duckCount => ((IList)typeof(MusicController).GetField("duckOperations", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(MusicController)!).Count;

        private int duckFilterCutoff => ((AudioFilter)typeof(MusicController).GetField("audioDuckFilter", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(MusicController)!).Cutoff;

        [Test]
        public void TestMiddleClickMutesMusicVolume()
        {
            AddStep("middle click", () => InputManager.Click(MouseButton.Middle));
            AddAssert("music volume 0", () => audio.VolumeTrack.Value, () => Is.EqualTo(0));
            AddUntilStep("muted icon", () => shownIcon, () => Is.EqualTo(FontAwesome.Solid.VolumeMute));
            AddStep("middle click", () => InputManager.Click(MouseButton.Middle));
            AddAssert("music volume restored", () => audio.VolumeTrack.Value, () => Is.EqualTo(0.6).Within(0.001));
            AddUntilStep("music icon", () => shownIcon, () => Is.EqualTo(nowPlayingOverlay.Icon));
            AddAssert("not ducked", () => duckCount, () => Is.EqualTo(0));
        }

        [Test]
        public void TestRightClickDucksMusic()
        {
            AddStep("right click", () => InputManager.Click(MouseButton.Right));
            AddAssert("ducked", () => duckCount, () => Is.EqualTo(1));
            AddAssert("music volume unchanged", () => audio.VolumeTrack.Value, () => Is.EqualTo(0.6).Within(0.001));
            AddStep("right click", () => InputManager.Click(MouseButton.Right));
            AddUntilStep("not ducked", () => duckCount, () => Is.EqualTo(0));
            AddStep("right click", () => InputManager.Click(MouseButton.Right));
            AddAssert("ducked", () => duckCount, () => Is.EqualTo(1));
            AddStep("dispose toolbar", () => Remove(toolbar, true));
            AddUntilStep("duck released", () => duckCount, () => Is.EqualTo(0));
        }

        [Test]
        public void TestMuffledTrackChanges()
        {
            var mixerProperty = typeof(IAudioChannel).GetProperty("Mixer", BindingFlags.Instance | BindingFlags.NonPublic)!;
            AudioMixer? currentMixer() => (AudioMixer?)mixerProperty.GetValue(Beatmap.Value.Track);
            AudioMixer? alternate = null;

            AddStep("muffle", () => InputManager.Click(MouseButton.Right));
            AddUntilStep("both filters muffled", () => MusicController.ChildrenOfType<AudioFilter>().Count(f => f.Cutoff == 300), () => Is.EqualTo(2));
            AddStep("change preview", MusicController.ReloadCurrentTrack);
            AddUntilStep("separate mixer", () => (alternate = currentMixer()) != null && alternate != audio.TrackMixer);
            AddStep("change preview again", MusicController.ReloadCurrentTrack);
            AddUntilStep("different mixer", () => currentMixer() != alternate);
            AddStep("change preview once more", MusicController.ReloadCurrentTrack);
            AddUntilStep("reuse mixer", () => currentMixer() == alternate);

            AddStep("unmuffle", () => InputManager.Click(MouseButton.Right));
            AddUntilStep("track back on music mixer", () => currentMixer() == audio.TrackMixer);
            AddUntilStep("extra mixer disposed", () => alternate!.IsDisposed);
            AddAssert("normal cutoff", () => duckFilterCutoff, () => Is.EqualTo(AudioFilter.MAX_LOWPASS_CUTOFF));
        }

        [Test]
        public void TestToolbarHidingKeepsDuckAndMute()
        {
            AddStep("right click", () => InputManager.Click(MouseButton.Right));
            AddStep("hide toolbar", () => toolbar.Hide());
            AddWaitStep("wait", 5);
            AddAssert("still ducked", () => duckCount, () => Is.EqualTo(1));
            AddStep("show toolbar", () => toolbar.Show());
            AddStep("middle click", () => InputManager.Click(MouseButton.Middle));
            AddStep("hide toolbar", () => toolbar.Hide());
            AddAssert("still muted", () => audio.VolumeTrack.Value, () => Is.EqualTo(0));
            AddStep("show toolbar", () => toolbar.Show());
            AddStep("middle click", () => InputManager.Click(MouseButton.Middle));
        }

        [Test]
        public void TestSwappedClicks()
        {
            AddStep("swap clicks", () => LocalInterfaceSettings.GetSwapMusicButtonClicks().Value = true);
            AddStep("middle click", () => InputManager.Click(MouseButton.Middle));
            AddAssert("ducked", () => duckCount, () => Is.EqualTo(1));
            AddAssert("music volume unchanged", () => audio.VolumeTrack.Value, () => Is.EqualTo(0.6).Within(0.001));
            AddStep("right click", () => InputManager.Click(MouseButton.Right));
            AddAssert("music volume 0", () => audio.VolumeTrack.Value, () => Is.EqualTo(0));
            AddUntilStep("not ducked", () => duckCount, () => Is.EqualTo(0));
            AddStep("right click", () => InputManager.Click(MouseButton.Right));
            AddAssert("music volume restored", () => audio.VolumeTrack.Value, () => Is.EqualTo(0.6).Within(0.001));
            AddStep("don't swap clicks", () => LocalInterfaceSettings.GetSwapMusicButtonClicks().Value = false);
        }

        [Test]
        public void TestMuteReplacesDuck()
        {
            AddStep("right click", () => InputManager.Click(MouseButton.Right));
            AddAssert("ducked", () => duckCount, () => Is.EqualTo(1));
            AddStep("middle click", () => InputManager.Click(MouseButton.Middle));
            AddAssert("music volume 0", () => audio.VolumeTrack.Value, () => Is.EqualTo(0));
            AddUntilStep("not ducked", () => duckCount, () => Is.EqualTo(0));
            AddStep("middle click", () => InputManager.Click(MouseButton.Middle));
            AddAssert("music volume restored", () => audio.VolumeTrack.Value, () => Is.EqualTo(0.6).Within(0.001));
            AddAssert("still not ducked", () => duckCount, () => Is.EqualTo(0));
            AddUntilStep("icon not dimmed", () => button.ChildrenOfType<ConstrainedIconContainer>().First().Alpha, () => Is.EqualTo(1).Within(0.01f));
        }

        [Test]
        public void TestDuckReplacesMute()
        {
            double normalAggregate = 0;
            float initialWidth = 0;
            float minWidth = float.MaxValue;
            int maxSpriteIcons = 0;
            float maxNoteAlphaAfterSwap = 0;
            float minSpriteY = 0;
            float maxSpriteY = 0;
            bool iconEverNonPresent = false;
            Action<Drawable>? onButtonUpdate = null;

            AddStep("record initial state", () =>
            {
                normalAggregate = audio.Tracks.AggregateVolume.Value;
                initialWidth = button.DrawWidth;
            });
            AddStep("middle click", () => InputManager.Click(MouseButton.Middle));
            AddAssert("music volume 0", () => audio.VolumeTrack.Value, () => Is.EqualTo(0));
            AddUntilStep("muted icon", () => shownIcon, () => Is.EqualTo(FontAwesome.Solid.VolumeMute));
            int cutoffWhenUnmuted = -1;
            double aggregateVolumeWhenUnmuted = -1;
            Action<ValueChangedEvent<double>>? onVolumeChanged = null;
            AddStep("right click", () =>
            {
                var iconContainer = button.ChildrenOfType<ConstrainedIconContainer>().First();
                onButtonUpdate = _ =>
                {
                    minWidth = Math.Min(minWidth, button.DrawWidth);
                    var sprites = button.ChildrenOfType<SpriteIcon>().ToList();
                    maxSpriteIcons = Math.Max(maxSpriteIcons, sprites.Count);
                    if (sprites.Count > 0)
                    {
                        minSpriteY = Math.Min(minSpriteY, sprites[0].Y);
                        maxSpriteY = Math.Max(maxSpriteY, sprites[0].Y);
                    }
                    if (!iconContainer.IsPresent)
                        iconEverNonPresent = true;
                    if (shownIcon.Equals(nowPlayingOverlay.Icon))
                        maxNoteAlphaAfterSwap = Math.Max(maxNoteAlphaAfterSwap, iconContainer.Alpha);
                };
                button.OnUpdate += onButtonUpdate;

                onVolumeChanged = v =>
                {
                    if (v.NewValue > 0)
                    {
                        cutoffWhenUnmuted = duckFilterCutoff;
                        aggregateVolumeWhenUnmuted = audio.Tracks.AggregateVolume.Value;
                    }
                };
                audio.VolumeTrack.ValueChanged += onVolumeChanged;
                InputManager.Click(MouseButton.Right);
            });
            AddAssert("music volume restored", () => audio.VolumeTrack.Value, () => Is.EqualTo(0.6).Within(0.001));
            AddStep("unsubscribe volume check", () => audio.VolumeTrack.ValueChanged -= onVolumeChanged);
            AddAssert("cutoff ducked before unmute", () => cutoffWhenUnmuted, () => Is.EqualTo(300));
            AddAssert("output held silent at unmute", () => aggregateVolumeWhenUnmuted, () => Is.EqualTo(0));
            AddAssert("ducked", () => duckCount, () => Is.EqualTo(1));
            AddUntilStep("output faded in", () => audio.Tracks.AggregateVolume.Value, () => Is.EqualTo(normalAggregate).Within(0.01));
            AddUntilStep("music icon swapped", () => shownIcon, () => Is.EqualTo(nowPlayingOverlay.Icon));
            AddUntilStep("icon dimmed", () => button.ChildrenOfType<ConstrainedIconContainer>().First().Alpha, () => Is.EqualTo(0.35f).Within(0.01f));
            AddUntilStep("icon settled at y=0", () => button.ChildrenOfType<SpriteIcon>().First().Y, () => Is.EqualTo(0).Within(0.01f));
            AddStep("stop monitoring button", () => button.OnUpdate -= onButtonUpdate);
            AddAssert("button width never collapsed", () => minWidth, () => Is.EqualTo(initialWidth).Within(0.1f));
            AddAssert("icon always present", () => iconEverNonPresent, () => Is.False);
            AddAssert("single sprite icon", () => maxSpriteIcons, () => Is.EqualTo(1));
            AddAssert("icon slid up out", () => minSpriteY, () => Is.LessThan(-1f));
            AddAssert("icon slid up in", () => maxSpriteY, () => Is.GreaterThan(1f));
            AddAssert("note never flashed bright", () => maxNoteAlphaAfterSwap, () => Is.LessThanOrEqualTo(0.36f));
            AddStep("right click", () => InputManager.Click(MouseButton.Right));
            AddUntilStep("not ducked", () => duckCount, () => Is.EqualTo(0));
            AddAssert("music volume unchanged", () => audio.VolumeTrack.Value, () => Is.EqualTo(0.6).Within(0.001));
        }

        [Test]
        public void TestMiddleClickMutePersistsAcrossRelaunch()
        {
            AddStep("load persistent settings", () =>
            {
                tempStorage?.Dispose();
                tempStorage = new TemporaryNativeStorage($"{nameof(TestMiddleClickMutePersistsAcrossRelaunch)}-{Guid.NewGuid():N}");
                PatchsuSettings.Load(tempStorage);
                audio.VolumeTrack.Value = 0.35;
                recreateToolbar();
            });
            AddStep("find and hover button", () =>
            {
                button = toolbar.ChildrenOfType<ToolbarMusicButton>().Single();
                InputManager.MoveMouseTo(button);
            });
            AddStep("middle click to mute", () => InputManager.Click(MouseButton.Middle));
            AddAssert("music volume 0", () => audio.VolumeTrack.Value, () => Is.EqualTo(0));
            AddAssert("pre-mute volume saved", () => LocalInterfaceSettings.GetMusicVolumeBeforeMute().Value, () => Is.EqualTo(0.35).Within(0.001));

            AddStep("simulate relaunch while muted", () =>
            {
                PatchsuSettings.Current.Flush();
                PatchsuSettings.Load(tempStorage!);
                recreateToolbar();
            });
            AddStep("find and hover new button", () =>
            {
                button = toolbar.ChildrenOfType<ToolbarMusicButton>().Single();
                InputManager.MoveMouseTo(button);
            });
            AddAssert("still muted after relaunch", () => audio.VolumeTrack.Value, () => Is.EqualTo(0));
            AddAssert("muted icon after relaunch", () => shownIcon, () => Is.EqualTo(FontAwesome.Solid.VolumeMute));

            AddStep("middle click to unmute", () => InputManager.Click(MouseButton.Middle));
            AddAssert("original volume restored", () => audio.VolumeTrack.Value, () => Is.EqualTo(0.35).Within(0.001));
            AddAssert("saved volume cleared", () => LocalInterfaceSettings.GetMusicVolumeBeforeMute().Value, () => Is.EqualTo(0));

            AddStep("verify cleared on disk and clean up", () =>
            {
                PatchsuSettings.Current.Flush();
                PatchsuSettings.Load(tempStorage!);
                Assert.That(LocalInterfaceSettings.GetMusicVolumeBeforeMute().Value, Is.EqualTo(0));
                PatchsuSettings.Load(null!);
                tempStorage!.Dispose();
                tempStorage = null;
            });
        }

        [Test]
        public void TestRightClickDuckAfterRelaunchRestoresSavedVolume()
        {
            AddStep("set music volume 0.4", () => audio.VolumeTrack.Value = 0.4);
            AddStep("middle click to mute", () => InputManager.Click(MouseButton.Middle));
            AddAssert("music volume 0", () => audio.VolumeTrack.Value, () => Is.EqualTo(0));

            AddStep("recreate toolbar while muted", recreateToolbar);
            AddStep("find and hover new button", () =>
            {
                button = toolbar.ChildrenOfType<ToolbarMusicButton>().Single();
                InputManager.MoveMouseTo(button);
            });
            AddStep("right click to duck", () => InputManager.Click(MouseButton.Right));
            AddAssert("original volume restored", () => audio.VolumeTrack.Value, () => Is.EqualTo(0.4).Within(0.001));
            AddAssert("ducked", () => duckCount, () => Is.EqualTo(1));
            AddAssert("saved volume cleared", () => LocalInterfaceSettings.GetMusicVolumeBeforeMute().Value, () => Is.EqualTo(0));
            AddStep("right click to unduck", () => InputManager.Click(MouseButton.Right));
            AddUntilStep("not ducked", () => duckCount, () => Is.EqualTo(0));
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (tempStorage != null)
            {
                PatchsuSettings.Load(null!);
                tempStorage.Dispose();
                tempStorage = null;
            }
        }
    }
}
