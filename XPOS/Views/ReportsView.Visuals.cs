using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using ShapePath = System.Windows.Shapes.Path;
namespace Xpos.UI.Views;
public sealed partial class ReportsView
{
    private static readonly Brush LineBrush=Paint("#E1E6EB");
    private static Point CirclePoint(Point center, double radius, double degrees)
    {
        var angle = degrees * Math.PI / 180;
        return new(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
    }

    private static void Plot(Canvas canvas, UIElement item, double x, double y)
    {
        Canvas.SetLeft(item, x);
        Canvas.SetTop(item, y);
        canvas.Children.Add(item);
    }

    private static void ShapeLine(Canvas canvas, double x1, double y1, double x2, double y2, Brush stroke) =>
        canvas.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = stroke, StrokeThickness = .65 });

    private static Border TableRow(double[] widths, string[] values, bool header = false, bool highlight = false, bool debit = false, string? firstIcon = null)
    {
        var grid = Columns(widths);
        for (var i = 0; i < values.Length; i++)
        {
            var label = Text(values[i], highlight ? 15 : 13, header || highlight,
                debit && i > 0 ? Paint("#A52221") : highlight && i > 0 ? Green : null);
            if (i > 0)
                label.TextAlignment = i == values.Length - 1 || values.Length == 4 && i == 2
                    ? TextAlignment.Right : TextAlignment.Center;
            if (i == 0 && firstIcon is not null)
            {
                var group = new DockPanel();
                var icon = Icon(firstIcon, 17, Green);
                icon.Margin = new Thickness(0, 0, 10, 0);
                group.Children.Add(icon);
                group.Children.Add(label);
                Place(grid, group, i, new Thickness(9, 4, 8, 4));
            }
            else
                Place(grid, label, i, new Thickness(9, 4, 8, 4));
        }
        return new Border
        {
            Child = grid, MinHeight = highlight ? 35 : 29, BorderBrush = LineBrush,
            BorderThickness = header || highlight ? new Thickness(0) : new Thickness(0, 0, 0, 1),
            Background = header ? Paint("#F1F3F5") : highlight ? PaleGreen : Brushes.Transparent,
            CornerRadius = new CornerRadius(header || highlight ? 7 : 0)
        };
    }

    private static Border Metric(string title, string value, string glyph, string background, string accent,string help)
    {
        var row = new DockPanel();
        var badgeFill = Paint(accent);
        badgeFill.Opacity = .08;
        var badge = new Border
        {
            Child = Icon(glyph, 27, Paint(accent)), Background = badgeFill, Width = 42, Height = 42,
            CornerRadius = new CornerRadius(21), VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 9, 0)
        };
        row.Children.Add(badge);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var caption=new StackPanel{Orientation=Orientation.Horizontal};caption.Children.Add(Text(title,13));caption.Children.Add(Info(help));words.Children.Add(caption);
        var valueLabel=Text(value,18,true);valueLabel.TextWrapping=TextWrapping.Wrap;valueLabel.TextTrimming=TextTrimming.None;words.Children.Add(valueLabel);
        row.Children.Add(words);
        return new Border
        {
            Child = row, MinHeight = 76, Padding = new Thickness(12, 8, 7, 8),
            Background = Paint(background), CornerRadius = new CornerRadius(12)
        };
    }

    private static FrameworkElement Info(string help)
    {
        var icon=Text("ⓘ",13,true,Paint("#65717C"));icon.Focusable=true;icon.Cursor=Cursors.Help;icon.Margin=new Thickness(5,0,0,0);icon.ToolTip=InfoTip(help);ToolTipService.SetInitialShowDelay(icon,350);return icon;
    }
    private static ToolTip InfoTip(string help)
    {
        var copy=Text(help,12);copy.TextWrapping=TextWrapping.Wrap;copy.TextTrimming=TextTrimming.None;copy.MaxWidth=300;
        return new ToolTip{Content=new Border{Child=copy,Padding=new Thickness(10,7,10,7),Background=Brushes.White,BorderBrush=Paint("#D9E0E6"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=9,ShadowDepth=2,Opacity=.16}},Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),HasDropShadow=false};
    }

    private static StackPanel Heading(string name, string glyph, int size)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Icon(glyph, size + 4, Green);
        icon.Margin = new Thickness(0, 0, 10, 0);
        panel.Children.Add(icon);
        panel.Children.Add(Text(name, size, true));
        return panel;
    }

    private static Border Panel(UIElement? child = null, double padding = 10) => new()
    {
        Child = child, Padding = new Thickness(padding), CornerRadius = new CornerRadius(11),
        Background = Brushes.White, BorderBrush = LineBrush, BorderThickness = new Thickness(1)
    };

    private static void TuneFilter(Control control, string name)
    {
        control.Margin = new Thickness(0);
        control.MinHeight = 34;
        control.FontSize = 13;
        control.Padding = new Thickness(10, 0, 9, 0);
        control.Background = Brushes.Transparent;
        control.BorderThickness = new Thickness(0);
        if (control is ComboBox combo)
            combo.Template = FilterTemplate.Value;
        control.VerticalContentAlignment = VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(control, name);
    }

    private static LinearGradientBrush PrimaryGradient() =>
        new(Color.FromRgb(42, 122, 12), Color.FromRgb(17, 79, 4), 35);

    private const string CalendarIcon = "M 3,5 H 21 V 22 H 3 Z M 3,10 H 21 M 8,2 V 7 M 16,2 V 7 M 7,14 H 9 M 12,14 H 14 M 17,14 H 19";

    private Grid DateField(string name, DateTime initial, Action<DateTime> change)
    {
        var root = new Grid();
        var selection = new Calendar { SelectedDate = initial, DisplayDate = initial };
        dateSetters[name]=value=>{selection.SelectedDate=value;selection.DisplayDate=value;};
        var label = Text(initial.ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture), 13, true);
        var icon = Icon(CalendarIcon, 18, Green);
        icon.Margin = new Thickness(0, 0, 9, 0);
        var caption = new StackPanel { Orientation = Orientation.Horizontal };
        caption.Children.Add(icon);
        caption.Children.Add(label);
        var button = ProductsView.ActionButton("", () => { });
        button.Content = caption;
        button.Margin = new Thickness(0);
        button.Padding = new Thickness(2, 0, 2, 0);
        button.Background = Brushes.Transparent;
        button.BorderThickness = new Thickness(0);
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        var popup = new System.Windows.Controls.Primitives.Popup
        {
            Child = selection, PlacementTarget = button,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            StaysOpen = false, AllowsTransparency = true
        };
        button.Click += (_, _) => popup.IsOpen = !popup.IsOpen;
        popup.Opened += (_, _) => selection.Focus();
        selection.SelectedDatesChanged += (_, _) =>
        {
            if (selection.SelectedDate is not DateTime date)
                return;
            label.Text = date.ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
            if(!settingRange)change(date);
            popup.IsOpen = false;
            button.Focus();
        };
        selection.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Escape)
                return;
            popup.IsOpen = false;
            button.Focus();
            e.Handled = true;
        };
        root.Children.Add(button);
        root.Children.Add(popup);
        return root;
    }

    private static readonly Lazy<ControlTemplate> FilterTemplate = new(() =>
        (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ComboBox">
          <Grid>
            <ToggleButton Focusable="False" ClickMode="Press"
                IsChecked="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}">
              <ToggleButton.Template><ControlTemplate TargetType="ToggleButton">
                <Border Background="Transparent" Padding="0,0,15,0">
                  <Path Data="M 0,0 L 4,4 L 8,0" Stroke="#222B2B" StrokeThickness="1.5"
                        HorizontalAlignment="Right" VerticalAlignment="Center"/>
                </Border>
              </ControlTemplate></ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter Margin="12,0,28,0" IsHitTestVisible="False" VerticalAlignment="Center"
                              Content="{TemplateBinding SelectionBoxItem}"
                              ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"/>
            <Popup x:Name="PART_Popup" Placement="Bottom" AllowsTransparency="True" IsOpen="{TemplateBinding IsDropDownOpen}">
              <Border Background="White" BorderBrush="#DDE2E8" BorderThickness="1"
                      MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}">
                <ScrollViewer MaxHeight="245"><ItemsPresenter/></ScrollViewer>
              </Border>
            </Popup>
          </Grid>
        </ControlTemplate>
        """));

    private static Grid Columns(params double[] widths)
    {
        var grid = new Grid();
        foreach (var width in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        return grid;
    }

    private static void Place(Grid grid, FrameworkElement child, int column, Thickness margin = default)
    {
        Grid.SetColumn(child, column);
        child.Margin = margin;
        grid.Children.Add(child);
    }

    private static ShapePath Icon(string glyph, int size, Brush color) => new()
    {
        Data = Geometry.Parse(glyph), Width = size, Height = size, Stretch = Stretch.Uniform,
        Stroke = color, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center
    };

    private static TextBlock Text(string value, double size, bool bold = false, Brush? color = null) => new()
    {
        Text = value, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        Foreground = color ?? Paint("#151819"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
    };

    private static Brush Paint(string value) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
}
