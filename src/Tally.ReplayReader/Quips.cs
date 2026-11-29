namespace Tally;

// quip: user ask for this file; user = target; feelings = out of scope
// rule: quip never replace real info; err text stay plain, quip go next line
public static class Quips
{
    private static readonly Random Rng = new();

    private static string Pick(params string[] options) => options[Rng.Next(options.Length)];

    public static string ForChance(double p, int myChests) => myChests switch
    {
        0 => Pick(
            "Zero chests. Bold strategy: winning the lottery without buying a ticket.",
            "No chests yet. The token can't find you if you don't open anything.",
            "0 chests. Hiding in a bush is not a treasure hunt."),
        < 100 => Pick(
            "Under 100 chests. The token hasn't even heard of you yet.",
            "That's a warm-up. Epic's odds are laughing, politely.",
            "You've opened more fridges in real life than chests here."),
        < 1000 => Pick(
            $"{LedgerStore.Pct(p)} chance. Statistically, you're mostly here for the vibes.",
            "Respectable grind. The token is still very much not coming, chief.",
            "Keep going. Somewhere, a chest is shaking. It's not yours."),
        < 10000 => Pick(
            $"{LedgerStore.Pct(p)}. Your teammates are starting to worry about you.",
            "Thousands of chests. Have you considered touching grass? It's also free.",
            "At this point the chests should be paying you rent."),
        _ => Pick(
            $"{LedgerStore.Pct(p)}. You are the reason the drop rate is published.",
            "Five figures of chests. Epic owes you a skin. Or a hug.",
            "Legend. Absolute menace to loot pools everywhere."),
    };

    public static string ForMatch(MatchSummary s) => s.ChestsOwner switch
    {
        0 => Pick("0 chests this match. Did you forget the assignment?", "Zero. Were you just there for the bus ride?", "No chests. Your squad did the looting, you did the emoting."),
        1 => Pick("1 chest. Minimalism.", "One chest. Pace yourself, champ."),
        <= 4 => Pick("A few chests. The token yawns.", "Solid-ish. Your grandma opens more presents at Christmas."),
        <= 9 => Pick("Not bad. The pirates are mildly concerned.", "Decent haul. Still no token though, obviously."),
        _ => Pick("Chest goblin mode activated.", "You looted like rent was due.", "Double digits. The map is now emptier and so is your schedule."),
    };

    public static string Empty() => Pick(
        "No matches yet. Go open something. Anything. Please.",
        "The ledger is empty, just like your token inventory.",
        "Nothing parsed. Turn on Record Replays, then go get humbled.");

    public static string Failed() => Pick(
        "That replay fought back. Details below; the quip is not the error.",
        "Parser said no. Not even the replay wants to relive that match.");

    public static string Watching() => Pick(
        "Watching your replays like a disappointed parent.",
        "Standing by. Go drop somewhere with chests, not just vibes.",
        "Waiting for a match to end. Take your time. The odds aren't going anywhere.");

    public static string ForOdds(double chests50) => Pick(
        $"You'd need ~{chests50:N0} chests for a coin flip. Hydrate.",
        $"{chests50:N0} chests for 50/50. Your keyboard's E key just filed a complaint.",
        $"Coin-flip odds at {chests50:N0} chests. Clear your calendar. And next year's.");

    public static string Unattributed(int n) => n == 0 ? "" : Pick(
        $"{n} chests nobody claimed. Probably yours. Probably.",
        $"{n} mystery chests. Not even the replay knows who you are.");
}
