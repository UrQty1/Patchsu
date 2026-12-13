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
  dev [options]            create a commit-stack work clone (one commit per patch) for IDE development
  status [--dir PATH]      show dev clone state (dirty files, pending fixups, unsynced patches)
  fixup <id> [options]     commit working changes into patch <id>'s commit and autosquash cleanly
  sync [options]           export commits from a dev clone back into files/, edits.patch and tests/
  new <id> <Name> [opts]   scaffold a new patch folder and register it in patches.meta.json
  rebase <commit> [opts]   rebase a dev clone's commit stack onto a target osu-lazer commit
  test <id|all> [options]  copy tests/ into a work clone and run dotnet test
  verify [--build]         verify preset / stack application (and optional Release 0-warning builds)
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shlex
import shutil
import stat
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

DEV_BASE_REF = "refs/patchsu/base"
DEV_STATE_FILE = "patchsu-dev.json"
OPEN_STATE_FILE = "patchsu-open.json"
OPT_TESTS_ID = "opt-tests"

TEXT_EXTS = {
    ".cs", ".csproj", ".props", ".targets", ".json", ".md", ".txt", ".xml",
    ".sh", ".py", ".yml", ".yaml", ".config", ".resx",
}

TEST_PROJECT_PREFIXES = (
    "osu.Game.Tests/",
    "osu.Game.Rulesets.Osu.Tests/",
)

IGNORED_SAVE_PREFIXES = (
    "bin/", "obj/", ".vs/", ".idea/", ".git/",
    *TEST_PROJECT_PREFIXES,
)


def rmtree_safe(path: Path) -> None:
    """Remove a directory tree even on Windows where git marks .git/objects/* read-only."""
    if not path.exists():
        return

    def handle_err(func, p, _exc):
        try:
            os.chmod(p, stat.S_IWRITE | stat.S_IREAD)
            func(p)
        except OSError:
            pass

    if sys.version_info >= (3, 12):
        shutil.rmtree(path, onexc=handle_err)
    else:
        shutil.rmtree(path, onerror=handle_err)


def load_meta() -> dict:
    with META_PATH.open("r", encoding="utf-8") as f:
        return json.load(f)


def save_meta(meta: dict) -> None:
    text = json.dumps(meta, indent=2, ensure_ascii=False) + "\n"
    META_PATH.write_text(text, encoding="utf-8")


def patch_entry_name(p: dict) -> str:
    return p.get("dir") or p["file"]


def patch_by_id(meta: dict) -> dict[str, dict]:
    return {p["id"]: p for p in meta["patches"]}


def patch_sort_key(pid: str) -> tuple[int, str]:
    m = re.match(r"^(\d+)(.*)$", pid)
    return (int(m.group(1)), m.group(2)) if m else (999999, pid)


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


def run_cmd_bytes(cmd: list[str], cwd: Path, check: bool = True, env: dict | None = None) -> subprocess.CompletedProcess[bytes]:
    merged_env = os.environ.copy()
    if env:
        merged_env.update(env)
    return subprocess.run(
        cmd,
        cwd=str(cwd),
        env=merged_env,
        check=check,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
    )


def dotnet_env() -> dict[str, str]:
    env = os.environ.copy()
    home_dotnet = Path.home() / ".dotnet"
    if (home_dotnet / "dotnet").is_file():
        env["DOTNET_ROOT"] = str(home_dotnet)
        env["PATH"] = f"{home_dotnet}:{env.get('PATH', '')}"
    return env


def git_dir_of(target: Path) -> Path:
    gd = Path(run_cmd(["git", "rev-parse", "--git-dir"], target, capture=True).stdout.strip())
    return gd if gd.is_absolute() else (target / gd).resolve()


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
        has_edits = (pdir / "edits.patch").is_file() and b"diff --git " in (pdir / "edits.patch").read_bytes()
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
        rmtree_safe(target)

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
    if args.with_tests:
        copy_tests_into(PATCHES_DIR / entry / "tests", target)

    (git_dir_of(target) / OPEN_STATE_FILE).write_text(
        json.dumps({"id": pid, "with_tests": bool(args.with_tests)}, indent=2) + "\n",
        encoding="utf-8",
    )

    print(f"\nReady at {target}")
    extra = " --include-tests" if args.with_tests else ""
    print(f"When done editing, run: python3 Patchsu/tools/patchdev.py save {pid} --dir {shlex.quote(str(target))}{extra}")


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


def is_test_path(rel: str) -> bool:
    return any(rel.startswith(pref) for pref in TEST_PROJECT_PREFIXES)


def is_build_junk(rel: str) -> bool:
    parts = rel.split("/")
    if any(part in ("bin", "obj", ".vs", ".idea", ".git") for part in parts):
        return True
    if rel.endswith(".log") or rel.endswith(".user"):
        return True
    return False


def is_ignored_for_save(rel: str, existing_files: set[str]) -> bool:
    if rel in existing_files:
        return False
    if is_build_junk(rel):
        return True
    if any(rel.startswith(pref) for pref in IGNORED_SAVE_PREFIXES):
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
    tests_dir = pdir / "tests"

    open_state_path = git_dir_of(target) / OPEN_STATE_FILE
    opened_with_tests = False
    if open_state_path.is_file():
        try:
            opened_with_tests = bool(json.loads(open_state_path.read_text(encoding="utf-8")).get("with_tests", False))
        except Exception:
            opened_with_tests = False

    existing_files: set[str] = set()
    if files_dir.is_dir():
        for root, _, fs in os.walk(files_dir):
            for fn in fs:
                existing_files.add((Path(root) / fn).relative_to(files_dir).as_posix())

    # 1. Untracked / staged-added files in the work clone -> files/ (and optionally tests/)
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
    all_new_set = {r for r in untracked + added_staged if r}
    all_new = sorted(all_new_set)
    new_rels = [r for r in all_new if not is_ignored_for_save(r, existing_files)]

    if files_dir.is_dir():
        rmtree_safe(files_dir)
    for rel in new_rels:
        src = target / rel
        if not src.is_file():
            continue
        dst = files_dir / rel
        dst.parent.mkdir(parents=True, exist_ok=True)
        data = normalize_if_text(src, src.read_bytes())
        dst.write_bytes(data)
        shutil.copymode(src, dst)

    saved_tests = 0
    if args.include_tests:
        test_rels = [r for r in all_new if is_test_path(r) and not is_build_junk(r) and r.endswith(".cs")]
        seen_names: dict[str, str] = {}
        for rel in test_rels:
            name = Path(rel).name
            if name in seen_names:
                sys.exit(f"error: duplicate test filename {name!r}: {seen_names[name]} and {rel}")
            seen_names[name] = rel

        if opened_with_tests and tests_dir.is_dir():
            keep = set(seen_names)
            for old in tests_dir.glob("*.cs"):
                if old.name not in keep:
                    old.unlink()

        for rel in test_rels:
            src = target / rel
            if not src.is_file():
                continue
            tests_dir.mkdir(parents=True, exist_ok=True)
            dst = tests_dir / src.name
            dst.write_bytes(normalize_if_text(src, src.read_bytes()))
            saved_tests += 1

        if opened_with_tests and tests_dir.is_dir() and not any(tests_dir.iterdir()):
            tests_dir.rmdir()

    # 2. Modified/deleted tracked files -> edits.patch (pure LF via temporary git index; never include newly staged files)
    header = extract_existing_header(edits_path)
    narrow_files = detect_narrow_context_files(edits_path)
    tmp_index = git_dir_of(target) / "patchdev-tmp-index"
    try:
        shutil.copy2(git_dir_of(target) / "index", tmp_index)
        idx_env = {"GIT_INDEX_FILE": str(tmp_index)}
        run_cmd(["git", "add", "-u"], target, env=idx_env, capture=True)
        changed = run_cmd(
            ["git", "diff", "--cached", "--name-only", "--diff-filter=MDT", "HEAD"],
            target,
            env=idx_env,
            capture=True,
        ).stdout.splitlines()
        chunks: list[bytes] = []
        for rel in sorted(c for c in changed if c and c not in all_new_set):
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
    elif header:
        edits_path.write_bytes(header)
    elif edits_path.exists():
        edits_path.unlink()

    test_note = f", tests/={saved_tests} exported" if args.include_tests else ""
    print(f"Saved {entry}: {len(new_rels)} file(s) in files/, edits.patch={'updated' if diff_bytes else 'none'} ({len(diff_bytes)} bytes){test_note}")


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


