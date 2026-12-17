<p align="center"><img src="assets/logo/logo.png" width="200" alt="Patchsu logo"></p>

<h1 align="center">
  <a href="https://discord.gg/QkXfPjNGPk"><img src="https://dcbadge.limes.pink/api/server/QkXfPjNGPk" alt="Discord Server"></a>
</h1>

<h1 align="center">Patchsu is a spiritual successor to <a href="https://github.com/McKay42/McOsu">McOsu</a> built on top of osu!lazer. Its only purpose is to try something new and keep original osu! feel and style as close as possible, while adding some features for practice and fun. </h1>

<h2 align="center">AI is used heavily. Everything that I CAN do manually IS DONE manually. Project is created to learn how to WORK with AI and GitHub using something I am passionate about</h2>

### If you just stumbled upon this repository and don't know what osu!lazer or osu! is -> go and play official client instead of this at https://osu.ppy.sh/ !!!

1. **Respect what osu!team does and how long they maintain their code for. Most of those AI shenanigans are only available because of how thought out human-written code is. AI could never do this or that quickly without them.**

2. Patches provided do not break any rules of osu! that are stated on the wiki, MIT licensing or fair use, **HOWEVER**, logging into third-party (especially AI) clients and using online features Patchsu still allow is technically unnecessary strain on osu!servers from not supported/approved source and might get you timed out or banned. Despite this, those patches are provided for, subjectively, *better* user experience and different improvements on the game as well as practicing stuff.

3. **I DO NOT recommend using this as main client**, unless you prefer local-focused play / banned, or just to fuck around with new mods/features. I update things pretty frequently for now, because I use it every day until my hyperfixation goes away (then it'll enter maintance state)

4. Client does not connect you to any server but official osu! one if **you login** into your account. You can create patches to connect to other servers/accounts as well and submit them as pull request if you want and custom server allows it.

5. I know how Peppy treat AI, however, this repository is 95% AI driven anyway because I'm not familiar with programming besides few .sh scripts. I do read code trying to understand it and test every feature A LOT for things to be polished and working. I'm not a programmer and never claim to be one, I just want to try things out and implement as much features as possible that are scattered between different clients in one so it would feel fun to play for **me** and other people. I try to treat it responsibly and actually think about features A LOT before actually asking to implement them as well as making mock-up designs firstly, but I can't do everything alone even with Claude/Neon help (+ I'm learning) and my ADHD takes the best of me, because there is just not enough time for me to test ALL the stuff.

## TL;DR

### [Download already compiled version!](https://github.com/UrQty1/Patchsu/releases/latest)
Since v1.5 every release has instant-launch builds with every patch applied: Linux `.AppImage`, Windows portable `.exe` (unpacks itself once into `%LOCALAPPDATA%\Patchsu-Portable`, then just launches) and macOS `.dmg` for both Apple Silicon (`osx-arm64`) and Intel (`osx-x64`). Plain `.zip` files are there too if you want them. 
Those will stay on the same patch and will not auto-update, meaning you need to download a new release manually for now/use CLI tool.

### [Download CLI tool that will set everything up for you automatically](https://github.com/UrQty1/Patchsu/releases)
Takes ~2 minutes max if you have medium-power PC, but initial setup needs to be done only once, then you just click enter a few times and everything is updated to latest, available on github, patch version.
I know that people hate when they need to research and do stuff when they just want to try things out, so there is also a GOLang based CLI tool that will guide you through everything you need to do and a short description of every patch if you forget something. I think this works on every version, but tested on Windows/Linux only and by 2 people only. If it doesn't work, please open an issue/download already compiled version

### Showcase video below; [click for Showcase screenshots](screenshots/)
No video yet, you've found/got recommended this repo while its still in its earlier stages

*put video here*

### [Everything these patches implement in great detail](PATCHES.md)

### [How to contribute/suggest stuff](CONTRIBUTING.md)
Or join discord on top of this README!!!

# What this repository is

