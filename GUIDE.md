# Just want to play? 

Grab a ready build from [Releases](https://github.com/UrQty1/Patchsu/releases/latest) instead: `.AppImage` for Linux, portable `.exe` for Windows, `.dmg` for macOS (`osx-arm64` / `osx-x64`). Nothing to build there.

# Building Patchsu yourself

The easiest way is [Patchsu-CLI](Patchsu-CLI/README.md): it auto picks patches listed as dependecy for other ones, installs what's missing (without touching your root system)
and builds everything. This guide is for doing the same by hand with the scripts in `Patchsu/`.

## What you need

- **git**
- **.NET SDK 10** (osu! pins it in `global.json`). The build scripts let a newer SDK (11) build too, by setting
  `rollForward: latestMajor` in their own copy of the source. Check with `dotnet --list-sdks`.
- About **3–4 GB** of disk: the osu! source, NuGet packages (~1.7 GB on the first build), build files and the installed game.
- Linux or Windows for the scripts. On macOS use Patchsu-CLI.
- **Python 3** (heavily recommended) for `Patchsu/tools/patchdev.py` (used automatically by the build scripts for presets, tests, and patch development).

## 1. Get the source

```sh
git clone --recurse-submodules --shallow-submodules https://github.com/UrQty1/Patchsu.git
cd Patchsu/Patchsu
```

`Patchsu/osu-lazer` is upstream [ppy/osu](https://github.com/ppy/osu) at the exact commit the patches are made for
([`2026.1223.1-lazer`](https://github.com/ppy/osu/releases/tag/2026.1223.1-lazer), `fbbb469a0f`). Keep it at that commit. The scripts clone it into
`Patchsu/work/` and apply the patches there.

## 2. Choose the patches

Every patch is a folder in `Patchsu/patches/`:

```
Patchsu/patches/0011-Practice-Mode/
  files/        new C# files and assets, copied as they are into the osu! source
  edits.patch   small git diff for the osu! (or earlier patch) files it has to change, with the patch description on top
  tests/        tests for that patch, never applied to the game
```

A patch is applied by copying `files/` over the source and then `git apply`-ing `edits.patch`.

Both `build-patchsu.sh` and `build-patchsu.cmd` apply patches in the exact order listed in `Patchsu/patches/patches.meta.json` (delegating to `patchdev.py apply` when Python 3 is installed, with a manifest-order fallback if Python 3 is absent). You can pick a preset directly with `--preset NAME` (e.g. `Vanilla+` or `Patchsu`), or use `patchdev.py apply` for custom combinations. Keep what the remaining patches need (table in [PATCHES.md](PATCHES.md)):

- 0001 (Offline-Fix) is always required.
- 0001a (Patchsu-hooks) is usually needed by everything except 0001 itself.
- 0002b (P2P-Multiplayer), 0004 (Pause-PP-Penalty) and 0009 (No-Fail-Disable) need 0002.

A missing dependency shows up as `git apply` failing or as a compile error.

## 3. Build and install

Linux:

```sh
./build-patchsu.sh                    # build every patch + install to ~/.local/share/patchsu-app + "Patchsu" menu entry
./build-patchsu.sh --preset Vanilla+  # build the Vanilla+ preset instead
./build-patchsu.sh --prefix DIR       # install somewhere else
./build-patchsu.sh --no-desktop       # no menu entry
./build-patchsu.sh --uninstall        # remove the build and the menu entry (your osu! data is untouched)
```

Windows (`cmd`):

```bat
build-patchsu.cmd                     rem builds every patch + installs to %LOCALAPPDATA%\patchsu-app + Start Menu shortcut "Patchsu"
build-patchsu.cmd --preset Vanilla+   rem builds the Vanilla+ preset instead
set "LP_PREFIX=D:\Games\Patchsu"
build-patchsu.cmd                     rem installs there instead
```

The first build takes a while (NuGet restore, and 0002 is big). Later builds reuse the downloaded packages.

### Applying the patches by hand

`Patchsu/tools/patchdev.py` does the copying and applying for you and picks up dependencies by itself (run from the repository root):

```sh
git clone --shared Patchsu/osu-lazer my-osu
python3 Patchsu/tools/patchdev.py apply my-osu --preset Vanilla+         # or --preset Patchsu (every patch)
python3 Patchsu/tools/patchdev.py apply my-osu --patches 0003,0011       # only these (+ 0001, 0001a)
cd my-osu && dotnet run --project osu.Desktop -c Release
```

`python3 Patchsu/tools/patchdev.py list` shows every patch, what it needs and the presets.

Without Python it's just this for every patch, in `patches.meta.json` order (0001 before 0001a, 0003 before 0003b, 0011 before 0500, and so on):

```sh
cp -a ../Patchsu/patches/0003-Interface-Adjustments/files/. .
git apply --whitespace=nowarn ../Patchsu/patches/0003-Interface-Adjustments/edits.patch
```

## Other scripts

| Script | What it does |
|---|---|
| `build-osu-clean.sh` / `.cmd` | Builds the same osu! commit **without** patches, the same way (Release, self-contained), into `~/.local/share/osu-clean-app`. For fair comparisons. `run` starts it. |
| `patchsu-diagnose.sh` / `.cmd` | Starts the installed Patchsu with some features turned off (`tags`, `autoswitch`, …, or `all`) via `OSU_LOCAL_DISABLE`, to find what costs performance. Nothing is saved. |
| `tools/patchdev.py` | Patch helper: `list`, `apply`, `dev` / `fixup` / `status` / `sync` / `rebase` (one-clone IDE commit-stack workflow), `open` / `save` (single-patch work clone), `new` (scaffold a new patch), `test`, `verify [--build]`. See [CONTRIBUTING.md](CONTRIBUTING.md). |
| `packaging/` | What the release workflow (`.github/workflows/release.yml`) uses to make the ready builds: `make_appimage.sh` (Linux `.AppImage`), `make_win_sfx.py` + `win-launcher/` (portable self-extracting Windows `.exe`), `make_dmg.py` + `make_icns.py` (macOS `Patchsu.app` in a `.dmg`). |
| `patchsu-check.targets` | Optional, for development. If `osu-lazer/after.osu.sln.targets` imports it, `dotnet build` of the solution builds the patched desktop game in a scratch clone instead. |

## Caveats

- **Data folder.** Patchsu uses the official osu! data folder (`~/.local/share/osu`, `%APPDATA%\osu`): beatmaps, skins, scores
  and settings are shared with the official client. Patchsu's own data is in its `patchsu-osu/` subfolder (every patch's settings in
  `PatchsuSettings.json`, local profiles, caches; an old `osu-local/` folder is renamed on the first start). Back it up if you care.
- **One at a time.** Only one of Patchsu and the official client can run at once; starting the second hands over to the first.
- **Logging in.** Patchsu is a third-party client once patched. Logging into your osu! account in it can get you banned if you tinker passed whatever provided, even though
  0001 blocks everything but read-only requests. Local profiles need no account at all, but its really nice to be loggined in and download maps directly in-game.
- **Scores made with patch-only mods** (0500, 0501, 0502, 0011 Practice, 0008's combinations) WILL NOT load correctly in the official client or in a Patchsu build without that patch. In fact, if you have more than 2 custom mods applied and hover over a score - it will crash your vanilla osu!lazer game.
- **Removing a patch later** keeps your data: profile data and settings stay in `patchsu-osu/`, collection folders are just collection names.
- **License.** A build with 0500 or 0501 contains GPL-3.0 code (Modosu); see [LICENSE](LICENSE).
- **macOS `.dmg`** from Releases is only ad-hoc signed (no Apple developer account), so macOS will complain on the first start. Allow it in
  System Settings > Privacy & Security.
- **Updates.** Patchsu never updates itself (for now). Pull the repository (and its submodule) and build again.
