//Created for Patchsu. Not affiliated with ppy Pty Ltd

#nullable disable

using JetBrains.Annotations;
using Newtonsoft.Json;

namespace osu.Game.Rulesets.Objects
{
    public partial class HitObject
    {
        [JsonIgnore]
        [CanBeNull]
        public Beatmaps.Gimmicks.HitObjectGimmick Gimmick
        {
            get;
            set
            {
                // The editor can switch a live object between scoring and ignored judgements.
                if (field != null || value != null)
                    judgement = null;
                field = value;
            }
        }

        [JsonIgnore]
        public virtual bool IsFakeNote => inheritedFakeNote;

        [JsonIgnore]
        public bool IsSilentFakeNote => IsFakeNote && (inheritedSilentFakeNote || Gimmick?.PlayFakeHitsounds == false);

        private bool inheritedFakeNote;
        private bool inheritedSilentFakeNote;

        private void inheritFakeNote(bool isFake, bool isSilent)
        {
            inheritedSilentFakeNote = isSilent;

            if (inheritedFakeNote == isFake)
                return;

            inheritedFakeNote = isFake;
            judgement = null;
        }
    }
}
