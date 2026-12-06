using System.Globalization;
using Lidgren.Network;

// Redeem codes: Options > "Redeem code" of the game sends ServerRedeemCode(string code) `30006` as an RPC that answers a string, and the
// game writes that string in the chat (UGUIRedeemCodePopup: PlayerHud.ShowInfo). A fault would open an error dialog that looks the text
// up as a key of the game's own texts, so every answer here, good or bad, is a plain line of text.
// The codes are the host's (redeem-codes.json, RedeemCodeSettings.cs); the uses are counted in redeemed-codes.json (RedeemCodeStore.cs).
// The rewards are paid like the Pub quests pay theirs (Quests\QuestHandler.Complete): plane XP, pilot XP, currencies, ingredients, items.
public static class RedeemCodes
{
    public const ushort RpcRedeem = 30006;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly object wrongGate = new object();
    // Peer -> start of the current minute and the wrong codes typed in it.
    private static readonly Dictionary<long, (DateTime Start, int Wrong)> wrongTries = new Dictionary<long, (DateTime, int)>();

    public static bool IsRpc(ushort id) => id == RpcRedeem;

    // Once, when the server starts.
    public static void Start(Action<string, string> log)
    {
        RedeemCodeSettingsFile.Start(log);
        RedeemCodeStore.Start(log);
    }

    // The message is positioned after the message id; the rpcId is the last thing in it.
    public static void HandleRpc(NetServer server, NetIncomingMessage msg, string role, Action<string, string> log)
    {
        string typed = msg.ReadString() ?? "";
        ushort rpc = msg.ReadUInt16();
        NetConnection connection = msg.SenderConnection;

        string answer = Redeem(server, connection, role.Trim('[', ']'), typed, log);

        NetOutgoingMessage m = SocialWire.Reply(server, rpc);
        m.Write(answer);
        server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
    }

    // /redeem CODE: the same as the button, for a player who prefers the chat (and a way to try the codes from the console).
    public static bool Command(NetServer server, NetConnection connection, string role, List<string> pieces, Action<string, string> log)
    {
        if (pieces.Count == 0 || !pieces[0].Trim().Equals("/redeem", StringComparison.OrdinalIgnoreCase)) return false;
        string typed = string.Join(" ", pieces.Skip(1));
        WorldObjects.SendChat(server, connection, Redeem(server, connection, role.Trim('[', ']'), typed, log));
        return true;
    }

    // Checks the code and pays it. Returns the line the player reads.
    private static string Redeem(NetServer server, NetConnection connection, string role, string typed, Action<string, string> log)
    {
        string who = PlayerSessions.NameOf(connection);
        RedeemCodeSettings settings = RedeemCodeSettingsFile.Current;
        if (!settings.Enabled) return "Redeem codes are turned off on this server.";

        string key = RedeemCode.Normalize(typed);
        if (key.Length == 0) return "Type a code first.";

        long peer = connection.RemoteUniqueIdentifier;
        int wait = WaitSeconds(peer, settings.MaxWrongTriesPerMinute);
        if (wait > 0) return "Too many wrong codes. Try again in " + wait.ToString(Inv) + " second(s).";

        RedeemCode? code = settings.Codes.FirstOrDefault(c => c.Code == key);
        if (code == null)
        {
            Wrong(peer);
            log("CODE", "[" + role + "] " + who + " typed a code that does not exist: '" + key + "'");
            return "That code is not valid.";
        }

        DateTime now = DateTime.UtcNow;
        if (RedeemCode.TryDate(code.NotBefore, out DateTime from) && now < from) return "That code is not valid yet.";
        if (RedeemCode.TryDate(code.Expires, out DateTime until) && now > until) return "That code has expired.";

        string account = Accounts.AccountIdText;
        if (code.MaxUses > 0 && RedeemCodeStore.UsesOf(key) >= code.MaxUses) return "That code has been used up.";
        if (code.OneUsePerAccount && RedeemCodeStore.UsesBy(key, account) > 0) return "You already used that code.";

        // Plane XP needs a plane in the air: the code is not used up when there is none.
        string? planeId = Game.GetPlaneCharacterId(connection);
        if (code.PlaneXp > 0 && planeId == null) return "That code gives plane XP: get into a plane first.";

        RedeemCodeStore.Record(key, account, who);
        List<string> given = Pay(server, connection, role, code, planeId, key, log);
        log("CODE", "[" + role + "] " + who + " redeemed " + key + " (use " + RedeemCodeStore.UsesOf(key) + (code.MaxUses > 0 ? "/" + code.MaxUses : "") + "): " +
            (given.Count > 0 ? string.Join(", ", given) : "nothing to give"));

        if (code.Message.Length > 0) return code.Message;
        return given.Count > 0 ? "Code " + key + " accepted: " + string.Join(", ", given) + "." : "Code " + key + " accepted.";
    }

