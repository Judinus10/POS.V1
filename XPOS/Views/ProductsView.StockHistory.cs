using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Xpos.UI.Models;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private record MovementRow(DateTimeOffset At, string Operation, decimal QuantityChange, decimal PreviousStock,
        decimal NewStock, string Reason, string Operator, Brush Color);

    private void ShowStockHistory(ProductRecord product)
    {
        var panel = new StackPanel();
        panel.Children.Add(Text(product.Name, 22, true, margin: new Thickness(0, 0, 0, 10)));
        var filter = new ComboBox
        {
            ItemsSource = new[] { "All Movements", "Stock In", "Stock Out", "Stock Correction", "Sale", "Return" },
            SelectedIndex = 0, Height = 36, Margin = new Thickness(0, 0, 0, 12)
        };
        System.Windows.Automation.AutomationProperties.SetName(filter, "Filter movement type");
        panel.Children.Add(filter);
        var table = new DataGrid
        {
            AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
            CanUserDeleteRows = false, Height = 320, RowHeight = 38, HeadersVisibility = DataGridHeadersVisibility.Column,
            SelectionMode = DataGridSelectionMode.Single
        };
        void Column(string title, string path, double width, string? format = null, bool colored = false)
        {
            var column = new DataGridTextColumn
            {
                Header = title, Binding = new Binding(path) { StringFormat = format },
                Width = new DataGridLength(width, DataGridLengthUnitType.Star)
            };
            if (colored)
            {
                var style = new Style(typeof(TextBlock));
                style.Setters.Add(new Setter(TextBlock.ForegroundProperty, new Binding(nameof(MovementRow.Color))));
                style.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
                style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
                column.ElementStyle = style;
            }
            table.Columns.Add(column);
        }
        Column("Date & Time", nameof(MovementRow.At), 1.7, "{0:dd MMM yyyy, hh:mm tt}");
        Column("Operation", nameof(MovementRow.Operation), 1.25);
        Column("Change", nameof(MovementRow.QuantityChange), .7, "{0:+0.###;-0.###;0}", true);
        Column("Previous", nameof(MovementRow.PreviousStock), .7);
        Column("New", nameof(MovementRow.NewStock), .7);
        Column("Reason / Reference", nameof(MovementRow.Reason), 2);
        Column("Operator", nameof(MovementRow.Operator), 1);
        panel.Children.Add(table);
        var empty = Text("", 14, margin: new Thickness(0, 10, 0, 10));
        empty.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(empty);
        var paging = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var pageText = Text("", 13);
        var index = 0;
        Button previous = null!;
        Button next = null!;
        previous = ActionButton("Previous", () => { index--; Render(); });
        next = ActionButton("Next", () => { index++; Render(); });
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(previous); actions.Children.Add(next);
        DockPanel.SetDock(actions, Dock.Right); paging.Children.Add(actions); paging.Children.Add(pageText);
        panel.Children.Add(paging);
        void Render()
        {
            try
            {
                var records = InventoryCatalog.Read().Movements.Where(item => item.ProductId == product.Id &&
                    (filter.SelectedIndex == 0 || item.Operation == filter.SelectedItem as string))
                    .OrderByDescending(item => item.At).ThenByDescending(item => item.Id).ToArray();
                const int size = 10;
                var pages = Math.Max(1, (records.Length + size - 1) / size);
                index = Math.Clamp(index, 0, pages - 1);
                table.ItemsSource = records.Skip(index * size).Take(size).Select(item => new MovementRow(item.At, item.Operation,
                    item.QuantityChange, item.PreviousStock, item.NewStock,
                    string.Join(" · ", new[] { item.Reason, item.Reference }.Where(value => value.Length > 0)), item.Operator,
                    item.QuantityChange > 0 ? Green : item.QuantityChange < 0 ? Paint("#AD2325") : Paint("#515963"))).ToArray();
                empty.Text = records.Length == 0 ? "No stock movements match this filter." : "";
                pageText.Text = $"Page {index + 1} of {pages} · {records.Length:N0} movements";
                previous.IsEnabled = index > 0; next.IsEnabled = index + 1 < pages;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { empty.Text = error.Message; table.ItemsSource = null; previous.IsEnabled = next.IsEnabled = false; }
        }
        filter.SelectionChanged += (_, _) => { index = 0; Render(); };
        Render();
        ProductModal("Stock History", panel, "Close", () => true, 1040, 610);
    }
}
