using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private static string OfferSummary(Promotion o)
    {
        var r = PromotionRules.For(o);
        var reward = r.Reward switch { RewardKind.Percentage => $"{o.Value:0.##}% off", RewardKind.FixedPrice => $"LKR {o.Value:N2} fixed price", RewardKind.BonusPoints => $"{o.Value:0} bonus points", _ => $"LKR {o.Value:N2} off" };
        return reward + (r.MinimumSpend > 0 ? $" · spend ≥ LKR {r.MinimumSpend:N2}" : "") + (r.MinimumQuantity > 0 ? $" · qty {(r.StrictThreshold ? ">" : "≥")} {r.MinimumQuantity:0.###}" : "") +
            (r.MinimumWeightKg > 0 ? $" · {(r.StrictThreshold ? ">" : "≥")} {r.MinimumWeightKg:0.###} kg" : "") + (r.MinimumVolumeL > 0 ? $" · {(r.StrictThreshold ? ">" : "≥")} {r.MinimumVolumeL:0.###} L" : "");
    }
    private void DescribeOffer(Panel panel, Promotion offer, bool preview)
    {
        var r = PromotionRules.For(offer); Section(panel, offer.Name); Help(panel, r.Description);
        Help(panel, $"{r.Scope} · {OfferSummary(offer)}\nReference: {r.Reference}\n{Local(offer.Starts):f} – {Local(offer.Ends):f} (end exclusive; {catalog.TimeZoneId})\nStatus: {offer.Status(DateTimeOffset.UtcNow)}");
        if (PreviewOffers.Any(p => p.Id == offer.Id)) Help(panel, "UI PREVIEW ONLY · products and offers are isolated from saved records. Targets: " + ProductNames(offer, offer.ProductIds));
        var products = readProducts(); foreach (var p in products.Where(p => offer.ProductIds.Contains(p.Id)))
            Help(panel, p.Name + $" · Original unit price LKR {p.Price:N2}");
        Help(panel, "Categories: " + string.Join(", ", r.Categories) + "\nPayment: " + (r.PaymentMethods.Length == 0 ? "Any" : string.Join(", ", r.PaymentMethods)));
        foreach (var part in r.Bundle) Help(panel, $"{(part.Optional ? "Optional" : "Required")} {part.Quantity:0.###} × " + ProductNames(offer, part.Products));
        if (r.Scope == OfferScope.BuyGet) Help(panel, $"Buy {r.BuyQuantity} + reward {r.RewardQuantity}; rewards must be present in cart.");
        Help(panel, $"Maximum discount: {(r.MaximumDiscount == 0 ? "uncapped" : $"LKR {r.MaximumDiscount:N2}")}\nTier basis: {r.TierBasis} · " + string.Join("; ", r.Tiers.Select(t => $"{t.Threshold} → {t.Value}")));
        Help(panel, $"Customer IDs: {string.Join(", ", r.Customers)}\nGroups: {string.Join(", ", r.Groups.Select(g => g.Name + " (" + g.Members.Length + ")"))}\nLoyalty: {r.LoyaltyMember} · First purchase: {r.FirstPurchase} · Birthday: {r.Birthday}");
        Help(panel, $"Weekdays: {(r.Weekdays.Length == 0 ? "Every day" : string.Join(", ", r.Weekdays))}\nDaily window: {r.DailyStart?.ToString() ?? "none"} – {r.DailyEnd?.ToString() ?? "none"}\nTotal limit: {r.TotalLimit} · Per-customer: {r.CustomerLimit} · Per-transaction: {r.TransactionLimit} (0 means unlimited where allowed)\nPriority: {r.Priority} · {(r.Stackable ? "Stackable on remaining net; bundle units cannot be reused" : "Exclusive; highest monetary benefit")}");
        foreach (var c in r.Coupons) Help(panel, $"Coupon {c.Code} · Total {c.TotalLimit} · Per-customer {c.PerCustomerLimit}");
        if (r.Bank.Length > 0) Help(panel, $"Bank {r.Bank}: INTEGRATION REQUIRED. This POS has no trusted bank verification; generic Card never qualifies.");
        if (r.Birthday) Help(panel, "A recorded birthday is required; customers without birthday evidence do not qualify.");
        if (!PreviewOffers.Any(p => p.Id == offer.Id))
        {
            var usage = PromotionStore.Usage().Where(u => u.OfferId == offer.Id).ToArray();
            var uses = usage.Sum(u => u.Uses);
            Section(panel, "Redemption history");
            Help(panel, $"Recorded uses: {uses} · Remaining: {(r.TotalLimit == 0 ? "Unlimited" : Math.Max(0, r.TotalLimit - uses).ToString())}\nDiscount granted: LKR {usage.Sum(u => u.Discount):N2} · Bonus points: {usage.Sum(u => (long)u.BonusPoints):N0}");
            foreach (var coupon in r.Coupons)
            {
                var redeemed = usage.Where(u => u.Coupon == PricingEngine.NormalizeCoupon(coupon.Code)).Sum(u => u.Uses);
                Help(panel, $"{coupon.Code}: {redeemed} used · {(coupon.TotalLimit == 0 ? "Unlimited" : Math.Max(0, coupon.TotalLimit - redeemed).ToString())} remaining");
            }
            Section(panel, "Recent offer changes");
            var changes = PromotionStore.History(offer.Id).OrderByDescending(a => a.Revision).Take(5).ToArray();
            if (changes.Length == 0) Help(panel, "No change history recorded yet.");
            foreach (var change in changes) Help(panel, $"{Local(change.At):g} · {change.Action} · {change.Operator}");
        }
        if (preview)
        {
            var source = InventoryCatalog.Read();
            var sample = source.Products.Where(p => p.Active && (offer.ProductIds.Length == 0 || offer.ProductIds.Contains(p.Id))).Take(20).Select((p, i) => new PricingInput(i, p.Id, p.Barcode, p.Name, p.Category, 1, p.Price)).ToArray();
            var quote = PricingEngine.Quote(sample, 0, source, new([offer], catalog.TimeZoneId), DateTimeOffset.UtcNow);
            Section(panel, "Illustrative cart preview"); Help(panel, "One unit of up to 20 eligible active products; no customer, Cash payment, current time. Conditional offers may need a different cart to qualify. Nothing is saved.");
            foreach (var l in quote.Lines) Help(panel, $"{l.Name}: original LKR {l.OriginalUnitPrice:N2} · discount LKR {l.DiscountAmount:N2} · final LKR {l.FinalLineTotal:N2}");
            Help(panel, $"Preview discount LKR {quote.Discount:N2} · final LKR {quote.Total:N2}");
        }
    }
}
