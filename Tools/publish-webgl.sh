#!/usr/bin/env bash
# Publish Builds/WebGL to the public GitHub Pages repo: the built game only, never source.
#   unity command bachata_build_webgl --detach   # then: unity job wait <id>
#   Tools/publish-webgl.sh
# Creates the public repo and enables Pages on first run. Everything pushed there is public, so
# its README and commit messages use the public title only.
set -euo pipefail

REPO="${PAGES_REPO:-jose-villegas/lunar-deploy}"
TITLE="Bach-ata"
BUILD="Builds/WebGL"
URL="https://${REPO%%/*}.github.io/${REPO#*/}/"

ROOT="$(git rev-parse --show-toplevel)"
[ -f "$ROOT/$BUILD/index.html" ] || { echo "No build at $BUILD. Run: unity command bachata_build_webgl --detach" >&2; exit 1; }

if ! gh repo view "$REPO" >/dev/null 2>&1; then
    gh repo create "$REPO" --public --description "$TITLE: a vertical bullet-hell shooter, playable in the browser"
fi

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
git clone -q "https://github.com/$REPO.git" "$WORK" 2>/dev/null

# Pages caches every file for 10 minutes, so a browser can mix a fresh file with a stale one
# (an old Addressables catalog naming bundles that no longer exist). Each build therefore goes in
# its own folder that never changes; index.html is the only file that moves. A stale index.html
# still points at a complete older build, so the last few are kept.
KEEP=3
VERSION="$(date -u +%Y%m%d%H%M%S)"
find "$WORK" -mindepth 1 -maxdepth 1 ! -name .git ! -name builds -exec rm -rf {} +
mkdir -p "$WORK/builds/$VERSION"
cp -r "$ROOT/$BUILD/Build" "$ROOT/$BUILD/StreamingAssets" "$ROOT/$BUILD/favicon.png" "$WORK/builds/$VERSION/"
sed -e "s#\"Build/#\"builds/$VERSION/Build/#g" -e "s#\"StreamingAssets\"#\"builds/$VERSION/StreamingAssets\"#" \
    -e "s#\"favicon.png\"#\"builds/$VERSION/favicon.png\"#" \
    "$ROOT/$BUILD/index.html" > "$WORK/index.html"
grep -q "builds/$VERSION/StreamingAssets" "$WORK/index.html" || { echo "index.html layout changed; update the rewrite" >&2; exit 1; }
ls -1 "$WORK/builds" | sort -r | tail -n +$((KEEP + 1)) | while read -r old; do rm -rf "$WORK/builds/$old"; done
# Build-time linker hints only; they list the source assemblies by name.
find "$WORK" -name link.xml -delete
touch "$WORK/.nojekyll"   # serve files as-is; Jekyll would skip some and slow the deploy
cat > "$WORK/README.md" <<EOF
# $TITLE

A vertical bullet-hell shooter. **Play in the browser:** $URL

## Controls

| Input | Action |
|---|---|
| Drag (mouse or touch) | move; fires while held |
| WASD / arrows | move |
| Space / Z | fire |
| Shift / X | focus (slow, precise) |
| Enter | play again |
| M | mute |

## Dev tools

| Key | Action |
|---|---|
| I | stats overlay (frame time, entity count) |
| B | stress: multiply every bullet volley, up to ×1024 |
| P | benchmark every stress level (results in the browser console) |

Built with Unity 6 (ECS, WebGL).
EOF

cd "$WORK"
git add -A
if git diff --cached --quiet; then
    echo "Build unchanged; nothing to publish."
    exit 0
fi

git commit -q -m "Build $(date -u +%Y-%m-%d)"
git branch -M main
git push -q origin main

# First publish only: serve main's root. Pages then redeploys on every push.
if ! gh api "repos/$REPO/pages" >/dev/null 2>&1; then
    gh api -X POST "repos/$REPO/pages" -f "source[branch]=main" -f "source[path]=/" >/dev/null
fi

echo "Published: $URL (Pages takes a minute or two to deploy)"
