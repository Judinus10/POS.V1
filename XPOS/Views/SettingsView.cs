using System.Windows.Controls;
using Xpos.UI.Controls;
namespace Xpos.UI.Views;
public class SettingsView : UserControl
{
    public SettingsView()
    {
        var page=Ui.Page(this,"Settings");
        Ui.Field(page,"Shop name","Sample Grocery");
        Ui.Field(page,"Address","Jaffna, Sri Lanka");
        Ui.Field(page,"Receipt footer","Thank you for shopping with us.");
        page.Children.Add(Ui.Text("Currency"));
        page.Children.Add(new ComboBox { ItemsSource=new[]{"LKR"},SelectedIndex=0 });
        page.Children.Add(Ui.Text("Receipt width"));
        page.Children.Add(new ComboBox { ItemsSource=new[]{"80 mm","58 mm"},SelectedIndex=0 });
        page.Children.Add(Ui.Button("Apply preview settings",()=>Ui.Notice("Values remain on this screen for the current session. Persistence will be added with the database."),true));
        page.Children.Add(Ui.Card(Ui.Text("License and backup\nUI preview build. Activation, device licensing, printer integration, and backup will be connected during implementation.")));
         }
}
