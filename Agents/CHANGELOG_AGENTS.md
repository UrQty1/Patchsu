Changelog go in patch numerical order, so 0001 will be first and 1000 will be last unless its a breaking change. Try to compact your changes to not be too verbose and auto compact old ones to as minimum text as possible

## 2026-12-10 · 0003 / 0004: `{LiveStarRating}` and `{PauseCount}` beatmap attribute text

- **0003** (`BeatmapAttributeText.cs`, new `BeatmapAttributeText.LiveStarRating.cs`): new `BeatmapAttribute.LiveStarRating = 1000` (label "Live Star Rating"), usable as the Attribute or `{LiveStarRating}` in templates. Live star rating during gameplay (same timed attributes as `LiveStarRating` HUD components, which stay), full star rating outside gameplay. Only starts when displayed; text rebuilt only when the 2-decimal value changes.
- **0004** (`BeatmapAttributeText.cs`, new `BeatmapAttributeText.PauseCount.cs`, `PauseCountCounter.cs`): new `BeatmapAttribute.PauseCount = 1001` (label "Pauses", `{PauseCount}`), every pause of the play, 0 outside gameplay. `PauseCountCounter` now also counts every pause (before: only pauses that cost PP); its "Show PP penalty" text still uses only the pauses that cost PP.
- Fixed enum values so upstream adding attributes later doesn't change saved skins; vanilla lazer loads them as empty text. `PauseCount = 1001` sits at the top of the enum, so 0004 also sets `CircleSize = 0` (without it every upstream value after it shifted to 1002+, which broke saved skins and listed both new attributes first). Test: `BeatmapAttributeValuesTest` (upstream values unchanged, Patchsu values last). The two patches edit different parts of the file, so each applies with or without the other.
- Checked: `patchdev.py verify --build` passed with 0 warnings across all 5 configs (`0001+0001a+0011`, `Vanilla+`, `mods-no-0005`, `0002+0004+0009`, `full-stack`); `test 0003` 49/49, `test 0004` 13/13 (on their own-base clones), `BeatmapAttributeValuesTest` also on full stack. Not checked on screen.

## 2026-12-10 · 0003: music button mute/duck released when opening the editor

- **0003** (`ToolbarMusicButton.cs`): the toolbar music button's mute and duck are now also released when an `EditorLoader` is pushed (song select, main menu, beatmap submission), not only a `PlayerLoader`. Before, they stuck in the editor, which hides the toolbar so they couldn't be undone. They stay released after leaving the editor, same as gameplay.
- Not built or tested (maintainer asked to skip for this one-line change).

## 2026-12-10 · 0011: Ctrl/Shift+arrow playhead snapping

- **0011** (`PracticeSetupOverlay.cs`, `PracticeSetupOverlay.Preview.cs`): with no text field focused, Ctrl+Left/Right moves the playhead to the previous/next hit object start (`nudgePlayheadByHitObject`, reuses `tryFindAdjacentTime`) and Shift+Left/Right to the previous/next visible difficulty bar edge (`nudgePlayheadByDifficultyBar`, same grid as Shift-dragging on the timeline). Plain Left/Right still steps one beat (before, Shift+Left/Right also stepped one beat). Shared seek in `seekPlayheadToMapTime`. Section start/end hints reworded so Shift snapping reads as a timeline drag, not a field shortcut.
- Fix: holding an arrow key while the preview played froze the playfield on one frame going back. Every key repeat restarted the 1.2 s seek preroll (`PreviewRulesetHost.beginPrerollSeek`) before it could catch up. Held arrows (`KeyDownEvent.Repeat`) now set `isKeyScrubbing`, so the playfield takes the timeline's direct scrub path (muted, no preroll) while playback and audio keep running; `OnKeyUp` ends it with one normal seek. Single taps are unchanged. Also, quick successive steps while playing (within 500 ms, `playhead_nudge_chain_ms`) continue from the last step's target (`getPlayheadNudgeOrigin`): stepping back by hit object / bar from the moving current time landed on the same one every repeat.
- Tests: `TestScenePracticeSetupOverlay.TestModifierArrowKeysSnapPlayheadWhenUnfocused`, `TestHeldLeftArrowWhilePlayingMovesPlayfieldBack` (plain / Ctrl / Shift; plain fails without the scrub fix, Ctrl without the chained origin). Test-only accessor `PreviewPlayfieldTimeMs`.
- Checked: `patchdev.py verify --build` passed with 0 warnings across all 5 configs (`0001+0001a+0011`, `Vanilla+`, `mods-no-0005`, `0002+0004+0009`, `full-stack`); `test 0011` on full stack 170/171 (1 skipped `Generate1502044KiaiLoopOsz`).

## 2026-12-09 · 0011: "Bass tail" fade style

- **0011** (`ModPractice.cs`, `PracticeAudioCache.cs`, `PracticeSetupOverlay.cs`): new `PracticeFadeStyle.Tail = 7` ("Bass tail", listed after Punchy in the "Fade in" dropdown). The incoming part starts at the jump and the song after the outgoing end fades out over it (equal-power, no smart seam): mids/highs in half a beat clamped to 80–200 ms (`TAIL_CROSSFADE_MIN_MS` / `TAIL_CROSSFADE_MAX_MS`), the outgoing bass (< 200 Hz, same zero-phase lowpass as the band fades) keeps ringing and fades over 300 ms (`TAIL_BASS_FADE_MS`). Pre-mixed once per seam into `RenderedPost`. Audio before the incoming start is never used, so a quiet lead-in can't dip the volume. Falls back to Punchy when either side is near-silent or the two sides differ by more than 2× RMS.
- Checked: `patchdev.py verify --build` passed with 0 warnings across all 5 configs; `test 0011` on full stack 166/167 (1 skipped `Generate1502044KiaiLoopOsz`).

## 2026-12-09 · 0001 / Patchsu-CLI: fold rebrand into `0001-Offline-Fix`, remove `finish/` plumbing

- **0001** (`files/osu.Game/Directory.Build.targets`, `files/osu.Game/Screens/Menu/PatchsuBrand.cs`, `files/osu.Game/Textures/Patchsu/{intro,menu}-logo.png`, `IntroTriangles.cs`, `OsuLogo.cs`): folded the Patchsu rebrand (formerly local `9000-Rebrand.patch`) into `0001-Offline-Fix` as plain overlay files + clean diffs (without the stray UTF-8 BOM on `IntroTriangles.cs`). Applies automatically in Patchsu-CLI, `build-patchsu.sh`/`.cmd`, `patchdev.py`, and GitHub `release.yml`.
- **Patchsu-CLI & tools** (`internal/bundle/bundle.go`, `internal/bundle/sync.go`, `internal/build/build.go`, `Patchsu-CLI/README.md`, `Patchsu/tools/patchdev.py`, `Patchsu/build-patchsu.sh`): removed `Finishing()`, `internal/bundle/patches/finish/`, `Patchsu/work/rebrand` copy/apply hooks, and `patchdev.py apply --rebrand`. Regenerated `internal/bundle/patches/` with `go generate ./internal/bundle`.
- Checked: `go test -count=1 ./...` passed across all Patchsu-CLI packages; `patchdev.py verify --build` passed with 0 warnings across all 5 configs (`0001+0001a+0011`, `Vanilla+`, `mods-no-0005`, `0002+0004+0009`, `full-stack`); `test all` passed 224/224 (`osu.Game.Rulesets.Osu.Tests`) and 494/496 (`osu.Game.Tests`, 1 skipped `Generate1502044KiaiLoopOsz`, 1 pre-existing flaky `PatchsuSettingsTest.TestWholeValues`); `TestSceneOsuLogo`, `TestSceneIntroTriangles`, and `opt-tests` passed 19/19.

## 2026-12-09 · 0001a / 0002 / 0002b / 0003 / 0004 / 0007 / 0008 / 0009 / 0011 / 0501: `LocalPriority` renamed

Code-only rename, no behaviour or saved data changes. `osu.Game/LocalPriority/` (a leftover from the osu-local era) is split in two:

