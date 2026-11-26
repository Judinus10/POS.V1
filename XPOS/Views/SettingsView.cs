using Xpos.Application.Security;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Xpos.UI.Controls;

namespace Xpos.UI.Views;

public sealed partial class SettingsView : UserControl
{
    private sealed record Preferences
    {
        public string Name { get; init; } = "XPOS Grocery";
        public string Address { get; init; } = "No. 123, Station Road,\nJaffna, Sri Lanka";
        public string Phone { get; init; } = "+94 77 123 4567";
        public string Email { get; init; } = "info@xposgrocery.lk";
        public string TaxNumber { get; init; } = "TIN-001234567";
        public string Currency { get; init; } = "LKR – Sri Lankan Rupee (LKR)";
        public string DiscountType { get; init; } = "Percentage (%)";
        public string SearchBehavior { get; init; } = "Name or Barcode";
        public string Vat { get; init; } = "0.00";
        public bool Images { get; init; } = true;
        public bool ItemDiscount { get; init; } = true;
        public bool Stock { get; init; }
        public bool Beep { get; init; }
        public string Logo { get; init; } = "";
        public bool DisplayLogo { get; init; } = true;
        public string ReceiptFooter { get; init; } = "Thank you for shopping with us.";
        public string Paper { get; init; } = "80 mm";
        public string Printer { get; init; } = "System default";
        public Dictionary<string, string> Values { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private static readonly string SettingsPath = Path.Combine(App.Backend.DirectoryPath, "settings.json");

    private readonly ContentControl content = new();
    private readonly StackPanel menu = new();
    private readonly TextBox search = new();
    private readonly TextBlock feedback = Label("", 13);
    private Preferences draft = new();
    private int section;

    private readonly Xpos.UI.Models.CustomerStore customerStore;

    public SettingsView() : this(new Xpos.UI.Models.CustomerStore()) { }

    public SettingsView(Xpos.UI.Models.CustomerStore customerStore)
    {
        this.customerStore = customerStore;
        try
        {
            if (File.Exists(SettingsPath))
                draft = Read(SettingsPath);
        }
        catch (Exception error) when (IsFileError(error))
        {
            feedback.Text = "Saved settings could not be loaded.";
        }

        SeedSettings();
        Content = Build();
        DisplaySection();
    }

    private void SeedSettings()
    {
        foreach (var item in SettingDefinitions.All)
            if (!draft.Values.ContainsKey(item.Key)) draft.Values[item.Key] = item.Default;
    }

    private FrameworkElement ConfigPage(int index)
    {
        var definition = SettingDefinitions.Pages[index];
        var page = new StackPanel { Margin = new Thickness(2, 0, 3, 16) };
        page.Children.Add(Heading(definition.Title, definition.Caption, DashboardIcons.Settings, 24, 34));
        foreach (var group in definition.Groups)
        {
            var fields = new StackPanel();
            fields.Children.Add(Label(group.Title, 16, true, Green));
            fields.Children.Add(Label(group.Description, 13, color: Paint("#626975")));
            foreach (var item in group.Items)
            {
                var value = draft.Values.GetValueOrDefault(item.Key, item.Default);
                if (item.Kind == "toggle")
                    fields.Children.Add(Toggle(item.Label, value == "true", enabled => draft.Values[item.Key] = enabled ? "true" : "false"));
                else if (item.Kind == "choice")
                    fields.Children.Add(Preference(item.Label, Choice(value, item.Options!, selected => draft.Values[item.Key] = selected), 1));
                else
                    fields.Children.Add(Field(item.Label, value, updated => draft.Values[item.Key] = updated, item.Kind == "multiline"));
            }
            var card = Card(fields, 16);
            card.Margin = new Thickness(0, 12, 0, 0);
            page.Children.Add(card);
        }
        return page;
    }

    private void Save()
    {
        if (!AccessPolicy.Allows(App.Auth.Current, Permission.Settings)) { Ui.Notice("Settings access denied."); return; }
        if (!ValidateDraft())
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var temporary = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(draft));
                File.Move(temporary, SettingsPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            feedback.Text = "Settings saved.";
        }
        catch (Exception error) when (IsFileError(error))
        {
            feedback.Text = $"Could not save settings. {error.Message}";
        }
    }

