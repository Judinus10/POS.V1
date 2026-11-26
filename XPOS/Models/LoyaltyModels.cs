namespace Xpos.UI.Models;

public record LoyaltyTransaction(Guid Id, Guid CustomerId, DateTime At, string Reference, string Operation,
    long Change, long BalanceAfter, Guid SaleOperationId);

