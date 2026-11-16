using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static Xpos.UI.Views.CustomerUi;

namespace Xpos.UI.Views;

public sealed partial class OffersView
{
    private const string Tag = "M 2,13 L 13,2 H 22 V 11 L 11,22 Z M 17,7 H 18";
    private const string CalendarGlyph = "M 3,5 H 21 V 22 H 3 Z M 3,10 H 21 M 8,2 V 7 M 16,2 V 7 M 7,14 H 9 M 12,14 H 14 M 16,14 H 18 M 7,18 H 9 M 12,18 H 14";
    private const string Pause = "M 22,12 A 10,10 0 1 1 2,12 A 10,10 0 1 1 22,12 M 9,7 V 17 M 15,7 V 17";
    private const string Copy = "M 7,17 H 3 V 2 H 17 V 6 M 8,7 H 22 V 22 H 8 Z";
    private const string Info = "M 22,12 A 10,10 0 1 1 2,12 A 10,10 0 1 1 22,12 M 12,7 V 8 M 12,11 V 17";
    private const string Report = "M 2,22 H 23 M 5,22 V 13 H 10 V 22 M 10,13 V 8 H 15 V 22 M 15,8 V 3 H 20 V 22";
    private const string Arrow = "M 2,12 H 22 M 14,4 L 22,12 L 14,20";
    private static readonly double[] Widths = [.42, 2.05, 1.28, 1.08, 1.31, 2.16, .97, 1.22];
    private static readonly string[] Labels = ["Active Offers", "Scheduled", "Inactive", "Total Offers"];
    private static readonly string[] Glyphs = [Gift, CalendarGlyph, Pause, Tag];
    private static readonly string[] Tints = ["#F0FAE9", "#EDF4FF", "#FFF8E7", "#F5EEFE"];
    private static readonly string[] Accents = ["#176500", "#124CF0", "#BC7600", "#710ED4"];

    private readonly TextBox search = new()
    {
        Style = null, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
        Padding = new Thickness(0), FontSize = 14, VerticalAlignment = VerticalAlignment.Center
    };
    private readonly ComboBox status = Picker("All Status", "Active", "Scheduled", "Inactive");
    private readonly ComboBox types = Picker("All Types", "Percentage", "Fixed Amount", "Special Price");
    private readonly ComboBox periods = Picker("All Periods", "Includes today", "Starts in next 7 days", "Ended before today");
    private readonly ComboBox pageSize = Picker(5, 10, 20);
    private readonly Grid metrics = Columns(1, 1, 1, 1);
    private readonly StackPanel table = new();
    private readonly StackPanel summary = new();
    private readonly StackPanel pagination = Horizontal();
    private readonly TextBlock pageInfo = Text("", 13, false, Muted);
    private int page;

    private FrameworkElement Build()
    {
        var body = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        var create = Action("Create Offer", () => EditOffer(null), Plus, true);
        create.MinWidth = 154;
        create.MinHeight = 41;
        body.Children.Add(Heading("Offers & Promotions", "Create and manage product offers and discounts", Tag, create));

        metrics.Margin = new Thickness(0, 0, 0, 13);
        body.Children.Add(metrics);

        var toolbar = Columns(2.5, 1, 1, 1);
        toolbar.Margin = new Thickness(0, 0, 0, 13);
        var searchArea = new Grid();
        var placeholder = Text("Search offer by product name or SKU...", 14, false, Muted);
        placeholder.IsHitTestVisible = false;
        searchArea.Children.Add(search);
        searchArea.Children.Add(placeholder);
        search.TextChanged += (_, _) =>
        {
            placeholder.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ResetPage();
        };
        AutomationProperties.SetName(search, "Search offers");
        Add(toolbar, Filter(searchArea, Search, 16), 0);
        Add(toolbar, Filter(status, Tag, 16), 1);
        Add(toolbar, Filter(types, Layers, 16), 2);
        Add(toolbar, Filter(periods, CalendarGlyph, 0), 3);
        AutomationProperties.SetName(status, "Filter by status");
        AutomationProperties.SetName(types, "Filter by offer type");
        AutomationProperties.SetName(periods, "Filter by period");
        foreach (var selector in new[] { status, types, periods, pageSize })
            selector.SelectionChanged += (_, _) => ResetPage();
        body.Children.Add(toolbar);

        var listing = new StackPanel();
        listing.Children.Add(table);
        var pager = new DockPanel { Margin = new Thickness(11, 9, 9, 9) };
        var sizes = Horizontal(Text("Rows per page:", 13, true), pageSize);
        pageSize.Margin = new Thickness(10, 0, 14, 0);
        pageSize.Width = 62;
        AutomationProperties.SetName(pageSize, "Rows per page");
        var right = Horizontal(sizes, pagination);
        DockPanel.SetDock(right, Dock.Right);
        pager.Children.Add(right);
        pager.Children.Add(pageInfo);
        listing.Children.Add(pager);
        var tableCard = Card(listing, 0);
        tableCard.ClipToBounds = true;
        body.Children.Add(tableCard);

        var lower = Columns(1, 2.2);
        lower.Margin = new Thickness(0, 14, 0, 0);
        var summaryCard = Card(summary, 12);
        summaryCard.Margin = new Thickness(0, 0, 13, 0);
        Add(lower, summaryCard, 0);
        Add(lower, HowOffersWork(), 1);
        body.Children.Add(lower);
        return Scroll(body);
    }

