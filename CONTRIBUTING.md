# Contributing

Most of this repository is written with AI agents and I easily accept AI things, but **you** need to read it, test it and play with it, I won't ever accept half-ass pull requests that are written with Qwen3.6-7b and are just here because 'Hey this is really funny feature where osu logo changes to my logo from this very specific folder!'... Think about other people too, game is meant to be PLAYED and ENJOYED by humans, not AI agents... However, I'll admit that 95% of this repo is written by Neon and Opus xd

## AI agents

Point your agent at [AGENTS.md](AGENTS.md), it gives them everything they need to know, what every [patch](Agents/PATCHES_AGENTS.md) does in detail and how to [contribute](Agents/CONTRIBUTING_AGENTS.md) if you are an AI agent.

**Without 0001 nothing should build.** Every patch builds on the online restrictions. Pull requests that remove them, add write requests to the allow-list or submit anything to osu! servers won't be merged. Patches that connect to *other* servers (Akatsuki, Gatari, etc.) are fine, as their own patch.

## Suggesting a feature / reporting a bug

Open an issue if you found something / want to suggest, but don't want to use AI or don't want to write things yourself. If this is an actual problem and/or you are being reasonable, I'll try to implement/figure it out ASAP :)

For a bug, say which patches (or preset) you built, your OS, and the steps how can I reproduce it. Attach latest `runtime.log` and `performance.log` from the osu! data folder (`~/.local/share/osu/logs` on Linux, `%APPDATA%\osu\logs` on Windows) if the bug is severe and not simple thing.

For a feature, describe what you want to see; self-made mockups or screenshots would help a ton to see your vision. However, we will NOT be going off official osu!lazer development path and implement things that are reasonable, for example: 
- Implement multiplayer connection locally, so I can 1v1 my friends on your client with custom mods!
This is possible to do and does not contradicts lazer development, also our client is local-focused, so this can and probably will be done
- Implement mods like Aim-assist, Time-warp and *insert favorite cheat name* because this is local anyway so why not
No. This is going off track of lazer development and adds features that can be used maliciously for local-play-multiplayer, Custom servers and Official osu!Bancho. Fuck you in particular.

