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

        StoreDate.Text = "15 November 2026, Sunday";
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
        UpdateReceipts();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var held = checkout.HeldBills.ToArray();
        HeldList.ItemsSource = held;
        HeldCount.Text = held.Length.ToString();
        NoHeld.Visibility = held.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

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
        labels.Children.Add(new TextBlock { Text = title, FontSize = 15 });
        labels.Children.Add(new TextBlock { Text = amount, FontWeight = FontWeights.Bold, FontSize = 21 });
        row.Children.Add(labels);
        Metrics.Children.Add(new Border
        {
            Child = row, Background = Brush(background), CornerRadius = new CornerRadius(16),
            Padding = new Thickness(13), MinHeight = 78, Margin = new Thickness(0, 0, gutter ? 13 : 0, 0)
        });
    }

    private void AddDrawerRow(string label, decimal amount, bool emphasized = false)
    {
        var row = new DockPanel();
        var value = new TextBlock { Text = Money(amount), FontSize = 15 };
        var name = new TextBlock { Text = label, FontSize = 15 };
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

    private void FilterReceipts(object sender, TextChangedEventArgs e) => UpdateReceipts();

    private void UpdateReceipts()
    {
        if (RecentSales is null || NoReceipts is null)
            return;

        var query = ReceiptSearch.Text.Trim();
        var matches = PreviewReceipts.Where(sale => sale.Receipt.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        RecentSales.ItemsSource = matches;
        NoReceipts.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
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