- **0001a** (`Patchsu/PatchSettings.cs`, `Patchsu/PatchsuSettings.cs`, `SettingsOverlay.cs`, `OsuGameBase.cs`): shared code moved to `osu.Game/Patchsu/` (namespace `osu.Game.Patchsu`). `LocalPrioritySection` -> `PatchsuSection` (lazer naming, like `OnlineSection`).
- **0002**: every file moved to `osu.Game/LocalProfiles/` (namespace `osu.Game.LocalProfiles`). `LocalPriorityPolicy` -> `LocalProfilePolicy` (`LocalPriorityPolicy.Profiles.cs` -> `LocalProfilePolicy.cs`), `LocalPriorityDiagnostics` -> `LocalProfileDiagnostics`, `LocalPrioritySection.cs` -> `LocalProfileSettings.cs`, `LocalPriorityInfoDialog` -> `LocalProfileInfoDialog`. `// local-priority:` comments -> `// Patchsu:`, dropped the mention of the removed `osu-local-diagnose.sh`. `OSU_LOCAL_DISABLE` keeps its name.
- **0004 / 0009**: their files moved to `osu.Game/LocalProfiles/` too (they add to 0002's `LocalProfileManager` / `LocalProfileStatistics`, so they share its namespace).
- **0003 / 0008 / 0501**: `LocalInterfaceSettings.cs`, `ModCompatibilitySettings.cs`, `RandomV2Settings.cs` moved to `osu.Game/Patchsu/`.
- **0002b / 0007 / 0011** and tests (`tests/`, `opt-tests/`): usings and qualified names updated.
- Checked: `patchdev.py verify --build` passed with 0 warnings across all 5 configs (`0001+0001a+0011`, `Vanilla+`, `mods-no-0005`, `0002+0004+0009`, `full-stack`); full stack also applies with `--strict`. Tests on full stack: `test all` `osu.Game.Rulesets.Osu.Tests` 224/224, `osu.Game.Tests` 495/496 (1 skipped `Generate1502044KiaiLoopOsz`), `test opt` 12/12.

## 2026-12-09 · 0001a / 0501: Random V2 "Retry same seed" and seed kept on early retries

- **0001a** (`IBeatmapVariant.cs`, `Player.cs`, `PlayerLoader.cs`, `GameplayMenuOverlay.cs`):
  - `IRetrySeededMod` (unused stub until now) gained `EARLY_RETRY_WINDOW` (10000 ms after the first hit object), `KeepSeedOnEarlyRetry` (default `false`) and `KeepRetryStateFrom(Mod)` (default `CopyFrom`).
  - `Player.Restart(bool quickRestart, bool keepSeed)`; the old `Restart(bool)` forwards with `keepSeed: false`. On restart in solo play the player stores the gameplay clones that keep their rolled state (`KeptRetryMods`), `PlayerLoader.OnResuming` passes them to the next player (`RetrySeedSource`), and `Player.load` copies them onto its fresh clones. Song select mods are untouched, so going back and playing again rolls a new seed.
  - `GameplayMenuOverlay.OnRetryKeepingSeed`: "Retry same seed" button (`YellowDarker`) under Retry in the pause and fail menus, only while an `IRetrySeededMod` is active in solo play (not replays, spectating or multiplayer).
- **0501** (`OsuModRandomV2.AdvancedPatterns.cs`, new `osu.Game/LocalPriority/RandomV2Settings.cs`):
  - Settings -> Patchsu -> "Patch 501. Random V2" -> "Keep seed on early retry" (default on, `PatchsuSettings.json` `RandomV2.KeepSeedOnEarlyRetry`). Any retry within 10 s of the first note keeps `Seed` and the auto-randomized pattern masks; later retries reroll unless "Retry same seed" is used.
  - Tests: added `OsuModRandomV2RetrySeedTest.cs` (kept state gives identical positions and leaves the song select mod alone, setting default/off, headless `PlayerLoader` scene: Retry same seed / early quick retry keep the seed, late retry rerolls, late Retry same seed keeps, setting off rerolls, no button without a seeded mod).
- Checked: `patchdev.py verify --build` passed with 0 warnings across all 5 configs (`0001+0001a+0011`, `Vanilla+`, `mods-no-0005`, `0002+0004+0009`, `full-stack`). `test all` on full stack: `osu.Game.Rulesets.Osu.Tests` 224/224, `osu.Game.Tests` 495/496 (1 skipped `Generate1502044KiaiLoopOsz`).

## 2026-12-09 · 0001a / 0002 / 0501: mod settings lag fixes, RandomV2 Remove stacks & auto-randomize patterns

- **0001a** (`ModSettingChangeTracker.cs`, `ModCustomisationPanel.cs`, `BeatmapDifficultyCache.cs`, `PlayerLoader.cs`, `IBeatmapVariant.cs`):
  - `ModSettingChangeTracker` now watches `mod.SettingsBindables` directly via bound copies (unbound in `Dispose`) instead of calling `mod.CreateSettingsControls()`, eliminating ~750 throwaway drawables per tracker across 18 UI/cache sites for large mods like RandomV2.
  - `ModCustomisationPanel.updateMods()` reuses existing `ModCustomisationSection` instances for mods that stay selected (preserving exact `SelectedMods` order) instead of destroying and rebuilding every section whenever another mod is toggled.
  - `BeatmapDifficultyCache.computeDifficulty` clones every `IHasSeed` or `IPreparesForDifficultyPreview` mod before conversion (keeping other mods by reference, setting `Seed = 0` when `Seed == null`, calling `PrepareForDifficultyPreview()`) so `ApplyToBeatmap` never mutates a cache key in place and auto-randomized mods preview deterministically.
  - `PlayerLoader` refreshes `MetadataInfo` star rating whenever `CurrentPlayer.GameplayState.Mods` differs from `Mods.Value` (`Mod.Equals`), covering both unseeded `Seed` and fixed-seed auto-randomized plays.
  - Tests: added `TestSceneModPanelSectionReuseAndTracker.cs` (zero control allocations in `ModSettingChangeTracker`, section reuse + order in `ModCustomisationPanel`).
- **0002** (`ModCustomisationPanel.cs`): rebased `ExtraSection` and `localProfiles.IsModSettingHidden` cleanly onto `0001a`'s section-reusing `updateMods()` / `createSectionForMod()`.
- **0501** (`OsuModRandomV2.cs`, `OsuModRandomV2.AdvancedPatterns.cs`, `OsuModRandomV2.Patterns.cs`):
  - Moved `Remove stacks` (`OrderPosition` 21 -> 9) into the Randomize section right under `Apply to patterns` and above `Angle style`.
  - Added per-category `Auto-randomize` toggles (`AutoRandomizePatterns`, `AutoRandomizeJumps`, `AutoRandomizeStreams`, `AutoRandomizeBursts`) and dual-thumb `Pattern count` range sliders (`0` to `16`, default `"0-16"`, stored as `"min-max"` `Bindable<string>`) below `Patterns` ("Same for all notes") and below `Jump patterns`, `Stream patterns`, and `Burst patterns` ("Per note type").
  - Turning `Auto-randomize` on grays out (disables without hiding) that category's 16 checkboxes, shows its `Pattern count` range slider (`PatternCountRangeSlider`), activates `CustomAngle`, and reveals dependent toggles (`Literal shaped streams`, `Mirrored responses`, `Progressive spacing`). `0` is true random (can roll 0 patterns up to 16; `"0-0"` also rolls `0..16`).
  - `PatternCountRangeSlider` follows Patch 3's range-slider click rules (right-click moves/drags the furthest nub, double right-click on a nub resets it, middle-click resets both) and uses 14px bold nub numbers in 32x18 pills.
  - Pattern rolls run at the top of `ApplyToBeatmap` using an independent `RNG.Next()` trigger (separate from `Seed`), writing concrete rolled masks into `PatternMask` / `JumpPatterns` / `StreamPatterns` / `BurstPatterns` and turning `AutoRandomize*` off on the gameplay clone (clearing stale shared `PatternMask` when all per-type lists roll 0, and enabling `CustomAngle` if non-zero patterns rolled). Saved scores, results/leaderboard tooltips, replays, and "Use these mods" all carry the exact rolled patterns while Song Select keeps `Auto-randomize` on.
  - Implemented `IPreparesForDifficultyPreview.PrepareForDifficultyPreview()` using deterministic seed `0` and `allowZero: false` so Song Select previews stay consistent and never get stuck on an unlucky 0-pattern roll.
  - Precomputed the 47-entry (`0..46`) 24-step `sin`/`cos` base rotation table in `fitStepSequence` using exact `MathF.Sin`/`Cos` expressions (byte-identical output verified by `RitsuVariantOutputTest`).
  - Tests: added `OsuModRandomV2AutoRandomizeTest.cs` (order, range bounds including 0 and 16, seed independence, all-zero per-type roll clearing shared fallback, concrete pattern commit + replay/"Use these mods" round-trip, deterministic non-zero difficulty preview, `SettingDescription`, and headless UI/slider drag + Patch 3 click-rule checks).
- Checked: `patchdev.py verify --build` passed with 0 warnings across all 5 configs (`0001+0001a+0011`, `Vanilla+`, `mods-no-0005`, `0002+0004+0009`, `full-stack`). Tests on full stack: `test 0501` 55/55, `test all` `osu.Game.Rulesets.Osu.Tests` 221/221 (including `RitsuVariantOutputTest`), `osu.Game.Tests` 494/496 (1 skipped `Generate1502044KiaiLoopOsz`, 1 pre-existing flaky `PatchsuSettingsTest.TestWholeValues` from stale temp storage), upstream `TestSceneModCustomisationPanel` / `TestSceneModSelectOverlay` / `TestSceneModDifficultyAdjustSettings` 64/64 passed. Verified UI screenshots across Green, Blue, and Orange/light schemes.

## 2026-12-09 · 0002 "Fetch top plays": remove OAuth API key path, 1-hour cooldown

- **0002** (`BanchoPlaySources.cs`, `BanchoRequestLimiter.cs`, `LocalProfileManager.BanchoImport.cs`, `LocalPrioritySection.cs`):
  - Removed `ApiKeyBanchoPlaySource`, `BanchoApiKeyRejectedException`, `IBanchoPlaySource`, `LocalBanchoApiKeySettings`, `BanchoApiClientId`, `BanchoApiClientSecret`, `HasBanchoApiKey`, and `ApiKeySourceOverride`. "Fetch top plays" now only uses `AccountBanchoPlaySource` (your signed-in account when the profile name matches) and rejects other player names without sending requests.
  - Increased `BANCHO_FETCH_COOLDOWN_MINUTES` from `10` to `60` (1 hour, persisted in `PatchsuSettings.json` as `LocalProfiles.TopPlaysFetchEndedAt`) and extended `formatCooldown` to format whole hours ("1 hour", "59 minutes 5 seconds", ...). Existing 1 req/s `BanchoRequestLimiter` stays in place.
  - Tests: removed `BanchoApiKeySourceTest.cs`, updated `TestSceneBanchoTopPlays.cs` (`TestOtherPlayerRejected`, 1-hour wait checks) and `TestSceneProfileColours.cs` (2 settings groups).
- Checked: `patchdev.py verify --build` passed with 0 warnings across all 5 configs (`0001+0001a+0011`, `Vanilla+`, `mods-no-0005`, `0002+0004+0009`, `full-stack`). Tests on full stack: `test 0002` 87/87, `test opt` 1/1 + 12/12, `test all` `osu.Game.Rulesets.Osu.Tests` 204/204, `osu.Game.Tests` 491/493 (1 skipped `Generate1502044KiaiLoopOsz`, 1 unrelated pre-existing `PatchsuSettingsTest.TestWholeValues` failure from stale temp storage).

## 2026-12-09 · 0011 Practice: mod icon in the F3 popover, icons work without other patches

- **0011** (`SoloSongSelect.cs`, `OsuIcon.cs`, `OsuGameBase.cs`, `osu.Game.csproj`):
  - The "Practice" item in Song Select's F3 popover / context menu uses the Practice mod icon instead of `FontAwesome.Solid.Redo`. New
    `OsuIcon.PracticeMenu` points to `Textures/Icons/Mods/patchsu-practice-menu.png`, `patchsu-practice.png` cropped to its glyph (75x58),
    because `OptionButton` draws a fixed 17px `SpriteIcon` and the padded mod icon came out ~40% smaller than the other icons. The csproj
    embeds `patchsu-practice*.png`.
  - 0011 embedded `patchsu-practice.png` but never added `DllResourceStore(typeof(OsuGameBase).Assembly)` to `Resources`, so the mod icon
    only showed when 0003/0500/0501/0502 added it. 0011 now adds it in `InitialiseFonts` (between the Torus-Alternate and Inter fonts, away
    from the other patches' hunks).
- Checked: `patchdev.py verify --build` passed with 0 warnings across all 5 configs. Tests on full stack: `test 0011` 166/167 (1 skipped),
  `test opt` 1/1 + 12/12, `test all` `osu.Game.Rulesets.Osu.Tests` 205/205, `osu.Game.Tests` 491/493 (1 skipped, 1 flaky
  `PatchsuSettingsTest.TestWholeValues` from stale temp storage; passed on the previous `test all` run and on a 0001a rerun). Popover
  buttons checked on screen on black, light and pink backgrounds.

## 2026-12-09 · 0500 Hit Sounder: no double hitsound on slider heads

- **0500** (`OsuModHitSounder.cs`): `ApplyToBeatmap` cleared `Slider.Samples`, but the slider head plays `NodeSamples[0]` through `HeadCircle.Samples`, so clicking a slider head played its hitsound on top of the key-press one (twice as loud). It also muted slider ticks and the sliding sound, which are built from `Slider.Samples`. Now it borrows and clears `HeadCircle.Samples` for sliders and leaves `Slider.Samples` alone. Circles and spinners unchanged.
  - Key-press sounds now use the playfield's sample pool (`HitSoundPlayer` caches `drawableRuleset.Playfield` as `IPooledSampleProvider`, like vanilla's `GameplaySampleTriggerSource` inside the playfield). Before, every press that changed a voice's samples built and disposed a `PoolableSkinnableSample` on the update thread, which crackled. Voices also use `DrawableHitObject.MINIMUM_SAMPLE_VOLUME` like hit objects.
  - Tests: new `OsuModHitSounderSamplesTest.cs` (circles and slider heads have no samples; slider bodies and ticks keep theirs).
  - `edits.patch`: only index hashes and line offsets refreshed by `patchdev.py save`.
- Checked: `patchdev.py verify --build` passed with 0 warnings across all 5 configs. Tests on full stack: `test 0500` 102/102, `test 0005` 8/8, `test opt` 1/1 + 12/12, `test all` `osu.Game.Rulesets.Osu.Tests` 205/205, `osu.Game.Tests` 491/493 (1 skipped, 1 flaky `PatchsuSettingsTest.TestWholeValues` in the `/tmp` temp clone; passes on 0001a alone and twice on a full-stack clone with this 0500).

## 2026-12-09 · all patches: overlay + thin patch layout, `patchdev.py`, tests moved (v1.5)

- **BREAKING (layout only, no game code change)**: every `Patchsu/patches/<id>-<Name>.patch` became a folder `Patchsu/patches/<id>-<Name>/`:
  - `files/`: new files (C#, assets, `LICENCE-Modosu*.txt`) as plain files, copied over the source tree as-is (~83% of Patchsu lines).
  - `edits.patch`: `git diff --binary` of existing upstream / earlier-patch files only (~17%), with the old plain-text header kept on top
    (0003 and 0004 still have none). `-U1` context kept for files that already used it to avoid cross-patch collisions.
  - `tests/`: moved from `Patchsu/work/p*-tests/` (e.g. `work/p11-tests/` -> `patches/0011-Practice-Mode/tests/`). Cross-patch tests moved
    `work/opt-tests/` -> `Patchsu/tests/opt-tests/`, internal server tests `work/p1000-tests/` -> `Patchsu/tests/p1000-tests/`. Dropped the stale
    `work/p3b-tests/0003b-Search-Adjustments.patch` / `0003b.diff` copies.
- `patches.meta.json`: `"file"` -> `"dir"` for all 17 patches, `"minCli": "1.5"`.
- New `Patchsu/tools/patchdev.py`: `list`, `apply <clone> [--preset|--patches|--up-to] [--strict] [--rebrand] [--commit]`,
  `open <id> [--dir] [--full] [--force]` (work clone `Patchsu/work/p<id>`, base committed, patch uncommitted), `save <id> [--dir] [-U N]`
  (untracked/added -> `files/` LF-normalised, tracked changes -> `edits.patch` via a temporary index, header preserved),
  `test <id|opt|all> [--dir] [--filter]` (copies tests into `osu.Game.Tests` / `osu.Game.Rulesets.Osu.Tests` by namespace, temporary full-stack
  clone without `--dir`), `verify [--build]` (`0001+0001a+0011`, Vanilla+, `0500+0501+0502` without 0005, `0002+0004+0009`, full stack; plain
  `git apply`, Release `-p:TreatWarningsAsErrors=true`). Replaces the manual work clone + `Agents/tools/merge_sections.py` flow.
- `build-patchsu.sh` applies `0*/` folders (C-locale sorted, `files/` copy then `edits.patch`, legacy `0*.patch` fallback);
  `build-patchsu.cmd` takes the order from `patches.meta.json` (`dir`, else `file`). `.github/workflows/release.yml` applies with
  `patchdev.py apply work-src --strict`.
- `.gitattributes`: LF for text in `Patchsu/patches/**/files/`, `**/tests/`, `edits.patch` and `patches.meta.json`; binary for images,
  fonts and audio. `.gitignore`: `Patchsu/work/*-tests/` no longer tracked, test logs in `patches/*/tests/` and `Patchsu/tests/` ignored,
  `Patchsu/patches/1NNN-*/` server patch folders ignored.
- Docs: AGENTS.md, CONTRIBUTING_AGENTS.md, PATCHES_AGENTS.md and the root README / PATCHES / GUIDE / CONTRIBUTING / CHANGELOG updated for the
  new layout, `patchdev.py`, v1.5 features and release builds. PATCHES_AGENTS preset table: "Local play" -> "Patchsu" (its name in `patches.meta.json`).

## 2026-12-08 · Patchsu-CLI 1.5 and release packaging

- Patchsu-CLI 1.5 (`main.go` `Version`), bundles all 17 patches (Patch 11 included) and reads patch folders (`dir`, `files/` + `edits.patch`).
- `Patchsu/packaging/`: `make_appimage.sh` (Linux `.AppImage`), `make_win_sfx.py` + `win-launcher/` (Go launcher with an appended zip;
  extracts once to `%LOCALAPPDATA%\Patchsu-Portable\<fingerprint>\`, prunes older builds, then starts `Patchsu.exe`), `make_dmg.py` +
  `make_icns.py` (`Patchsu.app` in a UDZO `.dmg`; ad-hoc `codesign` on macOS, `rcodesign` + `pycdlib` on Linux).
- `.github/workflows/release.yml` (tags `v*`, or `workflow_dispatch` with `tag` / `draft`): `cli` (go test, `build-release.sh`,
  `make-release --local Patchsu/patches`), `game-linux` (linux-x64 `.AppImage` + `.zip`), `game-windows` (win-x64 portable `.exe` + `.zip`),
  `game-macos` (`osx-arm64` and `osx-x64` `.dmg`), then `release` attaches everything (tag pushes create a draft).

## 2026-12-08 · 0001a/0002/0003/0006/0007/0009/0011 Practice mode (Patch 11)

- **0001a** (`INoPerformanceMod.cs`, `IAppliesAfterMods.cs`, `OsuMenuItem.cs`, `DrawableOsuMenuItem.cs`, `FooterButtonOptions.Popover.cs`,
  `Ruleset.cs`, `OsuGameBase.cs`, `ScoreProcessor.cs`, `ScoreInfoExtensions.cs`, `Legacy/ScoreInfoExtensions.cs`, `LeaderboardManager.cs`,
  `BeatmapLeaderboardWedge.cs`, `FilterControl.cs`, `IncompatibilityDisplayingTooltip.cs`, `LeaderboardModSelector.cs`, `BeatmapMetadataDisplay.cs`,
  `SoloGameplayLeaderboardProvider.cs`, `ScorePanelList.cs`, `SoloResultsScreen.cs`):
  - Added shared `INoPerformanceMod` / `NoPerformanceMods` (pre-seeded with `"PR"` so shared Realms exclude Practice scores even without `0011`),
    `IAppliesBeforeMods`, `OsuMenuItem.CustomColour`, `Ruleset.GetExtraSystemMods()` / `GetAllModsFor()`, `ScoreProcessor` custom total score hook
    (decoupled from `0502`'s `ExtraJudgement`), `partial record LeaderboardCriteria` + `createLeaderboardCriteria`, and score demotion/filtering hooks.
- **0002 / 0003 / 0006 / 0007 / 0009**:
  - Added `INoPerformanceMod` / `NoPerformanceMods` exclusion guards in local profile statistics & death/recording (`0002`), leaderboard PP sorting (`0003`),
    PP simulation (`0006`), PP-aware carousel (`0007`), and rebased `0009` cleanly onto `0001a`'s updated score/results hooks.
- **0011** (`0011-Practice-Mode.patch`, `needs: ["0001a"]`):
  - Extracted Patch 11 (Practice mode for osu!std) from `Patchsu/work/p11`: `ModPractice`, `OsuModPractice` (dynamically resolves `OsuModMafham` so `0011` builds without `0502`), `PracticeSetupOverlay` (multi-part timeline, live preview, fade styles, target length spread, autosave, Save as beatmap `.osz`), `PracticeAudioCache`, `PracticeGameplaySession`, variant beatmap hashes (`practice:<hash>:<digest>`), mint-teal `P` + sub-rank badges, and "Show practice scores" / "Use this practice" song-select integration. Dropped debug `PATCHSU_NO_IPC` env check from `osu.Desktop/Program.cs`.
- Tests & verification: copied 8 test files to `Patchsu/work/p11-tests/` (updated 2 Stagger `PreFadeFrames` expectations in `PracticeModeTest.cs` to match `stagger_mids_beats = 1.35` / `stagger_rhythm_beats = 0.5`). Verified plain `git apply` (no 3-way) and 0-warning Release builds (`-p:TreatWarningsAsErrors=true`) for `0001+0001a+0011`, `Vanilla+`, `0500+0501+0502` without `0005`, `0002+0004+0009` without `0011`, and the full 17-patch stack (`0001..0502` + `9000-Rebrand.patch` dry-run). Full-stack headless tests pass: `osu.Game.Tests` 450/450 (2 skipped), `osu.Game.Rulesets.Osu.Tests` 185/185.

## 2026-12-06 · 0001a/0500 Beatmap-aware Streamline Auto tooltip preview

- **0001a** (`ModPreviewTooltip.cs`, `SettingsItem.cs`):
  - Added default interface overload `IHasModSettingPreview.CreateSettingPreview(IBindable setting, WorkingBeatmap? beatmap)` (falling back to `CreateSettingPreview(setting)` for existing implementers).
  - Updated `SettingsItem<T>` to optionally resolve the active `IBindable<WorkingBeatmap>` / `Bindable<WorkingBeatmap>` in `load()`, keep a bound copy (`previewBeatmap`) when custom previews are active so beatmap switches invalidate `cachedPreviewContent` (without ever calling `UnbindAll()` on the global bindable), and pass `previewBeatmap?.Value` to `CreateSettingPreview`.
- **0500** (`OsuModHalfStream.cs`, `RitsuModSettingPreviews.cs`):
  - Generalized `findBurstLength` / `findRunEnd` to accept `IBeatmap` (identifying circles on both `OsuBeatmap` and unconverted `WorkingBeatmap.Beatmap`), cached the last map's Auto burst size in a 1-entry `WeakReference<IBeatmap>` + `int` pair in RAM, and passed it to `RitsuModSettingPreviews.CreateStreamlinePreview(..., int? autoGroupSize = null)` so `Burst size` and `Beat skips` tooltips show the selected map's real `Auto (N)` value and grouping (falling back to `3` when no beatmap is loaded).
- Tests & verification: added `TestStreamlineAutoReflectsSelectedBeatmap` to `Patchsu/work/p500-tests/TestSceneModSettingPreviews.cs`. Verified `0001 + 0001a + 0500` (without `0005`), `Vanilla+`, and the full 16-patch stack build `osu.Desktop` (Release, `-p:TreatWarningsAsErrors=true`) with 0 warnings; full-stack headless tests pass (`TestSceneModSettingPreviews` + `p500-tests` + `RitsuVariantOutputTest` + Honesty unconverted `WorkingBeatmap` `Auto (4)` check 93/93 in `osu.Game.Rulesets.Osu.Tests`; `opt-tests` 12/12 in `osu.Game.Tests`).

## 2026-12-06 · 0001a/0500/0501/0502 Shared osu!lazer-native mod setting preview tooltips

- **0001a** (`ModPreviewTooltip.cs`, `SettingsItem.cs`, `OsuSliderBar.cs`, `SettingSourceAttribute.cs`):
  - Added `IHasModSettingPreview`, `ModPreviewSubscription`, `ModPreviewContent`, `ModPreviewTooltip`, and Argon preview primitives (`ArgonPreviewCirclePiece`, `ArgonPreviewSliderPiece`, `PreviewBracketPiece`, dotted follow points, and optional `AnimateTransitions` circle/line/label morphing) matching `ModTooltip` (`OverlayColourProvider.Background6`, `CornerRadius = 7`, feathered `Black.Opacity(0.20f)` shadow, Torus SemiBold `Content1`/`Content2`/`Foreground1` hierarchy, `340px` outer width).
  - Wired `SettingSourceExtensions.CreateSettingsControls` -> `SettingsItem<T>` (`IHasCustomTooltip`, passing its resolved `OverlayColourProvider` to `ModPreviewTooltip` and caching previews until `SettingChanged` or subscribed dependencies fire; stores the source bindable reference as `object` so `Drawable.UnbindAllBindables()` never calls `UnbindAll()` on a mod's master bindable when temporary `SettingsItem`s from `ModSettingChangeTracker` are disposed) -> `OsuSliderBar<T>` (`CustomTooltipOwner` forwarding while hovering/dragging, falling back to normal `OsuTooltip` whenever `TooltipContent` is `null`).
- **0500** (`RitsuModSettingPreviews.cs`, `OsuModHalfStream.cs`, `OsuModNoSliding.cs`, `OsuModDecoyCircles.cs`, `OsuModSpacingAdjust.cs`, `OsuModSpacingOvertime.cs`, `OsuModCircleGeneration.cs`):
  - Implemented `IHasModSettingPreview` for Streamline (`BurstSize`, `BeatSkips`, capped to 10 visible slots with inline ellipses at high values), No Sliding (`Conversion`, `Target`, `ShortSliderThreshold`, `StopConvertingThreshold`, `BeatDivisor`, `DeathstreamsSlowingDown`, `FastPartsSlowingDown`; added `[Description("Head only")]` and `[Description("Head and tail")]` on `SliderConversion`), Decoy Circles (`Style`, `Marking`, `DecoyNumber`, `MatchComboNumber`, aligned directly beneath Note 2 with live number/match updates), Spacing Adjust (`ObjectSpacing`, `MaximumJumpDistance` with dynamic scale clamping), Spacing Overtime (`StartSpacing`, `EndSpacing`), and Circle Generation (`Kickslider`).
- **0501** (`OsuModRandomV2.Previews.cs`, `OsuModRandomV2.Patterns.cs`):
  - Migrated Random V2 hover tooltips from standalone `CirclePreviewTooltip` / `StaticCirclePiece` onto `0001a`'s shared `ModPreviewTooltip` (`Background6`, `OverlayColourProvider`, `340px` width, `CultureInfo.InvariantCulture` formatting) while keeping animated circle/line/label transitions, per-pattern checkbox tooltips, spacing/equalize previews, and turn/stack/mirrored previews intact.
  - Updated `AngleStyleSetting.Current` to bind its local `angle` copy via `BindTo` instead of storing the mod's master `Angle` bindable directly on a `Drawable` field (preventing `Drawable.UnbindAllBindables()` from unbinding `mod.Angle` on tracker disposal).
- **0502** (`OsuModMafham.cs`):
  - Renamed `"Far objects brightness"` to `"Not active brightness"` in `[SettingSource]` and implemented `IHasModSettingPreview` for `FarObjectBrightness` and `FirstObjectApproachCircle` (labelling note 1 `"First"` when the approach circle is shown and `"Next"` when off, and notes 2–5 `"Not active"`).
- Tests & verification: added `Patchsu/work/p500-tests/TestSceneModSettingPreviews.cs` and updated `Patchsu/work/p500-tests/TestSceneOsuModRandomV2Settings.cs`. Verified `0001 + 0001a + 0500/0501/0502` individually (without `0005`), `Vanilla+`, and the full 16-patch stack apply cleanly without 3-way fallback and build with 0 warnings; headless tests pass (`osu.Game.Rulesets.Osu.Tests` 127/127, `osu.Game.Tests` 17/17) and offscreen OpenGL screenshots verified across Dark, Light, and Coloured backdrops.

## 2026-12-06 · 0500 Streamline stream detection fix (1/4, 1/6, 1/8, integer rounding, mid-stream redlines)

- **0500** (`OsuModHalfStream.cs`):
  - Replaced the `<= 1` ms gap tolerance in `findRunEnd` with `Math.Min(step * 0.12, Math.Clamp(step * 0.1, 3, 10))` so integer-rounded `.osu` timestamps (e.g. 185 BPM `80/81/82/83 ms` gaps around `81.081 ms`) no longer split streams mid-run and glue adjacent bursts together.
  - Added `1/6` and `1/8` stream divisor detection alongside `1/4` (strictly disjoint from `1/2`, `1/3`, `1/5`, `1/7`, `1/12`, `1/16`), while keeping trailing sliders attached as-is.
  - Replaced the single-timing-point equality check with per-step midpoint lookup (`TimingPointAt((prev + curr) * 0.5)`) and BPM-rescale divisor handoff (e.g. 180 BPM `1/4` -> 90 BPM `1/8`) so mid-stream redlines do not break runs.
- Tests & verification: added 7 regression tests (`TestIntegerRoundedTimestampsStayOneStream`, `TestMidStreamRedlineDoesNotSplitRun`, `TestSixthAndEighthStreamsCut` (2 cases), `TestHalfAndThirdJumpsUntouched` (2 cases), `TestTrailingSliderStaysAttached`) in `Patchsu/work/p500-tests/OsuModStreamlineGroupsTest.cs`. Verified `0001 + 0001a + 0500` (without `0005`) and the full 16-patch stack build `osu.Desktop` (Release, `-p:TreatWarningsAsErrors=true`) with 0 warnings, `Vanilla+` applies cleanly, and full-stack headless tests pass (`p500-tests` + `RitsuVariantOutputTest` 86/86 + real Honesty `.osu` verification 1/1 in `osu.Game.Rulesets.Osu.Tests`; `opt-tests` 12/12 in `osu.Game.Tests`).

## 2026-12-06 · 0001a/0502 Mafham PlayerLoader prebaking & minimal .mhc v2 cache

- **0001a** (`IPreparesInPlayerLoader.cs`, `PlayerConfiguration.cs`, `Player.cs`, `PlayerLoader.cs`, `BeatmapMetadataDisplay.cs`):
  - Added `IPreparesInPlayerLoader` so mods can run heavy visual/GPU preparation inside an invisible `AlwaysPresent` container directly in `PlayerLoader` before `Player` is pushed (including `QuickRestart`). `PlayerLoader` sets `CurrentPlayer.Configuration.PreparedByLoader = true` (forwarded onto cloned `gameplayMods` in `Player`), scales `preparationContainer.Height` by `offsetContainer.DrawHeight / offsetContainer.ChildSize.Y` whenever `OsuGame.ScreenOffsetContainer` has top toolbar padding so prebaked snapshots match full-height `Player` after the toolbar hides, blocks push until all preparations finish, and cancels/disposes them immediately on `OnExiting`, `OnResuming`, or `OnSuspending`.
  - Extended `BeatmapMetadataDisplay` with `PreparationText` reusing `blockingLoadLayer` (same 500 ms delay and pulse loop, tinted `YellowDarker`, hiding the loading spinner once faded in so spinner and text never overlap); pink `UserBlocked` ("Loading paused...") keeps priority when both are active.
- **0502** (`OsuModMafham.cs`):
  - Implemented `IPreparesInPlayerLoader` on `OsuModMafham` (`MafhamLoaderPrebaker` mirroring `Player`'s `RulesetSkinProvidingContainer`, `ScalingContainer(ScalingMode.Gameplay)`, and `OsuRulesetConfigManager`), showing `"Generating Mafham layer"` in `PlayerLoader` on cold misses, handing off cached snapshots via `MafhamLayer.AdoptCache()`, and entering `Player` with the 1 s `RETRY_PREPARE_TIME` lead-in. Direct `Player` pushes without `PlayerLoader` keep the 3 s–20 s in-game cold lead-in fallback. Cancelling mid-generation frees all FBOs/pools without touching `PictureCache` or writing `.mhc`/`.tmp` files.
  - Upgraded `.mhc` disk cache to v2 (`format_version = 2`, `render_version = 3`): fixed 28-byte header with a 16-byte SHA256 digest (dropped assembly MVIDs and renderer class name, kept cached skin file fingerprint + beatmap skin/colour/`SnakingInSliders`/set hash + 1-bit `IsUvOriginTopLeft`). Named files `{playHash}_{pfW}x{pfH}.mhc` by playfield pixel size so skin/setting switches overwrite in place (`max_resolutions_per_map = 2`, 512 MB LRU). `HasCache` verifies the 28-byte header; `TryLoad` leaves mismatched digests intact until overwritten.
  - Updated `Page.SnapshotFits` to compare width/height within 1 px and position at `currentRect.TopLeft` so shifting `ScalingPositionX/Y` reuses cached `.mhc` files, and closed the concurrent `Snapshot.extractFromBuffer` / `Dispose` image leak race.
- Tests & verification: updated `TestDiskCacheRoundTripAndEviction` and `TestPartialSnapshotMismatchRebuildsAllPages`, added `TestSnapshotPositionShiftReusesCache`, `TestPlayerLoaderPrebakeAdoptsCache`, `TestPlayerLoaderCancelMidPrebakeCleansUp`, and `TestPlayerLoaderPrebakeMatchesFullHeightWithToolbarOffset` in `Patchsu/work/p502-tests/TestSceneOsuModMafham.cs`. Verified standalone `0001 + 0001a + 0502` (without `0005`), `Vanilla+`, and the full 16-patch stack build `osu.Desktop` (Release, `-warnaserror`) with 0 warnings; full-stack headless tests pass (`p502-tests` 42/42 in `osu.Game.Rulesets.Osu.Tests`; `TestSceneMafhamExponentRolling` + `TestScenePlayerLoader` + `p1-tests` + `opt-tests` 50/50 in `osu.Game.Tests`). Verified offscreen on both `OpenGL` and `Deferred_OpenGL` (yellow banner visual check, upright screenshots, `ScalingPosition` shift disk hit, skin-switch in-place overwrite, and 1920x1080 animated `40 -> 0` toolbar offset with `Off` and `ExcludeOverlays` 0.85x scaling).

## 2026-12-06 · 0502 Mafham pause approach circle shown immediately on pause

- **0502** (`OsuModMafham.cs`): `AfterPauseApproachCircle` now triggers `markNextAfterPause()` as soon as `DrawableRuleset.IsPaused` becomes `true` (after gameplay starts, skipping `WaitingOnFrames`) instead of waiting until resume completes. For an already-live unjudged hit circle or slider head, it applies the normal-AR approach circle transforms directly to `ApproachCircle` and calls `ApplyTransformsAt(Time.Current, true)` + `UpdateSubTree()` so the approach circle is immediately visible at its exact scale and alpha during the pause screen and `OsuResumeOverlay` even though `FrameStabilityContainer` stops updating children while paused without a replay. If time changes while paused (replay seek), unpause re-marks the next object.
- Tests: updated `TestAfterPauseApproachCircle` and added `TestAfterPauseShowsImmediatelyWhilePaused` (`Autoplay = false` live-gameplay path, circle + slider head) in `Patchsu/work/p502-tests/TestSceneOsuModMafham.cs`. Verified `0001 + 0001a + 0502` (without `0005`), `Vanilla+` apply, and the full 16-patch stack build `osu.Desktop` (Release, `-p:TreatWarningsAsErrors=true`) with 0 warnings; full-stack headless tests pass (`p502-tests` 38/38 in `osu.Game.Rulesets.Osu.Tests`, `TestSceneMafhamExponentRolling` + `opt-tests` 14/14 in `osu.Game.Tests`).

## 2026-12-05 · 0502 Mafham 20-minute marathon performance & disk cache

- **0502** (`OsuModMafham.cs`, `OsuGameBase.cs`, `DrawableHitObject.cs`):
  - Replaced upfront copy creation and capped `MAX_PAGE_COST = 64` paging with unbounded exponential doubling pages (`16, 16, 32, 64, 128...`, O(log N) ≈ 11 pages on 20-minute maps), lazy copy creation, 64-cost ping-pong chunked building (`PremultipliedOver`, latest chunk first), proactive background binary splitting (`prefixCost <= max(16, page.Cost / 2)`), and non-blocking seek/rewind.
  - Added `SkinIsolatingContainer` + `FrozenSkinSource` (no-op `SourceChanged`, eliminating O(N²) multicast delegate churn that stalled `AsyncDisposalQueue`) and `FrozenPool` (reusing loaded `DrawableHitCircle`/`DrawableSlider` trees via `DrawableHitObject.Apply` with a 4-line `OnFree` `SyntheticHitObjectEntry` detach in `DrawableHitObject.cs`).
  - Added 1-per-frame `Snapshot` capture, direct-view `PremultipliedPictureView` (no duplicate per-page FBOs on retry/cache hit), fixed `Snapshot.BackgroundColour` to transparent black `(0, 0, 0, 0)`, anchored `updateStableSize()` over >= 120 ms real time, fixed top-left pixel snapping (`+ 0.01f`), and scaled cold lead-in (`GetColdPrepareTime`) up to 20 s above 2,500 cost.
  - Added persistent streaming-zlib `.mhc` disk cache in `<osu data>/patchsu-osu/mafham-cache/` (deferred next-frame draw-thread readback via `GameHost.DrawThread.Scheduler` for Veldrid/Deferred renderers + `VeldridDevice.ExtractTexture` fallback for `DeferredRenderer`, zero-LOH row streaming via `ProcessPixelRows` + `ArrayPool<byte>`, atomic `.tmp` rename, 512 MB global LRU, max 2 resolutions/variant, max 4 variants/map, auto-pruning corrupt/stale files) keyed by deterministic 64-bit FNV-1a `GetPlayKey`, skin file fingerprint, beatmap skin/colour/scaling/`SnakingInSliders` settings, renderer/UV origin, assembly MVIDs, and canvas resolution via `OsuGameBase.PatchsuDependencies` / `PatchsuCanvasSize`. Added `Page.DropSnapshotAndInvalidate()` recovery on partial snapshot mismatch.
  - Real-renderer offscreen benchmarks on 20-minute maps: `dense20` (6,432 obj) load 3,738 -> 667 ms (729 ms disk hit), prep 5,759 -> 3,550 ms cold / 434 ms disk hit (4.1 MB `.mhc`), pages 153 -> 11, managed 861 -> 173 MB cold / 111 MB disk hit, RSS 4,856 -> 715 MB cold / 624 MB disk hit, draw 5.77 -> 0.98 ms, 0 Gen2 GCs; `sliders20` (4,441 obj / 3,553 sliders) prep 19,718 -> 5,569 ms cold / 428 ms disk hit (3.6 MB `.mhc`), max draw 1,404 -> 31 ms cold / 21.8 ms disk hit, managed 3,382 -> 216 MB cold / 128 MB disk hit, RSS 9,727 -> 818 MB cold / 657 MB disk hit.
- Tests: added `TestMarathonScalingAndSeek`, `TestDiskCacheRoundTripAndEviction`, and `TestPartialSnapshotMismatchRebuildsAllPages` to `Patchsu/work/p502-tests/TestSceneOsuModMafham.cs`. Verified `0001 + 0001a + 0502` (without `0005`), `Vanilla+`, and the full 16-patch stack build `osu.Desktop` (Release) with 0 warnings; full-stack headless tests pass (`p502-tests` 37/37 in `osu.Game.Rulesets.Osu.Tests` and 2/2 in `osu.Game.Tests`).

## 2026-12-05 · 0502 Mafham approach circle Customise toggles

- **0502** (`OsuModMafham.cs`): added three independent `BindableBool` Customise toggles (all off by default): `FirstObjectApproachCircle` ("First object approach circle"), `AfterBreakApproachCircle` ("Approach circle after breaks", using `BreakPeriod.HasEffect`), and `AfterPauseApproachCircle` ("Approach circle after pause", bound to `DrawableRuleset.IsPaused` once gameplay has started and skipping `WaitingOnFrames`). `MafhamLayer` maps marked circles and `Slider.HeadCircle`s to their pre-stretch normal approach start time; `ApplyToDrawableHitObject` skips `FrozenObject` copies (so cached pages and `PictureCache` stay unchanged) and animates marked live approach circles at normal AR (`Scale` 4 -> 1, `Alpha` 0 -> 0.9, `FadeOut(50)` at `StartTime`, instant `FadeOut()` on hit, `Expire(true)`). Resuming from pause also refreshes already-live unjudged objects mid-approach.
- Tests: added 5 tests (`TestApproachCircleSettingsDefaults`, `TestFirstObjectApproachCircleOnly`, `TestAfterBreakApproachCircleOnly`, `TestAfterPauseApproachCircle`, `TestFrozenCopiesHideApproachCircleAtLowAR`) to `Patchsu/work/p502-tests/TestSceneOsuModMafham.cs`. Verified `0001 + 0001a + 0502` (without `0005`), `Vanilla+` apply, and the full 16-patch stack build `osu.Desktop` (Release, `-p:TreatWarningsAsErrors=true`) with 0 warnings; full-stack headless tests pass (`p502-tests` 34/34 in `osu.Game.Rulesets.Osu.Tests` and 2/2 + `opt-tests` 12/12 = 14/14 in `osu.Game.Tests`).

## 2026-12-05 · 0501 Alphabetical pattern checkbox order

- **0501** (`OsuModRandomV2.Patterns.cs`): added static `patterns_by_name` sorted alphabetically (`OrdinalIgnoreCase`) while leaving `patterns` and bit indices `0..15` untouched (saved scores, replays, presets, `open_pattern_mask`, `patterns[8]` preview, and `PatternCycle` RNG are unchanged). `PatternCheckboxes` populates the 2-column grid in column-down alphabetical order (left column Arc through Hub and Spoke, right column Ladder through Zigzag), and `formatPatternMask` lists selected patterns alphabetically.
- Tests: added `TestPatternCheckboxesAreAlphabeticalColumnDown` to `Patchsu/work/p500-tests/TestSceneOsuModRandomV2Settings.cs`. Verified `0001 + 0001a + 0501` (without `0005`), `Vanilla+`, and the full 16-patch stack build `osu.Desktop` (Release, `-p:TreatWarningsAsErrors=true`) with 0 warnings; `p501-tests` + `TestSceneOsuModRandomV2Settings` pass on both stacks (45/46 without `0005`, 46/47 with `0005` + `RitsuVariantOutputTest`, excluding pre-existing `TestSpacingSliderShowsPreview` wording assertion) and `opt-tests` pass 12/12.

## 2026-12-05 · 0002/0006/0010/0500/0501/0502 Compaction, header cleanup and optimisation grind

- **Headers**: standardized all 80 new `.cs` files across `0002`, `0006`, `0010`, `0500`, `0501`, and `0502` to begin with `//Patched for Patchsu`, replacing the 26 erroneous `Copyright (c) ppy Pty Ltd` headers on new files in `0500` (18) and `0501` (8) while keeping Modosu GPL-3.0 / Ritsu MIT notices beneath and leaving upstream PPY headers on modified vanilla files untouched.
- **0002** (18,128 -> 18,102 lines, -26; deleted dead `LocalPriorityPolicy.cs`):
  - `LocalProfileOverlay`: `lastLookFade` `BufferedContainer` now starts at `Alpha = 0` and only enables when `usePageBuffer(true)` runs (eliminates idle full-screen FBO); `CachedDrawBuffer` reuses a `List<Drawable>` instead of allocating `.Where().ToArray()` every second; death countdown updates text only when hundredths change; `SectionTabs.dragTo` drops `.Cast().ToList()`; merged `HistoricalHeader` into `SubsectionHeader`, extracted `HoverHighlightButton` across 7 classes, deduplicated empty/pagination/`presentInSongSelect` helpers, dropped 3 dead fields.
  - `LocalProfileStatistics` & `LocalUnfinishedPlays`: batched unindexed Realm `MD5Hash` lookup for unfinished plays and deduplicated `ScoreInfo.Detach()` by `Guid` in `LocalScoreEntry.Load`; reused `Ruleset` per calculation run (optional 5th parameter preserving `0009` 4-arg calls); skipped JSON serialization for default-settings mods in difficulty keys; replaced 3 group sorts + 10 LINQ passes with single-pass `BeatmapAggregate`; removed double dictionary copy in `calculateMostPlayed`; kept `LocalUnfinishedPlays` writes under `sync` with cached indented `JsonSerializer`.
  - `LocalProfileStore` & `LocalBeatmapTags`: serialized `profiles.json` into a per-flush `MemoryStream` under `sync` and wrote bytes outside `sync` under `writeLock`; cached static indented `JsonSerializer` with `CheckAdditionalContent = true` for streaming reads; deduplicated `mutateProfile` and `addPlayStats`; dropped dead `LinkedScoreOwner.Clone()`.
  - `LocalProfileManager*`, `LocalPrioritySection`, `LocalSpeedrun`, `LocalProfileModRulesOverlay`, `LocalProfileAvatar`, `LocalAutoSwitchCondition`: fixed O(n*m) `Guid[]` scan in `addBanchoScores`, deduplicated `ToRealmUser`/`SyncedScore.From`/`runBanchoWorkers`/`publishStatisticsUpdate`, reused 8 `Box` drawables + `OverlayColourProvider` in colour picker preview, reduced speedrun timer allocations from 5 strings/cs to 1, reused `exclusive(...)` and deduplicated section/open builders in mod rules overlay, removed dead `LocalProfileAvatar.Rounded` and duplicate `Split` in `LocalAutoSwitchCondition`.
- **0006** (2,606 -> 2,659 lines): cached `IsModified`/`IsChokeFixed`/`IsPerfect` in `PerformanceSimulation.recalculate()` (killing per-frame LINQ `TickResults.All`), passed `() => Score.Accuracy` in `SetAccuracy` (2x faster binary search), moved `sameModsAndSettings` before `DeepClone`, prevented double `Task.Run` in `resetToScore()`, disposed previous `CancellationTokenSource`, removed per-frame `SimulationPanelMiddleContent.Update()`, and gated idle `EditableStatistic`/`SimulationNumberBox` text/matrix updates on layout change or focus.
- **0010** (2,692 -> 2,747 lines; vanilla `DrawableCollectionListItem.cs` diff cut 274 -> 78 lines, -71.5%): moved `AddSubCollectionButton` and folder item helpers out of vanilla `DrawableCollectionListItem.cs`, removed dead `CleanSegment`, stored `Node.Path` and sliced only on miss in `BuildTree`, extracted `SplitNonEmpty` and `collectionsIn`, moved `new GroupedBeatmapSet` inside `if (newBeatmapSet)`, precomputed `CollectionFolderGroupDefinition.Depth` and `HasSubFolders`, added `ReferenceEquals` + contiguous group cache in `refreshFolderVisibility()`, and tracked `hoveredRow`/`hoveredKind` separately in `updateMergeDrag` to stop per-frame Realm reads over invalid drop targets.
- **0500** (6,083 -> 5,051 lines, -1,032 lines / -69.5 KB; deleted `ModosuHitObjectGenerationUtils.Reposition.cs`): removed ~270 lines of dead RandomV2 leftovers from `ModosuHitObjectGenerationUtils*.cs` and merged into 2 files; downscaled `osu.Game/Textures/Ritsu/logo.png` from 256x256 (37.6 KB) to 64x64 (4.5 KB, drawn at 16 px); stored `HitSampleInfo[][]` + static fallback arrays in `OsuModHitSounder` (eliminating per-keypress allocations and `SkinnableSound` sample rebuilds); reused `TimingControlPoint` in `DividedMetronomeBeat.OnNewBeat`; replaced `OfType<DecoyCircle>()` and boxed `foreach` in `OsuDifficultyCalculator`; removed empty `CGIntSetting`/`CGBoolSetting` and wasted `TimingPointAt`/`.Last()` in `OsuModCircleGeneration`; optimized `OsuModNoSliding`, `OsuModReversedSliders`, `OsuModBeatmapVariant`, `OsuModEcho`, `OsuModDecoyCircles`, `OsuModSpacingAdjust`/`Overtime`, `OsuModHalfStream`, `OsuModSwing`, `OsuModMissChallenge`, `RitsuModPlaque`, `ModPitchAdjust`, and removed redundant `Ranked`/`AlwaysValidForSubmission` false overrides.
- **0501** (5,403 -> 5,161 lines, -242 lines; deleted `OsuModRandomV2.Utils.cs`): removed dead `RepositionHitObjectsClampOnly` (-116) and `ConvertSliderToStream*` (-109 net, moved `rotateVector` to `.Reposition.cs`), collapsed `PatternListVisibility`, reused `PatternCycle` without per-run closures or `Dictionary`, removed unused `int?` returns on `fit*Pattern`, precomputed equalize targets, skipped `getBaseRelativeAngle` and dictionary lookup for fixed angles, eliminated redundant `getSliderRotation`, hoisted `Sin`/`Cos`/`step0Angle`/invariants + lower-bound prune + span swap in `fitStepSequence`, precomputed 8 stretch directions, `DistanceSquared` prefilter in `closestNonAdjacent`, fixed per-frame `IEnumerator` and label churn in `OsuModRandomV2.Previews.cs`, reverted stray blank hunk in `OsuIcon.cs`.
- **0502** (3,192 -> 3,340 lines): replaced per-object `new Container()` disposal with reusable instance `disposalBin` on `MafhamLayer`, early-returned `Page.Update()` when screen rect is stable, added O(1) `unwarmCount`/`hasUnwarmCopies`, gated `disableKiaiFlash` on `ArmedState.Idle`, cached `Page.Cost` and pre-filtered `IApplicableToDrawableHitObject[]`, scoped `ReplayToggle.scan()` to `ModDisplay` instances, removed dead `FrontPageSize`; made `OsuModClickControl.Press` a `struct` with static `incompatible_mods`/`ExtraJudgement` and cached `judgementScale`; dropped redundant outer `Container` in `McOsuModPlaque`.
- Verification: `0500+0501+0502` without `0005`, `Vanilla+`, and the full 16-patch stack all build with 0 warnings; `RitsuVariantOutputTest` output is byte-identical to pre-grind baseline (`cmp -s`, 2.87 MB); `osu.Game.Rulesets.Osu.Tests` 168/168 and `osu.Game.Tests` 188/188 passed (excluding the pre-existing `TestSpacingSliderShowsPreview` wording assertion).

## 2026-12-04 · 0001a/0003/0004 LiveStarRating HUD components and shared skin component groups

- **0001a** moved `SkinComponentGroupAttribute` (`osu.Game/Skinning/SkinComponentGroupAttribute.cs`) and the grouped sidebar hunks in
  `SkinComponentToolbox.cs` and `SkinEditor.cs` from `0004` into `0001a`, so `0003` and `0004` can both group skinnable components into
  dedicated skin editor sections without `0003` depending on `0004`.
- **0003** added `LiveStarRating` (`osu.Game/Screens/Play/HUD/LiveStarRating.cs`), `ArgonLiveStarRating` (Argon style, `"SR"` label,
  `"##.##"` wireframe, `WireframeOpacity`/`ShowLabel` settings), and `LegacyLiveStarRating` (`osu.Game/Skinning/LegacyLiveStarRating.cs`,
  `LegacyFont.Score` digits only, e.g. `"4.73"`), grouped under `"Interface Improvements"` in the skin editor and not added to default
  layouts. Displays cumulative star rating up to the current hit object (2 decimals, invariant dot separator, rolling animation), updating
  on `ScoreProcessor.NewJudgement` and stepping back on `JudgementReverted` (back to `0` when all judgements revert). Moved
  `GameplayWorkingBeatmap` into `GameplayState` with a shared lazy `GetTimedDifficultyAttributesAsync` task (used by both
  `PerformancePointsCounter` and `LiveStarRating`, not tied to a single consumer's cancellation token; `Player.Dispose` cancels it through `GameplayState.CancelTimedDifficultyAttributes`, as the PP counter's own token did before) and zero-allocation
  `FindTimedDifficultyAttributes` manual binary search. Handles empty lists, failed tasks (`OnlyOnRanToCompletion`), and non-finite values.
- **0004** removed the three skin-group plumbing files now owned by `0001a`, keeping `[SkinComponentGroup(@"Pause reduction patch")]` on
  `PauseCountCounter`.
- Tests: added `Patchsu/work/p3-tests/TestSceneLiveStarRating.cs` and `TestSceneSkinEditorInterfaceImprovementsGroup.cs`. Verified
  `0001 + 0001a + 0002 + 0004`, `Vanilla+`, `0001 + 0001a + 0500 + 0501 + 0502` (without `0005`), and the full stack (with `0005`) apply
  and build `osu.Desktop` (Release, `-p:TreatWarningsAsErrors=true`) with 0 warnings. Targeted tests (`TestSceneLiveStarRating`,
  `TestSceneSkinEditorInterfaceImprovementsGroup`, `TestSceneSkinEditorPauseGroup`, `TestScenePerformancePointsCounter`) pass 15/15;
  `p1-tests` + `p3-tests` + `p4-tests` + `opt-tests` (`osu.Game.Tests`) + upstream `TestSceneSkinEditor` / `TestScenePerformancePointsCounter`
  pass 127/127. Visual HUD check rendered on dark, light, and coloured backgrounds.

## 2026-12-04 · 0003 Suppress carousel reset while song select context menu is open

- **0003** `OsuContextMenuContainer` / `LeftSideInteractionContainer`: added `OsuContextMenuContainer.IsMenuOpen` (`menu?.State == MenuState.Open`) and resolved `OsuContextMenuContainer?` in `LeftSideInteractionContainer` so entering the left side of song select while a context menu is open (such as deep left-expanding collection submenus from 0010) marks `mouseContained = true` without calling `resetCarouselPosition`. Closing the menu while the cursor stays on the left does not snap the carousel back; normal reset resumes after leaving and re-entering the left side.
- Tests: added `Patchsu/work/p3-tests/TestSceneLeftSideContextMenu.cs`. Verified `Vanilla+` and full stack apply cleanly and build `osu.Desktop` (Release, `-p:TreatWarningsAsErrors=true`) with 0 warnings; `p3-tests` + `opt-tests` (`osu.Game.Tests`) pass 52/52.

## 2026-12-04 · 0001a/0501 Seeded-mod star rating sync and slider-ending triples/bursts

- **0001a** seeded-mod (`IHasSeed`) star rating sync (`BeatmapDifficultyCache`, `PlayerLoader`, `BeatmapMetadataDisplay`, `BeatmapAttributeText`):
  `BeatmapDifficultyCache.computeDifficulty` clones `key.OrderedMods` with deterministic preview `Seed = 0` when any `IHasSeed` mod has
  `Seed == null`, so `ApplyToBeatmap` no longer mutates the cache key in place or leaks orphan entries on every Song Select / Mod Select lookup.
  `PlayerLoader` updates `BeatmapMetadataDisplay` with `CurrentPlayer.GameplayState.Mods` once the player loads with an unseeded mod, and
  `BeatmapAttributeText` resolves `GameplayState?` to display the exact seeded play's star rating and attributes in the HUD.
- **0501** slider-ending rapid runs (`OsuModRandomV2.AdvancedPatterns.cs` `isPatternRapidPair`, `Patterns.cs` `fitPattern` / `fitJumpPattern` /
  `orientTrailingSlider`): `isPatternRapidPair` allows a terminating `Slider` on the right (stopping the run right after it), so 1/4 triples,
  bursts and streams ending in a slider stay together instead of having the preceding jump run absorb the first circle and strand the slider.
  `fitPattern` orients terminating sliders in bounds via `orientTrailingSlider`, and `fitJumpPattern`'s trailing carry now carries trailing
  1/4 sliders too. `TransformationVersion` kept at 2 (maintainer decision).
- Tests: added `p1-tests/TestSceneSeededStarRatingSync.cs` and `p501-tests/OsuModRandomV2SliderEndingBurstTest.cs`, updated `isPatternRapidPair`
  in `p501-tests/OsuModRandomV2JumpMetricsTest.cs`. Verified `0001 + 0001a + 0501` (without `0005`), `Vanilla+`, and the full stack build
  `osu.Desktop` (Release, `-p:TreatWarningsAsErrors=true`) with 0 warnings. New tests pass (`OsuModRandomV2SliderEndingBurstTest` 6/6,
  `TestSceneSeededStarRatingSync` + upstream display tests 25/25, RandomV2 suite 32/32); full-stack `work/*-tests` + `work/opt-tests` pass
  174/177 in `osu.Game.Rulesets.Osu.Tests` (3 pre-existing unrelated failures) and 320/321 in `osu.Game.Tests` (1 timeout under parallel load).

## 2026-12-04 · 0001a/0500/0501/0502 Mod compatibility pass (fixed application order instead of blocks)

- **0001a** new `IAppliesAfterMods`: `WorkingBeatmap` runs the after-conversion and `IApplicableToBeatmap` loops through
  `InApplicationOrder<T>`, which moves a mod right after the last mod it `AppliesAfter`. Selections without such a pair keep their order.
- **0500** `OsuModBeatmapVariant` no longer blocks No Sliding, Mirror, Random, Spacing Adjust/Overtime and Random V2 (only Circle
  Generation and Target Practice). Variants apply after No Sliding; Decoy Circles after Random / Spacing Adjust / Spacing Overtime /
  Random V2. Classic's `LegacyHitPolicy` skips decoys, so Decoy Circles + Classic is allowed; Decoy Circles + Traceable is blocked
  (the cross is hidden). Circle Generation: Hard Rock allowed, Strict Tracking blocked (kickslider release threw in
  `OsuModStrictTracking`). No Sliding + Strict Tracking / Random V2 allowed. Miss Challenge + Target Practice and Hit Sounder + Relax
  blocked; Hit Sounder applies after Circle Generation / Target Practice and its list is a static array now. Pitch Adjust + Adaptive Speed allowed.
- **0501** Random V2 no longer blocks the variants and No Sliding (still Target Practice, Spacing Adjust/Overtime).
- **0502** Mafham blocks Strict Tracking (its sliders are not copied into the pictures).
- Kept as decided earlier: Circle Generation / Spacing Adjust/Overtime / Random V2 / Mafham combinations listed as compatible in
  `ModCompatibilitySyncTest`. Every newly allowed pair was blocked before, so no saved replay changes; `RitsuVariantOutputTest` dump
  is byte-identical before and after (54,720 lines). Tests: new `p500-tests/ModApplicationOrderTest` (same map in either order for NL+SL,
  NL+RS, RD/SA/SP/V2+DY; decoys stay next to their circle), `ModCompatibilitySyncTest` and `TestSceneModCompatibilitySync` updated.
  Full stack, 0500 alone, 0501 alone, 0500+0501+0502 without 0005, 0502+0005 and Vanilla+ build `osu.Desktop` with 0 warnings.

## 2026-12-04 · 0501 Jump patterns look like their shape

- **0501** jump runs (`OsuModRandomV2.AdvancedPatterns.cs` `applyAdvancedPatterns`, `Patterns.cs` `applyPatterns` / `scanJumpRun` /
  `fitJumpPattern`): sliders of at most 1 beat no longer end a run (on slider-heavy maps no runs existed: 1341554 0% -> 93.8% of jump
  objects shaped, all 4 test maps 26.7% -> 90.8%); single 1/4 doubles split the run instead of eating a shape edge; edges keep their
  true proportions (the 0.65-1.25 clamp and 0.4 end damping are gone) at the run's average map distance; open shapes walk
  `EdgeVectors` (no wrap step), periodic ones continue, wide ones are chunked; 24px playfield margin and `orientSliderInBounds`.
- **0501** `fitStepSequence` gets `shiftThreshold` / `playfieldMargin` parameters; defaults keep streams, bursts and literal streams
  bit-for-bit identical (`CheckNonJumpInvariance`: 32 cases recorded with the old code, all match). Old RandomV2 replays with jump
  patterns change (maintainer accepted; `TransformationVersion` is never stamped).
- Tests: `p501-tests` gets `OsuModRandomV2JumpPatternTest` and `OsuModRandomV2JumpMetricsTest` (Procrustes match of each run against the
  shape: every one of the 16 shapes 98.5-100% of runs under d < 0.08, was 1.4-67.6% under d < 0.15; Explicit diagnostics need
  `RV2_JUMP_BASELINE` / `RV2_JUMP_DUMP`). Grind done by a delegated agent (ledger in the local `work/p501/.grind/`). Full stack (with
  `0005`) and `0001 + 0001a + 0501` build `osu.Desktop` with 0 warnings; Random V2 tests 43/43, opt-tests 12/12. CLI bundle refreshed.

## 2026-12-04 · 0001a/0500/0501 Streamline bursts, RandomV2 literal streams and spacing rework (from StreamProto)

- **0001a** `ModSelectOverlay.updateCustomisation`: the customise button only counts settings without `HideInSettings`, so mods whose
  only setting is the hidden `TransformationVersion` no longer light up the cog.
- **0500** `OsuModHalfStream` (Streamline): streams become groups of "Burst size" notes (0-16, 0 = Auto from the map's most common 3-6 note
  burst, fallback 3) separated by "Beat skips" removed 1/4 notes (1-8, default 1). New combos of removed notes move to the next kept note.
  Runs shorter than `max(7, burst + skips + 1)` stay. Old Streamline replays change (maintainer accepted).
- **0501** RandomV2: section headers (Randomize / Patternize), "Per note type" default with old-score fallback, Literal shaped streams
  (closed shapes traced once, clearance growth, hub/crossing spreading, Spiral pattern), Burst spacing for every burst (map distance above 1x),
  Exponential -> Equalize (pulled halfway to the map's per-type average; old expo replays change, maintainer accepted), spacing tooltip per note type,
  `FastCircle` previews (102 -> 38 draw calls), allocation-free `OriginalStateStore` / `Reposition`.
  Random and Circle Generation stay compatible with RandomV2 (the prototype had made them incompatible; reverted per `ModCompatibilitySyncTest`).
  Flow-mode and no-pattern output unchanged (`RandomV2StreamMetrics.Compat` 60/60 in the prototype).
- Tests: `OsuModStreamlineGroupsTest` added to `p500-tests`; new `p501-tests` with `OsuModRandomV2LiteralStreamTest`, `RandomV2StreamMetrics`
  (Explicit, needs `RV2_MAPS`) and `RandomV2SettingsScrollTestScene`. Full stack, `0500`, `0501`, `0500 + 0501 + 0502` (without `0005`) and Vanilla+
  build `osu.Desktop` (Release) with 0 warnings. `TestSceneOsuModRandomV2Settings` updated for the new defaults (shared list
  tests pick "one list for all notes" first; Equalize has no "above 1.0x" note). Work + opt tests: `osu.Game.Tests` 318/318,
  `osu.Game.Rulesets.Osu.Tests` 137/138 (only pre-existing `TestSpacingSliderShowsPreview` fails); p1000-tests not run.

## 2026-12-02 · 0001a/0500/0501/0502 Symmetric mod compatibility, tooltip filtering, and synced custom mod pairs

- **0001a** `ModUtils`: `CheckCompatibleSet` now adds both `invalid` and `mod` (avoiding duplicates) when any `IncompatibleMods` entry matches in either direction, reverting the narrower `UserModSelectOverlay.cs` hunk so all `CheckCompatibleSet` callers (`UserModSelectOverlay`, `SoloSongSelect`, `SkinEditorOverlay`) behave symmetrically without modifying vanilla mod files (`0005`/`0008` untouched). Added `ModUtils.AreIncompatible(Mod, Mod)` and updated `ModPresetPanel.Select` and `DifficultyCalculator.CreateDifficultyAdjustmentModCombinations` to check both directions.
- **0001a** `IncompatibilityDisplayingTooltip.UpdateDisplay`: switched to `ModUtils.AreIncompatible` (so vanilla mod tooltips such as `Hidden` show incompatible patch mods such as `Mafham`) and filtered to `candidate.HasImplementation && (candidate.Type != ModType.System || candidate.UserPlayable)`, hiding unplayable system mods (`PMR`, `ECH`, `SWG`, `SV2`) while keeping `TD`, `AT`, and `CN`.
- **0500** `OsuModBeatmapVariant`: added `RANDOM_V2_TYPE_NAME`, `MAFHAM_TYPE_NAME`, and `OptionalTypes(params string[])`; synced `OsuModCircleGeneration`, `OsuModNoSliding`, `OsuModSpacingAdjust`, and `OsuModSpacingOvertime` with `OsuModBeatmapVariant` / `RandomV2`, `OsuModMissChallenge` with `ModSuddenDeath`, and `OsuModDecoyCircles` / `OsuModOneEye` optionally with `OsuModMafham`.
- **0501** `OsuModRandomV2`: added `OsuModBeatmapVariant` to `optionalIncompatibleTypes()`.
- **0502** `OsuModMafham`: added `optionalIncompatibleTypes()` (`System.Type.GetType`) for `OsuModDecoyCircles` and `OsuModOneEye`.
- Tests: added `ModCompatibilitySyncTest` and `TestSceneModCompatibilitySync` in `Patchsu/work/p500-tests/`. Verified clean apply and Release build (0 warnings, 0 errors, `-warnaserror`) for `0001 + 0001a + 0500`, `0001 + 0001a + 0501`, `0001 + 0001a + 0502`, `0001 + 0001a + 0500 + 0501 + 0502` (without `0005`), `Vanilla+`, and the full stack (with `0005`). `ModUtilsTest`, `MultiModIncompatibilityTest`, `DifficultyAdjustmentModCombinationsTest`, and `TestSceneModPresetPanel` passed (88/88); new `ModCompatibilitySyncTest` + `TestSceneModCompatibilitySync` + `TestOneWayIncompatibleSwap` + `ModCompatibilityOverridesTest` passed (42/42); `work/*-tests` (excluding `p1000-tests`) and `work/opt-tests` passed 98/100 in `osu.Game.Rulesets.Osu.Tests` (2 pre-existing/unrelated failures: `TestSceneOsuModMafham.TestWholeMapShownAtOnce` and `TestSceneOsuModRandomV2Settings.TestSpacingSliderShowsPreview`) and 451/452 in `osu.Game.Tests` (`TestSceneModSelectOverlay.TestSearchFocusChangeViaClick` failed; all work/opt tests in `osu.Game.Tests` passed).

## 2026-12-01 · 0010 Beatmaps in both parent and sub-collections show in both; folder count shows own sets only

- **0010** `BeatmapCarouselFilterGrouping.CollectionFolders`: removed the ancestor deduplication (`md5ToFolders` filtering and
  `BuildParent` / `ancestors`), so beatmaps added to both a parent collection and its sub-collection(s) appear in both (in
  `Group by: Collections` and in both the sub-folder and loose list under the `Collection` filter with `Group by: None`).
- Replaced `headerChain` with passing each folder's `header` directly into `emitContents` / `emitItems`, so a folder's
  count pill (`NestedItemCount`) counts only the sets (or beatmaps when ungrouped) directly in that folder, not sub-folders.
- Tests: updated `TestSceneBeatmapCarouselCollectionFolders` (`TestStructure`, `TestBeatmapInParentAndSubFolderInBoth`) and
  `TestSceneSongSelectCollectionFolders` (`TestCollectionFilterUpdatesOnChange`) in `p10-tests`. Vanilla+ and full stack
  build `osu.Desktop` (Release) with 0 warnings; all `osu.Game.Tests` work tests pass (350 passed, 1 skipped
  `TestLoginChatAndLeaderboard`) and `osu.Game.Rulesets.Osu.Tests` work tests pass 65/66 (only pre-existing
  `TestSpacingSliderShowsPreview` in `p500-tests` failed).

## 2026-11-28 · 0001 Settings footer shows the Patchsu version and the osu! tree it was built from

- **0001** `SettingsFooter`: "Patchsu V1.1" / "osu! 2026.1117.0+6 · 8cb6e6e68d", from `patchsu-build.json` next to the binary;
  clicking the second line opens the ppy/osu tree, RMB copies it. No file → vanilla footer.
- **Patchsu-CLI**: manifest `osuBase` (new, `patches.meta.json`), written into `patchsu-build.json` with `osuTree`
  (`osuRepo/tree/osuCommit`). Older releases without `osuBase` show only the commit.
- Tests: full stack and Vanilla+ build 0 warnings; checked on screen (scratch `OsuGame`). All work tests pass (383) except
  `TestSpacingSliderShowsPreview` (p500, failed before). `go test`: manifest
  `TestDisableRemovesDependents` (no "Local play" preset in meta) and tui `TestPickerFlow` fail before this change too.

## 2026-11-28 · 0001/0500/0502 Incompatible patch mods can be swapped again, plaques follow it

- **0001** `UserModSelectOverlay.ComputeNewModsFromSelection`: also drops selected mods whose `IncompatibleMods` list the clicked
  mod. Patch mods (0500/0501/0502) list vanilla mods one way, so e.g. Strict Tracking with No Sliding selected, RandomV2 with
  Streamline, or No Sliding with Reversed Sliders could not be picked at all (`OsuGameBase` stripped the clicked mod again).
- **0500** `RitsuModPlaque`, **0502** `McOsuModPlaque`: colour from `active.Value` instead of `NewValue`. The rejected selection
  reset `Active` inside the same change, so the plaque got a stale `true` and stayed in its selected colour.
- Tests: `TestOneWayIncompatibleSwap` added to p500-tests. Full stack and 0001 alone build 0 warnings; all work tests pass except
  `TestSpacingSliderShowsPreview` (p500, failed before this change too); p1000-tests not run (needs 1000).

## 2026-11-28 · 0002 Local profile page always opens at the top

- **0002** `LocalProfileOverlay.PopIn`: `scroll.ScrollToStart(false)` before `base.PopIn()`, so reopening the page starts at the top
  instead of where it was closed (the online profile does the same). Switching profiles while the page is open still keeps the scroll.
- Tests: `TestReopenStartsAtTop` added to p2-tests `TestSceneProfileSwitchScroll`. Full stack builds 0 warnings; p2-tests + opt-tests pass (105).

## 2026-11-28 · 0002 Best Performance placement numbers after "show more"

- **0002** `LocalProfileOverlay` `ScoresPanel.addRows`: once the best list is expanded past its first 5, every best row gets
  `ScoreRow.ShowPlacement(index + 1)`: a small number (size 12, `Content2`) fades in on the left and the row content's left padding
  goes 20 → 44 (400 ms OutQuint). Rows not loaded yet (page opening fully expanded) get it without animation in `LoadComplete`.
  The number sprite sits in the row's cached buffer (alpha 0 until shown), so no extra draw calls once settled.
- Follow-up: the number also slides 10 px right → left into place, and rows added by "show more" animate with the first 5 (they used
  to appear already shifted, since they aren't loaded yet when placed): `ShowPlacement(place, animate)`, animated from `LoadComplete`.
  A page opening fully expanded still shows them without animation.
- Tests: full stack builds 0 warnings; p2-tests + opt profile/statistics tests pass (42). Checked on screen (scratch `OsuGame`).

## 2026-11-28 · 0003 PP sort and leaderboard tooltip follow PP option changes

- **0003** `LeaderboardManager.FetchWithCriteria`: fetching the same criteria again clears `calculatedPerformance`, so the PP sort
  recalculates plays without saved PP after a PP option changes (0009 "Remove 'No Fail' from PP calculation" kept the PP from when
  it was on). Switching beatmaps keeps the cache. `LeaderboardScoreTooltip.SetContent` compares by reference: a re-fetched score
  has the same ID, so the tooltip kept the old PP until another score was hovered.
- Not fixed: while NF is ignored, the PP sort still uses a NF play's *saved* PP (with NF); 0003 doesn't know about 0009.
- Tests: `TestSceneLeaderboardPPSortRefresh` (p3-tests, fails without the fix). Full stack builds 0 warnings.

## 2026-11-28 · 0001/0002/0003 "Include ... in PP again" is green with the Target Practice icon

- **0001** new `MenuItemType.Positive` (`Green1` in `DrawableOsuMenuItem`), own block after the offline parts in the header.
- **0002** `LocalPerformanceExclusions`: already excluded difficulty / set / score gives a `Positive` item (was `Destructive`), so right-click
  menus show "Include" green. The F3 popover buttons ("all difficulties", "this difficulty") go `Green1` with `OsuIcon.ModTargetPractice`
  instead of the crossed-out `ModNoScope` (`exclusionColour`, picks by item type); `NO_SCOPE_ICON_SCALE` renamed `MOD_ICON_SCALE`.
- **0003** `MenuItemType.cs` / `DrawableOsuMenuItem.cs` hunks regenerated on top of `Positive` (no code change).
- Tests: full stack, Vanilla+, 0001+0002, 0001+0003 and 0001+1000 build 0 warnings; p2-tests, p3-tests + opt `PatchsuOptimisationTest` pass (136).

## 2026-11-28 · 0003 Submenus with nested items open left when their children wouldn't fit on the right

- **0003** `OsuMenu.updateSide`: a submenu the framework put on the right that has items with sub-items (`hasNestedItems`) now
  opens left (same `X` offset as before) when the room right of it is smaller than its own width (guess for the child width) and the
  left fits. The existing "keep going left" rule then sends its children left too, instead of the child flipping left over the
  root menu (e.g. a sub-collection under "Collections" in the beatmap menu). Neither side fits: framework placement as before.
- Tests: `TestNestedSubmenuWithoutRoomOnRightOpensLeft` (p3-tests `TestSceneSubmenuSide`, fails without the fix). Full stack, Vanilla+
  and 0001+0003 build 0 warnings; p3-tests, p10-tests, opt-tests and vanilla menu tests pass (opt `DumpVariants` needs the osu ruleset tests project).

## 2026-11-28 · 0006 Typed PP / accuracy removes misses when needed, mixes 100s and 50s

- **0006** `PerformanceSimulation.distribute`: when the typed value can't be reached with the current misses (even at all 300s),
  the fewest misses that reach it become 300s (binary search on the miss count), then the 300s are split as before. Misses stay
  when the value can be reached with them. The combo follows like after typing the miss count (`applyStep`: at cap or no combo
  breaks → cap, otherwise kept).
- The 300s are now lowered in steps of 50 points (a 100 costs 4, a 50 costs 5, `splitLoss` uses as few 50s as possible), so
  accuracy / PP fit about 4x finer than 100s alone; up to 3 50s show up before 100s run out. Header and remarks updated.
- Tests: p6 `PerformanceSimulationTest` adds `TestTargetRemovesFewestMisses` and `TestAccuracyMixesOksAndMehs`; `TestAccuracyTarget`
  allows up to 3 50s, `TestPerformanceTarget` expects an unreachable PP to remove the miss. Full stack and Vanilla+ build 0 warnings;
  p6 tests + opt-tests pass (37).

## 2026-11-28 · 0009 Results screen and leaderboard PP ignore No Fail again

- **0009** `PerformanceStatistic` (results) and `BeatmapLeaderboardScore.Tooltip.PerformanceStatisticRow` (leaderboard PP) showed the
  saved `ScoreInfo.PP`, which was calculated with NF, so the `PerformanceCalculator` hook never ran for them (profiles worked, they calculate).
  Both now skip the saved PP for NF plays while NF is ignored (`LocalNoFailPerformance.IgnoresSavedPerformance`) and calculate instead.
  Hunks have no leading context so they apply with or without 0004.
- Tests: `TestSceneNoFailSavedPerformance` (p9-tests). Full stack and 0001+0002+0009 build 0 warnings; all `*-tests` + opt-tests pass
  except p500 `TestSpacingSliderShowsPreview` (unrelated).

## 2026-11-28 · 0003 Music button mute / duck only resets when entering a beatmap

- **0003** `ToolbarMusicButton`: removed the toolbar-hide fallback release. The toolbar also hides on other screens (opening a score),
  which undid the mute / duck there. Now only a pushed `PlayerLoader` (gameplay, replays, spectating) releases them.
- Tests: `TestSceneToolbarMusicButtonClicks` toolbar-hide tests replaced by `TestToolbarHidingKeepsDuckAndMute`;
  `TestSceneMusicButtonMuteIntoGameplay` +`TestButtonDuckReleasedOnEnteringBeatmap`. Full stack and Vanilla+ build 0 warnings;
  p3-tests + opt-tests pass (opt `DumpVariants` needs the osu ruleset tests project).

## 2026-11-28 · 0003 Music button mute no longer triggers the "music muted" warning

- **0003** `ToolbarMusicButton` releases its mute / duck on `OsuGame.ScreenStack.ScreenPushed` when the new screen is a
  `PlayerLoader` (fires before the loader loads, so before `showMuteWarningIfNeeded`). Before, it waited for the toolbar to hide,
  which on the first entry only happens when `Player` is pushed, after the warning. Toolbar-hide release kept as a fallback.
  A 0 music volume set in settings still warns.
- Tests: `TestSceneMusicButtonMuteIntoGameplay` (p3-tests, Navigation; resets `MutedAudioNotificationShownOnce`, which
  `OsuGameTestScene` sets to true). Fails without the fix. Full stack, Vanilla+ and 0001+0003 build 0 warnings; all `*-tests`
  + opt-tests pass except p500 `TestSpacingSliderShowsPreview` (unrelated).

## 2026-11-28 · 0003 Tighter F3 Options menu, 0 / - / + hotkeys

- **0003** `FooterButtonOptions.Popover`: `OptionButton` 265×34 (was 50, corner radius 7), flow spacing 2, header padding 5 vertical,
  spacers 5. `OnKeyDown` maps `Number0` / `Minus` / `Plus` to options 10–12 (after 1–9).
- Tests: `TestSceneOptionsPopoverHotkeys` (p3-tests). Full stack builds 0 warnings; it, `TestSceneLookForSimilar`,
  `TestScenePerformanceSimulation` and song select options tests pass.

## 2026-11-28 · 0003 Look for similar icon, see-through menu scrollbar

- **0003** F3 Options "Look for similar" is light blue (like the right-click menu) and uses the Random V2 mod icon
  (`OsuIcon.LookForSimilar`, own copy `Textures/Icons/Patchsu/look-for-similar.png`, cropped square so it's not tiny; 0003 doesn't
  need 0500). Embedded through a "Patchsu icons" csproj `ItemGroup` and a `DllResourceStore` in `InitialiseFonts`.
- **0003** `OsuMenu` scrollbar at 0.5 alpha so it no longer hides the submenu arrow.
- Tests: `TestSceneLookForSimilar.TestOptionsPopoverIconAndColour`. Full stack, Vanilla+ and 0001+0003 build 0 warnings; all
  `*-tests` + opt-tests pass except p500 `TestSpacingSliderShowsPreview` (0500 RandomV2 description, unrelated).

## 2026-11-28 · 0003 Toolbar music button: middle-click mutes music volume, right-click ducks

- **0003** `ToolbarMusicButton`: middle-click now sets `audio.VolumeTrack` to 0 and back to the value before (not saved across
  restarts) instead of adding a 0 volume adjustment to `audio.Tracks`. The icon shows `FontAwesome.Solid.VolumeMute` whenever the
  music volume is 0 (also when set to 0 in settings). Right-click toggles `MusicController.Duck` (same parameters as
  `ManageCollectionsDialog`); the icon / volume bar dim (0.35) moved from muting to ducking. Duck is released on dispose and when
  the parent `Toolbar` hides (entering gameplay), so it doesn't carry into a beatmap. A middle-click mute is undone there too
  (only if the button muted it and the volume wasn't changed since). Mute and duck are exclusive: muting releases the duck,
  ducking while the music volume is 0 restores it first (otherwise `SetIcon` re-showed the icon at full alpha while still ducked).
- **0003** New setting `Interface.SwapMusicButtonClicks` (Patch 3 subsection, "Swap middle and right click on the music button").
- Tests: `TestSceneToolbarMusicButtonClicks` (p3-tests, uses a real `Toolbar`). Full stack and Vanilla+ build 0 warnings.

## 2026-11-28 · 0010 Move collections by dragging in Manage collections

- **0010** The right mouse drag (hold 500 ms) also moves: top quarter of a row (or half the gap above it) = next to that row
  (`MoveFolderInto(row path[..^1])`), bottom quarter = inside it (`MoveFolderInto(row path)`), middle = merge as before. A 3 px rounded
  yellow line (above the drag preview) shows where it lands, indented by `FOLDER_INDENT` (25, now also used for the row indent) for
  "inside". No line / border when it would land inside itself or where it already is. Sub-collections move along.
- Tests: `TestSceneManageCollectionFolders` +2 (bottom edge moves inside with sub-collections and beatmaps, top edge moves to top level,
  no line on its own parent).

## 2026-11-28 · 0500 Scores and replays with old mod acronyms load again

- **0500** `ConfiguredModExtensions.ToMod`: acronyms 0500 mods used before they were renamed resolve to the new ones
  (DCY → DY, HST → SL, HFR → OE, RDV2 → V2, RSL → RS, SOT → SP). Old scores in realm and old `.osr` imports get the real mod
  (with its settings) instead of `UnknownMod`, so their replays stay in sync.
- Tests: full stack builds 0 warnings. No test run.

## 2026-11-28 · 0500 RandomV2 spacing previews

- **0500** Jump spacing and Stream spacing sliders show the rhythm-row preview (with the current value) instead of a bare
  number, updating while dragging.
- **0500** Exponential jumps / streams previews say "Only works when … spacing is above 1.0x" while it is 1.0x or lower
  (the formula returns the distance unchanged there, so toggling it showed no change).
- **0500** Fixed: moving the cursor between pattern checkboxes passed over 4px gaps that showed the "Patterns" text tooltip.
- **0500** Previews always animate when the hovered setting changes: circles both shapes share slide, extra ones grow out of
  the last circle or shrink into it, lines follow, the box resizes and row labels crossfade. Before, only previews with the
  same circle count animated and the rest snapped.
- Checked: full stack 0 warnings; osu ruleset tests 41/41 (4 new in `p500-tests`); screenshots of the new previews and of
  transitions mid-animation.

## 2026-11-27 · 0003 "Look for similar" in the beatmap right-click menu

- **0003** New `MenuItemType.External` (light blue, `OsuColour.BlueLight`). `SongSelect.CreateLookForSimilarMenuItem` is added under
  "Copy link" in `SongSelect` and `SoloSongSelect.GetForwardActions` when `OnlineID > 0`: opens bobert-web recommendations for the
  difficulty (`LinkWarnMode.NeverWarn`) and posts a `SimpleNotification`. The F3 Options popover shows it white: colouring it there
  would change the `addButton` line 0006 uses as context.
- Tests: `TestSceneLookForSimilar` (p3-tests).

## 2026-11-27 · 0003 Submenus keep opening to the left

- **0003** `OsuMenu.updateSide` (after `base.Update`): the framework (`Menu.Update`) picks each submenu's side alone (right unless only
  left fits), so a narrow submenu under a left-opened one jumped right over its parents. If the parent `OsuMenu` opened left
  (framework `x2` origin on its submenu container, or our own offset) and the framework put this one right, set
  `X = -(triggeringItem.DrawWidth + DrawWidth)` when the left fits. Triggering item = the parent's item in `MenuItemState.Selected`.
  Moving the menu's own `X` (not the parent's submenu container) keeps the framework's `positionLayout` valid.
- Tests: `TestSceneSubmenuSide` (p3-tests; vanilla `OsuMenu` fails `TestNarrowSubmenuKeepsGoingLeft`).

## 2026-11-27 · 0010 Merge collections in Manage collections, top level only collection dropdown

- **0010** Song select `CollectionDropdown` lists only top level collections (realm query `NOT Name CONTAINS '/'`); picking one
  already includes its sub-collections.
- **0010** Manage collections dialog: its rounded mask moved to an inner `Content` container with an `OsuContextMenuContainer` around it,
  so menus and submenus can draw past the dialog's edges (a menu swallows mouse down, so clicking one outside doesn't close the dialog). `DrawableCollectionListItem` is `IHasContextMenu`:
  "Merge into" (own tree builder, a folder with sub-collections opens a submenu that starts with its own collection; excludes the
  row itself and its sub-collections), "Rename" (`FocusName`), "New sub-collection" (same as "+").
- **0010** Right mouse down on a row is handled by the row: released before 500 ms it opens the menu (`TriggerEvent` of a right
  `MouseDownEvent` on the context menu container); held 500 ms starts a merge drag in `DrawableCollectionList` (right button has no
  framework drag, so the list follows the mouse in `Update` only while dragging). Preview = Box + 2 texts at 50 % alpha, the target
  row's name box gets the focused-textbox border. Release over a valid row merges, anywhere else cancels.
- **0010** `CollectionFolders.MergeInto(realm, folder, targetId)`: beatmaps of the folder and all its sub-collections go into the target
  (flattened), the folder's collections are removed. `MergeIntoParent` shares the helper.
- New files: `Collections/DrawableCollectionList.CollectionFolders.cs`, `Collections/DrawableCollectionListItem.CollectionFolders.cs`.
- Tests: `TestSceneManageCollectionFolders` (+5: menu on release, merge from menu flattens, menu item outside the dialog, hold-drag merges,
  release outside cancels),
  `TestSceneSongSelectCollectionFolders.TestCollectionDropdownShowsTopLevelOnly`.

## 2026-11-27 · 0002 "Exclude from PP" menu items are red

- **0002** Every exclude / include PP menu item (difficulty, beatmap set, score sub-menu and its items) uses
  `MenuItemType.Destructive` instead of `Standard`, like the other big-change items below it.
- **0002** Song select options menu: "Exclude all difficulties from PP" (red) above Delete under "For all difficulties"
  (new `FooterButtonOptions.Popover.cs` hunk, `CreateBeatmapSetMenuItem(..., allDifficulties: true)`); "Exclude this difficulty
  from PP" shows red under "For selected difficulty" through the forwarded actions. Both use the No Scope mod icon
  (`OsuIcon.ModNoScope`), also in the right-click menus.
- **0002** Options menu: "Exclude this difficulty from PP" sits right after "Edit" (the popover moves the
  `LocalPerformanceExclusions.BeatmapMenuItem` before the first spacer). Right-click menu: right after "Clear all local scores",
  before "Hide". No Scope icon drawn at x1.9 in the options menu (`addButton(..., iconScale)`), measured against the pencil icon
  (mod glyphs have more empty space).
- Checked: full stack and 0001+0002 alone 0 warnings, `PatchsuOptimisationTest` + Bancho tests 22/22 on the full stack.

## 2026-11-27 · 0002 Fetched osu! plays don't keep osu!'s PP

- **0002** Fix: plays fetched from osu! without a replay kept osu!'s own `pp` (`SoloScoreInfo.ToScoreInfo` copies it into
  `ScoreInfo.PP`). 0003's PP sort only calculates PP for scores without one, so these sorted by osu!'s (often older) PP
  next to locally calculated PP. The fetch now saves them with `PP = null`; `clearBanchoScoresPP` (`TakeMigration(3)`, on load)
  clears it once on already fetched plays (no online ID, no replay file, on a local profile). Plays with a downloaded replay
  were already fine (`.osr` has no PP).
- Checked: `TestSceneBanchoTopPlays` 16/16 (new `TestOlderFetchedPlaysLoseBanchoPP`, fetch test asserts PP is null); p2 / p3 /
  opt tests on the full stack 117/117 (+ `RitsuVariantOutputTest`, a manual dump tool for the osu! ruleset tests). Full stack 0 warnings.

## 2026-11-27 · 0003 PP sort: a cancelled calculation no longer leaves a play without PP

- **0003** Fix: `LeaderboardManager.fillPerformance` kept a play's PP as "none" (sorted last as -1, cached in
  `calculatedPerformance` for the session) when its calculation was cancelled by a newer fetch: lazer's
  `BeatmapDifficultyCache` returns null on cancellation instead of throwing. It now checks the token before keeping the
  result. Seen as an older fetched play (first in realm order, so usually the one being calculated) sorting below a play
  with less PP while its tooltip showed the right PP.
- Checked: new `p3-tests/TestSceneLeaderboardPPSortCancel` (a difficulty cache that waits until released or cancelled) fails
  without the fix and passes with it; the user's two plays copied from their realm: 227.6 vs 180.4 pp, sorted right.
  Full stack 0 warnings, p2 / p3 / opt tests 119/119.

## 2026-11-27 · 0500 / 0502 New mod icons

- **0500** New icons for Decoy Circles, Miss Challenge and No Sliding; RandomV2 gets its own icon (`ritsu-random-v2.png`,
  `OsuIcon.ModRandomV2`) instead of stock Random; Pitch Adjust icon and Hit Sounder icon (`ritsu-hit-sounder.png`, `OsuIcon.ModHitSounder`) instead of Metronome.
- **0502** Click Control and Mafham get mod icons (`mcosu-*.png`) instead of acronyms. 0502 embeds them itself (OsuIcon entries,
  osu.Game resource store, csproj item), placed so it applies with or without 0500.
- All icons 120x84 white on transparent like the stock ones, from the maintainer's FigCraft file (`assets/`).
- Bigger after an in-game check: Decoy Circles, Click Control (x1.35), Miss Challenge, No Sliding, Mafham (x1.4, up to
  106 px wide) and Hit Sounder (x1.1). Pitch Adjust unchanged.
- Redrawn Decoy Circles, No Sliding and Mafham (taller eye) from the updated FigCraft file; RandomV2 x1.35, Mafham x1.5
  (112 px wide).
- Redrawn again: Mafham (infinity in the eye, FigCraft group "Mafham 2.2"), Decoy Circles (x1.45, 81 px tall), No Sliding, Hit Sounder.
- Redrawn Decoy Circles and No Sliding once more; No Sliding at x1.33 (0.95 of the earlier x1.4).
- Checked: each of 0500/0501/0502 on 0001 alone, every pair and all three apply and build with 0 warnings (without 0005 too);
  full stack 0 warnings; Mafham / Click Control / replay toggle / opt tests pass; a scratch test confirms every icon texture resolves.

## 2026-11-27 · 0500 RandomV2 settings tidied, hover previews

- **0500** RandomV2 settings in a fixed order: Jump spacing, Exponential jumps, Stream spacing, Exponential streams, Stream
  threshold (was Aim/Stream Divisor), Remove stacks, Angle style, Jump / Stream sharpness, Pattern mode, Patterns, Mirrored
  responses, Progressive spacing, Seed. Descriptions rewritten.
- **0500** "Angle style" dropdown (Random / Star / 45° / 90°) replaces the "Custom angle" toggle and the "Custom" angle.
  Patterns no longer need a toggle first. The saved settings (`CustomAngle`, `Angle`, masks) are unchanged, so old scores and
  replays give the same maps; presets with patterns selected but Custom angle off have the unused selection cleared once.
- **0500** Sharpness sliders now show whenever angles are random (they were hidden in the default mode while still used).
  "Pattern mode" (same list for all notes / per note type) copies the selection when switching. Mirrored responses and
  Progressive spacing only show once a pattern is selected.
- **0500** Hover previews with hit circles (Torus numbers): rhythm rows coloured stream / jump for the Exponential toggles and
  Stream threshold (live while dragging), angle path for Angle style and sharpness, each pattern's shape, mirrored pair,
  Remove stacks. Fixed: the Exponential tooltips ignored their setting's description.
- Checked: `RitsuVariantOutputTest` dump byte-identical before / after (0500 alone and full stack); new
  `p500-tests/TestSceneOsuModRandomV2Settings` 5/5, p502 + opt osu tests 37/37 on the full stack. 0500 alone and full stack
  0 warnings. Screenshots on black, light and coloured backgrounds.

## 2026-11-27 · 0002b P2P multiplayer lobby (LAN test)

- **0002b** New patch (needs 0002): Main menu → Play → "multi" opens "Multiplayer · P2P". Entering hosts a lobby on TCP 13381;
  "Create Code" shows an 8 symbol code (host LAN IPv4 + checksum, copied to the clipboard), "Connect via Code" joins one. Lobby members
  float around your own avatar like ranked play's queue; local profiles send their picture. Connecting only, no gameplay yet.
  No new dependencies.
- Checked: new `p2b-tests/P2PLobbyTest.cs` 7/7; on screen (scratch app, 2560x1440): three loopback guests appear (two with
  pictures, one without), one leaving fades out, no errors in the log.
- **0002b** Entry animation: header, notice and the two side columns slide and fade in one after another; the centre
  (your avatar and the lobby) scales in with OutElasticHalf. Leaving fades out. Content is centred vertically (same padding above
  and below). "Your code" is no longer ReadOnly, so it can be selected and copied; anything typed into it is put back.
- **0002b** Own background: osu!'s `Backgrounds/bg2` (`BackgroundScreenCustom`), blur sigma 5, colour Gray(0.6) (40% darker),
  instead of the menu's background with its triangles.

## 2026-11-27 · 0002 Speedrun takes the page's ruleset, cached profile pictures drawn 1:1

- **0002** "New 'Speedrun' profile" takes the ruleset shown on the profile page (`profileRuleset`, falling back to the game's),
  not the game's. Starting the run also selects that ruleset in the game (`mutableRuleset`, skipped while it's disabled), so
  the carousel shows the PP the goal counts. Plain / Sudden Death / Perfect Death profiles don't change the game ruleset.
- **0002** Fix: `CachedDrawBuffer` (statistics block, score rows) rounds its screen-space size to whole pixels
  (`ComputeScreenSpaceDrawQuad`). The frame buffer is `ceil(size)` pixels; drawn back into a fractional size with nearest
  sampling (pixel snapping) it dropped or doubled a pixel row depending on the sub-pixel scroll position. At 2560x1440 with
  UI scale 1, after the page springs back from an overscroll, text in the statistics block looked cut by 1px at the bottom.
- Checked: on screen at 2560x1440 (scratch app, 51 sub-pixel scroll offsets): before, the "PP history" text changed shape
  between offsets; after, it's the same at every offset. New `TestRunUsesPageRuleset` (taiko on the page, game on osu! →
  taiko goal, game switches to taiko); `TestSceneSpeedrunProfiles` 6/6. Full stack: Release 0 warnings, 273/273 + 50/50, 1000 applies on top.

