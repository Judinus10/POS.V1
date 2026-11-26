using Xpos.UI.Models;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ShapePath = System.Windows.Shapes.Path;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private static readonly Brush Green = Paint("#176500");
    private static readonly Brush BorderColor = Paint("#DDE2E8");
    private const string AddIcon = "M 12,3 V 21 M 3,12 H 21";
    private const string UploadIcon = "M 3,16 V 22 H 21 V 16 M 12,18 V 2 M 6,8 L 12,2 L 18,8";
    private const string DownloadIcon = "M 3,16 V 22 H 21 V 16 M 12,2 V 17 M 6,11 L 12,17 L 18,11";
    private const string EditIcon = "M 3,16 L 3,21 L 8,21 L 22,7 L 17,2 Z M 14,5 L 19,10";
    private const string TrashIcon = "M 3,6 H 21 M 8,6 V 3 H 16 V 6 M 5,6 L 6,22 H 18 L 19,6 M 10,10 V 18 M 14,10 V 18";
    private const string FilterIcon = "M 2,3 H 22 L 15,11 V 16 L 9,19 V 11 Z";
    private static readonly double[] Widths = [42, 43, 297, 156, 122, 86, 110, 119, 83, 117, 131];

    private UIElement Build()
    {
        var root = new DockPanel();
        var heading = new DockPanel { Margin = new Thickness(5, 0, 5, 23), MinHeight = 58 };
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(ActionButton("Categories", ManageCategories, DashboardIcons.Tag));
        actions.Children.Add(ActionButton("Import (CSV)", Import, UploadIcon));
        actions.Children.Add(ActionButton("Export", Export, DownloadIcon));
        actions.Children.Add(ActionButton("Add Product", () => Edit(null), AddIcon, true));
        foreach (Button action in actions.Children)
        {
            action.Height = 41;
            action.Margin = new Thickness(12, 0, 0, 0);
            action.Padding = new Thickness(17, 0, 17, 0);
        }
        DockPanel.SetDock(actions, Dock.Right);
        heading.Children.Add(actions);
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        var productIcon = Icon(DashboardIcons.Box, 36, Green);
        productIcon.Margin = new Thickness(0, 0, 15, 0);
        title.Children.Add(productIcon);
        var text = new StackPanel();
        text.Children.Add(Text("Products", 29, true));
        text.Children.Add(Text("Manage your product catalog", 15));
        title.Children.Add(text);
        heading.Children.Add(title);

        var stats = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 25) };
        var metrics = new[]
        {
            ("Total Products", DashboardIcons.Box, "#EFF9E9", "#176500"),
            ("Active", DashboardIcons.Tag, "#E8F1FC", "#204CCE"),
            ("Inactive", "M 22,12 A 10,10 0 1 1 2,12 A 10,10 0 1 1 22,12 M 9,7 V 17 M 15,7 V 17", "#FCF6E3", "#AF6500"),
            ("Categories", "M 2,8 L 12,2 L 22,8 L 12,14 Z M 2,12 L 12,18 L 22,12 M 2,16 L 12,22 L 22,16", "#F4ECFC", "#6D20B8")
        };
        for (var index = 0; index < metrics.Length; index++)
        {
            var (label, glyph, color, accent) = metrics[index];
            var metric = new StackPanel { Orientation = Orientation.Horizontal };
            var badge = new Border
            {
                Width = 48, Height = 48, CornerRadius = new CornerRadius(24), Background = Paint(accent),
                Child = Icon(glyph, 24, Paint(accent)), Margin = new Thickness(0, 0, 12, 0)
            };
            badge.Background.Opacity = .07;
            metric.Children.Add(badge);
            var values = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            values.Children.Add(Text(label, 14));
            counts[index].FontSize = 23;
            counts[index].FontWeight = FontWeights.Bold;
            values.Children.Add(counts[index]);
            metric.Children.Add(values);
            stats.Children.Add(new Border
            {
                Child = metric, Background = Paint(color), CornerRadius = new CornerRadius(13),
                Padding = new Thickness(13, 9, 10, 9), MinHeight = 69, Margin = new Thickness(0, 0, index == 3 ? 0 : 16, 0)
            });
        }
        DockPanel.SetDock(stats, Dock.Top);
        root.Children.Add(stats);

        var filters = GridOf(2.25, 1.05, 1, 1);
        filters.Height = 43;
        filters.Margin = new Thickness(0, 0, 0, 16);
        DockPanel.SetDock(filters, Dock.Top);
        root.Children.Add(filters);
        var searchBar = new DockPanel();
        var searchIcon = Icon(DashboardIcons.Search, 22, Green);
        searchIcon.Margin = new Thickness(12, 0, 0, 0);
        searchBar.Children.Add(searchIcon);
        var searchField = new Grid();
        search.BorderThickness = new Thickness(0);
        search.Background = Brushes.Transparent;
        search.Padding = new Thickness(10, 0, 10, 0);
        search.VerticalContentAlignment = VerticalAlignment.Center;
        search.Margin = new Thickness(0);
        AutomationProperties.SetName(search, "Search by name, barcode or SKU");
        searchField.Children.Add(search);
        var placeholder = Text("Search by name, barcode or SKU...", 14, margin: new Thickness(10, 0, 0, 0));
        placeholder.IsHitTestVisible = false;
        search.TextChanged += (_, _) => placeholder.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        searchField.Children.Add(placeholder);
        searchBar.Children.Add(searchField);
        Place(filters, Surface(searchBar, 8), 0, new Thickness(0, 0, 16, 0));
        categories.Margin = new Thickness(0);
        AutomationProperties.SetName(categories, "Filter by category");
        Place(filters, FilterField(categories, DashboardIcons.Tag), 1, new Thickness(0, 0, 16, 0));
        status.ItemsSource = new[] { "All Status", "Active", "Inactive" };
        status.SelectedIndex = 0;
        AutomationProperties.SetName(status, "Filter by status");
        status.Margin = new Thickness(0);
        Place(filters, FilterField(status, FilterIcon), 2, new Thickness(0, 0, 12, 0));
        AutomationProperties.SetName(stockFilter, "Filter by stock availability");
        Place(filters, FilterField(stockFilter, DashboardIcons.Box), 3);

        DockPanel.SetDock(barcodeBulk, Dock.Top);
        root.Children.Add(barcodeBulk);
        var bottom = new DockPanel { Margin = new Thickness(4, 12, 0, 6) };
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        DockPanel.SetDock(paging, Dock.Right);
        bottom.Children.Add(paging);
        var pageOptions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0) };
        pageOptions.Children.Add(Text("Rows per page", 13, margin: new Thickness(0, 0, 7, 0)));
        pageSize.Margin = new Thickness(0);
        pageSize.Width = 65;
        pageSize.MinHeight = 34;
        AutomationProperties.SetName(pageSize, "Rows per page");
        pageOptions.Children.Add(pageSize);
        DockPanel.SetDock(pageOptions, Dock.Right);
        bottom.Children.Add(pageOptions);
        pageInfo.FontSize = 13;
        pageInfo.VerticalAlignment = VerticalAlignment.Center;
        bottom.Children.Add(pageInfo);

        root.Children.Add(Surface(new ScrollViewer
        {
            Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        }));
        return root;
    }

    private Grid BuildTableHeader(ProductRecord[] entriesOnPage)
    {
        var grid = GridOf(Widths);
        grid.Background = Paint("#F1F3F6");
        grid.MinHeight = 41;
        var check = new CheckBox
        {
            IsEnabled = entriesOnPage.Length > 0,
            IsChecked = entriesOnPage.Length > 0 && entriesOnPage.All(entry => checkedRows.Contains(Key(entry))),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(check, "Select products on this page");
        check.Click += (_, _) =>
        {
            foreach (var entry in entriesOnPage)
            {
                if (check.IsChecked == true)
                    checkedRows.Add(Key(entry));
                else
                    checkedRows.Remove(Key(entry));
            }
            Refresh();
        };
        Place(grid, check, 0);
        var headers = new[] { "#", "Product Name", "Barcode", "Category", "Unit", "Cost (LKR)", "Price (LKR)", "Stock", "Status", "Actions" };
        for (var i = 0; i < headers.Length; i++)
        {
            var label = Text(headers[i], 12, true, margin: new Thickness(4, 0, 3, 0));
            if (i is 5 or 6 or 7)
                label.TextAlignment = TextAlignment.Right;
            Place(grid, label, i + 1);
        }
        return grid;
    }

    private Border BuildRow(ProductRecord entry, int number)
    {
        var grid = GridOf(Widths);
        grid.Height = 50;
        grid.ClipToBounds = true;
        var rowSelected = Key(entry) == selectedBarcode || checkedRows.Contains(Key(entry));
        grid.Background = rowSelected ? Paint("#F1FAE8") : Brushes.Transparent;
        grid.MouseEnter += (_, _) => { if (!rowSelected) grid.Background = Paint("#F7FBF4"); };
        grid.MouseLeave += (_, _) => grid.Background = rowSelected ? Paint("#F1FAE8") : Brushes.Transparent;
        grid.MouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject node)
            {
                while (node is Visual)
                {
                    if (node is Button or CheckBox) return;
                    node = VisualTreeHelper.GetParent(node);
                }
            }
            selectedBarcode = Key(entry);
            Refresh();
        };
        var check = new CheckBox
        {
            IsChecked = checkedRows.Contains(Key(entry)), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(check, $"Select {entry.Name}");
        check.Click += (_, _) =>
        {
            if (check.IsChecked == true)
                checkedRows.Add(Key(entry));
            else
                checkedRows.Remove(Key(entry));
            selectedBarcode = Key(entry);
            Refresh();
        };
        Place(grid, check, 0);
        Place(grid, Text(number.ToString(), 12, margin: new Thickness(4, 0, 0, 0)), 1);
        var product = new DockPanel { ClipToBounds = true };
        var photo = new Border { Width = 52, Height = 41, Margin = new Thickness(3, 0, 10, 0) };
        var image = ProductImage(entry);
        photo.Child = image == null ? Icon(DashboardIcons.Box, 19, Green) :
            new Image { Source = image, Stretch = Stretch.Uniform };
        product.Children.Add(photo);
        var productName = Text(entry.Name, 13, Key(entry) == selectedBarcode, Key(entry) == selectedBarcode ? Green : null);
        productName.TextTrimming = TextTrimming.CharacterEllipsis;
        productName.ToolTip = entry.Name;
        productName.VerticalAlignment = VerticalAlignment.Center;
        product.Children.Add(productName);
        Place(grid, product, 2);
        void Cell(string value, int column)
        {
            var text = Text(value, 12, margin: new Thickness(4, 0, 6, 0));
            text.TextTrimming = TextTrimming.CharacterEllipsis; text.ToolTip = value;
            Place(grid, text, column);
        }
        Cell(entry.Barcode, 3); Cell(entry.Category, 4); Cell(entry.Unit, 5);
        var numbers = new[] { entry.Cost.ToString("N2"), entry.Price.ToString("N2"), entry.Stock.ToString() };
        for (var i = 0; i < numbers.Length; i++)
        {
            var value = Text(i == 2 && !entry.TrackInventory ? "—" : numbers[i], 12, i == 1, margin: new Thickness(0, 0, 4, 0));
            if (i == 2 && entry.TrackInventory)
            {
                if (entry.Stock == 0) { value.Foreground = Paint("#AD2325"); value.ToolTip = "Out of Stock"; }
                else if (entry.Stock <= entry.MinimumStock) { value.Foreground = Paint("#AF6500"); value.ToolTip = $"Low Stock · minimum {entry.MinimumStock}"; }
            }
            value.TextAlignment = TextAlignment.Right;
            if (i == 2 && entry.TrackInventory && entry.Stock <= entry.MinimumStock)
            {
                var stockBadge = new Border { Child = value, Background = Paint(entry.Stock == 0 ? "#FCEDEF" : "#FCF6E3"),
                    CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 3, 3, 3),
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 4, 0), ToolTip = value.ToolTip };
                Place(grid, stockBadge, 6 + i);
            }
            else Place(grid, value, 6 + i);
        }
        var badge = new Border
        {
            Child = Text(entry.Active ? "Active" : "Inactive", 12, true, entry.Active ? Green : Paint("#343944")),
            Background = Paint(entry.Active ? "#D8F5CB" : "#EAECF0"), CornerRadius = new CornerRadius(7),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(7, 4, 7, 4)
        };
        Place(grid, badge, 9);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        actions.Children.Add(RowAction("Edit", EditIcon, () => Edit(entry)));
        actions.Children.Add(RowAction("Delete", TrashIcon, () => Remove(entry), Paint("#AD2325")));
        var more = RowAction("More actions", "M 12,4 V 5 M 12,11 V 12 M 12,18 V 19", () => { });
        var menu = new ContextMenu { Style = (Style)FindResource("ProductMenu"),
            FontFamily = FontFamily, MaxHeight = Math.Max(200, SystemParameters.WorkArea.Height - 20) };
        menu.Resources.MergedDictionaries.Add(ProductResources());
        void MenuAction(string title, Action action)
        {
            var glyph = title switch
            {
                "Print Barcode" => DashboardIcons.Printer,
                "View Product Details" => DashboardIcons.Box,
                "Adjust Stock" => AddIcon,
                "Stock History" => "M 3,7 V 2 M 3,7 H 8 M 3,7 A 10,10 0 1 1 2,15 M 12,6 V 12 L 16,15",
                "Duplicate Product" => "M 8,8 H 21 V 21 H 8 Z M 16,8 V 3 H 3 V 16 H 8",
                _ => DashboardIcons.Tag
            };
            var item = new MenuItem { Header = title, Icon = Icon(glyph, 18, Green) };
            item.Click += (_, _) => { menu.IsOpen = false; action(); };
            menu.Items.Add(item);
        }
        MenuAction("Print Barcode", () => PrintProductLabels([entry]));
        MenuAction("View Product Details", () => ShowProductDetails(entry));
        menu.Items.Add(new Separator { Style = (Style)FindResource("ProductMenuSeparator") });
        MenuAction("Adjust Stock", () => AdjustStock(entry));
        MenuAction("Stock History", () => ShowStockHistory(entry));
        MenuAction("Duplicate Product", () => Edit(entry, duplicate: true));
        menu.Items.Add(new Separator { Style = (Style)FindResource("ProductMenuSeparator") });
        MenuAction(entry.Active ? "Deactivate" : "Activate", () => ToggleStatus(entry));
        more.ContextMenu = menu;
        more.Click += (_, _) =>
        {
            menu.PlacementTarget = more;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        };
        actions.Children.Add(more);
        Place(grid, actions, 10);
        return new Border { Child = grid, BorderBrush = BorderColor, BorderThickness = new Thickness(0, 0, 0, 1) };
    }

    private void AddPage(string label, int index, bool enabled, bool active = false)
    {
        var button = ActionButton(label, () => { page = index; Refresh(); }, primary: active);
        button.IsEnabled = enabled;
        button.Margin = new Thickness(3, 0, 0, 0);
        button.MinWidth = 33;
        button.MinHeight = 34;
        button.Padding = new Thickness(6, 4, 6, 4);
        paging.Children.Add(button);
    }

    internal static bool Dialog(UserControl owner, string title, FrameworkElement body, string confirm, Func<bool> save)
    {
        var dialog = new Window
        {
            Title = title, Owner = Window.GetWindow(owner), Width = 465, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize
        };
        var panel = new StackPanel { Margin = new Thickness(17) };
        panel.Children.Add(body);
        var actions = new WrapPanel();
        var button = ActionButton(confirm, () =>
        {
            if (save())
                dialog.DialogResult = true;
        }, primary: true);
        button.IsDefault = true;
        actions.Children.Add(button);
        var cancel = ActionButton("Cancel", () => dialog.DialogResult = false);
        cancel.IsCancel = true;
        actions.Children.Add(cancel);
        panel.Children.Add(actions);
        dialog.Content = panel;
        return dialog.ShowDialog() == true;
    }

    private bool Dialog(string title, FrameworkElement body, string confirm, Func<bool> save) =>
        Dialog(this, title, body, confirm, save);

    private static readonly Lazy<ControlTemplate> ButtonTemplate = new(() =>
        (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
              <Border x:Name="Surface" CornerRadius="8" Background="{TemplateBinding Background}"
                      BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"
                      Padding="{TemplateBinding Padding}">
                <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Surface" Property="Opacity" Value=".86"/></Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Surface" Property="BorderBrush" Value="#398822"/><Setter TargetName="Surface" Property="BorderThickness" Value="2"/></Trigger>
                <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value=".45"/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """));

    internal static Button ActionButton(string title, Action action, string? glyph = null, bool primary = false)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        if (glyph is not null)
        {
            var icon = Icon(glyph, 18, primary ? Brushes.White : Green);
            icon.Margin = new Thickness(0, 0, 7, 0);
            content.Children.Add(icon);
        }
        content.Children.Add(Text(title, 14, true, primary ? Brushes.White : null));
        var button = new Button
        {
            Content = content, Background = primary ? Green : Brushes.White, BorderBrush = BorderColor,
            BorderThickness = primary ? new Thickness(0) : new Thickness(1), Template = ButtonTemplate.Value,
            Padding = new Thickness(11, 8, 11, 8), Margin = new Thickness(0, 0, 8, 0)
        };
        button.Click += (_, _) => action();
        return button;
    }

    private static Button RowAction(string title, string glyph, Action action, Brush? color = null)
    {
        var button = ActionButton("", action);
        button.Content = Icon(glyph, 17, color);
        button.Background = Brushes.Transparent;
        button.BorderThickness = new Thickness(0);
        button.Margin = new Thickness(0);
        button.Padding = new Thickness(4);
        button.ToolTip = title;
        AutomationProperties.SetName(button, title);
        return button;
    }

    private static Grid GridOf(params double[] widths)
    {
        var grid = new Grid();
        foreach (var width in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        return grid;
    }

    private static void Place(Grid grid, FrameworkElement child, int column, Thickness? margin = null)
    {
        Grid.SetColumn(child, column);
        if (margin.HasValue)
            child.Margin = margin.Value;
        grid.Children.Add(child);
    }

    private static Border FilterField(ComboBox combo, string glyph)
    {
        var field = new DockPanel();
        var icon = Icon(glyph, 19, Green);
        icon.Margin = new Thickness(13, 0, 5, 0);
        field.Children.Add(icon);
        combo.BorderThickness = new Thickness(0);
        combo.Background = Brushes.Transparent;
        combo.Padding = new Thickness(5, 0, 7, 0);
        combo.VerticalContentAlignment = VerticalAlignment.Center;
        combo.Style = FilterComboStyle.Value;
        field.Children.Add(combo);
        return Surface(field, 8);
    }

    private static readonly Lazy<Style> FilterComboStyle = new(() =>
        (Style)System.Windows.Markup.XamlReader.Parse("""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                   xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ComboBox">
              <Setter Property="FontSize" Value="14"/>
              <Setter Property="Template"><Setter.Value>
                <ControlTemplate TargetType="ComboBox">
                  <Grid>
                    <ToggleButton Focusable="False" ClickMode="Press" Background="Transparent"
                      IsChecked="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}">
                      <ToggleButton.Template><ControlTemplate TargetType="ToggleButton">
                        <Border Background="Transparent" Padding="3,0,12,0">
                          <Path Data="M 0,0 L 4,4 L 8,0" Stroke="#555D66" StrokeThickness="1.4"
                                HorizontalAlignment="Right" VerticalAlignment="Center"/>
                        </Border>
                      </ControlTemplate></ToggleButton.Template>
                    </ToggleButton>
                    <ContentPresenter Margin="6,0,25,0" IsHitTestVisible="False" VerticalAlignment="Center"
                      Content="{TemplateBinding SelectionBoxItem}"
                      ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"/>
                    <Popup x:Name="PART_Popup" Placement="Bottom" AllowsTransparency="True"
                           IsOpen="{TemplateBinding IsDropDownOpen}">
                      <Border Background="White" BorderBrush="#DDE2E8" BorderThickness="1"
                              MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}">
                        <ScrollViewer MaxHeight="260"><ItemsPresenter/></ScrollViewer>
                      </Border>
                    </Popup>
                  </Grid>
                </ControlTemplate>
              </Setter.Value></Setter>
            </Style>
            """));

    private static Border Surface(UIElement child, double radius = 12) => new()
    {
        Child = child, Background = Brushes.White, BorderBrush = BorderColor,
        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(radius)
    };

    private static TextBlock Text(string value, int size, bool bold = false, Brush? color = null, Thickness? margin = null) => new()
    {
        Text = value, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        Foreground = color ?? Paint("#161B1D"), VerticalAlignment = VerticalAlignment.Center,
        Margin = margin ?? new Thickness(0), TextTrimming = TextTrimming.CharacterEllipsis
    };

    private static ShapePath Icon(string glyph, int size, Brush? stroke = null) => new()
    {
        Data = Geometry.Parse(glyph), Width = size, Height = size, Stroke = stroke ?? Paint("#161B1D"),
        StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round, Stretch = Stretch.Uniform,
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
    };

    private static Brush Paint(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
}
