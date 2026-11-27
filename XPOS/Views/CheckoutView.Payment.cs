using Xpos.Application.Checkout;
using Xpos.UI.Models;
using Xpos.UI.Controls;
using Xpos.Application.Settings;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Xpos.UI.Views;

public partial class CheckoutView
{
    private Grid? paymentChoices;
    private Border BuildPayment()
    {
        var bar = Columns(1.6, .68, .69, 1.25);
        var methods = new StackPanel();
        methods.Children.Add(Label("Payment Method", 13, true));
        var choices = Columns(1, 1, 1, 1);
        paymentChoices=choices;
        var paymentIndex = 0;
        var data = new[] { ("Cash", "F7", DashboardIcons.Cash), ("Card", "F8", CardIcon), ("Other", "F9", DotsIcon), ("Mixed", "Split", DotsIcon) };
        foreach (var (method, key, glyph) in data)
        {
            var button = CreateButton(method=="Mixed"?"Split":$"{method} ({key})", () => SelectPayment(method), glyph);
            payButtons.Add(method, button);
            button.Height = 43;
            button.Padding = new Thickness(4, 5, 4, 5);
            Place(choices, button, paymentIndex++, new Thickness(0, 6, 7, 0));
        }
        methods.Children.Add(choices);
        Place(bar, methods, 0, new Thickness(0, 0, 6, 0));

        var cash = new StackPanel();
        cash.Children.Add(Label("Cash Received", 13, true));
        Field(cashValue, "Cash received in LKR");
        cashValue.Style = null;
        cashValue.Background = Brushes.Transparent;
        cashValue.BorderThickness = new Thickness(0);
        cashValue.Padding = new Thickness(0);
        cashValue.Height = 41;
        cashValue.FontSize = 18;
        cashValue.Margin = new Thickness(0);
        cashValue.VerticalAlignment = VerticalAlignment.Center;
        cashValue.VerticalContentAlignment = VerticalAlignment.Center;
        cashValue.TextAlignment = TextAlignment.Right;
        cashValue.FontWeight = FontWeights.Bold;
        cashValue.TextChanged += (_, _) => RefreshChange();
        var cashField = new DockPanel { LastChildFill = true };
        var currency = Label("LKR", 12, true, Green);
        currency.Margin = new Thickness(0, 0, 7, 0);
        DockPanel.SetDock(currency, Dock.Left);
        cashField.Children.Add(currency);
        cashField.Children.Add(cashValue);
        var cashFrame = Frame(cashField);
        cashFrame.Padding = new Thickness(9, 0, 9, 0);
        cashFrame.Height = 43;
        cashFrame.Margin = new Thickness(0, 6, 0, 0);
        cashFrame.IsKeyboardFocusWithinChanged += (_, _) =>
            cashFrame.BorderBrush = cashFrame.IsKeyboardFocusWithin ? Green : Hairline;
        cash.Children.Add(cashFrame);
        Place(bar, cash, 1, new Thickness(0, 0, 10, 0));

        var change = new StackPanel();
        change.Children.Add(Label("Change", 13, true, Green));
        change.Children.Add(changeLabel);
        var changeBox = Frame(change);
        changeBox.Background = Selected;
        changeBox.BorderThickness = new Thickness(0);
        changeBox.Padding = new Thickness(12, 7, 12, 7);
        Place(bar, changeBox, 2, new Thickness(0, 0, 12, 0));

        var complete = CreateButton("Complete Sale (F10)", Complete, TickIcon);
        completeButton = complete;
        SetActive(complete, true);
        complete.Background = new LinearGradientBrush(
            Color.FromRgb(40, 126, 9), Color.FromRgb(20, 86, 0), 35);
        complete.MinHeight = 68;
        complete.FontSize = 19;
        complete.FontWeight = FontWeights.Bold;
        Place(bar, complete, 3, new Thickness(0));
        SelectPayment(App.Settings.Read().DefaultPayment());
        var viewport = new Viewbox
        {
            Child = bar, Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        bar.Width = 1040;
        var frame = Frame(viewport);
        frame.SizeChanged += (_, _) => bar.Width = Math.Max(1040, frame.ActualWidth - 8);
        frame.BorderThickness = new Thickness(0, 1, 0, 0);
        frame.CornerRadius = new CornerRadius(0);
        frame.Padding = new Thickness(8, 12, 0, 12);
        frame.Margin = new Thickness(0, 11, 0, 0);
        return frame;
    }

}
