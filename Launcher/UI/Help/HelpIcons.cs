namespace SteambirdsLauncher.UI;

// The icons a help text can name ("% Warning ...", "^ badges"): glyphs of the Windows icon font (UI\Controls\Icons.cs).
// The names are part of the texts, so a translation keeps them as they are.
internal static class HelpIcons
{
    public const string Info = "\uE946";
    public const string Warning = "\uE7BA";
    public const string Check = "\uE73E";
    public const string Cross = "\uE711";
    public const string Restart = "\uE72C";
    public const string Live = "\uE895";      // Sync
    public const string Plugin = "\uEA86";    // Puzzle
    public const string Clock = "\uE823";
    public const string Link = "\uE71B";
    public const string Lock = "\uE72E";
    public const string People = "\uE716";
    public const string Globe = "\uE774";
    public const string Folder = "\uE8B7";
    public const string Shield = "\uEA18";
    public const string Lightning = "\uE945";
    public const string Pin = "\uE707";
    public const string Star = "\uE734";
    public const string Trash = "\uE74D";
    public const string Heart = "\uEB51";
    public const string Home = "\uE80F";
    public const string Play = "\uE768";
    public const string Stop = "\uE71A";
    public const string Eye = "\uE7B3";

    public static string Glyph(string name) => name switch
    {
        "Info" => Info,
        "Warning" => Warning,
        "Check" => Check,
        "Cross" => Cross,
        "Restart" => Restart,
        "Live" => Live,
        "Plugin" => Plugin,
        "Clock" => Clock,
        "Link" => Link,
        "Lock" => Lock,
        "People" => People,
        "Globe" => Globe,
        "Folder" => Folder,
        "Shield" => Shield,
        "Lightning" => Lightning,
        "Pin" => Pin,
        "Star" => Star,
        "Trash" => Trash,
        "Heart" => Heart,
        "Home" => Home,
        "Play" => Play,
        "Stop" => Stop,
        "Eye" => Eye,
        _ => ""
    };
}