def copy_tests_into(tests_dir: Path, target: Path) -> list[Path]:
    copied: list[Path] = []
    if not tests_dir.is_dir():
        return copied
    for cs in sorted(tests_dir.glob("*.cs")):
        rel = detect_test_dest(cs)
        dst = target / rel
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(cs, dst)
        copied.append(rel)
    return copied


def dev_state_path(target: Path) -> Path:
    return git_dir_of(target) / DEV_STATE_FILE


def load_dev_state(target: Path) -> dict:
    p = dev_state_path(target)
    if not p.is_file():
        return {}
    try:
        return json.loads(p.read_text(encoding="utf-8"))
    except Exception:
        return {}


def save_dev_state(target: Path, state: dict) -> None:
    p = dev_state_path(target)
    p.write_text(json.dumps(state, indent=2) + "\n", encoding="utf-8")


def is_rebase_in_progress(target: Path) -> bool:
    gd = git_dir_of(target)
    return (gd / "rebase-merge").exists() or (gd / "rebase-apply").exists()


def ensure_clean_dev_repo(target: Path) -> None:
    if not (target / ".git").exists():
        sys.exit(f"error: dev clone not found at {target}")
    if is_rebase_in_progress(target):
        sys.exit(
            f"error: rebase in progress in {target}\n"
            f"Finish with `git -C {shlex.quote(str(target))} rebase --continue` or abort with `git -C {shlex.quote(str(target))} rebase --abort`."
        )
    status = run_cmd(["git", "status", "--porcelain"], target, capture=True).stdout.strip()
    if status:
        sys.exit(
            f"error: working tree at {target} has uncommitted changes.\n"
            f"Run `python3 Patchsu/tools/patchdev.py fixup <patch-id> --dir {shlex.quote(str(target))}` to fold them into a patch, "
            f"or stash/discard them first:\n{status}"
        )


def is_ancestor(target: Path, ancestor: str, desc: str = "HEAD") -> bool:
    r = run_cmd(["git", "merge-base", "--is-ancestor", ancestor, desc], target, check=False, capture=True)
    return r.returncode == 0


def parse_commit_patch_id(message: str, entry_to_id: dict[str, str]) -> tuple[str | None, str]:
    """Return (patch_id_or_None, subject_line)."""
    lines = message.splitlines()
    subject = lines[0].strip() if lines else ""
    for ln in reversed(lines):
        m = re.match(r"^Patchsu-Id:\s*(\S+)\s*$", ln.strip())
        if m:
            return m.group(1), subject
    m = re.match(r"^patchsu:\s*(\S+)\s*$", subject)
    if m:
        token = m.group(1)
        if token == OPT_TESTS_ID:
            return OPT_TESTS_ID, subject
        if token in entry_to_id:
            return entry_to_id[token], subject
        return token, subject
    return None, subject


def all_commits_are_patchsu(target: Path, candidate_base: str, entry_to_id: dict[str, str]) -> bool:
    """True if candidate_base is an ancestor of HEAD and every commit in candidate_base..HEAD is a Patchsu/fixup/squash commit."""
    if not is_ancestor(target, candidate_base, "HEAD"):
        return False
    shas = run_cmd(["git", "rev-list", f"{candidate_base}..HEAD"], target, capture=True).stdout.splitlines()
    if not shas:
        return False
    for sha in shas:
        msg = run_cmd(["git", "log", "-1", "--format=%B", sha], target, capture=True).stdout
        pid, subject = parse_commit_patch_id(msg, entry_to_id)
        if pid is None and not subject.startswith(("fixup!", "squash!")):
            return False
    return True


def has_any_patchsu_commit(target: Path, start_excl: str, end_incl: str, entry_to_id: dict[str, str]) -> bool:
    if not is_ancestor(target, start_excl, end_incl):
        return False
    shas = run_cmd(["git", "rev-list", f"{start_excl}..{end_incl}"], target, capture=True).stdout.splitlines()
    for sha in shas:
        msg = run_cmd(["git", "log", "-1", "--format=%B", sha], target, capture=True).stdout
        pid, _ = parse_commit_patch_id(msg, entry_to_id)
        if pid is not None:
            return True
    return False


def resolve_dev_base(target: Path, entry_to_id: dict[str, str], update_refs: bool = True) -> str:
    """Resolve the upstream base commit of a dev stack, handling both forward and aborted rebases."""
    state = load_dev_state(target)
    pending = state.get("pending_base")
    ref_r = run_cmd(["git", "rev-parse", "--verify", "--quiet", DEV_BASE_REF], target, check=False, capture=True)
    ref_sha = ref_r.stdout.strip() if ref_r.returncode == 0 else None

    # 1. If a rebase to `pending_base` completed, `pending_base..HEAD` contains only Patchsu commits
    #    (whereas `old_base..HEAD` includes upstream commits between old_base and pending_base).
    if pending and all_commits_are_patchsu(target, pending, entry_to_id):
        if update_refs:
            run_cmd(["git", "update-ref", DEV_BASE_REF, pending], target)
            state.pop("pending_base", None)
            save_dev_state(target, state)
        return pending

    # 2. Normal case (or after `git rebase --abort`): DEV_BASE_REF..HEAD has only Patchsu commits.
    if ref_sha and all_commits_are_patchsu(target, ref_sha, entry_to_id):
        if update_refs and pending:
            state.pop("pending_base", None)
            save_dev_state(target, state)
        return ref_sha

    # 3. Fallback: walk back through consecutive Patchsu/fixup/squash commits from HEAD.
    cur = run_cmd(["git", "rev-parse", "HEAD"], target, capture=True).stdout.strip()
    seen_any = False
    while True:
        msg = run_cmd(["git", "log", "-1", "--format=%B", cur], target, capture=True).stdout
        pid, subject = parse_commit_patch_id(msg, entry_to_id)
        if pid is None and not subject.startswith(("fixup!", "squash!")):
            # If DEV_BASE_REF is below `cur` and Patchsu commits already sit between DEV_BASE_REF and `cur`,
            # then `cur` is an untagged commit inside the stack, NOT a new upstream base.
            if ref_sha and has_any_patchsu_commit(target, ref_sha, cur, entry_to_id):
                return ref_sha
            if seen_any:
                if update_refs:
                    run_cmd(["git", "update-ref", DEV_BASE_REF, cur], target)
                return cur
            if ref_sha and is_ancestor(target, ref_sha, "HEAD"):
                return ref_sha
            sys.exit(f"error: could not locate {DEV_BASE_REF} or any patchsu commits in {target}")
        seen_any = True
        parent = run_cmd(["git", "rev-parse", "--verify", "--quiet", f"{cur}^"], target, check=False, capture=True)
        if parent.returncode != 0:
            sys.exit(f"error: reached root commit without finding upstream base in {target}")
        cur = parent.stdout.strip()


