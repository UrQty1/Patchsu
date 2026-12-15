//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Adapted from Modosu (Azuuryy), GPL-3.0. See LICENCE-Modosu.txt.

using System.Runtime.CompilerServices;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Modosu.Utils
{
    public static partial class ModosuHitObjectGenerationUtils
    {
        /// <summary>
        /// Remembers the original positions (and slider path control points) of a beatmap's hit objects
        /// on first use, and restores them on subsequent uses so repeated <c>ApplyToBeatmap</c> passes
        /// do not compound.
        /// </summary>
        public class OriginalHitObjectStateStore
        {
            private readonly ConditionalWeakTable<OsuHitObject, object> originalPositions = new();
            private readonly ConditionalWeakTable<Slider, object> originalSliderPaths = new();

            public void Restore(OsuBeatmap osuBeatmap)
            {
                var hitObjects = osuBeatmap.HitObjects;
                for (int i = 0; i < hitObjects.Count; i++)
                {
                    var obj = hitObjects[i];

                    if (!originalPositions.TryGetValue(obj, out var pos))
                        originalPositions.Add(obj, obj.Position);
                    else
                        obj.Position = (Vector2)pos;

                    if (obj is Slider slider)
                    {
                        var controlPoints = slider.Path.ControlPoints;
                        if (!originalSliderPaths.TryGetValue(slider, out var pathState))
                        {
                            var pts = new Vector2[controlPoints.Count];
                            for (int j = 0; j < pts.Length; j++)
                                pts[j] = controlPoints[j].Position;
                            originalSliderPaths.Add(slider, pts);
                        }
                        else
                        {
                            var pts = (Vector2[])pathState;
                            int count = controlPoints.Count < pts.Length ? controlPoints.Count : pts.Length;
                            for (int j = 0; j < count; j++)
                                controlPoints[j].Position = pts[j];
                        }
                    }
                }
            }
        }
    }
}
