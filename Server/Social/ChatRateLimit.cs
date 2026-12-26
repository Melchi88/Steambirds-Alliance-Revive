// The server side of the chat rate limit of the game. The client keeps a leaky bucket for what a player types (and one for each quick
// chat line) and does not send a line the bucket refuses: ChatRateLimiter with the "quick_chat" config (leakyBucketInterval seconds
// per token, leakyBucketMax tokens, a typed line uses the default 1 s and 2 tokens). The server's own PlayerRecord holds the same
// limiter, run a tenth faster (new ChatRateLimiter(1.1f)), so a normal client never trips it and a modified one that floods the chat
// is dropped. The original server's drop is not in the client, so a refused line is dropped and logged; since 0.20.0 the player is also
// told that their lines are being limited (social.json "chatRateWarn", at most once every 15 seconds), so a flooder knows why.
//
// One bucket per player and per quick chat id, shared by the three channels (nearby chat, whispers, flock chat) like the client's.
// social.json "chatRateLimit": false turns it off; "chatRateFactor" is the speed of the buckets relative to the client's (the project's
// default is 2: only a flood is dropped; 1.1 is the game's own server).
public static class ChatRateLimit
{
    private sealed class Bucket
    {
        public uint Tokens;
        public double Accumulated;
        public DateTime LastUtc;
        public DateTime LastUsedUtc;
    }

    // The text a limited player is told (the English line of this server's own messages).
    public const string WarningText = "You are sending messages too fast: they are being limited.";
    private const double WarnEverySeconds = 15.0;
    private const float DefaultFactor = 2f;

    // quickChatId (the wire id: hashOverride, or the Mono hash of the config key) -> (seconds per token, most tokens).
    private static Dictionary<short, (float Interval, uint Max)>? table;
    private static readonly Dictionary<(long Peer, short Id), Bucket> buckets = new Dictionary<(long, short), Bucket>();
    private static readonly Dictionary<long, DateTime> warnedAt = new Dictionary<long, DateTime>();
    private static readonly object gate = new object();
    private static DateTime nextCleanup = DateTime.MinValue;
    private static int refused;

    // The same defaults the client uses for a line with no quick chat config.
    private const float DefaultInterval = 1f;
    private const uint DefaultMax = 2;

    private static void Load()
    {
        if (table != null || !ConfigBinary.Loaded) return;
        var found = new Dictionary<short, (float Interval, uint Max)>();
        foreach (KeyValuePair<string, ConfigNode> pair in ConfigBinary.Get("quick_chat").Pairs)
        {
            short hash = (short)pair.Value["hashOverride"].AsInt(0);
            if (hash == 0) hash = MonoHash.NetIdShort(pair.Key);
            float interval = pair.Value["leakyBucketInterval"].AsFloat(DefaultInterval);
            uint max = (uint)Math.Max(0, pair.Value["leakyBucketMax"].AsInt((int)DefaultMax));
            found[hash] = (interval <= 0f ? 1f : interval, max);
        }
        table = found;
    }

    // true = the line may go on. quickChatId 0 = a typed line (the config key "None" and "" both use the default bucket of the client).
    // warn: told to send the player the warning (called outside the lock, and only when the host has chatRateWarn on and the player was not
    // warned in the last 15 seconds).
    public static bool Allow(long peer, short quickChatId, string who, Action<string, string> log, Action? warn = null)
    {
        SocialSettings host = SocialSettingsFile.Current;
        if (!host.ChatRateLimit) return true;
        float factor = host.ChatRateFactor > 0f ? host.ChatRateFactor : DefaultFactor;
        bool tell = false;
        lock (gate)
        {
            Load();
            float interval = DefaultInterval;
            uint max = DefaultMax;
            if (quickChatId != 0 && table != null && table.TryGetValue(quickChatId, out (float Interval, uint Max) config)) (interval, max) = config;

            DateTime now = DateTime.UtcNow;
            if (now >= nextCleanup)
            {
                nextCleanup = now.AddMinutes(5);
                foreach (var stale in buckets.Where(b => now - b.Value.LastUsedUtc > TimeSpan.FromMinutes(10)).Select(b => b.Key).ToList()) buckets.Remove(stale);
                foreach (long old in warnedAt.Where(w => now - w.Value > TimeSpan.FromMinutes(10)).Select(w => w.Key).ToList()) warnedAt.Remove(old);
            }

            if (!buckets.TryGetValue((peer, quickChatId), out Bucket? bucket))
            {
                bucket = new Bucket { Tokens = max, LastUtc = now };
                buckets[(peer, quickChatId)] = bucket;
            }
            // LeakyBucket.AdvanceTime: whole tokens for the time that passed (times the factor), the rest is kept.
            double add = (now - bucket.LastUtc).TotalSeconds * factor + bucket.Accumulated;
            int whole = (int)Math.Floor(add / interval);
            bucket.Accumulated = add - whole * (double)interval;
            bucket.Tokens = (uint)Math.Min((long)bucket.Tokens + whole, max);
            bucket.LastUtc = now;
            bucket.LastUsedUtc = now;
            if (bucket.Tokens >= 1)
            {
                bucket.Tokens--;
                return true;
            }
            // Log the first refusal and then one in twenty: a flood must not flood the log too.
            if (refused++ % 20 == 0) log("CHAT", who + " is sending too fast: the line was dropped (chat rate limit of the game; social.json chatRateLimit)");
            if (host.ChatRateWarn && warn != null && (!warnedAt.TryGetValue(peer, out DateTime last) || (now - last).TotalSeconds >= WarnEverySeconds))
            {
                warnedAt[peer] = now;
                tell = true;
            }
        }
        if (tell) warn!();
        return false;
    }
}
