using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shape = System.Windows.Shapes.Path;

namespace Xpos.UI.Views;

internal static class CustomerUi
{
    internal const string People = "M 8,11 A 4,4 0 1 1 8,3 A 4,4 0 1 1 8,11 M 1,22 V 19 A 7,7 0 0 1 15,19 V 22 Z M 15,3 A 4,4 0 1 1 15,11 M 17,14 A 6,6 0 0 1 23,20 V 22 H 18";
    internal const string Star = "M 12,2 L 15,9 L 23,10 L 17,15 L 18,23 L 12,19 L 5,23 L 7,15 L 1,10 L 9,9 Z";
    internal const string Gift = "M 3,10 H 21 V 22 H 3 Z M 1,6 H 23 V 11 H 1 Z M 12,6 V 22 M 12,6 C 0,6 4,-3 12,6 C 20,-3 24,6 12,6";
    internal const string Search = "M 16,16 L 23,23 M 18,10 A 8,8 0 1 1 2,10 A 8,8 0 1 1 18,10";
    internal const string Plus = "M 12,3 V 21 M 3,12 H 21";
    internal const string Export = "M 3,16 V 22 H 21 V 16 M 12,18 V 2 M 6,8 L 12,2 L 18,8";
    internal const string Edit = "M 3,16 V 21 H 8 L 22,7 L 17,2 Z M 14,5 L 19,10";
    internal const string Trash = "M 3,6 H 21 M 8,6 V 3 H 16 V 6 M 5,6 L 6,22 H 18 L 19,6 M 10,10 V 18 M 14,10 V 18";
    internal const string Chat = "M 3,20 L 2,23 L 7,21 A 10,10 0 1 0 3,20 M 7,7 C 5,11 13,19 17,15 L 14,12 L 12,14 L 9,11 L 10,9 Z";
    internal const string Clock = "M 22,12 A 10,10 0 1 1 2,12 A 10,10 0 1 1 22,12 M 12,6 V 12 L 16,15";
    internal const string Send = "M 2,9 L 23,2 L 16,22 L 11,14 Z M 11,14 L 23,2";
    internal const string Back = "M 13,5 L 6,12 L 13,19 M 6,12 H 22";
    internal const string Cart = "M 2,3 H 5 L 8,16 H 20 L 23,7 H 6 M 9,21 H 10 M 19,21 H 20";
    internal const string Layers = "M 12,2 L 23,8 L 12,14 L 1,8 Z M 1,12 L 12,18 L 23,12 M 1,16 L 12,22 L 23,16";
    internal static readonly Brush Green = Paint("#176500"), Ink = Paint("#11151B"),
        Line = Paint("#DEE3EA"), Muted = Paint("#4B5563");

    internal static Brush Paint(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    internal static TextBlock Text(string text, double size = 15, bool bold = false, Brush? color = null) => new()
    {
        Text = text, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        Foreground = color ?? Ink, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
    };

    internal static Shape Icon(string path, double size = 21, Brush? color = null) => new()
    {
        Data = Geometry.Parse(path), Width = size, Height = size, Stretch = Stretch.Uniform,
        Stroke = color ?? Green, StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round,
        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
    };

    internal static Border Card(UIElement child, double padding = 16, Brush? background = null) => new()
    {
        Child = child, Padding = new Thickness(padding), CornerRadius = new CornerRadius(10),
        Background = background ?? Brushes.White, BorderBrush = Line, BorderThickness = new Thickness(1)
    };

    internal static Grid Columns(params double[] weights)
    {
        var grid = new Grid();
        foreach (var weight in weights)
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = weight == 0 ? GridLength.Auto : new GridLength(weight, GridUnitType.Star)
            });
        return grid;
    }

    internal static void Add(Grid grid, FrameworkElement item, int column)
    {
        Grid.SetColumn(item, column);
        grid.Children.Add(item);
    }

    internal static StackPanel Horizontal(params UIElement[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var item in items)
            row.Children.Add(item);
        return row;
    }

    internal static Button Action(string label, Action click, string? path = null, bool primary = false, Brush? color = null)
    {
        var foreground = primary ? Brushes.White : color ?? Ink;
        var row = Horizontal();
        row.VerticalAlignment = VerticalAlignment.Center;
        if (path != null)
        {
            var icon = Icon(path, 16, primary ? Brushes.White : color ?? Green);
            icon.Margin = new Thickness(0, 0, label == "" ? 0 : 8, 0);
            row.Children.Add(icon);
        }
        if (label != "")
            row.Children.Add(Text(label, 14, true, foreground));
        var button = new Button
        {
            Content = row, Template = ButtonTemplate, Background = primary ? Green : Brushes.White,
            BorderBrush = primary ? Green : Line, Padding = new Thickness(label == "" ? 7 : 13, 0, label == "" ? 7 : 13, 0),
            MinHeight = label == "" ? 31 : 37, VerticalAlignment = VerticalAlignment.Center
        };
        button.Click += (_, _) => click();
        return button;
    }

    private static readonly ControlTemplate ButtonTemplate = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="Face" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                  BorderThickness="1" CornerRadius="7" Padding="{TemplateBinding Padding}">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Face" Property="Opacity" Value="0.84"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Face" Property="BorderBrush" Value="#72AA60"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Face" Property="Opacity" Value="0.45"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    internal static DockPanel Heading(string heading, string subtitle, string path, UIElement? actions = null)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 15) };
        if (actions != null)
        {
            DockPanel.SetDock(actions, Dock.Right);
            row.Children.Add(actions);
        }
        var icon = Icon(path, 34);
        icon.Margin = new Thickness(0, 0, 12, 0);
        row.Children.Add(icon);
        var copy = new StackPanel();
        copy.Children.Add(Text(heading, 27, true));
        if (subtitle.Length > 0)
            copy.Children.Add(Text(subtitle, 14, false, Muted));
        row.Children.Add(copy);
        return row;
    }

    internal static Border Metric(string heading, string value, string glyph, string tint, string accent)
    {
        var color = Paint(accent);
        var icon = new Border
        {
            Child = Icon(glyph, 26, color), Width = 50, Height = 50, CornerRadius = new CornerRadius(25),
            Background = new SolidColorBrush(((SolidColorBrush)color).Color) { Opacity = 0.10 },
            Margin = new Thickness(0, 0, 12, 0)
        };
        // Keep the glyph opaque while tinting only its background.
        var badge = Horizontal(icon);
        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(Text(heading, 14));
        copy.Children.Add(Text(value, 23, true));
        badge.Children.Add(copy);
        var card = Card(badge, 12, Paint(tint));
        card.BorderThickness = new Thickness(0);
        return card;
    }

    internal static ScrollViewer Scroll(UIElement child) => new()
    {
        Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
    };
}
