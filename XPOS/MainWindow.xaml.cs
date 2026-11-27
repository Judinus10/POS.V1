using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Xpos.UI.Views;
using Xpos.UI.Models;
using Xpos.Application.Security;

namespace Xpos.UI;

public record NavigationPage(string Title, string IconPath, UserControl View)
{
    public Geometry Icon { get; } = Geometry.Parse(IconPath);
}

public partial class MainWindow : Window
{
    private readonly CheckoutView checkout;
    public MainWindow()
    {
        var identity = App.Auth.Current ?? throw new InvalidOperationException("Sign in first.");
        if (identity.MustChangePassword) throw new InvalidOperationException("Change your password first.");
        bool Can(Permission permission) => AccessPolicy.Allows(identity, permission);
        // Licensing and network editions are not available yet. Keep the local edition.
        var plan = PosPlan.Starter;
        var isAdministrator = identity.Role is UserRole.Owner or UserRole.Administrator or UserRole.Manager or UserRole.BranchManager;
        ModernScrollbars.Install();
        InitializeComponent();
        CurrentOperatorLabel.Text = identity.Username + " · " + identity.Role;
        AccountsButton.Visibility = Can(Permission.ManageUsers) ? Visibility.Visible : Visibility.Collapsed;
        var customers = App.Customers;
        App.Settings.Initialize(App.Auth.Shop.BusinessName);
        var products = Can(Permission.Products) ? new ProductsView() : null;
        checkout = new CheckoutView(includeDashboardSamples: App.Backend.DemoEnabled && Can(Permission.Dashboard), customers: customers);
        var pages = new List<NavigationPage>();
        if (Can(Permission.Dashboard)) pages.Add(new("Dashboard", DashboardIcons.Home, new DashboardView(
            () => OpenPage("Checkout"), () => OpenPage("Sales History"), checkout, () => OpenPage("Finance"))));
        if (Can(Permission.Checkout)) pages.Add(new("Checkout", DashboardIcons.Cart, checkout));
        if (products != null) pages.Add(new("Products", DashboardIcons.Box, products));
        if (Can(Permission.Customers)) pages.Add(new("Customers", DashboardIcons.Award, new CustomersView(customers, title =>
        {
            if (Navigation.SelectedItem is NavigationPage { Title: "Customers" }) PageName.Text = title;
        })));
        if (products != null && Can(Permission.Offers)) pages.Add(new("Offers", DashboardIcons.Tag, new OffersView(() => products.OfferProducts)));
        if (Can(Permission.SalesHistory)) pages.Add(new("Sales History", DashboardIcons.Receipt, new SalesView(plan,isAdministrator)));
        if (Can(Permission.Reports)) pages.Add(new("Reports", DashboardIcons.Report, new ReportsView(plan,isAdministrator)));
        if (Can(Permission.Finance)) pages.Add(new("Finance", DashboardIcons.Coins, new FinanceView()));
        if (Can(Permission.Settings)) pages.Add(new("Settings", DashboardIcons.Settings, new SettingsView(customers)));
        Navigation.ItemsSource = pages;
        Navigation.SelectedIndex = 0;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F2) { OpenPage("Checkout"); e.Handled = true; } };
    }

    private void OpenPage(string title)
    {
        var page = Navigation.Items.Cast<NavigationPage>().FirstOrDefault(p => p.Title == title);
        if (page != null) Navigation.SelectedItem = page;
    }

    private void ManageAccounts(object sender, RoutedEventArgs e) => AccountDialogs.Manage(this, App.Auth);
    private void ChangePassword(object sender, RoutedEventArgs e) => AccountDialogs.ChangePassword(this, App.Auth);
    private void SignOut(object sender, RoutedEventArgs e)
    {
        if (checkout.HasPendingWork && MessageBox.Show(this, "Signing out discards unsaved cart changes. Previously saved held bills remain available. Continue?", "Sign out", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        var app = Application.Current;
        try { App.Auth.SignOut(); } catch (Exception) { MessageBox.Show(this, "The sign-out audit could not be saved. The session has been cleared."); }
        app.Properties.Remove("OperatorName"); app.Properties.Remove("BranchId"); app.Properties.Remove("BranchAuthorized");
        var previous=app.ShutdownMode;
        app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        try { var login=new LoginWindow(); app.MainWindow=login; login.Show(); Close(); }
        catch (Exception) { app.Shutdown(1); }
        finally { app.ShutdownMode=previous; }
    }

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
