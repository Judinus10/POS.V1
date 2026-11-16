using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xpos.UI.Controls;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;

namespace Xpos.UI.Views;

public sealed class CustomerMessagingView : UserControl
{
    private const string DefaultMessage = "Hi {{name}},\n\nThank you for shopping with XPOS Grocery!\nYou have {{points}} loyalty points available.";
    private readonly CustomerStore store;
    private readonly StackPanel body = new();
    private readonly TextBox message = new()
    {
        Style = null, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        FontSize = 15, Padding = new Thickness(0), MinHeight = 143, MaxLength = 500, Text = DefaultMessage,
        BorderThickness = new Thickness(0), Background = Brushes.Transparent
    };

    private int audience = 1;
    private bool whatsapp = true, history;
    private Guid? selected;
    private ComboBox? picker;

    public CustomerMessagingView(CustomerStore store)
    {
        this.store = store;
        var root = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var heading = Heading("Customer Messaging", "Send WhatsApp or SMS messages to your customers (Business / Advanced only)", Chat);
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);
        root.Children.Add(Scroll(body));
        Content = root;
        Loaded += (_, _) => Render();
        store.Changed += Render;
        Render();
    }

    public void SelectCustomer(Customer customer)
    {
        audience = 3;
        selected = customer.Id;
        history = false;
        Render();
    }

    private Customer[] Contacts()
    {
        var purchases = store.Data.Purchases.ToLookup(item => item.CustomerId);
        return store.Data.Customers.Where(item => item.Active && item.AllowMessages &&
            CustomerStore.Digits(item.Phone).Length is >= 7 and <= 15 &&
            item.Phone.StartsWith('+') && !CustomerStore.Digits(item.Phone).StartsWith('0'))
            .Where(item => audience switch
            {
                1 => purchases[item.Id].Any(),
                2 => purchases[item.Id].Any(purchase => purchase.Points > 0),
                _ => true
            }).OrderBy(item => item.Name).ToArray();
    }

    private void Render()
    {
        if (message.Parent is Border oldFrame)
            oldFrame.Child = null;
        body.Children.Clear();
        var sendTab = Action("Send Message", () => { history = false; Render(); }, Send, !history);
        var historyTab = Action("Message History", () => { history = true; Render(); }, Clock, history, Ink);
        sendTab.MinWidth = historyTab.MinWidth = 173;
        sendTab.Margin = new Thickness(0, 0, 6, 0);
        var tabs = Horizontal(sendTab, historyTab);
        tabs.Margin = new Thickness(0, 0, 0, 12);
        body.Children.Add(tabs);
        if (history)
        {
            ShowHistory();
            return;
        }

        var people = store.Data.Customers;
        var purchases = store.Data.Purchases;
        var withPurchases = purchases.Select(p => p.CustomerId).ToHashSet();
        var withPoints = purchases.Where(p => p.Points > 0).Select(p => p.CustomerId).ToHashSet();
        var recipients = new StackPanel();
        recipients.Children.Add(Text("Select Customers", 18, true));
        var groups = new[]
        {
            $"All Customers ({people.Length:N0})", $"Customers with Purchases ({people.Count(p => withPurchases.Contains(p.Id)):N0})",
            $"Customers with Points > 0 ({people.Count(p => withPoints.Contains(p.Id)):N0})", "Select Manually"
        };
        for (var i = 0; i < groups.Length; i++)
        {
            var choice = i;
            var radio = Radio(groups[i], audience == i);
            radio.Margin = new Thickness(0, 14, 0, 0);
            radio.Click += (_, _) => { audience = choice; UpdatePicker(); };
            recipients.Children.Add(radio);
        }
        picker = new ComboBox { Margin = new Thickness(0, 10, 0, 0), MinHeight = 34 };
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedItem is Customer person)
                selected = person.Id;
        };
        System.Windows.Automation.AutomationProperties.SetName(picker, "Opted-in customer");
        recipients.Children.Add(picker);
        UpdatePicker();
        var recipientsCard = Card(recipients);
        recipientsCard.VerticalAlignment = VerticalAlignment.Top;
        recipientsCard.Margin = new Thickness(0, 0, 14, 0);

        var form = new StackPanel();
        form.Children.Add(Text("Message", 18, true));
        var channel = Text("Channel", 14, true);
        channel.Margin = new Thickness(0, 12, 0, 6);
        form.Children.Add(channel);
        var wa = Radio("WhatsApp (Open in WhatsApp)", whatsapp, Chat);
        var sms = Radio("SMS (Copy Message)", !whatsapp, Chat);
        wa.Margin = new Thickness(0, 0, 14, 0);
        var channels = new WrapPanel();
        channels.Children.Add(wa);
        channels.Children.Add(sms);
        form.Children.Add(channels);
        var label = Text("Message *", 14, true);
        label.Margin = new Thickness(0, 15, 0, 5);
        form.Children.Add(label);
        System.Windows.Automation.AutomationProperties.SetName(message, "Message");
        form.Children.Add(Card(message, 9));
        var counter = Text("", 13, false, Muted);
        counter.HorizontalAlignment = HorizontalAlignment.Right;
        counter.Margin = new Thickness(0, 3, 0, 0);
        counter.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Text.Length")
        {
            Source = message, StringFormat = "{0} / 500"
        });
        form.Children.Add(counter);

        var cards = Columns(2, 3);
        Add(cards, recipientsCard, 0);
        Add(cards, Card(form), 1);
        body.Children.Add(cards);

        var footer = new DockPanel { Margin = new Thickness(0, 13, 0, 0) };
        var action = Action("", Prepare, Chat, true);
        action.MinHeight = 37;
        action.Padding = new Thickness(13, 0, 13, 0);
        var caption = Text("", 14, true, Brushes.White);
        ((StackPanel)action.Content).Children.Add(caption);
        caption.Margin = new Thickness(8, 0, 0, 0);
        void SetChannel(bool useWhatsApp)
        {
            whatsapp = useWhatsApp;
            caption.Text = useWhatsApp ? "Open WhatsApp for Selected" : "Copy SMS for Selected";
            System.Windows.Automation.AutomationProperties.SetName(action, caption.Text);
        }

        wa.Click += (_, _) => SetChannel(true);
        sms.Click += (_, _) => SetChannel(false);
        SetChannel(whatsapp);
        action.Margin = new Thickness(14, 0, 0, 0);
        DockPanel.SetDock(action, Dock.Right);
        footer.Children.Add(action);
        var notice = Text("ⓘ   The message will open in WhatsApp or copy for SMS. You send it manually from your messaging app.", 14, false, Paint("#15376B"));
        notice.TextWrapping = TextWrapping.Wrap;
        var tip = Card(notice, 11, Paint("#EAF2FF"));
        tip.BorderThickness = new Thickness(0);
        footer.Children.Add(tip);
        body.Children.Add(footer);
    }

    private void UpdatePicker()
    {
        if (picker is null)
            return;
        var contacts = Contacts();
        picker.ItemsSource = contacts;
        picker.SelectedItem = contacts.FirstOrDefault(item => item.Id == selected);
        picker.Visibility = audience == 3 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowHistory()
    {
        var table = new StackPanel();
        double[] widths = [1.5, 1, 1.5, 1];
        table.Children.Add(CustomersView.TableRow(widths, true, "Date & Time", "Channel", "Customer", "Status"));
        foreach (var item in store.Data.MessageDrafts.OrderByDescending(item => item.At))
            table.Children.Add(CustomersView.TableRow(widths, false, $"{item.At:dd MMM yyyy, hh:mm tt}", item.Channel, item.Recipient, "Draft prepared"));
        if (store.Data.MessageDrafts.Length == 0)
            table.Children.Add(CustomersView.Empty("No message drafts prepared yet."));
        body.Children.Add(Card(table, 8));
    }

    private void Prepare()
    {
        if (string.IsNullOrWhiteSpace(message.Text))
        {
            Ui.Notice("Enter a message.");
            message.Focus();
            return;
        }

        var contacts = Contacts();
        if (contacts.Length == 0)
        {
            Ui.Notice("This group has no opted-in customers with a valid phone number.");
            return;
        }

        if (audience == 3)
        {
            if (contacts.FirstOrDefault(item => item.Id == selected) is Customer person)
                PrepareFor(person);
            else
                Ui.Notice("Select a customer.");
            return;
        }

        var field = new ComboBox { ItemsSource = contacts, SelectedIndex = 0, MinHeight = 36 };
        var panel = new StackPanel();
        panel.Children.Add(Text("Choose the customer for this draft.", 15));
        panel.Children.Add(field);
        ProductsView.Dialog(this, whatsapp ? "Open WhatsApp" : "Copy SMS", panel,
            whatsapp ? "Open Draft" : "Copy Draft", () => field.SelectedItem is Customer person && PrepareFor(person));
    }

    private bool PrepareFor(Customer person)
    {
        try
        {
            var points = store.Data.Purchases.Where(item => item.CustomerId == person.Id).Sum(item => (long)item.Points);
            var content = System.Text.RegularExpressions.Regex.Replace(message.Text.Trim(), @"\{\{(name|points)\}\}",
                match => match.Groups[1].Value == "name" ? person.Name : points.ToString("N0"));
            if (whatsapp)
            {
                var url = $"https://wa.me/{CustomerStore.Digits(person.Phone)}?text={Uri.EscapeDataString(content)}";
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            else
            {
                Clipboard.SetText($"To: {person.Phone}{Environment.NewLine}{Environment.NewLine}{content}");
            }
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or ExternalException)
        {
            Ui.Notice($"Could not prepare the message. {error.Message}");
            return false;
        }

        CustomersView.TrySave(() => store.RecordMessageDraft(whatsapp ? "WhatsApp" : "SMS", person.Name));
        return true;
    }

    private static RadioButton Radio(string caption, bool isChecked, string? path = null) => new()
    {
        Content = path is null ? Text(caption, 14) : Horizontal(new Border
        {
            Child = Icon(path, 15), Margin = new Thickness(0, 0, 6, 0)
        }, Text(caption, 13)),
        IsChecked = isChecked, VerticalContentAlignment = VerticalAlignment.Center
    };
}
