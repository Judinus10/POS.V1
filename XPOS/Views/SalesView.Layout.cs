using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Xpos.UI.Views;
public sealed partial class SalesView
{
    private DockPanel BuildLayout()
    {
        var root=new DockPanel();var header=new DockPanel{Margin=new Thickness(7,0,2,14),MinHeight=57};DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        var actions=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};printButton.Height=returnButton.Height=42;actions.Children.Add(printButton);actions.Children.Add(returnButton);DockPanel.SetDock(actions,Dock.Right);header.Children.Add(actions);var heading=Heading("Sales History",DashboardIcons.Receipt,28);heading.Children.Add(subtitle);header.Children.Add(heading);
        var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        var filters=GridOf(3.1,2.8,1.5,1.1);filters.Margin=new Thickness(0,0,0,8);var search=new DockPanel();var icon=Icon(DashboardIcons.Search,20,Green);icon.Margin=new Thickness(10,0,7,0);search.Children.Add(icon);
        var field=new Grid();query.Padding=new Thickness(4,0,5,0);query.MinHeight=42;query.Background=Brushes.Transparent;query.BorderThickness=new Thickness(0);field.Children.Add(query);var hint=Label("Search receipt, product, cashier or customer...",13,color:Paint("#515B68"));hint.IsHitTestVisible=false;hint.Margin=new Thickness(4,0,0,0);field.Children.Add(hint);query.TextChanged+=(_,_)=>hint.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;search.Children.Add(field);Place(filters,Frame(search),0,new Thickness(0,0,12,0));
        var dates=GridOf(.3,1.2,.25,1.2);Place(dates,Icon(CalendarIcon,18,Green),0,new Thickness(7));Place(dates,DateField("From date",from,v=>DateChanged(true,v)),1);Place(dates,Label("to",13),2,new Thickness(6));Place(dates,DateField("To date",to,v=>DateChanged(false,v)),3);Place(filters,Frame(dates),1,new Thickness(0,0,12,0));Place(filters,payment,2,new Thickness(0,0,12,0));var go=ProductsView.ActionButton("Search",Search,DashboardIcons.Search,true);go.Height=42;Place(filters,go,3);top.Children.Add(filters);
        var options=new WrapPanel{Margin=new Thickness(0,0,0,8)};foreach(var pair in new[]{("Date range",presets),("Status",statuses),("Sort",sort)}){var label=Label(pair.Item1,12);label.Margin=new Thickness(0,0,7,0);options.Children.Add(label);pair.Item2.Width=160;pair.Item2.Height=36;pair.Item2.Margin=new Thickness(0,0,14,4);options.Children.Add(pair.Item2);}options.Children.Add(ProductsView.ActionButton("Clear Filters",ClearFilters));top.Children.Add(options);
        var cards=GridOf(1,.9,1,1.2);cards.Margin=new Thickness(0,0,0,8);Place(cards,Metric("Gross Sales",figures[0],DashboardIcons.Cart,"#EEF9E9","#176500"),0);Place(cards,Metric("Transactions",figures[1],DashboardIcons.Receipt,"#EAF2FC","#245AC8"),1);Place(cards,Metric("Refunds",figures[2],ReturnIcon,"#F4EEFC","#7228C2"),2);Place(cards,Metric("Net Sales",figures[3],DashboardIcons.Coins,"#FCF6E4","#A96600",true),3);top.Children.Add(cards);scopeLabel.TextWrapping=TextWrapping.Wrap;scopeLabel.Margin=new Thickness(4,0,4,8);top.Children.Add(scopeLabel);
        var footer=new DockPanel{Margin=new Thickness(4,12,0,10)};DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);footer.Children.Add(pageLabel);var pager=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};pager.Children.Add(Label("Rows per page:",12,true));perPage.Width=65;perPage.Margin=new Thickness(8,0,10,0);pager.Children.Add(perPage);pager.Children.Add(navigation);DockPanel.SetDock(pager,Dock.Right);footer.Children.Insert(0,pager);
        var body=GridOf(1.4,1);Place(body,Frame(Scroll(salesRows)),0,new Thickness(0,0,14,0));Place(body,Frame(Scroll(details)),1);root.Children.Add(body);return root;
    }
}