Those are patches for osu!lazer open-sourced (that will stay that way, hopefully) client, its highly **recommended** that you compile yourself on your end via provided Patchsu-CLI files in release tab, you can mix and match those patches any way you want to create personal experience or to add things to the game you always wanted, but are too far along on ppy team roadmap. CLI automatically sync with this github repository to apply updated patches... Or downloading pre-compiled release that includes every patch applied to it with every feature on the time of compiling. Since v1.5 every patch is a folder in `Patchsu/patches/`: `files/` has the new C# files as plain files (~83% of all Patchsu code, so you can read and review them right on GitHub), `edits.patch` is a small diff for the parts of osu!lazer it has to touch, and `tests/` has that patch's tests. For human contributors, `Patchsu/tools/patchdev.py dev` opens the whole stack as one IDE-ready solution (one git commit per patch) with `fixup`, `sync`, and `rebase` helpers, and an on-demand CI workflow is available in GitHub Actions. Right now most of the features are aimed on a local-based play because of personal reasons, but this will expand in the future (hopefully), as well as you can submit your own patches on top of what already provided in the repo via Pull Requests, see [CONTRIBUTING.md](CONTRIBUTING.md).

<details> <summary> My incentive to do another 'github repo slop' when there is infinite amount of other clients </summary>

Everyone is making a their own fork of the client/server to implement features that they want, which on itself is a good thing, because people are trying stuff out, but having so many of the same 'private servers' or 'forks' that do mostly the same thing is kinda boring and repetitive, especially in the age of AI when you can iterate features faster than ever. I don't want for lazer to go close-sourced (as a possible consideration was stated in [this](https://youtu.be/hxz6ieZx_jQ) osu!update video), because experimenting and people trying stuff they want is the utmost priority to keep community healthy, no matter if the things are done with AI or not.

Instead, I'd love to actually experiment on my own and .patch stuff on top of base osu!lazer if that fulfills both osu!team (to pace at their own, implementing carefully crafted features without any AI) and community/mine (fuck around and do cool stuff that are fun to play with / can help people get better mentally or skill-wise) desires.
I think its a fair game as long as people don't annoy each other and act reasonable... Also I hate stable (stable is almost the same age as me bruh), McOsu is really old as well, and many clients do not update/keep up with lazer rather going their own path or just being a 'Private Server' client, so idea of .patch files that can be split up and built differently feels a lot better to me than dividing the community into many forks that serve different purposes (I'm aware that this repo will only contribute to this problem with 99% certainty either way, but I'll try to maintain it as long as possible).

</details>

## Patch logic
Every patch is dependent on 0001-Offline-Fix because NO WAY we should send any updates to your actual osu!profile, even if there is in-game protection from this, especially with how many patches there are. If you modifying the patches and removing this line, or you asking AI agent to do so - its on you, and I would HIGHLY advise not to.

Patches are stackable against each other. Patches with B or even C that becomes available if you apply patches that those depend on, because its a multilayer change in osu! code

Most patches are small and tweak little things, like few UI changes, but, for example local-profiles are really big and will force your computer to compile for longer time.

Patches are updated separately if possible, but to successfully test if it compiles I suggest testing it with minimal and maximum required of patches possible.

Patchsu uses the official osu! data folder (`~/.local/share/osu`, `%APPDATA%\osu`), so your beatmaps, skins and scores are shared with the official client. Patchsu's own data (settings in `PatchsuSettings.json`, local profiles, caches) lives in its `patchsu-osu/` subfolder (called `osu-local/` before; it is renamed on the first start). Scores submitted on this client still go towards your osu! database, so if you set a score with non-vanilla mod it will show so and refuse to launch replay, unless you view it through Patchsu. Only one of the two clients should run at a time.

### Most notable things implemented
All things here were heavily tested and works 99% perfectly out of the box!

<details> <summary> 1. Disabling almost* every connection and multiplayer feature from client. </summary>

Since 1.5.1 you need to enable osu!web request in settings for it to work. Plainly downloading and launching client will only allow you to login into your account and nothing more

  - *Beatmap downloading/updating and discovering works
  - *Beatmap metadata updating on launch works
  - *Pulling leaderboards works
  - *Profile look up from leaderboard works
  - *Replay downloading from leaderboard works
</details>

