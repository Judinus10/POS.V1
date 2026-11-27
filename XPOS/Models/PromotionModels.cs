namespace Xpos.UI.Models;

public enum PromotionKind { Percentage, FixedAmount }
public record Promotion(Guid Id, string Name, Guid[] ProductIds, PromotionKind Kind, decimal Value,
    DateTimeOffset Starts, DateTimeOffset Ends, bool Enabled = true)
{
    public PromotionRules? Rules { get; init; }
    public string Status(DateTimeOffset now) => !Enabled ? "Inactive" : now < Starts ? "Scheduled" : now >= Ends ? "Expired" : "Active";
    public decimal UnitPrice(decimal original) => PricingEngine.Money(Math.Max(0, Kind == PromotionKind.Percentage
        ? original * (1 - Value / 100m) : original - Value));
}
public record PromotionCatalog(Promotion[] Offers, string TimeZoneId, long Revision = 0);
public record PricingInput(int Key, Guid? ProductId, string Barcode, string Name, string Category, decimal Quantity,
    decimal OriginalPrice, decimal ManualDiscount = 0, bool ManualOverride = false);
public record PricedLine(int Key, Guid? ProductId, string Barcode, string Name, string Category, decimal Quantity,
    decimal OriginalUnitPrice, Guid? OfferId, string? OfferName, PromotionKind? OfferType, decimal OfferValue,
    decimal FinalUnitPrice, decimal DiscountAmount, decimal FinalLineTotal, bool ManualOverride)
{
    public string Unit { get; init; } = "Piece";
}
public record SaleQuote(PricingInput[] Inputs, decimal RequestedBillDiscount, PricedLine[] Lines,
    decimal Subtotal, decimal ItemDiscount, decimal BillDiscount, decimal Total)
{
    public int EngineVersion { get; init; } = 1;
    public PromotionContext? Context { get; init; }
    public AppliedPromotion[] Applied { get; init; } = [];
    public DiscountAllocation[] Payable { get; init; } = [];
    public string[] Notices { get; init; } = [];
    public int BonusPoints => Applied.Sum(a => a.BonusPoints);
    public decimal Discount => ItemDiscount + BillDiscount;
}
public record CompletedReceipt(int Number, Guid OperationId, DateTimeOffset At, Guid? CustomerId, string Payment,
    string Operator, SaleQuote Pricing)
{
    public string BranchId { get; init; } = "local";
    public string? CustomerName { get; init; }
    public string? CustomerPhone { get; init; }
    public SaleProductSnapshot[] Products { get; init; } = [];
    public SalePaymentSnapshot[] Payments { get; init; } = [];
    public decimal? CashReceived { get; init; }
    public decimal? ChangeGiven { get; init; }
    public decimal Tax { get; init; }
    public string? TaxName { get; init; }
    public decimal? TaxRate { get; init; }
    public int? LoyaltyPointsEarned { get; init; }
    public long? LoyaltyBalanceAfter { get; init; }
    public bool Voided { get; init; }
    public string Code => $"RCP-{Number:D6}";
}
