using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;

namespace Xpos.UI.Views;

public sealed partial class CustomersView
{
    private void ShowDetails(Customer selected, int selectedTab)
    {
        var dialog = CustomerWindow("Customer Details", 1060, 610);
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary
            { Source = new Uri("/Xpos.UI;component/Views/CustomerDetails.Resources.xaml", UriKind.Relative) });
        dialog.MaxHeight = Math.Max(1, SystemParameters.WorkArea.Height - 30);
        dialog.MinHeight = Math.Min(430, dialog.MaxHeight);
        var root = new DockPanel { Margin = new Thickness(18) };
        var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var edit = Action("Edit Customer", () =>
        {
            var current = store.Data.Customers.FirstOrDefault(p => p.Id == selected.Id);
            if (current != null) EditCustomer(current);
        }, CustomerUi.Edit);
        footer.Children.Add(edit);
        Button? messageButton = null;
        if (messageCustomer != null)
        {
            var message = Action("Message", () =>
            {
                var current = store.Data.Customers.FirstOrDefault(p => p.Id == selected.Id);
                if (current is { Active: true, AllowMessages: true }) { dialog.Close(); messageCustomer(current); }
            }, Chat);
            message.Margin = new Thickness(10, 0, 0, 0);
            var person = store.Data.Customers.FirstOrDefault(p => p.Id == selected.Id);
            message.IsEnabled = person is { Active: true, AllowMessages: true };
            messageButton = message; footer.Children.Add(message);
        }
        var close = Action("Close", () => dialog.Close()); close.IsCancel = true; close.Margin = new Thickness(10, 0, 0, 0);
        footer.Children.Add(close); DockPanel.SetDock(footer, System.Windows.Controls.Dock.Bottom); root.Children.Add(footer);
        foreach (var button in footer.Children.OfType<Button>())
        { button.MinHeight = 40; button.Height = 40; button.Padding = new Thickness(14, 0, 14, 0); }
        var content = new DockPanel();
        var viewport = Scroll(content); root.Children.Add(viewport);
        var tabs = new TabControl { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var label in new[] { "Customer Profile", "Purchase History", "Loyalty History" })
            tabs.Items.Add(new TabItem { Header = label, Padding = new Thickness(14, 8, 14, 8) });
        tabs.SelectedIndex = Math.Clamp(selectedTab, 0, 2);
        tabs.Height = 270;
        void FitTabArea()
        {
            if (viewport.ViewportHeight <= 0 || !double.IsFinite(viewport.ViewportHeight)) return;
            var headingHeight = content.Children.OfType<FrameworkElement>().Where(element => element != tabs).Sum(element => element.DesiredSize.Height);
            var height = Math.Max(110, viewport.ViewportHeight - headingHeight - tabs.Margin.Top - tabs.Margin.Bottom);
            if (Math.Abs(tabs.Height - height) > 1) tabs.Height = height;
        }
        viewport.SizeChanged += (_, _) => FitTabArea();
        content.SizeChanged += (_, _) => FitTabArea();
        void Render()
        {
            var data = store.Data;
            var person = data.Customers.FirstOrDefault(p => p.Id == selected.Id);
            if (person == null) { dialog.Close(); return; }
            if (messageButton != null) messageButton.IsEnabled = person.Active && person.AllowMessages;
            var purchases = CustomerDetailsData.Purchases(data, person.Id);
            var preview = CustomerDetailsData.Purchases(data, person.Id, preview: true);
            content.Children.Clear();
            Dock(content, Heading(person.Name, person.Phone.Length == 0 ? "Customer Details" : person.Phone, People, Status(person.Active)));
            Dock(content, DetailsSummary(
                Metric("Total Purchases", $"{purchases.Length:N0}", Cart, "#F0FAEB", "#176500"),
                Metric("Total Spent", $"LKR {purchases.Sum(p => p.Total):N2}", Layers, "#FFF8E8", "#C87500"),
                Metric("Available Points", $"{CustomerStore.CustomerBalance(data, person.Id):N0}", Star, "#F6EEFE", "#7214E8")));
            Dock(content, Text(purchases.Length == 0 ? "No completed purchases yet · Last purchase: —" : $"Last purchase: {purchases[0].At:dd MMM yyyy, hh:mm tt}", 13, color: Muted));
            if (preview.Length > 0)
            {
                var notice = Text($"UI Preview: {preview.Length:N0} sample purchases are excluded from completed totals. Available Points includes {preview.Sum(p => (long)p.Points):N0} preview points retained in the account.", 12, color: Muted);
                notice.TextWrapping = TextWrapping.Wrap; notice.Margin = new Thickness(0, 5, 0, 0); Dock(content, notice);
            }
            ((TabItem)tabs.Items[0]).Content = ProfileDetails(person);
            ((TabItem)tabs.Items[1]).Content = PurchaseDetails(purchases, preview);
            ((TabItem)tabs.Items[2]).Content = LoyaltyDetails(data, person.Id);
            content.Children.Add(tabs);
            dialog.Dispatcher.BeginInvoke(new Action(FitTabArea));
        }
        store.Changed += Render; dialog.Closed += (_, _) => store.Changed -= Render;
        dialog.Content = root; Render(); dialog.ShowDialog();
    }

    private static void Dock(DockPanel panel, UIElement child)
    {
        DockPanel.SetDock(child, System.Windows.Controls.Dock.Top);
        panel.Children.Add(child);
    }

    private static Grid MetricRow(params Border[] cards)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        foreach (var card in cards) { card.MinHeight = 78; grid.Children.Add(card); }
        var last = 0;
        void Layout()
        {
            var columns = grid.ActualWidth > 0 && grid.ActualWidth < cards.Length * 210
                ? (grid.ActualWidth < 420 ? 1 : 2) : cards.Length;
            if (last == columns) return; last = columns;
            grid.ColumnDefinitions.Clear(); grid.RowDefinitions.Clear();
            for (var i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
            for (var i = 0; i < (cards.Length + columns - 1) / columns; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var i = 0; i < cards.Length; i++)
            {
                Grid.SetColumn(cards[i], i % columns); Grid.SetRow(cards[i], i / columns);
                cards[i].Margin = new Thickness(0, 0, i % columns == columns - 1 ? 0 : 12, i / columns < (cards.Length - 1) / columns ? 10 : 0);
            }
        }
        grid.SizeChanged += (_, _) => Layout(); Layout(); return grid;
    }

    internal static Border TableRow(double[] widths, bool header, params object[] cells)
    {
        var grid = Columns(widths);
        for (var index = 0; index < cells.Length; index++)
        {
            var cell = cells[index] as FrameworkElement ?? Text(cells[index].ToString() ?? "", header ? 13 : 14, header);
            cell.VerticalAlignment = VerticalAlignment.Center;
            cell.Margin = new Thickness(9, 2, 4, 2);
            Add(grid, cell, index);
        }
        return new Border
        {
            Child = grid, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1),
            Background = header ? Paint("#F2F4F6") : Brushes.White,
            MinHeight = header ? 37 : 39
        };
    }

    private static Border Status(bool active)
    {
        var text = Text(active ? "Active" : "Inactive", 13, true, active ? Green : Muted);
        return new Border
        {
            Child = text, Background = Paint(active ? "#DDF7D5" : "#E8EBEE"), CornerRadius = new CornerRadius(5),
            Padding = new Thickness(8, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    internal static TextBlock Empty(string value)
    {
        var row = Text(value, 14, false, Muted);
        row.Margin = new Thickness(14);
        return row;
    }
}
