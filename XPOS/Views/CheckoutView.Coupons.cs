using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Controls;
namespace Xpos.UI.Views;
public partial class CheckoutView
{
    private void ShowCoupons()
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "Coupon codes (separate multiple codes with commas)", Margin = new Thickness(0, 0, 0, 8) });
        var input = new TextBox { Text = string.Join(", ", couponCodes), MinHeight = 38 }; panel.Children.Add(input);
        foreach (var a in pricedBill.Applied) panel.Children.Add(new TextBlock { Text = $"{a.Name} · LKR {a.Discount:N2} · {a.BonusPoints} bonus points\n{a.Reason}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        foreach (var notice in pricedBill.Notices) panel.Children.Add(new TextBlock { Text = notice, TextWrapping = TextWrapping.Wrap });
        if (!OpenDialog("Coupons & Applied Offers", panel, "Apply")) return;
        couponCodes.Clear(); couponCodes.AddRange(input.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Models.PricingEngine.NormalizeCoupon).Distinct());
        Refresh();
        if (pricedBill.Notices.Length > 0) Ui.Notice(string.Join("\n", pricedBill.Notices));
        search.Focus();
    }
}