def commit_fingerprint(target: Path, parent: str, sha: str) -> str:
    """Stable content fingerprint of the change introduced by commit `sha` over `parent`."""
    raw = run_cmd_bytes(["git", "diff", "--binary", "--no-renames", "-U1", parent, sha], target).stdout
    return hashlib.sha256(raw).hexdigest()


def dev_unsynced_summary(target: Path, entry_to_id: dict[str, str]) -> tuple[list[str], list[str], list[str]]:
    """Return (dirty_lines, pending_fixups, changed_patch_ids) for an existing dev clone."""
    dirty = [ln for ln in run_cmd(["git", "status", "--porcelain"], target, capture=True).stdout.splitlines() if ln]
    state = load_dev_state(target)
    recorded_commits: dict[str, dict[str, str]] = state.get("commits", {})
    recorded_base = state.get("base")
    fixups: list[str] = []
    changed: list[str] = []

    try:
        base_sha = resolve_dev_base(target, entry_to_id, update_refs=False)
    except SystemExit:
        return dirty, fixups, ["<unknown-stack>"]

    rebased = recorded_base is not None and recorded_base != base_sha
    shas = run_cmd(["git", "rev-list", "--reverse", f"{base_sha}..HEAD"], target, capture=True).stdout.splitlines()
    prev = base_sha
    for sha in shas:
        msg = run_cmd(["git", "log", "-1", "--format=%B", sha], target, capture=True).stdout
        pid, subject = parse_commit_patch_id(msg, entry_to_id)
        if subject.startswith(("fixup!", "squash!")):
            fixups.append(f"{sha[:10]} {subject}")
        elif pid is None:
            fixups.append(f"{sha[:10]} (untagged) {subject}")
        else:
            rec = recorded_commits.get(pid)
            fp = commit_fingerprint(target, prev, sha)
            if rebased or rec is None or (rec.get("sha") != sha and rec.get("fp") != fp):
                changed.append(pid)
        prev = sha

    return dirty, fixups, changed


def cmd_dev(args: argparse.Namespace) -> None:
    meta = load_meta()
    by_id = patch_by_id(meta)
    entry_to_id = {patch_entry_name(p): p["id"] for p in meta["patches"]}
    target = Path(args.dir).resolve() if args.dir else (WORK_DIR / "dev")

    if target.exists():
        if not args.force:
            sys.exit(f"error: {target} already exists (pass --force to recreate)")
        if (target / ".git").exists() and not args.yes:
            if is_rebase_in_progress(target):
                sys.exit(f"error: {target} has a rebase in progress. Finish/abort it or pass --force --yes to discard.")
            dirty, fixups, changed = dev_unsynced_summary(target, entry_to_id)
            if dirty or fixups or changed:
                details = []
                if dirty:
                    details.append(f"{len(dirty)} uncommitted file(s)")
                if fixups:
                    details.append(f"{len(fixups)} pending fixup/untagged commit(s)")
                if changed:
                    details.append(f"{len(changed)} unsynced patch(es): {', '.join(changed)}")
                sys.exit(
                    f"error: refusing to delete {target} because it has {'; '.join(details)}.\n"
                    f"Run `python3 Patchsu/tools/patchdev.py sync --dir {shlex.quote(str(target))}` first, "
                    f"or pass `--force --yes` to discard them."
                )
        rmtree_safe(target)

    if args.preset:
        ids = resolve_preset(meta, args.preset)
        include_opt_tests = args.preset.lower() == "patchsu"
    else:
        ids = [p["id"] for p in meta["patches"]]
        include_opt_tests = True

    with_tests = not args.no_tests

    target.parent.mkdir(parents=True, exist_ok=True)
    run_cmd(["git", "clone", "--quiet", "--shared", "--no-tags", str(OSU_LAZER_DIR), str(target)], REPO_ROOT)
    run_cmd(["git", "config", "user.name", "patchsu"], target)
    run_cmd(["git", "config", "user.email", "patchsu@localhost"], target)

    base_sha = run_cmd(["git", "rev-parse", "HEAD"], target, capture=True).stdout.strip()
    run_cmd(["git", "update-ref", DEV_BASE_REF, base_sha], target)

    commit_records: dict[str, dict[str, str]] = {}
    prev_sha = base_sha

    for pid in ids:
        entry = patch_entry_name(by_id[pid])
        pdir = PATCHES_DIR / entry
        print(f"==> Committing {entry}")
        apply_one_patch(pdir, target, allow_3way=True)
        if with_tests:
            copy_tests_into(pdir / "tests", target)
        run_cmd(["git", "add", "-A"], target, capture=True)
        msg = f"patchsu: {entry}\n\nPatchsu-Id: {pid}\n"
        run_cmd(["git", "commit", "-q", "--allow-empty", "-m", msg], target)
        cur_sha = run_cmd(["git", "rev-parse", "HEAD"], target, capture=True).stdout.strip()
        commit_records[pid] = {"sha": cur_sha, "fp": commit_fingerprint(target, prev_sha, cur_sha)}
        prev_sha = cur_sha

    opt_dir = TESTS_DIR / "opt-tests"
    if with_tests and include_opt_tests and opt_dir.is_dir() and any(opt_dir.glob("*.cs")):
        print("==> Committing opt-tests")
        copy_tests_into(opt_dir, target)
        run_cmd(["git", "add", "-A"], target, capture=True)
        msg = f"patchsu: {OPT_TESTS_ID}\n\nPatchsu-Id: {OPT_TESTS_ID}\n"
        run_cmd(["git", "commit", "-q", "--allow-empty", "-m", msg], target)
        cur_sha = run_cmd(["git", "rev-parse", "HEAD"], target, capture=True).stdout.strip()
        commit_records[OPT_TESTS_ID] = {"sha": cur_sha, "fp": commit_fingerprint(target, prev_sha, cur_sha)}

    save_dev_state(target, {
        "with_tests": with_tests,
        "preset": args.preset,
        "base": base_sha,
        "commits": commit_records,
    })

    q_target = shlex.quote(str(target))
    print(f"\nDev commit stack ready at {target} ({len(ids)} patches, base {base_sha[:10]}).")
    print("Workflow:")
    print(f"  1. Open {target / 'osu.Desktop.slnf'} (or osu.sln) in Rider / VS / VS Code.")
    print("  2. Edit code/tests, then fold your edits into a patch commit:")
    print(f"       python3 Patchsu/tools/patchdev.py fixup <patch-id> --dir {q_target}")
    print("  3. Check status or export back into Patchsu/patches/:")
    print(f"       python3 Patchsu/tools/patchdev.py status --dir {q_target}")
    print(f"       python3 Patchsu/tools/patchdev.py sync --dir {q_target}")


def cmd_status(args: argparse.Namespace) -> None:
    meta = load_meta()
    entry_to_id = {patch_entry_name(p): p["id"] for p in meta["patches"]}
    target = Path(args.dir).resolve() if args.dir else (WORK_DIR / "dev")
    if not (target / ".git").exists():
        sys.exit(f"error: dev clone not found at {target}")

    state = load_dev_state(target)
    print(f"Dev clone: {target}")
    if is_rebase_in_progress(target):
        q = shlex.quote(str(target))
        print("State:     REBASE IN PROGRESS")
        print(f"Next:      resolve conflicts, run `git -C {q} add ...` && `git -C {q} rebase --continue` (or `rebase --abort`).")
        return

    base_sha = resolve_dev_base(target, entry_to_id, update_refs=False)
    head_sha = run_cmd(["git", "rev-parse", "HEAD"], target, capture=True).stdout.strip()
    recorded_base = state.get("base")
    rebased = recorded_base is not None and recorded_base != base_sha
    print(f"Base:      {base_sha[:10]}" + (f" (rebased from {recorded_base[:10]}; run sync)" if rebased else ""))
    print(f"HEAD:      {head_sha[:10]} (preset={state.get('preset') or 'Patchsu'}, tests={'on' if state.get('with_tests', True) else 'off'})")

    dirty, fixups, changed = dev_unsynced_summary(target, entry_to_id)
    if dirty:
        print(f"\nUncommitted changes ({len(dirty)}):")
        for ln in dirty[:20]:
            print(f"  {ln}")
        if len(dirty) > 20:
            print(f"  ... ({len(dirty) - 20} more)")
    if fixups:
        print(f"\nPending fixup / untagged commits ({len(fixups)}):")
        for f in fixups:
            print(f"  {f}")
    if changed:
        print(f"\nUnsynced patches ({len(changed)}): {', '.join(changed)}")
    if not dirty and not fixups and not changed:
        print("\nClean: working tree and all patch commits are in sync.")