## 2026-11-27 · 0003 skip button in breaks

- **0003** Solo plays and replays (`this is SoloPlayer || this is ReplayPlayer`, not multiplayer/playlists/spectating) show
  lazer's own `SkipOverlay` in breaks. `Player` binds `BreakTracker.CurrentPeriod`: on each break it adds one
  `SkipOverlay(target + MINIMUM_SKIP_TIME)` to `breakSkipContainer` (cleared when the break ends), target = period end − 3 s
  (the tracker's period, fade-out excluded). Only when ≥ 1 s is skippable. Skipping seeks there with samples disabled, like
  the intro skip. `SkipOverlay` itself is unchanged.
- **0003** Fix: in release builds the skip froze the playfield (music and timer kept going). `FrameStabilityContainer` ignores
  clock jumps over 500 ms after gameplay start as bad BASS times, except in tests and debug builds. The skip now turns
  `DrawableRuleset.FrameStablePlayback` off for one frame around the seek, as lazer's `SetGameplayStartTime` does.
  `TestSceneBreakSkip` also checks the frame-stable clock; with that guard forced on, it fails without the fix and passes with it.
- **0003** First Settings → Patchsu subsection for 0003: "Patch 3. Interface Improvements" → "Allow skipping breaks longer
  than 3 seconds" (`LocalInterfaceSettings`, `PatchsuSettings` "Interface"/"SkipBreaks", default on, read when the player loads).
- Checked: full stack, Vanilla+, 0001+0003 and full+1000 apply; full and Vanilla+ build 0 warnings. New
  `p3-tests/TestSceneBreakSkip.cs` 2/2; full stack (Release build): osu.Game.Tests 273/273, osu.Game.Rulesets.Osu.Tests 50/50 (p1000-tests left out).

## 2026-11-27 · 0002 Estimated global rank for all four rulesets

- **0002** New PP-to-rank curves for osu!, taiko, catch and mania (`LocalPriorityPolicy.Profiles.cs`, `osu_rank_curve` …
  `mania_rank_curve`, ~40 points each, highest PP first) from the osu! performance data dumps of 2026-11-05: every player of the
  top 10,000 plus 10,000 random players per ruleset (`rank_score` / `rank_score_index`). They replace the old osu!-only curve
  (Ritsu / Modosu / MOsu) and its exponential rule above the best sample. ln(rank) is interpolated linearly in PP (was rank),
  more PP than #1 is #1, below the lowest sample is the last rank. Median error against the real ranks: 0% at #1–9 (the
  samples), 1.5–3% at #10–99, about 1% from #100 down. The curves are a snapshot, so the top drifts as the leaderboard moves.
