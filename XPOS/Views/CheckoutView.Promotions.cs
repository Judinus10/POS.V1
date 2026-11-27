using Xpos.UI.Models;
using Xpos.UI.Controls;
using System.Windows.Threading;

namespace Xpos.UI.Views;

public partial class CheckoutView
{
    private SaleQuote pricedBill = new([], 0, [], 0, 0, 0, 0);
    private string? pricingError;
    private readonly List<string> couponCodes = [];
    private void UpdatePromotions()
    {
        var inputs = cart.GroupBy(p => p.Id).Select(group =>
        {
            var item = group.First().Product; var managed = InventoryFor(item);
            return new PricingInput(group.Key, managed?.Id, item.Barcode, item.Name, item.Category,
                group.Sum(l => l.Quantity), item.Price, discounts.GetValueOrDefault(group.Key), discounts.GetValueOrDefault(group.Key) > 0);
        }).ToArray();
        try { pricedBill = PromotionStore.Quote(inputs, billDiscount, customerId, payment, couponCodes.ToArray()); pricingError = null; }
        catch (Exception error)
        {
            pricingError = error.Message;
            // Render removable rows without inventing a payable quote when pricing fails.
            pricedBill = new SaleQuote(inputs,billDiscount,inputs.Select(i=>new PricedLine(i.Key,i.ProductId,i.Barcode,i.Name,i.Category,i.Quantity,i.OriginalPrice,null,null,null,0,0,0,0,i.ManualOverride)).ToArray(),0,0,0,0);
        }
    }
    private void WatchPromotions()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            if (!IsVisible || cart.Count == 0 || completingSale) return;
            var before = PricingEngine.Signature(pricedBill); var oldError = pricingError; var oldNotices = pricedBill.Notices; UpdatePromotions();
            if (before != PricingEngine.Signature(pricedBill) || oldError != pricingError || !oldNotices.SequenceEqual(pricedBill.Notices)) Refresh();
        };
        Loaded += (_, _) => timer.Start(); Unloaded += (_, _) => timer.Stop();
    }
}
