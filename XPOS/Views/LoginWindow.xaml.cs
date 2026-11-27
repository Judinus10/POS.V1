using System.IO;
using System.Windows;
using System.Windows.Automation;

namespace Xpos.UI.Views;

public partial class LoginWindow : Window
{
    private static readonly string OperatorPreferencePath = Path.Combine(App.Backend.DirectoryPath, "remember-operator.txt");
    private bool initialSetupChecked;

    public LoginWindow()
    {
        InitializeComponent();
        try { if (File.Exists(OperatorPreferencePath)) { OperatorName.Text=File.ReadAllText(OperatorPreferencePath).Trim(); RememberOperator.IsChecked=true; } }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!initialSetupChecked)
        {
            initialSetupChecked=true;
            try { if (App.Auth.NeedsSetup && !AccountDialogs.Setup(this, App.Auth)) Feedback.Text="Complete shop setup to sign in."; }
            catch (Exception) { Feedback.Text="Could not open shop setup. Check local storage."; }
        }
        if (string.IsNullOrEmpty(OperatorName.Text)) OperatorName.Focus(); else HiddenPassword.Focus();
    }

    private void SignIn(object sender, RoutedEventArgs e)
    {
        var password=VisiblePassword.IsVisible?VisiblePassword.Text:HiddenPassword.Password;
        HiddenPassword.Clear(); VisiblePassword.Clear();
        MainWindow? dashboardWindow=null;
        var app=Application.Current; var previousShutdownMode=app.ShutdownMode;
        try
        {
            if(App.Auth.NeedsSetup) { AccountDialogs.Setup(this,App.Auth); return; }
            if(!App.Auth.SignIn(OperatorName.Text,password)) { Feedback.Text="Invalid credentials or account temporarily locked."; return; }
            if(App.Auth.Current!.MustChangePassword && !AccountDialogs.ChangePassword(this,App.Auth)) { App.Auth.SignOut(); return; }
            var identity=App.Auth.Current!;
            app.Properties["OperatorName"]=identity.Username; app.Properties["BranchId"]=identity.BranchId; app.Properties["BranchAuthorized"]=true;
            RememberOperatorPreference();
            app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
            dashboardWindow=new MainWindow(); dashboardWindow.Show(); app.MainWindow=dashboardWindow;
            app.ShutdownMode=previousShutdownMode; Close();
            app.Dispatcher.BeginInvoke(new Action(App.RunScheduledBackup));
        }
        catch(Exception error)
        {
            app.MainWindow=this; dashboardWindow?.Close(); app.ShutdownMode=previousShutdownMode;
            try { App.Auth.SignOut(); } catch(Exception) { }
            app.Properties.Remove("OperatorName"); app.Properties.Remove("BranchId"); app.Properties.Remove("BranchAuthorized");
            Feedback.Text="Could not open the POS. Check local storage.";
            try { File.AppendAllText(Path.Combine(App.Backend.DirectoryPath,"login-error.log"),$"{DateTimeOffset.UtcNow:O} {error.GetType().FullName} ({error.HResult})\n"); } catch(Exception) { }
        }
    }

    private void TogglePassword(object sender, RoutedEventArgs e)
    {
        var showPassword = !VisiblePassword.IsVisible;
        if (showPassword)
        {
            VisiblePassword.Text = HiddenPassword.Password;
            HiddenPassword.Clear();
            HiddenPassword.Visibility = Visibility.Collapsed;
            VisiblePassword.Visibility = Visibility.Visible;
            VisiblePassword.Focus();
            VisiblePassword.CaretIndex = VisiblePassword.Text.Length;
        }
        else
        {
            HiddenPassword.Password = VisiblePassword.Text;
            VisiblePassword.Clear();
            VisiblePassword.Visibility = Visibility.Collapsed;
            HiddenPassword.Visibility = Visibility.Visible;
            HiddenPassword.Focus();
        }

        var label = showPassword ? "Hide password" : "Show password";
        RevealButton.ToolTip = label;
        AutomationProperties.SetName(RevealButton, label);
    }

    private void ShowPasswordHelp(object sender, RoutedEventArgs e)
    {
        try { if (App.Auth.NeedsSetup) AccountDialogs.Setup(this, App.Auth); else AccountDialogs.Recover(this, App.Auth); }
        catch (Exception) { Feedback.Text="Recovery could not be opened."; }
    }

    private void RememberOperatorPreference()
    {
        try
        {
            if (RememberOperator.IsChecked == true)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(OperatorPreferencePath)!);
                File.WriteAllText(OperatorPreferencePath, App.Auth.Current!.Username);
            }
            else
            {
                File.Delete(OperatorPreferencePath);
            }
        }
        catch (IOException)
        {
            // A local preference failure should allow sign-in to continue.
        }
        catch (UnauthorizedAccessException)
        {
            // A local preference failure should allow sign-in to continue.
        }
    }
}
