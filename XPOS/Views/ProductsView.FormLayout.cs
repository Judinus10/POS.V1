using System.Windows;
using System.Windows.Controls;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    // Explicit star columns avoid WrapPanel measuring into one narrow column.
    private static Grid ProductFormGrid(params FrameworkElement[] fields)
    {
        var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foreach (var field in fields) grid.Children.Add(field);
        var previousColumns = 0;
        void ArrangeFields()
        {
            var columns = grid.ActualWidth > 0 && grid.ActualWidth < 540 ? 1 : 2;
            if (columns == previousColumns) return;
            previousColumns = columns;
            grid.RowDefinitions.Clear();
            for (var i = 0; i < (fields.Length + columns - 1) / columns; i++)
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var i = 0; i < fields.Length; i++)
            {
                Grid.SetRow(fields[i], i / columns);
                Grid.SetColumn(fields[i], columns == 1 ? 0 : i % 2 * 2);
                Grid.SetColumnSpan(fields[i], columns == 1 ? 3 : 1);
            }
        }
        grid.SizeChanged += (_, _) => ArrangeFields();
        ArrangeFields();
        return grid;
    }
}
