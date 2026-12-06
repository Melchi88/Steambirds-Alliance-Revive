using Lidgren.Network;

// ClientShowBatchSpeech (7333): a sequence of lines said by one unit (shortId 0 = the player's plane), sent in a single message. The
// client's DialogueManager queues them; the gap between two lines is the difference of their `delay` fields.
//
// What is from the game: the message (BatchSpeechDataSerializer: byte format, string portrait, string barkKey, float lifetime, float delay,
// string audio, float randomBark), the format flags (AISpeechFormat) and the timing the client applies: it rewrites each line's lifetime
// from the text it shows (QuestManager.GetDialogueLifetime: dialogueTimePerChar 0.175 s per letter, at least dialogueTimeMin 6 s) and
// keeps the line's delay relative to the previous one. What is rebuilt: the server's own authoring of the delays. The original server code
// is not in the client, so each line is put dialogueDefaultDelay (-2.5 s) after the end of the line before it, which makes a long
// sequence read as one continuous talk.
//
// A bark key the game's texts do not have is left out: the client would show an empty line (TextMachine.GetBark returns null).
public static class BatchSpeech
{
    public const ushort MsgClientShowBatchSpeech = 7333;

    // AISpeechFormat of the client (a flags enum).
    public const byte Big = 1;
    public const byte HideInChat = 2;
    public const byte Dialogue = 4;            // the line goes to the dialogue box with the portrait, not a bubble over the unit
    public const byte Conversation = 8;
    public const byte HideSpeechBubble = 16;
    public const byte TopBanner = 32;

    public sealed class Line
    {
        public string BarkKey = "";
        public string Portrait = "";
        public byte Format = Dialogue;
        public string Audio = "";
        // 0..1 picks between the options of a line that has several (the same for every player: pass a fixed value to have one pick).
        public float RandomBark;
        // Seconds after the line before it. Null = the line before ends, plus dialogueDefaultDelay.
        public float? Gap;
    }

    // Whether the game's texts have this bark key.
    public static bool HasBark(string key) =>
        key.Length > 0 && ConfigBinary.Loaded && !ConfigBinary.Get("Texts/en-US/bark")[key].IsMissing;

    // Sends the lines to one player. Returns how many were sent (0 = nothing: no known key).
    public static int Send(NetServer server, NetConnection connection, int shortId, IEnumerable<Line> lines)
    {
        if (connection.Status != NetConnectionStatus.Connected) return 0;
        List<Line> valid = lines.Where(l => HasBark(l.BarkKey)).ToList();
        if (valid.Count == 0) return 0;

        NetOutgoingMessage m = server.CreateMessage();
        m.Write(MsgClientShowBatchSpeech);
        m.Write(shortId);
        m.WriteVariableUInt32((uint)valid.Count + 1u);          // the generated list serializer writes count + 1 (0 = null)
        float delay = 0f;
        float previousLifetime = 0f;
        for (int i = 0; i < valid.Count; i++)
        {
            Line line = valid[i];
            float lifetime = Lifetime(line.BarkKey);
            if (i > 0) delay += line.Gap ?? Math.Max(0f, previousLifetime + DefaultDelay());
            m.Write(line.Format);
            m.Write(line.Portrait ?? "");
            m.Write(line.BarkKey);
            m.Write(lifetime);
            m.Write(delay);
            m.Write(line.Audio ?? "");
            m.Write(Math.Clamp(line.RandomBark, 0f, 1f));
            previousLifetime = lifetime;
        }
        server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
        return valid.Count;
    }

    // Same lines for every player of the list.
    public static int Send(NetServer server, IEnumerable<NetConnection> connections, int shortId, IReadOnlyList<Line> lines)
    {
        int sent = 0;
        foreach (NetConnection connection in connections) sent = Math.Max(sent, Send(server, connection, shortId, lines));
        return sent;
    }

    // The lifetime the client would give the line (it recomputes it from its own text: this only decides the delay of the next line).
    private static float Lifetime(string key)
    {
        float perChar = 0.175f, min = 6f;
        if (ConfigBinary.Loaded)
        {
            ConfigNode global = ConfigBinary.Get("global");
            perChar = global["dialogueTimePerChar"].AsFloat(perChar);
            min = global["dialogueTimeMin"].AsFloat(min);
        }
        ConfigNode first = ConfigBinary.Get("Texts/en-US/bark")[key]["randomOptions"][0];
        string text = first["text"].AsString("");
        int length = System.Text.RegularExpressions.Regex.Replace(text, "<[^>]*>", "").Length;
        return Math.Max(min, perChar * length);
    }

    private static float DefaultDelay() =>
        ConfigBinary.Loaded ? ConfigBinary.Get("global")["dialogueDefaultDelay"].AsFloat(-2.5f) : -2.5f;
}
