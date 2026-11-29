using Unreal.Core.Attributes;
using Unreal.Core.Contracts;
using Unreal.Core.Models.Enums;

namespace Tally;

// * class @ prefix -> this group: chest, rare chest, ammo box, cooler ...
// lib own `Chest`/`AmmoBox` group = ParseMode.Debug => no register @ Minimal => prefix win
// class name ? <- read archetype path @ channel, see ChestReader
// quip: cooler + toilet = container too; user search toilet for token = valid strat ?
[NetFieldExportGroupPrefix("/Game/Building/ActorBlueprints/Containers/", ParseMode.Minimal)]
public class AnyContainer : INetFieldExportGroup
{
    [NetFieldExport("bAlreadySearched", RepLayoutCmdType.PropertyBool)]
    public bool? bAlreadySearched { get; set; }

    [NetFieldExport("SearchAnimationCount", RepLayoutCmdType.PropertyUInt32)]
    public uint? SearchAnimationCount { get; set; }

    [NetFieldExport("ReplicatedLootTier", RepLayoutCmdType.PropertyInt)]
    public int? ReplicatedLootTier { get; set; }

    [NetFieldExport("bDestroyed", RepLayoutCmdType.PropertyBool)]
    public bool? bDestroyed { get; set; }
}

// `--wide` only: * unknown group path -> this; catch chest outside `/Containers/` (event / plugin chest)
// default ignore <- every unmatched group alias here => slow + untested
[NetFieldExportGroupPrefix("/", ParseMode.Minimal)]
public class AnyContainerWide : AnyContainer
{
}
