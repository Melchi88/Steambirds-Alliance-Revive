using SteambirdsAi;

namespace SteambirdsLauncher.EnemyAi;

// The formation the tutorial builds: a leader with a guard on each side that keeps it shielded. It does not come with its unit on
// its own, so saving it changes nothing in the game.
internal static class FormationExample
{
    public const string Id = "example_guards";
    public const string LeaderUnit = "fighter";

    public static FormationFile Build(string id) => new FormationFile
    {
        Id = id,
        Name = id,
        Origin = FormationOrigins.ForUnit(LeaderUnit),
        Description = "The tutorial's example: two guards keep their leader shielded.",
        BindToUnit = false,
        Leader = new FormationWho { Unit = LeaderUnit, Ai = "" },
        Members = new List<FormationMember> { Guard("left", -6f), Guard("right", 6f) },
        Links = new List<FormationLink>
        {
            new FormationLink { Shield = new List<string> { "leader" }, WhileRole = "guard", Effect = "enemyShieldZone_1" }
        }
    };

    private static FormationMember Guard(string id, float x) => new FormationMember
    {
        Id = id,
        Unit = "pod",
        Ai = FormationFile.DefaultMemberAi,
        Role = "guard",
        Place = new FormationPlace { Kind = "slot", X = x }
    };
}
