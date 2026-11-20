using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Xpos.UI.Models;
using Xpos.UI.Controls;
using static Xpos.UI.Views.CustomerUi;

namespace Xpos.UI.Views;

public sealed partial class OffersView
{
    private const string TagGlyph = "M 2,13 L 13,2 H 22 V 11 L 11,22 Z M 17,7 H 18";
    private const string CalendarGlyph = "M 3,5 H 21 V 22 H 3 Z M 3,10 H 21 M 8,2 V 7 M 16,2 V 7";
    private const string Pause = "M 22,12 A 10,10 0 1 1 2,12 A 10,10 0 1 1 22,12 M 9,7 V 17 M 15,7 V 17";
    private static readonly double[] Widths = [.35, 1.6, .8, 1.4, 1.8, 1.5, .8, 1];
    private readonly TextBox search = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0), MinHeight = 0 };
    private readonly ComboBox status = Picker("All Status", "Active", "Scheduled", "Inactive", "Expired");
    private readonly ComboBox types = Picker(new object[] { "All Types" }.Concat(Enum.GetNames<OfferScope>()).ToArray());
    private readonly ComboBox periods = Picker("All Periods", "Today", "This Week", "This Month", "Upcoming", "Expired");
    private readonly ComboBox pageSize = Picker(5, 10, 20);
    private readonly Grid metrics = Columns(1, 1, 1, 1);
    private readonly StackPanel table = new();
    private readonly StackPanel pagination = Horizontal();
    private readonly TextBlock pageInfo = Text("", 13, color: Muted);
    private int page;
    private FrameworkElement Build()
    {
        var root = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        void Top(UIElement item) { DockPanel.SetDock(item, Dock.Top); root.Children.Add(item); }
        Top(Heading("Offers & Promotions", "Create and manage offers, bundles and discounts", TagGlyph,
            Action("Create Offer", () => EditOffer(null), Plus, true)));
        showPreview.Checked += (_, _) => ResetPage(); showPreview.Unchecked += (_, _) => ResetPage(); Top(showPreview);
        metrics.Margin = new Thickness(0, 0, 0, 16); Top(metrics);
        var filters = Columns(2.4, 1, 1.1, 1); filters.Margin = new Thickness(0, 0, 0, 14);
        var input = new Grid(); input.Children.Add(search);
        var hint = Text("Search offer, product, SKU or barcode...", 14, color: Muted); hint.IsHitTestVisible = false; input.Children.Add(hint);
        search.TextChanged += (_, _) => { hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; ResetPage(); };
        Add(filters, Filter(input, Search), 0); Add(filters, Filter(status, TagGlyph), 1);
        Add(filters, Filter(types, Layers), 2); Add(filters, Filter(periods, CalendarGlyph, true), 3); Top(filters);
        foreach (var picker in new[] { status, types, periods, pageSize }) picker.SelectionChanged += (_, _) => ResetPage();
        var pager = new DockPanel { Margin = new Thickness(8, 12, 0, 0) };
        var right = Horizontal(Text("Rows per page", 13), pageSize, pagination);
        pageSize.Width = 65; pageSize.Margin = new Thickness(8, 0, 10, 0);
        DockPanel.SetDock(right, Dock.Right); pager.Children.Add(right); pager.Children.Add(pageInfo);
        DockPanel.SetDock(pager, Dock.Bottom); root.Children.Add(pager);
        root.Children.Add(Card(Scroll(table), 0)); return root;
    }
    private static ComboBox Picker(params object[] values) => new() { ItemsSource = values, SelectedIndex = 0, Height = 42 };
    private static Border Filter(UIElement control, string glyph, bool last = false)
    {
        var row = new DockPanel { Height = 42 };
        var icon = Icon(glyph, 19); icon.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(icon);
        if (control is ComboBox combo) { combo.MinHeight = 0; combo.BorderThickness = new Thickness(0); combo.Background = Brushes.Transparent; }
        row.Children.Add(control); var border = Card(row, 0); border.Padding = new Thickness(10, 0, 7, 0);
        border.Margin = new Thickness(0, 0, last ? 0 : 14, 0); return border;
    }
    private void ResetPage() { page = 0; Refresh(); }
    private void Refresh()
    {
        try
        {
            catalog = PromotionStore.Read(); offers.Clear(); offers.AddRange(catalog.Offers); if (showPreview.IsChecked == true) offers.AddRange(PreviewOffers); loadError = null;
            var now = DateTimeOffset.UtcNow;
            lastStatus = catalog.Revision + Local(now).ToString("yyyyMMdd") + string.Join("|", offers.Select(o => o.Status(now) + (now < o.Starts) + (now >= o.Ends)));
            metrics.Children.Clear();
            string[] labels = ["Active Offers", "Scheduled Offers", "Inactive Offers", "Total Offers"];
            string[] icons = [Gift, CalendarGlyph, Pause, TagGlyph];
            string[] tints = ["#F0FAE9", "#EDF4FF", "#FFF8E7", "#F5EEFE"];
            string[] colors = ["#176500", "#124CF0", "#BC7600", "#710ED4"];
            int[] counts = [offers.Count(o => o.Status(now) == "Active"), offers.Count(o => o.Status(now) == "Scheduled"), offers.Count(o => !o.Enabled), offers.Count];
            for (var i = 0; i < 4; i++) { var card = Metric(labels[i], counts[i].ToString("N0"), icons[i], tints[i], colors[i]); card.MinHeight = 70; card.Margin = new Thickness(0, 0, i < 3 ? 13 : 0, 0); Add(metrics, card, i); }
            var products = readProducts().ToDictionary(p => p.Id);
            var query = search.Text.Trim();
            var visible = offers.Where(offer => query.Length == 0 || offer.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || PromotionRules.For(offer).Description.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    PromotionRules.For(offer).Categories.Any(c => c.Contains(query, StringComparison.OrdinalIgnoreCase)) || offer.ProductIds.Concat(PromotionRules.For(offer).RewardProducts).Concat(PromotionRules.For(offer).Bundle.SelectMany(b => b.Products)).Any(id => products.TryGetValue(id, out var p) && new[] { p.Name, p.Sku, p.Barcode }.Any(v => v.Contains(query, StringComparison.OrdinalIgnoreCase))))
                .Where(offer => status.SelectedIndex <= 0 || offer.Status(now) == status.SelectedItem as string)
                .Where(offer => types.SelectedIndex <= 0 || PromotionRules.For(offer).Scope.ToString() == types.SelectedItem as string)
                .Where(offer => MatchesPeriod(offer, now)).ToArray();
            var size = (int)(pageSize.SelectedItem ?? 5); var pages = Math.Max(1, (visible.Length + size - 1) / size); page = Math.Clamp(page, 0, pages - 1);
            table.Children.Clear(); table.Children.Add(Line(true, Text("#", 13, true), Text("Offer Name", 13, true), Text("Offer Type", 13, true), Text("Applies To", 13, true), Text("Conditions / Reward", 13, true), Text("Period", 13, true), Text("Status", 13, true), Text("Actions", 13, true)));
            var start = page * size;
            for (var i = start; i < Math.Min(start + size, visible.Length); i++) table.Children.Add(OfferRow(visible[i], null, i + 1));
            if (visible.Length == 0)
            {
                var empty = new StackPanel { Margin = new Thickness(20, 60, 20, 60), HorizontalAlignment = HorizontalAlignment.Center };
                empty.Children.Add(Icon(TagGlyph, 42)); empty.Children.Add(Text(offers.Count == 0 ? "No offers created yet" : "No matching offers found", 20, true));
                if (offers.Count == 0) { empty.Children.Add(Text("Use Create Offer at the top-right to add a promotion. Preview examples are optional and never saved.", 14, color: Muted)); }
                table.Children.Add(empty);
            }
            pageInfo.Text = $"Showing {(visible.Length == 0 ? 0 : start + 1)} – {Math.Min(start + size, visible.Length)} of {visible.Length:N0} offers";
            pagination.Children.Clear();
            void Page(string label, int target)
            { var button = Action(label, () => { page = target; Refresh(); }, primary: target == page); button.Margin = new Thickness(4, 0, 0, 0); button.IsEnabled = target >= 0 && target < pages; pagination.Children.Add(button); }
            Page("«", 0); Page("‹", page - 1);
            for (var i = Math.Max(0, page - 2); i < Math.Min(pages, Math.Max(0, page - 2) + 5); i++) Page((i + 1).ToString(), i);
            Page("›", page + 1); Page("»", pages - 1);
        }
        catch (Exception error) { loadError = error.Message; table.Children.Clear(); table.Children.Add(Text("Offers could not be loaded: " + error.Message, 14)); }
    }
    private bool MatchesPeriod(Promotion offer, DateTimeOffset now)
    {
        var local = Local(now); var today = local.Date; var week = today.AddDays(-((7 + (int)today.DayOfWeek - 1) % 7));
        var month = new DateTime(today.Year, today.Month, 1);
        return periods.SelectedIndex switch
        { 1 => Local(offer.Starts) < today.AddDays(1) && Local(offer.Ends) > today, 2 => Local(offer.Starts) < week.AddDays(7) && Local(offer.Ends) > week,
            3 => Local(offer.Starts) < month.AddMonths(1) && Local(offer.Ends) > month, 4 => offer.Starts > now, 5 => offer.Ends <= now, _ => true };
    }
    private static Border Line(bool header, params FrameworkElement[] cells)
    {
        var grid = Columns(Widths);
        for (var i = 0; i < cells.Length; i++) { cells[i].Margin = new Thickness(7, 3, 5, 3); Add(grid, cells[i], i); }
        return new Border { Child = grid, Height = header ? 40 : 64, Background = header ? Paint("#F1F2F4") : Brushes.White,
            BorderBrush = CustomerUi.Line, BorderThickness = new Thickness(0, 0, 0, 1) };
    }
}
