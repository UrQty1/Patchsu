//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Localisation;

namespace osu.Game.Graphics.UserInterfaceV2
{
    public partial class FormTextBox
    {
        private LocalisableString? pendingPlaceholderText;
        private bool placeholderLoadHooked;

        /// <summary>
        /// Patchsu (0012): updates the placeholder text dynamically (e.g. map gimmick defaults that depend on beatmap or section settings).
        /// </summary>
        public void SetPlaceholderText(LocalisableString value)
        {
            if (textBox.IsNotNull())
            {
                textBox.PlaceholderText = value;
                return;
            }

            pendingPlaceholderText = value;

            if (!placeholderLoadHooked)
            {
                placeholderLoadHooked = true;
                OnLoadComplete += _ =>
                {
                    if (pendingPlaceholderText.HasValue && textBox.IsNotNull())
                        textBox.PlaceholderText = pendingPlaceholderText.Value;
                };
            }
        }
    }
}
