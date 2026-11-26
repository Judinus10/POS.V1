using System.IO;
using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Controls;
using Xpos.UI.Models;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private void ManageCategories()
    {
        RefreshInventorySnapshot();
        if (!catalogAvailable) { Ui.Notice("Restore the catalog before managing categories."); return; }
        var panel=new StackPanel();
        panel.Children.Add(Text("Add, rename or remove unused categories",18,true));
        var help=Text("Move products out of a category before renaming or removing it. Categories used in promotions or configured in Settings are protected.",14);
        help.TextWrapping=TextWrapping.Wrap; panel.Children.Add(help);
        var operation=new ComboBox { ItemsSource=new[]{"Add category","Rename category","Remove category"}, SelectedIndex=0, Margin=new Thickness(0,12,0,8) };
        var current=new ComboBox { ItemsSource=CategoryNames(), Margin=new Thickness(0,8,0,8), Visibility=Visibility.Collapsed };
        var name=new TextBox { Margin=new Thickness(0,8,0,8), MinHeight=36 };
        var feedback=Text("",13,color:Paint("#AD2325")); feedback.TextWrapping=TextWrapping.Wrap;
        panel.Children.Add(operation); panel.Children.Add(current); panel.Children.Add(name); panel.Children.Add(feedback);
        operation.SelectionChanged+=(_,_)=>{ current.Visibility=operation.SelectedIndex==0?Visibility.Collapsed:Visibility.Visible; name.Visibility=operation.SelectedIndex==2?Visibility.Collapsed:Visibility.Visible; feedback.Text=""; };
        ProductModal("Manage Categories",panel,"Save",()=>
        {
            try
            {
                var old=operation.SelectedIndex==0?null:current.SelectedItem as string;
                if(operation.SelectedIndex!=0 && old==null) { feedback.Text="Select a category."; return false; }
                if(operation.SelectedIndex==2 && MessageBox.Show(Window.GetWindow(panel),$"Remove {old}?","Remove Category",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes) return false;
                var saved=InventoryCatalog.ChangeCategory(old,operation.SelectedIndex==2?null:name.Text,catalogRevision);
                AcceptCatalog(saved); RefreshCategories(); ResetPage(); return true;
            }
            catch(Exception error) when(error is IOException or InvalidOperationException or UnauthorizedAccessException) { feedback.Text=error.Message; return false; }
        },540,380);
    }
}
