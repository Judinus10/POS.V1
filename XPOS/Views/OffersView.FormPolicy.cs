using System.Globalization;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
internal enum OfferFormSection { Details, Products, Schedule, Rules }

// UI policy only. All pricing, eligibility and persistence stay in the existing model services.
internal static class OfferFormPolicy
{
    internal static bool NeedsAdvanced(Promotion p)
    {
        var r=PromotionRules.For(p);
        return r.Scope is not (OfferScope.Product or OfferScope.Category or OfferScope.Cart)||(p.ProductIds.Length>0&&r.Scope is (OfferScope.Category or OfferScope.Cart))||r.Reward==RewardKind.BonusPoints||
            r.MinimumQuantity!=0||r.MinimumWeightKg!=0||r.MinimumVolumeL!=0||r.MinimumSpend!=0||r.StrictThreshold||r.Tiers.Length>0||r.MaximumDiscount!=0||
            r.Bundle.Length>0||r.RewardProducts.Length>0||r.PaymentMethods.Length>0||r.Bank.Length>0||r.Customers.Length>0||r.Groups.Length>0||r.Birthday||r.LoyaltyMember||r.FirstPurchase||
            r.Coupons.Length>0||r.Weekdays.Length>0||r.DailyStart.HasValue||r.DailyEnd.HasValue||r.TotalLimit!=0||r.CustomerLimit!=0||r.TransactionLimit!=1||r.Priority!=0||r.Stackable||r.Description.Length>0||r.Reference.Length>0;
    }
    internal static decimal Number(string text,string label,bool required=false)
    {
        if(string.IsNullOrWhiteSpace(text)){if(!required)return 0;throw new InvalidOperationException("Enter "+label+".");}
        if(!decimal.TryParse(text,NumberStyles.Number,CultureInfo.CurrentCulture,out var result))throw new InvalidOperationException("Enter a valid number for "+label+".");return result;
    }
    internal static int Count(string text,string label,int blank=0)
    {if(string.IsNullOrWhiteSpace(text))return blank;var n=Number(text,label);if(n!=decimal.Truncate(n)||n<int.MinValue||n>int.MaxValue)throw new InvalidOperationException(label+" must be a whole number.");return (int)n;}
    internal static string Optional(decimal value)=>value==0?"":value.ToString("0.############################",CultureInfo.CurrentCulture);
    internal static DateTime InclusiveEndDate(DateTimeOffset boundary,TimeZoneInfo zone)
    {
        var local=TimeZoneInfo.ConvertTime(boundary,zone);
        return local.TimeOfDay==TimeSpan.Zero?local.Date.AddDays(-1):local.Date;
    }
    internal static DateTimeOffset EndBoundary(DateTime inclusiveDay,TimeSpan? endTime,TimeZoneInfo zone)
    {
        try{return PromotionStore.ToInstant(endTime is null||endTime==TimeSpan.Zero?inclusiveDay.Date.AddDays(1):inclusiveDay.Date,endTime??TimeSpan.Zero,zone);}
        catch(ArgumentOutOfRangeException error){throw new InvalidOperationException("Choose an end date within the supported calendar.",error);}
    }
    internal static OfferFormSection SectionFor(string key) => key switch
    {
        "Name" or "Type" or "ApplyTo" or "Value"=>OfferFormSection.Details,
        "Targets" or "Categories" or "Payment" or "Bank" or "Customers" or "Bundle"=>OfferFormSection.Products,
        "Start" or "End" or "StartTime" or "EndTime" or "Days" or "DailyStart" or "DailyEnd"=>OfferFormSection.Schedule,
        _=>OfferFormSection.Rules
    };
    internal static bool MatchesProduct(string name,string sku,string barcode,string query)=>new[]{name,sku,barcode}.Any(v=>v.Contains(query.Trim(),StringComparison.OrdinalIgnoreCase));
    internal static bool ShowError(string key,IReadOnlySet<string> touched,bool submitted)=>submitted||touched.Contains(key);
}
