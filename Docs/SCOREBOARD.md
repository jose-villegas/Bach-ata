# Bach-ata menus, scores and Google Play setup

The current release configuration uses local scores. The [leaderboard settings](../Assets/Settings/LeaderboardSettings.asset)
have empty board IDs. The editor and builds with checks can show sample players so the online
tabs can be tested before Google Play Games is configured.

## The screens

```text
 Start                      Result (game over / victory)
 ┌──────────────────────┐   ┌──────────────────────┐
 │ ┌──────────────────┐ │   │ ┌──────────────────┐ │
 │ │     Bach-ata     │ │   │ │    GAME OVER     │ │
 │ └──────────────────┘ │   │ │  rounds · score  │ │
 │                    ⚙ │   │ └──────────────────┘ │
 │ ┌──────────────────┐ │   │ ┌──────────────────┐ │
 │ │ WORLD  │  🇪🇸 ES │ │   │ │ WORLD  │  🇪🇸 ES │ │
 │ │ 1  128 400   R14 │ │   │ │ 1  128 400   R14 │ │
 │ │ 2   96 200   R11 │ │   │ │ 2 ▸ 97 000   R11 │ │  ◂ the run just played, marked
 │ │ …  (top five)    │ │   │ │ …                │ │
 │ │        ▾ MORE    │ │   │ │        ▾ MORE    │ │
 │ └──────────────────┘ │   │ └──────────────────┘ │
 │ ┌──────────────────┐ │   │ ┌──────────────────┐ │
 │ │      START       │ │   │ │    PLAY AGAIN    │ │
 │ └──────────────────┘ │   │ └──────────────────┘ │
 └──────────────────────┘   └──────────────────────┘
```

- **Title panel**: the winged [Bach-ata logo](../Tools/art/Bach-ata.svg) powers on with the
  menu's dither. `UITitleCharge` sends a pulse through the letters and out along the wings.
  The result screen restores the framed GAME OVER or VICTORY heading and run details.
- **Scoreboard panel** in the middle: with an online board, two tabs, the world's and the player's
  country's (its flag and code), opening on the world's; without one, no tabs, and the panel lists
  the runs saved on the device. Each shows its top five. **MORE** expands the panel over the screen
  into a scrolling list with more rows (and, for the saved runs, the kills, time and date of each);
  **LESS** folds it back. Each switch collapses the panel to a line, as the screens open and close,
  and opens it again at its new size.
- **A big button** at the bottom: START, or PLAY AGAIN / CONTINUE after a round, with QUIT TO MENU
  under it, back to the start menu.
- **Options** (the cog, at the right end of the HUD's top bar, on every screen): a pop-up with
  the music and effects volumes and the language over the screen, which dims behind it with an ordered dither (a
  Bayer pattern of fully dark and clear pixels) instead of a blended fade, in keeping with the neon
  look. During a round the pop-up is the pause: PAUSED, the volumes, RESUME and QUIT TO MENU,
  which leaves the run unrecorded and goes back to the start menu. Escape opens and closes it.

## Platforms

| | The board | Keyboard hints |
|---|---|---|
| Android | WORLD and country tabs once Play Games is set up; until then the saved runs | hidden |
| Web, Windows | the saved runs, no tabs (Play Games is Android only) | shown |

The hints are the keyboard prompts on screen ("or press Enter"); a phone has no keyboard, so a
touch build leaves them out. The keys still work wherever there is a keyboard.

## Scores

- **Save locations**: the Windows player uses `HKCU\Software\DefaultCompany\Bach-ata`.
  Android uses the app's own storage under `com.DefaultCompany.BachAta`. Both start with
  fresh preferences. Scores, wins and options from the earlier game stay in its own storage.
  WebGL uses the browser's IndexedDB.
- **Local**: the existing `HighScores` (JSON in PlayerPrefs), kept to the top 20 so the expanded
  list has more to show; the folded panel shows the top five. Earlier scores win ties, including
  after a reload. Each entry keeps the run's kills,
  its length and the date it ended; entries saved before have none of them, and their details
  line leaves each out.
- **World and country**: ranked by score, larger better, the same number as the local board.
  Scores go to the world's board and, when the phone's country has one, to the country's, as in
  BalloonParty: the country from the SIM, else the network, else the locale; a country board per
  listed country, since Play Games can't split one board. A score that can't be sent (offline,
  signed out) is kept and sent at the next sign-in, or as the next run starts. Builds with checks send to a test board, and
  the bots never send.
- **The seam**: `ILeaderboardService` (signed in, sign in, submit, load a page), with Play Games on
  an Android device whose board has an id, and a service that does nothing everywhere else. So an
  Android build made before the owner's setup never starts Play Games, and the tabs stay hidden.
- **Shared with BalloonParty**: the leaderboard code is the package `com.sharedkit.leaderboards`
  from the public repo `jose-villegas/unity-shared` (MIT), pinned to a release tag in
  `Packages/manifest.json` (its README describes it). It holds the panel's logic too
  (`LeaderboardBrowser`: which board and span are shown, loading, the player's row pinned, a late
  answer dropped). Bach-ata's own part is `LeaderboardSetup` (the test or live board, the
  stand-in's made-up page and the PlayerPrefs key) and `Scoreboard`, which writes what the browser
  shows in the panel, in the player's language.
- **Play Games** is the Play Games plugin for Unity v2, the package `com.google.play.games` from
  the same repo, as in BalloonParty, its post-build hook logging a warning where the plugin opened
  a dialog that held every Android build. Its settings stay in the project
  (`Assets/GooglePlayGames/Resources/PlayGamesSettings.asset`, the Android library
  `Assets/Plugins/Android/GooglePlayGamesManifest.androidlib`). Its Android libraries come through
  Unity's External Dependency Manager, which resolves them on its own (no prompt) into the build's
  custom main gradle template.

## The Google Play build

`bachata_build_android` produces a debug-signed ARM64 APK at `Builds/Android/Bach-ata.apk`.
The planned Play Console upload requires a signed Android App Bundle (`.aab`) for internal testing.
Choose the permanent package name before the first upload. The current development ID is
`com.DefaultCompany.BachAta`; Play locks the ID on first upload.

## What the owner does

1. Pick the package name, and make an upload keystore (its passwords are the owner's alone).
2. In the Play Console: create the app, set up Play Games Services and link it, create the OAuth
   credentials with the SHA-1 of the upload key and of Play App Signing's key.
3. Create the live and test leaderboards (numeric, larger is better), put their ids in
   `Assets/Settings/LeaderboardSettings.asset`, then make the country boards with
   the leaderboards package's `Tools~/create_country_boards.py` (`--asset
   Assets/Settings/LeaderboardSettings.asset`), which copies the live board and writes their ids
   into the same asset.
4. Run the Play Games plugin's Android setup (Window > Google Play Games > Setup > Android setup)
   with the resources the console gives, and publish the game services configuration with the
   testers listed.

Once the package name and keystore are ready, add a signed `.aab` build command for the internal test track.
