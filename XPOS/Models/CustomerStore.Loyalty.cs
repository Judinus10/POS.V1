using Xpos.Application.Security;
using System.IO;
using System.Text.Json;

namespace Xpos.UI.Models;

public sealed partial class CustomerStore
{
    public static long CustomerBalance(CustomerData data, Guid customerId)
    {
        // Legacy purchase earnings are recorded facts. New Earned ledger rows mirror those purchases.
        var earned = data.Purchases.Where(p => p.CustomerId == customerId).Sum(p => (long)p.Points);
        var other = data.LoyaltyHistory.Where(p => p.CustomerId == customerId && p.Operation != "Earned").Sum(p => p.Change);
        return checked(earned + other);
    }

    public void SetCustomerActive(Guid id, bool active) => Change(current =>
    {
        OperationAccess.Require(Permission.Customers);
        if (!current.Customers.Any(p => p.Id == id)) throw new InvalidOperationException("This customer no longer exists.");
        return current with { Customers = current.Customers.Select(p => p.Id == id ? p with { Active = active } : p).ToArray() };
    });

    public void DeleteCustomer(Guid id) => Change(current =>
    {
        OperationAccess.Require(Permission.Customers);
        if (current.Purchases.Any(p => p.CustomerId == id) || current.LoyaltyHistory.Any(p => p.CustomerId == id))
            throw new InvalidOperationException("This customer has purchase or loyalty history. Deactivate the account to preserve those records.");
        if (!current.Customers.Any(p => p.Id == id)) throw new InvalidOperationException("This customer no longer exists.");
        return current with { Customers = current.Customers.Where(p => p.Id != id).ToArray() };
    });
}