- **0002** API: `EstimateGlobalRank(string ruleset, double pp)` → `int?` and `EstimatePPForRank(string ruleset, int rank)` →
  `double?` (null for rulesets without a curve), `HasRankEstimate(string ruleset)`. The profile page, toolbar statistics update
  and Speedrun goals (`#rank` goals, the estimated other half) now work in every built-in ruleset; custom rulesets show "-" /
  "Not estimated for this ruleset." Profile page hint: "Estimate based on top 10000 and 10000 random accounts grabbed."
- Checked: 0002 applies on lazer + 0001 (tree identical to the work clone); full stack applies in glob order, 1000 applies on
  top; Release build 0 warnings. `TestSceneSpeedrunProfiles` updated (per-ruleset least-PP inverse at rank edges, more PP never
  gives a worse rank, custom ruleset gets no estimate): 5/5; other p2 tests 91/91. Full stack: 272/272 + 49/50 (Mafham
  `TestWholeMapShownAtOnce`, order-dependent, passes alone).

## 2026-11-27 · 0004 pauses in breaks, before the first object or after the last object are free

- **0004** Every recorded pause cost 7%, including pauses during the lead-in and in breaks. Now only pauses between the first hit
  object and the end of the last one, outside breaks, count. `LocalPausePenalty.CountPenalisedPauses(ScoreInfo)` checks the
  vanilla `ScoreInfo.Pauses` timestamps against the beatmap: before `CalculatePlayableBounds().start`, at/after its end, or inside a
  `BreakPeriod` with `HasEffect && Contains(time)` (the same break window as `BreakTracker`, fade-out excluded) is free. The beatmap
  comes from `LocalPausePenalty.GetBeatmap` (set by `LocalProfileManager` to `BeatmapManager.GetWorkingBeatmap(..).Beatmap`), only
  for scores with pauses, cached per score ID (+ beatmap hash, pause count). No beatmap / no objects: every pause counts.
  `ScoreInfo.Pauses` itself is never changed (it is submitted and sent to spectators). Applies to old scores too.
