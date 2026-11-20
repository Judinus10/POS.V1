using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Win32;
using Xpos.UI.Controls;
using Xpos.UI.Models;

namespace Xpos.UI.Views;

public sealed partial class ReportsView : UserControl
{
    private record Payment(string Name, int Count, decimal Net, decimal Discount, decimal Refund, string Color)
    {
        public bool FinalSaleBasis {get;init;}
        public decimal Gross => Net + Refund + (FinalSaleBasis ? 0 : Discount);
    }
    private static readonly Payment[] PreviewPayments =
    [
        new("Cash", 18, 10485, 150, 0, "#165E08"),
        new("Card", 19, 13275, 200, 560, "#70C907"),
        new("Other", 1, 560, 0, 0, "#C4F4A7")
    ];
    private static readonly DateTime SampleDay = new(2026, 11, 15);
    private static readonly string[] ReportNames = ["Sales Summary", "Top Selling Items", "Category Sales", "Daily Sales", "Cashier Sales"];
    private const string ExportIcon = "M 3,16 V 22 H 21 V 16 M 12,2 V 17 M 6,11 L 12,17 L 18,11";
    private const string ReturnIcon = "M 3,4 V 10 H 9 M 3,10 A 9,9 0 1 1 4,17";
    private const string TrendIcon = "M 2,21 H 22 M 3,17 L 8,12 L 12,15 L 21,4 M 16,4 H 21 V 9";
    private const string PersonIcon = "M 16,7 A 4,4 0 1 1 8,7 A 4,4 0 1 1 16,7 M 4,21 V 18 A 8,5 0 0 1 20,18 V 21 Z";
    private static readonly Brush Green = Paint("#176400");
    private static readonly Brush PaleGreen = Paint("#EDF9E4");
    private DateTime start = SampleDay;
    private DateTime end = SampleDay;
    private readonly ComboBox reportType = new() { ItemsSource = ReportNames, SelectedIndex = 0 };
    private readonly ComboBox payment = new() { ItemsSource = new[] { "All Payment Methods", "Cash", "Card", "Other" }, SelectedIndex = 0 };
    private readonly Grid cards = Columns(1.05, 1, .96, 1.06, .77);
    private readonly Border trend = Panel();
    private readonly Border donut = Panel();
    private readonly Grid tabs = Columns(1, 1, 1, 1, 1);
    private readonly ContentControl result = new();
    private Payment[] report = PreviewPayments;
    private int selectedReport;
    private string[][] exportRows = [];

