using Xpos.UI.Models;
namespace Xpos.Application.Checkout;

// Reserve the original tender at return creation (including pending returns).
// Cash, then Card, then Other. A full return exactly exhausts original tender.
public static class RefundRules
{
    public static SalePaymentSnapshot[] Allocate(SalesLedgerSnapshot state, CompletedReceipt sale, decimal amount)
    {
        if(!PaymentRules.IsMoney(amount)) throw new InvalidOperationException("Invalid refund amount.");
        if(amount==0) return [];
        var original=sale.Payments.Length>0?sale.Payments:[new SalePaymentSnapshot(sale.Payment,sale.Pricing.Total)];
        if(original.Any(p=>p.Method is not ("Cash" or "Card" or "Other")||!PaymentRules.IsMoney(p.Amount))||original.Sum(p=>p.Amount)!=sale.Pricing.Total||original.Select(p=>p.Method).Distinct().Count()!=original.Length)
            throw new InvalidOperationException("Original tender requires manual reconciliation.");
        var remaining=original.ToDictionary(p=>p.Method,p=>p.Amount,StringComparer.Ordinal);
        foreach(var prior in state.ReturnsFor(sale.OperationId))
        {
            var paid=state.Management.Payments.Where(p=>p.ReturnId==prior.Id).ToArray();
            var parts=paid.Length==0?prior.Tender:paid.SelectMany(p=>p.Tender).ToArray();
            if(parts.Sum(p=>p.Amount)!=prior.Amount)throw new InvalidOperationException("Historical refund requires reconciliation.");
            foreach(var part in parts)
            {
                if(!PaymentRules.IsMoney(part.Amount)||!remaining.TryGetValue(part.Method,out var available)||part.Amount>available)
                    throw new InvalidOperationException("Historical refund exceeds original tender; reconcile before returning more items.");
                remaining[part.Method]=available-part.Amount;
            }
        }
        var result=new List<SalePaymentSnapshot>();var left=amount;
        foreach(var method in new[]{"Cash","Card","Other"})
        {
            var take=Math.Min(left,remaining.GetValueOrDefault(method));
            if(take>0){result.Add(new(method,take));left-=take;}
        }
        if(left!=0)throw new InvalidOperationException("Refund exceeds unreserved original tender.");
        return result.ToArray();
    }
    public static string Method(SalePaymentSnapshot[] parts)=>parts.Length==0?"None":PaymentRules.Method(parts);
    public static void Validate(SalePaymentSnapshot[] parts,RefundHandling handling,string reference,bool confirmed)
    {
        if(!Enum.IsDefined(handling)||reference.Length>100)throw new InvalidOperationException("Invalid refund handling or reference.");
        if(parts.Length==0)return;
        var cashOnly=parts.All(p=>p.Method=="Cash");
        if(cashOnly&&handling!=RefundHandling.CashPaid)throw new InvalidOperationException("Confirm actual cash payment.");
        if(!cashOnly&&handling==RefundHandling.CashPaid)throw new InvalidOperationException("External tender cannot be recorded as cash.");
        if(handling==RefundHandling.ExternalConfirmed&&(!confirmed||string.IsNullOrWhiteSpace(reference)))throw new InvalidOperationException("Confirm all tender payments and enter their reconciliation reference.");
    }
}
