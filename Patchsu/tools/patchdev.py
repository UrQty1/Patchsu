#!/usr/bin/env python3
"""
Patchsu overlay-patch development tool.

Patches live under Patchsu/patches/<dir>/ with:
  files/       plain new C# / asset files copied into osu-lazer
  edits.patch  minimal git diff touching upstream (or earlier-patch) files
  tests/       local unit / visual test files (not bundled or applied to game builds)

Subcommands:
  list                     list all patches, dependencies, file counts and presets
  apply <dir> [options]    apply selected patches into an osu-lazer checkout
  open <id> [--dir PATH]   create a shared work clone at <id>'s base with <id> applied uncommitted
  save <id> [--dir PATH]   export <dir>'s changes back into files/ and edits.patch
  test <id|all> [options]  copy tests/ into a work clone and run dotnet test
  verify [--build]         verify preset / stack application (and optional Release 0-warning builds)
"""

from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
PATCHSU_DIR = REPO_ROOT / "Patchsu"
PATCHES_DIR = PATCHSU_DIR / "patches"
META_PATH = PATCHES_DIR / "patches.meta.json"
OSU_LAZER_DIR = PATCHSU_DIR / "osu-lazer"
WORK_DIR = PATCHSU_DIR / "work"
TESTS_DIR = PATCHSU_DIR / "tests"

TEXT_EXTS = {
    ".cs", ".csproj", ".props", ".targets", ".json", ".md", ".txt", ".xml",
    ".sh", ".py", ".yml", ".yaml", ".config", ".resx",
}

IGNORED_SAVE_PREFIXES = (
    "bin/", "obj/", ".vs/", ".idea/", ".git/",
    "osu.Game.Tests/", "osu.Game.Rulesets.Osu.Tests/",
)


def load_meta() -> dict:
    with META_PATH.open("r", encoding="utf-8") as f:
        return json.load(f)


def patch_entry_name(p: dict) -> str:
    return p.get("dir") or p["file"]


def patch_by_id(meta: dict) -> dict[str, dict]:
    return {p["id"]: p for p in meta["patches"]}


def resolve_ids(meta: dict, requested: list[str], include_required: bool = True) -> list[str]:
    by_id = patch_by_id(meta)
    selected: set[str] = set()
    if include_required:
        for p in meta["patches"]:
            if p.get("required"):
                selected.add(p["id"])

    def enable(pid: str) -> None:
        if pid not in by_id:
            sys.exit(f"error: unknown patch id {pid!r}")
        if pid in selected:
            return
        selected.add(pid)
        for dep in by_id[pid].get("needs", []):
            enable(dep)

    for pid in requested:
        enable(pid)
    return [p["id"] for p in meta["patches"] if p["id"] in selected]


def resolve_preset(meta: dict, name: str) -> list[str]:
    for pr in meta.get("presets", []):
        if pr["name"].lower() == name.lower():
            raw = pr["patches"]
            if raw == "*":
                return [p["id"] for p in meta["patches"]]
            return resolve_ids(meta, list(raw))
    names = ", ".join(pr["name"] for pr in meta.get("presets", []))
    sys.exit(f"error: unknown preset {name!r} (available: {names})")


def run_cmd(cmd: list[str], cwd: Path, check: bool = True, env: dict | None = None, capture: bool = False):
    merged_env = os.environ.copy()
    if env:
        merged_env.update(env)
    return subprocess.run(
        cmd,
        cwd=str(cwd),
        env=merged_env,
        check=check,
        stdout=subprocess.PIPE if capture else None,
        stderr=subprocess.PIPE if capture else None,
        text=capture,
    )


def dotnet_env() -> dict[str, str]:
    env = os.environ.copy()
    home_dotnet = Path.home() / ".dotnet"
    if (home_dotnet / "dotnet").is_file():
        env["DOTNET_ROOT"] = str(home_dotnet)
        env["PATH"] = f"{home_dotnet}:{env.get('PATH', '')}"
    return env


