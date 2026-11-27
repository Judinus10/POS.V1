using Xpos.Application.Settings;
using Xpos.UI.Models;
using System.Printing;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Xps;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private readonly WrapPanel barcodeBulk = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
    private void RefreshBarcodeToolbar()
    {
        barcodeBulk.Children.Clear();
        var selected = entries.Where(p => checkedRows.Contains(Key(p))).ToArray();
        barcodeBulk.Visibility = selected.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        barcodeBulk.Children.Add(Text($"{selected.Length} selected", 14, true, Green, new Thickness(0, 0, 12, 0)));
        barcodeBulk.Children.Add(ActionButton("Print Barcodes", () => PrintProductLabels(selected), DashboardIcons.Printer, primary: true));
        barcodeBulk.Children.Add(ActionButton("Clear Selection", () => { checkedRows.Clear(); Refresh(); }));
    }

    private bool EnsurePrintableBarcodes(ProductRecord[] selected)
    {
        LoadCatalog();
        if (!catalogAvailable) return false;
        for (var i = 0; i < selected.Length; i++)
            selected[i] = entries.FirstOrDefault(p => p.Id == selected[i].Id) ??
                throw new InvalidOperationException("A selected product is no longer available. Refresh Products and select again.");
        if (selected.Any(p => p.Barcode.Length == 0))
        {
            var missing = selected.Where(p => p.Barcode.Length == 0).ToArray();
            if (MessageBox.Show(Window.GetWindow(this), $"Generate and save internal barcodes for {missing.Length} selected products without barcodes?",
                "Missing Barcodes", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return false;
            var used = entries.SelectMany(p => new[] { p.Barcode, p.CheckoutBarcode ?? "" }).ToList();
            var replacements = missing.ToDictionary(p => p.Id, p => { var code = ProductBarcodes.Generate(used); used.Add(code); return p with { Barcode = code }; });
            if (!CommitCatalog(entries.Select(p => replacements.GetValueOrDefault(p.Id) ?? p))) return false;
            for (var i = 0; i < selected.Length; i++) selected[i] = entries.Single(p => p.Id == selected[i].Id);
        }
        return true;
    }

    private static string[] LabelPrinters() => WindowsHardware.Printers();

    internal static async System.Threading.Tasks.Task TestLabel(Xpos.Application.Settings.PosPreferences prefs)
    {
        var options = LabelDefaults(prefs, new BarcodeLabelSettings());
        if (string.IsNullOrWhiteSpace(options.Printer)) throw new InvalidOperationException("Save a default label printer first.");
        var test = new ProductRecord("XPOS TEST LABEL", "XPOS-TEST", "TEST", "Test", "Piece", 0, 0, 0, true);
        await SubmitLabels([(test,1)],options,"Test label");
    }
    private static BarcodeLabelSettings LabelDefaults(Xpos.Application.Settings.PosPreferences prefs, BarcodeLabelSettings saved) => saved with
    {
        Printer = string.IsNullOrWhiteSpace(prefs.Get("label_printer")) ? saved.Printer : prefs.Get("label_printer"),
        Width = (double)prefs.Number("label_width", (decimal)saved.Width),
        Height = (double)prefs.Number("label_height", (decimal)saved.Height)
    };
    private static async System.Threading.Tasks.Task SubmitLabels((ProductRecord Product, int Quantity)[] items, BarcodeLabelSettings options,string kind)
    {
        var job=Xpos.Application.Hardware.HardwareJobs.Begin(kind,"Label batch "+Guid.NewGuid().ToString("N"),options.Printer,items.Sum(i=>i.Quantity))!;
        try { await QueueBarcodeJob(items,options); }
        catch { try { Xpos.Application.Hardware.HardwareJobs.Finish(job.Id,false); } catch { } throw; }
        Xpos.Application.Hardware.HardwareJobs.Finish(job.Id,true);
    }

    private static System.Threading.Tasks.Task QueueBarcodeJob((ProductRecord Product, int Quantity)[] items, BarcodeLabelSettings options)
    {
        var completion = new System.Threading.Tasks.TaskCompletionSource();
        var thread = new Thread(() =>
        {
            try
            {
                using var server = new LocalPrintServer();
                using var queue = new PrintQueue(server, options.Printer);
                WindowsHardware.Check(queue);
                var ticket = queue.UserPrintTicket ?? queue.DefaultPrintTicket ?? new PrintTicket();
                ticket.CopyCount = 1;
                ticket.PageOrientation = PageOrientation.Portrait;
                var size = new Size((options.Landscape ? options.Height : options.Width) * Mm, (options.Landscape ? options.Width : options.Height) * Mm);
                ticket.PageMediaSize = new PageMediaSize(size.Width, size.Height);
                var validated = queue.MergeAndValidatePrintTicket(queue.DefaultPrintTicket, ticket).ValidatedPrintTicket;
                var media = validated.PageMediaSize;
                if (media?.Width is not double w || media.Height is not double h || Math.Abs(w - size.Width) > 2 || Math.Abs(h - size.Height) > 2)
                    throw new InvalidOperationException("The printer driver rejected this label size. Configure matching label media in Windows printer preferences.");
                var area = queue.GetPrintCapabilities(validated).PageImageableArea;
                if (area != null && (area.OriginWidth > 2 * Mm || area.OriginHeight > 2 * Mm ||
                    area.OriginWidth + area.ExtentWidth < size.Width - 2 * Mm || area.OriginHeight + area.ExtentHeight < size.Height - 2 * Mm))
                    throw new InvalidOperationException("Printer margins would clip this label. Choose compatible media and margins in the printer driver.");
                XpsDocumentWriter writer = PrintQueue.CreateXpsDocumentWriter(queue);
                writer.Write(new BarcodePaginator(items, options), validated);
                completion.SetResult();
            }
            catch (Exception error) { completion.SetException(error); }
        }) { IsBackground = true, Name = "XPOS barcode label printing" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return completion.Task;
    }
}
