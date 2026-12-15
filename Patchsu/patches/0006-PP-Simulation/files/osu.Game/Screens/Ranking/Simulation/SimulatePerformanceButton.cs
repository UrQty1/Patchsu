//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osuTK;

namespace osu.Game.Screens.Ranking.Simulation
{
    /// <summary>
    /// Patchsu: the results screen's bottom row button that opens the PP simulation for the shown score.
    /// Same shape as the collection / favourite buttons next to it.
    /// </summary>
    public partial class SimulatePerformanceButton : GrayButton
    {
        public SimulatePerformanceButton(Action action)
            : base(FontAwesome.Solid.Calculator)
        {
            Size = new Vector2(75, 30);
            TooltipText = "simulate PP";
            Action = action;
        }
    }
}
