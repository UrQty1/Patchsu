//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Input.Bindings;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.Mods;
using osuTK;

namespace osu.Game.Practice
{
    public partial class PracticeSetupOverlay
    {
        [Resolved(canBeNull: true)]
        private BeatmapManager? beatmapManager { get; set; }

        [Resolved(canBeNull: true)]
        private RealmAccess? realmAccess { get; set; }

        [Resolved(canBeNull: true)]
        private INotificationOverlay? notifications { get; set; }

        [Resolved(canBeNull: true)]
        private IBeatmapUpdater? beatmapUpdater { get; set; }

        [Resolved(canBeNull: true)]
        private OsuGame? game { get; set; }

        private bool saveInProgress;

        internal SaveAsBeatmapButton SaveButton => saveAsBeatmapButton;

        private string getDefaultDifficultyName()
        {
            if (workingBeatmap == null || parts.Count == 0)
                return string.Empty;

            double totalMs = ModPractice.ComputePlayableDurationMs(mapLengthMs, parts, playIntro.Value, playGaps.Value, continueAfterLoop.Value);
            return PracticeBeatmapSaver.GetDefaultDifficultyName(workingBeatmap.BeatmapInfo.DifficultyName, parts, totalMs);
        }

        private void saveAsBeatmap(string difficultyName)
        {
            if (saveInProgress || beatmapManager == null || realmAccess == null || workingBeatmap == null)
                return;

            var mod = createPracticeMod();
            if (mod == null)
                return;

            string name = string.IsNullOrWhiteSpace(difficultyName) ? getDefaultDifficultyName() : difficultyName.Trim();
            var working = workingBeatmap;
            var saver = new PracticeBeatmapSaver(beatmapManager, realmAccess, beatmapUpdater);

            saveInProgress = true;
            saveAsBeatmapButton.Enabled.Value = false;

            Task.Factory.StartNew(() => runSave(saver, working, mod, name), TaskCreationOptions.LongRunning)
                .ContinueWith(_ => Schedule(() =>
                {
                    saveInProgress = false;
                    saveAsBeatmapButton.Enabled.Value = true;
                }));
        }

        internal Task SaveAsBeatmapForTest(string difficultyName, DecodedPcmAudio pcm)
        {
            if (saveInProgress || beatmapManager == null || realmAccess == null || workingBeatmap == null)
                return Task.CompletedTask;

            var mod = createPracticeMod();
            if (mod == null)
                return Task.CompletedTask;

            string name = string.IsNullOrWhiteSpace(difficultyName) ? getDefaultDifficultyName() : difficultyName.Trim();
            var working = workingBeatmap;
            var saver = new PracticeBeatmapSaver(beatmapManager, realmAccess, beatmapUpdater);
            return Task.Run(() => runSave(saver, working, mod, name, pcm));
        }

        private void runSave(PracticeBeatmapSaver saver, WorkingBeatmap working, ModPractice mod, string name, DecodedPcmAudio? predecodedPcm = null)
        {
            ProgressNotification? notification = null;

            try
            {
                var pcm = predecodedPcm ?? PracticeAudioCache.GetOrDecode(working) ?? throw new InvalidOperationException(@"the beatmap audio couldn't be decoded");

                if (saver.FindDuplicate(working, mod, pcm) is BeatmapInfo existing)
                {
                    postDuplicateNotification(existing);
                    return;
                }

                notification = new ProgressNotification
                {
                    Text = $@"Saving practice difficulty ""{name}""...",
                    State = ProgressNotificationState.Active,
                };
                notifications?.Post(notification);

                var progressNotification = notification;
                var result = saver.Save(working, mod, name, pcm, p => progressNotification.Progress = p, notification.CancellationToken);

                if (result.Kind == PracticeBeatmapSaver.SaveResultKind.Duplicate)
                {
                    notification.State = ProgressNotificationState.Cancelled;
                    postDuplicateNotification(result.Beatmap);
                    return;
                }

                string title = result.Beatmap.Metadata.Title;
                string completionText = result.Kind == PracticeBeatmapSaver.SaveResultKind.CreatedSet
                    ? $@"Created ""{title}"" with ""{result.Beatmap.DifficultyName}""."
                    : $@"Added ""{result.Beatmap.DifficultyName}"" to ""{title}"".";

                if (createPresentBeatmapAction(result.Beatmap.ID) is Func<bool> clickAction)
                {
                    completionText += @" Click to view.";
                    notification.CompletionClickAction = clickAction;
                }

                notification.CompletionText = completionText;
                notification.State = ProgressNotificationState.Completed;
            }
            catch (OperationCanceledException) when (notification?.CancellationToken.IsCancellationRequested == true)
            {
            }
            catch (Exception e)
            {
                if (notification != null)
                    notification.State = ProgressNotificationState.Cancelled;

                Logger.Error(e, $@"Couldn't save the practice beatmap: {e.Message}");
            }
        }

