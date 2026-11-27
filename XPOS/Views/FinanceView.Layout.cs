using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ShapePath = System.Windows.Shapes.Path;

namespace Xpos.UI.Views;

public sealed partial class FinanceView
{
    private static readonly Brush Green = Paint("#146500"), Ink = Paint("#15181C"), Red = Paint("#B31C1B");
    private static readonly Brush PaleGreen = Paint("#ECF9E4"), PaleRed = Paint("#FDEBEC");
    private static readonly Brush Neutral = Paint("#F2F4F6"), BorderColor = Paint("#E1E5EA");
    private static readonly double[] TableWidths = [58, 164, 134, 222, 130];
    private const string Plus = "M 12,3 V 21 M 3,12 H 21";
    private const string Minus = "M 3,12 H 21";
    private const string Tick = "M 3,12 L 9,18 L 22,4";
    private const string Transfer = "M 2,7 H 22 M 7,2 L 2,7 L 7,12 M 2,17 H 22 M 17,12 L 22,17 L 17,22";
    private const string Up = "M 2,21 L 9,13 L 13,16 L 22,5 M 16,5 H 22 V 11";
    private const string Clock = "M 22,12 A 10,10 0 1 1 2,12 A 10,10 0 1 1 22,12 M 12,5 V 12 L 17,15";
    private const string CalendarGlyph = "M 3,5 H 21 V 22 H 3 Z M 3,10 H 21 M 8,2 V 7 M 16,2 V 7 M 7,14 H 9 M 12,14 H 14 M 17,14 H 19";
    private const string Wallet = "M 2,7 L 17,2 L 20,7 M 2,7 H 21 V 22 H 2 Z M 21,12 H 15 V 17 H 21";
    private const string Info = "M 22,12 A 10,10 0 1 1 2,12 A 10,10 0 1 1 22,12 M 12,11 V 17 M 12,7 V 8";
    private const string ClipboardGlyph = "M 8,4 H 4 V 22 H 20 V 4 H 16 M 8,2 H 16 V 7 H 8 Z M 8,11 H 16 M 8,15 H 16";
    private const string CirclePlus = "M 22,12 A 10,10 0 1 1 2,12 A 10,10 0 1 1 22,12 M 7,12 H 17 M 12,7 V 17";
    private const string FilterGlyph = "M 3,7 H 21 M 3,17 H 21 M 8,4 L 5,10 M 18,14 L 15,20";

