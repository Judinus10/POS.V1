using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private static ResourceDictionary ProductResources() => new()
    { Source = new Uri("/Xpos.UI;component/Views/ProductsView.Resources.xaml", UriKind.Relative) };

    private static void PrepareProductDialog(Window dialog)
    {
        dialog.Resources.MergedDictionaries.Add(ProductResources());
        dialog.UseLayoutRounding = true;
        dialog.SnapsToDevicePixels = true;
        dialog.MinWidth = Math.Min(340, dialog.Width);
        dialog.MinHeight = Math.Min(240, dialog.Height);
        dialog.WindowStyle = WindowStyle.SingleBorderWindow;
        dialog.ShowInTaskbar = false;
        dialog.SizeToContent = SizeToContent.Manual;
        var owner = dialog.Owner;
        void Center(object? sender, EventArgs e)
        {
            if (owner == null || !dialog.IsLoaded) return;
            var work = SystemParameters.WorkArea;
            dialog.MaxHeight = work.Height; dialog.MaxWidth = work.Width;
            dialog.Left = Math.Clamp(owner.Left + (owner.ActualWidth - dialog.ActualWidth) / 2,
                work.Left, Math.Max(work.Left, work.Right - dialog.ActualWidth));
            dialog.Top = Math.Clamp(owner.Top + (owner.ActualHeight - dialog.ActualHeight) / 2,
                work.Top, Math.Max(work.Top, work.Bottom - dialog.ActualHeight));
        }
        if (owner != null)
        {
            owner.LocationChanged += Center;
            owner.SizeChanged += Center;
            dialog.Closed += (_, _) => { owner.LocationChanged -= Center; owner.SizeChanged -= Center; };
        }
        dialog.Loaded += Center;
    }

    private static Border DialogSection(string title, UIElement content)
    {
        var panel = new StackPanel();
        panel.Children.Add(Text(title, 18, true, margin: new Thickness(0, 0, 0, 12)));
        panel.Children.Add(content);
        return new Border { Child = panel, Background = Brushes.White, BorderBrush = BorderColor,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 14) };
    }
}
