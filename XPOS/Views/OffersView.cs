using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Xpos.UI.Controls;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;

namespace Xpos.UI.Views;

public sealed partial class OffersView : UserControl
{
    private readonly Func<IReadOnlyList<OfferProduct>> readProducts;
    private PromotionCatalog catalog = new([], TimeZoneInfo.Local.Id);
    private readonly List<Promotion> offers = [];
    private string? loadError;
    private string lastStatus = "";
    private static readonly string[] Types = ["Percentage Discount", "Fixed Amount Discount"];
    internal OffersView(Func<IReadOnlyList<OfferProduct>> readProducts)
    {
        this.readProducts = readProducts;
        Resources.MergedDictionaries.Add(OfferResources());
        Content = Build();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            if (!IsVisible) return;
            try
            {
                var current = PromotionStore.Read();
                var signature = current.Revision + TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, PromotionStore.Zone(current)).ToString("yyyyMMdd") + string.Join("|", current.Offers.Select(o => o.Status(DateTimeOffset.UtcNow) + (DateTimeOffset.UtcNow < o.Starts) + (DateTimeOffset.UtcNow >= o.Ends)));
                if (signature != lastStatus || loadError != null) Refresh();
            }
            catch (Exception error) { loadError = error.Message; Refresh(); }
        };
        Loaded += (_, _) => { Refresh(); timer.Start(); }; Unloaded += (_, _) => timer.Stop();
        Refresh();
    }
    private static ResourceDictionary OfferResources() => new()
    { Source = new Uri("/Xpos.UI;component/Views/ProductsView.Resources.xaml", UriKind.Relative) };
    private DateTime Local(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, PromotionStore.Zone(catalog)).DateTime;
    private bool TryChange(Action change)
    {
        try { change(); Refresh(); return true; }
        catch (Exception error) { Ui.Notice(error.Message); return false; }
    }
    private void Toggle(Promotion offer)
    {
        if (PreviewOffers.Any(p => p.Id == offer.Id)) { Ui.Notice("Preview examples cannot change saved data."); return; }
        if (MessageBox.Show(Window.GetWindow(this), $"{(offer.Enabled ? "Deactivate" : "Activate")} {offer.Name}?", "Offer Status",
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            TryChange(() => PromotionStore.Save(offer with { Enabled = !offer.Enabled }, catalog.Revision));
    }
    private void Delete(Promotion offer)
    {
        if (PreviewOffers.Any(p => p.Id == offer.Id)) { Ui.Notice("Uncheck Show Preview to hide examples."); return; }
        if (MessageBox.Show(Window.GetWindow(this), $"Delete {offer.Name}? Referenced offers will be deactivated and retained for completed receipts.",
            "Delete Offer", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        TryChange(() => { if (PromotionStore.Remove(offer.Id, catalog.Revision)) Ui.Notice("The offer was deactivated because completed receipts reference it."); });
    }
}