    private UIElement Build()
    {
        var root = new DockPanel { Margin = new Thickness(0, 0, 0, 17) };
        var heading = new DockPanel { MinHeight = 60, Margin = new Thickness(1, 0, 1, 12) };
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var dateButton = BuildDateField();
        actions.Children.Add(dateButton);
        foreach (var (name, shortcut, glyph) in new[]
                 { (Expense, "F7", DashboardIcons.Tag), (CashIn, "F8", Plus), (CashOut, "F9", Minus) })
        {
            var button = FinanceButton($"{name} ({shortcut})", () => AddMovement(name), glyph);
            button.Width = name == Expense ? 146 : name == CashIn ? 139 : 148;
            button.Height = 41;
            button.Margin = new Thickness(13, 0, 0, 0);
            actions.Children.Add(button);
            movementActions.Add(button);
        }
        DockPanel.SetDock(actions, Dock.Right);
        heading.Children.Add(actions);
        heading.Children.Add(Heading("Finance", DashboardIcons.Coins, 31, "Manage cash drawer, expenses, and daily closing"));

        cards.Margin = new Thickness(0, 6, 0, 19);
        DockPanel.SetDock(cards, Dock.Top);
        root.Children.Add(cards);

        var columns = Columns(1.29, 1);
        columns.MaxHeight = 514;
        columns.VerticalAlignment = VerticalAlignment.Top;
        root.Children.Add(columns);
        var left = new DockPanel();
        var leftTop = new StackPanel();
        leftTop.Children.Add(Heading("Cash Transactions", ClipboardGlyph, 20));
        filters.Margin = new Thickness(0, 15, 0, 18);
        leftTop.Children.Add(filters);
        DockPanel.SetDock(leftTop, Dock.Top);
        left.Children.Add(leftTop);
        var table = new DockPanel();
        var labels = Columns(TableWidths);
        var headings = new[] { "#", "Date & Time", "Type", "Description", "Amount (LKR)" };
        for (var index = 0; index < headings.Length; index++)
        {
            var label = Text(headings[index], 12, true);
            if (index == headings.Length - 1)
                label.TextAlignment = TextAlignment.Right;
            Place(labels, label, index, new Thickness(9, 10, 9, 10));
        }
        var tableHeading = new Border { Child = labels, Background = Neutral, CornerRadius = new CornerRadius(7) };
        DockPanel.SetDock(tableHeading, Dock.Top);
        table.Children.Add(tableHeading);
        table.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        left.Children.Add(table);
        Place(columns, Frame(left, 12), 0, new Thickness(0, 0, 14, 0));

        var right = new Grid();
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var drawer = new StackPanel();
        drawer.Children.Add(Heading("Cash Drawer Summary", DashboardIcons.Cash, 20));
        summary.Margin = new Thickness(0, 11, 0, 10);
        drawer.Children.Add(summary);
        var count = Columns(1.17, 1);
        Place(count, Text("Counted Cash *", 14, true), 0, new Thickness(10, 0, 0, 0));
        counted.Height = 35;
        counted.Margin = new Thickness(0);
        counted.Template = CountInputTemplate.Value;
        counted.Background = Brushes.White;
        counted.BorderBrush = BorderColor;
        counted.BorderThickness = new Thickness(1);
        counted.Padding = new Thickness(8, 0, 8, 0);
        counted.VerticalContentAlignment = VerticalAlignment.Center;
        counted.TextAlignment = TextAlignment.Right;
        counted.FontWeight = FontWeights.Bold;
        System.Windows.Automation.AutomationProperties.SetName(counted, "Counted cash");
        Place(count, counted, 1, new Thickness(0, 0, 10, 0));
        drawer.Children.Add(count);
        differenceRow.CornerRadius = new CornerRadius(8);
        differenceRow.Margin = new Thickness(0, 9, 0, 0);
        differenceRow.Padding = new Thickness(10, 9, 10, 9);
        differenceRow.Child = AmountLine("Difference", difference, true);
        drawer.Children.Add(differenceRow);
        var drawerCard = Frame(drawer, 12);
        Grid.SetRow(drawerCard, 0);
        right.Children.Add(drawerCard);

        var closing = new StackPanel();
        var closeHeader = new DockPanel();
        closeButton.Height = 43;
        closeButton.MinWidth = 194;
        closeButton.Padding = new Thickness(18, 0, 18, 0);
        DockPanel.SetDock(closeButton, Dock.Right);
        closeHeader.Children.Add(closeButton);
        var closeHeading = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var clock = Icon(Clock, 23, Green);
        clock.Margin = new Thickness(6, 0, 10, 0);
        closeHeading.Children.Add(clock);
        closeHeading.Children.Add(closingTitle);
        closeHeader.Children.Add(closeHeading);
        closing.Children.Add(closeHeader);
        var reconciliation=FinanceButton("Daily Reconciliation", ShowReconciliation, ClipboardGlyph);
        reconciliation.Margin=new Thickness(0,8,0,0);
        closing.Children.Add(reconciliation);
        closing.Children.Add(new Border
        {
            BorderBrush = BorderColor, BorderThickness = new Thickness(0, 0, 0, 1),
            Margin = new Thickness(0, 9, 0, 0), Opacity = .55
        });
        var guidance = new DockPanel();
        var infoIcon = Icon(Info, 18, Paint("#184CCE"));
        infoIcon.Margin = new Thickness(0, 0, 11, 0);
        guidance.Children.Add(infoIcon);
        var directions = Text("Expected Cash = Opening + Cash Sales + Cash In − Cash Out − Refunds − Expenses\nDifference = Counted Cash − Expected Cash", 13);
        directions.TextWrapping = TextWrapping.Wrap;
        guidance.Children.Add(directions);
        closing.Children.Add(new Border
        {
            Child = guidance, Background = Paint("#E8F0FE"), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 9, 0, 0)
        });
        var footer = Frame(closing, 12);
        footer.MinHeight = 150;
        Grid.SetRow(footer, 1);
        right.Children.Add(footer);
        Place(columns, new ScrollViewer { Content = right, VerticalContentAlignment = VerticalAlignment.Stretch, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 1);
        return root;
    }

