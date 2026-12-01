using System.Globalization;
using System.Text.Json;
using Tally;

// quip: cli for user who think terminal make token drop faster; no

string? Flag(List<string> a, string name, string? def = null)
{
    var i = a.IndexOf(name);
    if (i < 0 || i + 1 >= a.Count) return def;
    var v = a[i + 1];
    a.RemoveRange(i, 2);
    return v;
}

bool Bool(List<string> a, string name) => a.Remove(name);

void PrintScanEvent(ScanEvent e, string file, MatchSummary? s, string? err)
{
    switch (e)
    {
        case ScanEvent.Parsing: Console.Write($"parsing {file} ... "); break;
        case ScanEvent.Parsed:
            Console.WriteLine($"{s!.ChestsTotal} chests (you: {s.ChestsOwner}, unattributed: {s.Unattributed}), broken: {s.ChestsBroken} (you: {s.ChestsBrokenOwner})");
            Console.WriteLine($"  > {Quips.ForMatch(s)}");
            break;
        case ScanEvent.Failed:
            Console.WriteLine($"FAILED ({err})");
            Console.WriteLine($"  > {Quips.Failed()}");
            break;
    }
}

void PrintStats(string since, string? until, bool asJson)
{
    var r = LedgerStore.Stats(since, until);
    if (asJson)
    {
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            since, until, matches = r.Matches, failedReplays = r.FailedReplays,
            myChests = r.MyChests, teamChests = r.TeamChests, allChests = r.AllChests, unattributed = r.Unattributed,
            myBroken = r.MyBroken, myBrokenUnopened = r.MyBrokenUnopened, allBroken = r.AllBroken, brokenUnopened = r.BrokenUnopened,
            pMine = r.PMine, pTeam = r.PTeam, perPlayer = r.PerPlayer, perClass = r.PerClass,
        }, LedgerStore.Json));
        return;
    }

    if (r.Matches == 0)
    {
        Console.WriteLine($"No matches parsed since {since}.");
        Console.WriteLine($"> {Quips.Empty()}");
        return;
    }

    Console.WriteLine($"Matches: {r.Matches}{(r.FailedReplays > 0 ? $"  (failed: {r.FailedReplays}, run 'tally failed')" : "")}  since {since}");
    Console.WriteLine($"Your chests:            {r.MyChests}   ({(double)r.MyChests / r.Matches:0.0}/match)");
    Console.WriteLine($"Your team's chests:     {r.TeamChests}   (includes yours)");
    Console.WriteLine($"All chests in replays:  {r.AllChests}   (unattributed: {r.Unattributed})");
    Console.WriteLine($"Chests you broke:       {r.MyBroken}   ({r.MyBrokenUnopened} without opening, counted in your chests; all broken: {r.AllBroken})");
    Console.WriteLine();
    Console.WriteLine($"Chance you'd have >=1 token by now (1 in {LedgerStore.BaseOdds:N0}):  {LedgerStore.Pct(r.PMine)}");
    Console.WriteLine($"Counting your team's chests:                          {LedgerStore.Pct(r.PTeam)}");
    if (r.Unattributed > 0)
        Console.WriteLine($"Upper bound if all unattributed were yours:           {LedgerStore.Pct(r.PUpperBound)}");
    if (r.PerClass.Count > 0)
    {
        Console.WriteLine("\nChest types:");
        foreach (var (cls, c) in r.PerClass.OrderByDescending(kv => kv.Value)) Console.WriteLine($"  {c,6}  {cls}");
    }
    Console.WriteLine();
    Console.WriteLine($"> {Quips.ForChance(r.PMine, r.MyChests)}");
    var u = Quips.Unattributed(r.Unattributed);
    if (u.Length > 0) Console.WriteLine($"> {u}");
}

