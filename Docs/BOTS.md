# Bots

Two bots play the game unattended, so balance changes can be judged by how far runs get rather than
by feel. The **expert** reacts in 0.15 s, sees threats 6 units away, plans 0.8 s ahead and steers
cleanly. The **average** bot reacts in 0.3 s, sees 3.5 units, plans 0.4 s ahead, gives threats a
narrower berth, steers loosely with some drift, and has a half-second lapse of attention about
every 10 seconds. Neither is a real
person: compare runs of the same bot across tunings, not a bot against a player.

The code is in `Assets/Source/Runtime/Bots/`; the device tools are in `Tools/bots/`.

## How a bot plays

```mermaid
flowchart LR
    World["Bullets and enemies, this frame"] --> Sight["BotSight: the field as it was one reaction time ago, carried on along each one's velocity"]
    Sight --> Pilot["BotPilot: goal, a planned move, wobble, lapses"]
    Pickups["Pickups in reach"] --> Pilot
    Pilot --> Input["PlayerInput: fire, drag target"]
```

- **It always fires** and drives the ship by a drag target, as a finger would.
- **It sees late.** Every frame it takes a glimpse of the bullets and enemies; it acts on the
  glimpse from one reaction time ago, each threat moved on along its velocity, as people carry
  straight motion forward. A bullet fired, or a turn, reaches it only after its reaction time.
- **It goes for a pickup** in reach (power counting as closer), else holds near the bottom of the
  field under the lowest enemy ahead.
- **It plans a move** every frame. It tries holding still and a dash in each of sixteen directions
  (short, longer, or for the whole plan), plays every bullet and enemy within its sight forward
  along its path, and scores each move: a hit costs most, then coming closer than its berth (the
  closer and the sooner, the worse), then ending far from its goal or hemmed in by an edge. The
  cheapest move's end is its drag target. The hitboxes are the game's own, and the ship flies at
  its own speed, so the bot knows what it can reach.
- **Its hand follows** that move at the skill's sharpness, so a loose hand turns late; the average
  bot adds drift it doesn't mean and the occasional lapse, when it carries on as it was.

The skills are `BotSkill.Expert` and `BotSkill.Average`.

## A bot's runs

A build launched with a bot skips the start menu and plays run after run, each from level 1
whatever the device has won before, continuing after every victory until the game is over or the
run's game-time cap is reached. The high-score board is left alone. On Android the bot is the
launch intent's `bot` extra; on a desktop build, the argument after `-bot`:

```
adb shell am start -n <app id>/<activity> -e bot "skill=expert runs=20 minutes=30 tag=n1"
"Lunar Deploy.exe" -bot "skill=average runs=5"
```

| Key | Meaning | Default |
|---|---|---|
| `skill` | `expert` or `average` | required |
| `runs` | runs to play, then quit; 0 plays until stopped | 0 |
| `minutes` | a run's game-time cap; 0 for none | 30 |
| `tag` | the report's file name | the skill |

Each run ends as one JSON line in `bots/<tag>.jsonl` under the app's persistent data path (on
Android, `/sdcard/Android/data/<app id>/files/bots/`): the skill, the device, the outcome
(`gameover`, `timeout`, or `stopped` when the app closed mid-run), the time, score, kills, rounds,
hits taken, lives lost, peak weapon level, every level with its outcome, time and losses, and
every death with an estimate of what was nearest the ship (`bullet`, `worm`, `ram` or `unknown`)
and how crowded it was. The bot checks the death position after the simulation step, so the
projectile that hit the ship may already be gone. Hits count damage to the ship, excluding shields.

## Many runs on the Legion tablet

The tablet shows apps in freeform windows, so several copies of the game play at once. Each copy
is its own app (`com.lunardeploy.bot.n1`, `.n2`, ...), built to keep playing while another window
has the focus. The tablet must be unlocked, awake and plugged in.

```
unity command switch_build_target --target Android --confirm true
python Tools/bots/device_bots.py build 6
python Tools/bots/device_bots.py install <serial> 6
python Tools/bots/device_bots.py run <serial> 6 expert,average --runs 20 --minutes 30
python Tools/bots/summary.py Logs/bots/<stamp>
```

`build` runs `lunardeploy_build_android_bots` (`Editor/Setup/BotBuildSetup`) as one detached Editor job; it
changes the app id and the settings a copy needs over the game's own, and puts every one back after
the builds. `run` deals the skills out
to the copies in turn, places their windows in a grid, pulls the reports every five minutes and
once every copy has quit. `summary` prints, per skill, how far runs get, where they end, each
level's time to clear and its losses, as a median with its spread.
