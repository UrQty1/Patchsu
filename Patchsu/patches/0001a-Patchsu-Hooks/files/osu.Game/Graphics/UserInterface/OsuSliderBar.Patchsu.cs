//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Graphics.Cursor;
using osu.Game.Overlays.Mods;

namespace osu.Game.Graphics.UserInterface
{
    public abstract partial class OsuSliderBar<T> : IHasCustomTooltip, IModPreviewSliderOwnerTarget
    {
        IHasCustomTooltip? IModPreviewSliderOwnerTarget.CustomTooltipOwner
        {
            get => CustomTooltipOwner;
            set => CustomTooltipOwner = value;
        }

        protected IHasCustomTooltip? CustomTooltipOwner { get; set; }

        public virtual ITooltip GetCustomTooltip() => CustomTooltipOwner?.GetCustomTooltip() ?? null!;

        public virtual object? TooltipContent => CustomTooltipOwner?.TooltipContent;
    }
}
