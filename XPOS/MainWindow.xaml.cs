using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Xpos.UI.Views;
namespace Xpos.UI;
public partial class MainWindow : Window
{
    private readonly Dictionary<string, UserControl> screens = new();
    public MainWindow()
    {
        InitializeComponent();
        screens["Dashboard"] = new DashboardView(() => Navigation.SelectedIndex = 1, () => Navigation.SelectedIndex = 3);
        screens["Checkout"] = new CheckoutView();
        screens["Products"] = new ProductsView();
        screens["Sales History"] = new SalesView();
        screens["Reports"] = new ReportsView();
        screens["Finance"] = new FinanceView();
        screens["Settings"] = new SettingsView();
        Navigation.SelectedIndex = 0;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F2) { Navigation.SelectedIndex = 1; e.Handled = true; } };
    }
    private void Navigate(object sender, SelectionChangedEventArgs e)
    {
        if (Navigation.SelectedItem is ListBoxItem item && screens.TryGetValue(item.Content.ToString()!, out var view))
            Screen.Content = view;
    }
}
