#!/usr/bin/env python3
"""Create a macOS .icns icon file from a square PNG logo (works on Linux and macOS).

Usage:
  make_icns.py <input.png> <output.icns>
"""
import io
import os
import shutil
import struct
import subprocess
import sys
import tempfile

# Modern PNG-inside-ICNS chunk types (supported since macOS 10.7).
ICNS_SIZES = [
    (b"ic07", 128),
    (b"ic08", 256),
    (b"ic09", 512),
    (b"ic10", 1024),
]


def resize_png_bytes(src_png: str, size: int) -> bytes:
    try:
        from PIL import Image

        with Image.open(src_png) as img:
            img = img.convert("RGBA")
            w, h = img.size
            side = max(w, h)
            if w != h:
                canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
                canvas.paste(img, ((side - w) // 2, (side - h) // 2))
                img = canvas
            img = img.resize((size, size), Image.Resampling.LANCZOS)
            buf = io.BytesIO()
            img.save(buf, format="PNG")
            return buf.getvalue()
    except ImportError:
        pass

    tool = shutil.which("magick") or shutil.which("convert")
    if not tool:
        raise RuntimeError("Need Pillow (PIL) or ImageMagick (magick/convert) to build .icns")

    with tempfile.NamedTemporaryFile(suffix=".png", delete=False) as tf:
        tmp = tf.name
    try:
        subprocess.run(
            [tool, src_png, "-background", "none", "-gravity", "center", "-resize", f"{size}x{size}", "-extent", f"{size}x{size}", tmp],
            check=True,
        )
        return open(tmp, "rb").read()
    finally:
        if os.path.exists(tmp):
            os.remove(tmp)


def build_icns_native_macos(src_png: str, out_icns: str) -> None:
    with tempfile.TemporaryDirectory(prefix="patchsu-icns-") as tmp:
        iconset = os.path.join(tmp, "Patchsu.iconset")
        os.makedirs(iconset)
        for base in (16, 32, 128, 256, 512):
            for scale in (1, 2):
                px = base * scale
                suffix = "@2x" if scale == 2 else ""
                out = os.path.join(iconset, f"icon_{base}x{base}{suffix}.png")
                subprocess.run(["sips", "-z", str(px), str(px), src_png, "--out", out], check=True, stdout=subprocess.DEVNULL)
        subprocess.run(["iconutil", "-c", "icns", iconset, "-o", out_icns], check=True)


def main() -> None:
    if len(sys.argv) != 3:
        sys.exit("Usage: make_icns.py <input.png> <output.icns>")
    src_png, out_icns = sys.argv[1], sys.argv[2]
    os.makedirs(os.path.dirname(os.path.abspath(out_icns)), exist_ok=True)

    if sys.platform == "darwin" and shutil.which("sips") and shutil.which("iconutil"):
        build_icns_native_macos(src_png, out_icns)
        return

    chunks = []
    for tag, size in ICNS_SIZES:
        png = resize_png_bytes(src_png, size)
        chunks.append(tag + struct.pack(">I", len(png) + 8) + png)

    body = b"".join(chunks)
    with open(out_icns, "wb") as f:
        f.write(b"icns" + struct.pack(">I", len(body) + 8) + body)


if __name__ == "__main__":
    main()
