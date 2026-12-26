// Trade tokens of the open world. The game's "trade" config has tradeOverworldStartingTokens (2) and tradeOverworldGainTokenTime (60):
// nothing else in the client reads them, so the original server did the counting. The name says what they limit, so this is the
// reading used here (a reconstruction): in the open world a request to trade costs the player one token, a player starts with the
// starting tokens (that is also the most they can hold) and gets one more every "gain time" seconds. Out of tokens, the request is
// refused with the time to wait. The Nexus, the dungeons and a vendor's stall (the vendor already agreed) are not limited.
// social.json: "tradeTokens" false turns it off; "tradeTokensAtStart" and "tradeTokenSeconds" change the two numbers (-1 = the game's).
public static class TradeTokens
{
    private sealed class Bucket
    {
        public double Tokens;
        public DateTime LastUtc;
    }

    private static readonly Dictionary<string, Bucket> buckets = new Dictionary<string, Bucket>(StringComparer.Ordinal);
    private static readonly object gate = new object();

    public static int StartTokens
    {
        get
        {
            int host = SocialSettingsFile.Current.TradeTokensAtStart;
            return host >= 0 ? host : Math.Max(0, ConfigBinary.Get("trade")["tradeOverworldStartingTokens"].AsInt(2));
        }
    }

    public static int GainSeconds
    {
        get
        {
            int host = SocialSettingsFile.Current.TradeTokenSeconds;
            return host > 0 ? host : Math.Max(1, ConfigBinary.Get("trade")["tradeOverworldGainTokenTime"].AsInt(60));
        }
    }

    // Takes a token of the account when the trade is in the open world and the rule is on. false = refused, with the seconds to wait.
    public static bool TryTake(string accountId, string role, out int waitSeconds)
    {
        waitSeconds = 0;
        if (!SocialSettingsFile.Current.TradeTokens || !role.Trim('[', ']').Equals(WorldServer.Role, StringComparison.OrdinalIgnoreCase)) return true;
        int max = StartTokens;
        int gain = GainSeconds;
        if (max <= 0) { waitSeconds = gain; return false; }
        lock (gate)
        {
            DateTime now = DateTime.UtcNow;
            if (!buckets.TryGetValue(accountId, out Bucket? bucket))
            {
                bucket = new Bucket { Tokens = max, LastUtc = now };
                buckets[accountId] = bucket;
            }
            bucket.Tokens = Math.Min(max, bucket.Tokens + (now - bucket.LastUtc).TotalSeconds / gain);
            bucket.LastUtc = now;
            if (bucket.Tokens >= 1d)
            {
                bucket.Tokens -= 1d;
                return true;
            }
            waitSeconds = (int)Math.Ceiling((1d - bucket.Tokens) * gain);
            return false;
        }
    }
}
