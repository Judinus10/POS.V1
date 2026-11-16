using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Controls;

namespace Xpos.UI.Views;

public sealed partial class OffersView : UserControl
{
    private sealed record Offer(string Name, OfferProduct Product, int Type, decimal Value, DateTime Starts, DateTime Ends, bool Ended = false)
    {
        public string Status(DateTime today) => Ended || today > Ends ? "Inactive" : today < Starts ? "Scheduled" : "Active";
        public decimal Price(decimal regular) => decimal.Round(Type switch
        {
            0 => regular * (1 - Value / 100m),
            1 => Math.Max(0, regular - Value),
            _ => Math.Min(regular, Value)
        }, 2, MidpointRounding.AwayFromZero);
    }

    private static readonly string[] Types = ["Percentage", "Fixed Amount", "Special Price"];
    private readonly Func<IReadOnlyList<OfferProduct>> readProducts;
    private readonly List<Offer> offers = [];

    internal OffersView(Func<IReadOnlyList<OfferProduct>> readProducts)
    {
        this.readProducts = readProducts;
        Content = Build();
        Loaded += (_, _) => Refresh();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && IsLoaded)
                Refresh();
        };
        Refresh();
    }

    private void EditOffer(Offer? existing, bool duplicate = false)
    {
        var available = readProducts().Where(product => product.Active).ToList();
        var previousProduct = existing is null ? null :
            available.FirstOrDefault(product => product.Barcode == existing.Product.Barcode);
        if (existing != null && previousProduct == null && !duplicate)
        {
            previousProduct = existing.Product;
            available.Add(previousProduct);
        }
        if (available.Count == 0)
        {
            Ui.Notice("Add an active product before creating an offer.");
            return;
        }

        var form = new StackPanel();
        var name = Ui.Field(form, "Offer name", duplicate ? $"{existing!.Name} (copy)" : existing?.Name ?? "");
        var product = new ComboBox { ItemsSource = available, SelectedItem = previousProduct ?? available[0], MinHeight = 34 };
        var type = new ComboBox { ItemsSource = Types, SelectedIndex = existing?.Type ?? 0, MinHeight = 34 };
        form.Children.Add(Ui.Text("Product"));
        form.Children.Add(product);
        form.Children.Add(Ui.Text("Offer type"));
        form.Children.Add(type);
        var value = Ui.Field(form, "Discount or offer price", existing?.Value.ToString(CultureInfo.CurrentCulture) ?? "");
        var starts = new DatePicker { SelectedDate = existing?.Starts ?? DateTime.Today };
        var ends = new DatePicker { SelectedDate = existing?.Ends ?? DateTime.Today };
        form.Children.Add(Ui.Text("Start date"));
        form.Children.Add(starts);
        form.Children.Add(Ui.Text("End date (inclusive)"));
        form.Children.Add(ends);
        ProductsView.Dialog(this, duplicate ? "Duplicate Offer" : existing is null ? "Create Offer" : "Edit Offer", form, "Save Offer", () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || product.SelectedItem is not OfferProduct item ||
                type.SelectedIndex is < 0 or > 2 || !decimal.TryParse(value.Text, out var amount) ||
                amount < 0 || decimal.Round(amount, 2) != amount ||
                (type.SelectedIndex == 0 && (amount == 0 || amount > 100)) ||
                (type.SelectedIndex == 1 && (amount == 0 || amount > item.Price)) ||
                (type.SelectedIndex == 2 && amount >= item.Price) ||
                starts.SelectedDate is not DateTime from || ends.SelectedDate is not DateTime to || to < from)
            {
                Ui.Notice("Enter an offer name, a discount or price valid for the product, and an end date on or after the start date.");
                return false;
            }

            var draft = new Offer(name.Text.Trim(), item, type.SelectedIndex, amount, from.Date, to.Date, !duplicate && existing?.Ended == true);
            if (existing == null || duplicate)
                offers.Add(draft);
            else
                offers[offers.IndexOf(existing)] = draft;
            Refresh();
            return true;
        });
    }

    private void EndOffer(Offer offer)
    {
        if (offer.Status(DateTime.Today) == "Inactive")
            return;
        if (MessageBox.Show(Window.GetWindow(this), $"End {offer.Name} now?", "End Offer",
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            offers[offers.IndexOf(offer)] = offer with { Ended = true };
            Refresh();
        }
    }
}
