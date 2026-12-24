#!/usr/bin/env python3
"""Package a published macOS Patchsu folder into a Patchsu.app bundle and a compressed .dmg disk image.

- On macOS: uses native `codesign --force --deep --sign -` and `hdiutil create -format UDZO`.
- On Linux: builds Patchsu.app + .icns, ad-hoc signs with `rcodesign` if available, builds an ISO-9660 +
  RockRidge 1.12 + Joliet filesystem (preserving POSIX modes and the /Applications symlink) via `pycdlib`,
  and wraps it in a UDIF UDZO (.dmg) container with valid CRC32 checksums and koly trailer.

Usage:
  make_dmg.py <publish_dir> <output.dmg> --logo <logo.png> [--version 2026.1223.1.45] [--rcodesign /path/to/rcodesign]
"""
import argparse
import base64
import os
import plistlib
import shutil
import stat
import struct
import subprocess
import sys
import tempfile
import uuid
import zlib

INFO_PLIST = """<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
\t<key>CFBundleName</key><string>Patchsu</string>
\t<key>CFBundleDisplayName</key><string>Patchsu</string>
\t<key>CFBundleIdentifier</key><string>io.github.urqty1.patchsu</string>
\t<key>CFBundleExecutable</key><string>Patchsu</string>
\t<key>CFBundleIconFile</key><string>Patchsu</string>
\t<key>CFBundlePackageType</key><string>APPL</string>
\t<key>CFBundleShortVersionString</key><string>{version}</string>
\t<key>CFBundleVersion</key><string>{version}</string>
\t<key>LSMinimumSystemVersion</key><string>12.0</string>
\t<key>NSHighResolutionCapable</key><true/>
\t<key>LSApplicationCategoryType</key><string>public.app-category.music-games</string>
</dict>
</plist>
"""


