using Xpos.Application.Settings;
using Xpos.Application.Security;
using System.IO;
using System.Text.Json;

namespace Xpos.UI.Models;

internal static class PromotionStore
{
    internal static PromotionCatalog Empty() => new([], TimeZoneInfo.Local.Id);
    internal static TimeZoneInfo StoreTimeZone()
    {
        return LocalPosStore.ReadDocument(d => d.Contains(SettingsService.Section) ? SettingsService.From(d).Zone() : TimeZoneInfo.Local);
    }
    private static PromotionCatalog Validate(PromotionCatalog catalog)
    {
        if (catalog.Offers == null || catalog.Offers.Select(o => o.Id).Distinct().Count() != catalog.Offers.Length || catalog.Offers.Any(o => PromotionValidation.Errors(o).Count > 0))
            throw new InvalidOperationException("Stored offers contain invalid data. Restore valid local data before continuing.");
        _ = Zone(catalog); return catalog;
    }
    private static PromotionCatalog From(PosDocument doc) => Validate(doc.Get("promotions", () => new PromotionCatalog([], doc.Contains(SettingsService.Section) ? SettingsService.From(doc).Zone().Id : TimeZoneInfo.Local.Id)));
    internal static PromotionCatalog Read() => LocalPosStore.ReadDocument(From);
    internal static TimeZoneInfo Zone(PromotionCatalog catalog) => TimeZoneInfo.FindSystemTimeZoneById(catalog.TimeZoneId);
    internal static DateTimeOffset ToInstant(DateTime date, TimeSpan time, TimeZoneInfo zone)
    {
        if (time < TimeSpan.Zero || time >= TimeSpan.FromDays(1)) throw new InvalidOperationException("Enter a time from 00:00 to 23:59.");
        var local = DateTime.SpecifyKind(date.Date + time, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local)) throw new InvalidOperationException("This local time is ambiguous or unavailable. Choose another time.");
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
    internal static PromotionCatalog Save(Promotion offer, long expectedRevision, PromotionIdentity[]? identities = null) => LocalPosStore.Update(doc =>
    {
        OperationAccess.Require(Permission.Offers);
        var catalog = From(doc);
        if (catalog.Revision != expectedRevision) throw new InvalidOperationException("Offers changed elsewhere. Reopen this dialog before saving.");
        var prior = catalog.Offers.FirstOrDefault(o => o.Id == offer.Id);
        var products = doc.Get("products", () => new ProductCatalog([], []));
        var errors = PromotionValidation.SaveErrors(offer);
        if (errors.Count > 0) throw new InvalidOperationException(errors.First().Value);
        if (offer.Enabled && offer.Ends <= DateTimeOffset.UtcNow && (prior == null || !prior.Enabled))
            throw new InvalidOperationException("Update the validity period before activating an expired offer.");
        var rule = PromotionRules.For(offer);
        var previousRule = prior == null ? null : PromotionRules.For(prior);
        var previousTargets = prior == null ? new HashSet<Guid>() : prior.ProductIds.Concat(previousRule!.RewardProducts).Concat(previousRule!.Bundle.SelectMany(b => b.Products)).ToHashSet();
        var knownCategories = products.Categories.Concat(products.Products.Select(p => p.Category)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (rule.Categories.Any(c => !knownCategories.Contains(c))) throw new InvalidOperationException("A selected category no longer exists.");
        var activeCustomers = doc.Get("customers", () => new CustomerData([], [], 100, 1249)).Customers.Where(c => c.Active).Select(c => c.Id).ToHashSet();
        var previousCustomers = previousRule == null ? new HashSet<Guid>() : previousRule.Customers.Concat(previousRule.Groups.SelectMany(g => g.Members)).ToHashSet();
        if (rule.Customers.Concat(rule.Groups.SelectMany(g => g.Members)).Any(id => !activeCustomers.Contains(id) && (offer.Enabled || !previousCustomers.Contains(id))))
            throw new InvalidOperationException("A selected customer is missing or inactive.");
        foreach (var id in offer.ProductIds.Concat(rule.RewardProducts).Concat(rule.Bundle.SelectMany(b => b.Products)).Distinct())
        {
            var product = products.Products.SingleOrDefault(p => p.Id == id) ?? throw new InvalidOperationException("A selected product no longer exists.");
            if (!product.Active && (offer.Enabled || !previousTargets.Contains(id))) throw new InvalidOperationException(product.Name + " is inactive.");
            if (rule.Scope == OfferScope.Product && rule.Reward is RewardKind.FixedDiscount or RewardKind.FixedPrice && offer.Value > product.Price)
                throw new InvalidOperationException("The reward exceeds " + product.Name + "'s selling price.");
        }
        foreach (var part in rule.Bundle)
            if (part.Quantity != decimal.Truncate(part.Quantity) && part.Products.Any(id => !QuantityRules.Fractional(products.Products.Single(p => p.Id == id).Unit)))
                throw new InvalidOperationException("Fractional bundle requirements are only available for kg, g, L or ml products.");
        if (rule.Coupons.Any(c => catalog.Offers.Any(other => other.Id != offer.Id && PromotionRules.For(other).Coupons.Any(x => PricingEngine.NormalizeCoupon(x.Code) == PricingEngine.NormalizeCoupon(c.Code)))))
            throw new InvalidOperationException("A coupon code is already assigned to another offer.");
        // Overlapping exclusive offers are valid: the engine selects the best eligible benefit.
        var updated = catalog with { Offers = prior == null ? [.. catalog.Offers, offer] : catalog.Offers.Select(o => o.Id == offer.Id ? offer : o).ToArray(), Revision = checked(catalog.Revision + 1) };
        if (identities != null)
        {
            var customerIds = doc.Get("customers", () => new CustomerData([], [], 100, 1249)).Customers.Select(c => c.Id).ToHashSet();
            if (identities.Any(i => !customerIds.Contains(i.CustomerId) || i.Birthday > DateTime.Today) || identities.Select(i => i.CustomerId).Distinct().Count() != identities.Length)
                throw new InvalidOperationException("Birthday eligibility data is invalid.");
            doc.Set("promotion-identities", identities);
        }
        doc.Set("promotions", updated);
        RecordChange(doc, prior, offer, prior == null ? "Created" : prior.Enabled != offer.Enabled ? (offer.Enabled ? "Activated" : "Deactivated") : "Updated", updated.Revision);
        return updated;
    });
    internal static bool Remove(Guid id, long expectedRevision) => LocalPosStore.Update(doc =>
    {
        OperationAccess.Require(Permission.Offers);
        var current = From(doc);
        if (current.Revision != expectedRevision) throw new InvalidOperationException("Offers changed. Refresh and try again.");
        if (!current.Offers.Any(o => o.Id == id)) throw new InvalidOperationException("This offer no longer exists.");
        var prior = current.Offers.Single(o => o.Id == id);
        var used = doc.Get("promotion-redemptions", () => Array.Empty<PromotionRedemption>()).Any(u => u.OfferId == id) ||
            doc.Get("receipts", () => Array.Empty<CompletedReceipt>()).Any(r => r.Pricing.Lines.Any(l => l.OfferId == id) || r.Pricing.Applied.Any(a => a.OfferId == id));
        var next = used ? current.Offers.Select(o => o.Id == id ? o with { Enabled = false } : o).ToArray()
            : current.Offers.Where(o => o.Id != id).ToArray();
        var revision = checked(current.Revision + 1);
        doc.Set("promotions", current with { Offers = next, Revision = revision });
        RecordChange(doc, prior, used ? prior with { Enabled = false } : null, used ? "Archived" : "Removed", revision);
        return used;
    });
    private static void RecordChange(PosDocument doc, Promotion? before, Promotion? after, string action, long revision)
    {
        var history = doc.Get("promotion-audit-v1", () => Array.Empty<PromotionChange>());
        doc.Set("promotion-audit-v1", history.Append(new PromotionChange(Guid.NewGuid(), (after ?? before)!.Id,
            action, LocalPosStore.CurrentOperator, DateTimeOffset.UtcNow, revision, before, after)).ToArray());
    }
    internal static PromotionChange[] History(Guid offerId)
    {
        OperationAccess.Require(Permission.Offers);
        return LocalPosStore.Read("promotion-audit-v1", () => Array.Empty<PromotionChange>()).Where(a => a.OfferId == offerId).ToArray();
    }
    private sealed record Snapshot(ProductCatalog Products, PromotionCatalog Promotions, CustomerData Customers, PromotionRedemption[] Usage, PromotionIdentity[] Identities);
    private static Snapshot? cache; private static string? stamp;
    private static Snapshot SnapshotFrom(PosDocument doc) => new(doc.Get("products", () => new ProductCatalog([], [])), From(doc),
        doc.Get("customers", () => new CustomerData([], [], 100, 1249)), doc.Get("promotion-redemptions", () => Array.Empty<PromotionRedemption>()),
        doc.Get("promotion-identities", () => Array.Empty<PromotionIdentity>()));
    private static PromotionContext Context(Snapshot s, Guid? customer, string payment, string[] coupons)
    {
        if (customer.HasValue && !s.Customers.Customers.Any(c => c.Id == customer && c.Active))
            throw new InvalidOperationException("Select an active customer before applying offers.");
        return new()
        {
        CustomerId = customer, Payment = payment, Coupons = coupons.Select(PricingEngine.NormalizeCoupon).Distinct().ToArray(),
        LoyaltyMember = customer.HasValue && s.Customers.LoyaltyEnabled,
        FirstPurchase = customer.HasValue && !s.Customers.Purchases.Any(p => p.CustomerId == customer && !p.Receipt.StartsWith("DEMO-",StringComparison.OrdinalIgnoreCase)),
        Birthday = s.Identities.FirstOrDefault(i => i.CustomerId == customer)?.Birthday, Redemptions = s.Usage
        // No payment provider exists: generic Card is deliberately never treated as verified bank evidence.
        };
    }
    private static readonly object cacheLock = new();
    private static Snapshot Cached()
    {
        lock (cacheLock)
        {
            var latest = LocalPosStore.Stamp;
            if (cache == null || latest != stamp) { cache = LocalPosStore.ReadDocument(SnapshotFrom); stamp = latest; }
            return cache;
        }
    }
    internal static CustomerData CheckoutCustomers => Cached().Customers;
    internal static SaleQuote Quote(PricingInput[] inputs, decimal billDiscount, Guid? customer = null, string payment = "Cash", string[]? coupons = null)
    {
        var snapshot = Cached();
        return PricingEngine.Quote(inputs, billDiscount, snapshot.Products, snapshot.Promotions, DateTimeOffset.UtcNow, Context(snapshot, customer, payment, coupons ?? []));
    }
    internal static PromotionIdentity[] Identities() => LocalPosStore.Read("promotion-identities", () => Array.Empty<PromotionIdentity>());
    internal static PromotionRedemption[] Usage() => LocalPosStore.Read("promotion-redemptions", () => Array.Empty<PromotionRedemption>());
    internal static CompletedReceipt[] Receipts() => LocalPosStore.Read("receipts", () => Array.Empty<CompletedReceipt>());
    internal static void Commit(PosDocument doc, SaleQuote expected, decimal total, string payment, int number, Guid operation, Guid? customer)
    {
        var snapshot = SnapshotFrom(doc);
        var actual = PricingEngine.Quote(expected.Inputs, expected.RequestedBillDiscount, snapshot.Products, snapshot.Promotions,
            DateTimeOffset.UtcNow, Context(snapshot, customer, payment, expected.Context?.Coupons ?? []));
        if (total != actual.Total || PricingEngine.Signature(expected) != PricingEngine.Signature(actual))
            throw new InvalidOperationException("Prices or offers changed. Review the updated bill and confirm the sale again.");
        var receipts = doc.Get("receipts", () => Array.Empty<CompletedReceipt>());
        if (receipts.Any(r => r.OperationId == operation)) throw new InvalidOperationException("This receipt operation was already saved.");
        var usage = snapshot.Usage;
        if (usage.Any(u => u.OperationId == operation)) throw new InvalidOperationException("This promotion operation was already saved.");
        doc.Set("promotion-redemptions", usage.Concat(actual.Applied.Select(a => new PromotionRedemption(operation, a.OfferId, customer, a.Coupon, a.Uses, a.Discount, a.BonusPoints, DateTimeOffset.UtcNow))).ToArray());
        doc.Set("receipts", receipts.Append(new CompletedReceipt(number, operation, TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone(From(doc))), customer, payment,
            InventoryCatalog.CurrentOperator, actual)).ToArray());
    }
}
