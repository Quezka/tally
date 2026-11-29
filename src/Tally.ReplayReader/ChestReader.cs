using FortniteReplayReader.Models;
using FortniteReplayReader.Models.NetFieldExports;
using System.Diagnostics.CodeAnalysis;
using Unreal.Core;
using Unreal.Core.Contracts;
using Unreal.Core.Models;
using Unreal.Core.Models.Enums;

namespace Tally;

public record ChestOpen(float Time, string Class, int? PlayerId, string? PlayerName, int? Team, bool ByOwner, string How);

public record MatchSummary(
    string File,
    string? Guid,
    DateTime? Timestamp,
    uint LengthMs,
    string? Branch,
    string? Owner,
    int? OwnerTeam,
    int ChestsTotal,
    int ChestsOwner,
    int ChestsOwnerTeam,
    int Unattributed,
    Dictionary<string, int> PerPlayer,
    Dictionary<string, int> ClassSeen,
    List<ChestOpen> Opens,
    Diagnostics Diag,
    List<string>? ChestLikePaths);

public record Diagnostics(int ContainerUpdates, int SearchedFlagReads, int SearchedTrueOnFirstSight, int Flips, int PawnSearchStarts, int PawnsTracked, int OwnerSearchStarts);

// quip: reader count every chest user open; also every chest user walk past @ 2 hp
public class ChestReader : FortniteReplayReader.ReplayReader
{
    // window: pawn search flag set @ [t - Before, t + After] -> opener candidate
    private const float Before = 4f;
    private const float After = 0.75f;

    private readonly Dictionary<uint, uint> _actorToChannel = new();
    private readonly Dictionary<uint, uint> _pawnToStateChannel = new(); // pawn ch -> player state ch
    private readonly Dictionary<uint, int> _stateChannelToPlayerId = new();
    private readonly Dictionary<uint, (float Time, bool Value)> _lastSearchFlag = new(); // pawn ch
    private readonly Dictionary<uint, List<float>> _searchStarts = new(); // pawn ch -> t flag -> true
    private readonly Dictionary<uint, ContainerState> _containers = new(); // channel -> state
    private readonly List<RawOpen> _opens = new();
    private readonly Dictionary<string, int> _classSeen = new();
    private readonly HashSet<string> _groupPaths = new();
    private string? _currentGroupPath; // set @ ReceiveProperties -> read @ OnExportRead (same call stack)
    private int _dUpdates, _dFlagReads, _dFirstTrue, _dFlips, _dSearchStarts;

    private record RawOpen(float Time, string Class, uint? PawnChannel, string How);

    private sealed class ContainerState
    {
        public string Class = "?";
        public bool Searched;
        public bool Initialized;
    }

    public ChestReader(bool wide)
        : base(null!, ParseMode.Minimal, wide ? null : new HashSet<Type> { typeof(AnyContainerWide) })
    {
    }

    protected override void OnChannelOpened(uint channelIndex, NetworkGUID? actor)
    {
        base.OnChannelOpened(channelIndex, actor);
        if (actor != null) _actorToChannel[actor.Value] = channelIndex;
    }

    protected override void OnChannelClosed(uint channelIndex, NetworkGUID? actor)
    {
        base.OnChannelClosed(channelIndex, actor);
        if (actor != null) _actorToChannel.Remove(actor.Value);
        // channel index reuse -> new actor => drop state
        _containers.Remove(channelIndex);
    }

    public override bool ReceiveProperties(FBitArchive archive, NetFieldExportGroup group, uint channelIndex, [NotNullWhen(true)] out INetFieldExportGroup? exportGroup, bool enablePropertyChecksum = true, bool netDeltaUpdate = false)
    {
        _currentGroupPath = group.PathName;
        if (_groupPaths.Count < 5000) _groupPaths.Add(group.PathName);
        try { return base.ReceiveProperties(archive, group, channelIndex, out exportGroup, enablePropertyChecksum, netDeltaUpdate); }
        finally { _currentGroupPath = null; }
    }

    protected override void OnExportRead(uint channelIndex, INetFieldExportGroup? exportGroup)
    {
        switch (exportGroup)
        {
            case AnyContainer c:
                OnContainer(channelIndex, c);
                return; // lib no handle container => no base call need
            case PlayerPawn pawn:
                OnPawn(channelIndex, pawn);
                break;
            case FortPlayerState state:
                var id = state.PlayerId is null ? state.PlayerID : (int?)state.PlayerId;
                if (id != null) _stateChannelToPlayerId[channelIndex] = id.Value;
                break;
        }
        base.OnExportRead(channelIndex, exportGroup);
    }

    private void OnPawn(uint channelIndex, PlayerPawn pawn)
    {
        if (pawn.PlayerState is uint psGuid && _actorToChannel.TryGetValue(psGuid, out var psCh))
            _pawnToStateChannel[channelIndex] = psCh;

        if (pawn.bStartedInteractSearch is bool v)
        {
            _lastSearchFlag[channelIndex] = (CurrentTimeSeconds, v);
            if (v)
            {
                _dSearchStarts++;
                if (!_searchStarts.TryGetValue(channelIndex, out var l)) _searchStarts[channelIndex] = l = new();
                l.Add(CurrentTimeSeconds);
            }
        }
    }

