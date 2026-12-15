//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;

namespace osu.Game.Rulesets.Mods
{
    public abstract partial class ModWithVisibilityAdjustment
    {
        public Func<double, bool>? ActiveAt { get; set; }

        public Func<HitObject, bool>? ActiveFor { get; set; }

        public bool IsActiveFor(HitObject hitObject) => ActiveFor?.Invoke(hitObject) ?? ActiveAt?.Invoke(hitObject.StartTime) ?? true;

        protected bool IsActive(DrawableHitObject drawable)
        {
            if (ActiveFor == null && ActiveAt == null)
                return true;

            while (drawable.ParentHitObject != null)
                drawable = drawable.ParentHitObject;

            return IsActiveFor(drawable.HitObject);
        }
    }
}
