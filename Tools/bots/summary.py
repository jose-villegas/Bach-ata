"""The distributions behind a folder of bot reports (one JSON line per run, see BotReport.cs).

    python Tools/bots/summary.py Logs/bots/<stamp> [more folders or .jsonl files] [--markdown out.md]

Per skill: how far runs get (levels cleared: median and spread), the level where runs end and how
many reach each level, each level's time to clear (median and spread over the runs that cleared
it), the lives lost per level, and what was nearest the ship at each death. Runs stopped before
their end (the app closed) are left out; runs that hit their time cap count as reaching it.
"""
import argparse
import collections
import glob
import json
import os
import statistics
import sys


def load(paths):
    runs = []
    for path in paths:
        files = glob.glob(os.path.join(path, "*.jsonl")) if os.path.isdir(path) else [path]
        for name in files:
            with open(name, encoding="utf-8") as lines:
                runs += [json.loads(line) for line in lines if line.strip()]
    return [run for run in runs if run.get("outcome") != "stopped"]


def spread(values):
    """median [p25-p75] min-max"""
    if not values:
        return "-"
    values = sorted(values)
    if len(values) == 1:
        return f"{values[0]:g}"
    q = statistics.quantiles(values, n=4, method="inclusive")
    return f"{statistics.median(values):g} [{q[0]:g}-{q[2]:g}] {values[0]:g}-{values[-1]:g}"


def report(skill, runs):
    out = [f"## {skill}: {len(runs)} runs", ""]
    outcomes = collections.Counter(run["outcome"] for run in runs)
    out.append("Outcomes: " + ", ".join(f"{name} {count}" for name, count in outcomes.most_common()))
    out.append(f"Levels cleared: {spread([run['levelsCleared'] for run in runs])}")
    out.append(f"Minutes played: {spread([round(run['seconds'] / 60, 1) for run in runs])}")
    out.append(f"Score: {spread([run['score'] for run in runs])}")
    out.append("")
    deepest = max(len(run["levels"]) for run in runs)
    out.append("| Level | Reached | Ended here | Seconds to clear | Lives lost there (per run reaching it) |")
    out.append("|---|---|---|---|---|")
    for level in range(1, deepest + 1):
        reached = [run for run in runs if len(run["levels"]) >= level]
        records = [run["levels"][level - 1] for run in reached]
        ended = sum(1 for record in records if record["outcome"] != "cleared")
        cleared = [round(record["seconds"]) for record in records if record["outcome"] == "cleared"]
        lives = sum(record["livesLost"] for record in records) / len(records)
        out.append(f"| {level} | {len(reached)} | {ended} | {spread(cleared)} | {lives:.2f} |")
    deaths = collections.Counter(death["cause"] for run in runs for death in run["deaths"])
    out.append("")
    out.append("Deaths by nearest threat: " + (", ".join(f"{cause} {count}" for cause, count in deaths.most_common()) or "none"))
    return "\n".join(out)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("paths", nargs="+")
    parser.add_argument("--markdown")
    args = parser.parse_args()
    runs = load(args.paths)
    if not runs:
        sys.exit("no finished runs found")
    by_skill = collections.defaultdict(list)
    for run in runs:
        by_skill[run["skill"]].append(run)
    text = "\n\n".join(report(skill, by_skill[skill]) for skill in sorted(by_skill)) + "\n"
    print(text)
    if args.markdown:
        with open(args.markdown, "w", encoding="utf-8", newline="\n") as out:
            out.write(text)


if __name__ == "__main__":
    main()
