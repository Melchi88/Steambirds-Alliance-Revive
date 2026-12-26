namespace SteambirdsShared;

// The unit names behind UnitRoles: which units are bosses, minibosses, parts of a boss and minions a boss or a map summons.
// A reconstruction: the game's own data has one flag only (boss, 44 units, and it also marks death wrecks and helpers), so the rest was
// read from the original boss scripts (Server\ai\brains\original), the maps' "miniboss" marks, the units the shipped AI files summon and
// the units' own names and sizes (0.20.0, 22/12/2026). Settings > Units lists every unit under its role, and the host can give any unit
// its own resistance whatever the role says, so a wrong guess here never traps anyone. Names are the units' template names.
internal static class UnitRoleLists
{
    private static HashSet<string> Set(params string[] names) => new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);

    // The unit that is the boss of a fight: the game's boss flag minus the wrecks and helpers it also marks, plus the bosses of the
    // original server's scripts, the sky and daily-quest bosses and the phases of the same fight.
    public static readonly HashSet<string> Bosses = Set(
        "arenacube", "avatar", "bansheeleader5", "bansheeleader5treasureroom", "berserker", "bombboss", "bosstrain01", "clockboss", "crawler",
        "dragonsnake01", "dragonsnake03", "dragonsnake03_big", "dragonsnake03_inv", "dragonsnake03_inv_big",
        "escortevilorb", "gargantua", "hypnotist", "iceboss", "jester", "kaiju", "kaiju3b", "kraken", "meowza", "meowza2", "notra", "octopus",
        "orbitroid", "pharaoh", "phoenix", "phoenix3", "phoenix5", "raceboss", "raijin", "raijin3b", "smokeboss", "sneezy", "solarissun",
        "spiderboss", "sprinkles", "summonermaster", "swarmboss", "tank", "teslahq", "thunderboss", "thunderboss3b", "turbineking",
        "tut_05_navileader", "ufo",
        "skyboss", "sky_boss1", "sky_boss2", "sky_boss3", "sky_boss5", "sky_boss6",
        "gridboss", "dq_ks_12low_gridboss", "dq_ks_31hgh_flakboss", "dq_ks_41mtn_bosstrain01");

    // The units the shipped maps mark "miniboss" (and the units of the same fight that the maps simply did not mark).
    public static readonly HashSet<string> Minibosses = Set(
        "avatarbattlemech", "avatarbattlemech2", "avatarbattlemech3", "avatarbattlemech4", "battlemech", "cloudleaderbig", "coilsnake01",
        "cyclopus", "cyclopus2", "escortgoliath", "escorttrain1", "fatblimp", "flamebatleader", "sp_5xhmt_fireentrance_flamebatleader",
        "huskyleader", "keylock", "keylock2", "keylock3", "wavemaster",
        "duelist_3Bclone", "lion_3Bclone", "ikaruga", "sp_5xhmt_arena2entrance_mazerunner", "sp_5xhmt_iceentrance_blizzardcore");

    // The pieces of a boss that are shot at: claws, fists, hands, nodes, turrets, orbs. Not the minions it sends out (Spawns), not the
    // invisible units that only fire its patterns and not what it leaves when it dies.
    public static readonly HashSet<string> BossParts = Set(
        "arenacubenode", "arenacubespiral", "arenacubetendril", "arenacubetendrilrandom", "arenacubelasercross",
        "avatarcannon", "avatarnova1", "avatarnova2", "avatarnova3", "avatarnova4", "avatarnova5", "avatarnova6",
        "berserkerclaw", "berserkerclawlong", "berserkerclawshort", "tut_04_berserkerclaw", "tut_04_berserkerclawlong", "tut_04_berserkerclawshort",
        "bosstrain02", "bosstrain03", "bosstrain04", "dq_ks_41mtn_bosstrain02", "dq_ks_41mtn_bosstrain03",
        "clockbosshandhour", "clockbosshandminute", "clockbossnumber01", "clockbossnumber02", "clockbossnumber03", "clockbossnumber04",
        "clockbossnumber05", "clockbossnumber06", "clockbossnumber07", "clockbossnumber08", "clockbossnumber09", "clockbossnumber10",
        "clockbossnumber11", "clockbossnumber12",
        "crawlershell", "dq_cs_23mid_crawlershell", "dragonsnake02", "dragonsnake02_2", "gargantuafistleft", "gargantuafistright", "hypnotistclone", "hypnotistclone2",
        "icebossnode1", "icebossnode2", "icebossnode3", "icebossnode4", "icebossnode5", "icebossnode6",
        "kaijuboth", "kaijulefty", "kaijuspraylefty", "kaijubigbubble2bubble", "kaijushieldbubble",
        "meowzab1", "meowzab1m", "meowzab2", "meowzab2m", "meowzac1", "meowzac1m1", "meowzac1m2", "meowzac2m", "meowzad2m",
        "meowzahealthnode", "meowzahealthnode2", "meowzalasera", "meowzalaserc",
        "meowza2_turret_e", "meowza2_turret_n", "meowza2_turret_s", "meowza2_turret_w", "meowza2_lightningspiral",
        "octopuslaser", "octopuslaser2", "octopuslaser3", "orbitroid_minion", "orbitroid_lasergrid",
        "pharaohpyramidnode", "pharaohpyramidnode_apex", "pharaohpyramidnode_singleblue", "phoenix2", "phoenix4", "raijinring",
        "sky_boss1_turret", "sky_boss2_shieldball", "solarisplanet", "solarisplanet2", "spiderbossblink", "spiderbossfence", "spiderbossfence2",
        "thunderbossgrid", "thunderbossorb", "thunderbossorb2", "thunderbossorb3", "thunderbossshieldblade", "ufosaucer", "ufosaucermini");

    // The minions: units a boss or a map sends out (the shipped AI files' summons and the maps' onDeath spawns). They die in a hit or two
    // and come in numbers, so they are not given a ladder; the moon of Solaris is one of them on purpose (the maintainer's decision).
    public static readonly HashSet<string> Spawns = Set(
        "bansheesacrifice", "cloudleaderbigminion", "dragonsnakeminion01", "dragonsnakeminion02", "dragonsnakeminion03", "hypnotistminion",
        "hypnotistpet", "icebosssnake", "icebosssnakeleader", "kaijugiantlefty", "kaijugrenadelefty", "kaijuminion", "kaijuringminion",
        "kaijuringminionleader", "kaijuspraylefty2", "krakentempsquid", "meowza2_hunter", "meowzahurtsnake", "meowzastardog", "meowzaturtle",
        "notraminion", "notraremora", "orbitroidhopper", "pharaohminion", "racebossminion01", "racebossminion02", "raijinminion",
        "raijinringminion", "sky_boss6_spirit", "sky_boss7_infiltrator", "skull", "smokebossswarm", "sneezyforce1", "sneezyforce2",
        "sneezyforce3", "solarismoon", "spiderbossswarmer", "spiderbossswarmer2", "spiderbossswarmer3", "spiderbossswarmer4",
        "spiderbossswarmer5", "spiderbossswarmer5_2", "sprinkleshyperdrive", "swarmbossswarm", "thunderbosslightningwall", "turbinekingbuzzard",
        "tut_05_centipede01_2", "tut_05_navi", "ufohopper", "wavemasterminion");
}
