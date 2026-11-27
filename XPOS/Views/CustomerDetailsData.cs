using Xpos.UI.Models;

namespace Xpos.UI.Views;

internal sealed record CustomerLoyaltyRow(DateTime At, string Reference, string Operation, long Change, long? Balance, string? Details = null);

internal static class CustomerDetailsData
{
    // DEMO- is the existing preview generator's namespace; never rewrite these stored records.
    internal static bool IsPreview(string reference) => reference.StartsWith("DEMO-", StringComparison.OrdinalIgnoreCase);
    internal static CustomerPurchase[] Purchases(CustomerData data, Guid customer, bool preview = false) => data.Purchases
        .Where(p => p.CustomerId == customer && IsPreview(p.Receipt) == preview)
        .OrderByDescending(p => p.At).ThenByDescending(p => p.Receipt).ToArray();

    internal static CustomerLoyaltyRow[] Loyalty(CustomerData data, Guid customer)
    {
        var recorded = data.LoyaltyHistory.Where(p => p.CustomerId == customer && !IsPreview(p.Reference)).ToArray();
        var references = recorded.Where(p => p.Operation == "Earned").Select(p => p.Reference).ToHashSet(StringComparer.Ordinal);
        return recorded.Select(p => new CustomerLoyaltyRow(p.At, p.Reference, p.Operation, p.Change, p.BalanceAfter, string.Join(" · ", new[]{p.Operator,p.Reason,p.ExpiresAt.HasValue?$"Expires {p.ExpiresAt:dd MMM yyyy HH:mm}":null}.Where(v=>!string.IsNullOrWhiteSpace(v)))))
            .Concat(Purchases(data, customer).Where(p => p.Points != 0 && !references.Contains(p.Receipt))
                .Select(p => new CustomerLoyaltyRow(p.At, p.Receipt, "Earned", p.Points, null)))
            .OrderByDescending(p => p.At).ThenByDescending(p => p.Reference).ToArray();
    }
}
