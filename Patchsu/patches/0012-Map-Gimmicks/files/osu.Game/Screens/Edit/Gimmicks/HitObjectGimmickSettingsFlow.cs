//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osuTK;

namespace osu.Game.Screens.Edit.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): shared controls for editing per-hit-object gimmick overrides, used by both
    /// <see cref="HitObjectGimmickToolboxGroup"/> and <see cref="Compose.Components.Timeline.GimmickPointPiece"/>.
    /// </summary>
    public partial class HitObjectGimmickSettingsFlow : FillFlowContainer
    {
        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        private readonly Func<IReadOnlyList<HitObject>> getTargets;
        private readonly List<Action<IReadOnlyList<HitObject>>> refreshActions = new List<Action<IReadOnlyList<HitObject>>>();

        private FillFlowContainer fakeNoteSettings = null!;
        private RequiredKeyDropdown requiredKeyDropdown = null!;
        private FormTextBox csBox = null!;
        private FormTextBox arBox = null!;
        private FormTextBox odBox = null!;
        private FormTextBox hpLossBox = null!;

        private bool refreshing;

        public HitObjectGimmickSettingsFlow(Func<IReadOnlyList<HitObject>> getTargets)
        {
            this.getTargets = getTargets;

            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            Direction = FillDirection.Vertical;
            Spacing = new Vector2(5);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                check("Remove approach circle", g => g?.HideApproachCircle == true, (g, v) => g.HideApproachCircle = v,
                    "Hides the approach circle on the selected note(s)."),
                check("Turn into a decoy", g => g?.IsDecoy == true, (g, v) =>
                {
                    g.IsDecoy = v;
                    if (v)
                    {
                        g.IsFakeNote = false;
                        g.PlayFakeHitsounds = true;
                        g.RequiredKey = HitObjectRequiredKey.None;
                    }
                }, "Starts red and turns into its combo colour on approach. Clicking causes a miss; ignoring is safe. Circles only.", isCircle),
                check("Fake note (auto-hit)", g => g?.IsFakeNote == true, (g, v) =>
                {
                    g.IsFakeNote = v;
                    if (v)
                    {
                        g.IsDecoy = false;
                        g.RequiredKey = HitObjectRequiredKey.None;
                    }
                    else
                    {
                        g.PlayFakeHitsounds = true;
                    }
                }, "Plays automatically without taking clicks or affecting score or health.", supportsRequiredKey),
                fakeNoteSettings = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(5),
                    Padding = new MarginPadding { Left = 10 },
                    Alpha = 0,
                    Child = check("Play hitsounds", g => g?.PlayFakeHitsounds != false, (g, v) => g.PlayFakeHitsounds = v,
                        "Plays this note's hitsounds when it auto-hits.", isFakeNoteTarget),
                },
                check("Force Hidden", g => g?.ForceHidden == true, (g, v) => g.ForceHidden = v,
                    "Fades out the selected circles and sliders as with Hidden.", supportsRequiredKey),
                requiredKeyDropdown = createRequiredKeyDropdown(),
                csBox = number("Circle size", g => g?.CircleSize ?? float.NaN, (g, v) => g.CircleSize = clamp(v, GimmickDifficultyLimits.MIN_CIRCLE_SIZE, GimmickDifficultyLimits.MAX_CIRCLE_SIZE), string.Empty),
                arBox = number("Approach rate", g => g?.ApproachRate ?? float.NaN, (g, v) => g.ApproachRate = clamp(v, GimmickDifficultyLimits.MIN_APPROACH_RATE, GimmickDifficultyLimits.MAX_APPROACH_RATE), string.Empty),
                odBox = number("Overall difficulty", g => g?.OverallDifficulty ?? float.NaN, (g, v) => g.OverallDifficulty = clamp(v, GimmickDifficultyLimits.MIN_OVERALL_DIFFICULTY, GimmickDifficultyLimits.MAX_OVERALL_DIFFICULTY), string.Empty),
                hpLossBox = number("HP loss on hit", g => g?.HPLoss ?? float.NaN, (g, v) => g.HPLoss = clamp(v, -100, 100), "%",
                    "Percent of full HP taken away when this note is hit (negative values heal)."),
            };
        }

        public void Refresh()
        {
            var targets = getTargets();
            if (targets.Count == 0)
                return;

            refreshing = true;

            var difficulty = editorBeatmap.Difficulty;
            csBox.SetPlaceholderText(formatNumber(difficulty.CircleSize, string.Empty));
            arBox.SetPlaceholderText(formatNumber(difficulty.ApproachRate, string.Empty));
            odBox.SetPlaceholderText(formatNumber(difficulty.OverallDifficulty, string.Empty));
            hpLossBox.SetPlaceholderText("unchanged");

            requiredKeyDropdown.Current.Disabled = false;

            foreach (var action in refreshActions)
                action(targets);

            fakeNoteSettings.Alpha = targets.Any(isFakeNoteTarget) ? 1 : 0;
            requiredKeyDropdown.Current.Disabled = !targets.Any(supportsRequiredKey);

            refreshing = false;
        }

        private void edit(Action<HitObject, HitObjectGimmick> change)
        {
            var currentTargets = getTargets();
            if (refreshing || currentTargets.Count == 0)
                return;

            var targets = currentTargets.ToArray();

            editorBeatmap.BeginChange();

            foreach (var obj in targets)
            {
                var gimmick = obj.Gimmick ?? new HitObjectGimmick();
                change(obj, gimmick);
                obj.Gimmick = gimmick.IsEmpty ? null : gimmick;
                editorBeatmap.Update(obj);
            }

            editorBeatmap.EndChange();
            editorBeatmap.NotifyGimmicksChanged();
        }

        private static bool isCircle(HitObject hitObject) => hitObject is not IHasDuration;

        private static bool supportsRequiredKey(HitObject hitObject) => hitObject is not IHasDuration || hitObject is IHasPath;

        private static bool isFakeNoteTarget(HitObject hitObject) => supportsRequiredKey(hitObject) && hitObject.Gimmick?.IsFakeNote == true;

        private RequiredKeyDropdown createRequiredKeyDropdown()
        {
            var dropdown = new RequiredKeyDropdown
            {
                Caption = "Required key",
                HintText = "Only allows clicking this circle or slider head with K1/M1 or K2/M2; the other key counts as a miss.",
                Items = new HitObjectRequiredKey?[] { HitObjectRequiredKey.None, HitObjectRequiredKey.Left, HitObjectRequiredKey.Right },
            };

            dropdown.Current.BindValueChanged(v =>
            {
                if (v.NewValue is not HitObjectRequiredKey key)
                    return;

                edit((obj, g) =>
                {
                    if (!supportsRequiredKey(obj))
                        return;

                    g.RequiredKey = key;
                    if (key != HitObjectRequiredKey.None)
                    {
                        g.IsDecoy = false;
                        g.IsFakeNote = false;
                        g.PlayFakeHitsounds = true;
                    }
                });
            });

            refreshActions.Add(targets =>
            {
                HitObjectRequiredKey? first = null;
                bool mixed = false;

                foreach (var obj in targets)
                {
                    if (!supportsRequiredKey(obj))
                        continue;

                    HitObjectRequiredKey current = obj.Gimmick?.RequiredKey ?? HitObjectRequiredKey.None;

                    if (first == null)
                        first = current;
                    else if (first.Value != current)
                    {
                        mixed = true;
                        break;
                    }
                }

                dropdown.Current.Value = mixed ? null : (first ?? HitObjectRequiredKey.None);
            });

            return dropdown;
        }

        private partial class RequiredKeyDropdown : FormDropdown<HitObjectRequiredKey?>
        {
            protected override LocalisableString GenerateItemText(HitObjectRequiredKey? item) => item switch
            {
                HitObjectRequiredKey.None => "Any",
                HitObjectRequiredKey.Left => "K1 / M1 (Left)",
                HitObjectRequiredKey.Right => "K2 / M2 (Right)",
                _ => "Mixed",
            };
        }

        private static float clamp(float value, float min, float max) => float.IsNaN(value) ? value : Math.Clamp(value, min, max);

        private FormCheckBox check(LocalisableString caption, Func<HitObjectGimmick?, bool> get, Action<HitObjectGimmick, bool> set,
                                   LocalisableString hint, Func<HitObject, bool>? supports = null)
        {
            var checkBox = new FormCheckBox { Caption = caption, HintText = hint };
            checkBox.Current.BindValueChanged(v => edit((obj, g) =>
            {
                if (supports?.Invoke(obj) != false)
                    set(g, v.NewValue);
            }));
            refreshActions.Add(targets =>
            {
                bool any = false;
                bool allTrue = true;

                foreach (var obj in targets)
                {
                    if (supports?.Invoke(obj) == false)
                        continue;

                    any = true;
                    if (!get(obj.Gimmick))
                    {
                        allTrue = false;
                        break;
                    }
                }

                checkBox.Current.Disabled = false;
                checkBox.Current.Value = any && allTrue;
                checkBox.Current.Disabled = !any;
            });
            return checkBox;
        }

        private FormTextBox number(LocalisableString caption, Func<HitObjectGimmick?, float> get, Action<HitObjectGimmick, float> set,
                                   string suffix, LocalisableString hint = default)
        {
            var box = new FormTextBox { Caption = caption, HintText = hint, TabbableContentContainer = this };
            box.OnCommit += (_, newText) =>
            {
                if (newText)
                    edit((_, g) => set(g, parseNumber(box.Current.Value, suffix)));
            };
            refreshActions.Add(targets =>
            {
                float first = get(targets[0].Gimmick);
                bool mixed = false;

                for (int i = 1; i < targets.Count; i++)
                {
                    float current = get(targets[i].Gimmick);
                    if (!(float.IsNaN(first) && float.IsNaN(current)) && first != current)
                    {
                        mixed = true;
                        break;
                    }
                }

                if (mixed)
                {
                    box.Current.Value = string.Empty;
                    box.SetPlaceholderText("mixed");
                }
                else
                {
                    box.Current.Value = formatNumber(first, suffix);
                }
            });
            return box;
        }

        private static float parseNumber(string text, string suffix)
        {
            text = text.Trim();
            if (suffix.Length > 0 && text.EndsWith(suffix, StringComparison.Ordinal))
                text = text[..^suffix.Length];

            return GimmickSection.ParseNumber(text.Trim());
        }

        private static string formatNumber(float value, string suffix)
        {
            if (float.IsNaN(value))
                return string.Empty;

            value = MathF.Round(value, 3);
            if (value == 0)
                value = 0;

            return $"{value.ToString(CultureInfo.InvariantCulture)}{suffix}";
        }
    }
}
