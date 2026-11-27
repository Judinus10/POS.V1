using System.Text.Json;
using Xpos.Application.Security;
using Xpos.UI.Models;

namespace Xpos.Application.Settings;

public sealed class SettingsService(IPosStore store)
{
    public const string Section = "settings-v1";
    public PosPreferences Read() => store.Read(From);
    public static PosPreferences From(PosDocument document) => document.Get(Section, () => new PosPreferences());
    public void Initialize(string shopName)
    {
        // Only the first initialization imports the old file. Keep it untouched.
        if (store.Read(d => d.Contains(Section))) return;
        var path = Path.Combine(store.DirectoryPath, "settings.json");
        var value = File.Exists(path) ? JsonSerializer.Deserialize<PosPreferences>(File.ReadAllText(path)) ?? throw new InvalidOperationException("Legacy settings are empty.") : new PosPreferences { Name = shopName };
        value = Normalize(value);
        PreferenceRules.Validate(value);
        store.Update(d => { if (!d.Contains(Section)) { d.Set(Section, value); var offers=d.Get("promotions", () => new PromotionCatalog([], value.Zone().Id)); if (!d.Contains("promotions") || offers.TimeZoneId!=value.Zone().Id) d.Set("promotions", offers with { TimeZoneId=value.Zone().Id, Revision=checked(offers.Revision+1) }); } return true; });
    }
    public void Save(PosPreferences value)
    {
        OperationAccess.Require(Permission.Settings);
        value = Normalize(value);
        PreferenceRules.Validate(value);
        store.Update(d => { if(value.Enabled("escpos_drawer_auto") && !Xpos.Application.Hardware.HardwareJobs.DrawerTestConfirmed(d,value.Printer)) throw new InvalidOperationException("Confirm a successful physical drawer test for the selected printer before enabling automatic opening."); d.Set(Section, value); var offers=d.Get("promotions", () => new PromotionCatalog([], value.Zone().Id)); if (!d.Contains("promotions") || offers.TimeZoneId != value.Zone().Id) d.Set("promotions", offers with { TimeZoneId=value.Zone().Id, Revision=checked(offers.Revision+1) }); return true; });
    }
    public static PosPreferences Normalize(PosPreferences value)
    {
        if(value.Values==null) throw new InvalidOperationException("Invalid settings values.");
        var values = new Dictionary<string,string>(value.Values, StringComparer.OrdinalIgnoreCase);
        if (!values.ContainsKey("stock_tracking")) values["stock_tracking"] = value.Stock ? "true" : "false";
        if (!values.ContainsKey("receipt_paper")) values["receipt_paper"] = value.Paper;
        if (!values.ContainsKey("receipt_footer")) values["receipt_footer"] = value.ReceiptFooter;
        if (!values.ContainsKey("receipt_logo")) values["receipt_logo"] = value.DisplayLogo ? "true" : "false";
        if (values.TryGetValue("default_payment",out var method) && (method is "Bank Transfer" or "QR Payment")) values["default_payment"]="Other";
        return value with { Values=values };
    }
}
