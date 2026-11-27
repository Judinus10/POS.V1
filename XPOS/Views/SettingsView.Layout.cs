using Xpos.Application.Checkout;
using Xpos.Application.Security;
using Xpos.Application.Settings;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Shape = System.Windows.Shapes.Path;

namespace Xpos.UI.Views;

public sealed partial class SettingsView
{
    private static readonly Brush Green = Paint("#176500"), Ink = Paint("#16191F"), Stroke = Paint("#DDE1E7");
    private const string Store = "M 3,10 L 5,3 H 19 L 21,10 V 13 H 3 Z M 5,13 V 22 H 19 V 13 M 9,22 V 16 H 15 V 22 M 8,10 V 13 M 16,10 V 13";
    private const string Sliders = "M 2,5 H 6 M 11,5 H 22 M 2,12 H 14 M 19,12 H 22 M 2,19 H 8 M 13,19 H 22 M 11,5 A 2.5,2.5 0 1 1 6,5 A 2.5,2.5 0 1 1 11,5 M 19,12 A 2.5,2.5 0 1 1 14,12 A 2.5,2.5 0 1 1 19,12 M 13,19 A 2.5,2.5 0 1 1 8,19 A 2.5,2.5 0 1 1 13,19";
    private const string Key = "M 14,3 A 6,6 0 1 1 14,15 L 7,22 H 2 V 17 L 9,10 A 6,6 0 0 1 14,3 Z M 17,8 H 18";
    private const string ResetIcon = "M 3,4 V 10 H 9 M 3,10 A 9,9 0 1 1 4,17";
    private const string Check = "M 3,12 L 9,18 L 22,4";
    private const string ImageIcon = "M 2,3 H 22 V 21 H 2 Z M 2,18 L 8,11 L 12,15 L 16,9 L 22,15";
    private const string Trash = "M 3,6 H 21 M 8,6 V 3 H 16 V 6 M 5,6 L 6,22 H 18 L 19,6 M 10,10 V 18 M 14,10 V 18";
    private static readonly (string Group, string Name, string Glyph)[] Sections =
    [
        ("BUSINESS", "Shop Information", Store), ("BUSINESS", "Checkout & Sales", Sliders),
        ("BUSINESS", "Inventory & Products", DashboardIcons.Coins), ("BUSINESS", "Payment & Tax", DashboardIcons.Coins),
        ("BUSINESS", "Cash Drawer & Finance", DashboardIcons.Coins), ("BUSINESS", "Loyalty Settings", CustomerUi.Star),
        ("HARDWARE", "Receipt & Print", DashboardIcons.Receipt), ("HARDWARE", "Devices & Hardware", DashboardIcons.Printer),
        ("ADMINISTRATION", "Users & Permissions", Key), ("ADMINISTRATION", "Backup & Restore", DashboardIcons.Coins),
        ("ADMINISTRATION", "License & Activation", Key), ("ADMINISTRATION", "System", Sliders)
    ];

    private Border? settingsHeader;
    private readonly DockPanel settingsFooter = new();

