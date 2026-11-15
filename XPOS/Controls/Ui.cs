using System.Windows;
using System.Windows.Controls;
namespace Xpos.UI.Controls;
public static class Ui
{
    public static TextBlock Text(string value, int size = 15) => new() { Text = value, FontSize = size, Margin = new Thickness(0,0,0,12), TextWrapping = TextWrapping.Wrap };
    public static Button Button(string title, Action action, bool primary = false)
    {
        var button = new Button { Content = title };
        if (primary) button.Style = (Style)Application.Current.FindResource("Primary");
        button.Click += (_, _) => action();
        return button;
    }
    public static StackPanel Page(UserControl owner, string title)
    {
        var panel = new StackPanel();
        owner.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.FindResource("Title") });
        return panel;
    }
    public static Border Card(UIElement child) => new() { Child = child, Style = (Style)Application.Current.FindResource("Card") };
    public static void Notice(string message) => MessageBox.Show(message, "XPOS UI preview", MessageBoxButton.OK, MessageBoxImage.Information);
    public static TextBox Field(Panel panel, string label, string value = "")
    {
        panel.Children.Add(Text(label));
        var field = new TextBox { Text = value };
        panel.Children.Add(field);
        return field;
    }
}
