using System.Text.Json;

namespace Xpos.UI.Models;

public static class PricingEngine
{
    public static decimal Money(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    public static SaleQuote Quote(PricingInput[] inputs, decimal billDiscount, ProductCatalog products,
        PromotionCatalog promotions, DateTimeOffset now)
    {
        if (billDiscount < 0 || inputs.Any(p => p.Quantity is < 1 or > 999 || p.OriginalPrice < 0 || p.ManualDiscount < 0) ||
            inputs.Select(p => p.Key).Distinct().Count() != inputs.Length) throw new InvalidOperationException("Invalid bill quantities or discounts.");
        var lines = inputs.Select(input =>
        {
            var product = input.ProductId.HasValue ? products.Products.FirstOrDefault(p => p.Id == input.ProductId) : null;
            if (input.ProductId.HasValue && product == null) throw new InvalidOperationException("A product no longer exists. Refresh Checkout.");
            var price = Money(product?.Price ?? input.OriginalPrice);
            var eligible = promotions.Offers.Where(o => product is { Active: true } && o.ProductIds.Contains(product.Id) && o.Status(now) == "Active").ToArray();
            if (eligible.Length > 1) throw new InvalidOperationException("Conflicting promotions exist. Resolve the offers before selling this product.");
            var offer = input.ManualOverride ? null : eligible.SingleOrDefault();
            var original = price * input.Quantity;
            var final = input.ManualOverride ? Math.Max(0, original - Money(input.ManualDiscount)) : (offer?.UnitPrice(price) ?? price) * input.Quantity;
            return new PricedLine(input.Key, input.ProductId, input.Barcode, product?.Name ?? input.Name,
                product?.Category ?? input.Category, input.Quantity, price, offer?.Id, offer?.Name, offer?.Kind, offer?.Value ?? 0,
                Money(final / input.Quantity), Money(original - final), Money(final), input.ManualOverride);
        }).ToArray();
        var subtotal = lines.Sum(p => p.OriginalUnitPrice * p.Quantity);
        var afterItems = lines.Sum(p => p.FinalLineTotal);
        var bill = Math.Min(afterItems, Money(billDiscount));
        return new(inputs, billDiscount, lines, subtotal, subtotal - afterItems, bill, Money(afterItems - bill));
    }
    public static string Signature(SaleQuote quote) => JsonSerializer.Serialize(new { quote.Lines, quote.Subtotal, quote.ItemDiscount, quote.BillDiscount, quote.Total });
}
