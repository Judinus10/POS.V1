using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Xpos.UI.Controls;
using Xpos.UI.Models;

namespace Xpos.UI.Views;

public sealed partial class SalesView : UserControl
{
    private record Line(string Name, decimal Quantity, decimal Price)
    {
        public decimal? SavedTotal { get; init; }
        public string? OfferText { get; init; }
        public decimal Total => SavedTotal ?? Quantity * Price;
    }

    private record Receipt(int Number, DateTime At, string Payment, Line[] Lines, decimal Discount = 0, decimal? PreviewListTotal = null)
    {
        public CompletedReceipt? Snapshot { get; init; }
        public string Code => $"RCP-{Number:D6}";
        public decimal Subtotal => Snapshot?.Pricing.Subtotal ?? Lines.Sum(line => line.Total);
        public decimal Total => Snapshot?.Pricing.Total ?? Subtotal - Discount;
        public decimal ListTotal => PreviewListTotal ?? Total;
    }

    private static readonly DateTime SampleDate = new(2026, 11, 15);
    private static readonly Brush Green = Paint("#166400");
    private static readonly Brush BorderColor = Paint("#E1E5EA");
    private static readonly Brush Selected = Paint("#ECF9E4");
    private static readonly double[] ReceiptWidths = [1.08, 1.58, .50, .81, 1.15];
    private static readonly double[] LineWidths = [.3, 1.8, .43, 1, 1];
    private Receipt[] receipts = BuildSamples();
    private readonly Dictionary<string, Action<DateTime>> dateWriters = [];
    private readonly HashSet<int> returned = [1212, 1211];

    private readonly TextBox query = new();
    private DateTime from = SampleDate;
    private DateTime to = SampleDate;
    private readonly ComboBox payment = new() { ItemsSource = new[] { "All Payments", "Cash", "Card", "Other" }, SelectedIndex = 0 };
    private readonly ComboBox perPage = new() { ItemsSource = new[] { 8, 16, 24 }, SelectedIndex = 0 };
    private readonly StackPanel salesRows = new();
    private readonly StackPanel details = new();
    private readonly StackPanel navigation = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock pageLabel = Label("", 13);
    private readonly TextBlock[] figures = [Label("", 22, true), Label("", 22, true), Label("", 20, true), Label("", 22, true)];
    private readonly Button printButton;
    private readonly Button returnButton;
    private Receipt[] filtered = [];
    private Receipt? selected;
    private int page;
    private const string ReturnIcon = "M 3,4 V 10 H 9 M 3,10 A 9,9 0 1 1 4,17";
    private const string CalendarIcon = "M 3,5 H 21 V 22 H 3 Z M 3,10 H 21 M 8,2 V 7 M 16,2 V 7 M 7,14 H 9 M 12,14 H 14 M 17,14 H 19";

