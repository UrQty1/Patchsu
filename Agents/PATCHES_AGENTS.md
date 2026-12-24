# Patches

Every patch is made against osu!lazer `2026.1223.1-lazer` at commit [`fbbb469a0f`](https://github.com/ppy/osu/commit/fbbb469a0f91864804a1bd2b1f39a03b020a8add)
(the `Patchsu/osu-lazer` submodule) and is applied in file-name order. Every patch is a folder in
[`Patchsu/patches/`](Patchsu/patches/) (since v1.5, 2026-12-09):

- `files/`: new files (C#, assets) as plain files, copied over the osu! source as-is (~83% of Patchsu code).
- `edits.patch`: `git diff --binary` of existing upstream / earlier-patch files only (~17%), applied with `git apply` after `files/` is copied.
- `tests/`: that patch's unit / visual tests, never applied to game builds. Cross-patch / performance tests are in `Patchsu/tests/opt-tests/`.

Each `edits.patch` starts with a plain-text description (0003 and 0004 have none), which is the most detailed and up-to-date explanation of that patch (yet to be checked how readable it is for humans).
`Patchsu/tools/patchdev.py` applies, opens, saves, tests and verifies patches (see [AGENTS.md](../AGENTS.md)).

The machine-readable source of names, dependencies and presets is
[`Patchsu/patches/patches.meta.json`](Patchsu/patches/patches.meta.json). Patchsu-CLI and the release manifest are generated from it.

## Dependencies and presets

Numbering: **0001–0499** are Patchsu's own patches, **0500–0999** port mods from other clients (Ritsu, McOsu),
**1000+** connect to custom servers (hidden from the patch list, only with the "Custom server" preset).

| Patch | Name | Needs | Notes |
|---|---|---|---|
| 0001 | Offline fix | – | **required**, every other patch builds on it |
| 0001a | Patchsu hooks | 0001 | shared Patchsu settings, menu colours and mod/variant plumbing |
| 0002 | Local profiles | 0001a | big, slower build |
| 0002b | P2P multiplayer | 0002 | very early test: LAN lobby by code, no gameplay yet |
| 0003 | Interface adjustments | 0001a | |
| 0003b | Search adjustments | 0001a | `scorewithmod=` (play mods) and `playdate=` (play date) search keywords |
| 0004 | Pause PP penalty | 0002 | Taken from Ritsu client |
| 0005 | Replay toggles | 0001a | Applies to plain osu!lazer as well |
| 0006 | PP simulation | 0001a | |
| 0007 | PP aware carousel | 0001a | |
| 0008 | Mod compatability | 0001a | |
| 0009 | No Fail disable | 0002 | |
| 0010 | Collection folders | 0001a | |
| 0011 | Practice mode | 0001a | osu!std section looping, live preview, map creation on based setting with .osz, isolated Practice scores with custom score system |
| 0012 | Map gimmicks | 0001a | osu!std editor sections forcing HD/HR/FL and custom HP / fail rules, DeltaLazer `.osu` format |
| 0013 | Extended difficulty | 0001a | linear difficulty ceilings past 10/11 in Difficulty Adjust, editor, `[PatchsuDifficulty]` maps, with HR/SR safety clamps |
| 0500 | Ritsu mods | 0001a | mods ported from Ritsu custom client |
| 0501 | Random V2 | 0001a | standalone RandomV2 mod (`0.7x` multiplier), Modosu-derived parts are GPL-3.0 |
| 0502 | McOsu mods | 0001a | osu! ruleset only |

In mod select, the mods added by 0500, 0501 and 0502 come after osu!'s own mods in each column (in patch order),
except RandomV2, which sits right under Random.

| Preset | Patches (0001 is always included) | Builds |
|---|---|---|
| Vanilla+ | 0001a, 0003, 0003b, 0005, 0006, 0007, 0010 | Patchsu |
| Patchsu | every patch | Patchsu |

Patches that have settings put them in **Settings → Patchsu → "Patch N. …"**, one subsection per patch (the tab comes with 0001a, so it works without 0002).
Every setting (UI state like reversed sorts too) is saved in **`<osu data>/patchsu-osu/PatchsuSettings.json`**, owned by 0001a:
one section per patch, only values that differ from the default. Nothing goes into game.ini / `OsuSetting` or a patch's own file.

## 0001 · Offline fix

Cuts online access and applies Patchsu branding.

- Only read-only requests reach osu! servers (an allow-list inside `APIRequest`): logging in, beatmaps (lookup / search /
  download), beatmap tags, comments, leaderboards, player profiles and replay downloads. Everything else fails before it touches the network. Results V2 `RateBeatmapPanel` routes blocked rating requests through the offline-disabled state so its loading layer never spins indefinitely.
- No score submission, no chat / notifications / spectator / multiplayer / presence connections, no crash reports, no update
  checks, no account creation.
- News, changelog, wiki, rankings, chat and social buttons and multiplayer / playlists / daily challenge are removed from the menus.
- Branding: `GAME_NAME` is `"Patchsu"` (data folder stays `osu`), `IntroTriangles` shows `"welcome to patchsu!"` with `Textures/Patchsu/intro-logo.png`, and `OsuLogo` uses `Textures/Patchsu/menu-logo.png` with a blue-to-purple gradient (`PatchsuBrand` + `osu.Game/Directory.Build.targets`).

## 0001a · Patchsu hooks

Shared hooks, settings storage, colours and mod plumbing that the feature and mod patches build on:

- Code layout: `osu.Game/Patchsu/` (namespace `osu.Game.Patchsu`) holds the shared hooks and the settings of patches that don't need 0002;
  `osu.Game/LocalProfiles/` (`osu.Game.LocalProfiles`) holds 0002 and what 0004 / 0009 add to it. (Both were `osu.Game.LocalPriority` before 2026-12-09.)
  Bulk 0001a hook logic lives in separate `files/` C# files (`*.Patchsu.cs` partials for `BeatmapDifficultyCache`, `SettingSourceExtensions`, `OsuSliderBar`,
  `ModCustomisationPanel`, `SettingsItem`, `SkinComponentToolbox`, `SkinEditor`, `ScoreProcessor`, `BeatmapMetadataDisplay`, `Player`, `PlayerLoader`,
  `BeatmapAttributeText`, `ModUtils`, plus standalone `ModSettingBindableBinder` and `PatchsuBuild`) so `edits.patch` stays minimal. `0002` patches `ModCustomisationPanel.Patchsu.cs` directly.
- `PatchsuSection` + `PatchSettingsSubsection` (`Patchsu/PatchSettings.cs`) & `PatchsuSettings` (`Patchsu/PatchsuSettings.cs`): Settings → "Patchsu" tab and `patchsu-osu/PatchsuSettings.json`.
  `PatchsuSettings.Current.GetBindable(section, key, default, oldGameIniKey)` / `BindWith(…)` for single values (shared
  bindables, written 250 ms after a change and on exit), `Get` / `Set` for whole objects. Loaded in `OsuGameBase.SetHost`
  before game.ini; on the first start it renames `osu-local/` to `patchsu-osu/` and remembers game.ini's lines so settings
  that used to be there are taken over (osu! drops the unknown lines from game.ini on its next save).
  Sections: `LocalProfiles` (0002 + 0004's pause penalty inside its options), `Interface` (0003's reversed sorts),
  `PPAwareCarousel` (0007), `ModCompatibility` (0008), `NoFail` (0009).
- Seasonal intro (`IntroChristmas`): `IntroChristmas` shows `"welcome to patchsu!"`, `"happy practicing!"`, `"you are here forever!"`, `"merry osumas!"` and uses `Textures/Patchsu/intro-logo.png` in `IntroChristmas.LazerLogo` (behind the red/green triangles). `RevertSeasonalIntro` / `PatchsuHooksSettings` was dropped in the `2026.1223.1-lazer` port because upstream added its own festive-theming toggle (`#39387`).
- Settings footer (`SettingsFooter`): reads `patchsu-build.json` (written by Patchsu-CLI next to the game binary,
  `AppContext.BaseDirectory`) once when settings load. With it: "Patchsu V<cliVersion>" and "osu! <osuBase> · <osuCommit[..10]>"
  (LMB opens `osuTree` on GitHub, RMB copies the line). Without it (`build-patchsu.sh`, dev builds): vanilla name + version line.
  `osuBase` in `patches.meta.json` is the release number (`2026.1223.1` for `2026.1223.1-lazer`). Append `+N` only for commits after the tag.
  **Update it whenever `osuCommit` changes.**
- Shared menu colour: `MenuItemType.Positive` → `OsuColour.Green1` in `DrawableOsuMenuItem`, for items that undo a destructive one (0002's
  "Include ... in PP again"). 0003's `External` is added after it, so 0003's hunks have `Positive` as context.
- Symmetric mod compatibility (`ModUtils`, `IncompatibilityDisplayingTooltip`, `ModPresetPanel`, `DifficultyCalculator`):
  - `ModUtils.CheckCompatibleSet` flags both sides of any `IncompatibleMods` conflict (avoiding duplicate entries in `invalidMods`) so `UserModSelectOverlay`, `SoloSongSelect`, `SkinEditorOverlay`, etc. drop one-way conflicting mods regardless of selection order; `ModUtils.AreIncompatible(first, second)` checks both directions.
  - `ModPresetPanel.Select` and `DifficultyCalculator.CreateDifficultyAdjustmentModCombinations` use `ModUtils.AreIncompatible`.
  - `IncompatibilityDisplayingTooltip.UpdateDisplay` uses `ModUtils.AreIncompatible` (so hovering vanilla mods like `Hidden` shows conflicting patch mods like `Mafham`) and hides unplayable placeholder system mods (`candidate.HasImplementation && (candidate.Type != ModType.System || candidate.UserPlayable)`, hiding `PMR`, `ECH`, `SWG`, `SV2` while keeping `TD`, `AT`, `CN`).
- Shared mod/beatmap plumbing: reflection-discovered `IPatchsuOsuModProvider` (`osu.Game.Rulesets.Osu/Patchsu/IPatchsuOsuModProvider.cs`, cached once via `GetExportedTypes()`, supports `Order`, `GetModsFor`, and `GetModsInsertedAfter` including `MultiMod` anchors) wired into `OsuRuleset.GetModsFor` so mod patches (`0011`, `0500`, `0501`, `0502`) register mods from `files/` without editing `OsuRuleset.cs`; `SettingSourceAttribute.HideInSettings`; `IBeatmapVariant` / `BeatmapConverter` detaching / `IApplicableToDifficulty.InApplicationOrder` (also used in `Ruleset.GetAdjustedDisplayDifficulty`); `OsuHitObject.IsDecoy` (skipped by `OsuDifficultyCalculator`, `OsuAutoGenerator`, `LegacyHitPolicy`, `StartTimeOrderedHitPolicy`) and `Judgement.IsValidResult` (used by `DrawableHitObject.ApplyResult`, allowing decoy judgements to accept `HitResult.Miss` alongside `IgnoreHit`/`IgnoreMiss` without cross-patch coupling between `0012` and `0500`).
- Shared icons, embedded resources, and game startup hooks: `OsuGameBase` registers `DllResourceStore(typeof(OsuGameBase).Assembly)` once, exposes a thread-safe nested-game stack for `PatchsuDependencies` / `PatchsuCanvasSize`, and runs `IPatchsuGameModule` hooks (`osu.Game/Patchsu/IPatchsuGameModule.cs`, sharing one `PatchsuAssemblyDiscovery` `GetExportedTypes()` scan of `osu.Game` with `PatchsuSection`, used by `0008`). `osu.Game/osu.Game.csproj` embeds `Textures\**\*.png` (excluding `0001`'s `Textures\Patchsu\*.png`). `OsuIcon` is `partial` with `OsuIcon.FromTexture(string path)` (cached via nested `CustomIconCache`, path-normalized, resolved by `OsuIconStore.Get`) so `0003`, `0011`, `0500`, `0501`, `0502` define icons in `files/osu.Game/Graphics/OsuIcon.*.cs`.
- `IAppliesAfterMods` (`osu.Game/Rulesets/Mods/IAppliesAfterMods.cs`): `WorkingBeatmap.GetPlayableBeatmap` runs the
  `IApplicableAfterBeatmapConversion` and `IApplicableToBeatmap` loops through `IAppliesAfterMods.InApplicationOrder<T>`. A mod with
  `AppliesAfter(other) == true` is moved right after the last such mod; selections without such a pair keep their selection order (no
  allocation then), so existing replays of already allowed combinations are unchanged. Also defines `IAppliesBeforeMods` to stably move
  a mod (e.g. Practice) to the front before `IAppliesAfterMods` runs.
- `INoPerformanceMod` / `NoPerformanceMods` (`osu.Game/Rulesets/Mods/INoPerformanceMod.cs`): marks mods excluded from PP totals, local
  profiles, PP simulation, PP carousel sorting, leaderboard mod filter, gameplay leaderboard, and personal bests. `OsuGameBase` registers
  acronyms from `instance.GetModsFor(type)`, and `"PR"` is pre-seeded so shared
  Realm databases exclude Practice scores even in builds without `0011`.
- `OsuMenuItem.CustomColour` (`OsuMenuItem.cs`, `DrawableOsuMenuItem.cs`, `FooterButtonOptions.Popover.cs`), `ScoreProcessor` custom
  total score hook (`HasCustomTotalScore` / `SetCustomTotalScoreCalculator`, honoured in `Legacy/ScoreInfoExtensions.cs`), `partial record LeaderboardCriteria` + `BeatmapLeaderboardWedge.createLeaderboardCriteria`, and `ScoreInfoExtensions` demotion of `INoPerformanceMod` scores.
- Seeded-mod (`IHasSeed`) star rating sync (`BeatmapDifficultyCache`, `PlayerLoader`, `BeatmapMetadataDisplay`, `BeatmapAttributeText`, `IPreparesForDifficultyPreview`):
  `BeatmapDifficultyCache.computeDifficulty` clones every `IHasSeed` or `IPreparesForDifficultyPreview` mod (setting preview `Seed = 0` when `Seed == null`, calling `PrepareForDifficultyPreview()`, and keeping other mods by reference),
  preventing `ApplyToBeatmap` from mutating cache keys in place and letting auto-randomized mods (like `0501`) preview deterministically. `PlayerLoader` pushes
  `CurrentPlayer.GameplayState.Mods` to `BeatmapMetadataDisplay.UpdateStarDifficulty` whenever gameplay mods differ from `Mods.Value` (`Mod.Equals`), and
  `BeatmapAttributeText` resolves `GameplayState?` to query `difficultyCache.GetDifficultyAsync` using `gameplayState.Mods` during play.
- Mod settings UI performance (`ModSettingChangeTracker`, `ModCustomisationPanel`):
  `ModSettingChangeTracker` watches `mod.SettingsBindables` directly via bound copies (unbound on `Dispose`) instead of calling `mod.CreateSettingsControls()`, avoiding thousands of throwaway `SettingsItem` drawables on the main thread when selecting mods or rendering mod icons. `ModCustomisationPanel.updateMods()` reuses existing `ModCustomisationSection` instances for mods that remain selected (preserving exact `SelectedMods` order) instead of clearing and rebuilding every section whenever another mod toggles.
- Skin editor component groups (`SkinComponentGroupAttribute`, `SkinComponentToolbox`, `SkinEditor`): moved from 0004 into 0001a so any
  patch can group its skinnable components into a dedicated sidebar section (hidden when no components in that group can be placed on the
  current layer), ordered alphabetically after the regular "Components" sections. Used by 0003 ("Interface Improvements") and 0004
  ("Pause reduction patch").
- `IPreparesInPlayerLoader` (`osu.Game/Rulesets/Mods/IPreparesInPlayerLoader.cs`, `PlayerConfiguration`, `Player`, `PlayerLoader`, `BeatmapMetadataDisplay`):
  lets a mod run heavy visual/GPU preparation in an invisible `AlwaysPresent` container directly inside `PlayerLoader` before `Player` is pushed
  (including `QuickRestart`). `PlayerLoader` sets `CurrentPlayer.Configuration.PreparedByLoader = true` (forwarded onto cloned `gameplayMods` in `Player`),
  compensates `preparationContainer.Height` for `OsuGame.ScreenOffsetContainer.Padding.Top` while the toolbar is visible so prebaked geometry matches
  full-height `Player` once the toolbar hides, runs each mod's `CreateLoaderPreparation(player, onComplete)` after `LoadComponentAsync`, blocks push until
  all finish, and cancels/disposes them immediately on `OnExiting`/`OnResuming`/`OnSuspending`. `BeatmapMetadataDisplay.PreparationText` reuses the existing
  `blockingLoadLayer` with the same 500 ms delay and pulse loop, tinted `YellowDarker` and hiding the loading spinner once faded in; pink `UserBlocked`
  ("Loading paused...") still takes priority when both are active. Used by `0502` (Mafham).
- Shared custom mod setting tooltips (`ModPreviewTooltip.cs`, `SettingsItem.cs`, `OsuSliderBar.cs`, `SettingSourceAttribute.cs`):
  `IHasModSettingPreview` + `ModPreviewTooltip` + `ModPreviewContent` + Argon diagram primitives (`ArgonPreviewCirclePiece`, `ArgonPreviewSliderPiece`,
  `PreviewBracketPiece`, dotted follow points, and optional `AnimateTransitions` circle/line/label morphing) on the vanilla `OsuTooltip` background (`OsuColour.Gray3` at 0.9 alpha,
  `CornerRadius = 7`, feathered `Black.Opacity(0.20f)` shadow, `OverlayColourProvider` `Content1`/`Content2`/`Foreground1` text, Torus 16 like vanilla (SemiBold header, Regular description), `340px`
  outer width). `SettingSourceExtensions.CreateSettingsControls` attaches the mod source and bindable via `IModPreviewSettingsTarget` to every created
  `SettingsItem<T>` (stored as `object` rather than `IBindable` so `Drawable.UnbindAllBindables()` never unbinds a mod's master bindable when temporary
  controls from `ModSettingChangeTracker` are disposed); `SettingsItem<T>` implements `IHasCustomTooltip`, passes its resolved `OverlayColourProvider` to `ModPreviewTooltip`, resolves the selected `WorkingBeatmap` via a bound copy (`previewBeatmap`) and passes it to `IHasModSettingPreview.CreateSettingPreview(IBindable, WorkingBeatmap?)`, invalidates on beatmap change, and caches the preview
  until `SettingChanged` or subscribed dependencies (`ModPreviewSubscription`) fire, and forwards `IHasCustomTooltip` through `OsuSliderBar<T>` so sliders
  update live while dragging without breaking standard `OsuTooltip` fallback when `TooltipContent` is `null`. Used by `0500`, `0501`, and `0502`.
- Seed-keeping retries (`IBeatmapVariant.cs` `IRetrySeededMod`, `Player.cs`, `PlayerLoader.cs`, `GameplayMenuOverlay.cs`): `IRetrySeededMod` gained
  `EARLY_RETRY_WINDOW` (10000 ms), `KeepSeedOnEarlyRetry` (default `false`) and `KeepRetryStateFrom(Mod previous)` (default `CopyFrom`, which carries the
  rolled `Seed` and anything else rolled into the gameplay clone). `Player.Restart(bool quickRestart, bool keepSeed)` (the old `Restart(bool)` forwards
  with `keepSeed: false`) stores `KeptRetryMods`: the gameplay clones of every `IRetrySeededMod` when `keepSeed`, or only those with
  `KeepSeedOnEarlyRetry` on a quick restart while `GameplayClockContainer.CurrentTime < HitObjects[0].StartTime + EARLY_RETRY_WINDOW`; null otherwise or outside solo play
  (`this is SoloPlayer && Configuration.AllowRestart`). `PlayerLoader.OnResuming` takes them and gives them to the next player as `RetrySeedSource`, which
  `Player.load` applies to its fresh `DeepClone`s (matched by type). Song select mods are never touched. `GameplayMenuOverlay.OnRetryKeepingSeed` adds a
  `YellowDarker` "Retry same seed" button under Retry in the pause and fail menus, only set while such a mod is active in solo play. Used by `0501`.

## 0002 · Local profiles

A fully local profile system with its own profile page, laid out like the website's.

- Right-click your name in the toolbar to switch between the online account and local profiles; left-click opens the profile page
  (stats, PP graph, best / recent scores, play history, most played, editing in place).
  The page always opens scrolled to the top (`PopIn` → `scroll.ScrollToStart(false)`); switching profiles while open keeps both the page's vertical scroll and the profile chip row's horizontal scroll (`FadingHorizontalScroll.RestoreScroll`, with known PP passed upfront and one-shot `textDirty` sizing on `ProfileChip` so off-screen chips don't shift row width). Opening the page or switching to an off-screen profile brings its chip into view; the RMB toolbar switcher (`LocalProfileSwitcher`) similarly keeps its scroll position across switches and centres an off-screen active profile on open.
  Next to "New local profile", the switcher always shows the shared "⋮" (`LocalProfileMoreCreateButton`, in a `PopoverContainer` wrapping the switcher)
  with mod-rules (when `ProfilesWithModRules` is on), Sudden Death, Perfect Death, and Speedrun (`LocalSpeedrunGoalWindow.Open` via `IOverlayManager`).
  Its trash button (`LocalProfileDeletion.RequestWithChoice`) respects both `DeleteKeepingScoresWithoutAsking` and `DeleteWithScoresWithoutAsking`
  (mutually exclusive in `LocalProfileManager`), deleting immediately with or without scores when enabled instead of prompting.
- All non-login osu!web requests (beatmaps, tags, leaderboards, user plays, avatars, covers, audio previews, metadata cache, menu content, periodic liveness probe) are blocked on both local profiles and the online account until Settings → Patchsu → Patch 2 → "osu!web requests" ("Request allowed by Patchsu information from osu!web") is turned on. Signing into your osu! account (`GetMeRequest`, 2FA verification) is always allowed; scores are never submitted either way.
- Per-profile play count, play time, hits, PP and an estimated global rank (all four rulesets). Total Play Time reads like the website's / lazer's
  ("5h 12m", "3d 4h 12m" from 24 hours on), with the total in hours (or minutes under 2 hours) on hover. Optional Relax / Autopilot PP, "Ignore 'Unranked' mod
  status", and "Count everything as ranked" (per profile or for all). PP / rank changes animate on the toolbar like lazer's.
- "Hide estimated global rank" (Settings → Patchsu → Patch 2, or right click the estimated rank / PP on the profile page; `LocalProfileManager.HideEstimatedRank`,
  `LocalProfiles.HideEstimatedRank` in `PatchsuSettings.json`, outside `LocalProfileOptions` so toggling never recalculates statistics — the overlay repopulates
  from its cached statistics). On: a big "Performance" value (wrapped in `PerformanceValue`, so it keeps the ranking-options menu) takes the estimate's place,
  the small "pp" is left out of the row so Total Play Time and the judgements move up, and `toUserStatistics` leaves `GlobalRank` null so the toolbar shows PP only.
  Speedrun goals are unaffected.
- Plays saved under a profile's name (online account, guest, older profile, osu!stable imports) can be synced to it.
- Profiles with mod rules (block / only allow / only allow with exact settings / select on switch).
- Auto-switch rules per profile: tags, star rating, BPM, length, mapper, name, selected mods. Number fields take
  `6`, `<5`, `>=7`, `5-7`, `5+` and comma lists (`180, 190`).
- Local beatmap tags, searchable in song select.
- Sudden Death / Perfect Death profiles: the profile is deleted after a miss / a non-perfect hit, after a last look at its page
  (a 30-second countdown; Settings → Patchsu can extend it to 1 minute). During that last look its Best Performance scores fade
  away one by one: after a 5-second look, lowest PP first (shuffled among near neighbours), then the top 10 one a second over
  the last 10 seconds, #1 last. The countdown shows seconds only (30:00 / 60:00) and makes a sound only in its last 3 seconds.
- Best Performance "show more": on the first expansion (5 → 50), every best score row (1–50) slides its place in
  the list (1, 2, 3 …; size 16 SemiBold, `Content1`) out from behind the left edge of the pill (`ScoreRow.ShowPlacement`, 400 ms OutQuint
  fade + 14 px slide right-to-left to `X = -10` right-aligned under the subsection accent bar, outside the row's `CachedDrawBuffer` so
  nothing inside the pill shifts or redraws); later expansions (51–200) spawn their numbers directly in place without animating. Compact
  view (first 5) has no numbers; pages that open fully expanded (dying profile's last look) show them from the start. Recent Plays never.
- Profile covers: the pen button in the cover's bottom-right corner (above the cover toggle, like osu!web's; tooltip "Change profile cover")
  opens `CoverPopover`: the last 4 uploaded covers (`LocalProfileStore.MAX_RECENT_COVERS`, shared by every profile, 2-column grid (2 rows), tick on the
  current one, decoded off the update thread), "Upload image" (swaps the popover for lazer's `FileChooserPopover`) and "Remove cover" in one row (Remove only clears
  the profile's cover; the file stays a recent cover). Uploads are centre-cropped to 4:1 and scaled down to at most 2000x500 (never up),
  saved as JPEG (q90) in `patchsu-osu/covers/` (`LocalProfile.CoverFile`, `StoreData.RecentCovers` in `profiles.json`). Files used by no
  profile and no longer recent are deleted (upload, pick, profile deletion). The cover is drawn by lazer's `CoverBackground`, patched to use
  a local profile's cover (negative user ID, `LocalProfileManager.GetCoverTexture`, one shared texture per file, released once unused), so it
  also shows on results score panels and 0006's simulation screen. No cover: vanilla's gradient. The `avatars` diagnostics switch turns covers off too.
  The cover's collapsed / expanded state is still vanilla's `ProfileCoverExpanded`.
- Profile colours are per profile (`LocalProfile.Colour`, "#RRGGBB" or null for the usual pink), picked in the same popover under
  "Colour": a hue-only slider like osu!web's (`ProfileHueSlider`, framework `HSVColourPicker.HueSelector` with lazer's picker nub; full
  saturation; the old `LocalCompactColourPicker` is gone) and "Reset colour" (always the usual pink, the colour it resets to; "Upload
  image" / "Remove cover" are normal buttons in the page colour). Not shown for
  Sudden Death / Perfect Death profiles (they stay red / amber). The page recolours live while sliding (each change saved; rebuilds
  throttled to one per 100 ms, `recolourIfVisible`). Recolouring rebuilds the top part, so while the pen's popover is open the cover
  area (cover, pen, open popover) is moved into the new top part (`TopSection.TakeCoverIfEditing`), and the pen and popover take the
  new colours (`RefreshColours`). `SetProfileColour` doesn't
  raise the store's `Changed` (`LocalProfileManager.ProfileColourChanged` instead), so the page reads the shown profile from the fresh
  `GetProfiles()` list. The old global Settings → Patch 2 "Profile Colors" group and its `ProfileColouring` / `ProfileColour` options
  are gone (no migration).
- Failed / quit plays in Recent Plays open their beatmap in song select on click (there are no results or replay to open).
- Speedrun profiles ("⋮" → New 'Speedrun' profile, "SP Profile N", numbered and reset like SD/PF ones): set one goal in the
  window that opens, a PP value (`1000`) or an estimated global rank (`#10000`). The other half is estimated as you type and
  shown with the goal, e.g. `#3 • 29,240pp` or `#1,425,098 • 400pp` (osu!). The header centres three stacked lines: a smaller **IGT** timer on top
  (14 px SemiBold, matching the goal line's `Content2` colour while running; counts active profile time, saved every minute and on switching or quitting),
  the large **RTA** timer in the middle (40 px Bold greenish white `#dcffe2`; ticks continuously from `LocalSpeedrun.Started`, even while switched away or closed,
  falling back to `profile.Created` for older in-progress runs and `Seconds` for older completed runs without `RtaSeconds`), and the goal underneath.
  When a play (or a deleted score, or anything else that changes PP) reaches the goal, or when either timer is clicked while active, both timers stop,
  save final `RtaSeconds` and `Seconds` (IGT), fade together to blue (`#8cb6ff`) or pastel red (`#ffa6a6`), and pop in scale; the "DONE!" / "FAILED..."
  notification shows the final RTA time. The goal counts the ruleset shown on the profile page when the run starts, and starting it switches the game (carousel) to that ruleset.
- `LocalSpeedrunCompletedNotification` uses the normal notification overlay's `PopInSampleName` for both outcomes.
  The game embeds the 44.1 kHz stereo PCM exports from `assets/speedrun-sounds/Speedrun Adjusted/notification-speedrun-*.wav` in `osu.Game/Samples/UI/`.
  Use the takes at beats 16 and 20 of the Suhina project with the layers on tracks 1 and 13 disabled there. Both mixes were checked against MONTAGEM BATCHI at equal music and effects levels.
  Check the first FAILED note for clicks at 844 and 870 ms after rendering. The export smooths both spikes, filters the decay and fades out before the separately mixed low chord. All processing is baked into the WAVs.
  Patch 2's "Custom speedrun result effects" defaults on (`LocalProfiles.CustomSpeedrunResultEffects`). When off, new results use the generic chime and a static white DONE! or FAILED... title without creating per-letter drawables.
  DONE! starts moving 70 ms into the slide-in. The first remaining note lands on D at 133 ms. The five glyphs peak at 63, 136, 193, 274 and 337 ms after the animation starts. Each rises for 63 ms and eases into the wave over 220 ms. A pastel rainbow flows from D to ! until the toast moves to history.
  FAILED... :( stays still within the notification through the opening note at 200 ms. The title tips and the letters rotate individually over 150 ms on the low chord at 1200 ms (1000 ms after the first note).
  Deleting a profile while its speedrun timer is running also stops the timer and posts FAILED with the elapsed time (without a PP shortfall); paused and completed runs stay quiet.
  Both titles use fixed layout bounds so the time and PP message stay still.
- Patch 2 defines `PATCHSU_LOCAL_PROFILES` in osu.Game. Patch 3 calls `CountSkippedBreak` only after a solo break skip.
  The running IGT timer adds the forward gameplay clock jump divided by the playback rate to its saved-time offset (RTA is unaffected).
  Arming the button, intro/outro skips, ordinary seeks and replay viewing add nothing. No per-frame tracking or extra disk writes.
- Failed / quit plays show in Recent Plays (rank F).
- Failed plays saved from the fail screen ("Save replay", `!Passed` or rank F) are handled like Practice plays in `LocalProfileStatistics`:
  no PP, best performance, ranked score, grades or max combo ("PP is not awarded for failed plays."), but they still add to total score.
- Replay import (`.osr` folder) into a profile, export of the top 50 or all replays for current profile, exclude a score / difficulty / set from PP (red No Scope menu items; "Include ... again" is green `MenuItemType.Positive`, Target Practice icon in the F3 popover), "Transfer score" between profiles (from the profile page or a leaderboard score's right-click, replay or not), "Rebuild play statistics from saved scores" if .json broke.
- "Fetch your top 200 from Bancho" (Settings → Patchsu → Patch 2 → "osu!web requests", directly above the toggle): the best plays (current mode) of your signed-in osu! account are added to the active local profile regardless of the local profile's name. Beatmaps you don't have are downloaded after asking, under one notification that counts how many are downloaded and how many are left, and each play is added once its beatmap is in. Replays osu! has for those plays are then downloaded too and replace the plays without one. The notification can be swiped away while it runs; the fetch carries on in the notification list. Plays already there are skipped. Fetched plays are saved without osu!'s PP (`PP = null`), so leaderboards / 0003's PP sort calculate it like any local score; plays fetched by older builds lose it once on load (`clearBanchoScoresPP`, migration 3). Each fetched play counts as one play (its hits, and the map's length adjusted for rate-changing mods as play time), with or without its replay; plays fetched by older builds are counted too (marked once on startup). Where the plays come from (`LocalProfileManager.pickBanchoSource`, `LocalProfiles/BanchoPlaySources.cs`, `AccountBanchoPlaySource`): always the signed-in online account (`account.Id`), requiring "Request allowed by Patchsu information from osu!web" on. The button is greyed out (and highlights the toggle) while osu!web requests are off.
  A dialog (`BanchoConfirmDialog`) asks before anything is sent; "No" or dismissing it ends the fetch without sending requests or posting a notification. After a confirmed fetch ends (beatmap and replay downloads included, also when cancelled or failed), the next fetch waits 1 hour (`BANCHO_FETCH_COOLDOWN_MINUTES = 60`, for every profile; the end time is `TopPlaysFetchEndedAt` in the `LocalProfiles` section, so restarts keep it; never more than 1 hour if the clock goes back). During the wait the button looks unclickable (`LocalProfileManager.BanchoFetchCoolingDown`, turns off by itself when the wait ends) but still works: clicking it sends nothing and posts a notification with the time left ("Try again in 59 minutes 5 seconds").
- Rate limit (`LocalProfiles/BanchoRequestLimiter.cs`): every request Patchsu itself sends to osu! (score pages, beatmap and replay downloads) starts at least 1 s after the previous one, one limiter for the whole process (osu!'s API terms: max 60 requests/minute). Lazer's own requests aren't limited. A downloaded replay's import makes one cached `GetUserRequest` of its own (`ScoreImporter`), once per player.
- Setting defaults (Settings → Patchsu → Patch 2): "Count LOCAL maps towards PP" off, "Gray out scores that don't go towards PP instead of hiding" on,
  "Create profiles with mod rules" on. Saved options keep their values; only setups without saved options get these.
- No-PP scores on the profile page (`ScoreRow.FadeNonCounting`): Best Performance fades the whole row (and lists them only with "Gray out…" on);
  Recent Plays always lists every play at full opacity with only the PP greyed (`Foreground1`), whatever the reason (LOCAL map, unranked map / mods,
  RX/AP, exclusions) and whatever the profile's ranking options. The reason is in the row tooltip in both lists.
- Practice (`INoPerformanceMod`) scores on the profile: in Recent Plays (greyed PP, "PP is not awarded for Practice plays."; PP only calculated for
  plays of the last 24 hours, never counted as uncalculated), total score, play count / most played / play history. Not in PP, Best Performance,
  grades, ranked score or max combo (a looped section isn't a play of the whole map); the PP-only calculations skip them.
- `PatchSettingsSubsection`: the base class other patches use for their "Patch N." settings subsection.
- Diagnostics: `OSU_LOCAL_DISABLE=tags,autoswitch,…` (or `patchsu-diagnose.sh`) turns features off at launch.

Data: `<osu data>/patchsu-osu/` (profiles, caches, tags; was `osu-local/`). Its settings are the `LocalProfiles` section of
`PatchsuSettings.json` (0001), no longer inside `profiles.json` (taken over once and removed from it). Nothing in the official osu! database schema changes.

## 0002b · P2P multiplayer

Folder `0002b-P2P-Multiplayer/`. Very early test of local P2P multiplayer: only connecting, LAN (or VPN) only, no gameplay yet.

- Main menu → Play → "multi" (0001 removed lazer's multiplayer buttons) opens `P2PScreen` ("Multiplayer · P2P").
- Entering it opens a lobby on this machine: `P2PLobby.Host` listens on TCP **13381**. "Create Code" shows the code and copies it;
  "Connect via Code" leaves your own lobby and joins (back to hosting if it fails or the host goes away).
- Code: 8 Crockford base32 symbols `XXXX-XXXX` = the host's LAN IPv4 (adapter with a default gateway, private ranges first) + a checksum
  symbol. Case, dashes and spaces are ignored; O→0, I/L→1.
- Protocol: 4 byte length (max 4 MB) + JSON. Guest → host `hello` (version 1, its `P2PPeer`); host → each guest `peers` (everyone else,
  host first) whenever someone joins or leaves. Peer ids come from the host (host 0).
- `P2PPeer`: username, user ID and, for local profiles, the profile picture file (≤ 512 KB, decoded only up to 1024 px).
  Others' local profile IDs are not looked up locally (they'd clash): no picture → online avatar for IDs > 1, else the guest one.
- Layout follows the maintainer's sketch: panels left, your avatar (`MatchmakingAvatar`, yellow ring) in the middle with
  `P2PFloatingAvatar`s around it (motion and appear sounds from ranked play's `QueueVisualisation.MovingAvatar`), help text right.
- Planned next (agreed in conversation): UPnP + IPv6 for internet play, host-run room logic from `TestMultiplayerClient`,
  spectator relay for the live leaderboard, local scores/results, beatmap download by online ID when logged in.
- Tests: `Patchsu/patches/0002b-P2P-Multiplayer/tests/P2PLobbyTest.cs` (codes, join/leave over loopback).

## 0003 · Interface adjustments

Small song select / toolbar tweaks that stay true to lazer's UI:

- PP sort on the beatmap leaderboard. PP calculated for it (plays without saved PP) is kept per play in `LeaderboardManager.calculatedPerformance`
  and cleared when the same criteria are fetched again (forced refresh, e.g. 0009's / 0002's PP options), so changed PP options apply.
  The leaderboard tooltip rebuilds for a re-fetched score (`SetContent` compares by reference, not score ID).
- Leaderboard scores show the play's star rating (with its mods) just left of the "Max Combo" caption, lined up on every
  row; it hides when the date doesn't fit beside it.
- Right-click a sort dropdown to reverse the sort (an arrow next to "Sort" shows it).
- "Random" in the beatmap Sort dropdown: shuffles the carousel the way F2 picks maps (whole sets, or single difficulties
  when they aren't grouped into sets). The order stays while you search; pick Random again (after another sort) or reopen
  song select for a new shuffle.
- Right-click / drag on the star rating bar (and 0007's PP bar) moves the further end to the cursor; double right-click an end resets it; middle-click resets both.
- Toolbar "Now playing" button: middle-click sets the music volume to 0 (muted icon) and back to what it was; right-click toggles
  ducking (muffled music, same `MusicController.Duck` as Manage collections), the icon and volume bar dim while ducked. The pre-mute volume is stored in `PatchsuSettings.json` (`Interface.MusicVolumeBeforeMute`, default `0` so omitted when unmuted) and restored on launch when `VolumeTrack == 0`, so unmuting or entering gameplay after a restart/crash restores the original volume instead of 100%; raising music volume above 0 clears it. The duck and a
  button mute (not a 0 set in settings) end as soon as a `PlayerLoader` or `EditorLoader` is pushed (`OsuGame.ScreenStack.ScreenPushed`, before the
  loader's muted-music warning check; beatmaps, replays and the editor; they stay released afterwards), not on other screens that hide the toolbar (e.g. opening a score). Muting ends the duck and ducking unmutes (only one at a
  time). Settings → Patchsu → Patch 3 can swap the two clicks.
  While the button muffles music, `MusicController` alternates new tracks between the music mixer and one extra mixer with the same cutoff.
  Seeking the incoming preview and stopping the outgoing preview reset BASS effects on their own mixer, so neither interrupts the other.
  The cutoff sweeps only up to 20 kHz to avoid ringing near Nyquist. Once the filters detach, the current track returns to the music mixer and the extra mixer is disposed.
  Switching from mute to muffled holds output at zero for 25 ms while the filter attaches, then fades in over 100 ms.
- "Play" and "Clear all local scores" removed from the footer Options (F3) menu.
- F3 Options menu is tighter (buttons 34 high instead of 50, smaller header padding / spacers) and 0, - and + (=) select
  the 10th to 12th option after 1–9.
- Shift + arrow keys move the caret by one character while the search box has text.
- "Look for similar" (light blue, new `MenuItemType.External` → `OsuColour.BlueLight` in `DrawableOsuMenuItem`) under "Copy link" in a
  difficulty's right-click menu (both `GetForwardActions`, so also in the F3 Options menu, light blue there too with the Random V2
  icon: `OsuIcon.LookForSimilar`, `Textures/Icons/Patchsu/look-for-similar.png` cropped to 76×76, embedded via an
  `ItemGroup Label="Patchsu icons"` + a `DllResourceStore` in `InitialiseFonts`; the headless test runner skips that, so tests can't
  load the texture). The popover handles `External` with its own `continue` before the spacer check, so 0006's context line stays
  untouched. Only for maps with an online ID. Opens `https://bobert-web.pages.dev/recommendations?beatmap=<difficulty id>`
  (`LinkWarnMode.NeverWarn`) and posts a `SimpleNotification`. Helper `SongSelect.CreateLookForSimilarMenuItem`.
- Context menu scrollbar is half see-through (`OsuMenu.MenuScrollContainer`, scrollbar box alpha 0.5) so submenu arrows under it
  stay visible.
- Submenus keep going left: a submenu opened from one that went left (e.g. a sub-collection inside "Collections" on a right-side
  carousel) opens left too while it fits there, instead of jumping back over its parents. `OsuMenu.updateSide` (every `OsuMenu`)
  only moves the submenu's own `X`; the framework's placement of the parent's submenu container is left alone, so its
  `positionLayout` stays valid (no per-frame re-layout). A submenu with nested items that has less room on its right than its own
  width (guessed child width) opens left from the start when left fits, so its children follow it left instead of flipping over the root menu.
- Context menu suppresses carousel reset: `OsuContextMenuContainer.IsMenuOpen` (`menu?.State == MenuState.Open`) is resolved by
  `LeftSideInteractionContainer`, which skips `resetCarouselPosition` (while still marking `mouseContained = true`) when moving the
  cursor into the left side of song select while a context menu is open, so deep left-expanding collection submenus don't scroll the
  carousel back to the selected beatmap.
- Skip button in breaks (solo plays and replays only): skips to 3 seconds before the break ends, shown when at least 1 s can be
  skipped. Settings → Patchsu → "Patch 3. Interface Improvements" → "Allow skipping breaks longer than 3 seconds" (on by
  default, `PatchsuSettings` "Interface"/"SkipBreaks"). Files: `Patchsu/LocalInterfaceSettings.cs`, `Screens/Play/Player.cs`.
  "Press twice to skip breaks" (on by default, "Interface"/"DoublePressBreakSkip") sets `SkipOverlay.RequireDoublePress` on the break
  skip only (intro/outro stay vanilla): `Button.OnClick` (mouse and `SkipCutscene` key via `TriggerClick`) arms on the first press and
  skips on a second within 2 s. The box is taller (0.85 instead of 0.6) with a wrapped 12px hint "PRESS 2 TIMES QUICKLY TO SKIP",
  "PRESS AGAIN TO SKIP" while armed; it disarms in `Update` after the window or when the button gets disabled.
  Arming calls `Button.Armed`, which runs `FadeContainer.TriggerShow(2000)` (it keeps the later pending hide time), so the box
  stays visible for the whole window, also when the press came from the keyboard.
- Live Star Rating HUD skin components (`LiveStarRating`, `ArgonLiveStarRating`, `LegacyLiveStarRating`): shows the cumulative star rating
  of the beatmap up to the current point in the play (2 decimals, invariant dot separator, rolling counter animation). `ArgonLiveStarRating`
  uses `ArgonCounterTextComponent` with label `"SR"` (`WireframeOpacity` / `ShowLabel` settings, `"##.##"` wireframe); `LegacyLiveStarRating`
  uses `LegacySpriteText(LegacyFont.Score)` showing the bare number (e.g. `"4.73"`). Listed in the skin editor under `"Interface Improvements"`
  (via 0001a's `SkinComponentGroupAttribute`), not added to any default skin layout. Updates on `ScoreProcessor.NewJudgement` and
  `JudgementReverted` (reverting to the previous hit event's end time, or `0` when all judgements are reverted). `GameplayState` owns one
  lazily started `GetTimedDifficultyAttributesAsync` task (shared with `PerformancePointsCounter`, not tied to any consumer's cancellation
  token but cancelled in `Player.Dispose`, cloning mods and reusing `GameplayState.Beatmap` via `GameplayWorkingBeatmap`) and a zero-allocation binary search
  `FindTimedDifficultyAttributes` used by both counters. Handles empty lists, failed tasks (`OnlyOnRanToCompletion`), and non-finite values.
- `BeatmapAttributeText` `LiveStarRating` attribute (`{LiveStarRating}` in templates, label "Live Star Rating", fixed enum value `1000` so a
  value upstream adds later can't change what saved skins point at; vanilla shows empty text for it). Same data as the components above, formatted
  like `StarRating` (`FormatStarRating`). Logic in `files/osu.Game/Skinning/Components/BeatmapAttributeText.LiveStarRating.cs`: started lazily the
  first time the value is displayed during gameplay (timed attributes task + `NewJudgement` / `JudgementReverted`, unsubscribed in `Dispose`),
  and `updateText()` only runs when the 2-decimal value changes. Outside gameplay it shows the full star rating.

## 0003b · Search adjustments

Folder `0003b-Search-Adjustments/` (was `0003b-Scoreswithmod-Search.patch`). Song select search keywords that show only
beatmaps you have a local play on (in the selected ruleset).

### Play mods: `scorewithmod=`

| Search | Shows beatmaps with |
|---|---|
| `scorewithmod=HD` | a play with HD (a one-word mod name works too: `scorewithmod=hidden`) |
| `scorewithmod='Wind Up'` | a play with that exact mod name, in quotes (`'…'` or `"…"`), ignoring case |
| `scorewithmod=HD,DT` | one play with all of them (also `HD+DT`, or `scorewithmod=HD scorewithmod=DT`) |
| `scorewithmod=HD scorewithmod!=DT` | a play with HD but without DT |
| `scorewithmod=NM` | a play without mods (Classic doesn't count as a mod) |

`scoreswithmod=` and `playwithmod=` are the same keyword and can be mixed (`playwithmod=HD scoreswithmod!=DT`).

Other mods on the play and mod settings (e.g. a custom DT rate) don't matter, and it combines with every other keyword and
search text. The scores come from osu!'s own database (the same ones "Group by: Rank achieved" uses), so nothing new is
stored and 0002 isn't needed; with 0002, an offline local profile only sees its own plays. A new or deleted play updates the
list by itself.

### Play date: `playdate=`

Filters by how long ago the play was set, counted back from now:

| Search | Shows beatmaps with |
|---|---|
| `playdate<=180d` | a play set at most 180 days ago |
| `playdate<180d` | a play set less than 180 days ago |
| `playdate>4w` | a play set more than 4 weeks ago |
| `playdate>=4w` | a play set at least 4 weeks ago |
| `playdate=3d` | a play set 3 days ago, counted in the smallest unit given: from 3 up to 4 days ago (`=1w` is 1–2 weeks ago, `=1w2d` 9–10 days ago) |
| `playdate!=3d` | a play not set 3 days ago (the opposite of `=`) |
| `playdate>1w playdate<4w` | a play set between 1 and 4 weeks ago (every condition must hold for the same play) |

- `scoredate=` and `datescore=` are the same keyword. `:` works like `=`, `<:` / `>:` like `<=` / `>=` (as in lazer's own keywords).
- Units: `y` years, `M` or `mo` months, `w` weeks, `d` days, `h` hours, `m` minutes, `s` seconds. They combine
  (`1y6M`, `2w3d`); a plain number is days. `M` (months) vs `m` (minutes) follows lazer's `lastplayed`. Years and months
  are calendar months; `w`, `d`, `h`, `m`, `s` take decimals (`1.5d`).
- A value that can't be read (`playdate<abc`) stays in the search text, like other keywords.
- With `scorewithmod=` too, **the same play** has to match both: `scorewithmod=HD playdate<30d` is an HD play from the last
  30 days, not "an HD play, and some play from the last 30 days".
- Unlike lazer's `lastplayed` (when the beatmap was last opened in gameplay, failed / quit plays included), this looks at the
  dates of saved scores.

### Play user: `playdoneby=`

Filters beatmaps by who set a local score on them (across all local scores in the selected ruleset, including imported replays and other local profiles):

| Search | Shows beatmaps with |
|---|---|
| `playdoneby=other` | a play set by anyone other than the active account/profile (also `others`, or `!=me` / `!=self`) |
| `playdoneby=me` | a play set by the active account/profile (also `self`, or `!=other`) |
| `playdoneby=mrekk` | a play whose player username contains `mrekk` (case-insensitive substring) |
| `playdoneby='white cat'` | a quoted username (for spaces, or literal `'other'` / `'me'` instead of the keyword) |
| `playdoneby=other playdoneby!=mrekk` | another user's play whose username doesn't contain `mrekk` |

- `playsdoneby=`, `scoredoneby=` and `scoresdoneby=` are the same keyword. `:` works like `=`, `!:` like `!=`.
- Combines with `scorewithmod=` and `playdate=` on **the same play** (`playdoneby=other scorewithmod=DT`).
- Offline-imported `.osr` replays that keep `OnlineID == 1` with the replay author's username are treated as other users' plays (not the active user's, unless the username is empty, `Guest`, or matches the active user; with 0002, an offline local profile owns only scores with its own negative ID).

### Code (for agents)

- `Filter/ScoreWithModFilter.cs`, `Filter/ScoreDateFilter.cs` and `Filter/ScoreUserFilter.cs` each pull their keyword out of
  the query with their own regex in `FilterQueryParser.ApplyQueries` before lazer's generic `key op value` loop (one hunk, no
  `switch` cases added, so it stays clear of other patches touching that file).
- `FilterCriteria.ScoreWithMods` / `ScoreDate` / `ScoreUser`, plus `HasLocalScoreFilter` (any set).
- `BeatmapCarousel.LocalScoreFilter.cs` (was `BeatmapCarousel.ScoreWithMods.cs`): `GetBeatmapsWithMatchingScore` scans the
  local scores once (all scores in the selected ruleset when `ScoreUser` is set; otherwise the active user/profile's scores),
  checks user, date then mods per score, and returns the beatmap IDs; `BeatmapCarouselFilterMatching` gets it as
  `GetBeatmapsWithMatchingScore`. The result is cached by user ID + username + ruleset + all three filters' `Key`; ages are
  not in the key (they move with the clock), so with `playdate` the cache is reused for at most a minute. Score inserts /
  deletes drop the cache and refilter.
- The realm query has no `BeatmapInfo.Hash == BeatmapHash` check (so no `GetAllLocalScoresForUser`): Practice (0011) scores
  are saved with `practice:<hash>:<digest>`. `playedOnCurrentBeatmap` checks it per score after the date/mod matchers: same
  hash, or an `INoPerformanceMod` score (`NoPerformanceMods.IsNoPerformanceModsJson`) whose hash contains the beatmap's (same
  rule as 0002's `LocalProfileStatistics`). So `scorewithmod=PR` / `=Practice` and `playdate` count Practice plays; plays on
  an older version of the beatmap still don't.
- Tests (not in the game build): `Patchsu/patches/0003b-Search-Adjustments/tests/ScoreWithModFilterTest.cs`, `ScoreDateFilterTest.cs`,
  `TestSceneSongSelectScoreWithMod.cs` (song select with real scores, date and mod cases together). Work clone: `patchdev.py open 0003b` (`work/p0003b`).

## 0004 · Pause PP penalty

Optional PP reduction for pausing: ×0.93 per pause (from Ritsu's pause penalty), on every map. Settings → Patchsu →
"Patch 4. Pause PP penalty". Shown on the results screen (with Ritsu's animation), leaderboard tooltips and the profile.
Toggling it animates the toolbar PP / rank. Also yoinkes a **pause counter** skin component, listed in its own skin editor section ("Pause reduction patch", using 0001a's `SkinComponentGroupAttribute`). Needs 0002

Pauses before the first hit object, inside a break (`BreakPeriod.HasEffect` + `Contains`, same as `BreakTracker`) or after the last hit object are free:
`LocalPausePenalty.CountPenalisedPauses` checks `ScoreInfo.Pauses` timestamps against the beatmap (`GetBeatmap`, set by `LocalProfileManager`;
cached per score ID + beatmap hash + pause count). Vanilla `ScoreInfo.Pauses` is never changed (it is submitted/spectated). The pause
counter shows every pause of the play (`ScoreInfo.Pauses.Count`), whether the penalty is on or not; only its "Show PP penalty" text ("-7%")
uses the pauses that cost PP. Without the beatmap every pause counts.

`BeatmapAttributeText` gets a `PauseCount` attribute (`{PauseCount}` in templates, label "Pauses", fixed enum value `1001` placed at the
top of the enum so the hunk doesn't touch 0003's `LiveStarRating = 1000` at the end; `CircleSize = 0` right after it keeps every upstream
value's number, and `Enum.GetValues` sorts by value so both Patchsu attributes are listed last in the dropdown): every pause of the play, 0 outside gameplay.
`files/osu.Game/Skinning/Components/BeatmapAttributeText.PauseCount.cs` polls `Pauses.Count` in `Update` once the attribute has been
displayed and calls `updateText()` only when it changes.

## 0005 · Replay toggles

Switch mod effects off while watching a replay: checkboxes in the replay settings panel, or click the mod icons on screen
(a switched-off mod is greyed out). **The replay's result never changes**: frames, judgements, score, accuracy, combo, hit timing
statistics and spinner spins stay exactly as recorded; only what you see and hear changes.

- Speed: Half Time, Daycore, Double Time, Nightcore, Wind Up, Wind Down (playback returns to normal speed and pitch).
- Audio: Muted.
- Visual: Hidden, Traceable, Flashlight, Blinds, No Scope, Bloom, Grow, Deflate (Bloom's cursor goes back to normal size).

0500, 0501 and 0502 carry the code for their own mods; 0005 defines `PATCHSU_REPLAY_MOD_TOGGLES`. 

## 0006 · PP simulation

A results-screen panel where every number can be typed into, to see what a play would be worth (osu! ruleset).

- Open it from song select → Options (F3) → "Simulate PP" (starts at SS), a leaderboard score's right-click → "Simulate PP",
  or the calculator button on legacy `ResultsScreen` or Results V2 (`SoloResultsScreenV2`: in the Argon footer before Watch Replay / Play Again so `GlobalAction.Select` keeps triggering the primary action; on legacy skins, clicking the online ranking footer swap handle / scrolling down swaps in this same Argon footer).
- When `OsuSetting.UseResultsV2` is enabled, clicking `Simulate PP` on a Results V2 skin that already has `ArgonScoreStatisticsGrid` (Argon / Triangles / custom V2) activates simulation **in place** on `SoloResultsScreenV2` (`SoloResultsScreenV2.Simulation.cs` + `PerformanceSimulationContext`) without pushing a second screen or rebuilding `ArgonPlayerInfoPanel`/`ArgonBeatmapInfoPanel`/`ArgonScoreStatisticsGrid`/`GradedCirclesV2` (zero flicker, zero PFP/cover reload, background stays untouched; smoothly scrolls back up if entered from extended views; Back/Escape exits simulation mode and restores original values). On Legacy skins (or from Song Select / Leaderboard), `PerformanceSimulationScreen` renders inside `ScaleRestrainingContainer` using `SkinnableSimulationResultsContainer` (building the default Argon layout directly without instantiating `ArgonSkin` / touching Realm when the skin lacks `ArgonScoreStatisticsGrid`). `ArgonScoreRankDisplay` smoothly animates `GradedCirclesV2.Progress` from its current value and swaps rank texture / fades glow in place. Tab / Shift+Tab follows a fixed canonical order (`SimulationField`: Total Score, Accuracy, Max Combo, Performance, Great, OK, Meh, Miss, Slider Tick, Small Tick, Slider End) via `SimulationTabNavigator` regardless of skin resizing/reordering.
- Footer places `"Tab moves to the next one"` on the left (next to Mods) and `[Reset to score?, Fix choke, Reset to SS]` flush on the right. `ScreenStackFooter` only uses `Direction.Vertical` when at least one leading left button is actually shared (`SharesLeadingLeftButton`), preserving X padding for outgoing buttons and staggering incoming vertical buttons; otherwise it uses vanilla `Direction.Horizontal` slide + fade (including Results V2 in-place simulation toggles via `ArgonResultsFooter`). `ScreenFooter` ignores `GlobalAction.Select` for buttons without an `Action` and ignores bottom-right corner clicks for `INoFooterCornerClick` (`ResetToPerfectButton`); both `PerformanceSimulationScreen` and `SoloResultsScreenV2` (when simulating) swallow unfocused `GlobalAction.Select`; `ScreenStackFooter` resets `footerContent.Disabled = false` on unbind.
- Typing total score (respecting Standardised / Classic `ScoringMode`), accuracy, or PP turns 300s into a mix of 100s and 50s (fewest 50s) and keeps misses and combo, unless the value
  can't be reached with those misses: then the fewest misses that reach it become 300s.
- "Fix choke": left click turns misses into 100s, right click into 300s. Hits every slider tick; slider ends stay.
  

## 0007 · PP aware carousel

Ported from Ritsu (MIT). New song select sorts **"PP (perfect play)"** and **"Farmability"** (1000 × PP ÷ seconds ÷ stars²),
and a **"PP perfect play"** grouping. **Right-click "Show converts"** to show the PP row (PP max range, PP step, PP calc on/off).
The PP max range is coloured like the star rating bar and goes up to "1,000+" (no upper limit); PP groups above 1,000 pp
become one "1,000+ pp" group. No Settings → Patchsu subsection (the old "remove the cap" option was dropped 2026-12-15; its key may stay in users' JSON, unused).
Values follow the selected ruleset and mods and are calculated in the background, cached in `patchsu-osu/perfect-pp-cache-v2.json`.
"PP step" and "PP calc" are in the `PPAwareCarousel` section of `PatchsuSettings.json` (were in game.ini, taken over once).

Performance (measured 2026-12-14, 543 real std maps, headless):
- One map costs ~19 ms and ~10 MiB allocated, almost all in lazer's own code: decode ~6 ms / 4 MiB, convert + defaults ~7 ms / 4 MiB,
  difficulty calc ~6 ms / 0.9 MiB, score processor 0.6 ms, performance calc 0.03 ms. ~75–80 maps/s, so ~3.5 min for 16k maps per mod combination.
- **Don't** add parallel workers: 2–8 threads were *slower* (103 → 55 maps/s in a pure pipeline). The workstation GC and lazer's
  Bindable/WeakReference-heavy HitObjects don't scale, and more GCs pause the game's threads. Lazer's own bulk recalculation
  (`BackgroundDataStoreProcessor`) is single-threaded too.
- Values are calculated on the session's thread with the same steps as `BeatmapDifficultyCache.computeDifficulty` (identical values),
  not through it: going through it kept ~3 MiB per 543 maps per mod combination in its memory cache forever and used its single thread,
  which song select's star ratings need. 0007 makes `BeatmapDifficultyCache.PlayableCachedWorkingBeatmap` internal for this.
- The cache file is read on first use (filter / calculation thread). Reading it in `For()` took 166 ms on the update thread (4.3 MB file).
- Live refresh while calculating: every 10 s. Progress: at most every 250 ms. A filter run over 16k maps with PP sort / grouping is ~30 ms (same as Title sort).
- Saving every 5 s is fine (22 ms on a background thread, ~1% of what calculating allocates).
- SD and PF are left out of the cache key and the calculation (`changesPerfectPlay`): no star rating or PP code uses them, so they reuse the values
  without them instead of recalculating every beatmap. Don't extend this to NF (mania PP ×0.75) or SO (osu! PP), and don't cache difficulty attributes
  to share values between mods: only SO / mania NF would gain, the file would grow ~10×, and lazer has no flag for "doesn't change difficulty".

## 0008 · Mod compatability

Settings → Patchsu → "Patch 8. Mod compatability". Off by default. Kept in the `ModCompatibility` section of `PatchsuSettings.json` (was game.ini).
- **Hard Rock + Mirror** (both flips apply). Added because I want to test how well can I read HR, but I don't want to flip the screen and Difficulty Adjust don't have presets for now.

## 0009 · No Fail disable

Settings → Patchsu → "Patch 9. Ignore No Fail": plays with No Fail give PP as if NF wasn't selected (results, leaderboards, HUD
PP counter, 0003's sort, 0006's simulation, local profiles). The play itself keeps NF. Settings in the `NoFail` section of `PatchsuSettings.json` (an old `patch12.json` is taken over once and deleted).
"Also remove 'No Fail' score reduction" shows NF plays' score x2, and every list orders by that shown score: leaderboards, the
results screen's score panels and the in-game leaderboard.
The results screen and leaderboard tooltip don't use a NF play's saved PP (it has NF in it) while this is on; they calculate it.

## 0010 · Collection folders

Sub-collections: a collection named `Parent/Child` sits inside `Parent`. Nothing else is stored, so vanilla osu! still sees normal
collections and removing the patch loses nothing.

- Group by Collections uses the default osu!lazer `PanelGroup` box (54 px, blue `Highlight1` strip, `TrianglesV2`, slides right
  when collapsed) for every top-level collection and "Not in collection", and compact 38 px Mini Group rows (`PanelCollectionFolder`,
  `Highlight1` 4→18 px strip, `TrianglesV2`, folder icon, 50 px collapsed slide; depth 2+ dims triangles and glow) for sub-collections
  (sub-folders first, then the sets); each folder's count pill shows only the sets/beatmaps directly in that folder, not its sub-folders.
- The Collection filter includes sub-collections: with Group by None they're Mini Group folder rows at the top, followed by the
  collection's own sets. The list updates as soon as collections change.
- Left / right arrows from a folder row go on to the next / previous beatmap (into the folder, opening it if closed)
  instead of opening and closing it; shift+arrows step into an opened folder's sub-folders.
- A beatmap in both a collection and its sub-collection(s) shows in both (and in both the sub-folder and loose list in Collection filter).
- Right-click a folder: new sub-collection, rename, move to, merge into parent (a sub-folder's beatmaps go into the parent
  collection), manage, delete (with its sub-collections).
- Nested submenus in beatmap collection menus (a parent is still clickable), a tree with "+" and delete buttons in Manage collections.
- The song select Collection dropdown lists only top level collections.
- Manage collections: right-click a collection for "Merge into" (nested, a parent's submenu starts with itself), "Rename",
  "New sub-collection". Holding the left button 500 ms on a name box (without moving; moving first selects text) drags a
  see-through copy and drops the name's focus (the row takes the drag so the list doesn't scroll): middle of a row = merge into it
  (yellow border), top edge = move next to it, bottom edge = move inside it (yellow line, indented where it lands).
  Merging flattens the collection and its sub-collections into the target, without asking; moving keeps sub-collections.

## 0011 · Practice mode

In-game section practice for osu!std (needs `0001a`; applies cleanly alone or with the full stack):

- Accessed from Song Select beatmap options / context menu ("Practice", mint-teal `#60DEAD`). The F3 popover item uses `OsuIcon.PracticeMenu`
  (`patchsu-practice-menu.png`, the mod icon cropped to its glyph so it fills the 17px popover icon like FontAwesome ones). 0011 registers the
  `osu.Game` assembly resource store itself (`OsuGameBase.InitialiseFonts`), so its icons also show without 0003/0500/0501/0502.
- `PracticeSetupOverlay` (`osu.Game/Practice/PracticeSetupOverlay*.cs`) + `PracticeSummaryTimeline` + `PracticePreviewPlayfield`:
  The timeline supports up to 8 parts. Each part has a range, loop count, fade style, end skip, transition smoothing and a Mirror mode.
  Section end is exclusive. Ctrl+Left/Right includes a stop at the head of a slider or spinner following a circle, so the
  last circle can be selected without including the duration object (902888, 01:44:742).
  The section page has Beatmap parts, Section start/end, Play intro, Play gaps and Play outro. Loop settings switches to a second page
  without resizing the preview. Escape returns to the section page. Target duration adjusts loop counts across all parts.
  The timeline RMB menu toggles "Transition smoothing" and offers "Remove part" when there are at least two parts.
  The overlay includes a live playfield preview with audio,
  live star rating, undo/redo, autosave of last 20 beatmap setups in `PatchsuSettings.json`, and "Save as beatmap" (`PracticeBeatmapSaver`, exports `.osz` with streaming Ogg Vorbis `.ogg` encoding via `OggVorbisEncoder` 1.2.2 at VBR quality `0.5` and `BlockSizes[1] / 2` zero-frame prepadding for sample-accurate timing, falling back to `.wav` on unsupported layouts; clicking the created, added, or duplicate notification re-queries Realm by difficulty ID, hides `PracticeSetupOverlay` without seeking the new track, and calls `OsuGame.PresentBeatmap` to select that difficulty).
- “Reopen practice setup” in the difficulty context menu and F3 options selects the source difficulty and opens the Practice overlay.
  `PracticeBeatmapSaver` keeps the duplicate hash in `patchsu-practice-setup:`. The separate `patchsu-practice-data:` tag holds the immediate
  source MD5, transformation version, intro/gaps/outro flags and every part in `ModPractice.SerializeExtraParts` format. This works independently
  of the 20 autosaves. Nested saves replace the data tag and keep the root source tag for offset sync. On click, older maps without data
  check the source autosave and local Practice scores for a matching digest. Maps without a source ID use the original set to find candidates.
- The Loop settings page stores the selected side (Section start, Section end or Both) and strength (0–100%) per part.
  Turning smoothing off keeps those values. Undo, redo, autosave, preview and star rating caches include them.
  `ExtraParts` stores `BlendSeam` in field 6, optional strength and side in fields 7 and 8, and appends a ninth field only
  for Auto (1) or Cycle (2). The first part and autosaves retain the old AutoMirror boolean and add CycleMirror.
  Old setups default to Section start at 100% with Mirror off. The score digest distinguishes Auto and Cycle independently of smoothing. Strength and side only affect scores when smoothing is on.
- Practice transformation version 3 removes an incoming circle when an outgoing slider tail is within 1 ms of the same
  beat at a loop restart or a direct cut. The next object starts a new combo. Timing, intro, ordinary gaps and outro stay
  unchanged. This applies with smoothing off, so version 3 has its own score hashes. Older replays use their saved versions.
  For a stacked burst ending on another stacked object, smoothing moves the selected circle stack(s) to complete the burst.
- Version 4 shortens the outgoing slider copy when its tail and another slider head coincide within 1 ms at a cut.
  It frees one beat or half the slider duration, whichever is shorter. Both heads keep their timestamps. This also runs
  with smoothing off, so version 4 gets distinct score hashes. Earlier replays keep the previous boundaries.
- Version 5 checks travel after mirroring and smoothing at trimmed slider joins, even with both options off.
  It aims for one playfield pixel per millisecond (12 px minimum), moving the shortened copy first and then the
  incoming slider if needed, subject to playfield and adjacent spacing limits. Both head times and the shortened
  duration stay fixed. Test with `3057732.osu` from 04:20:467 to 05:12:257. Version 4 replays keep the old positions.
  With Cycle and smoothing enabled, a mapped burst step that turns back into either reflected run uses the bisector
  of the approach and departure. Opposite runs connect sideways. A tight finishing cluster moves together.
  A repeated jump that doubles back into
  a stream meets its first step at a right angle. The corrections still follow the selected side and strength.
  Test all four transitions on `3206402.osu` starting at 01:48:038 and ending at 02:06:038, 02:06:371 or 02:06:704.
- Version 6 recognises slider tails followed by three circles at stream rhythm, including when the slider tail
  replaced a colliding opening circle (`ReplacedStart`, still skipping ordinary `blendSeam` so non-stream cuts
  like `5211256.osu` stay unchanged). The two circle intervals must
  match the tail gap within 5 ms, and both steps must be 3–100 px. Auto scores each flip using local spacing
  and the worse turn at the slider exit or first circle. With smoothing on, a reversal or a gap over 1.5 times
  local spacing can be corrected beyond the usual 175 px limit. The join follows the final slider span and the
  first stream step, preserving both while tapering over up to ten objects per side. Older replays keep their
  previous geometry. Use `5864058.osu` (00:54:753 to 01:13:419) and `3648544.osu` (04:15:902 to 04:26:605,
  04:26:603, or 04:15:818 to 04:26:520.27) in `KIAI_MAPS` to test all four Cycle joins and Auto with and without a mapped continuation.
- Mirror beside Fade in offers Off, Auto and Cycle per part. Cycle repeats original, horizontal, vertical and both
  orientations, restarting at the first pass of each part. The repeating preview uses 4n + 1 copies when the WAV cap
  allows this, so it wraps on the same orientation. In Auto, `OsuModPractice` compares four orientations before
  smoothing, using the mapped continuation in the outgoing orientation or spacing at a matching rhythm. The first pass
  stays original. Only the cloned repeat and its relative slider control points flip, with no audio change. Test with
  `845391.osu` from 02:00:971 to 02:44:857 for 79 passes. The other version 3 fixtures are `1261879.osu` (stack)
  and `5211256.osu` (reversing slider tail). Put all three in `KIAI_MAPS` alongside the jump fixtures below.
- `OsuModPractice.BlendSeams` adjusts loop restarts and direct jumps between parts with Play gaps off. If both parts enable
  smoothing, the outgoing part supplies the settings. Spinners and overlapping objects are skipped.
  Transformation version 2 checks for a jump cut short by the loop. The incoming object must replace the original next
  object within 1 ms, without End skip. The last two intervals must match within 5 ms and the join must take at most
  half a beat. Both original jumps must exceed 175 osu! pixels and the new gap must be below 65% of the shorter jump.
  It moves the selected endpoint(s) towards the mapped continuation, accounting for neighbouring spacing, slider tails
  and playfield bounds. Versions 0 and 1 keep stream smoothing only. With smoothing off, version 2 retains version 1
  score hashes. Set `KIAI_MAPS` to a directory containing `3279670.osu`, `3746190.osu` and `2674418.osu` for regression tests.
  Stream smoothing uses a positive gap of at most a quarter beat, allowing for timestamp rounding. Local speed and gap
  duration set the target spacing. Normally only abrupt reversals can exceed 100 osu! pixels, up to 175.
  Version 4 also recognises a circle replacing a mapped continuation on the same beat of a burst. The last two source
  steps must be 3–100 px, their intervals must match within 5 ms and the cut must exceed 1.5 times the longer step.
  It aims at the mapped continuation without the normal distance cap, keeping the nearest pair together and tapering
  over up to ten connected objects. With Both selected, the side with more room can move farther. `KIAI_MAPS` fixtures cover
  3206402, 3633622 and 2146365 (bursts), 221777 (36 Cycle passes) and 111049 (slider collision).
  Slider directions follow the first and final spans, including reverses. Sliders move as a unit within playfield bounds.
  Ordinary stream corrections taper across up to five connected objects on the selected side or sides and account for the next step.
  Short loops reserve half the kept objects for each end regardless of preview repeat count. Preview cache keys retain
  fractional section times (and normalise strength/side when smoothing is off). `PracticeSetupOverlay` checks time-map equality
  when feeding the live preview clock and audio equality before rebuilding the looped BASS track, while `PracticePreviewPlayfield`
  stages newly loaded playfields off-screen (`stagingContainer`, per-host `ISamplePlaybackDisabler`) until preroll catch-up completes
  so toggling smoothing never jumps back to loop 0 or flashes a `-1200 ms` preroll frame. Set `LOOP_MAP` to difficulty 5153815's `.osu` file to exercise its three regression cases.
- Keys while no text field is focused (`PracticeSetupOverlay.OnKeyDown`): Space play/pause, Left/Right move the playhead one beat,
  Ctrl+Left/Right to the previous/next hit object start (`tryFindAdjacentTime` over `hitObjectStartTimes`), Shift+Left/Right to the
  previous/next visible difficulty bar edge (same grid as Shift-dragging, finer when zoomed), Ctrl+Z / Ctrl+Y (Ctrl+Shift+Z) undo/redo.
  Holding an arrow (key repeat) scrubs the playfield directly (`isKeyScrubbing`, muted, no seek preroll) while playback keeps running;
  steps within 500 ms of each other while playing continue from the previous step's target (`getPlayheadNudgeOrigin`).
  In the Section start/end fields Ctrl+Left/Right steps that edge by hit object (start / end times).
- `ModPractice` / `OsuModPractice` (`PR`, `INoPerformanceMod`, `IAppliesBeforeMods`, incompatible with `OsuModTargetPractice` and `OsuModMafham` when `0502` is present):
  unrolls selected sections into a playable beatmap with looped audio and custom Practice score calculation (`round(stars^4 * notesPlayed^0.4 * rankWeight * accuracy^4)`).
- `PracticeAudioCache` renders each distinct overlap once for preview, gameplay and export. All fades except Cut and Volume Drop (`OutIn`) use
  40 ms windows every 20 ms to measure local level changes and correlation across channels. Matching audio stays at unity gain and unrelated audio
  uses equal power. Cancellation compensation is capped at 3 dB. A shared peak limiter protects stereo balance.
  High/Vocal/Bass First and Tail adapt each band separately (200 Hz and 4 kHz crossovers). High First overlaps the mids across the jump.
  The tail check still falls back to the matching 1–4 Beat fade for Beat Tail styles or Punchy for other tails if the two sides start too far apart in level.
- When `ContinueAfterLoop` is off, `VirtualLoopedWavStream` keeps up to `ModPractice.OUTRO_TAIL_MS` (30 s) of trailing audio after the last loop (clamped to the original track end, accounted for in `ClampPartsToWavCap`), with a raised-cosine `OUTRO_FADE_OUT_MS` (2 s) fade-out only when truncated before the song's natural end.
- When saving a standalone practice difficulty (`PracticeBeatmapSaver.Save`, not live `ModPractice` gameplay) with `PlayIntro` off, `VirtualLoopedWavStream` clips leading intro audio before part 1 to at most `PracticeBeatmapSaver.INTRO_LEAD_IN_MS` (15 s) with a raised-cosine `INTRO_FADE_IN_MS` (2 s) fade-in when truncated, and `PracticeBeatmapSaver.ShiftBeatmapTimestamps` shifts hit objects (and nested objects), breaks, preview time, and control points by `-TrimmedIntroMs` (preserving the active timing point's beat/measure phase and active effect/difficulty/sample states, zeroing `AudioLeadIn`, and keeping `patchsu-practice-data:` / `patchsu-practice-setup:` on the original coordinates for reopen and duplicate checks).
- Scores are saved with a variant beatmap hash (`practice:<originalHash>:<settingsDigest>`) so vanilla osu!lazer sharing the Realm
  never lists them. Shown after normal scores in the local leaderboard with mint-teal `P` + sub-rank badges (`PracticeRankBadge`, leaderboard and tooltip only; results screens show the normal grade),
  toggleable via right-click on the Selected Mods filter ("Show practice scores"), with "Use this practice" context menu action, and
  excluded from PP totals, local profiles (`0002`), PP simulation (`0006`), and PP carousel sorting (`0007`).
- Skin `BeatmapAttributeText` loop counters (`BeatmapAttributeText.PracticeLoops.cs`, enum values fixed at 1002–1005, inserted after `StarRating`
  with `Title = 5` so the hunk stays clear of 0003/0004): `{LoopsSectionDone}/{LoopsSectionAmount}` (current loop of the current part, 1-based;
  intro/gaps show 0 of the next part, outro keeps the last part's N/N) and `{LoopsDone}/{LoopsTotal}` (whole run). Read from
  `ModPractice.LastAppliedSection.TimeMap` + `IGameplayClock` via a lazily added `OnUpdate` (0004 already overrides `Update()` in this partial
  class); the text only rebuilds when a number changes. All 0 without Practice. Saved practice difficulties don't have it.
  The math lives in `osu.Game/Practice/PracticeLoopTracker.cs` (`Create(mods)`, `Update(time)` returns whether a count changed, no allocations).
- HUD loop counters `ArgonPracticeLoopCounter` (`Screens/Play/HUD`) and `LegacyPracticeLoopCounter` (`Skinning`), base `PracticeLoopCounter`
  (`ISerialisableDrawable`, `[SkinComponentGroup("Practice")]`, so not in default layouts). "Display mode" Section / Total / Both shows
  `done x total` with the skin's `x` glyph at 0.58 scale, centred (Legacy: `score-*` at 0.96 like `LegacyPerformancePointsCounter`, `x` lifted
  with a 4 px bottom margin; Argon: `ArgonCounterTextComponent` digits, wireframe slots = digits of the total on both sides, `x` at 0.85 alpha,
  "SECTION"/"TOTAL" labels, Wireframe opacity + Show label settings). In gameplay without Practice the content is hidden (alpha 0) and
  `Update()` does nothing; shown with zeros outside gameplay, in the skin editor's list (resolves `SkinEditor`) and while `SkinEditorOverlay`
  is open. Groups sort by name, so "Practice" comes after 0004's "Pause reduction patch" (0004's test no longer requires being last).
- Offset sync: `BeatmapOffsetControl` calls `PracticeBeatmapSaver.SyncOffset` inside its realm write, which copies the offset between saved
  `[Practice]` difficulties (`patchsu-practice-source:` tag) and their original (+ the original's same-audio difficulties). A new practice
  difficulty always starts with the original's offset. Settings → Patchsu → "Patch 11. Practice mode" (`PracticeSettings`) has
  "Sync [Practice] maps offset with their parent" (`Practice.SyncOffsetWithParent`, default on); off = a change made on a practice
  difficulty stays on it, changes on the original still reach its practice difficulties.

## 0012 · Map gimmicks

Our own small take on DeltaLazer's editor "gimmicks" (needs `0001a`, osu! ruleset only, applies alone and with the full stack):

- **Data** (`osu.Game/Beatmaps/Gimmicks/`): `BeatmapGimmicks` (`IBeatmap.Gimmicks`, null when the map has none; sections sorted by start,
  `ValueAt` with gradual ramps and per-stat `KeepDifficulty`, `GetPeriods(predicate)` merged time ranges) and `GimmickSection`
  (`EndTime = -1` = map end, force HD/HR/FL/etc., `RemoveSelectedMods`, `RemoveClashingMods`, `KeepDifficulty` / `KeepDiff`, HP rules,
  No miss, accuracy requirement, max 300/100/50/miss counts, slider routing structs). Stored natively in `[Gimmicks]` (`id,start,end,Key=Value|…`
  and `O,Index,Key=Value|…`). `DeltaLazerGimmicks` adds read-only import of DeltaLazer's `[BeatmapSectionGimmicks]` and
  `[BeatmapHitObjectGimmicks]` sections (HP loss fraction converted to percentage gain via `-100x`, `GradualDifficultyChangeEndTimeMs` to `GradualAt`,
  `FlashlightRadius / 125f` to `FLSize`, `EnableNoMissedSliderEnd` to `NoSliderBreak`, `KeepDifficultyOverridesAfterSection` to `KeepDifficulty`,
  object matching by `StartTime` + 1-based combo index + stack order, `IsFakeNote` + `FakePunishMode=Miss` (without `FakeAutoHitOnApproachClose=True`) circles to `IsDecoy` and other fake
  notes/sliders to `IsFakeNote` with `PlayFakeHitsounds` mapped from `FakeAutoHitPlayHitsound` -> `FakePlayHitsound` -> `true`); saving always writes native `[Gimmicks]`. `BeatmapConverter` copies `Gimmicks`, `EditorBeatmap` passes it through to the playable beatmap.
- **Mods**: `Ruleset.ApplyGimmickMods(beatmap, mods)` (osu!: `OsuGimmickMods.Apply`) is used only by `Player` for `GetPlayableBeatmap`,
  `CreateDrawableRulesetWith`, the `IApplicableToScoreProcessor` / `IApplicableToHealthProcessor` loops, and gimmick-only `IApplicableToTrack`
  mods in `OnEntering`, and by `DifficultyCalculator.preProcess` for the beatmap build.
  Scores, HUD, `GameplayState.Mods` keep the selected mods. A section forces a mod on players without it, or removes it from players who
  have it when `RemoveSelectedMods` is on. A forced mod a selected one can't be combined with (`IncompatibleMods` either way, the same mod never
  clashes, NC counts as DT and DC as HT, `SpeedMul` speed never clashes) is dropped from its section, unless the section has "Remove clashing mods
  from player" (`RemoveClashingMods`, key `RemoveClashing`): then `OsuGimmickMods.resolveClashes` (`OsuGimmickMods.Clashes.cs`, run first by every
  public entry point) keeps it and adds `ClashRemoval` sections (Invert-only copies over the section) removing the clashing selected mods there.
  HD↔TC, Mafham over HD/TC/OE, SG↔AL and speed↔speed need no removal section (their own code already turns the selected one off). Selected mods
  that can't be limited to periods (AT, CN, NF, MH, ST, ...) still block the forced mod. `ClashRemoval` also removes a selected EZ (Invert can't),
  and `OsuModSectionDifficulty` gets the selected mods without the replaced ones. Selected HD/FL/SG/AL/CC/ME/HS instances are changed in place (`ActiveAt` / `ActivePeriods`) so
  Classic / 0005 replay toggles keep working; forced ones are new instances (forced FL has fixed size).
  Hard Rock and optional One Eye (`OE`, when `0500` is present) are applied per object in `OsuModSectionDifficulty` (System mod `GSD`):
  flips affected objects and re-applies defaults with section CS/AR/OD/tick rate, HR, and OE (applied last) before post-processing, and
  gives HR/section HP drain via `OsuHealthProcessor.DrainRateAt`.
  Section / per-object CS, AR, OD and HP ranges come from `GimmickDifficultyLimits` (editor boxes, gameplay, SR/PP, drain table):
  lazer's (CS/OD 0-11, AR -10-11, HP 0-10), or `0013`'s `PatchsuDifficultyLimits` under `#if PATCHSU_EXTENDED_DIFFICULTY`, always on in gimmicks
  (osu! OD limits, negative values included; the passive drain table starts at the HP minimum).
  Optional Patchsu mods (`OE`, `ME` with `METempo`, `HS` with `HSBank`/`HSNoteSamples` from `0500`; `CC`, `MH` with `MHBrightness`/`MHFirstApproach`/`MHBreakApproach`/`MHPauseApproach` from `0502`) are resolved dynamically
  by type name at runtime: when absent they default to no effect in gameplay and stay hidden in `GimmickModSelectOverlay`, while `GimmickSection`
  and `GimmickSectionToolboxGroup` preserve their flags/settings in `[Gimmicks]` on load/save.
  Mafham (`MH`) is forced per section (no `Invert` support; `ForcesInvertibleMods` hides the Invert checkbox when only `MH` is forced), fades in right at `section.StartTime`, overrides forced `HD`/`TC`/`OE` (player-selected ones only with `RemoveClashing`) during the Mafham section (restoring them outside), prebakes via `PlayerLoader` (`Player.LoaderPreparationMods` exposes `gimmickMods` and marks `IPreparesInPlayerLoader.PreparedByLoader`), and zeros per-object `Reading` difficulty inside Mafham sections (`OsuGimmickMods.MafhamAt`).
  Speed mods (`DT`, `NC`, `HT`, `DC`, `WU`, `WD` with `SpeedRate`, `SpeedStart`, `SpeedEnd`, `SpeedPitch`, `Gradual`/`GradualAt`, and
  optional `SpeedMul` multiply toggle; a different selected speed mod is overridden only with `RemoveClashing`) run through `OsuModSectionSpeed` (System mod `GSS`): modulates delta `Frequency`
  and `Tempo` on `AdjustmentsFromMods` without mutating `ScoreInfo.Mods`, clamps multiplied rates to `[0.25, 4.0]`, adds a period-gated
  `GimmickNightcoreBeatContainer` for forced NC (or mutes a selected NC's drum beat when inverted/overridden without editing `ModNightcore.cs`),
  and feeds per-object `clockRate` + monotonic cumulative `DifficultyHitObject.StartTime` into `OsuDifficultyCalculator`.
- **Other mods** (`GimmickSection.Mods`, `.osu` key `Mods=`: an `APIMod` JSON list, `|` written as `\u007c`; `ParsedMods` cached, broken
  JSON / unknown acronyms ignored but kept on save): `OsuGimmickMods.Extra.cs` forces each mod with its settings where the latest started
  section having it decides (`extraMods`), or with Invert replaces the selected mod by a copy active outside the removing sections (`Apply`
  drops the replaced selected mod; NF and EZ can't be inverted). `gateOf(acronym)` says how a mod is limited to its periods, and
  `GimmickModSelectOverlay.IsExtraMod` offers the same set in the editor: MR/DY/RS/SL/SA/SP wrapped in `GimmickSectionMod` (applies the mod to
  sub-beatmaps of consecutive objects inside the sections, forwards `IBeatmapVariant`); TR/WG/SI/GR/DF through `ModWithVisibilityAdjustment.ActiveAt`;
  SO, RX, AP, NF, EZ, BL, BR, NS, BM, MG, RP, DP, AD, FR, SY, MU, BU, AS as `Gimmick<Mod>` subclasses re-implementing the mod's interfaces
  (per object by `ActiveAt`, per frame by the clock, screen-wide ones faded 200 ms with `GimmickPeriods`); DY/RS/SL/SA/SP only when `0500` is in.
  Classic (CL) can't be forced. Forced mods implement `IGimmickSectionMod`, so `Player.Gimmicks` applies their `IApplicableToPlayer` / `IApplicableToHUD`.
  RX/AP sections give no difficulty (`NoDifficultyAt`, skipped like decoys in `CreateDifficultyHitObjects`), forced EZ is per object in
  `OsuModSectionDifficulty` (states by HR/OE/EZ bits) and the timeline; Muted and Adaptive Speed don't change difficulty.
  Forced Relax only acts without a replay or with a legacy one (`OsuModRelax.SetGimmickActive`), forced Autopilot plays its own frames.
  Known limit: seeking back over objects outside a Bubbles section can make Bubbles remove an earlier bubble early.
- **Classic health**: maps whose sections have HP rules, drain or No Fail keep the ruleset's health processor over Classic's
  (`Player.gimmicksNeedRulesetHealth`, one line in `Player.cs`).
- **Files**: `OsuGimmickMods` is split into `OsuGimmickMods.cs` (Apply) and `.Extra`/`.Flashlight`/`.Input`/`.Optional`/`.Speed`/`.Timeline`/`.Visibility`.
- **Flashlight** fades in/out with absolute-time transforms (200 ms) on the flashlight drawable, no per-frame work, seek safe.
- **Star rating**: forced HD is per object in `Reading` (`OsuGimmickMods.HiddenAt`), forced Mafham zeros per-object reading difficulty (`OsuGimmickMods.MafhamAt`);
  forced FL sections add a `GimmickFlashlight` skill counting only objects inside them (`OsuGimmickMods.FlashlightAt`, replaces any `Flashlight`).
  `BeatmapDifficultyCache.computeDifficulty` builds its cached playable beatmap with `Ruleset.ApplyGimmickMods` (on cloned mods, as `Apply`
  sets up selected mods) because the calculator reuses that beatmap; before, song select lost section CS/AR/OD/HR (7.93* vs 10.96*).
- **PP**: `OsuRuleset.CreatePerformanceCalculator` is `OsuGimmickPerformanceCalculator`. `OsuGimmickDifficultyCalculator.CreateDifficultyAttributes`
  tags attributes of gimmick maps (`ConditionalWeakTable`, `TryGetTiming`) with a `GimmickTiming` (OD, AR, clock rate) giving the objects' average
  real-time great window and approach time after each section's speed/difficulty (prefix sums, so timed attributes stay O(1) per object).
  The PP calculator then judges a reused substitute `ScoreInfo` whose speed/difficulty mods are replaced by a private `GimmickClockRate` mod
  plus that OD/AR, adding `OsuModFlashlight` when `FlashlightDifficulty` exists. Untagged attributes (maps without gimmicks) take the normal path.
- **HP / fail rules**: `OsuRuleset.CreateHealthProcessor` is always `OsuGimmickHealthProcessor` (does nothing extra without HP rules).
  Delta semantics: positive HP values drain unless Reverse HP; HP start / cap folded into the increase so rewinding restores health; skipped
  while simulating; No drain through `DrainingHealthProcessor.GetNoDrainPeriods`. Fail rules use `FailConditions` (No miss, count limits,
  accuracy checked when the section's last judgement is in), so No Fail skips them like any fail.
- **Gameplay HUD** (`GimmickGameplayTimeline`, `GameplayGimmickDisplay`, `GimmickModDisplayController`, `HUDOverlay`, `ModDisplay`):
  `Ruleset.CreateGimmickTimeline` (osu!: `OsuGimmickMods.CreateTimeline`) precomputes merged effective mod intervals, mod-change timestamps,
  and a zero-allocation section-difficulty evaluator (covering static & gradual CS/AR/OD/HP/TickRate and HR/OE, ignoring per-object overrides).
  `GameplayGimmickDisplay` is a skinnable `ISerialisableDrawable` in `GlobalSkinnableContainers.MainHUDComponents`, listed in its own
  `[SkinComponentGroup("Map Gimmicks")]` skin editor section (placed by default in
  top-left of Argon, Triangles, and Legacy skins via its `GameplayGimmickDisplay(Vector2 defaultPosition)` ctor, draggable/configurable in the Skin Editor with sample preview when editing; hidden and
  excluded from `TopLeftElements` layout on non-gimmick beatmaps). On gimmick beatmaps it stays persistent: dimmed to 30% opacity when idle
  (showing the next gimmick title + `Next in: M:SS`, or `Gimmick` + `None` when none remain), and at 100% opacity when active with rows for
  section name (fallback `Gimmick`), `Mods:` (forced mod acronyms and `-Acronym` for removed selected mods, hidden when none), `Difficulty:`,
  `HP Rules:`, `Fail on:` (short `GimmickSectionState.FormatFailRules` items: `miss`, `SB`, `sec acc <X%`, `acc <X%`, `>N 100s`, `>N misses`), and `Ends in: M:SS` (fixed-width digits + 140px min panel width so timer ticks never resize the box) plus a bottom
  section progress bar. An ended section stays shown at full opacity for 1 real second (`GimmickSectionState.HOLD_DURATION`) before
  dimming, so small gaps between sections bound to notes don't flicker. `GimmickSectionState` holds the section lookup and value formatters,
  shared with `BeatmapAttributeText.Gimmicks.cs` (hooked by one guarded `case … when isGimmickAttribute(…)` per switch, placed away from the
  0003/0004/0011 cases so the strict full-stack apply keeps working), which adds Attribute values `GimmickSectionMods`/`Difficulty`/`HPRules`/`FailRules`/`Timer`/
  `Progress`/`Name` (fixed 1006–1012, declared after `Creator`; `Length = 9` keeps upstream numbers; `GimmickSectionName` is the active section's name,
  or the next one's while idle): same texts without the panel prefixes, timer
  label `Gimmick ends in` / `Next gimmick in`, empty without gimmicks; polls via `OnUpdate +=` (no `Update` override, 0004/0011 own those
  names) and calls `updateText()` only when a shown value changes.
  `GimmickModDisplayController` independently drives `HUDOverlay.ModDisplay` around mod changes (forced or inverted, including
  HD/TC/HR/FL/SG/AL/OE/CC/ME/HS/MH and DT/NC/HT/DC/WU/WD): fades in 2.5 real seconds before each change, waits 500ms, then incrementally slides
  incoming mod icons in via `ModDisplay.TransitionMods` (with smooth `LayoutDuration`/`AutoSizeDuration` reflow and no `Clear()` wipe) and
  blinks incoming/outgoing icons until activation, slides deactivated icons out at the change timestamp, holds for 2.5 real seconds, then fades
  out (stays visible and seek-synced in replays without mutating `ScoreInfo.Mods` or `SelectedMods`). Expanded while shown in play and contracted
  only once faded out (`FadeOut(…).OnComplete`), always expanded while watching, so icons never visibly squeeze together after a change. It reads
  `GimmickGameplayTimeline.DisplayModIntervals` / `DisplayModChangeTimes` (not the raw intervals): mod on-periods shorter than
  `MIN_DISPLAY_DURATION` (1s) are extended up to 1s and gaps under 1s between periods of the same mod are bridged (unless another variant of
  that acronym is in between), then remaining intervals under 1s merge into the next one, so tiny sections don't make icons jitter.
- **Editor** (`GimmickSectionToolboxGroup`, last group of the osu! right toolbox): section dropdown, Add here / Remove, name, start/end
  (+ "at current time"), force toggles, "Remove them if selected", HP rules / accuracy / count limit groups. Every edit is one undo step
  (`BeginChange`/`EndChange` + `EditorBeatmap.NotifyGimmicksChanged()`); undo/redo re-reads the section text in
  `LegacyEditorBeatmapPatcher` only when it changed. `EditorBeatmap.SelectedGimmickSection` is shared by the toolbox and the timelines.
  `GimmickSectionListToolboxGroup` summarises each section with every forced mod (HD/TC/HR/FL/SG/AL/OE/CC/ME/HS/MH and the speed mod) and
  difficulty values.
  The Gimmicks tab is `EditorScreenMode.Gimmicks`, opened with F6 (`GlobalAction.EditorGimmicksMode = 10000`, fixed far from the enum end
  because realm stores bindings by number and forks like Ritsu append their own actions there; editor bindings win over Now Playing's F6).
- **Gimmicks tab sidebars** (`GimmicksScreen` → `HitObjectComposer.CreateLeftSidebar` / `CreateRightSidebar`, which return the groups
  themselves so `ExpandingToolboxContainer` anchors the hovered group like Compose): left is 200 px expanded (same as Compose) with "create"
  (`GimmickSectionListToolboxGroup(buttons: true)`, two Compose-style icon buttons, "Add"/"Remove" when contracted), "duration" (Basics part)
  and "list"; right is 250 px. Both contract to 120 px (`TOOLBOX_CONTRACTED_SIZE_RIGHT`) when "contract sidebars" is on or the window is
  narrower than 1.7:1. Contracted, each settings group swaps its fields for `GimmickContractedSummary` lines (like lazer's
  `ExpandableSlider.ContractedLabelText`: only set values, e.g. `CS: 4.7`, `Miss: -5%`, `No SB`, dimmed `none` otherwise; rebuilt only on
  refresh, labels reused). The full settings keep their expanded width (`toolboxWidth - 20`) while hidden, because text boxes only re-scroll
  on text change and would stay scrolled if filled while narrow. List rows show number + name when contracted, and the list implements
  `ExpandingToolboxContainer.IHasScrollAnchor` (one-line hook in `ExpandingToolboxContainer`) so the hovered row, not the group top, stays put.
- **Timelines**: `TimelineGimmickSectionDisplay` / `TimelineGimmickSection` in the gimmicks tab timeline (like `TimelineBreakDisplay`: only
  visible sections, low-alpha coloured box, drag handles for start/end snapped, click selects and still lets hit object clicks through, no
  context menu so right-clicking objects inside a section keeps working), `GimmickSectionPart` in the summary timeline (thin bar above kiai).
  On the gimmicks tab timeline (`TimelineBlueprintContainer(composer, gimmickMode: true)`), `TimelineHitObjectBlueprint` replaces the pink
  hitsound markers (`SamplePointPiece` / `NodeSamplePointPiece`) with a plain 12x12 green `GimmickPointPiece` dot (`colours.Green1`) shown
  only under notes with a non-empty `HitObject.Gimmick`. Clicking the dot opens `GimmickPointPiece.GimmickEditPopover`, which shares
  `HitObjectGimmickSettingsFlow` with `HitObjectGimmickToolboxGroup` to edit that note (or the current selection if the note is selected).
- **Per-object gimmicks** (`HitObjectGimmick`, stored in `[Gimmicks]` as `O,Index,Key=Value|…`): `HideApproachCircle` (`NoApproach`),
  `ForceHidden` (`HD`, circles and sliders, applies full Hidden fade-out per object including on fake sliders, in gameplay, reading difficulty, and editor preview),
  `IsFakeNote` (`Fake`, circles and sliders, mutually exclusive with `IsDecoy` and `RequiredKey`; visual-only normal-coloured note that ignores
  player input and hit policies so stacked real notes remain hittable, uses `IgnoreJudgement`, auto-hits at approach close with optional hitsounds
  controlled by `PlayFakeHitsounds` — default on, serialized as `FakeHitsounds=0` when muted, gated in `DrawableHitObject.PlaySamples()` and inherited by nested slider objects, with an expanding `Play hitsounds` checkbox under `Fake note (auto-hit)` in `HitObjectGimmickSettingsFlow` — and is skipped
  by combo numbering, stacking, scoring, health/drain, autoplay, Relax, InputBlockingMod, and difficulty calculation),
  `IsDecoy` (`Decoy`, circles only; normal circle appearance that holds red for the first 15% of `TimePreempt` then smoothly eases into
  its real combo colour over 95% of `TimePreempt` with `Easing.InOutSine` via `AccentColour` transforms in `DrawableHitCircle`, with
  matching preview in `SuppressHitAnimations`; clicking counts as `Miss`, ignoring fades out safely), `RequiredKey` (`Key=Left` / `Key=Right`,
  circles and slider heads only, mutually exclusive with `IsDecoy`; restricts clicking to `OsuAction.LeftButton` (K1/M1) or
  `OsuAction.RightButton` (K2/M2) and turns wrong-key presses into `r.Judgement.MinResult` while leaving slider body tracking unaffected;
  renders a vertical 50/50 split with green on the allowed side and red on the miss side across Argon, Triangles and Legacy hit circles,
  slider heads and approach circles via `RequiredKeyVisuals` (`Apply` swaps a normal sprite for a lazily created `SplitTextureSprite`) without
  splitting combo numbers or overlays; both approach circles derive from `RequiredKeyApproachCircle` (stands in for their `Sprite` base:
  `Texture` and a hiding `new Colour` go to the inner normal sprite, so upstream's accent colour line stays unchanged). Autoplay
  (`OsuAutoGenerator.Gimmicks.cs`) and Relax (`OsuModRelax.Gimmicks.cs`) press the required key through one-line hooks, and `InputBlockingMod` (Alternate/SingleTap) allows the note's mapped key without breaking the mod's
  `LastAcceptedAction`), per-note `CS`/`AR`/`OD` overrides,
  and `HPLoss` (`-100` to `100` percent of full HP on hit; positive drains, negative heals while respecting section `HPCap`). Builds and
  tests standalone without `0500`.
- **Editor live preview** (`osu.Game.Rulesets.Osu/Edit/OsuGimmickEditorPreview.cs`, enabled via `HitObjectComposer.PreviewGimmicks = true`
  in `GimmicksScreen` only; Compose stays unmodded): clones `EditorBeatmap.PlayableBeatmap` hit objects 1-to-1 into a preview `OsuBeatmap`
  so saving, undo/redo and switching tabs never mutate `EditorBeatmap`. Reuses `OsuGimmickMods.Apply` and `OsuModSectionDifficulty` to
  preview section mods (HD, No approach, TC, HR vertical flip + CS/AR scaling, FL at `OverlayAlpha = 0.3f` following the invisible autoplay
  cursor with `FLSize` / `FLFadeIn` / gradual ramps; forced Blinds at 30% too, `PreviewOsuModBlinds` adding its overlay once the preview has objects; sections with "Invert if player has it" (`RemoveSelectedMods`) are previewed without their forced mods through `GimmickSection.WithoutInvertibleMods()` copies), section difficulty (`CS`, `AR`, `SliderTickRate`, gradual ramps) and per-object
  `CS` / `AR` / `NoApproach` / `Decoy` / `RequiredKey` (all per-note visuals are gated by `HitObjectComposer.ShowsHitObjectGimmicks`, true only
  for `OsuGimmickHitObjectComposer`, so the Compose tab shows notes like vanilla) live on `GimmicksChanged` / `BeatmapReprocessed` / object edits without recreating the drawable
  ruleset. `EditorBlueprintContainer` / `ComposeBlueprintContainer` map between playfield preview objects and real `EditorBeatmap` objects,
  selection blueprints track the preview object's position/scale while keeping playfield dragging/slider editing disabled on the Gimmicks
  tab, and editor hit-marker alpha overrides are skipped on objects under HD/TC. Both osu! gimmick blueprints use
  `GimmickHitCircleOverlapMarker` (upstream `HitCircleOverlapMarker` logic plus a ring split into K1/K2 halves via
  `RequiredKeyVisuals.GetHalfColours`), so the post-hit ring of required-key notes keeps the split instead of the combo colour.
- **Beatmap carousel indicator** (`BeatmapGimmickCache`, `PanelGimmickIcon`, `PanelBeatmap`, `PanelBeatmapStandalone`):
  `PanelGimmickIcon` wraps each panel's ruleset `ConstrainedIconContainer` at the same horizontal width (`9px` on `PanelBeatmap`, `12px` on
  `PanelBeatmapStandalone`) and places two `FontAwesome.Solid.Star` icons (`7px` / `9px`) above and below it in the same difficulty text colour
  whenever the beatmap contains gimmicks (zero draw cost and identical bump width on normal maps). `BeatmapGimmickCache` caches the result
  per `Storage` (`ConditionalWeakTable`) keyed by `BeatmapInfo.Hash` (so editor saves automatically re-check) and scans `.osu` streams on a
  single-threaded `ThreadedTaskScheduler` for `[Gimmicks]`, `[BeatmapSectionGimmicks]`, or `[BeatmapHitObjectGimmicks]` without decoding the beatmap.
- Tests: `tests/MapGimmicksTest.cs` (format round trip (including extended map and section AR together with 0013), lookup/periods, forced/removed mods, HR flip + CS/AR, HD fade, star rating, No miss,
  count limit + rewind, accuracy, HP values, undo patcher, per-object gimmicks including negative `HPLoss` healing + `HPCap`, forced FL/DT
  PP equal to selecting FL/DT, no timing for maps without gimmicks), `tests/TestSceneGimmickDifficultyCache.cs` (headless: song select
  star rating through `BeatmapDifficultyCache` equals the calculator's on a CS 9 section map),
  `tests/TestSceneGimmickPointPiece.cs` (Compose keeps hitsound markers, Gimmicks tab shows green dots only on modified notes, clicking opens
  the gimmick settings popover for single/selected notes, decoy red-to-combo-colour approach animation), and
  `tests/TestSceneGimmickEditorPreview.cs` (live section CS/AR/tick rate, per-object CS/AR, gradual CS, HR flip + blueprint selection without
  mutating `EditorBeatmap`, HD/NoApproach/TC visibility & hit-marker suppression, Invert sections not previewing their HD, 30%-dimmed FL schedule and Blinds, object add/remove, `RequiredKey`
  split preview and mutual exclusion with `Decoy`),
  `tests/TestSceneRequiredKeySkins.cs` (split circle + approach circle in every `OsuSkinnableTestScene` skin, plain circles unsplit),
  `tests/TestSceneRequiredKeyGimmick.cs` (circle & slider head hit/miss by key, Classic slider head `LargeTickMiss`, early wrong-key press
  safety, Autoplay, Relax, Alternate, SingleTap), and
  `tests/TestSceneGameplayGimmickDisplay.cs` (skinnable registration/roundtrip, 30% idle next-gimmick state, fixed width across timer ticks,
  `Mods:`/difficulty/HP/fail/Ends-in readout, live gradual ramps, per-object isolation, 500ms-delayed `ModDisplay` slide-in/blink/slide-out,
  0-mod transitions, invert/speed mods, overlapping sections). Test beatmaps
  built from `HitCircle`s share objects between `GetPlayableBeatmap` calls, so each build uses a new beatmap.
  `tests/GimmickExtraModsTest.cs` (`Mods=` round trip, broken/unknown mods, MR + HR + Invert, decoys, RS keeps the working beatmap, SL/SA/SP,
  RX/AP and EZ star rating, timeline EZ/MR, FR), `tests/TestSceneGimmickExtraMods.cs` (each drawable / per-frame mod only in its section,
  NF and Classic health; replays rather than Autoplay where a mod can't be forced with it, headless gameplay time jumps ~200 ms per test frame),
  and `tests/TestScenePanelBeatmapGimmick.cs` (stream scanner for Patchsu + DeltaLazer formats, stars on `PanelBeatmap` and `PanelBeatmapStandalone`,
  unchanged bump width, panel recycling, cache hits, and hiding stars after gimmick removal).

## 0013 · Extended difficulty

Pushes osu!lazer's difficulty limits past 10 / 11 while keeping vanilla linear formulas intact (needs `0001a`, standalone, no `0002` dependency).

- `osu.Game/Beatmaps/PatchsuDifficultyLimits.cs` holds the linear ceilings and helpers, and `Directory.Build.props` defines `PATCHSU_EXTENDED_DIFFICULTY` so other optional patches (such as `0012-Map-Gimmicks`) can adopt these limits inside `#if PATCHSU_EXTENDED_DIFFICULTY` without depending on `0013`.
- Difficulty Adjust (`DifficultyBindable.ExtremeLimits` / `ExtremeMinValue` / `ExtremeMaxValue`, `ModDifficultyAdjust.ExtremeLimits` toggle next to `ExtendedLimits`):
  - CS (osu!, catch): `-10..12.0` (linear radius hits 0 at `12.14`).
  - AR (osu!, catch): `-20..12.9` (linear preempt hits 0 ms at `13.0`; `12.9` = 15 ms, `-20` = 4200 ms, shown in `ApproachRateSlider.TooltipText`).
  - HP (all rulesets): `-1.6..63.3` (`-1.6` reaches 0 miss drain; passive drain caps at `14.0`; miss penalty hits `-1.0` at `63.3`).
  - Extreme OD (Difficulty Adjust only): osu!std `-20..19.9` (`-20` = `399.5 ms` MEH vs `400 ms` MISS; `19.9` = `0.5 ms` MEH), taiko `-20..18.1`, mania `-20..50.3`.
- Beatmaps and editor (`*DifficultySection.cs`, `LegacyDecoder`, `LegacyBeatmapDecoder`, `LegacyBeatmapEncoder`):
  - Beatmap / editor / mod clamp keeps osu!std OD in `-7.4..13.1` (taiko `-7.4..16.3`, catch `-20..12.9`, mania `-15..21.3`), CS `-10..12.0`, AR `-20..12.9`, HP `-1.6..63.3`.
  - Editor Difficulty setup adds an `"Extended limits"` `FormCheckBox` (auto-checked when opening an extended map so values aren't truncated).
  - `FormSliderBar` also moves its default tick on `MinValueChanged` / `MaxValueChanged` (lazer only did it on `DefaultChanged`), so the tick stays at the default when the toggle changes the range.
  - `[Difficulty]` stays clamped to `0..10` (or mania key count `1..18`) for vanilla osu!lazer compatibility; out-of-range stats are written to `[PatchsuDifficulty]` right after `[Difficulty]`. Normal `0..10` maps omit `[PatchsuDifficulty]` and stay byte-identical.
  - `Section.PatchsuDifficulty` is inserted right after `Section.Difficulty` (avoiding collisions with `0012`'s `Section.Gimmicks`).
- **Past-limits chevron**: `StarRatingDisplay` shows a 7px `FontAwesome.Solid.AngleDoubleUp` (star text colour, in a `FillFlowContainer` with the text,
  `Alpha = 0` otherwise) when `StarDifficulty.PastLimits` (`init` property) is set. `BeatmapDifficultyCache.computeDifficulty` sets it from the playable
  beatmap it already builds: `PatchsuDifficultyLimits.IsPastLazerLimits(playable, rulesetId)` checks the difficulty after mods against vanilla lazer's
  Difficulty Adjust "Extended Limits" (`LAZER_EXTENDED_*`: CS/OD/HP 0-11, osu! AR -10-11, catch AR 0-11, mania OD -15-15, taiko ignores CS/AR,
  mania CS = keys; speed mods don't count). Mods giving objects their own difficulty report instead via `SetObjectsPastLazerLimits(playable, bool)`
  (`ConditionalWeakTable`): 0012's `OsuModSectionDifficulty` does under `#if PATCHSU_EXTENDED_DIFFICULTY` (`checkPastLimits`: each real object's
  CS/AR/OD after section/per-object values and mods, plus its section HP; decoys and fake notes skipped). Only cache-computed pills show it (online
  `StarDifficulty(stars, combo)` never does).
- Safety clamps:
  - `ModHardRock` and ruleset subclasses use `PatchsuDifficultyLimits.ApplyHardRock`: normal `<= 10` maps stay 100% vanilla (capped at `10`), negative AR stays unchanged, and `> 10` values are preserved clamped to the safe beatmap ceiling instead of lowered to `10` or multiplied past zero.
  - `OsuHitObject`, `CatchHitObject`, `CatchDifficultyCalculator`, `OsuDifficultyHitObject`, `SpeedEvaluator`, `RhythmEvaluator` (osu! and taiko), `OsuPerformanceCalculator`, `BarHitErrorMeter`, `LegacyBarHitErrorMeter`, and ruleset attribute tooltips guard against `<= 0` radius, preempt, and hit windows (tooltips show `"Impossible"` instead of negative `±-` ms).

## 0500 · Ritsu mods

Gameplay mods ported from [Ritsu](https://github.com/Azuuryy/ritsu) (by Azuuryy; Modosu by Azuuryy, MOsu by p-720). osu! ruleset only,
acronyms kept as in Ritsu.

| Type | Mods |
|---|---|
| Difficulty reduction | Streamline (HST) |
| Difficulty increase | Miss Challenge (MC), No Sliding (NL), One Eye (HFR), Decoy Circles (DCY), Reversed Sliders (RSL) |
| Conversion | Circle Generation (CG), Spacing Adjust (SA) / Spacing Overtime (SOT) |
| Fun | Metronome (ME) |
| System | Phrase Mirror (PMR), Echo (ECH), Swing (SWG) |

Ranked (`Mod.Ranked => true`): Miss Challenge, One Eye, Hit Sounder, Pitch Adjust.

Patchsu additions: No Sliding length threshold, and scores saved with an unresolved mod (`XX??`)
resolve to the real mod, as do old acronyms of renamed mods (DCY, HST, HFR, RDV2, RSL, SOT). Own mod icons for Decoy Circles, Miss Challenge and No Sliding (`ritsu-*.png`). Not ported: Directional Flicks, Spacing Adjust replay panel. `0500` looks up `OsuModRandomV2` (`0501`) and `OsuModMafham` (`0502`) dynamically via `OsuModBeatmapVariant.OptionalTypes` so `0500` builds cleanly with or without `0501`/`0502`/`0005`. Compatibility (2026-12-04 pass): `OsuModBeatmapVariant` only excludes `CircleGeneration` and `TargetPractice` (they replace the map) plus the order-dependent variant pairs in `conflicting_variant_pairs`; Mirror, Random, Spacing Adjust/Overtime, Random V2 and No Sliding are allowed with every variant. Order is fixed through `IAppliesAfterMods` (0001a): variants apply after `NoSliding` (same stage), `DecoyCircles` after `OsuModRandom` / `SpacingAdjust` / `SpacingOvertime` / `OsuModRandomV2`, `HitSounder` after `CircleGeneration` / `TargetPractice` (their new circles get key-press hitsounds too). `LegacyHitPolicy` (Classic note lock) skips `DrawableDecoyCircle` like `StartTimeOrderedHitPolicy`, so `DecoyCircles` + Classic is allowed. Still excluded: `DecoyCircles` + Relax / Traceable / Mafham, `CircleGeneration` + `StrictTracking` (kickslider tails are not `StrictTrackingDrawableSliderTail`, `.First()` throws), `NoSliding` + Target Practice, `MissChallenge` + Perfect / Sudden Death / Target Practice, `HitSounder` + Autoplay (Cinema) / Relax, `SpacingAdjust` + `SpacingOvertime`, both + `OsuModRandomV2`. `CircleGeneration` + Hard Rock and Pitch Adjust + Adaptive Speed are allowed now. Kept compatible by earlier maintainer decision (`ModCompatibilitySyncTest`): Circle Generation with Target Practice / Random / Random V2 / No Sliding / Mirror / Spacing Adjust/Overtime / Hit Sounder, Spacing Adjust/Overtime + Target Practice, Random V2 + Random, Mafham + Target Practice.
The Modosu-derived files are **GPL-3.0** (`LICENCE-Modosu.txt` is added by the patch).

Also includes **Hit Sounder** (HS, osu!) and **Pitch Adjust** (PA, all rulesets), with their own mod icons (`ritsu-*.png`, embedded in osu.Game). Hit Sounder plays hitsounds on key presses and takes them off what you click: `HitCircle.Samples` and, for sliders, `Slider.HeadCircle.Samples` (the head plays `NodeSamples[0]`, so clearing `Slider.Samples` would not mute it). `Slider.Samples` is kept so slider ticks and the sliding sound still play; repeats and slider ends keep their own hitsounds. Its `HitSoundPlayer` sits in `KeyBindingInputManager` (outside the playfield), so it caches the playfield as `IPooledSampleProvider` to reuse pooled samples instead of creating one per press. Both `OsuModMetronome` and `OsuModHitSounder` expose an optional `IReadOnlyList<Period>? ActivePeriods` property (using vanilla `osu.Game.Utils.Period`, so `0500` builds with or without `0012`) to support per-section gimmick gating.

**Streamline** (`OsuModHalfStream`, SL) cuts runs of 1/4, 1/6, or 1/8 circles (at least `max(7, burst + skips + 1)` notes, using proportional step tolerance `min(step * 0.12, clamp(step * 0.1, 3, 10))` and per-interval midpoint timing point lookup so integer-rounded timestamps and mid-stream redlines including BPM rescaling do not split runs; trailing sliders stay attached) into
groups: "Burst size" notes kept, then "Beat skips" notes removed, repeating. Burst size 0-16, 0 = Auto (default): the map's
most common burst length among 1/4, 1/6, or 1/8 runs of 3-6 circles (ties go to the shorter one, no bursts -> 3); Beat skips 1-8 (default 1).
Shorter runs are untouched. A removed note's new combo moves to the next kept note (or the object after the run, never a spinner).
Old Streamline replays (keep every other note) are not kept: maintainer decision, the mod was only played locally.

Visual mod setting tooltips (`RitsuModSettingPreviews.cs`, wired through `0001a`'s `IHasModSettingPreview`): live hover/drag Argon previews for
Streamline (`BurstSize` and `BeatSkips`, capped to 10 visible slots with inline ellipses at high values; Auto resolves the selected beatmap's real 3-6 burst length via a 1-entry `WeakReference<IBeatmap>` cache so `Auto (N)` and the diagram match the active map), No Sliding (`Conversion` with `[Description]` labels
"Head only"/"Head and tail", `Target`, `ShortSliderThreshold`, `StopConvertingThreshold`, `BeatDivisor`, `DeathstreamsSlowingDown`, `FastPartsSlowingDown`),
Decoy Circles (`Style`, `Marking`, `DecoyNumber`, `MatchComboNumber`, aligned directly under Note 2), Spacing Adjust (`ObjectSpacing`, `MaximumJumpDistance`),
Spacing Overtime (`StartSpacing`, `EndSpacing`), and Circle Generation (`Kickslider`).

## 0501 · Random V2

Conversion mod **RandomV2** (`V2`, legacy acronym `RDV2`, osu! ruleset only), separated from `0500` into its own optional patch (`needs`: `0001a`, `0001`). Optionally looks up `OsuModBeatmapVariant` (`0500`) to mark variant mods incompatible when `0500` is also applied. Own mod icon (`ritsu-randomv2.png`) and **GPL-3.0** `LICENCE-Modosu.txt` (shared cleanly if combined with `0500`). Not ported: RandomV2 replay panel.
Score multiplier matches vanilla `OsuModRandom` (`0.7x`), and `fitPattern` keeps reshaped patterns within the `[0..512, 0..384]` playfield.
RandomV2 settings are reordered (`OrderPosition`: spacing, angles, patterns, Seed last) and reworded, with readable pattern names in `SettingDescription`. "Angle style"
(Random / Star / 45° / 90°, `AngleStyleSetting`) replaces the "Custom angle" toggle: it drives the still saved `CustomAngle` +
`Angle` (Random = `CustomAngle` off, or on with `AngleEnum.Custom` while patterns are selected; picking a pattern turns it on), so
old scores/replays keep their settings and maps (`RitsuVariantOutputTest` dump identical). Sharpness sliders show only for Random;
"Pattern mode" dropdown (one list / per note type, copies the selection when switching) replaces "Separate pattern selections";
Mirrored / Progressive show only with a pattern selected. Hover previews (`OsuModRandomV2.Previews.cs`, built on `0001a`'s shared `ModPreviewTooltip`
with `AnimateTransitions = true`, vanilla tooltip `Gray3` surface, and `CultureInfo.InvariantCulture` formatting): rhythm rows for Jump / Stream spacing,
the Equalize toggles and Stream threshold (sliders update while dragging via `OsuSliderBar<T>` forwarding), angle path, each pattern's shape, mirrored pair,
and stacks. `ModPreviewTooltip` animates between contents (reuses `ArgonPreviewCirclePiece`s by index, new ones grow in, extra ones shrink out and expire,
`AnimatedPreviewLine`s track their two circles). Pattern checkboxes are sorted alphabetically column-down (`patterns_by_name`, keeping bit indices `0..15` untouched for saved scores/replays and RNG, with `formatPatternMask` using the same alphabetical order) and use padding instead of flow spacing, so moving between them never falls through to the "Patterns" tooltip.
Settings are split under section headers "Randomize" (spacing, threshold, Apply to patterns, Remove stacks, angles) and "Patternize" (pattern mode onwards). "Per note type" is the default pattern mode; scores whose per-type lists are empty keep the old shared selection (`usesSeparatePatterns`). Each pattern category (`Patterns` in "Same for all notes", and `Jump patterns` / `Stream patterns` / `Burst patterns` in "Per note type") has an "Auto-randomize" toggle directly below it (`AutoRandomizePatterns`, `AutoRandomizeJumps`, `AutoRandomizeStreams`, `AutoRandomizeBursts`): enabling it grays out (disables without hiding) that category's 16 checkboxes and reveals a dual-thumb `Pattern count` range slider (`0` to `16`, stored as `"min-max"` defaulting to `"0-16"`, where `0` is true random and can roll 0 patterns up to 16, and `"0-0"` also rolls `0..16`; follows 0003's range-slider click rules: right-click moves/drags the furthest nub, double right-click on a nub resets it, middle-click resets both, with 14px bold nub numbers). Auto-randomized pattern masks are picked from all 16 patterns using an independent `RNG.Next()` trigger (separate from `Seed`) at the start of `ApplyToBeatmap` on each play or retry, written directly into `PatternMask` / `JumpPatterns` / `StreamPatterns` / `BurstPatterns` with `AutoRandomize*` turned off on that gameplay clone (clearing stale shared `PatternMask` if all per-type rolls produce 0, and enabling `CustomAngle` if non-zero patterns rolled) so saved scores, results tooltips, leaderboard tooltips, replays, and "Use these mods" all carry the exact rolled patterns while Song Select keeps `Auto-randomize` enabled. `PrepareForDifficultyPreview()` (`IPreparesForDifficultyPreview`) rolls with deterministic seed `0` and `allowZero: false` on `BeatmapDifficultyCache` preview clones so Song Select star ratings stay consistent and never get stuck on a 0-pattern roll. `fitStepSequence` precomputes its 47-entry (`0..46`) 24-step `sin`/`cos` base rotation table with the exact `MathF.Sin/Cos` expression (bit-for-bit identical output).
"Literal shaped streams" (`LiteralStreamPatterns`, shown only while streams have patterns) traces closed shapes once per chunk with notes
spread along the edges (`Pattern.LiteralNotesPerEdge`), grows a chunk until non-adjacent notes are >= 1.6r apart (capped by Stream spacing),
spreads Hub/Spoke and crossing stacks into rings, and adds a "Spiral" pattern (bit 15). "Burst spacing" (default 1x = same as streams, keeps old
replays) applies to every 3-5 circle fast run (`markBurstSteps`) and above 1x is measured from the map's own burst distances. "Exponential"
toggles are now "Equalize" (jumps / streams / bursts): the old curve pulled halfway towards the curve of the map's per-type average.
Spacing tooltips show one row per note type (map in grey above "now Nx", own scale); preview circles use `FastCircle` layers
(spacing tooltip 102 -> 38 draw calls). `OriginalStateStore` snapshots positions/control points in flat arrays and `Reposition` uses
struct working objects (no LINQ / per-object allocations).
Retries (`0001a` `IRetrySeededMod`): `KeepSeedOnEarlyRetry` reads Settings -> Patchsu -> "Patch 501. Random V2" -> "Keep seed on early retry"
(`RandomV2Settings` in osu.Game, `PatchsuSettings.json` section `RandomV2`, key `KeepSeedOnEarlyRetry`, default on), so a quick retry within 10 s of
the first hit object keeps the rolled `Seed` and auto-randomized pattern masks; later quick retries and the pause / fail menus' normal "Retry" roll new ones. "Retry same seed"
in the pause / fail menus always keeps them.
Jump patterns (`scanJumpRun` / `fitJumpPattern`): a jump run is circles plus sliders of at most 1 beat (`isJumpObject`), split at
single 1/4 doubles (`isRapidStep`; a leading double keeps its anchor, trailing 1/4 circles or sliders are carried by their original offset
with sliders oriented by `orientTrailingSlider`) and at
`isJumpPatternBoundary` (rest gap measured tail to head). Rapid runs (`isPatternRapidPair`) allow a terminating `Slider` (keeping `left`
as `HitCircle` so triples, bursts and streams ending in a slider stay intact instead of getting split by an adjacent jump run, with
`orientTrailingSlider` keeping the ending slider inside playfield bounds and flowing outward). Shapes use their true edge proportions at the run's average map distance
(sliders get a spacing floor so the next note clears the slider end, and are turned along the shape edge inside bounds by
`orientSliderInBounds`). Open shapes walk `EdgeVectors`; periodic ones (first edge == last edge) continue seamlessly, wide or
non-periodic ones are fitted in chunks. Jumps fit with a 24px playfield margin and only shift instead of shrinking below 0.99x
(`fitStepSequence` `shiftThreshold` / `playfieldMargin`, defaults keep streams and bursts identical). The shared-list path
(`applyPatterns`, version 1) uses the same jump runs.

## 0502 · McOsu mods

Two mods from McOsu, osu! ruleset only. Mod select shows a green "from McOsu" plaque on both. Both have their own mod icons
(`mcosu-*.png`, embedded in osu.Game the same way as 0500, so 0502 still needs only 0001).

- **Mafham** (MH, Fun), "Maybe infinity IS finite after all?": approach rate is set to negative infinity. Every object except spinners is on screen
  at once, without approach circles, follow points or the "not hittable yet" dim. Gameplay doesn't change: hit windows,
  stacking and autoplay stay the same. Reading doesn't count: the star rating and PP leave out their reading part. Like McOsu, the whole map appears together 3 s before the first
  object. When launched through `PlayerLoader` (including `QuickRestart`), cold cache generation runs in `PlayerLoader` via `0001a`'s `IPreparesInPlayerLoader`
  (`MafhamLoaderPrebaker` mirroring `Player`'s `RulesetSkinProvidingContainer` + `ScalingContainer(ScalingMode.Gameplay)` + `OsuRulesetConfigManager`, showing
  the delayed yellow `"Generating Mafham layer"` banner and immediately freeing all FBOs/pools without touching caches if cancelled), hands off via
  `MafhamLayer.AdoptCache()`, and enters `Player` with only the 1 s `RETRY_PREPARE_TIME` lead-in; direct `Player` pushes without `PlayerLoader` keep the
  3 s–20 s in-game cold lead-in fallback.
  Pages use unbounded exponential doubling in cost (16, 16, 32, 64, 128... -> O(log N), ~11 pages on a 20-minute map), lazy pooled
  `FrozenObject`s inside a `FrozenSkinSource` wrapper (preventing O(N²) `ISkinSource.SourceChanged` delegate churn), 64-cost ping-pong
  chunked building with `PremultipliedOver` blending, proactive background binary splitting, and non-blocking seek/rewind. The
  pictures look identical to live objects, so nothing changes on screen when an object becomes playable (circles, slider ends
  and repeats don't flash in kiai sections, since pictures can't). Rendered page pictures are kept in memory (`PictureCache`,
  drawn directly via `PremultipliedPictureView` with no duplicate per-page FBOs) and compressed via streaming zlib into
  `<osu data>/patchsu-osu/mafham-cache/{playHash}_{pfW}x{pfH}.mhc` (v2 format: fixed 28-byte header with magic, format/render version, and a 16-byte SHA256
  digest covering the deterministic FNV-1a play key, cached skin file fingerprint, beatmap skin/colour/`SnakingInSliders`/set hash, playfield pixel size,
  and 1-bit `IsUvOriginTopLeft`; no assembly MVIDs or renderer class names; skin/setting changes overwrite in place; `Page.SnapshotFits` checks width/height
  within 1 px and aligns to current top-left so `ScalingPositionX/Y` shifts reuse cached `.mhc`; atomic rename, 512 MB global LRU, max 2 playfield sizes/map,
  auto-pruning corrupt/stale files), so retries and restarts appear in 1 s (~430 ms prep on 20-minute maps). Song select and the mod select footer show AR as −∞. "Not active brightness" (`FarObjectBrightness`) in Customise
  darkens the objects that aren't within the normal approach rate yet, so active objects stand out; below 100% it's shown as a
  small exponent on that −∞ (−∞^.5 at 50%, down to −∞^.1 at the 10% minimum) that rolls to its new value like the AR number does.
  Score multiplier (`OsuScoreMultiplierCalculatorV2`) is `1.25^((brightness-0.1)/0.9)`: `1.00x` at 0.1 up to `1.25x` at full brightness (slightly above Flashlight's `1.20x` / Blinds's `1.24x`). Both
  "Not active brightness" and "First object approach circle" show a live `ModPreviewTooltip` (`IHasModSettingPreview`) illustrating note 1
  ("First" when approach circle is enabled, "Next" when off) and dimmed "Not active" notes 2–5. Three
  separate Customise toggles (all off by default) restore the normal-AR approach circle on the map's first object ("First object approach circle"),
  on the first non-spinner object after each effective break ("Approach circle after breaks"), and/or on the next unjudged non-spinner object when
  pausing ("Approach circle after pause", shown immediately while paused and during the resume circle if already within normal preempt); frozen copies never draw approach circles so cached pages stay unaffected. While watching a replay,
  clicking its icon fades those objects to 10% (each fades in when it becomes playable). Doesn't combine with mods that
  animate or move objects or need approach circles (Hidden, Traceable, Approach Different, Freeze Frame, Transform, Wiggle,
  Spin In, Grow/Deflate, Magnetised, Repel, Depth, Barrel Roll; plus Decoy Circles and One Eye via optional type lookup when `0500` is applied),
  and Strict Tracking (`FrozenObject.CanCopy` takes exact `HitCircle` / `Slider` types only, so its sliders would be missing from the pictures). Exposes `ActivePeriods` (`IReadOnlyList<Period>?`) and `SetSectionConfigs(...)` for per-section gimmick gating in `0012`: spawns one `MafhamLayer` per period appearing right at `period.Start`, scopes `DimUntilHittable`/approach circles/kiai flash/`FollowPointLifetimeEntry` disabling to active periods, prebakes all pending layers sequentially in `MafhamLoaderPrebaker`, and stores up to 16 same-beatmap entries in `PictureCache` so multi-section maps keep all periods cached. When gameplay starts after a layer appears (editor test play from inside a section), `MafhamLayer.load` moves snapshots whose live time is already past `IGameplayClock.StartTime` onto the `passed` stack instead of dropping the prebaked pictures.
- **Click Control** (CC, Difficulty Increase), McOsu's "Jigsaw 1": a click that doesn't hit anything counts as a miss. It breaks
  combo, lowers accuracy and health and can fail Sudden Death / Perfect. There's no limit (more misses than objects is possible),
  but the map's max combo stays the same. Clicks before the first object, after the last one, in breaks and in gaps over 5 s don't
  count, and a spinner takes your first click. Ranked (`Mod.Ranked => true`). Doesn't combine with Relax, Alternate and Single Tap. Exposes an optional
  `IReadOnlyList<Period>? ActivePeriods` property (vanilla `osu.Game.Utils.Period`) for per-section gimmick gating in `0012`.