def run_autosquash(target: Path, base_sha: str) -> None:
    env = {"GIT_SEQUENCE_EDITOR": "true"}
    res = run_cmd(["git", "rebase", "-i", "--autosquash", "--empty=keep", base_sha], target, check=False, env=env)
    if res.returncode != 0:
        q = shlex.quote(str(target))
        sys.exit(
            f"error: autosquash rebase hit conflicts in {target}.\n"
            f"Resolve conflicts, then run `git -C {q} add ...` && `git -C {q} rebase --continue` (or `git -C {q} rebase --abort`)."
        )


def cmd_fixup(args: argparse.Namespace) -> None:
    meta = load_meta()
    entry_to_id = {patch_entry_name(p): p["id"] for p in meta["patches"]}
    target = Path(args.dir).resolve() if args.dir else (WORK_DIR / "dev")
    if not (target / ".git").exists():
        sys.exit(f"error: dev clone not found at {target}")
    if is_rebase_in_progress(target):
        sys.exit(f"error: rebase in progress in {target}")

    base_sha = resolve_dev_base(target, entry_to_id)
    pid = args.id.strip()
    shas = run_cmd(["git", "rev-list", "--reverse", f"{base_sha}..HEAD"], target, capture=True).stdout.splitlines()

    target_sha = None
    for sha in shas:
        msg = run_cmd(["git", "log", "-1", "--format=%B", sha], target, capture=True).stdout
        cid, _ = parse_commit_patch_id(msg, entry_to_id)
        if cid == pid:
            target_sha = sha
            break

    if target_sha is None:
        sys.exit(f"error: patch {pid!r} not found in {target}'s commit stack")

    staged = run_cmd(["git", "diff", "--cached", "--name-only"], target, capture=True).stdout.strip()
    status = run_cmd(["git", "status", "--porcelain"], target, capture=True).stdout.strip()
    if not status:
        sys.exit(f"error: no uncommitted changes in {target} to fix up into {pid}")

    if not staged:
        run_cmd(["git", "add", "-A"], target, capture=True)

    run_cmd(["git", "commit", "-q", "--fixup", target_sha], target)
    print(f"Created fixup commit for {pid} ({target_sha[:10]}).")

    if not args.no_rebase:
        remaining = run_cmd(["git", "status", "--porcelain"], target, capture=True).stdout.strip()
        if remaining:
            print("Skipping autosquash because unstaged changes remain (commit/stash them, then run `patchdev.py sync --autosquash`).")
            return
        print("==> Autosquashing into commit stack...")
        run_autosquash(target, base_sha)
        q = shlex.quote(str(target))
        print(f"Done. Export with: python3 Patchsu/tools/patchdev.py sync --dir {q}")


def git_show_blob(repo: Path, commit: str, rel: str) -> bytes:
    return run_cmd_bytes(["git", "show", f"{commit}:{rel}"], repo).stdout


def git_blob_exists(repo: Path, commit: str, rel: str) -> bool:
    r = run_cmd_bytes(["git", "cat-file", "-e", f"{commit}:{rel}"], repo, check=False)
    return r.returncode == 0


def git_blob_mode(repo: Path, commit: str, rel: str) -> str:
    out = run_cmd(["git", "ls-tree", commit, "--", rel], repo, capture=True).stdout.strip()
    if not out:
        return "100644"
    return out.split()[0]


def diff_two_blobs_as_patch(
    rel: str,
    old_bytes: bytes | None,
    new_bytes: bytes | None,
    mode: str,
    unified: int,
    tmp_root: Path,
    source_repo: Path,
) -> bytes:
    """Produce an exact git unified diff for one file between old_bytes and new_bytes using an isolated scratch repo."""
    scratch = tmp_root / "diff-scratch"
    if not (scratch / ".git").exists():
        scratch.mkdir(parents=True, exist_ok=True)
        run_cmd(["git", "init", "--quiet"], scratch)
        run_cmd(["git", "config", "core.autocrlf", "false"], scratch)
        run_cmd(["git", "config", "core.abbrev", "10"], scratch)
        src_attrs = source_repo / ".gitattributes"
        if src_attrs.is_file():
            shutil.copy2(src_attrs, scratch / ".git" / "info" / "attributes")

    def hash_blob(data: bytes) -> str:
        p = subprocess.run(
            ["git", "hash-object", "-w", "--stdin"],
            cwd=str(scratch),
            input=data,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
            check=True,
        )
        return p.stdout.decode("ascii").strip()

    idx_old = scratch / ".git" / "idx-old"
    idx_new = scratch / ".git" / "idx-new"
    for idx in (idx_old, idx_new):
        if idx.exists():
            idx.unlink()

    if old_bytes is not None:
        h_old = hash_blob(old_bytes)
        run_cmd(["git", "update-index", "--add", "--cacheinfo", f"{mode},{h_old},{rel}"], scratch, env={"GIT_INDEX_FILE": str(idx_old)})
    tree_old = run_cmd(["git", "write-tree"], scratch, env={"GIT_INDEX_FILE": str(idx_old)}, capture=True).stdout.strip()

    if new_bytes is not None:
        h_new = hash_blob(new_bytes)
        run_cmd(["git", "update-index", "--add", "--cacheinfo", f"{mode},{h_new},{rel}"], scratch, env={"GIT_INDEX_FILE": str(idx_new)})
    tree_new = run_cmd(["git", "write-tree"], scratch, env={"GIT_INDEX_FILE": str(idx_new)}, capture=True).stdout.strip()

    return run_cmd_bytes(["git", "diff-tree", "-p", "--binary", "--abbrev=10", f"-U{unified}", tree_old, tree_new, "--", rel], scratch).stdout


def is_safe_u0_patch(patch_bytes: bytes, ours_bytes: bytes) -> bool:
    """
    Allow -U0 fallback ONLY when every hunk removes/replaces >= 1 line AND every removed line block
    occurs uniquely in `ours_bytes` (prevents pure-insertion or ambiguous-line hunks from silently misplacing).
    """
    lines = patch_bytes.splitlines(keepends=True)
    hunks: list[list[bytes]] = []
    cur: list[bytes] | None = None
    for ln in lines:
        if ln.startswith(b"@@ "):
            if cur is not None:
                hunks.append(cur)
            cur = []
        elif cur is not None:
            if ln.startswith(b"-") and not ln.startswith(b"--- "):
                cur.append(ln[1:])
            elif ln.startswith(b"\\"):
                return False
    if cur is not None:
        hunks.append(cur)
    if not hunks:
        return False

    ours_lines = ours_bytes.splitlines(keepends=True)
    for removed in hunks:
        if not removed:
            # Pure insertion hunk: unsafe at -U0.
            return False
        n = len(removed)
        matches = 0
        for i in range(len(ours_lines) - n + 1):
            if ours_lines[i:i + n] == removed:
                matches += 1
                if matches > 1:
                    return False
        if matches != 1:
            return False
    return True


