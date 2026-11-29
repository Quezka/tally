# tally

Counts the chests you open in Fortnite, using the game's own replay files, and keeps a running total for the Pirate Shop Token hunt.

Fortnite only keeps a limited number of replays and deletes the oldest. Tally saves each match's count to a ledger, so your total survives after the replay is gone.

Built on [FortniteReplayDecompressor](https://github.com/Shiqan/FortniteReplayDecompressor) (`FortniteReplayReader` 3.2.0 on NuGet).

## Setup (Windows)

1. In Fortnite: **Settings > Game > Replays > Record Replays: On** for Battle Royale.
2. Download `tally-win-x64.zip` from [Releases](https://github.com/Quezka/tally/releases) and unzip it. It's a single self-contained exe, so you don't need to install .NET.

To build it yourself instead, install the .NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`) and run:

   ```
   dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
   ```

   This produces `publish\Tally.ReplayReader.exe`. You can rename the file. The assembly name has to contain `ReplayReader`, because the parser only loads export definitions from assemblies with that in their name.

## Use

```
Tally.ReplayReader scan            # parse new replays, then print totals
Tally.ReplayReader watch           # leave running while you play; adds each match when it ends
Tally.ReplayReader stats           # totals since 2026-11-01
Tally.ReplayReader show <file> --paths   # one match as JSON, plus every chest-like class path
Tally.ReplayReader odds 6000 --boost 1.5
```

Replays are read from `%LOCALAPPDATA%\FortniteGame\Saved\Demos`. Override with `--dir` or `TALLY_DEMOS`.
The ledger is stored at `%USERPROFILE%\.tally\ledger.json`. Override with `TALLY_LEDGER`.

## How it counts

- A chest counts when its `bAlreadySearched` flag flips to true while it is in the replay.
- A chest that was already open when it first came into view is ignored.
- The opener is the player whose pawn started a search (`bStartedInteractSearch`) within 4 seconds before the chest flipped. If nobody qualifies, or more than one player does, the chest is marked *unattributed*.
- "You" is the replay owner, which the parser detects.
- Your team is everyone with the same `TeamIndex` as you.
- Classes containing `Chest` count as chests; ammo boxes don't. Every container type that was seen is listed under `ClassSeen`.

## Known limits

- CI tests it on a Chapter 5 Season 5 sample replay: 34 chests found, all attributed. It hasn't been checked against a replay from the current season yet.
- Only chests near the recording player are in the replay, so teammates far away are undercounted.
- The attribution window is a heuristic and hasn't been tuned against real matches yet. Check `unattributed`. If it's high, compare one match by hand with `show`.
- If this season's chests use a class path outside `/Game/Building/ActorBlueprints/Containers/`, run `show <file> --paths` to find it and try `--wide`.
