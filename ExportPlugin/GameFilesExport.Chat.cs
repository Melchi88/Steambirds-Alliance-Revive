using System.Collections.Generic;
using UnityEngine;

// Export mode, part 6 (1.37.0): what the player sees. The export makes the game very slow for a few minutes, and a player who
// expected to play could take it for a broken game, so the game's own chat says what is happening, that it is normal, that the
// game closes by itself, and how far it is. The lines are written by the client (ChatPanel), nothing goes to the server.
public partial class GameFilesExport
{
    private const string ChatAuthor = "Game Files";
    private const float ProgressEverySeconds = 6f;
    private static readonly Color ChatColor = new Color(1f, 0.85f, 0.35f);

    // Lines said before the game has its chat (title screen, loading) wait here.
    private readonly List<string> chatQueue = new List<string>();
    private float nextProgressAt;
    private int progressStep = -1;

    private void Say(string text)
    {
        chatQueue.Add(text);
        FlushChat();
    }

    private void SayWelcome()
    {
        Say("Please wait: the Steambirds Game Files tool is reading the art of your copy of the game.");
        Say("The game will run VERY slowly until it is done. That is normal, and only happens while the files are prepared.");
        Say("It closes by itself in a few minutes, so please do not close it. You can fly around this test map while you wait: nothing here is saved to your account.");
    }

    // Called every frame: writes what is waiting and stops the chat from fading while the export runs.
    private void FlushChat()
    {
        ChatPanel chat = ChatPanel.Instance;
        if (chat == null)
            return;
        try
        {
            foreach (string line in chatQueue)
                chat.AddText(line, ChatColor, ChatAuthor);
            chatQueue.Clear();
            chat.MakeVisible();
        }
        catch (System.Exception e)
        {
            chatQueue.Clear();
            Warn("could not write to the chat: " + e.GetType().Name + " " + e.Message);
        }
    }

    // "done" of "total" things of one step. "from" and "to" are the share of the whole export the step covers (percent), from
    // the time each one takes. A step is said when it starts and then every few seconds.
    private void Progress(int step, string what, int done, int total, int from, int to)
    {
        float now = Time.realtimeSinceStartup;
        if (step == progressStep && now < nextProgressAt)
            return;
        progressStep = step;
        nextProgressAt = now + ProgressEverySeconds;

        int percent = total > 0 ? from + (to - from) * done / total : from;
        Say(percent + "% done. Step " + step + " of " + ProgressSteps + ": " + what + (total > 0 ? " (" + done + " of " + total + ")" : "") + ".");
    }
}
