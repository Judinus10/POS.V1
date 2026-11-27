using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Xpos.Application.Security;
using Xpos.UI.Controls;

namespace Xpos.UI.Views;

public sealed partial class SettingsView
{
    private FrameworkElement BackupPage()
    {
        var page = new StackPanel();
        var body = SectionBody("Backup & Restore", "Back up both databases and product images", DashboardIcons.Coins);
        body.Children.Add(Label("Backups contain private business data and password hashes. ZIP files are not encrypted. Keep them on a protected drive and restrict access.",13));
        body.Children.Add(Label("Automatic folder: " + App.Backups.AutomaticFolder, 13));
        try { body.Children.Add(Label("Last automatic backup: " + (App.Backups.LastAutomatic()?.ToLocalTime().ToString("g") ?? "None"),13)); }
        catch(Exception) { body.Children.Add(Label("Automatic backup status unavailable.",13)); }
        var actions = new WrapPanel();
        actions.Children.Add(Button("Create Backup", CreateBusinessBackup, DashboardIcons.Receipt,true));
        actions.Children.Add(Button("Verify Backup", VerifyBusinessBackup, Check));
        actions.Children.Add(Button("Check Databases", CheckBusinessDatabases, Check));
        if(App.Auth.Current?.Role==UserRole.Owner) actions.Children.Add(Button("Restore Backup", RestoreBusinessBackup, ResetIcon));
        body.Children.Add(actions);
        body.Children.Add(Label("Restoring replaces saved sales, stock, settings, accounts and images. It requires closing and restarting XPOS. Only backups from this business, device and environment are accepted.",13));
        page.Children.Add(Card(body,16));
        page.Children.Add(ConfigPage(9));
        var history = SectionBody("Backup History", "Latest backup and recovery operations", DashboardIcons.Receipt);
        try
        {
            var events = App.Backups.History();
            if(events.Length==0) history.Children.Add(Label("No backup operations recorded.",13));
            foreach(var row in events.Take(20)) history.Children.Add(Label($"{row.At.ToLocalTime():g} · {row.Action} · {row.Outcome} · {row.Actor} · {row.Reference}",13));
        }
        catch(Exception) { history.Children.Add(Label("Backup history could not be read.",13)); }
        page.Children.Add(Card(history,16));
        var settings=SectionBody("Settings Only", "JSON preferences, not a complete business backup", Sliders);
        var settingsActions=new WrapPanel();
        settingsActions.Children.Add(Button("Export Settings", ExportSettings, DashboardIcons.Receipt));
        settingsActions.Children.Add(Button("Restore Settings", ImportSettings, ResetIcon));
        settings.Children.Add(settingsActions); page.Children.Add(Card(settings,16));
        return page;
    }
    private void CreateBusinessBackup()
    {
        var dialog=new SaveFileDialog{Filter="XPOS backup (*.zip)|*.zip",FileName=$"xpos-backup-{DateTime.Now:yyyyMMdd-HHmmss}.zip",AddExtension=true,OverwritePrompt=true};
        if(dialog.ShowDialog()!=true) return;
        BackupAction(()=>App.Backups.Create(dialog.FileName),"Verified backup saved.");
    }
    private static string? PickBusinessBackup()
    {
        var dialog=new OpenFileDialog{Filter="XPOS backup (*.zip)|*.zip",CheckFileExists=true};
        return dialog.ShowDialog()==true ? dialog.FileName : null;
    }
    private void VerifyBusinessBackup() { var path=PickBusinessBackup(); if(path!=null) BackupAction(()=>App.Backups.Verify(path),"Backup checksums, identity, schema and database integrity verified."); }
    private void CheckBusinessDatabases() => BackupAction(()=>App.Backups.CheckLive(),"Both local databases passed integrity and foreign key checks.");
    private void RestoreBusinessBackup()
    {
        var path=PickBusinessBackup(); if(path==null) return;
        if(MessageBox.Show(Window.GetWindow(this),"This will replace all saved business and account data with the selected backup. Unsaved cart and settings changes will be discarded. Old account passwords and recovery codes may be restored. A safety backup will be made before scheduling the restore. XPOS will close; reopen it to apply the restore. Continue?","Restore full backup",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
        try
        {
            App.Backups.ScheduleRestore(path);
            // No more transactions may be processed after staging succeeds.
            Application.Current.Shutdown();
        }
        catch(Exception error) { Ui.Notice("Restore could not be scheduled. " + error.Message); }
    }
    private void BackupAction(Action action,string success)
    {
        try { action(); DisplaySection(); feedback.Text=success; }
        catch(Exception error) { feedback.Text="Backup operation failed. " + error.Message; }
    }
}