    public SalesView()
    {
        printButton = ProductsView.ActionButton("Reprint Receipt (F8)", Reprint, DashboardIcons.Printer);
        returnButton = ProductsView.ActionButton("Process Return", ProcessReturn, ReturnIcon);
        LoadSavedReceipts(initial: true);
        Content = BuildLayout();
        Loaded += (_, _) => { LoadSavedReceipts(); Search(); };
        perPage.SelectionChanged += (_, _) => { page = 0; RefreshList(); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.F8)
                return;
            e.Handled = true;
            Reprint();
        };
        query.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                Search();
        };
        Search();
    }

    private DockPanel BuildLayout()
    {
        var root = new DockPanel();
        var header = new DockPanel { Margin = new Thickness(7, 0, 2, 17), MinHeight = 57 };
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        printButton.Height = returnButton.Height = 42;
        actions.Children.Add(printButton);
        actions.Children.Add(returnButton);
        DockPanel.SetDock(actions, Dock.Right);
        header.Children.Add(actions);
        var heading = Heading("Sales History", DashboardIcons.Receipt, 28);
        heading.Children.Add(Label("Find, view, reprint or return a past sale", 15));
        header.Children.Add(heading);

        var top = new StackPanel { Margin = new Thickness(0, 0, 0, 0) };
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        var filters = GridOf(3.1, 2.8, 1.55, 1.05);
        filters.Height = 45;
        filters.Margin = new Thickness(0, 0, 0, 16);
        top.Children.Add(filters);
        var search = new DockPanel();
        var searchIcon = Icon(DashboardIcons.Search, 22, Green);
        searchIcon.Margin = new Thickness(11, 0, 7, 0);
        search.Children.Add(searchIcon);
        var field = new Grid();
        query.Margin = new Thickness(0);
        query.Padding = new Thickness(4, 0, 5, 0);
        query.VerticalContentAlignment = VerticalAlignment.Center;
        query.Background = Brushes.Transparent;
        query.BorderThickness = new Thickness(0);
        System.Windows.Automation.AutomationProperties.SetName(query, "Search receipt, product or cashier");
        field.Children.Add(query);
        var hint = Label("Search receipt, product or cashier...", 14, color: Paint("#515B68"));
        hint.IsHitTestVisible = false;
        hint.Margin = new Thickness(4, 0, 0, 0);
        query.TextChanged += (_, _) => hint.Visibility = query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        field.Children.Add(hint);
        search.Children.Add(field);
        Place(filters, Frame(search), 0, new Thickness(0, 0, 14, 0));
        var dates = GridOf(.33, 1.25, .28, 1.25);
        Place(dates, Icon(CalendarIcon, 18, Green), 0, new Thickness(8, 0, 0, 0));
        Place(dates, DateField("From date", from, value => from = value), 1);
        Place(dates, Label("to", 13), 2, new Thickness(8, 0, 0, 0));
        Place(dates, DateField("To date", to, value => to = value), 3, new Thickness(0, 0, 8, 0));
        Place(filters, Frame(dates), 1, new Thickness(0, 0, 14, 0));
        payment.Margin = new Thickness(0);
        payment.Padding = new Thickness(12, 0, 8, 0);
        payment.VerticalContentAlignment = VerticalAlignment.Center;
        payment.BorderThickness = new Thickness(0);
        payment.Background = Brushes.Transparent;
        System.Windows.Automation.AutomationProperties.SetName(payment, "Payment method");
        Place(filters, Frame(payment), 2, new Thickness(0, 0, 14, 0));
        var go = ProductsView.ActionButton("Search", Search, DashboardIcons.Search, true);
        go.Margin = new Thickness(0);
        go.Height = 43;
        Place(filters, go, 3);

        var cards = GridOf(1.00, .90, 1.04, 1.24);
        cards.Margin = new Thickness(0, 0, 0, 16);
        Place(cards, Metric("Total Sales", figures[0], DashboardIcons.Cart, "#EEF9E9", "#176500"), 0);
        Place(cards, Metric("Transactions", figures[1], DashboardIcons.Receipt, "#EAF2FC", "#245AC8"), 1);
        Place(cards, Metric("Returns", figures[2], ReturnIcon, "#F4EEFC", "#7228C2"), 2);
        Place(cards, Metric("Discounts", figures[3], DashboardIcons.Tag, "#FCF6E4", "#A96600", true), 3);
        top.Children.Add(cards);

        var footer = new DockPanel { Margin = new Thickness(4, 15, 0, 16) };
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        DockPanel.SetDock(pageLabel, Dock.Left);
        footer.Children.Add(pageLabel);
        var pager = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var size = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0) };
        size.Children.Add(Label("Rows per page:", 13, true));
        perPage.Width = 66;
        perPage.Margin = new Thickness(9, 0, 0, 0);
        size.Children.Add(perPage);
        pager.Children.Add(size);
        pager.Children.Add(navigation);
        footer.Children.Add(pager);

        var body = GridOf(1.4, 1);
        root.Children.Add(body);
        Place(body, Frame(Scroll(salesRows)), 0, new Thickness(0, 0, 15, 0));
        Place(body, Frame(Scroll(details)), 1);
        return root;
    }

    private void Search()
    {
        LoadSavedReceipts();
        if (from > to)
        {
            Ui.Notice("Choose a valid start and end date.");
            return;
        }

        var key = query.Text.Trim();
        filtered = receipts.Where(receipt =>
            receipt.At.Date >= from.Date && receipt.At.Date <= to.Date &&
            (payment.SelectedIndex == 0 || receipt.Payment == payment.SelectedItem as string) &&
            (receipt.Code.Contains(key, StringComparison.OrdinalIgnoreCase) ||
             (receipt.Snapshot?.Operator ?? "Operator").Contains(key, StringComparison.OrdinalIgnoreCase) ||
             receipt.Lines.Any(line => line.Name.Contains(key, StringComparison.OrdinalIgnoreCase)))).ToArray();
        page = 0;
        selected = filtered.FirstOrDefault();
        RefreshList();
    }

    private void RefreshList()
    {
        var size = (int)(perPage.SelectedItem ?? 8);
        var pages = Math.Max(1, (filtered.Length + size - 1) / size);
        page = Math.Clamp(page, 0, pages - 1);
        var start = page * size;
        var window = filtered.Skip(start).Take(size).ToArray();
        if (!window.Contains(selected))
            selected = window.FirstOrDefault();

        salesRows.Children.Clear();
        salesRows.Children.Add(GridRow(ReceiptWidths, ["Receipt No.", "Date & Time", "Items", "Payment", "Total"], 48, header: true));
        foreach (var receipt in window)
        {
            var active = selected == receipt;
            var color = active ? Green : Paint("#151819");
            var row = GridRow(ReceiptWidths,
                [receipt.Code, receipt.At.ToString("dd MMM yyyy, hh:mm tt"), receipt.Lines.Length.ToString(),
                 receipt.Payment, Money(receipt.ListTotal)], 41, active: active);
            foreach (TextBlock label in row.Children)
            {
                label.Foreground = color;
                if (Grid.GetColumn(label) is 0 or 4)
                    label.FontWeight = FontWeights.Bold;
            }
            var hit = new Button { Content = row, Template = RowTemplate.Value, Background = Brushes.Transparent, Margin = new Thickness(0) };
            System.Windows.Automation.AutomationProperties.SetName(hit, receipt.Code);
            hit.Click += (_, _) => { selected = receipt; RefreshList(); };
            salesRows.Children.Add(RowBorder(hit));
        }

        if (window.Length == 0)
            salesRows.Children.Add(new Border { Padding = new Thickness(14), Child = Label("No matching transactions", 14) });

        figures[0].Text = Money(filtered.Sum(receipt => receipt.ListTotal));
        figures[1].Text = filtered.Length.ToString();
        var refunds = filtered.Where(receipt => returned.Contains(receipt.Number)).ToArray();
        figures[2].Text = $"{refunds.Length}   ({Money(refunds.Sum(receipt => receipt.Total))})";
        figures[3].Text = Money(filtered.Sum(receipt => receipt.Discount));
        pageLabel.Text = window.Length == 0 ? "Showing 0 transactions"
            : $"Showing {start + 1} – {start + window.Length} of {filtered.Length} transactions";
        navigation.Children.Clear();
        AddPage("«", 0, page > 0);
        AddPage("‹", page - 1, page > 0);
        var first = Math.Clamp(page - 2, 0, Math.Max(0, pages - 5));
        for (var index = first; index < Math.Min(pages, first + 5); index++)
            AddPage((index + 1).ToString(), index, true);
        AddPage("›", page + 1, page + 1 < pages);
        AddPage("»", pages - 1, page + 1 < pages);
        RenderReceipt();
    }

    private void RenderReceipt()
    {
        details.Children.Clear();
        printButton.IsEnabled = selected is not null;
        returnButton.IsEnabled = selected is { Snapshot: null } && !returned.Contains(selected.Number);
        returnButton.ToolTip = selected?.Snapshot != null ? "Returns for persisted sales require the separate return workflow." : null;
        if (selected is not Receipt receipt)
        {
            details.Children.Add(new Border { Padding = new Thickness(16), Child = Label("Select a receipt", 15) });
            return;
        }

        var head = new DockPanel { Margin = new Thickness(12, 8, 12, 15) };
        var isReturned = returned.Contains(receipt.Number);
        var badge = new Border
        {
            Background = isReturned ? Paint("#6E6770") : Green, CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 3, 10, 3), VerticalAlignment = VerticalAlignment.Top,
            Child = Label(isReturned ? "Returned" : "Completed", 12, true, Brushes.White)
        };
        DockPanel.SetDock(badge, Dock.Right);
        head.Children.Add(badge);
        var heading = Heading($"Receipt: {receipt.Code}", DashboardIcons.Receipt, 18);
        var metadata = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 4, 0, 0) };
        metadata.Children.Add(Icon(CalendarIcon, 14, Green));
        var time = Label(receipt.At.ToString("dd MMM yyyy, hh:mm tt"), 12);
        time.Margin = new Thickness(6, 0, 12, 0);
        metadata.Children.Add(time);
        metadata.Children.Add(Icon("M 16,6 A 4,4 0 1 1 8,6 A 4,4 0 1 1 16,6 M 5,21 V 18 A 7,6 0 0 1 19,18 V 21 Z", 14, Green));
        var cashier = Label("Cashier: " + (receipt.Snapshot?.Operator ?? "Operator"), 12);
        cashier.Margin = new Thickness(6, 0, 0, 0);
        metadata.Children.Add(cashier);
        heading.Children.Add(metadata);
        head.Children.Add(heading);
        details.Children.Add(head);

        details.Children.Add(GridRow(LineWidths, ["#", "Item", "Qty", "Price (LKR)", "Total (LKR)"], 30, header: true));
        for (var i = 0; i < receipt.Lines.Length; i++)
        {
            var item = receipt.Lines[i];
            details.Children.Add(GridRow(LineWidths,
                [(i + 1).ToString(), item.Name, item.Quantity.ToString(), item.Price.ToString("N2"), item.Total.ToString("N2")], 27));
        }

        if (receipt.Snapshot != null)
            foreach (var line in receipt.Snapshot.Pricing.Lines.Where(line => line.DiscountAmount > 0))
                details.Children.Add(new Border { Padding = new Thickness(10, 3, 10, 3), Child = Label($"{line.Name}: {line.OfferName ?? "Manual discount"} · saved {Money(line.DiscountAmount)}", 12, color: Green) });
        details.Children.Add(DetailTotal("Subtotal", Money(receipt.Subtotal)));
        details.Children.Add(DetailTotal("Discount", $"- {Money(receipt.Discount)}", discount: true));
        details.Children.Add(DetailTotal("Total", Money(receipt.Total), emphasized: true));
        details.Children.Add(DetailTotal("Payment Method", receipt.Payment, paymentIcon: true));
    }

    private void AddPage(string title, int index, bool enabled)
    {
        var button = ProductsView.ActionButton(title, () => { page = index; RefreshList(); }, primary: enabled && index == page);
        button.IsEnabled = enabled;
        button.MinWidth = 32;
        button.Height = 35;
        button.Padding = new Thickness(6, 4, 6, 4);
        button.Margin = new Thickness(3, 0, 0, 0);
        navigation.Children.Add(button);
    }

    private void ProcessReturn()
    {
        if (selected is not Receipt receipt || receipt.Snapshot != null || returned.Contains(receipt.Number))
            return;
        if (MessageBox.Show(Window.GetWindow(this), $"Mark {receipt.Code} as returned in this preview?",
                "Process Return", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            returned.Add(receipt.Number);
            RefreshList();
        }
    }

    private void Reprint()
    {
        if (selected is not Receipt receipt)
            return;
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
            return;

        var document = new FlowDocument { FontSize = 12, PagePadding = new Thickness(24) };
        document.Blocks.Add(new Paragraph(new Run($"XPOS Grocery\n{receipt.Code}\n{receipt.At:dd MMM yyyy, hh:mm tt}\n{(receipt.Snapshot == null ? "Preview receipt" : "Completed sale")}")));
        foreach (var item in receipt.Lines)
        {
            document.Blocks.Add(new Paragraph(new Run($"{item.Quantity} × {item.Name}   {Money(item.Total)}")));
            if (item.OfferText != null) document.Blocks.Add(new Paragraph(new Run(item.OfferText)));
        }
        document.Blocks.Add(new Paragraph(new Run($"Subtotal {Money(receipt.Subtotal)}\nDiscount {Money(receipt.Discount)}\nTotal {Money(receipt.Total)}\nPayment: {receipt.Payment}")));
        document.PageWidth = dialog.PrintableAreaWidth;
        document.PageHeight = dialog.PrintableAreaHeight;
        document.ColumnWidth = dialog.PrintableAreaWidth;
        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, receipt.Code);
    }

    private static Receipt[] BuildSamples()
    {
        Receipt Sample(int number, int hour, int minute, string payment, int lines, decimal total)
        {
            var names = new[] { "Bread (Loaf)", "Rice (White) 1 kg", "Tea Leaves 200 g", "Cooking Oil 1 L",
                "Wheat Flour 1 kg", "Eggs (Pack of 10)", "Milk Powder 400 g", "Sugar 1 kg" };
            var price = decimal.Floor(total / lines * 100) / 100;
            return new(number, SampleDate.AddHours(hour).AddMinutes(minute), payment,
                names.Take(lines).Select((name, index) => new Line(name, 1, index == lines - 1
                    ? total - price * (lines - 1) : price)).ToArray());
        }

        Receipt[] initial =
        [
            new(1248, SampleDate.AddHours(10).AddMinutes(42), "Card",
            [
                new("Milk Powder 400 g", 1, 1250), new("Bread (Loaf)", 2, 220),
                new("Eggs (Pack of 10)", 1, 680), new("Rice (White) 1 kg", 1, 320),
                new("Cooking Oil 1 L", 1, 1180), new("Tea Leaves 200 g", 1, 560)
            ], 350, PreviewListTotal: 2580),
            Sample(1247, 10, 28, "Cash", 4, 1245), Sample(1246, 10, 15, "Card", 8, 5320),
            Sample(1245, 9, 56, "Cash", 3, 980), Sample(1244, 9, 41, "Card", 7, 3760),
            Sample(1243, 9, 20, "Cash", 5, 2150), Sample(1242, 8, 55, "Cash", 2, 680),
            Sample(1241, 8, 32, "Card", 4, 1980)
        ];
        return [.. initial, .. Enumerable.Range(0, 30).Select(index =>
            Sample(1240 - index, 8, 24 - index * 3, index % 2 == 0 ? "Cash" : "Card", 1, index >= 28 ? 280 : index == 27 ? 195 : 200))];
    }

    private Grid DateField(string name, DateTime date, Action<DateTime> update)
    {
        var container = new Grid();
        var calendar = new Calendar { SelectedDate = date, DisplayDate = date };
        var label = Label(date.ToString("dd MMM yyyy"), 13, true);
        var button = new Button
        {
            Content = label, Template = RowTemplate.Value, Margin = new Thickness(0),
            Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Center
        };
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        var popup = new Popup
        {
            Child = calendar, PlacementTarget = button, Placement = PlacementMode.Bottom,
            StaysOpen = false, AllowsTransparency = true
        };
        button.Click += (_, _) => { popup.IsOpen = !popup.IsOpen; };
        popup.Opened += (_, _) => calendar.Focus();
        calendar.SelectedDatesChanged += (_, _) =>
        {
            if (calendar.SelectedDate is not DateTime value)
                return;
            label.Text = value.ToString("dd MMM yyyy");
            update(value);
            popup.IsOpen = false;
            button.Focus();
        };
        calendar.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Escape or Key.Enter)
            {
                popup.IsOpen = false;
                button.Focus();
                e.Handled = true;
            }
        };
        dateWriters[name] = value => { calendar.SelectedDate = value; calendar.DisplayDate = value; label.Text = value.ToString("dd MMM yyyy"); update(value); };
        container.Children.Add(button);
        container.Children.Add(popup);
        return container;
    }

    private static readonly Lazy<ControlTemplate> RowTemplate = new(() => (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="Surface" Background="{TemplateBinding Background}">
            <ContentPresenter HorizontalAlignment="Stretch"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Surface" Property="BorderBrush" Value="#398822"/>
              <Setter TargetName="Surface" Property="BorderThickness" Value="1"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """));

    private static Border Metric(string name, TextBlock value, string glyph, string background, string accent, bool last = false)
    {
        var dock = new DockPanel();
        var badge = new Border
        {
            Width = 43, Height = 43, Background = Paint(accent), CornerRadius = new CornerRadius(21),
            Margin = new Thickness(0, 0, 10, 0), Child = Icon(glyph, 26, Paint(accent))
        };
        badge.Background.Opacity = .08;
        DockPanel.SetDock(badge, Dock.Left);
        dock.Children.Add(badge);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(Label(name, 14));
        labels.Children.Add(value);
        dock.Children.Add(labels);
        return new Border
        {
            Child = dock, Background = Paint(background), CornerRadius = new CornerRadius(13),
            MinHeight = 76, Padding = new Thickness(11, 8, 9, 8), Margin = new Thickness(0, 0, last ? 0 : 14, 0)
        };
    }

    private static StackPanel Heading(string title, string glyph, int size)
    {
        var panel = new StackPanel();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Icon(glyph, size + 3, Green);
        icon.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(icon);
        row.Children.Add(Label(title, size, true));
        panel.Children.Add(row);
        return panel;
    }

    private static Border DetailTotal(string title, string amount, bool emphasized = false, bool discount = false, bool paymentIcon = false)
    {
        var row = new DockPanel { LastChildFill = true };
        var value = Label(amount, emphasized ? 18 : 14, emphasized || discount, discount ? Green : null);
        DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(value);
        if (paymentIcon)
        {
            var icon = Icon("M 2,4 H 22 V 20 H 2 Z M 2,9 H 22 M 5,15 H 10", 18, Green);
            DockPanel.SetDock(icon, Dock.Left);
            icon.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(icon);
        }
        row.Children.Add(Label(title, emphasized ? 17 : 14, emphasized || paymentIcon));
        return new Border
        {
            Child = row, Padding = new Thickness(9, paymentIcon ? 11 : 5, 9, paymentIcon ? 11 : 5),
            Margin = new Thickness(9, paymentIcon ? 8 : 0, 9, 0), Background = emphasized ? Selected : Brushes.Transparent,
            CornerRadius = new CornerRadius(emphasized ? 6 : 0),
            BorderBrush = BorderColor, BorderThickness = new Thickness(0, paymentIcon ? 1 : 0, 0, emphasized ? 0 : 1)
        };
    }

    private static Grid GridRow(double[] widths, string[] values, int height, bool header = false, bool active = false)
    {
        var grid = GridOf(widths);
        grid.MinHeight = height;
        grid.Background = header ? Paint("#F2F4F6") : active ? Selected : Brushes.White;
        for (var index = 0; index < values.Length; index++)
        {
            var label = Label(values[index], header ? 12 : 13, header);
            if (index == values.Length - 1 || (ReferenceEquals(widths, LineWidths) && index == 3))
                label.TextAlignment = TextAlignment.Right;
            else if (index == 2)
                label.TextAlignment = TextAlignment.Center;
            Place(grid, label, index, new Thickness(index == 0 ? 13 : 4, 0, index == values.Length - 1 ? 13 : 5, 0));
        }
        return grid;
    }

    private static Border RowBorder(UIElement row) => new() { Child = row, BorderBrush = BorderColor, BorderThickness = new Thickness(0, 0, 0, 1) };
    private static ScrollViewer Scroll(UIElement child) => new() { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private static Border Frame(UIElement child) => new()
    {
        Child = child, Background = Brushes.White, CornerRadius = new CornerRadius(12),
        BorderBrush = BorderColor, BorderThickness = new Thickness(1)
    };

    private static Grid GridOf(params double[] widths)
    {
        var grid = new Grid();
        foreach (var width in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        return grid;
    }

    private static void Place(Grid grid, FrameworkElement item, int column, Thickness margin = default)
    {
        item.Margin = margin;
        Grid.SetColumn(item, column);
        grid.Children.Add(item);
    }

    private static System.Windows.Shapes.Path Icon(string glyph, int size, Brush color) => new()
    {
        Data = Geometry.Parse(glyph), Width = size, Height = size, Stretch = Stretch.Uniform,
        Stroke = color, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center
    };

    private static TextBlock Label(string text, int size, bool bold = false, Brush? color = null) => new()
    {
        Text = text, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        VerticalAlignment = VerticalAlignment.Center, Foreground = color ?? Paint("#17191D"),
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    private static string Money(decimal amount) => $"LKR {amount:N2}";
    private static Brush Paint(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
}
