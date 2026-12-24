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
        TotalScore = 0,
        Accuracy = 1,
        MaxCombo = 2,
        Performance = 3,
        Great = 4,
        Ok = 5,
        Meh = 6,
        Miss = 7,
        SliderTick = 8,
        SmallTick = 9,
        SliderEnd = 10,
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
        bool IsSimulationActive { get; }

        PerformanceSimulation? Simulation { get; }

        PerformanceBreakdown? PerformanceBreakdown { get; }

        SimulationTabNavigator TabNavigator { get; }

        event Action? SimulationChanged;

        event Action? SimulationModeChanged;
    }

    /// <summary>
    /// Patchsu: shared <see cref="IPerformanceSimulationContext"/> backing both <see cref="PerformanceSimulationScreen"/>
    /// and in-place simulation on <see cref="RankingV2.SoloResultsScreenV2"/>.
    /// </summary>
    internal sealed class PerformanceSimulationContext : IPerformanceSimulationContext
    {
        public bool IsSimulationActive { get; private set; }

        public PerformanceSimulation? Simulation { get; private set; }

        public PerformanceBreakdown? PerformanceBreakdown { get; private set; }

        public SimulationTabNavigator TabNavigator { get; } = new SimulationTabNavigator();

        public event Action? SimulationChanged;

        public event Action? SimulationModeChanged;

        public void SetActive(bool active, PerformanceSimulation? simulation, PerformanceBreakdown? performanceBreakdown)
        {
            IsSimulationActive = active;
            Simulation = simulation;
            PerformanceBreakdown = performanceBreakdown;

            if (!active)
                TabNavigator.Clear();

            SimulationModeChanged?.Invoke();
        }

        public void Update(PerformanceSimulation simulation, PerformanceBreakdown? performanceBreakdown)
        {
            Simulation = simulation;
            PerformanceBreakdown = performanceBreakdown;
        }

        public void NotifyChanged() => SimulationChanged?.Invoke();
    }
}
