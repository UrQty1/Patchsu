//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Game.Beatmaps;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets.Edit.Tools;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components;

namespace osu.Game.Rulesets.Edit
{
    public abstract partial class HitObjectComposer<TObject, TAction>
    {
        /// <summary>
        /// Patchsu (0012): beatmap passed to <see cref="CreateDrawableRuleset"/> (override to supply a preview clone).
        /// </summary>
        protected virtual IBeatmap CreatePlayfieldBeatmap() => EditorBeatmap.PlayableBeatmap;

        /// <summary>
        /// Patchsu (0012): mods passed to <see cref="CreateDrawableRuleset"/> (override to attach preview mods).
        /// </summary>
        protected virtual IReadOnlyList<Mod> CreatePlayfieldMods() => Ruleset.GetAutoplayMod()?.Yield().ToArray() ?? [];

        /// <summary>
        /// Patchsu (0012): schedules autoplay replay regeneration on the playfield wrapper after preview beatmap changes.
        /// </summary>
        protected void RegeneratePlayfieldAutoplay() => drawableRulesetWrapper?.RegenerateAutoplay();

        private bool tryLoadCustomSidebars()
        {
            if (!UseCustomSidebars)
                return false;

            InternalChild = new DatabasedKeyBindingContainer<TAction>(Ruleset.RulesetInfo, Ruleset.EDITOR_VARIANT, matchingMode: KeyCombinationMatchingMode.Modifiers)
            {
                Children = new[]
                {
                    PlayfieldContentContainer = new Container
                    {
                        Name = "Playfield content",
                        RelativeSizeAxes = Axes.Y,
                        Children = new Drawable[]
                        {
                            drawableRulesetWrapper.CreatePlayfieldAdjustmentContainer().WithChild(LayerBelowRuleset),
                            drawableRulesetWrapper,
                            drawableRulesetWrapper.CreatePlayfieldAdjustmentContainer()
                                                  .WithChild(blueprintContainer = CreateBlueprintContainer())
                        }
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Y,
                        AutoSizeAxes = Axes.X,
                        Children = new Drawable[]
                        {
                            leftToolboxBackground = new Box
                            {
                                Colour = colourProvider.Background5,
                                RelativeSizeAxes = Axes.Both,
                            },
                            LeftToolbox = new ExpandingToolboxContainer(TOOLBOX_CONTRACTED_SIZE_RIGHT, GIMMICK_LEFT_TOOLBOX_WIDTH)
                            {
                                Children = CreateLeftSidebar?.Invoke() ?? Array.Empty<Drawable>()
                            },
                        }
                    },
                    new Container
                    {
                        Anchor = Anchor.TopRight,
                        Origin = Anchor.TopRight,
                        RelativeSizeAxes = Axes.Y,
                        AutoSizeAxes = Axes.X,
                        Children = new Drawable[]
                        {
                            rightToolboxBackground = new Box
                            {
                                Colour = colourProvider.Background5,
                                RelativeSizeAxes = Axes.Both,
                            },
                            RightToolbox = new ExpandingToolboxContainer(TOOLBOX_CONTRACTED_SIZE_RIGHT, GIMMICK_RIGHT_TOOLBOX_WIDTH)
                            {
                                Children = CreateRightSidebar?.Invoke() ?? Array.Empty<Drawable>()
                            }
                        }
                    },
                }
            };

            SetSelectTool();

            EditorBeatmap.SelectedHitObjects.CollectionChanged += selectionChanged;
            EditorBeatmap.HitObjectUpdated += hitObjectUpdated;
            return true;
        }

        private bool trySelectCustomSidebarTool()
        {
            if (!UseCustomSidebars)
                return false;

            if (BlueprintContainer.CurrentTool is not SelectTool)
                BlueprintContainer.CurrentTool = new SelectTool();

            return true;
        }
    }

    public abstract partial class HitObjectComposer
    {
        /// <summary>
        /// Patchsu (0012): expanded widths of the Gimmicks tab sidebars (left matches the Compose tab).
        /// </summary>
        public const float GIMMICK_LEFT_TOOLBOX_WIDTH = 200;

        public const float GIMMICK_RIGHT_TOOLBOX_WIDTH = 250;

        // Patchsu (0012): lets another editor screen (GimmicksScreen) reuse a ruleset's composer in select-only mode with custom sidebars.
        // The groups go straight into the toolbox (like the Compose tab), so it keeps the hovered group in place when expanding.
        public Func<Drawable[]>? CreateLeftSidebar { get; set; }
        public Func<Drawable[]>? CreateRightSidebar { get; set; }
        protected bool UseCustomSidebars => CreateLeftSidebar != null || CreateRightSidebar != null;

        /// <summary>
        /// Patchsu (0012): maps an <see cref="EditorBeatmap"/> hit object to the hit object displayed by <see cref="Playfield"/>.
        /// </summary>
        public virtual HitObject MapBeatmapToPlayfieldObject(HitObject beatmapObject) => beatmapObject;

        /// <summary>
        /// Patchsu (0012): maps a hit object displayed by <see cref="Playfield"/> back to the corresponding <see cref="EditorBeatmap"/> hit object.
        /// </summary>
        public virtual HitObject MapPlayfieldToBeatmapObject(HitObject playfieldObject) => playfieldObject;

        /// <summary>
        /// Patchsu (0012): whether the playfield shows per-object gimmicks (decoys, required keys, hidden approach circles).
        /// Only the Gimmicks tab does; the Compose tab looks like vanilla lazer.
        /// </summary>
        public virtual bool ShowsHitObjectGimmicks => false;
    }
}