def project_file_diff_to_needs_base(
    target: Path,
    needs_repo: Path,
    needs_ref: str,
    parent_sha: str,
    commit_sha: str,
    rel: str,
    status: str,
    unified: int,
    tmp_root: Path,
    pid: str,
) -> bytes:
    """
    Project a file change (parent_sha -> commit_sha) onto needs_base (needs_ref in needs_repo)
    via git merge-file (with narrow -U1 and uniquely-anchored -U0 fallback) so edits.patch never leaks
    context or line offsets from non-dependency patches.
    """
    mode = git_blob_mode(target, commit_sha if status != "D" else parent_sha, rel)

    if status == "D":
        if not git_blob_exists(needs_repo, needs_ref, rel):
            sys.exit(f"error: patch {pid} deletes {rel}, which does not exist in its minimal needs base")
        ours = git_show_blob(needs_repo, needs_ref, rel)
        return diff_two_blobs_as_patch(rel, ours, None, mode, unified, tmp_root, target)

    if not git_blob_exists(needs_repo, needs_ref, rel):
        sys.exit(f"error: patch {pid} modifies {rel}, which does not exist in its minimal needs base (missing entry in 'needs'?)")

    ours = git_show_blob(needs_repo, needs_ref, rel)
    base = git_show_blob(target, parent_sha, rel)
    theirs = git_show_blob(target, commit_sha, rel)

    if ours == base:
        return run_cmd_bytes(["git", "diff", "--binary", f"-U{unified}", parent_sha, commit_sha, "--", rel], target).stdout

    f_ours = tmp_root / "merge-ours"
    f_base = tmp_root / "merge-base"
    f_theirs = tmp_root / "merge-theirs"
    f_ours.write_bytes(ours)
    f_base.write_bytes(base)
    f_theirs.write_bytes(theirs)

    r = run_cmd_bytes(["git", "merge-file", "-p", str(f_ours), str(f_base), str(f_theirs)], target, check=False)
    if r.returncode == 0:
        merged = r.stdout
    else:
        merged = None
        for fallback_u in (1, 0):
            patch_narrow = run_cmd_bytes(["git", "diff", "--binary", f"-U{fallback_u}", parent_sha, commit_sha, "--", rel], target).stdout
            if fallback_u == 0 and not is_safe_u0_patch(patch_narrow, ours):
                continue
            apply_dir = tmp_root / f"apply-fallback-u{fallback_u}"
            if apply_dir.exists():
                rmtree_safe(apply_dir)
            apply_dir.mkdir(parents=True, exist_ok=True)
            run_cmd(["git", "init", "--quiet"], apply_dir)
            run_cmd(["git", "config", "core.autocrlf", "false"], apply_dir)
            dst = apply_dir / rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            dst.write_bytes(ours)
            p_file = tmp_root / f"fallback-u{fallback_u}.patch"
            p_file.write_bytes(patch_narrow)
            apply_cmd = ["git", "apply", "--whitespace=nowarn"]
            if fallback_u == 0:
                apply_cmd.append("--unidiff-zero")
            apply_cmd.append(str(p_file))
            ar = run_cmd_bytes(apply_cmd, apply_dir, check=False)
            if ar.returncode == 0:
                merged = dst.read_bytes()
                break
        if merged is None:
            sys.exit(
                f"error: patch {pid}'s edit to {rel} conflicts with its minimal needs base "
                f"(it appears to depend on an earlier non-dependency patch).\n"
                f"Either adjust the edit, add the dependency in patches.meta.json, or pass --no-project."
            )

    return diff_two_blobs_as_patch(rel, ours, merged, mode, unified, tmp_root, target)


def materialize_needs_base(
    base_sha: str,
    needs_ids: tuple[str, ...],
    stack_commits: list[tuple[str, str]],
    staged_exports: dict[str, dict],
    target: Path,
    tmp_root: Path,
    cache: dict[tuple[str, ...], tuple[Path, str]],
) -> tuple[Path, str]:
    """
    Return (repo_path, commit_ref) representing the exact tree after applying `needs_ids` onto `base_sha`.
    Fast path: if `needs_ids` matches a prefix of `stack_commits`, reuse that commit directly from `target`.
    Fallback: apply already-projected patch outputs (or PATCHES_DIR/<dep>) onto a lightweight shared clone at `base_sha`.
    """
    if needs_ids in cache:
        return cache[needs_ids]

    if not needs_ids:
        cache[needs_ids] = (target, base_sha)
        return cache[needs_ids]

    stack_ids = [pid for pid, _ in stack_commits]
    if len(stack_ids) >= len(needs_ids) and tuple(stack_ids[:len(needs_ids)]) == needs_ids:
        res = (target, stack_commits[len(needs_ids) - 1][1])
        cache[needs_ids] = res
        return res

    clone_dir = tmp_root / f"needs-{'_'.join(needs_ids)}"
    run_cmd(["git", "clone", "--quiet", "--shared", "--no-tags", str(target), str(clone_dir)], REPO_ROOT)
    run_cmd(["git", "config", "user.name", "patchsu"], clone_dir)
    run_cmd(["git", "config", "user.email", "patchsu@localhost"], clone_dir)
    run_cmd(["git", "checkout", "--quiet", base_sha], clone_dir)

    meta = load_meta()
    by_id = patch_by_id(meta)
    for dep in needs_ids:
        if dep in staged_exports:
            exp = staged_exports[dep]
            for rel, (data, mode) in exp["files"].items():
                dst = clone_dir / rel
                dst.parent.mkdir(parents=True, exist_ok=True)
                dst.write_bytes(data)
                if mode == "100755":
                    dst.chmod(dst.stat().st_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)
            if exp["diff_bytes"]:
                pf = tmp_root / f"staged-{dep}.patch"
                pf.write_bytes(exp["diff_bytes"])
                r = run_cmd(["git", "apply", "--whitespace=nowarn", str(pf)], clone_dir, check=False, capture=True)
                if r.returncode != 0:
                    r = run_cmd(["git", "apply", "--3way", "--whitespace=nowarn", str(pf)], clone_dir, check=False, capture=True)
                if r.returncode != 0:
                    sys.exit(f"error: failed to materialize needs base {needs_ids} at {dep}:\n{r.stderr}")
        else:
            apply_one_patch(PATCHES_DIR / patch_entry_name(by_id[dep]), clone_dir)
        run_cmd(["git", "add", "-A"], clone_dir, capture=True)
        run_cmd(["git", "commit", "-q", "--allow-empty", "-m", f"dep {dep}"], clone_dir)

    head = run_cmd(["git", "rev-parse", "HEAD"], clone_dir, capture=True).stdout.strip()
    cache[needs_ids] = (clone_dir, head)
    return cache[needs_ids]


