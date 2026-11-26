using Xpos.Application.Security;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Xpos.UI.Controls;

namespace Xpos.UI.Views;

public sealed partial class FinanceView : UserControl
{
    private const string Sale = "Sales", Expense = "Expense", CashIn = "Cash In", CashOut = "Cash Out";
    private static readonly DateTime PreviewDay = new(2026, 11, 15);
    private record Entry(DateTime At, string Type, string Description, decimal Amount);
    private record Drawer(decimal Opening, decimal Sales, decimal In, decimal Out)
    {
        public decimal Expected => Opening + Sales + In - Out;
    }

    private readonly List<Entry> entries =
    [
        Sample(8, 32, Sale, "Sale RCP-001241", 1980),
        Sample(8, 55, Sale, "Sale RCP-001242", 680),
        Sample(9, 20, Sale, "Sale RCP-001243", 2150),
        Sample(10, 15, Sale, "Sale RCP-001246", 5320),
        Sample(11, 5, Expense, "Delivery payment", -500),
        Sample(12, 30, CashIn, "Add change (float)", 500),
        Sample(14, 18, Sale, "Sale RCP-001247", 1245),
        Sample(16, 10, Sale, "Sale RCP-001248", 2580)
    ];
    private readonly Dictionary<DateTime, decimal> closed = [];
    private readonly Dictionary<DateTime, string> countedByDate = new() { [PreviewDay] = "22,400.00" };
    private readonly TextBox counted = new() { Text = "22,400.00" };
    private readonly StackPanel rows = new();
    private readonly Grid filters = Columns(.9, 1, 1, 1.05, 1.18);
    private readonly Grid cards = Columns(.99, 1.05, 1.07, 1.04);
    private readonly StackPanel summary = new();
    private readonly TextBlock difference = Text("", 19, true);
    private readonly Border differenceRow = new();
    private readonly TextBlock closingTitle = Text("Closing", 19, true);
    private readonly Button closeButton;
    private readonly List<Button> movementActions = [];
    private DateTime date = PreviewDay;
    private string filter = "All";

    public FinanceView()
    {
        if (!App.Backend.DemoEnabled) { entries.Clear(); countedByDate.Clear(); counted.Text = ""; date = DateTime.Today; RefreshActualLedger(); }
        closeButton = FinanceButton("Close Day (F10)", CloseDay, Tick, primary: true);
        Content = Build();
        Focusable = true;
        Loaded += (_, _) => { RefreshActualLedger();if(actualLedger!=null&&!actualDateSet){actualDateSet=true;ChooseDate(Xpos.UI.Models.SalesReporting.Today);}else Refresh();Focus(); };
        counted.TextChanged += (_, _) =>
        {
            countedByDate[date] = counted.Text;
            UpdateDifference();
        };
        PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.F7: AddMovement(Expense); break;
                case Key.F8: AddMovement(CashIn); break;
                case Key.F9: AddMovement(CashOut); break;
                case Key.F10: CloseDay(); break;
                default: return;
            }
            e.Handled = true;
        };
        Refresh();
    }

    private static Entry Sample(int hour, int minute, string type, string description, decimal amount) =>
        new(PreviewDay.AddHours(hour).AddMinutes(minute), type, description, amount);

    private Drawer DayTotals()
    {
        var movements = LedgerEntries().Where(item => item.At.Date == date).ToArray();
        if(actualLedger!=null)return new(0,movements.Where(e=>e.Type==Sale).Sum(e=>e.Amount),movements.Where(e=>e.Type==CashIn).Sum(e=>e.Amount),-movements.Where(e=>e.Type is Expense or CashOut).Sum(e=>e.Amount));
        // Keep the drawer snapshot in the reference independent of its illustrative receipt list.
        return new(date == PreviewDay ? 10000 : 0, date == PreviewDay ? 12450 : 0,
            movements.Where(item => item.Type == CashIn).Sum(item => item.Amount),
            -movements.Where(item => item.Type is Expense or CashOut).Sum(item => item.Amount));
    }

    private void ChooseDate(DateTime newDate)
    {
        date = newDate.Date;
        counted.Text = countedByDate.GetValueOrDefault(date, "");
        Refresh();
    }

    private void AddMovement(string kind)
    {
        if (!AccessPolicy.Allows(App.Auth.Current, Permission.Finance)) { Ui.Notice("Finance access denied."); return; }
        if (closed.ContainsKey(date))
            return;

        var form = new StackPanel();
        var description = Ui.Field(form, "Description");
        var amountField = Ui.Field(form, "Amount (LKR)");
        ProductsView.Dialog(this, kind, form, "Save Transaction", () =>
        {
            if (string.IsNullOrWhiteSpace(description.Text) || !TryAmount(amountField.Text, out var amount) || amount <= 0)
            {
                Ui.Notice("Enter a description and a positive amount with up to two decimal places.");
                return false;
            }
            entries.Add(new(date.Add(DateTime.Now.TimeOfDay), kind, description.Text.Trim(),
                kind == CashIn ? amount : -amount));
            filter = "All";
            Refresh();
            return true;
        });
    }

    private void CloseDay()
    {
        if (!AccessPolicy.Allows(App.Auth.Current, Permission.Finance)) { Ui.Notice("Finance access denied."); return; }
        if(actualLedger!=null){Ui.Notice("Real drawer opening balances and closing persistence are not connected. Recorded cash sales and refunds are shown, but a reliable day close is not available yet.");return;}
        if (closed.ContainsKey(date))
            return;
        if (!TryAmount(counted.Text, out var amount))
        {
            Ui.Notice("Enter the amount of cash counted.");
            counted.Focus();
            return;
        }

        var balance = amount - DayTotals().Expected;
        if (MessageBox.Show(Window.GetWindow(this),
                $"Close {date:dd MMM yyyy}? Cash difference: {SignedMoney(balance)}.",
                "Close Day", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        closed.Add(date, amount);
        Refresh();
    }

    private void Refresh()
    {
        RefreshActualLedger();
        var totals = DayTotals();
        RenderCards(totals);
        RenderTransactions();
        RenderSummary(totals);
        var isClosed = closed.ContainsKey(date);
        counted.IsReadOnly = isClosed;
        closeButton.IsEnabled = !isClosed;
        closingTitle.Text = actualLedger!=null?"Recorded Cash · Opening Float Not Connected":isClosed ? "Day Closed" : "Closing";
        foreach (var action in movementActions)
            action.IsEnabled = !isClosed;
        UpdateDifference();
    }

    private void UpdateDifference()
    {
        if(actualLedger!=null){difference.Text="Unavailable: opening float not recorded";difference.Foreground=Ink;differenceRow.Background=Neutral;return;}
        if (!TryAmount(counted.Text, out var amount))
        {
            difference.Text = "—";
            difference.Foreground = Ink;
            differenceRow.Background = Neutral;
            return;
        }
        var value = amount - DayTotals().Expected;
        difference.Text = SignedMoney(value);
        difference.Foreground = value < 0 ? Red : Green;
        differenceRow.Background = value < 0 ? PaleRed : PaleGreen;
    }

    private static bool TryAmount(string text, out decimal value) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value)
        && value >= 0 && decimal.Round(value, 2) == value;

    private static string Number(decimal value) => value.ToString("N2", CultureInfo.InvariantCulture);
    private static string Money(decimal value) => $"LKR {Number(value)}";
    private static string SignedMoney(decimal value) => (value < 0 ? "- " : value > 0 ? "+ " : "") + Money(Math.Abs(value));
}
