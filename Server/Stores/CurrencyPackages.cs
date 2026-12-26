using Lidgren.Network;

// The "Buy currency" window of the stores (ServerGetBuyCurrencyPackages 54297, ServerRequestBuyCurrencyPackage 54298,
// ClientRequestBuyCurrencyPackageCompleted 54254). Reconstruction, ON by default since 0.20.0 (stores.json "currencyPackagesEnabled"): the five gold packages are free.
//
// What the game did: the client asked the server for the packages of a payment method ("steam"), the player picked one, the
// server opened a transaction and sent ClientRequestBuyCurrencyPackage (54299) so the client ran the payment plugin (the Steam
// overlay, or the "dummy" test plugin of the game's own data), the client answered ServerRequestBuyCurrencyPackageResponse
// (54300) and the server finished the payment, booked the currency and sent ...Completed. The payment backend is gone.
//
// What it does here: the host writes the list (stores.json "currencyPackages"), the window lists it, and picking a package books
// the currency at once and sends ...Completed (the client then writes "Your payment was successful" and shows the "+N Gold"
// notification). 54299 is never sent: there is no payment to run. A package may cost an in-game currency ("payCurrency" and
// "payAmount") so a host can sell gold for iron, or nothing (a free gift). The price in the window ("$ N") is only the label
// the host writes: nothing is charged in real money. docs\stores.md.
public sealed class CurrencyPackageRules
{
    public string Id { get; set; } = "";
    // Currency the player gets: gold, iron or newscrap (the game's store currencies).
    public string Currency { get; set; } = "gold";
    public int Amount { get; set; }
    // The number the window shows after "$": only a label, nothing is charged.
    public float Price { get; set; }
    // The ribbon text of the window ("Most Popular"). May be empty.
    public string Label { get; set; } = "";
    // In-game currency the account pays for the package (empty or 0 = free).
    public string PayCurrency { get; set; } = "";
    public int PayAmount { get; set; }
    // Times one account can take the package (0 = no limit).
    public int MaxPerAccount { get; set; }

    // The game's own five gold packages (4800, 10000, 15500, 21000 and 54000), free: the default list of stores.json.
    public static List<CurrencyPackageRules> Defaults() => new List<CurrencyPackageRules>
    {
        new CurrencyPackageRules { Id = "package_gold_1", Amount = 4800 },
        new CurrencyPackageRules { Id = "package_gold_2", Amount = 10000 },
        new CurrencyPackageRules { Id = "package_gold_3", Amount = 15500 },
        new CurrencyPackageRules { Id = "package_gold_4", Amount = 21000, Label = "Most Popular" },
        new CurrencyPackageRules { Id = "package_gold_5", Amount = 54000, Label = "Best Value" }
    };
}

public static class CurrencyPackages
{
    public const ushort MsgClientRequestBuyCurrencyPackageCompleted = 54254;
    // The client delays nothing between the answer of the purchase request and the completion it waits for: its transaction task
    // is created when the answer is read, so the completion goes a little later.
    private const int CompletionDelayMs = 600;
    private static Action<string, string> log = (_, _) => { };

    public static void Start(Action<string, string> log) => CurrencyPackages.log = log;

    // The packages the window lists now: none while the feature is off. Invalid rows (no id, no amount, unknown currency) are left out.
    public static List<CurrencyPackageRules> Active()
    {
        StoreSettings settings = StoreSettingsFile.Current;
        var list = new List<CurrencyPackageRules>();
        if (!settings.CurrencyPackagesEnabled) return list;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (CurrencyPackageRules p in settings.CurrencyPackages)
        {
            if (p == null || string.IsNullOrWhiteSpace(p.Id) || p.Amount <= 0 || !StoreCatalog.IsCurrency(p.Currency)) continue;
            if (!seen.Add(p.Id)) continue;
            list.Add(p);
        }
        return list;
    }

