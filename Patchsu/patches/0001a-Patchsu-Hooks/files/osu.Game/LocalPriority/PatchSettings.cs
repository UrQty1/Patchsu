// Added by Patchsu

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Overlays.Settings;

namespace osu.Game.LocalPriority
{
    /// <summary>
    /// Settings → "Patchsu" (its own tab, right under Online). Every patch with settings adds its own "Patch N. …" subsection
    /// (a <see cref="PatchSettingsSubsection"/> in one of its own files), so no patch has to edit this list.
    /// They are shown in patch order. The tab is only added when at least one patch has settings.
    /// </summary>
    public partial class LocalPrioritySection : SettingsSection
    {
        private static readonly Type[] subsection_types = typeof(LocalPrioritySection).Assembly.GetTypes()
                                                                                       .Where(t => t.IsSubclassOf(typeof(PatchSettingsSubsection)) && !t.IsAbstract)
                                                                                       .ToArray();

        /// <summary>
        /// Whether any applied patch has settings here.
        /// </summary>
        public static bool HasSubsections => subsection_types.Length > 0;

        public override LocalisableString Header => @"Patchsu";

        public override IEnumerable<LocalisableString> FilterTerms => base.FilterTerms.Concat(new LocalisableString[] { @"local", @"offline", @"profile", @"patch" });

        public override Drawable CreateIcon() => new SpriteIcon
        {
            Icon = FontAwesome.Solid.UserShield,
        };

        public LocalPrioritySection()
        {
            Children = subsection_types.Select(t => (PatchSettingsSubsection)Activator.CreateInstance(t)!)
                                       .OrderBy(s => s.PatchNumber)
                                       .ToArray();
        }
    }

    /// <summary>
    /// The subsection of Settings → Patchsu that belongs to one patch file, titled "Patch N. Summary".
    /// Settings → Patchsu finds every subclass by itself, so a subclass only needs a public parameterless constructor.
    /// </summary>
    public abstract partial class PatchSettingsSubsection : SettingsSubsection
    {
        /// <summary>
        /// The number of the patch file (0002 → 2).
        /// </summary>
        public abstract int PatchNumber { get; }

        /// <summary>
        /// What the patch does, in a few words.
        /// </summary>
        protected abstract string Summary { get; }

        protected sealed override LocalisableString Header => $@"Patch {PatchNumber}. {Summary}";
    }
}
