using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;

namespace Xpos.UI.Views;

public sealed partial class CustomersView
{
    private void ShowDetails(Customer person, int tab)
    {
        selected = person.Id;
        detailTab = tab;
        titleChanged?.Invoke("Customer Details");
        var purchases = store.Data.Purchases.Where(p => p.CustomerId == person.Id)
            .OrderByDescending(p => p.At).ToArray();
        var root = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var back = Action("", ShowList, Back, color: Ink);
        back.ToolTip = "Back to Customers";
        System.Windows.Automation.AutomationProperties.SetName(back, "Back to Customers");
        back.Margin = new Thickness(0, 0, 14, 0);
        var title = Horizontal(back, Text("Customer Details", 27, true));
        title.Margin = new Thickness(0, 0, 14, 13);
        Dock(root, title);

        var initials = string.Concat(person.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Take(2).Select(word => word[0])).ToUpperInvariant();
        var avatar = new Border
        {
            Width = 76, Height = 76, CornerRadius = new CornerRadius(38), Background = Paint("#E8F9DE"),
            Child = Text(initials, 30, true, Green), Margin = new Thickness(0, 0, 18, 0)
        };
        ((TextBlock)avatar.Child).HorizontalAlignment = HorizontalAlignment.Center;
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(Text(person.Name, 24, true));
        info.Children.Add(Text(person.Phone, 15, true));
        info.Children.Add(Text(person.JoinedAt is DateTime joined ? $"Customer since: {joined:dd MMM yyyy}" : "Customer since: —", 14, false, Muted));
        var actions = Horizontal(Status(person.Active), Action("Edit Customer", () => EditCustomer(person), CustomerUi.Edit, color: Ink));
        if (messageCustomer != null)
        {
            var button = Action("Message", () => messageCustomer(person), Chat);
            button.IsEnabled = person.Active && person.AllowMessages;
            button.ToolTip = "Open Customer Messaging";
            actions.Children.Add(button);
        }
        foreach (FrameworkElement item in actions.Children)
            item.Margin = new Thickness(10, 0, 0, 0);
        var profile = Columns(0, 1, 0);
        Add(profile, avatar, 0);
        Add(profile, info, 1);
        Add(profile, actions, 2);
        var profileCard = Card(profile);
        profileCard.Margin = new Thickness(0, 0, 0, 11);
        Dock(root, profileCard);

        var metricsRow = MetricRow(
            Metric("Total Purchases", $"{purchases.Length:N0}", Cart, "#F0FAEB", "#176500"),
            Metric("Total Spent", $"LKR {purchases.Sum(p => p.Total):N2}", Layers, "#FFF8E8", "#C87500"),
            Metric("Available Points", $"{purchases.Sum(p => (long)p.Points):N0}", Star, "#F6EEFE", "#7214E8"));
        Dock(root, metricsRow);
        var tabs = Columns(1, 1, 1);
        string[] labels = ["Purchase History", "Points History", "Customer Info"];
        string[] icons = [Cart, Star, People];
        for (var i = 0; i < labels.Length; i++)
        {
            var index = i;
            var button = Action(labels[i], () => ShowDetails(person, index), icons[i], i == tab, Ink);
            button.Margin = new Thickness(0, 0, i < 2 ? 6 : 0, 5);
            Add(tabs, button, i);
        }
        Dock(root, tabs);

        var body = new StackPanel();
        if (tab == 2)
        {
            foreach (var field in new (string Label, string Value)[]
            {
                ("Name", person.Name), ("Phone", person.Phone), ("Email", person.Email),
                ("Notes", person.Notes), ("Messaging consent", person.AllowMessages ? "Opted in" : "Opted out")
            })
            {
                var value = Text(string.IsNullOrWhiteSpace(field.Value) ? "—" : field.Value);
                value.TextWrapping = TextWrapping.Wrap;
                body.Children.Add(TableRow([1, 3], false, field.Label, value));
            }
        }
        else if (tab == 1)
        {
            double[] widths = [1.3, 2, 1.2];
            body.Children.Add(TableRow(widths, true, "Receipt No.", "Date & Time", "Points Earned"));
            foreach (var purchase in purchases.Where(p => p.Points != 0))
                body.Children.Add(TableRow(widths, false, purchase.Receipt, $"{purchase.At:dd MMM yyyy, hh:mm tt}", $"+{purchase.Points:N0}"));
            if (body.Children.Count == 1)
                body.Children.Add(Empty("No points earned yet."));
        }
        else
        {
            double[] widths = [.4, 1.25, 1.9, .65, 1.05, 1.05];
            body.Children.Add(TableRow(widths, true, "#", "Receipt No.", "Date & Time", "Items", "Total (LKR)", "Points Earned"));
            foreach (var (purchase, index) in purchases.Select((item, index) => (item, index)))
            {
                var line = TableRow(widths, false, (index + 1).ToString(), purchase.Receipt,
                    $"{purchase.At:dd MMM yyyy, hh:mm tt}", purchase.ItemCount?.ToString() ?? "—", $"{purchase.Total:N2}", $"{purchase.Points:N0}");
                line.ToolTip = purchase.Items;
                body.Children.Add(line);
            }
            if (purchases.Length == 0)
                body.Children.Add(Empty("No purchases yet."));
        }
        root.Children.Add(Card(Scroll(body), 8));
        Content = root;
    }

    private static void Dock(DockPanel panel, UIElement child)
    {
        DockPanel.SetDock(child, System.Windows.Controls.Dock.Top);
        panel.Children.Add(child);
    }

    private static Grid MetricRow(params Border[] cards)
    {
        var grid = Columns(cards.Select(_ => 1d).ToArray());
        grid.Margin = new Thickness(0, 0, 0, 16);
        for (var index = 0; index < cards.Length; index++)
        {
            cards[index].Margin = new Thickness(0, 0, index == cards.Length - 1 ? 0 : 12, 0);
            Add(grid, cards[index], index);
        }
        return grid;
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
