using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Xpos.Infrastructure;
using Xpos.UI.Models;

namespace Xpos.UI;

public partial class App : Application
{
    private ServiceProvider? services;
    internal static BackendEnvironment Backend { get; private set; } = null!;
    internal static CustomerStore Customers => ((App)Current).services!.GetRequiredService<CustomerStore>();
    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            Backend = BackendEnvironment.Load();
            var registrations = new ServiceCollection();
            registrations.AddSingleton(Backend);
            registrations.AddSingleton<IPosStore>(_ => new SqlitePosStore(Backend.DirectoryPath, importLegacy: Backend.DemoEnabled));
            registrations.AddSingleton<CustomerStore>();
            services = registrations.BuildServiceProvider();
            LocalPosStore.Configure(services.GetRequiredService<IPosStore>(), () => Properties["OperatorName"] as string ?? "Operator");
            DispatcherUnhandledException += (_, args) => LogFailure("UI", args.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, args) => LogFailure("Runtime", args.ExceptionObject as Exception);
            base.OnStartup(e);
        }
        catch (Exception ex)
        {
            LogFailure("Startup", ex);
            MessageBox.Show("Could not initialize local POS storage. No sales can be processed. See logs in the data directory.", "XPOS startup error", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
    private static void LogFailure(string source, Exception? ex)
    {
        try
        {
            var folder = Path.Combine(Backend?.DirectoryPath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CompylX", "XPOS"), "Logs"); Directory.CreateDirectory(folder);
            // Avoid logging customer records, payment information or database payloads.
            File.AppendAllText(Path.Combine(folder, $"xpos-{DateTime.UtcNow:yyyyMMdd}.log"), $"{DateTimeOffset.UtcNow:O} {source}: {ex?.GetType().FullName} ({ex?.HResult})\n");
        }
        catch (Exception) { /* Logging must not hide the original failure. */ }
    }
    protected override void OnExit(ExitEventArgs e) { services?.Dispose(); base.OnExit(e); }
}
