#!/usr/bin/env python3
"""Build a Windows portable self-extracting Patchsu-<rid>.exe from a published folder or zip.

Usage:
  make_win_sfx.py <publish_dir_or_zip> <output.exe> [--arch amd64|arm64]
"""
import argparse
import os
import shutil
import struct
import subprocess
import tempfile
import zipfile


def adjust_zip_offsets(data: bytearray, delta: int) -> None:
    """Shift all ZIP central-directory local-header offsets and EOCD offset by `delta` bytes."""
    eocd_pos = data.rfind(b"PK\x05\x06")
    if eocd_pos < 0:
        raise ValueError("EOCD signature not found in zip")

    cd_size, cd_offset = struct.unpack_from("<II", data, eocd_pos + 12)
    is_zip64 = (cd_offset == 0xFFFFFFFF or cd_size == 0xFFFFFFFF)

    # Walk central directory entries and shift each entry's local header offset.
    if is_zip64:
        loc_pos = data.rfind(b"PK\x06\x07", 0, eocd_pos)
        if loc_pos < 0:
            raise ValueError("ZIP64 EOCD locator not found")
        z64_eocd_off = struct.unpack_from("<Q", data, loc_pos + 8)[0]
        real_cd_size, real_cd_off = struct.unpack_from("<QQ", data, z64_eocd_off + 40)
        struct.pack_into("<Q", data, loc_pos + 8, z64_eocd_off + delta)
        struct.pack_into("<Q", data, z64_eocd_off + 48, real_cd_off + delta)
        pos, end = real_cd_off, real_cd_off + real_cd_size
    else:
        struct.pack_into("<I", data, eocd_pos + 16, cd_offset + delta)
        pos, end = cd_offset, cd_offset + cd_size

    while pos < end:
        if data[pos : pos + 4] != b"PK\x01\x02":
            raise ValueError(f"Bad central directory header at {pos}")
        fname_len, extra_len, comment_len = struct.unpack_from("<HHH", data, pos + 28)
        lh_off = struct.unpack_from("<I", data, pos + 42)[0]
        if lh_off == 0xFFFFFFFF:
            # Update ZIP64 extra field (header id 0x0001).
            uncomp, comp = struct.unpack_from("<II", data, pos + 24), struct.unpack_from("<II", data, pos + 20)
            ex_pos = pos + 46 + fname_len
            ex_end = ex_pos + extra_len
            while ex_pos + 4 <= ex_end:
                eid, esz = struct.unpack_from("<HH", data, ex_pos)
                if eid == 0x0001:
                    off = ex_pos + 4
                    if struct.unpack_from("<I", data, pos + 24)[0] == 0xFFFFFFFF:
                        off += 8
                    if struct.unpack_from("<I", data, pos + 20)[0] == 0xFFFFFFFF:
                        off += 8
                    cur = struct.unpack_from("<Q", data, off)[0]
                    struct.pack_into("<Q", data, off, cur + delta)
                    break
                ex_pos += 4 + esz
        else:
            struct.pack_into("<I", data, pos + 42, lh_off + delta)
        pos += 46 + fname_len + extra_len + comment_len


def zip_directory(src_dir: str, out_zip: str) -> None:
    with zipfile.ZipFile(out_zip, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
        for root, _, files in os.walk(src_dir):
            files.sort()
            for fn in files:
                full = os.path.join(root, fn)
                arc = os.path.relpath(full, src_dir).replace(os.sep, "/")
                zf.write(full, arc)


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("source", help="Published win-x64 directory or existing .zip")
    ap.add_argument("output", help="Output .exe path")
    ap.add_argument("--arch", default="amd64", choices=["amd64", "arm64"])
    args = ap.parse_args()

    here = os.path.dirname(os.path.abspath(__file__))
    launcher_dir = os.path.join(here, "win-launcher")

    with tempfile.TemporaryDirectory(prefix="patchsu-winsfx-") as tmp:
        stub_exe = os.path.join(tmp, "stub.exe")
        env = os.environ.copy()
        env.update({"CGO_ENABLED": "0", "GOOS": "windows", "GOARCH": args.arch})
        subprocess.run(
            ["go", "build", "-trimpath", "-ldflags", "-s -w -H=windowsgui", "-o", stub_exe, "."],
            cwd=launcher_dir,
            env=env,
            check=True,
        )

        if os.path.isdir(args.source):
            payload_zip = os.path.join(tmp, "payload.zip")
            zip_directory(args.source, payload_zip)
        else:
            payload_zip = args.source

        stub_bytes = open(stub_exe, "rb").read()
        zip_bytes = bytearray(open(payload_zip, "rb").read())
        adjust_zip_offsets(zip_bytes, len(stub_bytes))

        os.makedirs(os.path.dirname(os.path.abspath(args.output)), exist_ok=True)
        with open(args.output, "wb") as out:
            out.write(stub_bytes)
            out.write(zip_bytes)

    size_mb = os.path.getsize(args.output) / (1024 * 1024)
    print(f"Wrote {args.output} ({size_mb:.1f} MiB)")


if __name__ == "__main__":
    main()
