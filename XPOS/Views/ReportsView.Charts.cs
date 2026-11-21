using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Xpos.UI.Models;
using ShapePath=System.Windows.Shapes.Path;
namespace Xpos.UI.Views;
public sealed partial class ReportsView
{
    private void UpdateTrendGroupingOptions()
    {
        var days=(end.Date-start.Date).Days+1;
        var options=days==1?new[]{"Auto","Hourly"}:days<=7?new[]{"Auto","Daily"}:days<=90?new[]{"Auto","Weekly"}:new[]{"Auto","Weekly","Monthly"};
        var current=Value(trendGrouping);changingTrendOptions=true;trendGrouping.ItemsSource=options;trendGrouping.SelectedItem=options.Contains(current)?current:"Auto";changingTrendOptions=false;
        trendGrouping.Width=96;TuneFilter(trendGrouping,"Chart grouping");
    }
    private void RenderCharts()
    {
        if(data==null)return;
        UpdateTrendGroupingOptions();
        if(trendMetric.Parent is Panel parent)parent.Children.Remove(trendMetric);
        if(trendGrouping.Parent is Panel groupingParent)groupingParent.Children.Remove(trendGrouping);
        var content=new DockPanel();var header=new DockPanel();var selectors=new StackPanel{Orientation=Orientation.Horizontal};
        trendMetric.Width=110;TuneFilter(trendMetric,"Trend metric");trendGrouping.Width=96;TuneFilter(trendGrouping,"Chart grouping");
        selectors.Children.Add(new Border{Child=trendGrouping,Padding=new Thickness(8,2,6,2),Margin=new Thickness(0,0,5,0),CornerRadius=new CornerRadius(6),BorderBrush=LineBrush,BorderThickness=new Thickness(1),Background=Brushes.White});
        selectors.Children.Add(new Border{Child=trendMetric,Padding=new Thickness(8,2,6,2),CornerRadius=new CornerRadius(6),BorderBrush=LineBrush,BorderThickness=new Thickness(1),Background=Brushes.White});
        DockPanel.SetDock(selectors,Dock.Right);header.Children.Add(selectors);var chartTitle=Heading("Sales Trend",TrendIcon,18);chartTitle.Children.Add(Info("Sales and completed paid-refund activity grouped by the selected date range. Hover a point for the full breakdown."));DockPanel.SetDock(chartTitle,Dock.Left);header.Children.Add(chartTitle);DockPanel.SetDock(header,Dock.Top);content.Children.Add(header);
        var canvas=new Canvas{Width=560,Height=180,ClipToBounds=true};const double left=70,top=9,width=470,height=130;
        var points=data.Trend;var metric=Value(trendMetric);var values=points.Select(p=>metric=="Gross Sales"?p.Gross:metric=="Transactions"?p.Transactions:p.Net).ToArray();var max=Math.Max(1,values.DefaultIfEmpty(0).Max());var min=Math.Min(0,values.DefaultIfEmpty(0).Min());var span=max-min;double Y(decimal v)=>top+(double)((max-v)/span)*height;
        for(int i=0;i<=4;i++){var v=max-span*i/4;var y=top+i*height/4;ShapeLine(canvas,left,y,left+width,y,LineBrush);var label=Text(metric=="Transactions"?v.ToString("N0",CultureInfo.InvariantCulture):"LKR "+v.ToString("N0",CultureInfo.InvariantCulture),12);label.Width=66;label.TextAlignment=TextAlignment.Right;Plot(canvas,label,0,y-7);}
        var stride=Math.Max(1,(int)Math.Ceiling(points.Length/7d));var dots=new List<Point>();
        for(int i=0;i<points.Length;i++){var x=left+(points.Length==1?width/2:i*width/Math.Max(1,points.Length-1));dots.Add(new(x,Y(values[i])));if(i%stride==0||i==points.Length-1){var label=Text(points[i].Label,12);label.Width=70;label.TextAlignment=TextAlignment.Center;Plot(canvas,label,x-35,top+height+7);}}
        if(points.Length>0)
        {
            canvas.Children.Add(new Polygon{Points=new PointCollection([new(dots[0].X,Y(0)),..dots,new(dots[^1].X,Y(0))]),Fill=new LinearGradientBrush(Color.FromArgb(86,103,211,23),Color.FromArgb(4,111,211,23),90)});
            canvas.Children.Add(new Polyline{Points=new PointCollection(dots),Stroke=Paint("#419A14"),StrokeThickness=2});
            for(int i=0;i<dots.Count;i++){var p=points[i];var tooltip=new ToolTip{Placement=System.Windows.Controls.Primitives.PlacementMode.Mouse,Content=TrendTooltip(p)};ToolTipService.SetShowDuration(tooltip,12000);var dot=new Ellipse{Width=8,Height=8,Fill=Paint("#67BB13"),Stroke=Green,StrokeThickness=1,ToolTip=tooltip,Focusable=true,Cursor=Cursors.Hand};Plot(canvas,dot,dots[i].X-4,dots[i].Y-4);}
        }
        if(data.Lines.Length==0&&data.Refunds.All(r=>r.Payment==null))Plot(canvas,Text("No data found for the selected filters.",14,false,Paint("#58616A")),145,65);
        content.Children.Add(new Viewbox{Child=canvas,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly});trend.Child=content;
        var paymentPanel=new DockPanel();var title=Heading("Collections by Payment Method",DashboardIcons.Coins,17);title.Children.Add(Info("Actual full-receipt payment allocations after the active receipt filters. Refund payments are excluded; the amount is not net sales."));title.ToolTip="Payment method amounts are actual receipt collections. No product-level tender split is inferred.";DockPanel.SetDock(title,Dock.Top);paymentPanel.Children.Add(title);
        var layout=Columns(.85,1.35);var wheel=new Canvas{Width=180,Height=180};var total=data.Collections.Sum(c=>c.Collected);double angle=-90;string ColorFor(string method)=>method=="Cash"?"#165E08":method=="Card"?"#70C907":"#C4F4A7";
        if(total==0)Plot(wheel,new Ellipse{Width=142,Height=142,Stroke=LineBrush,StrokeThickness=23},19,19);
        foreach(var c in data.Collections.Where(c=>c.Collected>0))
        {
            var sweep=(double)(c.Collected/total)*360;if(sweep>=359.999)Plot(wheel,new Ellipse{Width=142,Height=142,Stroke=Paint(ColorFor(c.Method)),StrokeThickness=23,ToolTip=c.Method+" · "+Money(c.Collected)+" · "+Share(c.Collected,total)},19,19);
            else{var geometry=new StreamGeometry();using(var context=geometry.Open()){context.BeginFigure(CirclePoint(new(90,90),70,angle),false,false);context.ArcTo(CirclePoint(new(90,90),70,angle+sweep),new Size(70,70),0,sweep>180,SweepDirection.Clockwise,true,false);}wheel.Children.Add(new ShapePath{Data=geometry,Stroke=Paint(ColorFor(c.Method)),StrokeThickness=23,ToolTip=c.Method+" · "+Money(c.Collected)+" · "+Share(c.Collected,total),Focusable=true});}angle+=sweep;
        }
        var center=new StackPanel{Width=140};foreach(var text in new[]{Text("LKR",14,true),Text(Number(total),17,true),Text("Collections",12)}){text.TextAlignment=TextAlignment.Center;center.Children.Add(text);}Plot(wheel,center,20,62);Place(layout,new Viewbox{Child=wheel,StretchDirection=StretchDirection.DownOnly},0);
        var legend=new StackPanel{VerticalAlignment=VerticalAlignment.Center};foreach(var c in data.Collections){var row=new DockPanel{Margin=new Thickness(0,5,0,5),ToolTip=c.Method+" collections: "+Money(c.Collected)+" ("+Share(c.Collected,total)+")"};var amount=Text(Money(c.Collected)+"  ("+Share(c.Collected,total)+")",13);amount.TextAlignment=TextAlignment.Right;amount.MinWidth=150;DockPanel.SetDock(amount,Dock.Right);row.Children.Add(amount);row.Children.Add(new Border{Width=10,Height=10,Background=Paint(ColorFor(c.Method)),Margin=new Thickness(0,0,7,0),VerticalAlignment=VerticalAlignment.Center});row.Children.Add(Text(c.Method,14));legend.Children.Add(row);}if(total==0)legend.Children.Add(Text("No collections for this filter",14));Place(layout,new ScrollViewer{Content=legend,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled},1);paymentPanel.Children.Add(layout);donut.Child=paymentPanel;
    }
    private Border TrendTooltip(ReportPoint point)
    {
        var from=point.At<start?start:point.At;var to=point.Through>end.Date.AddDays(1).AddTicks(-1)?end.Date.AddDays(1).AddTicks(-1):point.Through;
        string period=point.At.Date==to.Date?from.ToString("dd MMM yyyy",CultureInfo.InvariantCulture):$"{from:dd MMM yyyy} – {to:dd MMM yyyy}";
        if(Value(trendGrouping)=="Hourly"||Value(trendGrouping)=="Auto"&&(end.Date-start.Date).Days==0)period=point.At.ToString("dd MMM yyyy, hh:mm tt",CultureInfo.InvariantCulture);
        var stack=new StackPanel();stack.Children.Add(Text(period,13,true));foreach(var row in new[]{("Gross Sales",Money(point.Gross)),("Discounts",Money(point.Discounts)),("Refunds",Money(point.Refunds)),("Net Sales",Money(point.Net)),("Transactions",point.Transactions.ToString("N0",CultureInfo.InvariantCulture))}){var line=new DockPanel();var value=Text(row.Item2,12,true);DockPanel.SetDock(value,Dock.Right);line.Children.Add(value);line.Children.Add(Text(row.Item1,12));stack.Children.Add(line);}return new Border{Child=stack,Padding=new Thickness(10),Background=Brushes.White,BorderBrush=Paint("#D8DEE5"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6)};
    }
}
