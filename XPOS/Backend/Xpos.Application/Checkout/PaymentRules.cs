using Xpos.Application.Settings;
using Xpos.UI.Models;

namespace Xpos.Application.Checkout;

public sealed record TaxSnapshot(string Name, decimal Rate, decimal Amount);

public static class PaymentRules
{
    public static bool IsMoney(decimal amount) => amount >= 0 && amount <= 999999999.99m && decimal.Round(amount, 2) == amount;
    public static bool SplitAllowed(PosPreferences p) => p.Enabled("split_payments") && new[]{"Cash","Card","Other"}.Count(p.PaymentAllowed)>=2;
    public static string Method(SalePaymentSnapshot[] parts) => parts.Length == 1 ? parts[0].Method : "Mixed";
    public static decimal Cash(SalePaymentSnapshot[] parts) => parts.Where(p=>p.Method=="Cash").Sum(p=>p.Amount);
    public static decimal Cash(CompletedReceipt sale) => sale.Payments.Length == 0 ? (sale.Payment=="Cash" ? sale.Pricing.Total : 0) : Cash(sale.Payments);
    public static decimal? Validate(PosPreferences prefs, decimal total, string method, SalePaymentSnapshot[] parts, decimal? received)
    {
        if (!IsMoney(total) || parts.Length is < 1 or > 3 || parts.Select(p=>p.Method).Distinct(StringComparer.Ordinal).Count()!=parts.Length || parts.Any(p=>!prefs.PaymentAllowed(p.Method) || !IsMoney(p.Amount) || (p.Amount==0 && total!=0) || (p.Reference?.Length??0)>100))
            throw new InvalidOperationException("Invalid payment allocation or disabled payment method.");
        if (parts.Length>1 && (!SplitAllowed(prefs) || total==0)) throw new InvalidOperationException("Split payments are disabled or the bill has no balance.");
        if (method!=Method(parts) || parts.Sum(p=>p.Amount)!=total) throw new InvalidOperationException("Payment amounts must equal the sale total exactly.");
        var hasCash=parts.Any(p=>p.Method=="Cash");
        if (!hasCash && received.HasValue || hasCash && (!received.HasValue || !IsMoney(received.Value) || received.Value<Cash(parts)))
            throw new InvalidOperationException("Cash received must cover the cash portion only.");
        return hasCash ? received!.Value-Cash(parts) : null;
    }
    public static TaxSnapshot Tax(PosPreferences p, decimal total)
    {
        if (!p.Enabled("inclusive_tax_enabled")) return new("",0,0);
        var rate=p.Number("tax_rate",0);
        if(rate<0 || rate>100 || !IsMoney(total)) throw new InvalidOperationException("Invalid tax rate or sale total.");
        return new(p.Get("tax_name","VAT"),rate,decimal.Round(total*rate/(100+rate),2,MidpointRounding.AwayFromZero));
    }
}
