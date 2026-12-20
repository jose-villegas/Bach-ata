#!/usr/bin/env bash
# ECS against classic GameObjects on one machine, one build, one workload (the benchmark arena):
# the Windows player runs the benchmark twice and the two tables are merged into one.
#
#   unity command switch_build_target --target StandaloneWindows64 --confirm true
#   unity command bachata_build_windows --detach     # release build; then: unity job wait <id>
#   Tools/benchmark-windows.sh             # run both, then merge
#   Tools/benchmark-windows.sh --merge     # only re-merge the last run's logs
#
# Each run's header states what it ran with (job workers, Burst), so the log shows the configuration.
set -uo pipefail

ROOT="$(git rev-parse --show-toplevel)"
EXE="$ROOT/Builds/Windows/Bach-ata.exe"
LOGS="$ROOT/Logs/benchmark"
[ -f "$EXE" ] || { echo "No Windows build at $EXE" >&2; exit 1; }
mkdir -p "$LOGS"

run()
{
    local name=$1
    shift
    echo "running $name..." >&2
    rm -f "$LOGS/$name.log"
    timeout 600 "$EXE" -benchmark -screen-fullscreen 0 "$@" -logFile "$(cygpath -w "$LOGS/$name.log")" >/dev/null 2>&1
}

if [ "${1:-}" != "--merge" ]; then
    run classic -classic
    run ecs
fi

PYTHONIOENCODING=utf-8 python - "$LOGS" <<'EOF'
import re, sys, pathlib

logs = pathlib.Path(sys.argv[1])
runs = [("classic", "Classic GameObjects"), ("ecs", "ECS + Burst + jobs")]
row = re.compile(r"^\| ×(\d+) \| ([\d,]+) \| ([\d.]+) ms \|")
levels, results = [], {}
for key, _ in runs:
    text = (logs / f"{key}.log").read_text(encoding="utf-8", errors="replace") if (logs / f"{key}.log").exists() else ""
    header = re.search(r"^\*\*(.+)\*\*$", text, re.M)
    print(f"- {key}: {header.group(1) if header else 'NO RESULT'}")
    for line in text.splitlines():
        m = row.match(line)
        if m:
            level = int(m.group(1))
            results[(key, level)] = (m.group(2), m.group(3))
            if level not in levels:
                levels.append(level)

print("\n| Stress | Objects | " + " | ".join(title for _, title in runs) + " |")
print("|---|---|" + "---|" * len(runs))
for level in sorted(levels):
    objects = next((results[(k, level)][0] for k, _ in runs[::-1] if (k, level) in results), "?")
    cells = [results[(k, level)][1] + " ms" if (k, level) in results else "gave up" for k, _ in runs]
    print(f"| ×{level} | {objects} | " + " | ".join(cells) + " |")
EOF
