# Contributing

Most of this repository is written with AI agents and I easily accept AI things, but **you** need to read it, test it and play with it, I won't ever accept half-ass pull requests that are written with Qwen3.6-7b and are just here because 'Hey this is really funny feature where osu logo changes to my logo from this very specific folder!'... Think about other people too, game is meant to be PLAYED and ENJOYED by humans, not AI agents... Despite this, 95% of this contributing page is written by Opus 5.5 xd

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

Since v1.5 a patch is a folder, `Patchsu/patches/<id>-<Name>/`, made against the upstream commit in `Patchsu/osu-lazer` (`8cb6e6e68d`) plus whatever it needs:

- `files/` - new files (C#, images, etc.) as plain files, copied into osu! as they are. Most of the code lives here, so people can read it on GitHub without digging through a diff.
- `edits.patch` - a small `git diff` of the existing osu!lazer (or earlier patch) files you had to change, with a plain-text header on top.
- `tests/` - tests for your patch, please write tests that thouroughly test new features, or at least core functionality for performance/edge-cases.

You don't have to put this together by hand, `Patchsu/tools/patchdev.py` (Python 3) does it:

```sh
python3 Patchsu/tools/patchdev.py open 0011    # work clone in Patchsu/work/p0011 with the patch's base + the patch applied
# change whatever you want in Patchsu/work/p0011
python3 Patchsu/tools/patchdev.py save 0011    # new files go to files/, changes to existing files go to edits.patch
```

1. **Pick the smallest base.** Most patches should need only 0001a (Patchsu hooks, it needs 0001 itself). Depend on 0002 only if you really use local profile code.
2. **Add it to `Patchsu/patches/patches.meta.json`**: `id`, `dir`, `name`, `needs`, `description` (one or two sentences for the CLI description), and create the empty `Patchsu/patches/<id>-<Name>/` folder. Then `open`, make your changes, `save`.
3. **Write the header** on top of `edits.patch` (everything above the first `diff --git`): what the patch does, what it needs, also write a small description how it works that will be used by AI to look through code and rewrite its features more detailed in [PATCHES_AGENTS.md](Agents/PATCHES_AGENTS.md). `save` keeps the header next time.
4. **Check if its still stackable.** Your patch has to apply on its own (or with ones it also needs) *and* on the full stack, in file-name order. Prefer new files (they go to `files/` and never conflict) and `partial` classes, and don't rename things other patches touch. File names must sort correctly under any locale (use letter suffixes like `0014a`, `0014b`).
5. **Settings** in Settings → Patchsu need to create 1 subsection per patch with a divide text between them as divider between internal sections. `PatchSettingsSubsection` from 0001a with `PatchNumber` and a summary of three words or less (e.g "Patch 9. Ignore No Fail"). It's found by reflection, so you never edit the list. Only patches that have settings get a subsection. The values are saved through `PatchsuSettings.Current` (also from 0001a) in `patchsu-osu/PatchsuSettings.json`, one section per patch, not in game.ini.

When updating an existing patch it's the same `open` / `save`. `save` only rewrites that patch's `files/` and `edits.patch`, so check `git diff` before you commit to see nothing else changed.

Line endings in `Patchsu/patches/` are always LF (`.gitattributes` does it), so patches look the same on Windows, Linux and macOS.

## Before opening a pull request

- `python3 Patchsu/tools/patchdev.py verify --build` applies the full stack, Vanilla+ and a few smaller combos to fresh clones and builds every one of them with **0 warnings**.
- Run the tests if you/your agent did any: `python3 Patchsu/tools/patchdev.py test <id>` (or `test opt`, `test all`). Test files live in `Patchsu/patches/<id>-<Name>/tests/` and the shared performance ones in `Patchsu/tests/opt-tests/`. Add tests for what you change.
- Play it. Check it in the real game, not only in tests, and against light and dark backgrounds if it draws something.
- Mods that change beatmaps (`IBeatmapVariant`) must keep **byte-identical** output, or old replays break.

One patch per pull request please, otherwise I won't be able to keep up/test everything myself.

## License

By contributing you agree that your patch is MIT licensed, like osu!lazer, unless it ports code under another license (say so in the
patch header and add that license file to the patch's `files/`, like 0500 and 0501 do for GPL-3.0).