    public ReportsView()
    {
        Content = new ScrollViewer { Content = Build(), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Loaded += (_, _) => { LoadCompletedReport(); Refresh(); };
        Refresh();
    }

    private StackPanel Build()
    {
        var page = new StackPanel { Margin = new Thickness(0, 0, 3, 8) };
        var header = new DockPanel { Margin = new Thickness(2, 0, 0, 12), MinHeight = 60 };
        var headerBand = new Border
        {
            Child = header, BorderBrush = LineBrush, BorderThickness = new Thickness(0, 0, 0, 1),
            Margin = new Thickness(0, 0, 0, 12)
        };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(ProductsView.ActionButton("Export (CSV)", Export, ExportIcon));
        actions.Children.Add(ProductsView.ActionButton("Print (PDF)", Print, DashboardIcons.Printer));
        foreach (Button button in actions.Children)
        {
            button.Height = 41;
            button.Padding = new Thickness(16, 0, 16, 0);
            button.Margin = new Thickness(10, 0, 0, 0);
        }
        DockPanel.SetDock(actions, Dock.Right);
        header.Children.Add(actions);
        var heading = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var reportIcon = Icon(DashboardIcons.Report, 35, Green);
        reportIcon.Margin = new Thickness(0, 0, 18, 0);
        heading.Children.Add(reportIcon);
        var title = new StackPanel();
        title.Children.Add(Text("Reports", 29, true));
        title.Children.Add(Text("Analyze sales, payments and shop performance", 14));
        heading.Children.Add(title);
        header.Children.Add(heading);
        page.Children.Add(headerBand);

        var filters = Columns(2.35, 3.04, 1.69, 1.58);
        filters.Height = 43;
        filters.Margin = new Thickness(0, 0, 0, 18);
        var typeField = new DockPanel { Margin = new Thickness(2, 0, 0, 0) };
        var typeLabel = Text("Report Type", 13, true);
        typeLabel.Margin = new Thickness(0, 0, 10, 0);
        typeField.Children.Add(typeLabel);
        TuneFilter(reportType, "Report Type");
        typeField.Children.Add(Panel(reportType, 0));
        Place(filters, typeField, 0, new Thickness(2, 0, 17, 0));
        var range = Columns(1, .29, 1);
        Place(range, DateField("From date", start, value => start = value), 0);
        var to = Text("to", 13, true);
        to.TextAlignment = TextAlignment.Center;
        Place(range, new Border
        {
            Child = to, BorderBrush = LineBrush, BorderThickness = new Thickness(1, 0, 1, 0),
            VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(2, 2, 2, 2)
        }, 1);
        Place(range, DateField("To date", end, value => end = value), 2);
        Place(filters, Panel(range, 0), 1, new Thickness(0, 0, 17, 0));
        TuneFilter(payment, "Payment Method");
        Place(filters, Panel(payment, 0), 2, new Thickness(0, 0, 17, 0));
        var generate = ProductsView.ActionButton("Generate Report", Generate, DashboardIcons.Search, true);
        generate.Background = PrimaryGradient();
        generate.Margin = new Thickness(0);
        Place(filters, generate, 3);
        page.Children.Add(filters);

        cards.Margin = new Thickness(0, 0, 0, 16);
        page.Children.Add(cards);
        var charts = Columns(1.22, 1);
        charts.Margin = new Thickness(0, 0, 0, 20);
        charts.MinHeight = 229;
        Place(charts, trend, 0, new Thickness(0, 0, 14, 0));
        Place(charts, donut, 1);
        page.Children.Add(charts);
        page.Children.Add(tabs);
        page.Children.Add(result);
        return page;
    }

    private void Generate()
    {
        if (end < start)
        {
            Ui.Notice("Choose a valid start and end date.");
            return;
        }
        if (LoadCompletedReport()) { selectedReport = Math.Max(0, reportType.SelectedIndex); Refresh(); return; }
        report = start.Date <= SampleDay && end.Date >= SampleDay
            ? PreviewPayments.Where(row => payment.SelectedIndex <= 0 || row.Name == payment.SelectedItem as string).ToArray()
            : [];
        selectedReport = Math.Max(0, reportType.SelectedIndex);
        Refresh();
    }

    private void Refresh()
    {
        
        var net = report.Sum(row => row.Net);
        cards.Children.Clear();
        var metrics = new[]
        {
            ("Gross Sales", Money(report.Sum(row => row.Gross)), DashboardIcons.Cart, "#EFF9E8", "#176500"),
            ("Discounts", Money(report.Sum(row => row.Discount)), DashboardIcons.Tag, "#ECF3FC", "#1249D5"),
            ("Refunds", Money(report.Sum(row => row.Refund)), ReturnIcon, "#F5EEFC", "#6D2DB8"),
            ("Net Sales", Money(net), DashboardIcons.Receipt, "#FCF6E6", "#BA7100"),
            ("Transactions", report.Sum(row => row.Count).ToString(), DashboardIcons.Coins, "#EFF9E8", "#176500")
        };
        for (var i = 0; i < metrics.Length; i++)
        {
            var (title, value, glyph, background, accent) = metrics[i];
            Place(cards, Metric(title, value, glyph, background, accent), i, new Thickness(0, 0, i == metrics.Length - 1 ? 0 : 14, 0));
        }
        trend.Child = BuildTrend(net);
        donut.Child = BuildPaymentChart(net);
        RenderTabs();
    }

    private void RenderTabs()
    {
        tabs.Children.Clear();
        var glyphs = new[] { DashboardIcons.Cart, DashboardIcons.Box, DashboardIcons.Tag, DashboardIcons.Report, PersonIcon };
        for (var i = 0; i < ReportNames.Length; i++)
        {
            var index = i;
            var tab = ProductsView.ActionButton(ReportNames[i], () =>
            {
                selectedReport = index;
                reportType.SelectedIndex = index;
                RenderTabs();
            }, glyphs[i], selectedReport == i);
            tab.Height = 39;
            if (selectedReport == i)
                tab.Background = PrimaryGradient();
            Place(tabs, tab, i, new Thickness(0, 0, i == ReportNames.Length - 1 ? 0 : 4, 9));
        }
        result.Content = selectedReport == 0 ? BuildSummary() : BuildBreakdown();
    }

    private UIElement BuildSummary()
    {
        var gross = report.Sum(row => row.Gross);
        var discount = report.Sum(row => row.Discount);
        var refund = report.Sum(row => row.Refund);
        var net = report.Sum(row => row.Net);
        var list = new StackPanel();
        list.Children.Add(TableRow([1, 1], ["Description", "Amount (LKR)"], header: true));
        list.Children.Add(TableRow([1, 1], ["Gross Sales", Number(gross)]));
        list.Children.Add(TableRow([1, 1], [actualReport?"Discounts (already included)":"Total Discounts", $"{(actualReport?"":"- ")}{Number(discount)}"], debit: true));
        list.Children.Add(TableRow([1, 1], ["Total Refunds", $"- {Number(refund)}"], debit: true));
        list.Children.Add(TableRow([1, 1], ["Net Sales", Money(net)], highlight: true));

        var byPayment = new StackPanel();
        var breakdownTitle = Text("Payment Method Breakdown", 16, true);
        breakdownTitle.Margin = new Thickness(12, 0, 0, 4);
        byPayment.Children.Add(breakdownTitle);
        string[] headings = ["Payment Method", "Transactions", "Amount (LKR)", "Percentage"];
        double[] widths = [1.1, 1, 1.12, .9];
        byPayment.Children.Add(TableRow(widths, headings, header: true));
        var rows = report.Select(row => new[] { row.Name, row.Count.ToString(), Number(row.Net), Share(row.Net, net) }).ToArray();
        foreach (var row in rows)
        {
            var icon = row[0] switch
            {
                "Cash" => DashboardIcons.Cash,
                "Card" => "M 2,5 H 22 V 20 H 2 Z M 2,10 H 22 M 5,16 H 10",
                _ => "M 3,12 H 5 M 11,12 H 13 M 19,12 H 21"
            };
            byPayment.Children.Add(TableRow(widths, row, firstIcon: icon));
        }
        byPayment.Children.Add(TableRow(widths, ["Total", report.Sum(row => row.Count).ToString(), Money(net), net == 0 ? "0%" : "100%"], highlight: true));
        exportRows =
        [
            ["Description", "Amount (LKR)"], ["Gross Sales", CsvNumber(gross)], ["Total Discounts", CsvNumber(discount)],
            ["Total Refunds", CsvNumber(refund)], ["Net Sales", CsvNumber(net)], [],
            headings, .. report.Select(row => new[] { row.Name, row.Count.ToString(), CsvNumber(row.Net), Share(row.Net, net) })
        ];
        var grid = Columns(1, 1.38);
        grid.MinHeight = 200;
        Place(grid, Panel(list), 0, new Thickness(0, 0, 10, 0));
        Place(grid, Panel(byPayment), 1);
        return grid;
    }

    private UIElement BuildBreakdown()
    {
        var content = new StackPanel();
        content.Children.Add(Text(ReportNames[selectedReport], 17, true));
        var net = report.Sum(row => row.Net);
        var count = report.Sum(row => row.Count);
        string[] headers = selectedReport switch
        {
            1 => ["Product", "Units", "Net Sales (LKR)"],
            2 => ["Category", "Share", "Net Sales (LKR)"],
            3 => ["Date", "Transactions", "Net Sales (LKR)"],
            _ => ["Cashier", "Transactions", "Net Sales (LKR)"]
        };
        string[][] rows = actualReport ? ActualBreakdown(net) : report.Length == 0 ? [] : selectedReport switch
        {
            1 when report.Length == PreviewPayments.Length =>
                [["Milk Powder 400 g", "8", "10,000.00"], ["Cooking Oil 1 L", "7", "8,260.00"], ["Bread (Loaf)", "12", "2,640.00"]],
            2 when report.Length == PreviewPayments.Length =>
                [["Grocery", Share(14320, net), "14,320.00"], ["Dairy", Share(10000, net), "10,000.00"]],
            3 => [[SampleDay.ToString("dd MMM yyyy"), count.ToString(), Number(net)]],
            4 => [["Operator", count.ToString(), Number(net)]],
            _ => []
        };
        content.Children.Add(TableRow([1.6, 1, 1.2], headers, header: true));
        foreach (var row in rows)
            content.Children.Add(TableRow([1.6, 1, 1.2], row));
        if (rows.Length == 0)
            content.Children.Add(Text(actualReport ? "No completed sales for this filter" : "No preview data for this filter", 14));
        exportRows = [headers, .. rows];
        return Panel(content);
    }

    private void Export()
    {
        var dialog = new SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = "xpos-report.csv", AddExtension = true };
        if (dialog.ShowDialog() != true)
            return;
        try
        {
            File.WriteAllLines(dialog.FileName, exportRows.Select(row =>
                string.Join(",", row.Select(CustomerRules.CsvCell))));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Ui.Notice($"Could not export the report. {error.Message}");
        }
    }

    private void Print()
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
            return;
        var document = new FlowDocument { FontSize = 12, PagePadding = new Thickness(24) };
        document.Blocks.Add(new Paragraph(new Run($"XPOS Grocery • {ReportNames[selectedReport]}")));
        foreach (var row in exportRows)
            document.Blocks.Add(new Paragraph(new Run(string.Join("    |    ", row))));
        document.PageWidth = document.ColumnWidth = dialog.PrintableAreaWidth;
        document.PageHeight = dialog.PrintableAreaHeight;
        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, "XPOS Report");
    }

    private static string Money(decimal value) => $"LKR {Number(value)}";
    private static string Number(decimal value) => value.ToString("N2", CultureInfo.InvariantCulture);
    private static string CsvNumber(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
    private static string Share(decimal part, decimal total) => total == 0 ? "0.0%" : (part / total).ToString("0.0%", CultureInfo.InvariantCulture);
}