def build_app_bundle(publish_dir: str, app_dir: str, logo_png: str, version: str, rcodesign_bin: str | None) -> None:
    contents = os.path.join(app_dir, "Contents")
    macos_dir = os.path.join(contents, "MacOS")
    res_dir = os.path.join(contents, "Resources")
    os.makedirs(res_dir, exist_ok=True)

    shutil.copytree(publish_dir, macos_dir, symlinks=True)

    # Ensure launcher binary is named Patchsu and executable.
    osu_bin = os.path.join(macos_dir, "osu!")
    patchsu_bin = os.path.join(macos_dir, "Patchsu")
    if os.path.exists(osu_bin) and not os.path.exists(patchsu_bin):
        os.rename(osu_bin, patchsu_bin)
    if not os.path.exists(patchsu_bin):
        raise FileNotFoundError(f"Expected Patchsu executable in {macos_dir}")
    for name in ("Patchsu", "createdump"):
        p = os.path.join(macos_dir, name)
        if os.path.exists(p):
            os.chmod(p, 0o755)

    with open(os.path.join(contents, "Info.plist"), "w", encoding="utf-8") as f:
        f.write(INFO_PLIST.format(version=version))

    here = os.path.dirname(os.path.abspath(__file__))
    subprocess.run(
        [sys.executable, os.path.join(here, "make_icns.py"), logo_png, os.path.join(res_dir, "Patchsu.icns")],
        check=True,
    )

    if sys.platform == "darwin":
        subprocess.run(["codesign", "--force", "--deep", "--sign", "-", app_dir], check=True)
    elif rcodesign_bin and os.path.exists(rcodesign_bin):
        # Ad-hoc sign every Mach-O binary inside Contents/MacOS (required on Apple Silicon)
        # without choking on .NET managed .dll files in Contents/MacOS/.
        signed = 0
        for root, _, files in os.walk(macos_dir):
            for fn in files:
                full = os.path.join(root, fn)
                if os.path.islink(full):
                    continue
                with open(full, "rb") as mf:
                    magic = mf.read(4)
                if magic in (
                    b"\xcf\xfa\xed\xfe",  # MH_MAGIC_64
                    b"\xce\xfa\xed\xfe",  # MH_MAGIC
                    b"\xfe\xed\xfa\xcf",  # MH_CIGAM_64
                    b"\xfe\xed\xfa\xce",  # MH_CIGAM
                    b"\xca\xfe\xba\xbe",  # FAT_MAGIC
                    b"\xbe\xba\xfe\xca",  # FAT_CIGAM
                ):
                    subprocess.run([rcodesign_bin, "sign", full], check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
                    signed += 1
        print(f"Ad-hoc signed {signed} Mach-O binaries with rcodesign")
    else:
        print("Warning: rcodesign not found on Linux; Patchsu.app is unsigned (Apple Silicon requires ad-hoc signing)", file=sys.stderr)


def build_iso_with_pycdlib(stage_dir: str, out_iso: str, volname: str) -> None:
    import pycdlib

    iso = pycdlib.PyCdlib()
    iso.new(interchange_level=3, vol_ident=volname[:32], rock_ridge="1.12", joliet=3)

    # Track unique ISO-9660 8.3 names per parent directory to avoid collisions.
    dir_counters: dict[str, int] = {}

    def next_iso_name(parent_iso: str, is_dir: bool) -> str:
        n = dir_counters.get(parent_iso, 0) + 1
        dir_counters[parent_iso] = n
        return f"D{n:07d}" if is_dir else f"F{n:07d}.BIN;1"

    def add_tree(host_dir: str, iso_dir: str, joliet_dir: str) -> None:
        entries = sorted(os.listdir(host_dir))
        for name in entries:
            full = os.path.join(host_dir, name)
            jpath = (joliet_dir.rstrip("/") + "/" + name) if joliet_dir != "/" else "/" + name
            if os.path.islink(full):
                target = os.readlink(full)
                ipath = (iso_dir.rstrip("/") + "/" + next_iso_name(iso_dir, False))
                iso.add_symlink(
                    symlink_path=ipath,
                    rr_symlink_name=name,
                    rr_path=target,
                    joliet_path=jpath,
                )
            elif os.path.isdir(full):
                ipath = (iso_dir.rstrip("/") + "/" + next_iso_name(iso_dir, True))
                iso.add_directory(iso_path=ipath, rr_name=name, joliet_path=jpath, file_mode=stat.S_IFDIR | 0o755)
                add_tree(full, ipath, jpath)
            else:
                st = os.lstat(full)
                mode = stat.S_IFREG | (0o755 if (st.st_mode & 0o111) else 0o644)
                ipath = (iso_dir.rstrip("/") + "/" + next_iso_name(iso_dir, False))
                iso.add_file(
                    full,
                    iso_path=ipath,
                    rr_name=name,
                    joliet_path=jpath,
                    file_mode=mode,
                )

    add_tree(stage_dir, "/", "/")
    iso.write(out_iso)
    iso.close()


def wrap_raw_image_as_udzo_dmg(raw_path: str, dmg_path: str, volname: str) -> None:
    """Wrap a raw filesystem image in a spec-compliant UDIF UDZO (zlib-compressed) .dmg."""
    SECTOR_SIZE = 512
    CHUNK_SECTORS = 2048  # 1 MiB per zlib chunk
    CHUNK_BYTES = CHUNK_SECTORS * SECTOR_SIZE

    raw_size = os.path.getsize(raw_path)
    total_sectors = (raw_size + SECTOR_SIZE - 1) // SECTOR_SIZE

    # Stream compressed chunks into the .dmg data fork and record mish block table entries.
    # mish chunk entry: >IIQQQQ (type, comment, sector_num, sector_count, comp_offset, comp_length)
    chunks: list[tuple[int, int, int, int, int, int]] = []
    data_crc = 0
    fork_crc = 0
    comp_offset = 0

    with open(raw_path, "rb") as src, open(dmg_path, "wb") as dst:
        sector_cursor = 0
        while sector_cursor < total_sectors:
            sec_count = min(CHUNK_SECTORS, total_sectors - sector_cursor)
            buf = src.read(sec_count * SECTOR_SIZE)
            if len(buf) < sec_count * SECTOR_SIZE:
                buf = buf + b"\x00" * (sec_count * SECTOR_SIZE - len(buf))
            data_crc = zlib.crc32(buf, data_crc) & 0xFFFFFFFF

            if not any(buf):
                chunks.append((0x00000002, 0, sector_cursor, sec_count, comp_offset, 0))
            else:
                comp = zlib.compress(buf, level=6)
                if len(comp) < len(buf):
                    dst.write(comp)
                    fork_crc = zlib.crc32(comp, fork_crc) & 0xFFFFFFFF
                    chunks.append((0x80000005, 0, sector_cursor, sec_count, comp_offset, len(comp)))
                    comp_offset += len(comp)
                else:
                    dst.write(buf)
                    fork_crc = zlib.crc32(buf, fork_crc) & 0xFFFFFFFF
                    chunks.append((0x00000001, 0, sector_cursor, sec_count, comp_offset, len(buf)))
                    comp_offset += len(buf)
            sector_cursor += sec_count

        # Terminator block (0xFFFFFFFF)
        chunks.append((0xFFFFFFFF, 0, total_sectors, 0, comp_offset, 0))

        # Exact 204-byte mish header per Apple UDIF spec:
        # 0..4: "mish", 4..8: version(1), 8..16: start_sector(0), 16..24: sector_count,
        # 24..32: data_offset(0), 32..36: buffers_needed, 36..40: block_descriptors(0),
        # 40..64: 6x reserved uint32 (24 bytes), 64..200: UDIFChecksum (136 bytes), 200..204: block_count
        mish_checksum = struct.pack(">II", 2, 32) + struct.pack(">I", data_crc) + (b"\x00" * 124)
        mish_header = (
            struct.pack(">4sIQQQII", b"mish", 1, 0, total_sectors, 0, CHUNK_SECTORS + 8, 0)
            + (b"\x00" * 24)
            + mish_checksum
            + struct.pack(">I", len(chunks))
        )
        assert len(mish_header) == 204
        mish_entries = b"".join(struct.pack(">IIQQQQ", *c) for c in chunks)
        mish_blob = mish_header + mish_entries

        blkx_plist = plistlib.dumps(
            {
                "resource-fork": {
                    "blkx": [
                        {
                            "Attributes": "0x0050",
                            "CFName": f"{volname} (ISO-9660/RockRidge)",
                            "Data": mish_blob,
                            "ID": "0",
                            "Name": f"{volname} (ISO-9660/RockRidge)",
                        }
                    ]
                }
            },
            fmt=plistlib.FMT_XML,
        )

        xml_offset = comp_offset
        xml_length = len(blkx_plist)
        dst.write(blkx_plist)

        # Build 512-byte koly trailer
        master_crc = zlib.crc32(struct.pack(">I", data_crc)) & 0xFFFFFFFF
        main_checksum = struct.pack(">II", 2, 32) + struct.pack(">I", master_crc) + (b"\x00" * 124)
        data_fork_checksum = struct.pack(">II", 2, 32) + struct.pack(">I", fork_crc) + (b"\x00" * 124)
        # Exact 512-byte Apple UDIF koly trailer layout:
        # 0..4     signature "koly"
        # 4..8     version = 4
        # 8..12    headerSize = 512
        # 12..16   flags = 1
        # 16..24   runningDataForkOffset = 0
        # 24..32   dataForkOffset = 0
        # 32..40   dataForkLength = comp_offset
        # 40..48   rsrcForkOffset = 0
        # 48..56   rsrcForkLength = 0
        # 56..60   segmentNumber = 1
        # 60..64   segmentCount = 1
        # 64..80   segmentID (16 bytes UUID)
        # 80..216  dataChecksum (136 bytes)
        # 216..224 xmlOffset
        # 224..232 xmlLength
        # 232..352 reserved (120 bytes)
        # 352..488 masterChecksum (136 bytes)
        # 488..492 imageVariant = 1
        # 492..500 sectorCount = total_sectors
        # 500..512 reserved (12 bytes)
        koly = (
            struct.pack(">4sIIIQQQQQII", b"koly", 4, 512, 1, 0, 0, comp_offset, 0, 0, 1, 1)
            + uuid.uuid4().bytes
            + data_fork_checksum
            + struct.pack(">QQ", xml_offset, xml_length)
            + (b"\x00" * 120)
            + main_checksum
            + struct.pack(">IQ", 1, total_sectors)
            + (b"\x00" * 12)
        )
        assert len(koly) == 512, f"koly length {len(koly)}"
        dst.write(koly)


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("publish_dir", help="Published osx-x64 or osx-arm64 directory")
    ap.add_argument("output_dmg", help="Output .dmg path")
    ap.add_argument("--logo", required=True, help="Path to Patchsu logo.png")
    ap.add_argument("--version", default="2026.1223.1.45", help="App version string")
    ap.add_argument("--volname", default="Patchsu", help="DMG volume name")
    ap.add_argument("--rcodesign", default=None, help="Path to rcodesign binary on Linux")
    args = ap.parse_args()

    os.makedirs(os.path.dirname(os.path.abspath(args.output_dmg)), exist_ok=True)
    if os.path.exists(args.output_dmg):
        os.remove(args.output_dmg)

    with tempfile.TemporaryDirectory(prefix="patchsu-dmg-") as tmp:
        stage = os.path.join(tmp, "stage")
        os.makedirs(stage)
        app_dir = os.path.join(stage, "Patchsu.app")
        build_app_bundle(args.publish_dir, app_dir, args.logo, args.version, args.rcodesign)
        os.symlink("/Applications", os.path.join(stage, "Applications"))

        if sys.platform == "darwin" and shutil.which("hdiutil"):
            subprocess.run(
                [
                    "hdiutil", "create",
                    "-volname", args.volname,
                    "-srcfolder", stage,
                    "-ov",
                    "-format", "UDZO",
                    args.output_dmg,
                ],
                check=True,
            )
        else:
            raw_iso = os.path.join(tmp, "patchsu.iso")
            build_iso_with_pycdlib(stage, raw_iso, args.volname)
            wrap_raw_image_as_udzo_dmg(raw_iso, args.output_dmg, args.volname)

    size_mb = os.path.getsize(args.output_dmg) / (1024 * 1024)
    print(f"Wrote {args.output_dmg} ({size_mb:.1f} MiB)")


if __name__ == "__main__":
    main()
