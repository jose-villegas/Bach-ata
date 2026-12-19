"""Bot runs on one Android device, several copies of the game side by side, each copy its own bot.

    python Tools/bots/device_bots.py build 6                    # six APKs into Builds/Android (the Editor on Android, out of Play mode)
    python Tools/bots/device_bots.py install SERIAL 6           # install them on the device
    python Tools/bots/device_bots.py run SERIAL 6 expert,average --runs 20 --minutes 30
    python Tools/bots/device_bots.py pull SERIAL 6 Logs/bots/<stamp>   # pull the reports so far
    python Tools/bots/device_bots.py tile SERIAL 6               # lay the running copies out again (after a rotation)
    python Tools/bots/summary.py Logs/bots/<stamp>              # the distributions

Copy n is the app com.lunardeploy.bot.n<n>; the skills are dealt out to the copies in turn, so with
"expert,average" and six copies three play each. A copy plays its runs one after another, each from
level 1, writes one JSON line per run (see Assets/Source/Runtime/Bots/BotReport.cs) and quits when
done. `run` places each copy's window in a grid on the screen (am task resize: a covered window
stops drawing), pulls every copy's reports every few minutes and once all have quit, into
Logs/bots/<stamp>/. The device must be unlocked, awake and plugged in. adb is the one Unity ships
with, unless ADB is set.
"""
import argparse
import datetime
import glob
import math
import os
import re
import subprocess
import sys
import time

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
PACKAGE = "com.lunardeploy.bot.n{}"
APK = os.path.join(REPO, "Builds", "Android", "bot-n{}.apk")
PULL_EVERY = 300


def find_adb():
    if os.environ.get("ADB"):
        return os.environ["ADB"]
    hub = glob.glob(r"C:\Program Files\Unity\Hub\Editor\*\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe")
    return sorted(hub)[-1] if hub else "adb"


ADB = find_adb()


def adb(serial, *args, timeout=120):
    """stdout, or None when the device can't be reached (after one reconnect)."""
    for attempt in range(2):
        try:
            done = subprocess.run([ADB, "-s", serial, *args], capture_output=True, text=True, timeout=timeout)
            if done.returncode == 0:
                return done.stdout.strip()
            if "not found" not in done.stderr and "offline" not in done.stderr:
                return None
        except subprocess.TimeoutExpired:
            pass
        if ":" in serial:
            subprocess.run([ADB, "connect", serial], capture_output=True, text=True, timeout=30)
        time.sleep(3)
    return None


def build(copies):
    """Every copy in one detached Editor job (BotBuildSetup), so the CLI never times out on a build."""
    env = dict(os.environ, UNITY_PROJECT_PATH=REPO.replace("\\", "/"))
    unity = dict(capture_output=True, text=True, env=env, shell=os.name == "nt")
    queued = subprocess.run(["unity", "command", "lunardeploy_build_android_bots", "--copies", str(copies), "--detach"], **unity)
    job = next((word for line in queued.stdout.splitlines() for word in line.split() if len(word) == 32), None)
    if not job:
        sys.exit(f"the build did not start:\n{queued.stdout}{queued.stderr}")
    print(f"building {copies} copies, job {job}", flush=True)
    done = subprocess.run(["unity", "job", "wait", job, "--timeout", str(3600 * copies)], **unity)
    print(done.stdout.strip() + done.stderr.strip(), flush=True)
    missing = [n for n in range(1, copies + 1) if not os.path.exists(APK.format(n))]
    if missing:
        sys.exit(f"copies {missing} did not build")


def install(serial, copies):
    for n in range(1, copies + 1):
        print(f"n{n}: {adb(serial, 'install', '-r', APK.format(n), timeout=600)}", flush=True)


def grid(serial, copies):
    """L,T,R,B for each copy: the screen between the status bar and the taskbar, split into the grid
    that shows the game biggest. Each window also has a title bar about as tall as the status bar."""
    displays = adb(serial, "shell", "dumpsys window displays") or ""
    width, height = (int(v) for v in re.search(r"cur=(\d+)x(\d+)", displays).groups())
    insets = adb(serial, "shell", "dumpsys window | grep -E 'InsetsSource.*type=(statusBars|navigationBars)'") or ""
    top, bottom = 0, height
    for kind, frame_top, frame_bottom in re.findall(r"type=(statusBars|navigationBars) frame=\[\d+,(\d+)\]\[\d+,(\d+)\]", insets):
        if kind == "statusBars":
            top = max(top, int(frame_bottom))
        else:
            bottom = min(bottom, int(frame_top))
    caption = max(top, 100)
    best = None
    for cols in range(1, copies + 1):
        rows = math.ceil(copies / cols)
        cell_w, cell_h = width // cols, (bottom - top) // rows
        fit = min(cell_w / 9, (cell_h - caption) / 16)
        if best is None or fit > best[0]:
            best = (fit, cols, cell_w, cell_h)
    _, cols, cell_w, cell_h = best
    return [f"{(i % cols) * cell_w},{top + (i // cols) * cell_h},{(i % cols + 1) * cell_w},{top + (i // cols + 1) * cell_h}"
            for i in range(copies)]


