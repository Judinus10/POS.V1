using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public sealed partial class ReportsView
{
    private Grid Build()
    {
        var root=new Grid{Margin=new Thickness(0,0,3,4)};foreach(var h in new[]{GridLength.Auto,GridLength.Auto,GridLength.Auto,GridLength.Auto,new GridLength(1.0,GridUnitType.Star),GridLength.Auto,new GridLength(1.15,GridUnitType.Star)})root.RowDefinitions.Add(new(){Height=h});
        void Row(FrameworkElement item,int n){Grid.SetRow(item,n);root.Children.Add(item);}
        var header=new DockPanel{MinHeight=58,Margin=new Thickness(2,0,0,9)};var actions=new StackPanel{Orientation=Orientation.Horizontal};actions.Children.Add(exportButton);actions.Children.Add(printButton);DockPanel.SetDock(actions,Dock.Right);header.Children.Add(actions);var heading=new StackPanel();heading.Children.Add(Heading("Reports",DashboardIcons.Report,29));heading.Children.Add(Text("Analyze sales, payments and shop performance",14));header.Children.Add(heading);Row(header,0);
        var filters=new StackPanel{Margin=new Thickness(0,0,0,7)};var first=new WrapPanel();
        void Field(Panel host,string label,FrameworkElement value,double width){var group=new DockPanel{Margin=new Thickness(0,0,9,5)};var caption=Text(label,12);caption.Margin=new Thickness(0,0,5,0);group.Children.Add(caption);value.Width=width;if(value is Control c)TuneFilter(c,label);group.Children.Add(Panel(value,3));host.Children.Add(group);}
        Field(first,"Range",preset,128);var dates=Columns(1,.12,1);Place(dates,DateField("From date",start,v=>{start=v;preset.SelectedIndex=5;}),0);Place(dates,Text("–",13),1);Place(dates,DateField("To date",end,v=>{end=v;preset.SelectedIndex=5;}),2);dates.Width=285;first.Children.Add(Panel(dates,5));Field(first,"Tender on receipt",payment,115);generateButton.Height=37;generateButton.Margin=new Thickness(8,0,7,5);first.Children.Add(generateButton);first.Children.Add(ProductsView.ActionButton("Clear Filters",Clear));filters.Children.Add(first);
        filters.Children.Add(extraFilters);Row(filters,1);cards.Margin=new Thickness(0,0,0,7);Row(cards,2);basis.TextWrapping=TextWrapping.Wrap;basis.Margin=new Thickness(2,0,0,7);Row(basis,3);
        charts.Margin=new Thickness(0,0,0,8);Place(charts,trend,0,new Thickness(0,0,12,0));Place(charts,donut,1);Row(charts,4);
        var strip=new ScrollViewer{Content=tabs,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,0,0,7)};Row(strip,5);Row(Panel(tableHost),6);
        RenderTabs();return root;
    }
    private void RenderTabs()
    {
        tabs.Children.Clear();var glyphs=new[]{DashboardIcons.Cart,DashboardIcons.Box,DashboardIcons.Tag,DashboardIcons.Report,PersonIcon,DashboardIcons.Coins,DashboardIcons.Box,DashboardIcons.Tag,ReturnIcon,DashboardIcons.Cash};
        for(int i=0;i<ReportingEngine.Names.Length;i++)
        {
            if(i>=11&&access.Plan!=PosPlan.Advanced)continue;int index=i;bool allowed=ReportingEngine.Allowed(i,access)&&i<11;
            var button=ProductsView.ActionButton(i==9&&access.Plan==PosPlan.Starter?"Payment Summary":ReportingEngine.Names[i],()=>{selectedReport=index;page=0;RenderTabs();Generate();},glyphs[Math.Min(i,glyphs.Length-1)],selectedReport==i);button.Height=37;button.IsEnabled=allowed;button.ToolTip=allowed?ReportingEngine.Names[i]:i==10?"Stored tax-type/rate and refund-tax breakdowns are not configured.":i>=11?"Verified multi-branch reporting backend is not connected.":"Requires Business/Advanced manager access.";tabs.Children.Add(button);
        }
        foreach(var c in new FrameworkElement[]{status,cashier,category,stock,offerType,productSearch,estimate,branch,grouping})if(c.Parent is Panel oldParent)oldParent.Children.Remove(c);
        extraFilters.Children.Clear();
        if(payment.Parent is Border paymentFrame&&paymentFrame.Parent is DockPanel paymentGroup)paymentGroup.Visibility=selectedReport==6?Visibility.Collapsed:Visibility.Visible;
        void Filter(string title,FrameworkElement control){var g=new DockPanel{Margin=new Thickness(0,0,10,4)};var caption=Text(title,12);caption.Margin=new Thickness(0,0,6,0);g.Children.Add(caption);if(control is ComboBox c){TuneFilter(c,title);c.Width=145;}g.Children.Add(control);extraFilters.Children.Add(g);}
        if(selectedReport!=6)Filter("Status",status);if(selectedReport is 4 or 8)Filter("Cashier",cashier);if(selectedReport is 1 or 2 or 5 or 6)Filter("Category",category);if(selectedReport==6)Filter("Stock",stock);if(selectedReport==7)Filter("Offer type",offerType);if(selectedReport is 1 or 5 or 6)Filter("Find product",productSearch);
        if(selectedReport==5)Filter("Group by",grouping);
        if(selectedReport is 5 or 6&&access.Plan!=PosPlan.Starter&&access.IsManager)Filter("",estimate);if(access.Plan==PosPlan.Advanced)Filter("Branch",branch);
    }
    private void RenderTable()
    {
        if(pageSize.Parent is Panel oldPager)oldPager.Children.Remove(pageSize);
        tableHost.Children.Clear();if(table==null){tableHost.Children.Add(Text(error??"Generating report…",14));return;}
        var bottom=new DockPanel{Margin=new Thickness(0,5,0,0)};DockPanel.SetDock(bottom,Dock.Bottom);tableHost.Children.Add(bottom);pagination.Text="";bottom.Children.Add(pagination);var pager=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(pager,Dock.Right);bottom.Children.Insert(0,pager);pager.Children.Add(Text("Rows:",12));pageSize.Width=60;pager.Children.Add(pageSize);
        var rows=table.Rows.AsEnumerable();if(sortColumn>=0)rows=descending?rows.OrderByDescending(r=>r[sortColumn],ReportCellComparer.Instance):rows.OrderBy(r=>r[sortColumn],ReportCellComparer.Instance);visibleRows=rows.ToArray();int size=int.Parse(Value(pageSize)),pages=Math.Max(1,(visibleRows.Length+size-1)/size);page=Math.Clamp(page,0,pages-1);
        void Nav(string title,int target,bool enabled){var b=ProductsView.ActionButton(title,()=>{page=target;RenderTable();});b.IsEnabled=enabled;b.Padding=new Thickness(7,4,7,4);b.Margin=new Thickness(3,0,0,0);pager.Children.Add(b);}
        Nav("«",0,page>0);Nav("‹",page-1,page>0);pager.Children.Add(Text($" {page+1} / {pages} ",12));Nav("›",page+1,page+1<pages);Nav("»",pages-1,page+1<pages);pagination.Text=$"Showing {(rows.Any()?page*size+1:0)} – {Math.Min((page+1)*size,visibleRows.Length)} of {visibleRows.Length}";
        var note=Text(table.Note,11);note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(0,0,0,5);DockPanel.SetDock(note,Dock.Top);tableHost.Children.Add(note);if(notice.Text.Length>0){DockPanel.SetDock(notice,Dock.Top);tableHost.Children.Add(notice);}
        int count=table.Headers.Length;double[] widths=table.Headers.Select((_,i)=>i==0?1.5:table.Numeric.Contains(i)?1:1.35).ToArray();
        var header=Columns(widths);for(int i=0;i<count;i++){int c=i;var b=ProductsView.ActionButton(table.Headers[i]+(sortColumn==i?(descending?" ↓":" ↑"):""),()=>{descending=sortColumn==c?!descending:false;sortColumn=c;page=0;RenderTable();});b.Margin=new Thickness(0);b.Padding=new Thickness(5,5,5,5);b.BorderThickness=new Thickness(0);b.Background=Paint("#F1F3F5");b.ToolTip=table.Headers[i];if(b.Content is FrameworkElement content)content.ToolTip=table.Headers[i];Place(header,b,i);}DockPanel.SetDock(header,Dock.Top);tableHost.Children.Add(header);
        var list=new StackPanel();foreach(var row in visibleRows.Skip(page*size).Take(size))list.Children.Add(DataRow(row,widths,false));if(visibleRows.Length==0)list.Children.Add(new Border{Child=Text("No records match these filters.",14),Padding=new Thickness(12)});
        if(table.Totals!=null){var total=DataRow(table.Totals,widths,true);DockPanel.SetDock(total,Dock.Bottom);tableHost.Children.Add(total);}
        tableHost.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
    }
    private Border DataRow(object[] row,double[] widths,bool total)
    {
        var grid=Columns(widths);for(int i=0;i<row.Length;i++){string value=row[i] is decimal number?number.ToString(table?.Headers[i].Contains("Units")==true||table?.Headers[i] is "Qty" or "Stock"?"0.###":"N2",CultureInfo.InvariantCulture):Convert.ToString(row[i],CultureInfo.InvariantCulture)??"";var label=Text(value,12,total,row[i] is decimal n&&n<0?Paint("#AD2325"):null);label.TextWrapping=TextWrapping.Wrap;label.ToolTip=value;label.TextAlignment=table!.Numeric.Contains(i)?TextAlignment.Right:TextAlignment.Left;Place(grid,label,i,new Thickness(5,6,5,6));}
        return new Border{Child=grid,Background=total?PaleGreen:Brushes.Transparent,BorderBrush=LineBrush,BorderThickness=new Thickness(0,0,0,1),MinHeight=32};
    }
    private sealed class ReportCellComparer:IComparer<object>{internal static readonly ReportCellComparer Instance=new();public int Compare(object? a,object? b)=>a is decimal or int or long&&b is decimal or int or long?Convert.ToDecimal(a).CompareTo(Convert.ToDecimal(b)):StringComparer.CurrentCultureIgnoreCase.Compare(a?.ToString(),b?.ToString());}
}