    private DockPanel Build()
    {
        var root = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        var heading = Heading("Settings", "Configure your shop, receipt, devices and system", DashboardIcons.Settings, 29, 43);
        var header = new Border
        {
            Child = heading, BorderBrush = Stroke, BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(4, 0, 0, 16), Margin = new Thickness(0, 0, 0, 15)
        };
        settingsHeader = header;
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        var panel = Columns(238, 853);
        root.Children.Add(panel);
        menu.Margin = new Thickness(0, 8, 13, 0);
        var nav = new DockPanel();
        search.Margin = new Thickness(8, 8, 10, 12);
        search.Height = 36;
        search.Padding = new Thickness(10, 0, 10, 0);
        search.FontSize = 14;
        search.Text = "Search settings";
        search.Foreground = Paint("#737985");
        search.GotFocus += (_, _) => { if (search.Text == "Search settings") search.Clear(); };
        search.LostFocus += (_, _) => { if (string.IsNullOrWhiteSpace(search.Text)) search.Text = "Search settings"; };
        search.TextChanged += (_, _) => DisplaySection();
        DockPanel.SetDock(search, Dock.Top);
        nav.Children.Add(search);
        nav.Children.Add(new ScrollViewer { Content = menu, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        var sectionNavigation = new Border
        {
            Child = nav, BorderBrush = Paint("#EDF0F3"), BorderThickness = new Thickness(0, 0, 1, 0)
        };
        Place(panel, sectionNavigation, 0);

        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var form = new ScrollViewer
        {
            Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        page.Children.Add(form);
        var footer = settingsFooter;
        footer.Margin = new Thickness(0, 16, 0, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(Button("Reset to Default", Reset, ResetIcon));
        buttons.Children.Add(Button("Save Changes", Save, Check, true));
        foreach (Button button in buttons.Children)
        {
            button.Height = 42;
            button.Padding = new Thickness(15, 0, 15, 0);
            button.Margin = new Thickness(19, 0, 0, 0);
        }
        ((Button)buttons.Children[0]).MinWidth = 170;
        ((Button)buttons.Children[1]).MinWidth = 180;
        DockPanel.SetDock(buttons, Dock.Right);
        footer.Children.Add(buttons);
        feedback.TextWrapping = TextWrapping.Wrap;
        footer.Children.Add(feedback);
        Grid.SetRow(footer, 1);
        page.Children.Add(footer);
        Place(panel, page, 1, new Thickness(10, 0, 0, 0));
        return root;
    }

    private void DisplaySection()
    {
        refreshReceiptPreview = null;
        menu.Children.Clear();
        string? lastGroup = null;
        for (var index = 0; index < Sections.Length; index++)
        {
            var tab = index;
            var (group, name, glyph) = Sections[index];
            var query = search.Text == "Search settings" ? "" : search.Text.Trim();
            if (query.Length > 0 && !name.Contains(query, StringComparison.OrdinalIgnoreCase) && !group.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            if (lastGroup != group)
            {
                var groupLabel = Label(group, 11, true, Paint("#7A808B"));
                groupLabel.Margin = new Thickness(13, lastGroup is null ? 5 : 17, 0, 7);
                menu.Children.Add(groupLabel);
                lastGroup = group;
            }
            var selected = tab == section;
            var icon = Icon(glyph, 23, selected ? Green : Ink);
            icon.Margin = new Thickness(0, 0, 19, 0);
            var label = Label(name, 15, selected, selected ? Green : Ink);
            var row = new DockPanel();
            row.Children.Add(icon);
            row.Children.Add(label);
            var button = new Button
            {
                Content = row, Background = selected ? Paint("#E4F5DA") : Brushes.Transparent,
                Template = NavigationTemplate.Value, MinHeight = 46, Padding = new Thickness(15, 4, 6, 4),
                Margin = new Thickness(0, 0, 0, 8)
            };
            button.Click += (_, _) => { section = tab; search.Text = "Search settings"; DisplaySection(); };
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            menu.Children.Add(button);
        }

        settingsFooter.Visibility = section==5 ? Visibility.Collapsed : Visibility.Visible;
        if (settingsHeader != null) settingsHeader.Visibility = Visibility.Visible;
        content.Content = section switch
        {
            0 => ShopPage(), 5 => LoyaltyPage(), 6 => ReceiptPage(), 7 => PrinterPage(),
            8 => UsersPage(), 9 => BackupPage(), 10 => LicensePage(), 11 => SystemPage(),
            _ => ConfigPage(section)
        };
    }

    private StackPanel ShopPage()
    {
        var page = new StackPanel();
        var shop = new StackPanel();
        shop.Children.Add(Heading("Shop Information", "Basic information used in receipts and reports", Store, 21, 32));
        var identity = Columns(393, 373, 221);
        identity.Margin = new Thickness(0, 14, 0, 0);
        var profileFields = new Thickness(0, 0, 24, 0);
        var left = new StackPanel();
        left.Children.Add(Field("Shop Name *", draft.Name, value => draft = draft with { Name = value }));
        left.Children.Add(Field("Owner Name", draft.Values.GetValueOrDefault("owner", ""), value => draft.Values["owner"] = value));
        left.Children.Add(Field("Address", draft.Address, value => draft = draft with { Address = value }, multiline: true));
        Place(identity, left, 0, profileFields);
        var middle = new StackPanel();
        middle.Children.Add(Field("Phone", draft.Phone, value => draft = draft with { Phone = value }));
        middle.Children.Add(Field("Email", draft.Email, value => draft = draft with { Email = value }));
        middle.Children.Add(Field("Website (Optional)", draft.Values.GetValueOrDefault("website", ""), value => draft.Values["website"] = value));
        middle.Children.Add(Field("Business Registration Number", draft.Values.GetValueOrDefault("business_reg", ""), value => draft.Values["business_reg"] = value));
        middle.Children.Add(Field("Tax Identification Number", draft.TaxNumber, value => draft = draft with { TaxNumber = value }));
        Place(identity, middle, 1, profileFields);
        Place(identity, LogoCard(), 2);
        shop.Children.Add(identity);
        var shopCard = Card(shop, 16);
        shopCard.MinHeight = 294;
        page.Children.Add(shopCard);

        var business = new StackPanel();
        business.Children.Add(Heading("Regional Preferences", "Formats used by this shop", Sliders, 21, 32));
        var preferences = Columns(1, 1);
        preferences.Margin = new Thickness(0, 14, 0, 2);
        var leftPrefs = new StackPanel();
        leftPrefs.Children.Add(Preference("Currency", Choice(draft.Currency, ["LKR – Sri Lankan Rupee (LKR)"], value => draft = draft with { Currency = value }), 1));
        leftPrefs.Children.Add(Preference("Timezone", Choice(draft.Values.GetValueOrDefault("timezone", "Asia/Colombo"), ["Asia/Colombo", "UTC"], value => draft.Values["timezone"] = value), 1));
        Place(preferences, leftPrefs, 0, new Thickness(0, 0, 20, 0));
        var rightPrefs = new StackPanel();
        rightPrefs.Children.Add(Preference("Date format", Choice(draft.Values.GetValueOrDefault("date_format", "dd/MM/yyyy"), ["dd/MM/yyyy", "yyyy-MM-dd", "MM/dd/yyyy"], value => draft.Values["date_format"] = value), 1));
        rightPrefs.Children.Add(Preference("Time format", Choice(draft.Values.GetValueOrDefault("time_format", "24-hour"), ["12-hour", "24-hour"], value => draft.Values["time_format"] = value), 1));
        Place(preferences, rightPrefs, 1);
        business.Children.Add(preferences);
        var businessCard = Card(business, 16);
        businessCard.MinHeight = 280;
        businessCard.Margin = new Thickness(0, 13, 0, 0);
        page.Children.Add(businessCard);
        return page;
    }

    private Border LogoCard()
    {
        var panel = new StackPanel();
        var caption = Label("Shop Logo", 14);
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        panel.Children.Add(caption);
        var preview = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (!draft.DisplayLogo)
        {
            var missing = Label("No logo", 14);
            missing.HorizontalAlignment = HorizontalAlignment.Center;
            preview.Children.Add(missing);
        }
        else if (!string.IsNullOrEmpty(draft.Logo))
        {
            try
            {
                preview.Children.Add(new Image { Source = Decode(draft.Logo), Height = 75, Stretch = Stretch.Uniform });
            }
            catch (Exception error) when (IsFileError(error) || error is NotSupportedException or ArgumentException)
            {
                preview.Children.Add(Label("Logo unavailable", 14));
            }
        }
        else
        {
            var placeholderIcon = Icon(ImageIcon, 32, Paint("#8B919C"));
            placeholderIcon.HorizontalAlignment = HorizontalAlignment.Center;
            preview.Children.Add(placeholderIcon);
            var placeholder = Label("Upload your shop logo", 13, color: Paint("#626975"));
            placeholder.HorizontalAlignment = HorizontalAlignment.Center;
            placeholder.Margin = new Thickness(0, 8, 0, 0);
            preview.Children.Add(placeholder);
        }
        var frame = Card(preview, 8);
        frame.Height = 122;
        frame.CornerRadius = new CornerRadius(17);
        frame.Margin = new Thickness(8, 7, 8, 10);
        panel.Children.Add(frame);
        var actions = Columns(1, 1);
        var change = Button("Change", ChangeLogo, ImageIcon);
        var remove = Button("Remove", () =>
        {
            draft = draft with { DisplayLogo = false, Logo = "" };
            DisplaySection();
        }, Trash);
        remove.BorderBrush = Paint("#BB2929");
        if (remove.Content is StackPanel stack)
        {
            foreach (var icon in stack.Children.OfType<Shape>())
                icon.Stroke = Paint("#BB2929");
            foreach (var label in stack.Children.OfType<TextBlock>())
                label.Foreground = Paint("#BB2929");
        }
        change.Padding = remove.Padding = new Thickness(4, 5, 4, 5);
        change.Height = remove.Height = 31;
        foreach (var action in new[] { change, remove })
        {
            if (action.Content is not StackPanel actionContent)
                continue;
            foreach (var text in actionContent.Children.OfType<TextBlock>())
                text.FontSize = 11.5;
            foreach (var glyph in actionContent.Children.OfType<Shape>())
            {
                glyph.Width = glyph.Height = 14;
                glyph.Margin = new Thickness(0, 0, 5, 0);
            }
        }
        Place(actions, change, 0, new Thickness(0, 0, 5, 0));
        Place(actions, remove, 1);
        panel.Children.Add(actions);
        var card = Card(panel, 8, 13);
        card.Background = Paint("#F8F9FB");
        card.VerticalAlignment = VerticalAlignment.Top;
        return card;
    }

    private FrameworkElement ReceiptPage()
    {
        var page = new StackPanel();
        page.Children.Add(ConfigPage(6));
        var preview = new StackPanel();
        refreshReceiptPreview = () => {
            preview.Children.Clear(); preview.Children.Add(Label("RECEIPT PREVIEW · SAMPLE", 12, true, Green));
            if(draft.Enabled("receipt_logo",true)&&draft.DisplayLogo&&!string.IsNullOrEmpty(draft.Logo)) { try { preview.Children.Add(new Image { Source=Decode(draft.Logo), MaxHeight=65, MaxWidth=160 }); } catch(Exception error) when (IsFileError(error)||error is NotSupportedException or ArgumentException) { preview.Children.Add(Label("Logo unavailable",12)); } }
            foreach(var line in ReceiptPreferences.Header(draft)) preview.Children.Add(new TextBlock { Text=line, TextWrapping=TextWrapping.Wrap, FontSize=(double)Math.Clamp(draft.Number("receipt_font",12),8,24) });
            preview.Children.Add(Label("Rice 5 kg                 1 × LKR 1,850.00", 13));
            preview.Children.Add(Label("Milk 1 L                    1 × LKR   520.00", 13));
            if(draft.Enabled("receipt_cashier",true)) preview.Children.Add(Label("Cashier: Sample operator",13));
            if(draft.Enabled("receipt_customer",true)) preview.Children.Add(Label("Customer: Sample customer",13));
            if(draft.Enabled("receipt_item_discount",true)) preview.Children.Add(Label("Item discounts: LKR 0.00",13));
            if(draft.Enabled("receipt_bill_discount",true)) preview.Children.Add(Label("Bill discount: LKR 0.00",13));
            if(draft.Enabled("receipt_tax",true) && draft.Enabled("inclusive_tax_enabled")) { try { var tax=PaymentRules.Tax(draft,2370m); preview.Children.Add(Label($"{tax.Name} included: LKR {tax.Amount:N2}",13)); } catch(InvalidOperationException) { preview.Children.Add(Label("Invalid tax settings",13)); } }
            preview.Children.Add(Label("TOTAL                              LKR 2,370.00", 15, true));
            if(draft.Enabled("receipt_payment",true)) preview.Children.Add(Label("Payment: Cash",13));
            if(draft.Enabled("receipt_change",true)) preview.Children.Add(Label("Cash: LKR 2,500.00 · Change: LKR 130.00",13));
            foreach(var line in ReceiptPreferences.Footer(draft)) preview.Children.Add(new TextBlock { Text=line, TextWrapping=TextWrapping.Wrap });
        }; refreshReceiptPreview();
        var receipt = Card(preview, 18);
        receipt.Margin = new Thickness(0, 12, 0, 0);
        page.Children.Add(receipt);
        return page;
    }

    private FrameworkElement PrinterPage()
    {
        var page = new StackPanel();
        var body = SectionBody("Printer Setup", "Choose the preferred printer for this Windows device", DashboardIcons.Printer);
        var name = Label(draft.Printer, 15, true);
        body.Children.Add(name);
        var button = Button("Choose Printer", () =>
        {
            var dialog = new PrintDialog();
            if (dialog.ShowDialog() != true || dialog.PrintQueue is null)
                return;
            if (!string.Equals(draft.Printer,dialog.PrintQueue.FullName,StringComparison.OrdinalIgnoreCase)) { draft.Values["escpos_drawer_enabled"]="false";draft.Values["escpos_drawer_auto"]="false"; }
            draft = draft with { Printer = dialog.PrintQueue.FullName };
            name.Text = draft.Printer;
            DisplaySection();
        }, DashboardIcons.Printer);
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Margin = new Thickness(0, 11, 0, 0);
        body.Children.Add(button);
        page.Children.Add(Card(body, 16));
        page.Children.Add(ConfigPage(7));
        page.Children.Add(HardwareDiagnostics());
        page.Children.Add(HardwareHistory());
        return page;
    }

    private FrameworkElement UsersPage()
    {
        var page=new StackPanel(); var body=SectionBody("Users & Permissions", "Role-based local access", Key);
        if(AccessPolicy.Allows(App.Auth.Current,Permission.ManageUsers)) body.Children.Add(Button("Manage Users", () => AccountDialogs.Manage(Window.GetWindow(this),App.Auth),Key,true));
        body.Children.Add(Label("Roles and approval requirements are enforced by the Phase 2 access policy.",13));
        page.Children.Add(Card(body,16)); page.Children.Add(ConfigPage(8)); return page;
    }
    private Border BackupPage()
    {
        var body = SectionBody("Backup & Restore", "Export or restore shop settings from a JSON file", DashboardIcons.Coins);
        var actions = new WrapPanel();
        actions.Children.Add(Button("Export Settings", ExportSettings, DashboardIcons.Receipt, true));
        actions.Children.Add(Button("Restore Settings", ImportSettings, ResetIcon));
        body.Children.Add(actions);
        return Card(body, 16);
    }

    private Border LicensePage()
    {
        var body = SectionBody("License & Activation", "License information for this installation", Key);
        body.Children.Add(Label("UI Preview", 18, true, Green));
        body.Children.Add(Label("Activation service unavailable in this preview.", 14));
        return Card(body, 16);
    }

    private Border SystemPage()
    {
        var body = SectionBody("System", "Application and workstation information", Sliders);
        body.Children.Add(Preference("Version", Label("v1.0.0 (UI Preview)", 14), 1));
        body.Children.Add(Preference("Mode", Label("Local mode", 14), 1));
        body.Children.Add(Preference("Workstation", Label(Environment.MachineName, 14), 1));
        return Card(body, 16);
    }

    private static StackPanel SectionBody(string title, string caption, string glyph)
    {
        var body = new StackPanel();
        var heading = Heading(title, caption, glyph, 21, 30);
        heading.Margin = new Thickness(0, 0, 0, 17);
        body.Children.Add(heading);
        return body;
    }

    private static DockPanel Heading(string title, string caption, string glyph, int size, int iconSize)
    {
        var header = new DockPanel();
        var icon = Icon(glyph, iconSize, Green);
        icon.Margin = new Thickness(0, 0, 15, 0);
        header.Children.Add(icon);
        var labels = new StackPanel();
        labels.Children.Add(Label(title, size, true));
        labels.Children.Add(Label(caption, 14, color: Paint("#41475B")));
        header.Children.Add(labels);
        return header;
    }

    private static StackPanel Field(string label, string value, Action<string> change, bool multiline = false)
    {
        var row = new StackPanel { Margin = new Thickness(0, 0, 0, 13) };
        var caption = Label(label, 14);
        caption.Margin = new Thickness(0, 0, 0, 5);
        row.Children.Add(caption);
        var input = Input(value, change);
        input.AcceptsReturn = multiline;
        input.TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap;
        input.VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
        input.VerticalAlignment = multiline ? VerticalAlignment.Stretch : VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(input, label);
        var frame = new Border
        {
            Child = input, Height = multiline ? 103 : 36, CornerRadius = new CornerRadius(8),
            Background = Brushes.White, BorderBrush = Stroke, BorderThickness = new Thickness(1),
            Padding = multiline ? new Thickness(10, 7, 10, 7) : new Thickness(10, 0, 10, 0)
        };
        input.IsKeyboardFocusWithinChanged += (_, _) =>
            frame.BorderBrush = input.IsKeyboardFocusWithin ? Green : Stroke;
        row.Children.Add(frame);
        return row;
    }

    private static TextBox Input(string value, Action<string> change)
    {
        var field = new TextBox
        {
            Text = value, Style = null, Margin = new Thickness(0), Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center, FontSize = 15, Foreground = Ink,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0)
        };
        field.TextChanged += (_, _) => change(field.Text);
        return field;
    }

    private static ComboBox Choice(string selected, string[] values, Action<string> change)
    {
        var picker = new ComboBox
        {
            ItemsSource = values, SelectedIndex = Math.Max(0, Array.IndexOf(values, selected)),
            Template = ComboTemplate.Value, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Margin = new Thickness(0), Padding = new Thickness(0), FontSize = 14
        };
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedItem is string option)
                change(option);
        };
        return picker;
    }

    private static Grid Preference(string title, FrameworkElement input, double width)
    {
        var row = Columns(width, 2);
        row.Height = 36;
        row.Margin = new Thickness(0, 5, 0, 13);
        Place(row, Label(title, 14), 0, new Thickness(0, 0, 6, 0));
        System.Windows.Automation.AutomationProperties.SetName(input, title);
        Place(row, input is Control ? Card(input, 0, 8) : input is DockPanel ? Card(input, 0, 8) : input, 1);
        return row;
    }

    private static CheckBox Toggle(string title, bool isEnabled, Action<bool> change)
    {
        var button = new CheckBox
        {
            Content = title, IsChecked = isEnabled, Template = ToggleTemplate.Value, FontSize = 14,
            Margin = new Thickness(0, 5, 0, 10), Foreground = Ink, VerticalContentAlignment = VerticalAlignment.Center
        };
        button.Checked += (_, _) => change(true);
        button.Unchecked += (_, _) => change(false);
        return button;
    }

    private static Button Button(string title, Action action, string glyph, bool primary = false)
    {
        var button = ProductsView.ActionButton(title, action, glyph, primary);
        button.Margin = new Thickness(0, 0, 8, 0);
        if (primary)
            button.Background = new LinearGradientBrush(Color.FromRgb(37, 119, 7), Color.FromRgb(16, 80, 4), 35);
        return button;
    }

    private static Border Card(UIElement body, double padding, double radius = 12) => new()
    {
        Child = body, Background = Brushes.White, BorderBrush = Stroke, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(radius), Padding = new Thickness(padding)
    };

    private static Grid Columns(params double[] widths)
    {
        var grid = new Grid();
        foreach (var width in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        return grid;
    }

    private static void Place(Grid grid, FrameworkElement item, int column, Thickness margin = default)
    {
        Grid.SetColumn(item, column);
        item.Margin = margin;
        grid.Children.Add(item);
    }

    private static Shape Icon(string path, int size, Brush color) => new()
    {
        Data = Geometry.Parse(path), Width = size, Height = size, Stroke = color, Stretch = Stretch.Uniform,
        StrokeThickness = 2.1, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center
    };

    private static TextBlock Label(string text, double size, bool bold = false, Brush? color = null) => new()
    {
        Text = text, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        VerticalAlignment = VerticalAlignment.Center, Foreground = color ?? Ink, TextTrimming = TextTrimming.CharacterEllipsis
    };

    private static Brush Paint(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

    private static Lazy<ControlTemplate> Template(string markup) =>
        new(() => (ControlTemplate)System.Windows.Markup.XamlReader.Parse(markup));

    private static readonly Lazy<ControlTemplate> NavigationTemplate = Template("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="Surface" Background="{TemplateBinding Background}" Padding="{TemplateBinding Padding}" CornerRadius="9">
            <ContentPresenter VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Surface" Property="Background" Value="#EAF6E4"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Surface" Property="BorderBrush" Value="#398822"/>
              <Setter TargetName="Surface" Property="BorderThickness" Value="1"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    private static readonly Lazy<ControlTemplate> ToggleTemplate = Template("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="CheckBox">
          <DockPanel Background="Transparent">
            <Border x:Name="Track" Width="47" Height="23" Background="#A9ADB5" CornerRadius="12" Margin="0,0,12,0">
              <Ellipse x:Name="Thumb" Width="17" Height="17" Fill="White" HorizontalAlignment="Left" Margin="3,0"/>
            </Border>
            <ContentPresenter VerticalAlignment="Center"/>
          </DockPanel>
          <ControlTemplate.Triggers>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="Track" Property="Background" Value="#176500"/>
              <Setter TargetName="Thumb" Property="HorizontalAlignment" Value="Right"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Track" Property="BorderBrush" Value="#263238"/>
              <Setter TargetName="Track" Property="BorderThickness" Value="1"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    private static readonly Lazy<ControlTemplate> ComboTemplate = Template("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ComboBox">
          <Grid>
            <ToggleButton Focusable="False" ClickMode="Press"
              IsChecked="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}">
              <ToggleButton.Template><ControlTemplate TargetType="ToggleButton">
                <Border Background="Transparent" Padding="0,0,13,0">
                  <Path Data="M 0,0 L 4,4 L 8,0" Stroke="#202427" StrokeThickness="1.5"
                        HorizontalAlignment="Right" VerticalAlignment="Center"/>
                </Border>
              </ControlTemplate></ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter Margin="10,0,24,0" IsHitTestVisible="False" VerticalAlignment="Center"
              Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"/>
            <Popup x:Name="PART_Popup" Placement="Bottom" AllowsTransparency="True"
                   IsOpen="{TemplateBinding IsDropDownOpen}">
              <Border Background="White" BorderBrush="#DDE1E7" BorderThickness="1"
                      MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}">
                <ScrollViewer MaxHeight="230"><ItemsPresenter/></ScrollViewer>
              </Border>
            </Popup>
          </Grid>
        </ControlTemplate>
        """);
}
