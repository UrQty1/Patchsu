//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Configuration;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Online.API;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play.HUD;
using osuTK;

namespace osu.Game.Screens.Edit.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): edits the selected gimmick section (<see cref="IBeatmap.Gimmicks"/>) on the right sidebar of <see cref="GimmicksScreen"/>.
    /// </summary>
    public partial class GimmickSectionToolboxGroup : EditorToolboxGroup
    {
        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private EditorClock editorClock { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        private readonly Bindable<GimmickSection?> selected = new Bindable<GimmickSection?>();

        // refreshes every field from the selected section.
        private readonly List<Action<GimmickSection>> refreshActions = new List<Action<GimmickSection>>();

        private OsuSpriteText emptyHint = null!;
        private FillFlowContainer settings = null!;
        private GimmickContractedSummary summary = null!;
        private Container forcedModsContainer = null!;
        private ModFlowDisplay forcedModsDisplay = null!;
        private OsuSpriteText noForcedModsText = null!;
        private FormCheckBox invertForcedMods = null!;
        private FormCheckBox removeClashingMods = null!;
        private FormCheckBox flashlightFadeIn = null!;
        private FormCheckBox multiplySpeed = null!;
        private FormTextBox gradualAtBox = null!;
        private FillFlowContainer accuracySettings = null!;
        private FillFlowContainer countSettings = null!;
        private FormTextBox missBox = null!;
        private FormTextBox csBox = null!;
        private FormTextBox arBox = null!;
        private FormTextBox odBox = null!;
        private FormTextBox hpDrainBox = null!;
        private FormTextBox tickRateBox = null!;

        private Ruleset ruleset = null!;
        private bool hasOneEyeMod;
        private bool hasClickControlMod;
        private bool hasMetronomeMod;
        private bool hasHitSounderMod;
        private bool hasMafhamMod;
        private Bindable<IReadOnlyList<Mod>>? overlaySelectedMods;
        private Bindable<Visibility>? overlayState;
        private ModSettingChangeTracker? modSettingChangeTracker;
        private ScheduledDelegate? debouncedSettingsWrite;
        private GimmickSection? pendingSettingsTarget;
        private ForcedModsState? lastDisplayedMods;

        // true while fields are filled from a section, so that doesn't count as an edit.
        private bool refreshing;

        // true while pushing a section's mods into the overlay, so overlay callbacks don't write back.
        private bool syncingOverlay;

        // which settings of the section this group shows.
        private readonly GimmickSettingsPart part;
        private readonly GimmickModSelectOverlay? modSelectOverlay;

        public GimmickSectionToolboxGroup(GimmickSettingsPart part, GimmickModSelectOverlay? modSelectOverlay = null)
            : base(part switch
            {
                GimmickSettingsPart.Basics => "duration",
                GimmickSettingsPart.Mods => "mods",
                GimmickSettingsPart.Difficulty => "difficulty",
                GimmickSettingsPart.HP => "hp",
                _ => "fail rules",
            })
        {
            this.part = part;
            this.modSelectOverlay = modSelectOverlay;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (part == GimmickSettingsPart.Mods)
            {
                ruleset = editorBeatmap.BeatmapInfo.Ruleset.CreateInstance();
                hasOneEyeMod = ruleset.CreateModFromAcronym("OE") != null;
                hasClickControlMod = ruleset.CreateModFromAcronym("CC") != null;
                hasMetronomeMod = ruleset.CreateModFromAcronym("ME") != null;
                hasHitSounderMod = ruleset.CreateModFromAcronym("HS") != null;
                hasMafhamMod = ruleset.CreateModFromAcronym("MH") != null;
            }

            var content = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
            };

            Child = (summary = new GimmickContractedSummary(content, part == GimmickSettingsPart.Basics
                ? HitObjectComposer.GIMMICK_LEFT_TOOLBOX_WIDTH
                : HitObjectComposer.GIMMICK_RIGHT_TOOLBOX_WIDTH)).CreateHolder();

            content.Children = new Drawable[]
            {
                emptyHint = new TruncatingSpriteText
                {
                    RelativeSizeAxes = Axes.X,
                    Text = "Select or add a section.",
                    Font = OsuFont.GetFont(size: 13),
                    Colour = colourProvider.Content2,
                },
                settings = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(5),
                    Children = part switch
                    {
                        GimmickSettingsPart.Basics => new Drawable[]
                        {
                            text("Name", s => s.Name, (s, v) => s.Name = GimmickSection.SanitiseName(v)),
                            time("Start", s => s.StartTime, (s, v) => s.StartTime = v),
                            new RoundedButton { RelativeSizeAxes = Axes.X, Text = "Start at current time", Action = () => edit(s => s.StartTime = currentTime) },
                            time("End", s => s.EndTime, (s, v) => s.EndTime = v < 0 ? -1 : v, isEnd: true),
                            new RoundedButton { RelativeSizeAxes = Axes.X, Text = "End at current time", Action = () => edit(s => s.EndTime = currentTime) },
                        },
                        GimmickSettingsPart.Mods => new Drawable[]
                        {
                            new RoundedButton
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 30,
                                Text = "Force Mods",
                                Action = openForceMods,
                            },
                            forcedModsContainer = new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Alpha = 0,
                                Child = forcedModsDisplay = new ModFlowDisplay
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    IconScale = 0.75f,
                                },
                            },
                            noForcedModsText = new TruncatingSpriteText
                            {
                                RelativeSizeAxes = Axes.X,
                                Text = "No forced mods",
                                Font = OsuFont.GetFont(size: 13),
                                Colour = colourProvider.Content2,
                            },
                            invertForcedMods = check("Invert if player has it", s => s.RemoveSelectedMods, (s, v) => s.RemoveSelectedMods = v,
                                "If a player enters a map with mod from Force Mods beforehand, it will remove it from them instead"),
                            removeClashingMods = check("Remove clashing mods from player", s => s.RemoveClashingMods, (s, v) => s.RemoveClashingMods = v,
                                "If a player's mod can't be combined with a forced mod, it's removed in this section. Otherwise the forced mod is skipped."),
                            flashlightFadeIn = check("Fade in over the section", s => s.FlashlightFadeIn, (s, v) => s.FlashlightFadeIn = v,
                                "Forced flashlight fades in over the whole section."),
                            multiplySpeed = check("Multiply with player speed", s => s.MultiplySpeed, (s, v) => s.MultiplySpeed = v,
                                "Multiply this section's speed on top of the player's selected speed mod instead of overriding it."),
                        },
                        GimmickSettingsPart.Difficulty => new Drawable[]
                        {
                            csBox = number("Circle size", s => s.CircleSize, (s, v) => s.CircleSize = clamp(v, GimmickDifficultyLimits.MIN_CIRCLE_SIZE, GimmickDifficultyLimits.MAX_CIRCLE_SIZE), default, string.Empty),
                            arBox = number("Approach rate", s => s.ApproachRate, (s, v) => s.ApproachRate = clamp(v, GimmickDifficultyLimits.MIN_APPROACH_RATE, GimmickDifficultyLimits.MAX_APPROACH_RATE), default, string.Empty),
                            odBox = number("Overall difficulty", s => s.OverallDifficulty, (s, v) => s.OverallDifficulty = clamp(v, GimmickDifficultyLimits.MIN_OVERALL_DIFFICULTY, GimmickDifficultyLimits.MAX_OVERALL_DIFFICULTY), default, string.Empty),
                            hpDrainBox = number("HP drain", s => s.DrainRate, (s, v) => s.DrainRate = clamp(v, GimmickDifficultyLimits.MIN_DRAIN_RATE, GimmickDifficultyLimits.MAX_DRAIN_RATE), default, string.Empty),
                            tickRateBox = number("Slider tick rate", s => s.SliderTickRate, (s, v) => s.SliderTickRate = clamp(v, 0.1f, 8), default, string.Empty),
                            check("Keep after section", s => s.KeepDifficulty, (s, v) => s.KeepDifficulty = v,
                                "Keeps each difficulty override until another section changes it."),
                            check("Change gradually", s => s.Gradual, (s, v) => s.Gradual = v,
                                "Difficulty and flashlight size go from the values before the section to these by its end."),
                            gradualAtBox = gradualTarget("Full value at", s => s.GradualAt, (s, v) => s.GradualAt = v,
                                "When the gradual change reaches its full value (e.g. 40%, 20s, 500ms)."),
                        },
                        GimmickSettingsPart.HP => new Drawable[]
                        {
                            hpChange("HP on 300", s => s.HP300, (s, v) => s.HP300 = v, 0.03, "Of full HP. Empty keeps lazer's value."),
                            hpChange("HP on 100", s => s.HP100, (s, v) => s.HP100 = v, 0.011),
                            hpChange("HP on 50", s => s.HP50, (s, v) => s.HP50 = v, 0.002),
                            // lazer's miss HP depends on the beatmap's HP drain, see updateDefaults().
                            missBox = hpChange("HP on miss", s => s.HPMiss, (s, v) => s.HPMiss = v, double.NaN),
                            number("Off-beat window (ms)", s => s.OffBeatWindow, (s, v) => s.OffBeatWindow = float.IsNaN(v) ? v : Math.Max(v, 0), "none", string.Empty,
                                "Hits off by more than this also get the HP below."),
                            hpChange("HP on off-beat hits", s => s.OffBeatHP, (s, v) => s.OffBeatHP = v, double.NaN),
                            percent("HP at section start", s => s.HPStart, (s, v) => s.HPStart = clamp(v, 0, 100), "unchanged"),
                            percent("HP cap", s => s.HPCap, (s, v) => s.HPCap = clamp(v, 0, 100), "100%"),
                            check("No drain", s => s.NoDrain, (s, v) => s.NoDrain = v),
                            routing("Slider hits count as", s => s.HPSliders.Hits, (s, v) => s.HPSliders.Hits = v),
                            check("Slider misses count as misses", s => s.HPSliders.Misses, (s, v) => s.HPSliders.Misses = v),
                        },
                        _ => new Drawable[]
                        {
                            check("No miss", s => s.NoMiss, (s, v) => s.NoMiss = v),
                            check("No slider break", s => s.NoSliderBreak, (s, v) => s.NoSliderBreak = v, "Fails on a missed slider tick, repeat or end."),
                            check("Accuracy requirement", s => s.EnableAccuracy, (s, v) => s.EnableAccuracy = v),
                            accuracySettings = group(
                                percent("Section accuracy", s => s.SectionAccuracy, (s, v) => s.SectionAccuracy = clamp(v, 0, 100), "none",
                                    "Fails when the section ends if the accuracy of its notes is lower."),
                                percent("Accuracy up to this point", s => s.PlayAccuracy, (s, v) => s.PlayAccuracy = clamp(v, 0, 100), "none",
                                    "Fails when the section ends if the accuracy of the whole play so far is lower.")),
                            check("Count limits", s => s.EnableCountLimits, (s, v) => s.EnableCountLimits = v),
                            countSettings = group(
                                count("Max 300s", s => s.Max300s, (s, v) => s.Max300s = v, "A count, or a percent of the section's notes like 40%."),
                                count("Max 100s", s => s.Max100s, (s, v) => s.Max100s = v),
                                count("Max 50s", s => s.Max50s, (s, v) => s.Max50s = v),
                                count("Max misses", s => s.MaxMisses, (s, v) => s.MaxMisses = v),
                                routing("Slider hits count as", s => s.CountSliders.Hits, (s, v) => s.CountSliders.Hits = v),
                                check("Slider misses count as misses", s => s.CountSliders.Misses, (s, v) => s.CountSliders.Misses = v)),
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            editorBeatmap.GimmicksChanged += onGimmicksChanged;
            editorBeatmap.BeatmapReprocessed += updateDefaults;
            updateDefaults();

            if (part == GimmickSettingsPart.Mods && modSelectOverlay != null)
            {
                overlaySelectedMods = modSelectOverlay.SelectedMods.GetBoundCopy();
                overlaySelectedMods.BindValueChanged(onOverlayModsChanged);

                overlayState = modSelectOverlay.State.GetBoundCopy();
                overlayState.BindValueChanged(v =>
                {
                    if (v.NewValue == Visibility.Hidden)
                        flushPendingSettingsWrite();
                });
            }

            selected.BindTo(editorBeatmap.SelectedGimmickSection);
            selected.BindValueChanged(_ =>
            {
                if (part == GimmickSettingsPart.Mods && modSelectOverlay != null)
                {
                    flushPendingSettingsWrite();

                    if (modSelectOverlay.State.Value == Visibility.Visible)
                        modSelectOverlay.Hide();
                }

                refresh();
            });

            onGimmicksChanged();
        }

        private List<GimmickSection> sections => ((IBeatmap)editorBeatmap).Gimmicks?.Sections ?? new List<GimmickSection>();

        private double currentTime => Math.Round(editorClock.CurrentTime);

        private void onGimmicksChanged()
        {
            // undo / redo replaces every section: keep the one with the same id selected.
            int? id = selected.Value?.Id;
            var list = sections;
            var match = list.FirstOrDefault(s => s.Id == id) ?? (id == null ? null : list.FirstOrDefault());

            if (!ReferenceEquals(selected.Value, match))
                selected.Value = match;
            else
                refresh();
        }

        private void refresh()
        {
            var section = selected.Value;

            // only the first group of each sidebar hints at selecting a section, the others hide.
            bool firstGroup = part is GimmickSettingsPart.Basics or GimmickSettingsPart.Mods;
            Alpha = section != null || firstGroup ? 1 : 0;
            emptyHint.Alpha = section == null ? 1 : 0;
            settings.Alpha = section != null ? 1 : 0;

            updateSummary(section);

            if (section == null)
                return;

            refreshing = true;

            foreach (var action in refreshActions)
                action(section);

            switch (part)
            {
                case GimmickSettingsPart.Mods:
                    refreshMods(section);
                    break;

                case GimmickSettingsPart.Difficulty:
                    gradualAtBox.Alpha = section.Gradual ? 1 : 0;
                    break;

                case GimmickSettingsPart.HP:
                    updateMissPlaceholder(section);
                    break;

                case GimmickSettingsPart.FailRules:
                    accuracySettings.Alpha = section.EnableAccuracy ? 1 : 0;
                    countSettings.Alpha = section.EnableCountLimits ? 1 : 0;
                    break;
            }

            refreshing = false;
        }

        // the labels shown while the sidebar is contracted, only for values that are set.
        private void updateSummary(GimmickSection? s)
        {
            summary.Begin();

            if (s == null)
            {
                summary.Commit();
                return;
            }

            switch (part)
            {
                case GimmickSettingsPart.Basics:
                    summary.AddLine(FormatTimecode(s.StartTime));
                    summary.AddLine(s.EndTime < 0 ? "end" : FormatTimecode(s.EndTime));
                    break;

                case GimmickSettingsPart.Mods:
                    summary.AddForcedMods(s);
                    if (s.RemoveSelectedMods && s.ForcesInvertibleMods) summary.AddLine("Invert");
                    if (s.RemoveClashingMods && s.ForcesMods) summary.AddLine("Clashing");
                    break;

                case GimmickSettingsPart.Difficulty:
                    summary.AddNumber("CS", s.CircleSize);
                    summary.AddNumber("AR", s.ApproachRate);
                    summary.AddNumber("OD", s.OverallDifficulty);
                    summary.AddNumber("HP", s.DrainRate);
                    summary.AddNumber("Tick", s.SliderTickRate);

                    if (s.ChangesDifficulty)
                    {
                        if (s.Gradual) summary.AddLine("Gradual");
                        if (s.KeepDifficulty) summary.AddLine("Keep");
                    }

                    break;

                case GimmickSettingsPart.HP:
                    summary.AddNumber("300", s.HP300, "%", true);
                    summary.AddNumber("100", s.HP100, "%", true);
                    summary.AddNumber("50", s.HP50, "%", true);
                    summary.AddNumber("Miss", s.HPMiss, "%", true);
                    if (!float.IsNaN(s.OffBeatWindow)) summary.AddNumber("Off-beat", s.OffBeatHP, "%", true);
                    summary.AddNumber("Start", s.HPStart, "%");
                    summary.AddNumber("Cap", s.HPCap, "%");
                    if (s.NoDrain) summary.AddLine("No drain");
                    break;

                case GimmickSettingsPart.FailRules:
                    if (s.NoMiss) summary.AddLine("No miss");
                    if (s.NoSliderBreak) summary.AddLine("No SB");

                    if (s.EnableAccuracy)
                    {
                        summary.AddNumber("Acc", s.SectionAccuracy, "%");
                        summary.AddNumber("Play acc", s.PlayAccuracy, "%");
                    }

                    if (s.EnableCountLimits)
                    {
                        addLimit("300s", s.Max300s);
                        addLimit("100s", s.Max100s);
                        addLimit("50s", s.Max50s);
                        addLimit("Misses", s.MaxMisses);
                    }

                    break;
            }

            summary.Commit();

            void addLimit(string name, CountLimit limit)
            {
                if (limit.Value != null)
                    summary.AddLine($"{name}: {limit}");
            }
        }

        private void refreshMods(GimmickSection section)
        {
            var modsState = ForcedModsState.From(section);

            if (lastDisplayedMods != modsState)
            {
                lastDisplayedMods = modsState;
                var mods = createModsForSection(section);
                forcedModsDisplay.Current.Value = mods;
                forcedModsContainer.Alpha = mods.Count > 0 ? 1 : 0;
                noForcedModsText.Alpha = mods.Count == 0 ? 1 : 0;
            }

            invertForcedMods.Alpha = section.ForcesInvertibleMods ? 1 : 0;
            removeClashingMods.Alpha = section.ForcesMods ? 1 : 0;
            flashlightFadeIn.Alpha = section.ForceFlashlight ? 1 : 0;
            multiplySpeed.Alpha = section.SpeedMod != GimmickSpeedMod.None ? 1 : 0;
        }

        private void openForceMods()
        {
            var section = selected.Value;
            if (section == null || modSelectOverlay == null)
                return;

            GetContainingFocusManager()?.TriggerFocusContention(this);

            syncingOverlay = true;
            cancelPendingSettingsWrite();
            modSelectOverlay.SelectedMods.Value = createModsForSection(section);
            attachSettingTracker(modSelectOverlay.SelectedMods.Value);
            syncingOverlay = false;

            modSelectOverlay.Show();
        }

        private void onOverlayModsChanged(ValueChangedEvent<IReadOnlyList<Mod>> _)
        {
            if (syncingOverlay || modSelectOverlay == null)
                return;

            cancelPendingSettingsWrite();

            // Read SelectedMods.Value (not e.NewValue) so we always track the overlay's own ModState instances.
            var liveMods = modSelectOverlay.SelectedMods.Value;
            attachSettingTracker(liveMods);
            writeBackFromOverlay(liveMods);
        }

        private void attachSettingTracker(IReadOnlyList<Mod> mods)
        {
            modSettingChangeTracker?.Dispose();
            modSettingChangeTracker = new ModSettingChangeTracker(mods);
            modSettingChangeTracker.SettingChanged += onOverlayModSettingChanged;
        }

        private void onOverlayModSettingChanged(Mod mod)
        {
            if (syncingOverlay || modSelectOverlay == null)
                return;

            // Coalesce continuous slider ticks (Flashlight size, speed sliders, Mafham brightness, other mods' settings) into a single undoable edit; flush on overlay close or mod toggle.
            if (mod is ModFlashlight or ModRateAdjust or ModTimeRamp || mod.Acronym == "MH" || GimmickModSelectOverlay.IsExtraMod(mod.Acronym))
            {
                pendingSettingsTarget = selected.Value;
                debouncedSettingsWrite?.Cancel();
                debouncedSettingsWrite = Scheduler.AddDelayed(flushPendingSettingsWrite, 250);
                return;
            }

            writeBackFromOverlay(modSelectOverlay.SelectedMods.Value);
        }

        private void flushPendingSettingsWrite()
        {
            if (debouncedSettingsWrite == null)
                return;

            debouncedSettingsWrite.Cancel();
            debouncedSettingsWrite = null;

            var target = pendingSettingsTarget;
            pendingSettingsTarget = null;

            if (modSelectOverlay != null && target != null && sections.Contains(target))
                writeBackFromOverlay(modSelectOverlay.SelectedMods.Value, target);
        }

        private void cancelPendingSettingsWrite()
        {
            debouncedSettingsWrite?.Cancel();
            debouncedSettingsWrite = null;
            pendingSettingsTarget = null;
        }

        private IReadOnlyList<Mod> createModsForSection(GimmickSection section)
        {
            var mods = new List<Mod>();

            if (section.ForceHidden || section.HideApproachCircles)
            {
                if (ruleset.CreateModFromAcronym("HD") is Mod hd)
                {
                    if (!section.ForceHidden && section.HideApproachCircles && getOnlyFadeApproachCircles(hd) is Bindable<bool> onlyFade)
                        onlyFade.Value = true;

                    mods.Add(hd);
                }
            }
            else if (section.ForceTraceable && ruleset.CreateModFromAcronym("TC") is Mod tc)
            {
                mods.Add(tc);
            }

            if (section.ForceHardRock && ruleset.CreateModFromAcronym("HR") is Mod hr)
                mods.Add(hr);

            if (section.ForceFlashlight && ruleset.CreateModFromAcronym("FL") is Mod fl)
            {
                if (!float.IsNaN(section.FlashlightSize) && fl is ModFlashlight flashlight)
                    flashlight.SizeMultiplier.Value = section.FlashlightSize;

                mods.Add(fl);
            }

            if (section.ForceAlternate && ruleset.CreateModFromAcronym("AL") is Mod al)
                mods.Add(al);
            else if (section.ForceSingleTap && ruleset.CreateModFromAcronym("SG") is Mod sg)
                mods.Add(sg);

            if (section.ForceOneEye && ruleset.CreateModFromAcronym("OE") is Mod oe)
                mods.Add(oe);

            if (section.ForceClickControl && ruleset.CreateModFromAcronym("CC") is Mod cc)
                mods.Add(cc);

            if (section.ForceMetronome && ruleset.CreateModFromAcronym("ME") is Mod me)
            {
                if (section.MetronomeTempoScale > 0 && getSettingBindable<BindableInt>(me, "TempoScale") is BindableInt tempo)
                    tempo.Value = section.MetronomeTempoScale;

                mods.Add(me);
            }

            if (section.ForceHitSounder && ruleset.CreateModFromAcronym("HS") is Mod hs)
            {
                if (!string.IsNullOrEmpty(section.HitSounderBank))
                    setEnumSettingValue(hs, "Bank", section.HitSounderBank);

                if (section.HitSounderUseNoteSamples is bool useNotes && getSettingBindable<BindableBool>(hs, "UseNoteSamples") is BindableBool useNoteSamples)
                    useNoteSamples.Value = useNotes;

                mods.Add(hs);
            }

            if (section.ForceMafham && ruleset.CreateModFromAcronym("MH") is Mod mh)
            {
                if (!float.IsNaN(section.MafhamFarBrightness) && getSettingBindable<BindableFloat>(mh, "FarObjectBrightness") is BindableFloat brightness)
                    brightness.Value = section.MafhamFarBrightness;

                if (section.MafhamFirstApproach && getSettingBindable<BindableBool>(mh, "FirstObjectApproachCircle") is BindableBool firstApproach)
                    firstApproach.Value = true;

                if (section.MafhamAfterBreakApproach && getSettingBindable<BindableBool>(mh, "AfterBreakApproachCircle") is BindableBool breakApproach)
                    breakApproach.Value = true;

                if (section.MafhamAfterPauseApproach && getSettingBindable<BindableBool>(mh, "AfterPauseApproachCircle") is BindableBool pauseApproach)
                    pauseApproach.Value = true;

                mods.Add(mh);
            }

            string? speedAcronym = section.SpeedMod switch
            {
                GimmickSpeedMod.DoubleTime => "DT",
                GimmickSpeedMod.Nightcore => "NC",
                GimmickSpeedMod.HalfTime => "HT",
                GimmickSpeedMod.Daycore => "DC",
                GimmickSpeedMod.WindUp => "WU",
                GimmickSpeedMod.WindDown => "WD",
                _ => null,
            };

            if (speedAcronym != null && ruleset.CreateModFromAcronym(speedAcronym) is Mod speedMod)
            {
                if (speedMod is ModRateAdjust rateAdjust && !float.IsNaN(section.SpeedRate))
                    rateAdjust.SpeedChange.Value = section.SpeedRate;

                if (speedMod is ModTimeRamp timeRamp)
                {
                    // Apply both rates twice so WindUp/WindDown min/max coupling never leaves the first rate nudged.
                    if (!float.IsNaN(section.SpeedFinalRate))
                        timeRamp.FinalRate.Value = section.SpeedFinalRate;
                    if (!float.IsNaN(section.SpeedInitialRate))
                        timeRamp.InitialRate.Value = section.SpeedInitialRate;
                    if (!float.IsNaN(section.SpeedFinalRate))
                        timeRamp.FinalRate.Value = section.SpeedFinalRate;

                    if (section.SpeedAdjustPitch is bool rampPitch)
                        timeRamp.AdjustPitch.Value = rampPitch;
                }
                else if (section.SpeedAdjustPitch is bool ratePitch && getSettingBindable<BindableBool>(speedMod, "AdjustPitch") is BindableBool adjustPitch)
                {
                    adjustPitch.Value = ratePitch;
                }

                mods.Add(speedMod);
            }

            foreach (var apiMod in section.ParsedMods)
            {
                if (GimmickModSelectOverlay.IsExtraMod(apiMod.Acronym) && apiMod.ToMod(ruleset) is var mod and not UnknownMod)
                    mods.Add(mod);
            }

            return mods;
        }

        private void writeBackFromOverlay(IReadOnlyList<Mod> mods, GimmickSection? target = null)
        {
            var section = target ?? selected.Value;
            if (section == null)
                return;

            Mod? hd = mods.FirstOrDefault(m => m.Acronym == "HD");
            bool onlyFadeApproach = hd != null && getOnlyFadeApproachCircles(hd)?.Value == true;

            bool forceHidden = hd != null && !onlyFadeApproach;
            bool hideApproachCircles = hd != null && onlyFadeApproach;
            bool forceTraceable = mods.Any(m => m.Acronym == "TC");
            bool forceHardRock = mods.Any(m => m.Acronym == "HR");
            ModFlashlight? fl = mods.OfType<ModFlashlight>().FirstOrDefault();
            bool forceFlashlight = fl != null;
            float flashlightSize = fl == null || fl.SizeMultiplier.IsDefault ? float.NaN : MathF.Round(fl.SizeMultiplier.Value, 3);
            bool forceSingleTap = mods.Any(m => m.Acronym == "SG");
            bool forceAlternate = mods.Any(m => m.Acronym == "AL");
            bool forceOneEye = hasOneEyeMod ? mods.Any(m => m.Acronym == "OE") : section.ForceOneEye;
            bool forceClickControl = hasClickControlMod ? mods.Any(m => m.Acronym == "CC") : section.ForceClickControl;
            Mod? me = mods.FirstOrDefault(m => m.Acronym == "ME");
            bool forceMetronome = hasMetronomeMod ? me != null : section.ForceMetronome;
            int metronomeTempoScale = hasMetronomeMod
                ? (me != null && getSettingBindable<BindableInt>(me, "TempoScale") is BindableInt meTempo && !meTempo.IsDefault ? meTempo.Value : 0)
                : section.MetronomeTempoScale;
            Mod? hs = mods.FirstOrDefault(m => m.Acronym == "HS");
            bool forceHitSounder = hasHitSounderMod ? hs != null : section.ForceHitSounder;
            string? hitSounderBank = hasHitSounderMod
                ? (hs != null && getEnumSettingValue(hs, "Bank") is string bank && bank != "Auto" ? bank : null)
                : section.HitSounderBank;
            bool? hitSounderUseNoteSamples = hasHitSounderMod
                ? (hs != null && getSettingBindable<BindableBool>(hs, "UseNoteSamples") is BindableBool hsNotes && !hsNotes.IsDefault ? hsNotes.Value : null)
                : section.HitSounderUseNoteSamples;
            Mod? mh = mods.FirstOrDefault(m => m.Acronym == "MH");
            bool forceMafham = hasMafhamMod ? mh != null : section.ForceMafham;
            float mafhamFarBrightness = hasMafhamMod
                ? (mh != null && getSettingBindable<BindableFloat>(mh, "FarObjectBrightness") is BindableFloat mhBright && !mhBright.IsDefault ? MathF.Round(mhBright.Value, 3) : float.NaN)
                : section.MafhamFarBrightness;
            bool mafhamFirstApproach = hasMafhamMod
                ? (mh != null && getSettingBindable<BindableBool>(mh, "FirstObjectApproachCircle") is BindableBool mhFirst && mhFirst.Value)
                : section.MafhamFirstApproach;
            bool mafhamAfterBreakApproach = hasMafhamMod
                ? (mh != null && getSettingBindable<BindableBool>(mh, "AfterBreakApproachCircle") is BindableBool mhBreak && mhBreak.Value)
                : section.MafhamAfterBreakApproach;
            bool mafhamAfterPauseApproach = hasMafhamMod
                ? (mh != null && getSettingBindable<BindableBool>(mh, "AfterPauseApproachCircle") is BindableBool mhPause && mhPause.Value)
                : section.MafhamAfterPauseApproach;
            Mod? speedModObj = mods.FirstOrDefault(m => m.Acronym is "DT" or "NC" or "HT" or "DC" or "WU" or "WD");
            GimmickSpeedMod speedMod = speedModObj?.Acronym switch
            {
                "DT" => GimmickSpeedMod.DoubleTime,
                "NC" => GimmickSpeedMod.Nightcore,
                "HT" => GimmickSpeedMod.HalfTime,
                "DC" => GimmickSpeedMod.Daycore,
                "WU" => GimmickSpeedMod.WindUp,
                "WD" => GimmickSpeedMod.WindDown,
                _ => GimmickSpeedMod.None,
            };
            float speedRate = speedModObj is ModRateAdjust ra && !ra.SpeedChange.IsDefault ? MathF.Round((float)ra.SpeedChange.Value, 3) : float.NaN;
            float speedInitialRate = speedModObj is ModTimeRamp trInit && !trInit.InitialRate.IsDefault ? MathF.Round((float)trInit.InitialRate.Value, 3) : float.NaN;
            float speedFinalRate = speedModObj is ModTimeRamp trFinal && !trFinal.FinalRate.IsDefault ? MathF.Round((float)trFinal.FinalRate.Value, 3) : float.NaN;
            bool? speedAdjustPitch = speedModObj switch
            {
                ModTimeRamp tr when !tr.AdjustPitch.IsDefault => tr.AdjustPitch.Value,
                Mod m when getSettingBindable<BindableBool>(m, "AdjustPitch") is BindableBool ap && !ap.IsDefault => ap.Value,
                _ => null,
            };
            // mods this build can't force (e.g. without the patch adding them) stay.
            var extraMods = section.ParsedMods.Where(m => !GimmickModSelectOverlay.IsExtraMod(m.Acronym) || ruleset.CreateModFromAcronym(m.Acronym) == null)
                                   .Concat(mods.Where(m => GimmickModSelectOverlay.IsExtraMod(m.Acronym)).Select(m => new APIMod(m)))
                                   .ToArray();
            string extra = extraMods.Length > 0 ? JsonConvert.SerializeObject(extraMods) : string.Empty;

            if (section.ForceHidden == forceHidden
                && section.HideApproachCircles == hideApproachCircles
                && section.ForceTraceable == forceTraceable
                && section.ForceHardRock == forceHardRock
                && section.ForceFlashlight == forceFlashlight
                && floatEqual(section.FlashlightSize, flashlightSize)
                && section.ForceSingleTap == forceSingleTap
                && section.ForceAlternate == forceAlternate
                && section.ForceOneEye == forceOneEye
                && section.ForceClickControl == forceClickControl
                && section.ForceMetronome == forceMetronome
                && section.MetronomeTempoScale == metronomeTempoScale
                && section.ForceHitSounder == forceHitSounder
                && section.HitSounderBank == hitSounderBank
                && section.HitSounderUseNoteSamples == hitSounderUseNoteSamples
                && section.ForceMafham == forceMafham
                && floatEqual(section.MafhamFarBrightness, mafhamFarBrightness)
                && section.MafhamFirstApproach == mafhamFirstApproach
                && section.MafhamAfterBreakApproach == mafhamAfterBreakApproach
                && section.MafhamAfterPauseApproach == mafhamAfterPauseApproach
                && section.SpeedMod == speedMod
                && floatEqual(section.SpeedRate, speedRate)
                && floatEqual(section.SpeedInitialRate, speedInitialRate)
                && floatEqual(section.SpeedFinalRate, speedFinalRate)
                && section.SpeedAdjustPitch == speedAdjustPitch
                && section.Mods == extra)
                return;

            edit(s =>
            {
                s.ForceHidden = forceHidden;
                s.HideApproachCircles = hideApproachCircles;
                s.ForceTraceable = forceTraceable;
                s.ForceHardRock = forceHardRock;
                s.ForceFlashlight = forceFlashlight;
                s.FlashlightSize = flashlightSize;
                s.ForceSingleTap = forceSingleTap;
                s.ForceAlternate = forceAlternate;
                s.ForceOneEye = forceOneEye;
                s.ForceClickControl = forceClickControl;
                s.ForceMetronome = forceMetronome;
                s.MetronomeTempoScale = metronomeTempoScale;
                s.ForceHitSounder = forceHitSounder;
                s.HitSounderBank = hitSounderBank;
                s.HitSounderUseNoteSamples = hitSounderUseNoteSamples;
                s.ForceMafham = forceMafham;
                s.MafhamFarBrightness = mafhamFarBrightness;
                s.MafhamFirstApproach = mafhamFirstApproach;
                s.MafhamAfterBreakApproach = mafhamAfterBreakApproach;
                s.MafhamAfterPauseApproach = mafhamAfterPauseApproach;
                s.SpeedMod = speedMod;
                s.SpeedRate = speedRate;
                s.SpeedInitialRate = speedInitialRate;
                s.SpeedFinalRate = speedFinalRate;
                s.SpeedAdjustPitch = speedAdjustPitch;
                s.Mods = extra;
            }, section);
        }

        private static Bindable<bool>? getOnlyFadeApproachCircles(Mod mod)
            => getSettingBindable<Bindable<bool>>(mod, "OnlyFadeApproachCircles");

        private static T? getSettingBindable<T>(Mod mod, string propertyName) where T : class
            => mod.GetSettingsSourceProperties().FirstOrDefault(p => p.Item2.Name == propertyName).Item2?.GetValue(mod) as T;

        private static string? getEnumSettingValue(Mod mod, string propertyName)
        {
            object? bindable = getSettingBindable<object>(mod, propertyName);
            return bindable?.GetType().GetProperty("Value")?.GetValue(bindable)?.ToString();
        }

        private static void setEnumSettingValue(Mod mod, string propertyName, string valueName)
        {
            object? bindable = getSettingBindable<object>(mod, propertyName);
            var valueProp = bindable?.GetType().GetProperty("Value");
            if (valueProp == null || !valueProp.PropertyType.IsEnum)
                return;

            if (Enum.TryParse(valueProp.PropertyType, valueName, out object? parsed))
                valueProp.SetValue(bindable, parsed);
        }

        private static bool floatEqual(float a, float b) => (float.IsNaN(a) && float.IsNaN(b)) || a == b;

        /// <summary>
        /// Changes the selected section as one undoable edit.
        /// </summary>
        private void edit(Action<GimmickSection> change, GimmickSection? target = null)
        {
            var section = target ?? selected.Value;
            if (refreshing || section == null)
                return;

            editorBeatmap.BeginChange();

            double startTime = section.StartTime;
            change(section);

            if (section.EndTime >= 0 && section.EndTime <= section.StartTime)
                section.EndTime = -1;

            // keep the sections ordered.
            if (section.StartTime != startTime)
            {
                var gimmicks = ((IBeatmap)editorBeatmap).Gimmicks!;
                gimmicks.Sections.Remove(section);
                gimmicks.Add(section);
            }

            editorBeatmap.EndChange();
            editorBeatmap.NotifyGimmicksChanged();
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            cancelPendingSettingsWrite();
            modSettingChangeTracker?.Dispose();
            overlaySelectedMods?.UnbindAll();
            overlayState?.UnbindAll();

            if (editorBeatmap.IsNotNull())
            {
                editorBeatmap.GimmicksChanged -= onGimmicksChanged;
                editorBeatmap.BeatmapReprocessed -= updateDefaults;
            }
        }

        private readonly record struct ForcedModsState(
            bool ForceHidden,
            bool HideApproachCircles,
            bool ForceTraceable,
            bool ForceHardRock,
            bool ForceFlashlight,
            float FlashlightSize,
            bool ForceSingleTap,
            bool ForceAlternate,
            bool ForceOneEye,
            bool ForceClickControl,
            bool ForceMetronome,
            int MetronomeTempoScale,
            bool ForceHitSounder,
            string? HitSounderBank,
            bool? HitSounderUseNoteSamples,
            bool ForceMafham,
            float MafhamFarBrightness,
            bool MafhamFirstApproach,
            bool MafhamAfterBreakApproach,
            bool MafhamAfterPauseApproach,
            GimmickSpeedMod SpeedMod,
            float SpeedRate,
            float SpeedInitialRate,
            float SpeedFinalRate,
            bool? SpeedAdjustPitch,
            string Mods)
        {
            public static ForcedModsState From(GimmickSection s) => new ForcedModsState(
                s.ForceHidden,
                s.HideApproachCircles,
                s.ForceTraceable,
                s.ForceHardRock,
                s.ForceFlashlight,
                s.FlashlightSize,
                s.ForceSingleTap,
                s.ForceAlternate,
                s.ForceOneEye,
                s.ForceClickControl,
                s.ForceMetronome,
                s.MetronomeTempoScale,
                s.ForceHitSounder,
                s.HitSounderBank,
                s.HitSounderUseNoteSamples,
                s.ForceMafham,
                s.MafhamFarBrightness,
                s.MafhamFirstApproach,
                s.MafhamAfterBreakApproach,
                s.MafhamAfterPauseApproach,
                s.SpeedMod,
                s.SpeedRate,
                s.SpeedInitialRate,
                s.SpeedFinalRate,
                s.SpeedAdjustPitch,
                s.Mods);
        }

        // the setup screen changing the difficulty reprocesses the beatmap.
        private void updateDefaults()
        {
            var difficulty = editorBeatmap.Difficulty;

            if (part == GimmickSettingsPart.HP)
                updateMissPlaceholder(selected.Value);

            if (part != GimmickSettingsPart.Difficulty)
                return;

            csBox.SetPlaceholderText(formatNumber(difficulty.CircleSize, string.Empty));
            arBox.SetPlaceholderText(formatNumber(difficulty.ApproachRate, string.Empty));
            odBox.SetPlaceholderText(formatNumber(difficulty.OverallDifficulty, string.Empty));
            hpDrainBox.SetPlaceholderText(formatNumber(difficulty.DrainRate, string.Empty));
            tickRateBox.SetPlaceholderText(formatNumber((float)difficulty.SliderTickRate, string.Empty));
        }

        private void updateMissPlaceholder(GimmickSection? section)
        {
            float drainRate = section != null && !float.IsNaN(section.DrainRate) ? section.DrainRate : editorBeatmap.Difficulty.DrainRate;
            missBox.SetPlaceholderText(defaultText(IBeatmapDifficultyInfo.DifficultyRange(drainRate, -0.03, -0.125, -0.2)));
        }

        private static string defaultText(double hpChange) => $"{formatNumber((float)(hpChange * 100), "%", true)} (default)";

        private static float clamp(float value, float min, float max) => float.IsNaN(value) ? value : Math.Clamp(value, min, max);

        #region Fields

        private static FillFlowContainer group(params Drawable[] children) => new FillFlowContainer
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Direction = FillDirection.Vertical,
            Spacing = new Vector2(5),
            Padding = new MarginPadding { Left = 10 },
            Children = children,
        };

        private FormCheckBox check(LocalisableString caption, Func<GimmickSection, bool> get, Action<GimmickSection, bool> set, LocalisableString hint = default)
        {
            var checkBox = new FormCheckBox { Caption = caption, HintText = hint };
            checkBox.Current.BindValueChanged(v => edit(s => set(s, v.NewValue)));
            refreshActions.Add(s => checkBox.Current.Value = get(s));
            return checkBox;
        }

        private FormTextBox text(LocalisableString caption, Func<GimmickSection, string> get, Action<GimmickSection, string> set)
        {
            var textBox = new FormTextBox { Caption = caption };
            textBox.OnCommit += (_, _) => edit(s => set(s, textBox.Current.Value));
            refreshActions.Add(s => textBox.Current.Value = get(s));
            return textBox;
        }

        public const string MAP_END_TIMECODE = "99:99:999";

        /// <summary>
        /// Formats a section timestamp in milliseconds as an editor timecode (<c>mm:ss:fff</c>),
        /// or empty string for an open-ended end time so the <see cref="MAP_END_TIMECODE"/> placeholder shows.
        /// </summary>
        public static string FormatTimecode(double milliseconds, bool isEnd = false)
        {
            if (isEnd && milliseconds < 0)
                return string.Empty;

            double rounded = Math.Round(milliseconds);
            if (rounded == 0)
                rounded = 0;

            return rounded < 0
                ? $"-{(-rounded).ToEditorFormattedString()}"
                : rounded.ToEditorFormattedString();
        }

        /// <summary>
        /// Parses an editor timecode (<c>mm:ss:fff</c>, pasted timestamp, or raw ms) into rounded milliseconds.
        /// When <paramref name="allowMapEnd"/> is true, empty input, <see cref="MAP_END_TIMECODE"/>, <c>end</c>, <c>map end</c>, or negative values parse to <c>-1</c>.
        /// </summary>
        public static bool TryParseTimecode(string? text, bool allowMapEnd, out double milliseconds)
        {
            string trimmed = text?.Trim() ?? string.Empty;

            if (allowMapEnd && (trimmed.Length == 0
                                || trimmed.Equals(MAP_END_TIMECODE, StringComparison.Ordinal)
                                || trimmed.Equals("99:99.999", StringComparison.Ordinal)
                                || trimmed.Equals("end", StringComparison.OrdinalIgnoreCase)
                                || trimmed.Equals("map end", StringComparison.OrdinalIgnoreCase)))
            {
                milliseconds = -1;
                return true;
            }

            if (trimmed.Length == 0)
            {
                milliseconds = 0;
                return false;
            }

            if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double rawMs))
            {
                if (!double.IsFinite(rawMs) || !GimmickSection.IsValidTime(rawMs))
                {
                    milliseconds = 0;
                    return false;
                }

                double rounded = Math.Round(rawMs);
                if (allowMapEnd && rounded < 0)
                {
                    milliseconds = -1;
                    return true;
                }

                milliseconds = rounded == 0 ? 0 : rounded;
                return true;
            }

            bool negative = trimmed.StartsWith('-');
            string unsignedText = negative ? trimmed[1..].TrimStart() : trimmed;

            if (unsignedText.Length == 0 || unsignedText[0] is '-' or '+')
            {
                milliseconds = 0;
                return false;
            }

            if (!EditorTimestampParser.TryParse(unsignedText, out var parsedTime, out _))
            {
                milliseconds = 0;
                return false;
            }

            double value = Math.Round(parsedTime.Value.TotalMilliseconds) * (negative ? -1 : 1);

            if (!GimmickSection.IsValidTime(value))
            {
                milliseconds = 0;
                return false;
            }

            if (allowMapEnd && value < 0)
            {
                milliseconds = -1;
                return true;
            }

            milliseconds = value == 0 ? 0 : value;
            return true;
        }

        private FormTextBox time(LocalisableString caption, Func<GimmickSection, double> get, Action<GimmickSection, double> set, bool isEnd = false)
        {
            var box = new FormTextBox
            {
                Caption = caption,
                PlaceholderText = isEnd ? MAP_END_TIMECODE : "00:00:000",
                HintText = isEnd ? $"Map timecode (mm:ss:fff) or ms. Leave empty or enter {MAP_END_TIMECODE} for map end." : "Map timecode (mm:ss:fff) or ms.",
                SelectAllOnFocus = true,
            };
            box.OnCommit += (_, _) =>
            {
                if (TryParseTimecode(box.Current.Value, isEnd, out double value))
                {
                    var section = selected.Value;
                    double current = section != null ? Math.Round(get(section)) : double.NaN;
                    if (isEnd && current < 0)
                        current = -1;

                    if (value != current)
                        edit(s => set(s, value));
                    else
                        refresh();
                }
                else
                {
                    refresh();
                }
            };
            refreshActions.Add(s => box.Current.Value = FormatTimecode(get(s), isEnd));
            return box;
        }

        /// <summary>
        /// A HP change in percent of full HP, positive gives HP.
        /// </summary>
        private FormTextBox hpChange(LocalisableString caption, Func<GimmickSection, float> get, Action<GimmickSection, float> set, double lazerValue, LocalisableString hint = default)
            => number(caption, get, (s, v) => set(s, clamp(v, -100, 100)), double.IsNaN(lazerValue) ? "unchanged" : defaultText(lazerValue), "%", hint, true);

        private FormTextBox percent(LocalisableString caption, Func<GimmickSection, float> get, Action<GimmickSection, float> set, LocalisableString placeholder, LocalisableString hint = default)
            => number(caption, get, set, placeholder, "%", hint);

        // the suffix is optional when typing. Empty is NaN.
        private FormTextBox number(LocalisableString caption, Func<GimmickSection, float> get, Action<GimmickSection, float> set, LocalisableString placeholder, string suffix,
                                   LocalisableString hint = default, bool signed = false)
        {
            var box = new FormTextBox { Caption = caption, HintText = hint, PlaceholderText = placeholder };
            box.OnCommit += (_, _) => edit(s => set(s, parseNumber(box.Current.Value, suffix)));
            refreshActions.Add(s => box.Current.Value = formatNumber(get(s), suffix, signed));
            return box;
        }

        // a percent of the section (40%), or a duration from its start (20s, 500ms). Empty is 100%.
        private FormTextBox gradualTarget(LocalisableString caption, Func<GimmickSection, GradualTarget> get, Action<GimmickSection, GradualTarget> set, LocalisableString hint = default)
        {
            var box = new FormTextBox { Caption = caption, HintText = hint, PlaceholderText = "100%" };
            box.OnCommit += (_, _) => edit(s => set(s, GradualTarget.Parse(box.Current.Value)));
            refreshActions.Add(s => box.Current.Value = get(s).ToString() ?? string.Empty);
            return box;
        }

        // a count, or a percent of the section's notes. Empty is unlimited.
        private FormTextBox count(LocalisableString caption, Func<GimmickSection, CountLimit> get, Action<GimmickSection, CountLimit> set, LocalisableString hint = default)
        {
            var box = new FormTextBox { Caption = caption, HintText = hint, PlaceholderText = "unlimited" };
            box.OnCommit += (_, _) => edit(s => set(s, CountLimit.Parse(box.Current.Value)));
            refreshActions.Add(s => box.Current.Value = get(s).ToString() ?? string.Empty);
            return box;
        }

        private static float parseNumber(string text, string suffix)
        {
            text = text.Trim();
            if (suffix.Length > 0 && text.EndsWith(suffix, StringComparison.Ordinal))
                text = text[..^suffix.Length];

            return GimmickSection.ParseNumber(text.Trim());
        }

        private static string formatNumber(float value, string suffix, bool signed = false)
        {
            if (float.IsNaN(value))
                return string.Empty;

            value = MathF.Round(value, 3);
            if (value == 0)
                value = 0; // no "-0".

            return $"{(signed && value > 0 ? "+" : string.Empty)}{value.ToString(CultureInfo.InvariantCulture)}{suffix}";
        }

        private FormDropdown<HitResult> routing(LocalisableString caption, Func<GimmickSection, HitResult> get, Action<GimmickSection, HitResult> set)
        {
            var routingDropdown = new RoutingDropdown { Caption = caption, Items = new[] { HitResult.None, HitResult.Great, HitResult.Ok, HitResult.Meh } };
            routingDropdown.Current.BindValueChanged(v => edit(s => set(s, v.NewValue)));
            refreshActions.Add(s => routingDropdown.Current.Value = get(s));
            return routingDropdown;
        }

        private partial class RoutingDropdown : FormDropdown<HitResult>
        {
            protected override LocalisableString GenerateItemText(HitResult item) => item switch
            {
                HitResult.Great => "300",
                HitResult.Ok => "100",
                HitResult.Meh => "50",
                _ => "Nothing"
            };
        }

        #endregion
    }

    public enum GimmickSettingsPart
    {
        Basics,
        Mods,
        Difficulty,
        HP,
        FailRules,
    }
}
