using System.IO;
using System.Windows;
using System.Windows.Automation;

namespace Xpos.UI.Views;

public partial class LoginWindow : Window
{
    private const string PreviewOperator = "Operator";
    private const string PreviewPassword = "";

    private static readonly string OperatorPreferencePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CompylX", "XPOS", "remember-operator.txt");

    public LoginWindow()
    {
        InitializeComponent();
        OperatorName.Text = PreviewOperator;
        RememberOperator.IsChecked = File.Exists(OperatorPreferencePath);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(OperatorName.Text))
            OperatorName.Focus();
        else
            HiddenPassword.Focus();
    }

    private void SignIn(object sender, RoutedEventArgs e)
    {
        var enteredPassword = VisiblePassword.IsVisible ? VisiblePassword.Text : HiddenPassword.Password;
        if (!string.Equals(OperatorName.Text.Trim(), PreviewOperator, StringComparison.OrdinalIgnoreCase) ||
            enteredPassword != PreviewPassword)
        {
            Feedback.Text = "Use Operator and leave the password empty.";
            if (VisiblePassword.IsVisible)
                VisiblePassword.Focus();
            else
                HiddenPassword.Focus();
            return;
        }

        RememberOperatorPreference();

        MainWindow? dashboardWindow = null;
        var app = Application.Current;
        var previousShutdownMode = app.ShutdownMode;
        try
        {
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            dashboardWindow = new MainWindow();
            dashboardWindow.Show();
            app.MainWindow = dashboardWindow;
            app.ShutdownMode = previousShutdownMode;
            Close();
        }
        catch (Exception error)
        {
            app.MainWindow = this;
            dashboardWindow?.Close();
            app.ShutdownMode = previousShutdownMode;
            var cause = error.GetBaseException();
            Feedback.Text = "Dashboard could not open. See the error details.";
            var details = error.ToString();
            try
            {
                var folder = Path.GetDirectoryName(OperatorPreferencePath)!;
                Directory.CreateDirectory(folder);
                var log = Path.Combine(folder, "startup-error.log");
                File.WriteAllText(log, details);
                details = cause.Message + Environment.NewLine + Environment.NewLine + "Details saved to " + log;
            }
            catch (Exception logError) when (logError is IOException or UnauthorizedAccessException)
            {
                details = cause.Message;
            }
            MessageBox.Show(this, details, "XPOS startup error", MessageBoxButton.OK, MessageBoxImage.Error);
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
        MessageBox.Show(this, "UI preview credentials\nOperator: Operator\nPassword: leave empty",
            "XPOS Grocery", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void RememberOperatorPreference()
    {
        try
        {
            if (RememberOperator.IsChecked == true)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(OperatorPreferencePath)!);
                File.WriteAllText(OperatorPreferencePath, PreviewOperator);
            }
            else
            {
                File.Delete(OperatorPreferencePath);
            }
        }
        catch (IOException)
        {
            // A local preference failure should allow preview sign-in to continue.
        }
        catch (UnauthorizedAccessException)
        {
            // A local preference failure should allow preview sign-in to continue.
        }
    }
}
