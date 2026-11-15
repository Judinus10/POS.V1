using System.IO;
using System.Windows;
using System.Windows.Automation;

namespace Xpos.UI.Views;

public partial class LoginWindow : Window
{
    private const string PreviewOperator = "Operator";
    private const string PreviewPassword = "xpos1234";

    private static readonly string OperatorPreferencePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CompylX", "XPOS", "remember-operator.txt");

    public LoginWindow()
    {
        InitializeComponent();
        OperatorName.Text = File.Exists(OperatorPreferencePath) ? PreviewOperator : string.Empty;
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
            Feedback.Text = "Enter the preview operator name and password.";
            if (VisiblePassword.IsVisible)
                VisiblePassword.Focus();
            else
                HiddenPassword.Focus();
            return;
        }

        RememberOperatorPreference();

        var dashboardWindow = new MainWindow();
        Application.Current.MainWindow = dashboardWindow;
        dashboardWindow.Show();
        Close();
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
        MessageBox.Show(this, "UI preview credentials\nOperator: Operator\nPassword: xpos1234",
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
