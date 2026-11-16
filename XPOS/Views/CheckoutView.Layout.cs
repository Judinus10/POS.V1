using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xpos.UI.Controls;
using ShapePath = System.Windows.Shapes.Path;

namespace Xpos.UI.Views;

public partial class CheckoutView
{
    private static readonly Brush Green = Paint("#165F05");
    private static readonly Brush Hairline = Paint("#DCE1E7");
    private static readonly Brush Selected = Paint("#EAF8E1");
    private const string ScanIcon = "M 2,7 V 2 H 7 M 17,2 H 22 V 7 M 22,17 V 22 H 17 M 7,22 H 2 V 17 M 7,6 V 18 M 11,6 V 18 M 15,6 V 18 M 18,6 V 18";
    private const string TrashIcon = "M 3,6 H 21 M 8,6 V 3 H 16 V 6 M 5,6 L 6,22 H 18 L 19,6 M 10,10 V 18 M 14,10 V 18";
    private const string CardIcon = "M 2,5 H 22 V 20 H 2 Z M 2,10 H 22 M 5,16 H 10";
    private const string TickIcon = "M 3,12 L 9,18 L 22,4";
    private const string SquareIcon = "M 2,2 H 10 V 10 H 2 Z M 14,2 H 22 V 10 H 14 Z M 2,14 H 10 V 22 H 2 Z M 14,14 H 22 V 22 H 14 Z";
    private const string BottleIcon = "M 9,2 H 15 V 7 L 18,11 V 22 H 6 V 11 L 9,7 Z M 9,5 H 15 M 6,13 H 18";
    private const string SnackIcon = "M 4,2 H 20 L 18,6 V 18 L 20,22 H 4 L 6,18 V 6 Z M 15,12 A 3,3 0 1 1 9,12 A 3,3 0 1 1 15,12";
    private const string DairyIcon = "M 7,3 H 17 L 18,8 L 21,11 V 22 H 3 V 11 L 6,8 Z M 6,8 H 18 M 7,14 H 17";
    private const string EditIcon = "M 3,16 L 3,21 L 8,21 L 22,7 L 17,2 Z M 14,5 L 19,10";
    private const string PercentIcon = "M 4,20 L 20,4 M 10,6 A 3,3 0 1 1 4,6 A 3,3 0 1 1 10,6 M 20,18 A 3,3 0 1 1 14,18 A 3,3 0 1 1 20,18";
    private const string DotsIcon = "M 3,12 H 5 M 11,12 H 13 M 19,12 H 21";
    private const string PauseIcon = "M 8,3 V 21 M 16,3 V 21";
    private const string PlayIcon = "M 6,3 L 21,12 L 6,21 Z";

