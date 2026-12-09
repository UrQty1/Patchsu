Changelog go in patch numerical order, so 0001 will be first and 1000 will be last unless its a breaking change.

## V1.5 Release

#### 9 December · 4 changes (Birthday refactor because LLM bullied me and said what I do is worthless)
- **BREAKING**. Every patch is a folder now instead of one big `.patch` file: `Patchsu/patches/<id>-<Name>/` with `files/` (new C# files and assets as plain files, ~83% of all Patchsu code, readable right on GitHub), `edits.patch` (small diff for existing osu!lazer files, ~17%) and `tests/`. `patches.meta.json` uses `dir` instead of `file`, so older Patchsu-CLI versions can't build these, update to 1.5. Nothing changes in game
- Tests moved from `Patchsu/work/p*-tests/` into each patch's `tests/` folder, shared performance tests are in `Patchsu/tests/opt-tests/`
- New `Patchsu/tools/patchdev.py` helper for building and making patches: `list`, `apply`, `open` / `save`, `test`, `verify`. See [CONTRIBUTING.md](CONTRIBUTING.md)
- `.gitattributes` keeps LF line endings in patches on every OS

#### 8 December · 3 changes
- Shared hooks for mods that never give PP (Practice), so they are left out of PP, local profiles, PP simulation and PP sorting even in builds without Practice mode (0001a, 0002, 0003, 0006, 0007, 0009)
- **New Patch**. Practice mode (osu!std for now). Song Select options > Practice: loop up to 8 parts of a map with crossfaded audio, strain graph, live preview, "Save as beatmap", and separate Practice scores with their own score system and `P` rank badge. Not in Vanilla+ preset... yet (0011)

Patchsu-CLI and releases
- Patchsu-CLI 1.5, comes with all 17 patches built in. Releases now also have ready to launch builds made by GitHub Actions: Linux `.AppImage`, Windows portable `.exe` and macOS `.dmg` (`osx-arm64` and `osx-x64`)

#### 6 December · 5 changes
- Custom mod got updated hover tooltips with little pictures of what they do (0001a, 0500, 0501, 0502)
- Mafham layer is generated on the loading screen now with "Generating Mafham layer" instead of in-game, disk cache got smaller and survives moving the playfield (0001a, 0502)
- Streamline 'Auto' burst size tooltip shows the burst size of the map you have selected (0500)
- Fixed Streamline splitting streams on maps with rounded timings, mid-stream BPM changes, and added 1/6 and 1/8 streams (0500)
- "Approach circle after pause" shows up right away when you pause, not after resume (0502)

#### 5 December · 4 changes
- Optimisation and clean-up pass, a lot of dead code removed and fewer allocations (0002, 0006, 0010, 0500, 0501, 0502)
- Random V2 pattern checkboxes are sorted alphabetically (0501)
- Mafham now runs fine on 20 minute maps now and caches its pictures on disk in `patchsu-osu/mafham-cache/`, so retries start in about a second (0502)
- **New Feature**. Mafham Customise toggles for an approach circle on the first object, after breaks and after pause. All off by default (0502)

#### 4 December · 7 changes
- Mods with a random seed show the star rating of the exact map you play, and custom mods are applied in a fixed order instead of blocking each other, so more combinations are allowed (0001a, 0500, 0501, 0502)
- **New Feature**. 'Live Star Rating' skin element (Argon and Legacy style), shows star rating up to the note you are on. Skin editor groups for patch components moved into 0001a so 0003 and 0004 can both use them (0001a, 0003, 0004)
- Beatmap carousel doesn't reset when your mouse goes to the left side while RMB menu is open (0003)
- Streamline is reworked: streams become small bursts with 'Burst size' and 'Beat skips' settings. Old Streamline replays change (0500)
- Random V2 got "Randomize" / "Patternize" sections, per note type patterns, literal shaped streams, Spiral pattern, Burst spacing and Equalize instead of Exponential (0501)
- Random V2 jump patterns actually look like their shape now. Old Random V2 replays with jump patterns change (0501)
- Random V2 triples, bursts and streams that end with a slider stay together (0501)

#### 2 December · 1 change
- Mod incompatibility works both ways now, so hovering a lazer mod like Hidden also shows patch mods it doesn't work with (Mafham), and synced incompatible pairs between custom mods (0001a, 0500, 0501, 0502)

#### 1 December · 5 changes
- Split non-offline Patchsu hooks, settings, menu colours and mod/variant plumbing out of `0001-Offline-Fix` into `0001a-Patchsu-Hooks` (0001, 0001a)
- Separated RandomV2 (`V2`) out of `0500-Ritsu-Mods` so Ritsu mods build without it (0500)
- **New Patch**. RandomV2 (`V2`) is now its own optional `0501-Random-V2` patch without the "from Modosu" plaque and with a `0.7x` score multiplier matching osu!'s Random mod (0501)
- Fixed RandomV2 pattern generation (`fitPattern` now fits inside the playfield from entry instead of silently dropping runs on pinned exit distance) and mod tooltip descriptions showing readable pattern names instead of raw bitmask numbers (0501)
- Beatmaps that are in both Parent and sub-collection show up in both, folder count shows only its own maps (0010)

#### 28 November · 9 changes
- Debug section now shows the Patchsu version, as well as what it was built on with exact tree it uses (0001)
- Fixed mods not toggle each other when they are incompatable via adding a hook for it. (0001)
- Added Best Performance numbering whenever you open more than 5 best scores (0002)
- Fixed Local Profiles not reopening at the very top, remembering their last scroll position (0002)
- Fixed PP calculation not being user friendly when you enter PP value that is higher than possible with current misses. Now also adjust misses to your desired PP value (0008)
- PP calculation now uses 50s when can't reach desired accuracy with 100s only for better accuracy in general (0008)
- Fixed Random V2 acronym not syncing with new one (RDV2 > V2) (0500)
- Fixed ALL old acronyms not syncing with new ones via previous alias (0500)

- Changed osu! cookie and entering phrase on Patchsu specifically^ (not a patch change, hardcoded)

^ - This was done for 2 reasons, 1 is to be compliant and re-distribute actual .exe files without reusing osu! main asset (will be taken down on first notice from 'ppy Pty Ltd' and return to basic CLI tool only); 2 is that end-user/viewer can see that this is NOT official osu! client, but rather a practicing one with custom features/mods, because it was confusing.

#### 27.5 November · 13 changes
- Added tooltip color handles allowing more variety. This differs from original osu!lazer, but this is change is as minimal as possible (0001)
- Fixed 'Exclude this difficulty from PP' and 'Exclude this beatmap from PP' to match lazer style (0002)
- Change 'Include this difficulty...' and 'Include this beatmap...' to use green color for better UX (0002)
- **New Feature**. RMB click on beatmap difficulty will show 'Look for similar', which will open it on [Bobert](https://bobert-web.pages.dev/) in your browser. Officially approved by tkn :D (0003)
- **New Feature**. You can now muffle music by right-clicking 'Now Playing' icon. Deafening on middle-click also got updated for better user experience^. Buttons are swappable. (0003)
- Fixed RMB menu to follow parent if switched sides^^ (0003)
- Fixed PP sorting not dropping internal PP values (0003)
- Made F3 menu slightly thighter and added `0`, `-`, `=` buttons to support it, so now you can select 12 options with-in keyboard instead of 9 (0003)
- Dimmed RMB menu slider slightly, as well as moved it to the right of the menu so it won't cover arrows for submenus (0003)
- Fixed collection folders showing their children in Collection sorting menu (0008)
- Added RMB press and hold functionality to Collection UI. Now you can hold RMB to drag collection to merge with other one if dropped on top, or moved to other parent; Click RMB to open small navigation menu for those features as well (0008)
- Fixed NF PP reduction disabling not updating leaderboard and score PP (0009)
- Redesigned Random V2 'Customise' UI entierly, now its A LOT more user friendly. Need feedback if possible (0501)
- Changed few mod descriptions, as well as acronyms to follow 2 letter rule. Nothing is affecting existing replays with those mods, only a visual/search within Mod Select change (0500, 0501, 0502)

^ - Muffle/Mute actions are interchangable, so when you muffle > mute > unmute, there is no muffle and vice versa. Muffle/Mute will also automatically undo themselves whenever you enter a beatmap. 

^^ - Default lazer behavior opens nested menus if they have space on the screen, otherwise they would open on opposite side. To not break/redesign what lazer already has, I've added safe-state where any collection will open the same way they parent opened. 
Example: RMB menu on beatmap difficulty will open a menu > You hover over collections > with patch 0008 those collections can also be hovered over because they contain subcollections. This would spawn windows all over the place.
Now: You hover over collections, they open on left side from initial window because there is no screen space for them > Every sub-collection will ALSO open to the left on hover.
This is not the best way to handle things, but I'm not redesigning official lazer functionality, rather fixing inconsistencies that patches introduces.

#### 27 November · 11 changes
- Updated Estimated Global Rank for osu!std, added for Mania, Taiko and Catch from [05 november](https://data.ppy.sh/) . Custom rulesets show "-". (0002)
- Small safety and UI update for fetching and importing profile scores from Bancho. (0002)
- Fixed PP sorting for Bancho plays (0002 + 0003)
- Right-click submenus that open to the left (like Collections on the carousel) keep opening to the left instead of jumping back over the menu. (0003)
- **New Feature**. Right-click a difficulty > "Look for similar" opens similar beatmaps on bobert-web in your browser. (0003)
- **New Feature**. Skip breaks. Solo plays and replays show the skip button in breaks. It skips to 3 s before the break ends. Settings > Patchsu > Patch 3. (0003)
- Fixed skip breaks freezing map xddd (0003)
- Pauses before the first object, after the last one, or in breaks no longer cost PP. This is retroactive. (0004)
- Updated mod icons for every new mod + .figcraft file for anyone wanting to check them out :)
- Fixed replay view bugging accuracy out (NOT actual bug in lazer, fixed bug on MY end)

Patchsu-CLI
- Uses the patches from GitHub's `main` branch when they're newer than the built-in ones (26 Nov).

## V1.1 Release

#### 26 November · 5 changes
- **BREAKING**. Patchsu changed patch numbering/naming:
  - 0001–0499 reserved for custom patches
  - 0500–0999 reserved for custom mods
  - 1000-1999 reserved for custom private servers (none exist yet)

**0001-0499 patches**
0001-patchsu-online-restrictions.patch > 0001-Offline-Fix.patch
0002-patchsu-local-profiles.patch > 0002-Local-Profiles.patch
0005-interface-adjustments.patch > 0003-Interface-Adjustments.patch
0005b-scorewithmod-search.patch > 0003b-Search-Adjustments.patch
0006-pause-pp-penalty.patch > 0004-Pause-PP-Penalty.patch
0007-replay-mod-toggles.patch > 0005-Replay-Toggles.patch
0008-pp-simulation.patch > 0006-PP-Simulation.patch
0010-perfect-play-pp-sorting.patch > 0007-PP-Aware-Carousel.patch
0011-mod-compatibility.patch > 0008-Mod-Compatability.patch
0012-no-fail-pp.patch > 0009-No-Fail-Disable.patch
0013-collection-folders.patch > 0010-Collection-Folders.patch

**0500-0999 patches**
0003-mods-from-Ritsu.patch > 0500-Ritsu-Mods.patch
0009-mcosu-mods.patch > 0502-McOsu-Mods.patch

- **Patchsu single setting file**, `patchsu-osu/PatchsuSettings.json` in the osu! data folder (0001).
- **Patchsu old folder rename**. The `osu-local` folder is renamed to `patchsu-osu` on the first start. Your old settings are moved over by themselves (from game.ini, profiles.json and patch12.json) and removed from the old places. (0001/0002/0003/0007/0008/0009)
- `Profiles with mod rules` and `Gray out scores that do not go towards PP` are now ON by default, `Count LOCAL maps towards PP` is now OFF by default. (0002)
- Fixed scores from Bancho did not increase Judgments/Playtime and were imported as NUL owner ID/ (0002)
- Fixed Total Play Time not matching osu!web / in-game profile viewer. (0002)
- New Feature. **Search scores by their set date**. You can now search scores by when they were set via `scoredate`,`datescore`,`playdate`, For example `playdate<=180d` will search for scores that are set within 180 days from now and show you those beatmaps. `<` `>` and `=` works as filters, as well as days `<30d`, weeks `>4w`, months `=1m` and years `<2y`. Example use case - whenever you import scores from Bancho to local profile you can filter out by date and remember your old maps without going through profile. (0003b)

## V1.0 Release

#### 25 November · ~50 changes
- **New Feature**. Speedrun profiles ("⋮" next to "+", named "SP Profile"). Set a PP or estimated-rank goal `1000 / #10000`, auto calculates rank from PP and vice versa. A timer counts while the profile is active and stops, blue, with a "DONE!" notification when the goal is reached. "Reset SD/PF/SP profile count" now resets SP numbering too. (0002)
- **New Feature**. Fetch top 200 plays for profile with the same name as your Local One from osu! (Settings > Patch 2): adds that osu! player's best plays (current mode), downloads missing beatmaps after asking (one swipeable progress notification), then their replays where available. Uses osu!api key for players that you are not loggined for^. Skips plays already there. Needs "Online lookups on local profiles". Added this because friend sent Neki!stable client and this is a dope feature. (0002)

^ - If you are loggined via profile, for example 'Mrekk', you will able to fetch your own scores for Local Profile called 'Mrekk' as well, because we reuse your own login for it, HOWEVER, if you login as Mrekk and try to fetch plays/replays for account 'Sytho', you will be rejected. We would violate osu!API rules otherwise. We fetch once per second at most. You also have a limit for one sync per 10 minutes for any profile after syncing is complete.

- Estimated global rank no longer stops at #120. (0002)
- SD/PF profiles countdown is now 30s with a setting that brings back 1 minute, shows seconds only, and only the last 3 s make a sound. On the last look, Best Performance scores fade away one by one. (0002)
- Clicking a failed / quit play in Recent Plays opens its beatmap in song select instead of doing nothing. (0002)
- Fix replayless plays on leaderboard bind to player ID for right-click menu. (0002)
- Custom mods now come after osu!'s own mods in every mod select column, RandomV2 still sits right under Random. (0003/0004/0009)
- Plaque text could get stuck in the wrong selected colour on custom mods. (0003/0004/0009)
- 0007b / 0007c replay toggles moved into 0003 (Ritsu mods) and don't need 0007's anymore. (0003)
- Added plural variants for play/scorewithmod= filter. (0005)
- New Feature. "Random" carousel sort F2 style. Reshuffles when selected again or on reopening song select. (0005)
- Combine 0007a and 0007 to 0007. (0007)
- Support Bloom for No Scope parity. (0007)
- New patch. **Mafham mod**. Drawn invisibly in a 3 s lead-in (1 s on retry), no lag on maps <10 minutes, semi-transparent skins look the same as live, no kiai flashing. Located at the bottom of Fun section. (0009)
- New patch. **Click Control**. Same as McOsu Jiggsaw 1. Misses can go past object count and will affect accuracy. (0009)
- Fix PP Calc button displacement. (0010)
- Fix No Fail score reduction removal not appearing in leaderboards. (0012)
- Clicking a collection with sub-collections allows you to add to main parent collection now. (0013)
- "Merge into parent" from subfolders option on RMB. (0013)
- Left / right arrows move past folder rows; shift+arrows step into sub-folders. (0013)
- Undid change where folders follow sorting rules. (0013)

#### 24 November · 78 changes
- Settings → Patchsu got one "Patch N." section per patch. Built in 0001 now. (0001)
- Auto-switch rules understand things like `>5 <7` or `180, 190`. (0002)
- Failed and quit plays show up in Recent Plays with an F, like on the website. (0002)
- Sudden Death / Perfect Death's last look now fades the page to grey. (0002)
- Big optimisation passes: the profile page draws far fewer things per frame, PP sorting keeps a smaller cache, and a Ritsu mod class that accidentally broke osu!'s own Bubbles mod got fixed. (0002/0003/0005)
- Leaderboard scores show their star rating with mods. (0005)
- PP simulation now look more presentable and polished. (0008)
- New patch. **Beatmap aware carousel**. (0010)
- New patch. **Incompatable mods compatable**. (0011)
- New patch. **Ignore No Fail in PP**. (0012)
- No Fail can also stop halving your score. (0012)
- New patch. **Collection folders**. (0013)
- Collection folders also work with the collection filter, not only with "Group by Collections". (0013)

Patchsu-CLI and build scripts
- Presets: **Vanilla+** (old Minimal Vanilla + 0013) and **Local play** (every patch).
- Patches are built into the binary; on start it checks GitHub for newer patches (`--no-update` skips, `--release TAG` /
  `--local DIR` pick a source).
- Data folder and install location can be chosen (`f` / `i` on the check screen), remembered for `build` / `uninstall`.
- The game, its installs and Patchsu-CLI.exe get the Patchsu logo as their icon.

#### 23 November · 9 changes
- Pick your own profile page colour in settings. (0002)
- Sudden Death / Perfect Death profiles name themselves ("SD Profile 3"). (0002)
- The pause counter got its own section in the skin editor. (0006)
- Grow / Deflate can be turned off in replays too, plus replay toggles for the Ritsu mods. (0007c)
- New patch. **PP simulation**: type in any accuracy, combo or misses and see what the play would be worth. (0008)

#### 22 November · 30 changes
- Client got renamed to **Patchsu** and got its own logo.
- Ignore "Unranked" mod status and count any play as ranked. The profile toolbar shows how your PP and rank change, just like after an online score. (0002)
- Sudden Death and Perfect Death profiles added: profile deletes itself after a last look at its page, with a red countdown. (0002)
- Each profile page gets its own colour. (0002)
- "Rebuild play statistics from saved scores" emergency button, and the profile page no longer jumps around when switching profiles. (0002)
- New patch. **Replay mod toggles**: turn mods off while watching a replay. (0007/0007a/0007b)

#### 21 November · 9 changes
- The profile page got redone to look like the online profile in-game. (0002)
- New patch. **Ported mods from Ritsu**. (0003)
- New patch. **Interface tweaks**: reverse any sort with right-click, sort the leaderboard by PP, right-click the star rating bar, middle-click "Now playing" to mute. (0005)
- New patch. **Pausing PP reduction**. (0006)

#### 20 November · 23 changes
- The online patch was rewritten to be as small as possible: it only cuts online access and does nothing else. (0001)
- Local profiles: a profile page, a right-click menu on scores (delete, export), profiles that only allow certain mods, dragging profiles into any order, moving a score to another profile. (0002)
- Play history and "Most Played" on the profile page. (0002)
- Local beatmap tags, and profiles that switch automatically depending on the beatmap you pick. (0002)

#### 19 November · 4 changes
- Started with two patches: one that cuts osu!lazer off from the online stuff, and one that adds local profiles. (0001/0002)