    private static ComboBox Picker(params object[] values) => new()
    {
        ItemsSource = values, SelectedIndex = 0, MinHeight = 33, VerticalAlignment = VerticalAlignment.Center,
        BorderThickness = new Thickness(0), Background = Brushes.Transparent
    };

    private static Border Filter(UIElement control, string glyph, double gap)
    {
        var row = new DockPanel { Height = 37, LastChildFill = true };
        var icon = Icon(glyph, 18);
        icon.Margin = new Thickness(0, 0, 9, 0);
        row.Children.Add(icon);
        row.Children.Add(control);
        var frame = Card(row, 0);
        frame.Padding = new Thickness(10, 0, 6, 0);
        frame.Margin = new Thickness(0, 0, gap, 0);
        return frame;
    }

    private void ResetPage()
    {
        page = 0;
        Refresh();
    }

    private void Refresh()
    {
        var today = DateTime.Today;
        int[] counts = [
            offers.Count(item => item.Status(today) == "Active"),
            offers.Count(item => item.Status(today) == "Scheduled"),
            offers.Count(item => item.Status(today) == "Inactive"),
            offers.Count
        ];
        metrics.Children.Clear();
        for (var index = 0; index < counts.Length; index++)
        {
            var card = Metric(Labels[index], $"{counts[index]:N0}", Glyphs[index], Tints[index], Accents[index]);
            card.Margin = new Thickness(0, 0, index < 3 ? 13 : 0, 0);
            Add(metrics, card, index);
        }
        UpdateSummary(counts);

        var query = search.Text.Trim();
        var products = readProducts().ToLookup(item => item.Barcode, StringComparer.OrdinalIgnoreCase);
        var visible = offers.Select(offer => (Offer: offer,
                Product: products[offer.Product.Barcode].FirstOrDefault() ?? offer.Product))
            .Where(row => new[] { row.Product.Name, row.Product.Sku, row.Product.Barcode }
                .Any(value => value.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .Where(row => status.SelectedIndex <= 0 || row.Offer.Status(today) == status.SelectedItem as string)
            .Where(row => types.SelectedIndex <= 0 || row.Offer.Type == types.SelectedIndex - 1)
            .Where(row => periods.SelectedIndex switch
            {
                1 => row.Offer.Starts <= today && row.Offer.Ends >= today,
                2 => row.Offer.Starts > today && row.Offer.Starts <= today.AddDays(7),
                3 => row.Offer.Ends < today,
                _ => true
            }).ToArray();

        var size = pageSize.SelectedItem is int selectedSize ? selectedSize : 5;
        var pages = Math.Max(1, (visible.Length + size - 1) / size);
        page = Math.Clamp(page, 0, pages - 1);
        var start = page * size;
        table.Children.Clear();
        table.Children.Add(Line(true, false, Text("#", 13, true), Text("Product", 13, true), Text("Offer Type", 13, true),
            Text("Offer Details", 13, true), Text("Offer Price (LKR)", 13, true), Text("Period", 13, true),
            Text("Status", 13, true), Text("Actions", 13, true)));
        for (var index = start; index < Math.Min(start + size, visible.Length); index++)
        {
            var (offer, product) = visible[index];
            table.Children.Add(OfferRow(offer, product, index + 1, index == start, today));
        }
        if (visible.Length == 0)
        {
            var empty = Text(offers.Count == 0 ? "Create an offer to get started." : "No offers match these filters.", 14, false, Muted);
            empty.Margin = new Thickness(15, 20, 10, 20);
            table.Children.Add(empty);
        }
        pageInfo.Text = $"Showing {(visible.Length == 0 ? 0 : start + 1)} – {Math.Min(start + size, visible.Length)} of {visible.Length:N0} offers";
        UpdatePagination(pages);
    }

    private Border OfferRow(Offer offer, OfferProduct product, int number, bool highlighted, DateTime today)
    {
        var photo = product.Image is null ? (UIElement)Icon(Tag, 22) :
            new Image { Source = product.Image, Stretch = Stretch.Uniform };
        var thumb = new Border { Child = photo, Width = 40, Height = 40, Margin = new Thickness(0, 0, 7, 0) };
        var productCell = new DockPanel();
        productCell.Children.Add(thumb);
        var productText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        productText.Children.Add(Text(product.Name, 14, true));
        productText.Children.Add(Text($"SKU: {(string.IsNullOrWhiteSpace(product.Sku) ? product.Barcode : product.Sku)}", 12, false, Muted));
        productCell.Children.Add(productText);
        productCell.ToolTip = offer.Name;

        string detail = offer.Type switch
        {
            0 => $"{offer.Value:0.##}% OFF",
            1 => $"LKR {offer.Value:0.##} OFF",
            _ => $"LKR {offer.Value:N2}"
        };
        var price = new StackPanel();
        price.Children.Add(Text($"{offer.Price(product.Price):N2}", 15, true));
        var regular = Text($"{product.Price:N2}", 12, false, Muted);
        regular.TextDecorations = TextDecorations.Strikethrough;
        price.Children.Add(regular);

        var dateIcon = Icon(CalendarGlyph, 15);
        dateIcon.Margin = new Thickness(0, 0, 7, 0);
        var dates = new DockPanel();
        dates.Children.Add(dateIcon);
        var dateText = Text($"{offer.Starts:dd MMM yyyy} – {offer.Ends:dd MMM yyyy}", 12, true);
        dates.Children.Add(dateText);
        dates.ToolTip = dateText.Text;

        var state = offer.Status(today);
        var stateBadge = state switch
        {
            "Active" => Badge(state, "#D3F6C9", "#126000"),
            "Scheduled" => Badge(state, "#DFEBFD", "#1546C7"),
            _ => Badge(state, "#E6E7EB", "#373E4B")
        };
        var edit = RowAction("Edit offer", CustomerUi.Edit, () => EditOffer(offer), Ink);
        var copy = RowAction("Duplicate offer", Copy, () => EditOffer(offer, duplicate: true), Ink);
        var end = RowAction("End offer", Trash, () => EndOffer(offer), Paint("#D00013"));
        end.IsEnabled = state != "Inactive";

        return Line(false, highlighted, Text(number.ToString(), 13, true), productCell,
            offer.Type == 0 ? Badge("%   Percentage", "#E5F8DB", "#126000") :
                Badge($"LKR   {Types[offer.Type]}", "#F0E7FA", "#5917A1"),
            Text(detail, 13, true), price, dates, stateBadge, Horizontal(edit, copy, end));
    }

    private static Button RowAction(string label, string glyph, Action click, Brush color)
    {
        var button = Action("", click, glyph, color: color);
        button.Background = Brushes.Transparent;
        button.BorderBrush = Brushes.Transparent;
        button.Padding = new Thickness(4, 0, 4, 0);
        button.ToolTip = label;
        AutomationProperties.SetName(button, label);
        return button;
    }

    private static Border Badge(string label, string background, string foreground)
    {
        var badge = Card(Text(label, 12, true, Paint(foreground)), 0, Paint(background));
        badge.Padding = new Thickness(7, 5, 7, 5);
        badge.BorderThickness = new Thickness(0);
        badge.HorizontalAlignment = HorizontalAlignment.Left;
        return badge;
    }

    private static Border Line(bool header, bool highlighted, params FrameworkElement[] cells)
    {
        var row = Columns(Widths);
        for (var index = 0; index < cells.Length; index++)
        {
            cells[index].VerticalAlignment = VerticalAlignment.Center;
            cells[index].Margin = new Thickness(index == 0 ? 10 : 5, 0, 2, 0);
            Add(row, cells[index], index);
        }
        return new Border
        {
            Child = row, Background = Paint(header ? "#F1F2F4" : highlighted ? "#F2FAEB" : "#FFFFFF"),
            BorderBrush = LineBrush, BorderThickness = new Thickness(0, 0, 0, 1), MinHeight = header ? 36 : 46
        };
    }

    private static readonly Brush LineBrush = CustomerUi.Line;

    private void UpdatePagination(int pages)
    {
        pagination.Children.Clear();
        void AddButton(string label, int target, string name, bool selected = false)
        {
            var button = Action(label, () => { page = target; Refresh(); }, primary: selected);
            button.Margin = new Thickness(4, 0, 0, 0);
            button.MinWidth = 29;
            button.MinHeight = 33;
            button.Padding = new Thickness(5, 0, 5, 0);
            button.IsEnabled = target >= 0 && target < pages && (selected || target != page);
            AutomationProperties.SetName(button, name);
            pagination.Children.Add(button);
        }
        AddButton("«", 0, "First page");
        AddButton("‹", page - 1, "Previous page");
        var first = Math.Clamp(page - 1, 0, Math.Max(0, pages - 4));
        for (var i = first; i < Math.Min(first + 4, pages); i++)
            AddButton($"{i + 1}", i, $"Page {i + 1}", i == page);
        AddButton("›", page + 1, "Next page");
        AddButton("»", pages - 1, "Last page");
    }

    private void UpdateSummary(int[] counts)
    {
        summary.Children.Clear();
        summary.Children.Add(Section("Offer Summary", Report, Green));
        string[] labels = ["Active Offers", "Scheduled Offers", "Inactive Offers", "Total Offers"];
        for (var index = 0; index < labels.Length; index++)
        {
            var color = index == 3 ? Green : Ink;
            var row = new DockPanel { MinHeight = 30 };
            var count = Text($"{counts[index]:N0}", 15, true, color);
            DockPanel.SetDock(count, Dock.Right);
            row.Children.Add(count);
            row.Children.Add(Text(labels[index], 14, index == 3, color));
            var box = Card(row, 0, index is 0 or 3 ? Paint("#EFFADB") : Brushes.White);
            box.BorderThickness = new Thickness(0);
            box.Padding = new Thickness(9, 2, 9, 2);
            summary.Children.Add(box);
        }
    }

    private static Border HowOffersWork()
    {
        var panel = new StackPanel();
        panel.Children.Add(Section("How Offers Work", Info, Paint("#124CF0")));
        var steps = Columns(1, 0, 1, 0, 1);
        Add(steps, Step("1. Create Offer", "Select a product and set a discount (percentage or fixed amount).", Tag, Tints[0], Accents[0]), 0);
        Add(steps, Step("2. Set Validity", "Choose start and end dates for the offer.", CalendarGlyph, Tints[1], Accents[1]), 2);
        Add(steps, Step("3. Apply at Checkout", "Checkout price integration is pending in this preview.", Cart, Tints[3], Accents[3]), 4);
        foreach (var index in new[] { 1, 3 })
        {
            var arrow = Icon(Arrow, 16);
            arrow.Margin = new Thickness(8, 0, 8, 0);
            Add(steps, arrow, index);
        }
        panel.Children.Add(steps);
        return Card(panel, 12);
    }

    private static StackPanel Section(string title, string glyph, Brush color)
    {
        var icon = Icon(glyph, 19, color);
        icon.Margin = new Thickness(0, 0, 8, 0);
        var heading = Horizontal(icon, Text(title, 18, true));
        heading.Margin = new Thickness(0, 0, 0, 12);
        return heading;
    }

    private static Border Step(string title, string description, string glyph, string tint, string accent)
    {
        var panel = new StackPanel();
        var icon = Icon(glyph, 25, Paint(accent));
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        icon.Margin = new Thickness(0, 0, 0, 8);
        panel.Children.Add(icon);
        var header = Text(title, 14, true);
        header.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(header);
        var copy = Text(description, 13, false, Muted);
        copy.TextWrapping = TextWrapping.Wrap;
        copy.Margin = new Thickness(0, 4, 0, 0);
        panel.Children.Add(copy);
        var card = Card(panel, 11, Paint(tint));
        card.BorderThickness = new Thickness(0);
        return card;
    }
}
