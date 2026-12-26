using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The help of the Enemy AI tab (Help menu, F1). English texts: the window translates every paragraph with L.T, so each
// paragraph is a line of lang\<code>.json. A paragraph starting with "## " is a sub-heading and "- " an item of a list.
internal static partial class AiHelp
{
    // The topics, in the order the help window lists them. Each part file holds a group of topics.
    public static readonly IReadOnlyList<HelpTopic> Topics = Join(
        TutorialTopics(),
        EditorTopics(),
        StatesTopics(),
        ReactionsTopics(),
        WorldTopics(),
        FightsTopics(),
        FilesTopics());

    private static HelpTopic[] Join(params HelpTopic[][] parts) => parts.SelectMany(p => p).ToArray();
}
