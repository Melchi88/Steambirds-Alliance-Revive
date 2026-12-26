// The shelves of a store: which products each section shows to the player.
//
// The original server filled the shelves with StoreAlgorithms.UpdateStores (the same file is in the client): every section
// picks the products its product_selection matches, up to max_product_count, sorted by sort_order. The sales (fillers)
// were never in any build's config, so the sale shelf (general_sales) is built by StoreSales.cs from the host's rules (a daily pick, a
// list the host planned, or only what its "include" puts there). The other sections do not pick at random: the first products by
// sort_order, so the window does not change at every reopen.

// One product on a shelf (StoreShelveItem).
public sealed class ShelfItem
{
    public StoreProductDef Product = null!;

    // Percent off shown and charged (stores.json: priceMode, discountPercent and the product's own "discount").
    public int Discount;

    // Server stock left (HasLimitedAmount = the host limited it).
    public bool HasLimitedAmount;
    public int Amount;
}

// One section of a store with its products (StoreShelve).
public sealed class Shelf
{
    public string StoreId = "";
    public string SectionId = "";
    // The sale the shelf shows (StoreShelve.active_filler) and the unix time it changes next (filler_end_timestamp; 0 = no timer).
    public string ActiveFiller = "";
    public int FillerEnd;
    public List<ShelfItem> Items = new List<ShelfItem>();
}

public static class StoreShelves
{
    // The shelves the player sees in a store. Sections without products are left out.
    // Call inside the account scope: the limits depend on what the account already bought.
    public static List<Shelf> Build(string storeId)
    {
        var shelves = new List<Shelf>();
        StoreDef? store = StoreCatalog.Store(storeId);
        if (store == null || !StoreCatalog.Loaded) return shelves;

        StoreSettings settings = StoreSettingsFile.Current;
        StoreShopRules? shop = settings.ShopRules(storeId);
        if (shop != null && !shop.Enabled) return shelves;

        // What the other shelves of the store show: the candidates of a daily sale. The sale shelf is built last, then put where the
        // game lists its section.
        var shown = new List<StoreProductDef>();
        var sales = new List<(StoreSectionDef Section, List<StoreProductDef> Manual, int At)>();
        foreach (StoreSectionDef section in store.Sections)
        {
            StoreSectionRules? rules = null;
            shop?.Sections.TryGetValue(section.Id, out rules);
            if (rules != null && !rules.Enabled) continue;

            var chosen = new List<StoreProductDef>();
            foreach (StoreProductDef product in StoreCatalog.Products)
            {
                if (!StoreRules.Sellable(product, settings)) continue;
                bool match = section.ProductSelection != null && section.ProductSelection.Matches(product.Id, product.Tags);
                if (rules != null && ListMatches(rules.Include, product)) match = true;
                if (rules != null && ListMatches(rules.Exclude, product)) match = false;
                if (!match) continue;
                if (StoreRules.ShelfBlocker(product, settings) != StoreRefusal.None) continue;
                chosen.Add(product);
            }
            if (section.HasFillerSelection)
            {
                sales.Add((section, chosen, shelves.Count));
                continue;
            }
            if (chosen.Count == 0) continue;

            var shelf = new Shelf { StoreId = store.Id, SectionId = section.Id };
            foreach (StoreProductDef product in chosen.OrderBy(p => p.SortOrder).Take(section.Limit))
            {
                shelf.Items.Add(Item(product, settings.DiscountFor(product.Id)));
                shown.Add(product);
            }
            shelves.Add(shelf);
        }

        foreach ((StoreSectionDef section, List<StoreProductDef> manual, int at) in sales)
        {
            Shelf? sale = BuildSales(store, section, manual, shown, settings);
            if (sale != null) shelves.Insert(Math.Min(at, shelves.Count), sale);
        }
        return shelves;
    }

    private static ShelfItem Item(StoreProductDef product, int discount)
    {
        int? remaining = StoreStock.Remaining(product.Id);
        return new ShelfItem
        {
            Product = product,
            Discount = discount,
            HasLimitedAmount = remaining.HasValue,
            Amount = remaining ?? 0
        };
    }

    // The sale shelf: the products on sale (StoreSales) at the store's discount plus the sale percent, then what the host put there with the
    // section's "include" at the store's own discount. Null when there is nothing to show (the client hides the section).
    private static Shelf? BuildSales(StoreDef store, StoreSectionDef section, List<StoreProductDef> manual, List<StoreProductDef> shown, StoreSettings settings)
    {
        StoreSales.Result sale = StoreSales.Build(shown, settings, section, DateTime.Now);
        var shelf = new Shelf { StoreId = store.Id, SectionId = section.Id };
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (StoreSales.Pick pick in sale.Picks)
        {
            if (shelf.Items.Count >= section.Limit || !seen.Add(pick.Product.Id)) continue;
            shelf.Items.Add(Item(pick.Product, Math.Clamp(settings.DiscountFor(pick.Product.Id) + pick.Percent, 0, 100)));
        }
        bool anySale = shelf.Items.Count > 0;
        foreach (StoreProductDef product in manual.OrderBy(p => p.SortOrder))
        {
            if (shelf.Items.Count >= section.Limit || !seen.Add(product.Id)) continue;
            shelf.Items.Add(Item(product, settings.DiscountFor(product.Id)));
        }
        if (shelf.Items.Count == 0) return null;
        shelf.ActiveFiller = anySale ? sale.FillerId : "sale_manual";
        shelf.FillerEnd = anySale ? sale.EndsAt : 0;
        return shelf;
    }

    // The product on the shelf of a section, or null when it is not there for this player right now.
    public static ShelfItem? Find(string storeId, string sectionId, string productId)
    {
        foreach (Shelf shelf in Build(storeId))
        {
            if (shelf.SectionId != sectionId) continue;
            return shelf.Items.FirstOrDefault(i => i.Product.Id == productId);
        }
        return null;
    }

    // An entry of "include" / "exclude": a product id or "tag:<tag>".
    private static bool ListMatches(List<string> entries, StoreProductDef product)
    {
        foreach (string entry in entries)
        {
            if (entry.StartsWith("tag:", StringComparison.OrdinalIgnoreCase))
            {
                if (product.Tags.Contains(entry.Substring(4).Trim())) return true;
            }
            else if (entry.Trim() == product.Id)
            {
                return true;
            }
        }
        return false;
    }
}
