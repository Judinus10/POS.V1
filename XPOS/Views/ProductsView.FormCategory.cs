using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private void ConfigureInlineCategory(ComboBox choice, StackPanel field, List<string> categories, TextBlock error)
    {
        // A distinct object cannot collide with an existing category's display name.
        var addOption = new ComboBoxItem { Content = "+ Add New Category", Foreground = Green };
        var frame = (Border)field.Children[1];
        var host = new Grid();
        frame.Child = host;
        host.Children.Add(choice);
        var entry = new TextBox { MinHeight = 0, Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent };
        var inline = new Grid { Visibility = Visibility.Collapsed };
        inline.ColumnDefinitions.Add(new ColumnDefinition());
        inline.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inline.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Place(inline, entry, 0);
        host.Children.Add(inline);
        var prior = choice.SelectedItem as string;
        var updating = false;
        void ListOptions(string? selected)
        {
            updating = true;
            choice.ItemsSource = categories.Cast<object>().Append(addOption).ToArray();
            choice.SelectedItem = selected;
            updating = false;
        }
        void ShowError(string text) { error.Text = text; error.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible; }
        void Restore(string? selected)
        {
            inline.Visibility = Visibility.Collapsed; choice.Visibility = Visibility.Visible;
            ListOptions(selected); ShowError(""); choice.Focus();
        }
        void Add()
        {
            var value = Clean(entry.Text);
            if (value.Length == 0) { ShowError("Enter a category name."); entry.Focus(); return; }
            if (CategoryNames().Concat(categories).Any(item => CategoryKey(item) == CategoryKey(value)))
            { ShowError("This category already exists. Cancel and select the existing category."); entry.Focus(); return; }
            if (!CommitCatalog(entries.ToArray(), categories.Append(value)))
            { ShowError("The category could not be saved. Your typed name is retained."); return; }
            categories.Add(value); prior = value; Restore(value);
        }
        var add = ActionButton("Add", Add);
        var cancel = ActionButton("Cancel", () => Restore(prior));
        foreach (var button in new[] { add, cancel })
        { button.Height = 32; button.Padding = new Thickness(6, 0, 6, 0); button.Margin = new Thickness(5, 0, 0, 0); }
        Place(inline, add, 1); Place(inline, cancel, 2);
        entry.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; Add(); }
            else if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; Restore(prior); }
        };
        choice.SelectionChanged += (_, _) =>
        {
            if (updating) return;
            if (ReferenceEquals(choice.SelectedItem, addOption))
            {
                choice.IsDropDownOpen = false; choice.Visibility = Visibility.Collapsed; inline.Visibility = Visibility.Visible;
                entry.Text = ""; ShowError(""); entry.Dispatcher.BeginInvoke(new Action(() => entry.Focus()));
            }
            else if (choice.SelectedItem is string selected) { prior = selected; ShowError(""); }
        };
        ListOptions(prior);
    }
}
