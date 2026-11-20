using System.IO;
using System.Text.Json;

namespace Xpos.UI.Models;

internal static class PromotionStore
{
    internal static PromotionCatalog Empty() => new([], StoreTimeZone().Id);
    internal static TimeZoneInfo StoreTimeZone()
    {
        var settings = Path.Combine(LocalPosStore.DirectoryPath, "settings.json");
        if (File.Exists(settings))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(settings));
            if (json.RootElement.TryGetProperty("TimeZoneId", out var id) && id.GetString() is string configured && configured.Length > 0)
                return TimeZoneInfo.FindSystemTimeZoneById(configured);
        }
        return TimeZoneInfo.Local;
    }
    private static PromotionCatalog Validate(PromotionCatalog catalog)
    {
        if (catalog.Offers == null || string.IsNullOrWhiteSpace(catalog.TimeZoneId) || catalog.Revision < 0 || catalog.Offers.Any(o => o == null) ||
            catalog.Offers.Select(o => o.Id).Distinct().Count() != catalog.Offers.Length ||
            catalog.Offers.Any(o => o.Id == Guid.Empty || string.IsNullOrWhiteSpace(o.Name) || o.ProductIds == null || o.ProductIds.Length == 0 ||
                o.ProductIds.Distinct().Count() != o.ProductIds.Length || o.Ends <= o.Starts || o.Value <= 0 || !Enum.IsDefined(o.Kind) ||
                o.Kind == PromotionKind.Percentage && o.Value > 100 || o.Kind == PromotionKind.FixedAmount && PricingEngine.Money(o.Value) != o.Value))
            throw new InvalidOperationException("Stored offers contain invalid data. Restore the local data before continuing.");
        _ = Zone(catalog); return catalog;
    }
    private static PromotionCatalog From(PosDocument doc) => Validate(doc.Get("promotions", Empty));
    internal static PromotionCatalog Read() => Validate(LocalPosStore.Read("promotions", Empty));
    internal static TimeZoneInfo Zone(PromotionCatalog catalog) => TimeZoneInfo.FindSystemTimeZoneById(catalog.TimeZoneId);
    internal static DateTimeOffset ToInstant(DateTime date, TimeSpan time, TimeZoneInfo zone)
    {
        if (time < TimeSpan.Zero || time >= TimeSpan.FromDays(1)) throw new InvalidOperationException("Enter a time from 00:00 to 23:59.");
        var local = DateTime.SpecifyKind(date.Date + time, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local)) throw new InvalidOperationException("This local time is ambiguous or unavailable. Choose another time.");
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
    internal static PromotionCatalog Save(Promotion offer, long expectedRevision) => LocalPosStore.Update(doc =>
    {
        var catalog = From(doc);
        if (catalog.Revision != expectedRevision) throw new InvalidOperationException("Offers changed elsewhere. Reopen this dialog before saving.");
        var prior = catalog.Offers.FirstOrDefault(o => o.Id == offer.Id);
        var products = doc.Get("products", () => new ProductCatalog([], []));
        if (offer.Id == Guid.Empty || string.IsNullOrWhiteSpace(offer.Name) || offer.ProductIds.Length == 0 ||
            offer.ProductIds.Distinct().Count() != offer.ProductIds.Length || offer.Ends <= offer.Starts ||
            offer.Value <= 0 || offer.Kind == PromotionKind.FixedAmount && PricingEngine.Money(offer.Value) != offer.Value || !Enum.IsDefined(offer.Kind) ||
            offer.Kind == PromotionKind.Percentage && offer.Value > 100)
            throw new InvalidOperationException("Enter a name, products, a valid discount and an end time after the start time.");
        if (offer.Enabled && offer.Ends <= DateTimeOffset.UtcNow && (prior == null || !prior.Enabled))
            throw new InvalidOperationException("Update the validity period before activating an expired offer.");
        foreach (var id in offer.ProductIds)
        {
            var product = products.Products.SingleOrDefault(p => p.Id == id) ?? throw new InvalidOperationException("A selected product no longer exists.");
            if (!product.Active && (prior == null || !prior.ProductIds.Contains(id))) throw new InvalidOperationException($"{product.Name} is inactive.");
            if (offer.Kind == PromotionKind.FixedAmount && offer.Value > product.Price &&
                (prior == null || prior.Kind != offer.Kind || prior.Value != offer.Value || !prior.ProductIds.Contains(id) || !prior.Enabled && offer.Enabled)) throw new InvalidOperationException($"The fixed discount exceeds {product.Name}'s selling price.");
            var conflict = catalog.Offers.FirstOrDefault(o => o.Id != offer.Id && o.Enabled && offer.Enabled && o.ProductIds.Contains(id) && offer.Starts < o.Ends && o.Starts < offer.Ends);
            if (conflict != null) throw new InvalidOperationException($"{product.Name} overlaps offer '{conflict.Name}'. Change its products or dates.");
        }
        var updated = catalog with { Offers = prior == null ? [.. catalog.Offers, offer] : catalog.Offers.Select(o => o.Id == offer.Id ? offer : o).ToArray(), Revision = checked(catalog.Revision + 1) };
        doc.Set("promotions", updated); return updated;
    });
    internal static bool Remove(Guid id, long expectedRevision) => LocalPosStore.Update(doc =>
    {
        var current = From(doc);
        if (current.Revision != expectedRevision) throw new InvalidOperationException("Offers changed. Refresh and try again.");
        if (!current.Offers.Any(o => o.Id == id)) throw new InvalidOperationException("This offer no longer exists.");
        var used = doc.Get("receipts", () => Array.Empty<CompletedReceipt>()).Any(r => r.Pricing.Lines.Any(l => l.OfferId == id));
        var next = used ? current.Offers.Select(o => o.Id == id ? o with { Enabled = false } : o).ToArray()
            : current.Offers.Where(o => o.Id != id).ToArray();
        doc.Set("promotions", current with { Offers = next, Revision = checked(current.Revision + 1) }); return used;
    });
    internal static SaleQuote Quote(PricingInput[] inputs, decimal billDiscount) => LocalPosStore.Update(doc =>
        PricingEngine.Quote(inputs, billDiscount, doc.Get("products", () => new ProductCatalog([], [])), From(doc), DateTimeOffset.UtcNow));
    internal static CompletedReceipt[] Receipts() => LocalPosStore.Read("receipts", () => Array.Empty<CompletedReceipt>());
    internal static void Commit(PosDocument doc, SaleQuote expected, decimal total, string payment, int number, Guid operation, Guid? customer)
    {
        var actual = PricingEngine.Quote(expected.Inputs, expected.RequestedBillDiscount,
            doc.Get("products", () => new ProductCatalog([], [])), From(doc), DateTimeOffset.UtcNow);
        if (total != actual.Total || PricingEngine.Signature(expected) != PricingEngine.Signature(actual))
            throw new InvalidOperationException("Prices or offers changed. Review the updated bill and confirm the sale again.");
        var receipts = doc.Get("receipts", () => Array.Empty<CompletedReceipt>());
        if (receipts.Any(r => r.OperationId == operation)) throw new InvalidOperationException("This receipt operation was already saved.");
        doc.Set("receipts", receipts.Append(new CompletedReceipt(number, operation, TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone(From(doc))), customer, payment,
            InventoryCatalog.CurrentOperator, actual)).ToArray());
    }
}
