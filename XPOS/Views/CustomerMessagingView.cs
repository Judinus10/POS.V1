using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Controls;
using Xpos.UI.Models;

namespace Xpos.UI.Views;

public sealed class CustomerMessagingView : UserControl
{
    public CustomerMessagingView(CustomerStore store)
    {
        var page = Ui.Page(this, "Administration");
        page.Children.Add(Ui.Text("Customer Messaging", 21));
        page.Children.Add(Ui.Text("Choose a customer who has agreed to receive messages."));
        var recipient = new ComboBox();
        page.Children.Add(recipient);
        var message = Ui.Field(page, "Message");
        message.AcceptsReturn = true;
        message.TextWrapping = TextWrapping.Wrap;
        message.MinHeight = 115;

        void RefreshRecipients()
        {
            var id = (recipient.SelectedItem as Customer)?.Id;
            var contacts = store.Data.Customers.Where(item => item.AllowMessages).OrderBy(item => item.Name).ToArray();
            recipient.ItemsSource = contacts;
            recipient.SelectedItem = contacts.FirstOrDefault(item => item.Id == id);
        }

        void Prepare(bool whatsapp)
        {
            if (recipient.SelectedItem is not Customer selected ||
                store.Data.Customers.FirstOrDefault(item => item.Id == selected.Id && item.AllowMessages) is not Customer person ||
                string.IsNullOrWhiteSpace(message.Text))
            {
                Ui.Notice("Select an opted-in customer and enter a message.");
                return;
            }

            try
            {
                var content = message.Text.Trim();
                if (whatsapp)
                {
                    var url = $"https://wa.me/{CustomerStore.Digits(person.Phone)}?text={Uri.EscapeDataString(content)}";
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                }
                else
                {
                    Clipboard.SetText($"To: {person.Phone}{Environment.NewLine}{Environment.NewLine}{content}");
                    Ui.Notice("The recipient and SMS draft are copied. Paste them into your SMS app.");
                }
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException or ExternalException)
            {
                Ui.Notice($"Could not prepare the message. {error.Message}");
            }
        }

        var actions = new WrapPanel();
        actions.Children.Add(ProductsView.ActionButton("Open WhatsApp Draft", () => Prepare(true), primary: true));
        actions.Children.Add(ProductsView.ActionButton("Copy SMS Draft", () => Prepare(false)));
        page.Children.Add(actions);
        Loaded += (_, _) => RefreshRecipients();
        store.Changed += RefreshRecipients;
    }
}
