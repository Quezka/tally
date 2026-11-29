using System.Text.Json;
using System.Text.Json.Serialization;
using Tally;

// ledger keep count after fortnite rm old replay <- game cap # stored replay
const double BaseOdds = 137_500; // epic: 1 in 137,500 per chest
const string SeasonStart = "2026-11-01";
const string SeasonEnd = "2026-12-05";

var json = new JsonSerializerOptions { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
var ledgerPath = Environment.GetEnvironmentVariable("TALLY_LEDGER")
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".tally", "ledger.json");

string DefaultDemos() =>
    Environment.GetEnvironmentVariable("TALLY_DEMOS")
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FortniteGame", "Saved", "Demos");

Ledger Load()
{
    try { return JsonSerializer.Deserialize<Ledger>(File.ReadAllText(ledgerPath), json) ?? new Ledger(); }
    catch (FileNotFoundException) { return new Ledger(); }
    catch (DirectoryNotFoundException) { return new Ledger(); }
}

void Save(Ledger l)
{
    Directory.CreateDirectory(Path.GetDirectoryName(ledgerPath)!);
    var tmp = ledgerPath + ".tmp";
    File.WriteAllText(tmp, JsonSerializer.Serialize(l, json));
    File.Move(tmp, ledgerPath, overwrite: true);
}

string? Flag(List<string> a, string name, string? def = null)
{
    var i = a.IndexOf(name);
    if (i < 0 || i + 1 >= a.Count) return def;
    var v = a[i + 1];
    a.RemoveRange(i, 2);
    return v;
}

bool Bool(List<string> a, string name) => a.Remove(name);

string Pct(double x) => (x * 100).ToString(x < 0.01 ? "0.00" : "0.0") + "%";
double PAtLeastOne(double n, double odds) => 1 - Math.Pow(1 - 1 / odds, n);

int Scan(string dir, bool force, bool wide)
{
    if (!Directory.Exists(dir))
        throw new DirectoryNotFoundException($"Replay folder not found: {dir}\nTurn on Settings > Game > Replays > Record Replays (Battle Royale), or pass --dir.");
    var ledger = Load();
    var added = 0;
    var files = new DirectoryInfo(dir).GetFiles("*.replay").OrderBy(f => f.LastWriteTimeUtc);
    foreach (var f in files)
    {
        var key = $"{f.Name}:{f.Length}";
        if (!force && ledger.Replays.ContainsKey(key)) continue;
        // replay still write during match -> skip file touch < 30 s
        if (DateTime.UtcNow - f.LastWriteTimeUtc < TimeSpan.FromSeconds(30)) continue;
        Console.Write($"parsing {f.Name} ... ");
        try
        {
            var s = ChestReader.Parse(f.FullName, wide);
            ledger.Replays[key] = new Entry { Summary = s, ParsedAt = DateTime.UtcNow };
            Console.WriteLine($"{s.ChestsTotal} chests (you: {s.ChestsOwner}, unattributed: {s.Unattributed})");
            added++;
        }
        catch (Exception ex)
        {
            ledger.Replays[key] = new Entry { File = f.Name, Error = ex.GetType().Name + ": " + ex.Message, ParsedAt = DateTime.UtcNow };
            Console.WriteLine($"FAILED ({ex.Message})");
        }
        Save(ledger);
    }
    return added;
}

void Stats(string since, string? until, bool asJson)
{
    var ledger = Load();
    var ok = ledger.Replays.Values.Where(e => e.Summary != null).Select(e => e.Summary!)
        .Where(s => s.Timestamp == null
            || (string.CompareOrdinal(s.Timestamp.Value.ToString("yyyy-MM-dd"), since) >= 0
                && (until == null || string.CompareOrdinal(s.Timestamp.Value.ToString("yyyy-MM-dd"), until) <= 0)))
        .ToList();
    var failed = ledger.Replays.Values.Count(e => e.Error != null);

    var mine = ok.Sum(s => s.ChestsOwner);
    var team = ok.Sum(s => s.ChestsOwnerTeam);
    var all = ok.Sum(s => s.ChestsTotal);
    var unattributed = ok.Sum(s => s.Unattributed);
    var perPlayer = ok.SelectMany(s => s.PerPlayer).GroupBy(kv => kv.Key).ToDictionary(g => g.Key, g => g.Sum(kv => kv.Value));
    var perClass = ok.SelectMany(s => s.Opens).GroupBy(o => o.Class).ToDictionary(g => g.Key, g => g.Count());

    if (asJson)
    {
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            since, until, matches = ok.Count, failedReplays = failed,
            myChests = mine, teamChests = team, allChests = all, unattributed,
            pMine = PAtLeastOne(mine, BaseOdds), pTeam = PAtLeastOne(team, BaseOdds),
            perPlayer, perClass,
        }, json));
        return;
    }

    Console.WriteLine($"Matches: {ok.Count}{(failed > 0 ? $"  (failed: {failed}, run 'tally failed')" : "")}  since {since}");
    Console.WriteLine($"Your chests:            {mine}   ({(ok.Count > 0 ? (double)mine / ok.Count : 0):0.0}/match)");
    Console.WriteLine($"Your team's chests:     {team}   (includes yours)");
    Console.WriteLine($"All chests in replays:  {all}   (unattributed: {unattributed})");
    Console.WriteLine();
    Console.WriteLine($"Chance you'd have >=1 token by now (1 in {BaseOdds:N0}):  {Pct(PAtLeastOne(mine, BaseOdds))}");
    Console.WriteLine($"Counting your team's chests:                          {Pct(PAtLeastOne(team, BaseOdds))}");
    if (unattributed > 0)
        Console.WriteLine($"Upper bound if all unattributed were yours:           {Pct(PAtLeastOne(mine + unattributed, BaseOdds))}");
    if (perClass.Count > 0)
    {
        Console.WriteLine("\nChest types:");
        foreach (var (cls, c) in perClass.OrderByDescending(kv => kv.Value)) Console.WriteLine($"  {c,6}  {cls}");
    }
}