def tile(serial, copies):
    """Places the copies already running, as run does after launching them."""
    for n, bounds in enumerate(grid(serial, copies), start=1):
        print(f"n{n}: {bounds} {'placed' if place(serial, PACKAGE.format(n), bounds) else 'not running'}", flush=True)


def place(serial, package, bounds):
    for attempt in range(6):
        time.sleep(4)
        for line in (adb(serial, "shell", "am", "stack", "list") or "").splitlines():
            line = line.strip()
            if line.startswith("taskId=") and f" {package}/" in line:
                task = line.split("=", 1)[1].split(":", 1)[0]
                adb(serial, "shell", "am", "task", "resize", task, *bounds.split(","))
                return True
    print(f"{package}: no window found to place", flush=True)
    return False


def pull(serial, copies, out_dir):
    os.makedirs(out_dir, exist_ok=True)
    env = dict(os.environ, MSYS_NO_PATHCONV="1")
    for n in range(1, copies + 1):
        remote = f"/sdcard/Android/data/{PACKAGE.format(n)}/files/bots"
        listing = adb(serial, "shell", f"ls {remote} 2>/dev/null") or ""
        for name in listing.split():
            subprocess.run([ADB, "-s", serial, "pull", f"{remote}/{name}", os.path.join(out_dir, name)],
                           capture_output=True, text=True, timeout=180, env=env)


def running(serial, package):
    return bool(adb(serial, "shell", f"pidof {package}"))


def run(serial, copies, skills, runs, minutes):
    stamp = datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
    out_dir = os.path.join(REPO, "Logs", "bots", stamp)
    os.makedirs(out_dir)
    bounds = grid(serial, copies)
    for n in range(1, copies + 1):
        package = PACKAGE.format(n)
        skill = skills[(n - 1) % len(skills)]
        activity = []
        for attempt in range(6):
            activity = (adb(serial, "shell", "cmd", "package", "resolve-activity", "--brief", package) or "").splitlines()
            if activity and "/" in activity[-1]:
                break
            time.sleep(5)
        if not activity or "/" not in activity[-1]:
            sys.exit(f"{package} is not installed")
        adb(serial, "shell", "am", "force-stop", package)
        adb(serial, "shell", "rm", "-rf", f"/sdcard/Android/data/{package}/files/bots")
        spec = f"skill={skill} runs={runs} minutes={minutes:g} tag=n{n}-{skill}"
        adb(serial, "shell", f"am start --windowingMode 5 -n {activity[-1].strip()} -e bot '{spec}'")
        place(serial, package, bounds[n - 1])
        print(f"n{n}: {spec}", flush=True)
    print(f"reports go to {out_dir}", flush=True)
    last_pull = time.time()
    while any(running(serial, PACKAGE.format(n)) for n in range(1, copies + 1)):
        time.sleep(30)
        if time.time() - last_pull > PULL_EVERY:
            pull(serial, copies, out_dir)
            last_pull = time.time()
            lines = sum(sum(1 for _ in open(f, encoding="utf-8")) for f in glob.glob(os.path.join(out_dir, "*.jsonl")))
            print(f"{time.strftime('%H:%M')} {lines} runs pulled", flush=True)
    pull(serial, copies, out_dir)
    print(f"all copies done; reports in {out_dir}", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("build").add_argument("copies", type=int)
    for name in ("install", "run", "pull", "tile"):
        command = sub.add_parser(name)
        command.add_argument("serial")
        command.add_argument("copies", type=int)
        if name == "run":
            command.add_argument("skills", help="comma-separated, dealt out to the copies in turn: expert,average")
            command.add_argument("--runs", type=int, default=20)
            command.add_argument("--minutes", type=float, default=30)
        if name == "pull":
            command.add_argument("out_dir")
    args = parser.parse_args()
    if args.command == "build":
        build(args.copies)
    elif args.command == "install":
        install(args.serial, args.copies)
    elif args.command == "tile":
        tile(args.serial, args.copies)
    elif args.command == "run":
        run(args.serial, args.copies, args.skills.split(","), args.runs, args.minutes)
    else:
        pull(args.serial, args.copies, args.out_dir)


if __name__ == "__main__":
    main()
