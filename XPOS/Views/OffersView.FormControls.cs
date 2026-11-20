using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private sealed class FormGrid : Grid
    {
        internal FormGrid() { ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)}); }
        internal void ArrangeFields()
        {
            RowDefinitions.Clear(); int index=0; bool narrow=ActualWidth>0&&ActualWidth<570;
            foreach(var child in Children.OfType<FrameworkElement>().Where(c=>c.Visibility!=Visibility.Collapsed))
            {
                int row=narrow?index:index/2, col=narrow?0:index%2;
                while(RowDefinitions.Count<=row) RowDefinitions.Add(new(){Height=GridLength.Auto});
                SetRow(child,row);SetColumn(child,col);SetColumnSpan(child,narrow?2:1);
                child.Margin=new Thickness(0,0,narrow||col==1?0:16,8);index++;
            }
        }
    }
    private sealed class OfferField : StackPanel
    {
        internal readonly TextBlock Caption, Error;
        internal readonly FrameworkElement Input;
        internal OfferField(string label,FrameworkElement input)
        {
            Input=input;Caption=Text(label,13);Caption.TextWrapping=TextWrapping.Wrap;Error=Text("",12,color:Paint("#AD2325"));Error.TextWrapping=TextWrapping.Wrap;
            Children.Add(Caption); input.Margin=new Thickness(0,5,0,0);Children.Add(input);Children.Add(Error);
            Error.Visibility=Visibility.Collapsed;
            if(input is Control c) {c.MinHeight=40; System.Windows.Automation.AutomationProperties.SetName(c,label);}
        }
        internal void SetError(string? value){Error.Text=value??"";Error.Visibility=string.IsNullOrEmpty(value)?Visibility.Collapsed:Visibility.Visible;}
    }
    private sealed class ProductChoice : StackPanel
    {
        private readonly OfferProduct[] source;
        private readonly HashSet<Guid> chosen=[];
        private readonly TextBox search=new(){ToolTip="Search by name, SKU or barcode"};
        private readonly ComboBox results=new(){MinHeight=40,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        private readonly StackPanel chips=new();
        internal event System.Action? Changed;
        internal Guid[] Ids=>source.Where(p=>chosen.Contains(p.Id)).Select(p=>p.Id).ToArray();
        internal ProductChoice(OfferProduct[] products,IEnumerable<Guid> selected)
        {
            source=products;chosen.UnionWith(selected);
            var searchArea=new Grid();searchArea.Children.Add(search);var hint=Text("Find name, SKU or barcode…",12,color:Muted);hint.Margin=new Thickness(10,0,8,0);hint.IsHitTestVisible=false;searchArea.Children.Add(hint);search.TextChanged+=(_,_)=>hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Children.Add(searchArea);var row=new DockPanel{Margin=new Thickness(0,6,0,4)};
            var add=Action("Add",()=>{if(results.SelectedItem is OfferProduct p&&chosen.Add(p.Id)){Render();Changed?.Invoke();}},Plus);DockPanel.SetDock(add,Dock.Right);add.Margin=new Thickness(6,0,0,0);row.Children.Add(add);row.Children.Add(results);Children.Add(row);
            var selectedView=Scroll(chips);selectedView.MaxHeight=112;Children.Add(selectedView);
            search.TextChanged+=(_,_)=>Filter();Render();
        }
        private void Filter()
        {
            var query=search.Text.Trim();results.ItemsSource=source.Where(p=>!chosen.Contains(p.Id)&&new[]{p.Name,p.Sku,p.Barcode}.Any(v=>v.Contains(query,StringComparison.OrdinalIgnoreCase))).ToArray();results.SelectedIndex=-1;
        }
        private void Render()
        {
            chips.Children.Clear();
            foreach(var p in source.Where(p=>chosen.Contains(p.Id)))
            {
                var row=new DockPanel{Margin=new Thickness(0,2,0,2)};var remove=Action("×",()=>{chosen.Remove(p.Id);Render();Changed?.Invoke();});remove.ToolTip="Remove "+p.Name;remove.MinHeight=26;remove.Padding=new Thickness(7,0,7,0);DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
                var label=Text($"{p.Name} · LKR {p.Price:N2}",12);label.ToolTip=label.Text;row.Children.Add(label);chips.Children.Add(row);
            }
            foreach(var id in chosen.Where(id=>!source.Any(p=>p.Id==id)).ToArray())
            {var remove=Action("Unavailable product · remove "+id,()=>{chosen.Remove(id);Render();Changed?.Invoke();});chips.Children.Add(remove);}
            Filter();
        }
        internal Guid[] AllIds=>chosen.Order().ToArray();
        internal void Clear(){chosen.Clear();Render();Changed?.Invoke();}
    }
    private sealed class BundleEntry { internal Guid[] Products=[];internal string Quantity="1";internal bool Optional; }
    private sealed class TierEntry { public TierEntry(){} public string Threshold {get;set;}="";public string Value {get;set;}=""; }
    private sealed class CouponEntry { public CouponEntry(){} public string Code {get;set;}="";public string Total {get;set;}="";public string Customer {get;set;}=""; }
    private static DataGrid EntryGrid<T>(IEnumerable<T> items,params (string Label,string Property)[] columns)
    {
        var grid=new DataGrid{AutoGenerateColumns=false,CanUserAddRows=true,CanUserDeleteRows=true,Height=132,RowHeight=32,HeadersVisibility=DataGridHeadersVisibility.Column,ItemsSource=new System.Collections.ObjectModel.ObservableCollection<T>(items),SelectionMode=DataGridSelectionMode.Single};
        foreach(var c in columns)grid.Columns.Add(new DataGridTextColumn{Header=c.Label,Binding=new System.Windows.Data.Binding(c.Property){UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged},Width=new DataGridLength(1,DataGridLengthUnitType.Star)});
        return grid;
    }
}
