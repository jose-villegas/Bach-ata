#!/usr/bin/env bash
# The worm take: three worms out on a quiet board, one shot down and the other two going back down
# once its last link has burst, every hole springing back, while the ship turns on a stream of
# scouts down one side. Filmed by the Windows player's worm director
# (Assets/Source/Runtime/Showcase/WormShotDirector.cs), then encoded to a portrait 1080x1920 60 fps
# MP4 with the game's own audio. The take runs from the first hole opening until the last hole's
# bulge eases flat, about 8 s.
#
#   unity command switch_build_target --target StandaloneWindows64 --confirm true
#   unity command lunardeploy_build_windows --detach     # then: unity job wait <id>
#   Tools/record-wormshot.sh [output.mp4]            # default Builds/Showcase/wormshot.mp4
#
# The window is 540x960 (it must fit the screen) and each frame is captured at 2x.
set -euo pipefail

ROOT="$(git rev-parse --show-toplevel)"
EXE="$ROOT/Builds/Windows/Lunar Deploy.exe"
OUT_DIR="$ROOT/Builds/Showcase"
FRAMES="$OUT_DIR/wormshot-frames"
VIDEO="${1:-$OUT_DIR/wormshot.mp4}"
[ -f "$EXE" ] || { echo "No Windows build at $EXE" >&2; exit 1; }

rm -rf "$FRAMES"
mkdir -p "$FRAMES"
echo "filming..." >&2
timeout 1200 "$EXE" -popupwindow -screen-fullscreen 0 -screen-width 540 -screen-height 960 \
    -wormshot "$(cygpath -w "$FRAMES")" -showcaseSuperSize 2 \
    -logFile "$(cygpath -w "$OUT_DIR/wormshot.log")" >/dev/null 2>&1 || true
grep "\[WormShot\]" "$OUT_DIR/wormshot.log" >&2 || { echo "the take did not finish, see $OUT_DIR/wormshot.log" >&2; exit 1; }

# The take's length is the director's; a quick fade in and out at its ends.
FRAME_COUNT=$(ls "$FRAMES"/frame_*.png | wc -l)
END=$(awk -v n="$FRAME_COUNT" 'BEGIN { printf "%.3f", n / 60 - 0.5 }')
echo "encoding $FRAME_COUNT frames..." >&2
ffmpeg -y -loglevel error -framerate 60 -i "$FRAMES/frame_%05d.png" -i "$FRAMES/audio.wav" \
    -vf "scale=1080:1920:flags=lanczos,fade=in:st=0:d=0.25,fade=out:st=$END:d=0.5" \
    -af "afade=in:st=0:d=0.15,afade=out:st=$END:d=0.5" \
    -c:v libx264 -preset slow -crf 16 -pix_fmt yuv420p -c:a aac -b:a 192k -movflags +faststart -shortest \
    "$VIDEO"
echo "$VIDEO"