void PrintOdds(double n, double boost)
{
    var o = LedgerStore.BaseOdds / boost;
    Console.WriteLine($"Odds per chest: 1 in {o:N0}");
    Console.WriteLine($"Chance of >=1 token in {n:N0} chests: {LedgerStore.Pct(LedgerStore.PAtLeastOne(n, o))}");
    foreach (var target in new[] { 0.5, 0.9 })
        Console.WriteLine($"Chests for {target * 100}% chance: {LedgerStore.ChestsFor(target, o):N0}");
    Console.WriteLine($"> {Quips.ForOdds(LedgerStore.ChestsFor(0.5, o))}");
}

var usage = $"""
tally - count chests opened in Fortnite replays
(and gently remind you how unlikely that token is)

Usage:
  tally scan  [--dir <Demos folder>] [--force] [--wide]   parse new replays into the ledger
  tally watch [--dir <Demos folder>] [--wide]             keep scanning; picks up each match after it ends
  tally stats [--since YYYY-MM-DD] [--until YYYY-MM-DD] [--json]
  tally show  <file.replay> [--wide] [--paths]            parse one replay, print JSON (ledger untouched)
  tally failed                                            list replays that failed to parse
  tally odds  <chests> [--boost 1.5]                      token odds for a chest count

--wide   also look for chests outside /Containers/ (slower, experimental)
--paths  list every chest-like class path in the replay (to spot new chest types)

Replay folder: {LedgerStore.DefaultDemos}
Ledger:        {LedgerStore.LedgerPath}
Season window: {LedgerStore.SeasonStart} to {LedgerStore.SeasonEnd}

Prefer buttons? Run TallyGui.exe. We won't judge. Much.
""";

var argv = args.ToList();
var cmd = argv.Count > 0 ? argv[0] : "";
if (argv.Count > 0) argv.RemoveAt(0);

try
{
    switch (cmd)
    {
        case "scan":
        {
            var dir = Flag(argv, "--dir", LedgerStore.DefaultDemos)!;
            var n = LedgerStore.Scan(dir, Bool(argv, "--force"), Bool(argv, "--wide"), PrintScanEvent);
            Console.WriteLine($"{n} new replay(s) parsed.\n");
            PrintStats(LedgerStore.SeasonStart, null, false);
            break;
        }
        case "watch":
        {
            var dir = Flag(argv, "--dir", LedgerStore.DefaultDemos)!;
            var wide = Bool(argv, "--wide");
            Console.WriteLine($"Watching {dir}  (Ctrl+C to stop)");
            Console.WriteLine($"> {Quips.Watching()}");
            while (true)
            {
                if (LedgerStore.Scan(dir, false, wide, PrintScanEvent) > 0)
                {
                    Console.WriteLine();
                    PrintStats(LedgerStore.SeasonStart, null, false);
                    Console.WriteLine();
                }
                Thread.Sleep(TimeSpan.FromSeconds(20));
            }
        }
        case "stats":
            PrintStats(Flag(argv, "--since", LedgerStore.SeasonStart)!, Flag(argv, "--until"), Bool(argv, "--json"));
            break;
        case "show":
        {
            var wide = Bool(argv, "--wide");
            var paths = Bool(argv, "--paths");
            if (argv.Count == 0) { Console.WriteLine(usage); return 2; }
            Console.WriteLine(JsonSerializer.Serialize(ChestReader.Parse(argv[0], wide, paths), LedgerStore.Json));
            break;
        }
        case "failed":
            foreach (var e in LedgerStore.Failed()) Console.WriteLine($"{e.File}: {e.Error}");
            break;
        case "odds":
        {
            var boost = double.Parse(Flag(argv, "--boost", "1")!, CultureInfo.InvariantCulture);
            var chests = argv.Count > 0 ? double.Parse(argv[0], CultureInfo.InvariantCulture) : 0;
            PrintOdds(chests, boost <= 0 ? 1 : boost);
            break;
        }
        default:
            Console.WriteLine(usage);
            break;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
return 0;
