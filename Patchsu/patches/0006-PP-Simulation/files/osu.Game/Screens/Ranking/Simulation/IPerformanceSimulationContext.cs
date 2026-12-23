//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using osu.Framework.Input;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Screens.Ranking.Simulation
{
    /// <summary>
    /// Patchsu: canonical Tab-navigation order for editable statistics on the PP simulation screen.
    /// Fixed regardless of visual layout, resizing, or reordering in the Results V2 skin editor.
    /// </summary>
    public enum SimulationField
    {
        Accuracy = 0,
        MaxCombo = 1,
        Performance = 2,
        Great = 3,
        Ok = 4,
        Meh = 5,
        Miss = 6,
        SliderTick = 7,
        SmallTick = 8,
        SliderEnd = 9,
    }

    public interface ISimulationEditableField
    {
        bool CanFocus { get; }

        void Focus(IFocusManager? focusManager);
    }

    /// <summary>
    /// Patchsu: deterministic Tab / Shift+Tab focus ring across <see cref="SimulationField"/> slots.
    /// </summary>
    public sealed class SimulationTabNavigator
    {
        private const int slot_count = (int)SimulationField.SliderEnd + 1;

        private readonly ISimulationEditableField?[] slots = new ISimulationEditableField?[slot_count];

        public static SimulationField? FieldForHitResult(HitResult result) => result switch
        {
            HitResult.Great => SimulationField.Great,
            HitResult.Ok => SimulationField.Ok,
            HitResult.Meh => SimulationField.Meh,
            HitResult.Miss => SimulationField.Miss,
            HitResult.LargeTickHit => SimulationField.SliderTick,
            HitResult.SmallTickHit => SimulationField.SmallTick,
            HitResult.SliderTailHit => SimulationField.SliderEnd,
            _ => null,
        };

        public void Register(SimulationField field, ISimulationEditableField target)
        {
            int index = (int)field;

            if ((uint)index >= slot_count)
                return;

            // If a custom skin duplicates the statistics grid, keep the first registered field per slot.
            slots[index] ??= target;
        }

        public void Unregister(SimulationField field, ISimulationEditableField target)
        {
            int index = (int)field;

            if ((uint)index >= slot_count)
                return;

            if (ReferenceEquals(slots[index], target))
                slots[index] = null;
        }

        public void Clear() => Array.Clear(slots);

        public void FocusInitial(bool reverse, IFocusManager? focusManager)
        {
            if (focusManager == null)
                return;

            for (int step = 0; step < slot_count; step++)
            {
                int index = reverse ? slot_count - 1 - step : step;
                var slot = slots[index];

                if (slot?.CanFocus == true)
                {
                    slot.Focus(focusManager);
                    return;
                }
            }
        }

        public void FocusNext(SimulationField current, int direction, IFocusManager? focusManager)
        {
            if (focusManager == null)
                return;

            int stepDir = direction < 0 ? -1 : 1;
            int start = (int)current;

            for (int offset = 1; offset <= slot_count; offset++)
            {
                int index = ((start + offset * stepDir) % slot_count + slot_count) % slot_count;
                var slot = slots[index];

                if (slot?.CanFocus == true)
                {
                    slot.Focus(focusManager);
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Patchsu: resolved by Results V2 components when hosted inside <see cref="PerformanceSimulationScreen"/>.
    /// Absent (<see langword="null"/>) on the normal results screen so normal results incur no overhead.
    /// </summary>
    public interface IPerformanceSimulationContext
    {
        PerformanceSimulation Simulation { get; }

        PerformanceBreakdown? PerformanceBreakdown { get; }

        SimulationTabNavigator TabNavigator { get; }

        event Action? SimulationChanged;
    }
}
