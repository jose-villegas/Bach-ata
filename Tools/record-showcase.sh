#!/usr/bin/env bash
# The trailer: one 20 s take (the last 5 s on the cleared grid), filmed by the Windows player's showcase director
# (Assets/Source/Runtime/Showcase), then encoded to a portrait 1080x1920 60 fps MP4 with the
# game's own audio.
#
#   unity command switch_build_target --target StandaloneWindows64 --confirm true
#   unity command bachata_build_windows --detach     # then: unity job wait <id>
#   Tools/record-showcase.sh [output.mp4]            # default Builds/Showcase/showcase.mp4
#
# The window is 540x960 (it must fit the screen) and each frame is captured at 2x.
set -euo pipefail

ROOT="$(git rev-parse --show-toplevel)"
EXE="$ROOT/Builds/Windows/Bach-ata.exe"
OUT_DIR="$ROOT/Builds/Showcase"
FRAMES="$OUT_DIR/frames"
VIDEO="${1:-$OUT_DIR/showcase.mp4}"
[ -f "$EXE" ] || { echo "No Windows build at $EXE" >&2; exit 1; }

rm -rf "$FRAMES"
mkdir -p "$FRAMES"
echo "filming..." >&2
timeout 1200 "$EXE" -popupwindow -screen-fullscreen 0 -screen-width 540 -screen-height 960 \
    -showcase "$(cygpath -w "$FRAMES")" -showcaseSuperSize 2 \
    -logFile "$(cygpath -w "$OUT_DIR/showcase.log")" >/dev/null 2>&1 || true
grep "\[Showcase\]" "$OUT_DIR/showcase.log" >&2 || { echo "the take did not finish, see $OUT_DIR/showcase.log" >&2; exit 1; }

# A quick fade in from black and out to black, audio likewise.
echo "encoding..." >&2
ffmpeg -y -loglevel error -framerate 60 -i "$FRAMES/frame_%05d.png" -i "$FRAMES/audio.wav" \
    -vf "scale=1080:1920:flags=lanczos,fade=in:st=0:d=0.25,fade=out:st=19.5:d=0.5" \
    -af "afade=in:st=0:d=0.15,afade=out:st=19.3:d=0.7" \
    -c:v libx264 -preset slow -crf 16 -pix_fmt yuv420p -c:a aac -b:a 192k -movflags +faststart -shortest \
    "$VIDEO"
echo "$VIDEO"