    private static string ShortName(string path)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        var dot = name.IndexOf('.');
        return dot > 0 ? name[..dot] : name;
    }

    private string ClassOf(uint channelIndex)
    {
        if (_currentGroupPath != null) return ShortName(_currentGroupPath);
        var archetype = Channels[channelIndex]?.ArchetypeId;
        if (archetype != null && _netGuidCache.TryGetPathName(archetype.Value, out var path))
        {
            var name = path[(path.LastIndexOf('/') + 1)..];
            var dot = name.IndexOf('.');
            return dot > 0 ? name[..dot] : name;
        }
        return "?";
    }

    private void OnContainer(uint channelIndex, AnyContainer c)
    {
        if (!_containers.TryGetValue(channelIndex, out var st))
        {
            st = new ContainerState { Class = ClassOf(channelIndex) };
            _containers[channelIndex] = st;
            _classSeen[st.Class] = _classSeen.GetValueOrDefault(st.Class) + 1;
        }

        _dUpdates++;
        if (c.bAlreadySearched is not bool searched) { st.Initialized = true; return; }
        _dFlagReads++;

        // first update + already searched => open before relevant -> no count
    // quip: look @ open chest != open chest; user try anyway
        if (!st.Initialized)
        {
            st.Initialized = true;
            st.Searched = searched;
            if (searched) _dFirstTrue++;
            if (searched && !AnyRecentSearch()) return;
            if (!searched) return;
        }
        else if (!searched || st.Searched)
        {
            st.Searched = searched;
            return;
        }

        st.Searched = true;
        _dFlips++;
        var (pawnCh, how) = PickOpener();
        _opens.Add(new RawOpen(CurrentTimeSeconds, st.Class, pawnCh, how));
    }

    private bool AnyRecentSearch() => PickOpener().PawnChannel != null;

    // most recent pawn w/ search flag -> true near now; tie | none -> null
    private (uint? PawnChannel, string How) PickOpener()
    {
        var now = CurrentTimeSeconds;
        uint? best = null;
        float bestT = float.MinValue;
        int hits = 0;
        foreach (var (ch, starts) in _searchStarts)
        {
            for (int i = starts.Count - 1; i >= 0; i--)
            {
                var t = starts[i];
                if (t > now + After) continue;
                if (t < now - Before) break;
                hits++;
                if (t > bestT) { bestT = t; best = ch; }
                break;
            }
        }
        if (best == null)
        {
            // flag still true (set > window ago, never reset) -> weak candidate
            foreach (var (ch, last) in _lastSearchFlag)
                if (last.Value && now - last.Time < 15f) { hits++; best = ch; }
            return hits == 1 ? (best, "search-held") : (null, hits == 0 ? "none" : "ambiguous");
        }
        return (best, hits == 1 ? "search" : "search-nearest");
    }

    public static bool IsChest(string cls) =>
        cls.Contains("Chest", StringComparison.OrdinalIgnoreCase) && !cls.Contains("Ammo", StringComparison.OrdinalIgnoreCase);

    public MatchSummary Summarize(string file, FortniteReplay replay, bool listPaths)
    {
        var players = (replay.PlayerData ?? Enumerable.Empty<PlayerData>()).ToList();
        var byId = players.Where(p => p.Id != null).GroupBy(p => p.Id!.Value).ToDictionary(g => g.Key, g => g.First());
        var owner = players.FirstOrDefault(p => p.IsReplayOwner);

        var opens = new List<ChestOpen>();
        foreach (var o in _opens.Where(o => IsChest(o.Class)))
        {
            PlayerData? p = null;
            if (o.PawnChannel is uint pc && _pawnToStateChannel.TryGetValue(pc, out var sc)
                && _stateChannelToPlayerId.TryGetValue(sc, out var pid))
                byId.TryGetValue(pid, out p);
            var name = p == null ? null : p.IsBot ? "bot" : (p.PlayerName ?? p.PlayerId);
            opens.Add(new ChestOpen(o.Time, o.Class, p?.Id, name, p?.TeamIndex, p != null && p == owner, o.How));
        }

        // owner search flag ? replicate -> 0 => owner open misattributed risk
        var ownerSearchStarts = owner?.Id is int oid
            ? _searchStarts.Where(kv => _pawnToStateChannel.TryGetValue(kv.Key, out var sc2)
                    && _stateChannelToPlayerId.TryGetValue(sc2, out var id2) && id2 == oid)
                .Sum(kv => kv.Value.Count)
            : 0;

        var perPlayer = opens.GroupBy(o => o.PlayerName ?? "unattributed").ToDictionary(g => g.Key, g => g.Count());

        List<string>? paths = null;
        if (listPaths)
            paths = _groupPaths.Concat(_netGuidCache.NetGuidToPathName.Values)
                .Where(v => v.Contains("Chest", StringComparison.OrdinalIgnoreCase) || v.Contains("Treasure", StringComparison.OrdinalIgnoreCase) || v.Contains("Container", StringComparison.OrdinalIgnoreCase))
                .Distinct().OrderBy(v => v).ToList();

        return new MatchSummary(
            Path.GetFileName(file),
            replay.Header?.Guid,
            replay.Info?.Timestamp,
            replay.Info?.LengthInMs ?? 0,
            replay.Header?.Branch,
            owner == null ? null : owner.PlayerName ?? owner.PlayerId,
            owner?.TeamIndex,
            opens.Count,
            opens.Count(o => o.ByOwner),
            owner?.TeamIndex is int team ? opens.Count(o => o.Team == team) : 0,
            opens.Count(o => o.PlayerName == null),
            perPlayer,
            new Dictionary<string, int>(_classSeen),
            opens,
            new Diagnostics(_dUpdates, _dFlagReads, _dFirstTrue, _dFlips, _dSearchStarts, _searchStarts.Count, ownerSearchStarts),
            paths);
    }

    public static MatchSummary Parse(string file, bool wide = false, bool listPaths = false)
    {
        var reader = new ChestReader(wide);
        var replay = reader.ReadReplay(file);
        return reader.Summarize(file, replay, listPaths);
    }
}