    // ServerGetBuyCurrencyPackages: the answer is the list (empty while the feature is off).
    public static void SendList(NetServer server, NetConnection connection, string tag, string payment, ushort rpc)
    {
        List<CurrencyPackageRules> packages = Active();
        NetOutgoingMessage m = server.CreateMessage();
        m.Write(StoreWire.MsgRpcReply);
        m.Write(rpc);
        m.Write(true);
        m.WriteVariableUInt32((uint)packages.Count + 1u);               // List<T>: count + 1, 0 = null
        foreach (CurrencyPackageRules p in packages)
        {
            m.Write(p.Id);                                                // StoreCurrencyPackageSerializer.Write
            m.Write(p.Amount);
            m.Write(p.Currency);
            m.Write(p.Label ?? "");
            m.Write(p.Price);
        }
        server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
        log("STORE", tag + " currency packages ('" + payment + "') -> " + packages.Count + " package(s)" +
            (StoreSettingsFile.Current.CurrencyPackagesEnabled ? "" : " (off: stores.json currencyPackagesEnabled)"));
    }

    // ServerRequestBuyCurrencyPackage(id, extra): the answer is the transaction id; the completion follows.
    public static void Buy(NetServer server, NetConnection connection, string tag, string packageId, ushort rpc)
    {
        CurrencyPackageRules? package = Active().FirstOrDefault(p => string.Equals(p.Id, packageId, StringComparison.Ordinal));
        string product = "currency_package:" + packageId;
        string refusal = "";
        if (package == null) refusal = StoreSettingsFile.Current.CurrencyPackagesEnabled ? "that package does not exist" : "currency packages are not sold on this server";
        else if (!StoreSettingsFile.Current.PurchasesEnabled) refusal = "purchases are off on this server";
        else if (package.MaxPerAccount > 0 && StoreAccounts.Bought(product) >= package.MaxPerAccount)
            refusal = "you already took this package " + package.MaxPerAccount + " time(s)";

        Dictionary<string, int>? wallet = null;
        if (refusal.Length == 0)
        {
            string payCurrency = (package!.PayCurrency ?? "").Trim();
            int pay = payCurrency.Length > 0 ? Math.Max(0, package.PayAmount) : 0;
            wallet = InventoryStore.Change(d =>
            {
                if (pay > 0 && InventoryStore.Currency(d, payCurrency) < pay) return null;
                if (pay > 0) InventoryStore.AddCurrency(d, payCurrency, -pay);
                InventoryStore.AddCurrency(d, package.Currency, package.Amount);
                return new Dictionary<string, int>(d.Currencies);
            });
            if (wallet == null) refusal = "you need " + pay + " " + payCurrency + " for this package";
        }

        if (refusal.Length > 0)
        {
            NetOutgoingMessage fail = server.CreateMessage();
            InventoryWire.WriteRpcFault(fail, rpc, "purchase_error_payment_failed");
            server.SendMessage(fail, connection, NetDeliveryMethod.ReliableOrdered, 0);
            WorldObjects.SendChat(server, connection, "Currency package: " + refusal + ".");
            log("STORE", tag + " currency package '" + packageId + "' refused: " + refusal);
            return;
        }

        StoreAccounts.Record(product, Array.Empty<string>(), "currency package " + packageId + ": +" + package!.Amount + " " + package.Currency);
        InventoryHandler.SendCurrencies(server, connection, wallet!);

        string transaction = Guid.NewGuid().ToString();
        NetOutgoingMessage ok = server.CreateMessage();
        StoreWire.WriteRpcString(ok, rpc, transaction);
        server.SendMessage(ok, connection, NetDeliveryMethod.ReliableOrdered, 0);
        Task.Delay(CompletionDelayMs).ContinueWith(_ =>
        {
            if (connection.Status != NetConnectionStatus.Connected) return;
            NetOutgoingMessage done = server.CreateMessage();
            done.Write(MsgClientRequestBuyCurrencyPackageCompleted);
            done.Write(transaction);
            done.Write(false);
            done.Write("");
            server.SendMessage(done, connection, NetDeliveryMethod.ReliableOrdered, 0);
        });
        log("STORE", tag + " currency package '" + packageId + "': +" + package.Amount + " " + package.Currency +
            (package.PayAmount > 0 && !string.IsNullOrWhiteSpace(package.PayCurrency) ? " for " + package.PayAmount + " " + package.PayCurrency : " (free)") +
            ", transaction " + transaction);
    }
}
