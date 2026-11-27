using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;

namespace Xpos.UI.Views;

public sealed partial class CustomersView
{
    private void EditCustomer(Customer? existing)
    {
        if (existing != null) existing = store.Data.Customers.FirstOrDefault(p => p.Id == existing.Id) ?? existing;
        var panel = new StackPanel(); panel.Children.Add(Text("Customer Information", 20, true));
        var name = new TextBox { Text = existing?.Name ?? "" };
        var phone = new TextBox { Text = existing?.Phone ?? "" };
        var email = new TextBox { Text = existing?.Email ?? "" };
        var status = new ComboBox { ItemsSource = new[] { "Active", "Inactive" }, SelectedIndex = existing?.Active == false ? 1 : 0 };
        var address = new TextBox { Text = existing?.Address ?? "", ToolTip = "Address (optional)" };
        var consent = new ComboBox { ItemsSource = new[] { "Not opted in", "Opted in" }, SelectedIndex = existing?.AllowMessages == true ? 1 : 0 };
        var groups = new TextBox { Text = string.Join(", ",existing?.Groups ?? []), ToolTip = "Comma-separated group names" };
        var errors = new Dictionary<string,TextBlock>();
        StackPanel Field(string key, string label, Control control)
        {
            var field = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            field.Children.Add(Text(label, 14)); control.Height = 40; control.Margin = new Thickness(0, 5, 0, 0);
            System.Windows.Automation.AutomationProperties.SetName(control, label); field.Children.Add(control);
            var error = Text("", 12, color: Paint("#AD2325")); error.TextWrapping = TextWrapping.Wrap; error.Visibility = Visibility.Collapsed;
            field.Children.Add(error); errors[key] = error; return field;
        }
        var fields = CustomerFormGrid(Field("name", "Customer Name *", name), Field("phone", "Phone Number (optional)", phone),
            Field("email", "Email Address (optional)", email), Field("status", "Customer Status", status),
            Field("address", "Address (optional)", address), Field("consent", "Promotional Messaging Consent", consent));
        fields.Margin = new Thickness(0, 14, 0, 0); panel.Children.Add(fields);
        var notes = new TextBox { Text = existing?.Notes ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 62 };
        panel.Children.Add(Field("groups", "Customer Groups (comma-separated)", groups));
        panel.Children.Add(Field("notes", "Notes (optional)", notes)); notes.Height = 62;
        panel.Children.Add(Text("Local phones such as 077 123 4567 and international numbers such as +94 77 123 4567 are accepted.", 12, color: Muted));
        var feedback = Text("", 13, color: Paint("#AD2325")); feedback.TextWrapping = TextWrapping.Wrap; panel.Children.Add(feedback);
        CustomerModal(existing == null ? "Add Customer" : "Edit Customer", panel, "Save Customer", () =>
        {
            foreach (var error in errors.Values) error.Visibility = Visibility.Collapsed;
            var person = new Customer(existing?.Id ?? Guid.NewGuid(), name.Text.Trim(), phone.Text.Trim(), email.Text.Trim(), notes.Text,
                consent.SelectedIndex == 1) { Address = address.Text.Trim(), Active = status.SelectedIndex == 0, JoinedAt = existing == null ? DateTime.Now : existing.JoinedAt, Groups = groups.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) };
            var invalid = CustomerRules.Validate(person);
            if (store.Data.Customers.Any(p => p.Id != person.Id && CustomerRules.SamePhone(p.Phone, person.Phone)))
                invalid["phone"] = "That phone number is already assigned to a customer.";
            foreach (var pair in invalid) { errors[pair.Key].Text = pair.Value; errors[pair.Key].Visibility = Visibility.Visible; }
            if (invalid.Count > 0) return false;
            if (existing != null && person.Active != existing.Active && MessageBox.Show(Window.GetWindow(panel),
                $"{(person.Active ? "Activate" : "Deactivate")} {person.Name}? Customer history will be retained.",
                "Customer Status", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return false;
            try { store.SaveCustomer(person); return true; }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException)
            { feedback.Text = error.Message; return false; }
        });
    }
}
