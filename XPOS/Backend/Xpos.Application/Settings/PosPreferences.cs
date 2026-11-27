using System.Globalization;

namespace Xpos.Application.Settings;

public sealed record PosPreferences
{
    public string Name { get; init; } = "XPOS Grocery";
    public string Address { get; init; } = "";
    public string Phone { get; init; } = "";
    public string Email { get; init; } = "";
    public string TaxNumber { get; init; } = "";
    public string Currency { get; init; } = "LKR – Sri Lankan Rupee (LKR)";
    public string DiscountType { get; init; } = "Percentage (%)";
    public string SearchBehavior { get; init; } = "Name or Barcode";
    public string Vat { get; init; } = "0.00";
    public bool Images { get; init; } = true;
    public bool ItemDiscount { get; init; } = true;
    public bool Stock { get; init; }
    public bool Beep { get; init; }
    public string Logo { get; init; } = "";
    public bool DisplayLogo { get; init; } = true;
    public string ReceiptFooter { get; init; } = "Thank you for shopping with us.";
    public string Paper { get; init; } = "80 mm";
    public string Printer { get; init; } = "System default";
    public Dictionary<string, string> Values { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public static class PreferenceRules
{
    public static readonly IReadOnlySet<string> ActiveKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "owner", "website", "business_reg", "timezone", "date_format", "time_format",
        "scan_auto_add", "scan_increment", "scan_unknown_beep", "focus_search", "checkout_images", "hold_bill", "whole_bill_discount", "discount_default", "discount_max", "confirm_clear", "confirm_remove", "default_payment", "returns_enabled", "return_days",
        "stock_tracking", "low_stock", "deduct_stock", "restore_stock", "unit", "categories", "pay_cash", "pay_card", "pay_other", "split_payments", "inclusive_tax_enabled", "tax_rate", "tax_name", "receipt_tax",
        "active_drawer", "difference_reason", "cash_tolerance", "backup_auto", "backup_frequency", "backup_keep",
        "receipt_shop", "receipt_logo", "receipt_address", "receipt_phone", "receipt_email", "receipt_reg", "receipt_cashier", "receipt_customer", "receipt_item_discount", "receipt_bill_discount", "receipt_payment", "receipt_change", "receipt_paper", "receipt_font", "receipt_copies", "receipt_duplicate", "receipt_header", "receipt_footer", "receipt_policy", "receipt_thanks", "scanner_beep", "scanner_suffix", "label_width", "label_height", "label_quantity", "label_printer", "escpos_drawer_enabled", "escpos_drawer_auto", "drawer_connection"
    };
    public static string Get(this PosPreferences p, string key, string fallback = "") => p.Values.TryGetValue(key, out var value) ? value : fallback;
    public static bool Enabled(this PosPreferences p, string key, bool fallback = false) => bool.TryParse(p.Get(key), out var value) ? value : fallback;
    public static decimal Number(this PosPreferences p, string key, decimal fallback) => decimal.TryParse(p.Get(key), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : fallback;
    public static bool PaymentAllowed(this PosPreferences p, string method) => method switch { "Cash" => p.Enabled("pay_cash", true), "Card" => p.Enabled("pay_card", true), "Other" => p.Enabled("pay_other", true), _ => false };
    public static string DefaultPayment(this PosPreferences p) => new[] { p.Get("default_payment", "Cash"), "Cash", "Card", "Other" }.FirstOrDefault(p.PaymentAllowed) ?? throw new InvalidOperationException("Enable at least one supported payment method.");
    public static string Unit(this PosPreferences p) => p.Get("unit", "Piece") switch { "Kilogram" => "Kg", "Gram" => "g", "Litre" => "L", "Millilitre" => "ml", var unit => unit };
    public static bool TrackStock(this PosPreferences p) => p.Enabled("stock_tracking", p.Stock);
    public static bool DeductStock(this PosPreferences p) => p.TrackStock() && p.Enabled("deduct_stock", true);
    public static string[] Categories(this PosPreferences p) => p.Get("categories").Split(new[]{'\r','\n'}, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    public static TimeZoneInfo Zone(this PosPreferences p) => TimeZoneInfo.FindSystemTimeZoneById(p.Get("timezone", "Asia/Colombo"));
    public static string FormatDate(this PosPreferences p, DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, p.Zone()).ToString(p.Get("date_format", "dd/MM/yyyy") + (p.Get("time_format", "24-hour") == "12-hour" ? " hh:mm tt" : " HH:mm"), CultureInfo.InvariantCulture);
    public static void Validate(PosPreferences p)
    {
        if (p.Values == null || string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 200) throw new InvalidOperationException("Enter a shop name (maximum 200 characters).");
        if (p.Values.Count > 300 || p.Values.Any(x => x.Value == null || x.Value.Length > 10000)) throw new InvalidOperationException("Settings exceed allowed size.");
        foreach (var key in ActiveKeys.Where(k => k.StartsWith("pay_") || k.StartsWith("scan_") || k.StartsWith("confirm_") || k is "backup_auto" or "active_drawer" or "difference_reason" or "focus_search" or "checkout_images" or "hold_bill" or "whole_bill_discount" or "returns_enabled" or "stock_tracking" or "deduct_stock" or "restore_stock" or "scanner_beep" or "escpos_drawer_enabled" or "escpos_drawer_auto" or "split_payments" or "inclusive_tax_enabled" || k.StartsWith("receipt_") && k is not ("receipt_paper" or "receipt_font" or "receipt_copies" or "receipt_header" or "receipt_footer" or "receipt_policy" or "receipt_thanks")))
            if (p.Values.TryGetValue(key, out var text) && !bool.TryParse(text, out _)) throw new InvalidOperationException("Invalid toggle: " + key);
        if(p.Enabled("inclusive_tax_enabled")) { Range("tax_rate",0,100,0); if (string.IsNullOrWhiteSpace(p.Get("tax_name","VAT")) || p.Get("tax_name","VAT").Length>40) throw new InvalidOperationException("Enter a tax name up to 40 characters."); }
        Range("cash_tolerance",0,999999999.99m,0); if(decimal.Round(p.Number("cash_tolerance",0),2)!=p.Number("cash_tolerance",0)) throw new InvalidOperationException("Cash tolerance allows up to two decimal places.");
        Range("discount_max",0,100,20); Range("low_stock",0,1000000,5,true); Range("return_days",0,3650,7,true); Range("receipt_font",8,24,12,true); Range("receipt_copies",1,5,1,true);
        Choice("timezone","Asia/Colombo","UTC"); Choice("date_format","dd/MM/yyyy","yyyy-MM-dd","MM/dd/yyyy"); Choice("time_format","24-hour","12-hour"); Choice("receipt_paper","80 mm","58 mm"); Choice("discount_default","Percentage","Fixed amount"); Choice("unit","Piece","Pack","Box","Bottle","Kilogram","Gram","Litre","Millilitre"); Choice("default_payment","Cash","Card","Other");
        Range("backup_keep",1,100,10,true); Choice("backup_frequency","Daily","Weekly");
        Choice("scanner_suffix","Enter","Tab","None");
        Range("label_width",25,150,50); Range("label_height",20,150,30); Range("label_quantity",1,10000,1,true);
        if ((p.Printer?.Length ?? 0)>1024 || p.Get("label_printer").Length>1024) throw new InvalidOperationException("Printer name is too long.");
        if (p.Enabled("escpos_drawer_enabled") && (p.Get("drawer_connection","Printer port")!="Printer port" || string.IsNullOrWhiteSpace(p.Printer) || p.Printer=="System default")) throw new InvalidOperationException("ESC/POS drawer requires an explicitly selected compatible receipt printer and Printer port connection.");
        if (p.Enabled("escpos_drawer_auto") && !p.Enabled("escpos_drawer_enabled")) throw new InvalidOperationException("Enable and test physical drawer integration before automatic drawer opening.");
        _ = p.Zone(); _ = p.DefaultPayment();
        if (p.Logo == null || p.Logo.Length > 2800000) throw new InvalidOperationException("Logo exceeds 2 MB.");
        if (p.Logo.Length > 0) { try { if (Convert.FromBase64String(p.Logo).Length > 2*1024*1024) throw new InvalidOperationException("Logo exceeds 2 MB."); } catch(FormatException) { throw new InvalidOperationException("Invalid logo encoding."); } }
        void Range(string key, decimal min, decimal max, decimal fallback, bool integral=false) { var raw=p.Get(key, fallback.ToString(CultureInfo.InvariantCulture)); if (!decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) || n<min || n>max || integral && n!=decimal.Truncate(n)) throw new InvalidOperationException($"{key}: enter a value from {min} to {max}."); }
        void Choice(string key, params string[] choices) { if (p.Values.TryGetValue(key,out var value) && !choices.Contains(value)) throw new InvalidOperationException("Unsupported option: " + key); }
    }
}
