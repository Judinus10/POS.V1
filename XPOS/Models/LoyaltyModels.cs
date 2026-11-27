namespace Xpos.UI.Models;

public record LoyaltyTransaction(Guid Id, Guid CustomerId, DateTime At, string Reference, string Operation,
    long Change, long BalanceAfter, Guid SaleOperationId)
{
    public string? Operator { get; init; }
    public string? Reason { get; init; }
    public DateTime? ExpiresAt { get; init; }
}

