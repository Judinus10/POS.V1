using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Xpos.UI.Views;
using Xpos.UI.Models;

namespace Xpos.UI;

public record NavigationPage(string Title, string IconPath, UserControl View)
{
    public Geometry Icon { get; } = Geometry.Parse(IconPath);
}

public partial class MainWindow : Window
{
    public MainWindow() : this(PosPlan.Starter, isAdministrator: false) { }

    public MainWindow(PosPlan plan, bool isAdministrator)
    {
        ModernScrollbars.Install();
        InitializeComponent();

        var customers = App.Customers;
        var checkout = new CheckoutView(includeDashboardSamples: App.Backend.DemoEnabled, customers: customers);
        var products = new ProductsView();
        var dashboard = new DashboardView(
            () => OpenPage("Checkout"),
            () => OpenPage("Sales History"),
            checkout,
            () => OpenPage("Finance"));

        var messaging = isAdministrator && (plan is PosPlan.Business or PosPlan.Advanced)
            ? new CustomerMessagingView(customers)
            : null;
        Action<Customer>? openMessaging = messaging is null ? null : customer =>
        {
            messaging.SelectCustomer(customer);
            OpenPage("Administration");
        };

        var pages = new List<NavigationPage>
        {
            new("Dashboard", DashboardIcons.Home, dashboard),
            new("Checkout", DashboardIcons.Cart, checkout),
            new("Products", DashboardIcons.Box, products),
            new("Customers", DashboardIcons.Award, new CustomersView(customers, title =>
            {
                if (Navigation.SelectedItem is NavigationPage { Title: "Customers" })
                    PageName.Text = title;
            }, openMessaging)),
            new("Offers", DashboardIcons.Tag, new OffersView(() => products.OfferProducts)),
            new("Sales History", DashboardIcons.Receipt, new SalesView(plan,isAdministrator)),
            new("Reports", DashboardIcons.Report, new ReportsView(plan,isAdministrator)),
            new("Finance", DashboardIcons.Coins, new FinanceView()),
            new("Settings", DashboardIcons.Settings, new SettingsView(customers))
        };
        if (messaging != null)
            pages.Insert(pages.Count - 1, new NavigationPage("Administration", DashboardIcons.Settings, messaging));
        Navigation.ItemsSource = pages;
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
            PageName.Text = page.Title == "Offers" ? "Offers & Promotions" : page.Title;
            Screen.Content = page.View;
        }
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void CloseWindow(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    private void ToggleWindowSize(object sender, RoutedEventArgs e) => ToggleFullscreen();
}
