using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private sealed class RuleForm
    {
        internal readonly StackPanel Body = new();
        internal readonly Dictionary<string, TextBlock> Errors = [];
        internal readonly Dictionary<string, TextBox> Numbers = [];
        internal TextBox TextField(string key, string label, string value, Panel? target = null)
        { var input = new TextBox { Text = value, MinHeight = 38 }; Field(key, label, input, target); return input; }
        internal TextBox Number(string key, string label, decimal value, Panel? target = null)
        { var input = TextField(key, label, value.ToString(CultureInfo.CurrentCulture), target); Numbers[key] = input; return input; }
        internal decimal Read(string key) => decimal.TryParse(Numbers[key].Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var n) ? n : throw new InvalidOperationException("Enter a valid number: " + key);
        internal void Field(string key, string label, FrameworkElement control, Panel? target = null)
        {
            var area = target ?? Body; var row = new StackPanel { Margin = new Thickness(0, 0, 10, 8) };
            row.Children.Add(CustomerUi.Text(label, 13)); control.Margin = new Thickness(0, 4, 0, 0); row.Children.Add(control);
            var error = CustomerUi.Text("", 12, color: Paint("#AD2325")); error.TextWrapping = TextWrapping.Wrap; row.Children.Add(error); Errors[key] = error;
            area.Children.Add(row);
        }
        internal void Message(string key, string value) { if (Errors.TryGetValue(key, out var e)) e.Text = value; }
        internal void Clear() { foreach (var e in Errors.Values) e.Text = ""; }
    }
    private static ListBox Multi<T>(IEnumerable<T> values, IEnumerable<T> selected, double height = 150)
    {
        var box = new ListBox { SelectionMode = SelectionMode.Multiple, Height = height, ItemsSource = values, Padding = new Thickness(6) };
        foreach (var value in selected) box.SelectedItems.Add(value);
        return box;
    }
    private static void Help(Panel panel, string text)
    { var label = Text(text, 12, color: Muted); label.TextWrapping = TextWrapping.Wrap; label.Margin = new Thickness(0, 4, 0, 8); panel.Children.Add(label); }
    private static void Section(Panel panel, string text) { var title = Text(text, 18, true); title.Margin = new Thickness(0, 8, 0, 10); panel.Children.Add(title); }
}
