using System.IO;
using System.Text.Json;

namespace Xpos.UI.Models;

public enum PosPlan { Starter, Business, Advanced }

public record Customer(Guid Id, string Name, string Phone, string Email, string Notes, bool AllowMessages)
{
    public bool Active { get; init; } = true;
    public string Address { get; init; } = "";
    public DateTime? JoinedAt { get; init; }
    public string[] Groups { get; init; } = [];

    public override string ToString() => $"{Name}  ·  {Phone}";
}

public record CustomerPurchase(Guid CustomerId, string Receipt, DateTime At, decimal Total, int Points, string Items)
{
    public int? ItemCount { get; init; }
    public string? PaymentMethod { get; init; }
}
public record CustomerMessageDraft(DateTime At, string Channel, string Recipient)
{
    public Guid? CustomerId { get; init; }
    public string? Operator { get; init; }
}
public record PreparedCustomerMessage(string Phone, string Content);
public record CompletedSaleOperation(Guid Id, int Receipt, string Fingerprint);
public record CustomerData(Customer[] Customers, CustomerPurchase[] Purchases, decimal SpendPerPoint, int NextReceipt)
{
    public CompletedSaleOperation[] CompletedSales { get; init; } = [];
    public LoyaltyTransaction[] LoyaltyHistory { get; init; } = [];
    public bool SampleDataAdded { get; init; }
    public bool LoyaltyEnabled { get; init; } = true;
    public bool RoundPointsToNearest { get; init; }
    public int PointsExpiryDays { get; init; }
    public CustomerMessageDraft[] MessageDrafts { get; init; } = [];
}