    private static readonly Lazy<ControlTemplate> CheckoutButtonTemplate = new(() =>
        (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
              <Border x:Name="Surface" CornerRadius="9" Background="{TemplateBinding Background}"
                      BorderBrush="#D5DAE1" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}">
                <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center"/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True">
                  <Setter TargetName="Surface" Property="BorderBrush" Value="#398822"/>
                </Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True">
                  <Setter TargetName="Surface" Property="BorderBrush" Value="#398822"/>
                  <Setter TargetName="Surface" Property="BorderThickness" Value="2"/>
                </Trigger>
                <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value=".5"/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """));

    private readonly TextBox search = new();
    private readonly TextBox cashValue = new() { Text = "3,000.00" };
    private Button? customerButton;
    private readonly TextBlock receiptLabel = Label("", 14);
    private readonly TextBlock changeLabel = Label("", 22, true, Green);
    private readonly StackPanel cartRows = new();
    private readonly StackPanel totals = new();
    private readonly System.Windows.Controls.Primitives.UniformGrid products = new() { Columns = 4 };
    private readonly Dictionary<string, Button> categoryButtons = [];
    private readonly Dictionary<string, Button> payButtons = [];
    private readonly BitmapImage reference = new(new Uri("pack://application:,,,/Assets/CheckoutReference.png"));

    private void ChooseCustomer()
    {
        var list = new ComboBox { ItemsSource = customers.Data.Customers.OrderBy(item => item.Name).ToArray() };
        list.SelectedItem = customers.Data.Customers.FirstOrDefault(item => item.Id == customerId);
        var panel = new StackPanel();
        panel.Children.Add(Label("Choose a customer. Leave blank for a walk-in sale.", 14));
        panel.Children.Add(list);
        panel.Children.Add(CreateButton("Clear selection", () => list.SelectedIndex = -1));
        if (!OpenDialog("Attach Customer", panel, "Apply"))
            return;

        customerId = (list.SelectedItem as Xpos.UI.Models.Customer)?.Id;
        sampleCart = false;
        Refresh();
    }

    private void BuildLayout()
    {
        var root = new DockPanel();
        Content = root;
        var heading = new DockPanel { Margin = new Thickness(3, 1, 0, 16), MinHeight = 66 };
        var headerBand = new Border
        {
            Child = heading, BorderBrush = Hairline, BorderThickness = new Thickness(0, 0, 0, 1),
            Margin = new Thickness(0, 0, 0, 13)
        };
        DockPanel.SetDock(headerBand, Dock.Top);
        root.Children.Add(headerBand);
        var quickActions = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 430 };
        DockPanel.SetDock(quickActions, Dock.Right);
        heading.Children.Add(quickActions);
        customerButton = CreateButton("Customer", ChooseCustomer);
        quickActions.Children.Add(customerButton);
        quickActions.Children.Add(CreateButton("Hold (F4)", Hold, PauseIcon));
        quickActions.Children.Add(CreateButton("Resume (F5)", ChooseHeldBill, PlayIcon));
        quickActions.Children.Add(CreateButton("Clear (F6)", Clear, TrashIcon));
        var heroIcon = Icon(DashboardIcons.Cart, 34, Green);
        heroIcon.Margin = new Thickness(0, 0, 18, 0);
        DockPanel.SetDock(heroIcon, Dock.Left);
        heading.Children.Add(heroIcon);
        var title = new StackPanel();
        title.Children.Add(Label("New Sale", 28, true));
        title.Children.Add(receiptLabel);
        heading.Children.Add(title);

        var paymentPanel = BuildPayment();
        DockPanel.SetDock(paymentPanel, Dock.Bottom);
        root.Children.Add(paymentPanel);

        var main = Columns(1, 1.04);
        root.Children.Add(new ScrollViewer
        {
            Content = main, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        });
        var catalog = BuildCatalog();
        catalog.Margin = new Thickness(0, 0, 13, 0);
        main.Children.Add(catalog);

        var cartPane = new StackPanel { Margin = new Thickness(3, 0, 0, 0) };
        Grid.SetColumn(cartPane, 1);
        main.Children.Add(cartPane);
        var cartBox = new DockPanel { Height = 282 };
        var header = Columns(.34, 1.65, 1.18, 1.1, 1.2, .36);
        header.Background = Paint("#F1F3F6");
        var labels = new[] { "#", "Item", "Price", "Qty", "Total" };
        for (var i = 0; i < labels.Length; i++)
        {
            var label = Label(labels[i], 13, true);
            if (i >= 2)
                label.TextAlignment = i == 3 ? TextAlignment.Center : TextAlignment.Right;
            Place(header, label, i, new Thickness(8, 9, 8, 9));
        }
        DockPanel.SetDock(header, Dock.Top);
        cartBox.Children.Add(header);
        cartBox.Children.Add(new ScrollViewer { Content = cartRows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        cartPane.Children.Add(Frame(cartBox));

        var rowActions = new WrapPanel { Margin = new Thickness(0, 8, 0, 2) };
        rowActions.Children.Add(CreateButton("Edit (F3)", EditQuantity, EditIcon));
        rowActions.Children.Add(CreateButton("Discount", () => SetDiscount(false), DashboardIcons.Tag));
        rowActions.Children.Add(CreateButton("Item Discount", () => SetDiscount(true), PercentIcon));
        rowActions.Children.Add(CreateButton("Remove", () =>
        {
            if (selection is int id)
                SelectQuantity(id, 0);
            else
                Ui.Notice("Select a cart row first.");
        }, TrashIcon));
        cartPane.Children.Add(rowActions);

        var summary = Frame(totals);
        summary.Padding = new Thickness(8);
        cartPane.Children.Add(summary);
    }

    private StackPanel BuildCatalog()
    {
        var panel = new StackPanel();
        var searchRow = new DockPanel { Margin = new Thickness(10, 0, 8, 0) };
        var icon = Icon(DashboardIcons.Search, 22, Green);
        icon.Margin = new Thickness(0, 0, 9, 0);
        searchRow.Children.Add(icon);
        var scanButton = CreateButton("", Scan, ScanIcon);
        scanButton.Margin = new Thickness(0);
        scanButton.Padding = new Thickness(7);
        AutomationProperties.SetName(scanButton, "Scan barcode");
        DockPanel.SetDock(scanButton, Dock.Right);
        searchRow.Children.Add(scanButton);
        Field(search, "Scan barcode or search product");
        search.Background = Brushes.Transparent;
        search.BorderThickness = new Thickness(0);
        search.TextChanged += (_, _) => RefreshProducts();
        search.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Scan();
                e.Handled = true;
            }
        };
        var searchField = new Grid();
        searchField.Children.Add(search);
        var placeholder = Label("Scan barcode or search product...", 14, color: Paint("#515963"));
        placeholder.Margin = new Thickness(8, 0, 0, 0);
        placeholder.IsHitTestVisible = false;
        search.TextChanged += (_, _) => placeholder.Visibility = search.Text.Length == 0
            ? Visibility.Visible : Visibility.Collapsed;
        searchField.Children.Add(placeholder);
        searchRow.Children.Add(searchField);
        var searchBox = Frame(searchRow);
        searchBox.Height = 49;
        panel.Children.Add(searchBox);

        var categories = Columns(1, 1, 1, 1, 1, .28);
        categories.Margin = new Thickness(0, 13, 0, 12);
        var categoryIndex = 0;
        foreach (var (name, glyph) in new[]
                 {
                     ("All Items", SquareIcon), ("Grocery", DashboardIcons.Cart), ("Beverages", BottleIcon),
                     ("Snacks", SnackIcon), ("Dairy", DairyIcon)
                 })
        {
            var button = CreateButton(name, () =>
            {
                category = name;
                SyncCategory();
                RefreshProducts();
            }, glyph, vertical: true);
            categoryButtons.Add(name, button);
            button.MinHeight = 63;
            button.Padding = new Thickness(3, 5, 3, 5);
            Place(categories, button, categoryIndex++, new Thickness(0, 0, 7, 0));
        }
        var nextCategory = CreateButton("", () =>
        {
            var names = categoryButtons.Keys.ToArray();
            category = names[(Array.IndexOf(names, category) + 1) % names.Length];
            SyncCategory();
            RefreshProducts();
        }, "M 8,3 L 17,12 L 8,21");
        nextCategory.Padding = new Thickness(0);
        AutomationProperties.SetName(nextCategory, "Next product category");
        Place(categories, nextCategory, 5, new Thickness(0));
        panel.Children.Add(categories);
        panel.Children.Add(products);
        SyncCategory();
        RefreshProducts();
        return panel;
    }

    private Border BuildPayment()
    {
        var bar = Columns(1.6, .68, .69, 1.25);
        var methods = new StackPanel();
        methods.Children.Add(Label("Payment Method", 13, true));
        var choices = Columns(1, 1, 1);
        var paymentIndex = 0;
        var data = new[] { ("Cash", "F7", DashboardIcons.Cash), ("Card", "F8", CardIcon), ("Other", "F9", DotsIcon) };
        foreach (var (method, key, glyph) in data)
        {
            var button = CreateButton($"{method} ({key})", () => SelectPayment(method), glyph);
            payButtons.Add(method, button);
            button.Height = 43;
            button.Padding = new Thickness(4, 5, 4, 5);
            Place(choices, button, paymentIndex++, new Thickness(0, 6, 7, 0));
        }
        methods.Children.Add(choices);
        Place(bar, methods, 0, new Thickness(0, 0, 6, 0));

        var cash = new StackPanel();
        cash.Children.Add(Label("Cash Received", 13, true));
        Field(cashValue, "Cash received in LKR");
        cashValue.Height = 43;
        cashValue.FontSize = 18;
        cashValue.Margin = new Thickness(0, 6, 0, 0);
        cashValue.VerticalContentAlignment = VerticalAlignment.Center;
        cashValue.TextAlignment = TextAlignment.Right;
        cashValue.FontWeight = FontWeights.Bold;
        cashValue.TextChanged += (_, _) => RefreshChange();
        cash.Children.Add(cashValue);
        Place(bar, cash, 1, new Thickness(0, 0, 10, 0));

        var change = new StackPanel();
        change.Children.Add(Label("Change", 13, true, Green));
        change.Children.Add(changeLabel);
        var changeBox = Frame(change);
        changeBox.Background = Selected;
        changeBox.BorderThickness = new Thickness(0);
        changeBox.Padding = new Thickness(12, 7, 12, 7);
        Place(bar, changeBox, 2, new Thickness(0, 0, 12, 0));

        var complete = CreateButton("Complete Sale (F10)", Complete, TickIcon);
        SetActive(complete, true);
        complete.Background = new LinearGradientBrush(
            Color.FromRgb(40, 126, 9), Color.FromRgb(20, 86, 0), 35);
        complete.MinHeight = 68;
        complete.FontSize = 19;
        complete.FontWeight = FontWeights.Bold;
        Place(bar, complete, 3, new Thickness(0));
        SelectPayment("Cash");
        var frame = Frame(bar);
        frame.BorderThickness = new Thickness(0, 1, 0, 0);
        frame.CornerRadius = new CornerRadius(0);
        frame.Padding = new Thickness(8, 17, 0, 15);
        frame.Margin = new Thickness(0, 11, 0, 0);
        return frame;
    }

    private void RefreshProducts()
    {
        products.Children.Clear();
        var query = search.Text.Trim();
        var matches = Catalog().Where(product =>
            (category == "All Items" || product.Category == category) &&
            (product.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             product.Barcode.Contains(query, StringComparison.OrdinalIgnoreCase)));
        if (query.Length == 0 && category == "All Items")
            matches = matches.Take(Tiles.Length);

        foreach (var product in matches)
        {
            var tile = Tiles.FirstOrDefault(entry => entry.Product == product);
            var content = new StackPanel();
            if (tile is not null)
            {
                var crop = tile.Photo;
                content.Children.Add(new Border
                {
                    Height = 84,
                    Background = new ImageBrush(reference)
                    {
                        ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                        Viewbox = new Rect(crop.X / 1585, crop.Y / 992, crop.Width / 1585, crop.Height / 992),
                        Stretch = Stretch.Uniform
                    }
                });
            }
            else
            {
                content.Children.Add(new Border { Height = 84, Child = Icon(DashboardIcons.Box, 27, Green) });
            }

            var name = product.Name;
            if (tile is not null && name.EndsWith(tile.Pack, StringComparison.Ordinal))
                name = name[..^tile.Pack.Length].TrimEnd();
            content.Children.Add(Label(name, 13, true));
            if (tile is not null)
                content.Children.Add(Label(tile.Pack, 12));
            var price = Label(Money(product.Price), 14, true, Green);
            price.Margin = new Thickness(0, 7, 0, 0);
            content.Children.Add(price);

            var button = CreateButton("", () => AddProduct(product));
            button.Content = content;
            button.Padding = new Thickness(8, 5, 8, 9);
            button.MinHeight = 168;
            button.Margin = new Thickness(1, 0, 9, 11);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetName(button, $"Add {product.Name}");
            products.Children.Add(button);
        }
        if (products.Children.Count == 0)
            products.Children.Add(Label("No matching products", 13));
    }

    private void Refresh()
    {
        var selectedCustomer = customers.Data.Customers.FirstOrDefault(item => item.Id == customerId);
        var customerName = selectedCustomer is null ? "" : $"   |   {selectedCustomer.Name}";
        receiptLabel.Text = $"Receipt: RCP-{customers.Data.NextReceipt:D6}   |   Cashier: Operator{customerName}";
        if (customerButton is not null)
            customerButton.ToolTip = selectedCustomer?.Name ?? "Attach a customer to this bill";
        cartRows.Children.Clear();
        var groups = cart.GroupBy(item => item.Id).ToArray();
        for (var index = 0; index < groups.Length; index++)
        {
            var line = groups[index];
            var product = line.First().Product;
            var row = Columns(.34, 1.65, 1.18, 1.1, 1.2, .36);
            row.Background = line.Key == selection ? Selected : Brushes.White;
            row.MouseLeftButtonUp += (_, e) =>
            {
                if (FindButton(e.OriginalSource))
                    return;
                selection = line.Key;
                Refresh();
            };
            var spacing = new Thickness(8, 9, 2, 9);
            Place(row, Label((index + 1).ToString(), 13), 0, spacing);
            Place(row, Label(product.Name, 13), 1, spacing);
            var price = Label(Money(product.Price), 13);
            price.TextAlignment = TextAlignment.Right;
            Place(row, price, 2, new Thickness(2, 9, 8, 9));
            var quantity = Columns(1, 1.2, 1);
            var fewer = CreateButton("−", () => AdjustQuantity(line.Key, -1));
            var more = CreateButton("+", () => AdjustQuantity(line.Key, 1));
            foreach (var step in new[] { fewer, more })
            {
                step.Background = Brushes.Transparent;
                step.Padding = new Thickness(2);
                step.BorderThickness = new Thickness(0);
            }
            Place(quantity, fewer, 0, new Thickness(0));
            var count = Label(line.Count().ToString(), 13);
            count.TextAlignment = TextAlignment.Center;
            Place(quantity, new Border
            {
                Child = count, BorderBrush = Hairline, BorderThickness = new Thickness(1, 0, 1, 0)
            }, 1, new Thickness(0));
            Place(quantity, more, 2, new Thickness(0));
            var stepper = Frame(quantity);
            stepper.CornerRadius = new CornerRadius(6);
            stepper.MaxWidth = 88;
            stepper.VerticalAlignment = VerticalAlignment.Center;
            Place(row, stepper, 3, new Thickness(0, 3, 0, 3));
            var lineAmount = Label(Money(LineTotal(line)), 13, true);
            lineAmount.TextAlignment = TextAlignment.Right;
            Place(row, lineAmount, 4, new Thickness(1, 9, 7, 9));
            var remove = CreateButton("", () => SelectQuantity(line.Key, 0), TrashIcon);
            remove.Padding = new Thickness(1);
            remove.Margin = new Thickness(0);
            remove.Foreground = Paint("#A92E2D");
            AutomationProperties.SetName(remove, $"Remove {product.Name}");
            Place(row, remove, 5, new Thickness(0, 5, 3, 5));
            cartRows.Children.Add(new Border
            {
                Child = row, BorderBrush = Hairline, BorderThickness = new Thickness(0, 0, 0, 1)
            });
        }

        if (groups.Length == 0)
            cartRows.Children.Add(Label("Cart is empty", 14));

        var subtotal = cart.Sum(line => line.Product.Price);
        totals.Children.Clear();
        AddTotal("Items", groups.Length.ToString());
        AddTotal("Subtotal", Money(subtotal));
        AddTotal("Discount", Money(subtotal - Total()));
        AddTotal("Total", Money(Total()), true);
        RefreshChange();
    }

    private static bool FindButton(object source)
    {
        for (var node = source as DependencyObject; node is Visual; node = VisualTreeHelper.GetParent(node))
        {
            if (node is Button)
                return true;
        }
        return false;
    }

    private void AddTotal(string label, string value, bool highlighted = false)
    {
        var row = new DockPanel();
        var right = Label(value, highlighted ? 24 : 15, highlighted, highlighted || label == "Discount" ? Green : null);
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right);
        row.Children.Add(Label(label, highlighted ? 22 : 15, highlighted));
        totals.Children.Add(new Border
        {
            Child = row, Background = highlighted ? Selected : Brushes.Transparent,
            CornerRadius = highlighted ? new CornerRadius(8) : new CornerRadius(0),
            BorderBrush = Hairline, BorderThickness = highlighted ? new Thickness(0) : new Thickness(0, 0, 0, 1),
            Margin = highlighted ? new Thickness(0, 4, 0, 0) : new Thickness(0),
            Padding = new Thickness(10, highlighted ? 9 : 7, 10, highlighted ? 9 : 7)
        });
    }

    private void SelectPayment(string method)
    {
        payment = method;
        cashValue.IsEnabled = method == "Cash";
        foreach (var (name, choice) in payButtons)
            SetActive(choice, name == method);
        RefreshChange();
    }

    private void RefreshChange()
    {
        var change = payment == "Cash" && decimal.TryParse(cashValue.Text, out var value) ? Math.Max(0, value - Total()) : 0;
        changeLabel.Text = Money(change);
    }

    private void SyncCategory()
    {
        foreach (var (name, button) in categoryButtons)
            SetActive(button, name == category);
    }

    private static void SetActive(Button button, bool active)
    {
        button.Background = active ? Green : Brushes.White;
        button.Foreground = active ? Brushes.White : Paint("#141719");
    }

    private bool OpenDialog(string title, FrameworkElement body, string confirm)
    {
        var dialog = new Window
        {
            Title = title, Owner = Window.GetWindow(this), Width = 400, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize
        };
        var content = new StackPanel { Margin = new Thickness(15) };
        content.Children.Add(body);
        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var accept = CreateButton(confirm, () => dialog.DialogResult = true);
        accept.IsDefault = true;
        SetActive(accept, true);
        buttons.Children.Add(accept);
        var cancel = CreateButton("Cancel", () => dialog.DialogResult = false);
        cancel.IsCancel = true;
        buttons.Children.Add(cancel);
        content.Children.Add(buttons);
        dialog.Content = content;
        dialog.Loaded += (_, _) => body.Focus();
        return dialog.ShowDialog() == true;
    }

    private decimal? AskNumber(string title, decimal current, decimal minimum, decimal maximum, bool whole)
    {
        var field = new TextBox { Text = current.ToString() };
        Field(field, title);
        field.GotKeyboardFocus += (_, _) => field.SelectAll();
        if (!OpenDialog(title, field, "Apply"))
            return null;
        if (decimal.TryParse(field.Text, out var value) && value >= minimum && value <= maximum &&
            (!whole || decimal.Truncate(value) == value))
            return value;
        Ui.Notice($"Enter {(whole ? "a whole number" : "an amount")} from {minimum} to {maximum}.");
        return null;
    }

    private static Grid Columns(params double[] widths)
    {
        var grid = new Grid();
        foreach (var width in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        return grid;
    }

    private static void Place(Grid grid, FrameworkElement child, int column, Thickness margin)
    {
        Grid.SetColumn(child, column);
        child.Margin = margin;
        grid.Children.Add(child);
    }

    private static Button CreateButton(string title, Action action, string? glyph = null, bool vertical = false)
    {
        var button = new Button { BorderThickness = new Thickness(1), Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 3, 6, 4), FontSize = 13 };
        button.Template = CheckoutButtonTemplate.Value;
        SetActive(button, false);
        var stack = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };
        if (glyph is not null)
        {
            var icon = Icon(glyph, vertical ? 20 : 16);
            icon.SetBinding(ShapePath.StrokeProperty, new System.Windows.Data.Binding(nameof(Button.Foreground)) { Source = button });
            icon.Margin = vertical ? new Thickness(0, 0, 0, 3) : new Thickness(0, 0, title.Length > 0 ? 6 : 0, 0);
            stack.Children.Add(icon);
        }
        if (title.Length > 0)
        {
            var label = Label(title, 13);
            label.SetBinding(TextBlock.FontSizeProperty, new System.Windows.Data.Binding(nameof(Button.FontSize)) { Source = button });
            label.SetBinding(TextBlock.FontWeightProperty, new System.Windows.Data.Binding(nameof(Button.FontWeight)) { Source = button });
            label.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Button.Foreground)) { Source = button });
            stack.Children.Add(label);
        }
        button.Content = stack;
        button.Click += (_, _) => action();
        return button;
    }

    private static void Field(TextBox input, string name)
    {
        input.Margin = new Thickness(0);
        input.Padding = new Thickness(8, 7, 8, 7);
        input.FontSize = 14;
        AutomationProperties.SetName(input, name);
    }

    private static TextBlock Label(string text, double size, bool bold = false, Brush? color = null) => new()
    {
        Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        Foreground = color ?? Paint("#141719"), VerticalAlignment = VerticalAlignment.Center
    };

    private static Border Frame(UIElement child) => new()
    {
        Child = child, Background = Brushes.White, BorderBrush = Hairline,
        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(11)
    };

    private static ShapePath Icon(string geometry, int size, Brush? stroke = null) => new()
    {
        Data = Geometry.Parse(geometry), Stretch = Stretch.Uniform, Stroke = stroke ?? Paint("#141719"),
        StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round, Width = size, Height = size,
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
    };

    private static Brush Paint(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    private static string Money(decimal amount) => $"LKR {amount:N2}";
}
