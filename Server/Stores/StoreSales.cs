using System.Globalization;

// The sales of the general store: the "Sales" shelf, the game's `general_sales` section. It is a SPECIAL section that asks for "fillers"
// tagged "sale" (a timed list of products); no build of the game ever shipped a filler, so what the original server sold there is unknown and
// these rules are the project's (a reconstruction, configurable: docs/stores.md, "Sales").
//
// stores.json "salesMode":
//   off     the shelf holds only what the host put there with the section's "include" (the rule before 0.20.0).
//   random  every day the shelf shows salesRandomCount products at the sale discount. The pick comes from the host's local date: the place of
//           each product in the draw is a hash of the date and of its id, so every player sees the same products, a restart changes nothing,
//           the next day brings another set, and a product the host adds or removes only moves the products it replaces. The candidates are
//           what the account sees on the other shelves of the store and can still buy, minus the slots (hangar, storage, cargo, loadouts)
//           and the bundles.
//   set     the sales the host planned in "sales": a product, when it starts and ends (the host's local time) and, if it wants, its own percent.
// The percent of a sale comes off ON TOP of the store's own discount (discountPercent, or the product's own), and never takes a price below 0.
// The shelf also carries when it changes next (the client counts down to it and asks for the store again): midnight for the daily pick, the
// nearest start or end of a planned sale.
public static class StoreSales
{
    public const string ModeOff = "off";
    public const string ModeRandom = "random";
    public const string ModeSet = "set";

    // The format of "from" and "until" in stores.json (the host's local time, like "opensAt" of dungeons.json).
    public const string TimeFormat = "yyyy-MM-dd HH:mm";

    public sealed class Pick
    {
        public StoreProductDef Product = null!;
        // Percent off on top of the store's own discount.
        public int Percent;
    }

    public sealed class Result
    {
        // The name the shelf is sent with (StoreShelve.active_filler).
        public string FillerId = "";
        // Unix time (seconds) of the next change of the shelf; 0 = none (the client shows no timer).
        public int EndsAt;
        public List<Pick> Picks = new List<Pick>();
    }

    // The sales now. "shown" = the products the other shelves of the store hold for this account.
    public static Result Build(IEnumerable<StoreProductDef> shown, StoreSettings settings, StoreSectionDef section, DateTime now)
    {
        switch (settings.SalesMode)
        {
            case ModeRandom: return Daily(shown, settings, section, now);
            case ModeSet: return Planned(settings, section, now);
            default: return new Result();
        }
    }

    // ------------------------------------------------------------------ random

    private static Result Daily(IEnumerable<StoreProductDef> shown, StoreSettings settings, StoreSectionDef section, DateTime now)
    {
        var result = new Result { FillerId = "sale_random_" + now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) };
        int count = Math.Clamp(settings.SalesRandomCount, 1, Math.Max(1, section.Limit));

        // The draw itself is Shared\Stores\SaleDraw.cs (the launcher's Store > Sales tab previews it with the same code).
        foreach (StoreProductDef product in SteambirdsShared.SaleDraw.Pick(shown, p => p.Id, p => p.Tags, now, count))
            result.Picks.Add(new Pick { Product = product, Percent = settings.SalesDiscountPercent });

        result.EndsAt = Unix(now.Date.AddDays(1));
        return result;
    }

    // ------------------------------------------------------------------ set

    private static Result Planned(StoreSettings settings, StoreSectionDef section, DateTime now)
    {
        var result = new Result { FillerId = "sale_set" };
        DateTime? change = null;
        foreach (StoreSaleRules sale in settings.Sales)
        {
            DateTime? from = Parse(sale.From);
            DateTime? until = Parse(sale.Until);
            if (until.HasValue && until.Value <= now) continue;                   // over
            if (from.HasValue && from.Value > now)                                // not yet: the shelf changes when it starts
            {
                change = Earliest(change, from.Value);
                continue;
            }
            StoreProductDef? product = StoreCatalog.Product(sale.Product);
            if (product == null || !StoreRules.Sellable(product, settings)) continue;
            if (StoreRules.ShelfBlocker(product, settings) != StoreRefusal.None) continue;
            if (result.Picks.Any(p => p.Product.Id == product.Id)) continue;
            if (result.Picks.Count >= Math.Max(1, section.Limit)) break;
            result.Picks.Add(new Pick { Product = product, Percent = sale.DiscountPercent ?? settings.SalesDiscountPercent });
            if (until.HasValue) change = Earliest(change, until.Value);
        }
        if (change.HasValue) result.EndsAt = Unix(change.Value);
        return result;
    }

    private static DateTime? Earliest(DateTime? a, DateTime b) => !a.HasValue || b < a.Value ? b : a;

    // A date of stores.json: empty = none (null); a text that is not a date also counts as none (the launcher only writes valid ones).
    public static DateTime? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTime value) ? value : null;
    }

    private static int Unix(DateTime local)
    {
        long seconds = new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Local)).ToUnixTimeSeconds();
        return (int)Math.Clamp(seconds, 0L, int.MaxValue);
    }
}