def cmd_sync(args: argparse.Namespace) -> None:
    meta = load_meta()
    by_id = patch_by_id(meta)
    entry_to_id = {patch_entry_name(p): p["id"] for p in meta["patches"]}

    target = Path(args.dir).resolve() if args.dir else (WORK_DIR / "dev")
    ensure_clean_dev_repo(target)

    base_sha = resolve_dev_base(target, entry_to_id)
    state = load_dev_state(target)
    stack_has_tests = state.get("with_tests", True)
    recorded_base = state.get("base")
    recorded_commits: dict[str, dict[str, str]] = state.get("commits", {})
    rebased = recorded_base is not None and recorded_base != base_sha

    shas = run_cmd(["git", "rev-list", "--reverse", f"{base_sha}..HEAD"], target, capture=True).stdout.splitlines()
    if not shas:
        sys.exit(f"error: no patch commits found in {base_sha[:10]}..HEAD at {target}")

    # Optional --autosquash before validating the stack.
    has_fixups = False
    for sha in shas:
        subj = run_cmd(["git", "log", "-1", "--format=%s", sha], target, capture=True).stdout.strip()
        if subj.startswith(("fixup!", "squash!")):
            has_fixups = True
            break

    if has_fixups and args.autosquash:
        print("==> Autosquashing fixup/squash commits...")
        run_autosquash(target, base_sha)
        shas = run_cmd(["git", "rev-list", "--reverse", f"{base_sha}..HEAD"], target, capture=True).stdout.splitlines()

    q_target = shlex.quote(str(target))
    stack_commits: list[tuple[str, str]] = []
    seen_ids: set[str] = set()
    for sha in shas:
        msg = run_cmd(["git", "log", "-1", "--format=%B", sha], target, capture=True).stdout
        pid, subject = parse_commit_patch_id(msg, entry_to_id)
        if subject.startswith(("fixup!", "squash!")):
            sys.exit(
                f"error: found un-squashed commit {sha[:10]} ({subject!r}).\n"
                f"Re-run with `--autosquash`, or run: git -C {q_target} rebase -i --autosquash {DEV_BASE_REF}"
            )
        if pid is None:
            sys.exit(
                f"error: unrecognized commit {sha[:10]} ({subject!r}) has no Patchsu-Id trailer.\n"
                f"Squash it into an existing patch commit, or tag it with `git -C {q_target} commit --amend` "
                f"(adding a `Patchsu-Id: <id>` line) after creating a patch with `patchdev.py new`."
            )
        if pid != OPT_TESTS_ID and pid not in by_id:
            sys.exit(f"error: commit {sha[:10]} references unknown Patchsu-Id {pid!r} (register it in patches.meta.json first)")
        if pid in seen_ids:
            sys.exit(f"error: duplicate commits for Patchsu-Id {pid!r} (squash them before syncing)")
        seen_ids.add(pid)
        stack_commits.append((pid, sha))

    only_ids: set[str] | None = None
    if args.patches:
        only_ids = {x.strip() for x in args.patches.split(",") if x.strip()}
        for pid in only_ids:
            if pid not in seen_ids:
                sys.exit(f"error: requested patch {pid!r} is not present in {target}'s commit stack")

    commit_changed_files: dict[str, set[str]] = {}
    commit_parent: dict[str, str] = {}
    prev = base_sha
    for pid, sha in stack_commits:
        commit_parent[sha] = prev
        names = run_cmd(["git", "diff", "--name-only", "--no-renames", prev, sha], target, capture=True).stdout.splitlines()
        commit_changed_files[sha] = {n for n in names if n}
        prev = sha

    force_export = bool(args.force or rebased or args.unified is not None or args.no_project)
    new_commit_records: dict[str, dict[str, str]] = dict(recorded_commits)
    staged_exports: dict[str, dict] = {}
    write_plan: list[dict] = []
    skipped_count = 0

    # Phase A: compute & validate EVERY patch export before mutating Patchsu/patches/.
    with tempfile.TemporaryDirectory(prefix="patchsu-sync-") as tmp_str:
        tmp_root = Path(tmp_str)
        needs_cache: dict[tuple[str, ...], tuple[Path, str]] = {}

        for idx, (pid, sha) in enumerate(stack_commits):
            if only_ids is not None and pid not in only_ids:
                continue

            parent = commit_parent[sha]
            fp = commit_fingerprint(target, parent, sha)
            rec = recorded_commits.get(pid)
            if not force_export and rec is not None and (rec.get("sha") == sha or rec.get("fp") == fp):
                new_commit_records[pid] = {"sha": sha, "fp": fp}
                skipped_count += 1
                continue

            status_lines = run_cmd(
                ["git", "diff", "--name-status", "--no-renames", parent, sha],
                target,
                capture=True,
            ).stdout.splitlines()

            entries: list[tuple[str, str]] = []
            for ln in status_lines:
                if not ln:
                    continue
                parts = ln.split("\t", 1)
                if len(parts) == 2:
                    entries.append((parts[0][0], parts[1]))

            if pid == OPT_TESTS_ID:
                added_tests: list[str] = []
                unexpected: list[str] = []
                seen_opt_names: dict[str, str] = {}
                for st, rel in entries:
                    if is_build_junk(rel):
                        continue
                    if st == "A" and is_test_path(rel) and rel.endswith(".cs"):
                        nm = Path(rel).name
                        if nm in seen_opt_names:
                            sys.exit(f"error: duplicate test filename {nm!r} in {OPT_TESTS_ID}: {seen_opt_names[nm]} and {rel}")
                        seen_opt_names[nm] = rel
                        added_tests.append(rel)
                    else:
                        unexpected.append(f"{st} {rel}")
                if unexpected:
                    sys.exit(
                        f"error: the {OPT_TESTS_ID} commit ({sha[:10]}) contains non-opt-test changes:\n  "
                        + "\n  ".join(unexpected)
                        + "\nMove those changes into their owning patch commit instead of amending opt-tests."
                    )
                test_blobs = {
                    Path(rel).name: normalize_if_text(Path(rel), git_show_blob(target, sha, rel))
                    for rel in sorted(added_tests)
                }
                write_plan.append({
                    "kind": OPT_TESTS_ID,
                    "pid": pid,
                    "sha": sha,
                    "fp": fp,
                    "tests": test_blobs,
                })
                continue

            entry = patch_entry_name(by_id[pid])
            pdir = PATCHES_DIR / entry
            edits_path = pdir / "edits.patch"

            added_non_test: list[str] = []
            added_tests_list: list[str] = []
            modified_tracked: list[tuple[str, str]] = []

            for st, rel in entries:
                if is_build_junk(rel):
                    continue
                if st == "A":
                    if is_test_path(rel):
                        if rel.endswith(".cs"):
                            added_tests_list.append(rel)
                    else:
                        added_non_test.append(rel)
                else:
                    if is_test_path(rel) and not git_blob_exists(target, base_sha, rel):
                        sys.exit(
                            f"error: patch {pid} ({entry}) modifies/deletes test file {rel!r} owned by an earlier patch's tests/ folder.\n"
                            f"Squash edits to that test file into the patch commit that owns it."
                        )
                    modified_tracked.append((st, rel))

            seen_test_names: dict[str, str] = {}
            for rel in added_tests_list:
                nm = Path(rel).name
                if nm in seen_test_names:
                    sys.exit(f"error: duplicate test filename {nm!r} in {entry}: {seen_test_names[nm]} and {rel}")
                seen_test_names[nm] = rel

            header = extract_existing_header(edits_path)
            narrow_files = detect_narrow_context_files(edits_path)

            needs_ids = tuple(resolve_ids(meta, by_id[pid].get("needs", []), include_required=False))
            needs_set = set(needs_ids)
            extra_ancestor_shas = [a_sha for a_pid, a_sha in stack_commits[:idx] if a_pid not in needs_set]

            chunks: list[bytes] = []
            for st, rel in sorted(modified_tracked, key=lambda x: x[1]):
                ctx = args.unified if args.unified is not None else (1 if rel in narrow_files else 3)
                touched_by_extra = any(rel in commit_changed_files[a_sha] for a_sha in extra_ancestor_shas)
                if touched_by_extra and not args.no_project:
                    needs_repo, needs_ref = materialize_needs_base(
                        base_sha, needs_ids, stack_commits, staged_exports, target, tmp_root, needs_cache
                    )
                    chunk = project_file_diff_to_needs_base(
                        target, needs_repo, needs_ref, parent, sha, rel, st, ctx, tmp_root, pid
                    )
                else:
                    chunk = run_cmd_bytes(["git", "diff", "--binary", f"-U{ctx}", parent, sha, "--", rel], target).stdout
                chunks.append(chunk)

            diff_bytes = b"".join(chunks)
            file_blobs = {
                rel: (normalize_if_text(Path(rel), git_show_blob(target, sha, rel)), git_blob_mode(target, sha, rel))
                for rel in sorted(added_non_test)
            }
            test_blobs = {
                Path(rel).name: normalize_if_text(Path(rel), git_show_blob(target, sha, rel))
                for rel in sorted(added_tests_list)
            }

            plan_item = {
                "kind": "patch",
                "pid": pid,
                "entry": entry,
                "sha": sha,
                "fp": fp,
                "header": header,
                "diff_bytes": diff_bytes,
                "files": file_blobs,
                "tests": test_blobs,
            }
            staged_exports[pid] = plan_item
            write_plan.append(plan_item)

    # Phase B: apply write_plan (or print dry-run summary).
    synced_count = 0
    for item in write_plan:
        if item["kind"] == OPT_TESTS_ID:
            opt_dir = TESTS_DIR / "opt-tests"
            tcount = len(item["tests"])
            if args.dry_run:
                print(f"[dry-run] {OPT_TESTS_ID}: {tcount} test file(s)")
                continue
            if stack_has_tests:
                if opt_dir.is_dir():
                    for old in opt_dir.glob("*.cs"):
                        old.unlink()
                else:
                    opt_dir.mkdir(parents=True, exist_ok=True)
                for name, data in item["tests"].items():
                    (opt_dir / name).write_bytes(data)
                print(f"Synced {OPT_TESTS_ID}: {tcount} test file(s)")
            elif item["tests"]:
                opt_dir.mkdir(parents=True, exist_ok=True)
                for name, data in item["tests"].items():
                    (opt_dir / name).write_bytes(data)
                print(f"Synced {OPT_TESTS_ID}: {tcount} added test file(s)")
            else:
                print(f"Kept {OPT_TESTS_ID} (--no-tests stack)")
            new_commit_records[item["pid"]] = {"sha": item["sha"], "fp": item["fp"]}
            synced_count += 1
            continue

        entry = item["entry"]
        pdir = PATCHES_DIR / entry
        files_dir = pdir / "files"
        edits_path = pdir / "edits.patch"
        tests_dir = pdir / "tests"
        diff_bytes = item["diff_bytes"]
        header = item["header"]

        if args.dry_run:
            print(
                f"[dry-run] {entry}: files={len(item['files'])}, "
                f"edits={'yes' if diff_bytes else 'no'} ({len(diff_bytes)} bytes), "
                f"tests={len(item['tests']) if stack_has_tests else 'kept'}"
            )
            continue

        if files_dir.is_dir():
            rmtree_safe(files_dir)
        for rel, (data, mode) in item["files"].items():
            dst = files_dir / rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            dst.write_bytes(data)
            if mode == "100755":
                dst.chmod(dst.stat().st_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)

        if diff_bytes:
            edits_path.write_bytes(header + diff_bytes)
        elif header:
            edits_path.write_bytes(header)
        elif edits_path.exists():
            edits_path.unlink()

        if stack_has_tests:
            if item["tests"]:
                tests_dir.mkdir(parents=True, exist_ok=True)
                keep = set(item["tests"])
                for old in tests_dir.glob("*.cs"):
                    if old.name not in keep:
                        old.unlink()
                for name, data in item["tests"].items():
                    (tests_dir / name).write_bytes(data)
            elif tests_dir.is_dir():
                for old in tests_dir.glob("*.cs"):
                    old.unlink()
                if not any(tests_dir.iterdir()):
                    tests_dir.rmdir()
        elif item["tests"]:
            tests_dir.mkdir(parents=True, exist_ok=True)
            for name, data in item["tests"].items():
                (tests_dir / name).write_bytes(data)

        new_commit_records[item["pid"]] = {"sha": item["sha"], "fp": item["fp"]}
        synced_count += 1
        print(
            f"Synced {entry}: {len(item['files'])} file(s) in files/, "
            f"edits.patch={'updated' if diff_bytes else 'none'} ({len(diff_bytes)} bytes), "
            f"tests={len(item['tests']) if stack_has_tests else 'kept'}"
        )

    if not args.dry_run:
        if only_ids is None:
            state["base"] = base_sha
        state["commits"] = new_commit_records
        save_dev_state(target, state)

    print(f"Sync complete: {synced_count} exported, {skipped_count} unchanged.")


