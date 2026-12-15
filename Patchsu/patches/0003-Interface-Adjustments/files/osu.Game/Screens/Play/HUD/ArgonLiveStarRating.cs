// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//Patched for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Game.Configuration;
using osu.Game.Localisation.SkinComponents;
using osu.Game.Skinning;
using osu.Game.Utils;

namespace osu.Game.Screens.Play.HUD
{
    [SkinComponentGroup(@"Interface Improvements")]
    public partial class ArgonLiveStarRating : LiveStarRating
    {
        private ArgonCounterTextComponent text = null!;

        protected override double RollingDuration => 250;

        private const float alpha_when_invalid = 0.3f;

        [SettingSource("Wireframe opacity", "Controls the opacity of the wireframes behind the digits.")]
        public BindableFloat WireframeOpacity { get; } = new BindableFloat(0.25f)
        {
            Precision = 0.01f,
            MinValue = 0,
            MaxValue = 1,
        };

        [SettingSource(typeof(SkinnableComponentStrings), nameof(SkinnableComponentStrings.ShowLabel))]
        public Bindable<bool> ShowLabel { get; } = new BindableBool(true);

        public override bool IsValid
        {
            get => base.IsValid;
            set
            {
                if (value == IsValid)
                    return;

                base.IsValid = value;
                text.FadeTo(value ? 1 : alpha_when_invalid, 1000, Easing.OutQuint);
            }
        }

        public override double DisplayedCount
        {
            get => base.DisplayedCount;
            set
            {
                base.DisplayedCount = value;
                updateWireframe();
            }
        }

        private void updateWireframe()
        {
            double floored = double.IsFinite(DisplayedCount) && DisplayedCount > 0
                ? DisplayedCount.FloorToDecimalDigits(2)
                : 0;

            int wholeDigits = Math.Max(2, getWholeDigits(floored));

            // "##.##" has length wholeDigits + 3 (decimal point + 2 fractional digits).
            if (wholeDigits + 3 != text.WireframeTemplate.Length)
                text.WireframeTemplate = $"{new string('#', wholeDigits)}.##";
        }

        private static int getWholeDigits(double value)
        {
            int digits = 1;
            long whole = (long)Math.Min(value, 999_999_999);
            while ((whole /= 10) > 0)
                digits++;
            return digits;
        }

        protected override IHasText CreateText() => text = new ArgonCounterTextComponent(Anchor.TopRight, @"SR")
        {
            WireframeOpacity = { BindTarget = WireframeOpacity },
            WireframeTemplate = @"##.##",
            ShowLabel = { BindTarget = ShowLabel },
        };
    }
}
