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
    }

    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CompylX", "XPOS", "settings.json");

    private readonly ContentControl content = new();
    private readonly StackPanel menu = new();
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

        Content = Build();
        DisplaySection();
    }

    private void Save()
    {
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
        if (MessageBox.Show(Window.GetWindow(this), "Reset these settings to their default values?",
            "Reset to Default", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        draft = new();
        DisplaySection();
        feedback.Text = "Defaults restored. Save Changes to apply them.";
    }

    private void ChangeLogo()
    {
        var picker = new OpenFileDialog { Filter = "Image files|*.png;*.jpg;*.jpeg;*.bmp" };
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
