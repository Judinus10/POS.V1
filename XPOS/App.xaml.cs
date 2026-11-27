using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Xpos.Infrastructure;
using Xpos.Infrastructure.Security;
using Xpos.Infrastructure.Recovery;
using System.Windows.Threading;
using Xpos.Application.Security;
using Xpos.UI.Models;
using Xpos.Application.Settings;

namespace Xpos.UI;

public partial class App : Application
{
    private ServiceProvider? services;
    private FileStream? instanceLock;
    private DispatcherTimer? backupTimer;
    internal static BackupService Backups => ((App)Current).services!.GetRequiredService<BackupService>();
    internal static LocalAuthentication Auth => ((App)Current).services!.GetRequiredService<LocalAuthentication>();
    internal static BackendEnvironment Backend { get; private set; } = null!;
    internal static SettingsService Settings => ((App)Current).services!.GetRequiredService<SettingsService>();
    internal static CustomerStore Customers => ((App)Current).services!.GetRequiredService<CustomerStore>();
    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            Backend = BackendEnvironment.Load();
            Directory.CreateDirectory(Backend.DirectoryPath);
            instanceLock = new FileStream(Path.Combine(Backend.DirectoryPath, "xpos.instance.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            BackupService.ApplyPending(Backend);
            BackupService.CheckStartup(Backend);
            var registrations = new ServiceCollection();
            registrations.AddSingleton(Backend);
            registrations.AddSingleton<IPosStore>(_ => new SqlitePosStore(Backend.DirectoryPath, importLegacy: Backend.DemoEnabled));
            registrations.AddTransient<CustomerStore>();
            registrations.AddSingleton<SettingsService>();
            registrations.AddSingleton(_ => new LocalAuthentication(Backend.DirectoryPath));
            registrations.AddSingleton<BackupService>();
            services = registrations.BuildServiceProvider();
            LocalPosStore.Configure(services.GetRequiredService<IPosStore>(), () => Auth.Current?.Username ?? throw new InvalidOperationException("Sign in first."));
            OperationAccess.Configure(() => Auth.Current);
            Xpos.Application.Hardware.HardwareJobs.RecoverInterrupted();
            _ = Auth;
            DispatcherUnhandledException += (_, args) => LogFailure("UI", args.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, args) => LogFailure("Runtime", args.ExceptionObject as Exception);
            backupTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
            backupTimer.Tick += (_, _) => RunScheduledBackup();
            backupTimer.Start();
            base.OnStartup(e);
        }
        catch (Exception ex)
        {
            LogFailure("Startup", ex);
            MessageBox.Show("Could not initialize local POS storage. Close any other XPOS instance, check local data access, and see logs in the data directory. If a restore was interrupted, keep the staged files and retry startup. No sales can be processed.", "XPOS startup error", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
    internal static void RunScheduledBackup()
    {
        try { if (Auth.Current != null) Backups.RunAutomatic(Settings.Read(), DateTimeOffset.UtcNow); }
        catch (Exception ex) { LogFailure("Automatic backup", ex); }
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
    protected override void OnExit(ExitEventArgs e) { try { backupTimer?.Stop(); if (services != null) Auth.SignOut(); } catch (Exception ex) { LogFailure("SignOut", ex); } finally { services?.Dispose(); instanceLock?.Dispose(); } base.OnExit(e); }
}
