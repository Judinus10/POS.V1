using System.Windows;
using System.Windows.Controls;
using static Xpos.UI.Views.CustomerUi;

namespace Xpos.UI.Views;

public sealed partial class CustomersView
{
    private static ResourceDictionary CustomerResources() => new()
    { Source = new Uri("/Xpos.UI;component/Views/CustomersView.Resources.xaml", UriKind.Relative) };

    private Window CustomerWindow(string title, double width, double height)
    {
        var area = SystemParameters.WorkArea;
        var dialog = new Window { Owner = Window.GetWindow(this), Title = title,
            Width = Math.Min(width, area.Width - 30), Height = Math.Min(height, area.Height - 30),
            MaxWidth = area.Width, MaxHeight = area.Height, MinWidth = Math.Min(360, area.Width - 30), MinHeight = 250,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Paint("#FAFBFC"), FontFamily = FontFamily,
            UseLayoutRounding = true, SnapsToDevicePixels = true, ShowInTaskbar = false };
        dialog.Resources.MergedDictionaries.Add(CustomerResources());
        return dialog;
    }

    private void CustomerModal(string title, FrameworkElement body, string confirm, Func<bool> save)
    {
        var dialog = CustomerWindow(title, 800, 570);
        var root = new DockPanel { Margin = new Thickness(20) };
        var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var busy = false;
        var accept = Action(confirm, () => { }, primary: true);
        accept.Click += (_, _) =>
        {
            if (busy) return; busy = true; accept.IsEnabled = false;
            try { if (save()) dialog.DialogResult = true; }
            finally { busy = false; accept.IsEnabled = true; }
        };
        accept.IsDefault = true; accept.MinHeight = 40;
        var cancel = Action("Cancel", () => dialog.DialogResult = false); cancel.IsCancel = true;
        cancel.Margin = new Thickness(10, 0, 0, 0); cancel.MinHeight = 40;
        footer.Children.Add(accept); footer.Children.Add(cancel);
        DockPanel.SetDock(footer, System.Windows.Controls.Dock.Bottom); root.Children.Add(footer);
        var scroll = Scroll(body); scroll.Padding = new Thickness(0, 0, 8, 8); root.Children.Add(scroll);
        dialog.Content = root; dialog.ShowDialog();
    }

    private static Grid CustomerFormGrid(params FrameworkElement[] fields)
    {
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) }); grid.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var field in fields) grid.Children.Add(field);
        var last = 0;
        void Layout()
        {
            var count = grid.ActualWidth > 0 && grid.ActualWidth < 540 ? 1 : 2;
            if (count == last) return; last = count; grid.RowDefinitions.Clear();
            for (var i = 0; i < (fields.Length + count - 1) / count; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var i = 0; i < fields.Length; i++)
            { Grid.SetRow(fields[i], i / count); Grid.SetColumn(fields[i], count == 1 ? 0 : i % 2 * 2); Grid.SetColumnSpan(fields[i], count == 1 ? 3 : 1); }
        }
        grid.SizeChanged += (_, _) => Layout(); Layout(); return grid;
    }

    private static TextBlock Right(string text)
    { var block = Text(text, 14); block.TextAlignment = TextAlignment.Right; return block; }
}
