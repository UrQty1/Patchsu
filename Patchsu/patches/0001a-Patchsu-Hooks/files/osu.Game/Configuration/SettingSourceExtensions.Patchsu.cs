//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Collections.Generic;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Game.Overlays.Mods;

namespace osu.Game.Configuration
{
    public static partial class SettingSourceExtensions
    {
        private static IEnumerable<Drawable> createSettingsControlsWithPreview(object obj)
        {
            using var properties = obj.GetOrderedSettingsSourceProperties().GetEnumerator();

            foreach (var created in createSettingsControlsCore(obj))
            {
                while (properties.MoveNext() && properties.Current.Item1.HideInSettings)
                {
                }

                if (created is IModPreviewSettingsTarget previewTarget
                    && properties.Current.Item2?.GetValue(obj) is IBindable sourceBindable)
                {
                    previewTarget.AttachModPreviewSource(obj, sourceBindable);
                }

                yield return created;
            }
        }
    }
}
