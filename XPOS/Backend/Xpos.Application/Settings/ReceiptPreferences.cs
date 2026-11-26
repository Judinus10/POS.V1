namespace Xpos.Application.Settings;
public static class ReceiptPreferences
{
    public static IEnumerable<string> Header(PosPreferences p)
    {
        if (p.Enabled("receipt_shop",true)) yield return p.Name;
        if (p.Enabled("receipt_address",true) && !string.IsNullOrWhiteSpace(p.Address)) yield return p.Address;
        if (p.Enabled("receipt_phone",true) && !string.IsNullOrWhiteSpace(p.Phone)) yield return p.Phone;
        if (p.Enabled("receipt_email") && !string.IsNullOrWhiteSpace(p.Email)) yield return p.Email;
        if (p.Enabled("receipt_reg") && !string.IsNullOrWhiteSpace(p.Get("business_reg"))) yield return "Registration: " + p.Get("business_reg");
        if (!string.IsNullOrWhiteSpace(p.Get("receipt_header"))) yield return p.Get("receipt_header");
    }
    public static IEnumerable<string> Footer(PosPreferences p) => new[]{p.Get("receipt_footer",p.ReceiptFooter),p.Get("receipt_policy"),p.Get("receipt_thanks")}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct();
}