def apply_one_patch(patch_path: Path, target_dir: Path, allow_3way: bool = True) -> None:
    if patch_path.is_file():
        r = run_cmd(["git", "apply", "--whitespace=nowarn", str(patch_path)], target_dir, check=False, capture=True)
        if r.returncode != 0 and allow_3way:
            r = run_cmd(["git", "apply", "--3way", "--whitespace=nowarn", str(patch_path)], target_dir, check=False, capture=True)
        if r.returncode != 0:
            sys.exit(f"error: failed to apply {patch_path.name}:\n{r.stderr}")
        return

    if not patch_path.is_dir():
        sys.exit(f"error: patch path not found: {patch_path}")

    files_dir = patch_path / "files"
    if files_dir.is_dir():
        for root, _, files in os.walk(files_dir):
            for fn in sorted(files):
                src = Path(root) / fn
                rel = src.relative_to(files_dir)
                dst = target_dir / rel
                dst.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(src, dst)

    edits = patch_path / "edits.patch"
    if edits.is_file():
        raw = edits.read_bytes()
        if b"diff --git " in raw:
            r = run_cmd(["git", "apply", "--whitespace=nowarn", str(edits)], target_dir, check=False, capture=True)
            if r.returncode != 0 and allow_3way:
                r = run_cmd(["git", "apply", "--3way", "--whitespace=nowarn", str(edits)], target_dir, check=False, capture=True)
            if r.returncode != 0:
                sys.exit(f"error: failed to apply {patch_path.name}/edits.patch:\n{r.stderr}")


def cmd_list(_args: argparse.Namespace) -> None:
    meta = load_meta()
    print(f"Patches ({len(meta['patches'])}) for osu! {meta.get('osuBase', '')} ({meta['osuCommit'][:10]}):")
    for p in meta["patches"]:
        entry = patch_entry_name(p)
        pdir = PATCHES_DIR / entry
        fcount = sum(len(fs) for _, _, fs in os.walk(pdir / "files")) if (pdir / "files").is_dir() else 0
        tcount = sum(len(fs) for _, _, fs in os.walk(pdir / "tests")) if (pdir / "tests").is_dir() else 0
        has_edits = (pdir / "edits.patch").is_file()
        needs = ",".join(p.get("needs", [])) or "-"
        print(f"  {p['id']:6s} {entry:30s} needs:[{needs:6s}] files:{fcount:2d} edits:{'yes' if has_edits else 'no ':3s} tests:{tcount:2d}")
    print("\nPresets:")
    for pr in meta.get("presets", []):
        print(f"  {pr['name']:10s} -> {pr['patches']}")


def cmd_apply(args: argparse.Namespace) -> None:
    meta = load_meta()
    by_id = patch_by_id(meta)
    target = Path(args.target).resolve()
    if not (target / ".git").exists():
        sys.exit(f"error: {target} is not a git checkout of osu-lazer")

    if args.preset:
        ids = resolve_preset(meta, args.preset)
    elif args.patches:
        ids = resolve_ids(meta, [x.strip() for x in args.patches.split(",") if x.strip()])
    elif args.up_to:
        ids = []
        for p in meta["patches"]:
            ids.append(p["id"])
            if p["id"] == args.up_to:
                break
        if args.up_to not in ids:
            sys.exit(f"error: unknown patch id {args.up_to!r}")
    else:
        ids = [p["id"] for p in meta["patches"]]

    for pid in ids:
        entry = patch_entry_name(by_id[pid])
        print(f"==> Applying {entry}")
        apply_one_patch(PATCHES_DIR / entry, target, allow_3way=not args.strict)

    if args.rebrand:
        rebrand_dir = WORK_DIR / "rebrand"
        for rp in sorted(rebrand_dir.glob("*.patch")):
            print(f"==> Applying {rp.name}")
            apply_one_patch(rp, target, allow_3way=False)

    if args.commit:
        run_cmd(["git", "add", "-A"], target)
        run_cmd(["git", "commit", "-q", "-m", args.commit], target)


def cmd_open(args: argparse.Namespace) -> None:
    meta = load_meta()
    by_id = patch_by_id(meta)
    pid = args.id
    if pid not in by_id:
        sys.exit(f"error: unknown patch id {pid!r}")

    target = Path(args.dir).resolve() if args.dir else (WORK_DIR / f"p{pid}")
    if target.exists():
        if not args.force:
            sys.exit(f"error: {target} already exists (pass --force to recreate)")
        shutil.rmtree(target)

    target.parent.mkdir(parents=True, exist_ok=True)
    run_cmd(["git", "clone", "--quiet", "--shared", "--no-tags", str(OSU_LAZER_DIR), str(target)], REPO_ROOT)
    run_cmd(["git", "config", "user.name", "patchsu"], target)
    run_cmd(["git", "config", "user.email", "patchsu@localhost"], target)

    if args.full:
        base_ids = [p["id"] for p in meta["patches"] if p["id"] != pid and meta["patches"].index(p) < meta["patches"].index(by_id[pid])]
    else:
        base_ids = resolve_ids(meta, by_id[pid].get("needs", []), include_required=False)

    for bid in base_ids:
        entry = patch_entry_name(by_id[bid])
        print(f"==> Base: {entry}")
        apply_one_patch(PATCHES_DIR / entry, target)

    if base_ids:
        run_cmd(["git", "add", "-A"], target, capture=True)
        run_cmd(["git", "commit", "-q", "-m", "patchsu-base"], target)

    entry = patch_entry_name(by_id[pid])
    print(f"==> Target: {entry}")
    apply_one_patch(PATCHES_DIR / entry, target)
    print(f"\nReady at {target}")
    print(f"When done editing, run: python3 Patchsu/tools/patchdev.py save {pid} --dir {target}")


