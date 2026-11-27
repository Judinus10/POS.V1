using System.ComponentModel;
using System.Printing;
using System.Runtime.InteropServices;
using Xpos.Application.Hardware;
using Xpos.Application.Settings;

namespace Xpos.UI.Views;

internal static class WindowsHardware
{
    internal static string[] Printers()
    {
        using var server = new LocalPrintServer();
        using var queues = server.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections });
        return queues.Select(q => q.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();
    }
    internal static void Check(PrintQueue queue)
    {
        queue.Refresh();
        if (queue.IsOffline || queue.IsNotAvailable || queue.IsInError || queue.IsPaperOut || queue.IsPaperJammed || queue.IsPaused || queue.IsDoorOpened)
            throw new InvalidOperationException("Windows reports a printer fault or paused queue. Check printer and Windows queue.");
    }
    internal static string Status(string printer)
    {
        using var server = new LocalPrintServer();
        using var queue = string.IsNullOrWhiteSpace(printer) || printer == "System default" ? LocalPrintServer.GetDefaultPrintQueue() : server.GetPrintQueue(printer);
        Check(queue);
        return $"{queue.FullName}: Windows queue available; {queue.NumberOfJobs} queued job(s). Physical connection/output not verified.";
    }
    internal static HardwareJob? Submit(string kind, string reference, string printer, int copies, Action send)
    {
        var job = HardwareJobs.Begin(kind, reference, printer, copies);
        if (job == null) return null;
        try { send(); }
        catch { try { HardwareJobs.Finish(job.Id, false); } catch { /* interrupted state remains visible */ } throw; }
        // If recording success fails, the persisted Submitting state remains uncertain. Never replay.
        HardwareJobs.Finish(job.Id, true);
        return job;
    }
    internal static HardwareJob? PulseDrawer(PosPreferences p, string kind, string reference)
    {
        if (!p.Enabled("escpos_drawer_enabled") || p.Get("drawer_connection", "Printer port") != "Printer port" || string.IsNullOrWhiteSpace(p.Printer) || p.Printer == "System default")
            throw new InvalidOperationException("Select an explicitly compatible ESC/POS receipt printer and enable printer-port drawer integration first.");
        using var server = new LocalPrintServer();
        using var queue = server.GetPrintQueue(p.Printer);
        Check(queue);
        return Submit(kind, reference, queue.FullName, 1, () => RawDrawerPulse(queue.FullName));
    }
    // Standard ESC/POS ESC p, connector pin 2, 50 ms on / 50 ms off.
    // Only for models whose documentation explicitly supports this pulse and raw Windows jobs.
    private static void RawDrawerPulse(string name)
    {
        if (!OpenPrinter(name, out var handle, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var info = new DocInfo { Name = "XPOS drawer pulse", DataType = "RAW" };
            if (StartDocPrinter(handle, 1, ref info) == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                if (!StartPagePrinter(handle)) throw new Win32Exception(Marshal.GetLastWin32Error());
                byte[] pulse = [0x1b, 0x70, 0x00, 25, 25];
                if (!WritePrinter(handle, pulse, pulse.Length, out var written) || written != pulse.Length) throw new InvalidOperationException("Windows did not accept the complete drawer command.");
                if (!EndPagePrinter(handle)) throw new Win32Exception(Marshal.GetLastWin32Error());
                if (!EndDocPrinter(handle)) throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            catch { AbortPrinter(handle); throw; }
        }
        finally { ClosePrinter(handle); }
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct DocInfo { public string Name; public string? OutputFile; public string DataType; }
    [DllImport("winspool.drv", EntryPoint="OpenPrinterW", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)] private static extern bool OpenPrinter(string name, out IntPtr handle, IntPtr defaults);
    [DllImport("winspool.drv", EntryPoint="StartDocPrinterW", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)] private static extern int StartDocPrinter(IntPtr handle, int level, ref DocInfo info);
    [DllImport("winspool.drv", SetLastError=true)] private static extern bool StartPagePrinter(IntPtr handle);
    [DllImport("winspool.drv", SetLastError=true)] private static extern bool WritePrinter(IntPtr handle, byte[] data, int count, out int written);
    [DllImport("winspool.drv", SetLastError=true)] private static extern bool EndPagePrinter(IntPtr handle);
    [DllImport("winspool.drv", SetLastError=true)] private static extern bool EndDocPrinter(IntPtr handle);
    [DllImport("winspool.drv", SetLastError=true)] private static extern bool AbortPrinter(IntPtr handle);
    [DllImport("winspool.drv", SetLastError=true)] private static extern bool ClosePrinter(IntPtr handle);
}