    private bool ValidateDraft()
    {
        if (string.IsNullOrWhiteSpace(draft.Name) ||
            !decimal.TryParse(draft.Vat, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var vat) ||
            vat is < 0 or > 100)
        {
            feedback.Text = "Enter a shop name and a VAT rate from 0 to 100.";
            return false;
        }
        return true;
    }

    private void Reset()
    {
        if (!AccessPolicy.Allows(App.Auth.Current, Permission.Settings)) { Ui.Notice("Settings access denied."); return; }
        if (MessageBox.Show(Window.GetWindow(this), $"Reset {SettingDefinitions.Pages[section].Title} to its default values?",
            "Reset Section", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        if (section == 0)
        {
            draft = draft with { Name = "XPOS Grocery", Address = "No. 123, Station Road,\nJaffna, Sri Lanka", Phone = "+94 77 123 4567", Email = "info@xposgrocery.lk", TaxNumber = "TIN-001234567", Currency = "LKR – Sri Lankan Rupee (LKR)" };
            foreach (var key in new[] { "owner", "website", "business_reg", "timezone", "date_format", "time_format" }) draft.Values.Remove(key);
            SeedSettings();
        }
        else
        {
            foreach (var item in SettingDefinitions.Pages[section].Groups.SelectMany(group => group.Items)) draft.Values[item.Key] = item.Default;
        }
        DisplaySection();
        feedback.Text = "This section's defaults are restored. Save Changes to apply them.";
    }

    private void ChangeLogo()
    {
        if (!AccessPolicy.Allows(App.Auth.Current, Permission.Settings)) { Ui.Notice("Settings access denied."); return; }
        var picker = new OpenFileDialog { Filter = "PNG or JPEG images|*.png;*.jpg;*.jpeg" };
        if (picker.ShowDialog() != true)
            return;
        try
        {
            var file = new FileInfo(picker.FileName);
            if (file.Length > 2 * 1024 * 1024)
            {
                Ui.Notice("Choose an image smaller than 2 MB.");
                return;
            }
            var image = Convert.ToBase64String(File.ReadAllBytes(file.FullName));
            _ = Decode(image);
            draft = draft with { Logo = image, DisplayLogo = true };
            DisplaySection();
        }
        catch (Exception error) when (IsFileError(error) || error is NotSupportedException or ArgumentException)
        {
            Ui.Notice("The selected image could not be opened.");
        }
    }

    private static BitmapImage Decode(string encoded)
    {
        using var buffer = new MemoryStream(Convert.FromBase64String(encoded));
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.DecodePixelWidth = 420;
        bitmap.StreamSource = buffer;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private void ExportSettings()
    {
        if (!AccessPolicy.Allows(App.Auth.Current, Permission.Settings)) { Ui.Notice("Settings access denied."); return; }
        if (!ValidateDraft())
            return;
        var dialog = new SaveFileDialog { Filter = "XPOS settings (*.json)|*.json", FileName = "xpos-settings.json" };
        if (dialog.ShowDialog() != true)
            return;
        try
        {
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(draft));
            feedback.Text = "Settings backup saved.";
        }
        catch (Exception error) when (IsFileError(error))
        {
            feedback.Text = $"Could not save the backup. {error.Message}";
        }
    }

    private void ImportSettings()
    {
        if (!AccessPolicy.Allows(App.Auth.Current, Permission.Settings)) { Ui.Notice("Settings access denied."); return; }
        var dialog = new OpenFileDialog { Filter = "XPOS settings (*.json)|*.json" };
        if (dialog.ShowDialog() != true)
            return;
        try
        {
            draft = Read(dialog.FileName);
            DisplaySection();
            feedback.Text = "Settings loaded. Save Changes to apply them.";
        }
        catch (Exception error) when (IsFileError(error))
        {
            feedback.Text = $"Could not read the backup. {error.Message}";
        }
    }

    private static Preferences Read(string path) =>
        JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path)) ?? throw new JsonException("Empty settings file.");

    private static bool IsFileError(Exception error) =>
        error is IOException or UnauthorizedAccessException or JsonException or FormatException;
}