def extract_existing_header(edits_path: Path) -> bytes:
    if not edits_path.is_file():
        return b""
    raw = edits_path.read_bytes()
    marker = b"diff --git "
    if raw.startswith(marker):
        return b""
    idx = raw.find(b"\n" + marker)
    if idx == -1:
        return raw if raw.endswith(b"\n") else raw + b"\n"
    return raw[:idx + 1]


def normalize_if_text(path: Path, data: bytes) -> bytes:
    if path.suffix.lower() in TEXT_EXTS and b"\x00" not in data:
        return data.replace(b"\r\n", b"\n")
    return data


def is_ignored_for_save(rel: str, existing_files: set[str]) -> bool:
    if rel in existing_files:
        return False
    parts = rel.split("/")
    if any(part in ("bin", "obj", ".vs", ".idea", ".git") for part in parts):
        return True
    if any(rel.startswith(pref) for pref in IGNORED_SAVE_PREFIXES):
        return True
    if rel.endswith(".log") or rel.endswith(".user"):
        return True
    return False


def detect_narrow_context_files(edits_path: Path) -> set[str]:
    """Return paths in an existing edits.patch that intentionally used -U1 context to avoid cross-patch collisions."""
    narrow: set[str] = set()
    if not edits_path.is_file():
        return narrow
    raw = edits_path.read_bytes()
    marker = b"diff --git "
    idx = 0 if raw.startswith(marker) else raw.find(b"\n" + marker)
    if idx == -1:
        return narrow
    body = raw[idx:] if idx == 0 else raw[idx + 1:]
    for sec in re.split(rb"(?m)(?=^diff --git )", body):
        if not sec:
            continue
        lines = sec.splitlines()
        m = re.match(rb"^diff --git a/(.+?) b/(.+)$", lines[0])
        if not m:
            continue
        rel = m.group(2).decode("utf-8", errors="replace")
        # Check leading context lines of the first hunk (ignore hunks at line 1).
        for i, ln in enumerate(lines):
            hm = re.match(rb"^@@ -(\d+)(?:,\d+)? \+(\d+)(?:,\d+)? @@", ln)
            if not hm:
                continue
            if int(hm.group(1)) <= 2:
                continue
            lead = 0
            for body_ln in lines[i + 1:]:
                if body_ln.startswith(b" "):
                    lead += 1
                else:
                    break
            if 0 < lead < 3:
                narrow.add(rel)
                break
    return narrow


