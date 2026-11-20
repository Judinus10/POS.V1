using Xpos.UI.Models;
using Xpos.UI.Controls;
namespace Xpos.UI.Views;
public sealed partial class SalesView
{
    private bool savedDatesInitialized;
    private void LoadSavedReceipts(bool initial = false)
    {
        try
        {
            var saved = PromotionStore.Receipts();
            if (saved.Length == 0) return;
            receipts = saved.OrderByDescending(r => r.At).Select(r => new Receipt(r.Number, r.At.DateTime, r.Payment,
                r.Pricing.Lines.Select(l => new Line(l.Name, l.Quantity, l.FinalUnitPrice)
                { SavedTotal = l.FinalLineTotal, OfferText = l.DiscountAmount > 0 ? $"{l.OfferName ?? "Manual discount"}: saved LKR {l.DiscountAmount:N2}" : null }).ToArray(),
                r.Pricing.Discount) { Snapshot = r }).ToArray();
            if (initial || !savedDatesInitialized)
            {
                savedDatesInitialized = true; from = to = receipts[0].At.Date;
                if (dateWriters.TryGetValue("From date", out var updateFrom)) updateFrom(from);
                if (dateWriters.TryGetValue("To date", out var updateTo)) updateTo(to);
            }
        }
        catch (Exception error) { Ui.Notice("Saved receipts could not be loaded: " + error.Message); }
    }
}
