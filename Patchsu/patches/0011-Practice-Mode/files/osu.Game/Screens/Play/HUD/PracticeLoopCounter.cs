//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.ComponentModel;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Configuration;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Practice;
using osu.Game.Skinning;

namespace osu.Game.Screens.Play.HUD
{
    /// <summary>
    /// Patchsu: Practice mod loop counter for the HUD (see <see cref="PracticeLoopTracker"/>).
    /// Hidden during gameplay without Practice (unless the skin editor is open), shown with zeros outside gameplay and in the skin editor's list.
    /// </summary>
    public abstract partial class PracticeLoopCounter : CompositeDrawable, ISerialisableDrawable
    {
        public bool UsesFixedAnchor { get; set; }

        [SettingSource("Display mode", "Count loops of the current section, of the whole run, or both.")]
        public Bindable<PracticeLoopCounterMode> Mode { get; } = new Bindable<PracticeLoopCounterMode>();

        [Resolved]
        private GameplayState? gameplayState { get; set; }

        [Resolved]
        private IGameplayClock? gameplayClock { get; set; }

        [Resolved(canBeNull: true)]
        private SkinEditorOverlay? skinEditorOverlay { get; set; }

        // Only cached for the skin editor's component list (which borrows the gameplay dependencies).
        [Resolved(canBeNull: true)]
        private SkinEditor? skinEditor { get; set; }

        private Drawable content = null!;
        private PracticeLoopTracker? tracker;
        private IBindable<Visibility>? skinEditorState;

        protected PracticeLoopCounter()
        {
            AutoSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChild = content = CreateContent();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (gameplayClock != null)
                tracker = PracticeLoopTracker.Create(gameplayState?.Mods);

            if (tracker != null)
                tracker.Update(gameplayClock!.CurrentTime);
            else if (gameplayState != null && skinEditor == null && skinEditorOverlay != null)
            {
                skinEditorState = skinEditorOverlay.State.GetBoundCopy();
                skinEditorState.BindValueChanged(_ => updateVisibility());
            }

            updateVisibility();

            Mode.BindValueChanged(m =>
            {
                UpdateLayout(m.NewValue);
                updateValues();
            }, true);
        }

        protected override void Update()
        {
            base.Update();

            if (tracker?.Update(gameplayClock!.CurrentTime) == true)
                updateValues();
        }

        private void updateVisibility()
        {
            bool show = tracker != null || gameplayState == null || skinEditor != null || skinEditorState?.Value == Visibility.Visible;
            content.Alpha = show ? 1 : 0;
        }

        private void updateValues()
        {
            if (tracker != null)
                UpdateValues(tracker.SectionDone, tracker.SectionAmount, tracker.LoopsDone, tracker.LoopsTotal);
            else
                UpdateValues(0, 0, 0, 0);
        }

        /// <summary>
        /// The visual part of the counter. Hidden (not the counter itself) during gameplay without Practice.
        /// </summary>
        protected abstract Drawable CreateContent();

        /// <summary>
        /// Shows the parts that <paramref name="mode"/> needs. Values follow with <see cref="UpdateValues"/>.
        /// </summary>
        protected abstract void UpdateLayout(PracticeLoopCounterMode mode);

        protected abstract void UpdateValues(int sectionDone, int sectionAmount, int loopsDone, int loopsTotal);
    }

    public enum PracticeLoopCounterMode
    {
        [Description("Section")]
        Section,

        [Description("Total")]
        Total,

        [Description("Both")]
        Both,
    }
}