    // Gives what the code holds. Returns the parts for the line ("+100 pilot XP", "2 item(s)").
    private static List<string> Pay(NetServer server, NetConnection connection, string role, RedeemCode code, string? planeId, string key,
        Action<string, string> log)
    {
        var given = new List<string>();
        string reason = "code " + key;

        if (code.PlaneXp > 0 && planeId != null)
        {
            PilotProgression.AwardPlaneXp(server, connection, role, planeId, code.PlaneXp, false, reason);
            given.Add("+" + code.PlaneXp.ToString(Inv) + " plane XP");
        }
        if (code.PilotXp > 0)
        {
            Accounts.Change(d => PilotProgression.AddPilotXp(d, code.PilotXp));
            PilotProgression.SendPilotUpdate(server, connection);
            given.Add("+" + code.PilotXp.ToString(Inv) + " pilot XP");
        }

        if (code.Currencies.Count > 0 || code.Ingredients.Count > 0)
        {
            (Dictionary<string, int> wallet, Dictionary<string, int> deltas) = InventoryStore.Change(d =>
            {
                var added = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach ((string id, int amount) in code.Currencies) InventoryStore.AddCurrency(d, id, amount);
                foreach ((string id, int amount) in code.Ingredients)
                {
                    int got = InventoryStore.AddIngredient(d, id, amount);
                    if (got != 0) added[id] = (added.TryGetValue(id, out int v) ? v : 0) + got;
                }
                return (new Dictionary<string, int>(d.Currencies), added);
            });
            if (code.Currencies.Count > 0) InventoryHandler.SendCurrencies(server, connection, wallet);
            if (deltas.Count > 0) InventoryHandler.Send(server, connection, m => InventoryWire.WriteClientUpdateIngredients(m, null, deltas));
            foreach ((string id, int amount) in code.Currencies) given.Add("+" + amount.ToString(Inv) + " " + id);
            foreach ((string id, int amount) in code.Ingredients) given.Add("+" + amount.ToString(Inv) + " " + id);
        }

        if (code.Items.Count > 0)
        {
            List<string> known = code.Items.Where(id => ItemCatalog.Get(id) != null).ToList();
            foreach (string id in code.Items.Except(known))
                log("CODE", key + ": item '" + id + "' is not in the item catalog (skipped)");
            if (known.Count > 0)
            {
                List<string> leftover = ItemDelivery.Give(server, connection, role, known, reason);
                if (leftover.Count > 0)
                {
                    // No room anywhere: they wait with the other pending rewards of the pilot and arrive when there is room.
                    Accounts.Change(d =>
                    {
                        d.Pilot.PendingRewardItems.AddRange(leftover);
                        return 0;
                    });
                    WorldObjects.SendChat(server, connection, leftover.Count + " item(s) of the code are waiting: free a slot in the cargo or the storage.");
                }
                given.Add(known.Count.ToString(Inv) + " item(s)");
            }
        }
        return given;
    }

    // Seconds the player still has to wait (0 = may try).
    private static int WaitSeconds(long peer, int maxWrong)
    {
        lock (wrongGate)
        {
            if (!wrongTries.TryGetValue(peer, out (DateTime Start, int Wrong) entry)) return 0;
            double passed = (DateTime.UtcNow - entry.Start).TotalSeconds;
            if (passed >= 60.0)
            {
                wrongTries.Remove(peer);
                return 0;
            }
            return entry.Wrong >= maxWrong ? (int)Math.Ceiling(60.0 - passed) : 0;
        }
    }

    private static void Wrong(long peer)
    {
        lock (wrongGate)
        {
            if (wrongTries.Count > 2000) wrongTries.Clear();
            if (wrongTries.TryGetValue(peer, out (DateTime Start, int Wrong) entry) && (DateTime.UtcNow - entry.Start).TotalSeconds < 60.0)
                wrongTries[peer] = (entry.Start, entry.Wrong + 1);
            else
                wrongTries[peer] = (DateTime.UtcNow, 1);
        }
    }
}
