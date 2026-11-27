using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Path = System.Windows.Shapes.Path;

namespace Xpos.UI.Views;

public partial class DashboardView : UserControl
{
    private readonly Action openCheckout;
    private readonly Action openHistory;
    private readonly Action openFinance;
    private readonly CheckoutView checkout;
    private bool entrancePlayed;

    private record ReceiptRow(string Receipt, string Time, string Items, string Payment, decimal Total);
    private static readonly ReceiptRow[] PreviewReceipts =
    [
        new("RCP-001248", "10:42 AM", "6 items", "Card", 2580m),
        new("RCP-001247", "10:28 AM", "4 items", "Cash", 1245m),
        new("RCP-001246", "10:15 AM", "8 items", "Card", 5320m),
        new("RCP-001245", "09:56 AM", "3 items", "Cash", 980m),
        new("RCP-001244", "09:41 AM", "7 items", "Card", 3760m)
    ];

    public DashboardView(Action openCheckout, Action openHistory, CheckoutView checkout, Action openFinance)
    {
        this.openCheckout = openCheckout;
        this.openHistory = openHistory;
        this.openFinance = openFinance;
        this.checkout = checkout;
        InitializeComponent();

        if (App.Backend.DemoEnabled)
        {
        StoreDate.Text = "Preview Data · 15 November 2026, Sunday";
        AddMetric("Today's Sales", Money(24850), DashboardIcons.Bag, "#EEF8E9", "#176500");
        AddMetric("Transactions", "38", DashboardIcons.Receipt, "#E8F0FF", "#164CC4");
        AddMetric("Discounts", Money(350), DashboardIcons.Tag, "#F3EDFC", "#6840A9");
        AddMetric("Refunds", Money(0), DashboardIcons.Refund, "#FBEDEF", "#AC3645", false);

        const decimal openingCash = 10000, cashSales = 12450, cashRefunds = 0, movement = 500;
        AddDrawerRow("Opening Cash", openingCash);
        AddDrawerRow("Cash Sales", cashSales);
        AddDrawerRow("Cash Refunds", cashRefunds);
        AddDrawerRow("Cash In / Out", movement);
        AddDrawerRow("Expected Cash", openingCash + cashSales - cashRefunds + movement, emphasized: true);
        }
        else RefreshActualSales();
        UpdateReceipts();
        Loaded += OnLoaded;
        SizeChanged += (_, _) => UpdateLayoutForWidth();
        RecentCard.SizeChanged += (_, _) => UpdateRecentHeader();
        RecentSales.SizeChanged += (_, _) => UpdateReceiptRowHeight();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        RefreshActualSales();
        UpdateLayoutForWidth();
        var held = checkout.HeldBills.ToArray();
        HeldList.ItemsSource = held;
        HeldCount.Text = held.Length.ToString();
        NoHeld.Visibility = held.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        HeldScroll.Visibility = held.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        HeldScroll.VerticalScrollBarVisibility = held.Length > 3
            ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        HeldScroll.ScrollToTop();

        if (entrancePlayed || !SystemParameters.ClientAreaAnimation)
            return;

        entrancePlayed = true;
        var duration = new Duration(TimeSpan.FromMilliseconds(350));
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        Overview.BeginAnimation(OpacityProperty, new DoubleAnimation(.12, 1, duration) { EasingFunction = easing });
        Entrance.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, duration) { EasingFunction = easing });
    }

    private void AddMetric(string title, string amount, string glyph, string background, string accent, bool gutter = true)
    {
        var row = new DockPanel();
        var icon = new Path
        {
            Data = Geometry.Parse(glyph), Stroke = Brush(accent), StrokeThickness = 2,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round, Stretch = Stretch.Uniform, Width = 25, Height = 25
        };
        var badge = new Border
        {
            Child = icon, Width = 46, Height = 46, CornerRadius = new CornerRadius(23),
            Background = Brush(accent), Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        badge.Background.Opacity = .08;
        DockPanel.SetDock(badge, Dock.Left);
        row.Children.Add(badge);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(new TextBlock { Text = title, FontSize = 15, TextWrapping = TextWrapping.Wrap });
        labels.Children.Add(new TextBlock { Text = amount, FontWeight = FontWeights.Bold, FontSize = 21, Margin = new Thickness(0, 2, 0, 0) });
        row.Children.Add(labels);
        Metrics.Children.Add(new Border
        {
            Child = row, Background = Brush(background), CornerRadius = new CornerRadius(16),
            Padding = new Thickness(13), MinHeight = 78, VerticalAlignment = VerticalAlignment.Stretch, Margin = new Thickness(0, 0, gutter ? 13 : 0, 0)
        });
    }

    private void AddDrawerRow(string label, decimal amount, bool emphasized = false)
    {
        var row = new DockPanel();
        var value = new TextBlock { Text = Money(amount), FontSize = 15, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
        var name = new TextBlock { Text = label, FontSize = 15, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(value);
        row.Children.Add(name);
        if (emphasized)
        {
            value.FontWeight = name.FontWeight = FontWeights.Bold;
            value.Foreground = Brush("#1A6700");
        }
        DrawerRows.Children.Add(new Border
        {
            Child = row, Padding = new Thickness(6, 6, 6, 6),
            BorderBrush = Brush("#E6E9EC"), BorderThickness = new Thickness(0, 0, 0, 1),
            Background = emphasized ? Brush("#EFF8EC") : Brushes.Transparent,
            CornerRadius = emphasized ? new CornerRadius(6) : new CornerRadius(0)
        });
    }

    private void UpdateLayoutForWidth()
    {
        // WPF sizes are device-independent, so these breakpoints also follow display scaling.
        var narrow = ActualWidth < 1000;
        SetCardColumns(SaleAndHeld, HeldCard, narrow, new GridLength(1.15, GridUnitType.Star));
        SetCardColumns(SalesAndDrawer, DrawerCard, narrow, new GridLength(2, GridUnitType.Star));
        Metrics.Columns = narrow ? 2 : 4;
        for (var index = 0; index < Metrics.Children.Count; index++)
        {
            var card = (Border)Metrics.Children[index];
            var isLastInRow = narrow ? index % 2 == 1 : index == Metrics.Children.Count - 1;
            card.Margin = new Thickness(0, 0, isLastInRow ? 0 : 13, narrow && index < 2 ? 12 : 0);
        }
        UpdateRecentHeader();
    }

    private static void SetCardColumns(Grid grid, Border secondCard, bool stacked, GridLength firstWidth)
    {
        grid.ColumnDefinitions[0].Width = stacked ? new GridLength(1, GridUnitType.Star) : firstWidth;
        grid.ColumnDefinitions[1].Width = new GridLength(stacked ? 0 : 16);
        grid.ColumnDefinitions[2].Width = stacked ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(secondCard, stacked ? 0 : 2);
        Grid.SetRow(secondCard, stacked ? 1 : 0);
        secondCard.Margin = new Thickness(0, stacked ? 16 : 0, 0, 0);
    }

    private void UpdateRecentHeader()
    {
        var stacked = RecentCard.ActualWidth < 630;
        Grid.SetColumn(RecentActions, stacked ? 0 : 1);
        Grid.SetRow(RecentActions, stacked ? 1 : 0);
        Grid.SetColumnSpan(RecentActions, stacked ? 2 : 1);
        RecentActions.Margin = new Thickness(0, stacked ? 10 : 0, 0, 0);
        RecentActions.HorizontalAlignment = stacked ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        SearchFrame.Margin = new Thickness(stacked ? 0 : 10, 0, 8, 0);
    }

    private void UpdateReceiptRowHeight()
    {
        if (RecentSales.Items.Count == 0 || RecentSales.ActualHeight <= 0)
            return;
        var available = RecentSales.ActualHeight - RecentSales.ColumnHeaderHeight - 4;
        RecentSales.RowHeight = Math.Clamp(available / RecentSales.Items.Count, 43, 64);
    }

    private void FilterReceipts(object sender, TextChangedEventArgs e) => UpdateReceipts();

    private void UpdateReceipts()
    {
        if (RecentSales is null || NoReceipts is null)
            return;

        var query = ReceiptSearch.Text.Trim();
        var matches = (actualReceipts ?? PreviewReceipts).Where(sale => sale.Receipt.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(5).ToArray();
        RecentSales.ItemsSource = matches;
        NoReceipts.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateReceiptRowHeight();
    }

    private void StartSale(object sender, RoutedEventArgs e) => openCheckout();
    private void ViewHistory(object sender, RoutedEventArgs e) => openHistory();
    private void OpenCashDrawer(object sender, RoutedEventArgs e) => openFinance();

    private void ResumeBill(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Guid id })
        {
            openCheckout();
            checkout.ResumeBill(id);
        }
    }

    private static string Money(decimal amount) => $"LKR {amount:N2}";
    private static Brush Brush(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
}
