# Contributing

Most of this repository is written with AI agents and I easily accept AI things, but **you** need to read it, test it and play with it, I won't ever accept half-ass pull requests that are written with Qwen3.6-7b and are just here because 'Hey this is really funny feature where osu logo changes to my logo from this very specific folder!'... Think about other people too, game is meant to be PLAYED and ENJOYED by humans, not AI agents... Despite this, 95% of this contributing page is written by Opus 5.5 xd

## AI agents

Point your agent at [AGENTS.md](AGENTS.md), it lists the performance and patch rules I learned while tinkering.

**Without 0001 nothing should build.** Every patch builds on the online restrictions. Pull requests that remove them, add write requests to the allow-list or submit anything to osu! servers won't be merged. Patches that connect to *other* servers (Akatsuki, Gatari, etc.) are fine, as their own patch.

## Suggesting a feature / reporting a bug

Open an issue; For a bug, say which patches (or preset) you built, your OS, and the steps; attach `logs/` from the osu! data folder
if it crashed. For a feature, describe what you want to see; mock-ups or screenshots help a lot. Features that make sense for
vanilla lazer might already be suggested for official lazer build via 'Discussion' tab in github, please check if its there, and if so, also link it for me to read through.

## Writing a patch

A patch is a folder `Patchsu/patches/<id>-<Name>/` made against the upstream commit in `Patchsu/osu-lazer` (`8cb6e6e68d`) plus whatever it needs:

- `files/`: new files (C#, assets) as plain files, copied over the source tree as-is. Most Patchsu code lives here.
- `edits.patch`: `git diff --binary` of existing upstream (or earlier-patch) files only, with the plain-text header above the first `diff --git`.
- `tests/`: unit / visual tests for that patch. Never applied to game builds or bundled by Patchsu-CLI.

Use `Patchsu/tools/patchdev.py` instead of building this by hand:

```sh
python3 Patchsu/tools/patchdev.py list                 # ids, dirs, needs, file/test counts, presets
python3 Patchsu/tools/patchdev.py open 0011            # Patchsu/work/p0011: base (needs) committed, patch applied uncommitted
python3 Patchsu/tools/patchdev.py save 0011            # untracked/added files -> files/ (LF), changed tracked files -> edits.patch
```

`open --full` uses every earlier patch as the base instead of only `needs`, `open --force` recreates the clone, `save -U N` forces the
context size (default keeps 3, or 1 for files that already used `-U1` to avoid cross-patch collisions). `save` keeps the existing header.

1. **Pick the smallest base.** Most patches should need only 0001a (which needs 0001). Depend on 0002 only if you really use local profile code.
   The "Vanilla+" preset builds 0003, 0003b, 0005, 0006, 0007 and 0010 **without 0002**, and 0011, 0500, 0501 and 0502 must build without it too, so those must never
   reference 0002 code. The active local profile is reachable through the API's `LocalUser` instead.
2. **Write the header** at the top of `edits.patch`. The header is everything above the first `diff --git`: what the patch does for players, what it needs, and a
   "How it works (for later patches)" part naming the hooks other patches have to stay away from. Look at 0005 or 0010, or better ask your AI agent for it. Its a mess xdd.
3. **Add it to `Patchsu/patches/patches.meta.json`**: `id`, `dir`, `name`, `needs`, `description` (one or two sentences for the CLI description).
   For a new patch, add the entry and an empty `Patchsu/patches/<id>-<Name>/` folder first, then `open`, edit, `save`.
   Add it to presets if it fits one. See [PATCHES.md](PATCHES.md#dependencies-and-presets).
4. **Check if its still stackable.** Your patch has to apply on its own base *and* on the full stack if its a new one, in file-name order. Prefer new files (they go to
   `files/` and can't conflict) and `partial` classes, and don't rename things other patches touch. File names must sort correctly under any locale (use letter
   suffixes like `0014a`, `0014b`, never `0014` next to `0014-b`).
   To add something for another *optional* patch without depending on it, use a compile flag: 0005 defines
   `PATCHSU_REPLAY_MOD_TOGGLES` in `Directory.Build.props`, and 0500 / 0501 wrap their replay-toggle code in
   `#if PATCHSU_REPLAY_MOD_TOGGLES`. Build both with and without the flag.
5. **Settings** in Settings → Patchsu need to create 1 subsection per patch with *insert the name for audio auto adjust plaque* as divider between internal sections. Subclass `PatchSettingsSubsection` (from 0001a) with
   `PatchNumber` and a summary of three words or less ("Patch 9. Ignore No Fail"). It's found by reflection, so you never edit the
   list. Only patches that have settings get a subsection. Save the values with `PatchsuSettings.Current` (from 0001a, in
   `patchsu-osu/PatchsuSettings.json`, one section per patch), never in game.ini / `OsuSetting` or a file of your own.
6. **Keep the disclaimer comment once per patch**, at the top of one new file (copy it from an existing patch).

When updating an existing patch, use the same `open` / `save`. `save` rewrites that patch's whole `files/` and `edits.patch`, so
`git diff Patchsu/patches/<id>-<Name>/` afterwards and make sure only your changes are there (the maintainer hand-edits wording
sometimes). `Agents/tools/merge_sections.py` is only for old single-file `.patch` patches. If you are updating existing patch then you can test it ON PATCHSU full patch stack and on MINIMAL NEEDED ONLY, and if there is no errors then skip other checks. If there are errors user will inform you, don't waste too much time on compiling

`.gitattributes` keeps everything in `Patchsu/patches/` LF. Work clones still check `.cs` out with CRLF; `save` converts back to LF.

## Before opening a pull request

- `python3 Patchsu/tools/patchdev.py verify --build`: applies `0001+0001a+0011`, Vanilla+, `0500+0501+0502` without 0005,
  `0002+0004+0009` and the full stack to fresh clones with plain `git apply` (no 3-way) and builds `osu.Desktop` Release with
  `-p:TreatWarningsAsErrors=true` (**0 warnings**). Also check your own patch with only its `needs` (`patchdev.py apply <clone> --patches <id>`).
- Run the tests: `python3 Patchsu/tools/patchdev.py test <id>` (or `opt`, `all`; `--dir <patched clone>` to reuse one, `--filter` to narrow).
  Test files live in `Patchsu/patches/<id>-<Name>/tests/` and `Patchsu/tests/opt-tests/` (internal server tests in `Patchsu/tests/p1000-tests/`).
  `test` copies them into osu!'s test projects by namespace and runs `dotnet test`. Add tests for what you change.
- Play it. Check it in the real game, not only in tests, and against light and dark backgrounds if it draws something.
- Mods that change beatmaps (`IBeatmapVariant`) must keep **byte-identical** output, or old replays break.

One patch per pull request please, otherwise I won't be able to keep up/test everything myself.

## License

By contributing you agree that your patch is MIT licensed, like osu!lazer, unless it ports code under another license (say so in the
patch header and add that license file to the patch's `files/`, like 0500 and 0501 do for GPL-3.0).
