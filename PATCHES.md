Initially I didn't think that this repo will grow out of hand very quickly, but lines of code kept stacking and stacking... Video showcase probably would cover most of the information anyway, so this file is just for myself keeping track of big features and features that differ from initial osu!lazer.

These are all patches for now that are available in this github repo, I tried to explain each change as simple as possible. Again, I'm not a programmer, especially in C#, but I do understand every change that these patches do even without any AI explaining them to me, so everything is tested and *should* work fine, if not, create Issue on github or join Discord and tell me your problem.

If you want to look at the code itself: every patch is a folder in `Patchsu/patches/`. New C# files are in `files/` as plain files, so you can just open them on GitHub, `edits.patch` is the small part that changes existing osu!lazer files (description of the patch is on top of it) and `tests/` are tests for that patch.

# Patch 0001. Offline-online-fix
This disables any submission activity from this client, you can only retrieve SOME* information. Every patch is dependent on it for obvious reasons, we don't want to submit anything nor make AI change something to allow this client submitting scores on Bancho. I do know that lazer itself is limiting capability of sending stuff to the servers whenever you run dev builds, but still think this is better than not having one.

## Feature
- Disable online thingies duh
- Beatmap downloading/updating works*
- Beatmap comments work*
- Leaderboards works*
- Downloading replays works*

# Patch 0001a. Patchsu hooks
This patch created to specifically hook other patches onto as its name suggest. Its easiest way to keep everything compatable while not changing big chunks of code or keep them in separate patches if we can retrieve everything from one.

## Features
- Adds 2 new colors for tooltips and popups. This differs from original osu!lazer, but this is smallest addition possible to make everything look neat
- Settings > Patchsu tab with one "Patch N." section per patch, every setting is saved in one file `patchsu-osu/PatchsuSettings.json` in your osu! folder
- Hover tooltips with little pictures for custom mod settings. Tried to make them look in the same style as lazer mod tooltips, but they might look AI for first few days
- Mods can prepare heavy stuff while the loading screen is up (Mafham uses it), instead of lagging when map starts
- Fixed order in which custom mods are applied to the map, so more mods can be combined without breaking each other
- Shared patch hooks so other patches don't collide on core files: automatic `Textures/**/*.png` embedding, `OsuIcon.FromTexture(...)` for custom icons, `IPatchsuGameModule` startup hooks, and `IPatchsuOsuModProvider` for registering osu! mods with reflection (when mods are incompatable and you click on them so they change between each other)

# Patch 0002. Local profiles
This is a massive one. Literally, insane amount of features.

## Features
- Local profiles with options to create profiles based on mod rules, as well as:
    - Estimated global rank based on your PP for every ruleset
    - Profile customisation with Profile Pictures, Banners (like osu!web), Profile Accent Color, Flag, and Nickname change
    - Sync your database scores with local profile name^
    - Auto switch between profiles on almost any trigger possible (BPM / Star Rating / Mapper / Map Tags, including local ones / Length / Title / Artist / Difficulty Names)
    - Sudden Death / Perfect mod dependent profiles that will 'self-destruct' if you miss / get anything lower than 100
    - Speedrun profile with in-game timer (IGT + RTA, counting break skips) that tracks whenever this profile is active, showing PP / Rank you need to reach (click the timer to end the run early)
    - Local maps / Unranked maps / Unranked mod combinations / Relax and Autopilot can all count towards PP with each being separate setting (works on Results V2 as well)
    - Recent Plays expire after 24 hours (matching osu!web); LOCAL map and Practice plays still show up in Recent Plays with greyed-out PP even when they don't count towards profile PP
    - Your actual Bancho profile top play downloading and import to local profile (with auto map and replay downloads, if Bancho has them)^^
    - Export your top 50 / All replays from local profile into folder
    - Import all replays from folder to your local profile (imports directly into lazer database)
    - Remove scores that can't be calculated (also from database)
    - Delete scores from local profile (with option to delete them from database as well)
    - Mod rules allows you to Block certain mods; Only allow selected mods; Allow selected mods with exact setting; Auto switch to profile whenever rule mod preset is activated
    - RMB profile switcher remembers your scroll position and includes a 3-dot create / instant-delete menu
    - Show score placement whenever you open more than 5 scores (slides outside score pills). Would love to see this as lazer feature, but it is not yet sadly

