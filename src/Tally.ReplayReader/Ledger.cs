using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tally;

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

public record StatsResult(
    int Matches,
    int FailedReplays,
    int MyChests,
    int TeamChests,
    int AllChests,
    int Unattributed,
    double PMine,
    double PTeam,
    double PUpperBound,
    Dictionary<string, int> PerPlayer,
    Dictionary<string, int> PerClass,
    List<MatchSummary> MatchList,
    int MyBroken = 0,
    int AllBroken = 0,
    int BrokenUnopened = 0,
    int MyBrokenUnopened = 0);

public enum ScanEvent { Parsing, Parsed, Failed }

// ledger keep count after fortnite rm old replay <- game cap # stored replay
// quip: ledger = only thing in this hunt that remember user effort; token sure no
public static class LedgerStore
{
    public const double BaseOdds = 137_500; // epic: 1 in 137,500 per chest
    public const string SeasonStart = "2026-11-01";
    public const string SeasonEnd = "2026-12-05";

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string LedgerPath =>
        Environment.GetEnvironmentVariable("TALLY_LEDGER")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".tally", "ledger.json");

    public static string DefaultDemos =>
        Environment.GetEnvironmentVariable("TALLY_DEMOS")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FortniteGame", "Saved", "Demos");

    private static readonly object Gate = new();

    public static Ledger Load()
    {
        lock (Gate)
        {
            try { return JsonSerializer.Deserialize<Ledger>(System.IO.File.ReadAllText(LedgerPath), Json) ?? new Ledger(); }
            catch (FileNotFoundException) { return new Ledger(); }
            catch (DirectoryNotFoundException) { return new Ledger(); }
        }
    }

    public static void Save(Ledger l)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LedgerPath)!);
            var tmp = LedgerPath + ".tmp";
            System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(l, Json));
            System.IO.File.Move(tmp, LedgerPath, overwrite: true);
        }
    }

    public static double PAtLeastOne(double chests, double odds) => 1 - Math.Pow(1 - 1 / odds, chests);

    public static double ChestsFor(double target, double odds) => Math.Ceiling(Math.Log(1 - target) / Math.Log(1 - 1 / odds));

    public static string Pct(double x) => (x * 100).ToString(x < 0.01 ? "0.00" : "0.0", System.Globalization.CultureInfo.InvariantCulture) + "%";

    /// <summary>Parses replays in <paramref name="dir"/> that are not in the ledger yet. Returns how many were added.</summary>
    public static int Scan(string dir, bool force, bool wide, Action<ScanEvent, string, MatchSummary?, string?>? onEvent = null, CancellationToken ct = default)
    {
        if (!Directory.Exists(dir))
            throw new DirectoryNotFoundException($"Replay folder not found: {dir}\nTurn on Settings > Game > Replays > Record Replays (Battle Royale), or pick the folder yourself.");
        var ledger = Load();
        var added = 0;
        var files = new DirectoryInfo(dir).GetFiles("*.replay").OrderBy(f => f.LastWriteTimeUtc);
        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested();
            var key = $"{f.Name}:{f.Length}";
            if (!force && ledger.Replays.ContainsKey(key)) continue;
            // replay still write during match -> skip file touch < 30 s
            if (DateTime.UtcNow - f.LastWriteTimeUtc < TimeSpan.FromSeconds(30)) continue;
            onEvent?.Invoke(ScanEvent.Parsing, f.Name, null, null);
            try
            {
                var s = ChestReader.Parse(f.FullName, wide);
                ledger.Replays[key] = new Entry { Summary = s, ParsedAt = DateTime.UtcNow };
                added++;
                onEvent?.Invoke(ScanEvent.Parsed, f.Name, s, null);
            }
            catch (Exception ex)
            {
                ledger.Replays[key] = new Entry { File = f.Name, Error = ex.GetType().Name + ": " + ex.Message, ParsedAt = DateTime.UtcNow };
                onEvent?.Invoke(ScanEvent.Failed, f.Name, null, ex.Message);
            }
            Save(ledger);
        }
        return added;
    }

    public static StatsResult Stats(string since = SeasonStart, string? until = null)
    {
        var ledger = Load();
        string Day(DateTime d) => d.ToString("yyyy-MM-dd");
        var ok = ledger.Replays.Values.Where(e => e.Summary != null).Select(e => e.Summary!)
            .Where(s => s.Timestamp == null
                || (string.CompareOrdinal(Day(s.Timestamp.Value), since) >= 0
                    && (until == null || string.CompareOrdinal(Day(s.Timestamp.Value), until) <= 0)))
            .OrderBy(s => s.Timestamp ?? DateTime.MinValue)
            .ToList();
        var failed = ledger.Replays.Values.Count(e => e.Error != null);

        // unopened break = own token roll <- friend token @ broken chest => count @ odds
        var myBrokenUnopened = ok.Sum(s => s.ChestsBrokenOwnerUnopened);
        var mine = ok.Sum(s => s.ChestsOwner) + myBrokenUnopened;
        var team = ok.Sum(s => s.ChestsOwnerTeam);
        var all = ok.Sum(s => s.ChestsTotal);
        var unattributed = ok.Sum(s => s.Unattributed);
        var perPlayer = ok.SelectMany(s => s.PerPlayer).GroupBy(kv => kv.Key).ToDictionary(g => g.Key, g => g.Sum(kv => kv.Value));
        var perClass = ok.SelectMany(s => s.Opens).GroupBy(o => o.Class).ToDictionary(g => g.Key, g => g.Count());

        return new StatsResult(ok.Count, failed, mine, team, all, unattributed,
            PAtLeastOne(mine, BaseOdds), PAtLeastOne(team, BaseOdds), PAtLeastOne(mine + unattributed, BaseOdds),
            perPlayer, perClass, ok,
            ok.Sum(s => s.ChestsBrokenOwner), ok.Sum(s => s.ChestsBroken), ok.Sum(s => s.BrokenUnopened), myBrokenUnopened);
    }

    public static IEnumerable<Entry> Failed() => Load().Replays.Values.Where(e => e.Error != null);
}