        private void postDuplicateNotification(BeatmapInfo existing)
        {
            string text = $@"""{existing.DifficultyName}"" already exists in ""{existing.Metadata.Title}"".";
            var clickAction = createPresentBeatmapAction(existing.ID);
            if (clickAction != null)
                text += @" Click to view.";

            notifications?.Post(new SimpleNotification
            {
                Text = text,
                Activated = clickAction,
            });
        }

        private Func<bool>? createPresentBeatmapAction(Guid beatmapId)
        {
            var targetGame = game;
            var targetRealm = realmAccess;
            if (targetGame == null || targetRealm == null)
                return null;

            var overlayRef = new WeakReference<PracticeSetupOverlay>(this);

            return () =>
            {
                // Re-query Realm so the set hash is still current even if more difficulties were added afterwards.
                var beatmapSet = targetRealm.Run(r =>
                {
                    var beatmap = r.Find<BeatmapInfo>(beatmapId);
                    return beatmap?.BeatmapSet is { DeletePending: false } set ? set.Detach() : null;
                });

                if (beatmapSet == null)
                    return true;

                if (overlayRef.TryGetTarget(out var overlay))
                    overlay.hideForBeatmapChange();

                targetGame.PresentBeatmap(beatmapSet, b => b.ID == beatmapId);
                return true;
            };
        }

        internal partial class SaveAsBeatmapButton : RoundedButton, IHasPopover
        {
            public Func<string>? DefaultName { get; init; }

            public Action<string>? Confirmed { get; init; }

            private SaveAsBeatmapPopover? popover;

            public bool IsPopoverOpen => popover?.State.Value == Visibility.Visible;

            internal SaveAsBeatmapPopover? CurrentPopover => popover;

            public SaveAsBeatmapButton()
            {
                Action = this.ShowPopover;
            }

            public void ClosePopover()
            {
                if (IsPopoverOpen)
                    this.HidePopover();
            }

            public Popover GetPopover() => popover = new SaveAsBeatmapPopover(DefaultName?.Invoke() ?? string.Empty, name =>
            {
                this.HidePopover();
                Confirmed?.Invoke(name);
            }, this.HidePopover);
        }

        internal partial class SaveAsBeatmapPopover : OsuPopover
        {
            private readonly FormTextBox nameBox;
            private readonly RoundedButton confirmButton;
            private readonly RoundedButton cancelButton;
            private readonly Action<string> confirmed;

            internal string NameText => nameBox.Current.Value;

            public SaveAsBeatmapPopover(string defaultName, Action<string> confirmed, Action cancelled)
            {
                this.confirmed = confirmed;

                Child = new FillFlowContainer
                {
                    Width = 320,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 10),
                    Children = new Drawable[]
                    {
                        nameBox = new FormTextBox
                        {
                            Caption = @"Difficulty name",
                            HintText = @"Saved as a new difficulty in a local ""[Practice]"" copy of this beatmap set.",
                            SelectAllOnFocus = true,
                            Current = { Value = defaultName },
                        },
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                            ColumnDimensions = new[]
                            {
                                new Dimension(),
                                new Dimension(GridSizeMode.Absolute, 10),
                                new Dimension(),
                            },
                            Content = new[]
                            {
                                new Drawable[]
                                {
                                    confirmButton = new RoundedButton
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        Height = 38,
                                        Text = @"Confirm",
                                        Action = confirm,
                                    },
                                    Empty(),
                                    cancelButton = new RoundedButton
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        Height = 38,
                                        Text = @"Cancel",
                                        Action = cancelled,
                                    },
                                },
                            },
                        },
                    },
                };
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                cancelButton.BackgroundColour = colourProvider.Background3;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                nameBox.Current.BindValueChanged(e => confirmButton.Enabled.Value = !string.IsNullOrWhiteSpace(e.NewValue), true);
                ScheduleAfterChildren(() => nameBox.TriggerClick());
            }

            public override bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
            {
                if (e.Action == GlobalAction.Select && !e.Repeat)
                {
                    confirmButton.TriggerClick();
                    return true;
                }

                return base.OnPressed(e);
            }

            private void confirm()
            {
                if (!string.IsNullOrWhiteSpace(nameBox.Current.Value))
                    confirmed(nameBox.Current.Value);
            }
        }
    }
}