def cmd_save(args: argparse.Namespace) -> None:
    meta = load_meta()
    by_id = patch_by_id(meta)
    pid = args.id
    if pid not in by_id:
        sys.exit(f"error: unknown patch id {pid!r}")

    target = Path(args.dir).resolve() if args.dir else (WORK_DIR / f"p{pid}")
    if not (target / ".git").exists():
        sys.exit(f"error: work clone not found at {target}")

    entry = patch_entry_name(by_id[pid])
    pdir = PATCHES_DIR / entry
    files_dir = pdir / "files"
    edits_path = pdir / "edits.patch"

    existing_files: set[str] = set()
    if files_dir.is_dir():
        for root, _, fs in os.walk(files_dir):
            for fn in fs:
                existing_files.add((Path(root) / fn).relative_to(files_dir).as_posix())

    # 1. Untracked files in the work clone -> files/
    untracked = run_cmd(
        ["git", "ls-files", "--others", "--exclude-standard"],
        target,
        capture=True,
    ).stdout.splitlines()
    added_staged = run_cmd(
        ["git", "diff", "--cached", "--name-only", "--diff-filter=A"],
        target,
        capture=True,
    ).stdout.splitlines()
    new_rels = sorted({r for r in untracked + added_staged if r and not is_ignored_for_save(r, existing_files)})

    if files_dir.is_dir():
        shutil.rmtree(files_dir)
    for rel in new_rels:
        src = target / rel
        if not src.is_file():
            continue
        dst = files_dir / rel
        dst.parent.mkdir(parents=True, exist_ok=True)
        data = normalize_if_text(src, src.read_bytes())
        dst.write_bytes(data)
        shutil.copymode(src, dst)

    # 2. Modified/deleted tracked files -> edits.patch (pure LF via temporary git index)
    header = extract_existing_header(edits_path)
    narrow_files = detect_narrow_context_files(edits_path)
    tmp_index = target / ".git" / "patchdev-tmp-index"
    try:
        shutil.copy2(target / ".git" / "index", tmp_index)
        idx_env = {"GIT_INDEX_FILE": str(tmp_index)}
        run_cmd(["git", "add", "-u"], target, env=idx_env, capture=True)
        changed = run_cmd(
            ["git", "diff", "--cached", "--name-only", "HEAD"],
            target,
            env=idx_env,
            capture=True,
        ).stdout.splitlines()
        chunks: list[bytes] = []
        for rel in sorted(c for c in changed if c):
            ctx = args.unified if args.unified is not None else (1 if rel in narrow_files else 3)
            diff_proc = subprocess.run(
                ["git", "diff", "--cached", "--binary", f"-U{ctx}", "HEAD", "--", rel],
                cwd=str(target),
                env={**os.environ, **idx_env},
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                check=True,
            )
            chunks.append(diff_proc.stdout)
        diff_bytes = b"".join(chunks)
    finally:
        if tmp_index.exists():
            tmp_index.unlink()

    if diff_bytes:
        edits_path.write_bytes(header + diff_bytes)
    elif edits_path.exists():
        edits_path.unlink()

    print(f"Saved {entry}: {len(new_rels)} file(s) in files/, edits.patch={'updated' if diff_bytes else 'none'} ({len(diff_bytes)} bytes)")


def detect_test_dest(cs_path: Path) -> Path:
    text = cs_path.read_text(encoding="utf-8", errors="replace")
    m = re.search(r"^\s*namespace\s+([A-Za-z0-9_.]+)", text, re.MULTILINE)
    if not m:
        return Path("osu.Game.Tests/NonVisual") / cs_path.name
    ns = m.group(1)
    if ns.startswith("osu.Game.Rulesets.Osu.Tests"):
        sub = ns[len("osu.Game.Rulesets.Osu.Tests"):].lstrip(".").replace(".", "/")
        return Path("osu.Game.Rulesets.Osu.Tests") / sub / cs_path.name
    if ns.startswith("osu.Game.Tests"):
        sub = ns[len("osu.Game.Tests"):].lstrip(".").replace(".", "/")
        return Path("osu.Game.Tests") / sub / cs_path.name
    return Path("osu.Game.Tests/NonVisual") / cs_path.name


def collect_tests(meta: dict, which: str) -> list[Path]:
    by_id = patch_by_id(meta)
    dirs: list[Path] = []
    if which == "all":
        for p in meta["patches"]:
            td = PATCHES_DIR / patch_entry_name(p) / "tests"
            if td.is_dir():
                dirs.append(td)
        if (TESTS_DIR / "opt-tests").is_dir():
            dirs.append(TESTS_DIR / "opt-tests")
    elif which == "opt":
        dirs.append(TESTS_DIR / "opt-tests")
    else:
        if which not in by_id:
            sys.exit(f"error: unknown patch id {which!r}")
        td = PATCHES_DIR / patch_entry_name(by_id[which]) / "tests"
        if not td.is_dir():
            sys.exit(f"error: no tests folder for {which}")
        dirs.append(td)

    out: list[Path] = []
    for d in dirs:
        for cs in sorted(d.glob("*.cs")):
            out.append(cs)
    return out


def cmd_test(args: argparse.Namespace) -> None:
    meta = load_meta()
    test_files = collect_tests(meta, args.which)
    if not test_files:
        sys.exit("error: no .cs test files found")

    cleanup = False
    if args.dir:
        target = Path(args.dir).resolve()
    else:
        cleanup = True
        target = Path(tempfile.mkdtemp(prefix="patchsu-test-"))
        run_cmd(["git", "clone", "--quiet", "--shared", "--no-tags", str(OSU_LAZER_DIR), str(target)], REPO_ROOT)
        for p in meta["patches"]:
            apply_one_patch(PATCHES_DIR / patch_entry_name(p), target, allow_3way=False)

    try:
        projects: set[str] = set()
        class_names: list[str] = []
        for cs in test_files:
            rel = detect_test_dest(cs)
            dst = target / rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(cs, dst)
            projects.add(rel.parts[0])
            class_names.append(cs.stem)

        filt = args.filter or "|".join(f"FullyQualifiedName~{name}" for name in class_names)
        env = dotnet_env()
        for proj in sorted(projects):
            print(f"==> Running dotnet test on {proj} ({len(class_names)} test files)")
            run_cmd(
                ["dotnet", "test", f"{proj}/{proj}.csproj", "-c", "Release", "--filter", filt, "--nologo"],
                target,
                env=env,
            )
    finally:
        if cleanup and target.exists():
            shutil.rmtree(target)


