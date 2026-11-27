namespace Xpos.UI.Models;

public enum OfferScope { Product, Quantity, Weight, Volume, BuyGet, Bundle, Category, Cart, Payment, Customer, Coupon }
public enum RewardKind { Percentage, FixedDiscount, FixedPrice, BonusPoints }
public enum ThresholdBasis { Quantity, WeightKg, VolumeL, Spend }
public record PromotionTier(decimal Threshold, decimal Value);
public record BundlePart(Guid[] Products, decimal Quantity, bool Optional = false);
public record CouponRule(string Code, int TotalLimit = 0, int PerCustomerLimit = 0);
public record CustomerGroup(string Name, Guid[] Members);
public record PromotionRules
{
    public OfferScope Scope { get; init; }
    public RewardKind Reward { get; init; }
    public string Description { get; init; } = "";
    public string Reference { get; init; } = "";
    public string[] Categories { get; init; } = [];
    public decimal MinimumQuantity { get; init; }
    public decimal MinimumWeightKg { get; init; }
    public decimal MinimumVolumeL { get; init; }
    public decimal MinimumSpend { get; init; }
    public bool StrictThreshold { get; init; }
    public ThresholdBasis TierBasis { get; init; }
    public PromotionTier[] Tiers { get; init; } = [];
    public decimal MaximumDiscount { get; init; }
    public BundlePart[] Bundle { get; init; } = [];
    public decimal BuyQuantity { get; init; } = 2;
    public decimal RewardQuantity { get; init; } = 1;
    public Guid[] RewardProducts { get; init; } = [];
    public string[] PaymentMethods { get; init; } = [];
    public string Bank { get; init; } = "";
    public Guid[] Customers { get; init; } = [];
    public CustomerGroup[] Groups { get; init; } = [];
    public bool Birthday { get; init; }
    public bool LoyaltyMember { get; init; }
    public bool FirstPurchase { get; init; }
    public CouponRule[] Coupons { get; init; } = [];
    public DayOfWeek[] Weekdays { get; init; } = [];
    public TimeSpan? DailyStart { get; init; }
    public TimeSpan? DailyEnd { get; init; }
    public int TotalLimit { get; init; }
    public int CustomerLimit { get; init; }
    public int TransactionLimit { get; init; } = 1;
    public int Priority { get; init; }
    public bool Stackable { get; init; }
    public static PromotionRules For(Promotion p) => p.Rules ?? new() { Scope = OfferScope.Product,
        Reward = p.Kind == PromotionKind.Percentage ? RewardKind.Percentage : RewardKind.FixedDiscount };
}
public record PromotionRedemption(Guid OperationId, Guid OfferId, Guid? CustomerId, string? Coupon, int Uses, decimal Discount, int BonusPoints, DateTimeOffset At);
public record PromotionChange(Guid Id, Guid OfferId, string Action, string Operator, DateTimeOffset At, long Revision, Promotion? Before, Promotion? After);
public record PromotionContext
{
    public Guid? CustomerId { get; init; }
    public string Payment { get; init; } = "Cash";
    public string[] Coupons { get; init; } = [];
    public DateTime? Birthday { get; init; }
    public bool LoyaltyMember { get; init; }
    public bool FirstPurchase { get; init; }
    public string? VerifiedBank { get; init; }
    public PromotionRedemption[] Redemptions { get; init; } = [];
}
public record DiscountAllocation(int LineKey, decimal Amount);
public record AppliedPromotion(Guid OfferId, string Name, string Reason, int Uses, string? Coupon, decimal Discount, int BonusPoints, DiscountAllocation[] Allocations)
{
    public Promotion? Definition { get; init; }
}
public record PromotionIdentity(Guid CustomerId, DateTime? Birthday);
public static class QuantityRules
{
    public static bool Fractional(string unit) => new[] { "kg", "g", "l", "ml" }.Contains(unit.Trim().ToLowerInvariant());
    public static bool Valid(decimal value, string unit) => value > 0 && value <= 999999 && decimal.Round(value, 3) == value && (Fractional(unit) || decimal.Truncate(value) == value);
    public static decimal Weight(decimal qty, string unit) => unit.Trim().ToLowerInvariant() switch { "kg" => qty, "g" => qty / 1000m, _ => 0 };
    public static decimal Volume(decimal qty, string unit) => unit.Trim().ToLowerInvariant() switch { "l" => qty, "ml" => qty / 1000m, _ => 0 };
}
