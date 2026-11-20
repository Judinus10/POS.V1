using System.Text.RegularExpressions;
namespace Xpos.UI.Models;

public static class PromotionValidation
{
    public static Dictionary<string, string> Errors(Promotion o)
    {
        var e = new Dictionary<string, string>(); var r = PromotionRules.For(o);
        if (o.Id == Guid.Empty || string.IsNullOrWhiteSpace(o.Name) || o.Name.Length > 120) e["Name"] = "Enter an offer name (up to 120 characters).";
        if (o.ProductIds.Distinct().Count() != o.ProductIds.Length || !Enum.IsDefined(o.Kind)) e["Targets"] = "Remove duplicate product targets and choose a valid discount type.";
        if (r.Reward is RewardKind.FixedDiscount or RewardKind.FixedPrice && PricingEngine.Money(o.Value) != o.Value) e["Value"] = "Currency rewards support at most two decimal places.";
        if (o.Ends <= o.Starts) e["Start"] = "End must be after start.";
        if (!Enum.IsDefined(r.Scope) || !Enum.IsDefined(r.Reward) || !Enum.IsDefined(r.TierBasis) || r.Weekdays.Any(d => !Enum.IsDefined(d))) e["Type"] = "Choose an offer and reward type.";
        if (o.Value < 0 || r.Reward != RewardKind.FixedPrice && o.Value == 0 || r.Reward == RewardKind.Percentage && o.Value > 100 ||
            r.Reward == RewardKind.BonusPoints && (decimal.Truncate(o.Value) != o.Value || o.Value > 1000000)) e["Value"] = "Enter a valid positive reward; percentages cannot exceed 100.";
        if (r.Scope is OfferScope.Product or OfferScope.Quantity or OfferScope.Weight or OfferScope.Volume or OfferScope.BuyGet && o.ProductIds.Length == 0) e["Targets"] = "Select eligible products.";
        if (r.Scope == OfferScope.Category && r.Categories.Length == 0) e["Targets"] = "Select at least one category.";
        if (r.Groups.Any(g => string.IsNullOrWhiteSpace(g.Name) || g.Members.Length == 0 || g.Members.Distinct().Count() != g.Members.Length) || r.Groups.Select(g => g.Name.Trim().ToUpperInvariant()).Distinct().Count() != r.Groups.Length)
            e["Group"] = "Groups need unique names and at least one customer.";
        if (r.Scope == OfferScope.Payment && r.PaymentMethods.Length == 0) e["Payment"] = "Choose eligible payment methods.";
        if (r.Bank.Length > 0 && !r.PaymentMethods.Contains("Card", StringComparer.OrdinalIgnoreCase)) e["Payment"] = "Bank rules require Card. They remain integration-required and cannot apply to unverified card payments.";
        if (r.MinimumQuantity < 0) e["MinQty"] = "Quantity threshold cannot be negative.";
        if (r.MinimumWeightKg < 0) e["Weight"] = "Weight threshold cannot be negative.";
        if (r.MinimumVolumeL < 0) e["Volume"] = "Volume threshold cannot be negative.";
        if (r.MinimumSpend < 0) e["Spend"] = "Minimum spending cannot be negative.";
        if (r.MaximumDiscount < 0 || PricingEngine.Money(r.MaximumDiscount) != r.MaximumDiscount) e["Cap"] = "Enter a nonnegative currency cap with at most two decimals.";
        if (r.Scope == OfferScope.Weight && r.MinimumWeightKg <= 0) e["Weight"] = "Enter a positive kg threshold.";
        if (r.Scope == OfferScope.Volume && r.MinimumVolumeL <= 0) e["Volume"] = "Enter a positive L threshold.";
        if (r.Scope == OfferScope.Bundle && (r.Bundle.Length == 0 || r.Bundle.All(b => b.Optional))) e["Bundle"] = "A bundle needs at least one required group.";
        if (r.Bundle.Any(b => b.Products.Length == 0 || b.Quantity <= 0 || decimal.Round(b.Quantity, 3) != b.Quantity)) e["Bundle"] = "Every bundle group needs products and a positive quantity (up to three decimals).";
        if (r.Scope == OfferScope.BuyGet && (r.BuyQuantity <= 0 || r.RewardQuantity <= 0 || decimal.Truncate(r.BuyQuantity) != r.BuyQuantity || decimal.Truncate(r.RewardQuantity) != r.RewardQuantity)) e["Buy"] = "Buy/get counts must be positive whole numbers.";
        if (r.TotalLimit < 0) e["TotalLimit"] = "Total limit cannot be negative.";
        if (r.CustomerLimit < 0) e["CustomerLimit"] = "Customer limit cannot be negative.";
        if (r.TransactionLimit is < 1 or > 100) e["TransactionLimit"] = "Per-transaction uses must be 1–100.";
        if (r.DailyStart.HasValue != r.DailyEnd.HasValue || r.DailyStart.HasValue && (r.DailyStart == r.DailyEnd || r.DailyStart < TimeSpan.Zero || r.DailyEnd < TimeSpan.Zero || r.DailyStart >= TimeSpan.FromDays(1) || r.DailyEnd >= TimeSpan.FromDays(1))) e["DailyStart"] = "Enter two different daily times from 00:00 to 23:59, or leave both empty.";
        if (r.Tiers.Any(t => t.Threshold <= 0 || t.Value < 0 || (r.Reward is RewardKind.FixedDiscount or RewardKind.FixedPrice && PricingEngine.Money(t.Value) != t.Value) || r.Reward == RewardKind.Percentage && t.Value > 100) || r.Tiers.Select(t => t.Threshold).Distinct().Count() != r.Tiers.Length) e["Tiers"] = "Tiers need unique positive thresholds and valid rewards.";
        if (r.Scope == OfferScope.Coupon && r.Coupons.Length == 0 || r.Coupons.Any(c => !Regex.IsMatch(PricingEngine.NormalizeCoupon(c.Code), "^[A-Z0-9_-]{3,32}$") || c.TotalLimit < 0 || c.PerCustomerLimit < 0) || r.Coupons.Select(c => PricingEngine.NormalizeCoupon(c.Code)).Distinct().Count() != r.Coupons.Length) e["Coupons"] = "Use unique 3–32 character coupon codes (letters, digits, _ or -) and nonnegative limits.";
        return e;
    }
}
