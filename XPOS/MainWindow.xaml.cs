using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Xpos.UI.Views;

namespace Xpos.UI;

public record NavigationPage(string Title, string Icon, UserControl View);

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        var checkout = new CheckoutView();
        var dashboard = new DashboardView(() => OpenPage("Checkout"), () => OpenPage("Sales History"), checkout);

        Navigation.ItemsSource = new NavigationPage[]
        {
            new("Dashboard", "\uE80F", dashboard),
            new("Checkout", "\uE7BF", checkout),
            new("Products", "\uE7B8", new ProductsView()),
            new("Sales History", "\uE81C", new SalesView()),
            new("Reports", "\uE9D9", new ReportsView()),
            new("Finance", "\uE8C7", new FinanceView()),
            new("Settings", "\uE713", new SettingsView())
        };

        Navigation.SelectedIndex = 0;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F2)
            {
                OpenPage("Checkout");
                e.Handled = true;
            }
        };
    }

    private void OpenPage(string title)
    {
        Navigation.SelectedItem = Navigation.Items.Cast<NavigationPage>().First(page => page.Title == title);
    }

    private void Navigate(object sender, SelectionChangedEventArgs e)
    {
        if (Navigation.SelectedItem is NavigationPage page)
        {
            PageName.Text = page.Title;
            Screen.Content = page.View;
        }
    }
}