def cmd_new(args: argparse.Namespace) -> None:
    meta = load_meta()
    by_id = patch_by_id(meta)
    pid = args.id.strip()
    if not re.match(r"^[0-9]{4}[a-z]?$", pid):
        sys.exit(f"error: patch id {pid!r} must look like 0012 or 0012a (4 digits + optional lowercase letter)")
    if pid in by_id:
        sys.exit(f"error: patch id {pid!r} already exists ({patch_entry_name(by_id[pid])})")

    raw_name = args.name.strip()
    if not raw_name:
        sys.exit("error: patch name cannot be empty")
    dir_slug = re.sub(r"[^A-Za-z0-9._-]+", "-", raw_name).strip("-")
    if not dir_slug:
        sys.exit(f"error: invalid patch name {raw_name!r}")
    dir_name = f"{pid}-{dir_slug}"
    pdir = PATCHES_DIR / dir_name
    if pdir.exists():
        sys.exit(f"error: directory already exists: {pdir}")

    if args.needs is not None:
        needs = [x.strip() for x in args.needs.split(",") if x.strip()]
    else:
        needs = ["0001a"] if "0001a" in by_id else []

    for dep in needs:
        if dep not in by_id:
            sys.exit(f"error: unknown dependency {dep!r} in --needs")
        if patch_sort_key(dep) >= patch_sort_key(pid):
            sys.exit(f"error: dependency {dep!r} sorts after or equal to new patch {pid!r} (choose an ID > {dep!r})")

    human_name = raw_name.replace("-", " ")
    description = args.description or f"TODO: describe {human_name}"

    (pdir / "files").mkdir(parents=True, exist_ok=True)
    (pdir / "tests").mkdir(parents=True, exist_ok=True)
    needs_label = ", ".join(needs) if needs else "none"
    header = (
        f"Patchsu patch {pid} (optional): {human_name} (needs {needs_label}).\n"
        f"\n"
        f"{description}\n"
    )
    (pdir / "edits.patch").write_text(header, encoding="utf-8")

    new_entry = {
        "id": pid,
        "dir": dir_name,
        "name": human_name,
        "needs": needs,
        "description": description,
    }
    patches = list(meta["patches"])
    patches.append(new_entry)
    patches.sort(key=lambda p: patch_sort_key(p["id"]))
    meta["patches"] = patches
    save_meta(meta)

    print(f"Created {pdir.relative_to(REPO_ROOT)} and added {pid} to patches.meta.json.")
    print(f"Next: python3 Patchsu/tools/patchdev.py open {pid}")
    print(f"      (or sync any existing dev clone first, then recreate it with `patchdev.py dev --force`)")


