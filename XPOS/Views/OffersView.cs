using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Controls;

namespace Xpos.UI.Views;

public sealed class OffersView : UserControl
{
    private record Offer(string Name, string Product, string DiscountType, decimal Value,
        DateTime Starts, DateTime Ends, bool Ended = false)
    {
        public string Status => Ended || DateTime.Today > Ends ? "Ended"
            : DateTime.Today < Starts ? "Scheduled" : "Active";
    }

    private static readonly string[] Types = ["Percentage off", "Amount off (LKR)", "Special price (LKR)"];
    private readonly Func<IReadOnlyList<string>> productNames;
    private readonly List<Offer> offers = [];
    private readonly DataGrid grid = new() { AutoGenerateColumns = false, MinHeight = 320 };

    public OffersView(Func<IReadOnlyList<string>> productNames)
    {
        this.productNames = productNames;
        var page = Ui.Page(this, "Offers");
        var actions = new WrapPanel();
        actions.Children.Add(ProductsView.ActionButton("New Offer", () => Edit(null), primary: true));
        actions.Children.Add(ProductsView.ActionButton("Edit", () =>
        {
            if (grid.SelectedItem is Offer offer)
                Edit(offer);
            else
                Ui.Notice("Select an offer to edit.");
        }));
        actions.Children.Add(ProductsView.ActionButton("End now", EndOffer));
        page.Children.Add(actions);
        page.Children.Add(new Border { Child = grid, Margin = new Thickness(0, 14, 0, 0) });

        AddColumn("Offer", nameof(Offer.Name));
        AddColumn("Product", nameof(Offer.Product));
        AddColumn("Discount", nameof(Offer.DiscountType));
        AddColumn("Value", nameof(Offer.Value));
        AddColumn("Starts", nameof(Offer.Starts), "dd MMM yyyy");
        AddColumn("Ends", nameof(Offer.Ends), "dd MMM yyyy");
        AddColumn("Status", nameof(Offer.Status));
        Loaded += (_, _) => Refresh();
    }

    private void AddColumn(string title, string property, string? format = null)
    {
        var binding = new System.Windows.Data.Binding(property);
        if (format is not null)
            binding.StringFormat = format;
        grid.Columns.Add(new DataGridTextColumn { Header = title, Binding = binding });
    }

    private void Edit(Offer? existing)
    {
        var names = productNames();
        if (names.Count == 0)
        {
            Ui.Notice("Add an active product before creating an offer.");
            return;
        }
        var form = new StackPanel();
        var name = Ui.Field(form, "Offer name", existing?.Name ?? "");
        var product = new ComboBox
        {
            ItemsSource = existing is null ? names : names.Append(existing.Product).Distinct().ToArray(),
            SelectedIndex = 0
        };
        if (existing is not null)
            product.SelectedItem = existing.Product;
        var kind = new ComboBox { ItemsSource = Types, SelectedItem = existing?.DiscountType ?? Types[0] };
        form.Children.Add(Ui.Text("Product"));
        form.Children.Add(product);
        form.Children.Add(Ui.Text("Discount type"));
        form.Children.Add(kind);
        var value = Ui.Field(form, "Value", existing?.Value.ToString(CultureInfo.InvariantCulture) ?? "");
        var starts = new DatePicker { SelectedDate = existing?.Starts ?? DateTime.Today };
        var ends = new DatePicker { SelectedDate = existing?.Ends ?? DateTime.Today };
        form.Children.Add(Ui.Text("Start date"));
        form.Children.Add(starts);
        form.Children.Add(Ui.Text("End date (inclusive)"));
        form.Children.Add(ends);
        ProductsView.Dialog(this, existing is null ? "New Offer" : "Edit Offer", form, "Save Offer", () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || product.SelectedItem is not string productName ||
                kind.SelectedItem is not string type || !decimal.TryParse(value.Text, out var amount) ||
                amount < 0 || (type == Types[0] && (amount == 0 || amount > 100)) ||
                (type == Types[1] && amount == 0) ||
                starts.SelectedDate is not DateTime from || ends.SelectedDate is not DateTime to || to < from)
            {
                Ui.Notice("Enter an offer name, a valid discount, and an end date on or after the start date.");
                return false;
            }

            var offer = new Offer(name.Text.Trim(), productName, type, amount, from, to, existing?.Ended ?? false);
            if (existing is null)
                offers.Add(offer);
            else
                offers[offers.IndexOf(existing)] = offer;
            Refresh();
            return true;
        });
    }

    private void EndOffer()
    {
        if (grid.SelectedItem is not Offer offer || offer.Status == "Ended")
        {
            Ui.Notice("Select an active or scheduled offer.");
            return;
        }

        if (MessageBox.Show(Window.GetWindow(this), $"End {offer.Name} now?", "End Offer",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            offers[offers.IndexOf(offer)] = offer with { Ended = true };
            Refresh();
        }
    }

    private void Refresh() => grid.ItemsSource = offers.ToArray();
}
