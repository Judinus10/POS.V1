using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private sealed record FormChoice<T>(T Key,string Value) { public override string ToString()=>Value; }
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
        private readonly OfferProduct[] source;private readonly HashSet<Guid> chosen=[];
        private readonly TextBox search=new(){ToolTip="Search by name, SKU or barcode"};
        private readonly ListBox matches=new(){MaxHeight=210,BorderThickness=new Thickness(0)};
        private readonly System.Windows.Controls.Primitives.Popup popup=new(){Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=true};
        private readonly StackPanel chips=new();private readonly TextBlock resultNote=Text("",12,color:Muted);
        private readonly Dictionary<Guid,CheckBox> visibleChecks=[];private bool suppressOpen;
        internal event System.Action? Changed;
        internal Guid[] Ids=>source.Where(p=>chosen.Contains(p.Id)).Select(p=>p.Id).ToArray();
        internal Guid[] AllIds=>chosen.Order().ToArray();
        internal ProductChoice(OfferProduct[] products,IEnumerable<Guid> selected)
        {
            source=products;chosen.UnionWith(selected);ScrollViewer.SetHorizontalScrollBarVisibility(matches,ScrollBarVisibility.Disabled);
            var area=new Grid();area.Children.Add(search);var hint=Text("Search products by name, SKU or barcode…",12,color:Muted);hint.Margin=new Thickness(10,0,8,0);hint.IsHitTestVisible=false;area.Children.Add(hint);Children.Add(area);
            var results=new StackPanel();results.Children.Add(matches);results.Children.Add(resultNote);
            popup.Child=new Border{Child=results,Background=Brushes.White,BorderBrush=CustomerUi.Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(6),Margin=new Thickness(0,4,0,0)};popup.PlacementTarget=search;Children.Add(popup);
            var selectedView=Scroll(chips);selectedView.MaxHeight=112;Children.Add(selectedView);
            search.TextChanged+=(_,_)=>{hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Filter();if(search.IsKeyboardFocusWithin)Open();};
            search.GotKeyboardFocus+=(_,_)=>{if(suppressOpen){suppressOpen=false;return;}Filter();Open();};
            area.SizeChanged+=(_,_)=>popup.Width=Math.Max(160,area.ActualWidth);
            search.PreviewKeyDown+=(_,e)=>
            {
                if(e.Key==System.Windows.Input.Key.Down){Open();if(matches.Items.Count>0){matches.SelectedIndex=0;(matches.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();}e.Handled=true;}
                else if(e.Key==System.Windows.Input.Key.Enter&&matches.SelectedItem is ListBoxItem {Tag:OfferProduct p}){Toggle(p.Id);e.Handled=true;}
                else if(e.Key==System.Windows.Input.Key.Escape&&popup.IsOpen){popup.IsOpen=false;e.Handled=true;}
            };
            matches.PreviewKeyDown+=(_,e)=>{if(e.Key is System.Windows.Input.Key.Enter or System.Windows.Input.Key.Space&&matches.SelectedItem is ListBoxItem {Tag:OfferProduct p}){Toggle(p.Id);e.Handled=true;}else if(e.Key==System.Windows.Input.Key.Escape){popup.IsOpen=false;suppressOpen=true;search.Focus();e.Handled=true;}};
            Unloaded+=(_,_)=>popup.IsOpen=false;Render();
        }
        private void Open(){popup.Width=Math.Max(160,ActualWidth);popup.IsOpen=true;}
        private void Filter()
        {
            var query=search.Text.Trim();var found=source.Where(p=>OfferFormPolicy.MatchesProduct(p.Name,p.Sku,p.Barcode,query)).Take(101).ToArray();
            matches.Items.Clear();visibleChecks.Clear();
            foreach(var p in found.Take(100))
            {
                var check=new CheckBox{IsChecked=chosen.Contains(p.Id),Content=new TextBlock{Text=$"{p.Name} · LKR {p.Price:N2}"+(p.Active?"":" · Inactive"),TextWrapping=TextWrapping.Wrap},IsEnabled=p.Active||chosen.Contains(p.Id),HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(4),ToolTip=$"{p.Name} · {p.Sku} · {p.Barcode}"};
                check.Checked+=(_,_)=>Select(p.Id,true);check.Unchecked+=(_,_)=>Select(p.Id,false);visibleChecks[p.Id]=check;
                matches.Items.Add(new ListBoxItem{Content=check,Tag=p,HorizontalContentAlignment=HorizontalAlignment.Stretch});
            }
            resultNote.Text=found.Length==0?"No products match your search.":found.Length>100?"Showing 100 matches. Keep typing to narrow the list.":"Select any number of products. Click outside to finish.";
        }
        private void Toggle(Guid id){if(visibleChecks.TryGetValue(id,out var check))check.IsChecked=!chosen.Contains(id);}
        private void Select(Guid id,bool yes)
        {
            bool changed=yes?chosen.Add(id):chosen.Remove(id);if(!changed)return;RenderChips();Changed?.Invoke();
        }
        private void RenderChips()
        {
            chips.Children.Clear();
            foreach(var id in chosen.Order().ToArray())
            {
                var p=source.FirstOrDefault(p=>p.Id==id);var row=new DockPanel{Margin=new Thickness(0,4,0,0)};
                var remove=Action("×",()=>{chosen.Remove(id);if(visibleChecks.TryGetValue(id,out var check))check.IsChecked=false;RenderChips();Changed?.Invoke();});remove.ToolTip="Remove "+(p?.Name??"unavailable product");remove.MinHeight=28;remove.Padding=new Thickness(7,0,7,0);DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
                var text=p==null?"Unavailable product":$"{p.Name} · LKR {p.Price:N2}";var label=Text(text,12);label.ToolTip=text;row.Children.Add(label);
                chips.Children.Add(new Border{Child=row,Background=Paint("#F1FAE9"),CornerRadius=new CornerRadius(6),Padding=new Thickness(7,2,4,2),Margin=new Thickness(0,3,0,0)});
            }
        }
        private void Render(){RenderChips();Filter();}
        internal void Clear(){chosen.Clear();Render();Changed?.Invoke();}
    }
    private sealed class BundleEntry { internal Guid[] Products=[];internal string Quantity="1";internal bool Optional; }
    private sealed class TierEntry { public TierEntry(){} public string Threshold {get;set;}="";public string Value {get;set;}=""; }
    private sealed class CouponEntry { public CouponEntry(){} public string Code {get;set;}="";public string Total {get;set;}="";public string Customer {get;set;}=""; }
    private static Grid Placeholder(TextBox input,string text)
    {
        var grid=new Grid();grid.Children.Add(input);var hint=Text(text,13,color:Muted);hint.IsHitTestVisible=false;hint.Margin=new Thickness(10,0,8,0);hint.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;grid.Children.Add(hint);input.TextChanged+=(_,_)=>hint.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;return grid;
    }
    private static DataGrid EntryGrid<T>(IEnumerable<T> items,params (string Label,string Property)[] columns)
    {
        var grid=new DataGrid{AutoGenerateColumns=false,CanUserAddRows=true,CanUserDeleteRows=true,Height=132,RowHeight=32,HeadersVisibility=DataGridHeadersVisibility.Column,ItemsSource=new System.Collections.ObjectModel.ObservableCollection<T>(items),SelectionMode=DataGridSelectionMode.Single};
        foreach(var c in columns)grid.Columns.Add(new DataGridTextColumn{Header=c.Label,Binding=new System.Windows.Data.Binding(c.Property){UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged},Width=new DataGridLength(1,DataGridLengthUnitType.Star)});
        return grid;
    }
}
