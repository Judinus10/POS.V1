using System.Windows.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private readonly CheckBox showPreview = new() { Content = "Show UI Preview examples · examples never affect Checkout or saved data", IsChecked = false, Margin = new System.Windows.Thickness(0, 0, 0, 10) };
    private Promotion[]? previewOffers;
    private ProductCatalog? previewProducts;
    private Promotion[] PreviewOffers { get { if (previewOffers == null) CreatePreview(); return previewOffers!; } }
    private void CreatePreview()
    {
        var existing = InventoryCatalog.Read().Products; var samples = new List<ProductRecord>();
        ProductRecord Product(string name, string unit, decimal price, string category, string match)
        {
            var found = existing.FirstOrDefault(p => p.Name.Contains(match, StringComparison.OrdinalIgnoreCase));
            // Existing demo catalog values are copied, never changed. Missing entries live in this private preview catalog only.
            var p = found ?? new ProductRecord(name, "PREVIEW-" + samples.Count, "PREVIEW", category, unit, 0, price, 100, true);
            samples.Add(p); return p;
        }
        var milk = Product("Milk Powder 400 g", "Pack", 1250, "Dairy", "Milk Powder");
        var rice = Product("Rice", "Kg", 320, "Grocery", "Rice");
        var soap = Product("Soap", "Piece", 150, "Household", "Soap");
        var flour = Product("Cake Flour", "Kg", 500, "Grocery", "Cake Flour");
        var sugar = Product("Sugar", "Kg", 280, "Grocery", "Sugar");
        var butter = Product("Butter", "Kg", 2000, "Dairy", "Butter");
        previewProducts = new(samples.DistinctBy(p => p.Id).ToArray(), []);
        var now = DateTimeOffset.Now;
        Promotion Make(string name, Guid[] products, decimal value, PromotionRules rules) => new(Guid.NewGuid(), name, products, PromotionKind.Percentage, value, now.AddDays(-1), now.AddDays(7)) { Rules = rules };
        previewOffers = [ Make("Milk Powder Special", [milk.Id], 10, new() { Scope = OfferScope.Product }),
            Make("Rice Bulk Deal", [rice.Id], 5, new() { Scope = OfferScope.Weight, MinimumWeightKg = 1, StrictThreshold = true }),
            Make("Soap Family Pack", [soap.Id], 10, new() { Scope = OfferScope.Quantity, MinimumQuantity = 3 }),
            Make("Christmas Baking Bundle", [], 1500, new() { Scope = OfferScope.Bundle, Reward = RewardKind.FixedPrice, Description = "Cake flour + sugar + butter · preview only", Bundle = [new([flour.Id], 1), new([sugar.Id], 1), new([butter.Id], .5m)] }) with { Starts = now.AddDays(3), Ends = now.AddDays(10) },
            Make("Weekend Shopping", [], 1000, new() { Scope = OfferScope.Cart, Reward = RewardKind.FixedDiscount, MinimumSpend = 10000, Weekdays = [DayOfWeek.Saturday, DayOfWeek.Sunday] }),
            Make("Card Payment Special", [], 5, new() { Scope = OfferScope.Payment, PaymentMethods = ["Card"] }),
            Make("Bakery Festival", [], 15, new() { Scope = OfferScope.Category, Categories = ["Bakery"] }) with { Enabled = false },
            Make("Buy 2 Get 1 Free", [soap.Id], 100, new() { Scope = OfferScope.BuyGet, BuyQuantity = 2, RewardQuantity = 1 }) with { Starts = now.AddDays(-10), Ends = now.AddDays(-2) } ];
    }
    private string ProductNames(Promotion offer, IEnumerable<Guid> ids)
    {
        if (PreviewOffers.Any(p => p.Id == offer.Id)) return string.Join(", ", previewProducts!.Products.Where(p => ids.Contains(p.Id)).Select(p => p.Name));
        return string.Join(", ", readProducts().Where(p => ids.Contains(p.Id)).Select(p => p.Name));
    }
}
