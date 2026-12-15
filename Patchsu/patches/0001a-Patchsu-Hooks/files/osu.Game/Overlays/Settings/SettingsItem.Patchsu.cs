//Created for Patchsu. Not affiliated with ppy Pty Ltd

#nullable disable

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Cursor;
using osu.Game.Beatmaps;
using osu.Game.Overlays.Mods;

namespace osu.Game.Overlays.Settings
{
    public abstract partial class SettingsItem<T> : IHasCustomTooltip, IModPreviewSettingsTarget
    {
        [Resolved(canBeNull: true)]
        protected OverlayColourProvider ColourProvider { get; private set; }

        // Stored as object (not IBindable/IUnbindable) so Drawable.UnbindAllBindables() never calls UnbindAll()
        // on the source object's master bindable when temporary SettingsItems (e.g. ModSettingChangeTracker) are disposed.
        private object settingSourceBindable;
        private ModPreviewContent cachedPreviewContent;
        private IDisposable previewDependencySubscription;
        private IBindable<WorkingBeatmap> previewBeatmap;
        private bool usesModSettingPreview;

        void IModPreviewSettingsTarget.AttachModPreviewSource(object source, IBindable bindable)
        {
            SettingSourceObject = source;
            settingSourceBindable = bindable;
        }

        public virtual ITooltip GetCustomTooltip() => usesModSettingPreview ? new ModPreviewTooltip(ColourProvider) : null!;

        public virtual object TooltipContent
        {
            get
            {
                if (!usesModSettingPreview || SettingSourceObject is not IHasModSettingPreview provider || settingSourceBindable is not IBindable bindable)
                    return null;

                return cachedPreviewContent ??= provider.CreateSettingPreview(bindable, previewBeatmap?.Value);
            }
        }

        private void invalidatePreview() => cachedPreviewContent = null;

        private void initModSettingPreview(IBindable<WorkingBeatmap> beatmap, Bindable<WorkingBeatmap> writableBeatmap)
        {
            if (Control is IModPreviewSliderOwnerTarget sliderTarget)
                sliderTarget.CustomTooltipOwner = this;

            if (SettingSourceObject is IHasModSettingPreview provider && settingSourceBindable is IBindable bindable)
            {
                var resolvedBeatmap = beatmap ?? writableBeatmap;
                cachedPreviewContent = provider.CreateSettingPreview(bindable, resolvedBeatmap?.Value);
                if (cachedPreviewContent != null)
                {
                    usesModSettingPreview = true;
                    SettingChanged += invalidatePreview;
                    previewDependencySubscription = provider.SubscribePreviewDependencies(bindable, invalidatePreview);
                    if (resolvedBeatmap != null)
                    {
                        previewBeatmap = resolvedBeatmap.GetBoundCopy();
                        previewBeatmap.ValueChanged += _ => invalidatePreview();
                    }
                }
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            previewDependencySubscription?.Dispose();
            previewDependencySubscription = null;
            base.Dispose(isDisposing);
        }
    }
}
