namespace SteambirdsLauncher.UI;

// The diagrams by the name a help text gives them ({figure:name}).
internal static class HelpFigures
{
    public static HelpFigure? Make(string id) => id switch
    {
        "map.pieces" => new MapPiecesFigure(),
        "map.paint" => new MapPaintFigure(),
        "map.gates" => new MapGatesFigure(),
        "map.rule" => new MapRuleFigure(),
        "ai.states" => new AiStatesFigure(),
        "ai.move" => new AiMoveFigure(),
        "ai.guns" => new AiGunsFigure(),
        "ai.flow" => new AiFlowFigure(),
        "formation.places" => new FormationPlacesFigure(),
        "formation.link" => new FormationLinkFigure(),
        "rooms.chain" => new RoomChainFigure(),
        "rooms.doors" => new RoomDoorsFigure(),
        "units.ai" => new UnitAiLadderFigure(),
        "units.crowd" => new UnitCrowdFigure(),
        "death.rules" => new DeathRulesFigure(),
        "death.xp" => new DeathXpFigure(),
        "death.items" => new DeathItemsFigure(),
        "loot.drop" => new LootDropFigure(),
        "net.join" => new NetJoinFigure(),
        "net.nexus" => new NetNexusFigure(),
        "chat.reach" => new ChatReachFigure(),
        "world.radii" => new WorldRadiiFigure(),
        "world.layouts" => new WorldLayoutsFigure(),
        "world.edge" => new WorldEdgeFigure(),
        "world.island" => new WorldIslandFigure(),
        "world.event" => new WorldEventFigure(),
        "enemy.mounts" => new EnemyMountsFigure(),
        "enemy.elements" => new EnemyElementsFigure(),
        "enemy.walls" => new EnemyWallsFigure(),
        "enemy.health" => new EnemyHealthFigure(),
        "squads.group" => new SquadGroupFigure(),
        "squads.power" => new SquadPowerFigure(),
        "trade.tokens" => new TradeTokensFigure(),
        "stall.radius" => new StallRadiusFigure(),
        "client.find" => new ClientFindFigure(),
        _ => null
    };
}
