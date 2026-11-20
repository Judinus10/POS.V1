using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
namespace Xpos.UI.Views;
public sealed partial class SalesView
{
    private Grid DateField(string name, DateTime date, Action<DateTime> update)
    {
        var container = new Grid();
        var calendar = new Calendar { SelectedDate = date, DisplayDate = date };
        var label = Label(date.ToString("dd MMM yyyy"), 13, true);
        var button = new Button
        {
            Content = label, Template = RowTemplate.Value, Margin = new Thickness(0),
            Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Center
        };
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        var popup = new Popup
        {
            Child = calendar, PlacementTarget = button, Placement = PlacementMode.Bottom,
            StaysOpen = false, AllowsTransparency = true
        };
        button.Click += (_, _) => { popup.IsOpen = !popup.IsOpen; };
        popup.Opened += (_, _) => calendar.Focus();
        calendar.SelectedDatesChanged += (_, _) =>
        {
            if (calendar.SelectedDate is not DateTime value)
                return;
            label.Text = value.ToString("dd MMM yyyy");
            update(value);
            popup.IsOpen = false;
            button.Focus();
        };
        calendar.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Escape or Key.Enter)
            {
                popup.IsOpen = false;
                button.Focus();
                e.Handled = true;
            }
        };
        dateWriters[name] = value => { calendar.SelectedDate = value; calendar.DisplayDate = value; label.Text = value.ToString("dd MMM yyyy"); update(value); };
        container.Children.Add(button);
        container.Children.Add(popup);
        return container;
    }

    private static readonly Lazy<ControlTemplate> RowTemplate = new(() => (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="Surface" Background="{TemplateBinding Background}">
            <ContentPresenter HorizontalAlignment="Stretch"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Surface" Property="BorderBrush" Value="#398822"/>
              <Setter TargetName="Surface" Property="BorderThickness" Value="1"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """));

    private static Border Metric(string name, TextBlock value, string glyph, string background, string accent, bool last = false)
    {
        var dock = new DockPanel();
        var badge = new Border
        {
            Width = 43, Height = 43, Background = Paint(accent), CornerRadius = new CornerRadius(21),
            Margin = new Thickness(0, 0, 10, 0), Child = Icon(glyph, 26, Paint(accent))
        };
        badge.Background.Opacity = .08;
        DockPanel.SetDock(badge, Dock.Left);
        dock.Children.Add(badge);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(Label(name, 14));
        labels.Children.Add(value);
        dock.Children.Add(labels);
        return new Border
        {
            Child = dock, Background = Paint(background), CornerRadius = new CornerRadius(13),
            MinHeight = 76, Padding = new Thickness(11, 8, 9, 8), Margin = new Thickness(0, 0, last ? 0 : 14, 0)
        };
    }

    private static StackPanel Heading(string title, string glyph, int size)
    {
        var panel = new StackPanel();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Icon(glyph, size + 3, Green);
        icon.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(icon);
        row.Children.Add(Label(title, size, true));
        panel.Children.Add(row);
        return panel;
    }

    private static Border DetailTotal(string title, string amount, bool emphasized = false, bool discount = false, bool paymentIcon = false)
    {
        var row = new DockPanel { LastChildFill = true };
        var value = Label(amount, emphasized ? 18 : 14, emphasized || discount, discount ? Green : null);
        DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(value);
        if (paymentIcon)
        {
            var icon = Icon("M 2,4 H 22 V 20 H 2 Z M 2,9 H 22 M 5,15 H 10", 18, Green);
            DockPanel.SetDock(icon, Dock.Left);
            icon.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(icon);
        }
        row.Children.Add(Label(title, emphasized ? 17 : 14, emphasized || paymentIcon));
        return new Border
        {
            Child = row, Padding = new Thickness(9, paymentIcon ? 11 : 5, 9, paymentIcon ? 11 : 5),
            Margin = new Thickness(9, paymentIcon ? 8 : 0, 9, 0), Background = emphasized ? Selected : Brushes.Transparent,
            CornerRadius = new CornerRadius(emphasized ? 6 : 0),
            BorderBrush = BorderColor, BorderThickness = new Thickness(0, paymentIcon ? 1 : 0, 0, emphasized ? 0 : 1)
        };
    }

    private static Grid GridRow(double[] widths, string[] values, int height, bool header = false, bool active = false)
    {
        var grid = GridOf(widths);
        grid.MinHeight = height;
        grid.Background = header ? Paint("#F2F4F6") : active ? Selected : Brushes.White;
        for (var index = 0; index < values.Length; index++)
        {
            var label = Label(values[index], header ? 12 : 13, header);
            if ((ReferenceEquals(widths, ReceiptWidths) && index == 4) || (ReferenceEquals(widths, LineWidths) && index >= 2) || index == values.Length-1)
                label.TextAlignment = TextAlignment.Right;
            else if ((ReferenceEquals(widths, LineWidths) && index == 1) || index == 2)
                label.TextAlignment = TextAlignment.Center;
            Place(grid, label, index, new Thickness(index == 0 ? 13 : 4, 0, index == values.Length - 1 ? 13 : 5, 0));
        }
        return grid;
    }

    private static Border RowBorder(UIElement row) => new() { Child = row, BorderBrush = BorderColor, BorderThickness = new Thickness(0, 0, 0, 1) };
    private static ScrollViewer Scroll(UIElement child) => new() { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private static Border Frame(UIElement child) => new()
    {
        Child = child, Background = Brushes.White, CornerRadius = new CornerRadius(12),
        BorderBrush = BorderColor, BorderThickness = new Thickness(1)
    };

    private static Grid GridOf(params double[] widths)
    {
        var grid = new Grid();
        foreach (var width in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        return grid;
    }

    private static void Place(Grid grid, FrameworkElement item, int column, Thickness margin = default)
    {
        item.Margin = margin;
        Grid.SetColumn(item, column);
        grid.Children.Add(item);
    }

    private static System.Windows.Shapes.Path Icon(string glyph, int size, Brush color) => new()
    {
        Data = Geometry.Parse(glyph), Width = size, Height = size, Stretch = Stretch.Uniform,
        Stroke = color, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center
    };

    private static TextBlock Label(string text, int size, bool bold = false, Brush? color = null) => new()
    {
        Text = text, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        VerticalAlignment = VerticalAlignment.Center, Foreground = color ?? Paint("#17191D"),
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    private static string Money(decimal amount) => $"LKR {amount:N2}";
    private static Brush Paint(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
}
