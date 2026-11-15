using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Xpos.UI.Views;

namespace Xpos.UI;

public record NavigationPage(string Title, string IconPath, UserControl View)
{
    public Geometry Icon { get; } = Geometry.Parse(IconPath);
}

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        var checkout = new CheckoutView(includeDashboardSamples: true);
        var products = new ProductsView();
        var dashboard = new DashboardView(
            () => OpenPage("Checkout"),
            () => OpenPage("Sales History"),
            checkout,
            () => OpenPage("Finance"));

        Navigation.ItemsSource = new NavigationPage[]
        {
            new("Dashboard", DashboardIcons.Home, dashboard),
            new("Checkout", DashboardIcons.Cart, checkout),
            new("Products", DashboardIcons.Box, products),
            new("Offers", DashboardIcons.Tag, new OffersView(() => products.ProductNames)),
            new("Sales History", DashboardIcons.Receipt, new SalesView()),
            new("Reports", DashboardIcons.Report, new ReportsView()),
            new("Finance", DashboardIcons.Coins, new FinanceView()),
            new("Settings", DashboardIcons.Settings, new SettingsView())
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

    private void OpenPage(string title) =>
        Navigation.SelectedItem = Navigation.Items.Cast<NavigationPage>().First(page => page.Title == title);

    private void Navigate(object sender, SelectionChangedEventArgs e)
    {
        if (Navigation.SelectedItem is NavigationPage page)
        {
            PageName.Text = page.Title;
            Screen.Content = page.View;
        }
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void CloseWindow(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    private void ToggleWindowSize(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
            SystemCommands.RestoreWindow(this);
        else
            SystemCommands.MaximizeWindow(this);
    }
}
