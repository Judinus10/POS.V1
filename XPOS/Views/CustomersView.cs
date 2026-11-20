using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Xpos.UI.Controls;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;

namespace Xpos.UI.Views;

public sealed partial class CustomersView : UserControl
{
    private readonly CustomerStore store;
    private readonly Action<string>? titleChanged;
    private readonly Action<Customer>? messageCustomer;
    private readonly TextBox search = new() { Style = null, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0), FontSize = 15 };
    private readonly ComboBox filter = new() { ItemsSource = new[] { "All Customers", "Active Customers", "Customers with Purchases", "Customers with Points", "Inactive Customers" }, SelectedIndex = 0, MinHeight = 39 };
    private int pageIndex, pageSize = 5;
    private readonly StackPanel metrics = new();
    private readonly StackPanel rows = new();
    private readonly DockPanel pagination = new();
    private DockPanel? listPage;
    private CustomerRow[] filtered = [];

    public CustomersView(CustomerStore store, Action<string>? titleChanged = null, Action<Customer>? messageCustomer = null)
    {
        Resources.MergedDictionaries.Add(CustomerResources());
        this.store = store;
        this.titleChanged = titleChanged;
        this.messageCustomer = messageCustomer;
        search.TextChanged += (_, _) => ResetPage();
        filter.SelectionChanged += (_, _) => ResetPage();
        store.Changed += Refresh;
        Loaded += (_, _) =>
        {
            titleChanged?.Invoke("Customers");
            Refresh();
        };
        ShowList();
    }

    private sealed record CustomerRow(Customer Person, int Purchases, decimal Spent, long Points);

    private void ShowList()
    {
        if (IsLoaded)
            titleChanged?.Invoke("Customers");
        if (listPage != null)
        {
            Content = listPage;
            Refresh();
            return;
        }
        var root = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var actions = Horizontal(Action("Export (CSV)", ExportCsv, Export), Action("Add Customer", () => EditCustomer(null), Plus, true));
        ((FrameworkElement)actions.Children[0]).Margin = new Thickness(0, 0, 12, 0);
        Dock(root, Heading("Customers", "Manage customer profiles, points and purchase history", People, actions));
        var filters = Columns(2, 1);
        filters.Margin = new Thickness(0, 0, 0, 16);
        var searchRow = new DockPanel { Height = 42 };
        filter.Height = 42; filter.Margin = new Thickness(0);
        var searchIcon = Icon(Search, 19);
        searchIcon.Margin = new Thickness(0, 0, 10, 0);
        searchRow.Children.Add(searchIcon);
        var input = new Grid();
        search.VerticalAlignment = VerticalAlignment.Center;
        var placeholder = Text("Search by name or phone...", 14, false, Muted);
        placeholder.IsHitTestVisible = false;
        input.Children.Add(search);
        input.Children.Add(placeholder);
        search.TextChanged += (_, _) => placeholder.Visibility =
            search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        searchRow.Children.Add(input);
        var searchCard = Card(searchRow, 0);
        searchCard.Padding = new Thickness(12, 0, 12, 0);
        searchCard.Margin = new Thickness(0, 0, 18, 0);
        Add(filters, searchCard, 0);
        Add(filters, filter, 1);
        Dock(root, filters);
        Dock(root, metrics);
        pagination.Margin = new Thickness(8, 15, 4, 0);
        DockPanel.SetDock(pagination, System.Windows.Controls.Dock.Bottom);
        root.Children.Add(pagination);
        root.Children.Add(Card(Scroll(rows), 0));
        Content = listPage = root;
        Refresh();
    }

    private void ResetPage()
    {
        pageIndex = 0;
        Refresh();
    }

    private void Refresh()
    {
        var snapshot = store.Data;
        var grouped = snapshot.Purchases.ToLookup(p => p.CustomerId);
        var all = snapshot.Customers.Select(person =>
        {
            var purchases = grouped[person.Id];
            return new CustomerRow(person, purchases.Count(), purchases.Sum(p => p.Total), CustomerStore.CustomerBalance(snapshot, person.Id));
        }).ToArray();
        var query = search.Text.Trim();
        var digits = CustomerStore.Digits(query);
        filtered = all.Where(row => row.Person.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            CustomerRules.MatchesPhone(row.Person.Phone, query))
            .Where(row => filter.SelectedIndex switch
            {
                1 => row.Person.Active, 2 => row.Purchases > 0, 3 => row.Points > 0, 4 => !row.Person.Active, _ => true
            }).ToArray();

        metrics.Children.Clear();
        metrics.Children.Add(MetricRow(
            Metric("Total Customers", $"{all.Length:N0}", People, "#F0FAEB", "#176500"),
            Metric("Active Customers", $"{all.Count(row => row.Person.Active):N0}", Star, "#EBF3FF", "#104CF3"),
            Metric("With Purchases", $"{all.Count(row => row.Purchases > 0):N0}", Cart, "#FFF8E8", "#C87500"),
            Metric("Available Points", $"{all.Sum(row => row.Points):N0}", Gift, "#F6EEFE", "#7214E8")));

        var count = Math.Max(1, (filtered.Length + pageSize - 1) / pageSize);
        pageIndex = Math.Clamp(pageIndex, 0, count - 1);
        var start = pageIndex * pageSize;
        rows.Children.Clear();
        double[] widths = [.4, 1.65, 1.4, 1.1, 1.35, .65, .9, 1.25];
        rows.Children.Add(TableRow(widths, true, "#", "Customer Name", "Phone", "Total Purchases", "Total Spent (LKR)", "Points", "Status", "Actions"));
        foreach (var (row, offset) in filtered.Skip(start).Take(pageSize).Select((row, offset) => (row, offset)))
        {
            var person = row.Person;
            var name = Action("", () => ShowDetails(person, 0));
            var nameText = Text(person.Name, 14, true);
            nameText.TextTrimming = TextTrimming.CharacterEllipsis;
            name.Content = nameText; name.Template = (ControlTemplate)FindResource("CustomerNameTemplate"); name.ClipToBounds = true; name.ToolTip = person.Name;
            name.BorderBrush = Brushes.Transparent;
            name.Background = Brushes.Transparent;
            name.Padding = new Thickness(0);
            name.HorizontalAlignment = HorizontalAlignment.Stretch; name.HorizontalContentAlignment = HorizontalAlignment.Left;
            var edit = Action("", () => EditCustomer(person), CustomerUi.Edit, color: Ink);
            var remove = Action("", () => DeleteCustomer(person), Trash, color: Paint("#C50011"));
            System.Windows.Automation.AutomationProperties.SetName(edit, "Edit " + person.Name);
            System.Windows.Automation.AutomationProperties.SetName(remove, "Delete " + person.Name);
            var line = TableRow(widths, false, (start + offset + 1).ToString(), name, person.Phone,
                Right($"{row.Purchases:N0}"), Right($"{row.Spent:N2}"), Right($"{row.Points:N0}"), Status(person.Active), CustomerActions(person, edit, remove));
            line.Height = 44;
            line.MouseEnter += (_, _) => line.Background = Paint("#F1FAE8");
            line.MouseLeave += (_, _) => line.Background = Brushes.White;
            rows.Children.Add(line);
        }
        if (filtered.Length == 0)
            rows.Children.Add(Empty(!store.IsAvailable ? "Customer data could not be loaded." :
                all.Length == 0 ? "Add a customer to get started." : "No customers match these filters."));
        RebuildPagination(start, count);
    }

    private void RebuildPagination(int start, int count)
    {
        pagination.Children.Clear();
        var nextSize = new ComboBox { ItemsSource = new[] { 5, 10, 20 }, SelectedItem = pageSize, Width = 65, MinHeight = 34, Margin = new Thickness(8, 0, 11, 0) };
        nextSize.SelectionChanged += (_, _) => { pageSize = (int)nextSize.SelectedItem; ResetPage(); };
        var buttons = Horizontal(Text("Rows per page:", 14, true), nextSize);
        void PageButton(string caption, int target, string description, bool active = false)
        {
            var button = Action(caption, () => { pageIndex = target; Refresh(); }, primary: active);
            button.Margin = new Thickness(3, 0, 0, 0);
            button.IsEnabled = target >= 0 && target < count && (active || target != pageIndex);
            System.Windows.Automation.AutomationProperties.SetName(button, description);
            buttons.Children.Add(button);
        }
        PageButton("«", 0, "First page");
        PageButton("‹", pageIndex - 1, "Previous page");
        var first = Math.Clamp(pageIndex - 2, 0, Math.Max(0, count - 5));
        for (var i = first; i < Math.Min(first + 5, count); i++)
            PageButton($"{i + 1}", i, $"Page {i + 1}", i == pageIndex);
        PageButton("›", pageIndex + 1, "Next page");
        PageButton("»", count - 1, "Last page");
        DockPanel.SetDock(buttons, System.Windows.Controls.Dock.Right);
        pagination.Children.Add(buttons);
        pagination.Children.Add(Text($"Showing {(filtered.Length == 0 ? 0 : start + 1):N0} – {Math.Min(start + pageSize, filtered.Length):N0} of {filtered.Length:N0} customers", 14));
    }

    internal static bool TrySave(Action save)
    {
        try { save(); return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Ui.Notice(error.Message);
            return false;
        }
    }
}
