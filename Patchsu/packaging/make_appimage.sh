#!/usr/bin/env bash
# Package a published Linux Patchsu folder into an executable AppImage.
#
# Usage:
#   make_appimage.sh <publish_dir> <output.AppImage> <logo.png> [x86_64|aarch64] [appimagetool_path]
set -euo pipefail

PUBLISH_DIR="$1"
OUTPUT="$2"
LOGO_PNG="$3"
ARCH="${4:-x86_64}"
APPIMAGETOOL="${5:-$(command -v appimagetool || true)}"

[ -d "$PUBLISH_DIR" ] || { echo "Error: publish dir not found: $PUBLISH_DIR" >&2; exit 1; }
[ -n "$APPIMAGETOOL" ] && [ -x "$APPIMAGETOOL" ] || { echo "Error: appimagetool not found or not executable" >&2; exit 1; }

TMP="$(mktemp -d -t patchsu-appdir-XXXXXX)"
trap 'rm -rf -- "$TMP"' EXIT

APPDIR="$TMP/Patchsu.AppDir"
mkdir -p "$APPDIR/usr/bin" "$APPDIR/usr/share/icons/hicolor/256x256/apps"
cp -a "$PUBLISH_DIR/." "$APPDIR/usr/bin/"

if [ -x "$APPDIR/usr/bin/osu!" ] && [ ! -e "$APPDIR/usr/bin/Patchsu" ]; then
    mv -f -- "$APPDIR/usr/bin/osu!" "$APPDIR/usr/bin/Patchsu"
fi
[ -x "$APPDIR/usr/bin/Patchsu" ] || { echo "Error: Patchsu binary missing in $PUBLISH_DIR" >&2; exit 1; }

# Normalize permissions so appimagetool emits 0 warnings (.NET publishes .dlls as 0744).
find "$APPDIR/usr/bin" -type d -exec chmod 0755 {} +
find "$APPDIR/usr/bin" -type f -exec chmod 0644 {} +
chmod 0755 "$APPDIR/usr/bin/Patchsu"
[ -f "$APPDIR/usr/bin/createdump" ] && chmod 0755 "$APPDIR/usr/bin/createdump"
find "$APPDIR/usr/bin" -type f -name '*.so*' -exec chmod 0755 {} +

cp -f -- "$LOGO_PNG" "$APPDIR/patchsu.png"
cp -f -- "$LOGO_PNG" "$APPDIR/.DirIcon"
cp -f -- "$LOGO_PNG" "$APPDIR/usr/share/icons/hicolor/256x256/apps/patchsu.png"

cat > "$APPDIR/Patchsu.desktop" <<'EOF'
[Desktop Entry]
Type=Application
Name=Patchsu
GenericName=Rhythm game (osu!lazer, local-priority)
Comment=osu!lazer that never submits scores; local profiles; Practice mode
Exec=Patchsu %u
Icon=patchsu
Terminal=false
Categories=Game;
StartupNotify=true
StartupWMClass=Patchsu
EOF

cat > "$APPDIR/AppRun" <<'EOF'
#!/bin/sh
HERE="$(dirname "$(readlink -f "$0")")"
export APPDIR="$HERE"
export LD_LIBRARY_PATH="$HERE/usr/lib:$HERE/usr/bin:${LD_LIBRARY_PATH:-}"
exec "$HERE/usr/bin/Patchsu" "$@"
EOF
chmod +x "$APPDIR/AppRun"

mkdir -p "$(dirname "$OUTPUT")"
rm -f -- "$OUTPUT"
ARCH="$ARCH" APPIMAGE_EXTRACT_AND_RUN=1 "$APPIMAGETOOL" --no-appstream "$APPDIR" "$OUTPUT"
chmod +x "$OUTPUT"
ls -lh "$OUTPUT"
