//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0012 local test (not part of the patch).

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Replays;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.Osu.Scoring;
using osu.Game.Rulesets.Osu.Tests.Mods;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests
{
    public partial class TestSceneRequiredKeyGimmick : OsuModTestScene
    {
        private readonly List<JudgementResult> results = new List<JudgementResult>();

        private bool useRelaxPlayer;

        protected override TestPlayer CreateModPlayer(Ruleset ruleset)
        {
            results.Clear();
            var player = useRelaxPlayer ? new RelaxRequiredKeyPlayer(CurrentTestData, AllowFail) : base.CreateModPlayer(ruleset);
            player.OnLoadComplete += _ => player.ScoreProcessor.NewJudgement += results.Add;
            return player;
        }

        [Test]
        public void TestCircleHitAndMissByRequiredKey()
        {
            useRelaxPlayer = false;

            CreateModTest(new ModTestData
            {
                Autoplay = false,
                CreateBeatmap = () => new Beatmap
                {
                    HitObjects = new List<HitObject>
                    {
                        new HitCircle { StartTime = 500, Position = new Vector2(100, 100), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Left } },
                        new HitCircle { StartTime = 1000, Position = new Vector2(200, 100), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Left } },
                        new HitCircle { StartTime = 1500, Position = new Vector2(300, 100), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Right } },
                        new HitCircle { StartTime = 2000, Position = new Vector2(400, 100), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Right } },
                    },
                },
                ReplayFrames = new List<ReplayFrame>
                {
                    // Note 1 (Left): pressed Left -> hit
                    new OsuReplayFrame(500, new Vector2(100, 100), OsuAction.LeftButton),
                    new OsuReplayFrame(505, new Vector2(100, 100)),
                    // Note 2 (Left): pressed Right -> miss
                    new OsuReplayFrame(1000, new Vector2(200, 100), OsuAction.RightButton),
                    new OsuReplayFrame(1005, new Vector2(200, 100)),
                    // Note 3 (Right): pressed Right -> hit
                    new OsuReplayFrame(1500, new Vector2(300, 100), OsuAction.RightButton),
                    new OsuReplayFrame(1505, new Vector2(300, 100)),
                    // Note 4 (Right): pressed Left -> miss
                    new OsuReplayFrame(2000, new Vector2(400, 100), OsuAction.LeftButton),
                    new OsuReplayFrame(2005, new Vector2(400, 100)),
                },
                PassCondition = () => results.Count == 4
                                      && results[0].Type == HitResult.Great
                                      && results[1].Type == HitResult.Miss
                                      && results[2].Type == HitResult.Great
                                      && results[3].Type == HitResult.Miss,
            });
        }

        [Test]
        public void TestEarlyWrongKeyDoesNotPoisonCorrectHit()
        {
            useRelaxPlayer = false;

            CreateModTest(new ModTestData
            {
                Autoplay = false,
                CreateBeatmap = () => new Beatmap
                {
                    HitObjects = new List<HitObject>
                    {
                        new HitCircle { StartTime = 1000, Position = new Vector2(200, 200), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Left } },
                    },
                },
                ReplayFrames = new List<ReplayFrame>
                {
                    // Way outside hit window: pressing Right must not poison the later Left press.
                    new OsuReplayFrame(450, new Vector2(200, 200), OsuAction.RightButton),
                    new OsuReplayFrame(460, new Vector2(200, 200)),
                    new OsuReplayFrame(1000, new Vector2(200, 200), OsuAction.LeftButton),
                    new OsuReplayFrame(1010, new Vector2(200, 200)),
                },
                PassCondition = () => results.Count == 1 && results[0].Type == HitResult.Great,
            });
        }

        [Test]
        public void TestSliderHeadChecksRequiredKeyOnly()
        {
            useRelaxPlayer = false;

            CreateModTest(new ModTestData
            {
                Autoplay = false,
                CreateBeatmap = () =>
                {
                    var beatmap = new Beatmap
                    {
                        Difficulty = { SliderMultiplier = 1.0 },
                        HitObjects = new List<HitObject>
                        {
                            new Slider
                            {
                                StartTime = 500,
                                Position = new Vector2(100, 150),
                                Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(100, 0) }),
                                Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Left },
                            },
                            new Slider
                            {
                                StartTime = 2000,
                                Position = new Vector2(100, 250),
                                Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(100, 0) }),
                                Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Left },
                            },
                        },
                    };
                    beatmap.ControlPointInfo.Add(0, new osu.Game.Beatmaps.ControlPoints.TimingControlPoint { BeatLength = 500 });
                    return beatmap;
                },
                ReplayFrames = new List<ReplayFrame>
                {
                    // First slider (500..1000): wrong key on head (Right) -> head misses, holding still tracks body/tail.
                    new OsuReplayFrame(500, new Vector2(100, 150), OsuAction.RightButton),
                    new OsuReplayFrame(750, new Vector2(150, 150), OsuAction.RightButton),
                    new OsuReplayFrame(1000, new Vector2(200, 150), OsuAction.RightButton),
                    new OsuReplayFrame(1050, new Vector2(200, 150)),
                    // Second slider (2000..2500): correct key on head (Left) -> head hits and body/tail tracks.
                    new OsuReplayFrame(2000, new Vector2(100, 250), OsuAction.LeftButton),
                    new OsuReplayFrame(2250, new Vector2(150, 250), OsuAction.LeftButton),
                    new OsuReplayFrame(2500, new Vector2(200, 250), OsuAction.LeftButton),
                    new OsuReplayFrame(2550, new Vector2(200, 250)),
                },
                PassCondition = () =>
                {
                    var heads = results.Where(r => r.HitObject is SliderHeadCircle).ToList();
                    var tails = results.Where(r => r.HitObject is SliderTailCircle).ToList();
                    return heads.Count == 2
                           && tails.Count == 2
                           && heads[0].Type == HitResult.Miss
                           && tails[0].IsHit
                           && heads[1].Type == HitResult.Great
                           && tails[1].IsHit;
                },
            });
        }

        [Test]
        public void TestClassicSliderHeadWrongKeyMissesAsLargeTickMiss()
        {
            useRelaxPlayer = false;

            CreateModTest(new ModTestData
            {
                Mod = new OsuModClassic(),
                Autoplay = false,
                CreateBeatmap = () => new Beatmap
                {
                    HitObjects = new List<HitObject>
                    {
                        new Slider
                        {
                            StartTime = 500,
                            Position = new Vector2(100, 150),
                            Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(100, 0) }),
                            Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Left },
                        },
                    },
                },
                ReplayFrames = new List<ReplayFrame>
                {
                    new OsuReplayFrame(500, new Vector2(100, 150), OsuAction.RightButton),
                    new OsuReplayFrame(510, new Vector2(100, 150)),
                },
                PassCondition = () => results.Any(r => r.HitObject is SliderHeadCircle && r.Type == HitResult.LargeTickMiss),
            });
        }

        [Test]
        public void TestAutoplayFollowsRequiredKey()
        {
            useRelaxPlayer = false;

            CreateModTest(new ModTestData
            {
                Autoplay = true,
                CreateBeatmap = () => new Beatmap
                {
                    HitObjects = new List<HitObject>
                    {
                        new HitCircle { StartTime = 500, Position = new Vector2(100, 100), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Right } },
                        new HitCircle { StartTime = 540, Position = new Vector2(140, 100), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Right } },
                        new HitCircle { StartTime = 580, Position = new Vector2(180, 100), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Left } },
                        new HitCircle { StartTime = 620, Position = new Vector2(220, 100), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Left } },
                        new Slider
                        {
                            StartTime = 900,
                            Position = new Vector2(260, 150),
                            Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(120, 0) }),
                            Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Right },
                        },
                    },
                },
                PassCondition = () => Player.ScoreProcessor.HasCompleted.Value
                                      && Player.ScoreProcessor.JudgedHits > 0
                                      && results.All(r => r.IsHit),
            });
        }

        [Test]
        public void TestAlternateAllowsMappedRequiredKey()
        {
            useRelaxPlayer = false;

            CreateModTest(new ModTestData
            {
                Mod = new OsuModAlternate(),
                Autoplay = false,
                CreateBeatmap = () => new Beatmap
                {
                    HitObjects = new List<HitObject>
                    {
                        new HitCircle { StartTime = 500, Position = new Vector2(100, 100) },
                        new HitCircle { StartTime = 1000, Position = new Vector2(200, 100), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Left } },
                        new HitCircle { StartTime = 1500, Position = new Vector2(300, 100) },
                    },
                },
                ReplayFrames = new List<ReplayFrame>
                {
                    // Note 1: Left -> LastAcceptedAction = Left.
                    new OsuReplayFrame(500, new Vector2(100, 100), OsuAction.LeftButton),
                    new OsuReplayFrame(505, new Vector2(100, 100)),
                    // Note 2 (RequiredKey = Left): Left must pass through Alternate.
                    new OsuReplayFrame(1000, new Vector2(200, 100), OsuAction.LeftButton),
                    new OsuReplayFrame(1005, new Vector2(200, 100)),
                    // Note 3 (normal): Right alternates cleanly after Left.
                    new OsuReplayFrame(1500, new Vector2(300, 100), OsuAction.RightButton),
                    new OsuReplayFrame(1505, new Vector2(300, 100)),
                },
                PassCondition = () => Player.ScoreProcessor.Combo.Value == 3 && results.Count == 3 && results.All(r => r.Type == HitResult.Great),
            });
        }

        [Test]
        public void TestSingleTapAllowsMappedRequiredKeyAndKeepsLockedKey()
        {
            useRelaxPlayer = false;

            CreateModTest(new ModTestData
            {
                Mod = new OsuModSingleTap(),
                Autoplay = false,
                CreateBeatmap = () => new Beatmap
                {
                    HitObjects = new List<HitObject>
                    {
                        new HitCircle { StartTime = 500, Position = new Vector2(100, 100) },
                        new HitCircle { StartTime = 1000, Position = new Vector2(200, 100), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Right } },
                        new HitCircle { StartTime = 1500, Position = new Vector2(300, 100) },
                    },
                },
                ReplayFrames = new List<ReplayFrame>
                {
                    // Note 1: locks SingleTap to Left.
                    new OsuReplayFrame(500, new Vector2(100, 100), OsuAction.LeftButton),
                    new OsuReplayFrame(505, new Vector2(100, 100)),
                    // Note 2 (RequiredKey = Right): Right passes through SingleTap without losing Left lock.
                    new OsuReplayFrame(1000, new Vector2(200, 100), OsuAction.RightButton),
                    new OsuReplayFrame(1005, new Vector2(200, 100)),
                    // Note 3 (normal): Left still works under SingleTap.
                    new OsuReplayFrame(1500, new Vector2(300, 100), OsuAction.LeftButton),
                    new OsuReplayFrame(1505, new Vector2(300, 100)),
                },
                PassCondition = () => Player.ScoreProcessor.Combo.Value == 3 && results.Count == 3 && results.All(r => r.Type == HitResult.Great),
            });
        }

        [Test]
        public void TestRelaxFollowsRequiredKey()
        {
            useRelaxPlayer = true;

            CreateModTest(new ModTestData
            {
                Mod = new OsuModRelax(),
                Autoplay = false,
                CreateBeatmap = () => new Beatmap
                {
                    Difficulty = { OverallDifficulty = 9 },
                    HitObjects = new List<HitObject>
                    {
                        new HitCircle { StartTime = 500, Position = new Vector2(100, 100), HitWindows = new OsuHitWindows(), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Right } },
                        new HitCircle { StartTime = 1000, Position = new Vector2(200, 100), HitWindows = new OsuHitWindows(), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Right } },
                        new HitCircle { StartTime = 1500, Position = new Vector2(300, 100), HitWindows = new OsuHitWindows(), Gimmick = new HitObjectGimmick { RequiredKey = HitObjectRequiredKey.Left } },
                    },
                },
                ReplayFrames = new List<ReplayFrame>
                {
                    new OsuReplayFrame(0, new Vector2(100, 100)),
                    new OsuReplayFrame(550, new Vector2(100, 100)),
                    new OsuReplayFrame(600, new Vector2(200, 100)),
                    new OsuReplayFrame(1050, new Vector2(200, 100)),
                    new OsuReplayFrame(1100, new Vector2(300, 100)),
                    new OsuReplayFrame(1550, new Vector2(300, 100)),
                },
                PassCondition = () => results.Count == 3 && results.All(r => r.IsHit),
            });
        }

        private partial class RelaxRequiredKeyPlayer : ModTestPlayer
        {
            private readonly ModTestData data;

            public RelaxRequiredKeyPlayer(ModTestData data, bool allowFail)
                : base(data, allowFail)
            {
                this.data = data;
            }

            protected override void PrepareReplay()
            {
                DrawableRuleset?.SetReplayScore(new Score
                {
                    Replay = new Replay { Frames = data.ReplayFrames! },
                    ScoreInfo = new ScoreInfo { User = new APIUser { Username = @"Test" }, IsLegacyScore = true, Mods = new Mod[] { new OsuModRelax() } },
                });

                DrawableRuleset?.SetRecordTarget(Score);
            }
        }
    }
}