<details open> <summary> 2. Fully local profile page with every 'offline-lable' statistic and more... </summary>

  - Re-linking scores to local profile if the name are matching in database (think osu!stable local plays that you can suddenly submit to your account and manage from there)
  - Deleting every score with local profile deletion from database
  - Locking out profile with custom mod combinations and settings (you won't be able to pick any mods but the ones you selected when creating profile, configurable after creation through profile UI)
  - Mod auto-equip based on profiles
  - Auto-profile change when entering a beatmap with a specific tag / bpm / star rate / length *(if you are OCD pilled)*
  - Local beatmap tags submission after completion (because not every map tagged properly)
  - Estimated Global Ranking based on profile current PP (*yoinked from https://github.com/Azuuryy/ritsu*, snapshot updated to [November 2026](https://data.ppy.sh/) for all rulesets)
  - Obligatory Relax/Autopilot PP, because everyone do that lmao
  - Ignoring 'Unranked' mods status. Toggling this will only affect mods that makes plays count as Unranked. Unranked maps are still unranked
  - 'Everything is ranked mode' to match McOsu and Mosu. Every map counts as ranked on that specific profile / all profiles
  - 'Sudden Death' option, profile will automatically be deleted whenever you miss. Auto-deletes after 30 seconds (or a minute, in settings) / right after you close profile GUI *(yt content)*
  - 'Perfect Death' option, SD but PF *(yt content 2)*
  - 'Speedrun' option, set a PP or #rank goal and a timer counts how long the profile was active until you reach it. Works for every vanilla ruleset.
  - Importing replays as selected profile DIRECTLY in osu! database
  - PP exclusion for selected score/beatmap/mapset
  - Exporting top 50 / every score recorded on local profile
  - Syncing your top 200 from Bancho into local profile (this requires you to login into YOUR account and enable osu!web requests. Downloaded replays will count towards your 'replays viewed' statistic and is technically an obuse of a system if done a lot of times. Do it once and you'll be fine)
</details>

<details> <summary> 3. Togglable mods in replays</summary>
    
  - Half-Time / Daycore
  - Double Time / Nightcore
  - Hidden / Traceable
  - Flashlight / Blinds
  - Wind Up / Down
  - Grow / Deflate
  - Muted
  - No Scope / Bloom
  
</details>

4. Full in osu!lazer UI (result screen) PP simulation. See [screenshots](screenshots/) folder for preview

5. **Mafham** ported to lazer in a usable, optimised state, with an option to disable it in replay, with culled object brightness slider (if you don't want to learn the map, but still play Mafham for fun) and with optinal approach circles on first note / after each break / after each pause. Check [screenshots](screenshots/) for preview :D

6. **Practice mode** (osu!std only for now). Open Practice from Song Select beatmap options, pick one or more parts of the map and loop them with crossfaded audio (many fade variants to cover almost all songs!) and live preview. You can also save your setup as a separate beatmap with [Practice] added to original map name

7. **Map Gimmicks** (osu!std only for now). Basically port of [DeltaLazer](https://github.com/deltalazer/delta) mechanics over to Patchsu with a proper editor UI and few improvements. You can make sections of a map that force/take away mods, change difficulty gradually, set their own HP and fail rules (miss, slider break, accuracy). You can also set gimmicks on single notes: required key, fake notes, force Hidden or per-note difficulty.

# Documentation
[GUIDE.md](GUIDE.md) - if you want to build stuff yourself instead of my CLI tool

[PATCHES.md](PATCHES.md) - every patch, what it needs and what it does

[CONTRIBUTING.md](CONTRIBUTING.md) - how to write patches with `patchdev.py` (`dev` / `fixup` / `sync`) or report bugs

[AGENTS.md](AGENTS.md) - if you let an AI agent update/do anything, point it here

# License
This patch files use the MIT license, which matches the license of the upstream client (osu!lazer). I am not endorsed by Peppy or ppy Pty Ltd, this is a enthusiasm-driven project that main purpose is to port [McOsu](https://github.com/McKay42/McOsu) feeling and usability on top of lazer, be it practice or just fun challenges. Features will be taken down on demand from either party that we use features from, though, I got official approval from McKay42, tkn and Azuuryy for implementing their features into this client. Join [discord server](https://discord.gg/QkXfPjNGPk), email me on homtermail@gmail.com or add me on [Bancho](https://osu.ppy.sh/users/12158794)

**Exception:** the Modosu-derived mods (coming from [Mosu!](https://github.com/p-720/mosu) ruleset made for osu!lazer) in `0500-Ritsu-Mods` and the Random V2 parts in `0501-Random-V2` are GPL-3.0 (those patches add `LICENCE-Modosu.txt` / `LICENCE-Modosu-RandomV2.txt` to the tree), so a build that includes 0500 or 0501 is GPL-3.0 as a whole.

See [LICENSE](LICENSE) for more information.
