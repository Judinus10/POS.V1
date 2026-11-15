using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Models;

namespace Xpos.UI.Views;

public partial class DashboardView : UserControl
{
    private readonly Action openCheckout;
    private readonly Action openHistory;
    private readonly CheckoutView checkout;

    public DashboardView(Action openCheckout, Action openHistory, CheckoutView checkout)
    {
        this.openCheckout = openCheckout;
        this.openHistory = openHistory;
        this.checkout = checkout;
        InitializeComponent();

        StoreDate.Text = DateTime.Today.ToString("dd MMMM yyyy");
        TodayTotal.Text = $"LKR {Samples.Sales.Sum(sale => sale.Total):N2}";
        TransactionCount.Text = $"{Samples.Sales.Length} transactions";
        UpdateReceipts();
        Loaded += (_, _) =>
        {
            HeldList.ItemsSource = checkout.HeldBills.ToArray();
            NoHeld.Visibility = checkout.HeldBills.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        };
    }

    private void StartSale(object sender, RoutedEventArgs e) => openCheckout();
    private void ViewHistory(object sender, RoutedEventArgs e) => openHistory();
    private void FilterReceipts(object sender, TextChangedEventArgs e) => UpdateReceipts();

    private void ResumeBill(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Guid id })
        {
            openCheckout();
            checkout.ResumeBill(id);
        }
    }

    private void UpdateReceipts()
    {
        if (RecentSales is null || NoReceipts is null)
            return;

        var value = ReceiptSearch.Text.Trim();
        var matches = Samples.Sales.Where(sale => sale.Receipt.Contains(value, StringComparison.OrdinalIgnoreCase)).ToArray();
        RecentSales.ItemsSource = matches;
        NoReceipts.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
