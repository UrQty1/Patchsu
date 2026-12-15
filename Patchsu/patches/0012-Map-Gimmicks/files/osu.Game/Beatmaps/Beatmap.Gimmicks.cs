//Created for Patchsu. Not affiliated with ppy Pty Ltd

namespace osu.Game.Beatmaps
{
    public partial class Beatmap<T>
    {
        public Gimmicks.BeatmapGimmicks? Gimmicks { get; set; }

        IBeatmap IBeatmap.WithoutFakeNotes()
        {
            if (!HitObjects.Exists(h => h.IsFakeNote))
                return this;

            var filtered = Clone();
            filtered.HitObjects = HitObjects.FindAll(h => !h.IsFakeNote);
            return filtered;
        }
    }
}
