# tally

Counts the chests you open in Fortnite, using the game's own replay files, and keeps a running total for the Pirate Shop Token hunt.

It also reminds you, gently and often, that the odds are 1 in 137,500 per chest. You asked for this.

Fortnite only keeps a limited number of replays and deletes the oldest. Tally saves each match's count to a ledger, so your total survives after the replay is gone. Your dignity is not covered.

Built on [FortniteReplayDecompressor](https://github.com/Shiqan/FortniteReplayDecompressor) (`FortniteReplayReader` 3.2.0 on NuGet).

## Setup (Windows)

1. In Fortnite: **Settings > Game > Replays > Record Replays: On** for Battle Royale.
2. Download `tally-win-x64.zip` from [Releases](https://github.com/Quezka/tally/releases) and unzip it. It contains two self-contained exes, so you don't need to install .NET:
   - `TallyGui.exe`: the app with buttons, for people who like buttons.
   - `tally.exe`: the command line, for people who like to feel productive while losing.

## The app

Open `TallyGui.exe`. It scans your replay folder when it starts.

- **Watch while I play** rescans every 20 seconds and picks up each match after it ends.
- The top row shows your chests, your team's chests, matches, and the chance you'd have found a token by now.
- The bar shows how far you are from a coin flip, which is about 95,000 chests. Bring snacks.
- Tabs show every match (each with a verdict on your performance), the top chest openers, chest types, an odds calculator, and a log.

## The command line

```
tally scan            # parse new replays, then print totals
tally watch           # leave running while you play
tally stats           # totals since 2026-11-01
tally show <file> --paths   # one match as JSON, plus every chest-like class path
tally odds 6000 --boost 1.5 # do the math, feel the pain
```

Replays are read from `%LOCALAPPDATA%\FortniteGame\Saved\Demos`. Override with `--dir`, the Browse button, or `TALLY_DEMOS`.
The ledger is stored at `%USERPROFILE%\.tally\ledger.json`, shared by the app and the command line. Override with `TALLY_LEDGER`.

## How it counts

- A chest counts when its `bAlreadySearched` flag flips to true while it is in the replay.
- A chest that was already open when it first came into view is ignored. Looking at other people's opened chests doesn't count, no matter how hard you look.
- The opener is the player whose pawn started a search (`bStartedInteractSearch`) within 4 seconds before the chest flipped. If nobody qualifies, or more than one player does, the chest is marked *unattributed*.
- "You" is the replay owner, which the parser detects.
- Your team is everyone with the same `TeamIndex` as you, who are presumably also wondering why you're opening every ammo box.
- A chest counts as **broken** when its `bDestroyed` flag flips to true while it is in the replay. The replay doesn't record who broke it, so a break goes to whoever opened that chest in the 30 seconds before. A chest broken without being opened first is assumed to be yours, and counts toward your chests and your odds (a broken chest can drop the token). If other players smash chests near you, this overcounts.
- Classes containing `Chest` count as chests; ammo boxes don't. Every container type that was seen is listed under `ClassSeen`.

## Known limits

- CI tests it on a Chapter 5 Season 5 sample replay: 34 chests found, all attributed. It hasn't been checked against a replay from the current season yet.
- Only chests near the recording player are in the replay, so teammates far away are undercounted.
- The attribution window is a heuristic. Check `unattributed`. If it's high, compare one match by hand with `show`.
- If this season's chests use a class path outside `/Game/Building/ActorBlueprints/Containers/`, run `show <file> --paths` to find it and try `--wide`.
- Broken-chest counting hasn't been tested on a real replay yet. If "broken" stays at 0 after you've smashed chests, the game probably doesn't send `bDestroyed` for chests, and `show <file>` will show `DestroyedFlags: 0` under `Diag`.
- The quips are random and are not legal, financial, or emotional advice.

## Build it yourself

Install the .NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`), then:

```
dotnet publish src/Tally.Cli -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
dotnet publish src/Tally.Gui -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

The core library's assembly name has to contain `ReplayReader`, because the parser only loads export definitions from assemblies with that in their name.