def cmd_verify(args: argparse.Namespace) -> None:
    meta = load_meta()
    by_id = patch_by_id(meta)
    combos = [
        ("0001+0001a+0011", resolve_ids(meta, ["0011"])),
        ("Vanilla+", resolve_preset(meta, "Vanilla+")),
        ("mods-no-0005", resolve_ids(meta, ["0500", "0501", "0502"])),
        ("0002+0004+0009", resolve_ids(meta, ["0004", "0009"])),
        ("full-stack", [p["id"] for p in meta["patches"]]),
    ]
    env = dotnet_env()
    for name, ids in combos:
        tmp = Path(tempfile.mkdtemp(prefix=f"patchsu-verify-{name}-"))
        try:
            print(f"==> Verifying {name} ({len(ids)} patches)")
            run_cmd(["git", "clone", "--quiet", "--shared", "--no-tags", str(OSU_LAZER_DIR), str(tmp)], REPO_ROOT)
            for pid in ids:
                apply_one_patch(PATCHES_DIR / patch_entry_name(by_id[pid]), tmp, allow_3way=False)
            if args.build:
                run_cmd(
                    ["dotnet", "build", "osu.Desktop/osu.Desktop.csproj", "-c", "Release", "-p:TreatWarningsAsErrors=true", "-nologo"],
                    tmp,
                    env=env,
                )
            print(f"    OK: {name}")
        finally:
            shutil.rmtree(tmp, ignore_errors=True)


def main() -> None:
    ap = argparse.ArgumentParser(description="Patchsu overlay-patch development tool")
    sub = ap.add_subparsers(dest="cmd", required=True)

    sub.add_parser("list", help="list patches and presets")

    p_apply = sub.add_parser("apply", help="apply patches into an osu-lazer checkout")
    p_apply.add_argument("target", help="path to osu-lazer checkout")
    p_apply.add_argument("--preset", help="preset name (e.g. Vanilla+, Patchsu)")
    p_apply.add_argument("--patches", help="comma-separated patch IDs")
    p_apply.add_argument("--up-to", help="apply all patches up to and including ID")
    p_apply.add_argument("--rebrand", action="store_true", help="also apply local Patchsu/work/rebrand/*.patch")
    p_apply.add_argument("--strict", action="store_true", help="disable --3way fallback")
    p_apply.add_argument("--commit", help="commit the applied result with this message")

    p_open = sub.add_parser("open", help="open a work clone for editing one patch")
    p_open.add_argument("id", help="patch ID (e.g. 0011)")
    p_open.add_argument("--dir", help="custom work clone path")
    p_open.add_argument("--full", action="store_true", help="apply all earlier patches as base instead of minimal needs")
    p_open.add_argument("--force", action="store_true", help="overwrite existing work clone")

    p_save = sub.add_parser("save", help="save edits from a work clone back into files/ and edits.patch")
    p_save.add_argument("id", help="patch ID (e.g. 0011)")
    p_save.add_argument("--dir", help="custom work clone path")
    p_save.add_argument("-U", "--unified", type=int, help="context lines for edits.patch (default: auto, preserves -U1 files)")

    p_test = sub.add_parser("test", help="run patch tests (patch ID, 'opt', or 'all')")
    p_test.add_argument("which", help="patch ID (e.g. 0011), 'opt', or 'all'")
    p_test.add_argument("--dir", help="existing patched osu-lazer checkout (defaults to a temporary full-stack clone)")
    p_test.add_argument("--filter", help="override dotnet test --filter expression")

    p_ver = sub.add_parser("verify", help="verify patch combinations apply cleanly (and optionally build)")
    p_ver.add_argument("--build", action="store_true", help="run Release build with TreatWarningsAsErrors=true")

    args = ap.parse_args()
    {
        "list": cmd_list,
        "apply": cmd_apply,
        "open": cmd_open,
        "save": cmd_save,
        "test": cmd_test,
        "verify": cmd_verify,
    }[args.cmd](args)


if __name__ == "__main__":
    main()