Features that make sense for vanilla lazer might already be suggested for official lazer build via [Discussion](https://github.com/ppy/osu/discussions) tab on GitHub, please check if its there, and if so, also link it for me to read through. For example [THIS](https://github.com/ppy/osu/discussions/38941) is a REALLY GOOD suggestion which has both really good description and self-made mockup and deserve to be both in .patch files and in official osu!lazer!

## Writing a patch

Since v1.5 a patch is a folder, `Patchsu/patches/<id>-<Name>/`, made against the upstream commit in `Patchsu/osu-lazer` (`670af6679e`) plus whatever it needs:

- `files/` - new files (C#, images, etc.) as plain files, copied into osu! as they are. Most of the code lives here, so people can read it on GitHub without digging through a diff.
- `edits.patch` - a small `git diff` of the existing osu!lazer (or earlier patch) files you had to change, with a plain-text header on top.
- `tests/` - tests for your patch, please write tests that thouroughly test new features, or at least core functionality for performance/edge-cases.

Can be merged and compiled automatically via `Patchsu/tools/patchdev.py`, it gives you two workflows (example written with Linux in mind, but this works on any system with just python)

### Option A: One-clone IDE workflow

Open the whole Patchsu code once with every patch applied as its own git commit and all tests loaded (if repo contains 13 patches, you'll get 13 commits):

```sh
python3 Patchsu/tools/patchdev.py dev                 # creates Patchsu/work/dev (one git commit per patch + tests)
# open Patchsu/work/dev/osu.Desktop.slnf (or osu.sln) in your IDE, edit code and run tests normally
python3 Patchsu/tools/patchdev.py fixup 0011          # fold your edits into patch 0011's commit automatically
python3 Patchsu/tools/patchdev.py status              # see uncommitted files, pending fixups, and unsynced patches
python3 Patchsu/tools/patchdev.py sync                # export changed patches back into Patchsu/patches/
```

To rebase the whole stack onto a newer `osu-lazer` commit later (for upstream update from ppy/osu):

```sh
python3 Patchsu/tools/patchdev.py rebase <osu-commit>
# resolve any git conflicts with `git rebase --continue`, then
python3 Patchsu/tools/patchdev.py sync
```

### Option B: Single-patch work clone
If you only want to touch one patch on its minimal base

```sh
python3 Patchsu/tools/patchdev.py open 0011 --with-tests    # work clone in Patchsu/work/p0011
# change whatever you want in Patchsu/work/p0011
python3 Patchsu/tools/patchdev.py save 0011 --include-tests # new files -> files/, edits -> edits.patch, tests -> tests/
```

### Creating a new patch

1. **Scaffold it automatically:**
   ```sh
   python3 Patchsu/tools/patchdev.py new 0012 My-Feature --needs 0001a
   ```
   This creates `Patchsu/patches/0012-My-Feature/` (`files/`, `tests/`, `edits.patch` header template) and adds it in sorted order to `Patchsu/patches/patches.meta.json`.
2. **Most patches should need only 0001a** (Patchsu hooks, which needs `0001`)
3. **Use `0001a` hooks instead of editing shared osu! files:**
   - **Icons & textures:** Drop PNGs under `files/osu.Game/Textures/...` (embedded automatically by `0001a`; put icon PNGs under `files/osu.Game/Textures/Icons/...`). Define icons in a `partial class OsuIcon` file under `files/osu.Game/Graphics/` using `OsuIcon.FromTexture("Mods/my-icon")` (which resolves `Textures/Icons/Mods/my-icon.png`).
   - **osu! mods:** Implement `IPatchsuOsuModProvider` in `files/osu.Game.Rulesets.Osu/Mods/` (discovered once by reflection, supports `GetModsFor` and `GetModsInsertedAfter`).
   - **Startup / DI hooks:** Implement `IPatchsuGameModule` in `files/osu.Game/Patchsu/` instead of editing `OsuGameBase.cs`.
   - **Settings:** Subclass `PatchSettingsSubsection` from `0001a` with `PatchNumber` and a summary of three words or less (e.g. "Patch 9. Ignore No Fail"). It's found by reflection, so you never edit the settings list. Save values through `PatchsuSettings.Current` in `patchsu-osu/PatchsuSettings.json`, one section per patch, not in `game.ini`.
4. **Write the header** on top of `edits.patch` (everything above the first `diff --git`): what the patch does, what it needs, and a short description of how it works (used by AI to keep [PATCHES_AGENTS.md](Agents/PATCHES_AGENTS.md) accurate). `save` and `sync` preserve the header.
5. **Check if it's still stackable.** Your patch has to apply on its own minimal needs base `(i.e 0001 + 0001a + your patch ONLY, nothing else)` and on the full stack, in manifest order. Prefer new files (they go to `files/` and never conflict) and `partial` classes, preferably don't rename things other patches touch. Patch IDs must be 4 digits plus an optional lowercase letter (`0014`, `0014a`).

Always check `git diff` before you commit to confirm only the patch you intended changed.

## Before opening a pull request

- `python3 Patchsu/tools/patchdev.py verify --build` applies the full stack, Vanilla+ and smaller combos to fresh clones and it should build every one of them with **0 warnings** if possible.
- `python3 Patchsu/tools/patchdev.py test <id>` (or `test opt`, `test all`). Test files live in `Patchsu/patches/<id>-<Name>/tests/` and shared performance ones in `Patchsu/tests/opt-tests/`. Add tests for what you change if its more than a few lines.
- Play it. Check it in the real game, not only in tests, if possible, make a small recording of what your patch does
- Mods that change beatmaps (`IBeatmapVariant`) must keep **byte-identical** output, or old replays break.

One patch per pull request please, otherwise I won't be able to keep up/test everything myself.

## License

By contributing you agree that your patch is MIT licensed, like osu!lazer, unless it ports code under another license (say so in the
patch header and add that license file to the patch's `files/`, like 0500 and 0501 do for GPL-3.0).
