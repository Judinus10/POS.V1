using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;

namespace Xpos.UI.Views;

public sealed partial class CustomersView
{
    private static Grid DetailsSummary(params Border[] cards)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var card in cards)
        { card.Padding = new Thickness(10, 8, 10, 8); card.MinHeight = 70; grid.Children.Add(card); }
        var previous = 0;
        void Arrange()
        {
            var columns = grid.ActualWidth > 0 && grid.ActualWidth < 690 ? 1 : 3;
            if (columns == previous) return; previous = columns;
            grid.ColumnDefinitions.Clear(); grid.RowDefinitions.Clear();
            for (var i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
            for (var i = 0; i < cards.Length / columns; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var i = 0; i < cards.Length; i++)
            {
                Grid.SetColumn(cards[i], i % columns); Grid.SetRow(cards[i], i / columns);
                cards[i].Margin = new Thickness(0, 0, columns > 1 && i < 2 ? 12 : 0, columns == 1 && i < 2 ? 8 : 0);
            }
        }
        grid.SizeChanged += (_, _) => Arrange(); Arrange();
        return grid;
    }

    private static ScrollViewer ProfileDetails(Customer person)
    {
        StackPanel Field(string label, string value, string missing = "Not provided")
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 13) };
            panel.Children.Add(Text(label, 12, color: Muted));
            var text = Text(string.IsNullOrWhiteSpace(value) ? missing : value, 15, true);
            text.TextWrapping = TextWrapping.Wrap; text.TextTrimming = TextTrimming.None;
            text.Margin = new Thickness(0, 3, 0, 0); panel.Children.Add(text); return panel;
        }
        var body = new StackPanel { Margin = new Thickness(10, 8, 10, 0) };
        body.Children.Add(CustomerFormGrid(Field("Customer Name", person.Name), Field("Phone", person.Phone),
            Field("Email", person.Email), Field("Status", person.Active ? "Active" : "Inactive"),
            Field("Messaging Consent", person.AllowMessages ? "Opted in" : "Not opted in"),
            Field("Registration Date", person.JoinedAt?.ToString("dd MMM yyyy") ?? "Not recorded")));
        body.Children.Add(Field("Customer Groups", string.Join(", ",person.Groups), "No groups"));
        body.Children.Add(Field("Address", person.Address));
        body.Children.Add(Field("Notes", person.Notes, "No notes"));
        return Scroll(body);
    }

    private static FrameworkElement PurchaseDetails(CustomerPurchase[] purchases, CustomerPurchase[] preview)
    {
        var root = new DockPanel();
        if (preview.Length > 0)
        {
            var samples = new Expander { Header = $"UI Preview sample purchases ({preview.Length:N0}) — excluded from completed totals", Margin = new Thickness(8) };
            samples.Content = PurchaseTable(preview, previewMode: true);
            samples.MaxHeight = 180;
            DockPanel.SetDock(samples, System.Windows.Controls.Dock.Bottom); root.Children.Add(samples);
        }
        root.Children.Add(PurchaseTable(purchases)); return root;
    }

    private static FrameworkElement PurchaseTable(CustomerPurchase[] purchases, bool previewMode = false)
    {
        var widths = new[] { 1.15, 1.8, .45, 1.1, .85, .65 };
        return DetailsHistoryTable(purchases, widths,
            ["Receipt No.", "Date & Time", "Items", "Total (LKR)", "Payment", "Points Earned"], purchase =>
        {
            var row = TableRow(widths, false, purchase.Receipt, $"{purchase.At:dd MMM yyyy, hh:mm tt}",
                purchase.ItemCount?.ToString() ?? "—", Right($"{purchase.Total:N2}"),
                string.IsNullOrWhiteSpace(purchase.PaymentMethod) ? "Not recorded" : purchase.PaymentMethod, Right($"{purchase.Points:N0}"));
            row.ToolTip = (previewMode ? "UI Preview sample · " : "") + purchase.Items; return row;
        }, "No completed purchases for this customer.");
    }

    private static FrameworkElement LoyaltyDetails(CustomerData data, Guid customer)
    {
        var root = new DockPanel();
        var history = CustomerDetailsData.Loyalty(data, customer);
        var expired=CustomerStore.ExpiredPoints(data,customer);
        if(expired>0) { var note=Text($"Expired points (derived from earning dates and FIFO usage): {expired:N0}",12,color:Muted);note.TextWrapping=TextWrapping.Wrap;Dock(root,note); }
        if (history.Any(p => p.Balance == null))
        {
            var note = Text("Earlier earnings are recorded, but their running balances were not saved (—).", 12, color: Muted);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(9, 5, 9, 8); Dock(root, note);
        }
        double[] widths = [1.8, 1.3, 1.1, .8, 1];
        root.Children.Add(DetailsHistoryTable(history, widths,
            ["Date & Time", "Receipt / Reference", "Operation", "Points Change", "Balance After"], item =>
        {
            var change = Right(item.Change.ToString("+0;-0;0"));
            change.Foreground = item.Change < 0 || item.Operation == "Redeemed" ? Paint("#AD2325") : item.Change > 0 ? Green : Muted;
            change.FontWeight = FontWeights.SemiBold;
            var row=TableRow(widths, false, $"{item.At:dd MMM yyyy, hh:mm tt}", item.Reference, item.Operation,
                change, Right(item.Balance?.ToString("N0") ?? "—"));
            row.ToolTip=item.Details;return row;
        }, "No loyalty transactions are recorded for this customer."));
        return root;
    }

    private static FrameworkElement DetailsHistoryTable<T>(T[] records, double[] widths, string[] headers,
        Func<T, Border> buildRow, string empty)
    {
        const int size = 50;
        var root = new DockPanel();
        Dock(root, TableRow(widths, true, headers.Cast<object>().ToArray()));
        var rows = new StackPanel(); var page = 0;
        var pages = Math.Max(1, (records.Length + size - 1) / size);
        var label = Text("", 12, color: Muted);
        Button previous = null!; Button next = null!;
        void Render()
        {
            rows.Children.Clear();
            foreach (var record in records.Skip(page * size).Take(size)) rows.Children.Add(buildRow(record));
            if (records.Length == 0) rows.Children.Add(Empty(empty));
            label.Text = $"Page {page + 1} of {pages} · {records.Length:N0} records";
            previous.IsEnabled = page > 0; next.IsEnabled = page + 1 < pages;
        }
        previous = Action("Previous", () => { page = Math.Max(0, page - 1); Render(); });
        next = Action("Next", () => { page = Math.Min(pages - 1, page + 1); Render(); });
        if (pages > 1)
        {
            var paging = new DockPanel { Margin = new Thickness(8, 7, 8, 0) };
            var buttons = Horizontal(previous, next); next.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(buttons, System.Windows.Controls.Dock.Right); paging.Children.Add(buttons); paging.Children.Add(label);
            DockPanel.SetDock(paging, System.Windows.Controls.Dock.Bottom); root.Children.Add(paging);
        }
        root.Children.Add(Scroll(rows)); Render(); return root;
    }
}
