//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0012 local test (not part of the patch).

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Skinning;
using osu.Game.Rulesets.Osu.UI;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests
{
    /// <summary>
    /// Required-key circles show green/red split circle and approach circle textures in every skin, and plain ones without a required key.
    /// </summary>
    public partial class TestSceneRequiredKeySkins : OsuSkinnableTestScene
    {
        private readonly List<DrawableHitCircle> keyed = new List<DrawableHitCircle>();
        private readonly List<DrawableHitCircle> plain = new List<DrawableHitCircle>();

        [Test]
        public void TestSplitVisuals()
        {
            AddStep("create circles", () =>
            {
                keyed.Clear();
                plain.Clear();

                SetContents(_ =>
                {
                    var playfield = new OsuPlayfield { RelativeSizeAxes = Axes.Both };
                    playfield.Add(create(HitObjectRequiredKey.Left, new Vector2(-60, 0), keyed));
                    playfield.Add(create(HitObjectRequiredKey.None, new Vector2(60, 0), plain));
                    return playfield;
                });
            });

            AddUntilStep("keyed approach circles split", () => keyed.Count > 0 && keyed.All(c => approachSplitVisible(c) && !normalApproachVisible(c)));
            AddAssert("keyed circle pieces split", () => keyed.All(circleSplitVisible));
            AddAssert("plain approach circles not split", () => plain.All(c => !approachSplitVisible(c) && normalApproachVisible(c)));
            AddAssert("plain circle pieces not split", () => plain.All(c => !circleSplitVisible(c)));
        }

        private DrawableHitCircle create(HitObjectRequiredKey key, Vector2 offset, List<DrawableHitCircle> list)
        {
            var circle = new HitCircle
            {
                StartTime = Time.Current + 1000,
                Position = OsuPlayfield.BASE_SIZE / 2 + offset,
                Gimmick = new HitObjectGimmick { RequiredKey = key },
            };
            circle.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            var drawable = new DrawableHitCircle(circle);
            list.Add(drawable);
            return drawable;
        }

        private static bool approachSplitVisible(DrawableHitCircle c)
            => c.ApproachCircle.ChildrenOfType<SplitTextureSprite>().Any(s => s.Alpha > 0.5f);

        private static bool normalApproachVisible(DrawableHitCircle c)
            => c.ApproachCircle.ChildrenOfType<osu.Framework.Graphics.Sprites.Sprite>().Single(s => s.Parent is RequiredKeyApproachCircle).Alpha > 0.5f;

        // Triangles and legacy circles use SplitTextureSprite; argon draws its own split circle (any masked half container).
        private static bool circleSplitVisible(DrawableHitCircle c)
            => c.CirclePiece.ChildrenOfType<SplitTextureSprite>().Any(s => s.Alpha > 0.5f)
               || c.CirclePiece.ChildrenOfType<Drawable>().Any(d => d.GetType().Name == "ArgonSplitCircle" && d.Alpha > 0.5f);
    }
}