    private Grid BuildDateField()
    {
        var field = new Grid { Width = 178, Height = 41 };
        var caption = dateCaption = Text(date.ToString("dd MMM yyyy", CultureInfo.InvariantCulture), 14, true);
        var calendar = dateCalendar = new System.Windows.Controls.Calendar { SelectedDate = date, DisplayDate = date };
        var control = FinanceButton("", () => { }, CalendarGlyph);
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Icon(CalendarGlyph, 18, Green);
        icon.Margin = new Thickness(0, 0, 9, 0);
        caption.Margin = new Thickness(0, 0, 12, 0);
        content.Children.Add(icon);
        content.Children.Add(caption);
        content.Children.Add(Icon("M 3,8 L 12,17 L 21,8", 11, Ink));
        control.Content = content;
        System.Windows.Automation.AutomationProperties.SetName(control, "Transaction date");
        var popup = new Popup { Child = calendar, PlacementTarget = control, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
        control.Click += (_, _) => popup.IsOpen = !popup.IsOpen;
        popup.Opened += (_, _) => calendar.Focus();
        calendar.SelectedDatesChanged += (_, _) =>
        {
            if (updatingDate || calendar.SelectedDate is not DateTime value)
                return;
            caption.Text = value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
            ChooseDate(value);
            popup.IsOpen = false;
            control.Focus();
        };
        field.Children.Add(control);
        field.Children.Add(popup);
        return field;
    }

    private void RenderCards(Drawer totals)
    {
        cards.Children.Clear();
        var metrics = new[]
        {
            ("Opening Cash", totals.Opening, Wallet, "#EFF9E8", "#146500"),
            ("Cash Sales", totals.Sales, DashboardIcons.Cart, "#EAF2FD", "#184CCE"),
            ("Cash In", totals.In, Transfer, "#FCF6E3", "#A96300"),
            ("Cash Paid Out", totals.Out, Up, "#FDEDEF", "#A91D24")
        };
        for (var index = 0; index < metrics.Length; index++)
        {
            var (title, amount, glyph, background, accent) = metrics[index];
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(Text(title, 14));
            stack.Children.Add(Text(!preview&&SelectedSession==null&&index==0?"Not recorded":Money(amount), 21, true));
            var card = new DockPanel();
            var tint = Paint(accent);
            tint.Opacity = .06;
            var badge = new Border
            {
                Child = Icon(glyph, 29, Paint(accent)), Background = tint, Width = 48, Height = 48,
                VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(24),
                Margin = new Thickness(0, 0, 11, 0)
            };
            card.Children.Add(badge);
            card.Children.Add(stack);
            var surface = Frame(card, 11);
            surface.MinHeight = 77;
            surface.CornerRadius = new CornerRadius(13);
            surface.Background = Paint(background);
            surface.BorderThickness = new Thickness(0);
            Place(cards, surface, index, new Thickness(0, 0, index == metrics.Length - 1 ? 0 : 14, 0));
        }
    }

    private void RenderTransactions()
    {
        filters.Children.Clear();
        var options = new[]
        {
            ("All", "All", FilterGlyph), ("Sales", Sale, DashboardIcons.Cart),
            ("Expenses", Expense, DashboardIcons.Tag), ("Cash In", CashIn, Plus), ("Cash Out", CashOut, Minus)
        };
        for (var index = 0; index < options.Length; index++)
        {
            var (label, key, glyph) = options[index];
            var button = FinanceButton(label, () =>
            {
                filter = key;
                RenderTransactions();
                if (filters.Children.OfType<Button>().FirstOrDefault(item => Equals(item.Tag, key)) is Button selected)
                    selected.Focus();
            }, glyph, filter == key);
            button.Tag = key;
            button.Height = 36;
            button.Padding = new Thickness(3, 0, 3, 0);
            Place(filters, button, index, new Thickness(0, 0, index == options.Length - 1 ? 0 : 7, 0));
        }

        rows.Children.Clear();
        var day = LedgerEntries().Where(item => SelectedSession!=null || item.At.Date == date).OrderBy(item => item.At).ToArray();
        var visible = 0;
        for (var index = 0; index < day.Length; index++)
        {
            var item = day[index];
            if (filter != "All" && item.Type != filter)
                continue;
            visible++;
            var row = Columns(TableWidths);
            row.MinHeight = 37;
            var margin = new Thickness(8, 3, 8, 3);
            Place(row, Text((index + 1).ToString(), 13), 0, margin);
            Place(row, Text(item.At.ToString("dd MMM, hh:mm tt", CultureInfo.InvariantCulture), 13), 1, margin);
            var type = new DockPanel();
            var glyph = item.Type switch { Sale => DashboardIcons.Cart, Expense => DashboardIcons.Tag, CashIn => CirclePlus, _ => Minus };
            var typeIcon = Icon(glyph, 17, item.Amount < 0 ? Red : Green);
            typeIcon.Margin = new Thickness(0, 0, 8, 0);
            type.Children.Add(typeIcon);
            type.Children.Add(Text(item.Type, 13));
            Place(row, type, 2, margin);
            var description = Text(item.Description, 13);
            description.ToolTip = item.Description;
            Place(row, description, 3, margin);
            var amount = Text((item.Amount < 0 ? "-" : "+") + Number(Math.Abs(item.Amount)), 14, true, item.Amount < 0 ? Red : Green);
            amount.TextAlignment = TextAlignment.Right;
            Place(row, amount, 4, margin);
            rows.Children.Add(new Border { Child = row, BorderBrush = BorderColor, BorderThickness = new Thickness(0, 0, 0, 1) });
        }
        if (visible == 0)
        {
            var empty = Text("No transactions for this date and filter", 14);
            empty.Margin = new Thickness(9, 12, 9, 12);
            rows.Children.Add(empty);
        }
    }

    private void RenderSummary(Drawer totals)
    {
        summary.Children.Clear();
        AddSummary("Opening Cash", SelectedSession!=null||preview&&date==PreviewDay?Money(totals.Opening):"Not recorded");
        AddSummary("Cash Sales", Money(totals.Sales));
        AddSummary("Cash In (Added)", SignedMoney(totals.In), Green);
        AddSummary("Cash Paid Out (incl. refunds)", SignedMoney(-totals.Out), Red);
        AddSummary(SelectedSession!=null||preview&&date==PreviewDay?"Expected Cash":"Net cash (excludes opening)", Money(totals.Expected), Green, true);
    }

    private void AddSummary(string title, string amount, Brush? color = null, bool highlighted = false)
    {
        var value = Text(amount, highlighted ? 22 : 15, highlighted || color is not null, color);
        summary.Children.Add(new Border
        {
            Child = AmountLine(title, value, highlighted), Padding = new Thickness(10, highlighted ? 8 : 6, 10, highlighted ? 8 : 6),
            Background = highlighted ? PaleGreen : Brushes.Transparent, CornerRadius = new CornerRadius(highlighted ? 8 : 0),
            BorderBrush = BorderColor, BorderThickness = highlighted ? new Thickness(0) : new Thickness(0, 0, 0, 1)
        });
    }

    private static DockPanel AmountLine(string title, TextBlock amount, bool bold)
    {
        var line = new DockPanel();
        DockPanel.SetDock(amount, Dock.Right);
        line.Children.Add(amount);
        line.Children.Add(Text(title, bold ? 16 : 14, bold));
        return line;
    }

    private static Button FinanceButton(string label, Action action, string glyph, bool primary = false)
    {
        var button = ProductsView.ActionButton(label, action, glyph, primary);
        button.Margin = new Thickness(0);
        if (primary)
            button.Background = new LinearGradientBrush(Color.FromRgb(37, 118, 8), Color.FromRgb(16, 80, 3), 35);
        return button;
    }

    private static DockPanel Heading(string title, string glyph, int size, string? subtitle = null)
    {
        var line = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var icon = Icon(glyph, subtitle is null ? 25 : 40, Green);
        icon.Margin = new Thickness(1, 0, 12, 0);
        line.Children.Add(icon);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(Text(title, size, true));
        if (subtitle is not null)
            stack.Children.Add(Text(subtitle, 14));
        line.Children.Add(stack);
        return line;
    }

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

    private static Border Frame(UIElement child, double padding) => new()
    {
        Child = child, Padding = new Thickness(padding), CornerRadius = new CornerRadius(11),
        BorderBrush = BorderColor, BorderThickness = new Thickness(1), Background = Brushes.White
    };

    private static ShapePath Icon(string glyph, int size, Brush stroke) => new()
    {
        Data = Geometry.Parse(glyph), Stroke = stroke, Width = size, Height = size, Stretch = Stretch.Uniform,
        StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center
    };

    private static TextBlock Text(string value, double size, bool bold = false, Brush? color = null) => new()
    {
        Text = value, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        Foreground = color ?? Ink, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
    };

    private static readonly Lazy<ControlTemplate> CountInputTemplate = new(() =>
        (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="TextBox">
          <Border x:Name="Surface" CornerRadius="7" Background="{TemplateBinding Background}"
                  BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"
                  Padding="{TemplateBinding Padding}">
            <ScrollViewer x:Name="PART_ContentHost" Focusable="False" VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Surface" Property="BorderBrush" Value="#357C1B"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """));

    private static Brush Paint(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
}
