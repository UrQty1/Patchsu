// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;

namespace osu.Game.Screens.Edit
{
    public partial class EditorBeatmap
    {
        BeatmapGimmicks IBeatmap.Gimmicks
        {
            get => PlayableBeatmap.Gimmicks;
            set => PlayableBeatmap.Gimmicks = value;
        }

        /// <summary>
        /// Patchsu (0012): invoked after the gimmick sections (<see cref="IBeatmap.Gimmicks"/>) were changed, including by undo / redo.
        /// Change them inside a change (BeginChange / EndChange), then call <see cref="NotifyGimmicksChanged"/>.
        /// </summary>
        public event Action GimmicksChanged;

        public void NotifyGimmicksChanged() => GimmicksChanged?.Invoke();

        /// <summary>
        /// Patchsu (0012): the gimmick section being edited (shared by the timeline and the gimmick toolbox), or null.
        /// </summary>
        public readonly Bindable<GimmickSection> SelectedGimmickSection = new Bindable<GimmickSection>();
    }
}