def cmd_rebase(args: argparse.Namespace) -> None:
    meta = load_meta()
    entry_to_id = {patch_entry_name(p): p["id"] for p in meta["patches"]}
    target = Path(args.dir).resolve() if args.dir else (WORK_DIR / "dev")
    ensure_clean_dev_repo(target)

    old_base = resolve_dev_base(target, entry_to_id)
    commit_spec = args.osu_commit

    # Resolve ref/SHA against Patchsu/osu-lazer first so branch names like `master` mean osu-lazer, not the dev stack.
    r_lazer = run_cmd(
        ["git", "rev-parse", "--verify", "--quiet", f"{commit_spec}^{{commit}}"],
        OSU_LAZER_DIR,
        check=False,
        capture=True,
    )
    if r_lazer.returncode == 0:
        new_base = r_lazer.stdout.strip()
        if run_cmd(["git", "cat-file", "-e", f"{new_base}^{{commit}}"], target, check=False, capture=True).returncode != 0:
            print(f"==> Fetching {new_base[:10]} from {OSU_LAZER_DIR}")
            fr = run_cmd(["git", "fetch", "--quiet", "--no-tags", str(OSU_LAZER_DIR), new_base], target, check=False, capture=True)
            if fr.returncode != 0:
                sys.exit(f"error: failed to fetch {commit_spec!r} from {OSU_LAZER_DIR}:\n{fr.stderr}")
    else:
        r_local = run_cmd(
            ["git", "rev-parse", "--verify", "--quiet", f"{commit_spec}^{{commit}}"],
            target,
            check=False,
            capture=True,
        )
        if r_local.returncode != 0:
            sys.exit(f"error: could not resolve osu-lazer commit {commit_spec!r} in {OSU_LAZER_DIR} or {target}")
        new_base = r_local.stdout.strip()

    if new_base == old_base:
        print(f"Dev stack at {target} is already based on {new_base[:10]}.")
        return

    state = load_dev_state(target)
    state["pending_base"] = new_base
    save_dev_state(target, state)

    q_target = shlex.quote(str(target))
    print(f"==> Rebasing stack {old_base[:10]}..HEAD onto {new_base[:10]}")
    res = run_cmd(["git", "rebase", "--empty=keep", "--onto", new_base, old_base], target, check=False)
    if res.returncode == 0:
        run_cmd(["git", "update-ref", DEV_BASE_REF, new_base], target)
        state.pop("pending_base", None)
        # Keep state["base"] at the last-synced base so `sync` detects the rebase and re-exports cleanly.
        save_dev_state(target, state)
        print(f"\nRebase succeeded onto {new_base[:10]}.")
        print(f"Next: python3 Patchsu/tools/patchdev.py sync --dir {q_target}")
    else:
        print("\nRebase paused on conflicts.")
        print(f"Resolve conflicts in {target}, run `git -C {q_target} add ...` && `git -C {q_target} rebase --continue` until finished,")
        print(f"(or back out with `git -C {q_target} rebase --abort`),")
        print(f"then run: python3 Patchsu/tools/patchdev.py sync --dir {q_target}")
        sys.exit(res.returncode)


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
            rmtree_safe(target)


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
            rmtree_safe(tmp)


def main() -> None:
    ap = argparse.ArgumentParser(description="Patchsu overlay-patch development tool")
    sub = ap.add_subparsers(dest="cmd", required=True)

    sub.add_parser("list", help="list patches and presets")

    p_apply = sub.add_parser("apply", help="apply patches into an osu-lazer checkout")
    p_apply.add_argument("target", help="path to osu-lazer checkout")
    p_apply.add_argument("--preset", help="preset name (e.g. Vanilla+, Patchsu)")
    p_apply.add_argument("--patches", help="comma-separated patch IDs")
    p_apply.add_argument("--up-to", help="apply all patches up to and including ID")
    p_apply.add_argument("--strict", action="store_true", help="disable --3way fallback")
    p_apply.add_argument("--commit", help="commit the applied result with this message")

    p_open = sub.add_parser("open", help="open a work clone for editing one patch")
    p_open.add_argument("id", help="patch ID (e.g. 0011)")
    p_open.add_argument("--dir", help="custom work clone path")
    p_open.add_argument("--full", action="store_true", help="apply all earlier patches as base instead of minimal needs")
    p_open.add_argument("--with-tests", action="store_true", help="also copy this patch's tests/ into the work clone")
    p_open.add_argument("--force", action="store_true", help="overwrite existing work clone")

    p_save = sub.add_parser("save", help="save edits from a work clone back into files/ and edits.patch")
    p_save.add_argument("id", help="patch ID (e.g. 0011)")
    p_save.add_argument("--dir", help="custom work clone path")
    p_save.add_argument("--include-tests", action="store_true", help="also export added test .cs files into tests/")
    p_save.add_argument("-U", "--unified", type=int, help="context lines for edits.patch (default: auto, preserves -U1 files)")

    p_dev = sub.add_parser("dev", help="create a commit-stack dev clone (one commit per patch)")
    p_dev.add_argument("--dir", help="custom dev clone path (default: Patchsu/work/dev)")
    p_dev.add_argument("--preset", help="preset name (default: all patches)")
    p_dev.add_argument("--no-tests", action="store_true", help="do not copy tests/ into the patch commits")
    p_dev.add_argument("--force", action="store_true", help="overwrite existing dev clone (refuses if unsynced unless --yes)")
    p_dev.add_argument("--yes", action="store_true", help="confirm discarding unsynced changes when recreating with --force")

    p_status = sub.add_parser("status", help="show status of a dev clone (dirty files, pending fixups, unsynced patches)")
    p_status.add_argument("--dir", help="dev clone path (default: Patchsu/work/dev)")

    p_fixup = sub.add_parser("fixup", help="commit working changes into patch <id>'s commit and autosquash")
    p_fixup.add_argument("id", help="patch ID (e.g. 0011 or opt-tests)")
    p_fixup.add_argument("--dir", help="dev clone path (default: Patchsu/work/dev)")
    p_fixup.add_argument("--no-rebase", action="store_true", help="create the fixup! commit without running autosquash rebase")

    p_sync = sub.add_parser("sync", help="export a dev clone's commit stack back into Patchsu/patches/")
    p_sync.add_argument("--dir", help="dev clone path (default: Patchsu/work/dev)")
    p_sync.add_argument("--patches", help="comma-separated patch IDs to sync (default: all commits in stack)")
    p_sync.add_argument("--autosquash", action="store_true", help="automatically squash fixup!/squash! commits before syncing")
    p_sync.add_argument("--dry-run", action="store_true", help="show what would be exported without writing files")
    p_sync.add_argument("--force", action="store_true", help="export all commits even if unchanged since dev/last sync")
    p_sync.add_argument("--no-project", action="store_true", help="write raw stack diffs without projecting onto each patch's minimal needs base")
    p_sync.add_argument("-U", "--unified", type=int, help="context lines for edits.patch (default: auto, preserves -U1 files)")

    p_new = sub.add_parser("new", help="scaffold a new patch folder and add it to patches.meta.json")
    p_new.add_argument("id", help="new patch ID (e.g. 0012 or 0012a)")
    p_new.add_argument("name", help="patch name (e.g. Cool-Feature)")
    p_new.add_argument("--needs", help="comma-separated dependency IDs (default: 0001a)")
    p_new.add_argument("--description", help="short description for patches.meta.json")

    p_rebase = sub.add_parser("rebase", help="rebase a dev clone's commit stack onto a target osu-lazer commit")
    p_rebase.add_argument("osu_commit", help="target commit SHA / ref in osu-lazer")
    p_rebase.add_argument("--dir", help="dev clone path (default: Patchsu/work/dev)")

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
        "dev": cmd_dev,
        "status": cmd_status,
        "fixup": cmd_fixup,
        "sync": cmd_sync,
        "new": cmd_new,
        "rebase": cmd_rebase,
        "test": cmd_test,
        "verify": cmd_verify,
    }[args.cmd](args)


if __name__ == "__main__":
    main()