void Odds(double n, double boost)
{
    var o = BaseOdds / boost;
    Console.WriteLine($"Odds per chest: 1 in {o:N0}");
    Console.WriteLine($"Chance of >=1 token in {n:N0} chests: {Pct(PAtLeastOne(n, o))}");
    foreach (var target in new[] { 0.5, 0.9 })
        Console.WriteLine($"Chests for {target * 100}% chance: {Math.Ceiling(Math.Log(1 - target) / Math.Log(1 - 1 / o)):N0}");
}

var usage = $"""
tally - count chests opened in Fortnite replays

Usage:
  tally scan  [--dir <Demos folder>] [--force] [--wide]   parse new replays into the ledger
  tally watch [--dir <Demos folder>] [--wide]             keep scanning; picks up each match after it ends
  tally stats [--since YYYY-MM-DD] [--until YYYY-MM-DD] [--json]
  tally show  <file.replay> [--wide] [--paths]            parse one replay, print JSON (ledger untouched)
  tally failed                                            list replays that failed to parse
  tally odds  <chests> [--boost 1.5]                      token odds for a chest count

--wide   also look for chests outside /Containers/ (slower, experimental)
--paths  list every chest-like class path in the replay (to spot new chest types)

Replay folder: {DefaultDemos()}
Ledger:        {ledgerPath}
Season window: {SeasonStart} to {SeasonEnd}
""";

var args_ = args.ToList();
var cmd = args_.Count > 0 ? args_[0] : "";
if (args_.Count > 0) args_.RemoveAt(0);

try
{
    switch (cmd)
    {
        case "scan":
        {
            var dir = Flag(args_, "--dir", DefaultDemos())!;
            var n = Scan(dir, Bool(args_, "--force"), Bool(args_, "--wide"));
            Console.WriteLine($"{n} new replay(s) parsed.\n");
            Stats(SeasonStart, null, false);
            break;
        }
        case "watch":
        {
            var dir = Flag(args_, "--dir", DefaultDemos())!;
            var wide = Bool(args_, "--wide");
            Console.WriteLine($"Watching {dir}  (Ctrl+C to stop)");
            while (true)
            {
                if (Scan(dir, false, wide) > 0) { Console.WriteLine(); Stats(SeasonStart, null, false); Console.WriteLine(); }
                Thread.Sleep(TimeSpan.FromSeconds(20));
            }
        }
        case "stats":
            Stats(Flag(args_, "--since", SeasonStart)!, Flag(args_, "--until"), Bool(args_, "--json"));
            break;
        case "show":
        {
            var wide = Bool(args_, "--wide");
            var paths = Bool(args_, "--paths");
            if (args_.Count == 0) { Console.WriteLine(usage); return 2; }
            Console.WriteLine(JsonSerializer.Serialize(ChestReader.Parse(args_[0], wide, paths), json));
            break;
        }
        case "failed":
            foreach (var e in Load().Replays.Values.Where(e => e.Error != null)) Console.WriteLine($"{e.File}: {e.Error}");
            break;
        case "odds":
        {
            var boost = double.Parse(Flag(args_, "--boost", "1")!, System.Globalization.CultureInfo.InvariantCulture);
            var chests = args_.Count > 0 ? double.Parse(args_[0], System.Globalization.CultureInfo.InvariantCulture) : 0;
            Odds(chests, boost <= 0 ? 1 : boost);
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

public class Ledger
{
    public Dictionary<string, Entry> Replays { get; set; } = new();
}

public class Entry
{
    public MatchSummary? Summary { get; set; }
    public string? File { get; set; }
    public string? Error { get; set; }
    public DateTime ParsedAt { get; set; }
}
