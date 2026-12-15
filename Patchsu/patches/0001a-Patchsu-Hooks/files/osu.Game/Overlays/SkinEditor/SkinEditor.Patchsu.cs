//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Linq;
using osu.Game.Skinning;

namespace osu.Game.Overlays.SkinEditor
{
    public partial class SkinEditor
    {
        // Patchsu: components marked with SkinComponentGroupAttribute get a section of their own, below the regular ones.
        private void addGroupedComponentToolboxes(GlobalSkinnableContainerLookup lookup, SkinnableContainer skinComponentsContainer, Action<Type> requestPlacement)
        {
            foreach (var ruleset in new[] { lookup.Ruleset, null }.Distinct())
            {
                var groups = SerialisedDrawableInfo.GetAllAvailableDrawables(ruleset)
                                                   .Select(SkinComponentGroupAttribute.GetGroup)
                                                   .OfType<string>()
                                                   .Distinct()
                                                   .Order();

                foreach (string group in groups)
                {
                    componentsSidebar.Add(new SkinComponentToolbox(skinComponentsContainer, ruleset, group)
                    {
                        RequestPlacement = requestPlacement
                    });
                }
            }
        }
    }
}
