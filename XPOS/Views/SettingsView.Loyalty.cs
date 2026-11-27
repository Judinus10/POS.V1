using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Xpos.UI.Views;

public sealed partial class SettingsView
{
    private StackPanel LoyaltyPage()
    {
        var profile = customerStore.Data;
        var enabled = profile.LoyaltyEnabled && profile.SpendPerPoint > 0;
        var page = new StackPanel { Margin = new Thickness(2, 0, 3, 16) };
        page.Children.Add(Heading("Loyalty Settings", "Configure how customers earn points", CustomerUi.Star, 27, 34));

        var header = new DockPanel();
        var toggle = Toggle("", enabled, value => enabled = value);
        System.Windows.Automation.AutomationProperties.SetName(toggle, "Enable customer loyalty points");
        DockPanel.SetDock(toggle, Dock.Right);
        header.Children.Add(toggle);
        var heading = Heading("Loyalty Points", "Enable customer loyalty points", CustomerUi.Gift, 18, 27);
        heading.Margin = new Thickness(0);
        header.Children.Add(heading);
        var toggleCard = Card(header, 14);
        toggleCard.Margin = new Thickness(0, 14, 0, 0);
        page.Children.Add(toggleCard);

        var choices = new StackPanel();
        choices.Children.Add(Label("Earning Rule", 16, true));
        var amount = Input((profile.SpendPerPoint > 0 ? profile.SpendPerPoint : 100m).ToString("0.00", CultureInfo.CurrentCulture), _ => { });
        System.Windows.Automation.AutomationProperties.SetName(amount, "Spend per point in LKR");
        var currency = new DockPanel { Width = 205, Height = 37, Margin = new Thickness(12, 0, 12, 0) };
        var unit = new Border { Background = Paint("#ECEDEF"), Child = Label("LKR", 14, true), Padding = new Thickness(10, 0, 10, 0), CornerRadius = new CornerRadius(0, 8, 8, 0) };
        DockPanel.SetDock(unit, Dock.Right);
        currency.Children.Add(unit);
        currency.Children.Add(new Border { Child = amount, Padding = new Thickness(10, 0, 10, 0) });
        var rule = CustomerUi.Horizontal(Label("Give 1 point for every", 15), Card(currency, 0, 8), Label("spent", 15));
        rule.Margin = new Thickness(0, 8, 0, 12);
        choices.Children.Add(rule);

        var example = Label("", 14, true, Paint("#173971"));
        example.TextWrapping = TextWrapping.Wrap;
        var exampleCard = Card(example, 12, 8);
        exampleCard.Background = Paint("#EAF2FF");
        exampleCard.BorderThickness = new Thickness(0);
        choices.Children.Add(exampleCard);

        var rounding = Label("Points Rounding", 16, true);
        rounding.Margin = new Thickness(0, 20, 0, 6);
        choices.Children.Add(rounding);
        var down = new RadioButton { Content = "Round down (e.g., 125 → 1 point)", IsChecked = !profile.RoundPointsToNearest, Margin = new Thickness(0, 5, 0, 8), FontSize = 15 };
        var nearest = new RadioButton { Content = "Round to nearest (e.g., 150 → 2 points)", IsChecked = profile.RoundPointsToNearest, Margin = new Thickness(0, 5, 0, 8), FontSize = 15 };
        choices.Children.Add(down);
        choices.Children.Add(nearest);
        bool ValidAmount(out decimal value) => decimal.TryParse(amount.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out value) &&
            value is > 0 and <= 1_000_000 && decimal.Round(value, 2) == value;

        void UpdateExample()
        {
            if (!ValidAmount(out var value))
            {
                example.Text = "Enter an amount greater than zero to preview the earning rule.";
                return;
            }
            var earned = 1250m / value;
            var points = nearest.IsChecked == true ? decimal.Round(earned, 0, MidpointRounding.AwayFromZero) : decimal.Floor(earned);
            example.Text = $"ⓘ   Example: If a customer spends LKR 1,250.00, they will earn {points:N0} points (1 point per LKR {value:N2}).";
        }

        amount.TextChanged += (_, _) => UpdateExample();
        nearest.Checked += (_, _) => UpdateExample();
        down.Checked += (_, _) => UpdateExample();
        UpdateExample();
        choices.Children.Add(Label("Points expiry (days, 0 = never)", 16, true));
        var expiry=Input(profile.PointsExpiryDays.ToString(CultureInfo.CurrentCulture), _=>{});
        choices.Children.Add(expiry);
        var policy=Label("Applies to newly earned or manually credited points only. Old points retain their original expiry. Oldest points are used first.",13);
        policy.TextWrapping=TextWrapping.Wrap;choices.Children.Add(policy);
        page.Children.Add(Card(choices, 17));

        var feedback = Label("", 14, false, Green);
        feedback.TextWrapping = TextWrapping.Wrap;
        var reset = Button("Reset", () =>
        {
            toggle.IsChecked = true;
            amount.Text = 100m.ToString("0.00", CultureInfo.CurrentCulture);
            down.IsChecked = true;
            expiry.Text="0";
            feedback.Text = "Defaults restored in the form. Save Settings to apply.";
        }, ResetIcon);
        var save = Button("Save Settings", () =>
        {
            if (!ValidAmount(out var value))
            {
                feedback.Text = "Enter an amount from LKR 0.01 to LKR 1,000,000.00.";
                amount.Focus();
                return;
            }
            if(!int.TryParse(expiry.Text,out var days)||days<0||days>3650){feedback.Text="Enter an expiry from 0 to 3650 days.";return;}
            if (CustomersView.TrySave(() => customerStore.SetLoyalty(enabled, value, nearest.IsChecked == true, days)))
                feedback.Text = "Loyalty settings saved.";
        }, Check, true);
        var buttons = CustomerUi.Horizontal(reset, save);
        save.Margin = new Thickness(13, 0, 0, 0);
        var footer = new DockPanel { Margin = new Thickness(0, 15, 0, 0) };
        DockPanel.SetDock(buttons, Dock.Right);
        footer.Children.Add(buttons);
        footer.Children.Add(feedback);
        page.Children.Add(footer);
        return page;
    }
}
