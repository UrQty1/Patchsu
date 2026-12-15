//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using osu.Framework.Allocation;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Online.API;
using osu.Game.Overlays.Mods;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Configuration;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Skinning.Default;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu patch 502: McOsu's "Mafham". Approach rate is set to negative infinity: every object (except spinners) is on screen
    /// from the moment the first one appears, without approach circles, follow points or the "not hittable yet" dim.
    /// </summary>
    /// <remarks>
    /// Only what is seen changes. Hit windows, stacking, star rating, PP and the autoplay replay stay as they are: the longer preempt
    /// is set on the gameplay copy of the beatmap only, after the autoplay replay was made, and the playfield's drawable hit objects
    /// still come alive at the normal approach rate. Like McOsu, the map appears a few seconds before the first object
    /// (<see cref="VIEW_TIME"/>), and the lead-in is longer still (<see cref="PREPARE_TIME"/>) to draw the map before it appears.
    ///
    /// Keeping thousands of live drawable hit objects on screen costs thousands of draw calls and about a megabyte of renderer memory
    /// per slider. Objects that aren't close yet are drawn into exponentially-sized cached frame buffers (<see cref="MafhamLayer"/>),
    /// keeping page count O(log N) (~11 pages even on 20-minute marathons). Large pages are built incrementally in small chunks using
    /// a small pool of reusable frozen drawables isolated from <see cref="ISkinSource.SourceChanged"/>, and split proactively in the
    /// background well before reaching the front.
    /// When an object's drawable comes alive, its picture is taken out in the same frame. The picture looks the same as the drawable,
    /// so nothing changes on screen.
    ///
    /// The pictures of a map's first drawing are kept in memory (<see cref="PictureCache"/>) and compressed on disk inside
    /// <c>patchsu-osu/mafham-cache/</c> (<see cref="DiskCache"/>), so retries and future sessions only need <see cref="RETRY_PREPARE_TIME"/>
    /// before the map appears and render cached textures directly without allocating duplicate page framebuffers.
    /// </remarks>
    public partial class OsuModMafham : Mod, IApplicableToDrawableRuleset<OsuHitObject>, IApplicableToDrawableHitObject, IHidesApproachCircles,
                                        IApplicableToGameplayStartTime, IApplicableToPlayer, IApplicableToHUD, IMcOsuMod, IPreparesInPlayerLoader, IHasModSettingPreview
    {
        /// <summary>
        /// How long (at least, in real time) the map is on screen before the first object needs to be hit.
        /// </summary>
        public const double VIEW_TIME = 3000;

        /// <summary>
        /// How long (in real time) gameplay runs before the map appears, so it's drawn by then.
        /// </summary>
        public const double PREPARE_TIME = 3000;

        /// <summary>
        /// Upper bound on the cold-cache lead-in for very long marathons (e.g. 20-minute to 1-hour+ maps).
        /// </summary>
        public const double MAX_PREPARE_TIME = 20000;

        /// <summary>
        /// Beatmap cost above which the cold-cache lead-in extends beyond <see cref="PREPARE_TIME"/>.
        /// Normal maps (~3 minutes and shorter) stay at exactly <see cref="PREPARE_TIME"/>.
        /// </summary>
        private const int extended_prepare_cost_threshold = 2500;

        /// <summary>
        /// How long (in real time) gameplay runs before the map appears when its pictures are kept from an earlier play or disk cache:
        /// enough for the player's opening animation, after which the kept pictures are put on screen in one frame.
        /// </summary>
        public const double RETRY_PREPARE_TIME = 1000;

        /// <summary>
        /// How long the map takes to fade in when it appears (like a hit object's fade-in).
        /// </summary>
        public const double FADE_IN_DURATION = 400;

        /// <summary>
        /// How long an object takes to brighten when its drawable comes alive (see <see cref="FarObjectBrightness"/>).
        /// </summary>
        public const double BRIGHTEN_DURATION = 200;

        /// <summary>
        /// How visible the not yet playable objects are while Mafham is switched off in a replay (by clicking its icon).
        /// </summary>
        public const float REPLAY_OFF_OPACITY = 0.1f;

        public override string Name => "Mafham";
        public override string Acronym => "MH";
        public override IconUsage? Icon => OsuIcon.ModMafham;
        public override LocalisableString Description => "Maybe infinity IS finite after all?";
        public override ModType Type => ModType.Fun;

        [SettingSource("Not active brightness", "How bright not active objects are until they come within the normal approach rate. Lower makes active objects stand out.",
            SettingControlType = typeof(SettingsPercentageSlider<float>))]
        public BindableFloat FarObjectBrightness { get; } = new BindableFloat(1)
        {
            MinValue = 0.1f,
            MaxValue = 1,
            Precision = 0.05f,
        };

        [SettingSource("First object approach circle", "Show the normal approach circle on the map's first object, so you can see when to click it.")]
        public BindableBool FirstObjectApproachCircle { get; } = new BindableBool();

        [SettingSource("Approach circle after breaks", "Show the normal approach circle on the first object after each break.")]
        public BindableBool AfterBreakApproachCircle { get; } = new BindableBool();

        [SettingSource("Approach circle after pause", "Show the normal approach circle on the next object after resuming from a pause.")]
        public BindableBool AfterPauseApproachCircle { get; } = new BindableBool();

        public ModPreviewContent? CreateSettingPreview(IBindable setting)
        {
            if (ReferenceEquals(setting, FarObjectBrightness))
                return createMafhamPreview(isApproachSetting: false);

            if (ReferenceEquals(setting, FirstObjectApproachCircle))
                return createMafhamPreview(isApproachSetting: true);

            return null;
        }

        public IDisposable? SubscribePreviewDependencies(IBindable setting, Action invalidate)
        {
            if (ReferenceEquals(setting, FarObjectBrightness))
                return new ModPreviewSubscription().Watch(FirstObjectApproachCircle, invalidate);

            if (ReferenceEquals(setting, FirstObjectApproachCircle))
                return new ModPreviewSubscription().Watch(FarObjectBrightness, invalidate);

            return null;
        }

        private ModPreviewContent createMafhamPreview(bool isApproachSetting)
        {
            const float circle_d = 21f;
            const float yRow = 20f;
            float stageH = yRow + 36f;
            float x0 = ModPreviewContent.DiagramStartX(circle_d) + 4f;
            const float step = 50f;

            float brightness = FarObjectBrightness.Value;
            bool showApproach = FirstObjectApproachCircle.Value;

            var circles = new PreviewCircleSpec[5];
            circles[0] = new PreviewCircleSpec(new Vector2(x0, yRow), "1", PreviewTone.Accent, circle_d, ApproachRingScale: showApproach ? 1.38f : 0f);
            for (int i = 1; i < 5; i++)
                circles[i] = new PreviewCircleSpec(new Vector2(x0 + i * step, yRow), PreviewCircleSpec.NumberText(i + 1), PreviewTone.Accent, circle_d, Brightness: brightness);

            var brackets = new[]
            {
                new PreviewBracketSpec(x0 + step - circle_d * 0.35f, x0 + 4f * step + circle_d * 0.35f, yRow + 16f, "Not active"),
            };

            var labels = new[]
            {
                new PreviewLabelSpec(new Vector2(0, yRow), "Notes", Emphasised: true),
                new PreviewLabelSpec(new Vector2(x0, yRow + 20f), showApproach ? "First" : "Next", Emphasised: false, Origin: Anchor.TopCentre, SubtleAnnotation: true),
            };

            string title = isApproachSetting ? "First object approach circle" : "Not active brightness";
            string val = isApproachSetting
                ? (showApproach ? "On" : "Off")
                : FormattableString.Invariant($"{brightness * 100:0}%");
            string desc = isApproachSetting
                ? (showApproach ? "Shows an approach circle on the map's first note." : "Hides approach circles on all notes, including the first.")
                : (showApproach ? "Dims not active notes so the first note stands out." : "Dims not active notes so the next note stands out.");

            return new ModPreviewContent(
                title,
                val,
                desc,
                stageH,
                circles: circles,
                labels: labels,
                brackets: brackets
            );
        }

        private IReadOnlyList<Period>? activePeriods;
        private SectionConfig[]? sectionConfigs;

        /// <summary>
        /// Patchsu (0012): the gameplay time ranges Mafham applies in (gimmick sections), or null for the whole beatmap.
        /// </summary>
        public IReadOnlyList<Period>? ActivePeriods
        {
            get => activePeriods;
            set
            {
                activePeriods = value;
                sectionConfigs = null;
            }
        }

        /// <summary>
        /// Patchsu (0012): configures per-section Mafham periods and their individual settings.
        /// </summary>
        public void SetSectionConfigs(IReadOnlyList<Period> periods, IReadOnlyList<float> farBrightness, IReadOnlyList<bool> firstApproach,
                                      IReadOnlyList<bool> afterBreakApproach, IReadOnlyList<bool> afterPauseApproach)
        {
            var configs = new SectionConfig[periods.Count];

            for (int i = 0; i < periods.Count; i++)
            {
                configs[i] = new SectionConfig(
                    periods[i],
                    Math.Clamp(farBrightness[i], FarObjectBrightness.MinValue, FarObjectBrightness.MaxValue),
                    firstApproach[i],
                    afterBreakApproach[i],
                    afterPauseApproach[i]);
            }

            activePeriods = periods;
            sectionConfigs = configs;
        }

        public readonly record struct SectionConfig(Period Period, float FarBrightness, bool FirstApproach, bool AfterBreakApproach, bool AfterPauseApproach);

        public override Mod DeepClone()
        {
            var clone = (OsuModMafham)base.DeepClone();
            clone.activePeriods = activePeriods;
            clone.sectionConfigs = sectionConfigs;
            return clone;
        }

        private SectionConfig[]? resolveSectionConfigs()
        {
            if (sectionConfigs != null)
                return sectionConfigs;

            if (activePeriods == null)
                return null;

            var configs = new SectionConfig[activePeriods.Count];

            for (int i = 0; i < activePeriods.Count; i++)
            {
                configs[i] = new SectionConfig(
                    activePeriods[i],
                    FarObjectBrightness.Value,
                    FirstObjectApproachCircle.Value,
                    AfterBreakApproachCircle.Value,
                    AfterPauseApproachCircle.Value);
            }

            return configs;
        }

        private static bool isInPeriod(double time, Period period) => time >= period.Start && time <= period.End;

        private readonly List<MafhamLayer> layers = new List<MafhamLayer>();
        private (IBeatmap Beatmap, double Time)? gameplayStartTime;

        private static Type[]? incompatible_mods;

        public override Type[] IncompatibleMods => incompatible_mods ??= new[]
        {
            typeof(IRequiresApproachCircles),
            typeof(OsuModHidden),
            typeof(OsuModFreezeFrame),
            typeof(OsuModTransform),
            typeof(OsuModWiggle),
            typeof(OsuModSpinIn),
            typeof(OsuModObjectScaleTween),
            typeof(OsuModMagnetised),
            typeof(OsuModRepel),
            typeof(OsuModDepth),
            typeof(OsuModBarrelRoll),
            typeof(OsuModStrictTracking),
        }.Concat(optionalIncompatibleTypes()).ToArray();

        private static IEnumerable<Type> optionalIncompatibleTypes()
        {
            foreach (string name in new[]
                     {
                         "osu.Game.Rulesets.Osu.Mods.OsuModDecoyCircles, osu.Game.Rulesets.Osu",
                         "osu.Game.Rulesets.Osu.Mods.OsuModOneEye, osu.Game.Rulesets.Osu",
                     })
            {
                if (System.Type.GetType(name) is Type type)
                    yield return type;
            }
        }

        public bool PreparedByLoader { get; set; }

        public LocalisableString PreparationText => @"Generating Mafham layer";

        public Drawable? CreateLoaderPreparation(Player player, Action onComplete)
        {
            List<MafhamLayer>? pending = null;

            for (int i = 0; i < layers.Count; i++)
            {
                if (!layers[i].NeedsLoaderPreparation)
                    continue;

                pending ??= new List<MafhamLayer>();
                pending.Add(layers[i]);
            }

            if (pending == null)
                return null;

            return new MafhamLoaderPrebaker(this, player, pending, onComplete);
        }

        public double ApplyToGameplayStartTime(double gameplayStartTime, IBeatmap beatmap, IReadOnlyList<Mod> mods)
        {
            if (this.gameplayStartTime is var (memoBeatmap, memoTime) && memoBeatmap == beatmap)
                return Math.Min(gameplayStartTime, memoTime);

            var allObjects = beatmap.HitObjects.OfType<OsuHitObject>().Where(h => h is not Spinner).OrderBy(h => h.StartTime).ToList();

            if (allObjects.Count == 0)
                return gameplayStartTime;

            double rate = ModUtils.CalculateRateWithMods(mods);

            if (activePeriods == null)
            {
                double prepareTime = PreparedByLoader || hasCachedPictures(GetPlayKey(beatmap, allObjects, mods), beatmap)
                    ? RETRY_PREPARE_TIME
                    : GetColdPrepareTime(allObjects);
                double time = GetAppearTime(allObjects, rate) - prepareTime * rate;

                this.gameplayStartTime = (beatmap, time);
                return Math.Min(gameplayStartTime, time);
            }

            double minTime = gameplayStartTime;

            for (int i = 0; i < activePeriods.Count; i++)
            {
                var period = activePeriods[i];
                var periodObjects = allObjects.Where(h => isInPeriod(h.StartTime, period)).ToList();

                if (periodObjects.Count == 0)
                    continue;

                double appear = period.Start <= double.MinValue / 2 ? GetAppearTime(periodObjects, rate) : period.Start;
                var frozen = periodObjects.Where(h => h.StartTime - h.TimePreempt > appear && FrozenObject.CanCopy(h)).ToList();

                if (frozen.Count == 0)
                    continue;

                double prepareTime = PreparedByLoader || hasCachedPictures(GetPlayKey(beatmap, frozen, mods), beatmap)
                    ? RETRY_PREPARE_TIME
                    : GetColdPrepareTime(frozen);

                minTime = Math.Min(minTime, appear - prepareTime * rate);
            }

            this.gameplayStartTime = (beatmap, minTime);
            return Math.Min(gameplayStartTime, minTime);
        }

        private static readonly OsuRuleset osu_ruleset_key = new OsuRuleset();

        private static readonly object skin_fingerprint_gate = new object();
        private static SkinManager? subscribedSkinManager;
        private static Guid cachedSkinId;
        private static string? cachedSkinFingerprint;

        private static void invalidateSkinFingerprint()
        {
            lock (skin_fingerprint_gate)
                cachedSkinFingerprint = null;
        }

        private static bool hasCachedPictures(string playKey, IBeatmap beatmap)
        {
            var deps = OsuGameBase.PatchsuDependencies;

            if (deps == null)
                return PictureCache.HasPlay(playKey);

            var skins = deps.Get<SkinManager>();
            var config = deps.Get<OsuConfigManager>();
            var rulesetConfigs = deps.Get<IRulesetConfigCache>();
            var renderer = deps.Get<IRenderer>();

            string sizeTag = BuildPlayfieldSizeTag(config);
            string pictureKey = BuildPictureKey(playKey, skins, config, rulesetConfigs, sizeTag);

            if (PictureCache.HasKey(pictureKey))
                return true;

            if (!DiskCache.HasAnyForPlay(playKey))
                return false;

            byte[] diskDigest = ComputeDiskDigest(pictureKey, beatmap, renderer);
            return DiskCache.HasCache(playKey, diskDigest, sizeTag);
        }

        internal static string BuildPlayfieldSizeTag(OsuConfigManager? config)
        {
            var (w, h) = OsuGameBase.PatchsuCanvasSize;

            if (w <= 0 || h <= 0)
                return "0x0";

            float effW = w;
            float effH = h;

            if (config != null && config.Get<ScalingMode>(OsuSetting.Scaling) != ScalingMode.Off)
            {
                effW *= config.Get<float>(OsuSetting.ScalingSizeX);
                effH *= config.Get<float>(OsuSetting.ScalingSizeY);
            }

            float pfW = MathF.Min(effW, effH * (4f / 3f)) * 0.8f;
            float pfH = pfW * (3f / 4f);

            return $"{Math.Max(1, (int)MathF.Round(pfW))}x{Math.Max(1, (int)MathF.Round(pfH))}";
        }

        internal static string BuildPictureKey(string playKey, SkinManager? skins, OsuConfigManager? config, IRulesetConfigCache? rulesetConfigs, string? playfieldSizeTag = null)
        {
            string skinFingerprint = buildSkinFingerprint(skins);
            string beatmapSkins = config?.Get<bool>(OsuSetting.BeatmapSkins).ToString() ?? string.Empty;
            string beatmapColours = config?.Get<bool>(OsuSetting.BeatmapColours).ToString() ?? string.Empty;
            string comboNorm = config?.Get<float>(OsuSetting.ComboColourNormalisationAmount).ToString("R", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            bool snaking = rulesetConfigs?.GetConfigFor(osu_ruleset_key) is OsuRulesetConfigManager osuCfg
                ? osuCfg.Get<bool>(OsuRulesetSetting.SnakingInSliders)
                : true;
            string sizeTag = playfieldSizeTag ?? BuildPlayfieldSizeTag(config);

            return $"{playKey}|{skinFingerprint}|{beatmapSkins}|{beatmapColours}|{comboNorm}|{snaking}|{sizeTag}";
        }

        internal static byte[] ComputeDiskDigest(string pictureKey, IBeatmap beatmap, IRenderer? renderer)
        {
            string beatmapSetHash = beatmap.BeatmapInfo.BeatmapSet?.Hash ?? string.Empty;
            string uvOrigin = renderer != null ? (renderer.IsUvOriginTopLeft ? "1" : "0") : string.Empty;
            return DiskCache.ComputeDigest($"{pictureKey}|{beatmapSetHash}|{uvOrigin}");
        }

        private static string buildSkinFingerprint(SkinManager? skins)
        {
            if (skins == null)
                return string.Empty;

            try
            {
                var currentInfo = skins.CurrentSkinInfo.Value;

                lock (skin_fingerprint_gate)
                {
                    if (!ReferenceEquals(subscribedSkinManager, skins))
                    {
                        if (subscribedSkinManager != null)
                            subscribedSkinManager.SourceChanged -= invalidateSkinFingerprint;

                        subscribedSkinManager = skins;
                        skins.SourceChanged += invalidateSkinFingerprint;
                        cachedSkinFingerprint = null;
                    }

                    if (cachedSkinFingerprint != null && cachedSkinId == currentInfo.ID)
                        return cachedSkinFingerprint;
                }

                string computed = currentInfo.PerformRead(s =>
                {
                    if (s.Files.Count == 0)
                        return $"{s.ID}|{s.Hash}";

                    var sb = new StringBuilder();
                    sb.Append(s.ID).Append('|').Append(s.Hash);

                    foreach (var f in s.Files.OrderBy(f => f.Filename, StringComparer.Ordinal))
                        sb.Append('|').Append(f.Filename).Append('=').Append(f.File.Hash);

                    return DiskCache.ShortHash(sb.ToString());
                });

                lock (skin_fingerprint_gate)
                {
                    if (ReferenceEquals(subscribedSkinManager, skins))
                    {
                        cachedSkinId = currentInfo.ID;
                        cachedSkinFingerprint = computed;
                    }
                }

                return computed;
            }
            catch
            {
                return skins.CurrentSkinInfo.Value.ID.ToString();
            }
        }

        /// <summary>
        /// Computes the real-time lead-in before the map appears when building pages from scratch.
        /// Normal maps use <see cref="PREPARE_TIME"/>; huge marathons extend smoothly up to <see cref="MAX_PREPARE_TIME"/>.
        /// </summary>
        public static double GetColdPrepareTime(IReadOnlyList<OsuHitObject> objects)
        {
            int totalCost = 0;

            for (int i = 0; i < objects.Count; i++)
                totalCost += MafhamLayer.CostOf(objects[i]);

            if (totalCost <= extended_prepare_cost_threshold)
                return PREPARE_TIME;

            return Math.Min(MAX_PREPARE_TIME, PREPARE_TIME + (totalCost - extended_prepare_cost_threshold) * 0.45);
        }

        /// <summary>
        /// Identifies a play's objects as drawn: the beatmap, where its objects are, and the mods (except this one's settings, which
        /// don't change the pictures). Deterministic across process restarts for <see cref="DiskCache"/>.
        /// </summary>
        public static string GetPlayKey(IBeatmap beatmap, IReadOnlyList<OsuHitObject> objects, IEnumerable<Mod> mods)
        {
            // Deterministic 64-bit FNV-1a (System.HashCode is randomized per process in .NET).
            ulong hash = 14695981039346656037UL;

            static void mix(ref ulong h, ulong value)
            {
                for (int b = 0; b < 8; b++)
                {
                    h ^= (value >> (b * 8)) & 0xFF;
                    h *= 1099511628211UL;
                }
            }

            for (int i = 0; i < objects.Count; i++)
            {
                var h = objects[i];
                mix(ref hash, unchecked((ulong)BitConverter.DoubleToInt64Bits(h.StartTime)));
                mix(ref hash, ((ulong)(uint)BitConverter.SingleToInt32Bits(h.StackedPosition.X) << 32) | (uint)BitConverter.SingleToInt32Bits(h.StackedPosition.Y));
                mix(ref hash, ((ulong)(uint)BitConverter.SingleToInt32Bits(h.Scale) << 32) | (uint)h.ComboIndexWithOffsets);
            }

            string modsKey = string.Join(",", mods.Where(m => m is not OsuModMafham).OrderBy(m => m.Acronym).Select(m => JsonConvert.SerializeObject(new APIMod(m))));

            return $"{beatmap.BeatmapInfo.MD5Hash}|{objects.Count}|{hash:x16}|{modsKey}";
        }

        /// <summary>
        /// Forgets the kept pictures in memory (tests).
        /// </summary>
        public static void ClearPictureCache() => PictureCache.Clear();

        /// <summary>
        /// Overrides the data storage used by <see cref="DiskCache"/> (tests). Pass null to restore default.
        /// </summary>
        public static void SetDiskCacheStorageForTest(Storage? storage) => DiskCache.TestStorageOverride = storage;

        private bool isReplay;
        public bool EffectsEnabled { get; private set; } = true;

        public void ApplyToPlayer(Player player) => isReplay = player is ReplayPlayer;

        public void ApplyToHUD(HUDOverlay overlay)
        {
            if (isReplay)
                overlay.Add(new ReplayToggle(this, overlay));
        }

        public void SetEffectsEnabled(bool enabled)
        {
            if (EffectsEnabled == enabled)
                return;

            EffectsEnabled = enabled;

            for (int i = 0; i < layers.Count; i++)
            {
                layers[i].SetPictureOpacity(enabled ? 1 : REPLAY_OFF_OPACITY);
                layers[i].RefreshLiveObjects();
            }
        }

        public static double GetAppearTime(IReadOnlyList<OsuHitObject> objects, double rate)
            => Math.Min(objects.Min(h => h.StartTime - h.TimePreempt), objects.Min(h => h.StartTime) - VIEW_TIME * rate);

        public void ApplyToDrawableRuleset(DrawableRuleset<OsuHitObject> drawableRuleset)
        {
            var osuRuleset = (DrawableOsuRuleset)drawableRuleset;
            layers.Clear();

            var configs = resolveSectionConfigs();

            if (configs == null)
            {
                osuRuleset.Playfield.FollowPoints.Hide();
                var fullLayer = new MafhamLayer(this, osuRuleset);
                layers.Add(fullLayer);
                osuRuleset.KeyBindingInputManager.Add(fullLayer);
                return;
            }

            for (int i = 0; i < configs.Length; i++)
            {
                var periodLayer = new MafhamLayer(this, osuRuleset, sectionConfig: configs[i]);
                layers.Add(periodLayer);
                osuRuleset.KeyBindingInputManager.Add(periodLayer);
            }
        }

        private static HitObject? getRootHitObject(DrawableHitObject drawable)
        {
            switch (drawable)
            {
                case DrawableSliderHead head:
                    return (HitObject?)head.DrawableSlider?.HitObject ?? head.HitObject;

                case DrawableSliderRepeat repeat:
                    return (HitObject?)repeat.DrawableSlider?.HitObject ?? repeat.HitObject;

                case DrawableSliderTail tail:
                    return (HitObject?)tail.Slider ?? tail.HitObject;

                case DrawableSliderTick tick:
                {
                    for (var p = tick.Parent; p != null; p = p.Parent)
                    {
                        if (p is DrawableSlider slider)
                            return slider.HitObject;
                    }

                    return tick.HitObject;
                }

                default:
                    return drawable.HitObject;
            }
        }

        private bool isDrawableInActivePeriods(DrawableHitObject drawable)
        {
            if (activePeriods == null)
                return true;

            var root = getRootHitObject(drawable);
            if (root == null)
                return false;

            double time = root.StartTime;

            for (int i = 0; i < activePeriods.Count; i++)
            {
                if (isInPeriod(time, activePeriods[i]))
                    return true;
            }

            return false;
        }

        private bool tryGetDrawableLayerAndConfig(DrawableHitObject drawable, out MafhamLayer? matchedLayer, out SectionConfig config)
        {
            matchedLayer = null;
            config = default;

            var root = getRootHitObject(drawable);
            if (root == null)
                return false;

            double time = root.StartTime;

            for (int i = 0; i < layers.Count; i++)
            {
                if (layers[i].ActiveSectionConfig is SectionConfig cfg && isInPeriod(time, cfg.Period))
                {
                    matchedLayer = layers[i];
                    config = cfg;
                    return true;
                }
            }

            var configs = resolveSectionConfigs();

            if (configs != null)
            {
                for (int i = 0; i < configs.Length; i++)
                {
                    if (isInPeriod(time, configs[i].Period))
                    {
                        config = configs[i];
                        return true;
                    }
                }
            }

            return false;
        }

        public void ApplyToDrawableHitObject(DrawableHitObject drawable)
        {
            if (activePeriods == null)
            {
                if (drawable is DrawableOsuHitObject osuDrawable)
                    osuDrawable.DimUntilHittable = false;

                drawable.ApplyCustomUpdateState += (d, state) =>
                {
                    var fullLayer = layers.Count > 0 ? layers[0] : null;

                    if (d is DrawableHitCircle circle)
                    {
                        if (fullLayer != null && fullLayer.TryGetApproachStart(circle.HitObject, out double approachStart) && !isFrozenCopy(circle))
                            applyNormalApproachCircle(circle, state, approachStart);
                        else
                        {
                            using (circle.BeginAbsoluteSequence(circle.HitObject.StartTime - circle.HitObject.TimePreempt))
                                circle.ApproachCircle.Hide();
                        }
                    }

                    if (state != ArmedState.Idle)
                        return;

                    if (d is not DrawableSlider && d is not DrawableSpinner)
                        disableKiaiFlash(d);

                    float brightness = FarObjectBrightness.Value;
                    float opacity = EffectsEnabled ? 1 : REPLAY_OFF_OPACITY;

                    if ((brightness < 1 || opacity < 1) && FrozenObject.CanCopy(d))
                    {
                        using (d.BeginAbsoluteSequence(d.LifetimeStart))
                            d.FadeColour(new Color4(brightness, brightness, brightness, opacity)).FadeColour(Color4.White, BRIGHTEN_DURATION);
                    }
                };

                return;
            }

            if (drawable is DrawableOsuHitObject scopedOsu)
            {
                // Pooled drawables are reused across Mafham and normal sections; update DimUntilHittable before UpdateInitialTransforms() runs.
                void syncDim(DrawableHitObject d) => ((DrawableOsuHitObject)d).DimUntilHittable = !isDrawableInActivePeriods(d);
                scopedOsu.HitObjectApplied += syncDim;

                if (scopedOsu.HitObject != null)
                    syncDim(scopedOsu);
            }

            bool kiaiDisabled = false;

            drawable.ApplyCustomUpdateState += (d, state) =>
            {
                if (!tryGetDrawableLayerAndConfig(d, out var matchedLayer, out var cfg))
                {
                    if (kiaiDisabled)
                    {
                        restoreKiaiFlash(d);
                        kiaiDisabled = false;
                    }

                    return;
                }

                if (d is DrawableHitCircle circle)
                {
                    if (matchedLayer != null && matchedLayer.TryGetApproachStart(circle.HitObject, out double approachStart) && !isFrozenCopy(circle))
                        applyNormalApproachCircle(circle, state, approachStart);
                    else
                    {
                        // Hide via transform (like OsuModHidden) so ApproachCircle's ScaleTo(1f) StartValue (4) stays intact for pool reuse after the section.
                        using (circle.BeginAbsoluteSequence(circle.HitObject.StartTime - circle.HitObject.TimePreempt))
                            circle.ApproachCircle.Hide();
                    }
                }

                if (state != ArmedState.Idle)
                    return;

                if (d is not DrawableSlider && d is not DrawableSpinner && !kiaiDisabled)
                {
                    disableKiaiFlash(d);
                    kiaiDisabled = true;
                }

                float brightness = cfg.FarBrightness;
                float opacity = EffectsEnabled ? 1 : REPLAY_OFF_OPACITY;

                if ((brightness < 1 || opacity < 1) && FrozenObject.CanCopy(d) && (matchedLayer == null || d.LifetimeStart > matchedLayer.AppearTime))
                {
                    using (d.BeginAbsoluteSequence(d.LifetimeStart))
                        d.FadeColour(new Color4(brightness, brightness, brightness, opacity)).FadeColour(Color4.White, BRIGHTEN_DURATION);
                }
            };
        }

        private static bool isFrozenCopy(DrawableHitCircle circle)
            => (circle is DrawableSliderHead head ? head.DrawableSlider : (Drawable)circle)?.Parent is FrozenObject;

        private static void applyNormalApproachCircle(DrawableHitCircle circle, ArmedState state, double approachStart)
        {
            var approachCircle = circle.ApproachCircle;
            double preempt = circle.HitObject.StartTime - approachStart;

            approachCircle.ClearTransforms();
            approachCircle.Alpha = 0;
            approachCircle.Scale = new Vector2(4);

            using (circle.BeginAbsoluteSequence(approachStart))
            {
                approachCircle.FadeTo(0).FadeTo(0.9f, Math.Min(circle.HitObject.TimeFadeIn * 2, preempt));
                approachCircle.ScaleTo(4).ScaleTo(1f, preempt);
            }

            using (circle.BeginAbsoluteSequence(circle.StateUpdateTime))
                approachCircle.FadeOut(50);

            if (state != ArmedState.Idle && state != ArmedState.Miss)
            {
                using (circle.BeginAbsoluteSequence(circle.HitStateUpdateTime))
                    approachCircle.FadeOut();
            }

            approachCircle.Expire(true);
        }

        internal static void ApplyToFrozenCopy(DrawableHitObject drawable)
        {
            if (drawable is DrawableOsuHitObject osuDrawable)
                osuDrawable.DimUntilHittable = false;

            bool kiaiDisabled = false;

            drawable.ApplyCustomUpdateState += (d, state) =>
            {
                if (d is DrawableHitCircle circle)
                {
                    circle.ApproachCircle.ClearTransforms();
                    circle.ApproachCircle.Alpha = 0;
                }

                if (state != ArmedState.Idle || kiaiDisabled)
                    return;

                if (d is not DrawableSlider && d is not DrawableSpinner)
                {
                    disableKiaiFlash(d);
                    kiaiDisabled = true;
                }
            };
        }

        private static void disableKiaiFlash(Drawable drawable)
        {
            foreach (var flash in drawable.ChildrenOfType<KiaiFlash>())
                flash.Alpha = 0;

            foreach (var flash in drawable.ChildrenOfType<LegacyKiaiFlashingDrawable>())
                flash.FlashingDrawable.Scale = Vector2.Zero;
        }

        private static void restoreKiaiFlash(Drawable drawable)
        {
            foreach (var flash in drawable.ChildrenOfType<KiaiFlash>())
                flash.Alpha = 1;

            foreach (var flash in drawable.ChildrenOfType<LegacyKiaiFlashingDrawable>())
                flash.FlashingDrawable.Scale = Vector2.One;
        }

        public static void ApplyPreempt(OsuHitObject hitObject, double appearTime)
        {
            if (hitObject is Spinner)
                return;

            hitObject.TimePreempt = Math.Max(hitObject.TimePreempt, hitObject.StartTime - appearTime);

            for (int i = 0; i < hitObject.NestedHitObjects.Count; i++)
            {
                if (hitObject.NestedHitObjects[i] is OsuHitObject nested)
                    ApplyPreempt(nested, appearTime);
            }
        }

        private sealed partial class MafhamLoaderPrebaker : CompositeDrawable
        {
            private readonly OsuModMafham mod;
            private readonly Player player;
            private readonly IReadOnlyList<MafhamLayer> targetLayers;
            private readonly Action onComplete;

            private ScalingContainer scalingContainer = null!;
            private int nextLayerIndex;

            public MafhamLoaderPrebaker(OsuModMafham mod, Player player, IReadOnlyList<MafhamLayer> targetLayers, Action onComplete)
            {
                this.mod = mod;
                this.player = player;
                this.targetLayers = targetLayers;
                this.onComplete = onComplete;

                RelativeSizeAxes = Axes.Both;
            }

            protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            {
                var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));

                if (parent.Get<IRulesetConfigCache>()?.GetConfigFor(osu_ruleset_key) is OsuRulesetConfigManager osuConfig)
                    dependencies.Cache(osuConfig);

                return dependencies;
            }

            [BackgroundDependencyLoader]
            private void load(OsuConfigManager config)
            {
                var gameplayState = player.GameplayState;

                if (gameplayState == null || targetLayers.Count == 0)
                {
                    Schedule(onComplete);
                    return;
                }

                var rulesetSkinProvider = new RulesetSkinProvidingContainer(gameplayState.Ruleset, gameplayState.Beatmap, player.Beatmap.Value.Skin);
                config.BindWith(OsuSetting.BeatmapSkins, rulesetSkinProvider.BeatmapSkins);
                config.BindWith(OsuSetting.BeatmapColours, rulesetSkinProvider.BeatmapColours);
                config.BindWith(OsuSetting.BeatmapHitsounds, rulesetSkinProvider.BeatmapHitsounds);

                rulesetSkinProvider.Child = scalingContainer = new ScalingContainer(ScalingMode.Gameplay);
                InternalChild = rulesetSkinProvider;

                startNextLayer();
            }

            private void startNextLayer()
            {
                if (IsDisposed)
                    return;

                while (nextLayerIndex < targetLayers.Count && !targetLayers[nextLayerIndex].NeedsLoaderPreparation)
                    nextLayerIndex++;

                if (nextLayerIndex >= targetLayers.Count)
                {
                    scalingContainer.Clear();
                    Schedule(onComplete);
                    return;
                }

                var target = targetLayers[nextLayerIndex++];
                scalingContainer.Child = new MafhamLayer(mod, target.DrawableRuleset, prebakeTarget: target, onPrebakeComplete: () => Schedule(startNextLayer));
            }
        }

        /// <summary>
        /// Draws the objects whose drawable hit objects aren't alive yet.
        /// </summary>
        public partial class MafhamLayer : CompositeDrawable
        {
            public const int FRONT_PAGE_COST = 16;
            public const int MAX_PAGE_COST = 64;
            public const int CHUNK_COST = 64;

            private const int max_pooled_circles = 64;
            private const int max_pooled_sliders = 24;

            public static int CostOf(OsuHitObject hitObject) => hitObject is Slider ? 3 : 1;

            private static int costOf(IEnumerable<OsuHitObject> objects)
            {
                int sum = 0;

                foreach (var h in objects)
                    sum += CostOf(h);

                return sum;
            }

            public const int WARM_PAGES = 2;
            private const int max_preparing_pages = 1;
            private const int stable_frames_before_drawing = 10;
            private const double stable_ms_before_drawing = 120;

            private readonly OsuModMafham mod;
            private readonly DrawableOsuRuleset drawableRuleset;
            private readonly MafhamLayer? prebakeTarget;
            private readonly Action? onPrebakeComplete;
            private readonly SectionConfig? sectionConfig;
            private bool prebakeCompleted;

            internal DrawableOsuRuleset DrawableRuleset => drawableRuleset;
            internal SectionConfig? ActiveSectionConfig => sectionConfig;
            public bool NeedsLoaderPreparation => !captureDone && pages.Count > 0;

            private readonly List<Page> pages = new List<Page>();
            private readonly Stack<(OsuHitObject HitObject, double Time)> passed = new Stack<(OsuHitObject, double)>();
            private readonly Dictionary<HitObject, double> liveTimes = new Dictionary<HitObject, double>();
            private readonly Dictionary<OsuHitObject, RectangleF> objectBounds = new Dictionary<OsuHitObject, RectangleF>();

            private OsuHitObject[] allObjects = Array.Empty<OsuHitObject>();
            private readonly Dictionary<HitObject, double> approachStarts = new Dictionary<HitObject, double>();
            private readonly IBindable<bool> isPaused = new Bindable<bool>();
            private bool hasStarted;
            private double? pausedAtTime;

            private SkinIsolatingContainer skinIsolator = null!;
            private ISkinSource? realSkinSource;
            private IRenderer renderer = null!;
            private int skinGeneration;

            internal int SkinGeneration => skinGeneration;

            private Container<Page> pageContainer = null!;
            private Container<Page> splitContainer = null!;
            private Container<Snapshot> snapshotContainer = null!;

            private readonly Stack<FrozenObject> circlePool = new Stack<FrozenObject>(max_pooled_circles);
            private readonly Stack<FrozenObject> sliderPool = new Stack<FrozenObject>(max_pooled_sliders);

            private double appearTime;
            private string? pictureKey;
            private byte[]? diskCacheDigest;
            private string? playKey;
            private OsuConfigManager? osuConfig;
            private PictureCache? usedCache;
            private bool loadedFromDiskCache;

            private List<Snapshot>? capturedSnapshots;
            private List<DiskCache.PageData>? pendingDiskPages;
            private Snapshot? activeCapture;
            private int captureIndex;
            private bool captureDone;
            private bool captureExtractsToDisk;
            private string? captureSizeTag;
            private bool diskExtractFailed;

            private PendingSplit? pendingSplit;

            private float pictureOpacity = 1;
            private double? readyTime;

            private RectangleF lastScreenRect;
            private RectangleF stableAnchorRect;
            private long stableSinceTimestamp;
            private bool screenRectChanged;
            private int stableFrames;
            private bool hasUnwarmCopies;

            private readonly Container disposalBin = new Container();
            private readonly List<Vector2> pathBuffer = new List<Vector2>();
            private IApplicableToDrawableHitObject[] drawableHitObjectMods = Array.Empty<IApplicableToDrawableHitObject>();

            [Resolved(CanBeNull = true)]
            private Screens.Play.GameplayState? gameplayState { get; set; }

            private bool drawing;

            public MafhamLayer(OsuModMafham mod, DrawableOsuRuleset drawableRuleset, MafhamLayer? prebakeTarget = null, Action? onPrebakeComplete = null, SectionConfig? sectionConfig = null)
            {
                this.mod = mod;
                this.drawableRuleset = drawableRuleset;
                this.prebakeTarget = prebakeTarget;
                this.onPrebakeComplete = onPrebakeComplete;
                this.sectionConfig = sectionConfig ?? prebakeTarget?.sectionConfig;

                RelativeSizeAxes = Axes.Both;
                Depth = float.MaxValue / 2;
                Alpha = 0;
                AlwaysPresent = true;
            }

            public int FrozenCount => pages.Sum(p => p.Objects.Count);
            public IEnumerable<OsuHitObject> FrozenHitObjects => pages.SelectMany(p => p.Objects);
            public int PageCount => pages.Count;
            public int FrontPageCost => pages.Count > 0 ? pages[0].Cost : 0;
            public int CopyCount => pages.Sum(p => p.CopyCount) + (pendingSplit != null ? pendingSplit.Left.CopyCount + pendingSplit.Right.CopyCount : 0);
            public bool AllPagesShown => pages.All(p => p.Shown);
            public bool AllPagesHaveContent => pages.All(p => p.HasRenderedContent);
            public double AppearTime => appearTime;
            public int ShownPageCount => pages.Count(p => p.Shown);
            public int SnapshotPageCount => pages.Count(p => p.HasSnapshot);
            public bool LoadedFromDiskCache => loadedFromDiskCache;
            public float PictureOpacity => pageContainer.Alpha;
            public ColourInfo PictureColour => pageContainer.Colour;
            public double GetRemovalTime(OsuHitObject hitObject) => liveTimes[hitObject];

            public bool TryGetApproachStart(HitObject hitObject, out double approachStart)
                => approachStarts.TryGetValue(hitObject, out approachStart);

            public override bool PropagatePositionalInputSubTree => false;
            public override bool PropagateNonPositionalInputSubTree => false;

            [BackgroundDependencyLoader]
            private void load(IRenderer renderer, ISkinSource skinSource, SkinManager? skins, OsuConfigManager? config, IRulesetConfigCache? rulesetConfigs, IGameplayClock? gameplayClock)
            {
                this.renderer = renderer;
                osuConfig = config;
                drawing = renderer is not DummyRenderer;
                realSkinSource = skinSource;
                drawableHitObjectMods = drawableRuleset.Mods.Where(m => m is not OsuModMafham).OfType<IApplicableToDrawableHitObject>().ToArray();

                float farBrightness = sectionConfig?.FarBrightness ?? mod.FarObjectBrightness.Value;

                var pictures = drawableRuleset.CreatePlayfieldAdjustmentContainer();
                pictures.Child = skinIsolator = new SkinIsolatingContainer(new FrozenSkinSource(skinSource))
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        pageContainer = new Container<Page>
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Color4(farBrightness, farBrightness, farBrightness, 1),
                        },
                        splitContainer = new Container<Page>
                        {
                            RelativeSizeAxes = Axes.Both,
                            Alpha = 0,
                            AlwaysPresent = true,
                        },
                        snapshotContainer = new Container<Snapshot>
                        {
                            RelativeSizeAxes = Axes.Both,
                        },
                    },
                };
                InternalChild = pictures;

                if (prebakeTarget != null)
                {
                    playKey = prebakeTarget.playKey;
                    pictureKey = prebakeTarget.pictureKey;
                    diskCacheDigest = prebakeTarget.diskCacheDigest;
                    appearTime = prebakeTarget.appearTime;

                    foreach (var kv in prebakeTarget.liveTimes)
                        liveTimes[kv.Key] = kv.Value;

                    foreach (var kv in prebakeTarget.objectBounds)
                        objectBounds[kv.Key] = kv.Value;

                    for (int i = 0; i < prebakeTarget.pages.Count; i++)
                        insertPage(i, new Page(this, new List<OsuHitObject>(prebakeTarget.pages[i].Objects), prepareLater: true));

                    if (pages.Count == 0)
                        Schedule(completePrebake);

                    return;
                }

                var objectQuery = drawableRuleset.Beatmap.HitObjects.OfType<OsuHitObject>().Where(h => h is not Spinner);

                if (sectionConfig is SectionConfig activeCfg)
                    objectQuery = objectQuery.Where(h => isInPeriod(h.StartTime, activeCfg.Period));

                var objects = objectQuery.OrderBy(h => h.StartTime).ToList();

                if (objects.Count == 0)
                    return;

                double rate = ModUtils.CalculateRateWithMods(drawableRuleset.Mods);
                appearTime = sectionConfig is SectionConfig cfg && cfg.Period.Start > double.MinValue / 2
                    ? cfg.Period.Start
                    : GetAppearTime(objects, rate);

                var frozen = new List<OsuHitObject>(objects.Count);

                foreach (var h in objects)
                {
                    double normalLiveTime = h.StartTime - h.TimePreempt;
                    liveTimes[h] = normalLiveTime;
                    ApplyPreempt(h, appearTime);

                    bool needsFrozen = sectionConfig == null || normalLiveTime > appearTime;

                    if (needsFrozen && FrozenObject.CanCopy(h))
                    {
                        frozen.Add(h);
                        objectBounds[h] = FrozenObject.ComputeBounds(h, pathBuffer);
                    }
                }

                allObjects = objects.ToArray();

                bool firstApproach = sectionConfig?.FirstApproach ?? mod.FirstObjectApproachCircle.Value;
                bool afterBreakApproach = sectionConfig?.AfterBreakApproach ?? mod.AfterBreakApproachCircle.Value;

                if (firstApproach)
                    markApproachGroup(0);

                if (afterBreakApproach)
                {
                    foreach (var breakPeriod in drawableRuleset.Beatmap.Breaks)
                    {
                        if (!breakPeriod.HasEffect)
                            continue;

                        if (sectionConfig is SectionConfig breakCfg
                            && (breakPeriod.EndTime < breakCfg.Period.Start || breakPeriod.StartTime > breakCfg.Period.End))
                            continue;

                        int nextIndex = findFirstObjectAfter(breakPeriod.StartTime);

                        if (nextIndex < allObjects.Length)
                            markApproachGroup(nextIndex);
                    }
                }

                // Gameplay can start after the pictures appear (editor test play from the current time). Objects that are already
                // drawn normally at that time leave the pictures right away, so keep them out of the (prebaked and cached) pages:
                // removing them later would drop the pages' pictures and draw them again during gameplay.
                if (gameplayClock != null && gameplayClock.StartTime > appearTime)
                {
                    double startTime = gameplayClock.StartTime;

                    frozen.RemoveAll(h =>
                    {
                        if (liveTimes[h] > startTime)
                            return false;

                        passed.Push((h, startTime));
                        return true;
                    });
                }

                if (frozen.Count == 0)
                    return;

                string sizeTag = BuildPlayfieldSizeTag(config);
                playKey = GetPlayKey(drawableRuleset.Beatmap, sectionConfig == null ? objects : frozen, drawableRuleset.Mods);
                pictureKey = BuildPictureKey(playKey, skins, config, rulesetConfigs, sizeTag);
                diskCacheDigest = ComputeDiskDigest(pictureKey, drawableRuleset.Beatmap, renderer);

                var sizes = getPageSizes(frozen);
                usedCache = PictureCache.Acquire(pictureKey, playKey, sizes);

                if (usedCache != null)
                {
                    captureDone = true;

                    int start = 0;

                    for (int i = 0; i < sizes.Count; i++)
                    {
                        var page = new Page(this, frozen.GetRange(start, sizes[i]), prepareLater: true);
                        page.UseSnapshot(usedCache.Snapshots[i]);
                        insertPage(i, page);
                        start += sizes[i];
                    }

                    return;
                }

                // Try loading compressed premultiplied page pictures from patchsu-osu/mafham-cache/ on this loader thread.
                if (drawing && DiskCache.TryLoad(playKey, diskCacheDigest, sizeTag, sizes) is List<DiskCache.PageData> diskPages)
                {
                    var snapshots = new List<Snapshot>(diskPages.Count);

                    try
                    {
                        for (int i = 0; i < diskPages.Count; i++)
                        {
                            var dp = diskPages[i];
                            var texture = renderer.CreateTexture(dp.Image.Width, dp.Image.Height, manualMipmaps: true, TextureFilteringMode.Nearest, initialisationColour: new Color4(0, 0, 0, 0));
                            texture.SetData(new TextureUpload(dp.Image));
                            dp.Image = null!;
                            snapshots.Add(new Snapshot(dp.ScreenRect, texture));
                        }

                        var cache = new PictureCache(pictureKey, playKey, snapshots, sizes);
                        PictureCache.Store(cache);
                        usedCache = PictureCache.Acquire(pictureKey, playKey, sizes);

                        if (usedCache != null)
                        {
                            loadedFromDiskCache = true;
                            captureDone = true;

                            int start = 0;

                            for (int i = 0; i < sizes.Count; i++)
                            {
                                var page = new Page(this, frozen.GetRange(start, sizes[i]), prepareLater: true);
                                page.UseSnapshot(usedCache.Snapshots[i]);
                                insertPage(i, page);
                                start += sizes[i];
                            }

                            return;
                        }
                    }
                    catch (Exception e)
                    {
                        Logger.Log($"Mafham disk cache upload failed: {e.Message}", LoggingTarget.Runtime, LogLevel.Debug);

                        for (int i = 0; i < snapshots.Count; i++)
                            snapshots[i].Dispose();
                    }
                    finally
                    {
                        for (int i = 0; i < diskPages.Count; i++)
                            diskPages[i].Image?.Dispose();
                    }
                }

                insertLazyPages(0, frozen);
            }

            public bool AdoptCache()
            {
                if (captureDone || pictureKey == null || playKey == null || pages.Count == 0)
                    return false;

                var sizes = new List<int>(pages.Count);

                for (int i = 0; i < pages.Count; i++)
                    sizes.Add(pages[i].Objects.Count);

                var acquired = PictureCache.Acquire(pictureKey, playKey, sizes);

                if (acquired == null)
                    return false;

                usedCache = acquired;
                captureDone = true;

                for (int i = 0; i < pages.Count; i++)
                    pages[i].UseSnapshot(usedCache.Snapshots[i]);

                return true;
            }

            private void completePrebake()
            {
                if (prebakeCompleted)
                    return;

                prebakeCompleted = true;
                onPrebakeComplete?.Invoke();
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                pageContainer.Alpha = pictureOpacity;

                if (realSkinSource != null)
                    realSkinSource.SourceChanged += onRealSkinChanged;

                if (prebakeTarget != null)
                    return;

                foreach (var entry in drawableRuleset.Playfield.HitObjectContainer.Entries)
                {
                    if (liveTimes.TryGetValue(entry.HitObject, out double liveTime))
                        entry.LifetimeStart = liveTime;
                }

                if (sectionConfig is SectionConfig followCfg)
                {
                    foreach (var entry in drawableRuleset.Playfield.FollowPoints.Entries)
                    {
                        if (isInPeriod(entry.Start.StartTime, followCfg.Period)
                            || (entry.End != null && isInPeriod(entry.End.StartTime, followCfg.Period)))
                        {
                            entry.UnbindEvents();
                            entry.LifetimeEnd = entry.LifetimeStart;
                        }
                    }
                }

                if (sectionConfig?.AfterPauseApproach ?? mod.AfterPauseApproachCircle.Value)
                {
                    isPaused.BindTo(drawableRuleset.IsPaused);
                    isPaused.BindValueChanged(onPausedChanged, true);
                }
            }

            private void onRealSkinChanged()
            {
                Schedule(() =>
                {
                    if (IsDisposed)
                        return;

                    skinGeneration++;
                    clearPool();
                    cancelPendingSplit();
                    abortCapture();

                    for (int i = 0; i < pages.Count; i++)
                        pages[i].InvalidateForSkinChange();
                });
            }

            private void onPausedChanged(ValueChangedEvent<bool> paused)
            {
                if (paused.NewValue)
                {
                    if (hasStarted && !drawableRuleset.FrameStableClock.WaitingOnFrames.Value)
                    {
                        pausedAtTime = Time.Current;
                        markNextAfterPause();
                    }

                    return;
                }

                if (!hasStarted)
                {
                    hasStarted = true;
                    return;
                }

                if (pausedAtTime is double pauseTime)
                {
                    pausedAtTime = null;

                    if (Time.Current != pauseTime)
                        markNextAfterPause();
                }
            }

            private void markNextAfterPause()
            {
                if (allObjects.Length == 0)
                    return;

                if (sectionConfig is SectionConfig pauseCfg && !isInPeriod(Time.Current, pauseCfg.Period))
                    return;

                int index = findFirstObjectAfter(Time.Current);

                while (index < allObjects.Length)
                {
                    var liveCircle = findLiveApproachCircle(allObjects[index]);

                    if (liveCircle == null || !liveCircle.Judged)
                        break;

                    index++;
                }

                if (index >= allObjects.Length)
                    return;

                double targetTime = allObjects[index].StartTime;

                for (int i = index; i < allObjects.Length && allObjects[i].StartTime == targetTime; i++)
                {
                    var hitObject = allObjects[i];
                    var liveCircle = findLiveApproachCircle(hitObject);

                    if (liveCircle != null && liveCircle.Judged)
                        continue;

                    markApproachObject(hitObject);

                    if (liveCircle != null && TryGetApproachStart(liveCircle.HitObject, out double approachStart))
                    {
                        applyNormalApproachCircle(liveCircle, liveCircle.State.Value, approachStart);
                        // FrameStabilityContainer stops updating children while paused without a replay,
                        // so evaluate and lay out the approach circle immediately at the paused timestamp.
                        liveCircle.ApproachCircle.ApplyTransformsAt(Time.Current, true);

                        if (liveCircle.ApproachCircle.IsLoaded)
                            liveCircle.ApproachCircle.UpdateSubTree();
                    }
                }
            }

            private DrawableHitCircle? findLiveApproachCircle(OsuHitObject hitObject)
            {
                foreach (var alive in drawableRuleset.Playfield.HitObjectContainer.AliveObjects)
                {
                    if (alive.HitObject != hitObject)
                        continue;

                    if (alive is DrawableHitCircle circle)
                        return circle;

                    if (alive is DrawableSlider slider)
                        return slider.HeadCircle;
                }

                return null;
            }

            private int findFirstObjectAfter(double time)
            {
                int low = 0;
                int high = allObjects.Length;

                while (low < high)
                {
                    int mid = low + ((high - low) >> 1);

                    if (allObjects[mid].StartTime <= time)
                        low = mid + 1;
                    else
                        high = mid;
                }

                return low;
            }

            private void markApproachGroup(int firstIndex)
            {
                double startTime = allObjects[firstIndex].StartTime;

                for (int i = firstIndex; i < allObjects.Length && allObjects[i].StartTime == startTime; i++)
                    markApproachObject(allObjects[i]);
            }

            private void markApproachObject(OsuHitObject hitObject)
            {
                if (!liveTimes.TryGetValue(hitObject, out double start))
                    return;

                HitObject target = hitObject is Slider slider && slider.HeadCircle != null ? slider.HeadCircle : hitObject;
                approachStarts[target] = start;
            }

            protected override void Update()
            {
                base.Update();

                if (prebakeTarget != null)
                {
                    updateStableSize();

                    bool prebakeStable = stableFrames >= 3
                                         && (!drawing || (stableSinceTimestamp != 0 && Stopwatch.GetElapsedTime(stableSinceTimestamp).TotalMilliseconds >= 50));

                    int prebakePreparing = 0;
                    bool prebakeAllShown = true;

                    for (int i = 0; i < pages.Count; i++)
                    {
                        var page = pages[i];

                        if (page.Preparing)
                            page.StepBuild();

                        if (page.WaitingToPrepare && prebakeStable && prebakePreparing < max_preparing_pages)
                            page.StartBuild(keepCopiesAfterBuild: false);

                        if (page.Preparing)
                            prebakePreparing++;

                        prebakeAllShown &= page.Shown;
                    }

                    warmCopies(leadin_warm_budget);

                    if (prebakeAllShown && readyTime == null)
                        readyTime = 0;

                    Alpha = 0;
                    AlwaysPresent = true;

                    updateCapture(0, prebakeAllShown);
                    return;
                }

                double now = Time.Current;
                bool catchingUp = drawableRuleset.FrameStableClock.IsCatchingUp.Value;

                if (passed.Count > 0 && passed.Peek().Time > now)
                {
                    var returning = new List<OsuHitObject>();

                    while (passed.Count > 0 && passed.Peek().Time > now)
                        returning.Add(passed.Pop().HitObject);

                    returnObjects(returning);
                }

                advancePassedObjects(now);
                updateStableSize();

                bool canRefresh = Time.Elapsed > 0 && gameplayState?.HasFailed != true;
                bool stable = stableFrames >= stable_frames_before_drawing
                              && (!drawing || (stableSinceTimestamp != 0 && Stopwatch.GetElapsedTime(stableSinceTimestamp).TotalMilliseconds >= stable_ms_before_drawing));

                int preparing = 0;
                bool allShown = true;

                for (int i = 0; i < pages.Count; i++)
                {
                    var page = pages[i];

                    if (page.Preparing)
                        page.StepBuild();

                    if (page.WaitingToPrepare && stable && !catchingUp)
                    {
                        if (page.HasSnapshot && !page.SnapshotFits)
                            onSnapshotMismatch(page);

                        if (page.HasSnapshot)
                            page.PrepareFromSnapshot();
                        else if (preparing < max_preparing_pages)
                            page.StartBuild(keepCopiesAfterBuild: i < WARM_PAGES && page.Cost <= FRONT_PAGE_COST);
                    }

                    if (page.Preparing && !page.HasSnapshot)
                        preparing++;

                    allShown &= page.Shown;

                    bool refresh = canRefresh && page.NeedsRefresh;

                    if (refresh && page.HasSnapshot && !page.SnapshotFits)
                        onSnapshotMismatch(page);

                    if (refresh && !page.Preparing)
                    {
                        if (page.HasSnapshot)
                            page.RefreshSnapshot();
                        else if (page.HasCopies && page.Cost <= CHUNK_COST)
                            page.RefreshFromCopies();
                        else if (preparing < max_preparing_pages && !catchingUp)
                        {
                            page.StartRebuild(keepCopiesAfterBuild: i < WARM_PAGES && page.Cost <= FRONT_PAGE_COST);
                            preparing++;
                        }
                    }

                    bool wantWarmCopies = i < WARM_PAGES && page.Cost <= FRONT_PAGE_COST;

                    if (wantWarmCopies && !page.HasCopies && !page.Preparing && !page.WaitingToPrepare && !catchingUp)
                        page.LoadWarmCopies();
                    else if (!wantWarmCopies && page.HasCopies && page.Shown && page.IsDrawn && !page.Preparing)
                        page.Bake();
                }

                if (allShown && !catchingUp && stable && preparing == 0 && captureDone)
                    updatePendingSplit();

                warmCopies(allShown ? play_warm_budget : leadin_warm_budget);
                updateAlpha(now, allShown);
                updateCapture(now, allShown);
            }

            private void onSnapshotMismatch(Page mismatchedPage)
            {
                mismatchedPage.DropSnapshotAndInvalidate();

                if (usedCache == null)
                    return;

                // Resolution/layout changed since these snapshots were taken: drop and invalidate every page using this cache
                // (so pages already shown earlier this frame rebuild instead of staying blank), clear the stale cache so retries
                // don't stay stuck on RETRY_PREPARE_TIME, and allow fresh capture if still in lead-in. Note: the fallback rebuild
                // for this play still runs within the current lead-in.
                for (int i = 0; i < pages.Count; i++)
                    pages[i].DropSnapshotAndInvalidate();

                var stale = usedCache;
                usedCache = null;
                PictureCache.ClearIfSame(stale);
                stale.Release();

                captureDone = false;
                captureIndex = 0;
                captureExtractsToDisk = false;
                captureSizeTag = null;
                diskExtractFailed = false;
            }

            private void advancePassedObjects(double now)
            {
                while (pages.Count > 0 && GetRemovalTime(pages[0].Objects[0]) <= now)
                {
                    var front = pages[0];

                    if (GetRemovalTime(front.Objects[^1]) <= now)
                    {
                        if (pendingSplit?.Target == front)
                            cancelPendingSplit();

                        for (int i = 0; i < front.Objects.Count; i++)
                            passed.Push((front.Objects[i], now));

                        front.ReleaseCopiesToPool();
                        pages.RemoveAt(0);
                        pageContainer.Remove(front, true);
                        continue;
                    }

                    if (front.Cost <= FRONT_PAGE_COST && front.HasCopies && !front.Preparing && !front.WaitingToPrepare)
                    {
                        removeObject(0, front.Objects[0]);
                        continue;
                    }

                    if (pendingSplit?.Target == front)
                        cancelPendingSplit();

                    int keepFrom = 0;

                    while (keepFrom < front.Objects.Count && GetRemovalTime(front.Objects[keepFrom]) <= now)
                    {
                        passed.Push((front.Objects[keepFrom], now));
                        keepFrom++;
                    }

                    var remaining = front.Objects.GetRange(keepFrom, front.Objects.Count - keepFrom);
                    front.ReleaseCopiesToPool();
                    pages.RemoveAt(0);
                    pageContainer.Remove(front, true);

                    if (remaining.Count > 0)
                        insertLazyPages(0, remaining);

                    break;
                }
            }

            private void updatePendingSplit()
            {
                if (pendingSplit != null)
                {
                    if (!pages.Contains(pendingSplit.Target))
                    {
                        cancelPendingSplit();
                        return;
                    }

                    var left = pendingSplit.Left;
                    var right = pendingSplit.Right;

                    if (left.Preparing)
                        left.StepBuild();
                    else if (left.WaitingToPrepare)
                        left.StartBuild(keepCopiesAfterBuild: false);
                    else if (right.Preparing)
                        right.StepBuild();
                    else if (right.WaitingToPrepare)
                        right.StartBuild(keepCopiesAfterBuild: false);

                    if (left.Shown && right.Shown)
                    {
                        int idx = pages.IndexOf(pendingSplit.Target);

                        if (idx >= 0)
                        {
                            var old = pendingSplit.Target;
                            splitContainer.Remove(left, false);
                            splitContainer.Remove(right, false);

                            old.ReleaseCopiesToPool();
                            pages.RemoveAt(idx);
                            pageContainer.Remove(old, true);

                            pages.Insert(idx, left);
                            pages.Insert(idx + 1, right);
                            pageContainer.Add(left);
                            pageContainer.Add(right);
                        }
                        else
                        {
                            left.ReleaseCopiesToPool();
                            right.ReleaseCopiesToPool();
                            splitContainer.Remove(left, true);
                            splitContainer.Remove(right, true);
                        }

                        pendingSplit = null;
                    }

                    return;
                }

                int prefixCost = 0;

                for (int i = 0; i < pages.Count; i++)
                {
                    var page = pages[i];

                    if (page.Objects.Count > 1 && page.Cost > FRONT_PAGE_COST && prefixCost <= Math.Max(FRONT_PAGE_COST, page.Cost / 2))
                    {
                        startPendingSplit(page);
                        return;
                    }

                    prefixCost += page.Cost;
                }
            }

            private void startPendingSplit(Page target)
            {
                int halfCost = target.Cost / 2;
                int splitCount = 0;
                int acc = 0;

                for (int i = 0; i < target.Objects.Count - 1; i++)
                {
                    int c = CostOf(target.Objects[i]);

                    if (splitCount > 0 && acc + c > halfCost)
                        break;

                    acc += c;
                    splitCount++;
                }

                if (splitCount <= 0)
                    splitCount = 1;

                var leftObjects = target.Objects.GetRange(0, splitCount);
                var rightObjects = target.Objects.GetRange(splitCount, target.Objects.Count - splitCount);

                var left = new Page(this, leftObjects, prepareLater: true) { WaitsForDraw = drawing };
                var right = new Page(this, rightObjects, prepareLater: true) { WaitsForDraw = drawing };

                splitContainer.Add(left);
                splitContainer.Add(right);

                pendingSplit = new PendingSplit(target, left, right);
            }

            private void cancelPendingSplit()
            {
                if (pendingSplit == null)
                    return;

                pendingSplit.Left.ReleaseCopiesToPool();
                pendingSplit.Right.ReleaseCopiesToPool();
                splitContainer.Remove(pendingSplit.Left, true);
                splitContainer.Remove(pendingSplit.Right, true);
                pendingSplit = null;
            }

            private const double leadin_warm_budget = 8;
            private const double play_warm_budget = 2.5;
            private readonly Stopwatch warmWatch = new Stopwatch();

            private void warmCopies(double budget)
            {
                if (!hasUnwarmCopies)
                    return;

                warmWatch.Restart();

                for (int i = 0; i < pages.Count; i++)
                {
                    var page = pages[i];

                    if (!page.HasUnwarmCopies)
                        continue;

                    if (!page.WarmCopies(warmWatch, budget))
                        return;
                }

                if (pendingSplit != null)
                {
                    if (pendingSplit.Left.HasUnwarmCopies && !pendingSplit.Left.WarmCopies(warmWatch, budget))
                        return;

                    if (pendingSplit.Right.HasUnwarmCopies && !pendingSplit.Right.WarmCopies(warmWatch, budget))
                        return;
                }

                hasUnwarmCopies = false;
            }

            public void RefreshLiveObjects()
            {
                foreach (var drawable in drawableRuleset.Playfield.AllHitObjects)
                    drawable.RefreshStateTransforms();
            }

            public void SetPictureOpacity(float opacity)
            {
                pictureOpacity = opacity;

                if (IsLoaded)
                    pageContainer.Alpha = opacity;
            }

            private void updateCapture(double now, bool allShown)
            {
                if (captureDone || pictureKey == null || readyTime == null || !allShown)
                    return;

                if (passed.Count > 0 || pages.Count == 0)
                {
                    abortCapture();
                    return;
                }

                capturedSnapshots ??= new List<Snapshot>(pages.Count);

                if (activeCapture != null)
                {
                    if (!activeCapture.IsDrawn)
                        return;

                    snapshotContainer.Remove(activeCapture, false);
                    activeCapture.ReleaseSource();

                    if (activeCapture.ExtractPixels)
                    {
                        var extracted = activeCapture.TakeExtractedImage();

                        if (extracted != null)
                        {
                            pendingDiskPages ??= new List<DiskCache.PageData>(pages.Count);
                            pendingDiskPages.Add(new DiskCache.PageData(pages[captureIndex].Objects.Count, activeCapture.ScreenRect, extracted));
                        }
                        else
                        {
                            // Readback failed or returned blank (e.g. fence timeout): don't save partial/corrupt disk cache.
                            diskExtractFailed = true;
                            disposePendingDiskPages();
                        }
                    }

                    capturedSnapshots.Add(activeCapture);
                    activeCapture = null;
                    captureIndex++;
                }

                if (captureIndex < pages.Count)
                {
                    var page = pages[captureIndex];

                    if (page.CreatePictureView() is Drawable view)
                    {
                        // Decide disk extraction and snapshot the playfield size tag once at captureIndex == 0.
                        // passed.Count == 0 (checked above) guarantees no objects have been removed yet, even if prep ran past appearTime.
                        if (captureIndex == 0)
                        {
                            captureExtractsToDisk = drawing && !diskExtractFailed && DiskCache.IsAvailable && diskCacheDigest != null;
                            captureSizeTag = BuildPlayfieldSizeTag(osuConfig);
                        }

                        bool wantDiskExtract = captureExtractsToDisk && !diskExtractFailed;
                        activeCapture = new Snapshot(page, view, drawing, extractPixels: wantDiskExtract);
                        snapshotContainer.Add(activeCapture);
                    }
                    else
                    {
                        abortCapture();
                    }

                    return;
                }

                var pageSizes = pages.Select(p => p.Objects.Count).ToList();
                PictureCache.Store(new PictureCache(pictureKey, playKey!, capturedSnapshots, pageSizes));

                if (!diskExtractFailed && pendingDiskPages != null && pendingDiskPages.Count == pages.Count && diskCacheDigest != null)
                {
                    var pagesToSave = pendingDiskPages;
                    pendingDiskPages = null;
                    DiskCache.SaveAsync(playKey!, diskCacheDigest, captureSizeTag ?? BuildPlayfieldSizeTag(osuConfig), pagesToSave);
                }
                else
                {
                    disposePendingDiskPages();
                }

                capturedSnapshots = null;
                captureDone = true;

                if (prebakeTarget != null)
                {
                    prebakeTarget.AdoptCache();
                    completePrebake();
                }
            }

            private void disposePendingDiskPages()
            {
                if (pendingDiskPages == null)
                    return;

                for (int i = 0; i < pendingDiskPages.Count; i++)
                    pendingDiskPages[i].Image?.Dispose();

                pendingDiskPages = null;
            }

            private void abortCapture()
            {
                captureDone = true;
                disposePendingDiskPages();

                if (activeCapture != null)
                {
                    activeCapture.TakeExtractedImage()?.Dispose();
                    snapshotContainer.Remove(activeCapture, true);
                    activeCapture = null;
                }

                if (capturedSnapshots != null)
                {
                    for (int i = 0; i < capturedSnapshots.Count; i++)
                        capturedSnapshots[i].Dispose();

                    capturedSnapshots = null;
                }

                if (prebakeTarget != null)
                    completePrebake();
            }

            private void updateAlpha(double now, bool allShown)
            {
                if (allShown)
                    readyTime = readyTime is double existing ? Math.Min(existing, now) : now;

                if (readyTime is not double ready)
                    Alpha = 0;
                else if (ready > appearTime)
                    Alpha = now >= ready ? 1 : 0;
                else
                    Alpha = (float)Math.Clamp((now - appearTime) / FADE_IN_DURATION, 0, 1);

                AlwaysPresent = Alpha < 1 || !captureDone;
            }

            private void updateStableSize()
            {
                RectangleF screenRect = ScreenSpaceDrawQuad.AABBFloat;
                screenRectChanged = screenRect.TopLeft != lastScreenRect.TopLeft || screenRect.Size != lastScreenRect.Size;

                if (screenRect.Width <= 0 || screenRect.Height <= 0
                    || stableFrames == 0
                    || Vector2.Distance(screenRect.TopLeft, stableAnchorRect.TopLeft) > 0.01f
                    || Vector2.Distance(screenRect.Size, stableAnchorRect.Size) > 0.01f)
                {
                    stableAnchorRect = screenRect;
                    stableSinceTimestamp = Stopwatch.GetTimestamp();
                    stableFrames = screenRect.Width > 0 && screenRect.Height > 0 ? 1 : 0;
                }
                else
                {
                    stableFrames++;
                }

                lastScreenRect = screenRect;
            }

            private void removeObject(int pageIndex, OsuHitObject hitObject)
            {
                var page = pages[pageIndex];

                page.Remove(hitObject);
                passed.Push((hitObject, Time.Current));

                if (page.Objects.Count == 0)
                {
                    if (pendingSplit?.Target == page)
                        cancelPendingSplit();

                    page.ReleaseCopiesToPool();
                    pages.RemoveAt(pageIndex);
                    pageContainer.Remove(page, true);
                }
            }

            internal (List<FrozenObject> All, List<FrozenObject>? NeedsLoad) RentCopies(IReadOnlyList<OsuHitObject> objects, int start, int count)
            {
                var all = new List<FrozenObject>(count);
                List<FrozenObject>? needsLoad = null;

                for (int i = 0; i < count; i++)
                {
                    var h = objects[start + i];
                    double liveTime = liveTimes[h];
                    var pool = h is Slider ? sliderPool : circlePool;

                    if (pool.Count > 0)
                    {
                        var reused = pool.Pop();
                        reused.PrepareReapply(h, liveTime, appearTime);
                        all.Add(reused);
                    }
                    else
                    {
                        var fresh = new FrozenObject(h, liveTime, appearTime, drawableHitObjectMods);
                        all.Add(fresh);
                        needsLoad ??= new List<FrozenObject>();
                        needsLoad.Add(fresh);
                    }
                }

                return (all, needsLoad);
            }

            internal void ReturnCopy(FrozenObject copy)
            {
                if (copy.Disposed)
                    return;

                if (IsDisposed)
                {
                    copy.Dispose();
                    return;
                }

                if (copy.IsLoaded && copy.Parent == null)
                {
                    var pool = copy.IsSlider ? sliderPool : circlePool;
                    int cap = copy.IsSlider ? max_pooled_sliders : max_pooled_circles;

                    if (pool.Count < cap)
                    {
                        copy.ClearPendingForPool();
                        pool.Push(copy);
                        return;
                    }
                }

                DisposeInBackground(copy);
            }

            internal void ReturnCopies(List<FrozenObject> copies)
            {
                for (int i = 0; i < copies.Count; i++)
                    ReturnCopy(copies[i]);
            }

            private void clearPool()
            {
                while (circlePool.Count > 0)
                    DisposeInBackground(circlePool.Pop());

                while (sliderPool.Count > 0)
                    DisposeInBackground(sliderPool.Pop());
            }

            internal RectangleF GetBounds(OsuHitObject hitObject)
            {
                if (objectBounds.TryGetValue(hitObject, out var rect))
                    return rect;

                rect = FrozenObject.ComputeBounds(hitObject, pathBuffer);
                objectBounds[hitObject] = rect;
                return rect;
            }

            internal void DisposeInBackground(Drawable drawable)
            {
                if (drawable is FrozenObject frozen && frozen.Disposed)
                    return;

                if (IsDisposed)
                {
                    drawable.Dispose();
                    return;
                }

                disposalBin.Add(drawable);
                disposalBin.Clear(true);
            }

            internal void DisposeInBackground<T>(List<T> drawables)
                where T : Drawable
            {
                if (drawables.Count == 0)
                    return;

                if (IsDisposed)
                {
                    for (int i = 0; i < drawables.Count; i++)
                    {
                        if (drawables[i] is FrozenObject frozen && frozen.Disposed)
                            continue;

                        drawables[i].Dispose();
                    }

                    return;
                }

                bool any = false;

                for (int i = 0; i < drawables.Count; i++)
                {
                    if (drawables[i] is FrozenObject frozen && frozen.Disposed)
                        continue;

                    disposalBin.Add(drawables[i]);
                    any = true;
                }

                if (any)
                    disposalBin.Clear(true);
            }

            internal void LoadCopiesAsync(List<FrozenObject> copies, Action onLoaded)
            {
                skinIsolator.LoadChildrenAsync(copies, onLoaded);
            }

            private void returnObjects(List<OsuHitObject> returning)
            {
                cancelPendingSplit();

                bool mergeFront = pages.Count > 0 && returning.Max(h => h.StartTime) > pages[0].Objects[0].StartTime;

                if (mergeFront || (pages.Count > 0 && pages[0].Cost + costOf(returning) <= FRONT_PAGE_COST))
                {
                    var old = pages[0];
                    returning.AddRange(old.Objects);
                    old.ReleaseCopiesToPool();
                    pages.RemoveAt(0);
                    pageContainer.Remove(old, true);
                }

                returning.Sort((a, b) => a.StartTime.CompareTo(b.StartTime));
                insertLazyPages(0, returning);
            }

            private void insertPage(int index, Page page)
            {
                page.WaitsForDraw = drawing;
                pages.Insert(index, page);
                pageContainer.Add(page);

                if (page.HasUnwarmCopies)
                    hasUnwarmCopies = true;
            }

            private void insertLazyPages(int index, List<OsuHitObject> objects)
            {
                int start = 0;

                foreach (int count in getPageSizes(objects))
                {
                    insertPage(index++, new Page(this, objects.GetRange(start, count), prepareLater: true));
                    start += count;
                }
            }

            private static List<int> getPageSizes(IReadOnlyList<OsuHitObject> objects)
            {
                var sizes = new List<int>();

                int limit = FRONT_PAGE_COST;
                bool first = true;
                int index = 0;

                while (index < objects.Count)
                {
                    int count = 0;
                    int cost = 0;

                    while (index < objects.Count && (count == 0 || cost + CostOf(objects[index]) <= limit))
                    {
                        cost += CostOf(objects[index]);
                        count++;
                        index++;
                    }

                    sizes.Add(count);

                    if (!first)
                        limit = limit > int.MaxValue / 2 ? int.MaxValue : limit * 2;

                    first = false;
                }

                return sizes;
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);

                if (realSkinSource != null)
                {
                    realSkinSource.SourceChanged -= onRealSkinChanged;
                    realSkinSource = null;
                }

                disposePendingDiskPages();

                if (capturedSnapshots != null)
                {
                    for (int i = 0; i < capturedSnapshots.Count; i++)
                        capturedSnapshots[i].Dispose();

                    capturedSnapshots = null;
                }

                usedCache?.Release();
                usedCache = null;

                if (isDisposing)
                {
                    isPaused.UnbindAll();

                    while (circlePool.Count > 0)
                        circlePool.Pop().Dispose();

                    while (sliderPool.Count > 0)
                        sliderPool.Pop().Dispose();

                    disposalBin.Dispose();
                }
            }

            private sealed partial class SkinIsolatingContainer : Container
            {
                [Cached(typeof(ISkinSource))]
                private readonly ISkinSource isolatedSkin;

                public SkinIsolatingContainer(ISkinSource isolatedSkin)
                {
                    this.isolatedSkin = isolatedSkin;
                }

                public void LoadChildrenAsync<T>(IEnumerable<T> children, Action onLoaded)
                    where T : Drawable
                    => LoadComponentsAsync(children, _ => onLoaded());
            }

            private sealed class FrozenSkinSource : ISkinSource
            {
                private readonly ISkinSource inner;

                public FrozenSkinSource(ISkinSource inner) => this.inner = inner;

                public event Action? SourceChanged
                {
                    add { }
                    remove { }
                }

                public Drawable? GetDrawableComponent(ISkinComponentLookup lookup) => inner.GetDrawableComponent(lookup);
                public Texture? GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT) => inner.GetTexture(componentName, wrapModeS, wrapModeT);
                public ISample? GetSample(ISampleInfo sampleInfo) => inner.GetSample(sampleInfo);
                public IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup) where TLookup : notnull where TValue : notnull => inner.GetConfig<TLookup, TValue>(lookup);
                public ISkin? FindProvider(Func<ISkin, bool> lookupFunction) => inner.FindProvider(lookupFunction);
                public IEnumerable<ISkin> AllSources => inner.AllSources;
            }

            private sealed class PendingSplit
            {
                public readonly Page Target;
                public readonly Page Left;
                public readonly Page Right;

                public PendingSplit(Page target, Page left, Page right)
                {
                    Target = target;
                    Left = left;
                    Right = right;
                }
            }

            internal partial class Page : CompositeDrawable
            {
                public static BlendingParameters ContentBlending => new BlendingParameters
                {
                    Source = BlendingType.SrcAlpha,
                    Destination = BlendingType.OneMinusSrcAlpha,
                    SourceAlpha = BlendingType.One,
                    DestinationAlpha = BlendingType.OneMinusSrcAlpha,
                    RGBEquation = BlendingEquation.Add,
                    AlphaEquation = BlendingEquation.Add,
                };

                private const int refresh_stable_frames = 30;

                private readonly MafhamLayer layer;
                public readonly List<OsuHitObject> Objects;
                public int Cost { get; private set; }
                private readonly RectangleF bounds;

                private PageBuffer? primaryBuffer;
                private PageBuffer? scratchBuffer;

                private PremultipliedPictureView? snapshotView;
                private Snapshot? snapshotSource;
                private RectangleI snapshotRect;

                private List<FrozenObject> copies = new List<FrozenObject>(0);
                private int unwarmCount;
                private bool loadingWarmCopies;

                private List<(int Start, int Count)>? chunks;
                private int chunkIndex;
                private bool keepCopiesAfterBuild;
                private bool isRebuild;
                private RectangleI buildScreenRect;

                private List<FrozenObject>? activeChunkCopies;
                private int activeChunkUnwarm;
                private bool activeChunkLoading;
                private bool activeChunkDrawing;
                private PageBuffer? activeBuildDst;
                private PageBuffer? activeBuildSrc;

                private int loadGeneration;

                private RectangleI? drawnScreenRect;
                private RectangleI lastScreenRect;
                private bool hasLastScreenRect;
                private int rectStableFrames;

                public bool WaitsForDraw = true;
                public bool WaitingToPrepare { get; private set; }
                public bool Preparing { get; private set; }
                public bool NeedsRefresh { get; private set; }

                public Page(MafhamLayer layer, List<OsuHitObject> objects, bool prepareLater = true)
                {
                    this.layer = layer;
                    Objects = objects;

                    int cost = CostOf(objects[0]);
                    bounds = layer.GetBounds(objects[0]);

                    for (int i = 1; i < objects.Count; i++)
                    {
                        var h = objects[i];
                        cost += CostOf(h);
                        bounds = RectangleF.Union(bounds, layer.GetBounds(h));
                    }

                    Cost = cost;
                    Position = bounds.TopLeft;
                    Size = bounds.Size;
                    Depth = (float)objects[0].StartTime;

                    if (prepareLater)
                    {
                        Alpha = 0;
                        WaitingToPrepare = true;
                    }
                }

                public int CopyCount => copies.Count + (activeChunkCopies?.Count ?? 0);
                public bool HasCopies => copies.Count > 0;
                public bool HasUnwarmCopies => unwarmCount > 0 || (activeChunkUnwarm > 0 && !activeChunkLoading);
                public RectangleI? DrawnScreenRect => drawnScreenRect;
                public bool HasSnapshot => snapshotSource != null;
                public bool HasRenderedContent => HasSnapshot || (primaryBuffer != null && primaryBuffer.Alpha > 0);
                public bool SnapshotFits
                {
                    get
                    {
                        if (snapshotSource == null)
                            return false;

                        RectangleI current = hasLastScreenRect && !layer.screenRectChanged ? lastScreenRect : computeScreenRect();
                        return Math.Abs(current.Width - snapshotRect.Width) <= 1
                               && Math.Abs(current.Height - snapshotRect.Height) <= 1;
                    }
                }
                public bool Shown => !WaitingToPrepare && !Preparing;
                public bool IsDrawn => primaryBuffer == null || primaryBuffer.IsDrawn(WaitsForDraw);

                public Drawable? CreatePictureView()
                {
                    if (primaryBuffer != null)
                        return primaryBuffer.CreateView().With(v =>
                        {
                            v.RelativeSizeAxes = Axes.Both;
                            v.Blending = PictureBuffer.PremultipliedOver;
                        });

                    if (snapshotSource != null)
                        return new PremultipliedPictureView(snapshotSource) { RelativeSizeAxes = Axes.Both };

                    return null;
                }

                public void UseSnapshot(Snapshot snapshot)
                {
                    snapshotSource = snapshot;
                    snapshotRect = snapshot.ScreenRect;

                    snapshotView = new PremultipliedPictureView(snapshot) { RelativeSizeAxes = Axes.Both };
                    AddInternal(snapshotView);
                }

                public void DropSnapshot()
                {
                    if (snapshotView != null)
                    {
                        RemoveInternal(snapshotView, true);
                        snapshotView = null;
                    }

                    snapshotSource = null;
                }

                public void DropSnapshotAndInvalidate()
                {
                    if (!HasSnapshot)
                        return;

                    DropSnapshot();

                    if (!WaitingToPrepare && !Preparing)
                        NeedsRefresh = true;
                }

                public void PrepareFromSnapshot()
                {
                    WaitingToPrepare = false;
                    Preparing = false;
                    AlwaysPresent = false;
                    Alpha = 1;
                    RectangleI currentRect = computeScreenRect();
                    RectangleI placed = new RectangleI(currentRect.Left, currentRect.Top, snapshotRect.Width, snapshotRect.Height);
                    alignToPixels(placed);
                    drawnScreenRect = currentRect;
                }

                public void RefreshSnapshot()
                {
                    NeedsRefresh = false;
                    RectangleI currentRect = computeScreenRect();
                    RectangleI placed = new RectangleI(currentRect.Left, currentRect.Top, snapshotRect.Width, snapshotRect.Height);
                    alignToPixels(placed);
                    drawnScreenRect = currentRect;
                }

                public void InvalidateForSkinChange()
                {
                    cancelBuildState();
                    Bake();
                    DropSnapshot();

                    if (Preparing)
                    {
                        Preparing = false;
                        WaitingToPrepare = true;
                    }
                    else if (!WaitingToPrepare)
                    {
                        NeedsRefresh = true;
                    }
                }

                public void ReleaseCopiesToPool()
                {
                    cancelBuildState();
                    Bake();
                }

                public void StartBuild(bool keepCopiesAfterBuild)
                {
                    WaitingToPrepare = false;
                    Preparing = true;
                    isRebuild = false;
                    AlwaysPresent = true;
                    beginChunkedBuild(keepCopiesAfterBuild);
                }

                public void StartRebuild(bool keepCopiesAfterBuild)
                {
                    NeedsRefresh = false;
                    Preparing = true;
                    isRebuild = true;
                    beginChunkedBuild(keepCopiesAfterBuild);
                }

                private void beginChunkedBuild(bool keepCopies)
                {
                    cancelBuildState();

                    keepCopiesAfterBuild = keepCopies && Cost <= CHUNK_COST;
                    buildScreenRect = computeScreenRect();

                    if (!isRebuild)
                        alignToPixels(buildScreenRect);

                    chunks = buildChunkPlan(Objects);
                    chunkIndex = 0;

                    startChunkLoad(0);
                }

                private static List<(int Start, int Count)> buildChunkPlan(List<OsuHitObject> objects)
                {
                    var forward = new List<(int Start, int Count)>();
                    int idx = 0;

                    while (idx < objects.Count)
                    {
                        int start = idx;
                        int cost = 0;

                        while (idx < objects.Count && (idx == start || cost + CostOf(objects[idx]) <= CHUNK_COST))
                        {
                            cost += CostOf(objects[idx]);
                            idx++;
                        }

                        forward.Add((start, idx - start));
                    }

                    forward.Reverse();
                    return forward;
                }

                private void startChunkLoad(int index)
                {
                    if (chunks == null || index >= chunks.Count)
                        return;

                    var (start, count) = chunks[index];
                    var (all, needsLoad) = layer.RentCopies(Objects, start, count);
                    activeChunkCopies = all;

                    if (needsLoad == null || needsLoad.Count == 0)
                    {
                        activeChunkLoading = false;
                        activeChunkUnwarm = countUnwarm(all);

                        if (activeChunkUnwarm > 0)
                            layer.hasUnwarmCopies = true;

                        attachActiveChunkForWarming();
                        return;
                    }

                    int gen = loadGeneration;
                    int skinGen = layer.SkinGeneration;
                    activeChunkLoading = true;
                    activeChunkUnwarm = all.Count;

                    layer.LoadCopiesAsync(needsLoad, () =>
                    {
                        if (gen != loadGeneration || IsDisposed || skinGen != layer.SkinGeneration)
                        {
                            if (skinGen != layer.SkinGeneration)
                                layer.DisposeInBackground(all);
                            else
                                layer.ReturnCopies(all);

                            return;
                        }

                        activeChunkLoading = false;
                        activeChunkUnwarm = countUnwarm(all);

                        if (activeChunkUnwarm > 0)
                            layer.hasUnwarmCopies = true;

                        attachActiveChunkForWarming();
                    });
                }

                private void attachActiveChunkForWarming()
                {
                    if (activeChunkCopies == null)
                        return;

                    if (chunks!.Count == 1 && !isRebuild)
                    {
                        ensurePrimaryBuffer();
                        activeBuildDst = primaryBuffer!;
                        activeBuildSrc = null;
                    }
                    else
                    {
                        if (chunkIndex == 0)
                        {
                            if (isRebuild)
                            {
                                ensureScratchBuffer();
                                activeBuildDst = scratchBuffer!;
                                activeBuildSrc = null;
                            }
                            else
                            {
                                ensurePrimaryBuffer();
                                activeBuildDst = primaryBuffer!;
                                activeBuildSrc = null;
                            }
                        }
                        else
                        {
                            ensurePrimaryBuffer();
                            ensureScratchBuffer();
                            activeBuildSrc = activeBuildDst;
                            activeBuildDst = activeBuildSrc == primaryBuffer ? scratchBuffer! : primaryBuffer!;
                        }
                    }

                    activeBuildDst.SetContent(activeChunkCopies, activeBuildSrc, Position);
                }

                public void StepBuild()
                {
                    if (!Preparing || chunks == null)
                        return;

                    if (activeChunkLoading)
                        return;

                    if (activeChunkUnwarm > 0)
                        return;

                    if (!activeChunkDrawing)
                    {
                        RectangleI rect = computeScreenRect();

                        if (rect != buildScreenRect)
                        {
                            if (!isRebuild)
                            {
                                cancelBuildState();
                                Preparing = false;
                                WaitingToPrepare = true;
                            }
                            else
                            {
                                cancelBuildState();
                                Preparing = false;
                                NeedsRefresh = true;
                            }

                            return;
                        }

                        if (!isRebuild)
                            alignToPixels(buildScreenRect);
                        else
                            activeBuildDst!.SyncContentOffset(Position);

                        activeBuildDst!.AlwaysPresent = true;
                        activeBuildDst.TriggerRedraw();
                        activeChunkDrawing = true;
                        return;
                    }

                    if (!activeBuildDst!.IsDrawn(WaitsForDraw))
                        return;

                    activeChunkDrawing = false;

                    bool isLastChunk = chunkIndex == chunks.Count - 1;

                    if (isLastChunk && keepCopiesAfterBuild && activeChunkCopies != null)
                    {
                        activeBuildDst.ClearPrevView();
                        copies = activeChunkCopies;
                        unwarmCount = 0;
                        activeChunkCopies = null;
                    }
                    else if (activeChunkCopies != null)
                    {
                        activeBuildDst.DetachCopies(activeChunkCopies);
                        activeBuildDst.ClearPrevView();
                        layer.ReturnCopies(activeChunkCopies);
                        activeChunkCopies = null;
                    }

                    activeBuildDst.AlwaysPresent = false;

                    chunkIndex++;

                    if (chunkIndex < chunks.Count)
                    {
                        startChunkLoad(chunkIndex);
                        return;
                    }

                    if (activeBuildDst != primaryBuffer)
                    {
                        var oldPrimary = primaryBuffer;
                        primaryBuffer = activeBuildDst;
                        scratchBuffer = oldPrimary;
                    }

                    if (scratchBuffer != null)
                    {
                        RemoveInternal(scratchBuffer, true);
                        scratchBuffer = null;
                    }

                    if (isRebuild)
                        alignToPixels(buildScreenRect);

                    DropSnapshot();
                    primaryBuffer!.Alpha = 1;
                    primaryBuffer.AlwaysPresent = false;
                    drawnScreenRect = buildScreenRect;

                    chunks = null;
                    activeBuildDst = null;
                    activeBuildSrc = null;
                    Preparing = false;
                    isRebuild = false;
                    AlwaysPresent = false;
                    Alpha = 1;
                }

                public void LoadWarmCopies()
                {
                    if (loadingWarmCopies || HasCopies)
                        return;

                    var (all, needsLoad) = layer.RentCopies(Objects, 0, Objects.Count);

                    if (needsLoad == null || needsLoad.Count == 0)
                    {
                        attachWarmCopies(all);
                        return;
                    }

                    loadingWarmCopies = true;
                    int gen = loadGeneration;
                    int skinGen = layer.SkinGeneration;

                    layer.LoadCopiesAsync(needsLoad, () =>
                    {
                        loadingWarmCopies = false;

                        if (gen != loadGeneration || IsDisposed || HasCopies || skinGen != layer.SkinGeneration)
                        {
                            if (skinGen != layer.SkinGeneration)
                                layer.DisposeInBackground(all);
                            else
                                layer.ReturnCopies(all);

                            return;
                        }

                        attachWarmCopies(all);
                    });
                }

                private void attachWarmCopies(List<FrozenObject> all)
                {
                    copies = all;
                    unwarmCount = countUnwarm(all);

                    ensurePrimaryBuffer();

                    if (HasSnapshot)
                        primaryBuffer!.Alpha = 0;

                    primaryBuffer!.AttachCopies(all, Position);

                    if (unwarmCount > 0)
                        layer.hasUnwarmCopies = true;
                }

                public void Remove(OsuHitObject hitObject)
                {
                    int index = Objects.Count > 0 && Objects[0] == hitObject ? 0 : Objects.IndexOf(hitObject);

                    Objects.RemoveAt(index);
                    Cost -= CostOf(hitObject);

                    if (copies.Count > index)
                    {
                        var copy = copies[index];
                        copies.RemoveAt(index);

                        if (!copy.IsWarm && unwarmCount > 0)
                            unwarmCount--;

                        primaryBuffer?.DetachCopy(copy);
                        layer.ReturnCopy(copy);
                    }

                    if (Objects.Count == 0)
                        return;

                    if (HasSnapshot)
                        DropSnapshot();

                    warmCopiesNow();
                    ensurePrimaryBuffer();
                    primaryBuffer!.Alpha = 1;
                    RectangleI screenRect = computeScreenRect();
                    alignToPixels(screenRect);
                    primaryBuffer.SyncContentOffset(Position);
                    primaryBuffer.TriggerRedraw();
                    drawnScreenRect = screenRect;
                }

                public void RefreshFromCopies()
                {
                    NeedsRefresh = false;

                    if (HasSnapshot)
                        DropSnapshot();

                    warmCopiesNow();
                    ensurePrimaryBuffer();
                    primaryBuffer!.Alpha = 1;
                    RectangleI screenRect = computeScreenRect();
                    alignToPixels(screenRect);
                    primaryBuffer.SyncContentOffset(Position);
                    primaryBuffer.TriggerRedraw();
                    drawnScreenRect = screenRect;
                }

                private void warmCopiesNow()
                {
                    if (unwarmCount <= 0)
                        return;

                    for (int i = 0; i < copies.Count; i++)
                    {
                        if (!copies[i].IsWarm)
                            copies[i].Warm();
                    }

                    unwarmCount = 0;
                }

                public bool WarmCopies(Stopwatch watch, double budget)
                {
                    if (activeChunkUnwarm > 0 && activeChunkCopies != null && !activeChunkLoading)
                    {
                        if (!warmList(activeChunkCopies, ref activeChunkUnwarm, watch, budget))
                            return false;
                    }

                    if (unwarmCount > 0 && copies.Count > 0)
                    {
                        if (!warmList(copies, ref unwarmCount, watch, budget))
                            return false;
                    }

                    return true;
                }

                private static bool warmList(List<FrozenObject> list, ref int unwarm, Stopwatch watch, double budget)
                {
                    int remaining = 0;

                    for (int i = 0; i < list.Count; i++)
                    {
                        var copy = list[i];

                        if (copy.IsWarm)
                            continue;

                        if (watch.Elapsed.TotalMilliseconds >= budget)
                            return false;

                        copy.Warm();

                        if (copy.IsWarm)
                        {
                            if (unwarm > 0)
                                unwarm--;
                        }
                        else
                            remaining++;
                    }

                    unwarm = remaining;
                    return remaining == 0;
                }

                private static int countUnwarm(List<FrozenObject> list)
                {
                    int c = 0;

                    for (int i = 0; i < list.Count; i++)
                    {
                        if (!list[i].IsWarm)
                            c++;
                    }

                    return c;
                }

                public void Bake()
                {
                    loadGeneration++;
                    loadingWarmCopies = false;

                    if (copies.Count == 0)
                        return;

                    primaryBuffer?.DetachCopies(copies);
                    layer.ReturnCopies(copies);
                    copies.Clear();
                    unwarmCount = 0;
                }

                private void ensurePrimaryBuffer()
                {
                    if (primaryBuffer != null)
                        return;

                    primaryBuffer = new PageBuffer { RelativeSizeAxes = Axes.Both, Alpha = 0 };
                    AddInternal(primaryBuffer);
                }

                private void ensureScratchBuffer()
                {
                    if (scratchBuffer != null)
                        return;

                    scratchBuffer = new PageBuffer { RelativeSizeAxes = Axes.Both, Alpha = 0 };
                    AddInternal(scratchBuffer);
                }

                private void cancelBuildState()
                {
                    loadGeneration++;
                    bool wasLoading = activeChunkLoading;
                    activeChunkLoading = false;
                    activeChunkDrawing = false;
                    activeChunkUnwarm = 0;

                    if (activeChunkCopies != null)
                    {
                        if (!wasLoading)
                        {
                            activeBuildDst?.DetachCopies(activeChunkCopies);
                            activeBuildDst?.ClearPrevView();
                            layer.ReturnCopies(activeChunkCopies);
                        }

                        activeChunkCopies = null;
                    }

                    if (scratchBuffer != null)
                    {
                        RemoveInternal(scratchBuffer, true);
                        scratchBuffer = null;
                    }

                    activeBuildDst = null;
                    activeBuildSrc = null;
                    chunks = null;
                }

                protected override void Update()
                {
                    base.Update();

                    if (!layer.screenRectChanged && drawnScreenRect == lastScreenRect)
                        return;

                    RectangleI screenRect = computeScreenRect();

                    if (screenRect != lastScreenRect)
                        rectStableFrames = 0;
                    else
                        rectStableFrames++;

                    lastScreenRect = screenRect;
                    hasLastScreenRect = true;

                    if (drawnScreenRect is RectangleI drawn && !NeedsRefresh && !Preparing && rectStableFrames >= refresh_stable_frames && screenRect != drawn)
                        NeedsRefresh = true;
                }

                private RectangleI computeScreenRect()
                {
                    var parent = (Drawable)Parent!;

                    Vector2 a = parent.ToScreenSpace(bounds.TopLeft);
                    Vector2 b = parent.ToScreenSpace(bounds.BottomRight);

                    int left = (int)MathF.Floor(MathF.Min(a.X, b.X));
                    int top = (int)MathF.Floor(MathF.Min(a.Y, b.Y));
                    int right = (int)MathF.Ceiling(MathF.Max(a.X, b.X));
                    int bottom = (int)MathF.Ceiling(MathF.Max(a.Y, b.Y));

                    return new RectangleI(left, top, right - left, bottom - top);
                }

                private void alignToPixels(RectangleI screenRect)
                {
                    var parent = (Drawable)Parent!;

                    Vector2 topLeft = parent.ToLocalSpace(new Vector2(screenRect.Left + 0.01f, screenRect.Top + 0.01f));
                    Vector2 bottomRight = parent.ToLocalSpace(new Vector2(screenRect.Right - 0.01f, screenRect.Bottom - 0.01f));

                    Position = topLeft;
                    Size = bottomRight - topLeft;
                    primaryBuffer?.SyncContentOffset(topLeft);
                    scratchBuffer?.SyncContentOffset(topLeft);
                }

                protected override void Dispose(bool isDisposing)
                {
                    loadGeneration++;
                    activeChunkCopies = null;
                    copies.Clear();
                    base.Dispose(isDisposing);
                }
            }

            private sealed partial class PageBuffer : PictureBuffer
            {
                private readonly Container content;
                private readonly DrawProbe probe;
                private Drawable? prevView;
                private int redrawFrames;

                public PageBuffer()
                {
                    InternalChildren = new Drawable[]
                    {
                        content = new Container
                        {
                            Depth = 0,
                            Blending = Page.ContentBlending,
                            Size = OsuPlayfield.BASE_SIZE,
                            Child = probe = new DrawProbe(),
                        },
                    };
                }

                public void SyncContentOffset(Vector2 pageTopLeft)
                {
                    content.Position = -pageTopLeft;
                    probe.Position = pageTopLeft;
                }

                public void SetContent(List<FrozenObject> copies, PageBuffer? previousBuffer, Vector2 pageTopLeft)
                {
                    ClearPrevView();

                    if (previousBuffer != null)
                    {
                        prevView = previousBuffer.CreateView().With(v =>
                        {
                            v.RelativeSizeAxes = Axes.Both;
                            v.Depth = 1;
                            v.Blending = PictureBuffer.PremultipliedOver;
                        });
                        AddInternal(prevView);
                    }

                    SyncContentOffset(pageTopLeft);
                    content.AddRange(copies);
                }

                public void AttachCopies(List<FrozenObject> copies, Vector2 pageTopLeft)
                {
                    SyncContentOffset(pageTopLeft);
                    content.AddRange(copies);
                }

                public void DetachCopy(FrozenObject copy) => content.Remove(copy, false);

                public void DetachCopies(List<FrozenObject> copies)
                {
                    for (int i = 0; i < copies.Count; i++)
                        content.Remove(copies[i], false);
                }

                public void ClearPrevView()
                {
                    if (prevView == null)
                        return;

                    RemoveInternal(prevView, true);
                    prevView = null;
                }

                public void TriggerRedraw() => redrawFrames = Math.Max(redrawFrames, 1);

                public bool IsDrawn(bool waitsForDraw) => redrawFrames == 0 && (!waitsForDraw || probe.DrawnVersion >= probe.Version);

                protected override void Update()
                {
                    base.Update();

                    if (redrawFrames > 0)
                    {
                        redrawFrames--;
                        probe.Request();
                        ForceRedraw();
                    }
                }
            }
        }

        public partial class ReplayToggle : CompositeDrawable
        {
            private const double scan_interval = 500;

            private readonly OsuModMafham mod;
            private readonly Drawable hud;

            private readonly List<ModDisplay> displays = new List<ModDisplay>();
            private readonly List<ModIcon> icons = new List<ModIcon>();
            private readonly List<ClickArea> areas = new List<ClickArea>();

            private bool displaysDirty = true;
            private double nextScan;

            [Resolved(CanBeNull = true)]
            private ISkinSource? skin { get; set; }

            public ReplayToggle(OsuModMafham mod, Drawable hud)
            {
                this.mod = mod;
                this.hud = hud;

                RelativeSizeAxes = Axes.Both;
                Depth = float.MinValue;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (skin != null)
                    skin.SourceChanged += onSkinChanged;
            }

            private void onSkinChanged()
            {
                displaysDirty = true;
                nextScan = 0;
            }

            public IReadOnlyList<ModIcon> Icons => icons;
            public void Toggle() => mod.SetEffectsEnabled(!mod.EffectsEnabled);

            protected override void Update()
            {
                base.Update();

                if (Time.Current >= nextScan)
                {
                    nextScan = Time.Current + scan_interval;
                    scan();
                }

                bool enabled = mod.EffectsEnabled;

                for (int i = 0; i < icons.Count; i++)
                {
                    var icon = icons[i];
                    var area = areas[i];

                    bool shown = icon.IsAlive && icon.IsPresent && icon.Parent != null;
                    area.Active = shown;

                    if (!shown)
                        continue;

                    var rect = icon.ScreenSpaceDrawQuad.AABBFloat;
                    Vector2 topLeft = ToLocalSpace(rect.TopLeft);
                    Vector2 bottomRight = ToLocalSpace(rect.BottomRight);

                    area.Position = topLeft;
                    area.Size = bottomRight - topLeft;

                    icon.Colour = enabled ? Color4.White : Color4.Gray;
                }
            }

            private void scan()
            {
                if (displaysDirty || displays.Count == 0 || !displaysAlive())
                {
                    displays.Clear();
                    displays.AddRange(hud.ChildrenOfType<ModDisplay>());
                    displaysDirty = hud.ChildrenOfType<SkinnableContainer>().Any(c => !c.ComponentsLoaded);
                }

                icons.Clear();

                for (int i = 0; i < displays.Count; i++)
                {
                    foreach (var icon in displays[i].ChildrenOfType<ModIcon>())
                    {
                        if (icon.Mod is OsuModMafham)
                            icons.Add(icon);
                    }
                }

                while (areas.Count < icons.Count)
                {
                    var area = new ClickArea(Toggle);
                    areas.Add(area);
                    AddInternal(area);
                }

                for (int i = icons.Count; i < areas.Count; i++)
                    areas[i].Active = false;
            }

            private bool displaysAlive()
            {
                for (int i = 0; i < displays.Count; i++)
                {
                    if (!displays[i].IsAlive || displays[i].Parent == null)
                        return false;
                }

                return true;
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);

                if (skin != null)
                    skin.SourceChanged -= onSkinChanged;
            }

            private partial class ClickArea : Drawable
            {
                private readonly Action onClick;
                public bool Active;

                public ClickArea(Action onClick)
                {
                    this.onClick = onClick;
                    AlwaysPresent = true;
                }

                public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => Active && base.ReceivePositionalInputAt(screenSpacePos);

                protected override bool OnClick(ClickEvent e)
                {
                    onClick();
                    return true;
                }
            }
        }

        public abstract partial class PictureBuffer : BufferedContainer, IBufferedDrawable
        {
            public static readonly BlendingParameters PremultipliedOver = new BlendingParameters
            {
                Source = BlendingType.One,
                Destination = BlendingType.OneMinusSrcAlpha,
                SourceAlpha = BlendingType.One,
                DestinationAlpha = BlendingType.OneMinusSrcAlpha,
                RGBEquation = BlendingEquation.Add,
                AlphaEquation = BlendingEquation.Add,
            };

            protected PictureBuffer()
                : base(pixelSnapping: true, cachedFrameBuffer: true)
            {
                RedrawOnScale = false;
                EffectBlending = PremultipliedOver;
            }

            DrawColourInfo? IBufferedDrawable.FrameBufferDrawColour
            {
                get
                {
                    var info = FrameBufferDrawColour!.Value;
                    return new DrawColourInfo(PremultiplyColour(info.Colour), info.Blending);
                }
            }

            public static ColourInfo PremultiplyColour(ColourInfo colour)
            {
                if (colour.HasSingleColour)
                    return ColourInfo.SingleColour(premultiply(colour.TopLeft));

                colour.TopLeft = premultiply(colour.TopLeft);
                colour.TopRight = premultiply(colour.TopRight);
                colour.BottomLeft = premultiply(colour.BottomLeft);
                colour.BottomRight = premultiply(colour.BottomRight);
                return colour;
            }

            private static SRGBColour premultiply(SRGBColour colour)
            {
                Color4 c = colour.SRGB;
                return new SRGBColour { SRGB = new Color4(c.R * c.A, c.G * c.A, c.B * c.A, c.A) };
            }
        }

        /// <summary>
        /// Draws a cached <see cref="Snapshot"/> (either an in-memory framebuffer or a disk-loaded texture) directly with
        /// premultiplied blending and premultiplied draw colour, avoiding a duplicate per-page framebuffer.
        /// </summary>
        private sealed partial class PremultipliedPictureView : Drawable, ITexturedShaderDrawable
        {
            private readonly Snapshot snapshot;

            public IShader TextureShader { get; private set; } = null!;

            public PremultipliedPictureView(Snapshot snapshot)
            {
                this.snapshot = snapshot;
                Blending = PictureBuffer.PremultipliedOver;
            }

            [BackgroundDependencyLoader]
            private void load(ShaderManager shaders)
            {
                TextureShader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, FragmentShaderDescriptor.TEXTURE);
            }

            protected override DrawNode CreateDrawNode() => new ViewDrawNode(this);

            private sealed class ViewDrawNode : TexturedShaderDrawNode
            {
                private new PremultipliedPictureView Source => (PremultipliedPictureView)base.Source;

                private IFrameBuffer? frameBuffer;
                private Texture? uploadedTexture;
                private Quad drawQuad;
                private ColourInfo premultipliedColour;

                public ViewDrawNode(PremultipliedPictureView source)
                    : base(source)
                {
                }

                public override void ApplyState()
                {
                    base.ApplyState();

                    frameBuffer = Source.snapshot.FrameBuffer;
                    uploadedTexture = Source.snapshot.UploadedTexture;
                    drawQuad = Source.ScreenSpaceDrawQuad;
                    premultipliedColour = PictureBuffer.PremultiplyColour(DrawColourInfo.Colour);
                }

                protected override void Draw(IRenderer renderer)
                {
                    base.Draw(renderer);

                    if (frameBuffer == null && uploadedTexture == null)
                        return;

                    BindTextureShader(renderer);

                    if (frameBuffer != null)
                        renderer.DrawFrameBuffer(frameBuffer, drawQuad, premultipliedColour);
                    else if (uploadedTexture != null)
                        renderer.DrawQuad(uploadedTexture, drawQuad, premultipliedColour);

                    UnbindTextureShader(renderer);
                }
            }
        }

        /// <summary>
        /// A copy of a page's picture as first drawn (or uploaded from <see cref="DiskCache"/>), kept for retries.
        /// </summary>
        public sealed partial class Snapshot : CompositeDrawable, IBufferedDrawable
        {
            public readonly RectangleI ScreenRect;
            public readonly bool ExtractPixels;

            private readonly BufferedDrawNodeSharedData? sharedData;
            private readonly bool waitsForDraw;
            private long updateVersion = 1;
            private IFrameBuffer? frameBuffer;
            private Texture? uploadedTexture;
            private SixLabors.ImageSharp.Image<Rgba32>? extractedImage;
            private int captureStarted;
            private int extractInFlight;
            private int disposed;
            private int sharedDataDisposed;
            private int drawn;

            [Resolved(CanBeNull = true)]
            private GameHost? drawHost { get; set; }

            public IFrameBuffer? FrameBuffer => Volatile.Read(ref frameBuffer);
            public Texture? UploadedTexture => Volatile.Read(ref uploadedTexture);

            public IShader TextureShader { get; private set; } = null!;
            public Color4 BackgroundColour => new Color4(0, 0, 0, 0);

            // Keep children drawing at full white/alpha into MainBuffer even while Snapshot itself is Alpha = 0.
            public override DrawColourInfo DrawColourInfo => new DrawColourInfo(Color4.White, Blending);
            DrawColourInfo? IBufferedDrawable.FrameBufferDrawColour => base.DrawColourInfo;
            public Vector2 FrameBufferScale => Vector2.One;

            /// <summary>
            /// Creates a GPU-captured snapshot of a rendered page.
            /// </summary>
            internal Snapshot(MafhamLayer.Page page, Drawable sourceView, bool waitsForDraw, bool extractPixels = false)
            {
                this.waitsForDraw = waitsForDraw;
                ExtractPixels = extractPixels;
                sharedData = new BufferedDrawNodeSharedData(pixelSnapping: true, clipToRootNode: false);

                ScreenRect = page.DrawnScreenRect ?? default;
                Position = page.Position;
                Size = page.Size;

                Alpha = 0;
                AlwaysPresent = true;

                InternalChild = sourceView;
            }

            /// <summary>
            /// Creates a snapshot backed directly by a texture uploaded from <see cref="DiskCache"/>.
            /// </summary>
            internal Snapshot(RectangleI screenRect, Texture uploadedTexture)
            {
                ScreenRect = screenRect;
                this.uploadedTexture = uploadedTexture;
                drawn = 1;
            }

            [BackgroundDependencyLoader]
            private void load(ShaderManager shaders)
            {
                TextureShader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, FragmentShaderDescriptor.TEXTURE);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                Invalidate(Invalidation.DrawNode);
            }

            public bool IsDrawn => !waitsForDraw || Volatile.Read(ref drawn) != 0;

            internal SixLabors.ImageSharp.Image<Rgba32>? TakeExtractedImage() => Interlocked.Exchange(ref extractedImage, null);

            internal void MarkPopulated(IRenderer renderer, IFrameBuffer buffer)
            {
                if (Interlocked.CompareExchange(ref captureStarted, 1, 0) != 0)
                    return;

                Volatile.Write(ref frameBuffer, buffer);

                if (!ExtractPixels)
                {
                    Volatile.Write(ref drawn, 1);
                    return;
                }

                // On deferred renderers (Veldrid: Vulkan, D3D11, Metal, Deferred OpenGL), DrawContents runs before the
                // current frame's CommandList is submitted. Defer ExtractFrameBufferData to the next draw frame via
                // DrawThread.Scheduler (matching osu.Framework's DrawableScreenshotter) so MainBuffer has rendered pixels.
                var host = drawHost;

                if (host != null)
                {
                    Interlocked.Increment(ref extractInFlight);

                    if (Volatile.Read(ref disposed) != 0)
                    {
                        if (Interlocked.Decrement(ref extractInFlight) == 0)
                            disposeSharedDataOnce();

                        Volatile.Write(ref drawn, 1);
                        return;
                    }

                    host.DrawThread.Scheduler.Add(() =>
                    {
                        try
                        {
                            if (Volatile.Read(ref disposed) == 0 && Volatile.Read(ref frameBuffer) == buffer)
                                extractFromBuffer(renderer, buffer);
                        }
                        finally
                        {
                            Volatile.Write(ref drawn, 1);

                            if (Interlocked.Decrement(ref extractInFlight) == 0 && Volatile.Read(ref disposed) != 0)
                                disposeSharedDataOnce();
                        }
                    });
                    return;
                }

                extractFromBuffer(renderer, buffer);
                Volatile.Write(ref drawn, 1);
            }

            private static Type? deferredInitRendererType;
            private static Type? deferredInitNativeTextureType;
            private static PropertyInfo? textureNativeTextureProp;
            private static PropertyInfo? deferredVeldridDeviceProp;
            private static MethodInfo? deferredExtractTextureMethod;
            private static MethodInfo? deferredGetResourceListMethod;
            private static FieldInfo? deferredResourceTextureField;

            private void extractFromBuffer(IRenderer renderer, IFrameBuffer buffer)
            {
                try
                {
                    var img = renderer.ExtractFrameBufferData(buffer) ?? tryExtractDeferredFrameBuffer(renderer, buffer);

                    if (img != null)
                    {
                        if (hasNonZeroAlpha(img))
                        {
                            Interlocked.Exchange(ref extractedImage, img)?.Dispose();

                            if (Volatile.Read(ref disposed) != 0)
                                Interlocked.Exchange(ref extractedImage, null)?.Dispose();
                        }
                        else
                        {
                            Logger.Log($"Mafham snapshot readback returned blank image ({img.Width}x{img.Height}, renderer={renderer.GetType().Name}).", LoggingTarget.Runtime, LogLevel.Verbose);
                            img.Dispose();
                        }
                    }
                    else
                    {
                        Logger.Log($"Mafham snapshot readback unsupported (returned null) for renderer={renderer.GetType().Name}.", LoggingTarget.Runtime, LogLevel.Verbose);
                    }
                }
                catch (Exception e)
                {
                    Logger.Log($"Mafham snapshot readback failed ({renderer.GetType().Name}): {e.Message}", LoggingTarget.Runtime, LogLevel.Important);
                }
            }

            /// <summary>
            /// osu.Framework's <c>DeferredRenderer</c> (used by Experimental OpenGL/Vulkan/D3D11/Metal) does not override
            /// <see cref="IRenderer.ExtractFrameBufferData"/>, so the base method returns null. Fall back to calling
            /// <c>VeldridDevice.ExtractTexture&lt;Rgba32&gt;</c> on the framebuffer's underlying Veldrid texture (same path as <c>VeldridRenderer</c>).
            /// </summary>
            private static SixLabors.ImageSharp.Image<Rgba32>? tryExtractDeferredFrameBuffer(IRenderer renderer, IFrameBuffer buffer)
            {
                textureNativeTextureProp ??= typeof(Texture).GetProperty("NativeTexture", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                object? nativeTexture = textureNativeTextureProp?.GetValue(buffer.Texture);

                if (nativeTexture == null)
                    return null;

                var rType = renderer.GetType();
                var nType = nativeTexture.GetType();

                if (deferredInitRendererType != rType || deferredInitNativeTextureType != nType)
                {
                    deferredVeldridDeviceProp = null;
                    deferredGetResourceListMethod = null;
                    deferredExtractTextureMethod = null;
                    deferredResourceTextureField = null;

                    var devProp = rType.GetProperty("VeldridDevice", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    var getRes = nType.GetMethod("GetResourceList", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                    if (devProp != null && getRes != null)
                    {
                        var extractOpen = devProp.PropertyType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                                                 .FirstOrDefault(m => m.Name == "ExtractTexture" && m.IsGenericMethodDefinition && m.GetParameters().Length == 2);

                        if (extractOpen != null)
                        {
                            deferredVeldridDeviceProp = devProp;
                            deferredGetResourceListMethod = getRes;
                            deferredExtractTextureMethod = extractOpen.MakeGenericMethod(typeof(Rgba32));
                        }
                    }

                    deferredInitRendererType = rType;
                    deferredInitNativeTextureType = nType;
                }

                if (deferredVeldridDeviceProp == null || deferredExtractTextureMethod == null || deferredGetResourceListMethod == null)
                    return null;

                object? device = deferredVeldridDeviceProp.GetValue(renderer);

                if (device == null || deferredGetResourceListMethod.Invoke(nativeTexture, null) is not IEnumerable list)
                    return null;

                object? firstRes = null;

                foreach (object? item in list)
                {
                    firstRes = item;
                    break;
                }

                if (firstRes == null)
                    return null;

                deferredResourceTextureField ??= firstRes.GetType().GetField("Texture", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                object? veldridTex = deferredResourceTextureField?.GetValue(firstRes);

                if (veldridTex == null)
                    return null;

                return deferredExtractTextureMethod.Invoke(device, new object[] { veldridTex, false }) as SixLabors.ImageSharp.Image<Rgba32>;
            }

            private void disposeSharedDataOnce()
            {
                if (Interlocked.Exchange(ref sharedDataDisposed, 1) == 0)
                    sharedData?.Dispose();
            }

            private static bool hasNonZeroAlpha(SixLabors.ImageSharp.Image<Rgba32> image)
            {
                bool found = false;

                image.ProcessPixelRows(accessor =>
                {
                    for (int y = 0; y < accessor.Height && !found; y++)
                    {
                        var row = accessor.GetRowSpan(y);

                        for (int x = 0; x < row.Length; x++)
                        {
                            if (row[x].A > 0)
                            {
                                found = true;
                                break;
                            }
                        }
                    }
                });

                return found;
            }

            public void ReleaseSource()
            {
                AlwaysPresent = false;
                ClearInternal();
            }

            protected override DrawNode CreateDrawNode()
                => sharedData != null ? new SnapshotDrawNode(this, base.CreateDrawNode(), sharedData) : base.CreateDrawNode();

            protected override void Dispose(bool isDisposing)
            {
                Interlocked.Exchange(ref disposed, 1);
                base.Dispose(isDisposing);
                Volatile.Write(ref frameBuffer, null);
                Interlocked.Exchange(ref uploadedTexture, null)?.Dispose();
                Interlocked.Exchange(ref extractedImage, null)?.Dispose();

                if (Volatile.Read(ref extractInFlight) == 0)
                    disposeSharedDataOnce();
            }

            private sealed class SnapshotDrawNode : BufferedDrawNode, ICompositeDrawNode
            {
                private new Snapshot Source => (Snapshot)base.Source;
                private long version;

                public List<DrawNode>? Children
                {
                    get => ((ICompositeDrawNode)Child).Children;
                    set => ((ICompositeDrawNode)Child).Children = value;
                }

                public bool AddChildDrawNodes => RequiresRedraw;

                public SnapshotDrawNode(Snapshot source, DrawNode child, BufferedDrawNodeSharedData sharedData)
                    : base(source, child, sharedData)
                {
                }

                public override void ApplyState()
                {
                    base.ApplyState();
                    version = Source.updateVersion;
                }

                protected override long GetDrawVersion() => version;

                protected override void DrawContents(IRenderer renderer)
                {
                    if (SharedData.MainBuffer != null)
                        Source.MarkPopulated(renderer, SharedData.MainBuffer);
                }
            }
        }

        /// <summary>
        /// Persistent compressed disk cache for Mafham page pictures inside <c>&lt;osu data&gt;/patchsu-osu/mafham-cache/</c>.
        /// </summary>
        public static class DiskCache
        {
            private const string cache_subpath = @"patchsu-osu/mafham-cache";
            private const string file_extension = @".mhc";
            private const uint magic = 0x434D484D; // "MHMC"
            private const int format_version = 2;
            private const int render_version = 3;
            private const int digest_length = 16;
            private const int header_length = 12 + digest_length;
            private const long max_cache_bytes = 512L * 1024 * 1024;
            private const int max_resolutions_per_map = 2;

            private static readonly object io_gate = new object();

            internal static Storage? TestStorageOverride;

            private static Storage? getCacheStorage()
            {
                Storage? root = TestStorageOverride ?? OsuGameBase.PatchsuDependencies?.Get<Storage>();
                return root?.GetStorageForDirectory(cache_subpath);
            }

            public static bool IsAvailable => (TestStorageOverride ?? OsuGameBase.PatchsuDependencies?.Get<Storage>()) != null;

            public static string ShortHash(string value, int bytes = 12)
            {
                byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
                return Convert.ToHexString(hash, 0, Math.Min(bytes, hash.Length)).ToLowerInvariant();
            }

            public static byte[] ComputeDigest(string value)
            {
                byte[] full = SHA256.HashData(Encoding.UTF8.GetBytes(value));
                byte[] digest = new byte[digest_length];
                Buffer.BlockCopy(full, 0, digest, 0, digest_length);
                return digest;
            }

            public static bool HasAnyForPlay(string playKey)
            {
                try
                {
                    var storage = getCacheStorage();

                    if (storage == null)
                        return false;

                    string dir = storage.GetFullPath(string.Empty);

                    if (!Directory.Exists(dir))
                        return false;

                    string prefix = ShortHash(playKey) + "_";

                    foreach (string _ in Directory.EnumerateFiles(dir, prefix + "*" + file_extension))
                        return true;

                    return false;
                }
                catch
                {
                    return false;
                }
            }

            /// <summary>
            /// Quick 28-byte header check used by <see cref="ApplyToGameplayStartTime"/> to shorten the lead-in when a cached file
            /// matches this play, visual digest, and playfield pixel size.
            /// </summary>
            public static bool HasCache(string playKey, byte[] expectedDigest, string sizeTag)
            {
                try
                {
                    if (expectedDigest.Length != digest_length)
                        return false;

                    var storage = getCacheStorage();

                    if (storage == null)
                        return false;

                    string dir = storage.GetFullPath(string.Empty);

                    if (!Directory.Exists(dir))
                        return false;

                    string path = Path.Combine(dir, $"{ShortHash(playKey)}_{sizeTag}{file_extension}");

                    if (!File.Exists(path))
                        return false;

                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, header_length);
                    Span<byte> header = stackalloc byte[header_length];

                    if (fs.Read(header) < header_length)
                        return false;

                    uint fileMagic = BitConverter.ToUInt32(header.Slice(0, 4));
                    int fmtVer = BitConverter.ToInt32(header.Slice(4, 4));
                    int rndVer = BitConverter.ToInt32(header.Slice(8, 4));

                    return fileMagic == magic
                           && fmtVer == format_version
                           && rndVer == render_version
                           && header.Slice(12, digest_length).SequenceEqual(expectedDigest);
                }
                catch
                {
                    return false;
                }
            }

            /// <summary>
            /// Attempts to load and decompress all cached pages matching <paramref name="expectedDigest"/>, <paramref name="sizeTag"/>, and <paramref name="expectedPageSizes"/>.
            /// Digest mismatches return null without deleting (the next save overwrites in place); corrupt or incompatible files are removed.
            /// </summary>
            public static List<PageData>? TryLoad(string playKey, byte[] expectedDigest, string sizeTag, IReadOnlyList<int> expectedPageSizes)
            {
                try
                {
                    if (expectedDigest.Length != digest_length)
                        return null;

                    var storage = getCacheStorage();

                    if (storage == null)
                        return null;

                    string dir = storage.GetFullPath(string.Empty);

                    if (!Directory.Exists(dir))
                        return null;

                    string path = Path.Combine(dir, $"{ShortHash(playKey)}_{sizeTag}{file_extension}");

                    if (!File.Exists(path))
                        return null;

                    var loaded = tryReadFile(path, expectedDigest, expectedPageSizes);

                    if (loaded != null)
                    {
                        try { File.SetLastWriteTimeUtc(path, DateTime.UtcNow); }
                        catch { }
                    }

                    return loaded;
                }
                catch
                {
                    return null;
                }
            }

            private static List<PageData>? tryReadFile(string path, byte[] expectedDigest, IReadOnlyList<int> expectedPageSizes)
            {
                List<PageData>? result = null;

                try
                {
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
                    using var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false);

                    if (br.ReadUInt32() != magic)
                    {
                        tryDelete(path);
                        return null;
                    }

                    int fmtVer = br.ReadInt32();
                    int rndVer = br.ReadInt32();

                    if (fmtVer != format_version || rndVer != render_version)
                    {
                        tryDelete(path);
                        return null;
                    }

                    byte[] storedDigest = br.ReadBytes(digest_length);

                    if (storedDigest.Length != digest_length)
                    {
                        tryDelete(path);
                        return null;
                    }

                    if (!storedDigest.AsSpan().SequenceEqual(expectedDigest))
                        return null;

                    int pageCount = br.ReadInt32();

                    if (pageCount != expectedPageSizes.Count || pageCount <= 0)
                    {
                        tryDelete(path);
                        return null;
                    }

                    result = new List<PageData>(pageCount);

                    for (int i = 0; i < pageCount; i++)
                    {
                        int objCount = br.ReadInt32();
                        int x = br.ReadInt32();
                        int y = br.ReadInt32();
                        int rectW = br.ReadInt32();
                        int rectH = br.ReadInt32();
                        int w = br.ReadInt32();
                        int h = br.ReadInt32();
                        int compLen = br.ReadInt32();

                        if (objCount != expectedPageSizes[i] || rectW <= 0 || rectH <= 0 || w <= 0 || h <= 0 || w > 16384 || h > 16384 || compLen <= 0 || compLen > 256 * 1024 * 1024)
                        {
                            disposeList(result);
                            tryDelete(path);
                            return null;
                        }

                        byte[] compressed = ArrayPool<byte>.Shared.Rent(compLen);
                        var img = new SixLabors.ImageSharp.Image<Rgba32>(w, h);

                        try
                        {
                            br.BaseStream.ReadExactly(compressed.AsSpan(0, compLen));

                            using var ms = new MemoryStream(compressed, 0, compLen, writable: false);
                            using var zlib = new ZLibStream(ms, CompressionMode.Decompress);

                            img.ProcessPixelRows(accessor =>
                            {
                                for (int rowY = 0; rowY < accessor.Height; rowY++)
                                    zlib.ReadExactly(MemoryMarshal.AsBytes(accessor.GetRowSpan(rowY)));
                            });
                        }
                        catch
                        {
                            img.Dispose();
                            throw;
                        }
                        finally
                        {
                            ArrayPool<byte>.Shared.Return(compressed);
                        }

                        result.Add(new PageData(objCount, new RectangleI(x, y, rectW, rectH), img));
                    }

                    return result;
                }
                catch
                {
                    disposeList(result);
                    tryDelete(path);
                    return null;
                }
            }

            /// <summary>
            /// Compresses and writes the page images asynchronously on a background thread using atomic rename and LRU eviction.
            /// Takes ownership of all <see cref="PageData.Image"/> instances and disposes them.
            /// </summary>
            public static void SaveAsync(string playKey, byte[] digest, string sizeTag, List<PageData> pages)
            {
                var storage = getCacheStorage();

                if (storage == null || pages.Count == 0 || digest.Length != digest_length)
                {
                    disposeList(pages);
                    return;
                }

                Task.Run(() =>
                {
                    try
                    {
                        SaveSync(storage, playKey, digest, sizeTag, pages);
                    }
                    catch (Exception e)
                    {
                        Logger.Log($"Mafham disk cache write failed: {e.Message}", LoggingTarget.Runtime, LogLevel.Important);
                    }
                    finally
                    {
                        disposeList(pages);
                    }
                });
            }

            internal static void SaveSync(Storage storage, string playKey, byte[] digest, string sizeTag, List<PageData> pages)
            {
                if (digest.Length != digest_length)
                    throw new ArgumentException($"Digest must be {digest_length} bytes.", nameof(digest));

                string dir = storage.GetFullPath(string.Empty, createIfNotExisting: true);
                string playHash = ShortHash(playKey);

                string finalName = $"{playHash}_{sizeTag}{file_extension}";
                string finalPath = Path.Combine(dir, finalName);
                string tmpPath = Path.Combine(dir, $"{finalName}.{Guid.NewGuid():N}.tmp");

                try
                {
                    using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                    using (var bw = new BinaryWriter(fs, Encoding.UTF8, leaveOpen: false))
                    {
                        bw.Write(magic);
                        bw.Write(format_version);
                        bw.Write(render_version);
                        bw.Write(digest);
                        bw.Write(pages.Count);

                        for (int i = 0; i < pages.Count; i++)
                        {
                            var p = pages[i];
                            int w = p.Image.Width;
                            int h = p.Image.Height;

                            bw.Write(p.ObjectCount);
                            bw.Write(p.ScreenRect.X);
                            bw.Write(p.ScreenRect.Y);
                            bw.Write(p.ScreenRect.Width);
                            bw.Write(p.ScreenRect.Height);
                            bw.Write(w);
                            bw.Write(h);
                            bw.Flush();

                            long compLenPos = fs.Position;
                            bw.Write(0);
                            bw.Flush();

                            long dataStart = fs.Position;

                            using (var zlib = new ZLibStream(fs, CompressionLevel.Fastest, leaveOpen: true))
                            {
                                p.Image.ProcessPixelRows(accessor =>
                                {
                                    for (int rowY = 0; rowY < accessor.Height; rowY++)
                                        zlib.Write(MemoryMarshal.AsBytes(accessor.GetRowSpan(rowY)));
                                });
                            }

                            p.Image.Dispose();
                            p.Image = null!;

                            long dataEnd = fs.Position;
                            int compLen = (int)(dataEnd - dataStart);

                            fs.Position = compLenPos;
                            bw.Write(compLen);
                            bw.Flush();
                            fs.Position = dataEnd;
                        }
                    }

                    lock (io_gate)
                    {
                        File.Move(tmpPath, finalPath, overwrite: true);
                        enforceBudgets(dir, playHash);
                    }
                }
                catch
                {
                    tryDelete(tmpPath);
                    throw;
                }
            }

            private static void enforceBudgets(string dir, string currentPlayHash)
            {
                try
                {
                    // Clean stale temp files.
                    var staleCutoff = DateTime.UtcNow.AddMinutes(-5);

                    foreach (string tmp in Directory.EnumerateFiles(dir, "*.tmp"))
                    {
                        if (File.GetLastWriteTimeUtc(tmp) < staleCutoff)
                            tryDelete(tmp);
                    }

                    // Keep at most max_resolutions_per_map files for this beatmap across playfield sizes.
                    var sameMap = new DirectoryInfo(dir).GetFiles($"{currentPlayHash}_*{file_extension}")
                                                        .OrderByDescending(f => f.LastWriteTimeUtc)
                                                        .ToList();

                    for (int i = max_resolutions_per_map; i < sameMap.Count; i++)
                        tryDelete(sameMap[i].FullName);

                    // Enforce global 512 MB LRU budget.
                    var allFiles = new DirectoryInfo(dir).GetFiles("*" + file_extension)
                                                         .OrderByDescending(f => f.LastWriteTimeUtc)
                                                         .ToList();

                    long totalBytes = 0;

                    for (int i = 0; i < allFiles.Count; i++)
                    {
                        totalBytes += allFiles[i].Length;

                        if (totalBytes > max_cache_bytes && i > 0)
                            tryDelete(allFiles[i].FullName);
                    }
                }
                catch
                {
                }
            }

            private static void disposeList(List<PageData>? list)
            {
                if (list == null)
                    return;

                for (int i = 0; i < list.Count; i++)
                    list[i].Image?.Dispose();
            }

            private static void tryDelete(string path)
            {
                try { File.Delete(path); }
                catch { }
            }

            public sealed class PageData
            {
                public readonly int ObjectCount;
                public readonly RectangleI ScreenRect;
                public SixLabors.ImageSharp.Image<Rgba32> Image;

                public PageData(int objectCount, RectangleI screenRect, SixLabors.ImageSharp.Image<Rgba32> image)
                {
                    ObjectCount = objectCount;
                    ScreenRect = screenRect;
                    Image = image;
                }
            }
        }

        public sealed class PictureCache
        {
            private const int max_entries = 16;

            private static readonly object gate = new object();
            private static readonly List<PictureCache> entries = new List<PictureCache>();

            public static PictureCache? Current
            {
                get
                {
                    lock (gate)
                        return entries.Count > 0 ? entries[^1] : null;
                }
            }

            public readonly string Key;
            public readonly string PlayKey;
            public readonly IReadOnlyList<Snapshot> Snapshots;
            public readonly IReadOnlyList<int> PageSizes;

            private readonly string beatmapPrefix;
            private int users;
            private bool retired;

            public PictureCache(string key, string playKey, IReadOnlyList<Snapshot> snapshots, IReadOnlyList<int> pageSizes)
            {
                Key = key;
                PlayKey = playKey;
                Snapshots = snapshots;
                PageSizes = pageSizes;
                int sep = playKey.IndexOf('|');
                beatmapPrefix = sep >= 0 ? playKey[..sep] : playKey;
            }

            public static bool HasPlay(string playKey)
            {
                lock (gate)
                {
                    for (int i = entries.Count - 1; i >= 0; i--)
                    {
                        if (entries[i].PlayKey == playKey)
                            return true;
                    }

                    return false;
                }
            }

            public static bool HasKey(string key)
            {
                lock (gate)
                {
                    for (int i = entries.Count - 1; i >= 0; i--)
                    {
                        if (entries[i].Key == key)
                            return true;
                    }

                    return false;
                }
            }

            public static PictureCache? Acquire(string key, string playKey, IReadOnlyList<int> pageSizes)
            {
                lock (gate)
                {
                    for (int i = entries.Count - 1; i >= 0; i--)
                    {
                        var entry = entries[i];

                        if (entry.Key != key || entry.PlayKey != playKey || !entry.PageSizes.SequenceEqual(pageSizes))
                            continue;

                        entry.users++;
                        return entry;
                    }

                    return null;
                }
            }

            public void Release()
            {
                lock (gate)
                {
                    users--;

                    if (retired && users == 0)
                        dispose();
                }
            }

            public static void Store(PictureCache cache)
            {
                lock (gate)
                {
                    for (int i = entries.Count - 1; i >= 0; i--)
                    {
                        var existing = entries[i];

                        if (existing.beatmapPrefix != cache.beatmapPrefix || existing.Key == cache.Key)
                        {
                            retire(existing);
                            entries.RemoveAt(i);
                        }
                    }

                    while (entries.Count >= max_entries)
                    {
                        retire(entries[0]);
                        entries.RemoveAt(0);
                    }

                    entries.Add(cache);
                }
            }

            public static void Clear()
            {
                lock (gate)
                {
                    for (int i = 0; i < entries.Count; i++)
                        retire(entries[i]);

                    entries.Clear();
                }
            }

            public static void ClearIfSame(PictureCache cache)
            {
                lock (gate)
                {
                    int idx = entries.IndexOf(cache);
                    if (idx < 0)
                        return;

                    retire(cache);
                    entries.RemoveAt(idx);
                }
            }

            private static void retire(PictureCache cache)
            {
                cache.retired = true;

                if (cache.users == 0)
                    cache.dispose();
            }

            private void dispose()
            {
                foreach (var snapshot in Snapshots)
                    snapshot.Dispose();
            }
        }

        public partial class DrawProbe : Drawable
        {
            public long Version { get; private set; }
            private long drawnVersion;
            public long DrawnVersion => Interlocked.Read(ref drawnVersion);

            public DrawProbe()
            {
                Size = Vector2.One;
            }

            public void Request()
            {
                Version++;
                Invalidate(Invalidation.DrawNode);
            }

            protected override DrawNode CreateDrawNode() => new ProbeDrawNode(this);

            private class ProbeDrawNode : DrawNode
            {
                private new DrawProbe Source => (DrawProbe)base.Source;
                private long version;

                public ProbeDrawNode(DrawProbe source)
                    : base(source)
                {
                }

                public override void ApplyState()
                {
                    base.ApplyState();
                    version = Source.Version;
                }

                protected override void Draw(IRenderer renderer)
                {
                    base.Draw(renderer);

                    long current;

                    do
                    {
                        current = Interlocked.Read(ref Source.drawnVersion);

                        if (current >= version)
                            return;
                    } while (Interlocked.CompareExchange(ref Source.drawnVersion, version, current) != current);
                }
            }
        }

        public partial class FrozenObject : Container
        {
            public OsuHitObject HitObject { get; private set; }
            public bool IsSlider { get; }

            private readonly DrawableOsuHitObject drawable;
            private readonly ManualClock manualClock;
            private readonly IApplicableToDrawableHitObject[] mods;
            private readonly List<DrawableHitObject> nestedRecycleBuffer = new List<DrawableHitObject>();

            private bool modsApplied;
            private OsuHitObject? pendingReapplyObject;
            private double pendingFrozenTime;

            public static bool CanCopy(HitObject hitObject) => hitObject.GetType() == typeof(HitCircle) || hitObject.GetType() == typeof(Slider);

            public static bool CanCopy(DrawableHitObject drawable) => drawable.GetType() == typeof(DrawableHitCircle) || drawable.GetType() == typeof(DrawableSlider);

            public FrozenObject(OsuHitObject hitObject, double liveTime, double appearTime, IApplicableToDrawableHitObject[] mods)
            {
                HitObject = hitObject;
                IsSlider = hitObject is Slider;
                this.mods = mods;

                drawable = hitObject is Slider slider ? new DrawableSlider(slider) : new DrawableHitCircle((HitCircle)hitObject);

                RelativeSizeAxes = Axes.Both;
                Depth = (float)hitObject.StartTime;

                double frozenTime = Math.Max(liveTime, Math.Min(appearTime + 600, hitObject.StartTime - 1));
                manualClock = new ManualClock { CurrentTime = frozenTime, IsRunning = false };
                Clock = new FramedClock(manualClock);

                applyMods(drawable);
                Child = drawable;
            }

            internal void PrepareReapply(OsuHitObject hitObject, double liveTime, double appearTime)
            {
                HitObject = hitObject;
                Depth = (float)hitObject.StartTime;
                pendingReapplyObject = hitObject;
                pendingFrozenTime = Math.Max(liveTime, Math.Min(appearTime + 600, hitObject.StartTime - 1));
                modsApplied = false;
            }

            internal void ClearPendingForPool()
            {
                pendingReapplyObject = null;
            }

            public bool IsWarm => modsApplied && pendingReapplyObject == null;
            internal bool Disposed => IsDisposed;

            public void Warm()
            {
                if (pendingReapplyObject != null)
                {
                    var target = pendingReapplyObject;
                    pendingReapplyObject = null;

                    nestedRecycleBuffer.Clear();

                    foreach (var n in drawable.NestedHitObjects)
                        nestedRecycleBuffer.Add(n);

                    manualClock.CurrentTime = pendingFrozenTime;
                    ((FramedClock)Clock).ProcessFrame();
                    drawable.Apply(target);

                    for (int i = 0; i < nestedRecycleBuffer.Count; i++)
                        nestedRecycleBuffer[i].Dispose();

                    nestedRecycleBuffer.Clear();
                }

                if (!modsApplied)
                    UpdateSubTree();
            }

            private void applyMods(DrawableHitObject d)
            {
                ApplyToFrozenCopy(d);

                for (int i = 0; i < mods.Length; i++)
                    mods[i].ApplyToDrawableHitObject(d);
            }

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                if (modsApplied)
                    return;

                modsApplied = true;

                foreach (var nested in drawable.NestedHitObjects)
                {
                    applyMods(nested);
                    nested.RefreshStateTransforms();
                }

                drawable.RefreshStateTransforms();
            }

            public static RectangleF ComputeBounds(OsuHitObject hitObject, List<Vector2>? pathBuffer = null)
            {
                float radius = (float)(OsuHitObject.OBJECT_RADIUS * hitObject.Scale * 1.6);
                Vector2 min = hitObject.StackedPosition;
                Vector2 max = hitObject.StackedPosition;

                if (hitObject is Slider slider)
                {
                    pathBuffer ??= new List<Vector2>();
                    pathBuffer.Clear();
                    slider.Path.GetPathToProgress(pathBuffer, 0, 1);

                    for (int i = 0; i < pathBuffer.Count; i++)
                    {
                        Vector2 p = slider.StackedPosition + pathBuffer[i];
                        min = Vector2.ComponentMin(min, p);
                        max = Vector2.ComponentMax(max, p);
                    }
                }

                return new RectangleF(min.X - radius, min.Y - radius, max.X - min.X + radius * 2, max.Y - min.Y + radius * 2);
            }
        }
    }
}