- **0004** Used by the results screen, leaderboard tooltips and profile statistics (both read the beatmap in `load()`, off the
  update thread). The pause counter skin component counts only pauses that cost PP (`gameplayState.Beatmap`, recalculated only
  when a pause is recorded).
- Checked: 0004 applies on lazer + 0001 + 0002; full stack applies in glob order, osu.Desktop builds 0 warnings. Tests: new
  `p4-tests/PausePenaltyFreePausesTest.cs` 7/7, p4-tests 11/11; full stack: osu.Game.Tests 269/269, osu.Game.Rulesets.Osu.Tests
  50/50 (p1000-tests left out; `p3-tests/TestSceneBreakSkip.cs` doesn't compile, `LocalInterfaceSettings` not found, unrelated).

## 2026-11-27 · 0002 "Fetch top plays": rate limit, own API key for other players, confirmation, 10-minute wait

- **0002** Every request Patchsu itself sends to osu! waits for one shared limiter (`BanchoRequestLimiter`, ≥ 1 s between
  request starts, process-wide, = osu!'s 60 requests/minute): player lookup, score pages, beatmap and replay downloads,
  API key tokens, through the account or the key alike. Lazer's own requests aren't limited.
- **0002** Where the plays come from (`LocalProfileManager.pickBanchoSource`): a profile named like the signed-in account
  (case-insensitive, space = underscore) goes through that account, with "Online lookups on local profiles" on while a local
  profile is active. Any other player needs the user's own osu! API key: group "osu! API key for other players' plays" in
  Settings → Patchsu → Patch 2 (client ID, masked client secret; `LocalProfiles.ApiClientId` / `ApiClientSecret` in
  PatchsuSettings.json). Player, score pages and replays then go through `api/v2` with a client-credentials token (`public`
  scope, cached, renewed on 401); a rejected key cancels the fetch with a message. Without a key, the fetch says so and sends
  nothing. Beatmaps are downloaded only with the signed-in account (without it: "N skipped (sign in to download their
  beatmaps)"). The fetch button is greyed out (and leads to online lookups) only while online lookups are off and no key is set.
  Files: `BanchoPlaySources.cs` (`IBanchoPlaySource`, `AccountBanchoPlaySource`, `ApiKeyBanchoPlaySource`), `BanchoRequestLimiter.cs`.
- **0002** Once the player is found, `BanchoConfirmDialog` asks "Fetch the top plays of X?" (says which account / key it uses and
  about the wait) before the score pages or anything else are requested; "No" or dismissing it ends the fetch. After a confirmed
  fetch ends (downloads included, also cancelled / failed), the next one waits 10 minutes (`BANCHO_FETCH_COOLDOWN_MINUTES`,
  all profiles, `LocalProfiles.TopPlaysFetchEndedAt` in PatchsuSettings.json, capped at 10 minutes if the clock goes back).
  During the wait the fetch button looks unclickable (`BanchoFetchCoolingDown`, cleared by itself when the wait ends) but
  clicking it still works: it sends nothing and posts the time left ("Try again in 7 minutes 5 seconds").
- Checked: 0002 applies on lazer + 0001; full stack applies in glob order, with and without 1000; Release builds 0 warnings.
  Tests: `TestSceneBanchoTopPlays` 15/15 (`TestOtherPlayerNeedsApiKey`, `TestOtherPlayerUsesApiKey`,
  `TestApiKeyWithoutSignInSkipsBeatmaps`, `TestRequestsAreRateLimited`, `TestDeclineSendsNothingElse`,
  `TestWaitStartsWhenDownloadsFinish`, `TestButtonGreyedOutWhileWaiting`; every fetch confirms via `confirmFetch()`, the setup
  resets the wait; settings items off screen don't animate, so colour checks scroll the button into view first), new
  `p2-tests/BanchoApiKeySourceTest.cs` 4/4 (mock HTTP server: token form, bearer + `x-api-version`, URLs, token renewal,
  rejected key, spacing), `TestSceneProfileColours` updated for the new settings group. Full stack: 262/262 + 49/50 Patchsu tests pass (the one is Mafham below);
  with 1000: p1000-tests + Bancho tests 50 passed, 1 skipped. `TestSceneOsuModMafham.TestWholeMapShownAtOnce` (0502) can fail
  when run in a batch (order-dependent, unrelated). Dialog and settings group checked on screen. Not checked against the real
  osu! API with a real key.

## 2026-11-26 · Patchsu-CLI uses the patches on GitHub's main branch when they're newer

- **Patchsu-CLI** On start, it now checks `Patchsu/patches` on the repo's `main` branch (`internal/release/branch.go`). If the last
  commit that changed it is newer than the built-in patches (`bundled-at`) and the files differ, those patches are used
  (header: `GitHub patches (main@<sha>)`) and downloaded into `<data>/releases/main-<sha12>/`. Before, only GitHub *patch
  releases* (`manifest.json` + `patches.zip`) were checked, and none are published, so it always said "built-in patches".
  Requests: the commit Atom feed (no API quota); the contents API only for a new, newer commit; if the API refuses (60/h
  unauthenticated limit), it downloads the raw files and compares them itself. Patch releases are still checked when the branch
  can't be read. `--release main` picks the branch patches (cached copy when offline); with no built-in patches and no patch
  release, the branch is used. `--no-update` still keeps the built-in ones.
- Checked: `go test ./internal/release` (new `TestUpdateBranch` with a fake GitHub), live run against GitHub (14 patches, identical
  to `Patchsu/patches`, second start from cache). `TestDisableRemovesDependents` (manifest) and `TestPickerFlow` (tui) already
  fail on HEAD without this change.

## 2026-11-26 · 0002 Total Play Time format, fetched osu! plays count

- **0002** Total Play Time is formatted like the website / lazer's `TotalPlayTime`: `5h 12m`, with whole days in front from
  24 hours on (`3d 4h 12m`; it used to stay in hours, e.g. `76h 12m`). New tooltip: the total in hours (rounded), or in
  minutes while that's under 2 hours (`80 minutes`, `2 hours`, `29,621 hours`). Counting is unchanged.
- **0002** Fix: plays from "Fetch top 200 plays" that kept no replay counted no play, hits or play time (only the ones whose
  replay was downloaded did, as synced plays). New `LocalProfile.BanchoScores` (profiles.json) lists them; statistics count
  them like synced plays (one play each, the map's length / rate as time, which is what osu!web counts for a pass). When a
  replay replaces such a play, the play leaves the list (the replay counts as synced). `MovePlay` treats them like synced
  plays. Plays fetched by older builds are marked once on startup (`LocalProfileManager.migrateBanchoScores`, profiles.json
  `Version` 1 → 2): local profiles' scores with no replay file and no online ID. Not separated from other plays in the UI.
  Known limit: a replay-less fetched play transferred to another profile by an older build is marked there too, so it counts twice.
- Checked: 0002 applies on lazer + 0001 (tree identical to the work clone), full stack applies in glob order, Debug build
  0 warnings. Tests: 79 + 8 Patchsu 0002 tests in the 0001+0002 clone, 251 + 50 Patchsu tests on the full stack, all pass.
  New tests: `p2-tests/PatchsuPlayTimeFormatTest.cs`, `TestSceneBanchoTopPlays` (fetched plays counted, `TestOlderFetchedPlaysCountedOnce`).

## 2026-11-26 · 0002 new setting defaults

- **0002** Defaults changed (`LocalProfileOptions`, `LocalProfileManager` bindables, `LocalPriorityPolicy.LocalMapsGivePerformance`):
  "Count LOCAL maps towards PP" **off** (was on), "Gray out scores that do not go towards PP…" (`ShowNonCountingScores`) **on**
  (was off), "Create profiles with mod rules" **on** (was off). Options are saved as a whole object, so existing
  `PatchsuSettings.json` values are kept; only setups without saved options get the new defaults.
- **0004** Context lines refreshed for the two `ShowNonCountingScores` defaults (no code change).
- Checked: full stack applies (glob order), Release build 0 warnings, p2/p4/opt tests 85/85 pass.

## 2026-11-26 · 0003b renamed to Search adjustments, `playdate` search keyword

- **0003b** File renamed `0003b-Scoreswithmod-Search.patch` → **`0003b-Search-Adjustments.patch`**, display name
  "Search adjustments" (`patches.meta.json`: file, name and description; id stays `0003b`, still only needs 0001, still in
  Vanilla+). Patchsu-CLI selections are by id, so nothing to migrate.
- **0003b** New keyword **`playdate`** (also `scoredate`, `datescore`): only beatmaps with a local play of yours set a given
  time ago. `playdate<=180d` (at most 180 days ago), `playdate>4w` (more than 4 weeks ago), `<`, `<=`, `>`, `>=`, `=`
  (within the smallest unit given: `=3d` is 3 up to 4 days ago) and `!=`. Units `y`, `M`/`mo`, `w`, `d`, `h`, `m`, `s`,
  combinable (`1y6M`); a plain number is days. Several conditions and `scorewithmod=` must all match **the same play**.
  New file `Filter/ScoreDateFilter.cs`.
- **0003b** Code: `BeatmapCarousel.ScoreWithMods.cs` → `BeatmapCarousel.LocalScoreFilter.cs`,
  `GetBeatmapsWithScoreWithMods` → `GetBeatmapsWithMatchingScore` (also the `BeatmapCarouselFilterMatching` property), new
  `FilterCriteria.ScoreDate` and `HasLocalScoreFilter`. With `playdate`, the cached result is reused for at most a minute.
  `scorewithmod` behaves as before.
- Checked: 0003b applies on plain lazer + 0001 and in the full stack (glob order); tests 312/312 pass
  (`ScoreWithModFilterTest`, new `ScoreDateFilterTest`, `TestSceneSongSelectScoreWithMod` with new date and date + mod
  steps, lazer's `FilterQueryParserTest` / `FilterMatchingTest`). Test copy of the patch: `p3b-tests/0003b-Search-Adjustments.patch`;
  fresh work clone `work/p3b` (0001 + 0003b; the old `work/p5b` clone is stale).

## 2026-11-26 · Every setting in PatchsuSettings.json, data folder renamed to patchsu-osu (breaking)

- **0001** New `LocalPriority/PatchsuSettings.cs`: one file, `<osu data>/patchsu-osu/PatchsuSettings.json`, holds every
  patch's settings, one section per patch, only values that differ from the default (indented, readable).
  `PatchsuSettings.Current.GetBindable(section, key, default, oldGameIniKey)` / `BindWith(…)` give shared bindables (saved
  250 ms after a change and when the game closes); `Get` / `Set` keep whole objects. It's loaded in `OsuGameBase.SetHost`
  before game.ini (two small hunks there: `Load` and a `Flush` in `Dispose`). On the first start it renames the data
  subfolder `osu-local/` to **`patchsu-osu/`** (only if `patchsu-osu/` doesn't exist yet) and keeps game.ini's old lines,
  so settings that used to live there are taken over once. A broken file is kept as `.broken` and defaults are used.
- **0002** `LocalProfileStore.DIRECTORY` is now `PatchsuSettings.DIRECTORY`. Patch 2's options and "Online lookups" are the
  `LocalProfiles` section (`Options`, `UseOnlineAccount`); an older `profiles.json` has them taken over once and then
  removed from it. 0004's pause penalty is part of those options, so it moves with them (0004 itself is unchanged).
- **0003** Reversed sorts (song select, leaderboard) are the `Interface` section; no more `OsuSetting` entries / game.ini lines.
- **0007** "PP step", "PP calc" and the PP slider cap are the `PPAwareCarousel` section (`PerfectPerformanceSettings.SECTION`);
  no more `OsuSetting` entries. Its PP cache folder is `PatchsuSettings.DIRECTORY`.
- **0008** Each combination is a value in the `ModCompatibility` section (`ModCompatibilityOverride.Setting` is now the
  value's name, `GetSetting()` returns its bindable); no more `OsuSetting` entry.
- **0009** The `NoFail` section replaces `patch12.json`; an existing `patch12.json` is taken over once and deleted.
- Old values: game.ini values are taken over on the first start and osu! drops those lines from game.ini on its next save;
  `profiles.json` options and `patch12.json` are taken over and removed. Downgrading to an older build afterwards starts
  those settings from their defaults and recreates an empty `osu-local/`.
- Not moved: 1000's per-server login file (`patchsu-<server>.ini` next to framework.ini) holds a username and token, not
  settings, and stays apart on purpose. The `OSU_LOCAL_DISABLE` env var keeps its name.
- Checked: every patch applies on its own `needs`, the full stack in manifest order and in glob order (same tree);
  Release builds with 0 warnings for the full stack, Vanilla+ and 0001+0002+0004+0008+0009+0500+0501+0502 (no 0005).
  Tests: 83 non-visual + 50 osu! ruleset + 255 visual Patchsu tests pass (one visual test skipped).
  New tests: `p1-tests/PatchsuSettingsTest.cs`, `p2-tests/LocalProfileSettingsMigrationTest.cs`,
  `p9-tests/NoFailSettingsMigrationTest.cs`; the 0007 / 0008 / optimisation tests use `PatchsuSettings` now. Also fixed
  `TestSceneModCompatibilitySettings` still expecting `PatchNumber` 11 from before the renumbering.
- Docs: README, GUIDE, CONTRIBUTING, build script messages, Agents/AGENTS (new rule: settings only through
  `PatchsuSettings`), Agents/CONTRIBUTING_AGENTS and Agents/PATCHES_AGENTS say `patchsu-osu/` and `PatchsuSettings.json`.

## 2026-11-26 · Patch renumbering (breaking)

Every patch got a new number and file name. Numbering is now: **0001–0499** Patchsu's own patches, **0500–0999** mods
ported from other clients, **1000+** custom server patches. **Everything below this section uses the old numbers.**

| New | File | Old |
|---|---|---|
| 0001 | `0001-Offline-Fix.patch` | 0001 `0001-patchsu-online-restrictions.patch` |
| 0002 | `0002-Local-Profiles.patch` | 0002 `0002-patchsu-local-profiles.patch` |
| 0003 | `0003-Interface-Adjustments.patch` | 0005 `0005-interface-adjustments.patch` |
| 0003b | `0003b-Scoreswithmod-Search.patch` | 0005b `0005b-scorewithmod-search.patch` |
| 0004 | `0004-Pause-PP-Penalty.patch` | 0006 `0006-pause-pp-penalty.patch` |
| 0005 | `0005-Replay-Toggles.patch` | 0007 `0007-replay-mod-toggles.patch` (0007a before 2026-11-25) |
| 0006 | `0006-PP-Simulation.patch` | 0008 `0008-pp-simulation.patch` |
| 0007 | `0007-PP-Aware-Carousel.patch` | 0010 `0010-perfect-play-pp-sorting.patch` |
| 0008 | `0008-Mod-Compatability.patch` | 0011 `0011-mod-compatibility.patch` |
| 0009 | `0009-No-Fail-Disable.patch` | 0012 `0012-no-fail-pp.patch` |
| 0010 | `0010-Collection-Folders.patch` | 0013 `0013-collection-folders.patch` |
| 0500 | `0500-Ritsu-Mods.patch` | 0003 `0003-mods-from-Ritsu.patch` (+ old 0007b / 0007c) |
| 0502 | `0502-McOsu-Mods.patch` | 0009 `0009-mcosu-mods.patch` |
| 1000 | `1000-Mamestagram-Server.patch` (local only, gitignored) | 0101 `0101-mamestagram-server.patch` |

What changed with it:
- **Apply order.** Glob / manifest order is now 0001 … 0010, then 0500 … 0502, then 1000: the Ritsu and McOsu mods
  apply *after* the other patches instead of between them. Checked: every patch applies cleanly in the new order and the
  full stack gives the same source tree as the old order (apart from the renamed comments).
- **Patch contents.** Only comments, patch headers and `PatchNumber` changed; no code behaviour. Settings → Patchsu
  subsections are now "Patch 4. Pause PP penalty", "Patch 7. PP aware beatmap carousel", "Patch 8. Mod compatability" and
  "Patch 9. Ignore No Fail" (were 6, 10, 11, 12), so the subsections stay in the same order. Headers that listed ranges
  ("also applies on top of 0001–0008") now say "together with every other patch".
- **Kept on purpose:** the `PATCHSU_REPLAY_MOD_TOGGLES` define keeps its name. (0009's `patch12.json` was kept by the
  rename itself; the settings change below then moved it into `PatchsuSettings.json`.) Mentions of the old split patches 0007b / 0007c are marked "old numbering".
- **`patches.meta.json`:** new ids, files and `needs`, entries in the new order, Vanilla+ is now
  `0003, 0003b, 0005, 0006, 0007, 0010`. Display names follow the file names: "Offline fix", "Scoreswithmod search",
  "Replay toggles", "PP aware carousel", "Mod compatability", "No Fail disable", "Ritsu mods".
- **Patchsu-CLI:** saved selections (`Patchsu-CLI.json`) and installed builds (`patchsu-build.json`) now carry
  `"idScheme": 2`; files without it are moved to the new ids when read (`manifest.MigrateIDs`, old 0007b / 0007c are
  dropped). Tests use the new ids; the bundled patch copy was regenerated. An *older* CLI binary reading the new manifest
  would map a remembered selection to the wrong patches; bump `minCli` / `Version` together if that matters for the release.
- **Test folders:** `Patchsu/work/pN-tests` renamed with the patches (p5→p3, p5b→p3b, p6→p4, p7→p5, p8→p6, p9→p502,
  p10→p7, p11→p8, p12→p9, p13→p10, p101→p1000). The test copy of the search patch is now `p3b-tests/0003b-Scoreswithmod-Search.patch`.
- **`.gitignore`:** the server patches pattern is now `/Patchsu/patches/1[0-9][0-9][0-9]-*.patch` (was `01*.patch`).
- **Docs:** README, PATCHES, GUIDE, CONTRIBUTING, LICENSE, screenshots/README, Patchsu-CLI/README, Agents/AGENTS,
  Agents/PATCHES_AGENTS (sections and table in the new order, numbering note added), Agents/CONTRIBUTING_AGENTS and
  the optimisation review notes use the new numbers. `Patchsu-CLI/DRAFT.md` is a historical draft and keeps the old
  numbers with a note on top. Older changelog entries keep the old numbers, since that's what was released then.
- Backup of everything before the rename: `Patchsu/work/old-patches/pre-renumber-20261126/` (local only).

### New patches
- **0005b** Search by play mods: `scorewithmod=HD`, `='Wind Up'` (exact name), `=HD,DT` (one play with both), `!=DT`, `=NM`.
  Reads the scores osu! already keeps; doesn't need 0002. In every preset with 0005. `scoreswithmod=` / `playwithmod=` work too.
- **0009** McOsu mods: **Mafham** (AR −∞, the whole map on screen at once, drawn into cached frame buffers) and
  **Click Control** (McOsu's Jigsaw 1: every unnecessary click is a miss). Both get a "from McOsu" plaque in mod select.

### Patch changes
- **0002** Speedrun profiles ("⋮" next to "+", named "SP Profile N"): set a PP or estimated-rank goal (`1000`, `#10000`;
  the other half is estimated as you type). A timer counts while the profile is active and stops, blue, with a "DONE!"
  notification when the goal is reached. "Reset SD/PF/SP profile count" resets their numbering too.
- **0002** "Fetch top 200 plays of <profile> from osu!" (Settings → Patch 2): adds that osu! player's best plays (current mode),
  downloads missing beatmaps after asking (one swipeable progress notification), then their replays where available.
  Skips plays already there.
- **0002** Estimated global rank no longer stops at #120: it keeps improving above ~18,300pp, down to #1.
- **0002** SD/PF: countdown is 30 s (setting brings back 1 minute), shows seconds only, and only the last 3 s make a sound.
  On the last look, Best Performance scores fade away one by one (lowest PP first, #1 last) and rows below glide up.
- **0002** Clicking a failed / quit play in Recent Plays opens its beatmap in song select.
- **0002** Fix: replayless plays on the song select leaderboard now also offer "Transfer score", PP exclusion and Delete.
- **0003 / 0004 / 0009** Added mods now come after osu!'s own mods in every mod select column; RandomV2 sits right under Random.
- **0003 / 0007** 0007a is now just **0007**; the 0007b / 0007c replay toggles moved into 0003 (Ritsu mods)
  and switch on by themselves when 0007 is applied. 0003 still builds without 0007.
- **0003 / 0009** Fix: "from Modosu / Ritsu / McOsu" plaque text could get stuck in the wrong selected colour.
- **0003** Mod plaques are capitalised: "from Modosu", "from Ritsu".
- **0005** New "Random" carousel sort (like F2 over and over; sets shuffled as wholes). Reshuffles when chosen again or on reopening song select.
- **0005** Leaderboard star rating moved next to the "Max Combo" caption so it lines up on every row.
- **0007** Bloom can be switched off in replays (the cursor eases back to normal size).
- **0009** Mafham: drawn invisibly in a 3 s lead-in (1 s on retry), no white glare, flicker, lag or missing pictures, pictures
  on whole pixels, semi-transparent skins look the same as live, no kiai flashing, no stutter on slider-heavy maps.
  It's a Fun mod, has no reading in star rating / PP, and has its replay toggle built in. "Far objects brightness"
  (10–100%) dims the next objects and shows as a rolling exponent on the −∞ AR (−∞^.5 at 50%).
- **0010** "PP calc" sits right under "Show converts" at the same width and shrinks with its "PP max" range when held.
- **0012** Fix: with NF score reduction removed, results panels and the in-game leaderboard order by the shown score.
- **0013** Collections menu: clicking a collection with sub-collections toggles the beatmap again. Manage collections:
  "+" and delete buttons no longer overlap. Collection filter keeps sub-folders on top. New "Merge into parent".
  Left / right arrows move past folder rows; shift+arrows step into sub-folders.

### Patchsu-CLI and build scripts
- Presets: **Vanilla+** (old Minimal Vanilla + 0013) and **Local play** (every patch).
- Patches are built into the binary; on start it checks GitHub for newer patches (`--no-update` skips, `--release TAG` /
  `--local DIR` pick a source).
- Data folder and install location can be chosen (`f` / `i` on the check screen), remembered for `build` / `uninstall`.
- The game, its installs and Patchsu-CLI.exe get the Patchsu logo as their icon.

## First public release

The repository goes public with these patches (see [PATCHES.md](PATCHES.md) for full description):

- **0001** Online restrictions: read-only allow-list for osu! requests, no submission / multiplayer / chat / update checks.
- **0002** Local profiles: profile page, local/unranked/unranked mod combinations/relax and autopilot/regular PP submission, estimated rank, auto-switch rules, local tags, Sudden Death / Perfect Death profiles that delete themselves whenever you trigger SD/PF, replay import / export, PP exclusions, failed plays in Recent Plays.
- **0003** Mods from Ritsu.
- **0005** Interface adjustments (reversed sorts, PP leaderboard sort, holding shift moves text ticker by 1).
- **0006** Pause PP penalty with a pause counter skin component.
- **0007a / 0007b / 0007c** Replay mod toggles for vanilla and Ritsu mods.
- **0008** PP simulation on a results-style screen; "Fix choke" turns misses into 100s (left click) or 300s (right click) and leaves slider ends alone.
- **0010** Perfect-play PP sorting and Farmability (from Ritsu). PP bar coloured like the star rating bar, capped at "1,000+" (setting to uncap).
- **0011** Unrestrict different mods compatibility.
- **0012** Ignore No Fail in PP/Scoring.
- **0013** Collection folders.
- **Patchsu-CLI**: cross-platform TUI that picks patches / presets and builds them.

Also optimisation pass over every patch file to try and match clean osu!lazer performance as much as possible, now mostly matches clean lazer (needs further testing). Added those findings as rules to [AGENTS.md](Agents/AGENTS.md)

## Before the repository

Patchsu started as two patches (online restrictions + local profiles) because I just wanted something I can play locally because of my personal reasons and problems, as well as my hyperfixated ADHD ass got access to Claude Pro, so I decided to actually implement something instead of waiting and flaming the game for my mistakes.

### Day by day

Only the bigger things are listed. The number next to each day is how many times a patch got saved as a new version that day
(backups and saved versions counted), just for fun.

#### 24 November · 78 changes
- Four new patches: perfect-play PP sorting and "Farmability" (0010), Hard Rock + Mirror together (0011), ignore No Fail in PP (0012)
  and **collection folders** (0013).
- Auto-switch rules understand things like `>5 <7` or `180, 190`.
- Failed and quit plays show up in Recent Plays with an F, like on the website.
- PP simulation got the results screen's rolling numbers, its own mod selection, a button on the results screen and a "Fix choke" button.
- Settings → Patchsu got one "Patch N." section per patch. The tab now comes with 0001, so patches with settings (0010, 0011) work without local profiles.
- Sudden Death / Perfect Death's last look now fades the page to grey.
- Collection folders also work with the collection filter, not only with "Group by Collections".
- No Fail can also stop halving your score (0012), and leaderboard scores show their star rating with mods (0005).
- **Patchsu-CLI**: a small program that picks patches and builds everything for you.
- Big optimisation passes: the profile page draws far fewer things per frame, PP sorting keeps a smaller cache, and a Ritsu mod class
  that accidentally broke osu!'s own Bubbles mod got fixed.

#### 23 November · 9 changes
- Pick your own profile page colour in settings.
- Grow / Deflate can be turned off in replays too, plus replay toggles for the Ritsu mods (0007c).
- Sudden Death / Perfect Death profiles name themselves ("SD Profile 3").
- **PP simulation (0008)**: type in any accuracy, combo or misses and see what the play would be worth.
- The pause counter got its own section in the skin editor.

#### 22 November · 30 changes
- Everything got renamed to **Patchsu**.
- New PP options: ignore "Unranked" mod status and count any play as ranked. The toolbar shows how your PP and rank change,
  just like after an online score.
- **Sudden Death and Perfect Death profiles**: miss once (or hit anything less than perfect) and the profile deletes itself after a
  last look at its page, with a red countdown.
- Each profile page gets its own colour.
- Replay mod toggles (0007a, 0007b): turn Hidden, Flashlight, DT and friends off while watching a replay, without changing the replay.
- "Rebuild play statistics from saved scores", and the profile page no longer jumps around when switching profiles.


#### 21 November · 9 changes
- The profile page got redone to look like the profile on the osu! website.
- Mods from Ritsu (0003) became their own optional patch.
- First interface tweaks (0005): reverse any sort with right-click, sort the leaderboard by PP, right-click the star rating bar,
  middle-click "Now playing" to mute.
- Pausing can cost you PP if you want it to (0006).

#### 20 November · 23 changes
- Local profiles grew up fast: a profile page, a right-click menu on scores (delete, export), profiles that only allow certain mods,
  dragging profiles into any order, moving a score to another profile.
- Play history and "Most Played" on the profile page.
- Local beatmap tags, and profiles that switch automatically depending on the beatmap you pick.
- The online patch was rewritten to be as small as possible: it only cuts online access and does nothing else.

#### 19 November · 4 changes
- Started with two patches: one that cuts osu!lazer off from the online stuff, and one that adds local profiles.