^ - if you have scores under same name in database (locally) as your local profile, game will suggest you to sync every single one of them to your profile. Changing your name/pfp/flag will reflect on local leaderboards as well if you sync them. Deleting your profile WITH scores that were synced WOULD NOT delete scores from database. They are kept as a separate connection and Patchsu gives them back to the player ID they belonged to before

~~^^ - Require API key for users other than the one you login with. You can fetch ONCE per 10 minutes with a rate limit of 1 request per second, complying with osu!API rules.~~ Due to recent change on osu!web, this feature is removed and dropped, only account you login with is supported, and downloading replays from it will count towards "Replays Viewed" in Bancho. Please read [this](https://github.com/ppy/osu-web/commit/229dc8f6fa66b08f459d3651bb8df3358773405b)

This is a massive patch on top of basic osu!lazer profile and database system that allow you to do basically whatever you want locally, count anything you want towards PP as well as create some challanges for yourself... *ahem* youtubers *ahem*...
I know the implementation itself might look a bit dry, but this is the best I could think of reusing same assets osu! already provides to not create something new/bad looking, or something that looks vibecoded.

# Patch 0002b. P2P multiplayer (Require 0002, early WIP)
Very early LAN test for peer-to-peer multiplayer lobbies (no gameplay yet, lobby connection only).

## Features
- Adds Play -> Multi -> P2P button
- Hosts a local lobby (TCP port 13381) with an 8-character join code (`XXXX-XXXX`) and "Connect via Code" to join another player on the same LAN or VPN
- Shows connected players avatars floating around yours (supports local profile avatars and osu! avatars)

# Patch 0003. Interface improvements
Lazer doesn't have a few basic features people actually want that I saw on GitHub discussions, so I added a few I read and could think of. They are split because 0003b feels kinda big for database and lookups imo, so I decided to split them just in case

## Features 0003:
- Score sort by PP
- Shows Star Rating pill on each score that represent SR with mods score was set with
- Shift+arrow keys allow you to move text cursor by 1. Surprisingly this is not implemented in lazer yet... for some reason
- Reverse sorting on right-click on Sort menu
- "Random" sort in the beatmap Sort dropdown mimicking F2 button
- "Play" and "Clear all local scores" are removed from the F3 menu for time being (Subjected to change).
- Right clicking on Star Rating slider will move FURTHEST slider end to your cursor, double right-clicking reset it to default (matches LMB), Mouse wheel click on Star Rating bar reset it to default 
- Shows skip button on breaks that are longer than 3 seconds, pressing it will move you to 3 seconds left in the break (can be toggled off)
- Fix RMB menus to always show on 1 side if there is not enough room for other sub-elements
- RMB on "Now Playing" muffles the music (same as if you were in "Manage Collections" window), MMB mutes music only (leaving UI sounds). Option to change mouse binds in Patchsu > Patch 3. Also automatically re-enables/unmuffles music when entering a beatmap or beatmap editor
- Adds 'Look for similar' button that uses [Bobert](https://bobert-web.pages.dev/) to both RMB and Options menu
- Consolidate options menu to allow for more things
- Support for `0`, `-` and `=` in options menu, increasing number of buttons usable from keyboard only from 9 to 12
- 'Live Star Rating' skin element (Argon and Legacy style) in skin editor under "Interface Improvements", shows star rating of the map up to the note you are on right now
- Beatmap carousel doesn't jump around anymore when your mouse goes to left side while RMB menu is open

# Patch 0003b. Search improvements.
Same thing but for carousel search :)

## Features 0003b:
- Adds `score(s)withmod=`, `play(s)withmod=` search function. Will show maps with local plays that were played with those mods. Supports acronyms `scorewithmod=DT` (including `PR` for Practice mode), multiple mods `=DT,HR,HD`, and full mod titles `scorewithmod='Double Time','Hidden'`. Also works with `!` to exclude them
- Adds `scoredate`,`datescore`,`playdate` search function. For example `playdate<=180d` will search for scores that are set within 180 days from now and show you those beatmaps. `<` `>` and `=` works as filters, as well as days `<30d`, weeks `>4w`, months `=1m` and years `<2y`. Example use case - whenever you import scores from Bancho to local profile you can filter out by date and remember your old maps without going through profile. Also works with `!` to exclude them
- Adds `play(s)doneby`, `score(s)doneby` search function. Will show you maps that have local plays done only by that username. Supports full names `playdoneby='Nathan on osu'`, exclude sorting `scoresdoneby!=SP` (for speedrun profile exclusion if not renamed), sorting via current profile `playsdoneby=me` / `self`, excluding current profile `scoredoneby=other` / `others`

# Patch 0004. Pause PP Penalty (Require 0002)
First patch that requires local profiles to compile. I found out that Ritsu implemented skin element that counts your pauses in play, then found out that on any ranked play this will reduce your PP by 7% and it stacks, so 7% - 14% - 21% and so on. This worked on EVERY ranked play without an option to toggle... which is weird, so I added this in Settings > Patchsu > Patch 0004.
0002 Dependency is here to actually track those pauses in .json file rather than adding counter directly to lazer database

## Features:
- Pause counter skin element
- BeatmapAttributeText support as well to not break vanilla skins
- Compounding PP decay with each pause by 7%. Received penalty can be seen in result screen after small delay
- Toggle option to count PP penalty or not

# Patch 0005. Replay mod toggles
All mod ports from different clients has this baked in. This is for vanilla lazer mods only, which I think is a really missing feature :(

## Features:
- You can disable any of these mods in replay view by clicking on their icons
    - Half-Time / Daycore (will remove pitch adjust as well)
    - Double Time / Nightcore (also removes pitch adjust)
    - Hidden / Traceable
    - Flashlight / Blinds
    - Wind Up / Down
    - Grow / Deflate
    - Muted
    - No Scope / Bloom

# Patch 0006. In-game PP simulation
Reuses result screen (both legacy and Results V2) and lets you edit every field present on it, including Total Score.

## Features:
- Adds 'Simulate PP' button in F3 (Options on the bottom bar) menu
- Adds 'Simulate PP' button in RMB menu on scores
- Adds 'Simulate PP' calculator button on both legacy Results and Results V2 (edits in place on Argon/Triangles/custom V2 skins with smooth scroll-up from More Statistics, and falls back to Argon V2 layout on Legacy skins)
- Freely change mods in simulation (reuses mod selection menu)
- Will math out any combination you need to do for desired PP/Acc/Score
- Buttons that:
    - Reset to score that was originally
    - Fix Choke, removes all misses and missed slider ticks replacing them with 100s on Left click and 300s on Right click, keeps missed slider ends though
    - Reset to SS
- Tab / Shift+Tab for quick input navigation in a fixed canonical order regardless of skin layout, making it possible to not use mouse completely

# Patch 0007. PP Aware beatmap carousel
Ported from Ritsu, thanks Azury <3

## Features:
- Adds Sort option 'Farmability' that calculates how quickly you can get PP relative to its overall difficulty via ` 1000×PP÷Seconds÷stars² `... works SURPRISINGLY well if you also filter by `status=r`
- Adds Sorting and Grouping by PP (for SS) with currently selected mod combination
- Right-click on Show Converts slides in a menu for max PP slider^, PP grouping steps^^ and PP calculation that is turned off by default. It will automatically calculate maps with mods selected if you Sort/Group by PP (Perfect play). Calculations are cached in `patchsu-osu/perfect-pp-cache-v2` in your osu! folder 

^ - limit minimal and maximum amount of PP visible in Grouping, think that slider being on 200-250 will only show you maps that are 200-250 PP for SS no matter the PP step value

^^ - PP step value is how big should be each collection. If you set PP step at 100, then collections will go 0-100, 100-200, etc.
Example: PP slider set on 140 ~ 190 and PP step at 10 will show 5 different groups that go 140-150, 150-160, 160-170, 170-180, 180-190. All counted for SS with YOUR CURRENT mods

# Patch 0008. Re-allow mod compatability
Lazer limits mods that can be combined with each other for various reasons, but not all of them make sense. This is OFF by default

## Features:
- Allow Hard Rock and Mirror to be combined again

# Patch 0009. No-fail PP and Score Multiplier reduction remove (Require 0002)
I like play with NF. I don't like how missing 1 time basically halves my PP on hard maps and I don't like that if I FC I get 0.52x score multiplier despite it being actual FC. This is local profile / cosmetic only change. Your scores stays intact whenever this applied. This will however touch PP in-game simulation if turned on

## Features:
- Settings > Patchsu > Patch 9.
    - Remove PP reduction for No Fail
    - Remove score reduction for No Fail (needs removed PP reduction first)

# Patch 0010. Sub-collections for collections
Remember osu!stable collection view? Think this but inside your lazer collections AS WELL as sub-collections

## Features:
- Adds support for sub-collections that are generated via / in the name of actual collection
- Show folders in beatmap carousel (default group boxes for top-level collections, mini group folders for child collections), sorted by folder names
- Folders can be switched through if you hold SHIFT
- Merge sub-collections, send all beatmaps from folder back to Parent (Initial collection thats before / )
- Updated F3 collection menu to allow for subfolder
- Sub-collections slide out from Parent collection do not make Parent hovered state unclickable^
- "Manage Collection" menu improvements, allowing you to create sub-collections, slide them around while holding right-click and a popup menu when you click on collection with RMB
- Beatmaps that are in both Parent and sub-collection show up in both, and folder count shows only maps that are in that folder itself

^ - Whenever you right click on beatmap/mapset, there is a 'Collection' section in the menu, which on hover show all your collections. Initially those menus are not clickable, however with this patch collections that are parents (so they show all subcollections) are clickable.

# Patch 0011. Practice mode
osu!std only for now. Its a massive patch featuring almost Davinci Resolve/Audacity type UI to locally create beatmap loops/custom cuts

## Features:
- 'Practice' button in Song Select beatmap options (F3) and RMB menu
- Strain graph on timeline to show exactly where is the hardest part (if KIAI doesn't exists)
- Crossfaded audio between loops with different fade styles (including beat-based and Tail variants to cover 99.9% of properly mapped cases)
- Live preview of the actual playfield with audio while you set things up (yes, if you mix cuts it will show how it actually plays in-game)
- "Play intro", "Play gaps between parts", "Continue after loops" toggles, and mirror modes
- Up to 8 different segments creation 
- Smoothing system that will try and adjust looped / transition between sections by incoming flow or angle for nearby objects (beta-test, but works surprisingly alright)
- Target length to auto-distribute loops between sections
- Argon/Legacy "Loop counter" skin elements in the skin editor, as well as BeatmapAttributeText support to not ruin your skin on default lazer
- Your setup is saved to .json file (for the last 20 beatmaps)
- "Save as beatmap" exports your practice setup as a separate beatmap set with `[Practice]` appended to it (clips intro audio to 15s and fades outro tail to 30s; clicking the notification jumps straight to it, and you can reopen setups from saved practice difficulties)
- Ogg Vorbis rendered audio (for smaller file size instead of WAV) with adaptive crossfades baked in
- Offset that you set on [Practice] maps will carry over to parent (togglable in settings)^
- Practice scores have their own score system and mint P rank badge on leaderboards. They are saved separately from normal scores, never count towards PP, grades, max combo, PP simulation or PP sorting (they still show in LP Recent Plays with greyed-out PP)
- RMB on Selected Mods filter in leaderboard > "Show practice scores".
- "Use this practice" on a score loads that setup again

^ - If you create a [Practice] difficulty of Freedom Dive (Arles) and change your offset on [Practice] beatmap set it will ALSO affect original beatmap offset, syncing between each other automatically. You can disable syncing from [Practice] to Parent, but not from Parent to [Practice]

# Patch 0012. Map gimmicks
osu!std only for now. Port of DeltaLazer's editor gimmicks with more support and features! If you don't know what DeltaLazer is, mappers can mark parts of a map (sections) or single notes that change how the map plays. So imagine that random section of a map can be played with HR, EZ or even Relax, and its all baked into beatmap :)

## Features:
- New "Gimmicks" tab in the editor (F6 hotkey to switch over, respecting F1-F4)
- Sections can force mods ~30 mods with their own settings, including both Vanilla and Patchsu specific
- "Invert if player has it" removes the mod for the section if the player entered beatmap with them
- "Remove clashing mods from player" turns off selected mods that can't be combined with ones that player entered beatmap with
- Section difficulty: CS/AR/OD/HP and slider tick rate, can change gradually over the section and optionally stay after it ends
- HP rules: drain/heal, HP cap, no drain, take HP if user miss hit within specific time window^
- Fail rules: No miss, No slider break, accuracy requirement, limits on 100s/50s/misses
- Per-note gimmicks:
    - Remove approach circle or force Hidden on one note
    - Fake notes that hit themselves (hitsounds can be turned off)
    - Decoys, start red and fade into combo color, clicking them is a miss
    - Required key, note is split green/red and only K1/M1 or K2/M2 can hit them
    - Own CS/AR/OD and HP gain/loss on hit
- Live preview of how the map actually plays with gimmicks right in the Gimmicks tab
- "Map Gimmicks" skin element showing the current/next gimmick, its mods, difficulty, rules and timer.
- BeatmapAttributeText support, as always
- Mod icons on HUD slide in/out when sections change (idk if this is the right way, but it can't be toggled right now)
- Star rating and PP count gimmicks (forced HR/DT/FL sections are counted as if you played with them)
- Two small stars next to the ruleset icon in carousel for maps that have gimmicks to easily see them
- ISOLATED FROM VANILLA LAZER! This won't break anything in your installation 
- Opens DeltaLazer gimmick maps (saving writes them in Patchsu's own format, which DeltaLazer can't read, meaning this is one way only. Patchsu maps doesn't work for Delta)

^ - you can set a specific ms window for hit objects (exactly like OD, but custom) where if user fail to hit in that specific window from the middle (i.e +-10ms) this will count as a 'miss' or remove specific % from HP

# Patch 0013. Extended difficulty
Lazer's "Extended Limits" in Difficulty Adjust stops at 11 (AR -10). This pushes limits as far as the math still works without 'breaking' the game. Maps with these values still open fine in vanilla lazer, it just sees them as 10, though cached UI might see them as Patchsu values (gameplay works fine).

## Features:
- "Extreme Limits" toggle in Difficulty Adjust next to "Extended Limits":
    - CS -10 to 12 (can be pushed further into negatives, but no reason to)
    - AR -20 to 12.9 (can be pushed further into negatives, but game is really struggling)
    - HP -1.6 to 63.3 
    - OD -20 to 19.9 (osu!std, OD 19.9 gives you 0.5 ms window for 50s)
- "Extended limits" checkbox in editor Difficulty setup, turns on by itself when you open a map that already uses them
- Small double-arrow next to star rating when map goes past lazer's own limits (after mods or even if a singular note goes past those limits, i.e gimmick maps)
- Hard Rock doesn't break or lower maps above 10, normal maps stay the same as vanilla
- ISOLATED FROM VANILLA LAZER! This won't break anything in your installation
- Hit error meters and tooltips show "Impossible" instead of negative ms
- Works with 0012, so sections and single notes can use extended values too :D

# Patch 0500. Mods ported from Ritsu client
Ritsu is a fork of Torii, which is a fork of osu!lazer with custom patches applied on top, so it's a double-hop to update. Rather, I ported everything over to clean lazer, because I trust peppy more.

## Features:
- Streamline, long 1/4, 1/6 and 1/8 streams are cut into small bursts. 'Burst size' (Auto picks the most common burst of the map) and 'Beat skips' set how many notes are kept and removed
- One eye, halves approach rate
- Decoy Circles, spawn Decoys near single notes with configurable Minimum Interval between each (in beats), appearance (Gray or use Combo color) and numbers on them (Either a cross, think fruit ninja bombs; Combo number from 0 to 9; Actual combo number). My personal favorite from all of new mods, its surprisingly fun to play with, for me at least :D
- Reversed sliders, make slider head appears on other end if sliders has no reverse arrows
- Hit sounder, hit sounds follows your clicks rather than objects with a few settings
- Pitch adjust, configures pitch of a song without actually speeding/slowing the map, useful if you run into copyright :D
- No Sliding, turns sliders into hit circles
- Spacing Adjust, scales object spacing up or down
- Spacing Overtime, grows or shrinks object spacing over the course of the map
- Circle Generation, generates hit circles in a square pattern
- Echo, adds a quarter-beat echo circle after isolated circles
- Phrase Mirror, reflects alternating phrases when entry and exit still fit
- Swing, shifts straight eighth-note pairs into a swing rhythm
- Metronome, plays metronome ticks at a configurable rate relative to beatmap BPM with a downbeat accent
- Miss Challenge, fails the play if you exceed the configured miss limit
- One Eye, Decoy Circles, Metronome, Hit Sounder and Pitch Adjust can be toggled off in replays when 0005 is applied
- Hover tooltips with previews on settings of Streamline, No Sliding, Decoy Circles, Spacing Adjust/Overtime and Circle Generation
- Random V2 moved out into its own patch 0501

# Patch 0501. Random V2
Random V2 used to be inside 0500, now its separate because it grew WAYYY to big. Score multiplier is 0.7x, same as osu!'s Random.

## Features:
- Settings split into "Randomize" (spacing, angles) and "Patternize" (patterns) sections
- Patterns can be picked separately for jumps, streams and bursts (default) or one list for everything
- Jump patterns actually look like their shape now (triangle is a triangle, square is a square), without leaving the playfield
- 'Literal shaped streams', streams trace the shape you picked
- Burst spacing and Equalize spacing for jumps / streams / bursts
- Triples, bursts and streams that end with a slider stay together
- Hover tooltips with animated previews of every pattern and spacing setting

# Patch 0502. McOsu mods
Another mod port, but this time from McOsu! I also got official approval from McKay for it :)

## Features:
- Mafham mod. Biggest thing to port out of all tbh...
    - Optimised things as much as possible by culling objects in separate chunks that are drawn static as one object, until ~10 objects, then each one wakes up.
    Tested on Ryzen 7 5600 + RTX 3060, easily renders 10 minute maps, so for average Mafham enjoyer this should be enough. ~~I will try to optimise it until it can run Unforgiving, but I can't promise anything~~ Unforgiving works now with new cache system :D
    - Customised culled object brightness from 100%, which is default Mafham, to 10%, which is just fun reading challange :D
    - Map pictures are generated on loading screen ("Generating Mafham layer") and cached on disk in `patchsu-osu/mafham-cache/`, so retries and next plays start in about a second.
    - Optional approach circle on first object, after breaks and after pause (all off by default)
    - Can be toggled off in replay view to see what you actually missed on
    - Is fully compatable with any other mod besides one that change how approach circle works
    - AR shows as −∞ with a 'brightness exponent' :D
- 'Jigsaw 1' renamed to 'Click Control'
    - Click that are not on object counted as misses (so they lower your accuracy and health)
    - Gaps over 5 seconds are ignored
    - There is no miss limit and it CAN go above object count, works fine
    - Doesn't work in breaks, first click on each spinner, before first object
