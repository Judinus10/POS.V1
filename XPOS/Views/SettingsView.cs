using Xpos.Application.Settings;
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
    private readonly ContentControl content = new();
    private readonly StackPanel menu = new();
    private readonly TextBox search = new();
    private readonly TextBlock feedback = Label("", 13);
    private PosPreferences draft = new();
    private Action? refreshReceiptPreview;
    private int section;

    private readonly Xpos.UI.Models.CustomerStore customerStore;

    public SettingsView() : this(new Xpos.UI.Models.CustomerStore()) { }

    public SettingsView(Xpos.UI.Models.CustomerStore customerStore)
    {
        this.customerStore = customerStore;
        try
        {
            draft = App.Settings.Read();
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
                void Set(string updated) { draft.Values[item.Key] = updated; refreshReceiptPreview?.Invoke(); }
                FrameworkElement control = item.Kind == "toggle" ? Toggle(item.Label, value == "true", enabled => Set(enabled ? "true" : "false")) : item.Kind == "choice" ? Preference(item.Label, Choice(value, item.Options!, Set), 1) : Field(item.Label, value, Set, item.Kind == "multiline");
                if (!PreferenceRules.ActiveKeys.Contains(item.Key)) { control.IsEnabled = false; control.ToolTip = "Not connected to the backend yet"; fields.Children.Add(Label("Not available yet · " + item.Label, 11, color: Paint("#626975"))); }
                fields.Children.Add(control);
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
            App.Settings.Save(draft);
            feedback.Text = "Settings saved.";
        }
        catch (Exception error) when (IsFileError(error))
        {
            feedback.Text = $"Could not save settings. {error.Message}";
        }
    }

    private bool ValidateDraft()
    {
        try { PreferenceRules.Validate(draft); return true; }
        catch (Exception error) when (error is InvalidOperationException or TimeZoneNotFoundException or InvalidTimeZoneException) { feedback.Text=error.Message; return false; }
    }

    private void Reset()
    {
        if (!AccessPolicy.Allows(App.Auth.Current, Permission.Settings)) { Ui.Notice("Settings access denied."); return; }
        if (MessageBox.Show(Window.GetWindow(this), $"Reset {SettingDefinitions.Pages[section].Title} to its default values?",
            "Reset Section", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        if (section == 0)
        {
            draft = draft with { Name = App.Auth.Shop.BusinessName, Address = "", Phone = "", Email = "", TaxNumber = "", Logo = "", DisplayLogo = true, Currency = "LKR – Sri Lankan Rupee (LKR)" };
            foreach (var key in new[] { "owner", "website", "business_reg", "timezone", "date_format", "time_format" }) draft.Values.Remove(key);
            SeedSettings();
        }
        else
        {
            if (section == 7) { draft = draft with { Printer = "System default" }; draft.Values["escpos_drawer_auto"] = "false"; }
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
            var imported = SettingsService.Normalize(Read(dialog.FileName));
            PreferenceRules.Validate(imported);
            draft = imported;
            SeedSettings();
            DisplaySection();
            feedback.Text = "Settings loaded. Save Changes to apply them.";
        }
        catch (Exception error) when (IsFileError(error))
        {
            feedback.Text = $"Could not read the backup. {error.Message}";
        }
    }

    private static PosPreferences Read(string path) =>
        JsonSerializer.Deserialize<PosPreferences>(File.ReadAllText(path)) ?? throw new JsonException("Empty settings file.");

    private static bool IsFileError(Exception error) =>
        error is IOException or UnauthorizedAccessException or JsonException or FormatException or InvalidOperationException or TimeZoneNotFoundException or InvalidTimeZoneException;
}
